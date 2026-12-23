using System;
using System.Linq;
using Typedown.Core.Services;
using Typedown.Core.Utilities;
using Typedown.Core.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;

namespace Typedown.Core.Controls
{
    public sealed partial class StatusBar : UserControl
    {
        /// <summary>
        /// Paints this bar from a custom theme. Null puts the colours of the built-in theme back; the inner
        /// grid carries the visible background, so setting the control's own is not enough.
        /// </summary>
        public void ApplyThemeBrushes(Microsoft.UI.Xaml.Media.Brush background, Microsoft.UI.Xaml.Media.Brush foreground)
        {
            if (RootGrid != null)
            {
                if (background != null) RootGrid.Background = background;
                else RootGrid.ClearValue(Microsoft.UI.Xaml.Controls.Panel.BackgroundProperty);
            }
            if (foreground != null) Foreground = foreground;
            else ClearValue(ForegroundProperty);
        }

        // A custom theme's colours for the notices list (null: light or dark).
        private Microsoft.UI.Xaml.Media.Brush noticesSurface, noticesForeground, noticesBorder;

        /// <summary>The notices list in a custom theme's colours, as the cards (MainPage); null each: light or dark.</summary>
        public void ApplyNoticeBrushes(Microsoft.UI.Xaml.Media.Brush surface, Microsoft.UI.Xaml.Media.Brush foreground, Microsoft.UI.Xaml.Media.Brush border)
        {
            noticesSurface = surface;
            noticesForeground = foreground;
            noticesBorder = border;
            if (surface == null && border == null) NoticesFlyout.ClearValue(Flyout.FlyoutPresenterStyleProperty);
            else
            {
                var style = new Style(typeof(FlyoutPresenter));
                if (surface != null) style.Setters.Add(new Setter(Control.BackgroundProperty, surface));
                if (border != null) style.Setters.Add(new Setter(Control.BorderBrushProperty, border));
                NoticesFlyout.FlyoutPresenterStyle = style;
            }
        }

        public AppViewModel ViewModel => DataContext as AppViewModel;

        public SettingsViewModel Settings => ViewModel?.SettingsViewModel;

        public EditorViewModel Editor => ViewModel?.EditorViewModel;

        public StatusBar()
        {
            this.InitializeComponent();
            // Switching the status bar off and on again builds a new control, which knows nothing of the
            // theme that was applied to the old one — so it asks for the colours itself when it loads.
            Loaded += (_, _) => { ApplyCurrentTheme(); UpdateReadingTip(); UpdateZoomTips(); FollowHeadings(Editor); AddEditionItems(); WatchForLayout(); UpdateLastSaved(); WatchNotices(true); };
        }

        private void ApplyCurrentTheme()
        {
            try
            {
                var theme = ThemeFiles.Find(Settings?.CustomTheme);
                ApplyThemeBrushes(
                    ThemeFiles.Brush(theme?.Surface) ?? ThemeFiles.Brush(theme?.Background),
                    ThemeFiles.Brush(theme?.Foreground) ?? ThemeFiles.Readable(theme?.Surface ?? theme?.Background));
            }
            catch (Exception ex)
            {
                Log.Debug($"status bar theme: {ex.Message}");
            }
        }

        /// <summary>The badge is also the way out: clicking it puts the document back into editing.</summary>
        private void OnLeaveReadOnlyClick(object sender, RoutedEventArgs e)
        {
            if (Settings != null)
                Settings.ReadOnly = false;
        }

        private void OnEnterReadOnlyClick(object sender, RoutedEventArgs e)
        {
            if (Settings != null)
                Settings.ReadOnly = true;
        }

        /// <summary>The icon of the mode the document is in: reading, source, or the visual editor.</summary>
        private string ModeGlyph(bool readOnly, bool sourceCode) => readOnly ? "\uE890" : sourceCode ? "\uE943" : "\uE70F";

        /// <summary>Focus and typewriter mode follow the caret: nothing to do in reading or source mode (as in the View menu).</summary>
        private bool CaretModes(bool readOnly, bool sourceCode) => !readOnly && !sourceCode;

        /// <summary>The modes' shortcuts beside them, as they are set now; the reading button says its own.</summary>
        private void OnModeMenuOpening(object sender, object e)
        {
            var keys = this.GetService<Interfaces.IKeyboardAccelerator>();
            if (keys == null || Settings == null) return;
            StatusSourceCodeItem.KeyboardAcceleratorTextOverride = keys.GetShortcutKeyText(Settings.ShortcutSourceCodeMode);
            StatusReadOnlyItem.KeyboardAcceleratorTextOverride = keys.GetShortcutKeyText(Settings.ShortcutReadOnlyMode);
            StatusFocusItem.KeyboardAcceleratorTextOverride = keys.GetShortcutKeyText(Settings.ShortcutFocusMode);
            StatusTypewriterItem.KeyboardAcceleratorTextOverride = keys.GetShortcutKeyText(Settings.ShortcutTypewriterMode);
        }

