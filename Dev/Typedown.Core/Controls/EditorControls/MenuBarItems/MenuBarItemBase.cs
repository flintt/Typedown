using System;
using System.Reactive.Disposables;
using Typedown.Core.Interfaces;
using Typedown.Core.Models;
using Typedown.Core.Utilities;
using Typedown.Core.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using muxc = Microsoft.UI.Xaml.Controls;

namespace Typedown.Core.Controls.EditorControls.MenuBarItems
{
    public abstract class MenuBarItemBase : muxc.MenuBarItem
    {
        public AppViewModel ViewModel => DataContext as AppViewModel;

        public SettingsViewModel Settings => ViewModel?.SettingsViewModel;

        private readonly CompositeDisposable disposables = new();

        // This menu's name in the log: its kind and the instance (a window's menu bar is made again when its main page is).
        private string Who => $"{GetType().Name}#{System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(this) % 100000}";

        public MenuBarItemBase()
        {
            Unloaded += OnUnloaded;
            Loaded += OnLoaded;
        }

        // Between its Loaded and its Unloaded, as the events said (IsLoaded and the tree can lag behind them while a page
        // goes): a menu told it is unloaded registers nothing again.
        private bool loaded;

        private void OnLoaded(object sender, Microsoft.UI.Xaml.RoutedEventArgs e)
        {
            loaded = true;
            // The menu's items are shown in a popup of their own, outside the window's tree: they carry the interface's
            // language tag themselves, set now (a menu made after a language change) and on every later application -
            // a menu made while the interface was English drew Chinese in the English fallback font after switching
            // back (UiLanguage).
            SetLanguage();
            Locale.LanguageApplied -= OnLanguageApplied;
            Locale.LanguageApplied += OnLanguageApplied;
            // An exception here runs on the dispatcher with nothing above it to catch it, which on XAML islands
            // takes the process down without a report.
            _ = DispatcherQueue.RunIdleAsync(() =>
            {
                if (!IsLoaded || !loaded) return;
                try
                {
                    disposables.Clear();
                    OnRegisterShortcut();
                    WatchCommands(Items);
                    WatchShortcutSettings(Settings);
                    Log.Debug($"menu shortcuts: {Who} registered as it loaded ({disposables.Count} keys, in its window {InWindowNow()})");
                }
                catch (Exception ex)
                {
                    Log.WriteLocal("MenuShortcutRegister", $"{GetType().Name}\n{ex}");
                }
            });
        }

        /// <summary>
        /// The menu's shortcuts registered (each from its setting, as it is now) and its entries made ready. Called as the
        /// menu loads, and again whenever a shortcut changes (<see cref="ReregisteringShortcuts"/> then): what is not a
        /// shortcut is done only the first time.
        /// </summary>
        protected abstract void OnRegisterShortcut();

        /// <summary>A shortcut was changed (here, in another window, Restore defaults): only the shortcuts are registered again.</summary>
        protected bool ReregisteringShortcuts { get; private set; }

        private SettingsViewModel watchedSettings;
        private bool reregisterQueued;

        // The shortcuts were registered once, as the menu loaded: one changed in Settings applied to this window only once
        // its menu bar was made again (leaving the settings page), and never to the other windows open (OL08, SK04).
        private void WatchShortcutSettings(SettingsViewModel settings)
        {
            if (watchedSettings == settings) return;
            if (watchedSettings != null) watchedSettings.PropertyChanged -= OnSettingChanged;
            watchedSettings = settings;
            if (settings != null) settings.PropertyChanged += OnSettingChanged;
        }

        /// <summary>The menu is in its window's tree now: its ancestors reach the window's content.</summary>
        private bool InWindowNow()
        {
            var top = XamlRoot?.Content as DependencyObject;
            if (top == null) return false;
            for (DependencyObject node = this; node != null; node = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetParent(node))
                if (node == top) return true;
            return false;
        }

