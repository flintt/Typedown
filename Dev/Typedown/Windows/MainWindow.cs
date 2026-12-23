using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI;
using Microsoft.UI.Input;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reactive.Disposables;
using System.Reactive.Linq;
using System.Threading;
using System.Threading.Tasks;
using Typedown.Core;
using Typedown.Core.Controls;
using Typedown.Core.Enums;
using Typedown.Core.Interfaces;
using Typedown.Core.Utilities;
using Typedown.Core.ViewModels;
using Typedown.Services;
using Typedown.Utilities;
using Windows.Globalization;
using Windows.Graphics;

namespace Typedown.Windows
{
    /// <summary>
    /// A document window: a WinUI 3 window (it was an XAML Islands XamlWindow) whose content reaches into the title bar.
    /// The system draws the caption buttons; the areas the controls mark with WindowChrome.Drag become the caption,
    /// dragged and double-clicked by the system.
    /// </summary>
    public class MainWindow : Window
    {
        private static readonly List<MainWindow> allWindows = new();

        /// <summary>The windows open, oldest first; a window leaves the list as it closes.</summary>
        public static IReadOnlyList<MainWindow> AllWindows => allWindows.ToList();

        /// <summary>The window an element is shown in.</summary>
        public static MainWindow GetWindow(UIElement element) =>
            element?.XamlRoot == null ? null : allWindows.FirstOrDefault(w => w.RootControl?.XamlRoot == element.XamlRoot);

        public IServiceScope ServiceScope { get; private set; } = Injection.ServiceProvider.CreateScope();

        public AppViewModel AppViewModel => ServiceProvider.GetService<AppViewModel>();

        public RootControl RootControl { get; private set; } = new();

        /// <summary>
        /// The window's content: a grid around the RootControl, as XamlUI's window had it. AppContentDialog shows itself
        /// by joining it, over the content; controls find their window's view model through its DataContext
        /// (InjectionExtensions), and it carries the theme, so a dialog shown in it is themed with the window.
        /// </summary>
        private readonly Microsoft.UI.Xaml.Controls.Grid rootGrid = new();

        /// <summary>The window's root: what is laid over the whole window goes in it (the drop areas while files are dragged over).</summary>
        internal Microsoft.UI.Xaml.Controls.Grid RootGrid => rootGrid;

        public IServiceProvider ServiceProvider => ServiceScope?.ServiceProvider;

        public KeyboardAccelerator KeyboardAccelerator => ServiceProvider?.GetService<IKeyboardAccelerator>() as KeyboardAccelerator;

        public WindowService WindowService => ServiceProvider?.GetService<IWindowService>() as WindowService;

        public CompositeDisposable disposables = new();

        public Timer checkActiveTimer;

        /// <summary>The native window.</summary>
        public nint Handle { get; }

        /// <summary>Physical pixels per view pixel at the window's monitor.</summary>
        public double ScalingFactor => Handle == 0 ? 1 : Math.Max(96, PInvoke.GetDpiForWindow(Handle)) / 96.0;

        public bool IsActive { get; private set; }

        static MainWindow()
        {
            WindowChrome.WindowHandleOf = element => GetWindow(element)?.Handle ?? 0;
            // The session written while open (the save timer's) only with one window, not closing: it is the tabs of the
            // last window closed, and two windows would each write their own (SessionMemory.MayWriteWhileOpen).
            Core.Services.SessionMemory.MayWriteWhileOpen = () =>
            {
                var open = allWindows.Where(w => !w.IsGoingAway).ToList();
                return open.Count == 1 && !open[0].isClosing;
            };
        }

        public MainWindow()
        {
            // The window, its services' scope and its content (RootControl, built by the field initialisers) made.
            StartupTiming.Reached("window object");
            Handle = WinRT.Interop.WindowNative.GetWindowHandle(this);
            allWindows.Add(this);
            // Its thread watched, in every build: a block of 2 s or more is logged (locally only) with what came before it.
            UiWatchdog.Watch(DispatcherQueue, "window " + allWindows.Count);
            TrySetPrimaryLanguage();
            StartupTiming.Reached("window language");
            // Applied again whenever the setting changes: the windows and dialogs opened after it then come up
            // in the new language, and the settings say which parts still need the program restarted.
            disposables.Add(AppViewModel.SettingsViewModel.WhenPropertyChanged(nameof(SettingsViewModel.Language)).Subscribe(_ => TrySetPrimaryLanguage()));
            Title = Config.AppName;
            ExtendsContentIntoTitleBar = true;
            SetAppIcon();
            UpdateMinimumSize();
            InitializeComponent();
        }

        private double minimumSizeScale;

        // The smallest window, 480 x 300 in the monitor's scale. Set again when the window moves to a monitor of another
        // scale: set once at start, it stayed in the first monitor's (the old host recomputed it on every
        // WM_GETMINMAXINFO).
        private void UpdateMinimumSize()
        {
            var scale = ScalingFactor;
            if (scale == minimumSizeScale || AppWindow.Presenter is not OverlappedPresenter presenter) return;
            presenter.PreferredMinimumWidth = (int)(480 * scale);
            presenter.PreferredMinimumHeight = (int)(300 * scale);
            minimumSizeScale = scale;
        }

