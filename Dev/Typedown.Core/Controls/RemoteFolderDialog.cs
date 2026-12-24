using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Typedown.Core.Pages.SettingPages;
using Typedown.Core.Services;
using Typedown.Core.Utilities;
using Typedown.Storage;

namespace Typedown.Core.Controls
{
    /// <summary>
    /// Add remote folder… (docs/remote-tree-design.md §1): a saved connection chosen (or a new one made in Settings > Cloud
    /// storage's editor, then chosen), the bucket for S3, a folder picked level by level (each level listed when entered,
    /// cancelled when left), a name ("connection · folder" until typed over); Add lists the folder and probes how far its
    /// server can be trusted with versions (a temporary file written and removed) before it is kept. Every request off the
    /// window's thread, each cancellable; the dialog answers all along.
    /// </summary>
    public static class RemoteFolderDialog
    {
        private static string S(string key, string fallback) => Locale.GetString(key) ?? fallback;

        /// <summary>The dialog open now (the test host closes it as its Cancel does).</summary>
        public static AppContentDialog OpenDialog { get; private set; }

        /// <summary>What it said last, as a kind (listed, probing, added, ReadOnly, an error's kind): the cases read it.</summary>
        public static string LastResult { get; private set; }

        /// <summary>The folder it shows now ("" the connection's top), and the folders listed there.</summary>
        public static string ShownFolder { get; private set; }
        public static IReadOnlyList<string> ShownFolders { get; private set; } = Array.Empty<string>();

        /// <returns>The id of the location added, or null.</returns>
        public static async Task<string> AddAsync(XamlRoot root, string connectionId = null)
        {
            // "New connection…" and "Edit connection…" leave this dialog for the connection's editor (one dialog at a
            // time) and come back to it with that connection chosen.
            while (true)
            {
                var (added, edit) = await ShowOnceAsync(root, connectionId);
                if (edit == null) return added;
                var made = await CloudStorageEditor.EditAsync(root, edit.Length == 0 ? null : edit);
                if (made != null) connectionId = made;
                else if (edit.Length > 0) connectionId = edit;
            }
        }

        /// <returns>The location added; the connection to edit ("" a new one) when the reader asked for its editor, else null.</returns>
        private static async Task<(string Added, string Edit)> ShowOnceAsync(XamlRoot root, string chosenId)
        {
            var connections = StorageConnectionStore.All().OrderBy(e => e.Shown, StringComparer.CurrentCultureIgnoreCase).ToList();
            var panel = new StackPanel { Spacing = 8, MinWidth = 380 };
            string edit = null;
            AppContentDialog dialog = null;

            var connectionBox = new ComboBox { Header = S("RemoteTree.Dialog.Connection", "Connection"), HorizontalAlignment = HorizontalAlignment.Stretch };
            AutomationProperties.SetAutomationId(connectionBox, "RemoteFolderConnection");
            foreach (var c in connections)
            {
                var item = new ComboBoxItem { Content = c.Shown, Tag = c.Id };
                AutomationProperties.SetAutomationId(item, "RemoteFolderConnection-" + c.Id);
                AutomationProperties.SetName(item, c.Shown);
                connectionBox.Items.Add(item);
            }
            // With no connection yet it is the one thing to do: a button of its own (the user's list, 72).
            ButtonBase newConnection = connections.Count == 0
                ? new Button { Content = S("RemoteTree.Dialog.NewConnection", "New connection") + "…" }
                : new HyperlinkButton { Content = S("RemoteTree.Dialog.NewConnection", "New connection") + "…", Padding = new Thickness(0) };
            if (connections.Count == 0 && Application.Current.Resources.TryGetValue("AccentButtonStyle", out var accentStyle) && accentStyle is Style accent) newConnection.Style = accent;
            AutomationProperties.SetAutomationId(newConnection, "RemoteFolderNewConnection");
            newConnection.Click += (_, _) => { edit = ""; dialog?.Hide(); };
            var bucketBox = new ComboBox { Header = S("RemoteTree.Dialog.Bucket", "Bucket"), IsEditable = true, HorizontalAlignment = HorizontalAlignment.Stretch, Visibility = Visibility.Collapsed };
            AutomationProperties.SetAutomationId(bucketBox, "RemoteFolderBucket");
            var whereText = new TextBlock { TextWrapping = TextWrapping.Wrap, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold };
            AutomationProperties.SetAutomationId(whereText, "RemoteFolderPath");
            var hint = new TextBlock { Text = S("RemoteTree.Dialog.PickHint", "Click a folder to open it. Add uses the folder shown above."), TextWrapping = TextWrapping.Wrap, Opacity = 0.8, FontSize = 12 };
            var folderList = new ListView { Height = 200, SelectionMode = ListViewSelectionMode.None, BorderThickness = new Thickness(1) };
            if (Application.Current.Resources.TryGetValue("CardStrokeColorDefaultBrush", out var stroke) && stroke is Microsoft.UI.Xaml.Media.Brush sb) folderList.BorderBrush = sb;
            AutomationProperties.SetAutomationId(folderList, "RemoteFolderList");
            var nameBox = new TextBox { Header = S("RemoteTree.Dialog.Name", "Name in the side bar") };
            AutomationProperties.SetAutomationId(nameBox, "RemoteFolderName");
            var ring = new ProgressRing { IsActive = false, Width = 16, Height = 16, Visibility = Visibility.Collapsed, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 2, 8, 0) };
            AutomationProperties.SetAutomationId(ring, "RemoteFolderBusy");
            var status = new TextBlock { TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true };
            AutomationProperties.SetAutomationId(status, "RemoteFolderStatus");
            var stop = new Button { Content = S("RemoteTree.Dialog.Stop", "Stop"), Visibility = Visibility.Collapsed };
            AutomationProperties.SetAutomationId(stop, "RemoteFolderStop");
            // What to do about what the status says (edit the connection, try again): every message that needs a step has it.
            var action = new Button { Visibility = Visibility.Collapsed, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(8, 0, 0, 0) };
            AutomationProperties.SetAutomationId(action, "RemoteFolderAction");
            Action onAction = null;
            action.Click += (_, _) => onAction?.Invoke();
            var statusRow = new Grid();
            statusRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            statusRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            statusRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            Grid.SetColumn(status, 1);
            var statusButtons = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Top };
            statusButtons.Children.Add(stop);
            statusButtons.Children.Add(action);
            Grid.SetColumn(statusButtons, 2);
            statusRow.Children.Add(ring);
            statusRow.Children.Add(status);
            statusRow.Children.Add(statusButtons);

