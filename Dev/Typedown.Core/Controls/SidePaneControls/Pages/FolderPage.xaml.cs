using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Reactive.Disposables;
using System.Reactive.Linq;
using System.Threading.Tasks;
using Typedown.Core.Interfaces;
using Typedown.Core.Models;
using Typedown.Core.Utilities;
using Typedown.Core.ViewModels;
using Windows.ApplicationModel.DataTransfer;
using Windows.Storage;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using muxc = Microsoft.UI.Xaml.Controls;

namespace Typedown.Core.Controls.SidePanelControls.Pages
{
    public sealed partial class FolderPage : Page, INotifyPropertyChanged
    {
        public AppViewModel ViewModel => DataContext as AppViewModel;

        public FileViewModel FileViewModel => ViewModel?.FileViewModel;

        public IFileOperation FileOperation => this.GetService<IFileOperation>();

        public IClipboard Clipboard => this.GetService<IClipboard>();

        public ExplorerItem WorkFolderExplorerItem { get; private set; }

        private readonly CompositeDisposable disposables = new();

        public FolderPage()
        {
            InitializeComponent();
            // A favourite's double click, also where its item took the taps (the list's own event did not always come).
            FavoritesList.AddHandler(DoubleTappedEvent, new Microsoft.UI.Xaml.Input.DoubleTappedEventHandler(OnFavoriteDoubleTapped), true);
            TreeView.Loaded += (_, _) => KeepFreeSpaceUnderTree();
        }

        // Free space under the last row, inside the scrolling (the user, 2026-12-22, 87): a long list filled the pane to
        // its end and left nowhere for a right-click on the folder itself. TreeView passes no Padding to its list, so the
        // list in its template ("ListControl") is given it. The side pane's Files tab makes this page while the pane
        // itself loads (LeftPane.OnTabsLoaded), so the tree is loaded before its first layout and its template is not
        // there yet: it is applied here, and the space was never set without that (E2E FT20, 1 px under the last row).
        private void KeepFreeSpaceUnderTree()
        {
            var list = FindListControl(TreeView);
            var applied = false;
            if (list == null && (applied = TreeView.ApplyTemplate())) list = FindListControl(TreeView);
            if (list != null) list.Padding = new Thickness(list.Padding.Left, list.Padding.Top, list.Padding.Right, 56);
            else
            {
                // Still none: once the tree has been laid out (its template is there by then).
                TreeView.SizeChanged -= KeepFreeSpaceOnceLaidOut;
                TreeView.SizeChanged += KeepFreeSpaceOnceLaidOut;
            }
            Log.Debug($"tree: free space under the rows {(list != null ? "kept" : "not set (no list in the template)")}{(applied ? ", its template applied first" : "")}");
        }

        private void KeepFreeSpaceOnceLaidOut(object sender, SizeChangedEventArgs e)
        {
            TreeView.SizeChanged -= KeepFreeSpaceOnceLaidOut;
            KeepFreeSpaceUnderTree();
        }

        private static ListViewBase FindListControl(DependencyObject root)
        {
            for (var i = 0; i < Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChildrenCount(root); i++)
            {
                var child = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChild(root, i);
                if (child is ListViewBase { Name: "ListControl" } list) return list;
                if (FindListControl(child) is { } found) return found;
            }
            return null;
        }

        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            Log.Debug($"FolderPage.OnLoaded: item={(WorkFolderExplorerItem != null)} vm={(FileViewModel != null)}");
            if (WorkFolderExplorerItem != null || FileViewModel == null)
                return;
            WorkFolderExplorerItem = new ExplorerItem(FileViewModel) { IsExpanded = true };
            if (XamlRoot?.Content is UIElement content)
            {
                var onKey = new Microsoft.UI.Xaml.Input.KeyEventHandler(OnRootKeyDown);
                content.AddHandler(KeyDownEvent, onKey, true);
                disposables.Add(System.Reactive.Disposables.Disposable.Create(() => content.RemoveHandler(KeyDownEvent, onKey)));
            }
            disposables.Add(FileViewModel.WhenPropertyChanged(nameof(FileViewModel.WorkFolder)).Subscribe(_ => UpdateWorkFolder()));
            disposables.Add(FileViewModel.WhenPropertyChanged(nameof(FileViewModel.RemoteRoot)).Subscribe(_ => UpdateWorkFolder()));
            // A remote level listed or failed, a location's state changed: the note under the root made again.
            ExplorerItem.RemoteListed += OnRemoteListed;
            disposables.Add(System.Reactive.Disposables.Disposable.Create(() => ExplorerItem.RemoteListed -= OnRemoteListed));
            RemoteTreeActions.FixConnection ??= (item, session) => _ = FixConnectionAsync(item, session);
            var locations = Typedown.Core.Services.RemoteLocations.Shared;
            locations.Changed += OnRemoteLocationsChanged;
            disposables.Add(System.Reactive.Disposables.Disposable.Create(() => locations.Changed -= OnRemoteLocationsChanged));
            // The window back in front: the open remote levels listed over two minutes ago are listed again (no timer).
            if (this.GetService<IWindowService>() is { } windows)
                disposables.Add(windows.WindowIsActivedChanged.Subscribe(handle =>
                {
                    if (handle != 0 && handle == windows.GetWindow(this) && Visibility == Visibility.Visible) DispatcherQueue?.TryEnqueueSafe(() => WorkFolderExplorerItem?.RefreshRemote(staleOnly: true));
                }));
            disposables.Add(FileViewModel.WhenPropertyChanged(nameof(FileViewModel.FilePath)).Subscribe(_ =>
            {
                UpdateWorkFolder();
                UpdateSelectedItem(WorkFolderExplorerItem);
                RevealActiveFile();
            }));
            // A real (non-preview) open of a file outside the current root moves the tree there; previews never
            // move it, so browsing the tree with single clicks cannot lose the folder.
            // Capture the instance: by the time Unloaded runs the DataContext (and so FileViewModel) is already null.
            var fileViewModel = FileViewModel;
            fileViewModel.FileOpened += OnFileOpened;
            disposables.Add(System.Reactive.Disposables.Disposable.Create(() => fileViewModel.FileOpened -= OnFileOpened));
            // The favourites are every window's: a change in another window is shown here on this window's thread.
            var favorites = Typedown.Core.Services.Favorites.Shared;
            favorites.Changed += OnFavoritesChanged;
            disposables.Add(System.Reactive.Disposables.Disposable.Create(() => favorites.Changed -= OnFavoritesChanged));
            RefreshFavorites();
            UpdateWorkFolder();
            Bindings.Update();
            // A folder the search pane found (UIViewModel.RevealInFolderTree): asked for before this page was here
            // (the outline was shown) or while it is.
            var ui = ViewModel.UIViewModel;
            disposables.Add(ui.WhenPropertyChanged(nameof(UIViewModel.FolderRevealPath))
                .StartWith(ui.FolderRevealPath)
                .Subscribe(_ =>
                {
                    var path = ui.TakeFolderRevealPath();
                    if (!string.IsNullOrEmpty(path)) RevealFolder(path);
                }));
            // The document shown, asked for by its tab's Show in Side Bar (UIViewModel.RevealActiveFileInFolderTree).
            disposables.Add(ui.WhenPropertyChanged(nameof(UIViewModel.FolderRevealActiveFile))
                .StartWith(ui.FolderRevealActiveFile)
                .Subscribe(_ =>
                {
                    if (ui.TakeFolderRevealActiveFile()) RevealCurrentFile(keepRoot: true);
                }));
        }

        // The folder the tree is currently rooted at. It is sticky: switching tabs or previewing files elsewhere must
        // not yank the tree away (the user could not navigate back). It changes only when a folder is opened explicitly,
        // when there is no root yet, or via the "reveal current file" button.
        private string stickyRoot;

        /// <summary>The tree has a folder to show (a folder or a document opened): without one the side pane folds the block away.</summary>
        public bool HasFolder => !string.IsNullOrEmpty(WorkFolderExplorerItem?.FullPath);

        public event System.Action FolderShownChanged;

        private void UpdateWorkFolder()
        {
            if (WorkFolderExplorerItem == null || FileViewModel == null) return;
            // A remote folder chosen in the root menu: the tree shows it, whatever the tabs do (docs/remote-tree-design.md §1).
            if (!string.IsNullOrEmpty(FileViewModel.RemoteRoot))
            {
                ShowRemoteRoot(FileViewModel.RemoteRoot);
                return;
            }
            if (WorkFolderExplorerItem.IsRemote) ReplaceRoot(new ExplorerItem(FileViewModel) { IsExpanded = true });
            var explicitFolder = FileViewModel.WorkFolderIsExplicit ? FileViewModel.WorkFolder : null;
            // A remote document's working copy is never followed into its cache folder (docs/remote-tree-design.md §1).
            var filePath = Typedown.Core.Services.RemoteLocations.IsWorkingCopy(FileViewModel.FilePath) ? null : FileViewModel.FilePath;
            string workFolder;
            if (!string.IsNullOrEmpty(explicitFolder))
                workFolder = explicitFolder;
            // The tree follows the document in front of you whenever that document is somewhere else. Deciding
            // it here rather than in a handler means it does not matter what triggered the update: a page that
            // was on the outline while the tabs were switched, or one rebuilt since, lands on the same answer.
            else if (!string.IsNullOrEmpty(filePath) && (string.IsNullOrEmpty(stickyRoot) || !IsInsideFolder(filePath, stickyRoot)))
                workFolder = Path.GetDirectoryName(filePath);
            else if (!string.IsNullOrEmpty(stickyRoot))
                workFolder = stickyRoot;
            else
                workFolder = FileViewModel.WorkFolder;
            if (!string.IsNullOrEmpty(workFolder))
                stickyRoot = workFolder;
            Log.Debug($"FolderPage.UpdateWorkFolder: WorkFolder='{FileViewModel.WorkFolder}' FilePath='{FileViewModel.FilePath}' -> '{workFolder}'");
            WorkFolderExplorerItem.FullPath = workFolder;
            WorkFolderExplorerItem.IsExpanded = true;
            FileViewModel.FolderTreeRoot = workFolder; // the search starts where the tree is
            FolderShownChanged?.Invoke();
        }

        private void OnFileOpened(string path, bool preview)
        {
            if (preview || FileViewModel == null || FileViewModel.WorkFolderIsExplicit || string.IsNullOrEmpty(path)) return;
            UpdateWorkFolder();
            UpdateSelectedItem(WorkFolderExplorerItem);
            RevealActiveFile();
        }