        private void InitializeComponent()
        {
            rootGrid.DataContext = AppViewModel;
            rootGrid.ActualThemeChanged += (_, _) => UpdateFrameColors();
            rootGrid.Children.Add(RootControl);
            Content = rootGrid;
            RootControl.Loaded += OnLoaded;
            RootControl.LayoutUpdated += (_, _) =>
            {
                UpdateCaptionRegions();
                // A menu, flyout or tooltip opening is laid out first: it takes the interface's language tag before it is drawn.
                // A layout pass can still come after the window closed and let go of its root control (OnClosed): nothing then
                // (Q02, a window closed as it opened: unhandled NullReferenceException).
                UiLanguage.StampOpenPopups(RootControl?.XamlRoot);
            };
            Activated += OnActivated;
            AppWindow.Changed += OnAppWindowChanged;
            AppWindow.Closing += OnClosing;
            Closed += OnClosed;
            WindowChrome.DragAreasChanged += OnDragAreasChanged;
            InitializeBinding();
            checkActiveTimer = new(CheckActiveTimerCallback, null, TimeSpan.FromSeconds(0), TimeSpan.FromSeconds(1));
            LastActive ??= this;
        }

        /// <summary>Shown where the window was last (or centred at its first size), and activated.</summary>
        public void Start()
        {
            // Kept off the screen until its content has drawn its first frame: shown at once, the window was black for a
            // frame before XAML drew in it (a reader's report, a black flash at every start; SF04 saw the editor's area
            // dark some 20 ms after the window came up). Shown again after a second whatever happens.
            SetCloaked(true);
            ShowAfterFirstFrame();
            if (!this.ShowWindowWithSavedPlacement())
            {
                var size = new SizeInt32((int)(1130 * ScalingFactor), (int)(700 * ScalingFactor));
                var area = DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Primary).WorkArea;
                AppWindow.MoveAndResize(new RectInt32(area.X + (area.Width - size.Width) / 2, area.Y + (area.Height - size.Height) / 2, size.Width, size.Height));
            }
            Activate();
            if (Config.WindowsBuild < 22000) KeepTopEdgeInClientArea();
            WatchEndSession();
        }

        // ---- Windows signing out or shutting down ----

        private SubclassProc endSessionProc;

        /// <summary>
        /// Windows signing out, shutting down or restarting (WM_QUERYENDSESSION, then WM_ENDSESSION; an installer's Restart
        /// Manager too): the session and the caret places written now. Nothing handled it, and the process was ended with
        /// the session of the last close - the tabs opened since not brought back (the audit of 2026-12-23, P13). Unsaved
        /// documents' backups are the save timer's, every few seconds, as before.
        /// </summary>
        private void WatchEndSession()
        {
            if (endSessionProc != null || Handle == 0) return;
            endSessionProc = (hwnd, msg, wParam, lParam, id, data) =>
            {
                if (msg == 0x0011 /* WM_QUERYENDSESSION */ || msg == 0x0016 /* WM_ENDSESSION */ && wParam != 0)
                    WriteForEndSession(msg == 0x0011 ? "WM_QUERYENDSESSION" : "WM_ENDSESSION", (long)lParam);
                return DefSubclassProc(hwnd, msg, wParam, lParam);
            };
            SetWindowSubclass(Handle, endSessionProc, 2, 0);
        }

        private void WriteForEndSession(string message, long reason)
        {
            try
            {
                // The window the reader was in writes the session (as the last one closed would): each window is told.
                var writer = LastActive != null && !LastActive.IsGoingAway ? LastActive : allWindows.FirstOrDefault(w => !w.IsGoingAway);
                if (writer == this) AppViewModel?.TabsViewModel?.SaveSession();
                Core.Services.CursorMemory.Flush();
                Log.Debug($"windows session ending ({message}, reason 0x{reason:x}): {(writer == this ? "the session and the caret places written" : "the caret places written")}");
            }
            catch (Exception ex) { Log.WriteLocal("EndSession", ex.ToString()); }
        }

        private void SetCloaked(bool cloaked)
        {
            uint value = cloaked ? 1u : 0u;
            var result = PInvoke.DwmSetWindowAttribute(Handle, PInvoke.DwmWindowAttribute.DWMWA_CLOAK, ref value, sizeof(uint));
            if (result != 0) Log.Debug($"window: cloak {cloaked} refused (0x{result:x8})");
        }

        // The window kept off the screen until its content has been drawn: shown at once it was black, and then white but
        // for the caption buttons, for a frame or more before XAML drew in it (a reader's black flash; SF04, SF05, the
        // reader's Sepia start on hp88). Not by counting frames or waiting a set time - machines differ, and XAML draws a
        // frame only when something changes: six frames took 1.3 s on hp88, the window up that much later than in 1.4.1.10.
        // By events: the window's thread is busy restoring the session until its editor control has loaded, and the
        // content cannot reach the screen before; once the editor says it has loaded, the next frame rendered with it
        // (Rendered: handed to the compositor) brings the window up. Two seconds only as a guard, if those never come.
        // A window closed before it came up lets go of all of it (StopShowing): its guard timer fired after the close and
        // touched what the close had taken away - an exception out of a timer's callback ends the process (hp job 91).
        private void ShowAfterFirstFrame()
        {
            var shown = false;
            var clock = Stopwatch.StartNew();
            var guard = DispatcherQueue.CreateTimer();
            bool Stop()
            {
                if (shown) return false;
                shown = true;
                guard.Stop();
                global::Typedown.Controls.MarkdownEditor.ControlLoaded -= OnEditorLoaded;
                CompositionTarget.Rendered -= OnRendered;
                return true;
            }
            void Show(string why)
            {
                if (!Stop() || closed) return;
                SetCloaked(false);
                Log.Debug($"window: on screen after {why}, {clock.ElapsedMilliseconds} ms");
                // Brought to the front as it appears: activated while still hidden (Start), the foreground could go
                // elsewhere meanwhile - the Start menu closing, a click - and the window came up behind, its taskbar
                // button there first, and to the front only when the editor took the keyboard later (a reader, hp88).
                if (PInvoke.GetForegroundWindow() != Handle)
                {
                    Log.Debug("window: not in front as it appeared; activated");
                    Activate();
                }
            }
            stopShowing = () => Stop();
            void OnRendered(object sender, RenderedEventArgs e) => Show("its content drawn");
            void WaitForFrame()
            {
                if (shown || closed) return;
                CompositionTarget.Rendered -= OnRendered;
                CompositionTarget.Rendered += OnRendered;
                // A frame drawn with the content, even if nothing else changes now.
                RootControl?.InvalidateArrange();
            }
            void OnEditorLoaded(IServiceProvider provider)
            {
                if (provider == ServiceProvider) DispatcherQueue.TryEnqueueSafe(WaitForFrame);
            }
            global::Typedown.Controls.MarkdownEditor.ControlLoaded += OnEditorLoaded;
            // Loaded already (a window made again around the same services): no event to wait for.
            if (global::Typedown.Controls.MarkdownEditor.Of(ServiceProvider) is { IsLoaded: true }) WaitForFrame();
            guard.Interval = TimeSpan.FromSeconds(2);
            guard.IsRepeating = false;
            guard.TickSafe((_, _) => Show("two seconds waited for it"));
            guard.Start();
        }

