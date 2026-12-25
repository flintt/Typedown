using Microsoft.Extensions.DependencyInjection;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.ComponentModel;
using System.IO;
using System.Reactive;
using System.Reactive.Disposables;
using System.Reactive.Linq;
using System.Linq;
using System.Threading.Tasks;
using Typedown.Core.Controls;
using Typedown.Core.Interfaces;
using Typedown.Core.Models;
using Typedown.Core.Models.RuntimeModels;
using Typedown.Core.Services;
using Typedown.Core.Utilities;

namespace Typedown.Core.ViewModels
{
    public sealed partial class EditorViewModel : INotifyPropertyChanged, IDisposable
    {
        public IServiceProvider ServiceProvider { get; }

        public AppViewModel AppViewModel => ServiceProvider.GetService<AppViewModel>();
        public FileViewModel FileViewModel => ServiceProvider.GetService<FileViewModel>();
        public FloatViewModel FloatViewModel => ServiceProvider.GetService<FloatViewModel>();
        public FormatViewModel FormatViewModel => ServiceProvider.GetService<FormatViewModel>();
        public SettingsViewModel Settings => ServiceProvider.GetService<SettingsViewModel>();
        public EventCenter EventCenter => ServiceProvider.GetService<EventCenter>();
        public RemoteInvoke RemoteInvoke => ServiceProvider.GetService<RemoteInvoke>();

        public JToken Selection { get; set; }
        public JToken CodeMirrorSelection { get; set; }
        public ContentState ContentState { get; set; }
        public MenuState MenuState { get; set; }
        public ParagraphState ParagraphState { get; set; }
        /// <summary>
        /// Whether the last right-click in the visual editor or reading mode was in a table (the page's ContextMenuTarget,
        /// sent as the button goes down - before the menu opens, which the caret's report is not): the menu's Copy table.
        /// </summary>
        public bool ContextMenuInTable { get; set; }
        /// <summary>
        /// The cells selected in that table at the right-click (cells dragged across, or a text selection from one cell to
        /// another), 0 for none: the menu's "Copy selected cells as" instead of "Copy table as". In source mode too.
        /// </summary>
        public int ContextMenuTableCells { get; set; }
        /// <summary>
        /// What else the last right-click was on (the same report): a link's address (null: none), a code block, a display
        /// formula or a diagram ("math", "diagram", null) - the menu's items for that object (the 2026-11-11 menu report).
        /// </summary>
        public string ContextMenuLink { get; set; }
        public bool ContextMenuInCode { get; set; }
        public string ContextMenuBlock { get; set; }
        // The same as flags, for the menu's bindings: x:Bind does not call a function whose argument is null, and the link's
        // items stayed on the menu of the next right-click elsewhere (XM01 on w10: a code block's menu had them).
        public bool ContextMenuOnLink { get; set; }
        public bool ContextMenuOnMath { get; set; }
        public bool ContextMenuOnDiagram { get; set; }
        /// <summary>
        /// Review mode (the same report): the right-click was on a revision (the menu's Accept this, Reject this, Accept all
        /// from its source), or on a deleted block drawn where it was - not the document's text, nothing there to edit.
        /// </summary>
        public bool ContextMenuOnRevision { get; set; }
        public bool ContextMenuOnGhost { get; set; }
        /// <summary>Review mode: the right-click came with text selected that takes in revisions (the menu's Accept and Reject changes in selection).</summary>
        public bool ContextMenuSelectedRevisions { get; set; }
        /// <summary>
        /// The outline tree. Replaced whole when a different document arrives, updated in place when the
        /// same document changes: the tree control is bound to it, and taking a document's outline apart
        /// row by row under that control while a second document's arrived is what crashed the process —
        /// a fail-fast inside Microsoft.UI.Xaml from the collection-changed handler, in the dump, and a stack
        /// overflow there before that. One document's rows are never removed one at a time any more.
        /// </summary>
        public TocTreeItem Toc { get; private set; } = new();

        /// <summary>The load whose outline <see cref="Toc"/> holds.</summary>
        private int tocLoadId = -1;
        public ContentHistory History { get; set; } = new();

        // A fresh editor counts as a pristine untitled document (see TabsViewModel.IsActiveTabBlank), otherwise the
        // first file opened at startup would land in a second tab next to an empty one.
        public string Markdown { get; set; } = Common.DefaultMarkdwn;
        public bool Selected { get; set; }
        public string SelectionText { get; set; }
        public bool TextSelected { get; set; }
        public bool Saved { get; set; } = true;
        public bool AutoSavedSucc { get; set; } = true;
        public bool DisplaySaved { get; set; } = true;

        /// <summary>
        /// Why auto-save last left this document unwritten, in words for the reader (the status bar shows it), or null
        /// when it wrote, or never had to hold back. It held back without a word: the reader saw nothing until the
        /// file turned out unchanged.
        /// </summary>
        public string AutoSaveHeldBack { get; set; }

        /// <summary>A remote document's state in words for the status bar ("Saved to My NAS · 12:05", "Saved on this PC,
        /// waiting to upload", "Changed on My NAS: decide…"); null for a local document (docs/remote-tree-design.md §3.2).</summary>
        public string RemoteStatus { get; set; }

        /// <summary>What the remote words stand for: synced, pending, uploading, conflict, action (the icon, the click).</summary>
        public string RemoteState { get; set; }
        public ulong FileHash { get; set; } = Common.SimpleHash(Common.DefaultMarkdwn);
        public ulong CurrentHash { get; set; } = Common.SimpleHash(Common.DefaultMarkdwn);

        /// <summary>
        /// Bumped on every content load pushed to the editor and echoed back on its reports; a report carrying an
        /// older id belongs to the previous document (in flight during a tab switch) and is dropped.
        /// </summary>
        public int LoadId { get; private set; }
        public string SearchValue { get; set; } = null;

        /// <summary>
        /// The find bar's search as the page reports it: the count and the match chosen (the bar's "3 of 85"), and while
        /// the side pane's results list is open, its entries (services/findResults.ts).
        /// </summary>
        public FindResultsList FindResults { get; } = new();
        public bool FirstStart { get; set; } = true;
        public bool FileLoaded { get; set; }

        public Command<Unit> UndoCommand { get; } = new();
        public Command<Unit> RedoCommand { get; } = new();
        public Command<string> CutCommand { get; } = new();
        public Command<string> PasteCommand { get; } = new();
        public Command<string> CopyCommand { get; } = new();
        public Command<Unit> CopyTableCommand { get; } = new();
        /// <summary>Copy table as (or Copy selected cells as): "text", "csv" or "tsv" (the page's services/tableCopy).</summary>
        public Command<string> CopyTableAsCommand { get; } = new();
        /// <summary>The selection, as Markdown, added at the end of the scratchpad, which is shown (the user's 33).</summary>
        public Command<Unit> PutInScratchpadCommand { get; } = new();
        /// <summary>View > Scratchpad: its window shown or hidden - only with it on (Settings > General; its key is still registered).</summary>
        public Command<Unit> ToggleScratchpadCommand { get; } = new();

        /// <summary>The menu's items for the object right-clicked, done by the page on it: copyCode, copyBlock, openLink, removeLink.</summary>
        public Command<string> ContextMenuActionCommand { get; } = new();

        /// <summary>The menu's Copy Link Address: the address the right-click was on, as the document has it.</summary>
        public Command<Unit> CopyLinkAddressCommand { get; } = new();

        /// <summary>The menu's table items, on the cell with the caret (the right-click put it there): the table tools' messages.</summary>
        public Command<string> EditTableCommand { get; } = new();
        public Command<Unit> DeleteSelectionCommand { get; } = new();
        public Command<Unit> SelectAllCommand { get; } = new();
        public Command<string> FindCommand { get; } = new();

        /// <summary>
        /// The marks' commands for the page (the user's 54, 2026-12-03): toggle (the caret's block), next, previous, clear
        /// (all of the document). The page keeps the marks while the document is shown and reports them (MarksChanged).
        /// </summary>
        public Command<string> MarksCommand { get; } = new();

        /// <summary>The document's marks as the page last reported them for the load shown (the host's for a load not yet in).</summary>
        public List<DocumentMarks.Mark> Marks { get; private set; }

        /// <summary>How many marks the document shown has: next, previous and clear do nothing without one.</summary>
        public int MarkCount { get; private set; }

        public bool HasMarks => MarkCount > 0;

        public IMarkdownEditor MarkdownEditor => ServiceProvider.GetService<IMarkdownEditor>();
        public IClipboard Clipboard => ServiceProvider.GetService<IClipboard>();
        public AutoBackup AutoBackup => ServiceProvider.GetService<AutoBackup>();

        private readonly CompositeDisposable disposables = new();

        private bool contentUpdating = false;

        // The first window's page only: the start's time line is the process's first.
        private static int pageMarksNoted;