        private void OnRevealCurrentFileClick(object sender, RoutedEventArgs e) => RevealCurrentFile();

        // The tree moved to the current file's folder, and the file found in it: brought into view, selected and given
        // the keyboard (the button). A tab's Show in Side Bar keeps the root when the file is under it, as a reader
        // asking where the file is in the folder they work in expects (the user's list, 53, 2026-12-03: it did not
        // scroll to the file or highlight it).
        private async void RevealCurrentFile(bool keepRoot = false)
        {
            try
            {
                var path = FileViewModel?.ShownPath;
                if (string.IsNullOrEmpty(path)) return;
                var root = WorkFolderExplorerItem?.FullPath;
                if (RemotePaths.IsRemote(path))
                {
                    // A remote document: its location's folder it is in, unless the tree shows a folder it is under already.
                    if (!keepRoot || !IsInsideFolder(path, root)) SetRemoteRoot(RemotePaths.Make(RemotePaths.LocationOf(path), RemotePaths.ParentOf(RemotePaths.RelativeOf(path))));
                    var row = await RevealRemotePath(path);
                    Log.Debug($"FolderPage.RevealCurrentFile: remote '{path}' {(row == null ? "not found" : "shown")}");
                    if (row == null) return;
                    UpdateSelectedItem(WorkFolderExplorerItem);
                    await ShowRow(row, "RevealCurrentFile");
                    return;
                }
                if (!keepRoot || string.IsNullOrEmpty(root) || !IsInsideFolder(path, root))
                {
                    var folder = Path.GetDirectoryName(path);
                    // A folder that was opened wins over the sticky root, so the button moves it as "Set as root" would;
                    // only setting the sticky root left the tree where it was.
                    if (FileViewModel.WorkFolderIsExplicit)
                    {
                        if (!await SetRootAsync(folder)) return;
                    }
                    else
                    {
                        stickyRoot = folder;
                        UpdateWorkFolder();
                    }
                }
                var item = await RevealPath(path);
                Log.Debug($"FolderPage.RevealCurrentFile: '{path}' {(item == null ? "not under the root" : "shown")}");
                if (item == null) return;
                UpdateSelectedItem(WorkFolderExplorerItem);
                await ShowRow(item, "RevealCurrentFile");
            }
            catch (Exception ex)
            {
                Log.Debug($"FolderPage.RevealCurrentFile: {ex.Message}");
            }
        }

        // ---- the root: up, the folders above, favourite and recent folders, Open folder ----

        /// <summary>The folder has one above it (the up arrow is enabled).</summary>
        public static bool HasParent(string path) => RemotePaths.IsRemote(path)
            ? RemotePaths.ParentOf(RemotePaths.RelativeOf(path)) != null
            : RecentPaths.Ancestors(path).Count > 0;

        /// <summary>
        /// The tree rooted at <paramref name="folder"/>, chosen as Open folder chooses one (and remembered as a recent
        /// folder). The open tabs are not touched: only the tree moves.
        /// </summary>
        public async System.Threading.Tasks.Task<bool> SetRootAsync(string folder)
        {
            if (FileViewModel == null || string.IsNullOrEmpty(folder)) return false;
            if (!await FileViewModel.OpenFolder(folder)) return false;
            // The work folder may be the same path as before while the tree was following the document: looked at again.
            if (WorkFolderExplorerItem != null)
            {
                UpdateWorkFolder();
                UpdateSelectedItem(WorkFolderExplorerItem);
            }
            return true;
        }

        private async void OnFolderUpClick(object sender, RoutedEventArgs e)
        {
            if (WorkFolderExplorerItem is { IsRemote: true } remote)
            {
                // Up within the location only, as far as its own folder.
                if (RemotePaths.ParentOf(remote.RemotePath) is { } up) SetRemoteRoot(RemotePaths.Make(remote.Remote.Location.Id, up));
                return;
            }
            var parent = RecentPaths.Ancestors(WorkFolderExplorerItem?.FullPath).FirstOrDefault();
            if (parent != null) await SetRootAsync(parent);
        }

        private async void OnSetAsRootClick(object sender, RoutedEventArgs e)
        {
            var item = GetExplorerItemFromMenuFlyoutItem(sender);
            if (item?.Type != ExplorerItem.ExplorerItemType.Folder) return;
            if (item.IsRemote) SetRemoteRoot(item.FullPath);
            else await SetRootAsync(item.FullPath);
        }

        private void OnFolderRootMenuOpening(object sender, object e)
        {
            var menu = (MenuFlyout)sender;
            menu.Items.Clear();
            foreach (var item in RootMenuItems()) menu.Items.Add(item);
        }

        /// <summary>The root's menu, built each time it opens: what is above, what was chosen before, and Open folder.</summary>
        private List<MenuFlyoutItemBase> RootMenuItems()
        {
            var items = new List<MenuFlyoutItemBase>();
            var root = WorkFolderExplorerItem?.FullPath;
            MenuFlyoutItem Entry(string text, string id, string path, string glyph, Action click)
            {
                var item = new MenuFlyoutItem { Text = text, Icon = glyph == null ? RemoteMenuIcon() : new FontIcon { Glyph = glyph } };
                Microsoft.UI.Xaml.Automation.AutomationProperties.SetAutomationId(item, id);
                if (path != null)
                {
                    ToolTipService.SetToolTip(item, path);
                    Microsoft.UI.Xaml.Automation.AutomationProperties.SetHelpText(item, path);
                }
                item.Click += (s, e) => click();
                return item;
            }
            void Section(IEnumerable<string> paths, string idPrefix, string glyph, Func<string, string> text)
            {
                var list = paths.Where(p => !string.IsNullOrEmpty(p) && !RecentPaths.Same(p, root)).Take(10).ToList();
                if (list.Count == 0) return;
                if (items.Count > 0) items.Add(new MenuFlyoutSeparator());
                for (var i = 0; i < list.Count; i++)
                {
                    var path = list[i];
                    // A remote folder among the recent ones: its location's name and path, a cloud, opened as remote.
                    if (RemotePaths.TryParse(path, out var loc, out var rel))
                    {
                        if (Typedown.Core.Services.RemoteLocations.Shared.Get(loc) is not { } where) continue;
                        items.Add(Entry(RemotePaths.Shown(where.Name, rel), idPrefix + i, RemotePaths.Shown(where.Name, rel, " / "), null, () => SetRemoteRoot(path)));
                        continue;
                    }
                    items.Add(Entry(text(path), idPrefix + i, path, glyph, () => _ = SetRootAsync(path)));
                }
            }
            if (WorkFolderExplorerItem is { IsRemote: true } remoteRoot)
            {
                // Up and the folders above within the location (never above its own folder).
                var id = remoteRoot.Remote.Location.Id;
                var above = RemotePaths.Ancestors(remoteRoot.RemotePath);
                if (above.Count > 0)
                {
                    items.Add(Entry(Locale.GetString("FolderPane.Up"), "FolderNav-Up", RemotePaths.Shown(remoteRoot.Remote.Location.Name, above[0]), "\uE74A", () => SetRemoteRoot(RemotePaths.Make(id, above[0]))));
                    for (var i = 0; i < above.Count && i < 10; i++)
                    {
                        var folder = above[i];
                        items.Add(Entry(folder.Length == 0 ? remoteRoot.Remote.Location.Name : RemotePaths.NameOf(folder), "FolderNav-Ancestor-" + i,
                            RemotePaths.Shown(remoteRoot.Remote.Location.Name, folder), "\uE8B7", () => SetRemoteRoot(RemotePaths.Make(id, folder))));
                    }
                }
            }
            var ancestors = WorkFolderExplorerItem?.IsRemote == true ? new List<string>() : RecentPaths.Ancestors(root);
            if (ancestors.Count > 0)
            {
                items.Add(Entry(Locale.GetString("FolderPane.Up"), "FolderNav-Up", ancestors[0], "\uE74A", () => _ = SetRootAsync(ancestors[0])));
                // The folders above, nearest first: a breadcrumb folded into the menu (the pane is too narrow for one).
                Section(ancestors, "FolderNav-Ancestor-", "\uE8B7", RecentPaths.Name);
            }
            Section(FavoriteFolders(), "FolderNav-Favorite-", "\uE734", RecentPaths.Label);
            Section(this.GetService<Typedown.Core.Services.AccessHistory>()?.FolderRecentlyOpened ?? new List<string>(), "FolderNav-Recent-", "\uE81C", RecentPaths.Label);
            // The remote folders, each a root to switch to, and a way to add one (docs/remote-tree-design.md §1).
            if (items.Count > 0) items.Add(new MenuFlyoutSeparator());
            var remotes = Typedown.Core.Services.RemoteLocations.Shared.All;
            for (var i = 0; i < remotes.Count; i++)
            {
                var location = remotes[i];
                var here = WorkFolderExplorerItem is { IsRemote: true } r && r.Remote.Location.Id == location.Id && r.RemotePath.Length == 0;
                var entry = Entry(location.Name, "FolderNav-Remote-" + i, Typedown.Core.Services.RemoteLocations.Describe(location), null,
                    () => SetRemoteRoot(RemotePaths.Make(location.Id, "")));
                if (here) entry.IsEnabled = false;
                // Its own menu (a right-click): taken off the list - the files on the server are not touched.
                var remove = new MenuFlyoutItem { Text = Locale.GetString("RemoteTree.RemoveFromList") ?? "Remove from list" };
                Microsoft.UI.Xaml.Automation.AutomationProperties.SetAutomationId(remove, "FolderNav-RemoteRemove-" + i);
                remove.Click += (_, _) => RemoveRemoteLocation(location);
                var context = new MenuFlyout();
                context.Items.Add(remove);
                entry.ContextFlyout = context;
                items.Add(entry);
            }
            items.Add(Entry((Locale.GetString("RemoteTree.Add") ?? "Add remote folder") + "…", "FolderNav-AddRemote", null, null, () => _ = AddRemoteFolderAsync()));
            if (items.Count > 0) items.Add(new MenuFlyoutSeparator());
            items.Add(Entry(Locale.GetString("OpenFolder") + "…", "FolderNav-OpenFolder", null, "\uE838", () => FileViewModel?.OpenFolderCommand.Execute(null)));
            return items;
        }