        /// <summary>The coming up on screen given up (the window closed first); null once there is nothing to give up.</summary>
        private Action stopShowing;

        public void InitializeBinding()
        {
            // The theme in force, as the editor and the panels have it: a custom theme's base, else the built-in setting.
            // Following the built-in setting alone left the window (its menus) light under a dark custom theme whenever
            // the two settings disagreed - a theme file whose "base" was edited, or settings written elsewhere.
            disposables.Add(AppViewModel.SettingsViewModel.WhenPropertyChanged(nameof(SettingsViewModel.AppTheme))
                .Merge(AppViewModel.SettingsViewModel.WhenPropertyChanged(nameof(SettingsViewModel.CustomTheme)))
                .Select(_ => AppViewModel.SettingsViewModel.EffectiveTheme)
                .StartWith(AppViewModel.SettingsViewModel.EffectiveTheme)
                .Subscribe(SetTheme));
            disposables.Add(AppViewModel.UIViewModel.WhenPropertyChanged(nameof(UIViewModel.MainWindowTitle)).Cast<string>().StartWith(AppViewModel.UIViewModel.MainWindowTitle).Subscribe(SetTitle));
            disposables.Add(AppViewModel.FileViewModel.NewWindowCommand.OnExecute.Subscribe(path => Utilities.Common.OpenNewWindow(new string[] { path }, forceNewWindow: true)));
            disposables.Add(AppViewModel.SettingsViewModel.WhenPropertyChanged(nameof(SettingsViewModel.UseMicaEffect)).Cast<bool>().StartWith(AppViewModel.SettingsViewModel.UseMicaEffect).Subscribe(EnableMicaEffect));
            disposables.Add(AppViewModel.SettingsViewModel.WhenPropertyChanged(nameof(SettingsViewModel.Topmost)).Cast<bool>().StartWith(AppViewModel.SettingsViewModel.Topmost).Subscribe(SetTopmost));
            disposables.Add(AppViewModel.UIViewModel.WhenPropertyChanged(nameof(UIViewModel.IsFullScreen)).Cast<bool>().Subscribe(SetFullScreen));
        }

        private void SetTheme(AppTheme theme)
        {
            var requested = theme switch
            {
                AppTheme.Light => ElementTheme.Light,
                AppTheme.Dark => ElementTheme.Dark,
                AppTheme.Black => ElementTheme.Dark,
                _ => ElementTheme.Default,
            };
            rootGrid.RequestedTheme = requested;
            UpdateFrameColors();
        }

        /// <summary>
        /// The caption buttons and the frame in the content's actual theme: after the theme setting changes, and when
        /// Windows switches between light and dark while the app follows it (rootGrid's ActualThemeChanged) - set only
        /// from the setting, the buttons kept the colours of the theme the app started in (a dark X on dark, TH04).
        /// </summary>
        private void UpdateFrameColors()
        {
            // The caption buttons are the system's: given the content's colours, light or dark.
            var dark = rootGrid.ActualTheme == ElementTheme.Dark;
            micaBackdrop?.SetDark(dark);
            // The frame the system draws (the top edge on Windows 10, the border on Windows 11) in the same theme, as
            // XamlUI's window did; it follows the system's theme otherwise.
            uint darkFrame = dark ? 1u : 0u;
            PInvoke.DwmSetWindowAttribute(Handle, Config.WindowsBuild >= 18985 ? PInvoke.DwmWindowAttribute.DWMWA_USE_IMMERSIVE_DARK_MODE : (PInvoke.DwmWindowAttribute)19, ref darkFrame, sizeof(uint));
            var bar = AppWindow.TitleBar;
            bar.ButtonBackgroundColor = Colors.Transparent;
            bar.ButtonInactiveBackgroundColor = Colors.Transparent;
            bar.ButtonForegroundColor = dark ? Colors.White : Colors.Black;
            bar.ButtonHoverForegroundColor = dark ? Colors.White : Colors.Black;
            bar.ButtonHoverBackgroundColor = dark ? global::Windows.UI.Color.FromArgb(0x20, 0xFF, 0xFF, 0xFF) : global::Windows.UI.Color.FromArgb(0x20, 0, 0, 0);
            bar.ButtonPressedBackgroundColor = dark ? global::Windows.UI.Color.FromArgb(0x30, 0xFF, 0xFF, 0xFF) : global::Windows.UI.Color.FromArgb(0x30, 0, 0, 0);
            bar.ButtonInactiveForegroundColor = dark ? global::Windows.UI.Color.FromArgb(0x80, 0xFF, 0xFF, 0xFF) : global::Windows.UI.Color.FromArgb(0x80, 0, 0, 0);
        }

        private void SetTitle(string title)
        {
            Title = title;
        }