        public EditorViewModel(IServiceProvider serviceProvider)
        {
            ServiceProvider = serviceProvider;
            EventCenter.GetObservable<EditorEventArgs>("MarkdownChange").Subscribe(x => OnMarkdownChange(x.Args));
            EventCenter.GetObservable<EditorEventArgs>("ContentFlushed").Subscribe(x => OnContentFlushed(x.Args));
            EventCenter.GetObservable<EditorEventArgs>("FileLoaded").Subscribe(x => OnFileLoaded(x.Args));
            // The page's own moments of the start (services/startupMarks), each a wall-clock time in ms: on the log's
            // start-up time line, "startup: page ..." (where the start's time goes, a reader's slow start).
            EventCenter.GetObservable<EditorEventArgs>("StartupMarks").Subscribe(x =>
            {
                if (x.Args is not JObject marks || System.Threading.Interlocked.Exchange(ref pageMarksNoted, 1) == 1) return;
                foreach (var mark in marks.Properties().OrderBy(p => p.Value.Value<double>()))
                    StartupTiming.Current.Note("page " + mark.Name, DateTimeOffset.FromUnixTimeMilliseconds((long)mark.Value.Value<double>()).LocalDateTime);
            });
            // The page shows a long document's first part before it reports the load (drawn a part at a time, or a preview
            // where it is drawn at once): no "Opening…" over it from then on.
            EventCenter.GetObservable<EditorEventArgs>("LoadPreviewShown").Subscribe(x => { if (x.Args?["loadId"]?.Value<int?>() == LoadId) { LongLoadPending = false; LeavingCover = false; } });
            EventCenter.GetObservable<EditorEventArgs>("DocumentEditApplied").Subscribe(x => OnDocumentEditApplied(x.Args));
            EventCenter.GetObservable<EditorEventArgs>("MarksChanged").Subscribe(x => OnMarksChanged(x.Args));
            // Review mode's revisions as the page has them now (services/reviewSession.ts): for the edition, which keeps them
            // with the document. Only those of the load shown: a report of the document just left is about another one.
            EventCenter.GetObservable<EditorEventArgs>("ReviewState").Subscribe(x =>
            {
                if (x.Args is not JObject state || state["loadId"]?.Value<int?>() != LoadId) return;
                // A read-only view's marks are no document's revisions (the page sends none for one; never taken for one).
                if (ShownView != null) return;
                EditionHooks.ReportReview(new ReviewReport { Window = AppViewModel, Path = FileViewModel.FilePath, DocumentId = ServiceProvider.GetService<TabsViewModel>()?.ActiveTab?.DocumentId, State = state });
            });
            // A read-only view's place among its differences (the page's ReviewPosition, services/reviewSession.ts): the one
            // next or previous went to and how many there are, for the view's host (its bar's "3 / 17").
            EventCenter.GetObservable<EditorEventArgs>("ReviewPosition").Subscribe(x =>
            {
                if (x.Args is not JObject place || place["loadId"]?.Value<int?>() != LoadId || ShownView is not { } view) return;
                var at = place["at"]?.Value<int?>() ?? 0;
                var count = place["count"]?.Value<int?>() ?? 0;
                view.Position = (at, count);
                try { view.PositionChanged?.Invoke(at, count); }
                catch (Exception ex) { Log.Debug($"view: its host's position handler: {ex.Message}"); }
            });
            // How the page drew a long document (a part at a time or all at once, from what), for the log. The anchor (the
            // block that was at the top of the window) by its place and length: its text is the document's.
            EventCenter.GetObservable<EditorEventArgs>("LoadDrawnWhole").Subscribe(x => Log.Debug($"load {x.Args?["loadId"]}: all drawn after {x.Args?["ms"]} ms in {x.Args?["slices"]} slices"));
            EventCenter.GetObservable<EditorEventArgs>("LoadDrawn").Subscribe(x => Log.Debug($"load {x.Args?["loadId"]}: drawn {((bool?)x.Args?["progressive"] == true ? "a part at a time" : "all at once")} ({x.Args?["how"]}, block {x.Args?["center"]} of {x.Args?["blocks"]}, {x.Args?["chars"]} chars), first paint after {x.Args?["firstPaintMs"]} ms; {DescribeAnchor(x.Args)}"));
            EventCenter.GetObservable<EditorEventArgs>("NormalizationReport").Subscribe(x => OnNormalizationReport(x.Args));
            EventCenter.GetObservable<EditorEventArgs>("PresentationFrames").Subscribe(x => { var t = x.Args?["token"]?.Value<int?>() ?? 0; if (framesWaiters.TryGetValue(t, out var w)) w.TrySetResult(true); });
            EventCenter.GetObservable<EditorEventArgs>("EditorStyle").Subscribe(x => { var t = x.Args?["token"]?.Value<int?>() ?? 0; if (styleWaiters.TryGetValue(t, out var w)) w.TrySetResult(x.Args); });
            EventCenter.GetObservable<EditorEventArgs>("NotDrawn").Subscribe(x => { var t = x.Args?["token"]?.Value<int?>() ?? 0; if (styleWaiters.TryGetValue(t, out var w)) w.TrySetResult(x.Args); });
            EventCenter.GetObservable<EditorEventArgs>("SelectionMarkdown").Subscribe(x => { var t = x.Args?["token"]?.Value<int?>() ?? 0; if (styleWaiters.TryGetValue(t, out var w)) w.TrySetResult(x.Args); });
            EventCenter.GetObservable<EditorEventArgs>("RenderedXhtml").Subscribe(x => { var t = x.Args?["token"]?.Value<int?>() ?? 0; if (xhtmlWaiters.TryGetValue(t, out var w)) w.TrySetResult(x.Args); });
            EventCenter.GetObservable<EditorEventArgs>("PictureConverted").Subscribe(x => { var t = x.Args?["token"]?.Value<int?>() ?? 0; if (pictureWaiters.TryGetValue(t, out var w)) w.TrySetResult(x.Args); });
            EventCenter.GetObservable<EditorEventArgs>("CursorChange").Subscribe(x => OnCursorChange(x.Args));
            EventCenter.GetObservable<EditorEventArgs>("OnScroll").Subscribe(x => OnScroll(x.Args));
            EventCenter.GetObservable<EditorEventArgs>("SelectionChange").Subscribe(x => OnSelectionChange(x.Args));
            EventCenter.GetObservable<EditorEventArgs>("ContextMenuTarget").Subscribe(x =>
            {
                ContextMenuInTable = x.Args?["table"]?.Value<bool>() ?? false;
                ContextMenuTableCells = ContextMenuInTable && x.Args?["tableCells"]?.Type == JTokenType.Integer ? x.Args["tableCells"].Value<int>() : 0;
                ContextMenuLink = x.Args?["link"]?.Type == JTokenType.String ? x.Args["link"].ToString() : null;
                ContextMenuInCode = x.Args?["code"]?.Value<bool>() ?? false;
                ContextMenuBlock = x.Args?["block"]?.Type == JTokenType.String ? x.Args["block"].ToString() : null;
                ContextMenuOnLink = ContextMenuLink != null;
                ContextMenuOnMath = ContextMenuBlock == "math";
                ContextMenuOnDiagram = ContextMenuBlock == "diagram";
                var review = x.Args?["review"] as JObject;
                ContextMenuOnRevision = review?["revision"]?.Type == JTokenType.String;
                ContextMenuOnGhost = review?["ghost"]?.Value<bool>() ?? false;
                ContextMenuSelectedRevisions = (review?["selection"]?.Type == JTokenType.Integer ? review["selection"].Value<int>() : 0) > 0;
                Log.Debug($"context menu: right-click {(ContextMenuInTable ? "in" : "not in")} a table{(ContextMenuTableCells > 0 ? $" ({ContextMenuTableCells} cells selected)" : "")}{(ContextMenuLink != null ? ", on a link" : "")}{(ContextMenuInCode ? ", in code" : "")}{(ContextMenuBlock != null ? ", on a " + ContextMenuBlock : "")}");
            });
            EventCenter.GetObservable<EditorEventArgs>("SectionMoved").Subscribe(x => SectionMoved?.Invoke(x.Args?["ok"]?.Value<bool>() ?? false, x.Args?["reason"]?.ToString(), x.Args));
            EventCenter.GetObservable<EditorEventArgs>("CodeMirrorSelectionChange").Subscribe(x => OnCodeMirrorSelectionChange(x.Args));
            EventCenter.GetObservable<EditorEventArgs>("ReadingSelectionChange").Subscribe(x => OnReadingSelectionChange(x.Args));
            // A paste the page caught from the browser (its own would put the clipboard's HTML into the document as is).
            EventCenter.GetObservable<EditorEventArgs>("PasteRequested").Subscribe(x => { if (!EditingHeld && !Settings.SourceCode) Paste(x.Args?["type"]?.ToString() ?? "normal"); });
            EventCenter.GetObservable<EditorEventArgs>("StateChange").Subscribe(x => OnStateChange(StateReport.Read(x)));
            // An undo or redo the page did not make itself (the browser's, CodeMirror's): the host's history makes it, as
            // the shortcut does (and not in reading mode).
            EventCenter.GetObservable<EditorEventArgs>("HistoryRequested").Subscribe(x =>
            {
                if (x.Args?["redo"]?.Value<bool>() == true) RedoCommand.Execute(System.Reactive.Unit.Default);
                else UndoCommand.Execute(System.Reactive.Unit.Default);
            });
            EventCenter.GetObservable<EditorEventArgs>("OutlineCurrent").Subscribe(x => OnOutlineCurrent(x.Args));
            EventCenter.GetObservable<EditorEventArgs>("VimState").Subscribe(x => VimState = x.Args?["state"]?.ToString() ?? "off");
            EventCenter.GetObservable<EditorEventArgs>("VimCommand").Subscribe(x => OnVimCommand(x.Args?["command"]?.ToString()));
            // What the page's scroll hold saw after a load: asked for, ended at, why it stopped, and the viewport
            // it started with — a viewport of no height is a page loaded before its window was there.
            EventCenter.GetObservable<EditorEventArgs>("ScrollSettled").Subscribe(x => Log.Debug($"settle: {x.Args}"));
            // View > Hide Done Items: its folds changing and a scroll to keep the caret's line (services/hideDone.ts).
            // A drag to select that ended without the button going up, as the page saw it (services/dragWatch.ts, the user's 70).
            EventCenter.GetObservable<EditorEventArgs>("DragSelectLog").Subscribe(x => Log.Debug($"drag select: {x.Args?["what"]} after {x.Args?["ms"]} ms, the selection {x.Args?["longest"]} characters at most, {x.Args?["now"]} now{((bool?)x.Args?["review"] == true ? ", review mode" : "")}{(x.Args?["before"]?.Type == Newtonsoft.Json.Linq.JTokenType.String ? $", after {x.Args["before"]}" : "")}"));
            EventCenter.GetObservable<EditorEventArgs>("HideDoneLog").Subscribe(x => Log.Debug($"hide done: {x.Args?["what"]}"));
            // Review mode's original view drawn (services/reviewOriginal): its mode, size, the tables it has, those whose
            // delimiter row was mended and those drawn as tables, how long - no text.
            EventCenter.GetObservable<EditorEventArgs>("ReviewOriginalDrawn").Subscribe(x => Log.Debug($"review original drawn: {x.Args?.ToString(Newtonsoft.Json.Formatting.None)}"));
            // The page going far with nobody at it while a long document is drawn, and what the drawing knew then.
            // The page: the first visual edit of this load may rewrite part of it (or no longer: 10 s gone, reading mode).
            // Shown only for the load on screen; a later load has taken the card away already (NoteLoad).
            EventCenter.GetObservable<EditorEventArgs>("FirstEditNotice").Subscribe(x =>
            {
                var load = x.Args?["loadId"]?.Value<int?>();
                var ui = ServiceProvider.GetService<UIViewModel>();
                if (ui == null) return;
                var reasons = (x.Args?["reasons"] as JArray)?.Select(r => r.ToString()).ToList();
                if ((bool?)x.Args?["show"] == true) { if (load == LoadId) ui.ShowFirstEditNotice(LoadId, reasons); }
                else if (load == null || load == ui.FirstEditNoticeLoad) ui.HideFirstEditNotice();
            });
            EventCenter.GetObservable<EditorEventArgs>("FindState").Subscribe(x => FindResults.ApplyState(x.Args));
            EventCenter.GetObservable<EditorEventArgs>("FindResults").Subscribe(x => FindResults.Apply(x.Args));
            EventCenter.GetObservable<EditorEventArgs>("FindHold").Subscribe(x => Log.Debug($"find hold: the match's block left the window, put back: {x.Args?.ToString(Newtonsoft.Json.Formatting.None)}"));
            EventCenter.GetObservable<EditorEventArgs>("DrawJump").Subscribe(x => Log.Debug($"draw jump: {x.Args?.ToString(Newtonsoft.Json.Formatting.None)}"));
            // An error in the page nobody caught (a listener, a promise): in the log, where the next one is looked for.
            // Its message without what it quotes (a formula, a diagram's source) and its stack's frames (LogText).
            EventCenter.GetObservable<EditorEventArgs>("PageError").Subscribe(x => Log.Debug(
                $"page error: {LogText.Error(x.Args?["message"]?.ToString())} (where {x.Args?["where"]}; stack {LogText.Stack(x.Args?["stack"]?.ToString())})"));
            RemoteInvoke.Handle("GetSettings", GetSettings);
            RemoteInvoke.Handle<JToken>("SetClipboard", OnSetClipboard);
            RemoteInvoke.Handle<JToken, bool>("CopyBlock", OnCopyBlock);
            RemoteInvoke.Handle<string, string>("GetPlantUmlPng", address =>
                PlantUmlImage.GetPngAsync(address, Settings.PlantUmlServer, Settings.RenderPlantUml));
            Settings.WhenPropertyChanged(nameof(Settings.AutoSave)).Subscribe(_ => Settings_AutoSaveChanged(Settings.AutoSave));
            // A selection belongs to the mode it was made in: the next mode reports its own.
            Settings.WhenPropertyChanged(nameof(Settings.ReadOnly)).Subscribe(_ => TextSelected = Selected = false);
            // Plain text has no outline (a reader, 2026-11-05: a .md's headings stayed in it for the .txt switched to):
            // emptied as soon as the tab shows plain text, before any report of the page's - the first report of a plain
            // text load can come before the page counts the load as begun, and is dropped there, and no other came.
            Settings.WhenPropertyChanged(nameof(Settings.PlainTextShown)).Subscribe(_ => { if (Settings.PlainTextShown) ClearOutline(); });
            // The editor reads the theme as "themeCss"; the setting only holds the file name.
            Settings.WhenPropertyChanged(nameof(Settings.CustomTheme)).Subscribe(_ =>
                MarkdownEditor?.PostMessage("SettingsChanged", new Dictionary<string, object>() { { "themeCss", ThemeFiles.Read(Settings.CustomTheme) } }));
            // An edition's own styles (EditionHooks.EditorCss), changed while the window is open.
            windowContext = System.Threading.SynchronizationContext.Current;
            EditionHooks.EditorCssChanged += OnEditionCssChanged;
            this.WhenPropertyChanged(nameof(SearchValue)).Subscribe(_ => SearchValueChanged());
            this.WhenPropertyChanged(nameof(Saved)).Subscribe(_ => SavedOrAutoSavedSuccChanged());
            this.WhenPropertyChanged(nameof(AutoSavedSucc)).Subscribe(_ => SavedOrAutoSavedSuccChanged());
            // The reader's undo and redo (context menu, Edit menu, Ctrl+Z/Y) do nothing in reading mode, where the history's
            // undo replaced the text all the same. An automation client's document.undo still works there, as its
            // writes do.
            UndoCommand.OnExecute.Subscribe(_ => { if (!EditingHeld) Undo(); });
            RedoCommand.OnExecute.Subscribe(_ => { if (!EditingHeld) Redo(); });
            // The mode for an edition's activity (EditionHooks.Activity).
            foreach (var mode in new[] { nameof(Settings.ReadOnly), nameof(Settings.SourceCode), nameof(Settings.FocusMode), nameof(Settings.Typewriter) })
                Settings.WhenPropertyChanged(mode).Subscribe(_ => EditionHooks.ReportActivity(ActivityKind.ModeChanged, AppViewModel));
            FindCommand.OnExecute.Subscribe(x => Find(x));
            MarksCommand.OnExecute.Subscribe(command => MarkdownEditor?.PostMessage("MarksCommand", new { command }));
            PasteCommand.OnExecute.Subscribe(x => Paste(x));
            CutCommand.OnExecute.Subscribe(x => Cut(x));
            CopyCommand.OnExecute.Subscribe(x => Copy(x));
            CopyTableCommand.OnExecute.Subscribe(_ => CopyTable());
            CopyTableAsCommand.OnExecute.Subscribe(format => { if (format is "text" or "csv" or "tsv") MarkdownEditor?.PostMessage("CopyTableAs", new { format }); });
            PutInScratchpadCommand.OnExecute.Subscribe(_ => PutInScratchpad());
            ToggleScratchpadCommand.OnExecute.Subscribe(_ => { if (Settings.ScratchpadEnabled) Scratchpad.Toggle(); });
            ContextMenuActionCommand.OnExecute.Subscribe(action => MarkdownEditor?.PostMessage("ContextMenuAction", new { action }));
            CopyLinkAddressCommand.OnExecute.Subscribe(_ =>
            {
                if (string.IsNullOrEmpty(ContextMenuLink)) return;
                try { ServiceProvider.GetService<Interfaces.IClipboard>()?.SetText(ContextMenuLink); }
                catch (Exception ex) { Log.Debug($"context menu: copy link address: {ex.Message}"); }
            });
            // "insert-previous-row" and the like: the table tools' actions, as TableTools sends them.
            EditTableCommand.OnExecute.Subscribe(what =>
            {
                var parts = what?.Split('-');
                if (parts?.Length != 3) return;
                MarkdownEditor?.PostMessage("EditTable", new { action = parts[0], location = parts[1], target = parts[2] });
            });
            DeleteSelectionCommand.OnExecute.Subscribe(_ => DeleteSelection());
            SelectAllCommand.OnExecute.Subscribe(_ => SelectAll());
        }

        private readonly TaskCompletionSource<bool> startupDocumentReady = new(TaskCreationOptions.RunContinuationsAsynchronously);

        /// <summary>
        /// Completes once the page has asked for its settings and the window's startup document is in place. Until then
        /// the startup flow may still replace the active document (a new window's blank one), so automation waits.
        /// </summary>
        public Task StartupDocumentReady => startupDocumentReady.Task;

        private Task startupLoad;

        /// <summary>
        /// The last session brought back as soon as the window is up (RootControl), not when the page first asks for its
        /// document: the tabs show while the page is still starting, and the active document is ready when it asks.
        /// Only for a session restore - the other starts may post to the page, which is not there yet.
        /// </summary>
        public void BeginStartupLoad()
        {
            if (!FirstStart || startupLoad != null || !FileViewModel.StartsWithSession) return;
            FirstStart = false;
            Log.Debug("startup: the last session restored before the page asks");
            StartupTiming.Reached("session restore starts");
            startupLoad = FileViewModel.LoadStartUpMarkdown();
        }

        public async Task<object> GetSettings()
        {
            // When the page's ask reached the host, and when the answer was ready (the startup document in place): the
            // page's own "settings asked/received" around them say where its wait went.
            StartupTiming.Reached("settings asked of the host");
            if (TestPageHold is { } hold && awaitingNewPage && Config.IsAutomationTestHost)
            {
                TestPageHeld = true;
                Log.Debug("test host: the new page's ask for its settings held");
                await Task.WhenAny(hold.Task, Task.Delay(15000));
                TestPageHeld = false;
                Log.Debug("test host: the new page let go");
            }
            awaitingNewPage = false;
            if (FirstStart)
            {
                FirstStart = false;
                startupLoad = FileViewModel.LoadStartUpMarkdown();
            }
            if (startupLoad != null) await startupLoad;
            StartupTiming.Reached("settings ready in the host");
            startupDocumentReady.TrySetResult(true);
            pageProcessGone = false;
            Log.Debug($"load {LoadId + 1}: the editor page asked for the document again ({System.IO.Path.GetFileName(FileViewModel.FilePath) ?? "untitled"})");
            loadText = Markdown;
            return new
            {
                Settings.FocusMode,
                Settings.Typewriter,
                Settings.SourceCode,
                Settings.PlainTextShown,
                Settings.PlainTextProse,
                Settings.FontSize,
                Settings.LineHeight,
                Settings.AutoPairBracket,
                Settings.AutoPairQuote,
                Settings.TrimUnnecessaryCodeBlockEmptyLines,
                Settings.PreferLooseListItem,
                Settings.ListIndentation,
                Settings.TableAlignColumns,
                Settings.TableColumnWidths,
                Settings.ShowBlankLines,
                Settings.JoinSoftBreaks,
                Settings.BracketMath,
                Settings.SuperSubScript,
                Settings.HideDone,
                HideDoneLabel = Locale.GetString("HideDoneRun"),
                Settings.DetailsBlocks,
                Settings.CodeBlockLineNumbers,
                Settings.ScrollPastEnd,
                Settings.SelectAllInSteps,
                Settings.ShowMarkdownMarks,
                Settings.ProgressiveRendering,
                Settings.PredictHeights,
                Settings.ShowParagraphMarker,
                Settings.ReadOnly,
                Settings.CustomCss,
                ThemeCss = ThemeFiles.Read(Settings.CustomTheme),
                EditionCss = EditionHooks.EditorCss,
                Settings.SpellcheckEnabled,
                Settings.AutoPairMarkdownSyntax,
                Settings.RenderPlantUml,
                Settings.PlantUmlServer,
                Settings.MermaidRenderer,
                Settings.VimMode,
                Settings.EditorAreaWidth,
                Settings.FontFamily,
                Settings.TextDirection,
                Settings.TabSize,
                Settings.HighlightAutomationChanges,
                Settings.KeyBindings,
                Markdown,
                BasePath = FileViewModel.ImageBasePath,
                // The editor page loading again (leaving the settings page rebuilds the main page) shows the document the
                // window already has: its caret is where the reader left it, whether or not positions are remembered
                // across sessions, and whether or not the document has a file. At start-up there is none yet.
                Cursor = CurrentCursor ?? (Settings.RememberCursorPosition ? CursorMemory.Get(FileViewModel.FilePath) : null),
                ScrollTop = Settings.RememberCursorPosition ? CursorMemory.GetScroll(FileViewModel.FilePath) : null,
                ScrollAnchor = Settings.RememberCursorPosition ? ScrollAnchorOf(FileViewModel.FilePath) : null,
                LoadId = NoteLoad(Markdown, pageEmpty: true),
                Review = ReviewForLoad(),
                // The page loading again shows the document the window has, with the marks it has now (an untitled one's too).
                Marks = Marks ?? MarksForLoad(),
                DocumentPath = FileViewModel.FilePath,
            };
        }

