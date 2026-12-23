﻿using System;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Typedown.Core.Utilities;
using Typedown.Core.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace Typedown.Core.Controls
{
    /// <summary>
    /// The side pane's search through the open folder (upstream #33): the names of folders and files first, from the
    /// listings alone, then the files' contents in the background (<see cref="FolderSearch"/>), shown in two groups
    /// (<see cref="FolderSearchResults"/>).
    /// </summary>
    public sealed partial class SearchPane : UserControl, INotifyPropertyChanged
    {
        public event EventHandler Close;

        public event PropertyChangedEventHandler PropertyChanged;

        public AppViewModel ViewModel => DataContext as AppViewModel;

        public FolderSearchResults Results { get; } = new();

        public string Status { get; set; } = "";

        /// <summary>A query is typed: the groups are shown (with their counts, 0 too).</summary>
        public bool HasQuery { get; set; }

        private CancellationTokenSource searchCts;

        /// <summary>The query the results shown are for (what a file opened from them is searched for).</summary>
        private string shownQuery;

        public SearchPane()
        {
            InitializeComponent();
        }

        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            _ = DispatcherQueue.RunIdleAsync(() => SearchTextBox.Focus(FocusState.Programmatic));
        }

        private void OnUnloaded(object sender, RoutedEventArgs e)
        {
            searchCts?.Cancel();
        }

        private void OnSearchTextBoxLostFocus(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrEmpty(SearchTextBox.Text) && Results.NameCount == 0 && Results.ContentCount == 0)
                Close?.Invoke(this, EventArgs.Empty);
        }

        private void OnCloseButtonClick(object sender, RoutedEventArgs e)
        {
            Close?.Invoke(this, EventArgs.Empty);
        }

        /// <summary>
        /// Where the search looks: the folder of the document in front first, then the folder the tree shows (one list;
        /// a path is shown from the tree's folder, or led by the document folder's name when that is elsewhere). Before
        /// the tree was shown, the folder it would show: an opened folder, else the document's, else the one restored at
        /// startup. (Only the restored folder was searched while there was one, so a document opened from elsewhere, with
        /// the tree on its folder, found nothing beside it.)
        /// </summary>
        /// <remarks>Whether the folders are there is asked off the window's thread, and given up on after a while
        /// (PathProbe): asked on it at every key, before the pause that waits for the typing to end, a folder on a share
        /// that had gone held the typing (the audit of 2026-12-23, P20).</remarks>
        private async Task<(string[] Roots, string ShownFrom)> SearchRootsAsync()
        {
            var file = ViewModel?.FileViewModel;
            if (file == null) return (null, null);
            var documentFolder = string.IsNullOrEmpty(file.FilePath) ? null : Path.GetDirectoryName(file.FilePath);
            var tree = file.FolderTreeRoot;
            if (string.IsNullOrEmpty(tree))
                tree = file.WorkFolderIsExplicit ? file.WorkFolder : documentFolder ?? file.WorkFolder;
            if (string.IsNullOrEmpty(tree)) tree = null;
            var missing = await PathProbe.MissingAsync(new[] { tree, documentFolder }.Where(r => r != null));
            if (tree != null && missing.Contains(tree)) tree = null;
            if (documentFolder != null && missing.Contains(documentFolder)) documentFolder = null;
            var roots = new[] { documentFolder, tree }.Where(r => r != null).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            return roots.Length == 0 ? (null, null) : (roots, tree ?? documentFolder);
        }

        private async void OnSearchTextChanged(AutoSuggestBox sender, AutoSuggestBoxTextChangedEventArgs args)
        {
            if (args.Reason != AutoSuggestionBoxTextChangeReason.UserInput) return;
            searchCts?.Cancel();
            var query = sender.Text?.Trim();
            Results.Clear();
            shownQuery = query;
            HasQuery = !string.IsNullOrEmpty(query);
            if (!HasQuery)
            {
                Status = "";
                return;
            }
            RemoteStopVisibility = RemoteWholeVisibility = Visibility.Collapsed;
            // The side bar on a remote folder: searched there (RemoteSearch), never on this PC's folders.
            if (ViewModel?.FileViewModel?.RemoteRoot is { } remoteRoot && RemotePaths.TryParse(remoteRoot, out var locationId, out var remoteFolder)
                && Services.RemoteLocations.Session(locationId) is { } session)
            {
                var rc = searchCts = new CancellationTokenSource();
                try
                {
                    await Task.Delay(300, rc.Token);
                    await SearchRemoteAsync(session, remoteFolder, query, rc);
                }
                catch (OperationCanceledException) { }
                catch (Exception ex) { Status = ex.Message; }
                return;
            }
            var cts = searchCts = new CancellationTokenSource();
            try
            {
                await Task.Delay(300, cts.Token); // debounce typing
                var (roots, shownFrom) = await SearchRootsAsync();
                if (cts.IsCancellationRequested) return;
                if (roots == null)
                {
                    HasQuery = false;
                    Status = Locale.GetString("FolderPane.NoFolderOpen");
                    return;
                }
                Status = Locale.GetString("FolderSearch.Searching");
                // Both report on this thread, in the order the search made them: a hit before the pass that found it ends.
                var hits = new Progress<FolderSearchHit>(hit => { if (!cts.IsCancellationRequested) Show(hit); });
                var namesDone = new Progress<FolderSearchSummary>(names =>
                {
                    if (!cts.IsCancellationRequested)
                        Status = string.Format(Locale.GetString("FolderSearch.SearchingContents"), Count(names.Names, names.NamesAtCap));
                });
                var search = new FolderSearch();
                var summary = await Task.Run(() => search.Run(roots, query, ((IProgress<FolderSearchHit>)hits).Report, cts.Token, ((IProgress<FolderSearchSummary>)namesDone).Report, shownFrom), cts.Token);
                if (cts.IsCancellationRequested) return;
                if (summary.OnlineOnly > 0 || summary.FilesAtCap)
                    Log.Debug($"folder search: {summary.OnlineOnly} online-only files not read (their content is in the cloud){(summary.FilesAtCap ? $", stopped after {summary.FilesRead} files" : "")}");
                Status = string.Format(Locale.GetString("FolderSearch.Summary"),
                    Count(summary.Names, summary.NamesAtCap), Count(summary.Contents, summary.ContentsAtCap), summary.FilesRead);
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception ex)
            {
                Status = ex.Message;
            }
        }

        private void Show(FolderSearchHit hit)
        {
            var row = Results.Apply(hit);
            // A row marked later: its spoken name says so too.
            if (row != null && hit.Kind == FolderSearchHitKind.AlsoContent && NameResultList.ContainerFromItem(row) is ListViewItem container)
                AutomationProperties.SetName(container, SpokenName(row));
        }

        private static string Count(int count, bool atCap) => atCap ? $"{count} (max)" : count.ToString();

        private void OnShowAllNamesClick(object sender, RoutedEventArgs e)
        {
            Results.ShowAllNames();
            // The button goes; the keyboard stays in the list, on the first row it had not shown.
            var next = FolderSearchResults.NamesPreview;
            _ = DispatcherQueue.RunIdleAsync(() =>
            {
                if (NameResultList.ContainerFromIndex(next) is ListViewItem row) row.Focus(FocusState.Keyboard);
            });
        }

        private void OnResultContainerChanging(ListViewBase sender, ContainerContentChangingEventArgs args)
        {
            if (args.InRecycleQueue || args.Item is not FolderSearchHit hit) return;
            AutomationProperties.SetAutomationId(args.ItemContainer, AutomationIdOf(hit));
            AutomationProperties.SetName(args.ItemContainer, SpokenName(hit));
        }

        /// <summary>A row's automation id: its group and its path under the root, with forward slashes ("SearchName:notes/plan.md").</summary>
        public static string AutomationIdOf(FolderSearchHit hit) =>
            (hit.Kind == FolderSearchHitKind.Content ? "SearchContent:" : "SearchName:") + hit.RelativePath.Replace('\\', '/');

        /// <summary>What a screen reader says for a row: its name, folder or not, where it is, and that its content matches too.</summary>
        private static string SpokenName(FolderSearchHit hit)
        {
            var parts = new System.Collections.Generic.List<string> { hit.Name };
            if (hit.IsFolder) parts.Add(Locale.GetString("FolderSearch.Folder"));
            if (hit.RelativePath != hit.Name) parts.Add(hit.RelativePath);
            if (hit.AlsoContent) parts.Add(Locale.GetString("FolderSearch.AlsoInContent"));
            if (!string.IsNullOrEmpty(hit.Snippet)) parts.Add(hit.Snippet);
            return string.Join(", ", parts);
        }

        public static string GlyphOf(bool isFolder) => isFolder ? "" : "";

        public static Visibility ShownIfText(string text) => string.IsNullOrEmpty(text) ? Visibility.Collapsed : Visibility.Visible;

        public static string NamesHeader(int count) => string.Format(Locale.GetString("FolderSearch.NamesHeader"), count);

        public static string ContentsHeader(int count) => string.Format(Locale.GetString("FolderSearch.ContentsHeader"), count);

        public static string ShowAllText(int count) => string.Format(Locale.GetString("FolderSearch.ShowAll"), count);

        private void OnResultClick(object sender, ItemClickEventArgs e)
        {
            if (e.ClickedItem is FolderSearchHit hit) OpenHit(hit);
        }

        // A result's own menu (the 2026-11-11 menu report: the results had none): every file menu's core, in its order
        // (Services.FileEntryActions) - Open as a click does, a file in a new window too | the favourite, its place, its path.
        private static FolderSearchHit HitOf(object sender) => (sender as FrameworkElement)?.DataContext as FolderSearchHit;

        private static Services.FileEntry EntryOf(FolderSearchHit hit) => hit == null ? null : new Services.FileEntry(hit.FullPath, hit.IsFolder);

        private void OnResultFlyoutOpening(object sender, object e)
        {
            var flyout = (MenuFlyout)sender;
            var entry = EntryOf((flyout.Target as FrameworkElement)?.DataContext as FolderSearchHit);
            if (entry == null) return;
            foreach (var item in flyout.Items.OfType<MenuFlyoutItem>())
            {
                if ("NewWindow".Equals(item.Tag)) item.Visibility = Services.FileEntryActions.CanOpenInNewWindow(entry) ? Visibility.Visible : Visibility.Collapsed;
                if ("Favorite".Equals(item.Tag)) (item.Text, item.IsEnabled) = Services.FileEntryActions.FavoriteItem(entry);
            }
        }

        private void OnResultOpenClick(object sender, RoutedEventArgs e)
        {
            if (HitOf(sender) is { } hit) OpenHit(hit);
        }

        private void OnResultOpenInNewWindowClick(object sender, RoutedEventArgs e) => Services.FileEntryActions.OpenInNewWindow(EntryOf(HitOf(sender)), ViewModel?.FileViewModel);

        private void OnResultFavoriteClick(object sender, RoutedEventArgs e) => Services.FileEntryActions.ToggleFavorite(EntryOf(HitOf(sender)));

        private void OnResultLocationClick(object sender, RoutedEventArgs e) =>
            Services.FileEntryActions.Report(XamlRoot, Services.FileEntryActions.ShowLocation(EntryOf(HitOf(sender))));

        private void OnResultCopyPathClick(object sender, RoutedEventArgs e) =>
            Services.FileEntryActions.Report(XamlRoot, Services.FileEntryActions.CopyPath(EntryOf(HitOf(sender)), this.GetService<Interfaces.IClipboard>()));

        // A click on a result, or its menu's Open.
        private async void OpenHit(FolderSearchHit hit)
        {
            if (hit == null || ViewModel == null) return;
            // A folder is shown in the tree (the pane closes for it); the root stays.
            if (hit.IsFolder)
            {
                ViewModel.UIViewModel.RevealInFolderTree(hit.FullPath);
                return;
            }
            var query = shownQuery;
            ViewModel.FileViewModel.OpenFileCommand.Execute(hit.FullPath);
            if (string.IsNullOrEmpty(query) || !hit.ContentMatched) return;
            // Let the document load, then open the in-document find with the same query.
            var editor = ViewModel.EditorViewModel;
            await Task.Delay(400);
            editor.SearchValue = query;
            editor.FindCommand.Execute("search");
        }
    }
}