        // Borderless full screen (upstream #11): the system's full-screen presenter covers the monitor and hides the caption
        // buttons; the in-app caption and menu bar hide through RootControl/MainPage. Leaving it puts the window back as it was.
        private void SetFullScreen(bool enable)
        {
            try
            {
                AppWindow.SetPresenter(enable ? AppWindowPresenterKind.FullScreen : AppWindowPresenterKind.Overlapped);
                if (!enable) SetTopmost(AppViewModel.SettingsViewModel.Topmost);
            }
            catch (Exception ex)
            {
                Log.WriteLocal("FullScreen", ex.ToString());
            }
        }

        private void SetTopmost(bool topmost)
        {
            if (AppWindow.Presenter is OverlappedPresenter presenter)
                presenter.IsAlwaysOnTop = topmost;
        }

        // Mica in the app's theme, not Windows' (Core's AppBackdrop, shared with the app's own menus in popups).
        private Typedown.Core.Utilities.AppBackdrop micaBackdrop;

        private void EnableMicaEffect(bool enable)
        {
            try
            {
                micaBackdrop = enable && Config.IsMicaSupported ? new Typedown.Core.Utilities.AppBackdrop(Typedown.Core.Utilities.AppBackdrop.Kind.Mica, rootGrid.ActualTheme == ElementTheme.Dark) : null;
                micaBackdrop?.SetActive(IsActive);
                SystemBackdrop = micaBackdrop;
                RootControl.Background = SystemBackdrop != null ? new SolidColorBrush(Colors.Transparent) : null;
                RootControl.ShowWindowBackground(SystemBackdrop == null);
            }
            catch (Exception ex)
            {
                Log.WriteLocal("MicaEffect", $"enable={enable} IsMicaSupported={Config.IsMicaSupported} build={Config.WindowsBuild} OS={Environment.OSVersion.VersionString}\n{ex}");
                micaBackdrop = null;
                SystemBackdrop = null;
                RootControl.Background = null;
                RootControl.ShowWindowBackground(true);
            }
        }

        [System.Runtime.InteropServices.DllImport("kernel32.dll")]
        private static extern nint GetModuleHandleW(nint name);

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern nint LoadImageW(nint instance, nint name, uint type, int width, int height, uint load);

        /// <summary>
        /// The exe's own icon on the window: Alt+Tab, the taskbar button and the system menu show it. XamlUI registered
        /// its window class with it; a WinUI 3 window has no icon unless it is given one. The compiler embeds the
        /// ApplicationIcon as resource 32512.
        /// </summary>
        private void SetAppIcon()
        {
            try
            {
                var icon = LoadImageW(GetModuleHandleW(0), 32512, 1 /* IMAGE_ICON */, 0, 0, 0x0040 /* LR_DEFAULTSIZE */ | 0x8000 /* LR_SHARED */);
                if (icon != 0) AppWindow.SetIcon(Microsoft.UI.Win32Interop.GetIconIdFromIcon(icon));
                else Log.Debug("window icon: the exe has no icon 32512");
            }
            catch (Exception ex)
            {
                Log.Debug($"window icon: {ex.Message}");
            }
        }

        // ---- the top edge on Windows 10 ----

        private delegate nint SubclassProc(nint hwnd, uint msg, nint wParam, nint lParam, nuint id, nuint data);

        [System.Runtime.InteropServices.DllImport("comctl32.dll")]
        private static extern bool SetWindowSubclass(nint hwnd, SubclassProc proc, nuint id, nuint data);

        [System.Runtime.InteropServices.DllImport("comctl32.dll")]
        private static extern nint DefSubclassProc(nint hwnd, uint msg, nint wParam, nint lParam);