        /// <summary>
        /// The marks kept for the document being loaded (an untitled one's for this run, by its tab): the page puts them on its text, and
        /// reports them back as they came out (MarksChanged).
        /// </summary>
        private List<DocumentMarks.Mark> MarksForLoad()
        {
            var marks = string.IsNullOrEmpty(FileViewModel.FilePath) ? DocumentMarks.GetUntitled(ActiveDocumentId) : DocumentMarks.Get(FileViewModel.FilePath);
            Marks = marks;
            MarkCount = marks?.Count ?? 0;
            return marks;
        }

        /// <summary>
        /// The page's marks for a document: those of the load shown are the window's document's (by its path now, which
        /// a rename or a save as may have changed since the load); a late report of the document left is kept by the path
        /// it came with.
        /// </summary>
        private void OnMarksChanged(JToken arg)
        {
            List<DocumentMarks.Mark> marks;
            try { marks = arg?["marks"]?.ToObject<List<DocumentMarks.Mark>>() ?? new(); }
            catch (Exception ex) { Log.Debug($"marks: report not read ({ex.Message})"); return; }
            var id = arg?["loadId"];
            var current = id == null || id.Type != JTokenType.Integer || id.Value<int>() == LoadId;
            var path = current ? FileViewModel.FilePath : arg?["path"]?.ToString();
            if (current)
            {
                Marks = marks;
                MarkCount = marks.Count;
            }
            if (!string.IsNullOrEmpty(path)) DocumentMarks.Set(path, marks);
            else if (id != null && id.Type == JTokenType.Integer && loadDocuments.TryGetValue(id.Value<int>(), out var documentId)
                && (current || string.IsNullOrEmpty(arg?["path"]?.ToString())))
                DocumentMarks.SetUntitled(documentId, marks);
            Log.Debug($"marks: {marks.Count} for {System.IO.Path.GetFileName(path) ?? "untitled"}{(current ? "" : $" (load {id}, left)")}");
        }

        /// <summary>
        /// The window's document renamed, moved or saved under another name (an untitled one saved): its marks go with it,
        /// the old file (still there after a save as) keeping its own.
        /// </summary>
        public void MarksFollow(string oldPath, bool keepOld)
        {
            var path = FileViewModel.FilePath;
            if (string.IsNullOrEmpty(path)) return;
            if (!string.IsNullOrEmpty(oldPath) && !keepOld) DocumentMarks.Set(oldPath, null);
            DocumentMarks.Set(path, Marks);
        }

        /// <summary>
        /// Review mode's state for the document being loaded, as the edition has it (null: not in review); for a read-only
        /// view, its text marked against its baseline (DocumentView.Payload).
        /// </summary>
        private object ReviewForLoad() => ShownView is { } view ? view.Payload()
            : EditionHooks.ReviewFor(AppViewModel, FileViewModel.FilePath, ServiceProvider.GetService<TabsViewModel>()?.ActiveTab?.DocumentId);

        /// <summary>The read-only view shown (a comparison: TabsViewModel.ShowView), null when a document is.</summary>
        private DocumentView ShownView => ServiceProvider.GetService<TabsViewModel>()?.ActiveTab?.View;

        /// <summary>
        /// The reader's own edits held: reading mode, or the edition's hold (review mode's original view shows the text
        /// before the revisions over the document: an undo or a paste would change a text not seen, EditionHooks.EditingHeld).
        /// </summary>
        public bool EditingHeld => Settings.ReadOnly || EditionHooks.IsEditingHeld(AppViewModel);

        /// <summary>Review mode's state for the document shown changed (turned on or off, shown, filtered): the page takes it.</summary>
        public void PostReview(object review) => MarkdownEditor?.PostMessage("ReviewSet", new { review, loadId = LoadId });

        /// <summary>One of review mode's commands for the page: next, previous, accept, reject, acceptAll, rejectAll (of one source, '' the reader).</summary>
        public void PostReviewCommand(string command, string source = null) => MarkdownEditor?.PostMessage("ReviewCommand", new { command, source });

        /// <summary>
        /// Documents this long take the page a noticeable while to draw: the editor says it is opening them, where the page
        /// shows no first screen of its own (services/loadPreview). A reader saw a blank start-up with 20,000 characters.
        /// </summary>
        public const int LongDocumentChars = 10000;

        /// <summary>
        /// A long document is on its way into the page and not yet confirmed loaded (FileLoaded): the editor shows that it
        /// is opening over the theme's colour instead of an empty page.
        /// </summary>
        public bool LongLoadPending { get; private set; }

        /// <summary>
        /// How long a long load runs before "Opening…" shows (ms). The page asking for its document (start-up, the page
        /// loaded again) has nothing on it yet: soon. A tab switch keeps the document left on the page until the new one
        /// takes its place, and that is a few hundred milliseconds: only a load that really hangs says so. It flashed up
        /// on every switch between two long documents.
        /// </summary>
        public int LongLoadDelay { get; private set; } = 150;

        // The next load's id, noting whether it is a long document and whether the page has anything on it meanwhile.
        private int NoteLoad(string text, bool pageEmpty = false)
        {
            // Another document, or this one again: a first-edit notice was for the load before (the page says again if so).
            ServiceProvider.GetService<UIViewModel>()?.HideFirstEditNotice();
            // The bar's matches were the document's before: the page reports the new one's once it has searched it.
            FindResults.Clear();
            LongLoadDelay = pageEmpty ? 150 : 600;
            LongLoadPending = (text?.Length ?? 0) >= LongDocumentChars;
            if (LongLoadPending) OpeningLoads++;
            var id = ++LoadId;
            // Which tab's document each load is, for an untitled one's marks (OnMarksChanged): a report can come late, after
            // the next tab is shown.
            loadDocuments[id] = ActiveDocumentId;
            loadDocuments.Remove(id - 32);
            return id;
        }

        private readonly Dictionary<int, string> loadDocuments = new();

        private string ActiveDocumentId => ServiceProvider.GetService<TabsViewModel>()?.ActiveTab?.DocumentId;

        /// <summary>
        /// A very long document shown is being left (a tab switched or closed): the page is covered with its own colour at
        /// once, until the next document is on it. The page took half a second and more to put the long one away and
        /// show the next, the old one still on screen (and scrollable) meanwhile.
        /// </summary>
        public bool LeavingCover { get; private set; }

        /// <summary>A document from this long is covered when it is left (<see cref="LeavingCover"/>).</summary>
        public const int CoverFromChars = 200000;

        private int coveredLoad;

        /// <summary>For tests: how many times the page was covered on leaving a long document.</summary>
        public int CoversShown { get; private set; }

        /// <summary>The document shown is left: covered if it is very long. The load that was shown, for <see cref="UncoverIfStill"/>.</summary>
        public int CoverIfLong()
        {
            if ((Markdown?.Length ?? 0) >= CoverFromChars && !LeavingCover)
            {
                coveredLoad = LoadId;
                CoversShown++;
                Log.Debug($"editor: covered while leaving load {LoadId} ({Markdown.Length} chars)");
                LeavingCover = true;
            }
            return LoadId;
        }

        /// <summary>The leaving did not happen (the close cancelled, the tab already shown): uncovered if nothing was loaded since.</summary>
        public void UncoverIfStill(int load)
        {
            if (LeavingCover && LoadId == load) LeavingCover = false;
        }

        /// <summary>For tests: how many times "Opening…" was shown (MarkdownEditor counts it).</summary>
        public int OpeningShown { get; set; }

        /// <summary>For tests: how many long loads there were.</summary>
        public int OpeningLoads { get; private set; }

        /// <summary>Pushes a whole document into the editor (see <see cref="LoadId"/>).</summary>
        public void PostLoadFile(string text, object cursor = null)
        {
            // Another document, or this one again from its start: the caret it comes with (if any) is the current one.
            CurrentCursor = cursor as CursorState;
            // A read-only view where it was read last (kept with the view, not by any file's name).
            var view = ShownView;
            var scrollTop = view != null ? view.ScrollTop : Settings.RememberCursorPosition ? CursorMemory.GetScroll(FileViewModel.FilePath) : null;
            var scrollAnchor = view == null && Settings.RememberCursorPosition ? ScrollAnchorOf(FileViewModel.FilePath) : null;
            loadClock = text != null && text.Length > 200000 ? System.Diagnostics.Stopwatch.StartNew() : null;
            loadText = text;
            MarkdownEditor?.PostMessage("LoadFile", new { text, basePath = FileViewModel.ImageBasePath, path = FileViewModel.FilePath, cursor, scrollTop, scrollAnchor, loadId = NoteLoad(text), hold = inputHold, review = ReviewForLoad(), marks = MarksForLoad() });
            Log.Debug($"load {LoadId}: {System.IO.Path.GetFileName(FileViewModel.FilePath) ?? "untitled"}, {text?.Length ?? 0} chars, from {Callers()}");
        }

        // The app's own code, by its root namespace (this one's first part).
        private static readonly string Root = typeof(EditorViewModel).Namespace.Split('.')[0];

        // Who asked for a load, for the log: two loads in a row leave the first one's reports dropped as stale.
        private static string Callers()
        {
            var frames = new System.Diagnostics.StackTrace(2, false).GetFrames() ?? new System.Diagnostics.StackFrame[0];
            return string.Join(" < ", frames.Select(f => f.GetMethod()).Where(m => m != null && m.DeclaringType?.Namespace?.StartsWith(Root) == true)
                .Take(4).Select(m => $"{m.DeclaringType.Name}.{m.Name}"));
        }

        // The block at the top of the window when the file was left, as the page gave it; null if none or unreadable.
        private static JToken ScrollAnchorOf(string path)
        {
            var json = CursorMemory.GetScrollAnchor(path);
            if (string.IsNullOrEmpty(json)) return null;
            try { return Typedown.Automation.JsonText.ParseObject(json); } catch { return null; }
        }

        // Scroll offset per file: reading mode has no caret, so this is what brings it back to the same place.
        private double lastLoggedScroll = double.NaN;

        /// <summary>
        /// True while the web view is out of the window: leaving the settings page rebuilds the main page,
        /// and the editor container lets go of the view and takes it back. The browser reports a scroll to
        /// the top in between, which is not the reader moving and must not be remembered.
        /// </summary>
        public bool EditorDetached { get; set; }

        /// <summary>The last offset the page reported while it was in the window.</summary>
        public double LastScrollY { get; private set; }

        /// <summary>Puts the page back where it was before the web view was taken out of the window.</summary>
        public void RestoreScroll()
        {
            if (LastScrollY > 0) MarkdownEditor?.PostMessage("RestoreScroll", new { y = LastScrollY });
        }

        private void OnScroll(JToken arg)
        {
            ReportScrolled(arg);
            // A read-only view's place kept with it, for when its tab is shown again.
            if (ShownView is { } view)
            {
                if (FileLoaded && !EditorDetached && arg?["loadId"] is JToken load && load.Type == JTokenType.Integer && load.Value<int>() == LoadId
                    && arg["scrollY"]?.Value<double?>() is double y)
                    view.ScrollTop = y;
                return;
            }
            if (!FileLoaded || string.IsNullOrEmpty(FileViewModel.FilePath)) return;
            var scrollY = arg["scrollY"]?.Value<double?>();
            if (scrollY == null) return;
            if (EditorDetached) return;
            // Only the page showing the current load knows where the reader is. A report without a load id is
            // a page that has just been navigated and has no document yet; one with another id is the page
            // that was, still talking. Either recorded a 0 that the next load then came back to.
            var id = arg["loadId"];
            if (id == null || id.Type != JTokenType.Integer || id.Value<int>() != LoadId) return;
            LastScrollY = scrollY.Value;
            var anchor = arg["anchor"];
            CursorMemory.SetScroll(FileViewModel.FilePath, scrollY.Value, anchor is JObject ? anchor.ToString(Newtonsoft.Json.Formatting.None) : null);
            // Every 500px, not every event: enough to see in the log that the page moved, and how far.
            if (double.IsNaN(lastLoggedScroll) || Math.Abs(scrollY.Value - lastLoggedScroll) >= 500)
            {
                lastLoggedScroll = scrollY.Value;
                Log.Debug($"scroll: {scrollY.Value:0}");
            }
        }

        // Where the page was at the last scroll report, and when the last Scrolled was told (Environment.TickCount64).
        private double heartbeatScroll = double.NaN;
        private long lastScrollHeartbeat = long.MinValue;

        /// <summary>
        /// The page of the current load moved (scrolled by the reader, or by the caret following the typing): told to an
        /// edition as <see cref="ActivityKind.Scrolled"/>, at most once every ten seconds - a sign that someone is at the
        /// window, not every scroll event. A report whose position did not change (the page's height did) is no move.
        /// </summary>
        private void ReportScrolled(JToken arg)
        {
            var y = arg?["scrollY"]?.Value<double?>();
            var id = arg?["loadId"];
            if (y == null || !FileLoaded || id == null || id.Type != JTokenType.Integer || id.Value<int>() != LoadId) return;
            var moved = !double.IsNaN(heartbeatScroll) && Math.Abs(y.Value - heartbeatScroll) >= 1;
            heartbeatScroll = y.Value;
            if (!moved) return;
            var now = Environment.TickCount64;
            if (lastScrollHeartbeat != long.MinValue && now - lastScrollHeartbeat < 10000) return;
            lastScrollHeartbeat = now;
            EditionHooks.ReportActivity(ActivityKind.Scrolled, AppViewModel);
        }

        private bool IsStaleReport(JToken arg)
        {
            var id = arg?["loadId"];
            if (id == null || id.Type != JTokenType.Integer) return false;
            return IsStaleReport(id.Value<int>());
        }

        private bool IsStaleReport(int? id)
        {
            if (id == null || id == LoadId) return false;
            Log.Debug($"Editor report dropped: loadId={id} current={LoadId}");
            return true;
        }

        public void OnSelectionChange(JToken arg)
        {
            Selection = arg["selection"];
            MenuState = arg["menuState"].ToObject<MenuState>();
            SelectionText = arg["selectionText"].ToString();
            ParagraphState = new ParagraphState(MenuState);
            UpdateMuyaSelected();
            // The visual editor tells of a selection only here (its caret comes with a change): the change that follows
            // replaces it, and the text before is a step of its own (#39).
            if (TextSelected) History?.SelectionMade();
        }

