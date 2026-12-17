using System;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Typedown.Core.Controls;
using Typedown.Core.Services;
using Typedown.Core.Utilities;
using Typedown.Core.ViewModels;
using Typedown.Storage;

namespace Typedown.Core.Pages.SettingPages
{
    /// <summary>
    /// Settings > Cloud storage (the user, 2026-12-04: "云端存储应该是独立的…设置页面里面提供一个独立入口"): the saved
    /// WebDAV and S3 connections - docs/remote-storage-design.md §1's "存储连接": where the service is and as whom, the
    /// secret in the credential locker - each with a name; Add, Edit (Test connection there), Remove (the files on the
    /// storage are kept). What uses one picks it where it is used and keeps its own location under it (Send to phone: the
    /// inbox's folder, or bucket and prefix), so one connection serves several.
    /// </summary>
    [Locale("CloudStorage.Title")]
    public sealed partial class CloudStoragePage : Page
    {
        /// <summary>Set by what sent the reader here to add a connection (Send to phone's or the image upload's "Add cloud
        /// storage…"): the page offers a way back, which runs it (it goes where it came from itself). Forgotten when the
        /// page is left another way.</summary>
        public static (string Text, Action Back)? ReturnTo { get; set; }

        private static string P(string key) => Locale.GetString(key, Locale.ResourceSource.PhoneResources) ?? key;

        public AppViewModel ViewModel => DataContext as AppViewModel;

        public CloudStoragePage()
        {
            InitializeComponent();
            Loaded += (_, _) =>
            {
                StorageConnectionStore.Changed += OnChanged;
                shownReturn = ReturnTo;
                Fill();
                // Secrets an earlier version left in the credential locker, moved over in the background (it may not answer).
                _ = Task.Run(() => StorageConnectionStore.MoveFromLockerAsync());
            };
            Unloaded += (_, _) =>
            {
                StorageConnectionStore.Changed -= OnChanged;
                // Left by the settings' list or the editor rather than its way back: not offered next time.
                if (shownReturn is { } r && ReturnTo is { } now && now.Back == r.Back) ReturnTo = null;
            };
        }

        private (string Text, Action Back)? shownReturn;

        private void OnChanged() => DispatcherQueue.TryEnqueue(Fill);

        // The connection just saved: said at the top and its row marked, until the page is left (the user, 2026-12-04:
        // "how does the user know whether adding succeeded or failed?").
        private (string Id, bool Added)? justSaved;

        private async Task EditAsync(string id)
        {
            var saved = await CloudStorageEditor.EditAsync(XamlRoot, id);
            if (saved == null) return;
            justSaved = (saved, CloudStorageEditor.LastSaved is { } last && last.Id == saved && last.Added);
            Fill();
        }

        private static string AddFolderText => (Locale.GetString("RemoteTree.AddFolderFrom") ?? "Add a folder to the side bar") + "…";

        /// <summary>A folder of the connection added to the side bar (the add dialog with it chosen), then shown there.</summary>
        private async Task AddFolderAsync(string connectionId)
        {
            var added = await RemoteFolderDialog.AddAsync(XamlRoot, connectionId);
            if (added == null || ViewModel is not { } app) { Fill(); return; }
            justSaved = null;
            app.NavigateCommand.Execute("Main");
            app.FileViewModel.OpenRemoteFolder(RemotePaths.Make(added, ""));
        }

        private static Border Card(UIElement child)
        {
            var card = new Border { Padding = new Thickness(16, 12, 16, 12), CornerRadius = new CornerRadius(4), BorderThickness = new Thickness(1), Child = child };
            if (Application.Current.Resources.TryGetValue("CardBackgroundFillColorDefaultBrush", out var bg) && bg is Microsoft.UI.Xaml.Media.Brush b) card.Background = b;
            if (Application.Current.Resources.TryGetValue("CardStrokeColorDefaultBrush", out var st) && st is Microsoft.UI.Xaml.Media.Brush s) card.BorderBrush = s;
            return card;
        }

