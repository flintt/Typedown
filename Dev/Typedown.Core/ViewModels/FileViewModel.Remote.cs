using System;
using Microsoft.Extensions.DependencyInjection;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.UI.Xaml.Controls;
using Typedown.Core.Controls;
using Typedown.Core.Services;
using Typedown.Core.Utilities;
using Typedown.Storage;

namespace Typedown.Core.ViewModels
{
    /// <summary>
    /// Remote documents in the window (docs/remote-tree-design.md §3): a remote path opened through its working copy
    /// (downloaded in the background, a later open calling off an earlier one), saved as any file and then uploaded in the
    /// background (RemoteDocuments), its state in the tab (↑, !) and the status bar, a conflict asked about while the
    /// document is the one shown (Keep mine / Reload, the other version kept as a copy), and its version looked at when
    /// it is shown, every minute and when the window comes back. Nothing here waits for the network on the window's thread.
    /// </summary>
    public sealed partial class FileViewModel
    {
        private static RemoteDocuments RemoteDocs => RemoteLocations.Documents;

        /// <summary>The shown document's remote identity, or null for a local one.</summary>
        public RemoteIdentity RemoteIdentity => RemoteLocations.IsWorkingCopy(FilePath) ? RemoteDocs.IdentityOf(FilePath) : null;

        /// <summary>The shown document as the side bar, the recent files and the favourites know it: its remote path for a
        /// remote one (never the working copy's), else its path.</summary>
        public string ShownPath => RemoteIdentity?.AppPath ?? FilePath;

        /// <summary>A path as those places know it (the remote path of a working copy).</summary>
        public static string ShownPathOf(string path) => RemoteLocations.RemotePathOf(path) ?? path;

        // The download asked last: a later open calls it off (A then B clicked: A's never lands in B's place).
        private CancellationTokenSource remoteOpen;
        private bool remoteWired;
        private Microsoft.UI.Dispatching.DispatcherQueueTimer remoteCheckTimer;
        private bool remoteConflictOpen;

        /// <summary>Set up once per window: the state of remote documents followed, their versions looked at.</summary>
        private void WireRemote()
        {
            if (remoteWired || dispatcherQueue == null) return;
            remoteWired = true;
            var docs = RemoteDocs;
            void OnStatus(RemoteIdentity id, RemoteDocStatus status) => dispatcherQueue.TryEnqueueSafe(() => ShowRemoteStatus(id, status));
            docs.StatusChanged += OnStatus;
            disposables.Add(System.Reactive.Disposables.Disposable.Create(() => docs.StatusChanged -= OnStatus));
            // Renamed or moved on the server by the side bar: the tabs on its working copy follow it.
            void OnMoved(string from, string to) => dispatcherQueue.TryEnqueueSafe(() => FollowWorkingCopy(from, to));
            docs.WorkingCopyMoved += OnMoved;
            disposables.Add(System.Reactive.Disposables.Disposable.Create(() => docs.WorkingCopyMoved -= OnMoved));
            remoteCheckTimer = dispatcherQueue.CreateTimer();
            remoteCheckTimer.Interval = TimeSpan.FromSeconds(60);
            remoteCheckTimer.Tick += (_, _) => _ = CheckRemoteAsync("every minute");
            remoteCheckTimer.Start();
            disposables.Add(System.Reactive.Disposables.Disposable.Create(() => remoteCheckTimer.Stop()));
            if (ServiceProvider.GetService<Interfaces.IWindowService>() is { } windows)
                disposables.Add(windows.WindowIsActivedChanged.Subscribe(handle =>
                {
                    if (handle == AppViewModel.MainWindow) dispatcherQueue.TryEnqueueSafe(() => _ = CheckRemoteAsync("the window came back"));
                }));
        }

        /// <summary>The uploads left from the last run, resumed once per process and said in the notifications.</summary>
        private static bool remoteResumed;

