using Microsoft.Extensions.DependencyInjection;
using Microsoft.Web.WebView2.Core;
using Newtonsoft.Json;
using PropertyChanged;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Reactive.Disposables;
using System.Reactive.Linq;
using System.Threading;
using System.Threading.Tasks;
using Typedown.Core.Controls;
using Typedown.Core.Interfaces;
using Typedown.Core.Services;
using Typedown.Core.Utilities;
using Typedown.Core.ViewModels;
using Typedown.Services;
using Typedown.Utilities;
using Windows.Foundation;
using Windows.System;
using Windows.UI;
using Windows.UI.ViewManagement;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;

namespace Typedown.Controls
{
    public partial class MarkdownEditor : UserControl, IMarkdownEditor, IDisposable, INotifyPropertyChanged
    {
        public WebViewController WebViewController { get; private set; }

        public CoreWebView2 CoreWebView2 => WebViewController?.CoreWebView2;

        public EventCenter EventCenter => ServiceProvider.GetService<EventCenter>();

        public RemoteInvoke RemoteInvoke => ServiceProvider.GetService<RemoteInvoke>();

        public AppViewModel AppViewModel => ServiceProvider.GetService<AppViewModel>();

        public Transport Transport => ServiceProvider.GetService<Transport>();

        public bool IsEditorLoadFailed { get; set; }

        public bool IsEditorLoaded { get; set; }

        public IServiceProvider ServiceProvider { get; }

        private readonly Rectangle dummyRectangle = new();

        // Laid over the web view for anchoring flyouts at a point of the page (dummyRectangle); not hit-tested: the web view
        // under it takes the pointer itself.
        private readonly Canvas canvas = new() { IsHitTestVisible = false };

        private readonly Grid root = new();

        private readonly UISettings uiSettings = new();

        // Over the page while a long document is being drawn (EditorViewModel.LongLoadPending): the theme's colour, a ring
        // and "Opening…", instead of an empty page for a second or more.
        private readonly Microsoft.UI.Xaml.Controls.Grid opening = new() { Visibility = Visibility.Collapsed, IsHitTestVisible = false };
        private readonly Microsoft.UI.Xaml.Controls.TextBlock openingText = new() { HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 12, 0, 0) };
        private Microsoft.UI.Dispatching.DispatcherQueueTimer openingDelay;
        private readonly StackPanel openingContent;
        // The cover over a very long document being left (EditorViewModel.LeavingCover): the same layer, its colour only.
        private bool covering;
        private Microsoft.UI.Dispatching.DispatcherQueueTimer coverLimit;

        private readonly CompositeDisposable disposables = new();

        // The editor each window's services made, found without making one (a window closed before its editor was).
        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<IServiceProvider, MarkdownEditor> made = new();

        /// <summary>
        /// An editor control loaded, with the window services it belongs to: the window keeps itself off the screen until
        /// then (MainWindow.ShowAfterFirstFrame).
        /// </summary>
        public static event Action<IServiceProvider> ControlLoaded;

        /// <summary>The editor these window services made, if they made one.</summary>
        public static MarkdownEditor Of(IServiceProvider serviceProvider) =>
            serviceProvider != null && made.TryGetValue(serviceProvider, out var editor) ? editor : null;

