using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Typedown.Core.Utilities;
using Typedown.Utilities;
using Windows.ApplicationModel.DataTransfer;

#if !NO_SEND_TO_PHONE
namespace Typedown.Mobile
{
    /// <summary>
    /// The two drop areas shown while files are dragged over the editing area, and nowhere else: "Open" (what a drop on a
    /// document does anyway) and, along the area's bottom edge, "Send to phone". They cover the editing area only -
    /// nothing is drawn over the side bar, the tab strip or the status bar - and show only while the pointer is over it:
    /// a drag that is still over the side bar (where it started, or on its way from Explorer) is the tree's own, as
    /// before. The area under the pointer is lit.
    ///
    /// One owner for each kind of drag, so the areas never show twice or flicker between two callers:
    /// - files from another program come through the window's OLE drop target (FileDropTarget), which says where the
    ///   pointer is (Begin, Over, Leave, End); the areas take no pointer then;
    /// - a drag that starts in the side bar is XAML's own (EditionHooks.SideBarDragChanged): for its time a clear layer
    ///   lies over the editing area as a XAML drop target, and the areas show while the pointer is over it.
    /// Leaving is waited out a moment before the areas go (a drag crossing from one of the window's own child windows to
    /// the next leaves the first and enters the second), and a drag that ended without saying so is noticed by the mouse
    /// button being up: the areas never stay behind.
    /// </summary>
    internal sealed class SendDropZones
    {
        /// <summary>The strip's height, in the window's own units.</summary>
        public const double StripHeight = 76;

        private static readonly ConditionalWeakTable<Typedown.Windows.MainWindow, SendDropZones> made = new();

        private readonly Typedown.Windows.MainWindow window;
        // Over the editing area, at its place and size. Clear and empty until the pointer is over it.
        private readonly Grid overlay = new() { IsHitTestVisible = false, Visibility = Visibility.Collapsed, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
        private readonly Grid areas = new() { Visibility = Visibility.Collapsed, IsHitTestVisible = false };
        private readonly Border open = new() { CornerRadius = new CornerRadius(8), Margin = new Thickness(12, 12, 12, 8), BorderThickness = new Thickness(2) };
        private readonly Border strip = new() { CornerRadius = new CornerRadius(8), Margin = new Thickness(12, 0, 12, 12), BorderThickness = new Thickness(2), Height = StripHeight - 12 };
        private readonly TextBlock openLabel = new() { FontSize = 16, VerticalAlignment = VerticalAlignment.Center };
        private readonly TextBlock stripLabel = new() { FontSize = 16, VerticalAlignment = VerticalAlignment.Center };
        private readonly FontIcon openIcon = new() { Glyph = "", FontSize = 20 };
        private readonly FontIcon stripIcon = new() { Glyph = "", FontSize = 20 };
        private static readonly Brush clear = new SolidColorBrush(Microsoft.UI.Colors.Transparent);

        // A drag that could be dropped here is under way (from another program: Begin to End; from the side bar: its
        // start to its end).
        private bool active;
        private bool openOffered;
        private bool shown;
        private bool? lit;
        // What a drag from this window's side bar carries, while it lasts.
        private IReadOnlyList<string> sideBar;
        private FrameworkElement area;
        private DispatcherQueueTimer leaving, watching;
        private int buttonUp;

        public static SendDropZones For(Typedown.Windows.MainWindow window) => made.GetValue(window, w => new SendDropZones(w));

        private SendDropZones(Typedown.Windows.MainWindow window)
        {
            this.window = window;
            areas.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            areas.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            AutomationProperties.SetAutomationId(openLabel, "SendDropOpenLabel");
            AutomationProperties.SetAutomationId(stripLabel, "SendDropStripLabel");
            open.Child = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Children = { openIcon, openLabel } };
            strip.Child = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Children = { stripIcon, stripLabel } };
            Grid.SetRow(strip, 1);
            areas.Children.Add(open);
            areas.Children.Add(strip);
            overlay.Children.Add(areas);
            Canvas.SetZIndex(overlay, 1000);

            // A drag from the side bar: the layer itself is the drop target (its children take no pointer, so the drag
            // enters and leaves the layer only at the editing area's edge, never between the two areas).
            overlay.DragEnter += OnLayerDragOver;
            overlay.DragOver += OnLayerDragOver;
            overlay.DragLeave += (_, _) => { if (sideBar != null) LeaveSoon("the side bar's drag left the editing area"); };
            overlay.Drop += OnLayerDrop;
            EditionHooks.SideBarDragChanged += OnSideBarDrag;
            window.Closed += (_, _) =>
            {
                EditionHooks.SideBarDragChanged -= OnSideBarDrag;
                leaving?.Stop();
                watching?.Stop();
            };
        }