        [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
        private static extern nint FindWindowEx(nint parent, nint after, string className, string windowName);

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool GetClientRect(nint hwnd, out PInvokeRect rect);

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool GetWindowRect(nint hwnd, out PInvokeRect rect);

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool ScreenToClient(nint hwnd, ref PInvokePoint point);

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool SetWindowPos(nint hwnd, nint after, int x, int y, int width, int height, uint flags);

        private struct PInvokeRect { public int Left, Top, Right, Bottom; }

        private struct PInvokePoint { public int X, Y; }

        private SubclassProc topEdgeProc;

        /// <summary>
        /// On Windows 10 the window lays its content (the DesktopChildSiteBridge child window) one pixel below its top
        /// and paints that row itself, white whatever the theme: a dialog's smoke stopped short of it and it stayed light
        /// under a dark theme. XamlUI's window let the content draw the top row too. Here every position the window gives
        /// its content is taken one pixel up and made one taller (WM_WINDOWPOSCHANGING of the content window), and the
        /// content is put there once now. Windows 11 draws a border around every window instead, in the frame's theme
        /// (SetTheme).
        /// </summary>
        private void KeepTopEdgeInClientArea()
        {
            var bridge = FindWindowEx(Handle, 0, "Microsoft.UI.Content.DesktopChildSiteBridge", null);
            if (bridge == 0 || topEdgeProc != null) return;
            topEdgeProc = (hwnd, msg, wParam, lParam, id, data) =>
            {
                if (msg == 0x0046 /* WM_WINDOWPOSCHANGING */)
                {
                    // WINDOWPOS: hwnd, hwndInsertAfter, x, y, cx, cy, flags.
                    var flags = (uint)System.Runtime.InteropServices.Marshal.ReadInt32(lParam, 32);
                    var noMove = (flags & 0x0002) != 0;
                    var noSize = (flags & 0x0001) != 0;
                    var y = System.Runtime.InteropServices.Marshal.ReadInt32(lParam, 20);
                    var cy = System.Runtime.InteropServices.Marshal.ReadInt32(lParam, 28);
                    if (!noMove && y >= 1 && y <= 2)
                    {
                        System.Runtime.InteropServices.Marshal.WriteInt32(lParam, 20, 0);
                        if (!noSize) System.Runtime.InteropServices.Marshal.WriteInt32(lParam, 28, cy + y);
                    }
                    else if (noMove && !noSize && GetClientRect(Handle, out var client) && TopOf(hwnd) == 0 && cy >= client.Bottom - 2 && cy < client.Bottom)
                        System.Runtime.InteropServices.Marshal.WriteInt32(lParam, 28, client.Bottom);
                }
                return DefSubclassProc(hwnd, msg, wParam, lParam);
            };
            SetWindowSubclass(bridge, topEdgeProc, 1, 0);
            if (TopOf(bridge) is var top && top >= 1 && top <= 2 && GetWindowRect(bridge, out var at))
                // SWP_NOZORDER | SWP_NOACTIVATE | SWP_NOOWNERZORDER: the hook above makes it the top row.
                SetWindowPos(bridge, 0, 0, top, at.Right - at.Left, at.Bottom - at.Top, 0x0004 | 0x0010 | 0x0200);
        }

        private int TopOf(nint child)
        {
            if (!GetWindowRect(child, out var at)) return -1;
            var origin = new PInvokePoint { X = at.Left, Y = at.Top };
            ScreenToClient(Handle, ref origin);
            return origin.Y;
        }

        // ---- the caption areas ----

        private readonly List<WeakReference<FrameworkElement>> dragAreas = new();
        private string lastRegions;

        private void OnDragAreasChanged(FrameworkElement element)
        {
            lock (dragAreas)
            {
                dragAreas.RemoveAll(x => !x.TryGetTarget(out var e) || e == element);
                if (WindowChrome.GetDrag(element)) dragAreas.Add(new WeakReference<FrameworkElement>(element));
            }
            UpdateCaptionRegions();
        }

        // The marked areas of this window that are on screen, in the window's physical pixels, as its caption regions; set
        // again only when they moved.
        private void UpdateCaptionRegions()
        {
            if (RootControl?.XamlRoot == null) return;
            var scale = RootControl.XamlRoot.RasterizationScale;
            var rects = new List<RectInt32>();
            lock (dragAreas)
                foreach (var weak in dragAreas)
                {
                    if (!weak.TryGetTarget(out var e) || e.XamlRoot != RootControl.XamlRoot || !WindowChrome.GetDrag(e) || e.ActualWidth <= 0 || e.ActualHeight <= 0 || !IsShown(e)) continue;
                    try
                    {
                        var at = e.TransformToVisual(null).TransformPoint(new global::Windows.Foundation.Point(0, 0));
                        rects.Add(new RectInt32((int)Math.Round(at.X * scale), (int)Math.Round(at.Y * scale), (int)Math.Round(e.ActualWidth * scale), (int)Math.Round(e.ActualHeight * scale)));
                    }
                    catch (ArgumentException)
                    {
                        // not in the tree any more
                    }
                }
            var key = string.Join(";", rects.Select(r => $"{r.X},{r.Y},{r.Width},{r.Height}"));
            if (key == lastRegions) return;
            lastRegions = key;
            try
            {
                InputNonClientPointerSource.GetForWindowId(AppWindow.Id).SetRegionRects(NonClientRegionKind.Caption, rects.ToArray());
            }
            catch (Exception ex)
            {
                Log.Debug($"caption regions: {ex.Message}");
            }
        }

        private static bool IsShown(FrameworkElement element)
        {
            for (DependencyObject node = element; node != null; node = VisualTreeHelper.GetParent(node))
                if (node is UIElement u && u.Visibility != Visibility.Visible) return false;
            return true;
        }

        // ---- the window's life ----

        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            StartupTiming.Reached("window content loaded");
            SaveWindowPlacementSoon(false);
            AppViewModel.MainWindow = Handle;
            Core.Services.AutomationWindows.Register(AppViewModel, DispatcherQueue);
            UpdateCaptionRegions();
            ApplyElementLanguage();
            // Files dragged from Explorer (Markdown opens, pictures go in): the web view over the editor takes such a drop
            // itself and did nothing with it. The OLE drop targets of the window and its children are wrapped once they
            // are registered, a moment after the content loads (again later, for one registered late).
            _ = DispatcherQueue.RunIdleAsync(_ => Utilities.FileDropTarget.Install(this));
            // A web view made later (a slow start, its browser ended and made again, a print preview) has child windows
            // with the browser's own drop target, which took a drag from Explorer itself: the areas for it went as the
            // pointer came over the page (a reader on 1.4.5.20). Wrapped too, once they are there.
            Utilities.WebViewController.Made -= OnWebViewMade;
            Utilities.WebViewController.Made += OnWebViewMade;
            _ = Task.Delay(2000).ContinueWith(_ => DispatcherQueue.TryEnqueueSafe(() => Utilities.FileDropTarget.Install(this)));
        }

        private void OnWebViewMade(Utilities.WebViewController made)
        {
            if (IsGoingAway) { Utilities.WebViewController.Made -= OnWebViewMade; return; }
            // The browser makes its child windows a moment after the core: looked for at once and twice more.
            foreach (var after in new[] { 0, 500, 2000 })
                _ = Task.Delay(after).ContinueWith(_ => DispatcherQueue.TryEnqueueSafe(() => Utilities.FileDropTarget.Install(this)));
        }