        public MarkdownEditor(IServiceProvider serviceProvider)
        {
            Core.Utilities.StartupTiming.Reached("editor control made");
            ServiceProvider = serviceProvider;
            made.AddOrUpdate(serviceProvider, this);
            Loaded += OnLoaded;
            canvas.Children.Add(dummyRectangle);
            root.Children.Add(canvas);
            openingContent = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            openingContent.Children.Add(new Microsoft.UI.Xaml.Controls.ProgressRing { IsActive = true, Width = 28, Height = 28 });
            openingContent.Children.Add(openingText);
            opening.Children.Add(openingContent);
            root.Children.Add(opening);
            // Above the web view, which is added to the same grid later.
            Canvas.SetZIndex(opening, 10);
            Content = root;
            // The theme's page colour from the first frame the window shows, not from Loaded: in between, the area showed
            // what lay behind - with Mica on (Windows 11), its light backdrop: a Sepia start flashed white (hp88, 1.4.1.13).
            UpdateBackdrop();
            IsTabStop = true;
            // Where the keyboard goes when it leaves or comes to the editor, in the log: a key lost in between shows up
            // there (E2E TL01).
            LosingFocus += (_, e) => Core.Utilities.Log.Debug($"focus: from the editor ({e.OldFocusedElement?.GetType().Name}) to {e.NewFocusedElement?.GetType().Name} '{(e.NewFocusedElement as FrameworkElement)?.Name}', {e.FocusState}");
            GettingFocus += (_, e) => Core.Utilities.Log.Debug($"focus: to the editor ({e.NewFocusedElement?.GetType().Name}) from {e.OldFocusedElement?.GetType().Name} '{(e.OldFocusedElement as FrameworkElement)?.Name}', {e.FocusState}");
            // Characters that reach this control instead of the page: the keyboard was given to the web view, but it takes
            // it only through the window's thread, busy for a while after a tab with a long document was clicked; typed
            // meanwhile, they came here and were lost (E2E TL01). Passed on in order to the page, which keeps them for
            // the document shown. Once the page has the keyboard, typing goes to it directly and never comes here.
            CharacterReceived += (_, e) =>
            {
                var ch = e.Character;
                if (!IsEditorLoaded || (ch != '\r' && char.IsControl(ch))) return;
                e.Handled = true;
                PostMessage("TypedElsewhere", new { text = ch == '\r' ? "\n" : ch.ToString() });
            };
            disposables.Add(AppViewModel.EditorViewModel.WhenPropertyChanged(nameof(EditorViewModel.LongLoadPending)).Subscribe(_ => UpdateOpening()));
            disposables.Add(AppViewModel.EditorViewModel.WhenPropertyChanged(nameof(EditorViewModel.LeavingCover)).Subscribe(_ => UpdateCover()));
            disposables.Add(AppViewModel.EditorViewModel.WhenPropertyChanged(nameof(EditorViewModel.ConfirmedLoadId))
                .Subscribe(_ => DispatcherQueue.TryEnqueueSafe(() => RevealPage("its document drawn"))));
            disposables.Add(RemoteInvoke.Handle("ContentLoaded", OnContentLoaded));
            disposables.Add(RemoteInvoke.Handle<string>("UnhandledException", OnUnhandledException));
            disposables.Add(RemoteInvoke.Handle("GetCurrentTheme", () => ServiceProvider.GetCurrentTheme()));
            disposables.Add(RemoteInvoke.Handle<string>("OpenNewWindow", OpenLink));
            disposables.Add(AppViewModel.UIViewModel.WhenPropertyChanged(nameof(UIViewModel.ActualTheme))
                .Merge(AppViewModel.SettingsViewModel.WhenPropertyChanged(nameof(SettingsViewModel.UseEditorMicaEffect)))
                .Merge(AppViewModel.SettingsViewModel.WhenPropertyChanged(nameof(SettingsViewModel.UseMicaEffect)))
                .Merge(AppViewModel.SettingsViewModel.WhenPropertyChanged(nameof(SettingsViewModel.AppTheme)))
                .Merge(AppViewModel.SettingsViewModel.WhenPropertyChanged(nameof(SettingsViewModel.CustomTheme)))
                .Merge(uiSettings.GetColorValuesObservable())
                .Subscribe(_ => OnThemeChanged()));
            // The editor holds a few strings of its own (the placeholders in footnotes, code fences and images),
            // fetched once when it starts. A language change is the one thing that leaves them behind. The line of a run of
            // done items folded away ("{0} hidden · Show") is a setting given with the document's: given again, in the new
            // language - it stayed in the one the window started in (the user, 2026-12-20, 77).
            disposables.Add(AppViewModel.SettingsViewModel.WhenPropertyChanged(nameof(SettingsViewModel.Language))
                .Subscribe(_ => _ = DispatcherQueue.RunIdleAsync(() =>
                {
                    PostMessage("LanguageChanged", null);
                    PostMessage("SettingsChanged", new Dictionary<string, object> { { "hideDoneLabel", Locale.GetString("HideDoneRun") } });
                })));
        }

        private static readonly HashSet<ulong> reported = new();

        // When the page fell over: three times in a minute is a document the visual editor cannot draw, and reloading it
        // again only fell over again, without end.
        private readonly Queue<DateTime> crashes = new();

        private void OnUnhandledException(string error)
        {
            var now = DateTime.UtcNow;
            crashes.Enqueue(now);
            while (crashes.Count > 0 && now - crashes.Peek() > TimeSpan.FromMinutes(1)) crashes.Dequeue();
            if (crashes.Count >= 3 && AppViewModel?.SettingsViewModel is { SourceCode: false } settings)
            {
                // Source mode does not go through what fell over: the document stays there to be edited.
                Log.Debug($"editor page: fell over {crashes.Count} times in a minute; reloading in source mode");
                crashes.Clear();
                settings.SourceCode = true;
            }
            CoreWebView2.Reload();
            try
            {
                var hash = Core.Utilities.Common.SimpleHash(error);
                if (!reported.Contains(hash))
                {
                    reported.Add(hash);
                    Log.Report("WebViewUnhandledException", error);
                }
            }
            catch
            {
                // Ignore
            }
        }

        // The control's own colour under a custom theme is the theme's page colour: while the page is hidden - loading, or
        // its document still being drawn - that is what shows, not the window's light grey behind it. Under the app's own
        // themes it stays clear, showing the window's colour as before: read from the app's light or dark state, it was
        // light for a dark window just opened, whose state had not caught up yet (E2E SF01).
        private void UpdateBackdrop()
        {
            var custom = ThemeFiles.Find(AppViewModel.SettingsViewModel.CustomTheme);
            if (ThemeFiles.Brush(custom?.Background) is Microsoft.UI.Xaml.Media.SolidColorBrush brush) root.Background = brush;
            else root.ClearValue(Microsoft.UI.Xaml.Controls.Panel.BackgroundProperty);
            // What the web view shows where its page has painted nothing yet - the moment it is shown, before the page's
            // first frame - is its default colour: the page's own. Transparent, it showed black or its own white there,
            // between the theme's colour before and the document after (a Sepia start-up went Sepia, black, document).
            if (WebViewController?.WebView is { } webView) webView.DefaultBackgroundColor = printing ? Microsoft.UI.Colors.White : ServiceProvider.GetPageBackground();
        }

        // Printed: the print preview's margins are the web view's own colour (the theme's, above) - a dark theme's around
        // the white page. White while the page is printed, the theme's again after.
        private bool printing;

        public void SetPrinting(bool printing)
        {
            if (this.printing == printing) return;
            this.printing = printing;
            Core.Utilities.Log.Debug($"editor: printing {(printing ? "starts" : "ends")}");
            UpdateBackdrop();
        }