        public void OnCodeMirrorSelectionChange(JToken arg)
        {
            contentUpdating = false;
            CodeMirrorSelection = arg["cursor"];
            var anchorLine = CodeMirrorSelection["anchor"]["line"].ToObject<int>();
            var headLine = CodeMirrorSelection["head"]["line"].ToObject<int>();
            var anchorCh = CodeMirrorSelection["anchor"]["ch"].ToObject<int>();
            var headCh = CodeMirrorSelection["head"]["ch"].ToObject<int>();
            TextSelected = Selected = anchorLine != headLine || anchorCh != headCh;
            SelectionText = arg["selectionText"].ToString();
        }

        /// <summary>
        /// Reading mode: whether text in the document is selected. Muya reports no selection there (there is no caret),
        /// so without this the copy commands stayed disabled whatever the reader selected.
        /// </summary>
        public void OnReadingSelectionChange(JToken arg)
        {
            if (!Settings.ReadOnly) return;
            TextSelected = Selected = arg?["selected"]?.Value<bool>() ?? false;
        }

        public void UpdateMuyaSelected()
        {
            var formatViewModel = ServiceProvider.GetService<FormatViewModel>();
            // From one block to another is a selection even where both offsets are equal.
            TextSelected = Selection["start"]["key"]?.ToString() != Selection["end"]["key"]?.ToString()
                || Selection["start"]["offset"].ToString() != Selection["end"]["offset"].ToString();
            Selected = TextSelected || formatViewModel.FormatState.Image;
        }

        public void OnMarkdownChange(string markdown) => OnMarkdownChange(markdown, null);

        // The page's account of the edit (services/changeOrigin.ts): its kind, a caret moved first, the letters typed.
        private static (ContentHistory.EditKind Kind, bool Moved, string Inserted) EditOf(JToken edit)
        {
            if (edit == null || edit.Type != JTokenType.Object) return (ContentHistory.EditKind.Unknown, false, null);
            var kind = (string)edit["kind"] switch
            {
                "insert" => ContentHistory.EditKind.Insert,
                "delete" => ContentHistory.EditKind.Delete,
                "other" => ContentHistory.EditKind.Other,
                _ => ContentHistory.EditKind.Unknown,
            };
            return (kind, (bool?)edit["moved"] ?? false, (string)edit["inserted"]);
        }

        private async void OnMarkdownChange(string markdown, JToken edit)
        {
            if (!string.Equals(Markdown, markdown, StringComparison.Ordinal))
                ServiceProvider.GetService<TabsViewModel>()?.ActiveTab?.NoteTextChanged();
            Markdown = markdown;
            if (!contentUpdating)
            {
                var (kind, moved, inserted) = EditOf(edit);
                History.ContentChange(Markdown, kind, moved, inserted);
            }
            CurrentHash = Common.SimpleHash(Markdown);
            if (!FileLoaded) await Task.Delay(100);
            var saved = FileHash == CurrentHash;
            // Mode switches preserve the source in the editor. A changed hash is an actual
            // edit, including the first report after a switch, and must remain unsaved.
            if (Saved && !saved && !History.Undoable && !History.IsPending)
                Log.Debug($"MarkdownChange: became unsaved without an undoable edit (len={markdown.Length} fileHash={FileHash} currentHash={CurrentHash} loaded={FileLoaded} loadId={LoadId})");
            Saved = saved;
        }

        private System.Diagnostics.Stopwatch loadClock;

        public void OnFileLoaded(JToken arg)
        {
            if (IsStaleReport(arg)) return;
            // The page being replaced still answers a load sent while it goes (the file opened meanwhile); only the
            // new page, once it has asked for its settings, can confirm what it shows.
            if (awaitingNewPage) Log.Debug($"editor: load {LoadId} confirmed by the page being replaced, not counted");
            else
            {
                ConfirmedLoadId = LoadId;
                LongLoadPending = false;
                if (LoadId > coveredLoad) LeavingCover = false;
            }
            CompleteReloadWaiter(arg);
            // The document on the page and taking keys: the end of the start (todo #16).
            StartupTiming.Reached("document shown", last: true);
            if (loadClock != null)
            {
                Log.Debug($"FileLoaded after {loadClock.ElapsedMilliseconds} ms in the editor");
                loadClock = null;
            }
            if (!FileLoaded)
            {
                var newText = KeptAsGiven(arg) ? loadText : arg["text"].ToString();
                if (RewriteLoadsForTest > 0)
                {
                    RewriteLoadsForTest--;
                    newText += "\n| rewritten | by the test host |\n";
                }
                // The editor gave back other text than it was given, with nobody having typed: a load meant to keep the
                // text as it is (blocks not edited keep their source) rewrote it. Seen once on a restored tab - a long
                // document came back with its tables laid out again and its raw HTML changed - and taken as the file's
                // own text, so the next save would have written it. Once, the text is loaded again: that took it as it
                // is. A text the editor rewrites every time is taken as it gives it back (its first edit is announced
                // on the page, as before).
                var given = Markdown ?? "";
                if (!string.Equals(newText, given, StringComparison.Ordinal))
                {
                    Log.Debug($"FileLoaded: the editor rewrote the text it was given (load {LoadId}): {RewriteSummary(given, newText)}; "
                        + $"cursor {(CurrentCursor != null ? "restored" : "none")}, page {PageGeneration}, source mode {Settings.SourceCode}, reading {Settings.ReadOnly}");
                    if (!string.Equals(retriedLoad, given, StringComparison.Ordinal))
                    {
                        retriedLoad = given;
                        Log.Debug($"FileLoaded: loading the text once more (load {LoadId + 1}), not taking the rewrite");
                        PostLoadFile(given, CurrentCursor);
                        return;
                    }
                    Log.Debug("FileLoaded: rewritten again; taken as the editor gives it");
                }
                retriedLoad = null;
                FileLoaded = true;
                var hash = Common.SimpleHash(newText);
                if (hash != FileHash)
                    Log.Debug($"FileLoaded: editor normalized the text (len {Markdown.Length} -> {newText.Length}, loadId={LoadId})");
                FileHash = hash;
                // Reloaded from disk over the reader's unsaved changes: the disk's text one undo step after theirs, so
                // Ctrl+Z brings them back (the history begun again took them for good). Any other load begins it again.
                if (keepHistoryFor != null && string.Equals(keepHistoryFor, given, StringComparison.Ordinal))
                {
                    History.CommitPending();
                    History.ContentChange(newText, ContentHistory.EditKind.External);
                    History.CursorChange(CurrentCursor ?? new(Focus: new(Line: 0, Ch: 0), Anchor: new(Line: 0, Ch: 0)));
                    History.CommitPending();
                }
                else History.InitHistory(newText);
                keepHistoryFor = null;
                OnMarkdownChange(newText);
                if (FloatViewModel.FindReplaceDialogOpen > 0)
                    OnSearch();
            }
        }

        // The text of a reload from disk that keeps the history before it (KeepHistoryOnLoad), until its load is confirmed.
        private string keepHistoryFor;

        /// <summary>
        /// The load of this text, about to be sent, keeps the undo history: the text before it one Ctrl+Z away. The reader's
        /// own typing still pending is closed as a step of its own first.
        /// </summary>
        internal void KeepHistoryOnLoad(string text)
        {
            // The text now (the reader's), a step of its own even if its typing had no caret yet to make it one.
            History.CommitPending();
            History.ContentChange(Markdown, ContentHistory.EditKind.External);
            History.CursorChange(CurrentCursor ?? new(Focus: new(Line: 0, Ch: 0), Anchor: new(Line: 0, Ch: 0)));
            History.CommitPending();
            keepHistoryFor = text;
        }

        // The text sent with the newest load id (a load, the page asking for its document, text from the history).
        // FileLoaded leaves the text out when the page holds exactly the text it was given (`same`): a long document
        // sent back and parsed only to be found equal cost 20-40 ms. A report for an older load id is dropped as
        // stale, so the one that is taken always means this text.
        private string loadText;

        /// <summary>The page's FileLoaded says it holds the text that came with its load id, unchanged.</summary>
        private static bool KeptAsGiven(JToken arg) => arg?["same"]?.Type == JTokenType.Boolean && arg["same"].Value<bool>();

        // The text a load was retried with (OnFileLoaded): one retry for each text.
        private string retriedLoad;

        /// <summary>For the automation test host: the next this many loads come back from the editor rewritten.</summary>
        public int RewriteLoadsForTest { get; set; }

        /// <summary>The scroll anchor of a LoadDrawn report: "anchor: block 3 (24 chars)", or "no anchor".</summary>
        internal static string DescribeAnchor(JToken args)
        {
            var block = args?["anchorBlock"];
            var chars = args?["anchorChars"];
            // A page of before this report changed sent the anchor's text: its length only.
            if (chars == null && args?["anchor"]?.Type == JTokenType.String) chars = args["anchor"].ToString().Length;
            if (chars == null || chars.Type == JTokenType.Null) return "no anchor";
            return $"anchor: block {(block == null || block.Type == JTokenType.Null ? "?" : block.ToString())} ({chars} chars)";
        }

        /// <summary>
        /// Where and how much a load rewrote, for the log - not what it says: the lines between the first and the last
        /// that differ, how many on each side, and how many of those were table rows, HTML, code fences and the rest.
        /// </summary>
        internal static string RewriteSummary(string given, string got)
        {
            var a = given.Replace("\r\n", "\n").Split('\n');
            var b = got.Replace("\r\n", "\n").Split('\n');
            var start = 0;
            while (start < a.Length && start < b.Length && a[start] == b[start]) start++;
            var endA = a.Length - 1;
            var endB = b.Length - 1;
            while (endA >= start && endB >= start && a[endA] == b[endB]) { endA--; endB--; }
            var removed = a.Skip(start).Take(endA - start + 1).ToList();
            var added = b.Skip(start).Take(endB - start + 1).ToList();
            // The lines on one side only: what the load dropped and what it made up.
            var changed = removed.Where(l => !added.Contains(l)).Concat(added.Where(l => !removed.Contains(l))).ToList();
            int Count(Func<string, bool> kind) => changed.Count(kind);
            var table = Count(l => l.TrimStart().StartsWith("|"));
            var html = Count(l => System.Text.RegularExpressions.Regex.IsMatch(l, @"<[A-Za-z/!]"));
            var fence = Count(l => l.TrimStart().StartsWith("```") || l.TrimStart().StartsWith("~~~"));
            return $"{given.Length} -> {got.Length} chars; lines {start + 1}..{endA + 1} of {a.Length} differ ({removed.Count} given, {added.Count} back, "
                + $"{changed.Count} on one side only: table {table}, html {html}, fence {fence}, other {changed.Count - table - html - fence})";
        }

        public void OnMarkdownChange(JToken arg)
        {
            if (IsStaleReport(arg)) return;
            var text = arg["text"].ToString();
            if (holdingReports)
            {
                // An automation edit is applied in the page and not yet committed here: the reader's typing on top
                // of it waits until the commit, so it lands after the edit instead of being overwritten by it.
                heldReport = text;
                return;
            }
            OnMarkdownChange(text, arg["edit"]);
        }

        private bool holdingReports;
        private string heldReport;

        /// <summary>From the moment the page is handed an automation edit until the host commits or restores.</summary>
        public void HoldEditorReports()
        {
            holdingReports = true;
            heldReport = null;
        }

        /// <summary>
        /// Ends <see cref="HoldEditorReports"/>. After a commit the held typing is applied as the next change; after a
        /// restore it is dropped - it was typed on the edit that was rolled back.
        /// </summary>
        public void ReleaseEditorReports(bool apply)
        {
            holdingReports = false;
            // Rolled back (or the tab left): the held count is of a text that is not the document's.
            if (!apply) heldCount = null;
            var text = heldReport;
            heldReport = null;
            if (apply && text != null) OnMarkdownChange(text);
        }

        private readonly Dictionary<int, TaskCompletionSource<string>> pageTextWaiters = new();

        /// <summary>The text the page holds right now (for the automation test host's test.editor.pageText).</summary>
        public async Task<string> ReadPageTextAsync(int timeoutMs)
        {
            if (MarkdownEditor == null) return null;
            var token = ++flushToken;
            var waiter = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
            lock (pageTextWaiters) pageTextWaiters[token] = waiter;
            try
            {
                MarkdownEditor.PostMessage("FlushContent", new { token });
                var finished = await Task.WhenAny(waiter.Task, Task.Delay(timeoutMs));
                return finished == waiter.Task ? waiter.Task.Result : null; // ui-wait-ok: the page has answered (awaited WhenAny)
            }
            finally
            {
                lock (pageTextWaiters) pageTextWaiters.Remove(token);
            }
        }

        public CursorState CurrentCursor { get; internal set; }

        /// <summary>
        /// Set when the window opens and when it comes back from the settings page: the editor takes the keyboard once
        /// its page has loaded. Keys went nowhere until a click, and the click moved the caret.
        /// </summary>
        public bool FocusWhenLoaded { get; set; }

        public void OnCursorChange(JToken arg)
        {
            if (IsStaleReport(arg)) return;
            var cursor = arg["cursor"]?.ToObject<CursorState>();
            History.CursorChange(cursor);
            if (cursor != null)
            {
                CurrentCursor = cursor;
                if (FileLoaded && !string.IsNullOrEmpty(FileViewModel.FilePath))
                    CursorMemory.Set(FileViewModel.FilePath, cursor);
            }
        }

        /// <summary>
        /// The heading the editor last said it is at. Selecting it is this class echoing the editor back, not
        /// somebody choosing it, and jumping there would send the editor a scroll it did not ask for — which
        /// in reading mode, where the outline follows the page, is a loop: the page scrolls, reports a
        /// heading, gets scrolled to it, reports again. The page then twitches with nobody touching it.
        /// Kept with the load whose outline it is marked in: the page numbers its blocks from the start each time it is
        /// loaded (start-up, leaving the settings), so the document shown again names the very key marked for the load
        /// before. Taken for "marked already", that heading was never marked in the new outline, and in reading mode the
        /// outline showed nothing until the reader scrolled to another heading.
        /// </summary>
        private readonly OutlineMark outlineMark = new OutlineMark();

        /// <summary>The heading the outline currently marks, so a selection landing on it again is not a jump.</summary>
        public string AppliedCurSlug => outlineMark.Slug;

        /// <summary>
        /// True while the outline is being rebuilt from a report. The tree is bound to the collection being
        /// rewritten, and its own selection writes back into these items as it goes — selections this class
        /// caused, not ones anybody chose. Jumping on them scrolled the document away and re-entered the
        /// rebuild, which is what crashed when two tabs were switched between quickly.
        /// </summary>
        private bool rebuildingToc;

        /// <summary>A heading the page reported before there was an outline to mark it in.</summary>
        private string pendingOutlineSlug;
        private JToken pendingOutlineWhere;
        // The load it was named for: kept for that load's outline only, not marked in the next load's.
        private int pendingOutlineLoad;

        /// <summary>
        /// Raised with the slug of the heading just marked in the outline. The outline pane brings that row
        /// into view: with the page following the reader, the mark ran off the bottom of the pane about
        /// two-thirds of the way through a fifty-heading report and looked as if it had disappeared.
        /// </summary>
        public event Action<string> OutlineHighlighted;

        /// <summary>Raised when <see cref="Toc"/> has been rebuilt from a report (another document's, or an edit's).</summary>
        public event Action OutlineUpdated;

        /// <summary>The page's answer to <see cref="MoveSection"/>: moved, or not and why ("tooDeep", "ownSection", ...).</summary>
        public event Action<bool, string, JToken> SectionMoved;

