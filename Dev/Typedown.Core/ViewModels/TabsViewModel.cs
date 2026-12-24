using Microsoft.Extensions.DependencyInjection;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Reactive;
using System.Reactive.Disposables;
using System.Threading.Tasks;
using Typedown.Core.Controls;
using Typedown.Core.Interfaces;
using Typedown.Core.Models;
using Typedown.Core.Services;
using Typedown.Core.Utilities;

namespace Typedown.Core.ViewModels
{
    /// <summary>
    /// Document tabs for one window (upstream #30, #73, #85). There is a single editor; switching tabs snapshots
    /// the current document into its <see cref="DocumentTab"/> and restores the target one into the editor.
    /// </summary>
    public sealed partial class TabsViewModel : INotifyPropertyChanged, IDisposable
    {
        public IServiceProvider ServiceProvider { get; }

        public FileViewModel FileViewModel => ServiceProvider.GetService<FileViewModel>();

        public EditorViewModel EditorViewModel => ServiceProvider.GetService<EditorViewModel>();

        public IMarkdownEditor MarkdownEditor => ServiceProvider.GetService<IMarkdownEditor>();

        public ObservableCollection<DocumentTab> Tabs { get; } = new();

        public DocumentTab ActiveTab
        {
            get => activeTab;
            // Every tab put on screen, by whatever path, makes a switch asked for before it stale (SwitchTo).
            // A first-edit notice is for the document it was said for: not over another one, nor over the home page.
            private set
            {
                activeTab = value;
                showRequests++;
                if (value != null) { recentTabs.Remove(value); recentTabs.Insert(0, value); }
                ServiceProvider.GetService<UIViewModel>()?.HideFirstEditNotice();
            }
        }

        private DocumentTab activeTab;

        // The tabs as they were last shown, the latest first: where closing the one shown goes back to.
        private readonly List<DocumentTab> recentTabs = new();

        // Asks to show a tab (SwitchTo) and tabs shown (ActiveTab), counted: a switch that waited (its flush) while a later
        // one was asked for or another tab was shown gives way to it.
        private int showRequests;

        public Command<DocumentTab> SwitchTabCommand { get; } = new();

        public Command<DocumentTab> CloseTabCommand { get; } = new();

        public Command<Unit> CloseActiveTabCommand { get; } = new();

        public Command<Unit> NextTabCommand { get; } = new();

        public Command<Unit> PreviousTabCommand { get; } = new();

        /// <summary>Picks a tab by position, counted from zero; anything past the last tab means the last one.</summary>
        public Command<int> SwitchTabIndexCommand { get; } = new();

        /// <summary>Back to the tab used before this one — two tabs out of many, swapped between.</summary>
        public Command<Unit> LastUsedTabCommand { get; } = new();

        private readonly CompositeDisposable disposables = new();

        private bool switching;

        private DocumentTab tabBeforeNew;

        public event PropertyChangedEventHandler PropertyChanged;

        public TabsViewModel(IServiceProvider serviceProvider)
        {
            ServiceProvider = serviceProvider;
            ActiveTab = new DocumentTab();
            Tabs.Add(ActiveTab);
            SwitchTabCommand.OnExecute.Subscribe(async tab => await SwitchTo(tab));
            CloseTabCommand.OnExecute.Subscribe(async tab => await CloseTab(tab));
            CloseActiveTabCommand.OnExecute.Subscribe(async _ => await CloseTab(ActiveTab));
            NextTabCommand.OnExecute.Subscribe(async _ => await SwitchRelative(1));
            PreviousTabCommand.OnExecute.Subscribe(async _ => await SwitchRelative(-1));
            SwitchTabIndexCommand.OnExecute.Subscribe(async index => await SwitchToIndex(index));
            LastUsedTabCommand.OnExecute.Subscribe(async _ => await SwitchToLastUsed());
            // Keep the active tab's label in sync with the editor state.
            disposables.Add(FileViewModel.WhenPropertyChanged(nameof(FileViewModel.FilePath)).Subscribe(_ => { if (!switching) ActiveTab.FilePath = FileViewModel.FilePath; }));
            disposables.Add(EditorViewModel.WhenPropertyChanged(nameof(EditorViewModel.Saved)).Subscribe(_ =>
            {
                if (switching) return;
                ActiveTab.IsDirty = !EditorViewModel.Saved;
                if (ActiveTab.IsDirty) ActiveTab.IsPreview = false;
            }));
        }