        // Shown once a long load has taken a moment (a short one never flashes it), gone when the page confirms it, and in
        // any case after ten seconds.
        private void UpdateOpening()
        {
            openingDelay?.Stop();
            if (!AppViewModel.EditorViewModel.LongLoadPending)
            {
                // The cover over a document left stays until the next one is on the page.
                if (!covering) opening.Visibility = Visibility.Collapsed;
                else openingContent.Visibility = Visibility.Collapsed;
                return;
            }
            openingDelay ??= DispatcherQueue.CreateTimer();
            openingDelay.IsRepeating = false;
            openingDelay.Interval = TimeSpan.FromMilliseconds(AppViewModel.EditorViewModel.LongLoadDelay);
            openingDelay.Tick += OnOpeningDelay;
            openingDelay.Start();
        }

        // At once, in the page's colour, nothing on it ("Opening…" follows as for any long load); gone when the next document
        // is on the page, and in any case after ten seconds.
        private void UpdateCover()
        {
            if (AppViewModel.EditorViewModel.LeavingCover)
            {
                covering = true;
                if (opening.Visibility != Visibility.Visible)
                {
                    openingContent.Visibility = Visibility.Collapsed;
                    opening.Background = new Microsoft.UI.Xaml.Media.SolidColorBrush(ServiceProvider.GetPageBackground());
                    opening.Visibility = Visibility.Visible;
                }
                coverLimit ??= DispatcherQueue.CreateTimer();
                coverLimit.IsRepeating = false;
                coverLimit.Interval = TimeSpan.FromSeconds(10);
                coverLimit.Tick -= OnCoverLimit;
                coverLimit.Tick += OnCoverLimit;
                coverLimit.Start();
                return;
            }
            coverLimit?.Stop();
            if (!covering) return;
            covering = false;
            // "Opening…" taken over meanwhile (a long document coming): it stays, with its ring and text.
            if (openingContent.Visibility != Visibility.Visible) opening.Visibility = Visibility.Collapsed;
        }

        // The timers' handlers below catch what they throw: one out of a timer's callback ends the process (hp job 91), and
        // a window closed meanwhile has let go of what they reach (its view models, its services).
        private void OnCoverLimit(Microsoft.UI.Dispatching.DispatcherQueueTimer timer, object args)
        {
            try
            {
                if (released || !covering) return;
                covering = false;
                if (openingContent.Visibility != Visibility.Visible) opening.Visibility = Visibility.Collapsed;
            }
            catch (Exception ex) { CoreDispatcherExtensions.TimerFailed(System.Reflection.MethodBase.GetCurrentMethod(), ex); }
        }

        private DateTime openingShownAt;

        private void OnOpeningDelay(Microsoft.UI.Dispatching.DispatcherQueueTimer timer, object args)
        {
            timer.Tick -= OnOpeningDelay;
            try { OpeningDelay(timer); }
            catch (Exception ex) { CoreDispatcherExtensions.TimerFailed(System.Reflection.MethodBase.GetCurrentMethod(), ex); }
        }

        private void OpeningDelay(Microsoft.UI.Dispatching.DispatcherQueueTimer timer)
        {
            if (released || !AppViewModel.EditorViewModel.LongLoadPending) return;
            if (opening.Visibility == Visibility.Visible && DateTime.UtcNow - openingShownAt > TimeSpan.FromSeconds(10))
            {
                opening.Visibility = Visibility.Collapsed;
                return;
            }
            if (opening.Visibility != Visibility.Visible || openingContent.Visibility != Visibility.Visible)
            {
                openingShownAt = DateTime.UtcNow;
                AppViewModel.EditorViewModel.OpeningShown++;
                Core.Utilities.Log.Debug($"editor: \"Opening…\" shown for load {AppViewModel.EditorViewModel.LoadId}");
                ShowOpening();
            }
            // Looked at again until the load is confirmed, so the ten seconds can end it.
            timer.Interval = TimeSpan.FromMilliseconds(500);
            timer.Tick += OnOpeningDelay;
            timer.Start();
        }

        // The ring and "Opening…" over the page's colour, in the theme's text colour.
        private void ShowOpening()
        {
            openingContent.Visibility = Visibility.Visible;
            openingText.Text = Locale.GetString("EditorOpening");
            var theme = ThemeFiles.Find(AppViewModel.SettingsViewModel.CustomTheme);
            // The page's own colour under every theme: the control's is set under a custom theme only, and a clear one
            // showed the page beneath - the document being left, or nothing yet.
            var background = ServiceProvider.GetPageBackground();
            // The words in a colour read against that page: under a built-in theme they took the window's, light words
            // on a page not yet dark at a start (the built-in Dark theme, 2026-11-07).
            var foreground = theme == null ? null : ThemeFiles.Brush(theme.Foreground) ?? ThemeFiles.Readable(theme.Background);
            openingText.Foreground = foreground ?? new Microsoft.UI.Xaml.Media.SolidColorBrush(
                background.R * 299 + background.G * 587 + background.B * 114 < 128000 ? Microsoft.UI.Colors.White : global::Windows.UI.Color.FromArgb(0xFF, 0x1A, 0x1A, 0x1A));
            opening.Background = new Microsoft.UI.Xaml.Media.SolidColorBrush(background);
            opening.Visibility = Visibility.Visible;
        }

        // While the editor itself starts (its web view's core, then its page: three seconds at a cold start on hp88), the
        // same ring and words once it has taken a moment: "Opening…" was shown for a long document only, and a start
        // showed an empty page for those seconds (a reader). Gone when the page is there.
        private Microsoft.UI.Dispatching.DispatcherQueueTimer startingDelay;
        private bool starting;

