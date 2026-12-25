using Microsoft.Extensions.DependencyInjection;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Reactive;
using System.Reactive.Disposables;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using Typedown.Core.Controls;
using Typedown.Core.Enums;
using Typedown.Core.Interfaces;
using Typedown.Core.Services;
using Typedown.Core.Utilities;
using Microsoft.UI.Xaml.Controls;

namespace Typedown.Core.ViewModels
{
    public sealed partial class SettingsViewModel : INotifyPropertyChanged, IDisposable
    {
        public PInvoke.WINDOWPLACEMENT? StartupPlacement { get => GetSettingValue<PInvoke.WINDOWPLACEMENT?>(null); set => SetSettingValue(value); }
        public bool SidePaneOpen { get => GetSettingValue(false); set => SetSettingValue(value); }
        public double SidePaneWidth { get => GetSettingValue(300d); set => SetSettingValue(value); }
        /// <summary>The side pane (files, outline) on the right of the document instead of the left.</summary>
        public bool SidePaneOnRight { get => GetSettingValue(false); set => SetSettingValue(value); }
        public bool StatusBarOpen { get => GetSettingValue(true); set => SetSettingValue(value); }
        /// <summary>The status bar's items the reader turned off (its context menu), comma-separated: modes, heading, format, save, count.</summary>
        public string StatusBarHiddenItems { get => GetSettingValue("format"); set => SetSettingValue(value); }
        public double FindReplaceDialogWidth { get => GetSettingValue(600d); set => SetSettingValue(value); }
        /// <summary>
        /// Source mode shows the raw Markdown, reading mode shows only the rendered document: the two contradict
        /// each other, so turning one on turns the other off (see also <see cref="ReadOnly"/>).
        /// </summary>
        // Whether the page shows the source editor: the reader's choice (SourceCodeSetting), or a plain text file shown,
        // which is never in the visual editor - the host's menus, paste and selection follow this.
        [PropertyChanged.DoNotNotify]
        public bool SourceCode { get => !ViewHeld && !ReadingHeld && (PlainTextShown || GetSettingValue(false)); set => SourceCodeSetting = value; }

        /// <summary>
        /// The reader's mode, visual or source, as stored: what the mode switches show and set (the View menu, the status
        /// bar, Ctrl+/). A plain text file follows it too, in its own way (<see cref="PlainTextProse"/>). Stored as
        /// SourceCode, the one setting (settings-map.json knows it by that name).
        /// </summary>
        [PropertyChanged.DoNotNotify]
        public bool SourceCodeSetting
        {
            get { return GetSettingValue(false, nameof(SourceCode)); }
            set
            {
                // A read-only view shown (ViewHeld): the mode stays reading there, and the reader's own is left as it was.
                if (ViewHeld)
                {
                    ModeRefused(nameof(SourceCode));
                    return;
                }
                var before = (SourceCodeSetting, SourceCode, PlainTextProse);
                SetSettingValue(value, nameof(SourceCode));
                if (value && ReadOnly) ReadOnly = false;
                NotifyModes(before);
            }
        }

        private bool plainTextShown;

        /// <summary>
        /// The document shown is a plain text file (.txt, .text, .log): no Markdown in it is parsed or drawn (a reader's
        /// request, 2026-11-02). It is shown in the source editor with no Markdown highlighting - laid out as prose in
        /// visual mode (<see cref="PlainTextProse"/>), as code in source mode - and the visual editor never takes its
        /// text in, so a save writes it back as it was. Not a setting: this window's, never stored.
        /// </summary>
        [PropertyChanged.DoNotNotify]
        public bool PlainTextShown
        {
            get => plainTextShown;
            set
            {
                if (plainTextShown == value) return;
                var before = (SourceCodeSetting, SourceCode, PlainTextProse);
                plainTextShown = value;
                Notify(nameof(PlainTextShown), value);
                NotifyModes(before);
            }
        }

        /// <summary>A plain text file in visual mode: its text laid out as prose (the text's font, no line numbers), still not parsed.</summary>
        public bool PlainTextProse => PlainTextShown && !SourceCodeSetting;

        private void NotifyModes((bool Setting, bool Source, bool Prose) before)
        {
            if (SourceCodeSetting != before.Setting) Notify(nameof(SourceCodeSetting), SourceCodeSetting);
            if (SourceCode != before.Source) Notify(nameof(SourceCode), SourceCode);
            if (PlainTextProse != before.Prose) Notify(nameof(PlainTextProse), PlainTextProse);
        }
        public bool Typewriter { get => GetSettingValue(false); set => SetSettingValue(value); }
        public bool FocusMode { get => GetSettingValue(false); set => SetSettingValue(value); }
        public bool SearchIsCaseSensitive { get => GetSettingValue(false); set => SetSettingValue(value); }
        public bool SearchIsRegexp { get => GetSettingValue(false); set => SetSettingValue(value); }
        public bool SearchIsWholeWord { get => GetSettingValue(false); set => SetSettingValue(value); }
        /// <summary>The side pane's block last asked for (0 files, 1 outline); both are shown, one above the other.</summary>
        public int SidePaneIndex { get => GetSettingValue(0); set => SetSettingValue(value); }
        /// <summary>The side pane shows files above and the outline below, both at once (#46), instead of two tabs. Off unless chosen.</summary>
        public bool SidePaneStacked { get => GetSettingValue(false); set => SetSettingValue(value); }
        /// <summary>The share of the side pane's height the files block has, when both blocks are open.</summary>
        public double SidePaneSplit { get => GetSettingValue(0.5d); set => SetSettingValue(value); }
        public bool SidePaneFilesCollapsed { get => GetSettingValue(false); set => SetSettingValue(value); }
        public bool SidePaneOutlineCollapsed { get => GetSettingValue(false); set => SetSettingValue(value); }
        public double FontSize { get => GetSettingValue(16d); set => SetSettingValue(value); }

