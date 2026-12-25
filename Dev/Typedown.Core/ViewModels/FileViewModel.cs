using Microsoft.Extensions.DependencyInjection;
using Newtonsoft.Json.Linq;
using PropertyChanged;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Reactive;
using System.Reactive.Disposables;
using System.Reactive.Linq;
using System.Threading;
using System.Threading.Tasks;
using Typedown.Core.Controls;
using Typedown.Core.Controls.DialogControls;
using Typedown.Core.Interfaces;
using Typedown.Core.Models;
using Typedown.Core.Services;
using Typedown.Core.Utilities;
using Windows.ApplicationModel.Core;
using Windows.Storage.Pickers;
using Windows.System;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Typedown.Core.ViewModels
{
    public sealed partial class FileViewModel : INotifyPropertyChanged, IDisposable
    {
        public IServiceProvider ServiceProvider { get; }

        public AppViewModel AppViewModel => ServiceProvider.GetService<AppViewModel>();

        public SettingsViewModel SettingsViewModel => ServiceProvider.GetService<SettingsViewModel>();

        public EditorViewModel EditorViewModel => ServiceProvider.GetService<EditorViewModel>();

        public EventCenter EventCenter => ServiceProvider.GetService<EventCenter>();

        public RemoteInvoke RemoteInvoke => ServiceProvider.GetService<RemoteInvoke>();

        public AccessHistory AccessHistory => ServiceProvider.GetService<AccessHistory>();

        public HomeViewModel Home => ServiceProvider.GetService<HomeViewModel>();

        public string WorkFolder { get; private set; } = null;

        /// <summary>True when the user chose the workspace folder (Open Folder), false when it was restored at startup.</summary>
        public bool WorkFolderIsExplicit { get; private set; }

        /// <summary>
        /// The folder the side pane's tree shows, set by the tree; null before it was first shown. It can differ from
        /// <see cref="WorkFolder"/>: unless a folder was opened, the tree follows the document in front.
        /// </summary>
        public string FolderTreeRoot { get; set; }

        /// <summary>
        /// The remote folder the side bar shows (a <see cref="Utilities.RemotePaths"/> name: a location and a folder under
        /// it), chosen in the side bar's root menu; null while it shows a local folder. Like an opened folder, a choice the
        /// tabs do not take away (docs/remote-tree-design.md §1).
        /// </summary>
        public string RemoteRoot { get; private set; }

        /// <summary>The side bar rooted at a remote folder (its root menu, Set as root, Settings > Cloud storage).</summary>
        public void OpenRemoteFolder(string remotePath)
        {
            if (!Utilities.RemotePaths.IsRemote(remotePath)) return;
            WorkFolderIsExplicit = true;
            RemoteRoot = remotePath;
            // Among the recent folders: offered again in the root menu, and opened again at the next start (OpenLast).
            _ = AccessHistory.RecordFolderHistory(remotePath);
            AppViewModel.UIViewModel.ShowSidePane(0);
        }

        /// <summary>The remote root given up (its location removed): the tree goes back to the local folder it had.</summary>
        public void CloseRemoteFolder()
        {
            RemoteRoot = null;
            WorkFolderIsExplicit = !string.IsNullOrEmpty(WorkFolder);
        }

        /// <summary>Raised after a document was loaded from disk (not on tab switches); <c>preview</c> = single-click open.</summary>
        public event Action<string, bool> FileOpened;

        [OnChangedMethod(nameof(OnFilePathChanged))]
        public string FilePath { get; private set; } = null;

        public string ImageBasePath => TabsViewModel?.ActiveView is { } view ? view.BasePath ?? SettingsViewModel.DefaultImageBasePath
            : string.IsNullOrEmpty(FilePath) ? SettingsViewModel.DefaultImageBasePath : Path.GetDirectoryName(FilePath);

        /// <summary>
        /// A read-only view is shown (TabsViewModel.ShowView: a comparison), not a document: nothing of the document's
        /// own - a save, an export, a print, an upload - is done from it. Said in the log when asked for.
        /// </summary>
        private bool ViewShown(string what)
        {
            if (TabsViewModel?.ActiveView == null) return false;
            Log.Debug($"{what}: a read-only view is shown, not a document; nothing done");
            return true;
        }

        public string FileName => Path.GetFileName(FilePath);

        public Command<Unit> NewFileCommand { get; } = new();

        public Command<Unit> NewFromClipboardCommand { get; } = new();
        public Command<string> NewWindowCommand { get; } = new();
        public Command<string> OpenFileCommand { get; } = new();
        public Command<string> OpenFolderCommand { get; } = new();
        public Command<Unit> NewFolderCommand { get; } = new();
        /// <summary>File > Open recent > Clear recent files: the files only (the folders have their own entry).</summary>
        public Command<Unit> ClearHistoryCommand { get; } = new();
        /// <summary>File > Open recent > Folders > Clear recent folders.</summary>
        public Command<Unit> ClearFolderHistoryCommand { get; } = new();
        /// <summary>Settings > General > Data > Clear recent: files and folders.</summary>
        public Command<Unit> ClearAllHistoryCommand { get; } = new();
        public Command<Unit> SaveCommand { get; } = new();
        public Command<Unit> SaveAsCommand { get; } = new();

        /// <summary>File > Save as remote…: the document becomes a file in one of the side bar's remote folders.</summary>
        public Command<Unit> SaveAsRemoteCommand { get; } = new();
        public Command<Unit> ImportCommand { get; } = new();
        public Command<ExportConfig> ExportCommand { get; } = new();

        /// <summary>File > Quick Open (Ctrl+P). A command, not a click: a menu entry's shortcut runs its command.</summary>
        public Command<Unit> QuickOpenCommand { get; } = new();

        /// <summary>File > Check Document.</summary>
        public Command<Unit> CheckDocumentCommand { get; } = new();
        public Command<Unit> PrintCommand { get; } = new();
        public Command<Unit> ShareToHedgeDocCommand { get; } = new();
        public Command<Unit> UploadLocalImagesCommand { get; } = new();
        public Command<Unit> ExitCommand { get; } = new();

        private readonly DispatcherTimer saveFileTimer = new();
        private readonly SemaphoreSlim saveLock = new(1, 1);
        private bool saveTimerRunning;

        // The active document's backup this window last wrote: its file and the text's hash. The next tick with the same
        // text skips the write (P2: a 300,000-character unsaved document was rewritten every five seconds, about 220 MB an
        // hour), as background tabs already did by their BackupHash.
        private (string File, ulong Hash) lastActiveBackup;

        private readonly DispatcherTimer fileReloadTimer = new();

        private FileSystemWatcher fileWatcher;

        private Microsoft.UI.Dispatching.DispatcherQueue dispatcherQueue;

        private DateTime ignoreExternalChangeUntil = DateTime.MinValue;

        private bool reloadDialogOpened;
        // A save by hand asking what to do about a change on disk it found (AskSaveOverChange).
        private bool saveConflictOpen;

        public AutoBackup AutoBackup => ServiceProvider.GetService<AutoBackup>();

        public IMarkdownEditor MarkdownEditor => ServiceProvider.GetService<IMarkdownEditor>();

        private readonly CompositeDisposable disposables = new();

        public FileViewModel(IServiceProvider serviceProvider)
        {
            ServiceProvider = serviceProvider;
            // A plain text file (.txt, .text, .log) shown: in source mode with no Markdown parsed (SettingsViewModel.
            // PlainTextShown). Set as the path changes - an open, a tab switched to, a new document, Save as - which is
            // before the text is handed to the page, so the visual editor never takes a plain text file in.
            this.WhenPropertyChanged(nameof(FilePath)).Subscribe(_ => SettingsViewModel.PlainTextShown = FileTypeHelper.IsPlainTextDocument(FilePath));
            // A document the app ships to be read ("What's new") is shown in reading mode, the reader's own mode back
            // when another is shown (SettingsViewModel.ReadingHeld).
            this.WhenPropertyChanged(nameof(FilePath)).Subscribe(_ => SettingsViewModel.ReadingHeld = Services.WhatsNew.IsShippedCopy(FilePath));
            // New, as the reader asks for it (the + button, the menu, Ctrl+N): the keyboard goes to the new document. The
            // + button kept it, and the letters typed next went nowhere until a click in the text.
            // A new tab is for writing: no home page on it unless Settings > General > On startup asks for one there too.
            NewFileCommand.OnExecute.Subscribe(async _ =>
            {
                await NewFileFun();
                if (SettingsViewModel.ShowHomeOnNewTab) Home?.Show(); else Home?.Hide();
                MarkdownEditor?.FocusEditorInPlace();
            });
            NewFromClipboardCommand.OnExecute.Subscribe(async _ => await NewFromClipboardAsync());
            OpenFileCommand.OnExecute.Subscribe(async x => await OpenFile(x));
            OpenFolderCommand.OnExecute.Subscribe(async x => await OpenFolder(x));
            SaveAsCommand.OnExecute.Subscribe(async _ => { if (!ViewShown("save as")) await SaveAs(); });
            SaveAsRemoteCommand.OnExecute.Subscribe(async _ => { if (!ViewShown("save as remote")) await SaveAsRemote(); });
            SaveCommand.OnExecute.Subscribe(async _ => { if (!ViewShown("save")) await Save(); });
            ExitCommand.OnExecute.Subscribe(_ => Exit());
            // "Clear recent files" cleared the folders too, which it does not say: each list has its own entry now.
            ClearHistoryCommand.OnExecute.Subscribe(x => { _ = AccessHistory.ClearFileHistory(); });
            ClearFolderHistoryCommand.OnExecute.Subscribe(x => { _ = AccessHistory.ClearFolderHistory(); });
            ClearAllHistoryCommand.OnExecute.Subscribe(x => { _ = AccessHistory.ClearHistory(); });
            ExportCommand.OnExecute.Subscribe(config => { if (!ViewShown("export")) Export(config); });
            QuickOpenCommand.OnExecute.Subscribe(_ => QuickOpen());
            CheckDocumentCommand.OnExecute.Subscribe(_ => { if (!ViewShown("check document")) CheckDocument(); });
            PrintCommand.OnExecute.Subscribe(_ => { if (!ViewShown("print")) Print(); });
            ShareToHedgeDocCommand.OnExecute.Subscribe(_ => { if (!ViewShown("share")) ShareToHedgeDoc(); });
            UploadLocalImagesCommand.OnExecute.Subscribe(async _ => { if (!ViewShown("upload images")) await UploadLocalImages(); });
            ImportCommand.OnExecute.Subscribe(_ => Import());
            RemoteInvoke.Handle<JToken, bool>("ExportCallback", ExportCallback);
            RemoteInvoke.Handle<JToken, bool>("PrintHTML", PrintHTML);
            // The page printing itself (window.print) and done: the print preview's margins white meanwhile.
            RemoteInvoke.Handle<JToken, bool>("Printing", args =>
            {
                MarkdownEditor?.SetPrinting(args?["printing"]?.Value<bool>() == true);
                return true;
            });
            saveFileTimer.Interval = TimeSpan.FromSeconds(5);
            saveFileTimer.Tick += SaveFileTimerTick;
            saveFileTimer.Start();
            dispatcherQueue = Microsoft.UI.Dispatching.DispatcherQueue.GetForCurrentThread();
            fileReloadTimer.Interval = TimeSpan.FromMilliseconds(400);
            fileReloadTimer.Tick += FileReloadTimerTick;
            disposables.Add(SettingsViewModel.WhenPropertyChanged(nameof(SettingsViewModel.AutoReload)).Subscribe(_ => StartWatchFile()));
            _ = dispatcherQueue.RunIdleAsync(() => OnStartup());
        }

        private async void SaveFileTimerTick(object sender, object e)
        {
            if (disposables.IsDisposed || saveTimerRunning)
            {
                return;
            }
            saveTimerRunning = true;
            try
            {
                // Written off the UI thread: every few seconds while the caret moves, and a slow disk held the typing.
                _ = Task.Run(CursorMemory.Flush);
                // Between two documents (an open's backup question is up): the editor's text is the one before's and the
                // window's state on its way to the next one's - nothing of the document shown is saved or backed up
                // (A5). The tabs in the background are their own snapshots: backed up as ever.
                if (arrival.Pending)
                {
                    await BackupDirtyBackgroundTabsAsync();
                    return;
                }
                // The tabs and the one shown, written when they changed: a shutdown or a crash brings them back (P13).
                try { TabsViewModel?.SaveSessionIfChanged(); }
                catch (Exception ex) { Log.Debug($"session: {ex.Message}"); }
                if (SettingsViewModel.AutoSave)
                {
                    EditorViewModel.AutoSavedSucc = await AutoSaveFile();
                    if (!EditorViewModel.AutoSavedSucc)
                        await AutoBackupFile();
                }
                else
                {
                    await AutoBackupFile();
                }
                // Background tabs are never auto-saved, so back up their dirty ones every tick regardless of the
                // active document's auto-save result.
                await BackupDirtyBackgroundTabsAsync();
            }
            catch (Exception ex)
            {
                // Every five seconds: a failure is logged and the next tick tries again (out of the timer's handler it
                // ended the app).
                Log.Debug($"save timer: {ex}");
            }
            finally
            {
                saveTimerRunning = false;
            }
        }

        public async Task<bool> AutoSaveFile()
        {
            try
            {
                // Not while the reader is asked what to do about a change on disk: written then, the save put their text
                // over the other version before they answered (and a Reload swapped the two).
                if (reloadDialogOpened || saveConflictOpen || arrival.Pending)
                    return false;
                if (SettingsViewModel.AutoSave && EditorViewModel.FileLoaded && (EditorViewModel.FileHash != EditorViewModel.CurrentHash) && FilePath != null)
                    return await Save(false, automatic: true);
                return FilePath != null;
            }
            catch
            {
                return false;
            }
        }

        /// <summary>One backup pass now, as the save timer does (for the automation test host).</summary>
        public async Task<bool> BackupNowAsync()
        {
            var ok = await AutoBackupFile();
            await BackupDirtyBackgroundTabsAsync();
            return ok;
        }

        /// <summary>
        /// Every unsaved document backed up now, for a window closing that keeps them (Settings > Keep unsaved changes when
        /// closing): true when each one is on disk as it is - the next start brings them back - false when one is not.
        /// </summary>
        public async Task<bool> KeepUnsavedAsync()
        {
            var ok = await AutoBackupFile();
            await BackupDirtyBackgroundTabsAsync();
            var tabs = TabsViewModel;
            if (tabs != null)
                foreach (var tab in tabs.Tabs)
                    if (tab != tabs.ActiveTab && !tab.Saved && WorthBackup(tab.FilePath, tab.Markdown) && tab.BackupHash != tab.CurrentHash)
                        ok = false;
            Log.Debug($"keep unsaved on close: {(ok ? "every unsaved document backed up" : "one could not be backed up; asking")}");
            return ok;
        }

        /// <summary>Whether the save timer is in a tick (a tick that never finishes stops all later backups).</summary>
        public bool SaveTimerBusy => saveTimerRunning;

        /// <summary>
        /// Whether unsaved text is backed up: a file's always, emptied or blank too - that is a change from the disk, and
        /// skipped it was lost (the backup deleted, or an older one kept) and the file came back as it was (the audit's
        /// A04); an untitled document's only when it holds something (an emptied new document is nothing to bring back).
        /// </summary>
        private static bool WorthBackup(string path, string text) => !string.IsNullOrEmpty(path) || !string.IsNullOrWhiteSpace(text);

        private async Task<bool> AutoBackupFile()
        {
            // Between two documents (DocumentArrival): no backup is written or deleted under either one's name.
            if (arrival.Pending) return true;
            var active = TabsViewModel?.ActiveTab;
            // A read-only view (a comparison): no document, nothing of it to back up or to delete.
            if (active?.View != null) return true;
            if (EditorViewModel.FileHash != EditorViewModel.CurrentHash && WorthBackup(FilePath, EditorViewModel.Markdown))
            {
                var backedHash = EditorViewModel.CurrentHash;
                var op = DocumentOperation.Of(TabsViewModel, active);
                // Unchanged since the last write, and that file still there (a save or a discard deletes it): nothing to do.
                var file = AutoBackup.GetBackupFilePath(FilePath, active?.DocumentId);
                if (lastActiveBackup.File == file && lastActiveBackup.Hash == backedHash && File.Exists(file))
                {
                    if (active != null) active.BackupHash = backedHash;
                    return true;
                }
                var ok = await AutoBackup.Backup(FilePath, EditorViewModel.Markdown, active?.DocumentId);
                lastActiveBackup = ok ? (file, backedHash) : default;
                // Keep the active tab's BackupHash in step with what is on disk, so the invariant still holds when
                // this tab later becomes a background one (see BackupDirtyBackgroundTabsAsync) - in the document backed
                // up, not one the tab was given meanwhile.
                if (ok && active != null && op.SameDocument) active.BackupHash = backedHash;
                return ok;
            }
            AutoBackup.DeleteBackup(FilePath, active?.DocumentId);
            lastActiveBackup = default;
            if (active != null) active.BackupHash = 0;
            return true;
        }

        // Background tabs are snapshots the live editor does not hold, so a crash would lose their unsaved edits.
        // This runs every save tick regardless of whether the active document's auto-save ran or succeeded — the
        // active save never touches the other tabs. Each dirty background tab is backed up - a titled one keyed by
        // its path, which recovery matches on reopen, an untitled one by its document id, which the next start
        // recovers (RecoverUntitledBackupsAsync) - skipping ones unchanged since their last backup.
        private async Task BackupDirtyBackgroundTabsAsync()
        {
            var tabs = TabsViewModel;
            if (tabs == null) return;
            foreach (var tab in tabs.Tabs.ToList())
            {
                if (tab == tabs.ActiveTab || tab.View != null)
                    continue;
                if (!tab.Saved && WorthBackup(tab.FilePath, tab.Markdown))
                {
                    // Capture text and its hash together before the await; switching into this tab, editing and
                    // switching away could otherwise update the snapshot to a hash that never reached disk.
                    var text = tab.Markdown;
                    var backedHash = tab.CurrentHash;
                    if (backedHash != tab.BackupHash && await AutoBackup.Backup(tab.FilePath, text, tab.DocumentId))
                        tab.BackupHash = backedHash;
                }
                else if (tab.Saved && tab.BackupHash != 0)
                {
                    AutoBackup.DeleteBackup(tab.FilePath, tab.DocumentId);
                    tab.BackupHash = 0;
                }
            }
        }

        public TabsViewModel TabsViewModel => ServiceProvider.GetService<TabsViewModel>();

        // A tab given another document (a file opened into it, a new one): the views of the one it held go (a comparison
        // of its versions shows texts of a document no longer there).
        private void BecomeNewDocument(Models.DocumentTab tab)
        {
            if (tab == null) return;
            TabsViewModel?.CloseViewsOf(tab);
            tab.BecomeNewDocument();
        }

        /// <summary>Used by <see cref="TabsViewModel"/> when restoring a background tab into the editor.</summary>
        internal void SetFilePathFromTab(string path) => FilePath = path;

        /// <summary>
        /// Hash of the raw text last read from or written to disk. The editor normalizes the document on import, so
        /// <c>EditorViewModel.FileHash</c> (hash of the normalized text) can differ from the disk content even when
        /// nothing changed; comparing against this avoids false "file changed" prompts.
        /// </summary>
        internal ulong DiskHash { get; set; }

        // What this window wrote to each file lately, oldest first: a file found holding one of these, not the last, was put
        // back by something else - a sync folder (Synology Drive took a save's rename for a delete and an add, failed to
        // read the file, and wrote the NAS's older copy over it 17 s later; reloaded, the reader's last words were gone -
        // the user's hp88, 2026-11-26).
        private readonly Dictionary<string, List<(ulong Hash, DateTime At)>> written = new(StringComparer.OrdinalIgnoreCase);

        private void NoteWritten(string path, ulong hash)
        {
            if (string.IsNullOrEmpty(path)) return;
            if (!written.TryGetValue(path, out var list)) written[path] = list = new();
            list.RemoveAll(w => w.Hash == hash);
            list.Add((hash, DateTime.Now));
            if (list.Count > 20) list.RemoveAt(0);
        }

        /// <summary>When this window wrote <paramref name="hash"/> to the file before its last write, or null.</summary>
        internal DateTime? WrittenBefore(string path, ulong hash)
        {
            if (string.IsNullOrEmpty(path) || !written.TryGetValue(path, out var list) || list.Count < 2) return null;
            var at = list.FindIndex(w => w.Hash == hash);
            return at >= 0 && at < list.Count - 1 ? list[at].At : null;
        }

        /// <summary>After a tab switch the file was not watched; check the disk copy once.</summary>
        internal async Task CheckExternalChangeAfterSwitch()
        {
            if (string.IsNullOrEmpty(FilePath) || !SettingsViewModel.AutoReload) return;
            await HandleExternalFileChange();
        }

        private async Task NewFileFun(bool postMessage = true, bool inNewTab = true, string initialText = null, CursorState initialCursor = null)
        {
            // Keys typed from here on are for the new document (see HoldInput); the document left keeps its latest edits,
            // as on a tab switch.
            var hold = postMessage ? EditorViewModel.HoldInput() : 0;
            try
            {
                if (postMessage) await EditorViewModel.FlushBeforeTabChangeAsync();
                await NewFileCore(postMessage, inNewTab, initialText, initialCursor);
            }
            finally
            {
                if (hold != 0) EditorViewModel.ReleaseInput(hold);
            }
        }

        private async Task NewFileCore(bool postMessage, bool inNewTab, string initialText = null, CursorState initialCursor = null)
        {
            // Tabs (upstream #73): a new document opens in its own tab unless the current one is a pristine untitled tab.
            // Never into a read-only view's tab (a comparison): it is no document.
            if ((inNewTab || TabsViewModel?.ActiveView != null) && TabsViewModel != null && !TabsViewModel.IsActiveTabBlank)
                TabsViewModel.BeginNewTab();
            else if (!await AskToSave())
                return;
            else
                BecomeNewDocument(TabsViewModel?.ActiveTab);
            // Until the new document is in place the editor holds the one before (DocumentArrival): nothing of it is saved
            // or backed up meanwhile - the backup question below is a wait.
            using var arriving = arrival.Begin(null);
            // The new document (Services.DocumentOperation).
            var op = DocumentOperation.Of(TabsViewModel);
            string backup = null;
            // A text asked for (a template) is not traded for an untitled backup: that one stays for the next plain New.
            if (initialText == null && AppViewModel.GetInstances().Where(x => x != AppViewModel).All(x => !string.IsNullOrEmpty(x.FileViewModel.FilePath)))
            {
                backup = await CheckBackup(null, Common.SimpleHash(Common.DefaultMarkdwn));
            }
            // Another tab shown meanwhile: the new document's text does not go into its editor. Its own tab, put away before
            // it had a text, is given the blank one.
            if (!op.Shown)
            {
                Log.Debug("new document: another tab was shown while a backup was asked about; left blank");
                if (op.SameDocument && op.Tab != null)
                {
                    // Put away with the window's state of the document before (its path among it): untitled, as it is.
                    op.Tab.FilePath = null;
                    op.Tab.FileFormat = TextFileFormat.Default;
                    op.Tab.Markdown = Common.DefaultMarkdwn;
                    op.Tab.CurrentHash = op.Tab.FileHash = Common.SimpleHash(Common.DefaultMarkdwn);
                    op.Tab.Saved = true;
                }
                return;
            }
            // The new document in place, in one step (as an open's file is): no path, the default format and hash, its text.
            FilePath = null;
            FileFormat = TextFileFormat.Default;
            EditorViewModel.FileHash = Common.SimpleHash(Common.DefaultMarkdwn);
            // A text asked for is as an untitled document recovered is: in the editor as its own, not saved, kept by backups.
            ApplyLoadedState(backup ?? initialText ?? Common.DefaultMarkdwn, fromBackup: backup != null || initialText != null);
            arriving.Dispose();
            if (postMessage)
            {
                EditorViewModel.PostLoadFile(EditorViewModel.Markdown, backup == null ? initialCursor : null);
            }
            EditionHooks.ReportActivity(ActivityKind.DocumentShown, AppViewModel);
        }

        /// <param name="preview">Single-click open from the file tree: reuse the current preview tab instead of adding one.</param>
        public async Task<bool> OpenFile(string filePath = null, bool preview = false)
        {
            // The picker says in the log what asked for it (FilePickersExtensions.ShowAsync).
            filePath ??= await AppViewModel.MainWindow.PickMarkdownFileAsync();
            if (filePath == null)
                return false;
            if (preview) LogPreviewOpen(filePath);
            // A remote file (the side bar, a recent file, a favourite): through its working copy (FileViewModel.Remote).
            if (RemotePaths.IsRemote(filePath)) return await OpenRemoteFile(filePath, preview);
            return await LoadFile(filePath, true, true, preview);
        }

        // A single-click open (into the current tab) and what asked for it: a file opened that nobody clicked (a drag in the
        // side bar, the user's list 74) is told by its caller.
        internal static void LogPreviewOpen(string path)
        {
            var frames = new System.Diagnostics.StackTrace(2, false).GetFrames().Select(f => f.GetMethod()).Where(m => m != null)
                .Select(m => $"{m.DeclaringType?.Name}.{m.Name}").Where(n => !n.StartsWith("AsyncMethodBuilderCore") && !n.StartsWith("AsyncTaskMethodBuilder")).Take(6);
            Log.Debug($"open in the current tab: {Path.GetFileName(path)}, from {string.Join(" < ", frames)}");
        }

        public async Task<bool> OpenFolder(string folderPath = null)
        {
            folderPath ??= await AppViewModel.MainWindow.PickMarkdownFolderAsync();
            if (folderPath == null)
                return false;
            if (!await LoadFolder(folderPath, explicitRoot: true))
                return false;
            AppViewModel.UIViewModel.ShowSidePane(0);
            return true;
        }

        // Files asked to be read, counted: a read that ends after a later one began into the same tab is not shown.
        private int openRequests;

        // An open or a new document on its way into the editor (Services.DocumentArrival): nothing is saved or backed up
        // from the editor meanwhile.
        private readonly DocumentArrival arrival = new();

        // Files are opened one at a time, in the order asked. Asked at the same moment (several files opened from Explorer,
        // each handed over by a launch of its own; the automation's document.open), each put a tab of its own in front and
        // read its file, and by the time a read ended another one's tab was shown: A08's guard below dropped every one but
        // the last (hp job 586: seven of eight). A tab the reader shows meanwhile still drops the open, as A08 has it.
        private readonly System.Threading.SemaphoreSlim openQueue = new(1, 1);

        private async Task<bool> LoadFile(string path, bool skipSavedCheck = false, bool postMessage = true, bool preview = false)
        {
            await openQueue.WaitAsync();
            try { return await LoadFileNow(path, skipSavedCheck, postMessage, preview); }
            finally { openQueue.Release(); }
        }

        private async Task<bool> LoadFileNow(string path, bool skipSavedCheck, bool postMessage, bool preview)
        {
            DocumentTab startedTab = null;
            try
            {
                if (TryGetOpenedWindow(path, out var window) && window != AppViewModel.MainWindow)
                {
                    _ = AppViewModel.XamlRoot?.Content?.DispatcherQueue?.RunIdleAsync(() => { PInvoke.SetForegroundWindow(window); });
                    return false;
                }
                // A file not there whose save was cut off part way is put back from what the save left beside it.
                if (!File.Exists(path)) await PutBackUnfinishedSave(path);
                // A recent file that is not there stays in the list (greyed out): a network drive or a USB stick may only
                // be unplugged. The reader removes it if it is gone for good.
                if (!File.Exists(path))
                    throw new FileNotFoundException("File does not exist.");
                // Tabs: an already open file just becomes active; anything else opens beside the current document
                // (reusing a pristine untitled tab), so the old document never needs a save prompt here.
                if (TabsViewModel?.FindByPath(path) is DocumentTab existing)
                {
                    await TabsViewModel.SwitchTo(existing);
                    if (!preview) existing.IsPreview = false; // double-click / explicit open pins a preview tab
                    return true;
                }
                var openedAt = System.Diagnostics.Stopwatch.StartNew();
                string text;
                long readMs;
                // From here until the file is in place the editor holds the document before (DocumentArrival): nothing is
                // saved or backed up from it, under this file's name or the other's.
                using (arrival.Begin(path))
                {
                    if (TabsViewModel != null && !(preview ? TabsViewModel.CanReuseActiveTabForPreview : TabsViewModel.IsActiveTabBlank))
                        startedTab = TabsViewModel.BeginNewTab();
                    // The tab the file goes into: the one begun for it, or the one shown that it reuses.
                    var openingTab = startedTab ?? TabsViewModel?.ActiveTab;
                    var request = ++openRequests;
                    TextFileFormat format;
                    (text, format) = await TextFileFormat.ReadAsync(path);
                    // A later file asked into the same tab meanwhile (a preview tab, A then B clicked): the one asked last is
                    // shown - B read first and A after put A back over it (the 2026-11-11 recheck of A08).
                    if (startedTab == null && request != openRequests && TabsViewModel?.ActiveTab == openingTab)
                    {
                        Log.Debug($"open {System.IO.Path.GetFileName(path)}: another file was asked into this tab while it was read; not opened");
                        return false;
                    }
                    // Another tab shown while the file was read (a slow disk, a share): the file is not put into it - it took
                    // that tab's path, text and undo history and marked it saved (the audit's A08). The open is dropped, and a
                    // tab begun for it with it.
                    if (TabsViewModel != null && TabsViewModel.ActiveTab != openingTab)
                    {
                        Log.Debug($"open {System.IO.Path.GetFileName(path)}: another tab was shown while it was read; not opened");
                        TabsViewModel.DropNewTab(startedTab);
                        return false;
                    }
                    EditionHooks.ReportDocumentOnDisk(path, text, written: false);
                    // Read: the reused tab now holds another document.
                    if (startedTab == null) BecomeNewDocument(TabsViewModel?.ActiveTab);
                    var op = DocumentOperation.Of(TabsViewModel, openingTab);
                    readMs = openedAt.ElapsedMilliseconds;
                    var fileHash = Common.SimpleHash(text);
                    // The backup asked about before anything of the window is the file's: the question is a wait (a dialog
                    // that can stay up for minutes), and with the path and hashes the file's already and the text still the
                    // document before's, the save timer wrote that text into this file and deleted its backup (A5).
                    // A remote document is recorded by its remote path, never its working copy's.
                    _ = AccessHistory.RecordFileHistory(ShownPathOf(path));
                    var backup = await CheckBackup(path, fileHash);
                    // Another tab shown while the backup was asked about (an automation's switch): nothing of the file goes into
                    // the editor - it belongs to that tab now. Its own tab was put away without the file's text: given the
                    // path and read again when it is shown (Pending), not saved with another text in it.
                    if (!op.Shown)
                    {
                        Log.Debug($"open {System.IO.Path.GetFileName(path)}: another tab was shown while the backup was asked about; read when shown");
                        if (op.SameDocument && op.Tab != null)
                        {
                            op.Tab.FilePath = path;
                            op.Tab.Pending = true;
                        }
                        return false;
                    }
                    // The file in place, in one step - no wait from here to the text: the path, the format, the hashes and
                    // the text are one document's at every moment a save or a backup can look.
                    FileFormat = format;
                    EditorViewModel.FirstStart = false;
                    EditorViewModel.FileHash = fileHash;
                    DiskHash = fileHash;
                    FilePath = path;
                    ApplyLoadedState(backup ?? text, fromBackup: backup != null);
                }
                if (postMessage)
                {
                    var cursor = SettingsViewModel.RememberCursorPosition ? CursorMemory.Get(path) : null;
                    EditorViewModel.PostLoadFile(EditorViewModel.Markdown, cursor);
                }
                if (TabsViewModel != null)
                    TabsViewModel.ActiveTab.IsPreview = preview;
                FileOpened?.Invoke(path, preview);
                EditionHooks.ReportActivity(ActivityKind.DocumentShown, AppViewModel);
                // Opening a large document is the one place where the host's own work is worth timing: the
                // editor reports back when it has the text, and the gap between the two is the page's share.
                if (text.Length > 200000)
                    Log.Debug($"open {System.IO.Path.GetFileName(path)}: {text.Length} chars, read {readMs} ms, host {openedAt.ElapsedMilliseconds} ms up to handing it over");
                return true;
            }
            catch (Exception ex)
            {
                if (startedTab != null) TabsViewModel?.AbortNewTab(startedTab);
                await AppContentDialog.Create(Locale.GetDialogString("ReadErrorTitle"), ex.Message, Locale.GetDialogString("Ok")).ShowAsync(AppViewModel.XamlRoot);
                return false;
            }
        }

        private async Task<bool> LoadFolder(string folderPath, bool explicitRoot = false)
        {
            try
            {
                if (!Directory.Exists(folderPath))
                    throw new FileNotFoundException("Folder does not exist.");
                // Opened by the reader: said before the folder changes, which the file tree follows at once. Set after, the
                // tree first stayed with the document (not yet the reader's folder), then moved only when something else
                // asked again - the root changed twice in 2 ms, or not at all with the folder pane already open.
                if (explicitRoot) WorkFolderIsExplicit = true;
                // A local folder opened: the tree leaves the remote one (the same folder as before shows again, too).
                if (explicitRoot) RemoteRoot = null;
                WorkFolder = folderPath;
                _ = AccessHistory.RecordFolderHistory(folderPath);
                return true;
            }
            catch (Exception ex)
            {
                await AppContentDialog.Create(Locale.GetString("Error"), ex.Message, Locale.GetDialogString("Ok")).ShowAsync(AppViewModel.XamlRoot);
                return false;
            }
        }

        private async Task<string> CheckBackup(string path, ulong fileHash)
        {
            string text = await AutoBackup.GetBackup(path);
            if (text == null || Common.SimpleHash(text) == fileHash) return null;
            // Kept on purpose when the window closed (Settings > Keep unsaved changes when closing): back without asking.
            if (SettingsViewModel.KeepUnsavedOnClose) return text;
            var dialog = AppContentDialog.Create();
            dialog.Title = Locale.GetDialogString("RecoverTitle");
            dialog.Content = Locale.GetDialogString("RecoverContent");
            dialog.PrimaryButtonText = Locale.GetDialogString("Recover");
            dialog.SecondaryButtonText = Locale.GetDialogString("Delete");
            dialog.DefaultButton = ContentDialogButton.Primary;
            var result = await dialog.ShowAsync(AppViewModel.XamlRoot);
            if (result == ContentDialogResult.Primary)
            {
                NoteFileDecision("restored", path, "FileNotice.Restored", "Unsaved changes restored from the backup.");
                return text;
            }
            else
            {
                AutoBackup.DeleteBackup(path);
                // Gone for good: the list keeps that it was the reader's choice, and for which file.
                NoteFileDecision("backupDeleted", path, "FileNotice.BackupDeleted", "Unsaved changes in the backup were deleted.");
                return null;
            }
        }

        /// <summary>
        /// The byte shape of the open document: its encoding, byte order mark and line ending. A file opened with
        /// CRLF is written back with CRLF — saving a document without editing it must not rewrite every line.
        /// </summary>
        public TextFileFormat FileFormat { get; set; } = TextFileFormat.Default;

        // `format`: the document's, taken by a caller that waited before the write (SaveCore); this window's otherwise.
        private async Task<bool> WriteAllText(string path, string text, bool alert = true, bool automatic = false, TextFileFormat format = null)
        {
            format ??= FileFormat ?? TextFileFormat.Default;
            try
            {
                // A blank buffer over a file that has content is data loss unless the reader actually deleted the
                // text — an undoable edit. It happens two ways, and neither is a document the reader emptied:
                //   - a save fires between opening the file and the editor answering (a hang, a crash-reload, an
                //     exit on the way) — the editor has not loaded yet;
                //   - the editor is cleared programmatically after loading (a stale/empty load, a tab race, the
                //     document handed back blank) — there is no undoable edit behind the change, and Ctrl+Z
                //     cannot bring it back either.
                // In both cases refuse the write, so the file on disk keeps its content and the reader can reopen
                // it. A genuine "select all, delete" is undoable and still saves. A reader lost an afternoon's
                // work to a file "overwritten with 0K"; nothing here writes that.
                if (string.IsNullOrWhiteSpace(text) && File.Exists(path) && new FileInfo(path).Length > 0
                    && (!EditorViewModel.FileLoaded || !EditorViewModel.History.Undoable))
                {
                    Log.Debug($"save skipped: buffer is blank (len={text.Length}) with no undoable edit (loaded={EditorViewModel.FileLoaded} undoable={EditorViewModel.History.Undoable}) while the file has {new FileInfo(path).Length} bytes");
                    if (!alert) EditorViewModel.AutoSaveHeldBack = Locale.GetString("SaveState.BlankHeldBack");
                    return false;
                }
                // A file we could not decode losslessly (a non-UTF-8 file — GBK, Latin-1 — read as UTF-8, so its
                // undecodable bytes became U+FFFD) must not be overwritten by an automatic save: that rewrites it
                // as UTF-8 and the undecodable bytes are lost for good. The skipped auto-save falls through to a
                // crash backup, so nothing typed is lost. A save by hand has asked already (AskToOverwriteLossy).
                if (!alert && format.NeedsConsentToOverwrite(File.Exists(path)))
                {
                    Log.Debug($"auto-save skipped: '{path}' was decoded lossily as {(format.Encoding?.WebName ?? "utf-8")}; an automatic overwrite would replace its original bytes");
                    EditorViewModel.AutoSaveHeldBack = Locale.GetString("SaveState.EncodingHeldBack");
                    return false;
                }
                IgnoreOwnFileWrite();
                // The text encoded off the UI thread too: a long document's bytes held keys typed meanwhile.
                var bytes = await Task.Run(() => format.GetBytes(text));
                await SafeFile.WriteAllBytesAtomicAsync(path, bytes);
                IgnoreOwnFileWrite();
                EditionHooks.ReportDocumentOnDisk(path, text, written: true, manual: alert, window: AppViewModel, automatic: automatic);
                EditorViewModel.AutoSaveHeldBack = null;
                return true;
            }
            catch (Exception ex)
            {
                if (!alert) EditorViewModel.AutoSaveHeldBack = string.Format(Locale.GetString("SaveState.WriteFailed"), ex.Message);
                if (alert)
                {
                    // In the list too: the dialog goes, and nothing else said the file was not written.
                    NoteFileLine("saveFailed", Path.GetFileName(path ?? "") ?? "", $"{Locale.GetDialogString("SaveErrorTitle") ?? "Save failed"}: {ex.Message}");
                    await AppContentDialog.Create(Locale.GetDialogString("SaveErrorTitle"), ex.Message, Locale.GetDialogString("Ok")).ShowAsync(AppViewModel.XamlRoot);
                }
                return false;
            }
        }

        /// <summary>
        /// A new untitled document in this window (a new tab, or the pristine blank one), as the New command; shown in the
        /// editor, not under the home page (an automation client's document.create, the home page's own command). With
        /// <paramref name="text"/> (an edition's template), that is the new document's own text, as a file opened is - not an
        /// edit made on a blank one: Ctrl+Z does not take it out - but not saved anywhere yet, so closing asks and the backup
        /// keeps it; line endings as "\n" whatever it came with. With <paramref name="cursor"/> (lines and characters in that
        /// text, as a file's remembered caret), the caret starts there rather than at the start.
        /// </summary>
        public async Task NewDocumentAsync(string text = null, CursorState cursor = null)
        {
            await NewFileFun(initialText: text == null ? null : TextFileFormat.Normalize(text), initialCursor: cursor);
            Home?.Hide();
        }

        /// <summary>
        /// File > New from Clipboard (Alt+Shift+N; from other programs too with Settings > General): a new tab, shown, with
        /// what the clipboard holds pasted in as Ctrl+V pastes it - text as it is, a web page's formatting as Markdown. With
        /// no text there, it says so and makes no tab.
        /// </summary>
        public async Task NewFromClipboardAsync()
        {
            var clipboard = EditorViewModel.Clipboard;
            bool hasText;
            try { hasText = clipboard != null && (clipboard.ContainsText(TextDataFormat.UnicodeText) || clipboard.ContainsText(TextDataFormat.Html)); }
            catch (Exception ex) { Log.Debug($"new from clipboard: the clipboard could not be read: {ex.Message}"); hasText = false; }
            if (!hasText)
            {
                Log.Debug("new from clipboard: no text on the clipboard; no tab made");
                await AppContentDialog.Create(Locale.GetString("NewFromClipboard"), Locale.GetDialogString("NoClipboardText"), Locale.GetDialogString("Ok")).ShowAsync(AppViewModel.XamlRoot);
                return;
            }
            await NewFileFun();
            Home?.Hide();
            // Pasted once the page has the new document: before, the paste went into the page's previous one.
            var clock = System.Diagnostics.Stopwatch.StartNew();
            while (EditorViewModel.ConfirmedLoadId < EditorViewModel.LoadId && clock.ElapsedMilliseconds < 10000)
                await Task.Delay(50);
            Log.Debug($"new from clipboard: the new document in the page after {clock.ElapsedMilliseconds} ms; pasting");
            EditorViewModel.Paste("newDocument");
            MarkdownEditor?.FocusEditorInPlace();
        }

        /// <summary>
        /// The active tab made a new blank document at once (the last tab closed with the home page on): no question, no
        /// backup looked for - what was there has been saved or let go already.
        /// </summary>
        internal void ResetToBlankDocument()
        {
            if (TabsViewModel?.ActiveTab is { } tab)
            {
                BecomeNewDocument(tab);
                tab.IsPreview = false;
                tab.BackupHash = 0;
                tab.Cursor = null;
            }
            FilePath = null;
            FileFormat = TextFileFormat.Default;
            DiskHash = 0;
            EditorViewModel.FileHash = Common.SimpleHash(Common.DefaultMarkdwn);
            ApplyLoadedState(Common.DefaultMarkdwn, fromBackup: false);
            EditorViewModel.PostLoadFile(EditorViewModel.Markdown);
            EditionHooks.ReportActivity(ActivityKind.DocumentShown, AppViewModel);
        }

        /// <summary>
        /// Saves the active document to its existing path without any dialog (the automation API's save): false when
        /// it has no path or the write was refused or failed. Follows the auto-save rules, so a file decoded lossily
        /// is not overwritten.
        /// </summary>
        public Task<bool> SaveToExistingPathAsync() => FilePath == null ? Task.FromResult(false) : Save(false);

        /// <summary>
        /// True when the file on disk was not read exactly and a save would replace its undecodable bytes: a save by hand
        /// asks first, the automation API's save refuses and says why.
        /// </summary>
        public bool SaveNeedsEncodingConsent => FilePath != null && (FileFormat?.NeedsConsentToOverwrite(File.Exists(FilePath)) ?? false);

        /// <summary>
        /// A save by hand over a file that was not read exactly (R07): the reader is told what it does, and chooses to write
        /// it as UTF-8 - the text as shown, the characters shown as replacements written as they are - or to cancel, the
        /// default, which writes nothing. Nothing is remembered: the next file read with a loss asks again. True to write.
        /// </summary>
        private async Task<bool> AskToOverwriteLossy()
        {
            var dialog = AppContentDialog.Create();
            dialog.Title = Locale.GetDialogString("LossySaveTitle");
            dialog.Content = Locale.GetDialogString("LossySaveContent");
            dialog.PrimaryButtonText = Locale.GetDialogString("LossySaveAsUtf8");
            dialog.CloseButtonText = Locale.GetDialogString("Cancel");
            dialog.DefaultButton = ContentDialogButton.Close;
            return await dialog.ShowAsync(AppViewModel.XamlRoot) == ContentDialogResult.Primary;
        }

        /// <summary>What File > Save does (Vim's :wq waits for it before closing the tab).</summary>
        public Task<bool> SaveAsync() => Save();

        // `automatic`: the automatic save's (the timer's, and the one as a window closes), as an edition's version history
        // spaces them (EditionHooks.DocumentOnDisk); a save by the API is asked for, as one by hand is.
        private async Task<bool> Save(bool alert = true, bool automatic = false)
        {
            var path = FilePath;
            // The document asked to be saved, not only its path: two untitled ones have the same (no) path.
            var op = DocumentOperation.Of(TabsViewModel);
            await saveLock.WaitAsync();
            try
            {
                if (disposables.IsDisposed || FilePath != path || !op.Shown)
                    return false;
                // Between two documents (an open's backup question is up; a save asked meanwhile by the timer, a key or
                // a client): the editor's text is not this path's document's - nothing is written (A5).
                if (arrival.Pending)
                {
                    Log.Debug("save: asked while another document was on its way into the editor; nothing written");
                    return false;
                }
                return await SaveCore(alert, op, automatic);
            }
            finally
            {
                saveLock.Release();
            }
        }

        /// <summary>
        /// Why the last save wrote nothing when it was not the reader's own choice to cancel: <see cref="ChangedOnDiskReason"/>
        /// when another program had changed the file (the API says so as save_failed's reason); null otherwise.
        /// </summary>
        public string LastSaveRefusal { get; private set; }

        public const string ChangedOnDiskReason = "changed_on_disk";

        // The labels of the kept copies' names (DiskConflict.KeptCopyName): whose version it is.
        private const string KeptOnDisk = "on disk";
        private const string KeptUnsaved = "unsaved";

        /// <summary>
        /// The file's text and format now, when it is not what the app last read or wrote there nor what is about to be
        /// written (DiskConflict.ChangedSinceKnown); null when it is, when nothing is known of it, or it cannot be read.
        /// </summary>
        private async Task<(string Text, TextFileFormat Format)?> ReadChangedOnDisk(string path, ulong toWrite)
        {
            if (DiskHash == 0 || !File.Exists(path)) return null;
            try
            {
                // In the encoding the reader chose, if they did: the guess would see another text and call it a change. Read,
                // decoded and hashed off the window's thread, at every save (the audit of 2026-12-23, P3). What this document
                // knew of the file is taken before the wait: a tab switched to meanwhile has its own (the audit review of
                // 2026-12-23, 5.1).
                var encoding = FileFormat?.EncodingForRereading;
                var known = DiskHash;
                var loaded = EditorViewModel.FileHash;
                var (text, format, read) = await Task.Run(async () =>
                {
                    var (t, f) = await TextFileFormat.ReadAsync(path, encoding).ConfigureAwait(false);
                    return (t, f, Common.SimpleHash(t));
                });
                if (TestHoldDiskCompareMs > 0 && Config.IsAutomationTestHost) await Task.Delay(TestHoldDiskCompareMs);
                return DiskConflict.ChangedSinceKnown(read, known, loaded, toWrite) ? (text, format) : null;
            }
            catch (Exception ex)
            {
                Log.Debug($"save: '{path}' could not be read to compare before writing ({ex.GetType().Name}); written as before");
                return null;
            }
        }

        /// <summary>The test host's stand-in for a slow disk: every save waits this long after reading the file to compare (SB11).</summary>
        public static int TestHoldDiskCompareMs { get; set; }

        /// <summary>
        /// A file that is not there, put back from what a save of it cut off part way left beside it (SafeFile.
        /// RecoverUnfinishedSave: the power gone or the app ended between the replace's two renames), and said so.
        /// </summary>
        private async Task PutBackUnfinishedSave(string path)
        {
            var recovered = SafeFile.RecoverUnfinishedSave(path, Log.Debug);
            if (recovered != null) await NoteSaveRecovered(recovered);
        }

        // A kept copy's label: the content before a save that did not finish.
        private const string KeptBeforeSave = "before the save";

        /// <summary>
        /// A notice that a file was put back from a save that did not finish, naming it. The content before that save,
        /// when it was left aside (in doubt which is whole), goes to a kept copy (AutoBackup.KeepCopy) - not left beside the
        /// file under the system's "~RF" name - and the notice says where.
        /// </summary>
        private async Task NoteSaveRecovered(SafeFile.SaveRecovery recovered)
        {
            string copied = null;
            var copyFailed = false;
            if (recovered.KeptAside != null)
            {
                try
                {
                    var (text, _) = await TextFileFormat.ReadAsync(recovered.KeptAside);
                    copied = await AutoBackup.KeepCopy(recovered.Path, text, KeptBeforeSave);
                    if (copied != null) File.Delete(recovered.KeptAside);
                }
                catch (Exception ex) { Log.Debug($"save recovery: {Path.GetFileName(recovered.KeptAside)}: not kept as a copy: {ex.Message}"); }
                copyFailed = copied == null;
                Log.Debug(copied != null
                    ? $"save recovery: the content before the save of '{Path.GetFileName(recovered.Path)}' kept as '{Path.GetFileName(copied)}'"
                    : $"save recovery: the content before the save of '{Path.GetFileName(recovered.Path)}' left beside it as '{Path.GetFileName(recovered.KeptAside)}'");
            }
            var ui = AppViewModel?.UIViewModel;
            if (ui == null) return;
            var name = Path.GetFileName(recovered.Path);
            var line = string.Format(Locale.GetDialogString("FileNotice.SaveRecovered") ?? "{0} was restored from a save that did not finish.", name);
            var also = copied != null
                ? string.Format(Locale.GetDialogString("FileNotice.CopyKept") ?? "The other version was saved as {0}.", Path.GetFileName(copied))
                : copyFailed ? Locale.GetDialogString("FileNotice.CopyFailed") ?? "The other version could not be saved as a copy." : null;
            // Sentences in Chinese and Japanese end in a full stop of their own and go on without a space.
            if (also != null) line += (line.EndsWith("。") ? "" : " ") + also;
            ui.ShowNotice(new Notice
            {
                Key = "saveRecovered:" + recovered.Path,
                AutomationId = "SaveRecoveredNotice",
                Text = line,
                Where = name,
                Actions = copied == null ? Array.Empty<NoticeAction>() : new[]
                {
                    new NoticeAction { Text = Locale.GetString("Open"), AutomationId = "SaveRecoveredNoticeOpenCopy", Run = () => ui.OpenPath(copied, Common.OpenFile) },
                    new NoticeAction { Text = Locale.GetString("OpenFileLocation"), AutomationId = "SaveRecoveredNoticeCopyFolder", Run = () => ui.OpenPath(copied, Common.OpenFileLocation) },
                },
                InHistory = true,
                Repeats = true,
            });
        }

        /// <summary>A copy of one version, kept for good (AutoBackup.KeepCopy), the log saying where.</summary>
        private async Task<string> KeepVersion(string path, string text, string label)
        {
            var file = await AutoBackup.KeepCopy(path, text, label);
            Log.Debug(file != null
                ? $"conflict: the {label} version of '{Path.GetFileName(path)}' kept as '{Path.GetFileName(file)}'"
                : $"conflict: the {label} version of '{Path.GetFileName(path)}' could not be kept");
            return file;
        }

        /// <summary>
        /// A decision about a file's text - a question about it answered, or a copy kept without one - as a line in the
        /// notices list (the status bar's bell), with no card: once the dialog had closed nothing showed what was chosen
        /// and where the other version went (the user, 2026-12-02). <paramref name="where"/> names the file, as the window
        /// may show another by then ("" for none: an untitled document). With the kept copy (<paramref name="copied"/>),
        /// the line says where it went and offers to open it and its folder; <paramref name="copyFailed"/> says none was
        /// written.
        /// </summary>
        private void NoteFileLine(string key, string where, string text, string copied = null, bool copyFailed = false)
        {
            var ui = AppViewModel?.UIViewModel;
            if (ui == null || string.IsNullOrEmpty(text)) return;
            var also = copied != null
                ? string.Format(Locale.GetDialogString("FileNotice.CopyKept") ?? "The other version was saved as {0}.", Path.GetFileName(copied))
                : copyFailed ? Locale.GetDialogString("FileNotice.CopyFailed") ?? "The other version could not be saved as a copy." : null;
            // Sentences in Chinese and Japanese end in a full stop of their own and go on without a space.
            if (also != null) text += (text.EndsWith("。") ? "" : " ") + also;
            ui.ShowNotice(new Notice
            {
                Key = "file:" + key,
                AutomationId = "FileNotice",
                Text = text,
                Where = where,
                Actions = copied == null ? Array.Empty<NoticeAction>() : new[]
                {
                    new NoticeAction { Text = Locale.GetString("Open"), AutomationId = "FileNoticeOpenCopy", Run = () => ui.OpenPath(copied, Common.OpenFile) },
                    new NoticeAction { Text = Locale.GetString("OpenFileLocation"), AutomationId = "FileNoticeCopyFolder", Run = () => ui.OpenPath(copied, Common.OpenFileLocation) },
                },
                InHistory = true,
                Repeats = true,
            }, popUp: false);
        }

        // A line of NoteFileLine for the file at `path`, its text that resource of the dialog file's (English if missing).
        private void NoteFileDecision(string key, string path, string textKey, string fallback, string copied = null, bool copyFailed = false)
            => NoteFileLine(key, Path.GetFileName(path ?? "") ?? "", Locale.GetDialogString(textKey) ?? fallback, copied, copyFailed);

        // The question's text when the reader has changes the disk does not: neither version is lost, and where the other goes.
        private string ConflictContent() => string.Format(
            Locale.GetDialogString("ReloadFromDiskConflict") ?? "The file has been changed on disk, and you have unsaved changes. Neither is lost: the version you don't keep is saved as a copy in {0}, and after Reload, Ctrl+Z brings yours back.",
            AutoBackup.KeptFolder);

        /// <summary>
        /// A save by hand that found the file changed on disk by another program since it was read: Keep mine (write it,
        /// the disk's version kept as a copy), Reload (the disk's text, the reader's kept as a copy and one Ctrl+Z away),
        /// or Cancel - the default, which writes nothing.
        /// </summary>
        private async Task<ContentDialogResult> AskSaveOverChange()
        {
            saveConflictOpen = true;
            try
            {
                var dialog = AppContentDialog.Create(
                    Locale.GetDialogString("ReloadFromDiskTitle") ?? "The file has been changed on disk",
                    ConflictContent(),
                    Locale.GetDialogString("Cancel") ?? "Cancel",
                    Locale.GetDialogString("KeepMine") ?? "Keep mine",
                    Locale.GetDialogString("Reload") ?? "Reload");
                dialog.DefaultButton = ContentDialogButton.Close;
                return await dialog.ShowAsync(AppViewModel.XamlRoot);
            }
            finally
            {
                saveConflictOpen = false;
            }
        }

        // `op`: the document the save was asked for, taken before the save waited for the lock (Save).
        private async Task<bool> SaveCore(bool alert, DocumentOperation op, bool automatic = false)
        {
            LastSaveRefusal = null;
            if (FilePath == null)
            {
                var result = await SaveAsCore(op, holdsLock: true);
                return result != null;
            }
            else
            {
                var path = FilePath;
                // The document being saved (Services.DocumentOperation): after each wait - the flush, a question, the disk -
                // it must still be the one shown, at this path; its tab given another document since is noticed too.
                bool Gone() => disposables.IsDisposed || FilePath != path || !op.Shown;
                // What we write must be what is on screen (FlushForSaveAsync, as Save As has it).
                var lastReported = false;
                if (!await FlushForSaveAsync(alert, Gone, path, () => lastReported = true)) return false;
                // The flush awaited, and a tab switch does not take this lock: if the active document changed
                // under us the live buffer now belongs to another document, and writing it to this path would
                // put one document's text into another. Check the tab reference too — two untitled tabs share a
                // null path, so the path check alone would not notice a switch between them.
                if (Gone())
                    return false;
                // Saved by hand over a file not read exactly: asked first; the answer may come after a tab switch.
                var asUtf8 = false;
                if (alert && SaveNeedsEncodingConsent)
                {
                    if (!await AskToOverwriteLossy())
                    {
                        Log.Debug($"save: '{path}' was not read exactly; the reader cancelled, nothing written");
                        return false;
                    }
                    if (Gone())
                        return false;
                    FileFormat = FileFormat.AsUtf8();
                    asUtf8 = true;
                }
                var markdown = EditorViewModel.Markdown;
                var hash = Common.SimpleHash(markdown);
                // The document's encoding and line endings, taken before the wait below: a tab switched to meanwhile has its
                // own, and they were written into this file (the audit review of 2026-12-23, 5.1).
                var format = FileFormat ?? TextFileFormat.Default;
                // The file as it is now, weighed against what was last read or written: another program's version not seen
                // (written inside the second after our own save, which the watcher does not look at) is not written over
                // unasked. A save by hand asks; an automatic one (and the API's) writes nothing and the reader is asked.
                var onDisk = await ReadChangedOnDisk(path, hash);
                if (onDisk != null)
                {
                    if (Gone())
                        return false;
                    if (!alert)
                    {
                        Log.Debug($"save: '{path}' was changed on disk by another program since it was last read; not written over, the reader is asked");
                        LastSaveRefusal = ChangedOnDiskReason;
                        EditorViewModel.AutoSaveHeldBack = Locale.GetString("SaveState.ChangedOnDiskHeldBack");
                        dispatcherQueue?.TryEnqueueSafe(() => _ = HandleExternalFileChange(asked: true));
                        return false;
                    }
                    var choice = await AskSaveOverChange();
                    if (Gone())
                        return false;
                    if (choice == ContentDialogResult.Secondary)
                    {
                        var mineCopy = await KeepVersion(path, EditorViewModel.Markdown, KeptUnsaved);
                        // Kept; the disk's text goes into this document only if it is still the one shown.
                        if (Gone()) return false;
                        FileFormat = onDisk.Value.Format;
                        ApplyDiskText(onDisk.Value.Text, keepHistory: true);
                        NoteFileDecision("reloaded", path, "FileNotice.ReloadedOverMine", "Reloaded the version on disk over your changes; Ctrl+Z brings them back.", mineCopy, copyFailed: mineCopy == null);
                        return false;
                    }
                    if (choice != ContentDialogResult.Primary)
                    {
                        Log.Debug($"save: '{path}' was changed on disk; the reader cancelled, nothing written");
                        return false;
                    }
                    var diskCopy = await KeepVersion(path, onDisk.Value.Text, KeptOnDisk);
                    EditionHooks.ReportDocumentOnDisk(path, onDisk.Value.Text, written: false);
                    // Said whatever the write does next (a failed one says so in a line of its own).
                    NoteFileDecision("keptMine", path, "FileNotice.KeptMine", "Kept the text in the editor over the version on disk.", diskCopy, copyFailed: diskCopy == null);
                    if (Gone())
                        return false;
                    markdown = EditorViewModel.Markdown;
                    hash = Common.SimpleHash(markdown);
                }
                // The disk read and weighed, the document asked again whatever the answer was: it found no change, and a tab
                // switch while it read went straight to the write (the audit review of 2026-12-23, 5.1).
                if (Gone())
                    return false;
                var result = await WriteAllText(path, markdown, alert, automatic, format);
                // Written. Marked saved only in the document it was written from, still shown: the path alone took another
                // tab's document for it, when that tab had been given this path's file again meanwhile.
                if (result && !Gone())
                {
                    CommitWritten(path, hash, path, null, unconfirmed: lastReported);
                    if (lastReported) SayWrittenLastReported(path, alert);
                }
                // A remote document's working copy written: its upload asked for, in the background (by hand: at once).
                if (result) NoteRemoteSaved(path, byHand: alert);
                // The file rewritten as UTF-8 with the reader's consent: what its undecodable bytes were is gone for good.
                if (result && asUtf8)
                    NoteFileDecision("savedAsUtf8", path, "FileNotice.SavedAsUtf8", "Saved as UTF-8; the characters shown as � are gone from the file.");
                return result && !Gone() && EditorViewModel.Saved;
            }
        }

        // The document is taken as the command comes in, before its first wait: an untitled one saved as while another
        // untitled one came into the same tab (the lock or the picker waited for) had that one's text written to its file,
        // and that one given the path (the audit of 2026-11-24, R01).
        private Task<string> SaveAs() => SaveAsCore(DocumentOperation.Of(TabsViewModel), holdsLock: false);

        private Task<string> SaveAsCore(DocumentOperation op, bool holdsLock) => RunSaveAs(op, holdsLock, target: null);

        /// <summary>Save as, with the file already chosen (the test host skips the dialog).</summary>
        public Task<string> SaveAsTo(string path) => RunSaveAs(DocumentOperation.Of(TabsViewModel), holdsLock: false, target: path);

        // Save as for the document `op` (Services.SaveAsRun: each wait, then the document asked again): `target` null asks
        // with the picker; `holdsLock` when the caller has the save lock already (Save of an untitled document).
        private async Task<string> RunSaveAs(DocumentOperation op, bool holdsLock, string target)
        {
            var originalPath = FilePath;
            bool Still() => !disposables.IsDisposed && FilePath == originalPath && op.Shown;
            try
            {
                return await new SaveAsRun
                {
                    Still = Still,
                    Lock = holdsLock ? null : saveLock,
                    Target = target,
                    Pick = async () =>
                    {
                        var filePicker = new FileSavePicker();
                        filePicker.SetOwnerWindow(AppViewModel.MainWindow);
                        filePicker.FileTypeChoices.Add("Markdown Files", FileTypeHelper.Markdown.ToList());
                        // A document not saved yet is offered under its first level-one heading (TitleFileName), the
                        // host's copy of the text being at most a moment behind the screen; one saved before, its own name.
                        filePicker.SuggestedFileName = FileName ?? TitleFileName.Suggest(EditorViewModel.Markdown) ?? "untitled";
                        var file = await FilePickersExtensions.ShowAsync(() => filePicker.PickSaveFileAsync());
                        return file?.Path;
                    },
                    // A file open in another tab or window is not written over: two documents would then have one path,
                    // write over each other and share one crash backup (named by the path) - opening it twice is stopped,
                    // saving as it was not (the audit's 12).
                    Refused = async targetPath =>
                    {
                        var other = TabsViewModel?.FindByPath(targetPath);
                        if ((other == null || other == op.Tab) && !(TryGetOpenedWindow(targetPath, out var window) && window != AppViewModel.MainWindow)) return false;
                        Log.Debug($"save as: {Path.GetFileName(targetPath)} is open elsewhere; not written");
                        await AppContentDialog.Create(Locale.GetString("Error"), Locale.GetDialogString("SaveAsTargetOpen"), Locale.GetString("Ok")).ShowAsync(AppViewModel.XamlRoot);
                        return true;
                    },
                    // As a save by hand (FlushForSaveAsync): nothing written if the page did not hand over its text - the
                    // host's copy may be older than the screen, and was written and marked saved (the audit's A09).
                    Flush = (gone, targetPath) => FlushForSaveAsync(true, gone, targetPath),
                    Text = () => EditorViewModel.Markdown,
                    Write = (targetPath, markdown) => WriteAllText(targetPath, markdown),
                    Commit = (targetPath, markdown) =>
                    {
                        CopyPicturesAlong(markdown, ImageBasePath, Path.GetDirectoryName(targetPath));
                        FilePath = targetPath;
                        CommitWritten(targetPath, Common.SimpleHash(markdown), originalPath, op.DocumentId);
                        if (!string.Equals(originalPath, targetPath, StringComparison.OrdinalIgnoreCase))
                            EditionHooks.ReportActivity(ActivityKind.DocumentRenamed, AppViewModel, originalPath);
                        return EditorViewModel.Saved ? targetPath : null;
                    },
                    Say = message => Log.Debug($"{message} ({op})"),
                }.RunAsync();
            }
            catch (Exception ex)
            {
                await AppContentDialog.Create(Locale.GetString("Error"), ex.Message, Locale.GetString("Ok")).ShowAsync(AppViewModel.XamlRoot);
                return null;
            }
        }

        /// <summary>
        /// The page's text taken for a save, by hand or automatic, in place or as another file (the modularity audit's M02:
        /// each wrote this out). By hand the page is given longer once more (a long document, a busy PC), and its own text
        /// kept where it was not edited. False when nothing may be written: the document is <paramref name="gone"/> (not
        /// said), or the page did not hand its text over - what the host has may be older than the screen, and written it
        /// was marked saved with the last words typed missing (R03, A09); a save by hand says so, an automatic one says it in
        /// the status bar and is tried again with the next change.
        /// </summary>
        private async Task<bool> FlushForSaveAsync(bool byHand, Func<bool> gone, string target, Action lastReported = null)
        {
            var flushed = await EditorViewModel.FlushContentAsync(keepSource: byHand);
            if (!flushed && byHand && !gone())
                flushed = await EditorViewModel.FlushContentAsync(timeoutMs: 8000, keepSource: true);
            if (gone()) return false;
            if (flushed) return true;
            // A save in place (`lastReported` given): the text the page last reported is written all the same, the document
            // left unsaved (SayWrittenLastReported). A page busy for minutes - a key held down in a long paragraph, typed
            // faster than the page took it (a reader's PC 2026-12-22, 1.4.6.11) - kept everything typed for minutes off the disk,
            // every save and auto-save refused, when the host had all of it but the last keys.
            if (lastReported != null && EditorViewModel.Markdown != null)
            {
                Log.Debug($"save: the editor did not hand over its text (load {EditorViewModel.LoadId}); the text it last reported ({EditorViewModel.Markdown.Length} chars) is written, the document left unsaved");
                lastReported();
                return true;
            }
            Log.Debug($"save: the editor did not hand over its text (load {EditorViewModel.LoadId}); {target} not written");
            var reason = new TimeoutException("the editor did not hand over its latest text in time; nothing was written").Message;
            if (byHand)
            {
                NoteFileLine("saveFailed", Path.GetFileName(target ?? "") ?? "", $"{Locale.GetDialogString("SaveErrorTitle") ?? "Save failed"}: {reason}");
                await AppContentDialog.Create(Locale.GetDialogString("SaveErrorTitle"), reason, Locale.GetDialogString("Ok")).ShowAsync(AppViewModel.XamlRoot);
            }
            else EditorViewModel.AutoSaveHeldBack = string.Format(Locale.GetString("SaveState.WriteFailed"), reason);
            return false;
        }

        // A save in place that wrote the page's last reported text (FlushForSaveAsync): said in the status bar, and by hand
        // in the list of file notices too; the document stays unsaved.
        private void SayWrittenLastReported(string path, bool byHand)
        {
            var text = Locale.GetString("SaveState.WrittenLastReported") ?? "The editor is not responding: the text it last showed was saved; the last keys typed may be missing, so the document stays unsaved.";
            EditorViewModel.AutoSaveHeldBack = text;
            if (byHand) NoteFileLine("savedLastReported", Path.GetFileName(path ?? "") ?? "", text);
        }

        /// <summary>
        /// A file written for the document shown, put in its state (the modularity audit's M02): its hash, the disk's, saved
        /// if nothing was typed since the text was taken (CurrentHash tracks the live buffer; no O(n) compare per save), the
        /// crash backup of <paramref name="backupPath"/> gone then, and the file among the recent ones.
        /// </summary>
        private void CommitWritten(string path, ulong hash, string backupPath, string documentId, bool unconfirmed = false)
        {
            NoteWritten(path, hash);
            EditorViewModel.FileHash = hash;
            DiskHash = hash;
            // `unconfirmed`: the page's last reported text, the screen maybe ahead of it - not saved, its crash backup kept;
            // the page's next report (a change) saves it again.
            EditorViewModel.Saved = !unconfirmed && EditorViewModel.CurrentHash == hash;
            if (EditorViewModel.Saved)
            {
                AutoBackup.DeleteBackup(backupPath, documentId);
                if (TabsViewModel?.ActiveTab is { } savedTab) savedTab.BackupHash = 0;
            }
            _ = AccessHistory.RecordFileHistory(path);
        }

        // Pictures by relative paths (./images/x.png) were beside the old place - for an untitled document, the default
        // picture folder - and pointed nowhere once it was saved elsewhere: copied along (ImageAction.CopyRelativeImages).
        private static void CopyPicturesAlong(string markdown, string fromBase, string toBase)
        {
            try
            {
                var copied = ImageAction.CopyRelativeImages(markdown, fromBase, toBase);
                if (copied > 0) Log.Debug($"save as: {copied} picture(s) copied from {fromBase} to {toBase}");
            }
            catch (Exception ex)
            {
                Log.Debug($"save as: the pictures could not be copied from {fromBase}: {ex.Message}");
            }
        }

        // Upload the current document to the configured HedgeDoc server and show the resulting links. HedgeDoc 1.x
        // cannot update a note over HTTP, so an unchanged document gets its previous links back and a changed one
        // asks before a new note (new link) is created.
        private async void ShareToHedgeDoc()
        {
            try
            {
                if (string.IsNullOrWhiteSpace(SettingsViewModel.HedgeDocServer))
                {
                    await AppContentDialog.Create(Locale.GetDialogString("HedgeDocShare.ResultTitle"), Locale.GetDialogString("HedgeDocShare.NotConfigured"), Locale.GetString("Ok")).ShowAsync(AppViewModel.XamlRoot);
                    AppViewModel.NavigateCommand.Execute("Settings/Export");
                    return;
                }
                // Local pictures are files on this computer: the note's readers would not see them.
                var batch = new ImageBatchUpload(AppViewModel);
                var localImages = await batch.LocalImagesOfActiveDocumentAsync();
                if (localImages.Count > 0)
                {
                    // The pictures from outside the document's folder named, not only counted (audit 2026-12-23 M4).
                    var upload = await AppContentDialog.Create(
                        Locale.GetDialogString("HedgeDocShare.ResultTitle"),
                        WithFilesOutside(string.Format(Locale.GetDialogString("UploadImages.HedgeDocPrompt"), localImages.Count),
                            batch.FilesOutsideDocumentFolder(localImages)),
                        Locale.GetString("Cancel"),
                        Locale.GetDialogString("UploadImages.UploadFirst"),
                        Locale.GetDialogString("UploadImages.ShareAnyway")).ShowAsync(AppViewModel.XamlRoot);
                    if (upload == Microsoft.UI.Xaml.Controls.ContentDialogResult.None)
                        return;
                    if (upload == Microsoft.UI.Xaml.Controls.ContentDialogResult.Primary && !await UploadLocalImages(outsideShown: true))
                        return;
                }
                await EditorViewModel.FlushContentAsync(keepSource: true);
                var markdown = EditorViewModel.Markdown;
                var hash = Common.SimpleHash(markdown);
                var previous = HedgeDocShareMemory.Get(FilePath);
                if (previous != null)
                {
                    var previousResult = new HedgeDocShareResult { NoteUrl = previous.NoteUrl, PublishedUrl = previous.PublishedUrl };
                    if (previous.ContentHash == hash)
                    {
                        await HedgeDocShareDialog.ShowAsync(AppViewModel.XamlRoot, previousResult, Locale.GetDialogString("HedgeDocShare.Unchanged"));
                        return;
                    }
                    var choice = await AppContentDialog.Create(
                        Locale.GetDialogString("HedgeDocShare.ResultTitle"),
                        Locale.GetDialogString("HedgeDocShare.ChangedPrompt"),
                        Locale.GetString("Cancel"),
                        Locale.GetDialogString("HedgeDocShare.ReUpload"),
                        Locale.GetDialogString("HedgeDocShare.UseOldLink")).ShowAsync(AppViewModel.XamlRoot);
                    if (choice == Microsoft.UI.Xaml.Controls.ContentDialogResult.Secondary)
                    {
                        await HedgeDocShareDialog.ShowAsync(AppViewModel.XamlRoot, previousResult, null);
                        return;
                    }
                    if (choice != Microsoft.UI.Xaml.Controls.ContentDialogResult.Primary)
                        return;
                }
                var result = await HedgeDocService.ShareAsync(SettingsViewModel.HedgeDocServer, markdown, SettingsViewModel.HedgeDocEmail, SettingsViewModel.HedgeDocPassword, SettingsViewModel.HedgeDocPublishReadOnly);
                HedgeDocShareMemory.Set(FilePath, result, hash);
                await HedgeDocShareDialog.ShowAsync(AppViewModel.XamlRoot, result, null);
            }
            catch (Exception ex)
            {
                await AppContentDialog.Create(Locale.GetString("Error"), ex.Message, Locale.GetString("Ok")).ShowAsync(AppViewModel.XamlRoot);
            }
        }

        /// <summary>
        /// File > Upload local images, with a progress dialog that can cancel and a dialog with the result. False when
        /// nothing was uploaded because there is no configuration or the user cancelled. Pictures from outside the
        /// document's folder are named and asked about first (a received document may name any file on this computer;
        /// audit 2026-12-23 M4), unless the caller has just shown them (<paramref name="outsideShown"/>).
        /// </summary>
        private async Task<bool> UploadLocalImages(bool outsideShown = false)
        {
            try
            {
                var title = Locale.GetDialogString("UploadImages.Title");
                var batch = new ImageBatchUpload(AppViewModel);
                var images = await batch.LocalImagesOfActiveDocumentAsync();
                if (images.Count == 0)
                {
                    await AppContentDialog.Create(title, Locale.GetDialogString("UploadImages.None"), Locale.GetString("Ok")).ShowAsync(AppViewModel.XamlRoot);
                    return true;
                }
                if (await ServiceProvider.GetService<ImageUpload>().GetDefaultConfigAsync() == null)
                {
                    var open = await AppContentDialog.Create(title, Locale.GetDialogString("UploadImages.NoConfig"), Locale.GetString("Cancel"), Locale.GetDialogString("UploadImages.OpenSettings")).ShowAsync(AppViewModel.XamlRoot);
                    if (open == Microsoft.UI.Xaml.Controls.ContentDialogResult.Primary)
                        AppViewModel.NavigateCommand.Execute("Settings/Image");
                    return false;
                }
                if (!outsideShown && batch.FilesOutsideDocumentFolder(images) is { Count: > 0 } outside)
                {
                    var go = await AppContentDialog.Create(title, WithFilesOutside(null, outside), Locale.GetString("Cancel"),
                        Locale.GetDialogString("UploadImages.Upload")).ShowAsync(AppViewModel.XamlRoot);
                    if (go != Microsoft.UI.Xaml.Controls.ContentDialogResult.Primary)
                        return false;
                }

                var status = new TextBlock { Text = string.Format(Locale.GetDialogString("UploadImages.Progress"), 1, "…"), TextWrapping = TextWrapping.Wrap };
                var bar = new ProgressBar { IsIndeterminate = true, Margin = new Thickness(0, 12, 0, 0), MinWidth = 320 };
                var panel = new StackPanel();
                panel.Children.Add(status);
                panel.Children.Add(bar);
                var progressDialog = AppContentDialog.Create(title, panel, Locale.GetString("Cancel"));
                using var cancel = new CancellationTokenSource();
                var finished = false;
                var shown = progressDialog.ShowAsync(AppViewModel.XamlRoot);
                _ = shown.ContinueWith(_ => { if (!finished) cancel.Cancel(); }, TaskScheduler.FromCurrentSynchronizationContext());
                var progress = new Progress<(int done, int total)>(p =>
                {
                    status.Text = string.Format(Locale.GetDialogString("UploadImages.Progress"), Math.Min(p.done + 1, p.total), p.total);
                    bar.IsIndeterminate = false;
                    bar.Maximum = Math.Max(p.total, 1);
                    bar.Value = p.done;
                });
                ImageBatchUpload.Result result;
                try
                {
                    result = await batch.RunAsync(progress, cancel.Token);
                }
                finally
                {
                    finished = true;
                    progressDialog.Close();
                    await shown;
                }
                if (result.NoConfig)
                    return false;

                var summary = string.Format(Locale.GetDialogString(result.Cancelled ? "UploadImages.Cancelled" : "UploadImages.Done"), result.Uploaded, result.Files);
                if (result.Reused > 0)
                    summary += " " + string.Format(Locale.GetDialogString("UploadImages.Reused"), result.Reused);
                object content = summary;
                if (result.Failures.Count > 0)
                {
                    var details = new StackPanel { Spacing = 8 };
                    details.Children.Add(new TextBlock { Text = summary, TextWrapping = TextWrapping.Wrap });
                    details.Children.Add(new TextBlock { Text = Locale.GetDialogString("UploadImages.NotUploaded"), TextWrapping = TextWrapping.Wrap });
                    details.Children.Add(new ScrollViewer
                    {
                        MaxHeight = 240,
                        Content = new TextBlock
                        {
                            Text = string.Join("\n", result.Failures.Select(f => $"{f.Address}: {f.Reason}")),
                            TextWrapping = TextWrapping.Wrap,
                            IsTextSelectionEnabled = true,
                        },
                    });
                    content = details;
                }
                await AppContentDialog.Create(title, content, Locale.GetString("Ok")).ShowAsync(AppViewModel.XamlRoot);
                return !result.Cancelled;
            }
            catch (Exception ex)
            {
                await AppContentDialog.Create(Locale.GetString("Error"), ex.Message, Locale.GetString("Ok")).ShowAsync(AppViewModel.XamlRoot);
                return false;
            }
        }

        /// <summary>
        /// A question about uploading a document's pictures, with the picture files from outside its folder listed by full
        /// path under it (none: the question alone).
        /// </summary>
        private static object WithFilesOutside(string question, IReadOnlyList<string> outside)
        {
            if (outside.Count == 0) return question;
            var panel = new StackPanel { Spacing = 8 };
            if (!string.IsNullOrEmpty(question)) panel.Children.Add(new TextBlock { Text = question, TextWrapping = TextWrapping.Wrap });
            panel.Children.Add(new TextBlock { Text = Locale.GetDialogString("UploadImages.Outside"), TextWrapping = TextWrapping.Wrap });
            panel.Children.Add(new ScrollViewer
            {
                MaxHeight = 200,
                Content = new TextBlock { Text = string.Join("\n", outside), TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true },
            });
            return panel;
        }

        // The page could not make the export's HTML (a renderer failed): said here, with its reason.
        private async Task<bool> ShowExportError(JToken args)
        {
            var error = args?["error"]?.ToString();
            if (string.IsNullOrEmpty(error)) return false;
            Log.Debug($"export: the page could not make the HTML: {LogText.Error(error)}");
            await AppContentDialog.Create(Locale.GetDialogString("ExportErrorTitle"), error, Locale.GetString("Ok")).ShowAsync(AppViewModel.XamlRoot);
            return true;
        }

        private async Task<bool> PrintHTML(JToken args)
        {
            try
            {
                // As an export's answer: only for a print this window asked the page for (Print), once.
                var print = TakePendingExport(args);
                if (print?.IsPrint != true)
                {
                    Log.Debug("print: an answer from the page for no print this window asked for; refused");
                    return false;
                }
                if (await ShowExportError(args)) return false;
                if (args["html"]?.Type != JTokenType.String) return false;
                var html = (string)args["html"];
                var fileExport = ServiceProvider.GetService<IFileExport>();
                // The document it was asked for: the preview reads pictures from that document's computer only.
                await fileExport.Print(Path.GetDirectoryName(print.DocumentPath ?? ""), html, FileName);
                return true;
            }
            catch (Exception ex)
            {
                await AppContentDialog.Create(Locale.GetString("Error"), ex.Message, Locale.GetString("Ok")).ShowAsync(AppViewModel.XamlRoot);
                return false;
            }
        }

        // The exports asked of the page and not answered yet: where each is written stays on this side.
        private readonly PendingExports pendingExports = new();

        private PendingExports.Export TakePendingExport(JToken args) =>
            pendingExports.Take(args is JObject && args["context"] is JObject context && context["ticket"]?.Type == JTokenType.String ? (string)context["ticket"] : null);

        private async Task<bool> ExportCallback(JToken args)
        {
            try
            {
                // The file and the format are the ones this window chose when it asked (ExportTo): the page's answer
                // names its ticket and nothing else of it is believed. No ticket, or one answered already: refused,
                // nothing written, nothing shown (A3).
                var export = TakePendingExport(args);
                if (export == null || export.IsPrint)
                {
                    Log.Debug("export: an answer from the page for no export this window asked for; refused");
                    return false;
                }
                if (await ShowExportError(args)) return false;
                if (args["html"]?.Type != JTokenType.String) return false;
                var html = (string)args["html"];
                var config = await ServiceProvider.GetService<IFileExport>().GetExportConfig(export.ConfigId);
                await config.LoadExportConfig().Export(ServiceProvider, html, export.FilePath, export.DocumentPath);
                Exported(export.FilePath);
                return true;
            }
            catch (Exception ex)
            {
                await AppContentDialog.Create(Locale.GetString("Error"), ex.Message, Locale.GetString("Ok")).ShowAsync(AppViewModel.XamlRoot);
                return false;
            }
        }

        private bool askToSaveOpened;

        public async Task<bool> AskToSave()
        {
            // Bring the editor's latest text in before deciding there is nothing to save. If the editor did not
            // answer (timeout), do not trust the stale Saved flag — fall through to auto-save or the prompt, so a
            // just-typed edit is not dropped on close.
            // A close: the reader's own text kept where they did not edit, whatever the length (it is what a save or a
            // kept backup then writes).
            var flushed = await EditorViewModel.FlushContentAsync(keepSource: true);
            if ((flushed && EditorViewModel.Saved) || (SettingsViewModel.AutoSave && await AutoSaveFile()))
            {
                return true;
            }
            if (askToSaveOpened)
            {
                return false;
            }
            askToSaveOpened = true;
            ContentDialogResult result;
            try
            {
                result = await AppContentDialog.Create(
                    Locale.GetDialogString("AsKToSaveTitle"),
                    Locale.GetDialogString("AsKToSaveContent"),
                    Locale.GetDialogString("Cancel"),
                    Locale.GetDialogString("Save"),
                    Locale.GetDialogString("Don'tSave")).ShowAsync(AppViewModel.XamlRoot);
            }
            finally
            {
                // Reset whatever happens: left set, no tab and no window could be closed again.
                askToSaveOpened = false;
            }
            switch (result)
            {
                case ContentDialogResult.Primary:
                    var saveResult = await Save();
                    return saveResult;
                case ContentDialogResult.Secondary:
                    AutoBackup.DeleteBackup(FilePath, TabsViewModel?.ActiveTab?.DocumentId);
                    // The changes let go, their backup too: the list says it was chosen, in case they are looked for later.
                    NoteFileDecision("closedUnsaved", FilePath ?? TabsViewModel?.ActiveTab?.Title, "FileNotice.ClosedUnsaved", "Closed without saving; the unsaved changes were discarded.");
                    return true;
                case ContentDialogResult.None:
                    return false;
            }
            return false;
        }

        /// <summary>
        /// Reopens the documents of the last session as tabs (only for the first window, before the editor is up).
        /// The active one is loaded into the editor state (no message: the editor gets it from GetSettings); the others
        /// come back as tabs not read yet, read after the page has its document (<see cref="SessionLoaded"/>) or when
        /// switched to. Every file was read first, one after another, and the page waited for them all: a blank window
        /// for seconds with long documents among the tabs (E2E SR01). Returns false when nothing was restored.
        /// </summary>
        private async Task<bool> RestoreSession(SessionMemory.Session session)
        {
            // The session the start already loaded (LoadStartUpMarkdown): loading it again looked for every file again,
            // up to SessionMemory.LookBudget each time on the window's thread, a session file on a share gone (audit
            // 2026-12-23 P12; todo P10a's "Load() once").
            // The session's files whose save was cut off part way, put back as the session was looked at (SessionMemory).
            foreach (var recovered in SessionMemory.TakeRecovered())
                await NoteSaveRecovered(recovered);
            if (session == null || TabsViewModel == null) return false;
            var files = session.Files.Where(f => !TryGetOpenedWindow(f, out _)).ToList();
            // Closed on an untitled document kept from its backup (Keep unsaved changes when closing): it is the document the
            // start shows, from its backup, the files' tabs read after it. The first file was shown instead, and the untitled
            // one switched to once the page had drawn that file - seconds later, a jump the reader saw (hp88, 2026-11-16).
            var (untitledId, untitledText) = await KeptUntitledAsync(session.ActiveDocumentId);
            if (files.Count == 0 && untitledId == null) return false;
            var activeFile = untitledId != null ? null
                : session.ActiveIndex < session.Files.Count && files.Contains(session.Files[session.ActiveIndex]) ? session.Files[session.ActiveIndex] : files[0];
            // The tabs first, nothing read: they show at once, whatever reading the files waits for (on w10 the strip
            // came only with the active file read, 2.6 s after the window). The active document goes into the pristine
            // untitled tab, which stays where the active file is in the list.
            var blank = TabsViewModel.ActiveTab;
            var before = true;
            foreach (var file in files)
            {
                if (file == activeFile) { before = false; continue; }
                if (TabsViewModel.FindByPath(file) != null) continue;
                var placeholder = new DocumentTab { FilePath = file, Pending = true };
                if (before) TabsViewModel.Tabs.Insert(Math.Max(0, TabsViewModel.Tabs.IndexOf(blank)), placeholder);
                else TabsViewModel.Tabs.Add(placeholder);
            }
            Log.Debug($"RestoreSession: {TabsViewModel.Tabs.Count} tab(s) shown, {(untitledId != null ? "the untitled document closed on from its backup" : "reading " + Path.GetFileName(activeFile))}");
            StartupTiming.Reached("session tabs shown");
            if (untitledId != null)
            {
                ShowUntitledInBlankTab(untitledId, untitledText);
                StartupTiming.Reached("session active file read");
                var waiting = TabsViewModel.Tabs.Count(t => t.Pending);
                Log.Debug($"RestoreSession: {TabsViewModel.Tabs.Count} tab(s), active the untitled {untitledId}, {waiting} to read after it");
                if (waiting > 0) sessionLoading = ReadPendingTabsAsync();
                return true;
            }
            var loaded = false;
            try
            {
                // No tab is opened here: LoadFile reuses the pristine untitled one.
                loaded = await LoadFile(activeFile, true, false);
            }
            catch (Exception ex)
            {
                Log.Debug($"RestoreSession: {activeFile}: {ex.Message}");
            }
            StartupTiming.Reached("session active file read");
            var activeTab = loaded ? TabsViewModel.ActiveTab : null;
            if (activeTab == null && TabsViewModel.Tabs.Contains(blank) && TabsViewModel.Tabs.Count > 1)
                TabsViewModel.Tabs.Remove(blank);
            if (activeTab == null)
            {
                // The active one could not be read: the first of the others instead.
                var first = TabsViewModel.Tabs.FirstOrDefault(t => t.Pending);
                if (first == null) return false;
                await TabsViewModel.SwitchTo(first);
            }
            var pending = TabsViewModel.Tabs.Count(t => t.Pending);
            Log.Debug($"RestoreSession: {TabsViewModel.Tabs.Count} tab(s), active={TabsViewModel.ActiveTab?.FilePath}, {pending} to read after it");
            if (pending > 0) sessionLoading = ReadPendingTabsAsync();
            return true;
        }

        private Task sessionLoading = Task.CompletedTask;

        /// <summary>The last session's other tabs read (or given up on): automation waits for it, as for the startup document.</summary>
        public Task SessionLoaded => sessionLoading;

        // After the page has had its document: the reply to GetSettings goes out first.
        private async Task ReadPendingTabsAsync()
        {
            await Task.Delay(200);
            var clock = System.Diagnostics.Stopwatch.StartNew();
            foreach (var tab in TabsViewModel.Tabs.Where(t => t.Pending).ToList())
            {
                try
                {
                    await LoadIntoTab(tab, mayAsk: false);
                }
                catch (Exception ex)
                {
                    Log.Debug($"RestoreSession: {tab.FilePath}: {ex.Message} (read when switched to)");
                }
            }
            Log.Debug($"RestoreSession: the other tabs read in {clock.ElapsedMilliseconds} ms");
        }

        /// <summary>
        /// Reads a session tab's file into the tab itself, the editor untouched (it shows another document). A backup that
        /// differs is taken without asking when unsaved changes are kept on close; otherwise it is asked about only with
        /// <paramref name="mayAsk"/> (the tab being switched to) - false: the tab stays not read. Throws when the file
        /// cannot be read.
        /// </summary>
        public async Task<bool> LoadIntoTab(DocumentTab tab, bool mayAsk)
        {
            if (tab == null || !tab.Pending) return true;
            var path = tab.FilePath;
            // The tab read into (Services.DocumentOperation): closed meanwhile, or given another file, it takes nothing.
            var op = DocumentOperation.Of(TabsViewModel, tab);
            if (!File.Exists(path)) await PutBackUnfinishedSave(path);
            if (!File.Exists(path)) throw new FileNotFoundException("File does not exist.", path);
            var (text, format) = await TextFileFormat.ReadAsync(path);
            var fileHash = Common.SimpleHash(text);
            string markdown = text;
            var backup = await AutoBackup.GetBackup(path);
            if (backup != null && Common.SimpleHash(backup) != fileHash)
            {
                if (SettingsViewModel.KeepUnsavedOnClose) markdown = backup;
                else if (!mayAsk) return false;
                else markdown = await CheckBackup(path, fileHash) ?? text;
            }
            // Read meanwhile (switched to while this one was reading): that one counts. Closed, or another file put in it: so
            // does that.
            if (!tab.Pending || !op.SameDocument || tab.FilePath != path) return true;
            EditionHooks.ReportDocumentOnDisk(path, text, written: false);
            tab.FileFormat = format;
            tab.Markdown = markdown;
            tab.FileHash = fileHash;
            tab.DiskHash = fileHash;
            tab.CurrentHash = Common.SimpleHash(markdown);
            tab.Saved = tab.CurrentHash == fileHash;
            tab.AutoSavedSucc = true;
            tab.AutoSaveHeldBack = null;
            // As LoadFile leaves the editor: a backup taken counts as loaded (its history is the backup's).
            tab.FileLoaded = !tab.Saved;
            tab.History.InitHistory(markdown);
            tab.IsDirty = !tab.Saved;
            tab.Pending = false;
            return true;
        }

        /// <summary>The window's start brings the last session back (no file asked for on the command line).</summary>
        public bool StartsWithSession => string.IsNullOrEmpty(CommandLine.GetOpenFilePath(AppViewModel.CommandLineArgs))
            && (SettingsViewModel.KeepUnsavedOnClose || SettingsViewModel.FileStartupAction == Enums.FileStartupAction.RestoreSession);

        /// <summary>
        /// A start with a file asked for (a double-click in Explorer, the command line) that brings the last session back
        /// behind it: the start's setting restores the session (or unsaved changes are kept on close), and this is the only
        /// window - a file handed to a running app (a second window, a tab in the running one) is not a start.
        /// </summary>
        private bool RestoresSessionBehindFile => TabsViewModel != null
            && (SettingsViewModel.KeepUnsavedOnClose || SettingsViewModel.FileStartupAction == Enums.FileStartupAction.RestoreSession)
            && !AppViewModel.GetInstances().Any(x => x != AppViewModel && x.MainWindow != IntPtr.Zero);

        /// <summary>
        /// The last session is being brought back behind the document the start opened: until its tabs are in, the window's
        /// close writes no session - it would have been only the opened document, and the others lost.
        /// </summary>
        public bool SessionRestorePending { get; private set; }

        /// <summary>
        /// The start's documents are in (LoadStartUpMarkdown done: the session's tabs, the untitled ones kept, a question
        /// about recovering them answered). Until then the save timer writes no session: written over the blank tab the
        /// window starts with, or before the untitled ones came back, a crash then lost the session (P13).
        /// </summary>
        public bool StartupDocumentsIn { get; private set; }

        public async Task LoadStartUpMarkdown()
        {
            var path = CommandLine.GetOpenFilePath(AppViewModel.CommandLineArgs);
            if (!string.IsNullOrEmpty(path))
            {
                // The session was not read with a file asked for, and the window's close then wrote the opened one alone
                // over it: every tab open before was gone (the user's 79, 2026-12-20). The opened file is shown first, as
                // without a session; the session's tabs come in to its left once the page has it.
                var behind = RestoresSessionBehindFile;
                if (behind) SessionRestorePending = true;
                try
                {
                    await LoadFile(path, true, false);
                }
                catch (Exception)
                {
                    await NewFileFun(false);
                }
                if (behind)
                {
                    StartupTiming.Reached("opened file read, the session to come behind it");
                    Home?.ShowIfWanted();
                    sessionLoading = RestoreSessionBehindOpenedAsync();
                    // The rest behind it: SessionRestorePending says when it is in.
                    StartupDocumentsIn = true;
                    return;
                }
            }
            SessionMemory.Session session = null;
            if (string.IsNullOrEmpty(path))
            {
                // Documents kept when the window closed (Settings > Keep unsaved changes when closing) come back with the
                // tabs they were in, whatever the start-up setting says.
                var action = SettingsViewModel.KeepUnsavedOnClose ? Enums.FileStartupAction.RestoreSession : SettingsViewModel.FileStartupAction;
                if (action == Enums.FileStartupAction.RestoreSession) session = SessionMemory.Load();
                switch (action)
                {
                    case Enums.FileStartupAction.OpenLast:
                        await AccessHistory.EnsureInitialized();
                        if (AccessHistory.FileRecentlyOpened.FirstOrDefault() is string lastFile && !TryGetOpenedWindow(lastFile, out _) && (File.Exists(lastFile) || SafeFile.HasUnfinishedSave(lastFile)))
                            await LoadFile(lastFile, true);
                        break;
                    case Enums.FileStartupAction.RestoreSession:
                        if (!await RestoreSession(session))
                            await NewFileFun(false);
                        break;
                    default:
                        await NewFileFun(false);
                        break;
                }
            }
            // Nothing to show (no file asked for, the session's or the last file gone, a new document): the home page,
            // when the settings want it. Before the recovery question, which a recovered document then answers.
            Home?.ShowIfWanted();
            await RecoverUntitledBackupsAsync();
            RestoreSessionTabs(session);
            StartupDocumentsIn = true;
        }

        /// <summary>
        /// The last session brought back behind the document the start opened (<see cref="LoadStartUpMarkdown"/>), once the
        /// page has shown it: the session's tabs, not read, to its left in their old order and read after; the untitled
        /// documents kept from their backups among them; the opened one rightmost, or in its old place when the session had
        /// it (not twice), and still the one shown.
        /// </summary>
        private async Task RestoreSessionBehindOpenedAsync()
        {
            try
            {
                var clock = System.Diagnostics.Stopwatch.StartNew();
                // The page's first document first: nothing of the session is in its way (the reading, the tabs, a question).
                while ((EditorViewModel.LoadId == 0 || EditorViewModel.ConfirmedLoadId < EditorViewModel.LoadId) && clock.ElapsedMilliseconds < 15000)
                    await Task.Delay(50);
                var shownAfter = clock.ElapsedMilliseconds;
                // Off the window's thread: the session's files are looked for (up to SessionMemory.LookBudget), the shown one
                // stays live meanwhile.
                var session = await Task.Run(() => SessionMemory.Load());
                foreach (var recovered in SessionMemory.TakeRecovered())
                    await NoteSaveRecovered(recovered);
                var tabs = TabsViewModel;
                var opened = tabs.ActiveTab;
                var openedPath = FilePath;
                if (session != null)
                {
                    var openedIndex = session.Files.FindIndex(f => SamePath(f, openedPath));
                    for (var i = 0; i < session.Files.Count; i++)
                    {
                        var file = session.Files[i];
                        if (i == openedIndex || TryGetOpenedWindow(file, out _) || tabs.FindByPath(file) != null) continue;
                        var placeholder = new DocumentTab { FilePath = file, Pending = true };
                        if (openedIndex < 0 || i < openedIndex) tabs.Tabs.Insert(Math.Max(0, tabs.Tabs.IndexOf(opened)), placeholder);
                        else tabs.Tabs.Add(placeholder);
                    }
                }
                // Untitled documents kept on close come back from their backups (asked about, when not kept on close).
                await RecoverUntitledBackupsAsync();
                if (session != null)
                {
                    string Key(DocumentTab t) => SessionMemory.OrderKey(t == tabs.ActiveTab ? FilePath : t.FilePath, t.DocumentId);
                    var keys = tabs.Tabs.Select(Key).Select(k => k.StartsWith("untitled:") ? k : FullPathOr(k)).ToList();
                    var order = (session.Order is { Count: > 0 } ? session.Order : session.Files).Select(k => k.StartsWith("untitled:") ? k : FullPathOr(k)).ToList();
                    var wanted = SessionMemory.ArrangeBehindOpened(keys, order, string.IsNullOrEmpty(openedPath) ? null : FullPathOr(openedPath))
                        .Select(i => tabs.Tabs[i]).ToList();
                    for (var i = 0; i < wanted.Count; i++)
                    {
                        var now = tabs.Tabs.IndexOf(wanted[i]);
                        if (now != i) tabs.Tabs.Move(now, i);
                    }
                }
                SessionRestorePending = false;
                var pending = tabs.Tabs.Count(t => t.Pending);
                Log.Debug($"RestoreSession: behind the opened {Path.GetFileName(openedPath) ?? "document"} ({shownAfter} ms after it was shown): {tabs.Tabs.Count} tab(s), at {tabs.Tabs.IndexOf(opened)}, {pending} to read");
                if (pending > 0) await ReadPendingTabsAsync();
            }
            catch (Exception ex)
            {
                Log.Debug($"RestoreSession: behind the opened document: {ex.Message}");
            }
            finally
            {
                SessionRestorePending = false;
            }
        }

        private static bool SamePath(string a, string b) => !string.IsNullOrEmpty(a) && !string.IsNullOrEmpty(b)
            && string.Equals(FullPathOr(a), FullPathOr(b), StringComparison.OrdinalIgnoreCase);

        private static string FullPathOr(string path)
        {
            try { return Path.GetFullPath(path); } catch { return path; }
        }

        private static bool untitledRecoveryDone;

        // The untitled document a session was closed on, from its backup: kept only with Keep unsaved changes when closing
        // (without it the backups are asked about, after the start); none when it has no backup or it cannot be read.
        private async Task<(string Id, string Text)> KeptUntitledAsync(string documentId)
        {
            if (documentId == null || !SettingsViewModel.KeepUnsavedOnClose) return (null, null);
            var backup = AutoBackup.UntitledBackups().FirstOrDefault(b => b.documentId == documentId);
            if (backup.file == null) return (null, null);
            try { return (documentId, await File.ReadAllTextAsync(backup.file)); }
            catch (Exception ex) { Log.Debug($"RestoreSession: the untitled {documentId} could not be read: {ex.Message}"); return (null, null); }
        }

        // An untitled document from its backup put into the blank tab, in the editor: unsaved, its own document id.
        private void ShowUntitledInBlankTab(string documentId, string text)
        {
            TabsViewModel.ActiveTab.RestoreIdentity(documentId);
            FilePath = null;
            FileFormat = TextFileFormat.Default;
            EditorViewModel.FileHash = Common.SimpleHash(Common.DefaultMarkdwn);
            EditorViewModel.Markdown = text;
            EditorViewModel.CurrentHash = Common.SimpleHash(text);
            EditorViewModel.Saved = false;
            EditorViewModel.AutoSavedSucc = false;
            EditorViewModel.FileLoaded = true;
            EditorViewModel.History.InitHistory(text);
            TabsViewModel.ActiveTab.BackupHash = EditorViewModel.CurrentHash;
        }

        private async Task<bool> AskToRecover()
        {
            var dialog = AppContentDialog.Create();
            dialog.Title = Locale.GetDialogString("RecoverTitle");
            dialog.Content = Locale.GetDialogString("RecoverContent");
            dialog.PrimaryButtonText = Locale.GetDialogString("Recover");
            dialog.SecondaryButtonText = Locale.GetDialogString("Delete");
            dialog.DefaultButton = ContentDialogButton.Primary;
            return await dialog.ShowAsync(AppViewModel.XamlRoot) == ContentDialogResult.Primary;
        }

        /// <summary>
        /// Untitled documents the last run left unsaved (it crashed, or was killed) come back as tabs of the first window,
        /// each with its own document id - once per process, after asking. Recover reopens them; Delete throws them away.
        /// </summary>
        private async Task RecoverUntitledBackupsAsync()
        {
            if (untitledRecoveryDone || TabsViewModel == null) return;
            untitledRecoveryDone = true;
            var backups = AutoBackup.UntitledBackups();
            if (backups.Count == 0) return;
            var asked = !SettingsViewModel.KeepUnsavedOnClose;
            if (asked && !await AskToRecover())
            {
                foreach (var (documentId, _) in backups) AutoBackup.DeleteBackup(null, documentId);
                NoteFileDecision("backupDeleted", null, "FileNotice.BackupDeleted", "Unsaved changes in the backup were deleted.");
                return;
            }
            if (asked) NoteFileDecision("restored", null, "FileNotice.Restored", "Unsaved changes restored from the backup.");
            var intoEditor = false;
            foreach (var (documentId, file) in backups)
            {
                string text;
                try { text = await File.ReadAllTextAsync(file); }
                catch (Exception ex) { Log.Debug($"recover untitled {documentId}: {ex.Message}"); continue; }
                if (TabsViewModel.Tabs.Any(t => t.DocumentId == documentId)) continue;
                if (TabsViewModel.IsActiveTabBlank)
                {
                    // Nothing else open (no session): the first one goes into the blank tab, in the editor.
                    ShowUntitledInBlankTab(documentId, text);
                    intoEditor = true;
                    continue;
                }
                // The others come back behind the active one, as the session's other tabs do: each made the active tab
                // in turn, the start showed the last of them instead of the tab the reader had closed on.
                var tab = new DocumentTab
                {
                    Markdown = text,
                    FileHash = Common.SimpleHash(Common.DefaultMarkdwn),
                    CurrentHash = Common.SimpleHash(text),
                    Saved = false,
                    AutoSavedSucc = false,
                    FileLoaded = true,
                    IsDirty = true,
                };
                tab.RestoreIdentity(documentId);
                tab.History.InitHistory(text);
                tab.BackupHash = tab.CurrentHash;
                TabsViewModel.Tabs.Add(tab);
            }
            Log.Debug($"recovered {backups.Count} untitled document(s)");
            if (intoEditor) EditorViewModel.PostLoadFile(EditorViewModel.Markdown);
        }

        /// <summary>
        /// Once the untitled documents are back from their backups: the tabs in the order they were closed in (the untitled
        /// ones came after the files), and the tab the reader closed on shown - an untitled one is named by its document id,
        /// having no file in the list.
        /// </summary>
        private void RestoreSessionTabs(SessionMemory.Session session)
        {
            var tabs = TabsViewModel;
            if (session == null || tabs == null) return;
            if (session.Order is { Count: > 0 } order)
            {
                var place = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                for (var i = 0; i < order.Count; i++) place.TryAdd(order[i], i);
                int Place(DocumentTab t) => place.TryGetValue(SessionMemory.OrderKey(t == tabs.ActiveTab ? FilePath : t.FilePath, t.DocumentId), out var i) ? i : int.MaxValue;
                // Stable: tabs the session did not have keep their order, after the ones it had.
                var wanted = tabs.Tabs.Select((t, i) => (Tab: t, Place: Place(t), Now: i)).OrderBy(x => x.Place).ThenBy(x => x.Now).Select(x => x.Tab).ToList();
                for (var i = 0; i < wanted.Count; i++)
                {
                    var now = tabs.Tabs.IndexOf(wanted[i]);
                    if (now != i) tabs.Tabs.Move(now, i);
                }
            }
            if (session.ActiveDocumentId is string id && tabs.Tabs.FirstOrDefault(t => t.DocumentId == id) is { } shown && shown != tabs.ActiveTab)
            {
                // Not switched here: this is the startup the page waits for (GetSettings), so the page has no document yet
                // and could not hand one over - the switch was given up and the start showed the first file (SR03 on hp,
                // whose page comes later than w10's, 2026-11-14). Switched once the page has taken its document; part of
                // the session's loading, which automation waits for.
                var from = tabs.ActiveTab;
                sessionLoading = Task.WhenAll(sessionLoading, SwitchOnceShownAsync(tabs, from, shown));
            }
        }

        // The session's untitled document shown once the page has the startup one (its load confirmed), unless the reader
        // has gone to another tab meanwhile.
        private async Task SwitchOnceShownAsync(TabsViewModel tabs, DocumentTab from, DocumentTab to)
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            while (EditorViewModel.ConfirmedLoadId < EditorViewModel.LoadId && clock.ElapsedMilliseconds < 15000)
                await Task.Delay(50);
            if (tabs.ActiveTab != from || !tabs.Tabs.Contains(to))
            {
                Log.Debug("RestoreSession: another tab shown meanwhile; not back on the untitled document");
                return;
            }
            Log.Debug($"RestoreSession: back on the untitled document the session was closed on ({clock.ElapsedMilliseconds} ms after the start's)");
            await tabs.SwitchTo(to);
        }

        /// <summary>
        /// What in the shown document will not come out right (File > Check Document): pictures and linked files not
        /// there, links to headings it does not have, formulas and diagrams the editor could not draw. Its text brought
        /// up to date first.
        /// </summary>
        public async Task<List<DocumentProblem>> CheckDocumentAsync()
        {
            var editor = AppViewModel.EditorViewModel;
            await editor.FlushContentAsync(2000);
            var text = editor.Markdown ?? "";
            var folder = string.IsNullOrEmpty(FilePath) ? null : Path.GetDirectoryName(FilePath);
            var imageFolder = string.IsNullOrEmpty(FilePath) ? null : ImageBasePath;
            // The page's word on what it drew and on the headings' anchors (the same anchors a click on a link finds).
            var (notDrawn, headings) = await editor.QueryNotDrawnAsync();
            var hasHeading = headings == null ? null : DocumentCheck.HeadingMatcher(headings);
            var problems = await Task.Run(() => DocumentCheck.Run(text, folder, imageFolder, hasHeading));
            foreach (var (kind, source) in notDrawn)
                problems.Add(new DocumentProblem(DocumentProblemKind.NotDrawn, 0, kind, source));
            Log.Debug($"check document: {problems.Count} problem(s): {string.Join(", ", problems.GroupBy(p => p.Kind).Select(g => $"{g.Key} {g.Count()}"))}");
            return problems;
        }

        /// <summary>
        /// Before an export: the document checked, and when something will not come out right the reader told and asked
        /// whether to export anyway. True to go on. An edition's export (Word) asks the same.
        /// </summary>
        public async Task<bool> ConfirmExportAsync()
        {
            if (FileTypeHelper.IsPlainTextDocument(FilePath)) return true;
            var problems = await CheckDocumentAsync();
            if (problems.Count == 0) return true;
            return await Controls.DocumentCheckDialog.ShowAsync(AppViewModel, problems, beforeExport: true);
        }

        private bool quickOpenShown;

        // The file chosen opened in a tab, as Open opens one. Asked twice quickly, one box.
        private async void QuickOpen()
        {
            if (quickOpenShown) return;
            quickOpenShown = true;
            try
            {
                var path = await QuickOpenDialog.PickAsync(AppViewModel);
                if (path != null) await OpenFile(path);
            }
            catch (Exception ex)
            {
                Log.Debug($"quick open: {ex.Message}");
            }
            finally
            {
                quickOpenShown = false;
            }
        }

        // The problems listed (or that there are none); a row clicked finds its place.
        private async void CheckDocument()
        {
            try
            {
                await DocumentCheckDialog.ShowAsync(AppViewModel, await CheckDocumentAsync(), beforeExport: false);
            }
            catch (Exception ex)
            {
                Log.Debug($"check document: {ex.Message}");
            }
        }

        private async void Export(ExportConfig config)
        {
            try
            {
                if (!await ConfirmExportAsync()) return;
                await ExportAsync(config);
            }
            catch (Exception ex)
            {
                // A configuration that cannot be read (its JSON, a bad extension) or a picker that fails: said, not the
                // app ended.
                Log.Debug($"export: {ex}");
                await AppContentDialog.Create(Locale.GetDialogString("ExportErrorTitle"), ex.Message, Locale.GetString("Ok")).ShowAsync(AppViewModel.XamlRoot);
            }
        }

        /// <summary>
        /// An export written to <paramref name="filePath"/>: what Settings > Export > After export says - a notice, the
        /// file or its folder opened, or nothing. Every export format comes here (the edition's too).
        /// </summary>
        public void Exported(string filePath)
        {
            Log.Debug($"export: written {filePath}, then {SettingsViewModel.AfterExport}");
            try
            {
                switch (SettingsViewModel.AfterExport)
                {
                    case Enums.ExportAfterAction.Notify: AppViewModel.UIViewModel.ShowExported(filePath); break;
                    case Enums.ExportAfterAction.OpenFile: Common.OpenFile(filePath); break;
                    case Enums.ExportAfterAction.OpenFolder: Common.OpenFileLocation(filePath); break;
                }
            }
            catch (Exception ex)
            {
                // No program for the file type, say: the export itself is done, so the notice says where it is.
                Log.Debug($"export: after export failed: {ex.Message}");
                AppViewModel.UIViewModel.ShowExported(filePath);
            }
        }

        /// <summary>An export with the file already chosen, as after the save dialog (the test host skips the dialog).</summary>
        public void ExportTo(ExportConfig config, string filePath)
        {
            string basePath = null;
            if (config.Type == Enums.ExportType.PDF || config.Type == Enums.ExportType.Image)
                basePath = ImageBasePath;
            MarkdownEditor?.PostMessage("Export", new
            {
                type = "export",
                title = Path.GetFileNameWithoutExtension(filePath),
                // The page gives this back with the HTML; the file and the format wait here under it.
                context = new { ticket = pendingExports.Add(config.Id, filePath, FilePath) },
                basePath,
                // A PDF or a picture folds nothing: every <details> block in it open. An HTML file keeps them as written.
                openDetails = config.Type == Enums.ExportType.PDF || config.Type == Enums.ExportType.Image,
                options = config.LoadExportConfig()
            });
        }

        private async Task ExportAsync(ExportConfig config)
        {
            var filePicker = new FileSavePicker();
            filePicker.SetOwnerWindow(AppViewModel.MainWindow);
            config.FileExtensions.ForEach(x => filePicker.FileTypeChoices.Add(x.name, new List<string> { x.extension }));
            // Default to the document's own name (a PDF of readme.md is offered as readme.pdf), the extension
            // coming from the chosen format; an unsaved document has no name, so fall back to "untitled".
            filePicker.SuggestedFileName = FilePath != null ? Path.GetFileNameWithoutExtension(FilePath) : (FileName ?? "untitled");
            var file = await FilePickersExtensions.ShowAsync(() => filePicker.PickSaveFileAsync());
            if (file == null) return;
            ExportTo(config, file.Path);
        }

        private void Print()
        {
            MarkdownEditor?.PostMessage("Export", new
            {
                type = "print",
                context = new { ticket = pendingExports.AddPrint(FilePath) },
                basePath = ImageBasePath,
                title = FileName ?? "untitled"
            });
        }

        private async void Import()
        {
            try
            {
                var filePicker = new FileOpenPicker() { FileTypeFilter = { ".html" } };
                filePicker.SetOwnerWindow(AppViewModel.MainWindow);
                var file = await FilePickersExtensions.ShowAsync(() => filePicker.PickSingleFileAsync());
                if (file != null)
                {
                    var text = await File.ReadAllTextAsync(file.Path);
                    MarkdownEditor?.PostMessage("ImportFile", new { type = Path.GetExtension(file.Path).Substring(1), text });
                }
            }
            catch (Exception ex)
            {
                await AppContentDialog.Create(Locale.GetDialogString("ImportErrorTitle"), ex.Message, Locale.GetDialogString("Ok")).ShowAsync(AppViewModel.XamlRoot);
            }
        }

        private async void OnStartup()
        {
            try
            {
                // Remote documents: their state followed in this window; uploads left at the last exit resumed (once).
                WireRemote();
                ResumeRemoteUploads();
                if (string.IsNullOrEmpty(WorkFolder))
                {
                    switch (SettingsViewModel.FolderStartupAction)
                    {
                        case Enums.FolderStartupAction.OpenLast:
                            await AccessHistory.EnsureInitialized();
                            if (AccessHistory.FolderRecentlyOpened.FirstOrDefault() is string lastFolder && Directory.Exists(lastFolder))
                                await LoadFolder(lastFolder);
                            // The last one a remote folder still on the list: the side bar on it again (its last listing shown
                            // at once, listed again when it is reachable).
                            else if (AccessHistory.FolderRecentlyOpened.FirstOrDefault() is string lastRemote && RemotePaths.TryParse(lastRemote, out var lastLocation, out _)
                                && RemoteLocations.Shared.Get(lastLocation) != null)
                            {
                                Log.Debug("startup: the side bar on the last remote folder again");
                                WorkFolderIsExplicit = true;
                                RemoteRoot = lastRemote;
                            }
                            break;
                        case Enums.FolderStartupAction.OpenFolder:
                            if (Directory.Exists(SettingsViewModel.StartupOpenFolder))
                                await LoadFolder(SettingsViewModel.StartupOpenFolder);
                            break;
                    }
                }
            }
            catch
            {
                // Ignore
            }
        }

        public static bool TryGetOpenedWindow(string filePath, out IntPtr window)
        {
            if (string.IsNullOrEmpty(filePath))
            {
                window = default;
                return false;
            }
            window = AppViewModel.GetInstances().Where(x => x.FileViewModel.FilePath?.ToLower() == filePath.ToLower() || x.FileViewModel.arrival.IsArriving(filePath) || (x.TabsViewModel?.IsOpenInAnyTab(filePath) ?? false)).FirstOrDefault()?.MainWindow ?? default;
            return window != default;
        }

        public bool RenameFile(string to)
        {
            if (!File.Exists(FilePath))
                return false;
            var fileOperation = ServiceProvider.GetService<IFileOperation>();
            var oldPath = FilePath;
            if (fileOperation.Rename(oldPath, to))
            {
                Favorites.Shared.Rename(oldPath, to);
                FilePath = to;
                EditionHooks.ReportActivity(ActivityKind.DocumentRenamed, AppViewModel, oldPath);
                return true;
            }
            return false;
        }

        public void Dispose()
        {
            CursorMemory.Flush();
            DocumentMarks.Flush();
            saveFileTimer.Stop();
            fileReloadTimer.Stop();
            StopWatchFile();
            disposables.Dispose();
        }

        private void OnFilePathChanged()
        {
            StartWatchFile();
            OnRemoteDocumentShown();
        }

        private void IgnoreOwnFileWrite()
        {
            ignoreExternalChangeUntil = DateTime.UtcNow.AddMilliseconds(1000);
        }

        private void StartWatchFile()
        {
            StopWatchFile();
            if (!SettingsViewModel.AutoReload || string.IsNullOrEmpty(FilePath))
                return;
            // A remote document's working copy is written by this app only: its server's version is looked at instead
            // (FileViewModel.Remote, docs/remote-tree-design.md §5).
            if (RemoteLocations.IsWorkingCopy(FilePath))
                return;
            var dir = Path.GetDirectoryName(FilePath);
            var name = Path.GetFileName(FilePath);
            if (string.IsNullOrEmpty(dir) || string.IsNullOrEmpty(name) || !Directory.Exists(dir))
                return;
            try
            {
                fileWatcher = new FileSystemWatcher
                {
                    Path = dir,
                    Filter = name,
                    NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.Size | NotifyFilters.FileName | NotifyFilters.CreationTime,
                    IncludeSubdirectories = false
                };
                fileWatcher.Changed += OnDiskFileEvent;
                fileWatcher.Created += OnDiskFileEvent;
                fileWatcher.Deleted += OnDiskFileEvent;
                fileWatcher.Renamed += OnDiskFileRenamed;
                fileWatcher.Error += OnDiskWatchError;
                fileWatcher.EnableRaisingEvents = true;
                // Looked at once now it is watched: a change written between the file being read and the watcher starting
                // (while it opened, while reloading was off, while the tab was in the background) had no event and was
                // never offered. Quiet when the disk holds what was read.
                Log.Debug($"watch: started on {name}; the file looked at once");
                ScheduleReloadFromDisk();
            }
            catch
            {
                StopWatchFile();
            }
        }

        private void StopWatchFile()
        {
            if (fileWatcher == null)
                return;
            fileWatcher.EnableRaisingEvents = false;
            fileWatcher.Changed -= OnDiskFileEvent;
            fileWatcher.Created -= OnDiskFileEvent;
            fileWatcher.Deleted -= OnDiskFileEvent;
            fileWatcher.Renamed -= OnDiskFileRenamed;
            fileWatcher.Error -= OnDiskWatchError;
            fileWatcher.Dispose();
            fileWatcher = null;
        }

        // The watcher lost events (its buffer overflowed, a burst of writes) or stopped (a network folder gone and back):
        // what changed meanwhile was never offered (R06). Watched anew a moment later, which looks at the file once - the
        // disk's text against what was read.
        private void OnDiskWatchError(object sender, ErrorEventArgs e)
        {
            Log.Debug($"watch: the watcher failed ({e.GetException()?.GetType().Name}: {e.GetException()?.Message}); watched again and the file looked at");
            var watcher = sender as FileSystemWatcher;
            _ = Task.Delay(1000).ContinueWith(_ => dispatcherQueue?.TryEnqueueSafe(() =>
            {
                if (disposables.IsDisposed || fileWatcher != watcher) return;
                StartWatchFile();
            }), TaskScheduler.Default);
        }

        private void OnDiskFileEvent(object sender, FileSystemEventArgs e)
        {
            // Which events came and whether our own write's second hid them: a change outside not offered (XF01 on W10,
            // 2026-11-04) left nothing in the log to tell a missed event from one passed over.
            Log.Debug($"watch: {e.ChangeType} {Path.GetFileName(e.FullPath)}{(DateTime.UtcNow < ignoreExternalChangeUntil ? " (inside the second after our own write: looked at once it is over)" : "")}");
            ScheduleReloadFromDisk();
        }

        // A saved file is written by replacing it: the content goes to a temporary file, and the original is
        // renamed aside before the new one takes its place. That internal rename must not be mistaken for the
        // user renaming the file in Explorer — following it pointed the editor at a "*.md~RF….TMP" backup.
        private static bool LooksLikeSaveArtifact(string path)
        {
            var name = Path.GetFileName(path) ?? string.Empty;
            return name.EndsWith(".TMP", StringComparison.OrdinalIgnoreCase) ||
                   name.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase) ||
                   name.Contains("~RF") ||
                   (name.StartsWith(".") && name.Contains(".tmp"));
        }

        private void OnDiskFileRenamed(object sender, RenamedEventArgs e)
        {
            dispatcherQueue?.TryEnqueueSafe(() =>
            {
                if (disposables.IsDisposed)
                    return;
                // The document itself given another name: followed even just after our own write. The atomic replace
                // never renames the document to a name of its own (only to a save artifact, ~RF….TMP), and a rename
                // ignored here was ignored for good - the window kept a name the file no longer had.
                if (!string.IsNullOrEmpty(FilePath) &&
                    string.Equals(e.OldFullPath, FilePath, StringComparison.OrdinalIgnoreCase) &&
                    !string.IsNullOrEmpty(e.FullPath) &&
                    !LooksLikeSaveArtifact(e.FullPath))
                {
                    var oldPath = FilePath;
                    FilePath = e.FullPath;
                    _ = AccessHistory.RecordFileHistory(FilePath);
                    EditionHooks.ReportActivity(ActivityKind.DocumentRenamed, AppViewModel, oldPath);
                    return;
                }
                // Our own write, in progress: the rename is part of the atomic replace, not the user's doing.
                if (DateTime.UtcNow < ignoreExternalChangeUntil)
                    return;
                ScheduleReloadFromDisk();
            });
        }

        // An event inside the second after our own write is not dropped but looked at once that second is over: it was
        // dropped for good, and another program's change then (R06) - or the next document's, the second being the window's
        // and not the file's (XF01 opened its file just after SB08 saved another in the same window) - was never offered.
        // Looking costs a read: the content check tells our own write (the disk holds what we wrote) from anyone else's.
        private void ScheduleReloadFromDisk()
        {
            dispatcherQueue?.TryEnqueueSafe(() =>
            {
                if (disposables.IsDisposed)
                    return;
                var wait = ignoreExternalChangeUntil - DateTime.UtcNow;
                fileReloadTimer.Stop();
                fileReloadTimer.Interval = wait > TimeSpan.FromMilliseconds(300) ? wait + TimeSpan.FromMilliseconds(100) : TimeSpan.FromMilliseconds(400);
                fileReloadTimer.Start();
            });
        }

        private async void FileReloadTimerTick(object sender, object e)
        {
            fileReloadTimer.Stop();
            if (disposables.IsDisposed)
                return;
            // Another write of our own began meanwhile: looked at after its second instead.
            if (DateTime.UtcNow < ignoreExternalChangeUntil)
            {
                ScheduleReloadFromDisk();
                return;
            }
            await HandleExternalFileChange();
        }

        // asked: a save found the change (SaveCore) - the reader is asked even with reloading off, or an automatic save
        // would be held back for good with nobody asked.
        private async Task HandleExternalFileChange(bool asked = false)
        {
            if ((!SettingsViewModel.AutoReload && !asked) || string.IsNullOrEmpty(FilePath) || reloadDialogOpened)
            {
                if (!string.IsNullOrEmpty(FilePath)) Log.Debug($"external change: not looked at ({(reloadDialogOpened ? "a question is open" : "reloading is off")})");
                return;
            }

            var path = FilePath;
            // The document whose file changed (Services.DocumentOperation), not only its path.
            var op = DocumentOperation.Of(TabsViewModel);
            string text = null;
            TextFileFormat format = null;
            ulong diskHash = 0;
            // The encoding the reader chose for this file (Reopen with encoding), read in again; else guessed.
            var reread = FileFormat?.EncodingForRereading;
            for (var i = 0; i < 10; i++)
            {
                if (disposables.IsDisposed || FilePath != path || !op.Shown)
                    return;
                try
                {
                    if (!File.Exists(path))
                    {
                        if (EditorViewModel.Saved)
                        {
                            EditorViewModel.FileHash = EditorViewModel.CurrentHash == 0 ? 1UL : 0UL;
                            EditorViewModel.Saved = false;
                            // Taken without a question: the text stays, unsaved - said in the list, once.
                            NoteFileDecision("missing", path, "FileNotice.Missing", "The file was deleted or moved on disk; the text stays in the editor, unsaved.");
                        }
                        return;
                    }
                    // Read, decoded and hashed off the window's thread: the file is looked at on every tab switch now (the
                    // watcher started again looks at it once), and a long one decoded here held the editor's keys a moment
                    // after the switch (OL05, 3000 headings, W10 job 183, 2026-11-05).
                    var (reloaded, hash) = await Task.Run(async () =>
                    {
                        var read = await TextFileFormat.ReadAsync(path, reread);
                        return (read, Common.SimpleHash(read.Text));
                    });
                    diskHash = hash;
                    text = reloaded.Text;
                    // Hold the format locally; committing it to the shared FileFormat here — before the identity
                    // re-check below — would stamp this file's encoding/line-ending onto whatever document the
                    // reader switched to while the read was in flight.
                    format = reloaded.Format;
                    break;
                }
                catch (IOException)
                {
                    await Task.Delay(100);
                }
                catch
                {
                    return;
                }
            }
            if (text == null || disposables.IsDisposed || FilePath != path || !op.Shown)
                return;
            // The disk's format is taken only with the disk's text (each ApplyDiskText below, or the same text found
            // there): taken here, before anything was decided, it undid a line ending or UTF-8 change not saved yet, and a
            // guessed encoding replaced the reader's choice and was saved in (audit 2026-12-23 M9).

            if (diskHash == EditorViewModel.FileHash || diskHash == DiskHash)
            {
                Log.Debug($"external change: '{Path.GetFileName(path)}' holds what was last read or written; nothing to ask");
                return;
            }
            Log.Debug($"external change: '{Path.GetFileName(path)}' holds another version ({(EditorViewModel.Saved ? "nothing" : "changes")} unsaved here)");
            if (diskHash == EditorViewModel.CurrentHash)
            {
                FileFormat = format;
                EditorViewModel.FileHash = diskHash;
                EditorViewModel.Saved = true;
                return;
            }
            // The file holds what this window wrote before its last write: put back (a sync folder), not edited. Never
            // reloaded without a question, and the question says so - the reader's newer text is the default.
            var putBack = WrittenBefore(path, diskHash);
            if (putBack != null)
                Log.Debug($"external change: '{Path.GetFileName(path)}' holds what was written here at {putBack:HH:mm:ss}, before the last write - put back by something else (a sync folder?)");

            // Settings > General > "Ask before reload" (Settings.AskBeforeReload), off: a document with nothing unsaved is
            // reloaded with no question, as it always has; one with changes of the reader's own is still asked about.
            if (EditorViewModel.Saved && !SettingsViewModel.AskBeforeReload && putBack == null)
            {
                FileFormat = format;
                ApplyDiskText(text);
                return;
            }

            // Settings > General > "Reload a file changed on disk even with unsaved changes" (off by default; read only with
            // the asking off): the disk's version goes in with no question over the reader's changes too, which are kept as
            // a copy and one undo step back (the user, 2026-11-22). A save that found the change (asked) still asks: an
            // automatic save held back for good with nobody asked would be worse than a question.
            if (!SettingsViewModel.AskBeforeReload && SettingsViewModel.ReloadUnsavedWithoutAsking && !asked && putBack == null)
            {
                var mine = EditorViewModel.Markdown;
                string copied = null;
                if (mine != null)
                {
                    Log.Debug($"external change: '{Path.GetFileName(path)}' reloaded without a question; the reader's changes kept as a copy and one undo step back");
                    copied = await KeepVersion(path, mine, KeptUnsaved);
                    if (disposables.IsDisposed || FilePath != path || !op.Shown)
                        return;
                }
                EditionHooks.ReportDocumentOnDisk(path, text, written: false);
                FileFormat = format;
                ApplyDiskText(text, keepHistory: true);
                // Decided by the setting, with no question: the list is the only place that says so, and where theirs went.
                NoteFileDecision("reloaded", path, "FileNotice.ReloadedOverMine", "Reloaded the version on disk over your changes; Ctrl+Z brings them back.", copied, copyFailed: mine != null && copied == null);
                return;
            }

            // Two looks at once (the watcher's start and a tab's switch both look): the one that read second does not ask again.
            if (reloadDialogOpened)
                return;
            reloadDialogOpened = true;
            try
            {
                // Neither version is lost (a reader: "only the changes before can be thrown away?"). With changes of the
                // reader's own, Keep mine is the default - Enter reloaded and they were gone, with no undo and no backup -
                // and the version not kept is saved as a copy; reloaded, theirs is also one Ctrl+Z away.
                var unsaved = !EditorViewModel.Saved;
                var dialog = putBack != null
                    ? AppContentDialog.Create(
                        Locale.GetDialogString("ReloadPutBackTitle") ?? "文件被换回了旧版本",
                        string.Format(Locale.GetDialogString("ReloadPutBackContent") ?? "磁盘上的“{0}”变回了 {1} 保存的内容，比编辑器里的旧。同步盘有时会这样。保留当前内容，会把它重新保存到文件。", Path.GetFileName(path), putBack.Value.ToString("HH:mm:ss")),
                        Locale.GetDialogString("KeepCurrentAndSave") ?? "保留当前内容",
                        Locale.GetDialogString("UseOlderVersion") ?? "用旧版本")
                    : AppContentDialog.Create(
                        Locale.GetDialogString("ReloadFromDiskTitle") ?? "文件已在外部被修改",
                        unsaved ? ConflictContent() : Locale.GetDialogString("ReloadFromDiskContentClean") ?? "磁盘上的文件已更改，是否重新加载？",
                        unsaved ? Locale.GetDialogString("KeepMine") ?? "保留我的" : Locale.GetDialogString("Keep") ?? "保留",
                        Locale.GetDialogString("Reload") ?? "重新加载");
                if (unsaved || putBack != null) dialog.DefaultButton = ContentDialogButton.Close;
                var mine = EditorViewModel.Markdown;
                var result = await dialog.ShowAsync(AppViewModel.XamlRoot);
                if (disposables.IsDisposed || FilePath != path || !op.Shown)
                    return;
                if (result == ContentDialogResult.Primary)
                {
                    var copied = unsaved ? await KeepVersion(path, EditorViewModel.Markdown ?? mine, KeptUnsaved) : null;
                    if (disposables.IsDisposed || FilePath != path || !op.Shown)
                        return;
                    EditionHooks.ReportDocumentOnDisk(path, text, written: false);
                    // Put back: the newer text one Ctrl+Z away too.
                    FileFormat = format;
                    ApplyDiskText(text, keepHistory: unsaved || putBack != null);
                    // What was chosen, in the list (the dialog is gone): the reader's changes kept as a copy and one undo back.
                    if (putBack != null)
                        NoteFileDecision("putBackOlder", path, "FileNotice.PutBackUsedOlder", "Went back to the older version; Ctrl+Z brings the newer text back.", copied, copyFailed: unsaved && copied == null);
                    else if (unsaved)
                        NoteFileDecision("reloaded", path, "FileNotice.ReloadedOverMine", "Reloaded the version on disk over your changes; Ctrl+Z brings them back.", copied, copyFailed: copied == null);
                    else
                        NoteFileDecision("reloaded", path, "FileNotice.Reloaded", "Reloaded the version on disk.");
                }
                else
                {
                    // Kept: the disk's version would be written over by the next save - it is kept as a copy first (and
                    // in the version history, Pro). Not one put back: it is an older text of this window's own.
                    var copied = putBack == null ? await KeepVersion(path, text, KeptOnDisk) : null;
                    EditionHooks.ReportDocumentOnDisk(path, text, written: false);
                    // Kept, and the disk's version (when not one put back) gone to a copy: in the list whatever follows.
                    if (putBack != null)
                        NoteFileDecision("putBackKept", path, "FileNotice.PutBackKept", "The file had gone back to an older version (a sync folder?); the text in the editor was kept.");
                    else
                        NoteFileDecision("keptMine", path, "FileNotice.KeptMine", "Kept the text in the editor over the version on disk.", copied, copyFailed: copied == null);
                    if (disposables.IsDisposed || FilePath != path || !op.Shown)
                        return;
                    EditorViewModel.FileHash = diskHash;
                    DiskHash = diskHash;
                    EditorViewModel.Saved = EditorViewModel.CurrentHash == diskHash;
                    // Put back: the reader's text written to the file again now, automatic saving on or not.
                    if (putBack != null && !EditorViewModel.Saved)
                    {
                        Log.Debug($"external change: '{Path.GetFileName(path)}' put back; the text here kept and saved again");
                        await SaveCore(false, op);
                    }
                }
            }
            finally
            {
                reloadDialogOpened = false;
            }
        }

        /// <summary>
        /// The file read again in the encoding the reader chose (the status bar's encoding menu) - one with no byte order
        /// mark, read as UTF-8, that is GBK or Big5. Only a document with nothing unsaved: what was typed would be lost.
        /// </summary>
        public async Task<bool> ReopenWithEncodingAsync(string encodingName)
        {
            var path = FilePath;
            var op = DocumentOperation.Of(TabsViewModel);
            if (string.IsNullOrEmpty(path) || !EditorViewModel.Saved || !File.Exists(path)) return false;
            var (text, format) = await TextFileFormat.ReadAsync(path, TextFileFormat.EncodingByName(encodingName));
            if (disposables.IsDisposed || FilePath != path || !op.Shown || !EditorViewModel.Saved) return false;
            FileFormat = format;
            ApplyDiskText(text);
            return true;
        }

        /// <summary>The file to be written with this line ending ("\n", "\r\n"): the document turns unsaved.</summary>
        public void ChangeLineEnding(string lineEnding)
        {
            if (FileFormat.LineEnding == lineEnding) return;
            FileFormat = FileFormat.WithLineEnding(lineEnding);
            MarkUnsavedFormat();
        }

        /// <summary>The file to be written as UTF-8 (the text as shown): the document turns unsaved.</summary>
        public void ConvertToUtf8()
        {
            FileFormat = FileFormat.AsUtf8();
            EditorViewModel.AutoSaveHeldBack = null;
            MarkUnsavedFormat();
        }

        // The text is unchanged but the bytes on disk will not be: saved as when the file went missing, so a save (and
        // auto-save) writes it.
        private void MarkUnsavedFormat()
        {
            if (FilePath == null) return;
            EditorViewModel.FileHash = EditorViewModel.CurrentHash == 0 ? 1UL : 0UL;
            EditorViewModel.Saved = false;
        }

        // keepHistory: reloaded over the reader's unsaved changes - their text stays one undo step back (and its backup is
        // not deleted: the next save tick puts it right).
        /// <summary>
        /// A document's text put into the editor as it comes - new, read, recovered from a backup, reloaded, reset - with the
        /// state that goes with it, in one place (the modularity audit's M03: each way set the fields itself, and they had
        /// drifted - a new document recovered from a backup kept the last document's "held back" note). Its file's hash
        /// (<see cref="EditorViewModel.FileHash"/>) is set first by the caller. Read from the file it is saved; recovered
        /// from a backup it is not, and counts as loaded (the page reports its own text back); an untitled one recovered has
        /// nowhere to be saved to automatically. A history begun anew unless <paramref name="initHistory"/> is false (a
        /// reload that keeps the undo steps).
        /// </summary>
        private void ApplyLoadedState(string text, bool fromBackup, bool initHistory = true)
        {
            EditorViewModel.Markdown = text;
            EditorViewModel.CurrentHash = fromBackup ? Common.SimpleHash(text) : EditorViewModel.FileHash;
            EditorViewModel.Saved = !fromBackup;
            EditorViewModel.FileLoaded = fromBackup;
            EditorViewModel.AutoSavedSucc = !(fromBackup && string.IsNullOrEmpty(FilePath));
            EditorViewModel.AutoSaveHeldBack = null;
            if (initHistory) EditorViewModel.History.InitHistory(text);
        }

        private void ApplyDiskText(string text, bool keepHistory = false)
        {
            if (!string.Equals(EditorViewModel.Markdown, text, StringComparison.Ordinal))
                TabsViewModel?.ActiveTab?.NoteTextChanged();
            if (keepHistory) EditorViewModel.KeepHistoryOnLoad(text);
            EditorViewModel.FirstStart = false;
            EditorViewModel.FileHash = Common.SimpleHash(text);
            DiskHash = EditorViewModel.FileHash;
            ApplyLoadedState(text, fromBackup: false, initHistory: !keepHistory);
            if (!keepHistory) AutoBackup.DeleteBackup(FilePath);
            EditorViewModel.PostLoadFile(text);
        }

        private void Exit()
        {
            Utilities.Log.Debug($"exit requested\n{Environment.StackTrace}");
            var SC_CLOSE = 0xF060;
            PInvoke.PostMessage(AppViewModel.MainWindow, (uint)PInvoke.WindowMessage.WM_SYSCOMMAND, (nint)SC_CLOSE, IntPtr.Zero);
        }
    }
}