        private void ResumeRemoteUploads()
        {
            if (remoteResumed) return;
            remoteResumed = true;
            var left = RemoteDocs.Resume();
            _ = CleanUpLaterAsync();
            if (left > 0)
                AppViewModel?.UIViewModel?.ShowNotice(new Notice
                {
                    Key = "remote:resumed",
                    AutomationId = "RemoteResumedNotice",
                    Text = string.Format(Locale.GetString("RemoteDoc.Resumed") ?? "{0} file(s) saved here were not uploaded at the last exit; uploading them now.", left),
                    InHistory = true,
                }, popUp: false);
        }

        /// <summary>Working copies synced and unopened for 30 days (or the oldest past 500 MB) cleared, two minutes after
        /// the start (the last session's tabs restored by then), never one a tab has or one waiting to go up.</summary>
        private async Task CleanUpLaterAsync()
        {
            try
            {
                await Task.Delay(TimeSpan.FromMinutes(2));
                var tabs = TabsViewModel?.Tabs?.Select(t => t.FilePath).Where(p => p != null).ToList() ?? new();
                var removed = await Task.Run(() => RemoteDocs.CleanUp(p => tabs.Contains(p, StringComparer.OrdinalIgnoreCase) || TryGetOpenedWindow(p, out _)));
                if (removed > 0) Log.Debug($"remote documents: {removed} old working copies cleared");
            }
            catch (Exception ex) { Log.Debug($"remote documents: clean-up: {ex.Message}"); }
        }

        /// <summary>
        /// A remote file opened (the side bar, the recent files, the favourites, a remote path given to OpenFile): its working
        /// copy made ready in the background - downloaded when it is not the server's version - then opened as a file is.
        /// A later open calls this one off. <paramref name="listed"/>: the version the listing gave (saves a query).
        /// </summary>
        public async Task<bool> OpenRemoteFile(string remotePath, bool preview = false, StorageVersion listed = null)
        {
            if (preview) LogPreviewOpen(remotePath);
            WireRemote();
            var id = Services.RemoteIdentity.Of(remotePath);
            if (id == null) return false;
            var session = RemoteLocations.Session(id.LocationId);
            if (session == null)
            {
                await AppContentDialog.Create(Locale.GetDialogString("ReadErrorTitle"), Locale.GetString("RemoteTree.ConnectionMissing"), Locale.GetDialogString("Ok")).ShowAsync(AppViewModel.XamlRoot);
                return false;
            }
            // Already open (this window or another): shown, nothing downloaded.
            if (RemoteDocs.WorkingCopyOf(id) is { } known && (TabsViewModel?.FindByPath(known) != null || TryGetOpenedWindow(known, out _)))
                return await OpenFile(known, preview);
            if (listed?.Size > RemoteDocuments.LargeFile)
            {
                var ask = AppContentDialog.Create(Locale.GetString("Open"), string.Format(Locale.GetString("RemoteDoc.Large") ?? "This file is {0} MB. Download and open it?", listed.Size / (1024 * 1024)),
                    Locale.GetDialogString("Cancel"), Locale.GetString("Open"));
                if (await ask.ShowAsync(AppViewModel.XamlRoot) != ContentDialogResult.Primary) return false;
            }
            remoteOpen?.Cancel();
            var cts = remoteOpen = new CancellationTokenSource();
            var name = session.ConnectionName is { Length: > 0 } n ? n : session.Location.Name;
            var before = EditorViewModel.RemoteStatus;
            EditorViewModel.RemoteStatus = string.Format(Locale.GetString("RemoteDoc.Downloading") ?? "Downloading from {0}…", name);
            EditorViewModel.RemoteState = "downloading";
            var clock = System.Diagnostics.Stopwatch.StartNew();
            string copy;
            try
            {
                copy = await RemoteDocs.OpenAsync(id, listed, cts.Token);
            }
            catch (OperationCanceledException) when (cts.IsCancellationRequested)
            {
                Log.Debug($"remote open: {id.Path} called off (another file asked for)");
                return false;
            }
            catch (Exception ex)
            {
                if (cts == remoteOpen) { EditorViewModel.RemoteStatus = before; ShowRemoteStatusOfCurrent(); }
                Log.Debug($"remote open: {id.Path} not opened after {clock.ElapsedMilliseconds} ms: {ex.GetType().Name}: {ex.Message}");
                var why = ex is StorageException se ? Pages.SettingPages.CloudStorageEditor.Explain(se, name)
                    : ex is RemoteCredentialsMissingException ? string.Format(Locale.GetString("RemoteTree.NeedsSecret") ?? "{0}: enter the password again", name)
                    : Pages.SettingPages.CloudStorageEditor.ExplainOther(ex);
                if (cts == remoteOpen)
                    await AppContentDialog.Create(Locale.GetDialogString("ReadErrorTitle"),
                        string.Format(Locale.GetString("RemoteDoc.OpenFailed") ?? "{0} could not be opened from {1}: {2}", RemotePaths.NameOf(id.Path), name, why),
                        Locale.GetDialogString("Ok")).ShowAsync(AppViewModel.XamlRoot);
                return false;
            }
            finally { if (cts == remoteOpen) remoteOpen = null; }
            if (cts.IsCancellationRequested) return false;
            Log.Debug($"remote open: {id.LocationId}/{id.Path} ready in {clock.ElapsedMilliseconds} ms");
            // Its pictures beside it, for up to 5 s before it is shown (ones here already cost nothing); the rest after,
            // the document drawn again once they are here if it was not edited meanwhile (docs §3.1).
            var text = await File.ReadAllTextAsync(copy);
            var pictures = RemoteDocs.DownloadPicturesAsync(id, text, CancellationToken.None);
            await Task.WhenAny(pictures, Task.Delay(TimeSpan.FromSeconds(5)));
            if (cts.IsCancellationRequested) return false;
            var late = !pictures.IsCompleted;
            var opened = await OpenFile(copy, preview);
            ShowRemoteStatusOfCurrent();
            if (opened && late) _ = RedrawWhenPicturesCome(pictures, copy);
            return opened;
        }