            if (connections.Count == 0)
            {
                // Nothing to pick yet: what to do first and the button that does it, nothing else.
                var none = new TextBlock { Text = S("RemoteTree.Dialog.NoConnections", "To add a remote folder, first connect to your WebDAV or S3 storage."), TextWrapping = TextWrapping.Wrap };
                AutomationProperties.SetAutomationId(none, "RemoteFolderNoConnections");
                panel.Children.Add(none);
                panel.Children.Add(newConnection);
            }
            else
            {
                panel.Children.Add(connectionBox);
                panel.Children.Add(newConnection);
                panel.Children.Add(bucketBox);
                panel.Children.Add(whereText);
                panel.Children.Add(hint);
                panel.Children.Add(folderList);
                panel.Children.Add(nameBox);
                panel.Children.Add(statusRow);
            }

            StorageConnectionStore.Entry chosen = null;
            var bucket = "";
            var folder = "";
            var nameTyped = false;
            // The name last proposed (UpdateName): the box's text is the reader's own only when it is something else.
            string proposedName = null;
            CancellationTokenSource listing = null;
            CancellationTokenSource probing = null;
            string added = null;

            void Offer(string text, Action run)
            {
                onAction = run;
                action.Content = text;
                action.Visibility = run == null ? Visibility.Collapsed : Visibility.Visible;
            }
            void EditConnection() { if (chosen == null) return; edit = chosen.Id; dialog?.Hide(); }
            var editText = S("RemoteTree.Dialog.EditConnection", "Edit connection") + "…";
            // A failure's step: the connection's editor for what only it can fix, else try again.
            void OfferFor(Exception ex, Action again)
            {
                var fix = ex is RemoteCredentialsMissingException || ex is StorageException
                {
                    Kind: StorageError.Unauthorized or StorageError.BadAddress or StorageError.Tls or StorageError.InsecureAddress or StorageError.WrongRegion
                } || ex is StorageException { Kind: StorageError.NotFound, Detail: "base" };
                if (fix) Offer(editText, EditConnection);
                else Offer(S("RemoteTree.Dialog.TryAgain", "Try again"), again);
            }
            void Say(string text, bool ok, string kind)
            {
                Offer(null, null);
                LastResult = kind;
                status.Text = text ?? "";
                if (ok) status.ClearValue(TextBlock.ForegroundProperty);
                else if (Application.Current.Resources.TryGetValue("SystemFillColorCriticalBrush", out var brush) && brush is Microsoft.UI.Xaml.Media.Brush b) status.Foreground = b;
            }
            void Busy(bool on) { ring.IsActive = on; ring.Visibility = on ? Visibility.Visible : Visibility.Collapsed; }
            var acceptReadOnly = false;
            // Read-only offered for the folder shown: another folder chosen is tried afresh.
            void NotReadOnly()
            {
                acceptReadOnly = false;
                if (dialog != null) dialog.PrimaryButtonText = S("RemoteTree.Dialog.Add", "Add");
            }
            StorageLocation Location() => chosen == null ? null : new StorageLocation(chosen.Id, bucket, folder);
            bool Ready() => chosen != null && (chosen.Connection.Kind == StorageKind.WebDav || bucket.Length > 0);
            void UpdateName()
            {
                if (nameTyped || chosen == null) return;
                proposedName = RemoteLocationStore.DefaultName(chosen.Shown, Location());
                nameBox.Text = proposedName;
            }
            // TextChanged comes after the text was set, not in it (WinUI raises it later): a flag set around the setting
            // was down by then, and the name proposed taken for one typed - it no longer followed the folder (E2E RT01,
            // the connection's name alone). The text against what was proposed instead.
            nameBox.TextChanged += (_, _) => { if (nameBox.Text != proposedName) nameTyped = nameBox.Text.Trim().Length > 0; };
            void ShowWhere()
            {
                var top = chosen == null ? "" : chosen.Connection.Kind == StorageKind.S3 ? (bucket.Length > 0 ? bucket : "?") : chosen.Shown;
                whereText.Text = chosen == null ? "" : RemotePaths.Shown(top, folder, " / ");
                ShownFolder = folder;
                if (dialog != null) dialog.IsPrimaryButtonEnabled = Ready() && probing == null;
            }