        /// <summary>The favourite folders, for the root's menu.</summary>
        private static IEnumerable<string> FavoriteFolders() => Typedown.Core.Services.Favorites.Shared.Items.Where(x => x.Folder).Select(x => x.Path);

        // ---- favourites ----

        public System.Collections.ObjectModel.ObservableCollection<PathItem> FavoriteItems { get; } = new();

        public Visibility FavoritesVisibility { get; private set; } = Visibility.Collapsed;

        public Visibility FavoritesListVisibility { get; private set; } = Visibility.Visible;

        public string FavoritesChevron { get; private set; } = "\uE70D";

        private void OnFavoritesChanged() => DispatcherQueue?.TryEnqueueSafe(RefreshFavorites);

        /// <summary>The favourites group made again from the store; the ones not there are dimmed once that is known.</summary>
        private async void RefreshFavorites()
        {
            try
            {
                var entries = Typedown.Core.Services.Favorites.Shared.Items;
                FavoriteItems.Clear();
                foreach (var entry in entries) FavoriteItems.Add(new PathItem(entry.Path, entry.Folder) { IsFavorite = true });
                FavoritesVisibility = FavoriteItems.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
                UpdateFavoritesExpanded();
                var items = FavoriteItems.ToList();
                var missing = await PathProbe.MissingAsync(items.Select(x => x.Path));
                // A remote favourite is on its server: not looked for on this PC.
                foreach (var item in items) item.Missing = missing.Contains(item.Path) && !RemotePaths.IsRemote(item.Path);
            }
            catch (Exception ex)
            {
                Log.Debug($"favorites pane: {ex.Message}");
            }
        }

        private void UpdateFavoritesExpanded()
        {
            var expanded = ViewModel?.SettingsViewModel?.FavoritesExpanded ?? true;
            FavoritesListVisibility = expanded ? Visibility.Visible : Visibility.Collapsed;
            FavoritesChevron = expanded ? "\uE70D" : "\uE76C";
        }

        private void OnFavoritesHeaderClick(object sender, RoutedEventArgs e)
        {
            if (ViewModel?.SettingsViewModel is { } settings) settings.FavoritesExpanded = !settings.FavoritesExpanded;
            UpdateFavoritesExpanded();
        }

        private async void OnFavoriteClick(object sender, ItemClickEventArgs e)
        {
            if (e.ClickedItem is not PathItem item || FileViewModel == null) return;
            if (item.Folder) { await SetRootAsync(item.Path); return; }
            if (RecentPaths.Same(item.Path, FileViewModel.FilePath)) return;
            // As the tree's single click: the file shown in the preview tab, after the double-click interval - shown at
            // once, it had taken the current tab's place before a double click could ask for a new tab (a reader's report).
            pendingSingleClickOpen?.Cancel();
            var cts = pendingSingleClickOpen = new System.Threading.CancellationTokenSource();
            try
            {
                await Task.Delay((int)Math.Min(Math.Max(PInvoke.GetDoubleClickTime(), 150), 600), cts.Token);
            }
            catch (OperationCanceledException)
            {
                return;
            }
            if (cts.IsCancellationRequested || FileViewModel == null) return;
            await FileViewModel.OpenFile(item.Path, preview: true);
        }

        private async void OnFavoriteDoubleTapped(object sender, Microsoft.UI.Xaml.Input.DoubleTappedRoutedEventArgs e)
        {
            if ((e.OriginalSource as FrameworkElement)?.DataContext is not PathItem item || item.Folder || FileViewModel == null) return;
            e.Handled = true;
            pendingSingleClickOpen?.Cancel();
            // In a tab of its own, as the tree's double click.
            await FileViewModel.OpenFile(item.Path, preview: false);
        }

        // Open and Open in new window, as the tree's menu has them: for a file.
        private void OnFavoriteFlyoutOpening(object sender, object e)
        {
            if (sender is not MenuFlyout flyout) return;
            // Open for both (a folder: the root, as a click on it does); a new window for a file only.
            var file = (flyout.Target?.DataContext as PathItem) is { Folder: false };
            foreach (var entry in flyout.Items)
                if (Microsoft.UI.Xaml.Automation.AutomationProperties.GetAutomationId(entry) is "FavoriteOpenInNewWindowItem")
                    entry.Visibility = file ? Visibility.Visible : Visibility.Collapsed;
        }

        private static Services.FileEntry FavoriteEntryOf(object sender) =>
            (sender as FrameworkElement)?.DataContext is PathItem item ? new Services.FileEntry(item.Path, item.Folder) : null;

        private async void OnFavoriteOpenClick(object sender, RoutedEventArgs e) => await Services.FileEntryActions.Open(FavoriteEntryOf(sender), FileViewModel);

        private void OnFavoriteOpenInNewWindowClick(object sender, RoutedEventArgs e) => Services.FileEntryActions.OpenInNewWindow(FavoriteEntryOf(sender), FileViewModel);

        private void OnFavoriteCopyPathClick(object sender, RoutedEventArgs e) =>
            Services.FileEntryActions.Report(XamlRoot, Services.FileEntryActions.CopyPath(FavoriteEntryOf(sender), Clipboard));

        private void OnRemoveFavoriteClick(object sender, RoutedEventArgs e)
        {
            if ((sender as FrameworkElement)?.DataContext is PathItem item) Typedown.Core.Services.Favorites.Shared.Remove(item.Path);
        }

        private void OnFavoriteLocationClick(object sender, RoutedEventArgs e)
        {
            // What every file menu does with an entry (Services.FileEntryActions).
            if ((sender as FrameworkElement)?.DataContext is PathItem item)
                Services.FileEntryActions.Report(XamlRoot, Services.FileEntryActions.ShowLocation(new Services.FileEntry(item.Path, item.Folder)));
        }

        // The tree's "Add to favourites" / "Remove from favourites", worded for the item the menu is open on.
        private void UpdateFavoriteEntry(object menuFlyout)
        {
            if (menuFlyout is not MenuFlyout flyout) return;
            var item = GetExplorerItemFromMenuFlyout(flyout);
            var entry = flyout.Items.OfType<MenuFlyoutItem>().FirstOrDefault(x => "Favorite".Equals(x.Tag));
            if (entry == null || item == null) return;
            (entry.Text, entry.IsEnabled) = Services.FileEntryActions.FavoriteItem(EntryOf(item));
        }

        private void OnToggleFavoriteClick(object sender, RoutedEventArgs e)
        {
            var item = GetExplorerItemFromMenuFlyoutItem(sender);
            if (item == null || item.IsNotice) return;
            Services.FileEntryActions.ToggleFavorite(EntryOf(item));
        }

        // A row of the tree as every file menu acts on it (Services.FileEntryActions).
        private static Services.FileEntry EntryOf(ExplorerItem item) =>
            item == null ? null : new Services.FileEntry(item.FullPath, item.Type == ExplorerItem.ExplorerItemType.Folder);

        /// <summary>The root's menu as it would open now (the automation test host): each entry's id, text and path.</summary>
        public IReadOnlyList<(string Id, string Text, string Path)> RootMenu() =>
            RootMenuItems().OfType<MenuFlyoutItem>()
                .Select(x => (Microsoft.UI.Xaml.Automation.AutomationProperties.GetAutomationId(x), x.Text, Microsoft.UI.Xaml.Automation.AutomationProperties.GetHelpText(x))).ToList();

        public static Visibility RevealVisibility(string filePath, string root)
        {
            return !string.IsNullOrEmpty(filePath) && !IsInsideFolder(filePath, root ?? "") ? Visibility.Visible : Visibility.Collapsed;
        }

        private static bool IsInsideFolder(string filePath, string folder)
        {
            if (RemotePaths.IsRemote(filePath) || RemotePaths.IsRemote(folder)) return RemotePaths.IsInside(filePath, folder);
            try
            {
                var full = Path.GetFullPath(filePath);
                var root = Path.GetFullPath(folder).TrimEnd('\\', '/') + Path.DirectorySeparatorChar;
                return full.StartsWith(root, StringComparison.OrdinalIgnoreCase);
            }
            catch
            {
                return false;
            }
        }

        public static Visibility IsVisible(string path) => string.IsNullOrEmpty(path) ? Visibility.Collapsed : Visibility.Visible;

        /// <remarks>Whether the folder is there is what its listing found (a folder not there fails it): this is evaluated
        /// on the window's thread each time the rows change, and looked at the disk each time, a share that had gone holding
        /// the window (the audit of 2026-12-23, P20).</remarks>
        public static string GetStatusText(string path, int childCount, Exception exception)
        {
            if (exception is DirectoryNotFoundException) return Locale.GetString("FolderPane.NotFound");
            if (exception != null) return exception.Message;
            if (string.IsNullOrEmpty(path)) return Locale.GetString("FolderPane.NoFolderOpen");
            // A remote level says its own state in its rows (loading, could not list); the note under the root says the rest.
            return childCount == 0 ? Locale.GetString("FolderPane.NoMarkdownFiles") : "";
        }

        /// <summary>
        /// Opens the way down to the document in front of you and selects it. A document in a subfolder of the
        /// root leaves the root where it is — that folder is the workspace — but a collapsed subfolder meant
        /// nothing visibly happened on a tab switch, which read as "the tree did not follow".
        /// </summary>
        private async void RevealActiveFile()
        {
            try
            {
                var path = FileViewModel?.ShownPath;
                var root = WorkFolderExplorerItem?.FullPath;
                if (string.IsNullOrEmpty(path) || string.IsNullOrEmpty(root) || !IsInsideFolder(path, root)) return;
                if (RemotePaths.IsRemote(path)) await RevealRemotePath(path);
                else await RevealPath(path);
                UpdateSelectedItem(WorkFolderExplorerItem);
            }
            catch (Exception ex)
            {
                Log.Debug($"FolderPage.RevealActiveFile: {ex.Message}");
            }
        }

        /// <summary>
        /// A folder the side pane's search found, shown in the tree: the folders down to it opened, it opened too,
        /// selected, brought into view and given the keyboard. The root stays: a folder outside it is left alone.
        /// </summary>
        private async void RevealFolder(string path)
        {
            try
            {
                var item = RemotePaths.IsRemote(path) ? await RevealRemotePath(path) : await RevealPath(path);
                Log.Debug($"FolderPage.RevealFolder: '{path}' {(item == null ? "not under the root" : "shown")}");
                if (item == null) return;
                item.IsExpanded = true;
                await ShowRow(item, "RevealFolder");
            }
            catch (Exception ex)
            {
                Log.Debug($"FolderPage.RevealFolder: {ex.Message}");
            }
        }