        private async Task RedrawWhenPicturesCome(Task<int> pictures, string copy)
        {
            int came;
            try { came = await pictures; } catch (Exception) { return; }
            if (came == 0 || FilePath != copy || !EditorViewModel.Saved) return;
            Log.Debug($"remote open: {came} picture(s) came after it was shown; drawn again");
            ApplyDiskText(EditorViewModel.Markdown, keepHistory: true);
        }

        private void FollowWorkingCopy(string from, string to)
        {
            foreach (var tab in TabsViewModel?.Tabs?.Where(t => string.Equals(t.FilePath, from, StringComparison.OrdinalIgnoreCase)).ToList() ?? new())
                tab.FilePath = to;
            if (string.Equals(FilePath, from, StringComparison.OrdinalIgnoreCase))
            {
                Log.Debug($"remote: the document shown was renamed on the server; it follows ({Path.GetFileName(to)})");
                FilePath = to;
            }
        }

        /// <summary>
        /// Save as remote… (docs §3.5): a remote folder, a folder in it and a name picked; the document written as that
        /// file's working copy (as Save as writes any file: its relative pictures copied along) and uploaded only if
        /// nothing of the name is there - the tab is that remote document from then on. Not over one that is there.
        /// </summary>
        public async Task<bool> SaveAsRemote()
        {
            WireRemote();
            var target = await RemoteSaveAsDialog.PickAsync(AppViewModel.XamlRoot, FileName ?? "Untitled.md");
            var id = Services.RemoteIdentity.Of(target);
            var session = id == null ? null : RemoteLocations.Session(id.LocationId);
            if (session == null) return false;
            var name = session.ConnectionName is { Length: > 0 } n ? n : session.Location.Name;
            try
            {
                using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(30));
                if (await session.Run(RequestUse.Interactive, (c, t) => c.Stat(id.Path, t), cts.Token) != null)
                {
                    await AppContentDialog.Create(Locale.GetString("Error"), string.Format(Locale.GetString("RemoteTree.Exists") ?? "There is already one named {0} on {1}; nothing was replaced.", RemotePaths.NameOf(id.Path), name), Locale.GetDialogString("Ok")).ShowAsync(AppViewModel.XamlRoot);
                    return false;
                }
            }
            catch (Exception ex)
            {
                Log.Debug($"save as remote: {ex.GetType().Name}: {ex.Message}");
                await AppContentDialog.Create(Locale.GetString("Error"), ex is StorageException se ? Pages.SettingPages.CloudStorageEditor.Explain(se, name) : Pages.SettingPages.CloudStorageEditor.ExplainOther(ex), Locale.GetDialogString("Ok")).ShowAsync(AppViewModel.XamlRoot);
                return false;
            }
            var copy = RemoteDocs.Adopt(id, session.Location.Location.ConnectionId);
            var saved = await SaveAsTo(copy);
            if (saved == null) return false;
            Log.Debug($"save as remote: {id.LocationId}/{id.Path}");
            RemoteDocs.NoteSaved(copy, byHand: true);
            ShowRemoteStatusOfCurrent();
            return true;
        }