        /// <summary>
        /// A heading dragged in the outline: its section (with its sub-sections) put "before" or "after" the heading
        /// <paramref name="to"/>, or "inside" it as its last sub-section, the page raising or lowering the levels.
        /// </summary>
        public void MoveSection(string from, string to, string where) => MarkdownEditor?.PostMessage("MoveSection", new { from, to, where });

        /// <summary>
        /// The page's state report, read straight from its text into these types. It used to be read into a token
        /// tree and then from the tree into a <see cref="ContentState"/>: with an outline of three thousand headings
        /// that was most of the 17-30 ms a report cost here, for every report.
        /// </summary>
        public sealed class StateReport
        {
            public ContentState State { get; set; }

            public int? LoadId { get; set; }

            /// <summary>
            /// The page left the outline out because it is the one it last sent for this load (it sends it at least
            /// once per load); the outline already held stands.
            /// </summary>
            public bool TocUnchanged { get; set; }

            public static StateReport Read(EditorEventArgs e) =>
                e.Text != null ? Newtonsoft.Json.JsonConvert.DeserializeObject<StateReport>(e.Text, Typedown.Automation.JsonText.Settings) : e.Args?.ToObject<StateReport>();
        }

        public void OnStateChange(JToken arg) => OnStateChange(arg?.ToObject<StateReport>());

        public void OnStateChange(StateReport report)
        {
            if (report == null) return;
            // Cleared whatever the report describes: it means the editor has answered, and leaving it set
            // would keep the next real edit out of the undo history.
            contentUpdating = false;
            // A report describes the document that was loaded when it was made. Switch tabs quickly and the
            // previous document's report arrives after the new one is open: its outline is of a document no
            // longer on screen, and every heading in it is a place the editor cannot go.
            if (IsStaleReport(report.LoadId)) return;
            var state = report.State ?? new ContentState();
            // Plain text: no outline whatever the page counted in it (lines starting with #, the headings of a ```md block
            // drawn in it, a report of the Markdown editor still shown while the text came - 2152daee) and no heading to
            // mark or go to. Kept once emptied: nothing to hand the pane again at every keystroke.
            var plain = Settings.PlainTextShown;
            if (plain)
            {
                state.Toc = null;
                state.Cur = null;
            }
            // An outline left out is the one this load's earlier report carried: the same list is kept, and the tree
            // made from it is not made again. The page always sends it in the first report of a load, so there is one
            // here for this load; if there is not (a report lost on the way), an empty outline is shown rather than
            // another document's, until the page sends one.
            var tocKept = plain
                ? tocLoadId == LoadId && ContentState?.Toc?.Count == 0
                : report.TocUnchanged && tocLoadId == LoadId && ContentState?.Toc != null;
            if (!plain && report.TocUnchanged && !tocKept)
                Log.Debug($"outline: a report of load {LoadId} left its outline out, and none is held for that load");
            state.Toc = tocKept ? ContentState.Toc : state.Toc ?? new List<TocItem>();
            ContentState = state;
            // Another load's outline comes with nothing marked yet; the same load's (an edit) keeps its mark.
            outlineMark.OutlineOf(LoadId);
            // A count of more characters than the document's text has is not of this text (another load's, counted late:
            // the writing timeline took a 628,000-character .txt as written into the Markdown file shown after it, the
            // user, 2026-11-15): the edition is not told, whatever the page's fault was.
            var countOfAnother = ContentState.WordCount != null && Markdown != null && ContentState.WordCount.Character > Markdown.Length;
            // With an automation edit applied in the page and not yet committed here, the page counts the edit's text, not
            // the host's: held, and reported as the client's once the edit is committed. Dropped, the count stayed at the
            // text before the edit, and the reader's next keystroke counted the client's text as written (E2E ST01:
            // 18 letters typed, 34 counted - "written by a client" with them; failing on w10 and hp since dcb3c99d).
            if (countOfAnother && holdingReports)
            {
                heldCount = (LoadId, ContentState.WordCount.Word, ContentState.WordCount.Character);
                Log.Debug($"word count: {ContentState.WordCount.Character} characters, of an automation edit not yet committed (load {LoadId}); held for the commit");
            }
            else if (countOfAnother)
                Log.Debug($"word count: {ContentState.WordCount.Character} characters counted in a text of {Markdown.Length} (load {LoadId}); not reported");
            if (ContentState.WordCount != null && !countOfAnother)
                EditionHooks.ReportWordCount(new WordCountReport
                {
                    Editor = this, LoadId = LoadId, Words = ContentState.WordCount.Word, Characters = ContentState.WordCount.Character,
                    Path = AppViewModel?.FileViewModel?.FilePath,
                    // The text an automation client wrote, nobody having typed since - or one being applied (its report
                    // can come before the host commits it).
                    Automation = holdingReports || (automationText != null && string.Equals(Markdown, automationText, StringComparison.Ordinal)),
                });
            rebuildingToc = true;
            try
            {
                if (ContentState.Cur == null)
                {
                    // Nothing is highlighted when the editor reports no current heading — a selection that
                    // spans two sections does that on purpose, but seeing it any other time is the bug.
                    Log.Debug($"outline: no current heading in a report of {ContentState.Toc?.Count ?? 0} entries");
                }
                if (ContentState.Cur != null)
                {
                    // In reading mode the outline follows the page as it is scrolled (OnOutlineCurrent), not the caret.
                    if (!Settings.ReadOnly) outlineMark.Set(ContentState.Cur.Slug);
                    if (ContentState.Toc.All(x => x.Slug != ContentState.Cur.Slug))
                        Log.Debug($"outline: current heading {ContentState.Cur.Slug} is not among the {ContentState.Toc.Count} entries reported with it");
                    // The mark on the model is for ExpandToSelected; the row itself is marked by the pane, through
                    // the tree's own selection, when OutlineHighlighted is raised below.
                    ContentState.Toc.ForEach(x => x.IsSelected = x.Slug == ContentState.Cur.Slug);
                }
                if (tocKept)
                {
                    // The tree already holds this outline; only the mark above has moved.
                }
                else if (tocLoadId == LoadId)
                {
                    Toc.UpdateChildren(ContentState.Toc);
                }
                else
                {
                    // Another document: build its tree away from the control, then hand it over in one step.
                    var clock = ContentState.Toc.Count >= 500 ? System.Diagnostics.Stopwatch.StartNew() : null;
                    var fresh = new TocTreeItem();
                    fresh.UpdateChildren(ContentState.Toc);
                    var built = clock?.ElapsedMilliseconds;
                    tocLoadId = LoadId;
                    Toc = fresh;
                    // A long outline (todo: 3000 headings took half a second on the UI thread, keys typed then lost):
                    // what building the tree, handing it to the pane and the pane's layout after it each take. The last
                    // is when a low-priority callback runs, after the work the handover queued.
                    if (clock != null)
                    {
                        var handed = clock.ElapsedMilliseconds;
                        var count = ContentState.Toc.Count;
                        Microsoft.UI.Dispatching.DispatcherQueue.GetForCurrentThread()?.TryEnqueueSafe(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low,
                            () => Log.Debug($"outline: tree of {count} entries built in {built} ms, handed to the pane by {handed} ms, laid out by {clock.ElapsedMilliseconds} ms"));
                    }
                }
                if (Settings.TocAutoExpand)
                    Toc.ExpandToSelected();
            }
            finally
            {
                rebuildingToc = false;
            }
            // Only when the tree was made again: with the outline kept there is nothing new for the pane to show, and
            // going over three thousand rows to find that out was a cost of every keystroke.
            if (!tocKept)
                OutlineUpdated?.Invoke();
            // Raised for every report with a current heading, a kept one following or not: the kept one is often that
            // same heading, which the call below then takes as already marked and passes over - and the outline just
            // handed over for another tab was never marked.
            // Not in reading mode, where the outline follows the scrolled page: a report there names the caret's heading,
            // which a reader scrolling with the wheel has left behind. Every tab switch flushes the page being left, and its
            // report marked that heading for a moment, then the new document's caret heading, before the place being
            // read came back (OL02).
            if (ContentState.Cur != null && !Settings.ReadOnly)
                OutlineHighlighted?.Invoke(ContentState.Cur.Slug);
            if (pendingOutlineSlug != null)
            {
                var slug = pendingOutlineSlug;
                var where = pendingOutlineWhere;
                pendingOutlineSlug = null;
                pendingOutlineWhere = null;
                OnOutlineCurrent(new JObject { ["slug"] = slug, ["where"] = where, ["loadId"] = pendingOutlineLoad });
            }
        }

        /// <summary>The outline emptied at once (a plain text document shown): no entries, none marked, none waiting.</summary>
        private void ClearOutline()
        {
            if (ContentState != null)
            {
                ContentState.Toc = new List<TocItem>();
                ContentState.Cur = null;
            }
            pendingOutlineSlug = null;
            pendingOutlineWhere = null;
            tocLoadId = LoadId;
            Toc = new TocTreeItem();
            Log.Debug("outline: emptied for a plain text document");
            OutlineUpdated?.Invoke();
        }

        /// <summary>
        /// Which heading the reader has scrolled to. Reading mode has no caret for the outline to follow, so
        /// the editor says where the page is instead — on a message of its own, and this is the whole reason
        /// for that: `cur` in a state report is what <see cref="JumpBySlug"/> decides from, so a heading
        /// arriving that way would be scrolled to, which moves the page, which reports another heading. The
        /// first attempt did exactly that and the page twitched with nobody touching it. Nothing here scrolls.
        /// </summary>
        public void OnOutlineCurrent(JToken arg)
        {
            if (IsStaleReport(arg)) return;
            if (Settings.PlainTextShown) return;
            var slug = arg["slug"]?.ToString();
            if (string.IsNullOrEmpty(slug)) return;
            var where = arg["where"];
            var at = where == null ? "" : where["jump"] != null ? $" [jumped to it, scrollY={where["y"]}]" : $" [scrollY={where["y"]}, heading {where["index"]}/{where["of"]} at {where["top"]}]";
            var match = ContentState?.Toc?.FirstOrDefault(x => x.Slug == slug);
            var verdict = outlineMark.Named(LoadId, slug, match != null);
            if (verdict == OutlineNamed.Already) return;
            if (verdict == OutlineNamed.Keep)
            {
                // The page reports where it is as soon as it has laid the document out, which is before the
                // first state report has reached here — there is no outline yet to mark, or only another load's.
                // Dropping it left the highlight blank until the reader happened to scroll to a different heading,
                // because the page only reports a heading when it changes. Keep it for the outline to arrive.
                // Not marked in another load's outline either, even where that one has a heading by the same key (a
                // page loaded again numbers its blocks alike): that outline is about to be replaced, unmarked.
                // The document was rebuilt (a reload, a switch back to this tab) and the page named a heading
                // by its new key before the outline with the new keys got here: kept the same way.
                pendingOutlineSlug = slug;
                pendingOutlineWhere = where;
                pendingOutlineLoad = LoadId;
                Log.Debug(ContentState?.Toc == null ? $"outline: heading {slug} arrived before the outline; kept for when it does"
                    : outlineMark.Load != LoadId ? $"outline: heading {slug} arrived before load {LoadId}'s outline{at}; kept for it"
                    : $"outline: heading {slug} is not among the {ContentState.Toc.Count} entries{at}; kept for the next outline");
                return;
            }
            Log.Debug($"outline: now on {LogText.Heading(ContentState.Toc.IndexOf(match), ContentState.Toc.Count, match.Lvl, match.Content)}{at}");
            rebuildingToc = true;
            try
            {
                foreach (var item in ContentState.Toc)
                    item.IsSelected = item.Slug == slug;
                if (Settings.TocAutoExpand)
                    Toc.ExpandToSelected();
            }
            finally
            {
                rebuildingToc = false;
            }
            OutlineHighlighted?.Invoke(slug);
        }

        public void OnSearch()
        {
            if (string.IsNullOrEmpty(SearchValue))
                SearchValue = null;
            // When each search went to the page (its length only, not the text): LT01 compares these with the page's account.
            Log.Debug($"search: posted, {SearchValue?.Length ?? 0} letters");
            MarkdownEditor?.PostMessage("Search", new
            {
                value = SearchValue,
                opt = new
                {
                    searchIsCaseSensitive = Settings.SearchIsCaseSensitive,
                    searchIsWholeWord = Settings.SearchIsWholeWord,
                    searchIsRegexp = Settings.SearchIsRegexp,
                    selection = Settings.SourceCode ? CodeMirrorSelection : Selection
                }
            });
        }

        // Reporting the text is throttled in the editor while typing, so anything that reads Markdown as the
        // document — saving, exporting, sharing — asks for it to be brought up to date first. The wait is
        // bounded: if the page does not answer, what we already hold is still written rather than nothing.
        private int flushToken;
        private readonly Dictionary<int, TaskCompletionSource<bool>> flushWaiters = new();

        /// <summary>
        /// Brings the editor's latest text in. Returns true when the editor answered (or there was nothing to
        /// flush), false when it did not answer within <paramref name="timeoutMs"/> — a caller deciding whether it
        /// is safe to close or replace a document without asking must not treat a timeout as "content is current".
        /// </summary>
        private int inputHold;

        /// <summary>
        /// Another document is about to be shown (a tab made or switched to): called first, before anything that waits. The
        /// page keeps what the reader types from now on and puts it into the document this hold is for once that is in
        /// the editor (each load names the newest hold); until then nothing typed reaches the document being left.
        /// </summary>
        public int HoldInput()
        {
            MarkdownEditor?.PostMessage("HoldInput", new { hold = ++inputHold });
            return inputHold;
        }

        /// <summary>
        /// The tab change of this hold is over. If it showed no other document after all (the tab was shown already, a
        /// save was refused), what was typed goes into the document shown.
        /// </summary>
        public void ReleaseInput(int hold) => MarkdownEditor?.PostMessage("ReleaseInput", new { hold });

        /// <summary>
        /// The flush before a tab change. The page answers it once the document still on its way in (a tab switched to a
        /// moment ago) has what was typed for it, so that is what the tab keeps; that can take a long document's showing,
        /// hence the longer wait while the current load is unconfirmed.
        /// </summary>
        public Task<bool> FlushBeforeTabChangeAsync() =>
            FlushContentAsync(ConfirmedLoadId != LoadId ? 4500 : null, evenIfNotLoaded: true);