        private void UpdateReadingTip()
        {
            var keys = this.GetService<Interfaces.IKeyboardAccelerator>();
            var text = Locale.GetString("ReadOnlyMode");
            var shortcut = Settings == null ? null : keys?.GetShortcutKeyText(Settings.ShortcutReadOnlyMode);
            ToolTipService.SetToolTip(ReadingButton, string.IsNullOrEmpty(shortcut) ? text : $"{text} ({shortcut})");
        }

        // A file not read exactly is marked (\u26A0) before any save: a save by hand asks, auto-save does not write it (R07).
        private string FormatText(TextFileFormat format) => format == null ? "" : $"{format.EncodingLabel}{(format.LossyDecode ? " \u26A0" : "")} \u00B7 {format.LineEndingLabel}";

        /// <summary>The line endings to write, converting to UTF-8, reading the file again in another encoding.</summary>
        private void OnFileFormatMenuOpening(object sender, object e)
        {
            FileFormatMenu.Items.Clear();
            AddFileFormatItems(FileFormatMenu.Items);
        }

        private void AddFileFormatItems(System.Collections.Generic.IList<MenuFlyoutItemBase> items)
        {
            var file = ViewModel?.FileViewModel;
            if (file == null) return;
            var format = file.FileFormat ?? TextFileFormat.Default;
            foreach (var (label, ending) in new[] { ("LF", "\n"), ("CRLF", "\r\n") })
            {
                var item = new RadioMenuFlyoutItem { Text = label, GroupName = "LineEnding", IsChecked = format.LineEnding == ending };
                Microsoft.UI.Xaml.Automation.AutomationProperties.SetAutomationId(item, "LineEnding" + label);
                item.Click += (_, _) => file.ChangeLineEnding(ending);
                items.Add(item);
            }
            items.Add(new MenuFlyoutSeparator());
            var convert = new MenuFlyoutItem { Text = Locale.GetString("Encoding.ConvertToUtf8"), IsEnabled = format.EncodingLabel != "UTF-8" || format.LossyDecode };
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetAutomationId(convert, "ConvertToUtf8");
            convert.Click += (_, _) => file.ConvertToUtf8();
            items.Add(convert);
            // Another encoding only for a file on disk with no byte order mark (one with a mark says what it is), and
            // with nothing unsaved, which reading it again would throw away.
            var reopen = new MenuFlyoutSubItem
            {
                Text = Locale.GetString("Encoding.ReopenWith"),
                IsEnabled = file.FilePath != null && !format.HasByteOrderMark && Editor?.Saved == true,
            };
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetAutomationId(reopen, "ReopenWithEncoding");
            foreach (var name in TextFileFormat.ReopenEncodings)
            {
                var item = new MenuFlyoutItem { Text = name.ToUpperInvariant() };
                Microsoft.UI.Xaml.Automation.AutomationProperties.SetAutomationId(item, "Reopen-" + name);
                item.Click += async (_, _) => await file.ReopenWithEncodingAsync(name);
                reopen.Items.Add(item);
            }
            items.Add(reopen);
            // Off: why (the menu report's M12) - not on disk yet, the file names its own encoding, or a reading would lose
            // what is not saved.
            var why = file.FilePath == null ? "Tab.NotSavedYet" : format.HasByteOrderMark ? "Encoding.ReopenHasBom" : Editor?.Saved != true ? "Encoding.ReopenUnsaved" : null;
            if (why != null)
            {
                var reason = new MenuFlyoutItem { Text = Locale.GetString(why), IsEnabled = false };
                Microsoft.UI.Xaml.Automation.AutomationProperties.SetAutomationId(reason, "ReopenWithEncodingWhyOff");
                items.Add(reason);
            }
        }

        // Saved; not saved yet; auto-save held back (the file would have been damaged, or writing it failed).
        private string SaveStateText(bool saved, string heldBack) =>
            Locale.GetString(saved ? "SaveState.Saved" : heldBack != null ? "SaveState.Paused" : "SaveState.Unsaved");

        private string SaveStateGlyph(bool saved, string heldBack) => saved ? "\uE73E" : heldBack != null ? "\uE7BA" : "\uE91F";

        // A remote document saved here: its upload's state in words ("Saved to My NAS · 12:05", "waiting to upload", a
        // conflict) rather than "Saved" - saved here is not saved there (docs/remote-tree-design.md §3.2). Unsaved edits say
        // so as for any document.
        private string SaveStateText(bool saved, string heldBack, string remote) =>
            saved && !string.IsNullOrEmpty(remote) ? remote : SaveStateText(saved, heldBack);