        private void OnAppWindowChanged(AppWindow sender, AppWindowChangedEventArgs args)
        {
            if (args.DidPresenterChange || args.DidSizeChange)
                WindowService?.RaiseWindowStateChanged(Handle);
            if ((args.DidPositionChange || args.DidSizeChange || args.DidPresenterChange) && (RootControl?.IsLoaded ?? false))
                SaveWindowPlacementSoon();
            if (args.DidPresenterChange || args.DidSizeChange) ScheduleEditorLayoutCheck();
            if (args.DidPositionChange || args.DidSizeChange) CloseOpenMenus();
            if (args.DidPositionChange || args.DidSizeChange) UpdateMinimumSize();
            // Any change, not only the presenter's: minimizing raises DidPresenterChange, restoring from the taskbar only
            // a size change, and the low target stayed (MM02, w10 job 501).
            UpdateWebViewMemoryTarget();
        }

        private bool webViewMemoryLow;

        // Settings > General > Release memory when minimized: the editor's web view on the low memory target while the
        // window is minimized - it gives back its caches, up to a gigabyte with a long document - and on the normal one
        // again when the window comes back.
        private void UpdateWebViewMemoryTarget()
        {
            var low = AppWindow.Presenter is OverlappedPresenter { State: OverlappedPresenterState.Minimized }
                && AppViewModel?.SettingsViewModel.ReleaseMemoryWhenMinimized == true;
            if (low == webViewMemoryLow) return;
            try
            {
                var web = (AppViewModel?.MarkdownEditor as global::Typedown.Controls.MarkdownEditor)?.CoreWebView2;
                if (web == null) return;
                web.MemoryUsageTargetLevel = low ? Microsoft.Web.WebView2.Core.CoreWebView2MemoryUsageTargetLevel.Low : Microsoft.Web.WebView2.Core.CoreWebView2MemoryUsageTargetLevel.Normal;
                webViewMemoryLow = low;
                Log.Debug($"web view memory target {(low ? "low (minimized)" : "normal")}");
            }
            catch (Exception ex) { Log.Debug($"web view memory target not set: {ex.Message}"); }
        }

        // A menu open while the window is dragged by its title bar or resized stayed where the window had been: WinUI 3
        // shows menus in windows of their own, which do not follow (the old host closed them on a title-bar click and
        // laid them out again as the window moved). They are closed, as a click anywhere else closes them (MB01).
        private void CloseOpenMenus()
        {
            var root = RootControl?.XamlRoot;
            if (root == null) return;
            foreach (var popup in VisualTreeHelper.GetOpenPopupsForXamlRoot(root))
                if (popup.Child is Microsoft.UI.Xaml.Controls.MenuFlyoutPresenter or Microsoft.UI.Xaml.Controls.FlyoutPresenter)
                    popup.IsOpen = false;
        }

        // A window brought back from the taskbar now and then showed a blank editor (MN02 after full screen, MN03): the
        // window, its content window and XamlRoot.Size were the restored size, but WinUI's own outermost elements (a
        // ScrollViewer and a Border above our content, which it gives the window's size as a fixed Width and Height)
        // still said the minimized 144x31, so everything under them - the editor and its web view at 144x0, the page
        // counting itself hidden and taking no document - was laid out in that. After the window changes size or state
        // and when it is activated, a fixed size above RootControl that is not the XamlRoot's is set to it.
        private void ScheduleEditorLayoutCheck()
        {
            _ = DispatcherQueue.RunIdleAsync(_ => FixStaleRootSize());
            _ = Task.Delay(300).ContinueWith(_ => DispatcherQueue.TryEnqueueSafe(FixStaleRootSize));
        }

        private void FixStaleRootSize()
        {
            try
            {
                if (AppWindow.Presenter is OverlappedPresenter { State: OverlappedPresenterState.Minimized }) return;
                var size = RootControl?.XamlRoot?.Size ?? default;
                if (RootControl == null || size.Width < 200 || size.Height < 200) return;
                var above = false;
                var fixedAny = false;
                for (DependencyObject node = RootControl; node != null; node = VisualTreeHelper.GetParent(node))
                {
                    if (node == RootControl) { above = true; continue; }
                    if (!above || node is not FrameworkElement element) continue;
                    var stale = (!double.IsNaN(element.Width) && Math.Abs(element.Width - size.Width) > 1)
                        || (!double.IsNaN(element.Height) && Math.Abs(element.Height - size.Height) > 1);
                    if (!stale) continue;
                    Log.Debug($"window size: {element.GetType().Name} kept {element.Width:0}x{element.Height:0} in a {size.Width:0}x{size.Height:0} window - set to the window's");
                    if (!double.IsNaN(element.Width)) element.Width = size.Width;
                    if (!double.IsNaN(element.Height)) element.Height = size.Height;
                    fixedAny = true;
                }
                // A document opened while the content was that small was given the focus while its page counted
                // itself hidden, and the keys typed next went nowhere. The editor takes it now, unless something else in
                // the window (the side pane, a box) has it.
                if (fixedAny && IsActive)
                    _ = DispatcherQueue.RunIdleAsync(_ =>
                    {
                        var focused = Microsoft.UI.Xaml.Input.FocusManager.GetFocusedElement(RootControl.XamlRoot) as DependencyObject;
                        var editor = AppViewModel?.MarkdownEditor as DependencyObject;
                        bool inWindow = false, inEditor = false;
                        for (var node = focused; node != null; node = VisualTreeHelper.GetParent(node))
                        {
                            if (node == editor) inEditor = true;
                            if (node == RootControl) { inWindow = true; break; }
                        }
                        // In the editor too: its web view can hold the window's focus while the page in it has none.
                        if (!inWindow || focused == RootControl || inEditor) AppViewModel?.MarkdownEditor?.FocusEditor();
                    });
            }
            catch (Exception ex)
            {
                Log.Debug($"window size: {ex.Message}");
            }
        }

        /// <summary>The window that was most recently active; files opened from the shell land here as tabs.</summary>
        public static MainWindow LastActive { get; private set; }