        /// <summary>The font size the editor's zoom is 100% at.</summary>
        public const double DefaultFontSize = 16;

        /// <summary>
        /// The editor's zoom - its font size - times a factor, in steps of a tenth, within 8 to 48: one rule for View > Zoom,
        /// Ctrl+wheel and the status bar's buttons (each had its own copy).
        /// </summary>
        public void ZoomBy(double factor) => FontSize = Math.Max(8, Math.Min(48, Math.Round(FontSize * factor, 1)));

        public void ResetZoom() => FontSize = DefaultFontSize;

        /// <summary>The zoom as a percent of the default font size ("100%").</summary>
        public static int ZoomPercent(double fontSize) => (int)Math.Round(fontSize / DefaultFontSize * 100);
        public double LineHeight { get => GetSettingValue(1.6d); set => SetSettingValue(value); }
        public bool AutoPairBracket { get => GetSettingValue(true); set => SetSettingValue(value); }
        public bool AutoPairQuote { get => GetSettingValue(true); set => SetSettingValue(value); }
        public bool TrimUnnecessaryCodeBlockEmptyLines { get => GetSettingValue(false); set => SetSettingValue(value); }
        /// <summary>
        /// New list items written loose, a blank line between them (and drawn further apart). Off by default since
        /// 2026-11-01: a new list came out with a blank line between every item, which readers took for a fault (the
        /// Shazao forum, #36). A list in the file keeps what it is either way.
        /// </summary>
        public bool PreferLooseListItem { get => GetSettingValue(false); set => SetSettingValue(value); }
        /// <summary>Spaces after the list marker for nested items: "1".."4", or "dfm" (4-space indentation). Muya default is 1.</summary>
        public string ListIndentation { get => GetSettingValue("1"); set => SetSettingValue(value); }
        /// <summary>Pad table cells so columns line up in the source (upstream #24/#70 ask for a way to turn this off).</summary>
        public bool TableAlignColumns { get => GetSettingValue(true); set => SetSettingValue(value); }
        /// <summary>
        /// Tables keep column widths in their delimiter rows' dashes (Typedown.Editor services/tableWidths): drawn, dragged
        /// by a header cell's edge, written and exported. Off (the default): tables are as before.
        /// </summary>
        public bool TableColumnWidths { get => GetSettingValue(false); set => SetSettingValue(value); }
        /// <summary>
        /// Extra blank lines (shown as empty paragraphs) keep a line's height in reading mode and in HTML and PDF exports
        /// too, as they do while editing (todo S8). Display only: the file is written the same either way.
        /// </summary>
        public bool ShowBlankLines { get => GetSettingValue(false); set => SetSettingValue(value); }
        /// <summary>
        /// On: reading mode and every export (HTML, PDF, picture, Word, the phone, Copy as HTML) show a single line ending
        /// inside a paragraph as a space, as Markdown has it, and as nothing between two CJK characters. Off (the default):
        /// it stays a line break there too (a &lt;br&gt; in the exports), as the editor shows it - one switch for all, the
        /// user's decision of 2026-12-02. Editing shows the lines as they are in the file either way. Display only.
        /// Asked for by markdown-linewrap and a Store review ("wraps lines on single line breaks").
        /// </summary>
        public bool JoinSoftBreaks { get => GetSettingValue(false); set => SetSettingValue(value); }
        /// <summary>
        /// LaTeX's \( ... \) and \[ ... \] read as formulas, besides $ and $$ - in the editor and the exports - and written
        /// back as they were (the file keeps its delimiters). Off by default: \( and \[ are then escaped brackets, as in
        /// CommonMark. Asked for by the user, 2026-11-14 (formulas pasted with these delimiters showed as text).
        /// </summary>
        public bool BracketMath { get => GetSettingValue(false); set => SetSettingValue(value); }
        /// <summary>
        /// ^text^ as superscript and ~text~ as subscript (a single ~; ~~text~~ stays strikethrough), in the editor and in
        /// every export and copy - the text is not changed, only how it is shown. Off by default: a lone ~ or ^ is common in
        /// plain text (1~6, x^2 in prose), and the document reads as CommonMark has it. A Store review (todo F07).
        /// </summary>
        public bool SuperSubScript { get => GetSettingValue(false); set => SetSettingValue(value); }

        /// <summary>
        /// View > Hide done items in reading mode: list items and paragraphs struck through whole, and ticked tasks, folded
        /// away in reading mode, each run of them one line that opens it (the page's services/hideDone.ts). Only what is
        /// shown; the text, the visual editor, exports and copies are not touched. Off by default. The user, 2026-11-20 (an
        /// ordered list of many struck-through items took long scrolling).
        /// </summary>
        public bool HideDone { get => GetSettingValue(false); set => SetSettingValue(value); }

        /// <summary>
        /// A &lt;details&gt; block with its &lt;summary&gt; and the Markdown in it shown and edited as one block, opened and closed
        /// in place (Typedown issue #1). Off: as CommonMark has it, an HTML block, the Markdown after it on its own.
        /// </summary>
        public bool DetailsBlocks { get => GetSettingValue(true); set => SetSettingValue(value); }