        private void ScheduleStarting()
        {
            startingDelay ??= DispatcherQueue.CreateTimer();
            startingDelay.IsRepeating = false;
            startingDelay.Interval = TimeSpan.FromMilliseconds(600);
            startingDelay.Tick -= OnStartingDelay;
            startingDelay.Tick += OnStartingDelay;
            startingDelay.Start();
        }

        private void OnStartingDelay(Microsoft.UI.Dispatching.DispatcherQueueTimer timer, object args)
        {
            try
            {
                if (IsEditorLoaded || released || opening.Visibility == Visibility.Visible) return;
                starting = true;
                Core.Utilities.Log.Debug("editor: \"Opening…\" shown while the editor starts");
                ShowOpening();
            }
            catch (Exception ex) { CoreDispatcherExtensions.TimerFailed(System.Reflection.MethodBase.GetCurrentMethod(), ex); }
        }

        private bool awaitingDocument;
        private Microsoft.UI.Dispatching.DispatcherQueueTimer revealLimit;

        private void OnRevealLimit(Microsoft.UI.Dispatching.DispatcherQueueTimer timer, object args)
        {
            try { if (!released) RevealPage("no document confirmed in 1.5 s"); }
            catch (Exception ex) { CoreDispatcherExtensions.TimerFailed(System.Reflection.MethodBase.GetCurrentMethod(), ex); }
        }

        // The page, loaded and with its first document drawn (or past the limit), shown; the start's "Opening…" gone.
        private void RevealPage(string why)
        {
            if (!awaitingDocument) return;
            awaitingDocument = false;
            revealLimit?.Stop();
            Core.Utilities.Log.Debug($"editor: page shown, {why}");
            EndStarting();
            ShowPage(true);
        }

        private void EndStarting()
        {
            startingDelay?.Stop();
            if (!starting) return;
            starting = false;
            // A long document's own "Opening…", or the cover over one left, carries on.
            if (!AppViewModel.EditorViewModel.LongLoadPending && !covering) opening.Visibility = Visibility.Collapsed;
        }

        // The page hidden or shown: only the web view, over the control's own colour (UpdateBackdrop). Hiding the whole
        // control showed what lay behind it. Collapsed, not transparent: WinUI 3's web view fills what its page has not
        // painted yet with a light grey of its own, and at opacity 0 that still came through (E2E SF01, 83% light).
        // Hidden by its opacity, not collapsed: a web view collapsed and made visible again showed one black frame as it
        // came back, before the page it had drawn meanwhile (a reader saw the editor's area flash black at every start;
        // SF04). Kept in the window, it has that frame ready.
        private void ShowPage(bool shown)
        {
            if (WebViewController?.WebView is { } webView) webView.Opacity = shown ? 1 : 0;
        }

        [SuppressPropertyChangedWarnings]
        private void OnThemeChanged()
        {
            // Windows' colour changes come on a thread of their own: the control is touched on the UI thread only. Set from
            // there, it threw, and the throw ended the subscription - the page never heard of a theme change again (TH04-06).
            DispatcherQueue.TryEnqueueSafe(UpdateBackdrop);
            _ = DispatcherQueue.RunIdleAsync(() => PostMessage("ThemeChanged", ServiceProvider.GetCurrentTheme()));
        }

        private void OnContentLoaded()
        {
            Core.Utilities.StartupTiming.Reached("editor page loaded");
            // Shown once the page has drawn its document, not now: the page had nothing on it yet, and the web view showed
            // a light grey of its own until the document came - theme colour, a white flash, the document (hp88, Sepia: from
            // "editor page loaded" to "document shown", 0.2-0.7 s). At most a second and a half after this.
            awaitingDocument = true;
            revealLimit ??= DispatcherQueue.CreateTimer();
            revealLimit.IsRepeating = false;
            revealLimit.Interval = TimeSpan.FromMilliseconds(1500);
            revealLimit.Tick -= OnRevealLimit;
            revealLimit.Tick += OnRevealLimit;
            revealLimit.Start();
            IsEditorLoaded = true;
            if (AppViewModel.EditorViewModel.FocusWhenLoaded)
            {
                AppViewModel.EditorViewModel.FocusWhenLoaded = false;
                FocusEditor();
            }
        }

        public void FocusEditor()
        {
            Core.Utilities.Log.Debug($"focus: FocusEditor, web view {WebViewController?.WebView?.FocusState}");
            Focus(FocusState.Programmatic);
            WebViewController?.EnsureFocus();
        }

        public void FocusEditorInPlace()
        {
            if (IsEditorLoaded && XamlRoot != null && WebViewController?.WebView is { } webView
                && Microsoft.UI.Xaml.Input.FocusManager.GetFocusedElement(XamlRoot) == webView)
            {
                Core.Utilities.Log.Debug("focus: the web view has the keyboard; the page gives it to its editor");
                PostMessage("TakeKeyboard", null);
                return;
            }
            FocusEditor();
        }

        protected override void OnPointerPressed(PointerRoutedEventArgs e)
        {
            base.OnPointerPressed(e);
            Focus(FocusState.Pointer);
        }

        private async void OnLoaded(object sender, RoutedEventArgs e) => await StartAsync();

