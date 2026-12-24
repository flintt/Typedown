using Typedown.Core.Utilities;
using Windows.ApplicationModel;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Typedown.Core.Controls
{
    public sealed partial class AboutApp : UserControl
    {
        public AboutApp()
        {
            InitializeComponent();
        }

        // From Typedown.Automation.Brand: the edition's own link and feedback place.
        public static string LinkText => Typedown.Automation.Brand.AboutLinkText;
        public static System.Uri LinkUrl => new(Typedown.Automation.Brand.AboutLinkUrl);

        public static string GetAppVersion()
        {
            string version;
            if (Config.IsPackaged)
            {
                var packageVersion = Package.Current.Id.Version;
                version = string.Format("{0}.{1}.{2}.{3}", packageVersion.Major, packageVersion.Minor, packageVersion.Build, packageVersion.Revision);
                return string.IsNullOrWhiteSpace(Config.TestBuild) ? version : version + " (" + Config.TestBuild + ")";
            }

            // The entry assembly is Typedown.exe, whose version comes from the release number in its csproj;
            // use it here so an unpackaged build reports the application version rather than the library version.
            var assemblyVersion = (System.Reflection.Assembly.GetEntryAssembly() ?? System.Reflection.Assembly.GetExecutingAssembly()).GetName().Version;
            version = string.Format("{0}.{1}.{2}.{3}", assemblyVersion.Major, assemblyVersion.Minor, assemblyVersion.Build, assemblyVersion.Revision);
            var buildKind = string.IsNullOrWhiteSpace(Config.TestBuild) ? "Unpackaged" : Config.TestBuild + ", Unpackaged";
            return version + " (" + buildKind + ")";
        }

        /// <summary>
        /// The ways to give feedback an edition offers instead of the link (set from Edition.Initialize): Send feedback
        /// opens them as a menu. Typedown leaves it null and the button opens its GitHub issues.
        /// </summary>
        public static System.Func<ViewModels.AppViewModel, System.Collections.Generic.IEnumerable<MenuFlyoutItemBase>> FeedbackItems { get; set; }

        private void FeedBackButton_Click(object sender, Microsoft.UI.Xaml.RoutedEventArgs e)
        {
            try
            {
                var items = FeedbackItems?.Invoke(this.GetService<ViewModels.AppViewModel>());
                if (items != null)
                {
                    var menu = new MenuFlyout();
                    foreach (var item in items) menu.Items.Add(item);
                    if (menu.Items.Count > 0)
                    {
                        menu.ShowAt(FeedBackButton);
                        return;
                    }
                }
            }
            catch (System.Exception ex)
            {
                Utilities.Log.WriteLocal("AboutFeedback", ex.ToString());
            }
            // Feedback goes to the edition's GitHub issues, where it reaches the people who build it, rather
            // than the original author's server that the in-app dialog posted to.
            Utilities.Common.OpenUrl(Typedown.Automation.Brand.FeedbackUrl);
        }

        private string updatePage;

        private void ShowUpdatePanel()
        {
            UpdatePanel.Visibility = Services.UpdateCheck.Available ? Visibility.Visible : Visibility.Collapsed;
            CheckForUpdatesButton.Visibility = UpdatePanel.Visibility;
            AutoUpdateCheck.Visibility = UpdatePanel.Visibility;
            var settings = this.GetService<ViewModels.SettingsViewModel>();
            if (settings != null) AutoUpdateCheck.IsChecked = settings.CheckForUpdatesAutomatically;
        }

        private void AutoUpdateCheck_Changed(object sender, RoutedEventArgs e)
        {
            var settings = this.GetService<ViewModels.SettingsViewModel>();
            if (settings != null && settings.CheckForUpdatesAutomatically != (AutoUpdateCheck.IsChecked == true))
                settings.CheckForUpdatesAutomatically = AutoUpdateCheck.IsChecked == true;
        }

        private async void CheckForUpdatesButton_Click(object sender, RoutedEventArgs e)
        {
            CheckForUpdatesButton.IsEnabled = false;
            UpdatePageLink.Visibility = Visibility.Collapsed;
            UpdateProgress.Visibility = Visibility.Visible;
            UpdateProgress.IsActive = true;
            UpdateStatus.Text = Locale.GetString("About.CheckingForUpdates");
            try
            {
                var info = await Services.UpdateCheck.CheckAsync();
                updatePage = info.PageUrl;
                if (info.IsNewer)
                {
                    UpdateStatus.Text = string.Format(Locale.GetString("About.UpdateFound"), info.Latest.ToString(3));
                    UpdatePageLink.Visibility = Visibility.Visible;
                }
                else UpdateStatus.Text = string.Format(Locale.GetString("About.UpToDate"), info.Current.ToString(3));
            }
            catch (System.Exception ex)
            {
                Utilities.Log.Debug($"updates: the check asked for failed: {ex.Message}");
                UpdateStatus.Text = string.Format(Locale.GetString("About.UpdateCheckFailed"), ex.Message.Split('\n')[0]);
            }
            finally
            {
                UpdateProgress.IsActive = false;
                UpdateProgress.Visibility = Visibility.Collapsed;
                CheckForUpdatesButton.IsEnabled = true;
            }
        }

        private void UpdatePageLink_Click(object sender, RoutedEventArgs e)
        {
            if (!string.IsNullOrEmpty(updatePage)) Utilities.Common.OpenUrl(updatePage);
        }

        private void OpenLogFolderButton_Click(object sender, Microsoft.UI.Xaml.RoutedEventArgs e)
        {
            try
            {
                System.IO.Directory.CreateDirectory(Utilities.Log.LogFolder);
                System.Diagnostics.Process.Start("explorer.exe", $"\"{Utilities.Log.LogFolder}\"");
            }
            catch (System.Exception ex)
            {
                Utilities.Log.Debug($"about: could not open the log folder: {ex.Message}");
            }
        }

        private async void OpenSourceButton_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                var path = System.IO.Path.Combine(System.AppContext.BaseDirectory, "ThirdPartyNotices.txt");
                await ShowTextAsync(XamlRoot, Locale.GetString("OpenSourceSoftware"), System.IO.File.ReadAllText(path));
            }
            catch (System.Exception ex)
            {
                Utilities.Log.WriteLocal("AboutOpenSource", ex.ToString());
            }
        }

        /// <summary>
        /// A long text (the licences) in a dialog, to read and copy from: a read-only box that scrolls, as wide as the
        /// window allows; in a fixed-width font unless <paramref name="monospace"/> is false (prose, not a laid-out file).
        /// </summary>
        public static async System.Threading.Tasks.Task ShowTextAsync(XamlRoot root, string title, string text, bool monospace = true)
        {
            var box = new TextBox
            {
                // AcceptsReturn before the text: a box that does not take returns cuts what it is given at the first line
                // break (the terms showed their title alone, FB01 on w10).
                AcceptsReturn = true,
                IsReadOnly = true,
                TextWrapping = TextWrapping.Wrap,
                FontSize = monospace ? 12 : 14,
                Width = System.Math.Min(640, root.Size.Width - 120),
                Height = System.Math.Max(200, System.Math.Min(520, root.Size.Height - 220)),
            };
            box.Text = text;
            if (monospace) box.FontFamily = new Microsoft.UI.Xaml.Media.FontFamily("Consolas");
            ScrollViewer.SetVerticalScrollBarVisibility(box, ScrollBarVisibility.Auto);
            await AppContentDialog.Create(title, box, Locale.GetDialogString("Ok")).ShowAsync(root);
        }

        /// <summary>
        /// Links an edition adds to the line of links (its terms, its policy, its site; set from Edition.Initialize), made
        /// each time the page is shown. Typedown leaves it null. What an edition sells is a settings category of its own
        /// (EditionHooks.AddSettingsCategory), not a section of this page.
        /// </summary>
        public static System.Func<System.Collections.Generic.IEnumerable<UIElement>> EditionLinks { get; set; }

        // The links in their line, a dot between each two; the edition's after the app's own.
        private void FillLinks()
        {
            LinkRow.Children.Clear();
            var links = new System.Collections.Generic.List<UIElement> { BasedOnLink, OpenSourceButton };
            try
            {
                var more = EditionLinks?.Invoke();
                if (more != null) links.AddRange(System.Linq.Enumerable.Where(more, x => x != null));
            }
            catch (System.Exception ex)
            {
                Utilities.Log.WriteLocal("AboutEditionLinks", ex.ToString());
            }
            for (var i = 0; i < links.Count; i++)
            {
                if (i > 0) LinkRow.Children.Add(new TextBlock { Text = "·", VerticalAlignment = VerticalAlignment.Center, Opacity = 0.6 });
                if (links[i] is HyperlinkButton link) link.Padding = new Thickness(link == BasedOnLink ? 12 : 6, 5, 6, 6);
                LinkRow.Children.Add(links[i]);
            }
        }

        private async void CopyVersionButton_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                var package = new Windows.ApplicationModel.DataTransfer.DataPackage();
                package.SetText($"{Config.AppName} {GetAppVersion()}");
                Windows.ApplicationModel.DataTransfer.Clipboard.SetContent(package);
                // Copied: a tick for a moment where the copy sign was.
                CopyVersionIcon.Glyph = "\uE73E";
                await System.Threading.Tasks.Task.Delay(1500);
                CopyVersionIcon.Glyph = "\uE8C8";
            }
            catch (System.Exception ex)
            {
                Utilities.Log.WriteLocal("AboutCopyVersion", ex.ToString());
            }
        }

        private void WhatsNewButton_Click(object sender, RoutedEventArgs e)
        {
            var app = this.GetService<ViewModels.AppViewModel>();
            if (app == null) return;
            // Back to the document area first: the document opens in a tab there.
            app.NavigateCommand.Execute("Main");
            _ = Services.WhatsNew.OpenAsync(app);
        }

        private void ShowWhatsNewCheck_Changed(object sender, RoutedEventArgs e)
        {
            var settings = this.GetService<ViewModels.SettingsViewModel>();
            if (settings != null && settings.ShowWhatsNew != (ShowWhatsNewCheck.IsChecked == true))
                settings.ShowWhatsNew = ShowWhatsNewCheck.IsChecked == true;
        }

        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            ShowUpdatePanel();
            var settings = this.GetService<ViewModels.SettingsViewModel>();
            if (settings != null) ShowWhatsNewCheck.IsChecked = settings.ShowWhatsNew;
            FillLinks();
        }

        private void OnUnloaded(object sender, RoutedEventArgs e)
        {
            Bindings?.StopTracking();
        }
    }
}