            async Task<StorageClient> ClientAsync(CancellationToken ct)
            {
                var saved = await StorageConnectionStore.GetAsync(chosen.Id).WaitAsync(ct);
                if (saved == null) throw new RemoteConnectionMissingException(chosen.Id);
                if (!saved.SecretKept || saved.Connection.Secret.Length == 0) throw new RemoteCredentialsMissingException(saved.Shown);
                var c = saved.Connection with { Bucket = saved.Connection.Kind == StorageKind.S3 ? bucket : "", Folder = "" };
                return StorageClient.Create(RemoteLocations.Http, c);
            }

            string Explain(Exception ex) => ex switch
            {
                RemoteCredentialsMissingException m => string.Format(S("RemoteTree.Dialog.NeedsSecret", "The password of {0} cannot be read here: edit the connection in Settings > Cloud storage and enter it again."), m.Connection),
                StorageException se => CloudStorageEditor.Explain(se, chosen?.Shown),
                OperationCanceledException => S("RemoteTree.Dialog.Stopped", "Stopped."),
                _ => CloudStorageEditor.ExplainOther(ex),
            };

            // The folders of the level shown, listed in the background (the last listing still going is called off).
            async Task ListAsync()
            {
                listing?.Cancel();
                NotReadOnly();
                folderList.Items.Clear();
                ShownFolders = Array.Empty<string>();
                ShowWhere();
                UpdateName();
                if (!Ready()) return;
                var cts = listing = new CancellationTokenSource(StorageClient.Limits.List + TimeSpan.FromSeconds(5));
                Busy(true);
                Say(S("RemoteTree.Loading", "Loading…"), true, "listing");
                try
                {
                    var client = await ClientAsync(cts.Token);
                    await StorageRequestBudget.For(client.Connection).Turn(RequestUse.Interactive, cts.Token);
                    var page = await client.ListPage(folder, null, 1000, false, cts.Token);
                    if (cts != listing) return;
                    var names = page.Entries.Where(e => e.IsFolder && !e.Name.StartsWith('.')).Select(e => e.Name).OrderBy(n => n, StringComparer.CurrentCultureIgnoreCase).ToList();
                    if (folder.Length > 0) folderList.Items.Add(Row(".."));
                    foreach (var n in names) folderList.Items.Add(Row(n));
                    ShownFolders = names;
                    Say(names.Count == 0 ? S("RemoteTree.Dialog.NoSubfolders", "No folders here. Add takes this folder.") : "", true, "listed");
                }
                catch (Exception ex) when (cts == listing)
                {
                    Log.Debug($"remote folder dialog: listing {folder}: {ex.GetType().Name}: {ex.Message}");
                    if (folder.Length > 0) folderList.Items.Add(Row(".."));
                    Say(Explain(ex), false, ex is StorageException se ? se.Kind.ToString() : ex is RemoteCredentialsMissingException ? "CredentialsMissing" : ex is OperationCanceledException ? "Unreachable" : "error");
                    OfferFor(ex, () => _ = ListAsync());
                }
                catch (Exception) { }
                finally { if (cts == listing) { Busy(false); listing = null; } cts.Dispose(); }
            }

