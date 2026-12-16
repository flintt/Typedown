using System.Linq;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Typedown.Core.Models;
using Typedown.Core.Models.UploadConfigModels;

namespace Typedown.Core.Controls.SettingControls.SettingItems.UploadConfigItems
{
    /// <summary>
    /// Image upload onto a saved WebDAV connection: which one (Settings > Cloud storage), the folder for the pictures, and
    /// the public URL their links use - required, and said why under it: the editor, other devices and readers open the
    /// link without the WebDAV password (WebDAV answers 401 to them; the editor's page shows pictures without signing in).
    /// </summary>
    public sealed partial class WebDavConfig : UserControl
    {
        public static DependencyProperty ImageUploadConfigProperty { get; } = DependencyProperty.Register(nameof(ImageUploadConfig), typeof(ImageUploadConfig), typeof(WebDavConfig), null);
        public ImageUploadConfig ImageUploadConfig { get => (ImageUploadConfig)GetValue(ImageUploadConfigProperty); set => SetValue(ImageUploadConfigProperty, value); }

        public static DependencyProperty WebDavConfigModelProperty { get; } = DependencyProperty.Register(nameof(WebDavConfigModel), typeof(WebDavConfigModel), typeof(WebDavConfig), null);
        public WebDavConfigModel WebDavConfigModel { get => (WebDavConfigModel)GetValue(WebDavConfigModelProperty); set => SetValue(WebDavConfigModelProperty, value); }

        public WebDavConfig()
        {
            InitializeComponent();
            AutomationProperties.SetAutomationId(FolderBox, "ImageUploadWebDavFolder");
            AutomationProperties.SetAutomationId(PublicUrlBox, "ImageUploadWebDavPublicUrl");
            AutomationProperties.SetAutomationId(PublicUrlHelp, "ImageUploadWebDavPublicUrlHelp");
            AutomationProperties.SetAutomationId(JianguoyunHint, "ImageUploadJianguoyunHint");
            JianguoyunHint.Text = Typedown.Core.Utilities.Locale.GetString("storageJianguoyunFolder", Typedown.Core.Utilities.Locale.ResourceSource.PhoneResources) ?? "";
        }

        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            WebDavConfigModel = ImageUploadConfig.LoadUploadConfig() as WebDavConfigModel;
            WebDavConfigModel.PropertyChanged += OnModelPropertyChanged;
            Picker.Kind = Typedown.Storage.StorageKind.WebDav;
            Picker.AllowOwn = false;
            Picker.BeforeLeaving = () => ImageUploadConfig.StoreUploadConfig(WebDavConfigModel);
            Picker.Changed += OnConnectionChanged;
            Picker.Start(ImageUploadConfig, WebDavConfigModel.ConnectionId);
            ShowHint();
        }

        // Jianguoyun: a folder at the top of /dav/ becomes a new sync folder (the user, 2026-12-04).
        private void ShowHint()
        {
            Typedown.Storage.StorageConnection connection = null;
            try { connection = Typedown.Core.Services.StorageConnectionStore.All().FirstOrDefault(e => e.Id == WebDavConfigModel?.ConnectionId)?.Connection; }
            catch (System.Exception) { }
            JianguoyunHint.Visibility = connection != null && Typedown.Core.Pages.SettingPages.CloudStorageEditor.NeedsJianguoyunHint(connection, WebDavConfigModel.UploadPath) ? Visibility.Visible : Visibility.Collapsed;
        }

        private void OnConnectionChanged(string id)
        {
            if (WebDavConfigModel == null) return;
            WebDavConfigModel.ConnectionId = id;
            ImageUploadConfig.StoreUploadConfig(WebDavConfigModel);
            ShowHint();
        }

        private void OnModelPropertyChanged(object sender, System.ComponentModel.PropertyChangedEventArgs e)
        {
            ImageUploadConfig.StoreUploadConfig(WebDavConfigModel);
            ShowHint();
        }

        private void OnUnloaded(object sender, RoutedEventArgs e)
        {
            Picker.Changed -= OnConnectionChanged;
            if (WebDavConfigModel != null)
            {
                WebDavConfigModel.PropertyChanged -= OnModelPropertyChanged;
                ImageUploadConfig.StoreUploadConfig(WebDavConfigModel);
            }
            Bindings?.StopTracking();
        }
    }
}