        private void OnActivated(object sender, WindowActivatedEventArgs e)
        {
            var wasActive = IsActive;
            IsActive = e.WindowActivationState != WindowActivationState.Deactivated;
            WindowService?.RaiseWindowIsActivedChanged(Handle);
            if (IsActive != wasActive)
                Typedown.Core.Utilities.EditionHooks.ReportActivity(IsActive ? Typedown.Core.Utilities.ActivityKind.WindowActivated : Typedown.Core.Utilities.ActivityKind.WindowDeactivated, AppViewModel);
            if (KeyboardAccelerator != null) KeyboardAccelerator.IsEnable = IsActive;
            if (IsActive) LastActive = this;
            // Where the keyboard goes when the app loses it: the scratchpad tells by it whether it was reached from this app or
            // from another program (ScratchpadWindow, what its closing gives the keyboard back to; #62).
            if (IsActive && !wasActive) ScratchpadWindow.NoteAppActivated();
            else if (!IsActive && wasActive) ScratchpadWindow.NoteAppDeactivated(Handle, DispatcherQueue);
            micaBackdrop?.SetActive(IsActive);
            if (IsActive) ScheduleEditorLayoutCheck();
        }

        private bool isCloseable = false;

        private bool isClosing = false;

        private async void OnClosing(AppWindow sender, AppWindowClosingEventArgs e)
        {
            try
            {
                if (!isCloseable)
                {
                    e.Cancel = true;
                    if (!isClosing)
                    {
                        isClosing = true;
#if !NO_SEND_TO_PHONE
                        // Documents still on their way to the phone and this is the last window: asked first (keep sending,
                        // or stop and close).
                        if (!await Mobile.PhoneReading.MayCloseAsync(this)) return;
#endif
                        // The tab the reader is on, before the saving: it switches to each unsaved tab to save it or
                        // ask, and the session then named the last of them the active one.
                        var shown = AppViewModel.TabsViewModel.ActiveTab;
                        await AppViewModel.FileViewModel.AutoSaveFile();
                        if (await AppViewModel.TabsViewModel.AskToSaveAll())
                        {
                            AppViewModel.TabsViewModel.SaveSession(shown);
                            ForceClose();
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                // The window stays open (nothing unsaved is lost) and can be closed again; out of the handler it ended
                // the app with whatever was not saved.
                Log.WriteLocal("WindowClosing", ex.ToString());
            }
            finally
            {
                isClosing = false;
            }
        }

        public async void ForceClose()
        {
            // An async void method's throw - before its first await too - is not the caller's: it is thrown again on the
            // window's queue, and a throw there ends the process (0xc000027b, DispatcherQueue::DeferInvokeCallback, as the
            // full E2E run did closing a second window while the interface language changed). Noted and the close gone on
            // with instead.
            try { this.TrySaveWindowPlacement(); }
            catch (Exception ex) { Log.WriteLocal("WindowClosing", "placement: " + ex); }
            // Past the save question and its placement kept (read while it is still shown): gone from the screen now, the
            // rest - the settings written, the content taken down, the process ended - out of sight (a reader: closing
            // flashed white, the window up while it was taken apart).
            try { AppWindow.Hide(); }
            catch (Exception ex) { Log.Debug($"window closing: hiding it: {ex.Message}"); }
            try
            {
                // The last window: the scratchpad hidden with it, its place saved (a setting) before the settings are written.
                if (!allWindows.Any(x => x != this && !x.IsGoingAway)) ScratchpadWindow.OnLastMainWindowClosed();
                // Window placement is itself a setting. Do not let process shutdown cut off the queued atomic write.
                await AppViewModel.SettingsViewModel.FlushSettingsAsync();
                // The scratchpad's text too (written half a second after the last key otherwise).
                await Core.Services.Scratchpad.Shared.FlushAsync();
            }
            catch (Exception ex) { Log.WriteLocal("WindowClosing", "settings: " + ex); }
            isCloseable = true;
            await Task.Yield();
            try
            {
                if (!closed)
                    Close();
            }
            catch (Exception ex) { Log.WriteLocal("WindowClosing", "close: " + ex); }
        }

        /// <summary>Set as the window's close handler starts: from then on it is not one of the open windows.</summary>
        private bool closed;

        /// <summary>The window is closing for good (past the save question) or has closed.</summary>
        internal bool IsGoingAway => isCloseable || closed;

        private void OnClosed(object sender, WindowEventArgs e)
        {
            closed = true;
            stopShowing?.Invoke();
            stopShowing = null;
            // Off the screen before its content is taken away below: the window stayed up a moment after, and showed its
            // own white where the page and the panes had been (a reader: closing flashed white).
            try { AppWindow.Hide(); }
            catch (Exception ex) { Log.Debug($"window closed: hiding it: {ex.Message}"); }
            allWindows.Remove(this);
            WindowChrome.DragAreasChanged -= OnDragAreasChanged;
            // A window that closes without the user asking for it is how "the app just vanished" happens, and
            // nothing else records it: note who asked.
            Log.Debug($"window closed\n{Environment.StackTrace}");
            if (LastActive == this) LastActive = null;
            var keepRun = AppViewModel.SettingsViewModel.KeepRun;
            checkActiveTimer?.Dispose();
            checkActiveTimer = null;
            if (ServiceScope != null) Core.Services.AutomationWindows.Unregister(AppViewModel);
            // The content is taken away first and the scope disposed after it has unloaded: WinUI raises the controls'
            // Unloaded after Closed, and their handlers still reach the window's services (EditorContainer's editor) -
            // disposed first, the close ended in an ObjectDisposedException.
            var scope = ServiceScope;
            // The web view closed now, while the window is still here: closed with the services below, after the window
            // had gone, a call it still had on its way failed in the window's message loop and ended the process.
            try { global::Typedown.Controls.MarkdownEditor.Of(scope?.ServiceProvider)?.ReleaseWebView(); }
            catch (Exception ex) { Log.Debug($"window closed: the web view: {ex.Message}"); }
            RootControl = null;
            Content = null;
            void Release() { ServiceScope = null; scope?.Dispose(); }
            if (!DispatcherQueue.TryEnqueueSafe(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, Release)) Release();
            disposables.Dispose();
            // Whether this was the last window is read off the open windows, not off the view models (kept by weak
            // references; one not yet collected counted as a live window, and the process stayed headless with the
            // single-instance mutex).
            var others = allWindows.Count(x => x != this && !x.closed);
            var instances = AppViewModel.GetInstances().Count;
            if (others == 0)
            {
                if (keepRun)
                {
                    Log.Debug($"last window closed, staying (KeepRun on; {instances} view model(s) still referenced)");
                    Process.GetCurrentProcess().MaxWorkingSet = Process.GetCurrentProcess().MinWorkingSet;
                }
                else
                {
                    Log.Debug($"last window closed, exiting ({instances} view model(s) still referenced)");
                    // Not Application.Exit: it took WinUI down first, and the runtime's shutdown after it let the finalizer
                    // release a control a view model still held - WinUI, already gone, ended the process for it
                    // (0xc000027b, DetachFromHandOffVisual on the .NET Finalizer thread, hp job 59, 2026-11-03). Everything
                    // is saved by now (the session, the settings flushed in ForceClose); the window's services go first
                    // (Release above, queued before this), ProcessExit handlers still run (the writing statistics), the log
                    // is written out, and the process ends with WinUI still up.
                    // Uploads of remote documents going or due get at most 5 s more (docs/remote-tree-design.md §3.4), the
                    // window already gone; what is not up by then goes up at the next start.
                    // Waited for here, not awaited: the process ended with its last window before the await came back (E2E
                    // job 1175: gone after 324 ms, the upload left to the next start). No window is left to be held.
                    static void ExitNow()
                    {
                        try { System.Threading.Tasks.Task.Run(() => Core.Services.RemoteLocations.FlushUploadsAsync(TimeSpan.FromSeconds(5))).Wait(TimeSpan.FromSeconds(6)); } // ui-wait-ok: the last window is closed
                        catch (Exception ex) { Log.Debug($"remote documents: quitting: {ex.Message}"); }
                        Log.Flush();
                        Environment.Exit(0);
                    }
                    if (!DispatcherQueue.TryEnqueueSafe(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, ExitNow)) ExitNow();
                }
            }
            else
            {
                Log.Debug($"window closed, {others} other window(s) remain");
            }
        }

        private bool isPlacementSaving = false;

        // Saved where the window really is: a process ended without the close (killed, crashed, the system shut down
        // with it open) came back 8 px lower right each time when a moved window saved itself 8 px off for the next
        // one. The next window is set off as it opens instead (ShowWindowWithSavedPlacement).
        private async void SaveWindowPlacementSoon(bool throttle = true)
        {
            if (!isPlacementSaving && !isCloseable && !isClosing && AppWindow.Presenter.Kind != AppWindowPresenterKind.FullScreen)
            {
                isPlacementSaving = true;
                try
                {
                    if (throttle) await Task.Delay(100);
                    await DispatcherQueue.RunAsync(() => this.TrySaveWindowPlacement());
                }
                // The window gone in the meantime (the queue refuses the work) or its placement unreadable: thrown out of
                // this async void method, the throw ended the process on the window's queue.
                catch (Exception ex)
                {
                    Log.Debug($"window placement not saved: {ex.GetType().Name} {ex.Message}");
                }
                finally
                {
                    isPlacementSaving = false;
                }
            }
        }

        private void CheckActiveTimerCallback(object state)
        {
            _ = DispatcherQueue.RunIdleAsync(() =>
            {
                if (Handle != 0 && KeyboardAccelerator != null)
                {
                    var isActive = PInvoke.GetForegroundWindow() == Handle;
                    if (isActive != KeyboardAccelerator.IsEnable)
                        KeyboardAccelerator.IsEnable = isActive;
                }
            });
        }

        private void TrySetPrimaryLanguage()
        {
            var settingLanguage = AppViewModel.SettingsViewModel.Language;
            var supported = Locale.SupportedLangs.ContainsKey(settingLanguage);
            try
            {
                // Only works with package identity (the MSIX build); it throws in the installer and portable
                // builds, which is why the language is also set on the resource contexts below.
                ApplicationLanguages.PrimaryLanguageOverride = supported ? settingLanguage : string.Empty;
            }
            catch (Exception ex)
            {
                Log.Debug($"language: PrimaryLanguageOverride refused: {ex.Message}");
            }
            Locale.ApplyLanguage(supported ? settingLanguage : null);
            if (DispatcherQueue.HasThreadAccess) ApplyElementLanguage();
            else DispatcherQueue.TryEnqueueSafe(ApplyElementLanguage);
        }

        /// <summary>
        /// The interface's language tag on this window's root (inherited by everything in it, the dialogs that join it
        /// too), on its open popups, and on the flyouts attached to its elements for when they open (UiLanguage). Without
        /// it a menu made under another language kept that language's Chinese fallback font after switching back.
        /// </summary>
        private void ApplyElementLanguage()
        {
            try
            {
                UiLanguage.Set(rootGrid);
                UiLanguage.Set(RootControl);
                if (RootControl?.XamlRoot == null) return;
                UiLanguage.StampOpenPopups(RootControl.XamlRoot);
                UiLanguage.WatchFlyouts(rootGrid);
            }
            catch (Exception ex)
            {
                Log.Debug($"language: the window's elements: {ex.Message}");
            }
        }
    }
}