        /// <summary>The notice that the first visual edit may rewrite part of a document (off: never shown, for every document).</summary>
        public bool WarnFirstEditRewrite { get => GetSettingValue(true); set => SetSettingValue(value); }
        /// <summary>
        /// Line numbers beside the lines of a code block in the visual editor and reading mode; its lines do not wrap then
        /// (a long one scrolls across). Display only: not in the file, not copied, not printed. Asked for in Store reviews.
        /// </summary>
        public bool CodeBlockLineNumbers { get => GetSettingValue(false); set => SetSettingValue(value); }
        /// <summary>
        /// The page scrolls on past the last line, until it is in the middle of the window, as typewriter mode does - the
        /// last line no longer sits at the window's bottom while it is written (the Shazao forum, #52). Display only.
        /// </summary>
        public bool ScrollPastEnd { get => GetSettingValue(false); set => SetSettingValue(value); }
        /// <summary>
        /// Ctrl+A in steps: the caret's paragraph first, then each block around it (a list item, its list, a quote...),
        /// then the document; in source mode the paragraph, then the document. Off: the document at once, as before
        /// (a reader's request, 2026-11-02, asked to be a setting; on by default, the reader asked the same day).
        /// </summary>
        public bool SelectAllInSteps { get => GetSettingValue(true); set => SetSettingValue(value); }
        /// <summary>The visual editor shows the Markdown marks (**, #, a link's address) everywhere, not only where the caret is.</summary>
        public bool ShowMarkdownMarks { get => GetSettingValue(false); set => SetSettingValue(value); }

        /// <summary>
        /// A long document is drawn a part at a time: where the reader left it first, the rest while the page is idle. Off,
        /// it is drawn all at once as before - for a document that looks wrong while it is coming.
        /// </summary>
        public bool ProgressiveRendering { get => GetSettingValue(true); set => SetSettingValue(value); }

        /// <summary>
        /// While a long document is drawn a part at a time, the parts not drawn yet are given the height their text lays out
        /// to (pretext, predictHeights.js) rather than one estimated from its length: the scroll bar and the outline's jumps
        /// are where they belong sooner. Experimental, off by default.
        /// </summary>
        public bool PredictHeights { get => GetSettingValue(false); set => SetSettingValue(value); }
        /// <summary>Show the paragraph type marker ("P", "H1"...) left of the active block (upstream #45).</summary>
        public bool ShowParagraphMarker { get => GetSettingValue(true); set => SetSettingValue(value); }
        /// <summary>
        /// Reading mode: only the rendered document, no caret and no edits (upstream #38). Mutually exclusive
        /// with <see cref="SourceCode"/>; focus and typewriter mode follow the caret and are ignored while it
        /// is on (the menu greys them out).
        /// </summary>
        public bool ReadOnly
        {
            get => ViewHeld || ReadingHeld || GetSettingValue(false);
            set
            {
                // A read-only view shown (ViewHeld): it is read whatever is asked, and the reader's own mode is left as it was.
                if (ViewHeld)
                {
                    ModeRefused(nameof(ReadOnly));
                    return;
                }
                // The reader leaving reading mode on a document shown read (ReadingHeld): theirs to edit after all.
                if (!value && ReadingHeld) ReadingHeld = false;
                // Leaving reading mode goes back to the mode it was entered from: source mode, which reading turned off,
                // is turned on again. Held for this run only.
                // The reader's own mode (SourceCodeSetting): a plain text file shown reads as source mode whatever it is.
                if (value && !ReadOnly) sourceCodeBeforeReading = SourceCodeSetting;
                var back = !value && ReadOnly && sourceCodeBeforeReading;
                if (!value) sourceCodeBeforeReading = false;
                SetSettingValue(value);
                if (value && SourceCodeSetting) SourceCodeSetting = false;
                if (back && !SourceCodeSetting) SourceCodeSetting = true;
            }
        }

        private bool sourceCodeBeforeReading;

        private bool readingHeld;

        /// <summary>
        /// The document shown is one the app ships to be read ("What's new", Services.WhatsNew): the window is in reading
        /// mode while it is shown, whatever the reader's mode, and back in theirs when another document is. Not a setting:
        /// this window's, never stored. Turning reading mode off (or source mode on) lets it go.
        /// </summary>
        [PropertyChanged.DoNotNotify]
        public bool ReadingHeld
        {
            get => readingHeld;
            set
            {
                if (readingHeld == value) return;
                var reading = ReadOnly;
                var modes = (SourceCodeSetting, SourceCode, PlainTextProse);
                readingHeld = value;
                if (ReadOnly != reading) Notify(nameof(ReadOnly), ReadOnly);
                NotifyModes(modes);
            }
        }
        private bool viewHeld;

        /// <summary>
        /// The tab shown is a read-only view (Models.DocumentView: a comparison of two texts): the window is in reading
        /// mode while it is shown and back in the reader's own mode when another tab is - the stored mode is never touched,
        /// and no other tab is shown read-only for it. Unlike <see cref="ReadingHeld"/>, the reader cannot let it go: the
        /// mode switches do nothing while it holds. Not a setting: this window's, never stored (TabsViewModel sets it).
        /// </summary>
        [PropertyChanged.DoNotNotify]
        public bool ViewHeld
        {
            get => viewHeld;
            set
            {
                if (viewHeld == value) return;
                var reading = ReadOnly;
                var modes = (SourceCodeSetting, SourceCode, PlainTextProse);
                viewHeld = value;
                if (ReadOnly != reading) Notify(nameof(ReadOnly), ReadOnly);
                NotifyModes(modes);
                Notify(nameof(ViewHeld), value);
            }
        }

        // A mode switch asked for while a read-only view is shown, and not made: the switches bound to the mode (the View
        // menu's and the status bar's check marks) shown as it is again, once the binding that asked is done with it.
        private void ModeRefused(string name)
        {
            Utilities.Log.Debug($"settings: {name} not changed while a read-only view is shown");
            Microsoft.UI.Dispatching.DispatcherQueue.GetForCurrentThread()?.TryEnqueue(() =>
            {
                try
                {
                    PropertyChanged?.Invoke(this, new(nameof(ReadOnly)));
                    PropertyChanged?.Invoke(this, new(nameof(SourceCode)));
                    PropertyChanged?.Invoke(this, new(nameof(SourceCodeSetting)));
                }
                catch (Exception ex)
                {
                    Utilities.Log.WriteLocal("SettingsPropertyChanged", $"{name}\n{ex}");
                }
            });
        }

