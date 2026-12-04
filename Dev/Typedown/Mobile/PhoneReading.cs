using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using System.Xml.Linq;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media.Imaging;
using Typedown.Core;
using Typedown.Core.Controls;
using Typedown.Core.Services;
using Typedown.Core.Utilities;
using Typedown.Core.ViewModels;
using Typedown.MobileProtocol;
using Typedown.Storage;
using Windows.Security.Credentials;
using Windows.Storage.Streams;

#if !NO_SEND_TO_PHONE
namespace Typedown.Mobile
{
    /// <summary>
    /// Export > Send to phone, and Export > Phone reading… (docs/mobile-companion-design.md): the document as the exports
    /// render it, without styles (the phone has its own), its pictures in the package, sealed end to end and handed to the
    /// relay, which keeps it until the phones have it. The relay only (send.typeleaf.uk, or the build's SendToPhoneRelay).
    ///
    /// Common to Typedown and its editions (2026-12-03): Settings > Export > Send to phone off hides every entry, and
    /// nothing reaches the relay before the reader has said yes once (ConsentAsync) - a PC that has an inbox already did.
    /// A build with SendToPhone=false has none of it (NO_SEND_TO_PHONE).
    /// </summary>
    internal static partial class PhoneReading
    {
        private static readonly HttpClient http = new() { Timeout = TimeSpan.FromSeconds(120) };
        // The credential locker is the Windows user's, shared by every app, while each install keeps its state apart (a
        // package's %LOCALAPPDATA% is its own): Typedown and an edition, each as the installer's exe or as an MSIX, and the
        // automation test host, side by side on one PC, each keep their own inbox under a name of its own. One name for
        // all lost one's inbox to another (2026-12-03: Typedown found Typeleaf's entry with no state of its own, took it
        // for a lost inbox and its start over removed Typeleaf's). The name all used before (LegacyVaultResource) is only
        // read: an inbox this install's state names is taken over from it once.
        private static readonly string VaultResource = "phone-reading-" + Typedown.Automation.Brand.Name.ToLowerInvariant()
            + (Typedown.Core.Config.IsAutomationTestHost ? "-test" : Typedown.Core.Config.IsPackaged ? "-msix" : "-exe");
        private const string LegacyVaultResource = "phone-reading";

        /// <summary>This PC as the phone lists it: Typedown says so, so the same PC paired from Typedown and from an
        /// edition shows as two (an edition keeps the plain name it always gave).</summary>
        private static string PcName => Typedown.Automation.Brand.Name == "Typedown" ? Environment.MachineName + " (Typedown)" : Environment.MachineName; // brand-ok
        private static readonly HashSet<string> VoidElements = new(StringComparer.OrdinalIgnoreCase)
        { "area", "base", "br", "col", "embed", "hr", "img", "input", "link", "meta", "source", "track", "wbr" };

        private const long MaxPictureBytes = 8L * 1024 * 1024;
        // All the pictures of a document together: the relay takes 10 MB an object, and the page and its source need room.
        private const long PictureBudget = 9L * 1024 * 1024;
        private static string StatePath => Path.Combine(Config.LocalAppDataFolder, "phone-reading.json");
        private static string F(string key) => (Locale.GetString(key, Locale.ResourceSource.PhoneResources) ?? key).Replace("{name}", Typedown.Automation.Brand.Name);

        /// <summary>The relay this build talks to: the build's SendToPhoneRelay (Typedown.csproj), send.typeleaf.uk by default.</summary>
        internal static readonly Uri RelayUri = new(typeof(PhoneReading).Assembly
            .GetCustomAttributes(typeof(System.Reflection.AssemblyMetadataAttribute), false)
            .Cast<System.Reflection.AssemblyMetadataAttribute>().FirstOrDefault(a => a.Key == "SendToPhoneRelay")?.Value is { Length: > 0 } relay
            ? relay : RelayClient.DefaultUri.ToString());

        /// <summary>Settings > Export > Send to phone: every entry shown (the default) or none.</summary>
        internal static bool Enabled(AppViewModel app) => app?.SettingsViewModel?.SendToPhone ?? true;

        /// <summary>The entries' own work, once the switch is on and the reader has agreed to the relay (asked once).</summary>
        private static void RunAllowed(AppViewModel app, Func<Task> action) => Run(app, async () =>
        {
            if (!Enabled(app)) return;
            if (!await ConsentAsync(app)) return;
            await action();
        });


        /// <summary>The entries, registered once at start (Injection): File > Export's two, a tab's and a file's menu, the
        /// status bar's icon - after the edition's own, so they come after its exports.</summary>
        internal static void Register()
        {
            EditionHooks.AddExportMenuItems(MenuItems);
            EditionHooks.AddDocumentMenuItems(DocumentMenuItems);
            EditionHooks.AddStatusBarItems(app => new[] { StatusItem(app) });
            Typedown.Core.Controls.SettingControls.SettingItems.ExportSetting.SendToPhoneAvailable = true;
        }

#if AUTOMATION_TEST_HOST
        private static string testPhone;
        private static bool askWithInbox;

        /// <summary>The automation test host's test.edition.set names for Send to phone (Edition.TrySet asks here first).</summary>
        internal static bool TestSet(AppViewModel window, string name, string value)
        {
            void OnWindow(Action<AppViewModel> action) =>
                _ = window.XamlRoot.Content.DispatcherQueue.TryEnqueue(() => action(window));
            // The Phone reading dialog, as File > Export > Phone reading… opens it (PR28).
            if (name == "phone.pairing") OnWindow(OpenPairing);
            // The relay's consent asked again at the next use ("ask"), even with an inbox here (PR29); "given": agreed.
            else if (name == "phone.consent") { window.SettingsViewModel.SendToPhoneConsented = value == "given"; askWithInbox = value == "ask"; }
            // A new test inbox, as the dialog's Start over (PR28 starts from it); "reset" in phone.testPhone once done.
            else if (name == "phone.reset") _ = TestPhone("reset");
            // A test phone joins this PC's inbox on the relay (PR28); the device id lands in phone.testPhone.
            else if (name == "phone.addTestPhone") _ = TestPhone(null);
            // The test phone removed again as the dialog's Remove does (PR28 leaves the inbox as it found it).
            else if (name == "phone.removeTestPhone") _ = TestPhone(value);
            // Own storage set as the dialog's Save and use does, from JSON (PR31: S3 without typing it all), the folder
            // taken over if another inbox is there; "reset" in phone.testPhone once done.
            else if (name == "phone.storage") _ = TestStorage(value);
            // The secret of the storage dialog open now (its password boxes take no automation value): "secret" or "phone".
            else if (name == "phone.storageSecret") OnWindow(_ => SetStorageSecret(value));
            // The Phone reading dialog (or the storage dialog) closed as its Close button does: a dialog's button found by
            // its text was a tab's close button too (PR31, job 856).
            else if (name == "phone.closeDialog") OnWindow(_ => openDialog?.Close());
            else return false;
            return true;
        }

        /// <summary>The automation test host's test.edition.get names for Send to phone.</summary>
        internal static string TestGet(AppViewModel window, string name) =>
            // The test phone phone.addTestPhone added: its device id, "reset", "removed", "error: ...", "" while one runs.
            name == "phone.testPhone" ? testPhone ?? "" :
            // How many Phone reading dialogs are watching for a new phone: 0 once every dialog is closed (PR28).
            name == "phone.watchers" ? Watchers.ToString(System.Globalization.CultureInfo.InvariantCulture) :
            // Whether the relay's consent is given ("true"/"false", PR29).
            name == "phone.consented" ? (window?.SettingsViewModel?.SendToPhoneConsented ?? false).ToString().ToLowerInvariant() :
            // The last own-storage QR code's text (locked by its passphrase): the stand-in phone scans it (PR30).
            name == "phone.qrText" ? lastQrText ?? "" :
            // What the storage dialog said last, as a kind: connected, Unauthorized, NotFound, confirm, ...
            name == "phone.storageResult" ? lastStorageResult ?? "" :
            // The inbox: its id and where ("relay" or the storage's description), for the cases to check against the server.
            name == "phone.inbox" ? InboxForTests() :
            null;

        private static async Task TestPhone(string device)
        {
            testPhone = null;
            try
            {
                if (device == "reset") { await ResetForTestsAsync(); testPhone = "reset"; }
                else if (device == null) testPhone = await AddTestPhoneAsync();
                else { await RemoveTestPhoneAsync(device); testPhone = "removed"; }
            }
            catch (Exception ex) { testPhone = "error: " + ex.Message; }
        }
#endif

        /// <summary>
        /// The first use, before any request to the relay: what the relay is (a free service run by Typeleaf), what goes
        /// through it, its limits and the privacy policy, and Turn on / Not now. Agreed once (the setting
        /// SendToPhoneConsented); a PC with an inbox already (it sent before this was asked) counts as agreed.
        /// </summary>
        internal static async Task<bool> ConsentAsync(AppViewModel app)
        {
            // Sending through one's own storage asks nothing of the relay: its own dialog said what goes where.
            if (OwnStorageState()) return true;
            return await RelayConsentAsync(app, false);
        }