        /// <summary>A save of a working copy done: its upload asked for (by hand: at once; automatic: throttled).</summary>
        private void NoteRemoteSaved(string path, bool byHand)
        {
            if (!RemoteLocations.IsWorkingCopy(path)) return;
            WireRemote();
            RemoteDocs.NoteSaved(path, byHand);
        }

        /// <summary>The tabs of a remote document marked, and the status bar's words when it is the one shown; a conflict
        /// asked about at once when it is.</summary>
        private void ShowRemoteStatus(RemoteIdentity id, RemoteDocStatus status)
        {
            var copy = RemoteDocs.WorkingCopyOf(id);
            if (copy == null) return;
            foreach (var tab in TabsViewModel?.Tabs?.Where(t => string.Equals(t.FilePath, copy, StringComparison.OrdinalIgnoreCase)) ?? Enumerable.Empty<Models.DocumentTab>())
                tab.RemoteMark = status.Mark;
            if (!string.Equals(FilePath, copy, StringComparison.OrdinalIgnoreCase))
            {
                NoticeRemoteTrouble(id, status);
                return;
            }
            ShowRemoteStatusOfCurrent();
            if (status.State == RemoteDocState.Conflict) _ = ResolveRemoteConflictAsync(id);
        }

        // The troubles said once in the whole app (every window hears every change): the first window takes it.
        private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, byte> remoteNoticed = new();

        /// <summary>
        /// A document not shown here (another tab, or one closed while its upload went on) that will not go up by itself -
        /// a conflict, a refusal - said in the notifications with a way to open it (docs §3.3: closed tabs' uploads go on).
        /// </summary>
        private void NoticeRemoteTrouble(RemoteIdentity id, RemoteDocStatus status)
        {
            var key = id.AppPath + "|" + status.State;
            if (status.State is not (RemoteDocState.Conflict or RemoteDocState.NeedsAction)) { remoteNoticed.TryRemove(id.AppPath + "|" + RemoteDocState.Conflict, out _); remoteNoticed.TryRemove(id.AppPath + "|" + RemoteDocState.NeedsAction, out _); return; }
            if (!remoteNoticed.TryAdd(key, 0)) return;
            var session = RemoteLocations.Session(id.LocationId);
            var name = session?.ConnectionName is { Length: > 0 } n ? n : session?.Location.Name ?? "?";
            var ui = AppViewModel?.UIViewModel;
            if (ui == null) return;
            ui.ShowNotice(new Notice
            {
                Key = "remote:" + key,
                AutomationId = "RemoteTroubleNotice",
                Text = status.State == RemoteDocState.Conflict
                    ? string.Format(Locale.GetString("RemoteDoc.ConflictTitle") ?? "The file on {0} has been changed", name) + ": " + RemotePaths.NameOf(id.Path)
                    : string.Format(Locale.GetString("RemoteDoc.NotUploaded") ?? "Saved on this PC, not uploaded: {0} · Retry", Why(status.Error, name)) + " (" + RemotePaths.NameOf(id.Path) + ")",
                Where = RemotePaths.NameOf(id.Path),
                Actions = new[] { new NoticeAction { Text = Locale.GetString("Open"), AutomationId = "RemoteTroubleOpen", Run = () => _ = OpenFile(id.AppPath) } },
                InHistory = true,
            });
        }

