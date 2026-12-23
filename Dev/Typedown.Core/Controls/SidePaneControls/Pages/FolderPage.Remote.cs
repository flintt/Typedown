using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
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
        /// <summary>A remote folder's icon in the root menu: the cloud in the accent's colour, the text's shade of it for the
        /// theme shown (as the root button's and the tab's badge, RemoteMark).</summary>
        private FontIcon RemoteMenuIcon()
        {
            var icon = new FontIcon { Glyph = "\uE753" };
            if (Application.Current.Resources.TryGetValue(ActualTheme == ElementTheme.Dark ? "SystemAccentColorLight3" : "SystemAccentColorDark2", out var color) && color is Windows.UI.Color c)
                icon.Foreground = new Microsoft.UI.Xaml.Media.SolidColorBrush(c);
            return icon;
        }

        public static Visibility LocalRootVisibility(string path) => RemotePaths.IsRemote(path) ? Visibility.Collapsed : Visibility.Visible;
        public static Visibility RemoteRootVisibility(string path) => RemotePaths.IsRemote(path) ? Visibility.Visible : Visibility.Collapsed;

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
            // A search open on the folder left behind (or on this PC, a remote one now shown) is not this tree's: the tree
            // is shown (E2E job 1176: the last location's results stayed over the new one).
            if ((old?.IsRemote == true || root.IsRemote) && old?.FullPath != root.FullPath && ViewModel?.UIViewModel is { FolderSearchOpen: true } ui)
                ui.FolderSearchOpen = false;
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
                else
                {
                    // What happened said as it was (§8): no answer within the time allowed, an answer cut off part way, or
                    // the server not reached at all.
                    var since = root.Remote.LastListed is { } at ? at.ToLocalTime().ToString(at.ToLocalTime().Date == DateTime.Today ? "t" : "g", Locale.Culture) : null;
                    var seconds = Math.Max(1, (int)Math.Round((e.Waited ?? TimeSpan.Zero).TotalSeconds));
                    note = (e.Kind, e.Detail, since) switch
                    {
                        (StorageError.Unreachable, "timeout", null) => string.Format(Locale.GetString("RemoteTree.NoAnswer") ?? "{0} did not answer within {1} s · Retry", name, seconds),
                        (StorageError.Unreachable, "timeout", _) => string.Format(Locale.GetString("RemoteTree.NoAnswerList") ?? "{0} did not answer within {1} s; showing the list from {2} · Retry", name, seconds, since),
                        (StorageError.Interrupted, _, null) => string.Format(Locale.GetString("RemoteTree.CutOff") ?? "{0} stopped answering part way · Retry", name),
                        (StorageError.Interrupted, _, _) => string.Format(Locale.GetString("RemoteTree.CutOffList") ?? "{0} stopped answering part way; showing the list from {1} · Retry", name, since),
                        (_, _, null) => string.Format(Locale.GetString("RemoteTree.OfflineNoList") ?? "Cannot reach {0} · Retry", name),
                        _ => string.Format(Locale.GetString("RemoteTree.Offline") ?? "Cannot reach {0}; showing the list of {1} · Retry", name, since),
                    };
                }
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

        // F5 anywhere in the window's own content (not the editor's page, which keeps its keys), as the accelerator was:
        // the side bar on a remote folder lists it again. Heard even when something under the pointer or the keyboard
        // marked it handled (a tree row, a button).
        private void OnRootKeyDown(object sender, Microsoft.UI.Xaml.Input.KeyRoutedEventArgs e)
        {
            // Not while the page is kept hidden behind the outline (LeftPane's tabs).
            if (e.Key != global::Windows.System.VirtualKey.F5 || WorkFolderExplorerItem?.IsRemote != true || !IsLoaded || Visibility != Visibility.Visible) return;
            Log.Debug("remote tree: F5");
            e.Handled = true;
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
                at += parts[i] + (i < parts.Length - 1 || rel.EndsWith('/') ? "/" : "");
                var want = RemotePaths.Make(item.Remote.Location.Id, at);
                ExplorerItem found = null;
                for (var wait = 0; wait < 100 && (found = item.Children.FirstOrDefault(c => c.FullPath == want)) == null; wait++) await Task.Delay(100);
                item = found;
            }
            return item;
        }

        public static double BusyOpacity(bool busy) => busy ? 0.45 : 1.0;

        // ---- operations on remote rows (docs/remote-tree-design.md §3.6) ----

        private static string NameOfLocation(RemoteSession session) => session.ConnectionName is { Length: > 0 } n ? n : session.Location.Name;

        /// <summary>An operation on a remote row: the row dimmed while it runs (off the window's thread), its folder listed
        /// again after it, a failure said in the settings page's words.</summary>
        private async Task RemoteOp(ExplorerItem row, string what, Func<CancellationTokenSource, Task> op, params ExplorerItem[] relist)
        {
            if (row == null) return;
            row.IsBusy = true;
            using var cts = new CancellationTokenSource(TimeSpan.FromMinutes(5));
            try { await op(cts); }
            catch (RemoteExistsException ex)
            {
                await AppContentDialog.Create(Locale.GetString("Error"), string.Format(Locale.GetString("RemoteTree.Exists") ?? "There is already one named {0} on {1}; nothing was replaced.", RemotePaths.NameOf(ex.Path), NameOfLocation(row.Remote)), Locale.GetString("Ok")).ShowAsync(XamlRoot);
            }
            catch (Exception ex)
            {
                Log.Debug($"remote tree: {what} {row.RemotePath}: {ex.GetType().Name}: {ex.Message}");
                var why = ex is StorageException se ? Typedown.Core.Pages.SettingPages.CloudStorageEditor.Explain(se, NameOfLocation(row.Remote)) : Typedown.Core.Pages.SettingPages.CloudStorageEditor.ExplainOther(ex);
                await AppContentDialog.Create(Locale.GetString("Error"), why, Locale.GetString("Ok")).ShowAsync(XamlRoot);
            }
            finally
            {
                row.IsBusy = false;
                foreach (var folder in relist.Where(f => f != null).Distinct()) RelistChanged(folder);
            }
        }

        /// <summary>A remote folder whose content the app changed: listed again now when open, else when next opened (a
        /// closed folder's listing is not trusted any more: RemoteSession.MarkStale).</summary>
        private static void RelistChanged(ExplorerItem folder)
        {
            if (!folder.IsRemote) return;
            folder.Remote.MarkStale(folder.RemotePath);
            if (folder.IsExpanded) folder.RefreshRemote();
            else Log.Debug($"remote tree: {folder.Remote.Location.Id}/{folder.RemotePath} changed while closed: listed when opened");
        }

        /// <summary>The row of the folder a remote row is in (the root for its top level), or null when not shown.</summary>
        private ExplorerItem RemoteParentRow(ExplorerItem item)
        {
            var parent = RemotePaths.ParentOf(item.RemotePath);
            if (parent == null || WorkFolderExplorerItem is not { IsRemote: true } root) return null;
            ExplorerItem Find(ExplorerItem at) => at.RemotePath == parent ? at : at.Children.Where(c => c.IsRemote && c.Type == ExplorerItem.ExplorerItemType.Folder).Select(Find).FirstOrDefault(x => x != null);
            return Find(root);
        }

        private async Task RemoteNewFile(ExplorerItem folder)
        {
            string made = null;
            await RemoteOp(folder, "new file", async cts =>
            {
                made = await RemoteLocations.Ops.NewFileAsync(folder.Remote.Location.Id, folder.RemotePath, "Untitled.md", Array.Empty<byte>(), cts.Token);
                Log.Debug($"remote tree: new file {made}");
                folder.IsExpanded = true;
            }, folder);
            if (made != null) await RenameMadeRow(folder, made);
        }

        private async Task RemoteNewFolder(ExplorerItem folder)
        {
            string made = null;
            await RemoteOp(folder, "new folder", async cts =>
            {
                made = await RemoteLocations.Ops.NewFolderAsync(folder.Remote.Location.Id, folder.RemotePath, "New Folder", cts.Token);
                Log.Debug($"remote tree: new folder {made}");
                folder.IsExpanded = true;
            }, folder);
            if (made != null) await RenameMadeRow(folder, made);
        }

        /// <summary>The row of a file or folder just made (the user, a reader's PC 2026-12-22: in a long folder it went in among
        /// the others unseen): once listed, brought into view and its name to type, as on this PC.</summary>
        private async Task RenameMadeRow(ExplorerItem folder, string made)
        {
            var want = RemotePaths.Make(folder.Remote.Location.Id, made);
            ExplorerItem row = null;
            for (var wait = 0; wait < 100 && (row = folder.Children.FirstOrDefault(c => c.FullPath == want)) == null; wait++) await Task.Delay(100);
            if (row == null) { Log.Debug($"remote tree: {made} made, its row not shown"); return; }
            // A row out of view has no container yet (the list makes rows near what is shown: RT29, Untitled.md after 60
            // files): MakeRow scrolls the list to it.
            if (await MakeRow(row) is { } shown) shown.StartBringIntoView();
            else Log.Debug($"remote tree: {made} made, its row not made");
            await Task.Delay(100);
            RenameFile(row);
        }

        /// <summary>A remote row renamed to <paramref name="name"/> (never over one there; an open document follows).</summary>
        private Task RemoteRename(ExplorerItem item, string name)
        {
            if (string.IsNullOrWhiteSpace(name) || name.Contains('/') || name.Contains('\\')) return Task.CompletedTask;
            var folder = item.Type == ExplorerItem.ExplorerItemType.Folder;
            var to = RemotePaths.Join(RemotePaths.ParentOf(item.RemotePath) ?? "", name.Trim(), folder);
            return RemoteOp(item, "rename", async cts => await RemoteLocations.Ops.MoveAsync(item.Remote.Location.Id, item.RemotePath, to, cts.Token), RemoteParentRow(item) ?? WorkFolderExplorerItem);
        }

        /// <summary>
        /// A remote row moved into a folder of the same location (a drop). Nothing when it is in that folder already. The
        /// folder it went into is opened, so it is seen there: listed then (a closed folder was not listed again after the
        /// move and showed its old listing - the moved folder seemed lost: the user's 88, a reader's PC 09:01:52).
        /// </summary>
        private Task RemoteMoveInto(ExplorerItem item, ExplorerItem folder)
        {
            var to = RemotePaths.MoveInto(item.RemotePath, folder.RemotePath);
            if (to == null)
            {
                Log.Debug($"remote tree: {item.RemotePath} is in {(folder.RemotePath.Length == 0 ? "the root" : folder.RemotePath)} already (or would go into itself): nothing moved");
                return Task.CompletedTask;
            }
            var from = RemoteParentRow(item) ?? WorkFolderExplorerItem;
            // A closed folder is opened once the move is made (the listings known marked by MoveAsync: opening lists it,
            // once); an open one is listed again after it as the folder it came from is.
            var closed = !folder.IsExpanded && folder != WorkFolderExplorerItem;
            return RemoteOp(item, "move", async cts =>
            {
                await RemoteLocations.Ops.MoveAsync(item.Remote.Location.Id, item.RemotePath, to, cts.Token);
                Log.Debug($"remote tree: moved {item.RemotePath} to {to}");
                if (closed) folder.IsExpanded = true;
            }, from, closed ? null : folder);
        }

        /// <summary>A remote file or folder deleted on the server, asked first ("not to the Recycle Bin"); the cached copy
        /// of a document kept first.</summary>
        private async Task RemoteDelete(ExplorerItem item)
        {
            var name = NameOfLocation(item.Remote);
            var ask = AppContentDialog.Create(Locale.GetString("Delete"),
                string.Format(Locale.GetString("RemoteTree.DeleteAsk") ?? "Delete {0} from {1}? It does not go to the Recycle Bin.", RemotePaths.NameOf(item.RemotePath), name),
                Locale.GetString("Cancel") ?? "Cancel", Locale.GetString("Delete"));
            ask.DefaultButton = ContentDialogButton.Close;
            if (await ask.ShowAsync(XamlRoot) != ContentDialogResult.Primary) return;
            // What is cached here of it goes to the kept copies first (docs §3.6).
            if (item.Type == ExplorerItem.ExplorerItemType.File && RemoteLocations.Documents.WorkingCopyOf(new RemoteIdentity(item.Remote.Location.Id, item.RemotePath)) is { } copy && File.Exists(copy))
            {
                try
                {
                    var text = await File.ReadAllTextAsync(copy);
                    var kept = await FileViewModel.AutoBackup.KeepCopy(copy, text, "deleted on the server");
                    Log.Debug($"remote tree: the cached copy of {item.RemotePath} kept as {Path.GetFileName(kept)}");
                }
                catch (Exception ex) { Log.Debug($"remote tree: keeping the cached copy: {ex.Message}"); }
            }
            await RemoteOp(item, "delete", async cts => await RemoteLocations.Ops.DeleteAsync(item.Remote.Location.Id, item.RemotePath, cts.Token), RemoteParentRow(item) ?? WorkFolderExplorerItem);
        }

        /// <summary>Download a copy…: a remote file written to a folder of this PC the reader picks (the remote document
        /// stays as it is).</summary>
        private async Task RemoteDownloadCopy(ExplorerItem item)
        {
            var folder = await ViewModel.MainWindow.PickMarkdownFolderAsync();
            if (string.IsNullOrEmpty(folder)) return;
            await RemoteOp(item, "download a copy", async cts =>
            {
                var collision = RemoteCollision.Ask;
                while (true)
                {
                    try
                    {
                        var path = await RemoteLocations.Ops.DownloadAsync(item.Remote.Location.Id, item.RemotePath, folder, collision, cts.Token);
                        Log.Debug($"remote tree: {item.RemotePath} downloaded to {path}");
                        return;
                    }
                    catch (RemoteExistsException) when (collision == RemoteCollision.Ask)
                    {
                        collision = await AskCollision(RemotePaths.NameOf(item.RemotePath), folder);
                        if (collision == RemoteCollision.Skip) return;
                    }
                }
            });
        }

        /// <summary>One of the name is there: Replace, Keep both or Skip (the default).</summary>
        private async Task<RemoteCollision> AskCollision(string name, string where)
        {
            var dialog = AppContentDialog.Create(Locale.GetString("RemoteTree.CollisionTitle") ?? "A file of this name is there",
                string.Format(Locale.GetString("RemoteTree.CollisionAsk") ?? "{1} has a file named {0} already.", name, where),
                Locale.GetString("RemoteTree.Skip") ?? "Skip", Locale.GetString("RemoteTree.Replace") ?? "Replace", Locale.GetString("RemoteTree.KeepBoth") ?? "Keep both");
            dialog.DefaultButton = ContentDialogButton.Close;
            return await dialog.ShowAsync(XamlRoot) switch
            {
                ContentDialogResult.Primary => RemoteCollision.Replace,
                ContentDialogResult.Secondary => RemoteCollision.KeepBoth,
                _ => RemoteCollision.Skip,
            };
        }

        /// <summary>
        /// Files from Explorer dropped at a point of the window (in its root's coordinates): uploaded when that is a
        /// remote folder's row of the side bar (or a remote file's, into the folder it is in). The window's own drop
        /// target has Explorer's drops (XAML never sees them unpackaged), so it asks here first; false when not there.
        /// </summary>
        public static bool TryRemoteDrop(UIElement windowRoot, global::Windows.Foundation.Point at, IReadOnlyList<string> files)
        {
            var hit = Microsoft.UI.Xaml.Media.VisualTreeHelper.FindElementsInHostCoordinates(at, windowRoot).ToList();
            if (hit.OfType<FolderPage>().FirstOrDefault() is not { } page) return false;
            var item = hit.OfType<FrameworkElement>().Select(e => e.DataContext as ExplorerItem).FirstOrDefault(i => i != null);
            // A notice row (Loading…, a failure, the placeholder) is no place to drop on.
            if (item is not { IsRemote: true, IsNotice: false }) return false;
            var folder = item.Type == ExplorerItem.ExplorerItemType.Folder ? item : page.RemoteParentRow(item);
            if (folder == null) return false;
            Log.Debug($"remote tree: {files.Count} file(s) dropped from this PC on {folder.Remote.Location.Id}/{folder.RemotePath}");
            _ = page.RemoteDropFiles(folder, files);
            return true;
        }

        /// <summary>Files of this PC dropped on a remote folder (from Explorer): each uploaded as a copy (never a move),
        /// one of the name there asked about; its pictures go with a document. Folders are not taken (yet).</summary>
        private async Task RemoteDropFiles(ExplorerItem folder, IReadOnlyList<string> files)
        {
            var where = RemotePaths.Shown(folder.Remote.Location.Name, folder.RemotePath, " / ");
            await RemoteOp(folder, "upload", async cts =>
            {
                foreach (var file in files.Where(File.Exists))
                {
                    var collision = RemoteCollision.Ask;
                    while (true)
                    {
                        try
                        {
                            var made = await RemoteLocations.Ops.UploadAsync(file, folder.Remote.Location.Id, folder.RemotePath, collision, cts.Token);
                            Log.Debug($"remote tree: {Path.GetFileName(file)} uploaded as {made ?? "(skipped)"}");
                            break;
                        }
                        catch (RemoteExistsException) when (collision == RemoteCollision.Ask)
                        {
                            collision = await AskCollision(Path.GetFileName(file), where);
                            if (collision == RemoteCollision.Skip) break;
                        }
                    }
                }
                folder.IsExpanded = true;
            }, folder);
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