        /// <param name="always">Asked even with an inbox here (switching from own storage to the relay).</param>
        private static async Task<bool> RelayConsentAsync(AppViewModel app, bool always)
        {
            var settings = app.SettingsViewModel;
            if (settings.SendToPhoneConsented) return true;
#if AUTOMATION_TEST_HOST
            if (!askWithInbox)
#endif
            if (!always && File.Exists(StatePath)) { settings.SendToPhoneConsented = true; return true; }
            var panel = new StackPanel { Spacing = 10, MaxWidth = 440 };
            AutomationProperties.SetAutomationId(panel, "PhoneConsent");
            var intro = new TextBlock { TextWrapping = TextWrapping.Wrap, Text = F("consentIntro") };
            AutomationProperties.SetAutomationId(intro, "PhoneConsentText");
            panel.Children.Add(intro);
            // Typedown says who runs the relay (Typeleaf, this app's Store edition) and its own, free limits; an edition
            // has its own terms and tiers (the user, 2026-12-03: no link, no other tiers).
            if (Typedown.Automation.Brand.Name == "Typedown") // brand-ok
            {
                panel.Children.Add(new TextBlock { TextWrapping = TextWrapping.Wrap, Text = F("consentWho") });
                panel.Children.Add(new TextBlock { TextWrapping = TextWrapping.Wrap, Text = F("consentLimits"), Opacity = 0.8 });
            }
            panel.Children.Add(new TextBlock { TextWrapping = TextWrapping.Wrap, Text = F("consentWhat") });
            var noWarranty = new TextBlock { TextWrapping = TextWrapping.Wrap, Text = F("consentNoWarranty"), Opacity = 0.8 };
            AutomationProperties.SetAutomationId(noWarranty, "PhoneConsentNoWarranty");
            panel.Children.Add(noWarranty);
            panel.Children.Add(new TextBlock { TextWrapping = TextWrapping.Wrap, Text = F("consentOff"), Opacity = 0.8 });
            // Or one's own WebDAV or S3 instead: nothing reaches the relay then (its own dialog says what is stored where).
            var dialog = always
                ? AppContentDialog.Create(F("consentTitle"), panel, F("consentLater"), F("consentOn"))
                : AppContentDialog.Create(F("consentTitle"), panel, F("consentLater"), F("consentOn"), F("consentOwn"));
            dialog.DefaultButton = ContentDialogButton.Primary;
            var answer = await dialog.ShowAsync(app.XamlRoot);
            if (answer == ContentDialogResult.Secondary)
            {
                Log.Debug("phone reading: own storage chosen at the first use");
                return await StorageDialogAsync(app);
            }
            var yes = answer == ContentDialogResult.Primary;
            if (yes) settings.SendToPhoneConsented = true;
            Log.Debug("phone reading: consent " + (yes ? "given" : "not given"));
            return yes;
        }

        public static IEnumerable<MenuFlyoutItemBase> MenuItems(AppViewModel app)
        {
            if (!Enabled(app)) return Array.Empty<MenuFlyoutItemBase>();
            var send = new MenuFlyoutItem { Text = F("send") };
            AutomationProperties.SetAutomationId(send, "SendToPhone");
            send.Click += (_, _) => RunAllowed(app, () => SendAsync(app));
            var pair = new MenuFlyoutItem { Text = F("pairing") };
            AutomationProperties.SetAutomationId(pair, "PhoneReading");
            pair.Click += (_, _) => RunAllowed(app, () => PairingDialogAsync(app));
            return new MenuFlyoutItemBase[] { new MenuFlyoutSeparator(), send, pair };
        }

        /// <summary>
        /// "Send to phone" in a document's own menus (a tab's, a file's in the side bar): that document is shown - its tab
        /// switched to, or the file opened (its tab if it is open already) - and sent once the editor has it, as the File
        /// menu sends the one shown. Markdown and text files only.
        /// </summary>
        public static IEnumerable<MenuFlyoutItemBase> DocumentMenuItems(AppViewModel app, EditionHooks.DocumentMenuTarget target)
        {
            if (!Enabled(app)) return Array.Empty<MenuFlyoutItemBase>();
            if (target.Tab == null)
            {
                var ext = Path.GetExtension(target.FilePath ?? "").ToLowerInvariant();
                if (!FileTypeHelper.Markdown.Contains(ext) && ext != ".txt") return Array.Empty<MenuFlyoutItemBase>();
            }
            var send = new MenuFlyoutItem { Text = F("send"), Icon = new FontIcon { Glyph = "\uE8EA" } };
            AutomationProperties.SetAutomationId(send, target.Tab != null ? "TabSendToPhoneItem" : "TreeSendToPhoneItem");
            send.Click += (_, _) => RunAllowed(app, () => SendDocumentAsync(app, target));
            return new MenuFlyoutItemBase[] { send };
        }

        private static async Task SendDocumentAsync(AppViewModel app, EditionHooks.DocumentMenuTarget target)
        {
            var tabs = app.TabsViewModel;
            // The reader stays where they were (the user, 2026-12-03): the document is shown only while the editor renders
            // it, then the tab they were on comes back, and a tab opened just for this goes again.
            var original = tabs.ActiveTab;
            var originalPath = app.FileViewModel?.FilePath;
            var before = tabs.Tabs.ToList();
            var restored = false;
            async Task Restore()
            {
                if (restored) return;
                restored = true;
                try
                {
                    var shown = tabs.ActiveTab;
                    if (shown != original && shown != null && !before.Contains(shown)) await tabs.CloseTab(shown);
                    if (original != null && tabs.Tabs.Contains(original) && tabs.ActiveTab != original) await tabs.SwitchTo(original);
                    // The file took the reader's own tab (a preview tab is reused): their document opened again.
                    if (originalPath != null && !string.Equals(app.FileViewModel?.FilePath, originalPath, StringComparison.OrdinalIgnoreCase))
                        await app.FileViewModel.OpenFile(originalPath);
                }
                catch (Exception ex) { Log.WriteLocal("PhoneReading", "back to the document: " + ex.Message); }
            }
            if (target.Tab != null)
            {
                if (!tabs.Tabs.Contains(target.Tab)) return; // closed meanwhile
                if (tabs.ActiveTab != target.Tab) await tabs.SwitchTo(target.Tab);
            }
            else if (!string.Equals(app.FileViewModel?.FilePath, target.FilePath, StringComparison.OrdinalIgnoreCase))
            {
                if (!await app.FileViewModel.OpenFile(target.FilePath)) return;
            }
            // The editor has the document once its load is confirmed (as a template's caret waits, Pro/Templates.cs).
            var editor = app.EditorViewModel;
            var clock = System.Diagnostics.Stopwatch.StartNew();
            while (editor != null && editor.ConfirmedLoadId < editor.LoadId && clock.ElapsedMilliseconds < 10000) await Task.Delay(50);
            try { await SendAsync(app, Restore); }
            finally { await Restore(); }
        }