        // ------------------------------------------------------------------------ files from another program (OLE)

        /// <summary>A drag of files that could go to the phone came over the window (any part of it): nothing shows yet.
        /// <paramref name="openOffered"/>: it has files a drop on a document opens; without, only the strip is drawn.</summary>
        public void Begin(bool openOffered, string openText, string sendText)
        {
            // A drag from the side bar is the layer's own: never both.
            if (sideBar != null) return;
            leaving?.Stop();
            active = true;
            this.openOffered = openOffered;
            openLabel.Text = openText;
            stripLabel.Text = sendText;
            Watch();
        }

        /// <summary>Where the pointer is (screen pixels, as the drop target gets them): over the editing area the areas
        /// show, the one under the pointer lit; anywhere else they do not. True over the strip.</summary>
        public bool Over(int x, int y)
        {
            if (!active || sideBar != null) return false;
            leaving?.Stop();
            try
            {
                if (AreaOnScreen() is not { } px || x < px.Left || x >= px.Right || y < px.Top || y >= px.Bottom)
                {
                    Hide("the pointer is not over the editing area", x, y);
                    return false;
                }
                var overStrip = y >= px.Bottom - (int)Math.Round(StripHeight * Scale);
                Show(x, y);
                Light(overStrip, x, y);
                return overStrip;
            }
            catch (Exception ex)
            {
                Log.Debug($"drop areas: the pointer's place: {ex.Message}");
                return false;
            }
        }

        /// <summary>The drag left one of the window's drop targets: the areas go unless it comes over another at once.</summary>
        public void Leave()
        {
            if (sideBar == null) LeaveSoon("the drag left the window");
        }

        /// <summary>The drag ended here (dropped): the areas go now.</summary>
        public void End()
        {
            if (sideBar != null) return;
            Finish("the drag ended");
        }

        // ------------------------------------------------------------------------------ a drag from the side bar

        private void OnSideBarDrag(IReadOnlyList<string> paths, UIElement source)
        {
            try
            {
                if (paths == null)
                {
                    if (sideBar != null) Finish("the side bar's drag ended");
                    return;
                }
                if (source?.XamlRoot == null || source.XamlRoot != window.RootGrid.XamlRoot) return;
                if (window.AppViewModel is not { } app || !PhoneReading.DropOffered(app, paths) || !Place()) return;
                // From here to the drag's end the clear layer over the editing area takes the drag; the rest of the window
                // (the tree: a move into a folder) is as it always was.
                leaving?.Stop();
                sideBar = paths;
                active = true;
                openOffered = paths.Any(p => FileTypeHelper.IsEditableTextFile(p) || FileTypeHelper.IsImageFile(p));
                openLabel.Text = Locale.GetString("Open");
                stripLabel.Text = PhoneReading.SendCaption;
                overlay.Background = clear;
                overlay.AllowDrop = true;
                overlay.IsHitTestVisible = true;
                overlay.Visibility = Visibility.Visible;
                Trace("armed", 0, 0);
                Watch();
            }
            catch (Exception ex) { Log.Debug($"drop areas: a drag from the side bar: {ex.Message}"); }
        }

        private void OnLayerDragOver(object sender, DragEventArgs e)
        {
            if (sideBar == null) return;
            try
            {
                leaving?.Stop();
                var at = e.GetPosition(overlay);
                var overStrip = at.Y >= overlay.ActualHeight - StripHeight;
                e.AcceptedOperation = overStrip ? DataPackageOperation.Copy : openOffered ? DataPackageOperation.Link : DataPackageOperation.None;
                try { if (overStrip || openOffered) e.DragUIOverride.Caption = overStrip ? stripLabel.Text : openLabel.Text; }
                catch (Exception ex) { Log.Debug($"drop areas: the drag's caption: {ex.Message}"); }
                e.Handled = true;
                Show((int)at.X, (int)at.Y);
                Light(overStrip, (int)at.X, (int)at.Y);
            }
            catch (Exception ex) { Log.Debug($"drop areas: the side bar's drag over the editing area: {ex.Message}"); }
        }