        /// <summary>Outline: expand collapsed sections automatically to reveal the current heading (upstream #35).</summary>
        public bool TocAutoExpand { get => GetSettingValue(true); set => SetSettingValue(value); }
        /// <summary>Reopen documents at the last caret position (upstream #50).</summary>
        public bool RememberCursorPosition { get => GetSettingValue(true); set => SetSettingValue(value); }
        /// <summary>User CSS applied to the editor and to HTML/PDF export (upstream #30).</summary>
        public string CustomCss { get => GetSettingValue(""); set => SetSettingValue(value); }

        /// <summary>
        /// File name (without .css) of a theme in the themes folder, empty for none. The theme's CSS is applied
        /// to the editor after the built-in theme it builds on; see docs/custom-theme.md.
        /// </summary>
        public string CustomTheme { get => GetSettingValue(""); set => SetSettingValue(value); }

        /// <summary>True while a theme is being applied, so a handler can tell it from a user's own change.</summary>
        public bool ApplyingTheme { get; private set; }

        /// <summary>
        /// Picks a built-in theme: the custom theme goes with it. Themes are one choice, not two — a custom
        /// theme that stayed on while a built-in one was picked would paint over it and the two would fight.
        /// </summary>
        public void ApplyBuiltInTheme(AppTheme theme)
        {
            ApplyingTheme = true;
            try
            {
                CustomTheme = string.Empty;
                AppTheme = theme;
            }
            finally
            {
                ApplyingTheme = false;
            }
        }

        /// <summary>
        /// Picks a custom theme, which also sets the built-in theme it says it builds on: that one decides
        /// light or dark for the window and the editor, and the custom CSS is applied on top of it.
        /// </summary>
        public void ApplyCustomTheme(Utilities.CustomTheme theme)
        {
            if (theme == null) return;
            ApplyingTheme = true;
            try
            {
                AppTheme = theme.Base;
                CustomTheme = theme.Id;
            }
            finally
            {
                ApplyingTheme = false;
            }
        }

        /// <summary>
        /// The theme actually in force. A custom theme says which built-in theme it builds on, and that is what
        /// decides light or dark for the window and the editor — a dark theme picked while the app is set to
        /// light would otherwise paint dark colours over a light editor, and the two fight.
        /// </summary>
        public AppTheme EffectiveTheme => Utilities.ThemeFiles.Find(CustomTheme)?.Base ?? AppTheme;

        // Share to HedgeDoc (1.x): server, optional email login (password stored DPAPI-protected), publish read-only link
        public string HedgeDocServer { get => GetSettingValue(""); set => SetSettingValue(value); }
        public string HedgeDocEmail { get => GetSettingValue(""); set => SetSettingValue(value); }
        public string HedgeDocPassword { get => Secret.Unprotect(GetSettingValue("")); set => SetSettingValue(Secret.Protect(value)); }
        public bool HedgeDocPublishReadOnly { get => GetSettingValue(true); set => SetSettingValue(value); }
        /// <summary>Show the document tab strip even with a single tab.</summary>
        public bool AlwaysShowTabBar { get => GetSettingValue(false); set => SetSettingValue(value); }
        /// <summary>Files opened from Explorer / the command line go into a tab of the current window instead of a new window.</summary>
        public bool OpenFilesInNewTab { get => GetSettingValue(true); set => SetSettingValue(value); }
        /// <summary>The mouse wheel over the tab strip goes on from the last tab to the first and back; off, it stops at the ends.</summary>
        public bool TabWheelWraps { get => GetSettingValue(true); set => SetSettingValue(value); }
        public bool AutoPairMarkdownSyntax { get => GetSettingValue(true); set => SetSettingValue(value); }

        /// <summary>
        /// PlantUML blocks are drawn by plantuml.com from their source, so the text leaves the machine: off until the
        /// person turns it on. Off, a block shows a line saying so instead of the diagram.
        /// </summary>
        public bool RenderPlantUml { get => GetSettingValue(false); set => SetSettingValue(value); }
        /// <summary>The plantuml-server that draws PlantUML blocks; empty (or not an http(s) address): plantuml.com.</summary>
        public string PlantUmlServer { get => GetSettingValue(""); set => SetSettingValue(value ?? ""); }

        /// <summary>
        /// What draws the Mermaid fences: "pele" (the default) or "mermaid" (public/lazy-mermaid.js in the editor). Pele by
        /// default (the user, 2026-11-05): of 62 diagrams both drew every one, Pele about 1 ms each against Mermaid's 45, and
        /// a first one in 186 ms against 560; a reader who chose Mermaid keeps it.
        /// </summary>
        public string MermaidRenderer { get => GetSettingValue("pele"); set => SetSettingValue(value == "mermaid" ? "mermaid" : "pele"); }
        /// <summary>Vim in source mode, Vim-style moving around in reading mode (Utilities/VimKeys).</summary>
        public bool VimMode { get => GetSettingValue(false); set => SetSettingValue(value); }
        public string EditorAreaWidth { get => GetSettingValue("1200px"); set => SetSettingValue(value); }
        public string FontFamily { get => GetSettingValue(""); set => SetSettingValue(value); }
        public string TextDirection { get => GetSettingValue("auto"); set => SetSettingValue(value); }
        public bool AutoSave { get => GetSettingValue(false); set => SetSettingValue(value); }
        /// <summary>
        /// A window closes without asking about unsaved documents: they are kept (backed up) and come back as they were,
        /// still unsaved, the next time - with the last session's tabs.
        /// </summary>
        public bool KeepUnsavedOnClose { get => GetSettingValue(false); set => SetSettingValue(value); }
        /// <summary>The open file is watched and reloaded when another program changes it (Settings > General).</summary>
        public bool AutoReload { get => GetSettingValue(true); set => SetSettingValue(value); }

