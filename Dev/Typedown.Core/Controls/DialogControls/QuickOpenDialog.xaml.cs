using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Typedown.Core.Utilities;
using Typedown.Core.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Windows.System;

namespace Typedown.Core.Controls
{
    /// <summary>
    /// File > Quick Open (Ctrl+P): a box to type a few letters of a file's name in, and the files that have them - the
    /// folder in the side pane's, the favourite ones and the ones opened lately - best first, a favourite ahead. Up and
    /// Down choose, Enter opens, Esc closes.
    /// </summary>
    public sealed partial class QuickOpenDialog : UserControl
    {
        private readonly List<QuickOpenCandidate> candidates = new();

        private readonly CancellationTokenSource listing = new();

        private AppContentDialog dialog;

        private string picked;

        public QuickOpenDialog()
        {
            InitializeComponent();
        }

        /// <summary>The file chosen, or null when the dialog was closed without one.</summary>
        public static async Task<string> PickAsync(AppViewModel viewModel)
        {
            var content = new QuickOpenDialog();
            var dialog = AppContentDialog.Create(Locale.GetString("QuickOpen"), content, Locale.GetDialogString("Cancel"));
            content.dialog = dialog;
            // The keyboard in the box, not on the dialog's button (Enter there was Cancel): typed letters and Enter go to
            // the box, once the dialog has taken the keyboard from the editor.
            dialog.KeepContentFocus = true;
            dialog.KeyboardTaken += (_, _) => content.QueryBox.Focus(FocusState.Keyboard);
            _ = content.FillAsync(viewModel);
            await dialog.ShowAsync(viewModel.XamlRoot);
            content.listing.Cancel();
            return content.picked;
        }

        // The folders whose files may be offered, in order: the side pane's tree, else the folder opened, else the document's own.
        private static List<string> FoldersOf(FileViewModel file) =>
            new[] { file?.FolderTreeRoot, file?.WorkFolder, string.IsNullOrEmpty(file?.FilePath) ? null : Path.GetDirectoryName(file.FilePath) }
                .Where(f => !string.IsNullOrEmpty(f)).ToList();

        private async Task FillAsync(AppViewModel viewModel)
        {
            var file = viewModel.FileViewModel;
            var folders = FoldersOf(file);
            var recent = file?.AccessHistory?.FileRecentlyOpened?.ToList() ?? new List<string>();
            // The favourite files, wherever they are (the user's list, 57, 2026-12-03: they were offered only as the
            // folder's files, and not first). Read off the UI thread if no window has read them yet.
            var store = Services.Favorites.Shared;
            if (!store.IsLoaded)
            {
                try { await store.LoadAsync(); }
                catch (Exception ex) { Log.Debug($"quick open: favourites not read: {ex.Message}"); }
            }
            var favorites = store.Items.Where(x => !x.Folder).Select(x => x.Path).ToList();
            var favorite = new HashSet<string>(favorites.Select(RecentPaths.Normalize), StringComparer.OrdinalIgnoreCase);
            var recentSet = new HashSet<string>(recent.Select(RecentPaths.Normalize), StringComparer.OrdinalIgnoreCase);
            var known = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            // Whether the folders and files are there, asked off the window's thread and given up on after a while
            // (PathProbe: what does not answer counts as there). Asked on it, a favourite on a share that had gone held the
            // window before the box came up (the audit of 2026-12-23, P20).
            var missing = await PathProbe.MissingAsync(folders.Concat(favorites).Concat(recent));
            var root = folders.FirstOrDefault(f => !missing.Contains(f));
            QuickOpenCandidate Make(string p) => Candidate(p, root, recentSet.Contains(RecentPaths.Normalize(p)), favorite.Contains(RecentPaths.Normalize(p)));
            // The favourites and the files opened lately first, at once; the folder's when it has been walked (off the UI thread).
            // A remote one is kept as its remote path (opened from its working copy, or downloaded).
            Add(favorites.Concat(recent).Where(p => known.Add(RecentPaths.Normalize(p)) && (RemotePaths.IsRemote(p) || !missing.Contains(p))).Select(Make));
            Refresh();
            // The side bar on a remote folder (docs/remote-tree-design.md §8): its files from the levels already listed -
            // nothing asked of the server for this.
            if (RemotePaths.TryParse(file?.RemoteRoot, out var locationId, out var under) && Services.RemoteLocations.Session(locationId) is { } session)
            {
                Add(session.KnownFiles(under).Select(rel => RemotePaths.Make(locationId, rel)).Where(p => known.Add(RecentPaths.Normalize(p)))
                    .Select(p => RemoteCandidate(p, under, recentSet.Contains(RecentPaths.Normalize(p)), favorite.Contains(RecentPaths.Normalize(p)))));
                Refresh();
                return;
            }
            // The folder walked and its files made into candidates off the window's thread (up to 20,000 of them).
            List<QuickOpenCandidate> more;
            int count;
            try
            {
                (more, count) = await Task.Run(() =>
                {
                    var folder = QuickOpen.Files(root, listing.Token);
                    return (folder.Where(p => known.Add(RecentPaths.Normalize(p))).Select(Make).ToList(), folder.Count);
                });
            }
            catch (OperationCanceledException) { return; }
            Add(more);
            if (count >= QuickOpen.MaxFiles) Log.Debug($"quick open: {root} has more than {QuickOpen.MaxFiles} files; the first are offered");
            OnQueryChanged(this, null);
        }