        public DocumentTab FindByPath(string path)
        {
            if (string.IsNullOrEmpty(path)) return null;
            string full;
            try { full = Path.GetFullPath(path); } catch { full = path; }
            return Tabs.FirstOrDefault(t => !string.IsNullOrEmpty(t.FilePath) && string.Equals(SafeFullPath(t.FilePath), full, StringComparison.OrdinalIgnoreCase));
        }

        private static string SafeFullPath(string path)
        {
            try { return Path.GetFullPath(path); } catch { return path; }
        }

        /// <summary>True when the active tab is a pristine untitled document that a new/open action may reuse.</summary>
        public bool IsActiveTabBlank => FileViewModel.FilePath == null && EditorViewModel.Saved
            // The editor may give an empty document back as it likes (a line break, none): still nothing in it.
            && (EditorViewModel.CurrentHash == Common.SimpleHash(Common.DefaultMarkdwn) || string.IsNullOrWhiteSpace(EditorViewModel.Markdown));

        /// <summary>
        /// Single-click open navigates within the current tab: it may replace the active document whenever it has no
        /// unsaved changes (a dirty document gets a new tab instead).
        /// </summary>
        public bool CanReuseActiveTabForPreview => IsActiveTabBlank || EditorViewModel.Saved;

        /// <summary>Copies the live editor state into the active tab.</summary>
        public void SnapshotActive()
        {
            var tab = ActiveTab;
            var editor = EditorViewModel;
            tab.FilePath = FileViewModel.FilePath;
            tab.FileFormat = FileViewModel.FileFormat;
            tab.Markdown = editor.Markdown;
            tab.CurrentHash = editor.CurrentHash;
            tab.FileHash = editor.FileHash;
            tab.DiskHash = FileViewModel.DiskHash;
            tab.Saved = editor.Saved;
            tab.AutoSavedSucc = editor.AutoSavedSucc;
            tab.AutoSaveHeldBack = editor.AutoSaveHeldBack;
            tab.FileLoaded = editor.FileLoaded;
            tab.Cursor = editor.CurrentCursor;
            tab.History = editor.History;
            tab.IsDirty = !editor.Saved;
        }

        /// <summary>
        /// Snapshots the current document and makes a fresh tab active; the caller then loads content into the editor
        /// through the normal file flows (which set FilePath, hashes and post LoadFile).
        /// </summary>
        public DocumentTab BeginNewTab()
        {
            SnapshotActive();
            tabBeforeNew = ActiveTab;
            // The tab left for the new one is where Alt+0 goes back to, as after a switch: kept only by SwitchTo, a new
            // document's Alt+0 went to the tab before the last switch, or with none the next tab (from the new last
            // tab the first) - back to the document left only when that was the first (a reader's report).
            previousTab = ActiveTab;
            var tab = new DocumentTab();
            Tabs.Add(tab);
            ActiveTab = tab;
            // Bind the editor to the new tab's own (fresh) history. SnapshotActive just stored the live history
            // object into the previous tab; without this the editor would keep that same object, and the load
            // that follows (History.InitHistory) would reinitialise it — wiping the previous tab's undo history
            // and mixing the new document's content into it.
            EditorViewModel.History = tab.History;
            return tab;
        }

        /// <summary>
        /// A tab <see cref="BeginNewTab"/> made for a file whose reading ended after another tab was shown: never filled,
        /// it goes from the strip (the tab shown stays as it is).
        /// </summary>
        public void DropNewTab(DocumentTab tab)
        {
            if (tab == null || tab == ActiveTab || !Tabs.Contains(tab)) return;
            Tabs.Remove(tab);
            recentTabs.Remove(tab);
            if (tabBeforeNew == tab) tabBeforeNew = null;
        }

        /// <summary>Undo <see cref="BeginNewTab"/> when loading the new document failed.</summary>
        public void AbortNewTab(DocumentTab tab)
        {
            if (tab == null || !Tabs.Contains(tab) || tab != ActiveTab) return;
            Tabs.Remove(tab);
            var back = tabBeforeNew != null && Tabs.Contains(tabBeforeNew) ? tabBeforeNew : Tabs.FirstOrDefault();
            ActiveTab = back;
            tabBeforeNew = null;
            // BeginNewTab pointed the editor's history at the tab we just removed (and the failed load may have
            // posted some content), so restoring only ActiveTab would leave the editor on the wrong history and
            // buffer — the previous tab's undo would be broken. Restore the full document state of the tab we fell
            // back to.
            if (back != null) Restore(back);
        }