        private void Fill()
        {
            Root.Children.Clear();
            Root.Children.Add(new TextBlock { Text = P("cloudIntro"), TextWrapping = TextWrapping.Wrap, Opacity = 0.8 });
            if (ReturnTo is { } back)
            {
                var button = new Button { Content = back.Text };
                AutomationProperties.SetAutomationId(button, "CloudStorageBack");
                button.Click += (_, _) =>
                {
                    ReturnTo = null;
                    back.Back();
                };
                Root.Children.Add(button);
            }
            var all = StorageConnectionStore.All();
            FrameworkElement marked = null;
            if (justSaved is { } js && all.FirstOrDefault(e => e.Id == js.Id) is { } savedEntry)
            {
                var info = new InfoBar
                {
                    IsOpen = true, IsClosable = true, Severity = InfoBarSeverity.Success,
                    Message = string.Format(P(js.Added ? "cloudAdded" : "cloudSavedOne"), savedEntry.Shown),
                };
                AutomationProperties.SetAutomationId(info, "CloudStorageSaved");
                // Saved: the next step offered at once - a folder of it in the side bar (the user's list, 72).
                var next = new Button { Content = AddFolderText };
                AutomationProperties.SetAutomationId(next, "CloudStorageSavedAddFolder");
                var savedId = savedEntry.Id;
                next.Click += async (_, _) => await AddFolderAsync(savedId);
                info.ActionButton = next;
                info.Closed += (_, _) => justSaved = null;
                Root.Children.Add(info);
            }
            if (all.Count == 0)
            {
                var empty = new TextBlock { Text = P("cloudEmpty"), Opacity = 0.7 };
                AutomationProperties.SetAutomationId(empty, "CloudStorageEmpty");
                Root.Children.Add(empty);
            }
            foreach (var entry in all.OrderBy(e => e.Shown, StringComparer.CurrentCultureIgnoreCase))
            {
                var grid = new Grid { ColumnSpacing = 8 };
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                var icon = new FontIcon { Glyph = "", FontSize = 20, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) };
                grid.Children.Add(icon);
                var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                var name = new TextBlock { Text = entry.Shown, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap };
                AutomationProperties.SetAutomationId(name, "CloudStorageRow-" + entry.Id);
                text.Children.Add(name);
                text.Children.Add(new TextBlock { Text = (entry.Connection.Kind == StorageKind.WebDav ? "WebDAV · " : "S3 · ") + entry.Connection.Url + (entry.Connection.User.Length > 0 ? " · " + entry.Connection.User : ""), Opacity = 0.7, TextWrapping = TextWrapping.Wrap, FontSize = 12 });
                if (!entry.SecretKept)
                {
                    // Kept in the credential locker by an earlier version, which did not give it back: asked for again.
                    var needs = new TextBlock { Text = P("cloudNeedsSecret"), TextWrapping = TextWrapping.Wrap, FontSize = 12 };
                    if (Application.Current.Resources.TryGetValue("SystemFillColorCautionBrush", out var caution) && caution is Microsoft.UI.Xaml.Media.Brush cb) needs.Foreground = cb;
                    AutomationProperties.SetAutomationId(needs, "CloudStorageNeedsSecret-" + entry.Id);
                    text.Children.Add(needs);
                }
                // The side bar's remote folders on this connection (docs/remote-tree-design.md §1): opened there, or taken
                // off the list (the files on the server are not touched).
                foreach (var location in RemoteLocations.Shared.OnConnection(entry.Id))
                {
                    var line = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Margin = new Thickness(0, 4, 0, 0) };
                    line.Children.Add(new FontIcon { Glyph = "\uE753", FontSize = 12, VerticalAlignment = VerticalAlignment.Center });
                    var label = new TextBlock { Text = location.Name, VerticalAlignment = VerticalAlignment.Center, FontSize = 12 };
                    AutomationProperties.SetAutomationId(label, "CloudStorageLocation-" + location.Id);
                    line.Children.Add(label);
                    var open = new HyperlinkButton { Content = Locale.GetString("RemoteTree.OpenInSideBar") ?? "Open in the side bar", Padding = new Thickness(4, 0, 4, 0), FontSize = 12 };
                    AutomationProperties.SetAutomationId(open, "CloudStorageOpenLocation-" + location.Id);
                    open.Click += (_, _) =>
                    {
                        if (ViewModel is not { } app) return;
                        app.NavigateCommand.Execute("Main");
                        app.FileViewModel.OpenRemoteFolder(RemotePaths.Make(location.Id, ""));
                    };
                    line.Children.Add(open);
                    var drop = new HyperlinkButton { Content = Locale.GetString("RemoteTree.RemoveFromList") ?? "Remove from list", Padding = new Thickness(4, 0, 4, 0), FontSize = 12 };
                    AutomationProperties.SetAutomationId(drop, "CloudStorageRemoveLocation-" + location.Id);
                    drop.Click += (_, _) => { RemoteLocations.Shared.Remove(location.Id); Fill(); };
                    line.Children.Add(drop);
                    text.Children.Add(line);
                }
                var addFolder = new HyperlinkButton { Content = AddFolderText, Padding = new Thickness(0), Margin = new Thickness(0, 4, 0, 0), FontSize = 12 };
                AutomationProperties.SetAutomationId(addFolder, "CloudStorageAddFolder-" + entry.Id);
                addFolder.Click += async (_, _) => await AddFolderAsync(entry.Id);
                text.Children.Add(addFolder);
                Grid.SetColumn(text, 1);
                grid.Children.Add(text);
                var edit = new Button { Content = P("cloudEdit"), VerticalAlignment = VerticalAlignment.Center };
                AutomationProperties.SetAutomationId(edit, "CloudStorageEdit-" + entry.Id);
                edit.Click += async (_, _) => await EditAsync(entry.Id);
                Grid.SetColumn(edit, 2);
                grid.Children.Add(edit);
                var remove = new Button { Content = P("remove"), VerticalAlignment = VerticalAlignment.Center };
                AutomationProperties.SetAutomationId(remove, "CloudStorageRemove-" + entry.Id);
                remove.Click += async (_, _) => await RemoveAsync(entry);
                Grid.SetColumn(remove, 3);
                grid.Children.Add(remove);
                var card = Card(grid);
                if (justSaved?.Id == entry.Id)
                {
                    // The row just saved stands out.
                    card.BorderThickness = new Thickness(2);
                    if (Application.Current.Resources.TryGetValue("AccentFillColorDefaultBrush", out var accentBrush) && accentBrush is Microsoft.UI.Xaml.Media.Brush ab) card.BorderBrush = ab;
                    marked = card;
                }
                Root.Children.Add(card);
            }
            var add = new Button { Content = P("cloudAdd") };
            if (Application.Current.Resources.TryGetValue("AccentButtonStyle", out var accent) && accent is Style accentStyle) add.Style = accentStyle;
            AutomationProperties.SetAutomationId(add, "CloudStorageAdd");
            add.Click += async (_, _) => await EditAsync(null);
            Root.Children.Add(add);
            marked?.StartBringIntoView(new BringIntoViewOptions { AnimationDesired = false });
        }

        private async Task RemoveAsync(StorageConnectionStore.Entry entry)
        {
            // What uses it is named (docs/remote-tree-design.md §1): its remote folders are taken off the side bar with it.
            var ask = string.Format(P("cloudRemoveAsk"), entry.Shown);
            var used = RemoteLocations.Shared.OnConnection(entry.Id);
            if (used.Count > 0) ask += "\n\n" + string.Format(Locale.GetString("RemoteTree.ConnectionUsedBy") ?? "The side bar's remote folders on it are taken off the list too: {0}.", string.Join(", ", used.Select(l => l.Name)));
            var dialog = AppContentDialog.Create(P("remove"), ask, P("cancel"), P("remove"));
            dialog.DefaultButton = ContentDialogButton.Close;
            if (await dialog.ShowAsync(XamlRoot) != ContentDialogResult.Primary) return;
            try
            {
                await StorageConnectionStore.RemoveAsync(entry.Id);
                foreach (var location in used) RemoteLocations.Shared.Remove(location.Id);
            }
            catch (Exception ex) { Log.WriteLocal("CloudStorage", "removing a connection: " + ex.Message); }
        }
    }

    /// <summary>
    /// A connection added or changed: a name, WebDAV or S3, the address (S3: the endpoint, its region and addressing), the
    /// user name or access key and the password or secret key. Test connection signs in without writing anything
    /// (StorageClient.TestAccount); Save tests first and says what failed - a second Save keeps it all the same (set up
    /// offline, say). The folder, or the bucket and prefix, is chosen where the connection is used (a location).
    /// </summary>
    public static class CloudStorageEditor
    {
        private static readonly HttpClient http = StorageHttp.Create(TimeSpan.FromSeconds(30));

        /// <summary>How long Test connection (and Save, which tests first) waits for the service before saying it did not answer.</summary>
        public static readonly TimeSpan TestLimit = TimeSpan.FromSeconds(20);
        private static string P(string key) => Locale.GetString(key, Locale.ResourceSource.PhoneResources) ?? key;

        /// <summary>The editor open now's secret box (a password box takes no automation value: the test host's hook sets it).</summary>
        public static PasswordBox OpenSecretBox { get; private set; }
        /// <summary>What the editor said last, as a kind (connected, Unauthorized, ...): the cases read it in any language.</summary>
        public static string LastResult { get; private set; }
        /// <summary>The editor open now, closed by the test host's hook as its Close button does.</summary>
        public static AppContentDialog OpenDialog { get; private set; }
        /// <summary>What the last editor saved (its id, and whether it was new); null when it was closed without saving.</summary>
        public static (string Id, bool Added)? LastSaved { get; private set; }

        /// <returns>The id saved, or null.</returns>
        public static async Task<string> EditAsync(XamlRoot root, string id)
        {
            StorageConnectionStore.Entry current = null;
            if (id != null)
            {
                try { current = await StorageConnectionStore.GetAsync(id); }
                catch (Exception ex) { Log.WriteLocal("CloudStorage", "reading a connection: " + ex.Message); }
            }
            var c = current?.Connection ?? new StorageConnection { Kind = StorageKind.WebDav };

            TextBox Field(string header, string automationId, string text, string placeholder = null)
            {
                var box = new TextBox { Header = header, Text = text ?? "", PlaceholderText = placeholder ?? "" };
                AutomationProperties.SetAutomationId(box, automationId);
                AutomationProperties.SetName(box, header);
                return box;
            }
            var panel = new StackPanel { Spacing = 8 };
            var name = Field(P("cloudName"), "CloudStorageName", current?.Name);
            var webdav = new RadioButton { Content = P("storageKindWebDav"), GroupName = "cloud-storage-kind", IsChecked = c.Kind == StorageKind.WebDav };
            var s3 = new RadioButton { Content = P("storageKindS3"), GroupName = "cloud-storage-kind", IsChecked = c.Kind == StorageKind.S3 };
            AutomationProperties.SetAutomationId(webdav, "PhoneStorageWebDav");
            AutomationProperties.SetAutomationId(s3, "PhoneStorageS3");
            var url = Field(P("storageUrl"), "PhoneStorageUrl", c.Url, "https://");
            var region = Field(P("storageRegion"), "PhoneStorageRegion", c.Region);
            var pathStyle = new CheckBox { Content = P("storagePathStyle"), IsChecked = c.PathStyle };
            AutomationProperties.SetAutomationId(pathStyle, "PhoneStoragePathStyle");
            var user = Field(P("storageUser"), "PhoneStorageUser", c.User);
            var secret = new PasswordBox { Header = P("storagePassword"), Password = c.Secret ?? "" };
            AutomationProperties.SetAutomationId(secret, "PhoneStorageSecret");
            AutomationProperties.SetName(secret, P("storagePassword"));
            foreach (var e in new UIElement[] { name, webdav, s3, url, region, pathStyle, user, secret }) panel.Children.Add(e);
            void Follow()
            {
                var isS3 = s3.IsChecked == true;
                url.Header = isS3 ? P("storageEndpoint") : P("storageUrl");
                user.Header = isS3 ? P("storageAccessKey") : P("storageUser");
                secret.Header = isS3 ? P("storageSecretKey") : P("storagePassword");
                region.Visibility = pathStyle.Visibility = isS3 ? Visibility.Visible : Visibility.Collapsed;
            }
            webdav.Checked += (_, _) => Follow();
            s3.Checked += (_, _) => Follow();
            Follow();
            var test = new Button { Content = P("storageTest") };
            AutomationProperties.SetAutomationId(test, "PhoneStorageTest");
            // Shown while a test runs: ends it at once (a server that does not answer is also given up on after TestLimit).
            var stop = new Button { Content = P("storageStop"), Visibility = Visibility.Collapsed };
            AutomationProperties.SetAutomationId(stop, "CloudStorageStop");
            // Shown when the address's last folder is not there (2026-12-04, hp: Jianguoyun's /dav/hpgame/ answered 404).
            var create = new Button { Content = P("storageCreateFolder"), Visibility = Visibility.Collapsed };
            AutomationProperties.SetAutomationId(create, "CloudStorageCreateFolder");
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
            buttons.Children.Add(test);
            buttons.Children.Add(stop);
            buttons.Children.Add(create);
            var result = new TextBlock { TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true };
            AutomationProperties.SetAutomationId(result, "PhoneStorageResult");
            // Turning while a test or the save runs, beside what it says (the user, 2026-12-04: Save showed nothing).
            var ring = new ProgressRing { IsActive = false, Width = 16, Height = 16, Visibility = Visibility.Collapsed, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 2, 8, 0) };
            AutomationProperties.SetAutomationId(ring, "CloudStorageBusy");
            var resultRow = new Grid();
            resultRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            resultRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            Grid.SetColumn(result, 1);
            resultRow.Children.Add(ring);
            resultRow.Children.Add(result);
            void Busy(bool on) { ring.IsActive = on; ring.Visibility = on ? Visibility.Visible : Visibility.Collapsed; }
            panel.Children.Add(buttons);
            panel.Children.Add(resultRow);
            var scroll = new ScrollViewer { Content = panel, Padding = new Thickness(0, 0, 14, 0) };
            void Fit() { if (scroll.XamlRoot is { } r) scroll.MaxHeight = Math.Max(220, r.Size.Height - 180); }
            void OnRootChanged(XamlRoot sender, XamlRootChangedEventArgs e) => Fit();
            scroll.Loaded += (_, _) => { Fit(); if (scroll.XamlRoot is { } r) r.Changed += OnRootChanged; };
            scroll.Unloaded += (_, _) => { if (scroll.XamlRoot is { } r) r.Changed -= OnRootChanged; };

            StorageConnection Read() => new StorageConnection
            {
                Kind = s3.IsChecked == true ? StorageKind.S3 : StorageKind.WebDav, Url = url.Text, User = user.Text, Secret = secret.Password,
                Region = s3.IsChecked == true ? region.Text : "", PathStyle = s3.IsChecked == true && pathStyle.IsChecked == true,
                // What an older entry had (Send to phone saved its inbox's folder with the connection): kept as it was.
                Folder = c.Folder, Bucket = c.Bucket,
            }.Normalized();
            void Say(string text, bool ok, string kind)
            {
                LastResult = kind;
                result.Text = text;
                if (ok) result.ClearValue(TextBlock.ForegroundProperty);
                else if (Application.Current.Resources.TryGetValue("SystemFillColorCriticalBrush", out var brush) && brush is Microsoft.UI.Xaml.Media.Brush b) result.Foreground = b;
                result.StartBringIntoView(new BringIntoViewOptions { AnimationDesired = false });
            }
            CancellationTokenSource running = null;
            var stopped = false;
            // forSave: Save tests first and goes on to save (it says so); Test connection alone says the connection is not
            // saved yet (the user, 2026-12-04: "how does the user know whether adding succeeded?").
            async Task<bool> Tested(StorageConnection connection, bool forSave = false)
            {
                if (connection.Url.Length == 0 || connection.User.Length == 0 || connection.Secret.Length == 0)
                {
                    Say(P("storageMissing"), false, "missing");
                    return false;
                }
                // Where, never as whom: the next report says which server did not answer (2026-12-04, hp: 2.5 minutes of
                // nothing in the log).
                var server = StorageException.ServerOf(connection.Url);
                Log.WriteLocal("CloudStorage", $"test: {connection.Kind} {server}");
                Say(P("storageTesting"), true, "testing");
                Busy(true);
                create.Visibility = Visibility.Collapsed;
                using var limit = new CancellationTokenSource(TestLimit);
                running = limit;
                stopped = false;
                stop.Visibility = Visibility.Visible;
                var clock = System.Diagnostics.Stopwatch.StartNew();
                try
                {
                    var took = await StorageClient.TestAccount(http, connection, limit.Token);
                    Log.WriteLocal("CloudStorage", $"test: {server} signed in ({(int)took.TotalMilliseconds} ms)");
                    if (forSave) Say(P("cloudSaving"), true, "saving");
                    else Say(string.Format(P("cloudTestOkNotSaved"), (int)took.TotalMilliseconds), true, "connected");
                    return true;
                }
                catch (OperationCanceledException) when (stopped)
                {
                    Log.WriteLocal("CloudStorage", $"test: {server} stopped after {clock.Elapsed.TotalSeconds:0.0} s");
                    Say(P("storageStopped"), false, "stopped");
                    return false;
                }
                catch (OperationCanceledException ex)
                {
                    var e = StorageException.NoAnswer(server, clock.Elapsed, ex);
                    Log.WriteLocal("CloudStorage", "test: " + e.Message);
                    Say(Explain(e), false, e.Kind.ToString());
                    return false;
                }
                // Whatever went wrong is said and logged; nothing escapes the click (an IOException from a TLS stream
                // took the app down once, 2026-12-04).
                catch (StorageException ex) when (ex.Kind == StorageError.NotFound && ex.Detail == "base" && connection.Kind == StorageKind.WebDav && ParentOf(connection) != null)
                {
                    // The address's last folder is not there: said plainly, with a way to make it.
                    Log.WriteLocal("CloudStorage", $"test: {server}: the folder is not there ({ex.Status})");
                    Say(string.Format(P("storageFolderMissing"), Uri.UnescapeDataString(new Uri(connection.Url).AbsolutePath)), false, "FolderMissing");
                    create.Visibility = Visibility.Visible;
                    return false;
                }
                catch (Exception ex)
                {
                    Log.WriteLocal("CloudStorage", $"test: {server}: {ex.GetType().Name}: {ex.Message}");
                    Say(ex is StorageException se ? Explain(se, name.Text.Trim() is { Length: > 0 } typedName ? typedName : null) : ExplainOther(ex),
                        false, ex is StorageException k ? k.Kind.ToString() : ex is InvalidOperationException or UriFormatException ? "BadAddress" : "Unreachable");
                    return false;
                }
                finally
                {
                    running = null;
                    stop.Visibility = Visibility.Collapsed;
                    Busy(forSave && LastResult == "saving");
                }
            }
            stop.Click += (_, _) => { stopped = true; running?.Cancel(); };
            create.Click += async (_, _) =>
            {
                var connection = Read();
                if (ParentOf(connection) is not { } parent) return;
                create.IsEnabled = false;
                try
                {
                    using var limit = new CancellationTokenSource(TestLimit);
                    Log.WriteLocal("CloudStorage", $"making the folder at {StorageException.ServerOf(connection.Url)}");
                    await new WebDavClient(http, parent).CreateFolder("", limit.Token);
                    await Tested(connection);
                }
                catch (Exception ex)
                {
                    Log.WriteLocal("CloudStorage", $"making the folder: {ex.GetType().Name}: {ex.Message}");
                    Say(ex is StorageException se ? Explain(se) : ex is OperationCanceledException ? Explain(StorageException.NoAnswer(StorageException.ServerOf(connection.Url), TestLimit)) : ExplainOther(ex), false, "error");
                }
                finally { create.IsEnabled = true; }
            };
            test.Click += async (_, _) => { test.IsEnabled = false; try { await Tested(Read()); } finally { test.IsEnabled = true; } };

            var dialog = AppContentDialog.Create(P("cloudEditTitle"), scroll, P("cancel"), P("cloudSave"));
            dialog.DefaultButton = ContentDialogButton.Primary;
            dialog.Loaded += (_, _) => { if (dialog.PrimaryButton is { } save) AutomationProperties.SetAutomationId(save, "CloudStorageSave"); };
            string saved = null;
            string failedOnce = null;
            // One id for every Save of this dialog: a save given up and pressed again replaces what the first left.
            var saveId = current?.Id ?? Guid.NewGuid().ToString("N");
            var closed = false;
            // Every step of Save in the log, no credentials (2026-12-04, hp: Save never came back and the log had nothing
            // to tell it from Test connection).
            dialog.PrimaryButtonClick += async (_, e) =>
            {
                e.Cancel = true;
                Log.Debug("cloud storage: save: clicked");
                dialog.IsPrimaryButtonEnabled = false;
                test.IsEnabled = false;
                try
                {
                    var connection = Read();
                    var key = connection.ToJson().ToJsonString() + "\n" + connection.Secret.Length;
                    Log.Debug("cloud storage: save: testing");
                    if (!await Tested(connection, forSave: true))
                    {
                        if (failedOnce != key)
                        {
                            // Said why; Save again keeps it all the same.
                            failedOnce = key;
                            Log.Debug("cloud storage: save: not saved, the test failed (Save again keeps it as typed)");
                            return;
                        }
                        Log.Debug("cloud storage: save: kept as typed after the test failed twice");
                        Say(P("cloudSaving"), true, "saving");
                        Busy(true);
                    }
                    if (closed) { Log.Debug("cloud storage: save: not saved, the dialog was closed while it tested"); return; }
                    var shownName = name.Text.Trim();
                    saved = await StorageConnectionStore.SaveAsync(saveId, shownName, connection);
                    LastSaved = (saved, current == null);
                    Log.Debug("cloud storage: save: dialog closed");
                    dialog.Hide();
                }
                catch (SecretSaving.FailedException ex)
                {
                    Log.WriteLocal("CloudStorage", "save: " + ex.Message + (ex.InnerException != null ? " (" + ex.InnerException.GetType().Name + ": " + ex.InnerException.Message + ")" : ""));
                    Say(ex.TimedOut ? string.Format(P("cloudSaveNoAnswer"), (int)StorageConnectionStore.SaveLimit.TotalSeconds)
                        : ex.Step == SecretSaving.Step.Secret ? P("cloudSaveSecretFailed") : P("cloudSaveFileFailed"),
                        false, ex.TimedOut ? "SaveTimedOut" : "SaveFailed");
                }
                catch (Exception ex)
                {
                    Log.WriteLocal("CloudStorage", "save: " + ex);
                    Say(P("cloudSaveFileFailed"), false, "SaveFailed");
                }
                finally
                {
                    Busy(false);
                    dialog.IsPrimaryButtonEnabled = true;
                    test.IsEnabled = true;
                }
            };
            OpenSecretBox = secret;
            OpenDialog = dialog;
            LastSaved = null;
            try { await dialog.ShowAsync(root); }
            finally
            {
                closed = true;
                OpenSecretBox = null; OpenDialog = null; stopped = true; running?.Cancel();
                if (saved == null) Log.Debug($"cloud storage: editor closed without saving (last said: {LastResult ?? "nothing"})");
            }
            return saved;
        }

        /// <summary>The WebDAV address split into the folder above and its last folder (as a connection with that folder),
        /// or null when it has none (the server's root).</summary>
        public static StorageConnection ParentOf(StorageConnection connection)
        {
            if (!Uri.TryCreate(StorageConnection.NormalizeUrl(connection.Url, StorageKind.WebDav), UriKind.Absolute, out var u)) return null;
            var path = u.AbsolutePath.TrimEnd('/');
            var cut = path.LastIndexOf('/');
            if (cut < 0 || path.Length == 0) return null;
            var parent = u.GetLeftPart(UriPartial.Authority) + path[..(cut + 1)];
            return connection with { Url = parent, Folder = Uri.UnescapeDataString(path[(cut + 1)..]) + "/" };
        }

        /// <summary>Jianguoyun (dav.jianguoyun.com): each folder directly under /dav/ becomes a sync folder of its own, so a
        /// folder for the phones or pictures is best put inside an existing one (the user, 2026-12-04).</summary>
        public static bool IsJianguoyun(string url) =>
            Uri.TryCreate(url ?? "", UriKind.Absolute, out var u) && (u.Host.Equals("jianguoyun.com", StringComparison.OrdinalIgnoreCase) || u.Host.EndsWith(".jianguoyun.com", StringComparison.OrdinalIgnoreCase));

        /// <summary>The hint under a folder field when the connection is Jianguoyun's and the folder is at the top of /dav/.</summary>
        public static bool NeedsJianguoyunHint(StorageConnection connection, string folder) =>
            connection is { Kind: StorageKind.WebDav } && IsJianguoyun(connection.Url)
            && new Uri(StorageConnection.NormalizeUrl(connection.Url, StorageKind.WebDav)).AbsolutePath.TrimEnd('/').Equals("/dav", StringComparison.OrdinalIgnoreCase)
            && StorageConnection.NormalizeFolder(folder).Count(ch => ch == '/') <= 1;

        /// <summary>
        /// What a storage's failure means for the reader, in plain words (shared with Send to phone's dialogs and the image
        /// uploads): no status number, method or exception's name - those are in the log (the user, 2026-12-04: messages
        /// name the right subject in plain words). <paramref name="storage"/>: the storage's name where the words name it.
        /// A self-check's step (StorageException.Step) goes to the log with the rest.
        /// </summary>
        public static string Explain(StorageException e, string storage = null)
        {
            Log.Debug($"storage: said to the reader: {e.Kind}{(e.Step != null ? " at " + e.Step : "")} ({e.Status}) {e.Message}");
            return ExplainKind(e, storage ?? e.Server ?? "");
        }

        private static string ExplainKind(StorageException e, string storage) => e.Kind switch
        {
            StorageError.Unauthorized => P("storageUnauthorized"),
            StorageError.Forbidden => P("storageForbidden"),
            // The address itself not found (a Synology share typed without its folder, 2026-12-04): check the address.
            StorageError.NotFound when e.Detail == "base" => P("storageBaseNotFound"),
            StorageError.NotFound => P("storageNotFound"),
            // A server that took the connection and never answered: where, and for how long (2026-12-04).
            StorageError.Unreachable when e.Detail == "timeout" => string.Format(P("storageNoAnswer"), e.Server ?? "?", Math.Max(1, (int)Math.Round((e.Waited ?? TimeSpan.Zero).TotalSeconds))),
            StorageError.Unreachable => P("storageUnreachable"),
            // Reached, and an upload cut off part way: how far it got, and try again (not "can't connect", 2026-12-05).
            StorageError.Interrupted => Interrupted(e.Sent, e.Total),
            // The server sends its certificate without the intermediate one; or the name does not match (an IP address).
            StorageError.Tls when e.Detail == "chain" => P("storageTlsChain"),
            StorageError.Tls when e.Detail == "name" => P("storageTlsName"),
            StorageError.Tls => P("storageTls"),
            StorageError.InsecureAddress => P("storageInsecure"),
            StorageError.BadAddress => P("storageBadAddress"),
            StorageError.WrongRegion => string.Format(P("storageWrongRegion"), e.Detail ?? "?"),
            // 503 or 429: most likely the service's limit on requests (Jianguoyun's free accounts, 2026-12-04).
            StorageError.Busy => string.Format(P("storageBusy"), storage, Math.Max(1, (int)Math.Ceiling((e.RetryAfter ?? StorageClient.DefaultBackOff).TotalMinutes))),
            // The service's own failure (5xx), or an answer this app cannot use.
            _ when e.Status >= 500 => P("storageServerError"),
            _ => P("storageUnexpected"),
        };

        /// <summary>An upload cut off part way, to own storage or the relay: "cut off after 1.2 MB of 2.2 MB" when some of
        /// it went and not all, sizes in the interface language's way; try again.</summary>
        public static string Interrupted(long sent, long total) => Transfer.HasPart(sent, total)
            ? string.Format(P("uploadInterruptedAt"), Transfer.Size(sent, Locale.Culture), Transfer.Size(total, Locale.Culture))
            : P("uploadInterrupted");

        /// <summary>Anything else that went wrong, said plainly; the details in the log.</summary>
        public static string ExplainOther(Exception ex)
        {
            Log.Debug($"storage: said to the reader: {ex.GetType().Name}: {ex.Message}");
            return ex is UploadInterruptedException u ? Interrupted(u.Sent, u.Total)
                : ex is OperationCanceledException or System.IO.IOException or HttpRequestException ? P("storageUnreachable")
                : ex is InvalidOperationException or UriFormatException ? P("storageBadAddress") : P("somethingWrong");
        }
    }
}
