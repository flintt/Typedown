using Typedown.Core.Models;
using Typedown.Core.Models.UploadConfigModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Typedown.Core.Controls.SettingControls.SettingItems.UploadConfigItems
{
    public sealed partial class OSSConfig : UserControl
    {
        public static DependencyProperty ImageUploadConfigProperty { get; } = DependencyProperty.Register(nameof(ImageUploadConfig), typeof(ImageUploadConfig), typeof(OSSConfig), null);
        public ImageUploadConfig ImageUploadConfig { get => (ImageUploadConfig)GetValue(ImageUploadConfigProperty); set => SetValue(ImageUploadConfigProperty, value); }

        public static DependencyProperty OSSConfigModelProperty { get; } = DependencyProperty.Register(nameof(OSSConfigModel), typeof(OSSConfigModel), typeof(OSSConfig), null);
        public OSSConfigModel OSSConfigModel { get => (OSSConfigModel)GetValue(OSSConfigModelProperty); set => SetValue(OSSConfigModelProperty, value); }

        public OSSConfig()
        {
            InitializeComponent();
        }

        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            OSSConfigModel = ImageUploadConfig.LoadUploadConfig() as OSSConfigModel;
            // Stored as typed, as the PowerShell page does: Test upload reads the configuration, not this page.
            OSSConfigModel.PropertyChanged += OnOSSConfigModelPropertyChanged;
            Picker.Kind = Typedown.Storage.StorageKind.S3;
            Picker.AllowOwn = true;
            Picker.BeforeLeaving = () => ImageUploadConfig.StoreUploadConfig(OSSConfigModel);
            Picker.Changed += OnConnectionChanged;
            Picker.Start(ImageUploadConfig, OSSConfigModel.ConnectionId);
            ShowOwnFields();
        }

        private void OnConnectionChanged(string id)
        {
            if (OSSConfigModel == null) return;
            OSSConfigModel.ConnectionId = id;
            ImageUploadConfig.StoreUploadConfig(OSSConfigModel);
            ShowOwnFields();
        }

        // Through a saved connection the endpoint, region, keys and addressing are the connection's: only the bucket, the
        // folder and the public URL are this upload's (the fields are kept, hidden, for an older version).
        private void ShowOwnFields()
        {
            var own = OSSConfigModel?.UsesConnection != true ? Visibility.Visible : Visibility.Collapsed;
            foreach (var e in new FrameworkElement[] { EndpointLabel, EndpointBox, RegionLabel, RegionBox, AccessKeyLabel, AccessKeyBox, SecretKeyLabel, SecretKeyBox, PathStyleBox })
                e.Visibility = own;
            // The hidden rows' spacing would still be there, the bucket alone in a tall card.
            OwnFieldsGrid.RowSpacing = own == Visibility.Visible ? 12 : 0;
        }

        private void OnOSSConfigModelPropertyChanged(object sender, global::System.ComponentModel.PropertyChangedEventArgs e)
        {
            ImageUploadConfig.StoreUploadConfig(OSSConfigModel);
        }

        private void OnUnloaded(object sender, RoutedEventArgs e)
        {
            Picker.Changed -= OnConnectionChanged;
            if (OSSConfigModel != null)
            {
                OSSConfigModel.PropertyChanged -= OnOSSConfigModelPropertyChanged;
                ImageUploadConfig.StoreUploadConfig(OSSConfigModel);
            }
            Bindings?.StopTracking();
        }
    }
}