        /// <summary>
        /// An item the tree has (its folders opened) brought into view, selected and given the keyboard. Selected through
        /// its row, once the tree has made it: a row the tree makes takes the tree's own selection, and the two-way
        /// binding then wrote false back to an item selected before (FQ01, a test PC: the folder shown open, not selected, the
        /// keyboard elsewhere). Files are put right as their rows load (OnTreeViewItemLoaded); a folder is not, so this
        /// waits for its row and checks it held.
        /// </summary>
        private async System.Threading.Tasks.Task ShowRow(ExplorerItem item, string caller)
        {
            var row = await MakeRow(item);
            var focused = false;
            for (var attempt = 0; attempt < 60; attempt++)
            {
                if (row == null && TreeView.ContainerFromItem(item) is muxc.TreeViewItem made) row = made;
                if (row != null)
                {
                    if (attempt == 0 || !row.IsSelected) row.StartBringIntoView();
                    if (!row.IsSelected) row.IsSelected = true;
                    focused = FocusManager.GetFocusedElement(XamlRoot) == row || row.Focus(FocusState.Programmatic) && FocusManager.GetFocusedElement(XamlRoot) == row;
                    if (row.IsSelected && item.IsSelected && focused) break;
                }
                await System.Threading.Tasks.Task.Delay(50);
            }
            Log.Debug($"FolderPage.{caller}: row {(row == null ? "never made" : "made")}, selected {row?.IsSelected == true && item.IsSelected}, focused {focused}");
        }

        /// <summary>
        /// The item's row, made by scrolling the tree to it. The tree is a list underneath that makes rows only near what
        /// is shown, so a file far below the view had no row to bring into view or select (the user's list, 53,
        /// 2026-12-03); and a folder's own nodes are made only once its row was. So the list is scrolled to each folder
        /// on the way down, opened, then to the item.
        /// </summary>
        private async System.Threading.Tasks.Task<muxc.TreeViewItem> MakeRow(ExplorerItem item)
        {
            var chain = new List<ExplorerItem>();
            if (!PathTo(WorkFolderExplorerItem, item, chain)) return null;
            var scroller = FindList(TreeView);
            var nodes = TreeView.RootNodes;
            muxc.TreeViewItem row = null;
            foreach (var step in chain)
            {
                muxc.TreeViewNode node = null;
                for (var attempt = 0; attempt < 40 && (node = nodes.FirstOrDefault(n => ReferenceEquals(n.Content, step))) == null; attempt++)
                    await System.Threading.Tasks.Task.Delay(50);
                if (node == null) return null;
                row = null;
                for (var attempt = 0; attempt < 40; attempt++)
                {
                    if ((row = TreeView.ContainerFromNode(node) as muxc.TreeViewItem) != null) break;
                    // Guarded: the list may not hold the node yet (its folder just opened).
                    try { scroller?.ScrollIntoView(node); }
                    catch (ArgumentException) { }
                    await System.Threading.Tasks.Task.Delay(50);
                }
                if (step != item) node.IsExpanded = true;
                nodes = node.Children;
            }
            return row;
        }

        // The items from below the root down to the item.
        private static bool PathTo(ExplorerItem from, ExplorerItem item, List<ExplorerItem> chain)
        {
            foreach (var child in from?.Children ?? Enumerable.Empty<ExplorerItem>())
            {
                chain.Add(child);
                if (child == item || PathTo(child, item, chain)) return true;
                chain.RemoveAt(chain.Count - 1);
            }
            return false;
        }

        private ListView treeList;

        // The TreeView shows its flattened nodes in a ListView of its own; that is what can scroll a row into view (as TocPage).
        private ListView FindList(DependencyObject root)
        {
            if (treeList != null) return treeList;
            for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
            {
                var child = VisualTreeHelper.GetChild(root, i);
                if (child is ListView found) return treeList = found;
                if (FindList(child) is ListView deeper) return deeper;
            }
            return null;
        }

        /// <summary>The folders from the root down to <paramref name="path"/> opened; its item, or null when it is not under the root.</summary>
        private async System.Threading.Tasks.Task<ExplorerItem> RevealPath(string path)
        {
            var root = WorkFolderExplorerItem?.FullPath;
            if (string.IsNullOrEmpty(path) || string.IsNullOrEmpty(root) || !IsInsideFolder(path, root)) return null;
            var rootFull = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            var relative = Path.GetFullPath(path).Substring(rootFull.Length).TrimStart(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            var item = WorkFolderExplorerItem;
            var current = rootFull;
            foreach (var segment in relative.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar))
            {
                if (item == null) return null;
                item.IsExpanded = true;
                current = Path.Combine(current, segment);
                item = await FindChild(item, current);
            }
            return item;
        }

        /// <summary>A folder is enumerated in the background, so the child may take a moment to appear.</summary>
        private static async System.Threading.Tasks.Task<ExplorerItem> FindChild(ExplorerItem parent, string fullPath)
        {
            for (var attempt = 0; attempt < 20; attempt++)
            {
                var found = parent.Children.FirstOrDefault(x => string.Equals(x.FullPath, fullPath, StringComparison.OrdinalIgnoreCase));
                if (found != null) return found;
                await System.Threading.Tasks.Task.Delay(100);
            }
            return null;
        }

        private void UpdateSelectedItem(ExplorerItem item)
        {
            if (item == null || FileViewModel == null)
                return;
            // Files only: a folder's row was never bound to this, and a folder clicked stays as the tree selected it.
            if (item.Type == ExplorerItem.ExplorerItemType.File)
                item.IsSelected = FileViewModel.ShownPath == item.FullPath;
            foreach (var next in item.Children)
                UpdateSelectedItem(next);
        }

        private void OnUnloaded(object sender, RoutedEventArgs e)
        {
            pendingSingleClickOpen?.Cancel();
            disposables.Clear();
            WorkFolderExplorerItem?.Dispose();
            WorkFolderExplorerItem = null;
            // Keep the XAML bindings, templates and flyouts for the next load.
        }

        // The menu shows a folder's entries or a file's, by the row it opens on.
        private void OnItemContextFlyoutOpening(object sender, object e)
        {
            var flyout = sender as MenuFlyout;
            var item = (flyout?.Target as FrameworkElement)?.DataContext as ExplorerItem ?? GetExplorerItemFromMenuFlyout(sender);
            if (flyout == null || item == null) return;
            // What the menu of several chosen files hid last time is back.
            foreach (var hidden in hiddenForSelection) hidden.Visibility = Visibility.Visible;
            hiddenForSelection.Clear();
            // Several files chosen (Ctrl or Shift and a click) and the menu opened on one of them: what can be done with all
            // of them (EditionHooks.AddSelectionMenuItems), and nothing of one file's own. On any other row the choice ends.
            var chosen = MarkedFiles();
            if (item.IsMarked && chosen.Count >= 2 && EditionHooks.SelectionMenuItems(ViewModel, chosen) is { Count: > 0 } forAll)
            {
                foreach (var old in editionFolderItems) flyout.Items.Remove(old);
                editionFolderItems.Clear();
                foreach (var entry in flyout.Items.Where(x => x.Visibility == Visibility.Visible).ToList())
                {
                    entry.Visibility = Visibility.Collapsed;
                    hiddenForSelection.Add(entry);
                }
                foreach (var entry in forAll) { entry.DataContext = item; flyout.Items.Add(entry); editionFolderItems.Add(entry); }
                return;
            }
            if (!item.IsMarked) ClearMarks();
            foreach (var old in remoteItems) flyout.Items.Remove(old);
            remoteItems.Clear();
            if (item.IsRemote || item.IsNotice)
            {
                // A remote row: what works on it so far - a folder made the root, listed again; the address copied.
                foreach (var old in editionFolderItems) flyout.Items.Remove(old);
                editionFolderItems.Clear();
                foreach (var entry in flyout.Items)
                {
                    var id = Microsoft.UI.Xaml.Automation.AutomationProperties.GetAutomationId(entry);
                    entry.Visibility = item.IsRemote && (item.Type == ExplorerItem.ExplorerItemType.Folder
                        ? id is "FolderSetAsRoot" or "TreeNewFileItem" or "TreeNewFolderItem" or "TreeRenameItem" or "TreeDeleteItem"
                        : id is "TreeOpenItem" or "TreeRenameItem" or "TreeDeleteItem")
                        ? Visibility.Visible : Visibility.Collapsed;
                }
                if (!item.IsRemote) { flyout.Hide(); return; }
                if (item.Type == ExplorerItem.ExplorerItemType.Folder)
                    AddRemoteItem(flyout, item, Locale.GetString("RemoteTree.Refresh") ?? "Refresh", "TreeRemoteRefreshItem", () => item.RefreshRemote());
                AddRemoteItem(flyout, item, Locale.GetString("RemoteTree.CopyAddress") ?? "Copy remote address", "TreeRemoteCopyAddressItem", () => CopyRemoteAddress(item));
                if (item.Type == ExplorerItem.ExplorerItemType.File)
                    AddRemoteItem(flyout, item, (Locale.GetString("RemoteTree.DownloadCopy") ?? "Download a copy") + "…", "TreeRemoteDownloadItem", () => _ = RemoteDownloadCopy(item));
                return;
            }
            foreach (var entry in flyout.Items) if (entry.Tag is not ("Folder" or "File")) entry.Visibility = Visibility.Visible;
            var kind = item.Type == ExplorerItem.ExplorerItemType.Folder ? "Folder" : "File";
            foreach (var entry in flyout.Items)
                if (entry.Tag is "Folder" or "File")
                    entry.Visibility = (string)entry.Tag == kind ? Visibility.Visible : Visibility.Collapsed;
            // An edition's entries for this folder (EditionHooks.AddFolderMenuItems), made afresh each time: the menu is
            // one for every row, and the last folder's entries are taken out first.
            foreach (var old in editionFolderItems) flyout.Items.Remove(old);
            editionFolderItems.Clear();
            if (item.IsNotice) return;
            if (kind == "File")
            {
                // A file's: an edition's entries for this document (EditionHooks.AddDocumentMenuItems), at the end.
                var entries = EditionHooks.DocumentMenuItems(ViewModel, new EditionHooks.DocumentMenuTarget(item.FullPath, null));
                if (entries.Count == 0) return;
                var separator = new MenuFlyoutSeparator();
                flyout.Items.Add(separator);
                editionFolderItems.Add(separator);
                foreach (var entry in entries) { entry.DataContext = item; flyout.Items.Add(entry); editionFolderItems.Add(entry); }
                return;
            }
            var after = flyout.Items.ToList().FindIndex(x => Microsoft.UI.Xaml.Automation.AutomationProperties.GetAutomationId(x) == "TreeNewFolderItem");
            var at = after < 0 ? flyout.Items.Count : after + 1;
            foreach (var entry in EditionHooks.FolderMenuItems(ViewModel, item.FullPath))
            {
                // The entries see the row the menu is on as the menu's own do (GetExplorerItemFromMenuFlyout).
                entry.DataContext = item;
                flyout.Items.Insert(at++, entry);
                editionFolderItems.Add(entry);
            }
        }

