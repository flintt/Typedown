using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Typedown.Core.Services;
using Typedown.Core.Utilities;
using Typedown.Storage;

namespace Typedown.Core.Controls
{
    /// <summary>
    /// Save as remote… (docs/remote-tree-design.md §3.5, §3.6): one of the side bar's remote folders, a folder in it picked
    /// level by level (each listed through its location's session, in the background), and the file's name. Returns the
    /// remote path chosen (or null); the save itself is the caller's.
    /// </summary>
    public static class RemoteSaveAsDialog
    {
        private static string S(string key, string fallback) => Locale.GetString(key) ?? fallback;

        public static AppContentDialog OpenDialog { get; private set; }

        public static async Task<string> PickAsync(XamlRoot root, string suggestedName)
        {
            var locations = RemoteLocations.Shared.All;
            if (locations.Count == 0)
            {
                // The way to one right here (the user's list, 72: a message with no next step): added, then picked from.
                var none = AppContentDialog.Create(S("RemoteDoc.SaveAsRemote", "Save as remote"), S("RemoteDoc.NoLocations", "No remote folder has been added yet."),
                    S("Cancel", "Cancel"), (S("RemoteTree.Add", "Add remote folder")) + "…");
                none.DefaultButton = ContentDialogButton.Primary;
                AutomationProperties.SetAutomationId(none, "RemoteSaveNoLocations");
                if (await none.ShowAsync(root) != ContentDialogResult.Primary || await RemoteFolderDialog.AddAsync(root) == null) return null;
                locations = RemoteLocations.Shared.All;
                if (locations.Count == 0) return null;
            }
            var panel = new StackPanel { Spacing = 8, MinWidth = 380 };
            var box = new ComboBox { Header = S("RemoteDoc.Location", "Remote folder"), HorizontalAlignment = HorizontalAlignment.Stretch };
            AutomationProperties.SetAutomationId(box, "RemoteSaveLocation");
            foreach (var l in locations)
            {
                var item = new ComboBoxItem { Content = l.Name, Tag = l.Id };
                AutomationProperties.SetAutomationId(item, "RemoteSaveLocation-" + l.Id);
                box.Items.Add(item);
            }
            var where = new TextBlock { FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap };
            var list = new ListView { Height = 180, SelectionMode = ListViewSelectionMode.None };
            AutomationProperties.SetAutomationId(list, "RemoteSaveFolders");
            var name = new TextBox { Header = S("RemoteDoc.FileName", "File name"), Text = suggestedName ?? "Untitled.md" };
            AutomationProperties.SetAutomationId(name, "RemoteSaveName");
            var status = new TextBlock { TextWrapping = TextWrapping.Wrap, Opacity = 0.8 };
            foreach (var e in new UIElement[] { box, where, list, name, status }) panel.Children.Add(e);

            RemoteSession session = null;
            var folder = "";
            CancellationTokenSource listing = null;
            AppContentDialog dialog = null;

            async Task ListAsync()
            {
                listing?.Cancel();
                list.Items.Clear();
                if (session == null) return;
                where.Text = RemotePaths.Shown(session.Location.Name, folder, " / ");
                var cts = listing = new CancellationTokenSource(StorageClient.Limits.List + TimeSpan.FromSeconds(5));
                status.Text = S("RemoteTree.Loading", "Loading…");
                try
                {
                    var l = await session.List(folder, RequestUse.Interactive, cts.Token);
                    if (cts != listing) return;
                    if (folder.Length > 0) list.Items.Add(Row(".."));
                    foreach (var f in l.Entries.Where(e => e.IsFolder).Select(e => e.Name).OrderBy(n => n, StringComparer.CurrentCultureIgnoreCase)) list.Items.Add(Row(f));
                    status.Text = "";
                }
                catch (Exception ex) when (cts == listing)
                {
                    status.Text = ex is StorageException se ? Pages.SettingPages.CloudStorageEditor.Explain(se, session.Location.Name) : Pages.SettingPages.CloudStorageEditor.ExplainOther(ex);
                    if (folder.Length > 0) list.Items.Add(Row(".."));
                }
                catch (Exception) { }
            }
            ListViewItem Row(string n)
            {
                var row = new ListViewItem { Content = n == ".." ? S("FolderPane.Up", "Up one level") : n, Tag = n };
                AutomationProperties.SetAutomationId(row, "RemoteSaveFolder-" + n);
                // Entered on its own tap or Enter.
                row.Tapped += (_, _) => Enter(n);
                row.KeyDown += (_, e) => { if (e.Key == global::Windows.System.VirtualKey.Enter) { e.Handled = true; Enter(n); } };
                return row;
            }
            void Enter(string n)
            {
                folder = n == ".." ? RemotePaths.ParentOf(folder) ?? "" : folder + n + "/";
                _ = ListAsync();
            }
            box.SelectionChanged += (_, _) =>
            {
                if (box.SelectedItem is ComboBoxItem { Tag: string id }) { session = RemoteLocations.Session(id); folder = ""; _ = ListAsync(); }
                if (dialog != null) dialog.IsPrimaryButtonEnabled = session != null;
            };
            dialog = AppContentDialog.Create(S("RemoteDoc.SaveAsRemote", "Save as remote"), panel, S("Cancel", "Cancel"), S("Save", "Save"));
            dialog.DefaultButton = ContentDialogButton.Primary;
            dialog.IsPrimaryButtonEnabled = false;
            dialog.Loaded += (_, _) => { if (dialog.PrimaryButton is { } b) AutomationProperties.SetAutomationId(b, "RemoteSaveSave"); };
            box.SelectedIndex = 0;
            OpenDialog = dialog;
            try
            {
                if (await dialog.ShowAsync(root) != ContentDialogResult.Primary || session == null) return null;
            }
            finally { OpenDialog = null; listing?.Cancel(); }
            var file = name.Text.Trim();
            if (file.Length == 0 || file.Contains('/') || file.Contains('\\')) return null;
            if (!System.IO.Path.HasExtension(file)) file += ".md";
            return RemotePaths.Make(session.Location.Id, folder + file);
        }
    }
}