        /// <summary>The tab that was active before this one, for the shortcut that jumps back and forth.</summary>
        private DocumentTab previousTab;

        /// <summary>
        /// Back to the tab used before this one, the way Alt+Tab switches between two windows. With no history
        /// yet it behaves as "next tab".
        /// </summary>
        private async Task SwitchToLastUsed()
        {
            Log.Debug($"tabs: last used asked: shown {System.IO.Path.GetFileName(ActiveTab?.FilePath ?? "")}, the one before {System.IO.Path.GetFileName(previousTab?.FilePath ?? "")}{(previousTab != null && Tabs.Contains(previousTab) ? "" : " (none)")}");
            if (previousTab != null && previousTab != ActiveTab && Tabs.Contains(previousTab))
                await SwitchTo(previousTab);
            else
                await SwitchRelative(1);
        }

        public async Task SwitchTo(DocumentTab tab)
        {
            if (tab == null || tab == ActiveTab || !Tabs.Contains(tab)) return;
            // A tab of the last session not read yet: read now (asked about a backup if it has one).
            if (tab.Pending)
            {
                try
                {
                    await FileViewModel.LoadIntoTab(tab, mayAsk: true);
                }
                catch (Exception ex)
                {
                    Log.Debug($"tabs: {tab.FilePath} could not be read: {ex.Message}");
                    Tabs.Remove(tab);
                    await AppContentDialog.Create(Locale.GetDialogString("ReadErrorTitle"), ex.Message, Locale.GetDialogString("Ok")).ShowAsync(FileViewModel.AppViewModel.XamlRoot);
                    return;
                }
                if (tab == ActiveTab || !Tabs.Contains(tab)) return;
            }
            var request = ++showRequests;
            // Keys typed from here on are for the tab switched to, not the one being left (see HoldInput).
            var hold = EditorViewModel.HoldInput();
            // A very long document left: out of sight at once, not while the page puts it away.
            var shown = EditorViewModel.CoverIfLong();
            try
            {
                // Bring the outgoing document's latest edits in and let its pending change reports resolve before we
                // snapshot it and load the next one. Without this a throttled MarkdownChange for the tab being left
                // can arrive after the switch and land on the tab now shown — one document's text crossing into
                // another. Flushing captures the accurate text and drains those reports first.
                // Not brought in (the page did not answer): asked once more, and if it still does not, the switch does not
                // happen - the tab left would have kept the text before the last edits, which it would then hold as its own
                // (the audit's A10). A second click on the tab tries again.
                if (!await EditorViewModel.FlushBeforeTabChangeAsync() && !await EditorViewModel.FlushContentAsync(8000, evenIfNotLoaded: true))
                {
                    Log.Debug("tab switch: the page did not hand over the document's text; staying on it");
                    return;
                }
                // Looked at again after the wait: the tab may have been shown in the meantime. Closing a tab removes it from
                // the strip, the strip selects the neighbour and asks for it here, and the close then shows that very tab
                // itself - loaded twice, the first load's reports were dropped as stale and the page, given the same text
                // again, did not report it again: the outline stayed on the closed document (E2E TC02).
                if (tab == ActiveTab || !Tabs.Contains(tab))
                {
                    Log.Debug($"tab switch: {tab.Title} shown or closed while the page handed its text over; not switched again");
                    return;
                }
                // Something later meanwhile: a file opened right after a tab was closed was shown, and then the strip's
                // switch to the closed tab's neighbour (asked for as the tab went) came out of its wait and put that
                // neighbour back over it (HJ02/HJ03 on w10, 2026-10-24). The last one asked for is the one shown.
                if (request != showRequests)
                {
                    Log.Debug($"tab switch: {tab.Title} left for a later one asked for meanwhile");
                    return;
                }
                switching = true;
                try
                {
                    SnapshotActive();
                    previousTab = ActiveTab;
                    ActiveTab = tab;
                    Restore(tab);
                }
                finally
                {
                    switching = false;
                }
            }
            finally
            {
                EditorViewModel.ReleaseInput(hold);
                // Shown meanwhile, or nothing loaded after all: not covered.
                EditorViewModel.UncoverIfStill(shown);
            }
            EditionHooks.ReportActivity(ActivityKind.DocumentShown, FileViewModel.AppViewModel);
            await FileViewModel.CheckExternalChangeAfterSwitch();
        }