        /// <summary>The status bar's remote words for the document shown (none for a local one).</summary>
        private void ShowRemoteStatusOfCurrent()
        {
            var id = RemoteIdentity;
            if (id == null) { EditorViewModel.RemoteStatus = null; EditorViewModel.RemoteState = null; return; }
            var status = RemoteDocs.StatusOf(id) ?? new RemoteDocStatus(RemoteDocState.Synced);
            if (TabsViewModel?.ActiveTab is { } active) active.RemoteMark = status.Mark;
            var session = RemoteLocations.Session(id.LocationId);
            var name = session?.ConnectionName is { Length: > 0 } n ? n : session?.Location.Name ?? "?";
            EditorViewModel.RemoteState = status.State switch
            {
                RemoteDocState.Synced => "synced",
                RemoteDocState.Uploading => "uploading",
                RemoteDocState.Conflict => "conflict",
                RemoteDocState.NeedsAction => "action",
                _ => status.Error != null ? "retrying" : "pending",
            };
            EditorViewModel.RemoteStatus = status.State switch
            {
                RemoteDocState.Synced => status.SavedAt is { } at
                    ? string.Format(Locale.GetString("RemoteDoc.SavedTo") ?? "Saved to {0} · {1}", name, at.ToLocalTime().ToString("t", Locale.Culture))
                    : string.Format(Locale.GetString("RemoteDoc.On") ?? "On {0}", name),
                RemoteDocState.Uploading => string.Format(Locale.GetString("RemoteDoc.Uploading") ?? "Uploading to {0}…", name),
                RemoteDocState.Conflict => string.Format(Locale.GetString("RemoteDoc.Conflict") ?? "Changed on {0}: you decide · Resolve…", name),
                RemoteDocState.NeedsAction => string.Format(Locale.GetString("RemoteDoc.NotUploaded") ?? "Saved on this PC, not uploaded: {0} · Retry", Why(status.Error, name)),
                _ when status.Error != null => string.Format(Locale.GetString("RemoteDoc.PendingBecause") ?? "Saved on this PC, waiting to upload ({0}; again at {1})", Why(status.Error, name),
                    (status.RetryAt ?? DateTimeOffset.Now).ToLocalTime().ToString("T", Locale.Culture)),
                _ => Locale.GetString("RemoteDoc.Pending") ?? "Saved on this PC, waiting to upload",
            };
        }

        /// <summary>A failure in the words the settings page uses (no status code, no method).</summary>
        private static string Why(Exception error, string name) => error switch
        {
            null => "",
            StorageException { Kind: StorageError.NotFound } => string.Format(Locale.GetString("RemoteDoc.Gone") ?? "{0} no longer has this file (renamed, moved or deleted?)", name),
            StorageException { Kind: StorageError.NoSpace } => string.Format(Locale.GetString("RemoteDoc.Full") ?? "{0} is full", name),
            StorageException { Kind: StorageError.TooLarge } => string.Format(Locale.GetString("RemoteDoc.TooLarge") ?? "the file is too large for {0}", name),
            StorageException { Kind: StorageError.Locked } => string.Format(Locale.GetString("RemoteDoc.Locked") ?? "the file is locked by another program on {0}", name),
            StorageException { Detail: "lie" } => string.Format(Locale.GetString("RemoteDoc.Lie") ?? "{0} answered saved, and it does not read back the same", name),
            StorageException se => Pages.SettingPages.CloudStorageEditor.Explain(se, name),
            RemoteCredentialsMissingException => string.Format(Locale.GetString("RemoteTree.NeedsSecret") ?? "{0}: enter the password again", name),
            _ => Pages.SettingPages.CloudStorageEditor.ExplainOther(error),
        };