        private readonly List<MenuFlyoutItemBase> editionFolderItems = new();
        private readonly List<MenuFlyoutItemBase> remoteItems = new();

        private void AddRemoteItem(MenuFlyout flyout, ExplorerItem item, string text, string id, Action click)
        {
            var entry = new MenuFlyoutItem { Text = text, DataContext = item };
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetAutomationId(entry, id);
            entry.Click += (_, _) => click();
            flyout.Items.Add(entry);
            remoteItems.Add(entry);
        }
        private readonly List<MenuFlyoutItemBase> hiddenForSelection = new();

        // ---- several files chosen: Ctrl and a click adds or takes out one, Shift and a click takes the rows from the last
        // one clicked to this one. Files only. A plain click opens as always and ends the choice.
        private readonly List<ExplorerItem> marked = new();
        private ExplorerItem markAnchor;
        private static Brush markBrush;
        private static readonly Brush noMarkBrush = new SolidColorBrush(Microsoft.UI.Colors.Transparent);

        internal static Brush MarkBrush(bool marked)
        {
            if (!marked) return noMarkBrush;
            if (markBrush == null)
            {
                var accent = Application.Current.Resources.TryGetValue("SystemAccentColor", out var value) && value is global::Windows.UI.Color color
                    ? color : Microsoft.UI.Colors.DodgerBlue;
                markBrush = new SolidColorBrush(global::Windows.UI.Color.FromArgb(0x55, accent.R, accent.G, accent.B));
            }
            return markBrush;
        }

        internal static string MarkStatus(bool marked) => marked ? "marked" : "";

        /// <summary>The chosen files' paths, in the tree's order.</summary>
        internal IReadOnlyList<string> MarkedFiles()
        {
            marked.RemoveAll(m => !m.IsMarked);
            if (marked.Count == 0 || WorkFolderExplorerItem == null) return Array.Empty<string>();
            var rows = VisibleFiles(WorkFolderExplorerItem).ToList();
            return marked.Where(m => rows.Contains(m)).OrderBy(m => rows.IndexOf(m)).Select(m => m.FullPath).ToList();
        }

        private void ClearMarks()
        {
            foreach (var item in marked) item.IsMarked = false;
            marked.Clear();
            markAnchor = null;
        }

        private void SetMark(ExplorerItem item, bool on)
        {
            item.IsMarked = on;
            if (on) { if (!marked.Contains(item)) marked.Add(item); }
            else marked.Remove(item);
        }

        private void MarkByClick(ExplorerItem item, bool range)
        {
            if (range && markAnchor != null && WorkFolderExplorerItem != null)
            {
                var rows = VisibleFiles(WorkFolderExplorerItem).ToList();
                int from = rows.IndexOf(markAnchor), to = rows.IndexOf(item);
                if (from >= 0 && to >= 0)
                {
                    var anchor = markAnchor;
                    ClearMarks();
                    markAnchor = anchor;
                    foreach (var row in rows.Skip(Math.Min(from, to)).Take(Math.Abs(from - to) + 1)) SetMark(row, true);
                    return;
                }
            }
            SetMark(item, !item.IsMarked);
            markAnchor = item;
        }

        // The file rows as the tree shows them, top to bottom: those of open folders only.
        private static IEnumerable<ExplorerItem> VisibleFiles(ExplorerItem folder)
        {
            foreach (var child in folder.Children.ToList())
            {
                if (child.Type == ExplorerItem.ExplorerItemType.File) { if (!child.IsNotice) yield return child; }
                else if (child.IsExpanded) foreach (var inner in VisibleFiles(child)) yield return inner;
            }
        }

        private void OnItemContextFlyoutOpened(object sender, object e)
        {
            SetItemFocusState(sender, true);
            UpdateFavoriteEntry(sender);
        }

        private void OnItemContextFlyoutClosed(object sender, object e)
        {
            SetItemFocusState(sender, false);
        }

        // The row the menu is open on, outlined while it is. Every row's outline taken off first, not only the row the menu
        // says it is on now: the menu is one for every row - opened on another before this one closed, the first kept its
        // outline - and the tree hands a row's box to another file as it scrolls or refreshes, so an outline left on one
        // turned up around files and folders nobody had right-clicked (the user, 2026-11-15: "clicking between files").
        private void SetItemFocusState(object menuFlyout, bool isFocus)
        {
            var cleared = ClearOutlines();
            var container = isFocus ? GetContainerFromMenuFlyout(menuFlyout) : null;
            if (container != null)
                container.BorderBrush = Resources["FocusStrokeColorOuterBrush"] as Brush;
            if (cleared > (isFocus ? 0 : 1) || container != null)
                Log.Debug($"tree: menu outline {(container != null ? "on " + (container.DataContext as ExplorerItem)?.Name : "off")}; {cleared} row(s) cleared");
        }

        // Every row on screen without the menu's outline; how many had one.
        private int ClearOutlines()
        {
            var focus = Resources["FocusStrokeColorOuterBrush"] as Brush;
            var normal = Resources["NormalStrokeColorOuterBrush"] as Brush;
            var cleared = 0;
            foreach (var row in Rows())
                if (row.BorderBrush == focus) { row.BorderBrush = normal; cleared++; }
            return cleared;
        }

        private IEnumerable<muxc.TreeViewItem> Rows()
        {
            var stack = new Stack<DependencyObject>();
            if (TreeView != null) stack.Push(TreeView);
            while (stack.Count > 0)
            {
                var node = stack.Pop();
                if (node is muxc.TreeViewItem row) yield return row;
                for (var i = VisualTreeHelper.GetChildrenCount(node) - 1; i >= 0; i--) stack.Push(VisualTreeHelper.GetChild(node, i));
            }
        }

        /// <summary>The rows outlined as a menu's now (the automation test host): their names.</summary>
        public IReadOnlyList<string> OutlinedRows()
        {
            var focus = Resources["FocusStrokeColorOuterBrush"] as Brush;
            return Rows().Where(r => r.BorderBrush == focus).Select(r => (r.DataContext as ExplorerItem)?.Name ?? "?").ToList();
        }

        private muxc.TreeViewItem GetContainerFromMenuFlyout(object menuFlyout)
        {
            var item = GetExplorerItemFromMenuFlyout(menuFlyout);
            return TreeView.ContainerFromItem(item) as muxc.TreeViewItem;
        }

        private ExplorerItem GetExplorerItemFromMenuFlyout(object menuFlyout)
        {
            var flyout = menuFlyout as MenuFlyout;
            return flyout.Items[0].DataContext as ExplorerItem;
        }

        private ExplorerItem GetExplorerItemFromMenuFlyoutItem(object menuFlyoutItem)
        {
            // The buttons beside the folder's name (Tag "Root", 87): the folder shown.
            if (menuFlyoutItem is Button { Tag: "Root" }) return WorkFolderExplorerItem;
            return (menuFlyoutItem as MenuFlyoutItem).DataContext as ExplorerItem;
        }

        private ExplorerItem GetExplorerItemFromTreeViewItem(object menuFlyoutItem)
        {
            return (menuFlyoutItem as muxc.TreeViewItem).DataContext as ExplorerItem;
        }

        private async void OnNewFileClick(object sender, RoutedEventArgs e)
        {
            var item = GetExplorerItemFromMenuFlyoutItem(sender);
            if (item?.IsRemote == true) { await RemoteNewFile(item); return; }
            try
            {
                var filename = "Untitled";
                var extension = ".md";
                var fullname = filename + extension;
                if (FileOperation.IsFilenameValid(item.FullPath, fullname))
                {
                    File.Create(Path.Combine(item.FullPath, fullname)).Close();
                }
                else
                {
                    var flag = true;
                    for (var i = 2; i < 10000; i++)
                    {
                        fullname = $"{filename} ({i}){extension}";
                        if (FileOperation.IsFilenameValid(item.FullPath, fullname))
                        {
                            File.Create(Path.Combine(item.FullPath, fullname)).Close();
                            flag = false;
                            break;
                        }
                    }
                    if (flag)
                    {
                        return;
                    }
                }
                await Task.Yield();
                item.IsExpanded = true;
                await RenameMadeRow(item, Path.Combine(item.FullPath, fullname));
            }
            catch (Exception ex)
            {
                await AppContentDialog.Create(Locale.GetDialogString("CreateDocErrorTitle"), ex.Message, Locale.GetDialogString("Ok")).ShowAsync(XamlRoot);
            }
        }

        private async void OnNewFolderClick(object sender, RoutedEventArgs e)
        {
            var item = GetExplorerItemFromMenuFlyoutItem(sender);
            if (item?.IsRemote == true) { await RemoteNewFolder(item); return; }
            try
            {
                var foldername = "New Folder";
                var fullname = foldername;
                if (FileOperation.IsFilenameValid(item.FullPath, fullname))
                {
                    Directory.CreateDirectory(Path.Combine(item.FullPath, fullname));
                }
                else
                {
                    var flag = true;
                    for (var i = 2; i < 10000; i++)
                    {
                        fullname = $"{foldername} ({i})";
                        if (FileOperation.IsFilenameValid(item.FullPath, fullname))
                        {
                            try
                            {
                                Directory.CreateDirectory(Path.Combine(item.FullPath, fullname));
                            }
                            catch
                            {
                                return;
                            }
                            flag = false;
                            break;
                        }
                    }
                    if (flag)
                    {
                        return;
                    }
                }
                await Task.Yield();
                item.IsExpanded = true;
                await RenameMadeRow(item, Path.Combine(item.FullPath, fullname));
            }
            catch (Exception ex)
            {
                await AppContentDialog.Create(Locale.GetDialogString("CreateFolderErrorTitle"), ex.Message, Locale.GetDialogString("Ok")).ShowAsync(ViewModel.XamlRoot);
            }
        }