        private async Task SwitchToIndex(int index)
        {
            if (Tabs.Count == 0) return;
            var tab = index >= Tabs.Count ? Tabs[Tabs.Count - 1] : Tabs[Math.Max(index, 0)];
            if (tab != ActiveTab) await SwitchTo(tab);
        }

        private async Task SwitchRelative(int delta)
        {
            if (Tabs.Count < 2) return;
            var index = (Tabs.IndexOf(ActiveTab) + delta + Tabs.Count) % Tabs.Count;
            await SwitchTo(Tabs[index]);
        }

        private void Restore(DocumentTab tab)
        {
            var editor = EditorViewModel;
            FileViewModel.SetFilePathFromTab(tab.FilePath);
            FileViewModel.FileFormat = tab.FileFormat ?? Utilities.TextFileFormat.Default;
            editor.History = tab.History ?? new ContentHistory();
            editor.Markdown = tab.Markdown ?? Common.DefaultMarkdwn;
            editor.FileHash = tab.FileHash;
            FileViewModel.DiskHash = tab.DiskHash;
            editor.CurrentHash = tab.CurrentHash;
            editor.Saved = tab.Saved;
            editor.AutoSavedSucc = tab.AutoSavedSucc;
            editor.AutoSaveHeldBack = tab.AutoSaveHeldBack;
            // A tab that was shown before keeps its history/hash (the handshake must not reset them); one loaded
            // in the background (session restore) has never been through the editor and still needs it.
            editor.FileLoaded = tab.FileLoaded;
            editor.CurrentCursor = tab.Cursor;
            tab.IsDirty = !tab.Saved;
            var cursor = tab.Cursor ?? (ServiceProvider.GetService<SettingsViewModel>().RememberCursorPosition ? CursorMemory.Get(tab.FilePath) : null);
            editor.PostLoadFile(editor.Markdown, cursor);
        }

        public async Task<bool> CloseTab(DocumentTab tab)
        {
            if (tab == null || !Tabs.Contains(tab)) return false;
            if (Tabs.Count == 1)
            {
                // With the home page on (Settings > General > On startup), the last document closed leaves a blank tab
                // with the home page; closed there too, the window goes.
                var home = ServiceProvider.GetService<HomeViewModel>();
                if (ServiceProvider.GetService<SettingsViewModel>().ShowHomePage && home != null && !home.IsVisible)
                {
                    if (!await FileViewModel.AskToSave()) return false;
                    if (string.IsNullOrEmpty(FileViewModel.FilePath)) FileViewModel.AutoBackup.DeleteBackup(null, tab.DocumentId);
                    EditorViewModel.Saved = true;
                    FileViewModel.ResetToBlankDocument();
                    home.Show();
                    MarkdownEditor?.FocusEditor();
                    return true;
                }
                // Closing the only document closes the window (the window's own close flow asks to save).
                FileViewModel.ExitCommand.Execute(default);
                return true;
            }
            // A session tab never read: nothing in it to ask about or show.
            if (tab.Pending && tab != ActiveTab)
            {
                Tabs.Remove(tab);
                return true;
            }
            if (tab != ActiveTab) await SwitchTo(tab);
            // Not shown after all (another switch won meanwhile, or it went): what is asked about and closed below is the
            // tab shown, which would be another one - it asked about C and removed an unsaved B (the audit's A02).
            if (tab != ActiveTab || !Tabs.Contains(tab)) return false;
            // Covered only when nothing is to be asked (a question about saving is about what is on the page).
            var shown = EditorViewModel.Saved ? EditorViewModel.CoverIfLong() : EditorViewModel.LoadId;
            if (!await FileViewModel.AskToSave())
            {
                EditorViewModel.UncoverIfStill(shown);
                return false;
            }
            // Closed on purpose: an untitled document's backup must not come back at the next start.
            if (string.IsNullOrEmpty(FileViewModel.FilePath)) FileViewModel.AutoBackup.DeleteBackup(null, tab.DocumentId);
            // Saved or explicitly discarded: nothing in the editor needs to survive.
            EditorViewModel.Saved = true;
            // Closed meanwhile by another close, or the last tab now (two closes of the last two tabs at once): the last
            // one goes the last tab's way - removing it left no tab and the next pick read Tabs[-1] (the audit's A03).
            if (!Tabs.Contains(tab)) return true;
            if (Tabs.Count == 1) return await CloseTab(tab);
            var index = Tabs.IndexOf(tab);
            Tabs.Remove(tab);
            recentTabs.Remove(tab);
            // Back to the tab used before it, as an editor's tabs do (the reader's choice, 2026-11-02); the strip's
            // neighbour only when none of the others was shown yet. The neighbour the strip selects as the tab goes asks
            // for itself (SwitchTo), and gives way to this one (ActiveTab counts it).
            var next = recentTabs.FirstOrDefault(t => Tabs.Contains(t) && !t.Pending) ?? Tabs[Math.Min(index, Tabs.Count - 1)];
            switching = true;
            try
            {
                ActiveTab = next;
                Restore(next);
            }
            finally
            {
                switching = false;
            }
            await FileViewModel.CheckExternalChangeAfterSwitch();
            return true;
        }