        private string SaveStateGlyph(bool saved, string heldBack, string remoteState) => saved && remoteState != null
            ? remoteState switch { "synced" => "\uE753", "conflict" or "action" or "retrying" => "\uE7BA", "downloading" => "\uE896", _ => "\uE898" }
            : SaveStateGlyph(saved, heldBack);

        private string SaveStateTip(bool saved, string heldBack)
        {
            if (saved) return Locale.GetString("SaveState.Saved");
            var keys = this.GetService<Interfaces.IKeyboardAccelerator>();
            var shortcut = Settings == null ? null : keys?.GetShortcutKeyText(Settings.ShortcutSave);
            var click = Locale.GetString("SaveState.ClickToSave") + (string.IsNullOrEmpty(shortcut) ? "" : $" ({shortcut})");
            return heldBack != null ? heldBack + "\n" + click : click;
        }

        private void OnSaveStateClick(object sender, RoutedEventArgs e)
        {
            // A remote document saved here: a conflict asked about, a failed upload tried again.
            if (Editor is { Saved: true, RemoteState: "conflict" or "action" or "retrying" }) { ViewModel?.FileViewModel?.OnRemoteStatusClick(); return; }
            ViewModel?.FileViewModel?.SaveCommand.Execute(System.Reactive.Unit.Default);
        }

        // ---- the editor's zoom (its font size; SettingsViewModel.ZoomBy, as View > Zoom and Ctrl+wheel) ----

        private string ZoomText(double fontSize) => $"{SettingsViewModel.ZoomPercent(fontSize)}%";

        private void OnZoomOutClick(object sender, RoutedEventArgs e) => Settings?.ZoomBy(1 / 1.1);

        private void OnZoomInClick(object sender, RoutedEventArgs e) => Settings?.ZoomBy(1.1);

        private void OnZoomResetClick(object sender, RoutedEventArgs e) => Settings?.ResetZoom();

        /// <summary>Each button's tip says what it does and its shortcut, as set now.</summary>
        private void UpdateZoomTips()
        {
            var keys = this.GetService<Interfaces.IKeyboardAccelerator>();
            void Tip(FrameworkElement button, string key, Models.ShortcutKey shortcut)
            {
                var text = Locale.GetString(key);
                var keysText = shortcut == null ? null : keys?.GetShortcutKeyText(shortcut);
                ToolTipService.SetToolTip(button, string.IsNullOrEmpty(keysText) ? text : $"{text} ({keysText})");
            }
            Tip(ZoomOutButton, "ZoomOut", Settings?.ShortcutZoomOut);
            Tip(ZoomInButton, "ZoomIn", Settings?.ShortcutZoomIn);
            Tip(ZoomResetButton, "ResetZoom", Settings?.ShortcutResetZoom);
        }

        // ---- when the file was last saved: its time on disk, read off the UI thread (a network folder can be slow) ----

        private DateTime? lastSaved;
        private int lastSavedAsked;

        private async void UpdateLastSaved()
        {
            var path = ViewModel?.FileViewModel?.FilePath;
            var asked = ++lastSavedAsked;
            DateTime? when = null;
            if (!string.IsNullOrEmpty(path))
            {
                try { when = await System.Threading.Tasks.Task.Run(() => System.IO.File.Exists(path) ? System.IO.File.GetLastWriteTime(path) : (DateTime?)null); }
                catch (Exception ex) { Log.Debug($"status bar: last saved of {System.IO.Path.GetFileName(path)}: {ex.Message}"); }
            }
            // A later ask (another tab, another save) answered first wins.
            if (asked != lastSavedAsked || SaveTimeText == null) return;
            lastSaved = when;
            ShowLastSaved();
            LayOutItemsSoon();
        }

        // The save state's time (" · 14:32", the home page's RecentTime rule) and its tip: what the state means, then the
        // whole date and time the file was last saved (one item: the user, 2026-11-13).
        private void ShowLastSaved()
        {
            if (SaveTimeText == null || Editor == null) return;
            SaveTimeText.Text = lastSaved is { } when ? "\u00B7 " + RecentTime.Format(when, DateTime.Now, Locale.Culture) : "";
            // A remote document's words carry their own time (the upload's, not the working copy's).
            var remote = Editor.Saved && !string.IsNullOrEmpty(Editor.RemoteStatus);
            SaveTimeText.Visibility = lastSaved != null && !remote ? Visibility.Visible : Visibility.Collapsed;
            var tip = remote ? Editor.RemoteStatus : SaveStateTip(Editor.Saved, Editor.AutoSaveHeldBack);
            if (lastSaved is { } saved) tip += "\n" + string.Format(Locale.GetString("SaveState.LastSaved"), saved.ToString("F", Locale.Culture));
            ToolTipService.SetToolTip(SaveStateButton, tip);
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetHelpText(SaveStateButton, tip);
        }