        private void OnOpenFileLocationClick(object sender, RoutedEventArgs e)
        {
            var item = GetExplorerItemFromMenuFlyoutItem(sender);
            Services.FileEntryActions.Report(XamlRoot, Services.FileEntryActions.ShowLocation(EntryOf(item)));
        }

        // A file operation that fails (a file gone, the clipboard held by another program) says why, rather than ending
        // the app (an exception out of a click handler) or doing nothing.
        private async void Try(string what, Func<System.Threading.Tasks.Task> action)
        {
            try
            {
                await action();
            }
            catch (Exception ex)
            {
                Log.Debug($"folder pane: {what} failed: {ex}");
                try { await AppContentDialog.Create(Locale.GetString("Error"), ex.Message, Locale.GetString("Ok")).ShowAsync(XamlRoot); } catch { }
            }
        }

        private void OnCutClick(object sender, RoutedEventArgs e)
        {
            var item = GetExplorerItemFromMenuFlyoutItem(sender);
            Try("cut", () => FileOperation.CutToClipboardAsync(new StringCollection() { item?.FullPath }));
        }

        private void OnCopyClick(object sender, RoutedEventArgs e)
        {
            var item = GetExplorerItemFromMenuFlyoutItem(sender);
            Try("copy", () => FileOperation.CopyToClipboardAsync(new StringCollection() { item?.FullPath }));
        }

        private void OnPasteClick(object sender, RoutedEventArgs e)
        {
            var item = GetExplorerItemFromMenuFlyoutItem(sender);
            Try("paste", () => FileOperation.PasteFromClipboardAsync(item?.FullPath));
        }

        private void OnCopyAsPathClick(object sender, RoutedEventArgs e)
        {
            var item = GetExplorerItemFromMenuFlyoutItem(sender);
            Services.FileEntryActions.Report(XamlRoot, Services.FileEntryActions.CopyPath(EntryOf(item), this.GetService<Interfaces.IClipboard>()));
        }

        private void OnRenameClick(object sender, RoutedEventArgs e)
        {
            var item = GetExplorerItemFromMenuFlyoutItem(sender);
            RenameFile(item);
        }

        private void OnDeleteClick(object sender, RoutedEventArgs e)
        {
            var item = GetExplorerItemFromMenuFlyoutItem(sender);
            if (item?.FullPath == null) return;
            if (item.IsRemote) { _ = RemoteDelete(item); return; }
            // Off the window's thread, a question of Windows' (too large for the Recycle Bin) in front of the window (B11).
            Try("delete", async () =>
            {
                var deleted = await FileOperation.DeleteAsync(new StringCollection() { item.FullPath });
                // Its folder read again: the row was left to the folder's watcher, and an open document's stayed (FN03).
                var parent = WorkFolderExplorerItem?.Find(Path.GetDirectoryName(item.FullPath));
                Log.Debug($"tree: deleted {item.Name}: {(deleted ? "done" : "not done")}; its folder {(parent != null ? "read again" : "not shown")}");
                parent?.Refresh();
            });
        }

        /// <summary>
        /// The row of a file or folder just made in <paramref name="folder"/> (<paramref name="fullPath"/>, its row's
        /// FullPath): once listed, brought into view and its name to type. Waited for, up to 10 s: a folder's watcher
        /// gathers its events for 150 ms and looks at them off the window's thread, so the row looked for once 100 ms after
        /// the file was made was not there yet - no name to type, and the Enter meant for it pressed the button again,
        /// making another (E2E FT20). In a long folder it went in among the others unseen (the user, 2026-12-22): a row out
        /// of view has no container yet (the list makes rows near what is shown: RT29, Untitled.md after 60 files), and
        /// MakeRow scrolls the list to it.
        /// </summary>
        private async Task RenameMadeRow(ExplorerItem folder, string fullPath)
        {
            ExplorerItem row = null;
            for (var wait = 0; wait < 100 && (row = folder.Children.FirstOrDefault(c => c.FullPath == fullPath)) == null; wait++) await Task.Delay(100);
            if (row == null) { Log.Debug($"tree: {fullPath} made, its row not shown"); return; }
            if (await MakeRow(row) is { } shown) shown.StartBringIntoView();
            else Log.Debug($"tree: {fullPath} made, its row not made");
            await Task.Delay(100);
            RenameFile(row);
        }

        private async void RenameFile(ExplorerItem item)
        {
            if (item == null || TreeView.ContainerFromItem(item) is not muxc.TreeViewItem treeViewItem)
                return;
            var container = treeViewItem.FindName("TextBoxContainer") as ContentPresenter;
            var textblock = treeViewItem.FindName("NameTextBlock") as TextBlock;
            var textBox = new TextBox()
            {
                Style = Resources["RenameTextBoxStyle"] as Style,
                Text = item.IsRemote ? item.Name : Path.GetFileName(item.FullPath),
            };
            var source = new TaskCompletionSource<string>();
            container.Content = textBox;
            textBox.Loaded += (s, e) =>
            {
                textblock.Visibility = Visibility.Collapsed;
                textBox.Focus(FocusState.Programmatic);
                if (item.Type == ExplorerItem.ExplorerItemType.Folder || !textBox.Text.Contains(".")) textBox.SelectAll();
                else textBox.Select(0, textBox.Text.LastIndexOf("."));
            };
            textBox.LostFocus += (s, e) =>
            {
                if (!source.Task.IsCompleted) source.SetResult(textBox.Text);
                container.Content = null;
            };
            textBox.KeyDown += (s, e) =>
            {
                if (e.Key == Windows.System.VirtualKey.Enter)
                {
                    if (!source.Task.IsCompleted) source.SetResult(textBox.Text);
                    container.Content = null;
                }
            };
            await source.Task;
            textblock.Visibility = Visibility.Visible;
            // A remote row: renamed on its server (never over one there), in the background.
            if (item.IsRemote)
            {
                if (source.Task.Result != item.Name) await RemoteRename(item, source.Task.Result); // ui-wait-ok: awaited just before
                return;
            }
            if (source.Task.Result != Path.GetFileName(item.FullPath)) // ui-wait-ok: awaited just before
            {
                Try("rename", () =>
                {
                    var oldPath = item.FullPath;
                    var newPath = Path.Combine(Path.GetDirectoryName(oldPath), source.Task.Result); // ui-wait-ok: awaited just before
                    if (oldPath == ViewModel.FileViewModel.FilePath)
                        ViewModel.FileViewModel.RenameFile(newPath);
                    else if (FileOperation.Rename(oldPath, newPath))
                    {
                        // Renamed here: a favourite of it (or inside a folder renamed) follows.
                        Typedown.Core.Services.Favorites.Shared.Rename(oldPath, newPath);
                        EditionHooks.ReportPathRenamed(oldPath, newPath);
                    }
                    return System.Threading.Tasks.Task.CompletedTask;
                });
                _ = DispatcherQueue.RunIdleAsync(() => UpdateSelectedItem(WorkFolderExplorerItem));
            }
        }

        internal static string GlyphOf(ExplorerItem.ExplorerItemType type) =>
            type == ExplorerItem.ExplorerItemType.Folder ? "\uF12B" : "\uE8A5";

        // A notice row's own icon (loading, a warning, more), else the kind's.
        internal static string GlyphOf(ExplorerItem.ExplorerItemType type, string noticeGlyph) => noticeGlyph ?? GlyphOf(type);

        internal static void OnTreeViewItemLoaded(object sender, RoutedEventArgs e)
        {
            if (sender is not muxc.TreeViewItem item || !item.IsLoaded || VisualTreeHelper.GetChild(item, 0) is not UIElement grid || item.GetAncestor<FolderPage>() is not FolderPage page)
                return;
            var treeViewItemPointerPressedEventHandler = new PointerEventHandler(page.OnTreeViewItemPointerPressed);
            var treeViewItemPointerReleasedEventHandler = new PointerEventHandler(page.OnTreeViewItemPointerReleased);
            grid.AddHandler(PointerPressedEvent, treeViewItemPointerPressedEventHandler, true);
            item.AddHandler(PointerReleasedEvent, treeViewItemPointerReleasedEventHandler, true);
            var treeViewItemDoubleTappedEventHandler = new Microsoft.UI.Xaml.Input.DoubleTappedEventHandler(page.OnTreeViewItemDoubleTapped);
            item.AddHandler(DoubleTappedEvent, treeViewItemDoubleTappedEventHandler, true);
            if (item.DataContext is ExplorerItem explorerItem)
                page.UpdateSelectedItem(explorerItem);

            item.Unloaded += OnTreeViewItemUnloaded;
            void OnTreeViewItemUnloaded(object sender, RoutedEventArgs e)
            {
                item.Unloaded -= OnTreeViewItemUnloaded;
                var page = item.GetAncestor<FolderPage>();
                grid.RemoveHandler(PointerPressedEvent, treeViewItemPointerPressedEventHandler);
                item.RemoveHandler(PointerReleasedEvent, treeViewItemPointerReleasedEventHandler);
                item.RemoveHandler(DoubleTappedEvent, treeViewItemDoubleTappedEventHandler);
            }
        }

        private void OnTreeViewItemPointerPressed(object sender, Microsoft.UI.Xaml.Input.PointerRoutedEventArgs e)
        {
            // The row a left press went down on: only its own release can be a click (see pressedRow).
            var left = e.GetCurrentPoint(sender as UIElement).Properties.IsLeftButtonPressed;
            if (left)
            {
                pressedRow = (sender as FrameworkElement)?.DataContext as ExplorerItem;
                pressedFolder = null;
            }
            // A folder's row: its click (the press and the release on it, no drag between) opens or closes it, on the
            // release. The press is left to the row, so the row can be dragged (into another folder: a move). It was taken
            // here to open or close the folder at once, and a folder could not be dragged at all (the user's list, 74).
            // Its arrow opens and closes it itself; a name being edited is the text box's.
            if (left && (e.OriginalSource as FrameworkElement)?.Name != "ExpandCollapseChevron" && (e.OriginalSource as FrameworkElement).GetAncestor<TextBox>() == null
                && (sender as Grid)?.DataContext is ExplorerItem item && item.Type == ExplorerItem.ExplorerItemType.Folder && !item.IsNotice)
                pressedFolder = (item, item.IsExpanded);
        }

