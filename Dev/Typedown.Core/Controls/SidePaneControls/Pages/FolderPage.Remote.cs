using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Typedown.Core.Controls;
using Typedown.Core.Models;
using Typedown.Core.Services;
using Typedown.Core.Utilities;
using Typedown.Storage;

namespace Typedown.Core.Controls.SidePanelControls.Pages
{
    /// <summary>
    /// The side bar's remote folders (docs/remote-tree-design.md §1, §2): a location chosen in the root menu becomes the
    /// tree's root (a new root item of its own: a remote one lists its levels through the location's session); the note
    /// under the root says when the server cannot be reached and since when the list is shown; the refresh button and F5
    /// list the open levels again; a level that needs the password asks for it.
    /// </summary>
    public sealed partial class FolderPage
    {
        /// <summary>The note under the root: "Cannot reach My NAS; showing the list of 12:03 · Retry"; empty when none.</summary>
        public string RemoteNote { get; private set; } = "";

        public Visibility RemoteNoteVisibility { get; private set; } = Visibility.Collapsed;

        /// <summary>The refresh button shows for a remote root (a local one has its watchers).</summary>
        public Visibility RemoteRefreshVisibility { get; private set; } = Visibility.Collapsed;

        /// <summary>The root's icon: a folder, or a cloud for a remote one.</summary>
        public static string RootGlyph(string path) => RemotePaths.IsRemote(path) ? "" : "";

        /// <summary>What the root's button says when hovered: the path, or where a remote folder is (no credentials).</summary>
        public static string RootTip(string path)
        {
            if (!RemotePaths.TryParse(path, out var id, out var rel) || RemoteLocations.Shared.Get(id) is not { } entry) return path;
            return RemotePaths.Shown(entry.Name, rel, " / ") + "\n" + RemoteLocations.Describe(entry);
        }

        /// <summary>The tree rooted at a remote folder (the root menu, Set as root, Settings > Cloud storage).</summary>
        public void SetRemoteRoot(string remotePath) => FileViewModel?.OpenRemoteFolder(remotePath);

        private void ShowRemoteRoot(string remotePath)
        {
            if (WorkFolderExplorerItem is { IsRemote: true } shown && shown.FullPath == remotePath) return;
            var session = RemoteLocations.SessionOf(remotePath);
            if (session == null)
            {
                // Its location was taken off the list: back to the local folder.
                Log.Debug($"remote tree: {remotePath} is not a listed location any more");
                FileViewModel.CloseRemoteFolder();
                return;
            }
            Log.Debug($"remote tree: the root is {session.Location.Id}/{RemotePaths.RelativeOf(remotePath)}");
            ReplaceRoot(ExplorerItem.RemoteRoot(FileViewModel, session, RemotePaths.RelativeOf(remotePath)));
        }

        /// <summary>Another root item (local and remote ones are of their own kinds): the old one stops what it was doing.</summary>
        private void ReplaceRoot(ExplorerItem root)
        {
            var old = WorkFolderExplorerItem;
            WorkFolderExplorerItem = root;
            old?.Dispose();
            treeList = null;
            stickyRoot = root.FullPath;
            // The search starts where the tree is, on this PC only (remote search is its own: docs §2.1).
            if (FileViewModel != null) FileViewModel.FolderTreeRoot = root.IsRemote ? null : root.FullPath;
            RemoteRefreshVisibility = root.IsRemote ? Visibility.Visible : Visibility.Collapsed;
            UpdateRemoteNote();
            FolderShownChanged?.Invoke();
            Bindings.Update();
        }

        private void OnRemoteListed(ExplorerItem item)
        {
            if (WorkFolderExplorerItem is { IsRemote: true } root && item.Remote == root.Remote) UpdateRemoteNote();
        }

        private void OnRemoteLocationsChanged() => DispatcherQueue?.TryEnqueueSafe(() =>
        {
            // The root's location removed (here or in another window), or renamed: shown as it is now.
            if (WorkFolderExplorerItem is not { IsRemote: true } root || FileViewModel == null) return;
            if (RemoteLocations.Shared.Get(root.Remote.Location.Id) is not { } entry) { FileViewModel.CloseRemoteFolder(); return; }
            if (entry.Name != root.DisplayName?.Split(" › ")[0]) ReplaceRoot(ExplorerItem.RemoteRoot(FileViewModel, root.Remote, root.RemotePath));
        });