        /// <summary>
        /// Settings > General, under Auto reload: a file changed on disk is confirmed before it replaces the document - a
        /// document with nothing unsaved only (the question offers Keep or Reload); a document with changes of the reader's
        /// own is asked about whatever this says (their text would go). Off: a document with nothing unsaved is reloaded
        /// with nothing asked; one with changes is still asked unless ReloadUnsavedWithoutAsking is on. On unless turned
        /// off; settings files, the automation tests and settings-map.json keep its name.
        /// </summary>
        public bool AskBeforeReload { get => GetSettingValue(true); set => SetSettingValue(value); }

        /// <summary>
        /// Settings > General, under Auto reload: with AskBeforeReload off, a file changed on disk is loaded with no question
        /// even over changes of the reader's own - kept as a copy (Backup\Kept) and one undo step back, the document saved
        /// (the user, 2026-11-22). Off by default: turning AskBeforeReload off still asks about unsaved changes, as it
        /// always has, and no existing settings file changes what its reader chose.
        /// </summary>
        public bool ReloadUnsavedWithoutAsking { get => GetSettingValue(false); set => SetSettingValue(value); }
        public AppTheme AppTheme { get => GetSettingValue(AppTheme.Default); set => SetSettingValue(value); }
        public string Language { get => GetSettingValue("default"); set => SetSettingValue(value); }
        public int WordCountMethod { get => GetSettingValue(0); set => SetSettingValue(value); }
        public int TabSize { get => GetSettingValue(4); set => SetSettingValue(value); }
        public bool SpellcheckEnabled { get => GetSettingValue(false); set => SetSettingValue(value); }
        public string SpellcheckLang { get => GetSettingValue(""); set => SetSettingValue(value); }
        /// <summary>
        /// Settings > General > Keep running: the process stays after the last window closes, for a faster next start.
        /// Off unless chosen, in every build (the Store edition had it on by default): a closed app is gone, holds no
        /// memory and takes its Store update at once. Who set it keeps what they set.
        /// </summary>
        public bool KeepRun { get => GetSettingValue(false); set => SetSettingValue(value); }
        /// <summary>
        /// Settings > General: New from Clipboard's shortcut works in other programs too (RegisterHotKey,
        /// Services.GlobalShortcut) - the app comes to the front with the clipboard's text in a new tab. Off unless chosen:
        /// it takes the key from every other program.
        /// </summary>
        public bool GlobalNewFromClipboard { get => GetSettingValue(false); set => SetSettingValue(value); }
        /// <summary>
        /// The scratchpad (the user's 33, 2026-11-22): a small window of its own for passages kept for a while, the same in
        /// every window and tab (Services.Scratchpad). Off unless chosen: on, View > Scratchpad and its shortcut show it.
        /// </summary>
        public bool ScratchpadEnabled { get => GetSettingValue(false); set => SetSettingValue(value); }
        /// <summary>The scratchpad's window over the other windows (its own Keep on top button).</summary>
        public bool ScratchpadTopmost { get => GetSettingValue(true); set => SetSettingValue(value); }
        /// <summary>Where the scratchpad's window was, and its size (one for the app, not a window's).</summary>
        public PInvoke.WINDOWPLACEMENT? ScratchpadPlacement { get => GetSettingValue<PInvoke.WINDOWPLACEMENT?>(null); set => SetSettingValue(value); }
        /// <summary>Settings > About: the release feed looked at once a day, a newer release said in a card (Services.UpdateCheck). Off unless chosen.</summary>
        public bool CheckForUpdatesAutomatically { get => GetSettingValue(false); set => SetSettingValue(value); }
        /// <summary>When the daily check last had an answer (round-trip time), so a day passes before the next.</summary>
        public string LastUpdateCheck { get => GetSettingValue(""); set => SetSettingValue(value); }
        /// <summary>
        /// Settings > About: the first start after an update offers the "What's new" document in a card (Services.WhatsNew).
        /// On unless turned off.
        /// </summary>
        public bool ShowWhatsNew { get => GetSettingValue(true); set => SetSettingValue(value); }
        /// <summary>The version the reader was last told of (all four numbers; Services.WhatsNewVersion), "" before any.</summary>
        public string WhatsNewSeen { get => GetSettingValue(""); set => SetSettingValue(value); }