        private async void OnLayerDrop(object sender, DragEventArgs e)
        {
            // async void: nothing may leave it.
            try
            {
                var files = sideBar;
                if (files == null) return;
                var overStrip = e.GetPosition(overlay).Y >= overlay.ActualHeight - StripHeight;
                e.AcceptedOperation = overStrip ? DataPackageOperation.Copy : DataPackageOperation.Link;
                e.Handled = true;
                Finish("dropped");
                if (window.AppViewModel is not { } app) return;
                if (overStrip)
                {
                    Log.Debug($"drop areas: {files.Count} item(s) from the side bar dropped on the strip for the phone");
                    PhoneReading.OfferBatch(app, files);
                    return;
                }
                // On "Open": as a drop on the document always did - the pictures go into it, the text files open.
                Log.Debug($"drop areas: {files.Count} item(s) from the side bar dropped on the editing area");
                await app.EditorViewModel.InsertLocalImagesAsync(files.Where(FileTypeHelper.IsImageFile).ToList());
                foreach (var file in files.Where(FileTypeHelper.IsEditableTextFile)) app.FileViewModel.OpenFileCommand.Execute(file);
            }
            catch (Exception ex) { Log.Debug($"drop areas: the drop from the side bar: {ex}"); }
        }

        // -------------------------------------------------------------------------------------------- the areas

        private double Scale => window.RootGrid.XamlRoot?.RasterizationScale ?? window.ScalingFactor;

        /// <summary>The editing area: where the documents show (under the tab strip, beside the side bar, above the status
        /// bar). None while the window shows something else (the settings).</summary>
        private FrameworkElement Area()
        {
            if (area is { IsLoaded: true, ActualWidth: > 0, ActualHeight: > 0 } known && known.XamlRoot != null) return known;
            return area = Find(window.RootGrid);

            static FrameworkElement Find(DependencyObject parent)
            {
                var count = VisualTreeHelper.GetChildrenCount(parent);
                for (var i = 0; i < count; i++)
                {
                    var child = VisualTreeHelper.GetChild(parent, i);
                    if (child is Typedown.Core.Controls.EditorContainer { ActualWidth: > 0, ActualHeight: > 0 } found) return found;
                    if (Find(child) is { } deeper) return deeper;
                }
                return null;
            }
        }

        /// <summary>The layer put where the editing area is now (the side bar at either side, any width, hidden). False
        /// when there is none.</summary>
        private bool Place()
        {
            if (Area() is not { } editing) return false;
            if (overlay.Parent == null) window.RootGrid.Children.Add(overlay);
            var at = editing.TransformToVisual(window.RootGrid).TransformBounds(new global::Windows.Foundation.Rect(0, 0, editing.ActualWidth, editing.ActualHeight));
            overlay.Margin = new Thickness(at.X, at.Y, 0, 0);
            overlay.Width = at.Width;
            overlay.Height = at.Height;
            return true;
        }

        private (int Left, int Top, int Right, int Bottom)? AreaOnScreen()
        {
            if (Area() is not { } editing) return null;
            var at = editing.TransformToVisual(window.RootGrid).TransformBounds(new global::Windows.Foundation.Rect(0, 0, editing.ActualWidth, editing.ActualHeight));
            var origin = new POINT();
            ClientToScreen(window.Handle, ref origin);
            var scale = Scale;
            return (origin.x + (int)Math.Round(at.X * scale), origin.y + (int)Math.Round(at.Y * scale),
                origin.x + (int)Math.Round((at.X + at.Width) * scale), origin.y + (int)Math.Round((at.Y + at.Height) * scale));
        }

        private void Show(int x, int y)
        {
            if (shown) return;
            if (!Place()) return;
            open.Visibility = openOffered ? Visibility.Visible : Visibility.Collapsed;
            overlay.Visibility = Visibility.Visible;
            areas.Visibility = Visibility.Visible;
            shown = true;
            lit = null;
            Trace("show", x, y);
        }

        private void Hide(string why, int x = 0, int y = 0)
        {
            if (!shown) return;
            shown = false;
            lit = null;
            areas.Visibility = Visibility.Collapsed;
            // From another program nothing of the layer is left; for the side bar's drag the clear layer stays to its end.
            if (sideBar == null) overlay.Visibility = Visibility.Collapsed;
            Trace("hide", x, y);
            Log.Debug($"drop areas: hidden ({why})");
        }