        private void UpdateRemoteNote()
        {
            var note = "";
            noteFixes = false;
            if (WorkFolderExplorerItem is { IsRemote: true } problem && problem.Remote.Problem is RemoteProblem.AuthFailed or RemoteProblem.CredentialsMissing)
            {
                // The connection stopped until the user acts: the note says so and its click opens the connection's editor.
                var name = problem.Remote.ConnectionName is { Length: > 0 } n ? n : problem.Remote.Location.Name;
                note = string.Format(problem.Remote.Problem == RemoteProblem.AuthFailed
                    ? Locale.GetString("RemoteTree.AuthFailed") ?? "The password for {0} is wrong or was changed · Edit connection…"
                    : Locale.GetString("RemoteTree.NeedsSecret") ?? "The password for {0} needs to be entered again · Enter…", name);
                noteFixes = true;
            }
            else if (WorkFolderExplorerItem is { IsRemote: true } root && root.Remote.Unreachable is { } e)
            {
                var name = root.Remote.ConnectionName is { Length: > 0 } n ? n : root.Remote.Location.Name;
                if (e.Kind == StorageError.Busy)
                    note = string.Format(Locale.GetString("RemoteTree.Busy") ?? "{0} is busy; try again in {1} s", name, Math.Max(1, (int)Math.Ceiling((e.RetryAfter ?? TimeSpan.FromSeconds(60)).TotalSeconds)));
                else if (root.Remote.LastListed is { } at)
                    note = string.Format(Locale.GetString("RemoteTree.Offline") ?? "Cannot reach {0}; showing the list of {1} · Retry", name, at.ToLocalTime().ToString("t", Locale.Culture));
                else
                    note = string.Format(Locale.GetString("RemoteTree.OfflineNoList") ?? "Cannot reach {0} · Retry", name);
            }
            RemoteNote = note;
            RemoteNoteVisibility = note.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        // The note offers to fix the connection (a password refused or missing) rather than to list again.
        private bool noteFixes;

        private void OnRemoteNoteClick(object sender, RoutedEventArgs e)
        {
            if (noteFixes && WorkFolderExplorerItem is { IsRemote: true } root) _ = FixConnectionAsync(root, root.Remote);
            else WorkFolderExplorerItem?.RefreshRemote();
        }

        private void OnRemoteRefreshClick(object sender, RoutedEventArgs e) => RefreshRemoteTree();

        private void OnRefreshAccelerator(Microsoft.UI.Xaml.Input.KeyboardAccelerator sender, Microsoft.UI.Xaml.Input.KeyboardAcceleratorInvokedEventArgs args)
        {
            if (WorkFolderExplorerItem?.IsRemote != true) return;
            args.Handled = true;
            RefreshRemoteTree();
        }

        /// <summary>Every open level of the remote tree listed again (the refresh button, F5).</summary>
        public void RefreshRemoteTree()
        {
            if (WorkFolderExplorerItem is not { IsRemote: true } root) return;
            Log.Debug("remote tree: refresh");
            root.RefreshRemote();
        }

        /// <summary>The rows from the remote root down to a remote file opened; its row, or null when it is not under it.</summary>
        private async Task<ExplorerItem> RevealRemotePath(string path)
        {
            for (var attempt = 0; attempt < 20 && WorkFolderExplorerItem?.FullPath is { } r && !IsInsideFolder(path, r); attempt++) await Task.Delay(100);
            var item = WorkFolderExplorerItem;
            if (item is not { IsRemote: true } || !IsInsideFolder(path, item.FullPath)) return null;
            var rel = RemotePaths.RelativeOf(path);
            var parts = rel.Substring(item.RemotePath.Length).Split('/', StringSplitOptions.RemoveEmptyEntries);
            var at = item.RemotePath;
            for (var i = 0; i < parts.Length && item != null; i++)
            {
                item.IsExpanded = true;
                at += parts[i] + (i < parts.Length - 1 ? "/" : "");
                var want = RemotePaths.Make(item.Remote.Location.Id, at);
                ExplorerItem found = null;
                for (var wait = 0; wait < 100 && (found = item.Children.FirstOrDefault(c => c.FullPath == want)) == null; wait++) await Task.Delay(100);
                item = found;
            }
            return item;
        }

        private void CopyRemoteAddress(ExplorerItem item)
        {
            var address = RemoteLocations.AddressOf(item.FullPath);
            if (string.IsNullOrEmpty(address)) return;
            try { this.GetService<Interfaces.IClipboard>()?.SetText(address); }
            catch (Exception ex) { Log.Debug($"remote tree: copying the address: {ex.Message}"); }
        }

        private async void RemoveRemoteLocation(RemoteLocationEntry location)
        {
            try
            {
                var dialog = AppContentDialog.Create(Locale.GetString("RemoteTree.RemoveFromList") ?? "Remove from list",
                    string.Format(Locale.GetString("RemoteTree.RemoveAsk") ?? "Take {0} off the list? The files on the server are not touched.", location.Name),
                    Locale.GetString("Cancel") ?? "Cancel", Locale.GetString("RemoteTree.RemoveFromList") ?? "Remove from list");
                dialog.DefaultButton = ContentDialogButton.Close;
                if (await dialog.ShowAsync(XamlRoot) != ContentDialogResult.Primary) return;
                RemoteLocations.Shared.Remove(location.Id);
                Log.Debug($"remote tree: location {location.Id} taken off the list");
            }
            catch (Exception ex) { Log.Debug($"remote tree: removing a location: {ex.Message}"); }
        }

        /// <summary>Add remote folder…: the dialog, then the tree at the folder added.</summary>
        private async Task AddRemoteFolderAsync()
        {
            try
            {
                var id = await RemoteFolderDialog.AddAsync(XamlRoot);
                if (id != null) SetRemoteRoot(RemotePaths.Make(id, ""));
            }
            catch (Exception ex) { Log.Debug($"remote tree: adding a folder: {ex}"); }
        }

        /// <summary>A level that needs the password (or a corrected one): the connection's editor, then listed again.</summary>
        private async Task FixConnectionAsync(ExplorerItem item, RemoteSession session)
        {
            try
            {
                var root = ViewModel?.XamlRoot ?? XamlRoot;
                var saved = await Typedown.Core.Pages.SettingPages.CloudStorageEditor.EditAsync(root, session.Location.Location.ConnectionId);
                if (saved == null) return;
                session.Reset();
                (WorkFolderExplorerItem ?? item).RefreshRemote();
            }
            catch (Exception ex) { Log.Debug($"remote tree: fixing the connection: {ex.Message}"); }
        }
    }
}
