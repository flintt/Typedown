using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Typedown.Core.Models;
using Typedown.Core.Pages.SettingPages;
using Typedown.Core.Services;
using Typedown.Core.Utilities;
using Typedown.Core.ViewModels;
using Typedown.Storage;

namespace Typedown.Core.Controls.SettingControls.SettingItems.UploadConfigItems
{
    /// <summary>
    /// The image upload's "Cloud storage" row (2026-12-04): the connections of one kind saved in Settings > Cloud storage,
    /// for S3 first "its own fields" (what an upload had before), and "Add cloud storage…", which saves the upload, opens
    /// Settings > Cloud storage with a way back, and on coming back picks the connection added there.
    /// </summary>
    public sealed partial class StorageConnectionPicker : StackPanel
    {
        private static string P(string key) => Locale.GetString(key, Locale.ResourceSource.PhoneResources) ?? key;

        // The upload that went to add a connection: its id, the kind, and the connections there were then.
        private static (int ConfigId, StorageKind Kind, HashSet<string> Known)? pending;

        private readonly ComboBox box = new() { MinWidth = 240 };
        private readonly Button add = new();
        private readonly TextBlock none = new() { TextWrapping = TextWrapping.Wrap, Opacity = 0.8, Visibility = Visibility.Collapsed };
        private bool filling;

        public StorageKind Kind { get; set; }

        /// <summary>The upload's own fields are a choice (S3: what an upload had before connections).</summary>
        public bool AllowOwn { get; set; }

        public ImageUploadConfig ImageUploadConfig { get; set; }

        /// <summary>The upload's choice, set before it is shown: a connection's id, or "" for its own fields.</summary>
        public string ConnectionId { get; set; } = "";

        /// <summary>Raised with the id chosen ("" for the own fields).</summary>
        public event Action<string> Changed;

        /// <summary>Called before leaving for Settings > Cloud storage, so the page's edits are in the configuration.</summary>
        public Action BeforeLeaving { get; set; }

        public StorageConnectionPicker()
        {
            Spacing = 8;
            var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
            AutomationProperties.SetAutomationId(box, "ImageUploadConnection");
            AutomationProperties.SetName(box, Locale.GetString("CloudStorage.Title"));
            add.Content = P("cloudAdd");
            AutomationProperties.SetAutomationId(add, "ImageUploadAddCloud");
            AutomationProperties.SetAutomationId(none, "ImageUploadNoConnection");
            row.Children.Add(box);
            row.Children.Add(add);
            Children.Add(row);
            Children.Add(none);
            box.SelectionChanged += OnSelectionChanged;
            add.Click += async (_, _) => await AddAsync();
            Loaded += (_, _) => StorageConnectionStore.Changed += OnStoreChanged;
            Unloaded += (_, _) => StorageConnectionStore.Changed -= OnStoreChanged;
        }

        /// <summary>Shown for the upload, its choice selected (and the connection just added, coming back to it).</summary>
        public void Start(ImageUploadConfig config, string connectionId)
        {
            ImageUploadConfig = config;
            ConnectionId = connectionId ?? "";
            Fill();
            PickAdded();
        }

        private void OnStoreChanged() => DispatcherQueue.TryEnqueue(Fill);

        private void Fill()
        {
            filling = true;
            try
            {
                box.Items.Clear();
                if (AllowOwn) box.Items.Add(Item("", Locale.GetString("ImageUpload.Storage.Own")));
                IReadOnlyList<StorageConnectionStore.Entry> all;
                try { all = StorageConnectionStore.All(); }
                catch (Exception ex) { Log.WriteLocal("ImageUpload", "reading the saved connections: " + ex.Message); all = Array.Empty<StorageConnectionStore.Entry>(); }
                foreach (var e in all.Where(e => e.Connection.Kind == Kind).OrderBy(e => e.Shown, StringComparer.CurrentCultureIgnoreCase))
                    box.Items.Add(Item(e.Id, e.Shown + " · " + e.Connection.Url));
                var chosen = box.Items.OfType<ComboBoxItem>().FirstOrDefault(i => (string)i.Tag == (ConnectionId ?? ""));
                // A connection removed since: said, and none chosen (the upload says so too).
                if (chosen == null && !string.IsNullOrEmpty(ConnectionId))
                {
                    chosen = Item(ConnectionId, Locale.GetString("ImageUpload.Storage.Missing"));
                    box.Items.Insert(0, chosen);
                }
                box.SelectedItem = chosen;
                var noneOfKind = !all.Any(e => e.Connection.Kind == Kind);
                none.Text = Locale.GetString("ImageUpload.Storage.NoneWebDav");
                none.Visibility = noneOfKind && !AllowOwn ? Visibility.Visible : Visibility.Collapsed;
                box.Visibility = noneOfKind && !AllowOwn && string.IsNullOrEmpty(ConnectionId) ? Visibility.Collapsed : Visibility.Visible;
            }
            finally { filling = false; }
        }

        private static ComboBoxItem Item(string id, string text)
        {
            var item = new ComboBoxItem { Tag = id, Content = text };
            AutomationProperties.SetAutomationId(item, "ImageUploadConnection-" + (id.Length > 0 ? id : "own"));
            AutomationProperties.SetName(item, text);
            return item;
        }

        private void OnSelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (filling || box.SelectedItem is not ComboBoxItem item) return;
            Choose((string)item.Tag);
        }

        private void Choose(string id)
        {
            if (id == ConnectionId) return;
            ConnectionId = id;
            Changed?.Invoke(id);
        }

        // Back from Settings > Cloud storage: the connection added there (of this kind) chosen.
        private void PickAdded()
        {
            if (pending is not { } p || ImageUploadConfig == null || p.ConfigId != ImageUploadConfig.Id || p.Kind != Kind) return;
            pending = null;
            var added = StorageConnectionStore.All().Where(e => e.Connection.Kind == Kind && !p.Known.Contains(e.Id)).Select(e => e.Id).FirstOrDefault();
            if (added == null) return;
            Choose(added);
            Fill();
        }

        private async Task AddAsync()
        {
            var app = this.GetService<AppViewModel>();
            var config = ImageUploadConfig;
            if (app == null || config == null) return;
            BeforeLeaving?.Invoke();
            // Saved before leaving (the page saves again as it goes, after this): coming back reads it.
            await this.GetService<ImageUpload>().SaveImageUploadConfig(config);
            pending = (config.Id, Kind, StorageConnectionStore.All().Select(e => e.Id).ToHashSet());
            var frame = this.GetAncestor<Frame>();
            CloudStoragePage.ReturnTo = (Locale.GetString("ImageUpload.Storage.Back"), () =>
            {
                if (frame != null && frame.CanGoBack && frame.BackStack.LastOrDefault()?.SourcePageType == typeof(UploadConfigPage)) frame.GoBack();
                else app.NavigateCommand.Execute("Settings/UploadConfig?" + config.Id);
            });
            app.NavigateCommand.Execute("Settings/CloudStorage");
        }
    }
}