        // The web view made (again, when the one there lost its browser) and the editor page loaded in it.
        private async Task StartAsync()
        {
            if (released) return;
            // Back in a window with its page as it was (leaving the settings rebuilds the main page, which takes the editor
            // out and puts it back): nothing to load again. Loading the page again drew the whole document once more - on a
            // long one a second or more over a light page - and lost the documents it kept for a switch back. Settings
            // changed meanwhile reached the page as they were made (SettingsChanged, LanguageChanged, ThemeChanged).
            if (IsEditorLoaded && WebViewController?.CoreWebView2 != null)
            {
                Core.Utilities.Log.Debug("editor: back in a window, the page kept");
                ShowPage(true);
                if (AppViewModel.EditorViewModel.FocusWhenLoaded)
                {
                    AppViewModel.EditorViewModel.FocusWhenLoaded = false;
                    FocusEditor();
                }
                return;
            }
            // The web view is made only now, once the window's content is laid out (todo #16).
            Core.Utilities.StartupTiming.Reached("editor control loaded");
            ControlLoaded?.Invoke(ServiceProvider);
            UpdateBackdrop();
            ShowPage(false);
            IsEditorLoaded = false;
            IsEditorLoadFailed = false;
            ScheduleStarting();
            // A web view whose browser process is gone has no core any more: it cannot load a page, only be replaced.
            if (WebViewController != null && WebViewController.CoreWebView2 == null) DropWebView();
            if (WebViewController == null)
            {
                var webViewController = new WebViewController();
                // Hidden and in the page's colour from the start (ShowPage(false) above came before there was a web view).
                if (!await webViewController.InitializeAsync(root, printing ? Microsoft.UI.Colors.White : ServiceProvider.GetPageBackground()))
                {
                    webViewController.Dispose();
                    IsEditorLoadFailed = true;
                    EndStarting();
                    return;
                }
                if (disposables.IsDisposed || released)
                {
                    webViewController.Dispose();
                    IsEditorLoadFailed = true;
                    EndStarting();
                    return;
                }
                try
                {
                    WebViewController = webViewController;
                    UpdateBackdrop();
                    ShowPage(false);
                    await OnCoreWebView2Initialized();
                }
                catch
                {
                    webViewController.Dispose();
                    WebViewController = null;
                    IsEditorLoadFailed = true;
                    EndStarting();
                    return;
                }
            }
            try
            {
                LoadStaticResources();
            }
            catch
            {
                IsEditorLoadFailed = true;
                EndStarting();
            }
        }

        private bool released;
        // Four reads at a time of each kind: pictures on disk and pictures from the web wait apart. One semaphore for both let
        // four web pictures from a server that does not answer hold every place for their 30 s, and the pictures on disk
        // waited behind them and gave up (the audit of 2026-12-23, P24).
        private static readonly SemaphoreSlim localImageReads = new(4);
        private static readonly SemaphoreSlim webImageReads = new(4);
        private CancellationTokenSource imageReadLifetime;

        /// <summary>
        /// The window is closing: its web view is closed now, while the window is still there, and none is made again.
        /// Let go only with the window's services, after the window had gone, a call the web view still had on its way
        /// failed in the window's message loop and ended the process (0xc000027b in CoreMessagingXP, the end of AC01).
        /// </summary>
        public void ReleaseWebView()
        {
            released = true;
            // Its timers stopped with it: firing after the window had gone, they reached what it had let go.
            openingDelay?.Stop();
            coverLimit?.Stop();
            startingDelay?.Stop();
            revealLimit?.Stop();
            awaitingDocument = false;
            Core.Utilities.Log.Debug("editor: window closing, web view closed");
            DropWebView();
        }

        private void DropWebView()
        {
            imageReadLifetime?.Cancel();
            imageReadLifetime?.Dispose();
            imageReadLifetime = null;
            var old = WebViewController;
            WebViewController = null;
            old?.Dispose();
        }

        // The browser process gone: its web view is dead for good (a reload threw, and every later load of the page),
        // so a new one is made - with a new browser, the environment having let the old one go - and the page loaded
        // in it brings the document back through the usual start-up handshake.
        private async void RestartAfterBrowserExited(WebViewController failed)
        {
            try
            {
                if (disposables.IsDisposed || WebViewController != failed) return;
                Core.Utilities.Log.Debug("editor: web view browser gone, making a new web view");
                AppViewModel.EditorViewModel.OnEditorPageNavigating();
                DropWebView();
                await StartAsync();
                Core.Utilities.Log.Debug($"editor: new web view {(IsEditorLoadFailed ? "failed" : "made, page loading")}");
            }
            catch (Exception ex)
            {
                IsEditorLoadFailed = true;
                EndStarting();
                Core.Utilities.Log.Debug($"editor: new web view after the browser exited failed: {ex.Message}");
            }
        }