        // Leaving waited out: crossing from one of the window's child windows to the next is a leave and an enter.
        private void LeaveSoon(string why)
        {
            if (!shown && sideBar == null) { active = false; return; }
            leaving ??= window.DispatcherQueue.CreateTimer();
            leaving.IsRepeating = false;
            leaving.Interval = TimeSpan.FromMilliseconds(90);
            leaving.Tick -= OnLeft;
            leaving.Tick += OnLeft;
            leavingWhy = why;
            leaving.Start();
        }

        private string leavingWhy;

        private void OnLeft(DispatcherQueueTimer timer, object args)
        {
            // Nothing out of a timer's callback.
            try
            {
                Hide(leavingWhy);
                if (sideBar == null) active = false;
            }
            catch (Exception ex) { Log.Debug($"drop areas: leaving: {ex.Message}"); }
        }

        private void Finish(string why)
        {
            leaving?.Stop();
            watching?.Stop();
            Hide(why);
            if (sideBar != null) Trace("disarmed", 0, 0);
            sideBar = null;
            active = false;
            try
            {
                overlay.IsHitTestVisible = false;
                overlay.AllowDrop = false;
                overlay.Background = null;
                overlay.Visibility = Visibility.Collapsed;
            }
            catch (Exception ex) { Log.Debug($"drop areas: not put away: {ex.Message}"); }
        }

        // A drag whose end nobody said (given up in another program, a drop target that never heard of it): once the
        // mouse buttons are up there is no drag, and the areas go.
        private void Watch()
        {
            buttonUp = 0;
            // Only Esc held down from here on counts (the key's state, not "pressed since it was last asked": an Esc
            // pressed minutes before put the areas of the next drag away at once, DS04 after DS03).
            GetAsyncKeyState(0x1B);
            watching ??= window.DispatcherQueue.CreateTimer();
            watching.IsRepeating = true;
            watching.Interval = TimeSpan.FromMilliseconds(50);
            watching.Tick -= OnWatch;
            watching.Tick += OnWatch;
            watching.Start();
        }

        private void OnWatch(DispatcherQueueTimer timer, object args)
        {
            try
            {
                if (!active && sideBar == null) { timer.Stop(); return; }
                // The keys' and buttons' state is this app's to read only while one of its windows is in front: a drag from
                // Explorer has Explorer in front, and there the state reads as nothing pressed - the button "up" for a
                // second while the drag was held still put the areas away under it (a reader on 1.4.5.20, DS15). The end
                // of a drag from another program is said by OLE itself (Leave, Drop); this watch is for a side bar's.
                if (!OursInFront())
                {
                    buttonUp = 0;
                    return;
                }
                // Esc gives a drag up. A side bar's drag given up says so only once the button is let go (no leave, and its
                // end comes then): the areas stayed lit under a drag that was over (DS13). Put away at the key.
                if (sideBar != null && (GetAsyncKeyState(0x1B) & 0x8000) != 0)
                {
                    if (shown || overlay.IsHitTestVisible) { Log.Debug("drop areas: Esc during the side bar's drag: put away"); Finish("Esc"); }
                    return;
                }
                var down = (GetAsyncKeyState(0x01) & 0x8000) != 0 || (GetAsyncKeyState(0x02) & 0x8000) != 0;
                buttonUp = down ? 0 : buttonUp + 1;
                if (buttonUp < 18) return;
                // A side bar's drag says its own end (DropCompleted) a moment after the button is up: only what is still
                // here after that is put away.
                Log.Debug("drop areas: the mouse buttons are up and the drag's end was not said: put away");
                Finish("no drag any more");
            }
            catch (Exception ex) { Log.Debug($"drop areas: watching for the drag's end: {ex.Message}"); }
        }

        // The area under the pointer in the accent colour; the other in the page's own colour with the accent's border.
        // The words in a colour read against each (the app's theme, a custom theme's page and Windows' own light or dark
        // need not agree: nothing here is taken from a theme resource).
        // How much of the accent is in an area's fill, over the page: the one under the pointer a light tint, the other
        // barely one - not a block of colour (the user, 2026-12-09: "a big solid block, too loud").
        internal const double LitShare = 0.14, IdleShare = 0.04;