            ListViewItem Row(string name)
            {
                var row = new ListViewItem
                {
                    Content = new StackPanel
                    {
                        Orientation = Orientation.Horizontal, Spacing = 8, Tag = name,
                        Children = { new FontIcon { Glyph = name == ".." ? "" : "", FontSize = 14 }, new TextBlock { Text = name == ".." ? S("FolderPane.Up", "Up one level") : name } },
                    },
                    Tag = name,
                };
                AutomationProperties.SetAutomationId(row, "RemoteFolderRow-" + name);
                AutomationProperties.SetName(row, name);
                // Entered on its own tap or Enter.
                row.Tapped += (_, _) => Enter(name);
                row.KeyDown += (_, e) => { if (e.Key == global::Windows.System.VirtualKey.Enter) { e.Handled = true; Enter(name); } };
                return row;
            }

            void Enter(string name)
            {
                if (probing != null) return;
                folder = name == ".." ? RemotePaths.ParentOf(folder) ?? "" : folder + name + "/";
                _ = ListAsync();
            }

            async Task BucketsAsync()
            {
                bucketBox.Items.Clear();
                try
                {
                    using var cts = new CancellationTokenSource(StorageClient.Limits.List);
                    var saved = await StorageConnectionStore.GetAsync(chosen.Id).WaitAsync(cts.Token);
                    if (saved?.SecretKept != true) return;
                    var s3 = new S3Client(RemoteLocations.Http, saved.Connection with { Bucket = "", Folder = "" });
                    foreach (var b in await s3.ListBuckets(cts.Token)) bucketBox.Items.Add(b);
                    if (bucket.Length == 0 && bucketBox.Items.Count == 1) bucketBox.SelectedIndex = 0;
                }
                catch (Exception ex) { Log.Debug($"remote folder dialog: buckets: {ex.Message}"); }
            }

            void Choose(StorageConnectionStore.Entry entry)
            {
                chosen = entry;
                folder = "";
                bucket = entry.Connection.Kind == StorageKind.S3 ? entry.Connection.Bucket ?? "" : "";
                bucketBox.Visibility = entry.Connection.Kind == StorageKind.S3 ? Visibility.Visible : Visibility.Collapsed;
                bucketBox.Text = bucket;
                if (entry.Connection.Kind == StorageKind.S3) _ = BucketsAsync();
                _ = ListAsync();
            }
            connectionBox.SelectionChanged += (_, _) =>
            {
                if (connectionBox.SelectedItem is ComboBoxItem { Tag: string id } && connections.FirstOrDefault(c => c.Id == id) is { } entry) Choose(entry);
            };
            void BucketChosen(string text)
            {
                text = (text ?? "").Trim();
                if (text == bucket) return;
                bucket = text;
                folder = "";
                _ = ListAsync();
            }
            bucketBox.SelectionChanged += (_, _) => { if (bucketBox.SelectedItem is string b) BucketChosen(b); };
            bucketBox.TextSubmitted += (_, e) => BucketChosen(e.Text);

            stop.Click += (_, _) => probing?.Cancel();