        /// <summary>
        /// The status bar's number: characters or words, as the reader chose ("1,234 characters"); with a selection, the
        /// selection's of the whole ("120 of 1,234 characters selected").
        /// </summary>
        private string CountText(Models.ContentState state, int method, string selection)
        {
            var count = state?.WordCount;
            if (count == null) return "";
            var total = method == 1 ? count.Word : count.Character;
            var unit = method == 1 ? WordUnit(total) : CharacterUnit(total);
            var (words, characters) = TextCount.Count(selection);
            var selected = method == 1 ? words : characters;
            return selected > 0
                ? string.Format(Locale.GetString("Stats.SelectedOfTotal"), selected.ToString("N0"), total.ToString("N0"), unit)
                : $"{total:N0} {unit}";
        }

        /// <summary>The document's numbers as they are now, written into the popup each time it opens.</summary>
        private void OnStatsOpening(object sender, object e)
        {
            var count = Editor?.ContentState?.WordCount ?? new Models.WordCount();
            var minutes = count.ReadingMinutes;
            var reading = count.Character == 0 ? "-"
                : minutes < 1 ? Locale.GetString("Stats.UnderAMinute")
                : string.Format(Locale.GetString("Stats.AboutMinutes"), Math.Round(minutes).ToString("N0"));
            var rows = new (string Key, string Value)[]
            {
                ("Stats.Words", count.Word.ToString("N0")),
                ("Stats.CharactersNoSpaces", count.Character.ToString("N0")),
                ("Stats.CharactersWithSpaces", count.CharacterWithSpaces.ToString("N0")),
                ("Stats.CjkCharacters", count.Cjk.ToString("N0")),
                ("Stats.OtherWords", count.OtherWords.ToString("N0")),
                ("Stats.Paragraphs", count.Paragraph.ToString("N0")),
                ("Stats.Headings", count.Headings.ToString("N0")),
                ("Stats.Images", count.Images.ToString("N0")),
                ("Stats.Links", count.Links.ToString("N0")),
                ("Stats.ReadingTime", reading),
            };
            StatsGrid.Children.Clear();
            StatsGrid.RowDefinitions.Clear();
            for (var i = 0; i < rows.Length; i++)
            {
                StatsGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                var label = new TextBlock { Text = Locale.GetString(rows[i].Key), Style = (Style)Resources["StatsLabelStyle"] };
                var value = new TextBlock { Text = rows[i].Value, HorizontalAlignment = HorizontalAlignment.Right };
                Microsoft.UI.Xaml.Automation.AutomationProperties.SetAutomationId(value, rows[i].Key);
                Grid.SetRow(label, i);
                Grid.SetRow(value, i);
                Grid.SetColumn(value, 1);
                StatsGrid.Children.Add(label);
                StatsGrid.Children.Add(value);
            }
            settingCountMethod = true;
            ShowCharacters.IsChecked = Settings?.WordCountMethod != 1;
            ShowWords.IsChecked = Settings?.WordCountMethod == 1;
            settingCountMethod = false;
        }

        private bool settingCountMethod;

        private void OnCountMethodChecked(object sender, RoutedEventArgs e)
        {
            if (settingCountMethod || Settings == null) return;
            Settings.WordCountMethod = sender == ShowWords ? 1 : 0;
        }

        private string CharacterUnit(int number) => number != 1 ? Locale.GetString("Characters") : Locale.GetString("Character");

        private string WordUnit(int number) => number != 1 ? Locale.GetString("Words") : Locale.GetString("Word");

        // The editor whose headings the bar follows (remembered: the data context is gone by the time the bar unloads).
        private EditorViewModel followed;

        private void FollowHeadings(EditorViewModel editor)
        {
            if (followed == editor) return;
            if (followed != null)
            {
                followed.OutlineHighlighted -= OnHeadingHighlighted;
                followed.OutlineUpdated -= OnOutlineUpdated;
            }
            followed = editor;
            if (followed != null)
            {
                followed.OutlineHighlighted += OnHeadingHighlighted;
                followed.OutlineUpdated += OnOutlineUpdated;
            }
        }

        private void OnHeadingHighlighted(string slug)
        {
            var heading = followed?.ContentState?.Toc?.FirstOrDefault(x => x.Slug == slug)?.Content;
            HeadingText.Text = string.IsNullOrWhiteSpace(heading) ? "" : "\u00A7 " + heading.Trim();
            headingAvailable = !string.IsNullOrWhiteSpace(heading);
            LayOutItemsSoon();
        }