        /// <summary>The tab menu's Close Others: every tab but <paramref name="keep"/>. False when a question about saving was cancelled.</summary>
        public Task<bool> CloseOthers(DocumentTab keep) => CloseMany(Tabs.Where(t => t != keep).ToList(), keep);

        /// <summary>The tab menu's Close Tabs to the Right: those after <paramref name="tab"/> in the strip.</summary>
        public Task<bool> CloseToTheRight(DocumentTab tab) => Tabs.Contains(tab) ? CloseMany(Tabs.Skip(Tabs.IndexOf(tab) + 1).ToList(), tab) : Task.FromResult(false);

        // Tabs in the background with nothing unsaved go at once, not shown one by one to be asked about nothing; the others
        // each the way the × closes one (CloseTab: shown, asked about), and a question cancelled stops the rest. The tab the
        // menu was opened on is shown after.
        private async Task<bool> CloseMany(List<DocumentTab> tabs, DocumentTab keep)
        {
            if (keep == null || !Tabs.Contains(keep)) return false;
            foreach (var tab in tabs.Where(t => t != ActiveTab && (t.Pending || t.Saved)).ToList())
            {
                if (!Tabs.Contains(tab) || tab == ActiveTab) continue;
                if (string.IsNullOrEmpty(tab.FilePath)) FileViewModel.AutoBackup.DeleteBackup(null, tab.DocumentId);
                Tabs.Remove(tab);
                recentTabs.Remove(tab);
                if (tabBeforeNew == tab) tabBeforeNew = null;
            }
            foreach (var tab in tabs)
            {
                if (!Tabs.Contains(tab) || tab == keep) continue;
                if (!await CloseTab(tab)) return false;
            }
            if (Tabs.Contains(keep) && keep != ActiveTab) await SwitchTo(keep);
            return true;
        }