        /// <summary>The page with this share of the accent in it (what a translucent accent over the page looks like).</summary>
        internal static global::Windows.UI.Color Tint(global::Windows.UI.Color page, global::Windows.UI.Color accent, double share)
        {
            byte Mix(byte p, byte a) => (byte)Math.Round(p + (a - p) * share);
            return global::Windows.UI.Color.FromArgb(0xFF, Mix(page.R, accent.R), Mix(page.G, accent.G), Mix(page.B, accent.B));
        }

        private void Light(bool overStrip, int x = 0, int y = 0)
        {
            if (lit == overStrip) return;
            lit = overStrip;
            var (accent, page) = Colors();
            void Paint(Border zone, TextBlock label, FontIcon icon, bool on)
            {
                // A tint of the accent over the page; the border the accent itself, thin - solid and a little wider under the
                // pointer, faint on the other; the words in the theme's text colour (or white / near black where that does not
                // read), the icon in the accent where it reads.
                var fill = Tint(page, accent, on ? LitShare : IdleShare);
                zone.Background = new SolidColorBrush(fill);
                zone.BorderBrush = new SolidColorBrush(on ? accent : global::Windows.UI.Color.FromArgb(0x80, accent.R, accent.G, accent.B));
                zone.BorderThickness = new Thickness(on ? 2 : 1);
                var words = WordsOn(fill);
                label.Foreground = new SolidColorBrush(words);
                icon.Foreground = new SolidColorBrush(Contrast(accent, fill) >= 3 ? accent : words);
                label.FontWeight = on ? Microsoft.UI.Text.FontWeights.SemiBold : Microsoft.UI.Text.FontWeights.Normal;
                AutomationProperties.SetItemStatus(label, on ? "lit" : "");
            }
            Paint(open, openLabel, openIcon, !overStrip);
            Paint(strip, stripLabel, stripIcon, overStrip);
            Trace(overStrip ? "strip" : "open", x, y);
        }

        private static global::Windows.UI.Color SystemAccent()
        {
            try { return new global::Windows.UI.ViewManagement.UISettings().GetColorValue(global::Windows.UI.ViewManagement.UIColorType.Accent); }
            catch (Exception) { return Microsoft.UI.Colors.DodgerBlue; }
        }

        /// <summary>
        /// The theme's colours, read at each drag (a theme changed since is the next drag's): its accent as the rest of the
        /// app takes it - a custom theme's own (built in or the reader's, ThemeFiles), else Windows' - and its page, the
        /// editor's background (Common.GetPageBackground). Not SystemAccentColor and a fixed white: the areas were blue and
        /// white over Dracula's purple and dark page (the user, 2026-12-09).
        /// </summary>
        private (global::Windows.UI.Color Accent, global::Windows.UI.Color Page) Colors()
        {
            var accent = SystemAccent();
            var page = Microsoft.UI.Colors.White;
            try
            {
                var custom = ThemeFiles.Find(window.AppViewModel?.SettingsViewModel?.CustomTheme);
                if (ThemeFiles.Brush(custom?.Accent) is SolidColorBrush themed) accent = themed.Color;
                if (window.AppViewModel?.ServiceProvider is { } services) page = services.GetPageBackground();
            }
            catch (Exception ex) { Log.Debug($"drop areas: the theme's colours: {ex.Message}"); }
            return (global::Windows.UI.Color.FromArgb(0xFF, accent.R, accent.G, accent.B), page);
        }

        /// <summary>The words on an area's fill: the theme's own text colour when it reads there (4.5 to 1), else white or
        /// near black.</summary>
        private global::Windows.UI.Color WordsOn(global::Windows.UI.Color page)
        {
            try
            {
                var custom = ThemeFiles.Find(window.AppViewModel?.SettingsViewModel?.CustomTheme);
                if (ThemeFiles.Brush(custom?.Foreground) is SolidColorBrush text && Contrast(text.Color, page) >= 4.5)
                    return global::Windows.UI.Color.FromArgb(0xFF, text.Color.R, text.Color.G, text.Color.B);
            }
            catch (Exception ex) { Log.Debug($"drop areas: the theme's text colour: {ex.Message}"); }
            return Readable(page);
        }

        private static double Luminance(global::Windows.UI.Color c)
        {
            static double Channel(byte v) { var x = v / 255.0; return x <= 0.03928 ? x / 12.92 : Math.Pow((x + 0.055) / 1.055, 2.4); }
            return 0.2126 * Channel(c.R) + 0.7152 * Channel(c.G) + 0.0722 * Channel(c.B);
        }