        // The folder a left press went down on (not on its arrow) and whether it was open then: its click opens or closes it.
        private (ExplorerItem Item, bool WasExpanded)? pressedFolder;

        // Single click = open in the current tab, double click = open in a new tab. The single-click action is
        // deferred by the system double-click interval so a double click can cancel it (otherwise the first click
        // has already replaced the current document and the double click has nothing left to do).
        private System.Threading.CancellationTokenSource pendingSingleClickOpen;
        // The row a left press went down on, until a drag starts from it: a left release is a click only on that row. A
        // drag's releases are not clicks - the one its start brings (on the dragged row), and the one that ends it on the
        // row under the pointer - and a press on one row let go on another is no click either: a folder's row starts no
        // drag (its press opened or closed it, and was taken), and the button pressed on a folder and let go over a file
        // opened that file in the current tab (the user's list, 74; E2E FT07). A later click has a press of its own,
        // whether or not the drag's end was heard.
        private ExplorerItem pressedRow;

        /// <summary>
        /// A release on <paramref name="row"/> ends the press on <paramref name="pressed"/>: the same row, or a row with the
        /// same path (made again in between). A row that only says something (retry, show more, the password) has no path:
        /// it is that row or none. Compared by path alone, a release on it was never a click, and a remote level that could
        /// not be listed was not listed again by its retry (E2E RT04).
        /// </summary>
        private static bool SameRow(ExplorerItem pressed, ExplorerItem row) =>
            pressed != null && row != null && (ReferenceEquals(pressed, row) || (pressed.FullPath != null && pressed.FullPath == row.FullPath));

        private async void OnTreeViewItemPointerReleased(object sender, Microsoft.UI.Xaml.Input.PointerRoutedEventArgs e)
        {
            try
            {
                var kind = e.GetCurrentPoint(sender as UIElement).Properties.PointerUpdateKind;
                if (kind == Microsoft.UI.Input.PointerUpdateKind.LeftButtonReleased)
                {
                    var pressed = pressedRow;
                    var folder = pressedFolder;
                    pressedRow = null;
                    pressedFolder = null;
                    if (!SameRow(pressed, (sender as FrameworkElement)?.DataContext as ExplorerItem))
                    {
                        // Not a click (a drag's release, or a press that began elsewhere): nothing opens; the tree's
                        // selection goes back to the file shown.
                        UpdateSelectedItem(WorkFolderExplorerItem);
                        return;
                    }
                    if (folder is { } f && (sender as FrameworkElement)?.DataContext == f.Item)
                    {
                        // A click on a folder: open if it was closed when pressed, closed if open - set once the tree has
                        // had the release (whatever it does with it, the folder ends the other way from how it was).
                        _ = DispatcherQueue.TryEnqueue(() => f.Item.IsExpanded = !f.WasExpanded);
                        UpdateSelectedItem(WorkFolderExplorerItem);
                        return;
                    }
                    // Ctrl or Shift and a click on a file chooses it with others (nothing opens); a plain click ends the choice.
                    var several = e.KeyModifiers.HasFlag(global::Windows.System.VirtualKeyModifiers.Control) || e.KeyModifiers.HasFlag(global::Windows.System.VirtualKeyModifiers.Shift);
                    if (several && (sender as muxc.TreeViewItem)?.DataContext is ExplorerItem clicked && clicked.Type == ExplorerItem.ExplorerItemType.File && !clicked.IsNotice)
                    {
                        pendingSingleClickOpen?.Cancel();
                        MarkByClick(clicked, e.KeyModifiers.HasFlag(global::Windows.System.VirtualKeyModifiers.Shift));
                        UpdateSelectedItem(WorkFolderExplorerItem);
                        return;
                    }
                    ClearMarks();
                }
                // A row that says something and does something (retry, show more, enter the password).
                if (kind == Microsoft.UI.Input.PointerUpdateKind.LeftButtonReleased && (sender as muxc.TreeViewItem)?.DataContext is ExplorerItem { IsNotice: true, NoticeAction: { } act })
                {
                    act();
                    return;
                }
                if (kind == Microsoft.UI.Input.PointerUpdateKind.LeftButtonReleased &&
                    (sender as muxc.TreeViewItem).DataContext is ExplorerItem item &&
                    item.Type == ExplorerItem.ExplorerItemType.File && !item.IsNotice &&
                    item.FullPath != ViewModel.FileViewModel.ShownPath)
                {
                    pendingSingleClickOpen?.Cancel();
                    Log.Debug($"side bar: a click on '{item.Name}': opens it in the current tab after the double-click time");
                    var cts = pendingSingleClickOpen = new System.Threading.CancellationTokenSource();
                    try
                    {
                        await Task.Delay((int)Math.Min(Math.Max(PInvoke.GetDoubleClickTime(), 150), 600), cts.Token);
                    }
                    catch (OperationCanceledException)
                    {
                        return;
                    }
                    if (cts.IsCancellationRequested || ViewModel?.FileViewModel == null) return; // page may have unloaded meanwhile
                    if (item.IsRemote) await ViewModel.FileViewModel.OpenRemoteFile(item.FullPath, preview: true, item.RemoteEntry?.Version);
                    else await ViewModel.FileViewModel.OpenFile(item.FullPath, preview: true);
                }
                UpdateSelectedItem(WorkFolderExplorerItem);
            }
            catch
            {
                // Ignore
            }
        }

        private async void OnTreeViewItemDoubleTapped(object sender, Microsoft.UI.Xaml.Input.DoubleTappedRoutedEventArgs e)
        {
            try
            {
                if ((sender as muxc.TreeViewItem)?.DataContext is ExplorerItem item && item.Type == ExplorerItem.ExplorerItemType.File && !item.IsNotice && ViewModel?.FileViewModel != null)
                {
                    e.Handled = true;
                    pendingSingleClickOpen?.Cancel();
                    if (item.IsRemote) await ViewModel.FileViewModel.OpenRemoteFile(item.FullPath, preview: false, item.RemoteEntry?.Version);
                    else await ViewModel.FileViewModel.OpenFile(item.FullPath, preview: false);
                    UpdateSelectedItem(WorkFolderExplorerItem);
                }
            }
            catch
            {
                // Ignore
            }
        }

        private async void OnOpenClick(object sender, RoutedEventArgs e)
        {
            var item = GetExplorerItemFromMenuFlyoutItem(sender);
            if (item != null)
                await ViewModel.FileViewModel.OpenFile(item.FullPath);
            UpdateSelectedItem(WorkFolderExplorerItem);
        }

        private void OnOpenInNewWindowClick(object sender, RoutedEventArgs e)
        {
            var item = GetExplorerItemFromMenuFlyoutItem(sender);
            if (item != null)
                ViewModel.FileViewModel.NewWindowCommand.Execute(item.FullPath);
        }

        internal static async void OnItemDragStarting(UIElement sender, DragStartingEventArgs args)
        {
            try
            {
                if (sender is not muxc.TreeViewItem treeViewItem || treeViewItem.GetAncestor<FolderPage>() is not FolderPage page)
                    return;
                var item = page.GetExplorerItemFromTreeViewItem(sender);
                if (item == null) return;
                if (item.IsNotice) { args.Cancel = true; return; }
                // A remote row an operation is still on (dimmed: a move, a rename) is not dragged: its path is the one it
                // had before, and a second move would start from there (the user's 88).
                if (item.IsBusy) { args.Cancel = true; Log.Debug($"side bar: a drag of {item.Name} not started: an operation on it is going"); return; }
                // A drag is not a click (pressedRow): none of its releases opens anything, nor opens or closes a folder.
                page.pressedRow = null;
                page.pressedFolder = null;
                // A remote row carries its remote path: dropped on a folder of its location it moves there (§3.6).
                if (item.IsRemote)
                {
                    page.pendingSingleClickOpen?.Cancel();
                    args.Data.SetData(RemoteDragFormat, item.FullPath);
                    args.Data.RequestedOperation = DataPackageOperation.Move;
                    // What is dragged, for the folders it goes over (not into itself or a folder inside it).
                    page.remoteDragged = item;
                    global::Windows.Foundation.TypedEventHandler<UIElement, DropCompletedEventArgs> remoteEnded = null;
                    remoteEnded = (_, _) => { treeViewItem.DropCompleted -= remoteEnded; if (page.remoteDragged == item) page.remoteDragged = null; };
                    treeViewItem.DropCompleted += remoteEnded;
                    Log.Debug($"side bar: a drag of the remote {item.Name} starts");
                    return;
                }
                // A drag is not a click: the open a press and release would make (after the double-click time) is called
                // off, and the release the drag's start brings does not make one (pressedRow). It opened the dragged file a
                // moment into the drag, which rebuilt the tree under it - the drag died before it reached a folder, and the
                // side bar flickered.
                page.pendingSingleClickOpen?.Cancel();
                // One of several chosen files dragged: all of them go. What the drag carries is noted for the window's own
                // drop areas (EditionHooks.SideBarDrag) until the drag ends, however it ends.
                var all = item.IsMarked ? page.MarkedFiles() : Array.Empty<string>();
                EditionHooks.SetSideBarDrag(all.Count >= 2 ? all : new[] { item.FullPath }, treeViewItem);
                Log.Debug($"side bar: a drag of {Math.Max(1, all.Count)} item(s) starts");
                global::Windows.Foundation.TypedEventHandler<UIElement, DropCompletedEventArgs> ended = null;
                ended = (_, _) => { treeViewItem.DropCompleted -= ended; EditionHooks.SetSideBarDrag(null, null); };
                treeViewItem.DropCompleted += ended;
                // The drag's data is put in once the files are found (an await): the drag is held for it (a deferral) - set
                // after the handler had returned, the drag went without it and a folder of the tree refused it (no move).
                var deferral = args.GetDeferral();
                try
                {
                    var items = new List<IStorageItem>();
                    if (all.Count >= 2) foreach (var path in all) items.Add(await StorageFile.GetFileFromPathAsync(path));
                    else if (item.Type == ExplorerItem.ExplorerItemType.File) items.Add(await StorageFile.GetFileFromPathAsync(item.FullPath));
                    else if (item.Type == ExplorerItem.ExplorerItemType.Folder) items.Add(await StorageFolder.GetFolderFromPathAsync(item.FullPath));
                    args.Data.SetStorageItems(items);
                }
                finally { deferral.Complete(); }
            }
            catch
            {
                // Ignore
            }
        }