        // A document with no headings (another tab, the last one deleted) shows none.
        private void OnOutlineUpdated()
        {
            if (followed?.ContentState?.Toc is not { Count: > 0 } && headingAvailable)
            {
                headingAvailable = false;
                LayOutItemsSoon();
            }
        }

        // ---- which items show: the reader's choice (right-click), then what the width leaves room for ----

        private static readonly string[] ItemNames = { "modes", "heading", "format", "save", "zoom", "count", "notices" };

        // The first to go when the bar is too narrow; the count stays. An edition's items go before all of these.
        private static readonly string[] SqueezeOrder = { "heading", "zoom", "notices", "format", "save", "modes" };

        // An edition's items (EditionHooks.AddStatusBarItems), each in a slot of the bar's own left of the count: the
        // bar shows and hides the slot, the element's own Visibility stays the edition's.
        private System.Collections.Generic.List<(StatusBarItem Item, Border Slot)> editionItems;

        private void AddEditionItems()
        {
            if (editionItems != null || ViewModel == null) return;
            editionItems = new();
            foreach (var item in EditionHooks.StatusBarItems(ViewModel))
            {
                if (ItemNames.Contains(item.Id) || editionItems.Any(x => x.Item.Id == item.Id)) continue;
                var slot = new Border { Child = item.Element, VerticalAlignment = VerticalAlignment.Stretch };
                // Its width or presence changed (its text, the edition showing or hiding it): laid out again.
                item.Element.SizeChanged += (_, _) => LayOutItemsSoon();
                item.Element.RegisterPropertyChangedCallback(VisibilityProperty, (_, _) => LayOutItemsSoon());
                RightItems.Children.Insert(RightItems.Children.IndexOf(WordCountButton), slot);
                editionItems.Add((item, slot));
            }
        }

        private System.Collections.Generic.IReadOnlyList<(StatusBarItem Item, Border Slot)> EditionList =>
            (System.Collections.Generic.IReadOnlyList<(StatusBarItem Item, Border Slot)>)editionItems ?? System.Array.Empty<(StatusBarItem Item, Border Slot)>();

        // An edition's item it shows itself (collapsed: as if it were not there).
        private static bool Present(StatusBarItem item) => item.Element.Visibility == Visibility.Visible;

        private System.Collections.Generic.IEnumerable<string> EditionIds =>
            editionItems?.Where(x => x.Item.Name != null).Select(x => x.Item.Id) ?? Enumerable.Empty<string>();

        private readonly System.Collections.Generic.HashSet<string> squeezed = new();

        private bool headingAvailable;

        private FrameworkElement[] ElementsOf(string item) => item switch
        {
            "modes" => new FrameworkElement[] { ModeButton, ReadingButton },
            "heading" => new FrameworkElement[] { HeadingButton },
            "format" => new FrameworkElement[] { FileFormatButton },
            "save" => new FrameworkElement[] { SaveStateButton },
            "zoom" => new FrameworkElement[] { ZoomItems },
            "count" => new FrameworkElement[] { WordCountButton },
            "notices" => new FrameworkElement[] { NoticesButton },
            _ => editionItems?.Where(x => x.Item.Id == item).Select(x => (FrameworkElement)x.Slot).ToArray() ?? new FrameworkElement[0],
        };