        /// <param name="keepSource">
        /// A save the reader asked for, or a close: the page keeps the reader's own text where they did not edit, at any
        /// length. While typing it does that only up to 150,000 characters (reading the result back costs a fifth of a
        /// second at 300,000, too much for every change); past that the editor's own export was written, the whole
        /// document reformatted. Not for an automatic save, which comes while the reader types.
        /// </param>
        public async Task<bool> FlushContentAsync(int? timeoutMs = null, bool evenIfNotLoaded = false, bool keepSource = false)
        {
            if (MarkdownEditor == null || (!FileLoaded && !evenIfNotLoaded)) return true;
            // A very long document: the page may still be busy with it a moment after it is shown (on a slower PC a
            // 280,000-character document did not answer in half a second, and its close asked to save a document
            // nobody had changed). Longer for it - longer again when its source is to be kept, which reads the whole
            // document back; half a second for the others, as before.
            var length = Markdown?.Length ?? 0;
            var wait = timeoutMs ?? (length >= CoverFromChars ? (keepSource ? 8000 : 3000) : 500);
            if (TestFlushWaitMs > wait && Config.IsAutomationTestHost) wait = TestFlushWaitMs;
            var token = ++flushToken;
            var waiter = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            // The load the flush is asked about: the page's answer names the load its text belongs to, and one about
            // another (the page given the next document meanwhile, or not yet the one asked about) is no flush of this
            // document's text (R03: an answer was taken by its token alone).
            lock (flushWaiters) { flushWaiters[token] = waiter; flushLoads[token] = LoadId; }
            try
            {
                // The test host holding a new page (TestPageHold): no page listens yet, and the flush is lost, as one posted to
                // a page whose script has not started is.
                if (TestPageHold != null && PageAway && Config.IsAutomationTestHost)
                {
                    TestFlushesLost++;
                    Log.Debug($"test host: flush {token} lost, the new page held before it listens");
                }
                else MarkdownEditor.PostMessage("FlushContent", new { token, keepSource });
                var finished = await Task.WhenAny(waiter.Task, Task.Delay(wait));
                if (finished != waiter.Task) Log.Debug($"editor: flush {token} not answered in {wait} ms (load {LoadId}, {Markdown?.Length ?? 0} chars)");
                return finished == waiter.Task && waiter.Task.Result; // ui-wait-ok: the page has answered (awaited WhenAny)
            }
            finally
            {
                lock (flushWaiters) { flushWaiters.Remove(token); flushLoads.Remove(token); }
            }
        }

        // The load each flush in flight was asked about, by its token.
        private readonly Dictionary<int, int?> flushLoads = new();

        /// <summary>The test host's stand-in for a page that does not answer a flush (busy, or going away): its answers are dropped.</summary>
        public static bool TestDropFlushAnswers { get; set; }

        /// <summary>
        /// The test host's longer wait for a flush's answer (0: the usual one): a new page let go is surely there before a
        /// flush it could not answer gives up - a window closed while its page loads again (E2E KU02).
        /// </summary>
        public static int TestFlushWaitMs { get; set; }

        /// <summary>
        /// The test host holding the next new page (null: none): its ask for its settings waits until this completes (15 s
        /// at most), the page not there meanwhile (PageAway), and a flush posted then is lost - as one posted to a page whose
        /// script has not started is, which a page loading again had (E2E KU02: the window closed at that moment).
        /// </summary>
        public static TaskCompletionSource<bool> TestPageHold { get; set; }

        /// <summary>A new page's ask for its settings waits at <see cref="TestPageHold"/> now.</summary>
        public bool TestPageHeld { get; private set; }

        /// <summary>The flushes lost to a page held (<see cref="TestPageHold"/>) in this window.</summary>
        public int TestFlushesLost { get; private set; }

        private void OnContentFlushed(JToken args)
        {
            if (TestDropFlushAnswers && Config.IsAutomationTestHost) return;
            var token = args?["token"]?.ToObject<int>() ?? 0;
            TaskCompletionSource<string> pageText = null;
            lock (pageTextWaiters) pageTextWaiters.TryGetValue(token, out pageText);
            pageText?.TrySetResult(args?["text"]?.ToString());
            TaskCompletionSource<bool> waiter = null;
            int? asked = null;
            lock (flushWaiters) { flushWaiters.TryGetValue(token, out waiter); flushLoads.TryGetValue(token, out asked); }
            var answered = args?["loadId"]?.Type == JTokenType.Integer ? args["loadId"].ToObject<int>() : (int?)null;
            // The page already on a later load: what it answered is another document's text, no flush of this one. The
            // page not yet given the load asked about (a tab just shown, its text on the way) has nothing typed in it:
            // nothing to bring in, and the text the host gave it is the document's. Refused, that closed tabs asked to
            // save documents nobody had changed and held a tab switch from a plain text (E2E OL06).
            if (waiter != null && asked != null && answered != null && answered > asked)
            {
                Log.Debug($"editor: flush {token} answered for load {answered}, asked for {asked}; not this document's text");
                waiter.TrySetResult(false);
                return;
            }
            waiter?.TrySetResult(true);
        }

        /// <summary>The newest load the page has confirmed with FileLoaded.</summary>
        public int ConfirmedLoadId { get; private set; } = -1;

        /// <summary>
        /// The editor page is being loaded again (leaving the settings page loads it again, as do a page error and a
        /// crashed web process). The load the old page confirmed is not the new page's: until the new page has asked
        /// for its settings and confirmed that load, <see cref="WaitForLoadAsync"/> waits instead of letting a read or
        /// write through to a page that is not listening yet (it then timed out after the 2 s flush).
        /// </summary>
        public void OnEditorPageNavigating()
        {
            if (ConfirmedLoadId != -1) Log.Debug($"editor: page loading again, load {ConfirmedLoadId} no longer confirmed");
            ConfirmedLoadId = -1;
            awaitingNewPage = true;
            PageGeneration++;
            // A flush sent to the page going away is never answered: say so now instead of after its timeout.
            List<TaskCompletionSource<bool>> waiting;
            lock (flushWaiters) waiting = flushWaiters.Values.ToList();
            foreach (var waiter in waiting) waiter.TrySetResult(false);
        }

        /// <summary>From the editor page starting to load again until the new page asks for its settings.</summary>
        private bool awaitingNewPage;

        // The web view's process gone (the browser's or the page's), until a new page asks for its settings.
        private bool pageProcessGone;

        /// <summary>The web view's browser or page process ended under the editor; a new one is being made.</summary>
        public void OnPageProcessGone()
        {
            pageProcessGone = true;
            Log.Debug("editor: the page's process is gone; the host's text is the document's until a new page has it");
        }

        /// <summary>
        /// No page to answer: its process gone, or a new one not asking for its settings yet. Nothing can be typed meanwhile:
        /// the host's text is the latest there is, but for what was typed in the instant before a process ended.
        /// </summary>
        public bool PageAway => pageProcessGone || awaitingNewPage;

        /// <summary>Advances every time the editor page starts loading again.</summary>
        public int PageGeneration { get; private set; }

        /// <summary>
        /// The page has taken in the current load and handed over its latest text. When the page loads again while
        /// this waits (leaving the settings page), it starts over once with the new page instead of failing.
        /// </summary>
        public async Task<bool> SyncWithPageAsync(int loadTimeoutMs, int flushTimeoutMs)
        {
            for (var attempt = 0; attempt < 2; attempt++)
            {
                var generation = PageGeneration;
                if (await WaitForLoadAsync(loadTimeoutMs) && await FlushContentAsync(flushTimeoutMs)) return true;
                if (PageGeneration == generation) return false;
            }
            return false;
        }

        /// <summary>
        /// Waits until the page has taken in the current load (its FileLoaded arrived). An automation edit sent before
        /// that races the load: the page may still show the previous text, or apply the edit and then the load.
        /// </summary>
        public async Task<bool> WaitForLoadAsync(int timeoutMs)
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            while (ConfirmedLoadId != LoadId)
            {
                if (MarkdownEditor == null || clock.ElapsedMilliseconds > timeoutMs) return false;
                await Task.Delay(25);
            }
            return true;
        }

        // Automation writes (docs/automation-api-spec.md, section 2.2; Services/AutomationDocuments.cs). The page applies
        // an edit and answers DocumentEditApplied; a failed edit is undone by reloading the text held before it.
        private readonly Dictionary<string, (int loadId, TaskCompletionSource<JToken> waiter)> editWaiters = new();
        private readonly Dictionary<int, TaskCompletionSource<string>> reloadWaiters = new();

        /// <summary>Hands an automation edit to the page and waits for its reply; null when it did not answer in time.</summary>
        public async Task<JToken> ApplyDocumentEditAsync(string operationId, long targetRevision, string baseContentHash, string text, bool scrollToChange, int timeoutMs, Typedown.Automation.EditSource source = null)
        {
            if (MarkdownEditor == null) return null;
            var waiter = new TaskCompletionSource<JToken>(TaskCreationOptions.RunContinuationsAsynchronously);
            editWaiters[operationId] = (LoadId, waiter);
            try
            {
                // Who it is from, for review mode's revisions (services/reviewSession.ts).
                var from = source == null ? null : new { name = source.Name, session = source.SessionId };
                MarkdownEditor.PostMessage("ApplyDocumentEdit", new { operationId, targetRevision, baseContentHash, text, scrollToChange, loadId = LoadId, source = from });
                var finished = await Task.WhenAny(waiter.Task, Task.Delay(timeoutMs));
                return finished == waiter.Task ? waiter.Task.Result : null; // ui-wait-ok: the page has answered (awaited WhenAny)
            }
            finally
            {
                editWaiters.Remove(operationId);
            }
        }

        private void OnDocumentEditApplied(JToken arg)
        {
            var operationId = arg?["operationId"]?.ToString();
            Log.Debug($"automation: page reply {operationId} {arg?["outcome"]} {arg?["reason"]} loadId={arg?["loadId"]} current={LoadId}");
            if (operationId == null || !editWaiters.TryGetValue(operationId, out var entry)) return;
            // A reply from another load is about another document's text: the edit's outcome is unknown.
            var id = arg["loadId"];
            var sameLoad = id != null && id.Type == JTokenType.Integer && id.Value<int>() == entry.loadId && entry.loadId == LoadId;
            entry.waiter.TrySetResult(sameLoad ? arg : new JObject { ["operationId"] = operationId, ["outcome"] = "failed", ["reason"] = "superseded" });
        }

        private int normalizationToken;
        private readonly Dictionary<int, TaskCompletionSource<JToken>> normalizationWaiters = new();

        /// <summary>
        /// Asks the page what the first visual edit would do to the text it shows (automation document.get); null when
        /// it did not answer in time or answered for another load.
        /// </summary>
        public async Task<JToken> QueryNormalizationAsync(int timeoutMs)
        {
            if (MarkdownEditor == null || !FileLoaded) return null;
            var token = ++normalizationToken;
            var loadId = LoadId;
            var waiter = new TaskCompletionSource<JToken>(TaskCreationOptions.RunContinuationsAsynchronously);
            normalizationWaiters[token] = waiter;
            try
            {
                MarkdownEditor.PostMessage("QueryNormalization", new { token });
                var finished = await Task.WhenAny(waiter.Task, Task.Delay(timeoutMs));
                if (finished != waiter.Task) return null;
                var reply = waiter.Task.Result; // ui-wait-ok: the page has answered (awaited WhenAny)
                var id = reply?["loadId"];
                return id != null && id.Type == JTokenType.Integer && id.Value<int>() == loadId && loadId == LoadId ? reply : null;
            }
            finally
            {
                normalizationWaiters.Remove(token);
            }
        }

        private readonly Dictionary<int, TaskCompletionSource<JToken>> styleWaiters = new();

        /// <summary>
        /// A heading of the outline as a link to it, copied: "[text](#anchor)", the anchor the export and a click on a
        /// link use (the page's own, asked for). False when the page did not answer or the heading is not its.
        /// </summary>
        public async Task<bool> CopyHeadingLinkAsync(TocItem item)
        {
            var flat = ContentState?.Toc;
            var index = item == null || flat == null ? -1 : flat.FindIndex(t => ReferenceEquals(t, item) || t.Slug == item.Slug);
            var (_, headings) = await QueryNotDrawnAsync();
            if (index < 0 || headings == null || index >= headings.Count) return false;
            var (anchor, text) = headings[index];
            Clipboard?.SetText($"[{text}](#{anchor})");
            return true;
        }

        /// <summary>
        /// The formulas and diagrams the page could not draw (or PlantUML switched off): each one's kind and the first line
        /// of its source; and the headings' anchors and texts, null when the page does not answer in time.
        /// </summary>
        public async Task<(List<(string Kind, string Source)> NotDrawn, List<(string Slug, string Text)> Headings)> QueryNotDrawnAsync(int timeoutMs = 2000)
        {
            var found = new List<(string, string)>();
            if (MarkdownEditor == null) return (found, null);
            var token = ++normalizationToken;
            var waiter = new TaskCompletionSource<JToken>(TaskCreationOptions.RunContinuationsAsynchronously);
            styleWaiters[token] = waiter;
            try
            {
                MarkdownEditor.PostMessage("QueryNotDrawn", new { token });
                if (await Task.WhenAny(waiter.Task, Task.Delay(timeoutMs)) != waiter.Task) return (found, null);
                foreach (var item in waiter.Task.Result?["found"] as JArray ?? new JArray()) // ui-wait-ok: the page has answered (awaited WhenAny)
                    found.Add(((string)item["kind"] ?? "", (string)item["source"] ?? ""));
                var headings = (waiter.Task.Result?["headings"] as JArray)?.Select(h => ((string)h["slug"] ?? "", (string)h["text"] ?? "")).ToList(); // ui-wait-ok: the page has answered (awaited WhenAny)
                return (found, headings);
            }
            finally
            {
                styleWaiters.Remove(token);
            }
        }
        private readonly Dictionary<int, TaskCompletionSource<JToken>> xhtmlWaiters = new();

        /// <summary>
        /// The document rendered as the exports render it, as the body element of an XHTML document (well-formed XML, in
        /// the XHTML namespace): for turning it into another format. Null when the page did not answer in time; an
        /// exception with the page's message when it could not render. With <paramref name="diagramsAsPictures"/> each
        /// diagram is a PNG on white (an img with a data: address) instead of an SVG; with <paramref name="mathAsTex"/> each
        /// formula is its TeX (span.math-tex, span.math-tex-display) instead of KaTeX's drawing. With a
        /// <paramref name="source"/> that text is rendered instead of the document shown, which is left as it is (nothing
        /// flushed, the tab not switched): another document rendered by this window's page.
        /// </summary>
        public async Task<string> RenderXhtmlAsync(int timeoutMs, bool diagramsAsPictures = false, bool mathAsTex = false, bool revisions = false, string source = null)
        {
            if (MarkdownEditor == null) return null;
            var token = ++normalizationToken;
            var waiter = new TaskCompletionSource<JToken>(TaskCreationOptions.RunContinuationsAsynchronously);
            xhtmlWaiters[token] = waiter;
            try
            {
                // revisions: review mode's marked as <ins> and <del> (services/reviewExport.ts), for a format that keeps them.
                MarkdownEditor.PostMessage("RenderXhtml", new { token, diagramsAsPictures, mathAsTex, revisions, source });
                if (await Task.WhenAny(waiter.Task, Task.Delay(timeoutMs)) != waiter.Task) return null;
                var reply = waiter.Task.Result; // ui-wait-ok: the page has answered (awaited WhenAny)
                if (reply?["error"] != null) throw new InvalidOperationException(reply["error"].ToString());
                return reply?["xhtml"]?.ToString();
            }
            finally
            {
                xhtmlWaiters.Remove(token);
            }
        }

        private readonly Dictionary<int, TaskCompletionSource<JToken>> pictureWaiters = new();

