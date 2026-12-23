using System;
using Typedown.Core.Enums;
using Typedown.Core.Services;
using Typedown.Core.Utilities;
using Typedown.Core.ViewModels;
using Windows.Globalization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Typedown.Core.Controls.SettingControls.SettingItems
{
    public sealed partial class GeneralSetting : UserControl
    {
        public AppViewModel ViewModel => DataContext as AppViewModel;

        public SettingsViewModel Settings => ViewModel?.SettingsViewModel;

        public GeneralSetting()
        {
            InitializeComponent();
        }

        /// <summary>
        /// "Reload even with unsaved changes": there only with Auto reload on and "Ask before reload" off - with the asking
        /// on it does nothing, and shown it said it might (Typedown PR #5's review).
        /// </summary>
        public static bool IsReloadUnsavedItemLoad(bool autoReload, bool askBeforeReload) => autoReload && !askBeforeReload;

        public static bool IsStartupOpenFolderItemLoad(FolderStartupAction action)
        {
            return action == FolderStartupAction.OpenFolder;
        }

        /// <summary>The Markdown file icon is offered: not in the Store's package (FileTypeIcon.Available).</summary>
        public static bool FileIconAvailable => FileTypeIcon.Available;

        /// <summary>A copy run from a folder: the row that registers the file type for the user and takes it away.</summary>
        public static bool FileIconPortable => FileTypeIcon.IsPortable;

        public static Visibility CustomIconVisibility(MarkdownFileIcon icon) => icon == MarkdownFileIcon.Custom ? Visibility.Visible : Visibility.Collapsed;

        /// <summary>Beside the automation switch: not available while running as administrator (audit L11), read as the page shows.</summary>
        private void OnAutomationHintLoaded(object sender, RoutedEventArgs e) =>
            ((FrameworkElement)sender).Visibility = Visible(ElevatedStart.AutomationWithheld());

        public static Visibility Visible(bool value) => value ? Visibility.Visible : Visibility.Collapsed;

        public static Visibility Collapsed(bool value) => value ? Visibility.Collapsed : Visibility.Visible;

        // The box shows the setting; a choice made in it is applied by OnFileIconChanged (Custom... asks for a file first,
        // and goes back to what it was when none is given), never by a two-way binding.
        private bool showingFileIcon;

        // Only when the box shows another choice, and by index: the setting's value is a new box each time, and set as
        // the SelectedItem again from inside the box's own SelectionChanged (a choice applied, ApplyFileIcon) the box
        // kept that box, which matched no item of its list, so UI Automation read the selection as the enum's own name
        // ("App" for "App icon": E2E SC01).
        private void ShowFileIcon()
        {
            if (Settings == null || fileIconBox == null) return;
            var icons = Typedown.Core.Enums.Enumerable.MarkdownFileIcons;
            var index = icons.Count - 1;
            while (index >= 0 && icons[index] != Settings.MarkdownFileIcon) index--;
            if (fileIconBox.SelectedIndex == index) return;
            Log.Debug($"file icon: the box shows {Settings.MarkdownFileIcon} (was {fileIconBox.SelectedItem})");
            showingFileIcon = true;
            try { fileIconBox.SelectedIndex = index; }
            finally { showingFileIcon = false; }
        }

        private ComboBox fileIconBox;

        private void OnFileIconBoxLoaded(object sender, RoutedEventArgs e)
        {
            fileIconBox = sender as ComboBox;
            ShowFileIcon();
            // Changed elsewhere too: another window, the start's check (a custom file gone), Restore defaults.
            if (Settings != null && watchedSettings == null)
            {
                watchedSettings = Settings;
                watchedSettings.PropertyChanged += OnSettingChanged;
            }
        }

        private SettingsViewModel watchedSettings;

        private void OnSettingChanged(object sender, System.ComponentModel.PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(SettingsViewModel.MarkdownFileIcon)) DispatcherQueue.TryEnqueue(ShowFileIcon);
        }

        private async void OnFileIconChanged(object sender, SelectionChangedEventArgs e)
        {
            if (showingFileIcon || Settings == null || (sender as ComboBox)?.SelectedItem is not MarkdownFileIcon choice || choice == Settings.MarkdownFileIcon) return;
            Log.Debug($"file icon: {choice} chosen in the box (the setting {Settings.MarkdownFileIcon})");
            if (choice == MarkdownFileIcon.Custom)
            {
                if (!await PickCustomIconAsync()) { ShowFileIcon(); return; }
            }
            else Settings.MarkdownFileIcon = choice;
            ApplyFileIcon(register: true);
        }

        private async void OnBrowseFileIcon(object sender, RoutedEventArgs e)
        {
            if (await PickCustomIconAsync()) ApplyFileIcon(register: true);
        }

        // An .ico or .png picked (a test's own file in the test host), made into the app's own icon file: the setting
        // then names it. Not usable: the reader is told, nothing changes.
        private async System.Threading.Tasks.Task<bool> PickCustomIconAsync()
        {
            var path = FileTypeIcon.PickOverride;
            if (path == null)
            {
                var picker = new Windows.Storage.Pickers.FileOpenPicker();
                picker.FileTypeFilter.Add(".ico");
                picker.FileTypeFilter.Add(".png");
                picker.SetOwnerWindow(ViewModel.MainWindow);
                path = (await FilePickersExtensions.ShowAsync(() => picker.PickSingleFileAsync()))?.Path;
            }
            if (string.IsNullOrEmpty(path)) return false;
            var icon = await FileTypeIcon.ImportAsync(path);
            if (icon == null)
            {
                await AppContentDialog.Create(Locale.GetString("Error"), Locale.GetString("General.MarkdownFileIcon.Unusable"), Locale.GetString("Ok")).ShowAsync(ViewModel.XamlRoot);
                return false;
            }
            Settings.MarkdownFileIconPath = icon;
            Settings.MarkdownFileIcon = MarkdownFileIcon.Custom;
            return true;
        }

        // The setting written for Explorer: a portable copy registers the file type with it. A custom file not usable
        // (gone since it was picked) goes back to the Markdown icon.
        private void ApplyFileIcon(bool register)
        {
            if (FileTypeIcon.IsPortable && register) Settings.MarkdownFileTypeRegistered = true;
            var registered = Settings.MarkdownFileTypeRegistered;
            if (!FileTypeIcon.Apply(Settings.MarkdownFileIcon, Settings.MarkdownFileIconPath, registered))
            {
                Settings.MarkdownFileIcon = MarkdownFileIcon.Markdown;
                Settings.MarkdownFileIconPath = "";
                FileTypeIcon.Apply(MarkdownFileIcon.Markdown, null, registered);
            }
            ShowFileIcon();
        }

        private void OnRegisterFileType(object sender, RoutedEventArgs e) => ApplyFileIcon(register: true);

        private void OnUnregisterFileType(object sender, RoutedEventArgs e)
        {
            FileTypeIcon.Unregister();
            Settings.MarkdownFileTypeRegistered = false;
        }

        /// <summary>
        /// Windows' Default apps settings, where the reader picks this app for .md files: the Store's package cannot set
        /// itself as the default (Windows asks the reader), and has no installer to do it (todo F23). A packaged copy asks
        /// for its own page there by its AUMID (registeredAUMID, Windows 11 22H2 and later; an older Windows ignores it and
        /// shows the list); when that is refused, or for a copy not packaged, the list itself.
        /// </summary>
        public static async System.Threading.Tasks.Task<bool> OpenDefaultAppsAsync()
        {
            const string list = "ms-settings:defaultapps";
            string own = null;
            try
            {
                if (Config.IsPackaged)
                {
                    var entries = await Windows.ApplicationModel.Package.Current.GetAppListEntriesAsync();
                    var aumid = entries.Count > 0 ? entries[0].AppUserModelId : null;
                    if (!string.IsNullOrEmpty(aumid)) own = list + "?registeredAUMID=" + Uri.EscapeDataString(aumid);
                }
            }
            catch (Exception ex) { Log.Debug($"default apps: the package's AUMID not read ({ex.Message})"); }
            foreach (var uri in own != null ? new[] { own, list } : new[] { list })
            {
                try
                {
                    if (await Windows.System.Launcher.LaunchUriAsync(new Uri(uri)))
                    {
                        Log.Debug($"default apps: opened {uri}");
                        return true;
                    }
                }
                catch (Exception ex) { Log.Debug($"default apps: {uri} not opened ({ex.Message})"); }
            }
            return false;
        }

        private async void OnOpenDefaultApps(object sender, RoutedEventArgs e) => await OpenDefaultAppsAsync();

        private void OnUnloaded(object sender, RoutedEventArgs e)
        {
            if (watchedSettings != null) watchedSettings.PropertyChanged -= OnSettingChanged;
            watchedSettings = null;
            Bindings?.StopTracking();
        }
    }
}