        private string[] HiddenItems() => (Settings?.StatusBarHiddenItems ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        private bool Chosen(string item) => !HiddenItems().Contains(item);

        private bool Wanted(string item) => Chosen(item) && (item != "heading" || headingAvailable) && (EditionItem(item) is not { } edition || Present(edition));

        private StatusBarItem EditionItem(string id)
        {
            if (editionItems != null)
                foreach (var (item, _) in editionItems)
                    if (item.Id == id) return item;
            return null;
        }

        private System.ComponentModel.INotifyPropertyChanged watchedSettings, watchedEditor, watchedFile;

        // What changes an item's width or presence: the reader's choice, the modes, the count, the save state, the format.
        private void WatchForLayout()
        {
            void Watch(ref System.ComponentModel.INotifyPropertyChanged slot, System.ComponentModel.INotifyPropertyChanged source)
            {
                if (slot != null) slot.PropertyChanged -= OnLayoutSourceChanged;
                slot = source;
                if (slot != null) slot.PropertyChanged += OnLayoutSourceChanged;
            }
            Watch(ref watchedSettings, Settings);
            Watch(ref watchedEditor, Editor);
            Watch(ref watchedFile, ViewModel?.FileViewModel);
            LayOutItemsSoon();
        }

        private void OnLayoutSourceChanged(object sender, System.ComponentModel.PropertyChangedEventArgs e)
        {
            // Saved (by hand, automatically, another tab shown saved) or another file: its time on disk read again.
            if (e.PropertyName is nameof(EditorViewModel.Saved) or nameof(FileViewModel.FilePath))
                UpdateLastSaved();
            if (e.PropertyName is nameof(EditorViewModel.Saved) or nameof(EditorViewModel.AutoSaveHeldBack) or nameof(EditorViewModel.RemoteStatus))
                ShowLastSaved();
            if (e.PropertyName is nameof(SettingsViewModel.ShortcutZoomIn) or nameof(SettingsViewModel.ShortcutZoomOut) or nameof(SettingsViewModel.ShortcutResetZoom))
                UpdateZoomTips();
            if (e.PropertyName is nameof(SettingsViewModel.StatusBarHiddenItems) or nameof(SettingsViewModel.ReadOnly) or nameof(SettingsViewModel.WordCountMethod)
                or nameof(EditorViewModel.ContentState) or nameof(EditorViewModel.Saved) or nameof(EditorViewModel.AutoSaveHeldBack) or nameof(EditorViewModel.SelectionText)
                or nameof(FileViewModel.FileFormat) or nameof(SettingsViewModel.FontSize))
                LayOutItemsSoon();
        }

        private void OnBarSizeChanged(object sender, SizeChangedEventArgs e) => LayOutItems();

        // After the bindings have put the new text in. Once for all that changed meanwhile: a report of the page changes the
        // content, the selection and the save state together, and each asked for a layout of its own, every one measuring
        // the whole bar (the audit of 2026-12-23, P24).
        private bool layoutQueued;

        private void LayOutItemsSoon()
        {
            if (layoutQueued) return;
            layoutQueued = DispatcherQueue?.TryEnqueueSafe(() =>
            {
                layoutQueued = false;
                LayOutItems();
            }) == true;
        }

        /// <summary>
        /// Every item the reader chose, then, while the two sides do not fit, the next of <see cref="SqueezeOrder"/>
        /// into the "..." menu.
        /// </summary>
        private void LayOutItems()
        {
            if (Settings == null || RootGrid == null) return;
            WorkCount.Add("statusBar.layout");
            squeezed.Clear();
            var editionNames = editionItems?.Select(x => x.Item.Id).ToArray() ?? new string[0];
            foreach (var item in ItemNames.Concat(editionNames))
                foreach (var element in ElementsOf(item))
                    element.Visibility = Wanted(item) && (element != ReadingButton || !Settings.ReadOnly) ? Visibility.Visible : Visibility.Collapsed;
            OverflowButton.Visibility = Visibility.Collapsed;
            var available = RootGrid.ActualWidth - RootGrid.Padding.Left - RootGrid.Padding.Right;
            if (available <= 0) return;
            double Width(UIElement element)
            {
                element.Measure(new Windows.Foundation.Size(double.PositiveInfinity, double.PositiveInfinity));
                return element.DesiredSize.Width;
            }
            var measured = "";
            foreach (var item in editionNames.Concat(SqueezeOrder))
            {
                double left = Width(LeftItems), right = Width(RightItems);
                if (measured.Length == 0) measured = $"left {left:0} + right {right:0}";
                if (left + right + 16 <= available) break;
                if (!Wanted(item)) continue;
                squeezed.Add(item);
                foreach (var element in ElementsOf(item)) element.Visibility = Visibility.Collapsed;
                OverflowButton.Visibility = Visibility.Visible;
            }
            // What the bar measured and left out, once each time it changes: a bar that kept an item it had no room for
            // (ST06 on a screen at 200%) is otherwise only a screenshot.
            var note = $"status bar: {available:0} wide, {measured}, squeezed: {(squeezed.Count == 0 ? "none" : string.Join(", ", squeezed))}";
            if (note != lastLayoutNote) Log.Debug(lastLayoutNote = note);
        }

        private string lastLayoutNote;

        /// <summary>The items the width left out, as menu entries doing what a click on them does.</summary>
        private void OnOverflowMenuOpening(object sender, object e)
        {
            OverflowMenu.Items.Clear();
            MenuFlyoutItem Entry(string id, string text, Action click)
            {
                var item = new MenuFlyoutItem { Text = text };
                Microsoft.UI.Xaml.Automation.AutomationProperties.SetAutomationId(item, id);
                item.Click += (_, _) => click();
                return item;
            }
            if (squeezed.Contains("modes") && Settings != null)
            {
                var modes = new MenuFlyoutSubItem { Text = Locale.GetString("View") };
                Microsoft.UI.Xaml.Automation.AutomationProperties.SetAutomationId(modes, "OverflowModes");
                var caretModes = !Settings.ReadOnly && !Settings.SourceCode;
                foreach (var (key, on, enabled, set) in new (string, bool, bool, Action<bool>)[]
                {
                    ("SourceCodeMode", Settings.SourceCodeSetting, true, v => Settings.SourceCodeSetting = v),
                    ("ReadOnlyMode", Settings.ReadOnly, true, v => Settings.ReadOnly = v),
                    ("FocusMode", Settings.FocusMode, caretModes, v => Settings.FocusMode = v),
                    ("TypewriterMode", Settings.Typewriter, caretModes, v => Settings.Typewriter = v),
                })
                {
                    var toggle = new ToggleMenuFlyoutItem { Text = Locale.GetString(key), IsChecked = on, IsEnabled = enabled };
                    toggle.Click += (s, _) => set(((ToggleMenuFlyoutItem)s).IsChecked);
                    modes.Items.Add(toggle);
                }
                OverflowMenu.Items.Add(modes);
            }
            if (squeezed.Contains("save") && Editor != null)
                OverflowMenu.Items.Add(Entry("OverflowSave", SaveStateText(Editor.Saved, Editor.AutoSaveHeldBack) + (lastSaved != null ? " " + SaveTimeText.Text : ""), () => OnSaveStateClick(this, null)));
            if (squeezed.Contains("zoom") && Settings != null)
            {
                var zoom = new MenuFlyoutSubItem { Text = $"{Locale.GetString("Zoom")} {ZoomText(Settings.FontSize)}" };
                Microsoft.UI.Xaml.Automation.AutomationProperties.SetAutomationId(zoom, "OverflowZoom");
                zoom.Items.Add(Entry("OverflowZoomIn", Locale.GetString("ZoomIn"), () => Settings.ZoomBy(1.1)));
                zoom.Items.Add(Entry("OverflowZoomOut", Locale.GetString("ZoomOut"), () => Settings.ZoomBy(1 / 1.1)));
                zoom.Items.Add(Entry("OverflowZoomReset", Locale.GetString("ResetZoom"), () => Settings.ResetZoom()));
                OverflowMenu.Items.Add(zoom);
            }
            if (squeezed.Contains("format") && ViewModel?.FileViewModel != null)
            {
                var format = new MenuFlyoutSubItem { Text = FormatText(ViewModel.FileViewModel.FileFormat) };
                Microsoft.UI.Xaml.Automation.AutomationProperties.SetAutomationId(format, "OverflowFormat");
                AddFileFormatItems(format.Items);
                OverflowMenu.Items.Add(format);
            }
            if (squeezed.Contains("heading"))
                OverflowMenu.Items.Add(Entry("OverflowHeading", HeadingText.Text, () => OnHeadingClick(this, null)));
            if (squeezed.Contains("notices"))
            {
                var unread = NoticeHistory.Unread;
                OverflowMenu.Items.Add(Entry("OverflowNotices", Locale.GetString("NoticesTitle") + (unread > 0 ? $" ({unread})" : ""), () => NoticesFlyout.ShowAt(OverflowButton)));
            }
            foreach (var (item, _) in EditionList)
            {
                if (!squeezed.Contains(item.Id) || item.Invoke == null) continue;
                string text;
                try { text = item.MenuText?.Invoke() ?? item.Name; }
                catch (Exception ex) { Log.WriteLocal("EditionStatusBar", ex.ToString()); text = item.Name; }
                if (string.IsNullOrEmpty(text)) continue;
                OverflowMenu.Items.Add(Entry("Overflow-" + item.Id, text, () =>
                {
                    try { item.Invoke(); }
                    catch (Exception ex) { Log.WriteLocal("EditionStatusBar", ex.ToString()); }
                }));
            }
        }

        /// <summary>Right-click on the bar: each item, ticked when it shows.</summary>
        private void OnItemsMenuOpening(object sender, object e)
        {
            ItemsMenu.Items.Clear();
            var entries = new[] { ("modes", Locale.GetString("View")), ("heading", Locale.GetString("StatusBarItem.CurrentHeading")), ("format", Locale.GetString("Encoding.Tip")), ("save", Locale.GetString("StatusBarItem.SaveState")),
                ("zoom", Locale.GetString("Zoom")) }.ToList();
            // An edition's named items, where they are on the bar: before the count.
            foreach (var (edition, _) in EditionList)
                if (edition.Name != null && Present(edition)) entries.Add((edition.Id, edition.Name));
            entries.Add(("count", Locale.GetString("WordCount")));
            entries.Add(("notices", Locale.GetString("NoticesTitle")));
            foreach (var (item, text) in entries)
            {
                var toggle = new ToggleMenuFlyoutItem { Text = text, IsChecked = Chosen(item) };
                Microsoft.UI.Xaml.Automation.AutomationProperties.SetAutomationId(toggle, "StatusItem-" + item);
                toggle.Click += (s, _) =>
                {
                    if (Settings == null) return;
                    // The hidden ones kept, an edition's not listed now (not bought, say) among them.
                    var known = ItemNames.Concat(EditionIds).ToList();
                    var hidden = known.Where(x => x == item ? !((ToggleMenuFlyoutItem)s).IsChecked : !Chosen(x))
                        .Concat(HiddenItems().Where(x => !known.Contains(x)));
                    Settings.StatusBarHiddenItems = string.Join(",", hidden.Distinct());
                };
                ItemsMenu.Items.Add(toggle);
            }
        }

        private void OnHeadingClick(object sender, RoutedEventArgs e)
        {
            ViewModel?.UIViewModel?.ShowSidePane(1);
        }

        // ---- the notices (Services/NoticeHistory) ----

        private bool watchingNotices;

        private void WatchNotices(bool on)
        {
            if (on == watchingNotices) return;
            watchingNotices = on;
            if (on) NoticeHistory.Changed += OnNoticesChanged;
            else NoticeHistory.Changed -= OnNoticesChanged;
            if (on) ShowUnread();
        }

        // Raised on the thread that changed them: another window's, maybe.
        private void OnNoticesChanged() => DispatcherQueue?.TryEnqueueSafe(() =>
        {
            ShowUnread();
            if (NoticesFlyout.IsOpen) FillNotices();
        });

        private void ShowUnread()
        {
            var unread = NoticeHistory.Unread;
            NoticesDot.Visibility = unread > 0 ? Visibility.Visible : Visibility.Collapsed;
            var name = Locale.GetString("NoticesTitle") + (unread > 0 ? " - " + string.Format(Locale.GetString("NoticesUnread"), unread) : "");
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(NoticesButton, name);
        }

        private void OnNoticesOpening(object sender, object e)
        {
            FillNotices();
            NoticeHistory.MarkRead();
        }

        // Newest first: when, which document, the text, and its buttons (an export's Open, a release's Download).
        private void FillNotices()
        {
            NoticesList.Children.Clear();
            // The list's words in the theme's text colour (its title and "none" too).
            foreach (var t in new[] { NoticesTitle, NoticesEmpty })
                if (noticesForeground != null) t.Foreground = noticesForeground; else t.ClearValue(TextBlock.ForegroundProperty);
            var entries = NoticeHistory.Entries;
            NoticesEmpty.Visibility = entries.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            NoticesClear.Visibility = entries.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
            for (var i = 0; i < entries.Count; i++)
            {
                var entry = entries[i];
                var line = new StackPanel { Spacing = 2 };
                Microsoft.UI.Xaml.Automation.AutomationProperties.SetAutomationId(line, $"NoticeEntry{i}");
                var when = entry.Time.ToString("t", Locale.Culture) + (string.IsNullOrEmpty(entry.Where) ? "" : " · " + entry.Where);
                // The text's own colour, fainter: the app's secondary brush (Application.Current.Resources) was the light
                // theme's, dark grey on a dark list - the file name could not be read (the user, 2026-11-24).
                line.Children.Add(new TextBlock { Text = when, FontSize = 11, Opacity = 0.65 });
                if (noticesForeground != null) ((TextBlock)line.Children[^1]).Foreground = noticesForeground;
                var text = new TextBlock { Text = entry.Text, TextWrapping = TextWrapping.Wrap, FontSize = 13, IsTextSelectionEnabled = true };
                if (noticesForeground != null) text.Foreground = noticesForeground;
                Microsoft.UI.Xaml.Automation.AutomationProperties.SetAutomationId(text, $"NoticeEntry{i}Text");
                line.Children.Add(text);
                if (entry.Actions.Count > 0)
                {
                    var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12 };
                    foreach (var action in entry.Actions)
                    {
                        var link = new HyperlinkButton { Content = action.Text, Padding = new Thickness(0), FontSize = 12 };
                        Microsoft.UI.Xaml.Automation.AutomationProperties.SetAutomationId(link, $"NoticeEntry{i}-{action.AutomationId}");
                        link.Click += (_, _) => { NoticesFlyout.Hide(); NoticeCard.Run(action); };
                        buttons.Children.Add(link);
                    }
                    line.Children.Add(buttons);
                }
                NoticesList.Children.Add(line);
            }
        }

        private void OnNoticesClearClick(object sender, RoutedEventArgs e)
        {
            NoticeHistory.Clear();
            FillNotices();
        }

        private void OnUnloaded(object sender, RoutedEventArgs e)
        {
            WatchNotices(false);
            FollowHeadings(null);
            foreach (var source in new[] { watchedSettings, watchedEditor, watchedFile })
                if (source != null) source.PropertyChanged -= OnLayoutSourceChanged;
            watchedSettings = watchedEditor = watchedFile = null;
            Bindings?.StopTracking();
        }
    }
}