        /// <summary>
        /// A picture of a kind a format does not take (WebP, AVIF for Word) drawn as PNG by the page (ConvertPicture): the
        /// PNG's bytes, or null when the page could not draw it or did not answer in time.
        /// </summary>
        public async Task<byte[]> ConvertPictureAsync(byte[] bytes, string mime, int timeoutMs)
        {
            if (MarkdownEditor == null || bytes == null) return null;
            var token = ++normalizationToken;
            var waiter = new TaskCompletionSource<JToken>(TaskCreationOptions.RunContinuationsAsynchronously);
            pictureWaiters[token] = waiter;
            try
            {
                MarkdownEditor.PostMessage("ConvertPicture", new { token, data = $"data:{mime};base64,{Convert.ToBase64String(bytes)}" });
                if (await Task.WhenAny(waiter.Task, Task.Delay(timeoutMs)) != waiter.Task) return null;
                var reply = waiter.Task.Result; // ui-wait-ok: the page has answered (awaited WhenAny)
                if (reply?["error"] != null) Log.Debug($"picture: not drawn as PNG ({mime}): {reply["error"]}");
                var png = reply?["png"]?.ToString();
                return string.IsNullOrEmpty(png) ? null : Convert.FromBase64String(png);
            }
            finally
            {
                pictureWaiters.Remove(token);
            }
        }

        private async void PutInScratchpad()
        {
            // The done items in the selection left out, as View > Hide Done Items has them (ticked tasks, items struck
            // through whole): the user, 2026-12-03 - copying, cutting and the rest keep them. The scratchpad has no word of
            // its own to say it: the log does. Only done items selected: nothing put in, the scratchpad still shown (the
            // key is seen to have been taken).
            var (text, left) = await SelectionAsync(2000, skipDone: true);
            Log.Debug($"scratchpad: put in {(text == null ? "nothing (the page did not answer)" : $"{text.Length} characters")}{(left > 0 ? $", {left} done items left out" : "")}");
            if (text == null || !Settings.ScratchpadEnabled) return;
            if (string.IsNullOrWhiteSpace(text))
            {
                if (left > 0) Scratchpad.Show();
                return;
            }
            Scratchpad.Shared.Append(text);
            Scratchpad.Show();
        }

        /// <summary>
        /// The text selected, as Markdown (the visual editor's as Copy as Markdown has it, the source's as it is): empty
        /// when nothing is; null when the page did not answer in time. For the edition (a template's {{selection}}).
        /// </summary>
        public async Task<string> SelectionMarkdownAsync(int timeoutMs) => (await SelectionAsync(timeoutMs, false)).text;

        // skipDone: the visual editor leaves the done items out; `left`, how many.
        private async Task<(string text, int left)> SelectionAsync(int timeoutMs, bool skipDone)
        {
            if (MarkdownEditor == null) return (null, 0);
            var token = ++normalizationToken;
            var waiter = new TaskCompletionSource<JToken>(TaskCreationOptions.RunContinuationsAsynchronously);
            styleWaiters[token] = waiter;
            try
            {
                MarkdownEditor.PostMessage("QuerySelectionMarkdown", new { token, skipDone });
                if (await Task.WhenAny(waiter.Task, Task.Delay(timeoutMs)) != waiter.Task) return (null, 0);
                var reply = waiter.Task.Result; // ui-wait-ok: the page has answered (awaited WhenAny)
                return (reply?["text"]?.ToString() ?? "", reply?["left"]?.Value<int?>() ?? 0);
            }
            finally
            {
                styleWaiters.Remove(token);
            }
        }

        /// <summary>The page's computed font size, line height and direction (automation test host checks).</summary>
        public async Task<JToken> QueryEditorStyleAsync(int timeoutMs)
        {
            if (MarkdownEditor == null) return null;
            var token = ++normalizationToken;
            var waiter = new TaskCompletionSource<JToken>(TaskCreationOptions.RunContinuationsAsynchronously);
            styleWaiters[token] = waiter;
            try
            {
                MarkdownEditor.PostMessage("QueryEditorStyle", new { token });
                return await Task.WhenAny(waiter.Task, Task.Delay(timeoutMs)) == waiter.Task ? waiter.Task.Result : null; // ui-wait-ok: the page has answered (awaited WhenAny)
            }
            finally
            {
                styleWaiters.Remove(token);
            }
        }

        private readonly Dictionary<int, TaskCompletionSource<bool>> framesWaiters = new();

        /// <summary>
        /// True once the page has drawn two animation frames after this call (automation awaitPresentation); false when
        /// it does not answer in time.
        /// </summary>
        public async Task<bool> AwaitPageFramesAsync(int timeoutMs)
        {
            if (MarkdownEditor == null) return false;
            var token = ++normalizationToken;
            var waiter = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            framesWaiters[token] = waiter;
            try
            {
                MarkdownEditor.PostMessage("AwaitPresentation", new { token });
                return await Task.WhenAny(waiter.Task, Task.Delay(timeoutMs)) == waiter.Task;
            }
            finally
            {
                framesWaiters.Remove(token);
            }
        }

        private void OnNormalizationReport(JToken arg)
        {
            var token = arg?["token"]?.Value<int?>() ?? 0;
            if (normalizationWaiters.TryGetValue(token, out var waiter)) waiter.TrySetResult(arg);
        }

        /// <summary>
        /// Reloads the editor with the given text through the normal LoadFile flow, keeping the host's history, hashes
        /// and revision, and returns the text the page confirmed (null when it did not confirm in time).
        /// </summary>
        public async Task<string> ReloadAsync(string text, object cursor, double? scrollTop, int timeoutMs)
        {
            if (MarkdownEditor == null) return null;
            var loadId = ++LoadId;
            loadText = text;
            var waiter = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
            reloadWaiters[loadId] = waiter;
            try
            {
                // The same document again: its marks as they are now, put on the text it has now (by their text).
                MarkdownEditor.PostMessage("LoadFile", new { text, basePath = FileViewModel.ImageBasePath, path = FileViewModel.FilePath, cursor, scrollTop, loadId, review = ReviewForLoad(), marks = Marks ?? MarksForLoad() });
                var finished = await Task.WhenAny(waiter.Task, Task.Delay(timeoutMs));
                return finished == waiter.Task ? waiter.Task.Result : null; // ui-wait-ok: the page has answered (awaited WhenAny)
            }
            finally
            {
                reloadWaiters.Remove(loadId);
            }
        }

        private void CompleteReloadWaiter(JToken arg)
        {
            var id = arg?["loadId"];
            if (id == null || id.Type != JTokenType.Integer) return;
            // Only a report for the newest load gets here (IsStaleReport), the load loadText was sent with.
            if (reloadWaiters.TryGetValue(id.Value<int>(), out var waiter)) waiter.TrySetResult(KeptAsGiven(arg) ? loadText : arg["text"]?.ToString());
        }

        /// <summary>
        /// Commits text the page has confirmed for an automation edit: one undo step of its own (the reader's pending
        /// typing is closed first so the two never merge), the unsaved state and the revision.
        /// </summary>
        // The text the last automation edit left: a word count of it is the client's, not the reader's (WordCountReport.Automation).
        private string automationText;

        public void CommitAutomationText(string text)
        {
            automationText = text;
            if (!string.Equals(Markdown, text, StringComparison.Ordinal))
                ServiceProvider.GetService<TabsViewModel>()?.ActiveTab?.NoteTextChanged();
            History.CommitPending();
            Markdown = text;
            History.ContentChange(text, ContentHistory.EditKind.External);
            History.CursorChange(CurrentCursor ?? new(Focus: new(Line: 0, Ch: 0), Anchor: new(Line: 0, Ch: 0)));
            History.CommitPending();
            CurrentHash = Common.SimpleHash(text);
            Saved = FileHash == CurrentHash;
            // The count the page made of this text while it was not committed (OnStateChange): the client's, so the
            // edition's count moves on to it without it being written.
            if (heldCount is { } held)
            {
                heldCount = null;
                if (held.LoadId == LoadId && held.Characters <= text.Length)
                    EditionHooks.ReportWordCount(new WordCountReport
                    {
                        Editor = this, LoadId = LoadId, Words = held.Words, Characters = held.Characters,
                        Path = AppViewModel?.FileViewModel?.FilePath, Automation = true,
                    });
            }
        }

        // A count of an automation edit's text that came before the host committed it (OnStateChange).
        private (int LoadId, int Words, int Characters)? heldCount;

        public void Undo()
        {
            var state = History.Undo();
            if (state == null)
            {
                return;
            }
            EditionHooks.ReportActivity(ActivityKind.Undone, AppViewModel);
            // The reader's own: a text an automation client wrote, come back by an undo, is not its edit again - the
            // undo was taken for one and not counted as writing (ST01, hp job 257).
            automationText = null;
            OnMarkdownChange(state.Text);
            contentUpdating = true;
            MarkdownEditor?.PostMessage("SetMarkdown", new
            {
                text = state.Text,
                cursor = state.Cursor,
                basePath = FileViewModel.ImageBasePath,
                loadId = NextHistoryLoadId(state.Text),
            });
        }

        public void Redo()
        {
            var state = History.Redo();
            if (state == null)
            {
                return;
            }
            EditionHooks.ReportActivity(ActivityKind.Redone, AppViewModel);
            automationText = null;
            OnMarkdownChange(state.Text);
            contentUpdating = true;
            // The document's folder too, as Undo sends it: without it the page lost its folder, and every relative picture
            // stopped loading after a redo.
            MarkdownEditor?.PostMessage("SetMarkdown", new
            {
                text = state.Text,
                cursor = state.Cursor,
                basePath = FileViewModel.ImageBasePath,
                loadId = NextHistoryLoadId(state.Text),
            });
        }

        /// <summary>
        /// Undo and redo put text into the page under a new load id: a report the page made before (still on its way)
        /// then carries the old id and is dropped, instead of writing the text just undone back over the history.
        /// SetMarkdown has no FileLoaded handshake, so the new id counts as confirmed at once.
        /// </summary>
        private int NextHistoryLoadId(string text)
        {
            // A load still on its way in the page is answered under this id, with this text (see loadText).
            loadText = text;
            ConfirmedLoadId = ++LoadId;
            return LoadId;
        }

        public void Cut(string type)
        {
            MarkdownEditor?.PostMessage("Cut", new { type });
        }

        public async void Paste(string type)
        {
            // The document pasted into (Services.DocumentOperation): a picture copied or uploaded first went into whatever
            // document was shown by then.
            var op = DocumentOperation.Of(ServiceProvider.GetService<TabsViewModel>());
            try
            {
                if (Clipboard.ContainsText(TextDataFormat.UnicodeText) || Clipboard.ContainsText(TextDataFormat.Html))
                {
                    var text = await Clipboard.GetTextAsync(TextDataFormat.UnicodeText);
                    var html = await Clipboard.GetTextAsync(TextDataFormat.Html);
                    // Our own copy comes back as the Markdown it was copied as (see OnSetClipboard).
                    if (lastCopiedText != null && text?.Replace("\r\n", "\n") == lastCopiedText.Replace("\r\n", "\n")) html = "";
                    if (Common.MatchHtmlImg(html) is HtmlImgTag img)
                    {
                        if (UriHelper.IsWebUrl(img.Src))
                        {
                            img.Src = await ServiceProvider.GetService<ImageAction>().DoWebFileAction(img.Src);
                        }
                        // A file the clipboard names is copied, uploaded or embedded only when it is a picture (audit
                        // 2026-12-23 M4); any other address goes in as it is, nothing read.
                        else if (UriHelper.TryGetLocalPath(img.Src, out _) && ServiceProvider.GetService<ImageAction>().MayActOn(img.Src))
                        {
                            img.Src = await ServiceProvider.GetService<ImageAction>().DoLocalFileAction(img.Src);
                            img.Src = img.Src.Replace('\\', '/');
                        }
                        if (!op.Shown) { Log.Debug("paste: another document was shown while the picture was made ready; not inserted"); return; }
                        MarkdownEditor?.PostMessage("InsertImage", img);
                        return;
                    }
                    await PasteTextAsync(type, text, html);
                }
                else if (await Clipboard.GetFileDropListAsync() is StringCollection files && files.Count > 0)
                {
                    await InsertLocalImagesAsync(files.Cast<string>().Where(FileTypeHelper.IsImageFile).ToList());
                }
                else if (await Clipboard.GetImageAsync() is IClipboardImage image)
                {

                    var src = await ServiceProvider.GetService<ImageAction>().DoClipboardAction(image);
                    src = src.Replace('\\', '/');
                    if (!op.Shown) { Log.Debug("paste: another document was shown while the picture was made ready; not inserted"); return; }
                    MarkdownEditor?.PostMessage("InsertImage", new HtmlImgTag(src));
                    EditionHooks.ReportActivity(ActivityKind.Pasted, AppViewModel);

                }
            }
            catch (Exception ex)
            {
                await AppContentDialog.Create(Locale.GetString("Error"), ex.Message, Locale.GetDialogString("Ok")).ShowAsync(AppViewModel.XamlRoot);
            }
        }

        /// <summary>
        /// Text or HTML pasted (the page turns HTML into Markdown). With Settings > Image > Insert web image copying or
        /// uploading, the pictures of pasted HTML go the same way afterwards: the text is in at once, the pictures are
        /// fetched, and their addresses in the document replaced in one edit on the latest text (typing meanwhile is kept);
        /// one that fails keeps its web address, all failures said in one dialog. (Only a lone picture was handled; the
        /// pictures of a pasted web page stayed on the web.)
        /// </summary>
        public async Task PasteTextAsync(string type, string text, string html)
        {
            var tab = ServiceProvider.GetService<TabsViewModel>()?.ActiveTab;
            // The document pasted into (Services.DocumentOperation): its pictures' addresses are looked for in its text and
            // written back into it, not into a document its tab was given meanwhile.
            var op = DocumentOperation.Of(ServiceProvider.GetService<TabsViewModel>(), tab);
            // New from Clipboard's paste ("newDocument"): a normal paste, into the new document even in reading mode, which
            // takes no other paste - the new tab stayed empty there (the user, 2026-11-14).
            var intoNew = type == "newDocument";
            if (intoNew) type = "normal";
            MarkdownEditor?.PostMessage("Paste", new { type, text, html, intoNew });
            EditionHooks.ReportActivity(ActivityKind.Pasted, AppViewModel);
            if (type == "pasteAsPlainText" || string.IsNullOrEmpty(html)) return;
            if (Settings.InsertWebImageAction is not (Enums.InsertImageAction.CopyToPath or Enums.InsertImageAction.Upload or Enums.InsertImageAction.Base64)) return;
            var addresses = WebImageAddresses(html);
            if (addresses.Count == 0 || tab == null) return;
            // The page has the text once it has answered a flush.
            await Task.Delay(300);
            await FlushContentAsync(2000);
            // The text read below is the editor's: another document shown by now has the pictures' addresses nowhere.
            if (!op.Shown)
            {
                Log.Debug("paste: another document was shown before the pasted text was read back; its web pictures left as they are");
                return;
            }
            var inDocument = MarkdownImages.Find(Markdown ?? "").Select(r => r.Address).ToHashSet();
            var wanted = addresses.Where(inDocument.Contains).ToList();
            if (wanted.Count < addresses.Count)
                Log.Debug($"paste: {addresses.Count - wanted.Count} of the HTML's {addresses.Count} picture address(es) are not in the document (first: {LogText.Address(addresses.FirstOrDefault(a => !inDocument.Contains(a)))})");
            var action = ServiceProvider.GetService<ImageAction>();
            var page = PageAddress(html);
            Log.Debug($"paste: {wanted.Count} web picture(s) to fetch; the page they came from: {(page?.Host ?? "not in the clipboard")}");
            var replacements = new System.Collections.Concurrent.ConcurrentDictionary<string, string>();
            var failures = new System.Collections.Concurrent.ConcurrentBag<string>();
            // A few at a time: one after another, a page of pictures kept its web addresses for many seconds.
            using (var gate = new System.Threading.SemaphoreSlim(4))
            {
                await Task.WhenAll(wanted.Select(async address =>
                {
                    await gate.WaitAsync();
                    try
                    {
                        var local = await action.ProcessWebImageAsync(address, page);
                        if (!string.IsNullOrEmpty(local) && local != address) replacements[address] = local;
                    }
                    catch (Exception ex)
                    {
                        failures.Add($"{address}: {ex.Message}");
                    }
                    finally
                    {
                        gate.Release();
                    }
                }));
            }
            Log.Debug($"paste: {addresses.Count} web picture(s) in the HTML, {replacements.Count} fetched, {failures.Count} failed");
            if (replacements.Count > 0)
            {
                for (var attempt = 1; ; attempt++)
                {
                    try
                    {
                        if (!op.SameDocument)
                        {
                            Log.Debug("paste: the document pasted into was closed or replaced while its pictures were fetched; not written");
                            break;
                        }
                        var changed = false;
                        await DocumentEdits.Coordinator.EditAsync(new AutomationDocument(AppViewModel, tab), new Typedown.Automation.EditRequest
                        {
                            BaseRevision = tab.Revision,
                            Edit = current =>
                            {
                                var next = MarkdownImages.Replace(current, replacements);
                                changed = next != current;
                                return next;
                            },
                            AllowUnknown = true,
                        }, System.Threading.CancellationToken.None);
                        // Once the pictures were fetched but the document kept their web addresses, and nothing said why.
                        Log.Debug(changed ? $"paste: {replacements.Count} picture address(es) replaced" : "paste: the pictures' web addresses were no longer in the document; nothing replaced");
                        break;
                    }
                    catch (Typedown.Automation.AutomationException ex) when (ex.Kind == Typedown.Automation.AutomationErrorKind.revision_conflict && attempt < 3)
                    {
                        await Task.Delay(200);
                    }
                    catch (Exception ex)
                    {
                        Log.Debug($"paste: the pictures' new addresses were not written: {ex.Message}");
                        foreach (var a in replacements.Keys) failures.Add($"{a}: {ex.Message}");
                        break;
                    }
                }
            }
            if (failures.Count > 0)
                await AppContentDialog.Create(Locale.GetString("Error"), string.Join("\n", failures.Take(10)) + (failures.Count > 10 ? $"\n… +{failures.Count - 10}" : ""), Locale.GetString("Ok")).ShowAsync(AppViewModel.XamlRoot);
        }