        private ExplorerItem lastRefusedOver, lastTakenOver;

        // The remote row a drag carries, while it goes (its data is only read on the drop).
        private ExplorerItem remoteDragged;

        /// <summary>A folder of this PC dropped on <paramref name="folder"/> would go into itself: it is that folder or one
        /// above it.</summary>
        internal static bool IntoItself(string dragged, string folder)
        {
            if (string.IsNullOrEmpty(dragged) || string.IsNullOrEmpty(folder)) return false;
            var d = dragged.TrimEnd('\\', '/');
            var f = folder.TrimEnd('\\', '/');
            return string.Equals(d, f, StringComparison.OrdinalIgnoreCase) || f.StartsWith(d + "\\", StringComparison.OrdinalIgnoreCase) || f.StartsWith(d + "/", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>The same for a remote row dropped on a remote folder (a folder's path ends in "/").</summary>
        private static bool IntoItself(ExplorerItem dragged, ExplorerItem folder) =>
            dragged != null && folder != null && (dragged == folder ||
                dragged.Type == ExplorerItem.ExplorerItemType.Folder && dragged.Remote?.Location.Id == folder.Remote?.Location.Id
                && (folder.RemotePath ?? "").StartsWith(dragged.RemotePath ?? "\0", StringComparison.Ordinal));

        internal static void OnItemDragOver(object sender, DragEventArgs e)
        {
            try
            {
                if (sender is not muxc.TreeViewItem treeViewItem || treeViewItem.GetAncestor<FolderPage>() is not FolderPage page)
                    return;
                var target = page.GetExplorerItemFromTreeViewItem(sender);
                if (target?.IsRemote == true)
                {
                    // A remote folder takes a remote row of its location (a move) and files from this PC (a copy); a
                    // folder dragged is not taken by itself or a folder inside it.
                    e.AcceptedOperation = target.Type != ExplorerItem.ExplorerItemType.Folder || target.IsBusy ? DataPackageOperation.None
                        : e.DataView.Contains(RemoteDragFormat) ? (IntoItself(page.remoteDragged, target) ? DataPackageOperation.None : DataPackageOperation.Move)
                        : e.DataView.Contains(StandardDataFormats.StorageItems) ? DataPackageOperation.Copy : DataPackageOperation.None;
                    return;
                }
                if (target?.Type == ExplorerItem.ExplorerItemType.Folder && EditionHooks.SideBarDrag is { } dragged && dragged.Any(x => IntoItself(x, target.FullPath)))
                {
                    // A folder of the tree dragged over itself or a folder inside it: not taken.
                    e.AcceptedOperation = DataPackageOperation.None;
                    if (page.lastRefusedOver != target) { page.lastRefusedOver = target; Log.Debug($"side bar: a drag over folder '{target.Name}' not taken: it is the folder dragged or inside it"); }
                    return;
                }
                if (e.DataView.Contains(StandardDataFormats.StorageItems) &&
                    target.Type == ExplorerItem.ExplorerItemType.Folder)
                {
                    e.AcceptedOperation = DataPackageOperation.Move;
                    if (page.lastTakenOver != target) { page.lastTakenOver = target; Log.Debug($"side bar: a drag over folder '{target.Name}': a move"); }
                }
                else if (target?.Type == ExplorerItem.ExplorerItemType.Folder && page.lastRefusedOver != target)
                {
                    // Once a folder: what a drag over it carries when it is not taken (the log says why a move did not happen).
                    page.lastRefusedOver = target;
                    Log.Debug($"side bar: a drag over folder '{target.Name}' not taken: it carries {string.Join(", ", e.DataView.AvailableFormats)}");
                }
            }
            catch
            {
                e.AcceptedOperation = DataPackageOperation.None;
            }
        }

        internal static async void OnFolderItemDrop(object sender, DragEventArgs e)
        {
            if (sender is not muxc.TreeViewItem treeViewItem || treeViewItem.GetAncestor<FolderPage>() is not FolderPage page)
                return;
            try
            {
                var target = page.GetExplorerItemFromTreeViewItem(sender);
                if (target?.IsRemote == true)
                {
                    if (target.Type != ExplorerItem.ExplorerItemType.Folder || target.IsBusy) return;
                    EditionHooks.SetSideBarDrag(null, null);
                    if (e.DataView.Contains(RemoteDragFormat))
                    {
                        var path = await e.DataView.GetDataAsync(RemoteDragFormat) as string;
                        var source = path == null ? null : page.WorkFolderExplorerItem?.Find(path);
                        if (source is { IsRemote: true, IsBusy: false } && source.Remote.Location.Id == target.Remote.Location.Id && !IntoItself(source, target))
                        {
                            e.AcceptedOperation = DataPackageOperation.Move;
                            Log.Debug($"side bar: remote {source.Name} ({source.RemotePath}) dropped on remote folder '{target.Name}' ({target.RemotePath}): moved there");
                            await page.RemoteMoveInto(source, target);
                        }
                        return;
                    }
                    if (e.DataView.Contains(StandardDataFormats.StorageItems))
                    {
                        var dropped = await e.DataView.GetStorageItemsAsync();
                        e.AcceptedOperation = DataPackageOperation.Copy;
                        var files = dropped.OfType<IStorageFile>().Select(x => x.Path).ToList();
                        Log.Debug($"side bar: {dropped.Count} item(s) from this PC dropped on remote folder '{target.Name}': {files.Count} file(s) uploaded");
                        await page.RemoteDropFiles(target, files);
                    }
                    return;
                }
                if (e.DataView.Contains(StandardDataFormats.StorageItems) &&
                    target?.Type == ExplorerItem.ExplorerItemType.Folder)
                {
                    // The drag ends here: said now - the row it came from may go with the move (the tree made again) and never
                    // say its end, and the drop areas' layer stayed over the editing area until the mouse was seen up (DS13).
                    EditionHooks.SetSideBarDrag(null, null);
                    var items = await e.DataView.GetStorageItemsAsync();
                    // Never a folder into itself or a folder inside it (the drag over it was not taken; a drop from
                    // elsewhere is checked here too).
                    var into = items.Where(x => !IntoItself(x.Path, target.FullPath)).ToList();
                    if (into.Count == 0) { Log.Debug($"side bar: dropped on folder '{target.Name}': it is the folder dragged or inside it, nothing moved"); return; }
                    e.AcceptedOperation = DataPackageOperation.Move;
                    Log.Debug($"side bar: {into.Count} item(s) dropped on folder '{target.Name}': moved there");
                    var collection = new StringCollection();
                    into.ForEach(x => collection.Add(x.Path));
                    // Off the window's thread, Windows' question (a file of the same name there) owned by the window and in
                    // front of it: on the window's thread with no owner it could open behind, and the window hung (B11).
                    var done = await page.FileOperation.MoveAsync(collection, target.FullPath);
                    // Each one moved (gone from where it was, there under its name): said, as a rename. One skipped at the
                    // question is not.
                    var moved = ShellFileJob.Moved(collection.Cast<string>(), target.FullPath, x => File.Exists(x) || Directory.Exists(x));
                    Log.Debug($"side bar: the move into '{target.Name}' {(done ? "done" : "not done (cancelled or failed)")}: {moved.Count} of {collection.Count} moved");
                    foreach (var (was, now) in moved)
                        EditionHooks.ReportPathRenamed(was, now);
                }
            }
            catch (Exception ex)
            {
                await AppContentDialog.Create(Locale.GetString("Error"), ex.Message, Locale.GetDialogString("Ok")).ShowAsync(page.XamlRoot);
            }
        }

        // The menu of the folder shown (a right-click on the tree's free space or on the folder's name): what a folder's row
        // has for it - Add to favourites, an edition's entries (New from template here) - which only its subfolders had (the
        // user, 2026-11-15: the folder open could not be made a favourite, nor a template made in it).
        private void OnTreeViewContextFlyoutOpening(object sender, object e)
        {
            if (sender is not MenuFlyout flyout) return;
            var root = WorkFolderExplorerItem;
            if (root?.IsRemote == true)
            {
                // A remote root: new files and folders there, nothing of this PC's.
                foreach (var item in flyout.Items)
                {
                    item.DataContext = root;
                    var id = Microsoft.UI.Xaml.Automation.AutomationProperties.GetAutomationId(item);
                    item.Visibility = id is "TreeRootNewFolderItem" or "TreeRootNewFileItem" ? Visibility.Visible : Visibility.Collapsed;
                }
                foreach (var old in editionRootItems) flyout.Items.Remove(old);
                editionRootItems.Clear();
                return;
            }
            foreach (var item in flyout.Items) item.Visibility = Visibility.Visible;
            if (!Directory.Exists(root?.FullPath)) { flyout.Hide(); return; }
            // Each entry acts on the folder shown, from the folder's name too (its button is not in the tree).
            foreach (var item in flyout.Items) item.DataContext = root;
            var favorite = flyout.Items.OfType<MenuFlyoutItem>().FirstOrDefault(x => "Favorite".Equals(x.Tag));
            if (favorite != null) (favorite.Text, favorite.IsEnabled) = Services.FileEntryActions.FavoriteItem(EntryOf(root));
            foreach (var old in editionRootItems) flyout.Items.Remove(old);
            editionRootItems.Clear();
            var after = flyout.Items.ToList().FindIndex(x => Microsoft.UI.Xaml.Automation.AutomationProperties.GetAutomationId(x) == "TreeRootNewFolderItem");
            var at = after < 0 ? flyout.Items.Count : after + 1;
            foreach (var entry in EditionHooks.FolderMenuItems(ViewModel, root.FullPath))
            {
                entry.DataContext = root;
                flyout.Items.Insert(at++, entry);
                editionRootItems.Add(entry);
            }
        }

        private readonly List<MenuFlyoutItemBase> editionRootItems = new();

        /// <summary>What a drag of a remote row carries: its remote path.</summary>
        private const string RemoteDragFormat = "TypedownRemotePath";

        private void OnRootFavoriteClick(object sender, RoutedEventArgs e)
        {
            if (WorkFolderExplorerItem is { } root && Directory.Exists(root.FullPath))
                Services.FileEntryActions.ToggleFavorite(EntryOf(root));
        }
    }

}