            dialog = AppContentDialog.Create(S("RemoteTree.Dialog.Title", "Add remote folder"), new ScrollViewer { Content = panel, Padding = new Thickness(0, 0, 14, 0), MaxHeight = 560 },
                S("Cancel", "Cancel"), S("RemoteTree.Dialog.Add", "Add"));
            dialog.DefaultButton = ContentDialogButton.Primary;
            dialog.IsPrimaryButtonEnabled = false;
            // No connection yet: no Add to look for, only New connection….
            if (connections.Count == 0) dialog.PrimaryButtonText = "";
            dialog.Loaded += (_, _) => { if (dialog.PrimaryButton is { } add) AutomationProperties.SetAutomationId(add, "RemoteFolderAdd"); };
            // Readable but not writable as it is: Add becomes "Add read-only", the connection's editor offered beside it.
            void OfferReadOnly()
            {
                acceptReadOnly = true;
                dialog.PrimaryButtonText = S("RemoteTree.Dialog.AddReadOnly", "Add read-only");
                Offer(editText, EditConnection);
            }
            dialog.PrimaryButtonClick += async (_, e) =>
            {
                e.Cancel = true;
                if (!Ready() || probing != null) return;
                var location = Location();
                var name = nameBox.Text.Trim().Length > 0 ? nameBox.Text.Trim() : RemoteLocationStore.DefaultName(chosen.Shown, location);
                if (acceptReadOnly && LastResult is "ReadOnly" or "NoWrite")
                {
                    added = RemoteLocations.Shared.Add(name, location, new StorageProbeResult { Mode = VersionMode.ReadOnly, Notes = LastResult }, DateTimeOffset.UtcNow);
                    LastResult = "added";
                    dialog.Hide();
                    return;
                }
                // The folder tried as it will be used: listed, then a temporary file written, read and removed.
                var cts = probing = new CancellationTokenSource(TimeSpan.FromSeconds(90));
                dialog.IsPrimaryButtonEnabled = false;
                connectionBox.IsEnabled = bucketBox.IsEnabled = folderList.IsEnabled = false;
                stop.Visibility = Visibility.Visible;
                Busy(true);
                Say(string.Format(S("RemoteTree.Dialog.Checking", "Checking {0}…"), chosen.Shown), true, "probing");
                Log.Debug($"remote folder dialog: probing {chosen.Connection.Kind} {StorageException.ServerOf(chosen.Connection.Url)}");
                try
                {
                    var saved = await StorageConnectionStore.GetAsync(chosen.Id).WaitAsync(cts.Token);
                    if (saved?.SecretKept != true) throw new RemoteCredentialsMissingException(chosen.Shown);
                    var client = StorageClient.Create(RemoteLocations.Http, location.On(saved.Connection));
                    StorageProbeResult probe;
                    try { probe = await client.ProbeVersions("", cts.Token); }
                    catch (StorageException se) when (se.Kind == StorageError.Forbidden)
                    {
                        // Readable, not writable: kept as read-only if the reader wants it.
                        Log.Debug($"remote folder dialog: no write permission ({se.Message})");
                        Say(string.Format(S("RemoteTree.Dialog.NoWrite", "{0} lets this folder be read but not written. You can add it read-only."), chosen.Shown), false, "NoWrite");
                        OfferReadOnly();
                        return;
                    }
                    Log.Debug($"remote folder dialog: probe {probe.Mode} ({probe.Notes})");
                    if (probe.Mode == VersionMode.ReadOnly)
                    {
                        Say(string.Format(S("RemoteTree.Dialog.ReadOnly", "{0} said a test file was saved, but it did not read back the same. You can add this folder read-only."), chosen.Shown), false, "ReadOnly");
                        OfferReadOnly();
                        return;
                    }
                    added = RemoteLocations.Shared.Add(name, location, probe, DateTimeOffset.UtcNow);
                    Log.Debug($"remote folder dialog: added {added} ({chosen.Connection.Kind}, {probe.Mode})");
                    LastResult = probe.Mode == VersionMode.Reliable ? "added" : "added-compare";
                    dialog.Hide();
                }
                catch (Exception ex)
                {
                    Log.Debug($"remote folder dialog: adding: {ex.GetType().Name}: {ex.Message}");
                    Say(cts.IsCancellationRequested && ex is OperationCanceledException ? S("RemoteTree.Dialog.Stopped", "Stopped.") : Explain(ex), false,
                        ex is StorageException se ? se.Kind.ToString() : ex is OperationCanceledException ? "stopped" : "error");
                    // Add is the way to try again; the connection's editor offered when only it can fix it.
                    if (ex is RemoteCredentialsMissingException or StorageException) OfferFor(ex, null);
                }
                finally
                {
                    if (probing == cts) probing = null;
                    cts.Dispose();
                    stop.Visibility = Visibility.Collapsed;
                    Busy(false);
                    connectionBox.IsEnabled = bucketBox.IsEnabled = folderList.IsEnabled = true;
                    dialog.IsPrimaryButtonEnabled = Ready();
                }
            };

            var preset = connections.FirstOrDefault(c => c.Id == chosenId) ?? (connections.Count == 1 ? connections[0] : null);
            if (preset != null) connectionBox.SelectedIndex = connections.IndexOf(preset);
            OpenDialog = dialog;
            LastResult = null;
            try { await dialog.ShowAsync(root); }
            finally
            {
                OpenDialog = null;
                listing?.Cancel();
                probing?.Cancel();
                ShownFolders = Array.Empty<string>();
            }
            return (added, added == null ? edit : null);
        }
    }
}