        /// <summary>
        /// The web addresses of the pictures in pasted HTML: their src, or where a page that loads pictures late keeps the
        /// real one (data-original, data-src..., srcset); relative ones made absolute with the page's own address (the
        /// clipboard's SourceURL). Pictures already written into the HTML (data:) are not on the web.
        /// </summary>
        /// <summary>The address of the page the HTML was copied from (the clipboard's SourceURL), or null.</summary>
        internal static Uri PageAddress(string html)
        {
            var source = System.Text.RegularExpressions.Regex.Match(html ?? "", @"^SourceURL:(\S+)", System.Text.RegularExpressions.RegexOptions.Multiline);
            return source.Success && Uri.TryCreate(source.Groups[1].Value, UriKind.Absolute, out var page) ? page : null;
        }

        internal static List<string> WebImageAddresses(string html)
        {
            var source = System.Text.RegularExpressions.Regex.Match(html, @"^SourceURL:(\S+)", System.Text.RegularExpressions.RegexOptions.Multiline);
            Uri.TryCreate(source.Success ? source.Groups[1].Value : "", UriKind.Absolute, out var baseUri);
            var found = new List<string>();
            foreach (System.Text.RegularExpressions.Match img in System.Text.RegularExpressions.Regex.Matches(html, @"<img\b[^>]*>", System.Text.RegularExpressions.RegexOptions.IgnoreCase))
            {
                foreach (System.Text.RegularExpressions.Match attr in System.Text.RegularExpressions.Regex.Matches(img.Value,
                    @"\b(src|data-original|data-actualsrc|data-src|data-lazy-src|data-original-src|srcset|data-srcset)\s*=\s*(""([^""]*)""|'([^']*)')", System.Text.RegularExpressions.RegexOptions.IgnoreCase))
                {
                    var value = System.Net.WebUtility.HtmlDecode(attr.Groups[3].Success ? attr.Groups[3].Value : attr.Groups[4].Value);
                    var candidates = attr.Groups[1].Value.EndsWith("srcset", StringComparison.OrdinalIgnoreCase)
                        ? value.Split(',').Select(s => s.Trim().Split(' ')[0])
                        : new[] { value };
                    foreach (var candidate in candidates.Where(c => c.Length > 0 && !c.StartsWith("data:", StringComparison.OrdinalIgnoreCase)))
                    {
                        // As written and as made absolute: the page writes the address it read, and resolves a
                        // relative one as a browser does.
                        var given = Uri.TryCreate(candidate, UriKind.Absolute, out var absolute);
                        if (!given && !(baseUri != null && Uri.TryCreate(baseUri, candidate, out absolute))) continue;
                        if (absolute.Scheme != Uri.UriSchemeHttp && absolute.Scheme != Uri.UriSchemeHttps) continue;
                        if (given) found.Add(candidate);
                        found.Add(absolute.AbsoluteUri);
                    }
                }
            }
            return found.Distinct().Take(50).ToList();
        }

        /// <summary>
        /// Image files from a drop, a paste or a pick, in their order: each one goes through Settings > Image > Insert
        /// local image (kept, copied to a folder or uploaded), then all of them are inserted together - one at the
        /// cursor, several each in a paragraph of its own (one undo step).
        /// </summary>
        public async Task InsertLocalImagesAsync(IReadOnlyList<string> files)
        {
            if (files == null || files.Count == 0) return;
            // The document they were dropped or pasted into: a copy or an upload takes time, and another document shown
            // meanwhile got them at its cursor (the audit's A05). The files copied stay where they went.
            // Held by the document's identity (Services.DocumentOperation), not the editor's load number: an undo or a
            // redo loads the same document again, and dropped the pictures; the load number is kept for a window with no
            // tabs.
            var load = LoadId;
            var op = DocumentOperation.Of(ServiceProvider.GetService<TabsViewModel>());
            var images = new List<HtmlImgTag>();
            foreach (var file in files)
                images.Add(await LocalImageAsync(file));
            if (!op.Shown || (op.Tab == null && LoadId != load))
            {
                Log.Debug($"insert images: another document was shown while {images.Count} were made ready; not inserted");
                return;
            }
            if (images.Count == 1)
                MarkdownEditor?.PostMessage("InsertImage", images[0]);
            else
                MarkdownEditor?.PostMessage("InsertImages", images);
        }

        /// <summary>One image file after Settings > Image > Insert local image, with its name as the alt text.</summary>
        public async Task<HtmlImgTag> LocalImageAsync(string file)
        {
            var src = await ServiceProvider.GetService<ImageAction>().DoLocalFileAction(file);
            return new HtmlImgTag(src: src.Replace('\\', '/'), alt: Path.GetFileNameWithoutExtension(file));
        }

        public void Copy(string type)
        {
            MarkdownEditor?.PostMessage("Copy", new { type });
        }

        // The page sets one copy as two calls, the HTML and then the text. Each call used to replace the whole clipboard,
        // so the text took the HTML away: Copy was the same as Copy as Markdown, and Word got the Markdown source. The
        // HTML is kept until the text that follows it, and both go on the clipboard together.
        private string pendingCopyHtml;
        private DateTime pendingCopyHtmlAt;
        // What the app last put on the clipboard as text: pasted back into any of its windows, the copy is that text (the
        // Markdown) as it always was, not its HTML turned back into Markdown.
        private static string lastCopiedText;

        /// <summary>
        /// A figure's copy button (the page's ContentState.copyBlock: a diagram's, a display formula's, a table's) or the
        /// menu's Copy table: the block's Markdown as text and, for the programs that take more, its picture - a PNG in
        /// base64, none for a diagram or formula that could not be drawn - or a table's HTML, as one clipboard item.
        /// True once written.
        /// </summary>
        public async Task<bool> OnCopyBlock(JToken arg)
        {
            var text = arg?["text"]?.ToString() ?? "";
            var base64 = arg?["png"]?.Type == JTokenType.String ? arg["png"].ToString() : null;
            var html = arg?["html"]?.Type == JTokenType.String ? arg["html"].ToString() : null;
            var mathml = arg?["mathml"]?.Type == JTokenType.String ? arg["mathml"].ToString() : null;
            try
            {
                var png = string.IsNullOrEmpty(base64) ? null : Convert.FromBase64String(base64);
                // A table: CF_HTML (Word and Excel paste it as a table) and the text. A picture: a bitmap, RTF with the
                // picture and the text (SetTextAndPngAsync), and a formula's MathML for Word's equations.
                if (png == null && !string.IsNullOrEmpty(html)) Clipboard.SetTextAndHtml(text, html);
                else await Clipboard.SetTextAndPngAsync(text, png, png != null ? mathml : null);
                // Pasted back into the app it is the Markdown, as any copy of ours is (Paste).
                lastCopiedText = text;
                pendingCopyHtml = null;
                Log.Debug($"copy block: {text.Length} characters of text, {(png != null ? $"a {png.Length}-byte picture{(string.IsNullOrEmpty(mathml) ? "" : $", {mathml.Length} characters of MathML")}" : !string.IsNullOrEmpty(html) ? $"{html.Length} characters of HTML" : "nothing else")}");
                return true;
            }
            catch (Exception ex)
            {
                // The clipboard held by another program (OpenClipboard fails, 0x800401D0): Clipboard itself tries the write
                // again for a few seconds and says so in the log; a copy that cannot be made is no error dialog over the
                // document the reader is writing (the user, 2026-11-22). Anything else is a fault of the copy, logged too.
                Log.Debug($"copy block: the clipboard could not be written: {ex.GetType().Name} {ex.Message}");
                return false;
            }
        }

        /// <summary>The menu's Copy table: the page copies the table right-clicked, as its copy button does (OnCopyBlock).</summary>
        public void CopyTable()
        {
            MarkdownEditor?.PostMessage("CopyTable", null);
        }

        public void OnSetClipboard(JToken arg)
        {
            try
            {
                SetClipboard(arg?["type"]?.ToString(), arg?["data"]?.ToString() ?? "");
            }
            catch (Exception ex)
            {
                // Held by another program: Clipboard keeps trying the write in the background and logs what happened; the
                // reader gets no "OpenClipboard 失败 (0x800401D0)" dialog over the document (the user, 2026-11-22).
                Log.Debug($"copy: the clipboard could not be written: {ex.GetType().Name} {ex.Message}");
            }
        }

        private void SetClipboard(string type, string data)
        {
            if (type == "text/plain")
            {
                var html = pendingCopyHtml != null && DateTime.UtcNow - pendingCopyHtmlAt < TimeSpan.FromSeconds(2) ? pendingCopyHtml : null;
                pendingCopyHtml = null;
                Clipboard.SetTextAndHtml(data, html);
                lastCopiedText = data;
            }
            else if (type == "text/html")
            {
                pendingCopyHtml = data;
                pendingCopyHtmlAt = DateTime.UtcNow;
                // HTML with no text after it still reaches the clipboard (an empty one only announces a text-only copy).
                if (!string.IsNullOrEmpty(data)) Clipboard.SetTextAndHtml(null, data);
            }
        }

        public void DeleteSelection()
        {
            MarkdownEditor?.PostMessage("DeleteSelection", null);
        }

        public void SelectAll()
        {
            MarkdownEditor?.PostMessage("SelectAll", null);
        }

        /// <summary>
        /// The page's Vim state (Settings > Editor > Vim keys): off, normal, insert, visual, replace, or reading. While
        /// it is normal, visual or reading the application leaves Vim's Ctrl keys to the page (Utilities/VimKeys).
        /// </summary>
        public string VimState { get; private set; } = "off";

        // :w, :q, :wq/:x in source mode; / and n/N in reading mode.
        private async void OnVimCommand(string command)
        {
            try
            {
                var app = ServiceProvider.GetService<AppViewModel>();
                switch (command)
                {
                    case "write":
                        app.FileViewModel.SaveCommand.Execute(Unit.Default);
                        break;
                    case "quit":
                        app.TabsViewModel.CloseActiveTabCommand.Execute(Unit.Default);
                        break;
                    case "writeQuit":
                        if (await app.FileViewModel.SaveAsync())
                            app.TabsViewModel.CloseActiveTabCommand.Execute(Unit.Default);
                        break;
                    case "find":
                        app.FloatViewModel.SearchCommand.Execute(FloatViewModel.FindReplaceDialogState.Search);
                        break;
                    case "findNext":
                        Find("next");
                        break;
                    case "findPrevious":
                        Find("prev");
                        break;
                }
            }
            catch (Exception ex)
            {
                Log.Debug($"vim: {command} failed: {ex}");
            }
        }

        public void Find(string action)
        {
            var appViewModel = ServiceProvider.GetService<AppViewModel>();
            if (appViewModel.FloatViewModel.FindReplaceDialogOpen == 0)
            {
                appViewModel.FloatViewModel.FindReplaceDialogOpen = FloatViewModel.FindReplaceDialogState.Search;
                appViewModel.EditorViewModel.OnSearch();
            }
            else
            {
                Log.Debug($"search: find {action} posted");
                MarkdownEditor?.PostMessage("Find", new { action });
            }
        }

        /// <summary>
        /// An entry of the results list chosen (a click, Enter): the page puts that match in the window and selects it, and
        /// reports it as the match chosen (the bar's "n of m" follows).
        /// </summary>
        public void ActivateFindResult(FindResultEntry entry)
        {
            if (entry == null) return;
            Log.Debug($"search: result {entry.Index + 1} of {FindResults.Total} chosen (list {FindResults.Version})");
            MarkdownEditor?.PostMessage("FindActivate", new { index = entry.Index, version = FindResults.Version });
        }

        public void SearchValueChanged()
        {
            var floatViewModel = ServiceProvider.GetService<FloatViewModel>();
            if (floatViewModel.FindReplaceDialogOpen > 0)
                OnSearch();
        }

        public void SavedOrAutoSavedSuccChanged()
        {
            try
            {
                var fileViewModel = ServiceProvider.GetService<FileViewModel>();
                DisplaySaved = Saved || (Settings.AutoSave && fileViewModel.FilePath != null && AutoSavedSucc);
                if (Saved)
                    AutoBackup.DeleteBackup(fileViewModel.FilePath, ServiceProvider.GetService<TabsViewModel>()?.ActiveTab?.DocumentId);
            }
            catch
            {
                // Ignore
            }
        }

        public void Settings_AutoSaveChanged(bool autoSave)
        {
            DisplaySaved = Saved || autoSave;
        }

        public void JumpBySlug(string slug)
        {
            MarkdownEditor?.PostMessage("ScrollTo", new { slug });
        }

        private readonly System.Threading.SynchronizationContext windowContext;

        private void OnEditionCssChanged()
        {
            void Apply() => MarkdownEditor?.PostMessage("SettingsChanged", new Dictionary<string, object>() { { "editionCss", EditionHooks.EditorCss } });
            if (windowContext == null || windowContext == System.Threading.SynchronizationContext.Current) Apply();
            else windowContext.Post(_ => Apply(), null);
        }

        public void Dispose()
        {
            EditionHooks.EditorCssChanged -= OnEditionCssChanged;
            disposables.Dispose();
        }
    }
}