        private static double Contrast(global::Windows.UI.Color a, global::Windows.UI.Color b)
        {
            var (x, y) = (Luminance(a), Luminance(b));
            return (Math.Max(x, y) + 0.05) / (Math.Min(x, y) + 0.05);
        }

        /// <summary>White or near black, whichever reads better on the colour (by contrast ratio).</summary>
        internal static global::Windows.UI.Color Readable(global::Windows.UI.Color on)
        {
            static double Channel(byte v) { var c = v / 255.0; return c <= 0.03928 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4); }
            var luminance = 0.2126 * Channel(on.R) + 0.7152 * Channel(on.G) + 0.0722 * Channel(on.B);
            // Contrast with white is 1.05 / (L + 0.05), with near black about (L + 0.05) / 0.06.
            return 1.05 / (luminance + 0.05) >= (luminance + 0.05) / 0.06
                ? Microsoft.UI.Colors.White : global::Windows.UI.Color.FromArgb(0xFF, 0x1A, 0x1A, 0x1A);
        }

#if AUTOMATION_TEST_HOST
        // Every change of what the areas show, with when and where the pointer was (phone.dropTrace): shown, hidden, which
        // one lit, the layer for a side bar's drag put down and taken away. A case reads it to see that nothing changed but
        // at the editing area's edge.
        private static readonly List<string> trace = new();
        private static readonly System.Diagnostics.Stopwatch traceClock = System.Diagnostics.Stopwatch.StartNew();

        internal static void ClearTrace() { lock (trace) trace.Clear(); }

        /// <summary>The trace as JSON: {"events": ["ms|what|x,y", …], "area": [left, top, right, bottom] of the window
        /// asked about (screen pixels), "strip": its height in pixels, "colors": the colours the areas are drawn in}.</summary>
        internal string TraceJson()
        {
            var px = AreaOnScreen();
            var (accent, page) = Colors();
            var themeAccent = accent;
            var litFill = Tint(page, accent, LitShare);
            var idleFill = Tint(page, accent, IdleShare);
            static string Hex(global::Windows.UI.Color c) => $"#{c.R:X2}{c.G:X2}{c.B:X2}";
            var o = new System.Text.Json.Nodes.JsonObject
            {
                ["area"] = px is { } r ? new System.Text.Json.Nodes.JsonArray(r.Left, r.Top, r.Right, r.Bottom) : null,
                ["strip"] = (int)Math.Round(StripHeight * Scale),
                ["shown"] = shown, ["armed"] = sideBar != null, ["active"] = active,
                ["colors"] = new System.Text.Json.Nodes.JsonObject
                {
                    // The accent the theme gives (before it is made darker or lighter for its words), Windows' own.
                    ["theme"] = Hex(themeAccent), ["system"] = Hex(SystemAccent()),
                    ["accent"] = Hex(accent), ["page"] = Hex(page),
                    // The fills (the accent's share in them) and the words on each.
                    ["litFill"] = Hex(litFill), ["idleFill"] = Hex(idleFill), ["litShare"] = LitShare, ["idleShare"] = IdleShare,
                    ["onLit"] = Hex(WordsOn(litFill)), ["onIdle"] = Hex(WordsOn(idleFill)),
                },
            };
            lock (trace) o["events"] = new System.Text.Json.Nodes.JsonArray(trace.Select(t => (System.Text.Json.Nodes.JsonNode)t).ToArray());
            return o.ToJsonString();
        }
#endif

        private void Trace(string what, int x, int y)
        {
#if AUTOMATION_TEST_HOST
            lock (trace)
            {
                if (trace.Count < 5000) trace.Add($"{traceClock.ElapsedMilliseconds}|{what}|{x},{y}");
            }
#endif
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct POINT { public int x, y; }

        [DllImport("user32.dll", ExactSpelling = true)]
        private static extern bool ClientToScreen(IntPtr hWnd, ref POINT point);

        [DllImport("user32.dll", ExactSpelling = true)]
        private static extern short GetAsyncKeyState(int vKey);

        [DllImport("user32.dll", ExactSpelling = true)]
        private static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll", ExactSpelling = true)]
        private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);

        private static readonly uint ownProcess = (uint)Environment.ProcessId;

        private static bool OursInFront()
        {
            var front = GetForegroundWindow();
            return front != IntPtr.Zero && GetWindowThreadProcessId(front, out var process) != 0 && process == ownProcess;
        }
    }
}
#endif