        /// <summary>
        /// "Send to phone" in the status bar (the bar's right-click menu switches it off): a phone icon; a ring while the
        /// document is rendered and sent, the result in the notices as from the menu.
        /// </summary>
        public static StatusBarItem StatusItem(AppViewModel app)
        {
            var icon = new FontIcon { Glyph = "\uE8EA", FontSize = 13 };
            var ring = new ProgressRing { IsActive = false, Width = 13, Height = 13, Visibility = Visibility.Collapsed };
            var button = new Button
            {
                Content = new Grid { Children = { icon, ring } },
                Padding = new Thickness(8, 2, 8, 2), BorderThickness = new Thickness(0), VerticalAlignment = VerticalAlignment.Stretch,
                Background = new Microsoft.UI.Xaml.Media.SolidColorBrush(Microsoft.UI.Colors.Transparent),
            };
            AutomationProperties.SetAutomationId(button, "SendToPhoneStatus");
            AutomationProperties.SetName(button, F("send"));
            ToolTipService.SetToolTip(button, F("send"));
            async Task SendWithRing()
            {
                button.IsEnabled = false;
                icon.Visibility = Visibility.Collapsed;
                ring.Visibility = Visibility.Visible;
                ring.IsActive = true;
                try { await SendAsync(app); }
                finally
                {
                    ring.IsActive = false;
                    ring.Visibility = Visibility.Collapsed;
                    icon.Visibility = Visibility.Visible;
                    button.IsEnabled = true;
                }
            }
            button.Click += (_, _) => RunAllowed(app, SendWithRing);
            // Shown while Settings > Export > Send to phone is on.
            void Follow() => button.Visibility = Enabled(app) ? Visibility.Visible : Visibility.Collapsed;
            Follow();
            if (app.SettingsViewModel is { } settings)
                settings.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(settings.SendToPhone)) Follow(); };
            return new StatusBarItem
            {
                Id = "sendToPhone",
                Name = F("send"),
                Element = button,
                Invoke = () => RunAllowed(app, SendWithRing),
            };
        }

        /// <summary>The user guide's page on sending to the phone (docs/user-guide.phone*.md, shipped beside the guide
        /// and copied with it by UserGuide.Prepare), opened as Help > User guide opens the guide; the guide itself if the
        /// page is missing.</summary>
        private static async Task OpenGuideAsync(AppViewModel app)
        {
            try
            {
                var language = UserGuide.InterfaceLanguage();
                var guidePath = UserGuide.Prepare(language);
                // The page in the interface's language (16 of them ship), copied beside the guide; English when there is
                // none. Every language other than Chinese opened the English page (the user, 2026-12-02).
                var shipped = Path.Combine(AppContext.BaseDirectory, "Resources", "Guide");
                var name = PhonePage(language, f => File.Exists(Path.Combine(shipped, f)));
                var page = Path.Combine(Path.GetDirectoryName(guidePath)!, name);
                // Branded as the guide is: the pages say Typedown, an edition's copy its own name (Typeleaf's said
                // "open Typedown", 2026-12-03).
                if (File.Exists(Path.Combine(shipped, name))) UserGuide.CopyBranded(Path.Combine(shipped, name), page);
                await app.FileViewModel.OpenFile(File.Exists(page) ? page : guidePath);
            }
            catch (Exception ex)
            {
                Log.Debug($"phone reading: the guide could not be opened: {ex.Message}");
            }
        }

        /// <summary>The phone page for an interface language: zh-Hant (zh-TW, zh-HK, zh-MO) and zh-Hans apart, else the
        /// language's own two letters, else English.</summary>
        internal static string PhonePage(string language, Func<string, bool> exists)
        {
            var tag = (language ?? "").ToLowerInvariant();
            if (tag.StartsWith("zh"))
                return tag.Contains("hant") || tag.EndsWith("-tw") || tag.EndsWith("-hk") || tag.EndsWith("-mo")
                    ? (exists("user-guide.phone.zh-Hant.md") ? "user-guide.phone.zh-Hant.md" : "user-guide.phone.md")
                    : "user-guide.phone.md";
            var two = tag.Split('-')[0];
            var own = $"user-guide.phone.{two}.md";
            return two.Length == 2 && exists(own) ? own : "user-guide.phone.en.md";
        }

        private static async void Run(AppViewModel app, Func<Task> action)
        {
            try { await action(); }
            catch (Exception ex)
            {
                // Nothing may leave an async void (it would take the app down): the window may be closed by now, and the
                // notice or the dialog throw.
                try
                {
                    Log.WriteLocal("PhoneReading", ex.ToString());
                    app.UIViewModel.HideNotice("phone-sent");
                    NoteRelayNotice(app, ex);
                    if (NeedsStartOver(ex))
                    {
                        var dialog = AppContentDialog.Create(F("title"), Explain(ex) + "\n\n" + F("startOverHint"), F("close"), F("startOver"));
                        // Not the default: starting over cuts off every phone added so far.
                        dialog.DefaultButton = ContentDialogButton.Close;
                        if (await dialog.ShowAsync(app.XamlRoot) == ContentDialogResult.Primary)
                            Run(app, async () => { await StartOverAsync(); await PairingDialogAsync(app); });
                    }
                    else await AppContentDialog.Create(F("title"), Explain(ex), F("close")).ShowAsync(app.XamlRoot);
                }
                catch (Exception shown)
                {
                    try { Log.WriteLocal("PhoneReading", shown.ToString()); } catch (Exception) { }
                }
            }
        }

        private static string Explain(Exception ex) => ex switch
        {
            RotationPendingException p => Explain(p.InnerException) + " " + F("removePending"),
            InboxLostException => F("lost"),
            InboxReplacedException => F("storageReplaced"),
            StorageException se => ExplainStorage(se),
            PhoneNotJoinedException => F("notJoined"),
            RelayException { Code: "file_too_large" } r => string.Format(F("tooLarge"), Number(r.Detail?["limit"]) / 1024 / 1024),
            RelayException { Code: "quota_exceeded" } => F("quota"),
            RelayException { Code: "service_full" } => F("serviceFull"),
            // A number of seconds for a burst; "tomorrow" for the day's uploads.
            RelayException { Code: "rate_limited" } r => Number(r.Detail?["retry_after"]) is long seconds
                ? string.Format(F("rateLimitedWait"), Math.Max(1, (seconds + 59) / 60))
                : Str(r.Detail?["retry_after"]) != null ? F("rateLimited") : F("rateLimitedLater"),
            RelayException { Code: "unauthorized" or "revoked" or "no_inbox" } => F("unauthorized"),
            RelayException { Code: "too_many_devices" } => F("tooManyPhones"),
            RelayException { Code: "gone" } => F("codeExpired"),
            RelayException { Code: "exists" } => F("exists"),
            RelayException { Code: "upgrade_required" } => F("upgrade"),
            RelayException { Code: "maintenance" } r => F("maintenance") + (Str(r.Detail?["message"]) is { Length: > 0 } m ? " " + m : ""),
            RelayException { Code: "blocked" } => F("blocked"),
            RelayException { Code: "busy" } => F("busy"),
            RelayException { Code: "unavailable" or RelayException.Unexpected } => F("unavailable"),
            RelayException r when r.Code.StartsWith("http_5", StringComparison.Ordinal) => F("unavailable"),
            RelayException r => string.Format(F("relayError"), r.Code),
            HttpRequestException or TaskCanceledException => F("unreachable"),
            _ => ex.Message,
        };

        /// <summary>The inbox is lost to this PC (its secrets, or its registration on the relay): only a new one helps.</summary>
        private static bool NeedsStartOver(Exception ex) =>
            (ex is RotationPendingException ? ex.InnerException : ex) is InboxLostException or InboxReplacedException or RelayException { Code: "unauthorized" or "revoked" or "no_inbox" };

        private static string Str(JsonNode node) => node is JsonValue v && v.TryGetValue<string>(out var s) ? s : null;

        private static long? Number(JsonNode node) => node is JsonValue v && v.TryGetValue<long>(out var n) ? n : null;

        /// <summary>
        /// The phones this PC saw last time (the state's "phones") against those on the relay now: one gone that this PC
        /// did not remove was removed on the phone (it tells the relay since 0.9.0), so the PC says so once, in the
        /// notices. A phone whose data was cleared tells nobody: the device list shows how long it has been silent.
        /// </summary>
        private static void NotePhones(AppViewModel app, Inbox inbox, IEnumerable<RelayDevice> devices)
        {
            var now = ActivePhones(devices);
            List<string> gone = null;
            try
            {
                UpdateState(inbox.Id, state =>
                {
                    var before = (state["phones"] as JsonArray)?.Select(Str).Where(d => d != null).ToHashSet();
                    gone = before?.Where(d => !now.Contains(d)).ToList();
                    state["phones"] = new JsonArray(now.Select(d => (JsonNode)d).ToArray());
                });
            }
            catch (Exception ex) { Log.WriteLocal("PhoneReading", "known phones: " + ex.Message); return; }
            if (gone is not { Count: > 0 }) return;
            var names = string.Join(", ", gone.Select(d => d[..Math.Min(6, d.Length)]));
            app.UIViewModel.ShowNotice(new Notice { Key = "phone-gone", AutomationId = "PhoneGoneNotice", Text = string.Format(F("phoneGone"), names), Timeout = TimeSpan.FromSeconds(12), InHistory = true });
            Log.Debug($"phone reading: {gone.Count} phone(s) removed this PC on the phone");
        }

        private static string lastRelayNotice;
        private static DateTimeOffset lastRelayNoticeAt;

        /// <summary>What the relay's operator says (under maintenance, an app too old for it, an inbox it no longer serves)
        /// is told in the notices too, so it stays in the notice center after the dialog: once per text in 10 minutes
        /// (a dialog's watcher meets the same answer again and again).</summary>
        private static void NoteRelayNotice(AppViewModel app, Exception ex)
        {
            try
            {
                var relay = ex as RelayException ?? (ex as RotationPendingException)?.InnerException as RelayException;
                if (relay?.Code is not ("maintenance" or "upgrade_required" or "blocked")) return;
                var text = Explain(relay);
                if (text == lastRelayNotice && DateTimeOffset.Now - lastRelayNoticeAt < TimeSpan.FromMinutes(10)) return;
                lastRelayNotice = text;
                lastRelayNoticeAt = DateTimeOffset.Now;
                app.UIViewModel.ShowNotice(new Notice { Key = "relay-ops", AutomationId = "RelayOpsNotice", Text = text, Timeout = TimeSpan.FromSeconds(15), InHistory = true });
            }
            catch (Exception e) { Log.WriteLocal("PhoneReading", "relay notice: " + e.Message); }
        }

        private static HashSet<string> ActivePhones(IEnumerable<RelayDevice> devices) =>
            devices.Where(d => d.Kind == "phone" && !d.Revoked).Select(d => d.Device).ToHashSet();

        /// <summary>The state names an inbox whose secrets are gone or cannot be read (or none can be told from the
        /// credential locker): opening a new one by itself would cut off every phone without a word.</summary>
        private sealed class InboxLostException(string why, Exception inner = null) : Exception(why, inner);

        /// <summary>A phone's removal left half done (the network, the relay): kept in the credential locker and tried
        /// again before anything is sealed.</summary>
        private sealed class RotationPendingException(Exception inner) : Exception("removing a phone not finished: " + inner.Message, inner);

        // ---------------------------------------------------------------------------------------------- the inbox

        /// <param name="Own">The inbox on the user's own storage; null on the relay (Url, Token are the relay's then).</param>
        private sealed record Inbox(string Url, string Id, string PcDevice, string KeyId, string Token, byte[] Key, OwnInbox Own = null);

        // The token, the content key with its id (they change together), and a key change not finished yet. An inbox on
        // own storage has no token: Own then names its connection (StorageConnectionStore) and the phones' credentials.
        private sealed record Secrets(string Token, byte[] Key, string KeyId, JsonObject Pending, JsonObject Own = null);

        // One change of the inbox at a time: opening it, a phone's removal (revoke and new key) and the retry of one left
        // half done would otherwise each start from the same old key, and two removals seal with a key already replaced.
        private static readonly SemaphoreSlim inboxLock = new(1, 1);

        // The credential locker's "element not found": the only error that means there is no entry.
        private const int VaultNotFound = unchecked((int)0x80070490);

        private static string StateMutexName =>
            @"Local\phone-reading-" + Convert.ToHexString(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(StatePath.ToLowerInvariant())))[..16];

        // The state file is shared by every window and every running copy: each change is read, made and written under
        // one named mutex, so none writes back a copy read minutes ago over another's change.
        private static T WithStateLock<T>(Func<T> action)
        {
            using var mutex = new Mutex(false, StateMutexName);
            var owned = false;
            try
            {
                try { owned = mutex.WaitOne(TimeSpan.FromSeconds(10)); }
                catch (AbandonedMutexException) { owned = true; }
                if (!owned) Log.WriteLocal("PhoneReading", "state file: not locked after 10 s, going on without the lock");
                return action();
            }
            finally
            {
                if (owned) mutex.ReleaseMutex();
            }
        }

        // With the lock held. A file that is not a JSON object is put aside as .bad (to look at later) and counts as none.
        private static JsonObject ReadState()
        {
            if (!File.Exists(StatePath)) return null;
            try
            {
                if (JsonNode.Parse(File.ReadAllText(StatePath)) is JsonObject state) return state;
            }
            catch (System.Text.Json.JsonException) { }
            Log.WriteLocal("PhoneReading", "state file unreadable: moved aside as .bad");
            try { File.Move(StatePath, StatePath + ".bad", overwrite: true); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Log.WriteLocal("PhoneReading", "moving the state file aside: " + ex.Message); }
            return null;
        }

        // With the lock held. Written beside and moved over the old one: a PC stopping half way leaves the old file whole.
        private static void WriteState(JsonObject state)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(StatePath)!);
            var temp = StatePath + ".tmp";
            File.WriteAllText(temp, state.ToJsonString());
            File.Move(temp, StatePath, overwrite: true);
        }

        /// <summary>The state as it is on disk now, changed and written back; nothing when it no longer names this inbox
        /// (started over meanwhile).</summary>
        private static void UpdateState(string inbox, Action<JsonObject> change) => WithStateLock(() =>
        {
            var state = ReadState();
            if (state == null || Str(state["inbox"]) != inbox) return false;
            change(state);
            WriteState(state);
            return true;
        });

        // The secrets: in Windows' credential locker, never in the state file. Null when the locker has no entry for the
        // inbox; any other failure of the locker throws (it is not the same as no entry).
        private static Secrets ReadSecrets(string inbox)
        {
            PasswordCredential c;
            try { c = new PasswordVault().Retrieve(VaultResource, inbox); }
            catch (Exception ex) when (ex.HResult == VaultNotFound)
            {
                // Before the names were apart: this install's own inbox (its state names it) under the old name, taken
                // over (copied: another install may still read it there until it updates).
                try { c = new PasswordVault().Retrieve(LegacyVaultResource, inbox); }
                catch (Exception old) when (old.HResult == VaultNotFound) { return null; }
                c.RetrievePassword();
                var taken = ParseSecrets(c.Password);
                WriteSecrets(inbox, taken);
                Log.Debug($"phone reading: inbox {inbox} taken over from the locker's old entry");
                return taken;
            }
            c.RetrievePassword();
            return ParseSecrets(c.Password);
        }

        private static Secrets ParseSecrets(string json)
        {
            var o = JsonNode.Parse(json) as JsonObject ?? throw new InvalidDataException("the locker's entry is not a JSON object");
            var own = o["own"]?.DeepClone() as JsonObject;
            var token = Str(o["token"]) ?? (own != null ? "" : throw new InvalidDataException("the locker's entry has no token"));
            var key = Str(o["key"]) ?? throw new InvalidDataException("the locker's entry has no key");
            return new Secrets(token, System.Buffers.Text.Base64Url.DecodeFromChars(key), Str(o["kid"]), o["pending"]?.DeepClone() as JsonObject, own);
        }

        // Add replaces the entry of the same resource and user name: no Remove first, which left no secrets at all when
        // the Add then failed.
        private static void WriteSecrets(string inbox, Secrets s)
        {
            var o = new JsonObject { ["token"] = s.Token, ["key"] = System.Buffers.Text.Base64Url.EncodeToString(s.Key), ["kid"] = s.KeyId };
            if (s.Pending != null) o["pending"] = s.Pending.DeepClone();
            if (s.Own != null) o["own"] = s.Own.DeepClone();
            new PasswordVault().Add(new PasswordCredential(VaultResource, inbox, o.ToJsonString()));
        }

        private static IReadOnlyList<PasswordCredential> AllSecrets()
        {
            try { return new PasswordVault().FindAllByResource(VaultResource); }
            catch (Exception ex) when (ex.HResult == VaultNotFound) { return Array.Empty<PasswordCredential>(); }
        }

        private static async Task<Inbox> EnsureInboxAsync()
        {
            await inboxLock.WaitAsync();
            try { return await LoadInboxAsync(); }
            finally { inboxLock.Release(); }
        }

        /// <summary>The inbox (with the lock held): the state's, a key change left half done finished first; the state
        /// rebuilt from the credential locker when the file is gone; a new inbox only when there is none at all.</summary>
        private static async Task<Inbox> LoadInboxAsync()
        {
            var state = WithStateLock(ReadState);
            if (Str(state?["inbox"]) == null) state = RecoverState();
            if (state == null) return await OpenInboxAsync();
            var id = Str(state["inbox"]);
            Secrets s;
            try { s = ReadSecrets(id); }
            catch (Exception ex) { throw new InboxLostException("the credential locker failed: " + ex.Message, ex); }
            if (s == null) throw new InboxLostException($"no secrets for inbox {id} in the credential locker");
            if (s.Own != null) return LoadOwnInbox(state, id, s);
            var inbox = new Inbox(Str(state["url"]) ?? RelayUri.ToString(), id, Str(state["pc"]) ?? s.Token.Split('.')[0],
                s.KeyId ?? Str(state["kid"]), s.Token, s.Key);
            if (inbox.KeyId == null) throw new InboxLostException($"no key id for inbox {id}");
            if (s.KeyId == null)
            {
                // An entry from before the key id went into the locker: it goes there now, with the key it belongs to.
                try { WriteSecrets(id, s with { KeyId = inbox.KeyId }); }
                catch (Exception ex) { Log.WriteLocal("PhoneReading", "adding the key id to the locker: " + ex.Message); }
            }
            if (s.Pending != null) inbox = await CompleteRotationAsync(inbox, s.Pending);
            return inbox;
        }

        // No state file (or a corrupt one, now .bad) but the credential locker still holds one inbox: the state is rebuilt
        // from it (the documents' versions are not: each is sent as new), rather than a new inbox that cuts off every phone.
        private static JsonObject RecoverState()
        {
            IReadOnlyList<PasswordCredential> all;
            try { all = AllSecrets(); }
            catch (Exception ex) { throw new InboxLostException("the credential locker failed: " + ex.Message, ex); }
            if (all.Count == 0) return null;
            if (all.Count > 1) throw new InboxLostException($"no state file and {all.Count} inboxes in the credential locker");
            var c = all[0];
            Secrets s;
            try
            {
                c.RetrievePassword();
                s = ParseSecrets(c.Password);
            }
            catch (Exception ex) { throw new InboxLostException("the credential locker's entry cannot be read: " + ex.Message, ex); }
            if (s.KeyId == null) throw new InboxLostException("no state file, and the credential locker's entry has no key id");
            var rebuilt = s.Own != null
                ? new JsonObject
                {
                    ["v"] = 1, ["t"] = Str(s.Own["t"]), ["connection"] = Str(s.Own["connection"]), ["inbox"] = c.UserName,
                    ["pc"] = Str(s.Own["pc"]), ["kid"] = s.KeyId, ["docs"] = new JsonObject(),
                }
                : new JsonObject
                {
                    ["v"] = 1, ["url"] = RelayUri.ToString(), ["inbox"] = c.UserName, ["pc"] = s.Token.Split('.')[0],
                    ["kid"] = s.KeyId, ["docs"] = new JsonObject(),
                };
            Log.WriteLocal("PhoneReading", $"state rebuilt from the credential locker for inbox {c.UserName}");
            return WithStateLock(() =>
            {
                // Another copy of the app may have written one meanwhile: that one stands.
                if (ReadState() is { } now && Str(now["inbox"]) != null) return now;
                WriteState(rebuilt);
                return rebuilt;
            });
        }

        /// <summary>A new inbox (with the lock held): at first, and when the user starts over.</summary>
        /// <summary>The E2E cases' (test host only): a test phone joins this PC's inbox on the relay by a code, as a
        /// phone does with an 8-letter code but without its key exchange - the relay's list then has a phone, which the
        /// dialog sees (PR28: the phone app's row goes once a phone is added). Returns the phone's device id.</summary>
        internal static async Task<string> AddTestPhoneAsync()
        {
            if (!Typedown.Core.Config.IsAutomationTestHost) throw new InvalidOperationException("test host only");
            var inbox = await EnsureInboxAsync();
            var relay = new RelayClient(http, new Uri(inbox.Url));
            var (code, _) = await relay.NewCode(inbox.Id, inbox.Token);
            var device = Ids.ToText(Ids.New());
            var body = new JsonObject { ["code"] = code, ["device"] = device, ["kind"] = "phone" };
            using var content = new StringContent(body.ToJsonString(), System.Text.Encoding.UTF8, "application/json");
            using var response = await http.PostAsync(new Uri(new Uri(inbox.Url), $"v1/inboxes/{inbox.Id}/redeem"), content);
            if (!response.IsSuccessStatusCode) throw new InvalidOperationException("redeem: " + (int)response.StatusCode);
            return device;
        }

        /// <summary>The E2E cases' fresh start (test host only): a new inbox as the dialog's Start over opens one - the test
        /// PCs keep the credential locker's entry from earlier runs while the state file goes with the test host's data,
        /// which the dialog takes for a lost inbox.</summary>
        internal static async Task ResetForTestsAsync()
        {
            if (!Typedown.Core.Config.IsAutomationTestHost) throw new InvalidOperationException("test host only");
            // Always on the relay (PR28's test phone joins there), whatever an own-storage case left set.
            await inboxLock.WaitAsync();
            try { await OpenInboxAsync(); }
            finally { inboxLock.Release(); }
        }

        /// <summary>The E2E cases' test phone removed as the dialog's Remove does (test host only).</summary>
        internal static async Task RemoveTestPhoneAsync(string device)
        {
            if (!Typedown.Core.Config.IsAutomationTestHost) throw new InvalidOperationException("test host only");
            await RemovePhoneAsync(device);
        }

        private static async Task<Inbox> OpenInboxAsync()
        {
            var relay = new RelayClient(http, RelayUri);
            // The E2E cases' test host opens a test inbox: its id starts with 777, which the admin page leaves out of the
            // count of real PCs (a real one, random, starts so once in 32,768).
            var inboxId = Ids.New();
            if (Typedown.Core.Config.IsAutomationTestHost) { inboxId[0] = 0xFF; inboxId[1] = 0xFF; }
            var inbox = Ids.ToText(inboxId);
            var pc = Ids.ToText(Ids.New());
            var keyId = Ids.ToText(Ids.New());
            var key = RandomNumberGenerator.GetBytes(32);
            var token = await relay.OpenInbox(inbox, pc);
            WriteSecrets(inbox, new Secrets(token, key, keyId, null));
            // Older inboxes' entries go (after a start over): with one entry only, a lost state file can be rebuilt from it.
            try
            {
                var vault = new PasswordVault();
                foreach (var old in AllSecrets().Where(c => c.UserName != inbox).ToList()) vault.Remove(old);
            }
            catch (Exception ex) { Log.WriteLocal("PhoneReading", "removing old inboxes from the credential locker: " + ex.Message); }
            var state = new JsonObject { ["v"] = 1, ["url"] = relay.BaseUri.ToString(), ["inbox"] = inbox, ["pc"] = pc, ["kid"] = keyId, ["docs"] = new JsonObject() };
            WithStateLock(() => { WriteState(state); return true; });
            Log.Debug($"phone reading: inbox {inbox} opened on {relay.BaseUri}");
            return new Inbox(relay.BaseUri.ToString(), inbox, pc, keyId, token, key);
        }

        private static async Task StartOverAsync()
        {
            await inboxLock.WaitAsync();
            // Own storage: a new inbox in the same folder (protocol §6.3), the old one's files gone.
            try { if (!await StartOverOwnAsync()) await OpenInboxAsync(); }
            finally { inboxLock.Release(); }
            Log.Debug("phone reading: started over with a new inbox");
        }

        // ------------------------------------------------------------------------------------- pairing and devices

        private static JsonObject QrPayload(Inbox inbox, string code) => new()
        {
            ["v"] = 1, ["t"] = "relay", ["name"] = PcName, ["url"] = inbox.Url, ["code"] = code,
            ["inbox"] = inbox.Id, ["kid"] = inbox.KeyId, ["key"] = System.Buffers.Text.Base64Url.EncodeToString(inbox.Key),
        };

        private static async Task PairingDialogAsync(AppViewModel app)
        {
            while (true)
            {
                // Own storage (a WebDAV or S3 folder) or the relay, as the state says now: Change… switches and opens this again.
                var ownMode = OwnStorageState();
                var changeStorage = false;
                // The dialog first, at once; the inbox, the code and the list of phones fill it as they come (the relay
                // is a round trip or three away). The QR code fades in over a ring.
                // Own storage's code carries the storage's address and credentials, locked: much denser than the relay's -
                // drawn larger so a phone's camera can read it (the user, 2026-12-04: "好密集").
                var qrSide = ownMode ? 340 : 260;
                var image = new Image { Width = qrSide, Height = qrSide, Opacity = 0, OpacityTransition = new ScalarTransition { Duration = TimeSpan.FromMilliseconds(250) } };
                var ring = new ProgressRing { IsActive = true, Width = 40, Height = 40 };
                var qrBox = new Grid { Width = qrSide, Height = qrSide, HorizontalAlignment = HorizontalAlignment.Left };
                qrBox.Children.Add(ring);
                qrBox.Children.Add(image);
                var hidden = new TextBlock { Text = F("hidden"), Visibility = Visibility.Collapsed, TextWrapping = TextWrapping.Wrap };
                var problem = new TextBlock { Visibility = Visibility.Collapsed, TextWrapping = TextWrapping.Wrap };
                var startOver = new Button { Content = F("startOver"), Visibility = Visibility.Collapsed };
                var startOverArmed = false;
                AutomationProperties.SetAutomationId(startOver, "PhoneStartOver");
                var devices = new ContentControl { HorizontalContentAlignment = HorizontalAlignment.Stretch };
                // A phone joining (by the QR code or a pairing code) shows here and in the notices, so the PC says so too.
                var added = new InfoBar { Severity = InfoBarSeverity.Success, IsClosable = false, IsOpen = false, Title = F("codeDone") };
                var useCode = new HyperlinkButton { Content = F("useCode"), Padding = new Thickness(0), IsEnabled = false };
                AutomationProperties.SetAutomationId(useCode, "PhoneUseCode");
                // Shown for a minute (R18): a code on the screen is the inbox's key.
                var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(60) };
                void HideQr() { timer.Stop(); qrBox.Visibility = Visibility.Collapsed; hidden.Visibility = Visibility.Visible; }
                timer.Tick += (_, _) => HideQr();
                var panel = new StackPanel { Spacing = 10, MaxWidth = 420 };
                panel.Children.Add(added);
                AppContentDialog dialogRef = null;
                // Where documents go through, and Change… to choose (the relay, or one's own WebDAV or S3).
                var where = new TextBlock { TextWrapping = TextWrapping.Wrap, Text = ownMode ? string.Format(F("whereOwn"), OwnStorageDescription()) : F("whereRelay") };
                AutomationProperties.SetAutomationId(where, "PhoneWhere");
                var change = new HyperlinkButton { Content = F("change"), Padding = new Thickness(0) };
                AutomationProperties.SetAutomationId(change, "PhoneStorageChange");
                change.Click += (_, _) => { changeStorage = true; dialogRef?.Hide(); };
                var whereRow = new StackPanel { Spacing = 2 };
                whereRow.Children.Add(where);
                whereRow.Children.Add(change);
                panel.Children.Add(whereRow);
                // What this is, in two sentences; the rest in the user guide's page on it.
                // (It says the relay cannot read them: on own storage the line above says where they go instead.)
                if (!ownMode) panel.Children.Add(new TextBlock { TextWrapping = TextWrapping.Wrap, Text = F("intro"), Opacity = 0.8 });
                var guide = new HyperlinkButton { Content = F("guide"), Padding = new Thickness(0) };
                AutomationProperties.SetAutomationId(guide, "PhoneReadingGuide");
                guide.Click += async (_, _) => { dialogRef?.Hide(); await OpenGuideAsync(app); };
                panel.Children.Add(guide);
                // Where the phone app comes from: one fixed address (the page says Google Play or the APK, and changes
                // with no update of this app), as text, a link and a QR code to scan with the phone's camera.
                // Shown only while no phone is added: a phone already reading has the app.
                var appRow = GetAppRow();
                AutomationProperties.SetAutomationId(appRow, "PhoneAppRow");
                void ShowAppRow(int phones) => appRow.Visibility = phones > 0 ? Visibility.Collapsed : Visibility.Visible;
                ShowAppRow(WithStateLock(() => ReadState()?["phones"] as JsonArray)?.Count ?? 0);
                panel.Children.Add(appRow);
                panel.Children.Add(new TextBlock { TextWrapping = TextWrapping.Wrap, Text = ownMode ? F("scanOwn") : F("scan") });
                // Own storage: the QR code holds the storage's credentials, so it is always locked by a passphrase typed
                // here and on the phone (protocol §7.0), and made only when asked for.
                var passphrase = new PasswordBox { Header = F("qrPassphrase"), MaxWidth = 300, HorizontalAlignment = HorizontalAlignment.Left };
                AutomationProperties.SetAutomationId(passphrase, "PhoneQrPassphrase");
#if AUTOMATION_TEST_HOST
                openPassphraseBox = passphrase;
#endif
                var showQr = new Button { Content = F("showQr"), IsEnabled = false };
                AutomationProperties.SetAutomationId(showQr, "PhoneQrShow");
                if (ownMode)
                {
                    var passRow = new StackPanel { Spacing = 6 };
                    passRow.Children.Add(passphrase);
                    passRow.Children.Add(showQr);
                    panel.Children.Add(passRow);
                    qrBox.Visibility = Visibility.Collapsed;
                    ring.IsActive = false;
                }
                panel.Children.Add(qrBox);
                panel.Children.Add(hidden);
                panel.Children.Add(problem);
                panel.Children.Add(startOver);
                panel.Children.Add(useCode);
                panel.Children.Add(devices);
                // Cancelled when the dialog closes, never disposed: FillAsync, the watcher and a code run may still read
                // its token after that.
                var closing = new CancellationTokenSource();
                Inbox inbox = null;
                RelayClient relay = null;
                var watching = false;
                var watchUntil = DateTimeOffset.MinValue;

                void ShowProblem(Exception ex)
                {
                    Log.WriteLocal("PhoneReading", ex.ToString());
                    var lost = NeedsStartOver(ex);
                    qrBox.Visibility = Visibility.Collapsed;
                    NoteRelayNotice(app, ex);
                    problem.Text = lost ? Explain(ex) + "\n\n" + F("startOverHint") : Explain(ex);
                    problem.Visibility = Visibility.Visible;
                    startOver.Visibility = lost ? Visibility.Visible : Visibility.Collapsed;
                }

                // A phone removed: the inbox's key changed, so the code on the screen (with the old key) goes, and a code
                // run from here on hands over the new key.
                void KeyChanged(Inbox changed) { inbox = changed; HideQr(); }

                async Task FillAsync()
                {
                    try
                    {
                        // Read afresh each time: removing a phone changes the inbox's key.
                        inbox = await EnsureInboxAsync();
                        if (inbox.Own != null)
                        {
                            // The QR code waits for its passphrase (showQr); the pairing code and the phones are there now.
                            showQr.IsEnabled = true;
                            useCode.IsEnabled = true;
                            devices.Content = await DevicesPanelAsync(app, inbox, KeyChanged, closing.Token);
                            ShowAppRow((await DevicesOf(inbox, closing.Token)).Count(d => d.Kind == "phone"));
                            startOver.Visibility = Visibility.Visible;
                            return;
                        }
                        relay = new RelayClient(http, new Uri(inbox.Url));
                        var codeTask = relay.NewCode(inbox.Id, inbox.Token, closing.Token);
                        var devicesTask = DevicesPanelAsync(app, inbox, KeyChanged, closing.Token);
                        var (code, _) = await codeTask;
                        // The compact form for the default relay (a sparser QR code, protocol §7.1); the JSON one otherwise.
                        var payload = QrPayload(inbox, code);
                        var qr = PairingQr.EncodeCompact(payload, RelayClient.DefaultUri.ToString()) ?? PairingQr.Encode(payload);
                        image.Source = await BitmapAsync(QrImage.Png(qr, 8));
                        ring.IsActive = false;
                        ring.Visibility = Visibility.Collapsed;
                        image.Opacity = 1;
                        timer.Start();
                        useCode.IsEnabled = true;
                        devices.Content = await devicesTask;
                        // Watched while the QR code is on the screen (a minute) and a little after, for a phone still
                        // joining: each look is a request to the relay, and a dialog left open asked every 3 seconds
                        // for hours (2026-12-02). A pairing code waits for its phone itself (RelayPairing).
                        watchUntil = DateTimeOffset.Now.AddSeconds(90);
                        if (!watching)
                        {
                            watching = true;
                            _ = WatchForPhonesAsync();
                        }
                    }
                    // Only the dialog closing is quiet: the HTTP client's time-out is a cancellation too, and left quiet
                    // it kept the ring turning for good.
                    catch (OperationCanceledException) when (closing.IsCancellationRequested) { }
                    catch (Exception ex) { ShowProblem(ex); }
                }

                // Every few seconds while a QR code is up (watchUntil): a phone not there before is one just added. A
                // failed look (the network gone a moment) is logged and the next one made.
                async Task WatchForPhonesAsync()
                {
                    HashSet<string> known = null;
                    Interlocked.Increment(ref watchers);
                    try {
                    while (!closing.IsCancellationRequested)
                    {
                        if (DateTimeOffset.Now > watchUntil) { watching = false; return; }
                        try
                        {
                            var listed = await DevicesOf(inbox, closing.Token);
                            NotePhones(app, inbox, listed);
                            var now = ActivePhones(listed);
                            ShowAppRow(now.Count);
                            var fresh = known == null ? new List<string>() : now.Where(d => !known.Contains(d)).ToList();
                            known = now;
                            if (fresh.Count > 0)
                            {
                                var names = string.Join(", ", fresh.Select(d => d[..Math.Min(6, d.Length)]));
                                added.Message = names;
                                added.IsOpen = true;
                                HideQr();
                                hidden.Visibility = Visibility.Collapsed;
                                devices.Content = await DevicesPanelAsync(app, inbox, KeyChanged, closing.Token);
                                app.UIViewModel.ShowNotice(new Notice { Key = "phone-added", AutomationId = "PhoneAddedNotice", Text = F("codeDone") + " " + names, Timeout = TimeSpan.FromSeconds(10), InHistory = true });
                                Log.Debug($"phone reading: {fresh.Count} phone(s) added");
                            }
                            // One's own storage every 2 seconds (protocol §8.3); the relay, which counts requests, every 3.
                            await Task.Delay(inbox.Own != null ? 2000 : 3000, closing.Token);
                        }
                        catch (OperationCanceledException) when (closing.IsCancellationRequested) { return; }
                        // Asked to wait (the relay's per-inbox cap): no more looks from this dialog.
                        catch (RelayException ex) when ((int)ex.Status == 429) { Log.WriteLocal("PhoneReading", "watching for phones: asked to wait"); watching = false; return; }
                        catch (Exception ex)
                        {
                            Log.WriteLocal("PhoneReading", "watching for phones: " + ex.Message);
                            try { await Task.Delay(3000, closing.Token); }
                            catch (OperationCanceledException) { return; }
                        }
                    }
                    }
                    finally { Interlocked.Decrement(ref watchers); }
                }

                // Own storage: Start over is always there (the only way to cut a phone off, protocol §6.3), and asks twice.
                showQr.Click += async (_, _) =>
                {
                    if (passphrase.Password.Length < 6) { problem.Text = F("passphraseShort"); problem.Visibility = Visibility.Visible; return; }
                    problem.Visibility = Visibility.Collapsed;
                    showQr.IsEnabled = false;
                    image.Opacity = 0;
                    hidden.Visibility = Visibility.Collapsed;
                    qrBox.Visibility = Visibility.Visible;
                    ring.Visibility = Visibility.Visible;
                    ring.IsActive = true;
                    try
                    {
                        inbox = await EnsureInboxAsync();
                        var text = await OwnQrTextAsync(inbox, passphrase.Password);
                        image.Source = await BitmapAsync(QrImage.Png(text, 6));
                        ring.IsActive = false;
                        ring.Visibility = Visibility.Collapsed;
                        image.Opacity = 1;
                        timer.Stop();
                        timer.Start();
                        watchUntil = DateTimeOffset.Now.AddSeconds(90);
                        if (!watching)
                        {
                            watching = true;
                            _ = WatchForPhonesAsync();
                        }
                    }
                    catch (Exception ex) { ShowProblem(ex); }
                    finally { showQr.IsEnabled = true; }
                };

                startOver.Click += async (_, _) =>
                {
                    if (inbox?.Own != null && !startOverArmed)
                    {
                        startOverArmed = true;
                        problem.Text = F("startOverConfirm");
                        problem.Visibility = Visibility.Visible;
                        return;
                    }
                    startOverArmed = false;
                    startOver.IsEnabled = false;
                    try
                    {
                        await StartOverAsync();
                        problem.Visibility = Visibility.Collapsed;
                        startOver.Visibility = Visibility.Collapsed;
                        hidden.Visibility = Visibility.Collapsed;
                        image.Opacity = 0;
                        if (!OwnStorageState())
                        {
                            ring.IsActive = true;
                            ring.Visibility = Visibility.Visible;
                            qrBox.Visibility = Visibility.Visible;
                        }
                        await FillAsync();
                    }
                    catch (Exception ex) { ShowProblem(ex); }
                    finally { startOver.IsEnabled = true; }
                };

                // No camera, or one that cannot read the screen: the 8-letter code instead (R20, protocol §8.3).
                useCode.Click += async (_, _) =>
                {
                    HideQr();
                    hidden.Visibility = Visibility.Collapsed;
                    useCode.Visibility = Visibility.Collapsed;
                    var codeText = new TextBlock { FontSize = 34, FontFamily = new Microsoft.UI.Xaml.Media.FontFamily("Consolas"), IsTextSelectionEnabled = true, HorizontalAlignment = HorizontalAlignment.Center };
                    var codeRing = new ProgressRing { IsActive = true, Width = 28, Height = 28 };
                    var status = new TextBlock { TextWrapping = TextWrapping.Wrap };
                    var at = panel.Children.IndexOf(qrBox);
                    AutomationProperties.SetAutomationId(codeText, "PhonePairingCode");
                    panel.Children.Insert(at, new TextBlock { TextWrapping = TextWrapping.Wrap, Text = ownMode ? F("codeHintOwn") : F("codeHint") });
                    panel.Children.Insert(at + 1, codeRing);
                    panel.Children.Insert(at + 2, codeText);
                    panel.Children.Insert(at + 3, status);
                    try
                    {
                        // Read afresh: a phone removed since the dialog opened changed the key, and the new phone must get
                        // the new one. The bundle reads the dialog's inbox when it is sealed, so a removal meanwhile counts too.
                        inbox = await EnsureInboxAsync();
                        if (inbox.Own != null)
                        {
                            await PairOwnByCodeAsync(inbox, code => { codeRing.Visibility = Visibility.Collapsed; codeText.Text = PairingCode.Display(code); }, closing.Token);
                        }
                        else
                        {
                        var code = await RelayPairing.NewCodeAsync(relay, inbox.Id, inbox.Token, closing.Token)
                            ?? throw new RelayException(System.Net.HttpStatusCode.Conflict, "busy", null);
                        codeRing.Visibility = Visibility.Collapsed;
                        codeText.Text = PairingCode.Display(code);
                        await RelayPairing.RunPcAsync(relay, inbox.Id, inbox.Token, code, registration => QrPayload(inbox, registration), closing.Token);
                        }
                        codeText.Opacity = 0.4;
                        status.Text = F("codeDone");
                        Log.Debug("phone reading: a phone added by pairing code");
                        devices.Content = await DevicesPanelAsync(app, inbox, KeyChanged, closing.Token);
                    }
                    catch (OperationCanceledException) when (closing.IsCancellationRequested) { }
                    catch (Exception ex) when (ex is ProtocolRejectedException or RelayException { Code: "gone" })
                    {
                        // A failed check spends the code; a slot gone is the code's time up.
                        codeRing.Visibility = Visibility.Collapsed;
                        codeText.Opacity = 0.4;
                        status.Text = ex is RelayException ? F("codeExpired") : F("codeFailed");
                        Log.Debug($"phone reading: pairing code failed ({ex.Message})");
                    }
                    catch (Exception ex)
                    {
                        codeRing.Visibility = Visibility.Collapsed;
                        codeText.Opacity = 0.4;
                        Log.WriteLocal("PhoneReading", ex.ToString());
                        NoteRelayNotice(app, ex);
                        status.Text = Explain(ex);
                    }
                };

                // Scrolls within the window: with own storage (where the documents go, the passphrase, the QR code, Start
                // over, the phones) it was taller than a laptop's window and its lower part could not be reached (the
                // user, 2026-12-04).
                var scroller = new ScrollViewer { Content = panel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(0, 0, 14, 0) };
                scroller.Loaded += (_, _) => { if (scroller.XamlRoot != null) scroller.MaxHeight = Math.Max(280, scroller.XamlRoot.Size.Height - 220); };
                var dialog = AppContentDialog.Create(F("title"), scroller, F("close"), F("newCode"));
                dialogRef = dialog;
#if AUTOMATION_TEST_HOST
                openDialog = dialog;
#endif
                // Filled (and watched) once it is on the screen: a dialog waiting behind another one asks the relay nothing.
                var filled = false;
                dialog.Loaded += (_, _) => { if (filled) return; filled = true; _ = FillAsync(); };
                var shown = dialog.ShowAsync(app.XamlRoot);
                var result = await shown;
                timer.Stop();
                closing.Cancel();
                if (changeStorage)
                {
                    // Change…: the storage dialog (one dialog at a time), then this one again, on whatever was chosen.
                    await StorageDialogAsync(app);
                    continue;
                }
                if (result != ContentDialogResult.Primary) return;
            }
        }

        private static async Task<UIElement> DevicesPanelAsync(AppViewModel app, Inbox inbox, Action<Inbox> keyChanged, CancellationToken ct)
        {
            var panel = new StackPanel { Spacing = 6 };
            var phones = (await DevicesOf(inbox, ct)).Where(d => d.Kind == "phone" && !d.Revoked).ToList();
            panel.Children.Add(new TextBlock { Text = phones.Count == 0 ? F("noPhones") : string.Format(F("phones"), phones.Count), Opacity = 0.7 });
            var error = new TextBlock { TextWrapping = TextWrapping.Wrap, Visibility = Visibility.Collapsed };
            var buttons = new List<Button>();
            var done = new HashSet<Button>();
            foreach (var p in phones)
            {
                // The text takes what is left and wraps; the button keeps its own width at the right. In a horizontal
                // StackPanel a long translation pushed Remove out of the dialog (the user, 2026-12-02).
                var row = new Grid { ColumnSpacing = 8 };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                // Silent for a month: perhaps reset or uninstalled (a phone whose data was cleared tells nobody).
                var silentDays = DateTimeOffset.TryParse(p.Seen, out var seen) ? (int)(DateTimeOffset.UtcNow - seen).TotalDays : 0;
                // On own storage the phone's record has its name (sealed: only the inbox's devices read it), not when it was seen.
                var label = new TextBlock
                {
                    Text = inbox.Own != null
                        ? string.Format(F("ownPhone"), PhoneName(p.Device), Local(p.Added))
                        : string.Format(F("phone"), p.Device[..Math.Min(6, p.Device.Length)], Local(p.Seen)),
                    VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap,
                };
                AutomationProperties.SetAutomationId(label, "PhoneRow-" + p.Device);
                if (silentDays >= 30 && inbox.Own == null) label.Text += "\n" + string.Format(F("phoneSilent"), silentDays);
                row.Children.Add(label);
                var remove = new Button { Content = F("remove") };
                AutomationProperties.SetAutomationId(remove, "PhoneRemove-" + p.Device);
                buttons.Add(remove);
                remove.Click += async (_, _) =>
                {
                    // One removal at a time (each changes the key): every Remove waits until this one is done.
                    foreach (var b in buttons) b.IsEnabled = false;
                    error.Visibility = Visibility.Collapsed;
                    try
                    {
                        keyChanged(await RemovePhoneAsync(p.Device));
                        done.Add(remove);
                        row.Opacity = 0.4;
                    }
                    catch (Exception ex)
                    {
                        Log.WriteLocal("PhoneReading", ex.ToString());
                        NoteRelayNotice(app, ex);
                        error.Text = Explain(ex);
                        error.Visibility = Visibility.Visible;
                    }
                    finally
                    {
                        foreach (var b in buttons) b.IsEnabled = !done.Contains(b);
                    }
                };
                Grid.SetColumn(remove, 1);
                remove.VerticalAlignment = VerticalAlignment.Center;
                row.Children.Add(remove);
                panel.Children.Add(row);
            }
            panel.Children.Add(error);
            if (inbox.Own != null && phones.Count > 0)
                panel.Children.Add(new TextBlock { TextWrapping = TextWrapping.Wrap, Text = F("removeOwnHint"), Opacity = 0.7 });
            return panel;
        }

        /// <summary>
        /// A phone removed and a new content key (R21): its access is cut first (Revoke), then the new key goes to the
        /// devices left in a key update sealed with the old one, which the removed phone can no longer fetch. The new key
        /// is written down (as pending) before either, so a removal cut short is finished later, not forgotten.
        /// </summary>
        private static async Task<Inbox> RemovePhoneAsync(string device)
        {
            await inboxLock.WaitAsync();
            try
            {
                var inbox = await LoadInboxAsync();
                // Own storage: no key update (the removed phone keeps the credentials and would read it, protocol §6.3).
                if (inbox.Own != null) return await RemoveOwnPhoneAsync(inbox, device);
                var pending = new JsonObject
                {
                    ["key"] = System.Buffers.Text.Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(32)), ["kid"] = Ids.ToText(Ids.New()),
                    ["revoked"] = new JsonArray(device), ["object"] = Ids.ToText(Ids.New()),
                };
                WriteSecrets(inbox.Id, new Secrets(inbox.Token, inbox.Key, inbox.KeyId, pending));
                return await CompleteRotationAsync(inbox, pending);
            }
            finally { inboxLock.Release(); }
        }

        /// <summary>The pending key change carried out (with the lock held): the phones revoked (again: the relay takes a
        /// revoke twice), the key update uploaded under the id chosen at first (an earlier try that got there is "exists"),
        /// then the new key made the inbox's.</summary>
        private static async Task<Inbox> CompleteRotationAsync(Inbox inbox, JsonObject pending)
        {
            var relay = new RelayClient(http, new Uri(inbox.Url));
            var newKeyText = Str(pending["key"]);
            var newKeyId = Str(pending["kid"]);
            var objectId = Str(pending["object"]);
            var revoked = (pending["revoked"] as JsonArray)?.Select(Str).Where(d => d != null).ToList() ?? new List<string>();
            if (newKeyText == null || newKeyId == null || objectId == null)
            {
                Log.WriteLocal("PhoneReading", "a pending key change without its key: dropped");
                WriteSecrets(inbox.Id, new Secrets(inbox.Token, inbox.Key, inbox.KeyId, null));
                return inbox;
            }
            try
            {
                foreach (var device in revoked) await relay.Revoke(inbox.Id, inbox.Token, device);
                // Removed here: out of the phones this PC knows, so it is not taken for one that left by itself.
                try { UpdateState(inbox.Id, state => { if (state["phones"] is JsonArray known) state["phones"] = new JsonArray(known.Select(Str).Where(d => d != null && !revoked.Contains(d)).Select(d => (JsonNode)d).ToArray()); }); }
                catch (Exception ex) { Log.WriteLocal("PhoneReading", "known phones: " + ex.Message); }
            }
            catch (RelayException ex) when ((int)ex.Status is >= 400 and < 500 and not 408 and not 429)
            {
                // Refused for good: the phone keeps its access, so no key update may name it (it would read the new key).
                WriteSecrets(inbox.Id, new Secrets(inbox.Token, inbox.Key, inbox.KeyId, null));
                throw;
            }
            catch (Exception ex) { throw new RotationPendingException(ex); }
            var newKey = System.Buffers.Text.Base64Url.DecodeFromChars(newKeyText);
            var body = CanonicalJson.Serialize(new JsonObject
            {
                ["v"] = 1, ["new_key_id"] = newKeyId, ["new_key"] = newKeyText,
                ["revoked"] = new JsonArray(revoked.Select(d => (JsonNode)d).ToArray()), ["at"] = PackageWriter.Time(DateTimeOffset.Now),
            });
            var blob = ObjectCodec.Seal(ObjectType.KeyUpdate, Ids.FromText(inbox.Id), Ids.FromText(objectId), Ids.FromText(inbox.KeyId), inbox.Key, body);
            try { await relay.Upload(inbox.Id, inbox.Token, objectId, blob); }
            // An earlier try that got there, its answer lost on the way back.
            catch (RelayException ex) when (ex.Code == "exists") { }
            catch (Exception ex) { throw new RotationPendingException(ex); }
            WriteSecrets(inbox.Id, new Secrets(inbox.Token, newKey, newKeyId, null));
            // The state's key id is a copy only (the locker's goes with the key).
            try { UpdateState(inbox.Id, state => state["kid"] = newKeyId); }
            catch (Exception ex) { Log.WriteLocal("PhoneReading", "copying the key id to the state file: " + ex.Message); }
            Log.Debug($"phone reading: key changed after removing {string.Join(", ", revoked)}");
            return inbox with { KeyId = newKeyId, Key = newKey };
        }

        private static string Local(string iso) => DateTimeOffset.TryParse(iso, out var t) ? t.ToLocalTime().ToString("g") : iso;

        /// <summary>The Phone reading dialog, as File > Export > Phone reading… opens it (the E2E cases' hook).</summary>
        public static void OpenPairing(AppViewModel app) => RunAllowed(app, () => PairingDialogAsync(app));

        private static int watchers;

        /// <summary>The dialogs' watchers for a new phone running now: none once every dialog is closed, however it was
        /// (by its guide link too: 2026-12-02 one went on for hours). Read by the E2E cases.</summary>
        public static int Watchers => Volatile.Read(ref watchers);

        /// <summary>Every relay request says it is this PC app and its version ("pc/1.4.5.0").</summary>
        // "pc/1.4.5.0" from an edition, "typedown/1.4.5.0" from Typedown: the relay and the admin page tell them apart.
        static PhoneReading() => RelayClient.ClientTag = (Typedown.Automation.Brand.Name == "Typedown" ? "typedown/" : "pc/") + AppVersion(); // brand-ok

        private static string AppVersion()
        {
            try { var v = global::Windows.ApplicationModel.Package.Current.Id.Version; return $"{v.Major}.{v.Minor}.{v.Build}.{v.Revision}"; }
            catch (Exception) { return System.Reflection.Assembly.GetEntryAssembly()?.GetName().Version?.ToString() ?? "0"; }
        }

        /// <summary>The phone app's page: Google Play (being published, an internal test meanwhile) or the APK.</summary>
        internal const string AppPage = "https://typeleaf.uk/phone";

        /// <summary>"No phone app yet?": a small QR code of <see cref="AppPage"/> beside a line naming the app and a link
        /// opening the page here.</summary>
        private static UIElement GetAppRow()
        {
            var qr = new Image { Width = 84, Height = 84, VerticalAlignment = VerticalAlignment.Top };
            AutomationProperties.SetName(qr, AppPage);
            _ = SetAsync();
            async Task SetAsync()
            {
                try { qr.Source = await BitmapAsync(QrImage.Png(AppPage, 4)); }
                catch (Exception ex) { Log.WriteLocal("PhoneReading", "app page QR: " + ex.Message); }
            }
            var link = new HyperlinkButton { Content = "typeleaf.uk/phone", NavigateUri = new Uri(AppPage), Padding = new Thickness(0) };
            AutomationProperties.SetAutomationId(link, "PhoneAppPage");
            var text = new StackPanel { Spacing = 2, VerticalAlignment = VerticalAlignment.Center };
            text.Children.Add(new TextBlock { TextWrapping = TextWrapping.Wrap, Text = F("getApp"), Opacity = 0.8 });
            text.Children.Add(link);
            var row = new Grid { ColumnSpacing = 12 };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.Children.Add(qr);
            Grid.SetColumn(text, 1);
            row.Children.Add(text);
            return row;
        }

        private static async Task<BitmapImage> BitmapAsync(byte[] png)
        {
            var stream = new InMemoryRandomAccessStream();
            using (var writer = new DataWriter(stream))
            {
                writer.WriteBytes(png);
                await writer.StoreAsync();
                writer.DetachStream();
            }
            stream.Seek(0);
            var bitmap = new BitmapImage();
            await bitmap.SetSourceAsync(stream);
            return bitmap;
        }

        // ---------------------------------------------------------------------------------------------- sending

        // A send under way, in any window: a second (the menu and the status bar, another window) would upload again.
        private static int sending;

        // A document never saved: one id for as long as its tab is open, so sending it again replaces it on the phone
        // rather than adding another (its versions counted here too).
        private static readonly ConditionalWeakTable<object, JsonObject> untitled = new();

        /// <param name="rendered">Called once the document is rendered and read (the window is free again: a right-click
        /// send goes back to the reader's document).</param>
        private static async Task SendAsync(AppViewModel app, Func<Task> rendered = null)
        {
            if (Interlocked.CompareExchange(ref sending, 1, 0) != 0)
            {
                app.UIViewModel.ShowNotice(new Notice { Key = "phone-busy", AutomationId = "PhoneBusyNotice", Text = F("alreadySending"), Timeout = TimeSpan.FromSeconds(5) });
                return;
            }
            bool sent;
            try { sent = await SendOnceAsync(app, rendered); }
            finally { Volatile.Write(ref sending, 0); }
            if (sent) return;
            // No phone yet: the pairing first (the sending card would sit under it), then the send if a phone was added.
            app.UIViewModel.HideNotice("phone-sent");
            await PairingDialogAsync(app);
            var inbox = await EnsureInboxAsync();
            if ((await DevicesOf(inbox)).Any(d => d.Kind == "phone" && !d.Revoked))
                await SendAsync(app, rendered);
        }

        /// <summary>The document sealed and uploaded; false (nothing sent) when the inbox has no phone yet.</summary>
        private static async Task<bool> SendOnceAsync(AppViewModel app, Func<Task> rendered = null)
        {
            // The document this send is about, named now: by the time it is done the reader may be in another one.
            var where = app.FileViewModel?.FileName;
            // At once: rendering and the relay take a few seconds, and nothing else says the click was taken.
            app.UIViewModel.ShowNotice(new Notice { Key = "phone-sent", AutomationId = "PhoneSendingNotice", Text = F("sending"), Where = where }, popUp: true);

            var inbox = await EnsureInboxAsync();
            var relay = inbox.Own == null ? new RelayClient(http, new Uri(inbox.Url)) : null;
            // The phones are asked for separately only when this PC knows of none (the first send, or after the last
            // was removed): otherwise the upload's answer lists them (a request less per document, S2b).
            var knownPhones = WithStateLock(() => ReadState()?["phones"] as JsonArray)?.Count ?? 0;
            if (knownPhones == 0)
            {
                var devices = await DevicesOf(inbox);
                NotePhones(app, inbox, devices);
                if (!devices.Any(d => d.Kind == "phone" && !d.Revoked)) return false;
            }
            var editor = app.EditorViewModel;
            await editor.FlushContentAsync();
            var source = editor.Markdown ?? "";
            var xhtml = await editor.RenderXhtmlAsync(60000, diagramsAsPictures: false, mathAsTex: false, revisions: false)
                ?? throw new TimeoutException(F("renderTimeout"));
            var filePath = app.FileViewModel?.FilePath;

            // The document's id follows the file (R32), read from the state as it is now.
            var docKey = filePath?.ToLowerInvariant();
            var known = docKey != null
                ? WithStateLock(() => (ReadState()?["docs"] as JsonObject)?[docKey]?.DeepClone() as JsonObject)
                : untitled.GetValue((object)app.FileViewModel?.TabsViewModel?.ActiveTab ?? (object)app.FileViewModel ?? app,
                    _ => new JsonObject { ["doc"] = Ids.ToText(Ids.New()) });
            var doc = Str(known?["doc"]) ?? Ids.ToText(Ids.New());
            var previous = (int?)Number(known?["version"]);
            var version = (previous ?? 0) + 1;
            var previousSha = Str(known?["sha"]);
            if (rendered != null) await rendered();
            var fallbackTitle = filePath != null ? Path.GetFileNameWithoutExtension(filePath) : F("untitled");
            var machine = PcName;
            // Off the UI thread: reading the pictures, zipping and sealing take a while for a long document with many.
            var (blob, objectId, title, pictures, skipped) = await Task.Run(() =>
            {
                var (html, toc, resources, left) = Prepare(xhtml, filePath);
                var heading = toc.FirstOrDefault(t => t.Level == 1).Text ?? fallbackTitle;
                var (zip, _) = PackageWriter.Build(new PackageInput(doc, version, previous, previousSha, heading, filePath,
                    inbox.PcDevice, machine, DateTimeOffset.Now, toc, html, source, resources));
                var id = Ids.New();
                var sealedObject = ObjectCodec.Seal(ObjectType.Package, Ids.FromText(inbox.Id), id, Ids.FromText(inbox.KeyId), inbox.Key, zip);
                return (sealedObject, Ids.ToText(id), heading, resources.Count, left);
            });
            if (inbox.Own != null)
            {
                if (!await UploadOwnAsync(app, inbox, objectId, blob, Str(known?["object"]))) return false;
            }
            else if (await relay.Upload(inbox.Id, inbox.Token, objectId, blob) is var marker && RelayClient.Phones(marker) is { } phones)
            {
                NotePhones(app, inbox, phones.Select(d => new RelayDevice(d, "phone", "", "", false)));
                // Every phone gone since this PC last looked: nobody will read it - deleted, and the pairing offered.
                if (phones.Count == 0)
                {
                    try { await relay.DeleteObject(inbox.Id, inbox.Token, objectId); } catch (Exception ex) { Log.WriteLocal("PhoneReading", "delete unread: " + ex.Message); }
                    return false;
                }
            }
            else if (knownPhones > 0)
            {
                // An older relay (no phones in the answer): the separate look, as before.
                NotePhones(app, inbox, await relay.Devices(inbox.Id, inbox.Token));
            }
            var sha = Convert.ToHexStringLower(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(source)));
            if (docKey != null)
            {
                UpdateState(inbox.Id, state =>
                {
                    if (state["docs"] is not JsonObject docs) state["docs"] = docs = new JsonObject();
                    docs[docKey] = new JsonObject { ["doc"] = doc, ["version"] = version, ["sha"] = sha, ["object"] = objectId };
                });
            }
            else
            {
                known["version"] = version;
                known["sha"] = sha;
                known["object"] = objectId;
            }
            Log.Debug($"phone reading: sent {doc} v{version}, {blob.Length} bytes, {pictures} pictures, {skipped} left out");
            var text = string.Format(F("sent"), title, Math.Max(1, blob.Length / 1024));
            if (skipped > 0) text += "\n" + string.Format(F("skipped"), skipped);
            // A card in the notices, as an export's (it goes by itself and stays in the bell's list), not a dialog.
            app.UIViewModel.ShowNotice(new Notice
            {
                Key = "phone-sent",
                AutomationId = "PhoneSentNotice",
                Text = text,
                Timeout = TimeSpan.FromSeconds(10),
                InHistory = true,
                Where = where,
            });
            return true;
        }

        /// <summary>The rendered body as the package's HTML: local pictures put in the package (assets/), headings given an
        /// id where they lack one, the outline read off them (protocol §5).</summary>
        private static (string Html, List<(int Level, string Text, string Anchor)> Toc, List<PackageResource> Resources, int Skipped) Prepare(string xhtml, string documentPath)
        {
            // PreserveWhitespace: without it the parse drops whitespace-only text between elements - every space and line
            // break between a code block's highlighted tokens, and the space between two links or pictures.
            var root = XDocument.Parse(xhtml, LoadOptions.PreserveWhitespace).Root!;
            var resources = new List<PackageResource>();
            var byPath = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var skipped = 0;
            long total = 0;
            foreach (var img in root.Descendants().Where(e => e.Name.LocalName == "img").ToList())
            {
                var src = (string)img.Attribute("src");
                if (string.IsNullOrEmpty(src)) continue;
                try
                {
                    // A file: address, or one relative to the document's folder (images/a.png, ./b.jpg, c%20d.png) -
                    // the export leaves those as written. Web and data: pictures stay as they are.
                    string path;
                    if (src.StartsWith("file:", StringComparison.OrdinalIgnoreCase)) path = new Uri(src).LocalPath;
                    else if (Uri.TryCreate(src, UriKind.Absolute, out var absolute) && absolute.Scheme.Length > 1) continue;
                    else if (documentPath is { Length: > 0 } && Path.GetDirectoryName(documentPath) is { } folder)
                        path = Path.GetFullPath(Path.Combine(folder, Uri.UnescapeDataString(src.Split('#', '?')[0]).Replace('/', Path.DirectorySeparatorChar)));
                    else continue;
                    if (!byPath.TryGetValue(path, out var inPackage))
                    {
                        var info = new FileInfo(path);
                        // Past the budget a picture is left out (and counted), not the whole document refused by the relay.
                        if (!info.Exists || info.Length > MaxPictureBytes || total + info.Length > PictureBudget) { skipped++; img.SetAttributeValue("src", null); continue; }
                        var ext = info.Extension.ToLowerInvariant();
                        inPackage = $"assets/{resources.Count + 1}{ext}";
                        var bytes = File.ReadAllBytes(path);
                        total += bytes.Length;
                        resources.Add(new PackageResource(inPackage, bytes, Mime(ext)));
                        byPath[path] = inPackage;
                    }
                    img.SetAttributeValue("src", inPackage);
                }
                // A path the file system does not take (a colon in the middle, characters not allowed) is a bad path too.
                catch (Exception ex) when (ex is UriFormatException or IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
                {
                    skipped++;
                    img.SetAttributeValue("src", null);
                }
            }
            var toc = new List<(int, string, string)>();
            var n = 0;
            foreach (var h in root.Descendants().Where(e => e.Name.LocalName is "h1" or "h2" or "h3" or "h4" or "h5" or "h6"))
            {
                var id = (string)h.Attribute("id");
                if (string.IsNullOrEmpty(id)) { id = $"tl-h-{++n}"; h.SetAttributeValue("id", id); }
                var text = h.Value.Trim();
                if (text.Length > 0) toc.Add((h.Name.LocalName[1] - '0', text, id));
            }
            // js-sequence draws its SVG with a width and height but no viewBox: one shrunk to the phone's width is cut off.
            foreach (var svg in root.Descendants().Where(e => e.Name.LocalName == "svg" && e.Attribute("viewBox") == null))
            {
                if (double.TryParse((string)svg.Attribute("width"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var w)
                    && double.TryParse((string)svg.Attribute("height"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var h))
                    svg.SetAttributeValue("viewBox", FormattableString.Invariant($"0 0 {w} {h}"));
            }
            // Written as XML, an empty element comes out as <a id="x"/>, which the phone's HTML parser takes as an
            // opening tag (the rest of the page inside it): an end tag for every empty one that is not void.
            foreach (var e in root.DescendantsAndSelf().Where(e => e.IsEmpty && !VoidElements.Contains(e.Name.LocalName) && e.Name.NamespaceName != "http://www.w3.org/2000/svg").ToList())
                e.Value = string.Empty;
            var html = string.Concat(root.Nodes().Select(node => node.ToString(SaveOptions.DisableFormatting)));
            return (html, toc, resources, skipped);
        }

        private static string Mime(string ext) => ext switch
        {
            ".png" => "image/png", ".jpg" or ".jpeg" => "image/jpeg", ".gif" => "image/gif", ".webp" => "image/webp",
            ".svg" => "image/svg+xml", ".bmp" => "image/bmp", ".avif" => "image/avif", _ => "application/octet-stream",
        };
    }
}
#endif