        private async Task OnCoreWebView2Initialized()
        {
            imageReadLifetime = new CancellationTokenSource();
            CoreWebView2.Settings.AreBrowserAcceleratorKeysEnabled = false;
            CoreWebView2.Settings.AreDefaultContextMenusEnabled = false;
            CoreWebView2.Settings.AreDefaultScriptDialogsEnabled = false;
            CoreWebView2.Settings.AreDevToolsEnabled = false;
            CoreWebView2.Settings.IsBuiltInErrorPageEnabled = false;
            CoreWebView2.Settings.IsGeneralAutofillEnabled = false;
            CoreWebView2.Settings.IsPinchZoomEnabled = true;
            CoreWebView2.Settings.IsStatusBarEnabled = false;
            CoreWebView2.Settings.IsSwipeNavigationEnabled = false;
            CoreWebView2.Settings.IsZoomControlEnabled = false;
            CoreWebView2.ScriptDialogOpening += OnScriptDialogOpening;
            CoreWebView2.WebMessageReceived += OnWebMessageReceived;
            CoreWebView2.NewWindowRequested += OnNewWindowRequested;
            CoreWebView2.FrameNavigationStarting += (_, args) => args.Cancel = true;
            // The editor page is loaded again (leaving the settings page, a page error, a crashed web process): until
            // the new page confirms a load, what the host knows the old page confirmed says nothing about it.
            // Anywhere else, never: a link whose click the page did not take for itself (raw HTML in reading mode) took
            // the whole editor to the site, over every tab of the window, with no way back. A link the reader clicked
            // opens as a link from the page does; anything else (a script, a refresh in pasted HTML) is only refused.
            CoreWebView2.NavigationStarting += (s, args) =>
            {
                if (IsEditorPage(args.Uri))
                {
                    AppViewModel.EditorViewModel.OnEditorPageNavigating();
                    return;
                }
                args.Cancel = true;
                Core.Utilities.Log.Debug($"editor: navigation away from the editor page refused ({(args.IsUserInitiated ? "a click" : "not the reader's")}): {Core.Utilities.LogText.Address(args.Uri)}");
                if (args.IsUserInitiated) OpenLink(args.Uri);
            };
            // The browser process can die under the editor (a GPU driver, a renderer bug). Left alone that is a
            // blank editor until the app is restarted; reloading the page brings the document back through the
            // usual start-up handshake, and the log says what happened.
            var controller = WebViewController;
            var environment = CoreWebView2.Environment;
            CoreWebView2.ProcessFailed += (s, args) =>
            {
                Core.Utilities.Log.Debug($"editor: web view process failed: {args.ProcessFailedKind} {args.Reason} exit={args.ExitCode}");
                if (args.ProcessFailedKind == CoreWebView2ProcessFailedKind.BrowserProcessExited || args.ProcessFailedKind == CoreWebView2ProcessFailedKind.RenderProcessExited)
                    DispatcherQueue.TryEnqueueSafe(() => AppViewModel?.EditorViewModel?.OnPageProcessGone());
                // The whole browser gone takes the web view with it: only a new one brings the editor back.
                if (args.ProcessFailedKind == CoreWebView2ProcessFailedKind.BrowserProcessExited)
                {
                    WebViewController.Forget(environment);
                    DispatcherQueue.TryEnqueueSafe(() => RestartAfterBrowserExited(controller));
                }
                else if (args.ProcessFailedKind == CoreWebView2ProcessFailedKind.RenderProcessExited || args.ProcessFailedKind == CoreWebView2ProcessFailedKind.RenderProcessUnresponsive)
                    _ = DispatcherQueue.RunIdleAsync(_ => { try { CoreWebView2?.Reload(); } catch (Exception ex) { Core.Utilities.Log.Debug($"editor: reload after process failure failed: {ex.Message}"); } });
            };
#if !DEBUG
            var staticsFolder = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Resources", "Statics");
            CoreWebView2.SetVirtualHostNameToFolderMapping(LocalImageResource.Host, staticsFolder,
                CoreWebView2HostResourceAccessKind.Deny);
#endif
            CoreWebView2.AddWebResourceRequestedFilter(LocalImageEndpoint + "*", CoreWebView2WebResourceContext.All);
            CoreWebView2.AddWebResourceRequestedFilter(HttpImageResource.Endpoint + "*", CoreWebView2WebResourceContext.All);
            CoreWebView2.WebResourceRequested += OnWebResourceRequested;
            await CoreWebView2.AddScriptToExecuteOnDocumentCreatedAsync(
                "window.localImageEndpoint = " + JsonConvert.SerializeObject(LocalImageEndpoint) + ";" +
                "window.httpImageEndpoint = " + JsonConvert.SerializeObject(HttpImageResource.Endpoint) + ";");
#if DEBUG
            CoreWebView2.OpenDevToolsWindow();
#endif
        }

        private static string EditorPageAddress =>
#if DEBUG
            "http://localhost:3000/";
#else
            LocalImageResource.EditorAddress;
#endif

        // WebView2 resolves a mapped host inside the browser, without raising WebResourceRequested. Keep images on
        // their own unmapped origin; only image responses may be read by the editor's anonymous image requests.
        private static string LocalImageEndpoint => LocalImageResource.ImageEndpoint;

        private static bool IsEditorPage(string uri) => WebViewPagePolicy.Matches(uri, EditorPageAddress);

        private void LoadStaticResources()
        {
            // At once, not only when the web view raises NavigationStarting a moment later: a read in between would
            // still trust the page this navigation replaces.
            AppViewModel.EditorViewModel.OnEditorPageNavigating();
            Core.Utilities.StartupTiming.Reached("page navigate");
            WebViewController.CoreWebView2.NavigationCompleted += (_, _) => Core.Utilities.StartupTiming.Reached("page navigated");
            WebViewController.CoreWebView2.Navigate(EditorPageAddress);
        }

        private async void OnWebResourceRequested(object sender, CoreWebView2WebResourceRequestedEventArgs args)
        {
            var deferral = args.GetDeferral();
            var view = sender as CoreWebView2 ?? CoreWebView2;
            var entered = false;
            SemaphoreSlim gate = null;
            try
            {
                if (!IsEditorPage(view?.Source) || args.Request.Method != "GET" || args.ResourceContext != CoreWebView2WebResourceContext.Image)
                {
                    args.Response = view.Environment.CreateWebResourceResponse(null, 403, "Forbidden", null);
                    return;
                }
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(imageReadLifetime.Token);
                timeout.CancelAfter(TimeSpan.FromSeconds(30));
                MemoryStream stream;
                string contentType;
                var requestUri = new Uri(args.Request.Uri);
                var web = WebViewPagePolicy.Matches(requestUri.GetLeftPart(UriPartial.Path), HttpImageResource.Endpoint);
                gate = web ? webImageReads : localImageReads;
                await gate.WaitAsync(timeout.Token);
                entered = true;
                if (web)
                {
                    var addresses = System.Web.HttpUtility.ParseQueryString(requestUri.Query).GetValues("src");
                    var image = addresses?.Length == 1 ? await HttpImageResource.ReadAsync(addresses[0], cancellationToken: timeout.Token) : null;
                    if (!image.HasValue) { args.Response = view.Environment.CreateWebResourceResponse(null, 404, "Not found", null); return; }
                    stream = new MemoryStream(image.Value.Bytes);
                    contentType = image.Value.ContentType;
                }
                else
                {
                    if (!LocalImageResource.TryResolve(args.Request.Uri, LocalImageEndpoint, args.Request.Method, true,
                            AppViewModel.FileViewModel.FilePath, out var path, out contentType))
                    {
                        if (NetworkPath.HostOf(System.Web.HttpUtility.ParseQueryString(requestUri.Query).Get("src")) is { } host)
                            Core.Utilities.Log.Debug($"image on another computer not read: {host} (the document is not on it)");
                        args.Response = view.Environment.CreateWebResourceResponse(null, 403, "Forbidden", null); return;
                    }
                    var bytes = await LocalImageResource.ReadAsync(path, timeout.Token);
                    if (bytes == null) { args.Response = view.Environment.CreateWebResourceResponse(null, 413, "Image too large", null); return; }
                    stream = new MemoryStream(bytes);
                }
                timeout.Token.ThrowIfCancellationRequested();
                args.Response = view.Environment.CreateWebResourceResponse(stream.AsRandomAccessStream(), 200, "OK",
                    "Content-Type: " + contentType + "\r\nX-Content-Type-Options: nosniff\r\nCache-Control: no-store\r\n" +
                    "Access-Control-Allow-Origin: " + new Uri(EditorPageAddress).GetLeftPart(UriPartial.Authority) + "\r\n" +
                    "Content-Security-Policy: sandbox; default-src 'none'");
            }
            catch (Exception)
            {
                // The window/browser may have closed while the file was read. Never let a late async event callback
                // escape into the dispatcher, including failure to supply the error response or finish the deferral.
                try { args.Response = view?.Environment.CreateWebResourceResponse(null, 404, "Not found", null); } catch { }
            }
            finally
            {
                if (entered) gate?.Release();
                try { deferral.Complete(); } catch { }
            }
        }

        private async void OnScriptDialogOpening(object sender, CoreWebView2ScriptDialogOpeningEventArgs args)
        {
            try
            {
                await AppContentDialog.Create("Message", args.Message, Locale.GetString("Ok")).ShowAsync();
            }
            catch (Exception ex)
            {
                Log.WriteLocal("ScriptDialog", ex.ToString());
            }
        }

        public bool PostMessage(string name, object args)
        {
            try
            {
                CoreWebView2?.PostWebMessageAsString(JsonConvert.SerializeObject(new { name, args }, Core.Config.EditorJsonSerializerSettings));
                return true;
            }
            catch
            {
                return false;
            }
        }

        private void OnWebMessageReceived(object sender, CoreWebView2WebMessageReceivedEventArgs e)
        {
            // Check the sender before decoding or dispatching a native operation. Also refuse messages while an
            // unexpected document is active, including a message queued by the page that navigation replaced.
            try
            {
                if (!WebViewPagePolicy.CanReceiveMessage(e.Source, CoreWebView2?.Source, EditorPageAddress)) return;
                Transport.EmitWebViewMessage(this, e.TryGetWebMessageAsString());
            }
            catch (Exception ex)
            {
                Log.Debug($"editor message refused: {ex.GetType().Name}");
            }
        }

        private void OnNewWindowRequested(object sender, CoreWebView2NewWindowRequestedEventArgs args)
        {
            args.Handled = true;
            // As a link from the page: a file:/// address to a program asks first here too.
            if (args.IsUserInitiated && IsEditorPage(CoreWebView2?.Source) && PInvoke.GetIsKeyDown(VirtualKey.Control))
                OpenLink(args.Uri);
        }

        /// <summary>
        /// A link followed from the page (Ctrl+click while editing, a click in reading mode or raw HTML, the menu's Open
        /// link). A Markdown file opens in the app as one opened from Explorer does: a tab of this window or a window of its
        /// own, as the settings say ("open files in a new tab"), or the tab it is open in already (the New Window command
        /// always makes a window, and a link went through it). A folder opens in Explorer, a file of a harmless type
        /// (LocalLink.QuietExtensions) in the program Windows has for it; a program or a script asks first, and so does any
        /// other file and any address but the web's and mail's (shown whole) - Cancel the default; a file that is not
        /// there says so, where nothing happened (from flintt/Typedown#8; the audit of 2026-12-23, M2). The page asking
        /// with no click or key of the user's just before (a script in it) is asked about first, whatever the link.
        /// </summary>
        private bool askingUnasked;

        private async void OpenLink(string uri)
        {
            try
            {
                uri = uri?.Trim();
                if (string.IsNullOrEmpty(uri) || uri.StartsWith("#")) return;
                // A click's message can wait behind a busy window thread: two seconds, and late is asked, not lost.
                var unasked = !PInvoke.UserInputRecently(TimeSpan.FromSeconds(2));
                var target = LocalLink.Resolve(uri, System.IO.Path.GetDirectoryName(AppViewModel.FileViewModel.FilePath ?? ""));
                if (unasked)
                {
                    Log.Debug($"editor: a link asked for with no click or key just before: {Core.Utilities.LogText.Address(target.Path ?? uri)}");
                    // One such question at a time: a script asking again and again does not pile them up.
                    if (askingUnasked) return;
                    askingUnasked = true;
                    try { if (!await AskToOpen(TitleText(target.Path ?? uri), Locale.GetString("LinkWithoutInput.Content"), target.Path ?? uri)) return; }
                    finally { askingUnasked = false; }
                }
                switch (target.Kind)
                {
                    case LocalLink.Kind.NotLocal:
                        if (!unasked && !LocalLink.IsWebAddress(uri) && !await AskToOpen(TitleText(uri), Locale.GetString("LinkOtherProgram.Content"), uri)) return;
                        Core.Utilities.Common.OpenUrl(uri);
                        return;
                    // Not there, but a save of it cut off part way left it beside its name: opened, it is put back (the open does).
                    case LocalLink.Kind.Missing when target.Path != null && FileTypeHelper.IsMarkdownFile(target.Path) && Core.Utilities.SafeFile.HasUnfinishedSave(target.Path):
                        Utilities.Common.OpenNewWindow(new[] { target.Path });
                        return;
                    case LocalLink.Kind.Missing:
                        Log.Debug($"editor: a link's file is not there: {Core.Utilities.LogText.Address(target.Path)}");
                        await AppContentDialog.Create(Locale.GetString("DocumentCheck.MissingFile"), target.Path, Locale.GetDialogString("Ok")).ShowAsync(XamlRoot);
                        return;
                    // On another computer than the document's: not looked at (that alone signs in to it), asked about first
                    // (the audit review of 2026-12-23, 2.1 (2)); a program there asks once more, as it would here.
                    case LocalLink.Kind.OtherComputer:
                        Log.Debug($"editor: a link to another computer: {Core.Utilities.LogText.Address(target.Path)}");
                        if (!unasked && !await AskToOpen(TitleText(target.Path), Locale.GetString("LinkOtherComputer.Content"), target.Path)) return;
                        if (FileTypeHelper.IsMarkdownFile(target.Path)) { Utilities.Common.OpenNewWindow(new[] { target.Path }); return; }
                        if (LocalLink.IsProgramOrScript(target.Path) &&
                            !await AskToOpen(System.IO.Path.GetFileName(target.Path), Locale.GetString("LinkRunsProgram.Content"), target.Path)) return;
                        Core.Utilities.Common.OpenUrl(target.Path);
                        return;
                    case LocalLink.Kind.File when FileTypeHelper.IsMarkdownFile(target.Path):
                        Utilities.Common.OpenNewWindow(new[] { target.Path });
                        return;
                    case LocalLink.Kind.File when LocalLink.IsProgramOrScript(target.Path):
                        if (!await AskToOpen(System.IO.Path.GetFileName(target.Path), Locale.GetString("LinkRunsProgram.Content"), target.Path)) return;
                        Core.Utilities.Common.OpenUrl(target.Path);
                        return;
                    case LocalLink.Kind.File when !unasked && !LocalLink.OpensQuietly(target.Path):
                        if (!await AskToOpen(System.IO.Path.GetFileName(target.Path), Locale.GetString("LinkOtherProgram.Content"), target.Path)) return;
                        Core.Utilities.Common.OpenUrl(target.Path);
                        return;
                    default:
                        Core.Utilities.Common.OpenUrl(target.Path);
                        return;
                }
            }
            catch (Exception ex)
            {
                await AppContentDialog.Create(Locale.GetString("Error"), ex.Message, Locale.GetDialogString("Ok")).ShowAsync(XamlRoot);
            }
        }

        /// <summary>"Open {name}?", why and where it leads under it; Cancel the default. True for Open.</summary>
        private async System.Threading.Tasks.Task<bool> AskToOpen(string name, string why, string place)
        {
            var ask = AppContentDialog.Create(string.Format(Locale.GetString("LinkRunsProgram.Title"), name), why + "\n" + place, Locale.GetString("Cancel"), Locale.GetString("Open"));
            ask.DefaultButton = ContentDialogButton.Close;
            return await ask.ShowAsync(XamlRoot) == ContentDialogResult.Primary;
        }

        /// <summary>An address or a path short enough for a dialog's title (the whole of it is under the title).</summary>
        private static string TitleText(string link)
        {
            var name = link.Contains("://") || !link.Contains('\\') ? link : System.IO.Path.GetFileName(link);
            return name.Length <= 60 ? name : name[..57] + "...";
        }

        public void Dispose()
        {
            WebViewController?.Dispose();
            canvas?.Children.Clear();
            disposables.Dispose();
        }

        public Rectangle GetDummyRectangle(Rect rect)
        {
            dummyRectangle.Width = rect.Width;
            dummyRectangle.Height = rect.Height;
            Canvas.SetLeft(dummyRectangle, rect.Left);
            Canvas.SetTop(dummyRectangle, rect.Top);
            return dummyRectangle;
        }

        public Rectangle MoveDummyRectangle(Point offset)
        {
            Canvas.SetLeft(dummyRectangle, Canvas.GetLeft(dummyRectangle) + offset.X);
            Canvas.SetTop(dummyRectangle, Canvas.GetTop(dummyRectangle) + offset.Y);
            return dummyRectangle;
        }
    }
}