        /// <summary>Asks to save every dirty tab (window close). Returns false if the user cancels.</summary>
        public async Task<bool> AskToSaveAll()
        {
            // Bring the live editor's latest text in before judging what is dirty: an edit made within the report
            // throttle would otherwise still read as saved, and the window would close without asking about it.
            // If the editor did not answer, treat the active document as dirty rather than closing it silently.
            bool flushed;
            var keep = ServiceProvider.GetService<SettingsViewModel>().KeepUnsavedOnClose;
            if (keep)
            {
                // Kept instead of asked about (Settings > Keep unsaved changes when closing): every unsaved document backed
                // up as it is now, whatever the page did - its process gone, a new one loading, no answer (ClosingText); asked
                // about after all only when one could not be backed up. Asked again, the page there is given the time to
                // take its document in first.
                var text = await ClosingText.BringInAsync(
                    () => EditorViewModel.FlushContentAsync(keepSource: true),
                    () => EditorViewModel.PageAway,
                    async () => await EditorViewModel.WaitForLoadAsync(3000) && await EditorViewModel.FlushContentAsync(2000, keepSource: true));
                flushed = ClosingText.FromPage(text);
                if (text == ClosingText.Source.HostNoPage) Log.Debug("close: no page to answer; the host's text kept");
                else if (text == ClosingText.Source.HostNoAnswer) Log.Debug("close: the page did not answer, asked twice; the host's text kept");
                else if (text == ClosingText.Source.PageAgain) Log.Debug("close: the page answered when asked again");
                if (await FileViewModel.KeepUnsavedAsync())
                    return true;
            }
            else flushed = await EditorViewModel.FlushContentAsync(keepSource: true);
            foreach (var tab in Tabs.ToList())
            {
                var unknown = tab == ActiveTab && !flushed;
                var dirty = tab == ActiveTab ? (!EditorViewModel.Saved || !flushed) : !tab.Saved;
                if (!dirty) continue;
                await SwitchTo(tab);
                // Not shown (the page never handed over the text of the one before): it cannot be asked about, and what
                // would be asked about is the tab still shown - B's unsaved changes went with the window unasked (the
                // 2026-11-11 recheck of A01). The window stays.
                if (tab != ActiveTab)
                {
                    Log.Debug($"close: {tab.Title} could not be shown to be asked about; the window stays");
                    await AppContentDialog.Create(Locale.GetDialogString("SaveErrorTitle"), string.Format(Locale.GetDialogString("CloseTabNotShown"), tab.Title), Locale.GetDialogString("Ok")).ShowAsync(FileViewModel.AppViewModel.XamlRoot);
                    return false;
                }
                await FileViewModel.AutoSaveFile();
                // The page did not answer: Saved is the state before the last edits, so it is asked about whatever it says
                // (AskToSave brings the text in again and asks if it still cannot) - it closed without asking (the audit's A01).
                if ((!EditorViewModel.Saved || unknown) && !await FileViewModel.AskToSave())
                    return false;
            }
            return true;
        }

        public bool IsOpenInAnyTab(string path) => FindByPath(path) != null;

        /// <summary>
        /// Writes the open documents (untitled ones excluded) and the active one for the next start: <paramref name="shown"/>
        /// when it is still open (the tab the reader was on before closing went through the unsaved ones), else the active tab.
        /// </summary>
        public void SaveSession(DocumentTab shown = null)
        {
            // Closed while the last session was still coming back behind the document the start opened: written now it
            // would be that document alone, the others lost; the session before stays.
            if (FileViewModel.SessionRestorePending)
            {
                Log.Debug("session: not written, the last one is still being brought back behind the opened document");
                return;
            }
            var (kept, active, activeId, order) = SessionNow(shown);
            SessionMemory.Save(kept, active, activeId, order);
        }

        /// <summary>
        /// The session written while the window is open, when it changed (the save timer's): the tabs and the one shown, as
        /// <see cref="SaveSession"/> writes them at the close - which was the only time they were, and a shutdown, a crash
        /// or the app ended from outside brought back the tabs of the close before (the audit of 2026-12-23, P13). Not while
        /// the start's documents are coming in or the last session is still coming back behind them, nor while the host
        /// says no (another window open, this one closing).
        /// </summary>
        public void SaveSessionIfChanged()
        {
            if (!FileViewModel.StartupDocumentsIn || FileViewModel.SessionRestorePending || !SessionMemory.MayWriteWhileOpen()) return;
            var (kept, active, activeId, order) = SessionNow(null);
            if (SessionMemory.SaveIfChanged(kept, active, activeId, order))
                Log.Debug($"session: written while open ({kept.Count} file(s), {order.Count} tab(s))");
        }

        private (List<string> Files, int Active, string ActiveDocumentId, List<string> Order) SessionNow(DocumentTab shown)
        {
            var files = Tabs.Select(t => t == ActiveTab ? FileViewModel.FilePath : t.FilePath).ToList();
            var shownTab = shown != null && Tabs.Contains(shown) ? shown : ActiveTab;
            var activeIndex = Tabs.IndexOf(shownTab);
            var activePath = activeIndex >= 0 ? files[activeIndex] : null;
            var kept = files.Where(f => !string.IsNullOrEmpty(f)).ToList();
            // An untitled document has no place in the file list: it is named by its document id, which its backup keeps
            // (the first file came back active instead, or the last untitled one recovered).
            var order = Tabs.Select((t, i) => SessionMemory.OrderKey(files[i], t.DocumentId)).ToList();
            return (kept, Math.Max(0, kept.IndexOf(activePath)), string.IsNullOrEmpty(activePath) ? shownTab?.DocumentId : null, order);
        }

        public void Dispose()
        {
            disposables.Dispose();
        }
    }
}