        private void OnSettingChanged(object sender, System.ComponentModel.PropertyChangedEventArgs e)
        {
            // Every setting (Restore defaults) or a shortcut's; several at once registered again once.
            if (e.PropertyName != null && !e.PropertyName.StartsWith("Shortcut", StringComparison.Ordinal)) return;
            if (reregisterQueued) return;
            reregisterQueued = true;
            var changed = e.PropertyName ?? "all";
            DispatcherQueue.TryEnqueueSafe(() =>
            {
                reregisterQueued = false;
                if (ViewModel == null) return;
                if (!loaded || !IsLoaded || !InWindowNow())
                {
                    // A menu bar no longer in its window (its page left for the settings and made anew on the way back,
                    // and this one never told it was unloaded): its keys are dropped, not registered again - registered
                    // with the new menu bar's, Last used tab's key ran twice and went nowhere (KB01).
                    WatchShortcutSettings(null);
                    disposables.Clear();
                    Log.Debug($"menu shortcuts: {Who} not in its window any more ({changed} changed, loaded {IsLoaded}): its keys dropped");
                    return;
                }
                try
                {
                    disposables.Clear();
                    ReregisteringShortcuts = true;
                    OnRegisterShortcut();
                    Log.Debug($"menu shortcuts: {Who} registered again ({changed} changed, {disposables.Count} keys)");
                }
                catch (Exception ex)
                {
                    Log.WriteLocal("MenuShortcutRegister", $"{GetType().Name} (again)\n{ex}");
                }
                finally
                {
                    ReregisteringShortcuts = false;
                }
            });
        }

        private void SetLanguage()
        {
            UiLanguage.Set(this);
            UiLanguage.SetItems(Items);
        }

        // On the menu's own thread, and only while it is in its window: a window closed without its menus unloading keeps
        // them subscribed, and they are not touched as the window goes. A window closing as the language changes still
        // has them loaded while they are torn down, and setting the tag then throws: out of a callback on the window's
        // queue, that ended the process (0xc000027b at DispatcherQueue::DeferInvokeCallback, 0x800710dd - LG01 and AC01 in
        // the full suite on w10). The menu is going with its window; nothing is left to tag.
        private void OnLanguageApplied()
        {
            DispatcherQueue.TryEnqueueSafe(() =>
            {
                try
                {
                    if (!IsLoaded || XamlRoot == null) return;
                    SetLanguage();
                }
                catch (Exception ex)
                {
                    Log.Debug($"language: a menu not tagged ({ex.GetType().Name} 0x{ex.HResult:x8}): {ex.Message}");
                }
            });
        }

        private bool watching;

        // A command chosen in a menu left the focus on the menu bar, or on nothing: the letters typed next went nowhere
        // until a click in the text. Once the command has run, the keyboard goes to the editor - unless the command put
        // it somewhere on purpose (the find box, a dialog, the settings page) or a menu is open again. Only a chosen
        // command does this: opening the menus, going from one to the next and Esc are left as they are (handing the
        // keys over on every closing menu closed the next one opened).
        private void WatchCommands(System.Collections.Generic.IList<MenuFlyoutItemBase> items)
        {
            if (watching && items == Items) return;
            if (items == Items) watching = true;
            foreach (var item in items)
            {
                if (item is MenuFlyoutSubItem sub) WatchCommands(sub.Items);
                else if (item is MenuFlyoutItem command) command.Click += OnCommandClick;
            }
        }

        private void OnCommandClick(object sender, Microsoft.UI.Xaml.RoutedEventArgs e)
        {
            var root = XamlRoot;
            if (root == null) return;
            var dispatcher = DispatcherQueue;
            _ = System.Threading.Tasks.Task.Delay(150).ContinueWith(t => _ = dispatcher.RunIdleAsync(_ =>
            {
                if (Microsoft.UI.Xaml.Media.VisualTreeHelper.GetOpenPopupsForXamlRoot(root).Count > 0) return;
                var focused = FocusManager.GetFocusedElement(root);
                if (focused != null && !(focused is muxc.MenuBarItem)) return;
                ViewModel?.MarkdownEditor?.FocusEditor();
            }));
        }

        /// <param name="once">Once per press: the key held (repeated by the system) does nothing more, and is not typed.</param>
        protected void RegisterWindowShortcut(ShortcutKey key, MenuFlyoutItem item, bool once = false)
        {
            RegisterMenuItemShortcut(OnWindowShortcutEvent, key, item, once);
        }

        /// <summary>
        /// A window shortcut with no menu entry behind it — the tab numbers, which are fixed rather than
        /// bindable and would only clutter the menu.
        /// </summary>
        protected void RegisterWindowShortcut(ShortcutKey key, Action action)
        {
            var acc = this.GetService<IKeyboardAccelerator>();
            disposables.Add(acc.Register(key, (s, e) =>
            {
                if (ViewModel == null || PInvoke.GetForegroundWindow() != ViewModel.MainWindow) return;
                if (VimWants(e)) return;
                e.Handled = true;
                _ = DispatcherQueue.TryRunAsync(Windows.UI.Core.CoreDispatcherPriority.Normal, () => action());
            }));
        }