        /// <summary>The status bar's remote words clicked: a conflict asked about, a failed upload tried again now.</summary>
        public void OnRemoteStatusClick()
        {
            var id = RemoteIdentity;
            if (id == null) return;
            var state = RemoteDocs.StatusOf(id)?.State;
            if (state == RemoteDocState.Conflict) _ = ResolveRemoteConflictAsync(id);
            else RemoteDocs.RetryNow(id);
        }

        /// <summary>
        /// The server has another version than this one was based on (docs §3.3): asked while the document is shown, as a
        /// change on disk is - Keep mine (theirs kept as a copy, mine uploaded over it), Reload (mine kept as a copy and one
        /// Ctrl+Z away, theirs in the editor), Cancel (the ! stays; the status bar's words ask again).
        /// </summary>
        public async Task ResolveRemoteConflictAsync(RemoteIdentity id)
        {
            if (remoteConflictOpen || id == null || RemoteIdentity != id) return;
            var theirs = RemoteDocs.TheirsOf(id);
            if (theirs == null) return;
            var session = RemoteLocations.Session(id.LocationId);
            var name = session?.ConnectionName is { Length: > 0 } n ? n : session?.Location.Name ?? "?";
            var path = FilePath;
            ContentDialogResult choice;
            remoteConflictOpen = true;
            saveConflictOpen = true;
            try
            {
                var dialog = AppContentDialog.Create(
                    string.Format(Locale.GetString("RemoteDoc.ConflictTitle") ?? "The file on {0} has been changed", name),
                    // Its own words: the local dialog's say "changed on disk" (seen in RT06's picture).
                    string.Format(Locale.GetDialogString("RemoteDoc.ConflictBody") ?? "The file has been changed on {0}, and your changes here are not uploaded yet. Neither is lost: the version you don't keep is saved as a copy in {1}, and after Reload, Ctrl+Z brings yours back.", name, AutoBackup.KeptFolder),
                    Locale.GetDialogString("Cancel") ?? "Cancel",
                    Locale.GetDialogString("KeepMine") ?? "Keep mine",
                    Locale.GetDialogString("Reload") ?? "Reload");
                dialog.DefaultButton = ContentDialogButton.Close;
                Microsoft.UI.Xaml.Automation.AutomationProperties.SetAutomationId(dialog, "RemoteConflictDialog");
                choice = await dialog.ShowAsync(AppViewModel.XamlRoot);
            }
            finally
            {
                remoteConflictOpen = false;
                saveConflictOpen = false;
            }
            if (FilePath != path) return;
            var theirText = Decode(theirs.Data);
            if (choice == ContentDialogResult.Primary)
            {
                // Mine over theirs: theirs kept first. What is in the editor now is saved (and so uploaded).
                var copied = await KeepVersion(path, theirText, KeptOnServer);
                RemoteDocs.KeepMine(id);
                NoteFileDecision("remoteKeptMine", path, "RemoteDoc.KeptMine", "Kept the text in the editor over the version on the server.", copied, copyFailed: copied == null);
                if (!EditorViewModel.Saved) await Save(false);
            }
            else if (choice == ContentDialogResult.Secondary)
            {
                var mine = await KeepVersion(path, EditorViewModel.Markdown, KeptUnsaved);
                var data = await RemoteDocs.TakeTheirsAsync(id);
                if (data == null || FilePath != path) return;
                ApplyDiskText(Decode(data), keepHistory: true);
                NoteFileDecision("remoteReloaded", path, "RemoteDoc.Reloaded", "Loaded the version on the server over your changes; Ctrl+Z brings them back.", mine, copyFailed: mine == null);
            }
            ShowRemoteStatusOfCurrent();
        }

        private const string KeptOnServer = "on the server";

        private static string Decode(byte[] data) =>
            TextFileFormat.Normalize(new UTF8Encoding(false).GetString(data).TrimStart('﻿'));

        // The newer versions said with reloading off (document and content): each said once, not every minute.
        private static readonly System.Collections.Generic.HashSet<string> remoteNewerSaid = new();
        private static bool FirstSaid(string key) { lock (remoteNewerSaid) return remoteNewerSaid.Add(key); }

        // The version check running, so two triggers at once ask once.
        private int remoteChecking;

