using PropertyChanged;
using System;
using System.ComponentModel;
using System.Linq;
using System.Reactive.Disposables;
using System.Reactive.Linq;
using Typedown.Core.Utilities;
using Typedown.Core.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace Typedown.Core.Controls
{
    public sealed partial class MainContent : UserControl, INotifyPropertyChanged
    {
        private static DependencyProperty IsLeftPaneLoadProperty = DependencyProperty.Register(nameof(IsLeftPaneLoad), typeof(bool), typeof(MainContent), new(false));
        private bool IsLeftPaneLoad { get => (bool)GetValue(IsLeftPaneLoadProperty); set => SetValue(IsLeftPaneLoadProperty, value); }

        private static DependencyProperty LeftPaneMaxWidthProperty = DependencyProperty.Register(nameof(LeftPaneMaxWidth), typeof(double), typeof(MainContent), new(0d));
        private double LeftPaneMaxWidth { get => (double)GetValue(LeftPaneMaxWidthProperty); set => SetValue(LeftPaneMaxWidthProperty, value); }

        public AppViewModel ViewModel => DataContext as AppViewModel;

        public SettingsViewModel Settings => ViewModel?.SettingsViewModel;

        private readonly CompositeDisposable disposables = new();

        public MainContent()
        {
            InitializeComponent();
            // The window's colours as soon as its settings are known, before its first frame: set on Loaded only, the
            // first frames showed the default brushes - with Mica on (Windows 11), its light backdrop around and under the
            // editor, a white flash at the start of a Sepia window (hp88, 1.4.1.13). Loaded keeps them in step after.
            DataContextChanged += (_, _) =>
            {
                if (Settings == null || IsLoaded) return;
                UpdateBackground(Settings.UseEditorMicaEffect);
                UpdateThemeColours();
            };
        }

        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            StartupTiming.Reached("main content loaded");
            disposables.Add(Settings.WhenPropertyChanged(nameof(Settings.SidePaneOpen)).Cast<bool>().Subscribe(x => UpdateSidePaneState(x, true)));
            disposables.Add(Settings.WhenPropertyChanged(nameof(Settings.UseEditorMicaEffect)).Cast<bool>().StartWith(Settings.UseEditorMicaEffect).Subscribe(x => UpdateBackground(x)));
            disposables.Add(Settings.WhenPropertyChanged(nameof(Settings.CustomTheme)).StartWith(Settings.CustomTheme).Subscribe(_ => UpdateThemeColours()));
            disposables.Add(Settings.WhenPropertyChanged(nameof(Settings.SidePaneOnRight)).Cast<bool>().StartWith(Settings.SidePaneOnRight).Subscribe(ArrangeSide));
            UpdateSidePaneState(Settings.SidePaneOpen, false);
            EditionHooks.SidePanelChanged += OnEditionPanelChanged;
            disposables.Add(Disposable.Create(() => EditionHooks.SidePanelChanged -= OnEditionPanelChanged));
            ShowEditionPanel();
            EditionHooks.BarChanged += OnEditionBarChanged;
            disposables.Add(Disposable.Create(() => EditionHooks.BarChanged -= OnEditionBarChanged));
            ShowEditionBar();
            if (ViewModel?.TabsViewModel is { } tabs)
            {
                tabs.ViewChanged += OnViewChanged;
                disposables.Add(Disposable.Create(() => tabs.ViewChanged -= OnViewChanged));
            }
            ShowViewBar();
        }

        private void OnViewChanged(Models.DocumentView view)
        {
            if (DispatcherQueue.HasThreadAccess) ShowViewBar();
            else DispatcherQueue.TryEnqueueSafe(ShowViewBar);
        }

        // A read-only view's bar while its tab is shown (TabsViewModel.ViewChanged); the page before this one (left for the
        // settings) lets it go, as an edition's bar.
        private void ShowViewBar()
        {
            var bar = ViewModel?.TabsViewModel?.ActiveView?.Bar;
            if (bar == null)
            {
                ViewBarHost.Content = null;
                ViewBarHost.Visibility = Visibility.Collapsed;
                return;
            }
            if (ViewBarHost.Content == bar) { ViewBarHost.Visibility = Visibility.Visible; return; }
            if (barHosts.TryGetValue(bar, out var held) && held != ViewBarHost && held.Content == bar) held.Content = null;
            else if ((bar as FrameworkElement)?.Parent is ContentPresenter owner && owner != ViewBarHost) owner.Content = null;
            barHosts.AddOrUpdate(bar, ViewBarHost);
            ViewBarHost.Content = bar;
            ViewBarHost.Visibility = Visibility.Visible;
        }

        private void OnEditionBarChanged(AppViewModel app)
        {
            if (app != ViewModel) return;
            if (DispatcherQueue.HasThreadAccess) ShowEditionBar();
            else DispatcherQueue.TryEnqueueSafe(ShowEditionBar);
        }

        // Which page's host holds an edition bar's content now: the page before this one (left for the settings) lets it go.
        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<object, ContentPresenter> barHosts = new();

        private void ShowEditionBar()
        {
            var bar = EditionHooks.BarOf(ViewModel);
            if (bar?.Content == null)
            {
                EditionBarHost.Content = null;
                EditionBarHost.Visibility = Visibility.Collapsed;
                return;
            }
            if (barHosts.TryGetValue(bar.Content, out var held) && held != EditionBarHost && held.Content == bar.Content) held.Content = null;
            barHosts.AddOrUpdate(bar.Content, EditionBarHost);
            EditionBarHost.Content = bar.Content;
            EditionBarHost.Visibility = Visibility.Visible;
        }

        // An edition's panel shown or closed for this window: the host takes it (on the window's own thread).
        private void OnEditionPanelChanged(AppViewModel app)
        {
            if (app != ViewModel) return;
            if (DispatcherQueue.HasThreadAccess) ShowEditionPanel();
            else DispatcherQueue.TryEnqueueSafe(ShowEditionPanel);
        }

        // Which page's scroller holds an edition panel's content now.
        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<object, ScrollViewer> panelHosts = new();

        private void ShowEditionPanel()
        {
            var panel = EditionHooks.SidePanelOf(ViewModel);
            if (panel?.Content == null)
            {
                EditionPanelScroller.Content = null;
                EditionPanelHost.Visibility = Visibility.Collapsed;
                return;
            }
            // The page before this one (left for the settings, and made anew on the way back) may still hold the panel's
            // content: it is let go first. Its Parent did not always name that page's scroller, and the content set here
            // while still there threw (0x800F1000, "Element is already the child of another element"; the reader's
            // 1.4.0.24, the designer open, the language changed in the settings).
            if (panelHosts.TryGetValue(panel.Content, out var held) && held != EditionPanelScroller && held.Content == panel.Content) held.Content = null;
            else if ((panel.Content as FrameworkElement)?.Parent is ContentControl owner && owner != EditionPanelScroller) owner.Content = null;
            panelHosts.AddOrUpdate(panel.Content, EditionPanelScroller);
            EditionPanelTitle.Text = panel.Title ?? "";
            EditionPanelHost.Width = panel.Width;
            EditionPanelScroller.Content = panel.Content;
            EditionPanelHost.Visibility = Visibility.Visible;
        }

        private void OnEditionPanelClose(object sender, RoutedEventArgs e)
        {
            var panel = EditionHooks.SidePanelOf(ViewModel);
            if (panel != null) EditionHooks.CloseSidePanel(ViewModel, panel.Id);
        }

        private void UpdateSidePaneState(bool sidePaneOpen, bool useTransitions = true)
        {
            VisualStateManager.GoToState(this, sidePaneOpen ? "SidePaneExpand" : "SidePaneCollapse", useTransitions && Settings.AnimationEnable);
        }

        private void UpdateBackground(bool useMica)
        {
            if (themedBackground != null) return; // a custom theme paints this instead
            MainContentGrid.Background = Resources[useMica ? "MicaContentBackgroundBrush" : "SolidContentBackgroundBrush"] as Brush;
        }

        private Brush themedBackground;

        /// <summary>
        /// A custom theme may colour the window around the editor as well; what it leaves out keeps the colours
        /// of the built-in theme it builds on. Clearing a value puts the resource-driven colour back.
        /// </summary>
        private void UpdateThemeColours()
        {
            var theme = ThemeFiles.Find(Settings.CustomTheme);
            themedBackground = ThemeFiles.Brush(theme?.Background);
            var surface = ThemeFiles.Brush(theme?.Surface) ?? themedBackground;
            if (themedBackground != null)
                MainContentGrid.Background = themedBackground;
            else
                UpdateBackground(Settings.UseEditorMicaEffect);
            if (SplitterLine != null)
            {
                var border = ThemeFiles.Brush(theme?.Border);
                if (border != null) SplitterLine.Background = border;
                else SplitterLine.ClearValue(Border.BackgroundProperty);
            }
            if (LeftPane != null)
            {
                var foreground = ThemeFiles.Brush(theme?.Foreground) ?? ThemeFiles.Readable(theme?.Surface ?? theme?.Background);
                if (surface != null) LeftPane.Background = surface;
                else LeftPane.ClearValue(Control.BackgroundProperty);
                if (foreground != null) LeftPane.Foreground = foreground;
                else LeftPane.ClearValue(Control.ForegroundProperty);
            }
            // An edition's panel beside the document: coloured as the side pane is.
            var panelForeground = ThemeFiles.Brush(theme?.Foreground) ?? ThemeFiles.Readable(theme?.Surface ?? theme?.Background);
            if (surface != null) EditionPanelHost.Background = surface;
            else EditionPanelHost.Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent);
            foreach (var target in new Control[] { EditionPanelScroller, EditionPanelClose })
            {
                if (panelForeground != null) target.Foreground = panelForeground;
                else target.ClearValue(Control.ForegroundProperty);
            }
            if (panelForeground != null) EditionPanelTitle.Foreground = panelForeground;
            else EditionPanelTitle.ClearValue(TextBlock.ForegroundProperty);
        }

        [SuppressPropertyChangedWarnings]
        private void OnSizeChanged(object sender, SizeChangedEventArgs e)
        {
            LeftPaneMaxWidth = ActualWidth - 40;
        }

        private void OnUnloaded(object sender, RoutedEventArgs e)
        {
            EditionBarHost.Content = null;
            ViewBarHost.Content = null;
            disposables.Clear();
            Bindings?.StopTracking();
        }

        // The side pane's column outermost on its side: the definitions in that order, the pane and the document in theirs.
        public static int PaneColumn(bool right) => right ? 2 : 0;

        public static int DocumentColumnIndex(bool right) => right ? 0 : 2;

        private void ArrangeSide(bool right)
        {
            var columns = MainContentGrid.ColumnDefinitions;
            var order = right ? new[] { DocumentColumn, SplitterColumn, LeftPaneColumn } : new[] { LeftPaneColumn, SplitterColumn, DocumentColumn };
            if (columns.Count == 3 && columns[0] == order[0] && columns[2] == order[2]) return;
            columns.Clear();
            foreach (var column in order) columns.Add(column);
        }

        // Where the pane slides in from: off the window's edge on its side.

        public static bool IsTabBarLoad(int tabCount, bool alwaysShow) => alwaysShow || tabCount > 1;

        public static double GetPaneOffset(GridLength length, bool right) => right ? length.Value : -length.Value;
    }
}