        protected void RegisterEditorShortcut(ShortcutKey key, MenuFlyoutItem item)
        {
            RegisterMenuItemShortcut(OnEditorShortcutEvent, key, item);
        }

        private void RegisterMenuItemShortcut(Func<MenuFlyoutItem, bool> handler, ShortcutKey key, MenuFlyoutItem item, bool once = false)
        {
            var acc = this.GetService<IKeyboardAccelerator>();
            item.KeyboardAcceleratorTextOverride = acc.GetShortcutKeyText(key);
            disposables.Add(acc.Register(key, (s, e) =>
            {
                if (once && e.IsRepeat)
                {
                    if (ViewModel != null && PInvoke.GetForegroundWindow() == ViewModel.MainWindow) e.Handled = true;
                    return;
                }
                if (VimWants(e)) return;
                var taken = handler(item);
                if (taken)
                    e.Handled = true;
                // Which menu (and which instance of it) answered a key, or why it did not.
                Log.Debug($"menu shortcut: {key} at {Who}.{item.Name}: {(taken ? "run" : "not taken")} (loaded {IsLoaded}, in its window {InWindowNow()})");
            }));
        }

        /// <summary>A key Vim needs right now in the focused editor (Settings > Editor > Vim keys): left to the page.</summary>
        protected bool VimWants(KeyEventArgs e)
        {
            if (ViewModel?.SettingsViewModel?.VimMode != true) return false;
            if (!VimKeys.EditorWants(ViewModel.EditorViewModel.VimState, e.Modifiers, e.Key)) return false;
            return EditorHasFocus();
        }

        /// <summary>
        /// The keyboard is in the editor: the focused element is the editor or inside it. On WinUI 3 it is the web view the
        /// editor holds, not the editor itself (it was the editor on XAML Islands, which hosted the page without a
        /// control) - asked for the editor alone, every editor shortcut the page does not handle itself did nothing.
        /// </summary>
        protected bool EditorHasFocus()
        {
            var editor = this.GetService<IMarkdownEditor>() as DependencyObject;
            if (editor == null || XamlRoot == null) return false;
            for (var node = FocusManager.GetFocusedElement(XamlRoot) as DependencyObject; node != null; node = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetParent(node))
                if (node == editor) return true;
            return false;
        }

        private bool OnWindowShortcutEvent(MenuFlyoutItem item)
        {
            // A menu bar on its way out (the main page made again while a key is held) has no window any more.
            if (ViewModel == null || !IsLoaded)
                return false;
            var focused = PInvoke.GetForegroundWindow();
            if (focused != ViewModel.MainWindow)
                return false;
            _ = DispatcherQueue.TryRunAsync(Windows.UI.Core.CoreDispatcherPriority.Normal, () => TriggerMenuFlyoutItem(item));
            return true;
        }

        private bool OnEditorShortcutEvent(MenuFlyoutItem item)
        {
            if (!EditorHasFocus())
                return false;
            _ = DispatcherQueue.TryRunAsync(Windows.UI.Core.CoreDispatcherPriority.Normal, () => TriggerMenuFlyoutItem(item));
            return true;
        }

        private void TriggerMenuFlyoutItem(MenuFlyoutItem item)
        {
            // Same reasoning as OnLoaded: this runs from a dispatcher callback started by a keyboard accelerator.
            try
            {
                item.Command?.Execute(item.CommandParameter);
                if (item is ToggleMenuFlyoutItem toggle)
                    toggle.IsChecked = !toggle.IsChecked;
            }
            catch (Exception ex)
            {
                Log.WriteLocal("MenuShortcutTrigger", $"{GetType().Name} / {item?.Name}\n{ex}");
            }
        }

        private void OnUnloaded(object sender, Microsoft.UI.Xaml.RoutedEventArgs e)
        {
            loaded = false;
            Locale.LanguageApplied -= OnLanguageApplied;
            WatchShortcutSettings(null);
            Log.Debug($"menu shortcuts: {Who} unloaded, {disposables.Count} keys dropped");
            disposables.Clear();
        }
    }
}