        /// <summary>
        /// The shown remote document's version looked at (shown, every minute, the window back; a background request): a
        /// newer one loaded when nothing here waits (the old text one Ctrl+Z away), a conflict asked about when something
        /// does, its disappearance said.
        /// </summary>
        /// <param name="load">Load a newer version (Reload, or reloading on in Settings); else it is only said, with Reload.</param>
        private async Task CheckRemoteAsync(string why, bool? load = null)
        {
            var id = RemoteIdentity;
            if (id == null || Interlocked.Exchange(ref remoteChecking, 1) == 1) return;
            var path = FilePath;
            try
            {
                using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(60));
                var (result, theirs) = await RemoteDocs.CheckAsync(id, !EditorViewModel.Saved, cts.Token, load ?? SettingsViewModel.AutoReload);
                if (result != RemoteCheck.Unchanged) Log.Debug($"remote check ({why}): {id.Path}: {result}");
                if (FilePath != path) return;
                if (result != RemoteCheck.NewerOnServer) AppViewModel?.UIViewModel?.HideNotice("remote:newer:" + id.AppPath);
                if (result == RemoteCheck.ChangedRemotely && theirs != null)
                {
                    ApplyDiskText(Decode(theirs), keepHistory: true);
                    NoteFileDecision("remoteUpdated", path, "RemoteDoc.Updated", "A newer version on the server was loaded; Ctrl+Z brings the one before back.");
                }
                else if (result == RemoteCheck.NewerOnServer && theirs != null && FirstSaid(id.AppPath + "|" + Common.SimpleHash(Decode(theirs))))
                {
                    // Reloading is off (as for a file on this PC, nothing is loaded by itself): said, with Reload.
                    var session = RemoteLocations.Session(id.LocationId);
                    var name = session?.ConnectionName is { Length: > 0 } n ? n : session?.Location.Name ?? "?";
                    AppViewModel?.UIViewModel?.ShowNotice(new Notice
                    {
                        Key = "remote:newer:" + id.AppPath,
                        AutomationId = "RemoteNewerNotice",
                        Text = string.Format(Locale.GetDialogString("RemoteDoc.NewerOnServer") ?? "A newer version of this file is on {0}.", name),
                        Where = RemotePaths.NameOf(id.Path),
                        Actions = new[] { new NoticeAction { Text = Locale.GetDialogString("Reload") ?? "Reload", AutomationId = "RemoteNewerReload", Run = () =>
                        {
                            if (RemoteIdentity?.AppPath == id.AppPath) _ = CheckRemoteAsync("reload", load: true);
                            else _ = OpenFile(id.AppPath);
                        } } },
                        InHistory = true,
                    });
                }
                else if (result == RemoteCheck.Gone)
                {
                    var session = RemoteLocations.Session(id.LocationId);
                    var name = session?.ConnectionName is { Length: > 0 } n ? n : session?.Location.Name ?? "?";
                    NoteFileLine("remoteGone", RemotePaths.NameOf(id.Path), string.Format(Locale.GetString("RemoteDoc.Gone") ?? "{0} no longer has this file (renamed, moved or deleted?)", name));
                }
            }
            catch (OperationCanceledException) { }
            catch (Exception ex) { Log.Debug($"remote check: {ex.GetType().Name}: {ex.Message}"); }
            finally { Interlocked.Exchange(ref remoteChecking, 0); }
        }

        /// <summary>The document shown changed (a tab, an open): its remote words, a conflict waiting asked about, its
        /// version looked at.</summary>
        private void OnRemoteDocumentShown()
        {
            if (!RemoteLocations.IsWorkingCopy(FilePath)) { EditorViewModel.RemoteStatus = null; EditorViewModel.RemoteState = null; return; }
            WireRemote();
            ShowRemoteStatusOfCurrent();
            var id = RemoteIdentity;
            if (RemoteDocs.StatusOf(id)?.State == RemoteDocState.Conflict) dispatcherQueue?.TryEnqueueSafe(() => _ = ResolveRemoteConflictAsync(id));
            else _ = CheckRemoteAsync("shown");
        }
    }
}