        private void Add(IEnumerable<QuickOpenCandidate> more) => candidates.AddRange(more);

        // Shown under the name: where it is in the folder, or its whole folder when it is elsewhere.
        private static QuickOpenCandidate Candidate(string path, string root, bool recent, bool favorite)
        {
            var inRoot = !string.IsNullOrEmpty(root) && path.StartsWith(root.TrimEnd('\\', '/') + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
            var where = inRoot ? Path.GetRelativePath(root, path) : path;
            return new QuickOpenCandidate(path, Path.GetFileName(path), where, recent, favorite);
        }

        // A remote file: shown under its name as where it is under the side bar's folder ("2026 / a.md").
        private static QuickOpenCandidate RemoteCandidate(string appPath, string under, bool recent, bool favorite)
        {
            RemotePaths.TryParse(appPath, out _, out var rel);
            var inside = rel.StartsWith(under, StringComparison.Ordinal) ? rel[under.Length..] : rel;
            return new QuickOpenCandidate(appPath, RemotePaths.NameOf(rel), inside.Replace("/", " / "), recent, favorite);
        }

        private void Refresh() => Show(QuickOpen.Rank(QueryBox.Text, candidates), QueryBox.Text);

        // The query whose ranking is shown.
        private string shownQuery;

        private void Show(List<QuickOpenCandidate> found, string query)
        {
            shownQuery = query;
            Results.ItemsSource = found;
            if (found.Count > 0) Results.SelectedIndex = 0;
            StatusText.Text = found.Count == 0 ? Locale.GetString("QuickOpenBox.None") : "";
        }

        // The ranking asked for by the latest key: a moment after the typing pauses, off the window's thread. Each key
        // ranked up to 20,000 files on it, and fast typing waited for each (the audit of 2026-12-23, P24).
        private CancellationTokenSource ranking;

        private async void OnQueryChanged(object sender, TextChangedEventArgs e)
        {
            ranking?.Cancel();
            var cts = ranking = new CancellationTokenSource();
            var query = QueryBox.Text;
            // The list as it is now (it grows on this thread while the folder is walked).
            var snapshot = candidates.ToArray();
            try
            {
                await Task.Delay(snapshot.Length > 2000 ? 80 : 0, cts.Token);
                var found = await Task.Run(() => QuickOpen.Rank(query, snapshot), cts.Token);
                if (!cts.IsCancellationRequested) Show(found, query);
            }
            catch (OperationCanceledException) { }
        }

        /// <summary>Enter typed before the ranking of the latest key was shown: ranked now, so what is opened is what was typed.</summary>
        private void RankNowIfBehind()
        {
            if (shownQuery == QueryBox.Text) return;
            ranking?.Cancel();
            Refresh();
            Log.Debug("quick open: Enter before the list had caught up; ranked at once");
        }

        private void OnQueryKeyDown(object sender, KeyRoutedEventArgs e)
        {
            var count = (Results.ItemsSource as IList<QuickOpenCandidate>)?.Count ?? 0;
            switch (e.Key)
            {
                case VirtualKey.Down when count > 0:
                    Results.SelectedIndex = Math.Min(count - 1, Results.SelectedIndex + 1);
                    Results.ScrollIntoView(Results.SelectedItem);
                    e.Handled = true;
                    break;
                case VirtualKey.Up when count > 0:
                    Results.SelectedIndex = Math.Max(0, Results.SelectedIndex - 1);
                    Results.ScrollIntoView(Results.SelectedItem);
                    e.Handled = true;
                    break;
                case VirtualKey.Enter:
                    RankNowIfBehind();
                    Pick(Results.SelectedItem as QuickOpenCandidate);
                    e.Handled = true;
                    break;
            }
        }

        private void OnItemClick(object sender, ItemClickEventArgs e) => Pick(e.ClickedItem as QuickOpenCandidate);

        private void Pick(QuickOpenCandidate candidate)
        {
            if (candidate == null) return;
            picked = candidate.Path;
            // Close, not Hide: Hide only takes it off the screen, and ShowAsync (and every dialog after it) went on waiting.
            dialog?.Close();
        }
    }
}