        /// <summary>The settings file had values when the app started: it was used before (a first start has none).</summary>
        public bool SettingsHadValuesAtStart => settingsStore.LoadedNames.Count > 0;
        /// <summary>
        /// Settings > General > Release memory when minimized: a minimized window's web view gets the low memory target
        /// (WebView2's MemoryUsageTargetLevel), and gives back the caches it holds - up to a gigabyte with a long document
        /// (MM01: 1.5-1.8 GB down to 640-1000 MB) - and the normal one when the window comes back. Off unless chosen.
        /// </summary>
        public bool ReleaseMemoryWhenMinimized { get => GetSettingValue(false); set => SetSettingValue(value); }
        /// <summary>
        /// Lets programs running as this user read and edit open documents through the local automation endpoint
        /// (docs/automation-api-spec.md). Off by default; turning it off closes the endpoint and every connection.
        /// </summary>
        public bool AllowLocalAutomation { get => GetSettingValue(false); set => SetSettingValue(value); }
        /// <summary>
        /// Lets automation writes (MCP, typedownctl, scripts) add pictures from the internet, which the editor loads as soon
        /// as the text is shown. Off by default: such a write is refused (remote_image_refused; audit 2026-12-23 M10).
        /// </summary>
        public bool AllowAutomationRemoteImages { get => GetSettingValue(false); set => SetSettingValue(value); }
        /// <summary>Editor pages briefly highlight what an automation write changed.</summary>
        public bool HighlightAutomationChanges { get => GetSettingValue(true); set => SetSettingValue(value); }
        /// <summary>
        /// Off by default (the user's decision, 2026-11-04). Off once before (2026-10-28, the settings' slide was 0.3 s of each
        /// trip in and out, NT01), then back on while a long document came back from the settings blank (SF02); with it off
        /// that document is back in 43 ms (2026-11-03). Whoever switched it on or off keeps that: a stored value wins.
        /// </summary>
        public bool AnimationEnable { get => GetSettingValue(false); set => SetSettingValue(value); }
        public bool UseMicaEffect { get => GetSettingValue(Config.IsMicaSupported); set => SetSettingValue(value); }
        public bool UseEditorMicaEffect { get => GetSettingValue(false); set => SetSettingValue(value); }
        public bool Topmost { get => GetSettingValue(false); set => SetSettingValue(value); }
        public FileStartupAction FileStartupAction { get => GetSettingValue(FileStartupAction.None); set => SetSettingValue(value); }
        public FolderStartupAction FolderStartupAction { get => GetSettingValue(FolderStartupAction.OpenLast); set => SetSettingValue(value); }
        public string StartupOpenFolder { get => GetSettingValue(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)); set => SetSettingValue(value); }
        /// <summary>
        /// Settings > General > Data: the files and folders opened are remembered (File > Open recent, the home page, the
        /// last folder at start-up). Off, nothing new is recorded; what is there stays until it is cleared. Read by
        /// AccessHistory from the settings file under this name (AccessHistory.RecordSettingName).
        /// </summary>
        public bool RecordRecentFiles { get => GetSettingValue(true); set => SetSettingValue(value); }
        /// <summary>The folder pane's favourites group is unfolded (a click on its title folds it).</summary>
        public bool FavoritesExpanded { get => GetSettingValue(true); set => SetSettingValue(value); }
        /// <summary>
        /// Settings > General > On startup: a blank tab shows the home page (recent files and folders, favourites) - at
        /// start-up with nothing to open, and when the last tab is closed (which then leaves the window open).
        /// </summary>
        public bool ShowHomePage { get => GetSettingValue(true); set => SetSettingValue(value); }
        /// <summary>Settings > General > On startup: a new tab (Ctrl+N, the + button) shows the home page too. Off: it is for writing at once.</summary>
        public bool ShowHomeOnNewTab { get => GetSettingValue(false); set => SetSettingValue(value); }
        public bool AppCompactMode { get => GetSettingValue(false); set => SetSettingValue(value); }
        /// <summary>
        /// Settings > General > Markdown file icon (todo 78): the icon Explorer shows .md files with - the Markdown document
        /// icon, the app's, or the user's own (<see cref="MarkdownFileIconPath"/>). Written for Explorer by
        /// Services.FileTypeIcon; not offered in the Store's package.
        /// </summary>
        public MarkdownFileIcon MarkdownFileIcon { get => GetSettingValue(MarkdownFileIcon.Markdown); set => SetSettingValue(value); }
        /// <summary>The custom icon: an icon file the app made or copied into its data folder (FileTypeIcon.ImportAsync); "" for none.</summary>
        public string MarkdownFileIconPath { get => GetSettingValue(""); set => SetSettingValue(value); }
        /// <summary>A portable copy registered the file type for the user (choosing an icon, or Register); Remove from Windows turns it off.</summary>
        public bool MarkdownFileTypeRegistered { get => GetSettingValue(false); set => SetSettingValue(value); }
        public InsertImageAction InsertClipboardImageAction { get => GetSettingValue(InsertImageAction.None); set => SetSettingValue(value); }
        public string InsertClipboardImageCopyPath { get => GetSettingValue("./images"); set => SetSettingValue(value); }
        public int? InsertClipboardImageUseUploadConfigId { get => GetSettingValue<int?>(null); set => SetSettingValue(value); }
        public InsertImageAction InsertLocalImageAction { get => GetSettingValue(InsertImageAction.None); set => SetSettingValue(value); }
        public string InsertLocalImageCopyPath { get => GetSettingValue("./images"); set => SetSettingValue(value); }
        public int? InsertLocalImageUseUploadConfigId { get => GetSettingValue<int?>(null); set => SetSettingValue(value); }
        public InsertImageAction InsertWebImageAction { get => GetSettingValue(InsertImageAction.None); set => SetSettingValue(value); }
        /// <summary>A picture larger than this (KB) is not embedded as base64 but inserted as it would be otherwise.</summary>
        public int Base64ImageMaxKB { get => GetSettingValue(1024); set => SetSettingValue(value); }
        /// <summary>A pasted picture embedded as base64 is a JPEG (smaller) rather than a PNG (lossless).</summary>
        public bool Base64ClipboardJpeg { get => GetSettingValue(false); set => SetSettingValue(value); }
        public int Base64JpegQuality { get => GetSettingValue(85); set => SetSettingValue(value); }
        public string InsertWebImageCopyPath { get => GetSettingValue("./images"); set => SetSettingValue(value); }
        public int? InsertWebImageUseUploadConfigId { get => GetSettingValue<int?>(null); set => SetSettingValue(value); }
        /// <summary>
        /// The upload configuration every upload uses (inserted images when their action is Upload, File > Upload local
        /// images); stored 0 is "none". Until it is chosen, the one an inserted image used before (the three per-source
        /// settings it replaces).
        /// </summary>
        public int? DefaultImageUploadConfigId { get => NoneIsNull(GetSettingValue(InsertClipboardImageUseUploadConfigId ?? InsertLocalImageUseUploadConfigId ?? InsertWebImageUseUploadConfigId)); set => SetSettingValue<int?>(value ?? 0); }
        private static int? NoneIsNull(int? id) => id == 0 ? null : id;
        public IMarkdownEditor MarkdownEditor => ServiceProvider.GetService<IMarkdownEditor>();
        public string DefaultImageBasePath { get => GetSettingValue(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), Config.AppName)); set => SetSettingValue(value); }
        public bool AutoCopyRelativePathImage { get => GetSettingValue(true); set => SetSettingValue(value); }
        public bool PreferRelativeImagePaths { get => GetSettingValue(false); set => SetSettingValue(value); }
        public bool AddSymbolBeforeRelativePath { get => GetSettingValue(false); set => SetSettingValue(value); }
        public bool AutoEncodeImageURL { get => GetSettingValue(true); set => SetSettingValue(value); }
        /// <summary>The switch After export replaced: still read, so whoever had it on keeps the folder opening.</summary>
        public bool OpenFolderAfterExport { get => GetSettingValue(false); set => SetSettingValue(value); }
        /// <summary>
        /// Settings > Export > After export: nothing, a notice with the file's place (the default: an export said nothing
        /// at all once it was written), the file opened, or its folder.
        /// </summary>
        /// <summary>Settings > Export > Send to phone: its menu entries, the tab's and file's, and the status bar icon shown
        /// (on, the default) or none of them and no request to its relay (off).</summary>
        public bool SendToPhone { get => GetSettingValue(true); set => SetSettingValue(value); }

        /// <summary>The reader agreed once to Send to phone's relay (a service run by Typeleaf): asked before its first request.</summary>
        public bool SendToPhoneConsented { get => GetSettingValue(false); set => SetSettingValue(value); }
        // Phone reading's own-storage QR code in its smaller form (TLP2:L:, protocol §7.2), which phone apps before 0.9.19
        // cannot read: the JSON form by default for now, the reader's switch remembered.
        public bool PhoneQrCompact { get => GetSettingValue(false); set => SetSettingValue(value); }

        public ExportAfterAction AfterExport { get => GetSettingValue(OpenFolderAfterExport ? ExportAfterAction.OpenFolder : ExportAfterAction.Notify); set => SetSettingValue(value); }
        public bool FileExportDatabaseInitialized { get => GetSettingValue(false); set => SetSettingValue(value); }
        public bool ImageUploadDatabaseInitialized { get => GetSettingValue(false); set => SetSettingValue(value); }

        /// <summary>The S3 uploads' own fields were moved over to saved connections (Settings > Cloud storage), once: an
        /// upload set back to its own fields afterwards stays so (ImageUpload.MoveToSavedConnectionsAsync).</summary>
        public bool ImageUploadConnectionsMoved { get => GetSettingValue(false); set => SetSettingValue(value); }

        public IServiceProvider ServiceProvider { get; }

        public Command<Unit> ResetSettingsCommand { get; } = new();

        private readonly CompositeDisposable disposables = new();

        private readonly JsonSettingsStore settingsStore;

        private readonly HashSet<string> notifySet = new()
        {
            "SourceCode",
            "PlainTextShown",
            "PlainTextProse",
            "Typewriter",
            "FocusMode",
            "SearchIsCaseSensitive",
            "SearchIsRegexp",
            "SearchIsWholeWord",
            "FontSize",
            "TabSize",
            "LineHeight",
            "AutoPairBracket",
            "AutoPairQuote",
            "TrimUnnecessaryCodeBlockEmptyLines",
            "PreferLooseListItem",
            "ListIndentation",
            "TableAlignColumns",
            "TableColumnWidths",
            "ShowBlankLines",
            "JoinSoftBreaks",
            "BracketMath",
            "SuperSubScript",
            "HideDone",
            "DetailsBlocks",
            "CodeBlockLineNumbers",
            "ScrollPastEnd",
            "SelectAllInSteps",
            "ShowMarkdownMarks",
            "ProgressiveRendering",
            "PredictHeights",
            "ShowParagraphMarker",
            "ReadOnly",
            "CustomCss",
            "SpellcheckEnabled",
            "AutoPairMarkdownSyntax",
            "RenderPlantUml",
            "PlantUmlServer",
            "MermaidRenderer",
            "VimMode",
            "EditorAreaWidth",
            "FontFamily",
            "TextDirection",
            "HighlightAutomationChanges"
        };

        public SettingsViewModel(IServiceProvider serviceProvider)
        {
            ServiceProvider = serviceProvider;
            var settingsFile = Path.Combine(Config.GetLocalFolderPath(), "Settings.json");
            settingsStore = JsonSettingsStore.Shared(settingsFile, onWriteError: ex => Utilities.Log.WriteLocal("SettingsSave", ex.ToString()));
            if (!loggedLoad)
            {
                // What the file held at start: with the line each change writes (SetSettingValue), a value missing on
                // the next run shows when it went.
                loggedLoad = true;
                Utilities.Log.Debug(settingsStore.LoadError != null
                    ? $"settings: Settings.json could not be read: {settingsStore.LoadError.GetType().Name}: {settingsStore.LoadError.Message}"
                    : $"settings: read {settingsStore.LoadedNames.Count}: {string.Join(", ", settingsStore.LoadedNames)}");
            }
            // Created with its window, on that window's thread: other windows' changes are applied there.
            windowContext = System.Threading.SynchronizationContext.Current;
            // Window-local settings (modes, layout) are this window's own from now on: it starts from what was saved
            // last, and another window changing them only changes what the next new window starts with.
            foreach (var name in SettingsScope.WindowLocalNames)
                windowLocalValues[name] = settingsStore.GetToken(name);
            settingsStore.Changed += OnStoreChanged;
            ResetSettingsCommand.OnExecute.Subscribe(_ => ResetSetting());
        }

        private static bool loggedLoad;

        private readonly System.Threading.SynchronizationContext windowContext;

        private readonly Dictionary<string, Newtonsoft.Json.Linq.JToken> windowLocalValues = new();

        /// <summary>The settings revision: advances with every change from any window.</summary>
        public long SettingsRevision => settingsStore.Revision;

        // Another window (or, later, the automation API) changed a setting: this window applies it as if it had
        // been changed here - bindings, the editor page, theme and language handlers all hear of it.
        private void OnStoreChanged(string name, object origin)
        {
            if (ReferenceEquals(origin, this) || disposed) return;
            if (SettingsScope.IsWindowLocal(name)) return;
            void Apply()
            {
                if (disposed) return;
                if (name != null)
                {
                    RaiseChangedFromElsewhere(name);
                    return;
                }
                foreach (var property in GetType().GetProperties().Where(x => x.GetSetMethod() != null && !SettingsScope.IsWindowLocal(x.Name)))
                    RaiseChangedFromElsewhere(property.Name);
            }
            if (windowContext == null || windowContext == System.Threading.SynchronizationContext.Current) Apply();
            else windowContext.Post(_ => Apply(), null);
        }

        private void RaiseChangedFromElsewhere(string name)
        {
            var property = GetType().GetProperty(name);
            if (property == null || property.GetSetMethod() == null) return;
            object value;
            try { value = property.GetValue(this); }
            catch { return; }
            // Changed elsewhere: told whatever it is now (null too).
            Notify(name, value);
        }

        private bool disposed;

        // Set while DefaultOf reads a setting: its getter gives the default it is declared with, whatever is stored.
        [ThreadStatic] private static bool readingDefault;

        /// <summary>A setting's default (a shortcut's "restore default" in its picker).</summary>
        public object DefaultOf(System.Reflection.PropertyInfo property)
        {
            readingDefault = true;
            try { return property.GetValue(this); }
            finally { readingDefault = false; }
        }

        public T GetSettingValue<T>(T defaultValue = default, [CallerMemberName] string propertyName = null)
        {
            if (readingDefault) return defaultValue;
            if (windowLocalValues.TryGetValue(propertyName, out var own))
            {
                if (own == null || own.Type == Newtonsoft.Json.Linq.JTokenType.Null) return defaultValue;
                try { return own.ToObject<T>() is T value ? value : defaultValue; }
                catch { return defaultValue; }
            }
            return settingsStore.Get(propertyName, defaultValue);
        }

        public void SetSettingValue<T>(T value, [CallerMemberName] string propertyName = null)
        {
            // Which preference changed, to what: a choice that was gone after an update (the startup action) left no
            // trace of when it was made or lost. Window state that changes all the time is left out.
            if (!SettingsScope.IsWindowLocal(propertyName) && !Equals(GetSettingValue<T>(default, propertyName), value))
                // The value only for choices, switches and numbers: a text setting can be a token or a password.
                Utilities.Log.Debug($"setting: {propertyName} = {(value is Enum || value is bool || value is int || value is double ? value : "(changed)")}");
            if (windowLocalValues.ContainsKey(propertyName))
                windowLocalValues[propertyName] = value == null ? null : Newtonsoft.Json.Linq.JToken.FromObject(value);
            settingsStore.Set(propertyName, value, this);
        }

        public Task FlushSettingsAsync() => settingsStore.FlushAsync();

        // Called by every setter, as PropertyChanged.Fody weaves them: a setting is no field, so Fody cannot check the value
        // changed, and a setter given the value it has notified all the same. A list bound two-way (Settings > Editor >
        // Draw Mermaid diagrams with) was set again by that notice, wrote the same value back, and the two went round
        // until the stack overflowed (0xc00000fd): an unchanged value tells nobody.
        public void OnPropertyChanged(string propertyName, object before, object after)
        {
            if (Equals(before, after)) return;
            Notify(propertyName, after);
        }

        private void Notify(string propertyName, object after)
        {
            // Notifications run inside the property setter, so anything that throws here (a handler on a control
            // that is no longer loaded, a binding update) escapes into the XAML dispatcher, where nothing catches
            // it and the process goes down without a report.
            try
            {
                PropertyChanged?.Invoke(this, new(propertyName));
            }
            catch (Exception ex)
            {
                Utilities.Log.WriteLocal("SettingsPropertyChanged", $"{propertyName}\n{ex}");
            }
            if (notifySet.Contains(propertyName))
                MarkdownEditor.PostMessage("SettingsChanged", new Dictionary<string, object>() { { propertyName, after } });
            // A key the page acts on itself, changed on the settings page: the page has all of them again.
            if (PageKeyBindingNames.ContainsValue(propertyName))
                MarkdownEditor.PostMessage("SettingsChanged", new Dictionary<string, object>() { { nameof(KeyBindings), KeyBindings } });
        }

        public async void ResetSetting()
        {
            var dialog = AppContentDialog.Create(Locale.GetString("General.RestoreDefault.Title"), Locale.GetDialogString("RestoreSettingsContent"), Locale.GetString("Cancel"), Locale.GetString("Ok"));
            dialog.DefaultButton = ContentDialogButton.Close;
            var result = await dialog.ShowAsync(ServiceProvider.GetService<AppViewModel>().XamlRoot);
            if (result != ContentDialogResult.Primary)
                return;
            // What a portable copy registered stays registered (Remove from Windows takes it away): the icon back to the default.
            var registered = MarkdownFileTypeRegistered;
            settingsStore.Reset(this);
            if (registered) MarkdownFileTypeRegistered = true;
            FileTypeIcon.Apply(MarkdownFileIcon.Markdown, null, registered);
            foreach (var name in SettingsScope.WindowLocalNames)
                windowLocalValues[name] = null;
            foreach (var item in GetType().GetProperties().Where(x => x.GetSetMethod() != null).Select(x => x.Name))
                OnPropertyChanged(item);
        }

        public void Dispose()
        {
            disposed = true;
            settingsStore.Changed -= OnStoreChanged;
            disposables.Dispose();
        }
    }
}
