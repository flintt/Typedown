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
        // The relay: the app's one HTTP configuration; a request gives up after 30 s (an unreachable relay was waited for
        // 120 s), an upload after 30 s and a second per 50 kB (RelayUploadLimit).
        private static readonly HttpClient http = StorageHttp.Create(TimeSpan.FromSeconds(30));
        private static readonly HttpClient uploadHttp = StorageHttp.Create(System.Threading.Timeout.InfiniteTimeSpan);

        /// <param name="to">The phones it is for (X-Recipients, protocol §4.6); null or none: every phone.</param>
        /// <param name="ct">The reader stopped it (the queue of several documents): the upload is dropped.</param>
        private static async Task<JsonObject> UploadToRelayAsync(Inbox inbox, string objectId, byte[] blob, IReadOnlyList<string> to = null, CancellationToken ct = default)
        {
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
            limit.CancelAfter(RelayUploadLimit(blob.Length));
            try
            {
#if AUTOMATION_TEST_HOST
                await TestFaultAsync(inbox, limit.Token);
#endif
                var marker = await new RelayClient(uploadHttp, new Uri(inbox.Url)).Upload(inbox.Id, inbox.Token, objectId, blob, to, limit.Token);
                NoteLimits(inbox, RelayLimits.From(marker));
                // Counted for the day's allowance of a batch (the relay says its limits, not what is used).
                NoteUploadToday(inbox);
                return marker;
            }
            // A refusal of a limit says the limits too: kept for the next send (and said with them, Explain).
            catch (RelayException ex) when (RelayLimits.From(ex.Detail) is { } told)
            {
                NoteLimits(inbox, told);
                throw;
            }
            catch (OperationCanceledException ex) when (limit.IsCancellationRequested && !ct.IsCancellationRequested)
            {
                // Said as the relay not reached (Explain); how long it was given, in the log.
                throw new HttpRequestException($"the relay did not take the document in {(int)RelayUploadLimit(blob.Length).TotalSeconds} s", ex);
            }
        }

        /// <summary>How long an upload of this size may take (30 s, and a second per 50 kB: 9 MB about 3 minutes).</summary>
        internal static TimeSpan RelayUploadLimit(long bytes) => TimeSpan.FromSeconds(30 + bytes / 50_000.0);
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
        // With the relay's limits known the pictures are made smaller to fit (PhoneReading.Limits): read up to these.
        private const long MaxPictureBytesFitted = 40L * 1024 * 1024;
        private const long PictureBudgetFitted = 120L * 1024 * 1024;
        private static string StatePath => Path.Combine(Config.LocalAppDataFolder, "phone-reading.json");
        private static string F(string key) => (Locale.GetString(key, Locale.ResourceSource.PhoneResources) ?? key).Replace("{name}", Typedown.Automation.Brand.Name);

        /// <summary>"Send to phone", as the menus say it: the drop strip's words.</summary>
        internal static string SendCaption => F("send");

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
            // Several files chosen in the side bar: "Send n documents to phone…" (PhoneReading.Batch).
            EditionHooks.AddSelectionMenuItems(SelectionMenuItems);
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
            // With a name: its device record uploaded too, as a phone of the second revision does (PR46); without, none (an
            // older phone).
            else if (name == "phone.addTestPhone") _ = TestPhone(null, value);
            // A test phone's record uploaded (JSON {"device","name"}): a phone renamed, or one that writes it late (PR46).
            else if (name == "phone.testRecord") _ = TestRun(() => TestRecordAsync(value));
            // A test phone joins by the relay QR code shown (JSON {"device", "name"}; the device one removed before: PR54).
            else if (name == "phone.joinShown") _ = TestRun(() => JoinShownAsync(value));
            // A registration code redeemed by a new test device (JSON {"code","kind"}; the code shown last, a phone): its
            // status and device id, JSON, in phone.testPhone (PR57).
            else if (name == "phone.redeemCode") _ = TestRun(() => RedeemCodeAsync(value));
            // A device joins as a PC, by a code asked for a PC: its id in phone.testPhone (PR57).
            else if (name == "phone.joinAsPc") _ = TestRun(JoinAsPcAsync);
            // Someone without the code writes into the slot of the pairing code shown (JSON {"code"}): "written" (PR58).
            else if (name == "phone.spoilCode") _ = TestRun(() => SpoilCodeAsync(value));
            // A test phone pairs by the pairing code shown (JSON {"code","name"}): its device id (PR58).
            else if (name == "phone.joinByCode") _ = TestRun(() => JoinByCodeAsync(value));
            // What the relay answers a test phone listing an inbox, by status (JSON {"url","inbox","device"}; PR55).
            else if (name == "phone.statusIn") _ = TestRun(() => StatusInAsync(value));
            // Start over as the dialog's (own storage) or the problem's offer (the relay) does it: "started" once done (PR55).
            else if (name == "phone.startOver") _ = TestRun(async () => { await StartOverAsync(); return "started"; });
            // The objects the relay lists to a test phone (its own token): their ids, JSON, in phone.testPhone (PR47).
            else if (name == "phone.visibleTo") _ = TestRun(() => VisibleToAsync(value));
            // A test phone revoked on the relay behind this PC's back (as when another PC removed it): the state still
            // lists it, so a send chosen for it meets 409 unknown_recipients (PR48).
            else if (name == "phone.revokeBehind") _ = TestRun(async () => { var inbox = await EnsureInboxAsync(); await new RelayClient(http, new Uri(inbox.Url)).Revoke(inbox.Id, inbox.Token, value); return "revoked"; });
            // Own storage's QR code in its smaller form ("on") or the JSON one ("off"), as the dialog's switch keeps it (PR49).
            else if (name == "phone.qrCompact") { if (window.SettingsViewModel is { } settings) settings.PhoneQrCompact = value == "on"; }
            // Send to chosen phones… as File > Export opens it (PR47-PR49).
            else if (name == "phone.pick") OnWindow(app => RunAllowed(app, () => SendToChosenAsync(app)));
            // New inboxes on this relay (the staging relay for the second revision's cases); "" for the build's own.
            else if (name == "phone.relay") testRelay = string.IsNullOrEmpty(value) ? null : new Uri(value);
            // The test phone removed again as the dialog's Remove does (PR28 leaves the inbox as it found it).
            else if (name == "phone.removeTestPhone") _ = TestPhone(value);
            // Own storage set as the dialog's Save and use does, from JSON (PR31: S3 without typing it all), the folder
            // taken over if another inbox is there; "reset" in phone.testPhone once done.
            else if (name == "phone.storage") _ = TestStorage(value);
            // The secret of the storage dialog open now (its password boxes take no automation value): "secret" or "phone".
            else if (name == "phone.storageSecret") OnWindow(_ => SetStorageSecret(value));
            // Every call into Windows' credential locker hangs ("on") until "off", as on hp, 2026-12-04 (PR41, PR42).
            else if (name == "locker.hang") CredentialLocker.TestHang = value == "on";
            // The inboxes' secrets in the secrets' file forgotten, so the next use reads the locker, as the first one after
            // the update from 1.4.5 does (PR40).
            // The state file gone (a lost or damaged one), the secrets kept: the next use rebuilds it from them (PR44).
            else if (name == "phone.forgetState") { try { File.Delete(StatePath); } catch (IOException) { } }
            else if (name == "phone.forgetStore") { foreach (var n in SecretStore.Default.Names(VaultResource)) SecretStore.Default.Remove(VaultResource, n); }
            // Keeping a connection's secret takes this many ms (a store slower than Save's limit, PR41); "0" for none.
            else if (name == "cloud.secretDelay") Typedown.Core.Services.StorageConnectionStore.TestSecretDelay = TimeSpan.FromMilliseconds(double.Parse(value, System.Globalization.CultureInfo.InvariantCulture));
            // A connection as an earlier version left it: its secret in the credential locker only, not here (PR42), from
            // JSON {name, url, user}; its id in phone.testPhone.
            else if (name == "cloud.addWithoutSecret")
            {
                var o = JsonNode.Parse(value) as JsonObject;
                testPhone = Typedown.Core.Services.StorageConnectionStore.Save(null, Str(o?["name"]) ?? "", new StorageConnection { Kind = StorageKind.WebDav, Url = Str(o?["url"]) ?? "", User = Str(o?["user"]) ?? "", Secret = "" });
            }
            // The relay taken to have said these limits (its "limits" object as JSON; "" for its own): small ones (PR45).
            else if (name == "phone.limits") SetTestLimits(value);
            // The object last sent, downloaded and opened as the test phone (PR45): its summary in phone.testPhone.
            else if (name == "phone.fetchSent") _ = FetchSentForTests(value);
            // These paths (a JSON array) offered for the phone as a drop on the "Send to phone" strip offers them (DS cases
            // whose point is not the drag itself).
            else if (name == "phone.batchOffer") OnWindow(app => TestOffer(app, value));
            // What the next uploads meet instead of the relay or the storage (PhoneReading.Batch, TestFaultAsync): slow:ms,
            // offline, offline-once, perday, burst:seconds, quota-once, each from the n-th upload with @n; "" for none.
            else if (name == "phone.fault") SetTestFault(value);
            // What the batch card takes the relay to hold and to have counted today (JSON {"today","stored"}); "" for its own.
            else if (name == "phone.usage") SetTestUsage(value);
            // How a batch's documents are rendered: "" (the page off screen, the window's page when it cannot), "page", "none".
            else if (name == "phone.render") { testRender = value ?? ""; if (testRender == "new") { testRender = ""; OnWindow(_ => OffscreenRenderer.CloseShared()); } }
            // The ids of the objects the relay lists to this PC (its own token), JSON, in phone.testPhone (DS12: after a
            // restart no test phone's token is left to look with).
            else if (name == "phone.objects") _ = TestRun(async () => { var inbox = await EnsureInboxAsync(); return new JsonArray((await new RelayClient(http, new Uri(inbox.Url)).Objects(inbox.Id, inbox.Token)).Select(o => (JsonNode)Str(o["id"])).ToArray()).ToJsonString(); });
            // The record of what the drop areas showed forgotten (phone.dropTrace reads it; the DS cases' drags).
            else if (name == "phone.dropTrace") SendDropZones.ClearTrace();
            // The queue of a batch stopped as the status bar's cancel stops it.
            else if (name == "phone.batchCancel") OnWindow(_ => CancelBatch());
            // The Phone reading dialog (or the storage dialog) closed as its Close button does: a dialog's button found by
            // its text was a tab's close button too (PR31, job 856).
            else if (name == "phone.closeDialog") OnWindow(_ => { if (Typedown.Core.Pages.SettingPages.CloudStorageEditor.OpenDialog is { } editor) editor.Close(); else openDialog?.Close(); });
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
            // The one-time code of the relay QR code drawn last (PR54 waits for a new one before joining by it).
            name == "phone.relayCode" ? Str(lastRelayQr?["code"]) ?? "" :
            // What the storage dialog said last, as a kind: connected, Unauthorized, NotFound, confirm, ...
            name == "phone.storageResult" ? (Typedown.Core.Pages.SettingPages.CloudStorageEditor.OpenDialog != null ? Typedown.Core.Pages.SettingPages.CloudStorageEditor.LastResult : lastStorageResult) ?? "" :
            // The inbox: its id and where ("relay" or the storage's description), for the cases to check against the server.
            name == "phone.inbox" ? InboxForTests() :
            // What the Phone reading dialog shows: idle, passphrase, qr, hidden, code; "" with none open.
            name == "phone.mode" ? dialogMode :
            // The object last sent (PR47).
            name == "phone.lastSent" ? lastSentObject ?? "" :
            // The phones' records as the state keeps them (PR46).
            name == "phone.records" ? ReadStateQuietly()?["records"]?.ToJsonString() ?? "" :
            // How many requests this process has sent a relay so far (a test's count: none while Send to phone is off).
            name == "phone.relayRequests" ? RelayClient.Requests.ToString(System.Globalization.CultureInfo.InvariantCulture) :
            // The batch card as it shows now, the queue, the last run's results and how its documents were rendered, JSON (DS cases).
            name == "phone.batch" ? BatchForTests() :
            // What the drop areas showed since the record was cleared - shown, hidden, which one lit, each with when and
            // where the pointer was - with the editing area's place on screen and the colours they are drawn in, JSON.
            name == "phone.dropTrace" ? (Typedown.Windows.MainWindow.AllWindows.FirstOrDefault(w => w.AppViewModel == window) is { } traced ? SendDropZones.For(traced).TraceJson() : "") :
            null;

        private static async Task TestRun(Func<Task<string>> action)
        {
            testPhone = null;
            try { testPhone = await action(); }
            catch (Exception ex) { testPhone = "error: " + ex.Message; }
        }

        private static async Task TestPhone(string device, string phoneName = null)
        {
            testPhone = null;
            try
            {
                if (device == "reset") { await ResetForTestsAsync(); testPhone = "reset"; }
                else if (device == null) testPhone = await AddTestPhoneAsync(phoneName);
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
                // Where documents go, with the saved cloud storage to choose from (or Settings > Cloud storage to add one).
                await WhereDialogAsync(app);
                if (WhereLeftForSettings) { WhereLeftForSettings = false; return false; }
                return OwnStorageState();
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
            // To some of the phones only (protocol §4.6): offered while this PC knows two at least - looked at each time
            // the menu opens (it is built once).
            var chosen = new MenuFlyoutItem { Text = F("sendChosen"), Visibility = ChoiceOffered() ? Visibility.Visible : Visibility.Collapsed };
            AutomationProperties.SetAutomationId(chosen, "SendToChosenPhones");
            chosen.Loaded += (_, _) => chosen.Visibility = ChoiceOffered() ? Visibility.Visible : Visibility.Collapsed;
            chosen.Click += (_, _) => RunAllowed(app, () => SendToChosenAsync(app));
            var pair = new MenuFlyoutItem { Text = F("pairing") };
            AutomationProperties.SetAutomationId(pair, "PhoneReading");
            pair.Click += (_, _) => RunAllowed(app, () => PairingDialogAsync(app));
            return new MenuFlyoutItemBase[] { new MenuFlyoutSeparator(), send, chosen, pair };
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
            if (!ChoiceOffered()) return new MenuFlyoutItemBase[] { send };
            var chosen = new MenuFlyoutItem { Text = F("sendChosen") };
            AutomationProperties.SetAutomationId(chosen, target.Tab != null ? "TabSendToChosenPhonesItem" : "TreeSendToChosenPhonesItem");
            chosen.Click += (_, _) => RunAllowed(app, async () =>
            {
                var what = target.Tab != null && app.TabsViewModel?.ActiveTab == target.Tab ? app.FileViewModel?.FileName : null;
                what ??= target.FilePath is { Length: > 0 } path ? Path.GetFileName(path) : F("untitled");
                if (await PickPhonesAsync(app, what) is { } to) await SendDocumentAsync(app, target, to);
            });
            return new MenuFlyoutItemBase[] { send, chosen };
        }

        private static async Task SendDocumentAsync(AppViewModel app, EditionHooks.DocumentMenuTarget target, List<string> to = null)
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
            try { await SendAsync(app, Restore, to); }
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
            // The queue of several documents (PhoneReading.Batch): "Sending 2/5" and a cancel beside the icon while it runs.
            var progress = new TextBlock { FontSize = 12, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(2, 0, 2, 0) };
            AutomationProperties.SetAutomationId(progress, "PhoneBatchStatus");
            var cancel = new Button
            {
                Content = new FontIcon { Glyph = "\uE711", FontSize = 10 },
                Padding = new Thickness(6, 2, 6, 2), BorderThickness = new Thickness(0), VerticalAlignment = VerticalAlignment.Stretch,
                Background = new Microsoft.UI.Xaml.Media.SolidColorBrush(Microsoft.UI.Colors.Transparent),
            };
            AutomationProperties.SetAutomationId(cancel, "PhoneBatchCancel");
            AutomationProperties.SetName(cancel, F("batchCancel"));
            ToolTipService.SetToolTip(cancel, F("batchCancel"));
            cancel.Click += (_, _) => CancelBatch();
            var running = new StackPanel { Orientation = Orientation.Horizontal, Visibility = Visibility.Collapsed, Children = { progress, cancel } };
            var panel = new StackPanel { Orientation = Orientation.Horizontal, Children = { button, running } };
            void ShowQueue()
            {
                var text = BatchStatusText();
                running.Visibility = text == null ? Visibility.Collapsed : Visibility.Visible;
                progress.Text = text ?? "";
                cancel.IsEnabled = !queue.Stopping;
            }
            void QueueChanged() => panel.DispatcherQueue?.TryEnqueue(ShowQueue);
            panel.Loaded += (_, _) => { BatchChanged -= QueueChanged; BatchChanged += QueueChanged; ShowQueue(); };
            panel.Unloaded += (_, _) => BatchChanged -= QueueChanged;
            // Shown while Settings > Export > Send to phone is on.
            void Follow() => panel.Visibility = Enabled(app) ? Visibility.Visible : Visibility.Collapsed;
            Follow();
            if (app.SettingsViewModel is { } settings)
                settings.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(settings.SendToPhone)) Follow(); };
            return new StatusBarItem
            {
                Id = "sendToPhone",
                Name = F("send"),
                Element = panel,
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
        /// language's own two letters, else English (GuidePages, as the guide itself is picked).</summary>
        internal static string PhonePage(string language, Func<string, bool> exists) => GuidePages.For("user-guide.phone", language, exists);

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
                    if (ex is StorageGoneException)
                    {
                        // Where documents go chosen again: another storage, or the relay.
                        var dialog = AppContentDialog.Create(F("title"), Explain(ex), F("close"), F("change"));
                        if (await dialog.ShowAsync(app.XamlRoot) == ContentDialogResult.Primary)
                            RunAllowed(app, () => PairingDialogAsync(app, chooseWhere: true));
                    }
                    else if (NeedsStartOver(ex))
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
            SecretsUnavailableException => F("phoneSecretsNoAnswer"),
            StorageSecretMissingException => F("phoneStorageNeedsSecret"),
            StorageGoneException g => string.Format(F("phoneStorageGone"), g.Name is { Length: > 0 } n ? "“" + n + "”" : F("phoneStorageRemoved")),
            InboxReplacedException => F("storageReplaced"),
            StorageException se => ExplainStorage(se),
            PhoneNotJoinedException => F("notJoined"),
            DocumentTooLargeException d => TooLargeText(d.Bytes, d.Limits),
            // With the relay's limits in it: said with its numbers (per document, per day, its space).
            RelayException r when LimitRefusal(r) is { } said => said,
            RelayException { Code: "file_too_large" } r => string.Format(F("tooLarge"), Number(r.Detail?["limit"]) / 1024 / 1024),
            RelayException { Code: "quota_exceeded" } => F("quota"),
            RelayException { Code: "service_full" } => F("serviceFull"),
            // A number of seconds for a burst; "tomorrow" for the day's uploads.
            RelayException { Code: "rate_limited" } r => Number(r.Detail?["retry_after"]) is long seconds
                ? string.Format(F("rateLimitedWait"), Math.Max(1, (seconds + 59) / 60))
                : Str(r.Detail?["retry_after"]) != null ? F("rateLimited") : F("rateLimitedLater"),
            RelayException { Code: "unauthorized" or "revoked" or "no_inbox" } => F("unauthorized"),
            RelayException { Code: "too_many_devices" } => F("tooManyPhones"),
            // Chosen phones (protocol §4.6): the relay did not take the choice; none of them is left; no choice here.
            RecipientsNotTakenException => F("recipientsIgnored"),
            ChosenPhonesGoneException g => string.Format(F("recipientsGone"), string.Join(", ", g.Names)),
            ChoiceUnavailableException u => u.Said,
            RelayException { Code: "gone" } => F("codeExpired"),
            RelayException { Code: "exists" } => F("exists"),
            RelayException { Code: "upgrade_required" } => F("upgrade"),
            RelayException { Code: "maintenance" } r => F("maintenance") + (Str(r.Detail?["message"]) is { Length: > 0 } m ? " " + m : ""),
            RelayException { Code: "blocked" } => F("blocked"),
            RelayException { Code: "busy" } => F("busy"),
            RelayException { Code: "unavailable" or RelayException.Unexpected } => F("unavailable"),
            RelayException r when r.Code.StartsWith("http_5", StringComparison.Ordinal) => F("unavailable"),
            // A code this PC does not know: the relay's problem, said plainly (the code is in the log).
            RelayException r => Logged(r, F("unavailable")),
            // Reached, and cut off part way (a slow line, a proxy that gave up): how far it got, and try again - not "can't
            // connect" (2026-12-05, 1.4.5.10 on a test PC through a PAC proxy).
            UploadInterruptedException u => Logged(u, Typedown.Core.Pages.SettingPages.CloudStorageEditor.Interrupted(u.Sent, u.Total)),
            HttpRequestException or OperationCanceledException or IOException => Logged(ex, F("unreachable")),
            // Ours, already in the reader's words (the page did not render in time).
            TimeoutException t => t.Message,
            // Anything else in plain words, never an exception's own text (the user, 2026-12-04); the details in the log.
            _ => Logged(ex, F("somethingWrong")),
        };

        private static string Logged(Exception ex, string said)
        {
            Log.Debug($"phone reading: said to the reader for {ex.GetType().Name}: {(ex is RelayException r ? r.Code + " " : "")}{ex.Message}");
            return said;
        }

        /// <summary>The inbox is lost to this PC (its secrets, or its registration on the relay): only a new one helps.</summary>
        private static bool NeedsStartOver(Exception ex) =>
            (ex is RotationPendingException ? ex.InnerException : ex) is InboxLostException or SecretsUnavailableException or InboxReplacedException or RelayException { Code: "unauthorized" or "revoked" or "no_inbox" };

        private static string Str(JsonNode node) => node is JsonValue v && v.TryGetValue<string>(out var s) ? s : null;

        private static long? Number(JsonNode node) => node is JsonValue v && v.TryGetValue<long>(out var n) ? n : null;

        /// <summary>
        /// The phones this PC saw last time (the state's "phones") against those on the relay now: one gone that this PC
        /// did not remove was removed on the phone (it tells the relay since 0.9.0), so the PC says so once, in the
        /// notices. A phone whose data was cleared tells nobody: the device list shows how long it has been silent.
        /// </summary>
        private static async Task NotePhones(AppViewModel app, Inbox inbox, IEnumerable<RelayDevice> devices)
        {
            var list = devices.ToList();
            var now = ActivePhones(list);
            // The phones known before, from the state in memory (a window's thread waits on no file and no lock); the new
            // list written on the thread pool.
            var state = ReadStateQuietly();
            if (state == null || Str(state["inbox"]) != inbox.Id) return;
            var gone = (state["phones"] as JsonArray)?.Select(Str).Where(d => d != null && !now.Contains(d)).ToList();
            // Said by their names, taken before their records' entries go with them.
            var names = gone is { Count: > 0 } ? NamesOf(gone) : null;
            // Other PCs in the inbox (audit M1), from a whole list of the relay's only (a send's answer names the phones
            // alone). No app joins as a PC, so one not there at the last look is one this PC did not add: said once.
            var others = inbox.Own == null && InboxDevices.IsWhole(list, inbox.PcDevice) ? InboxDevices.OtherPcs(list, inbox.PcDevice) : null;
            var newOthers = others?.Where(d => (state["otherPcs"] as JsonArray)?.Any(k => Str(k) == d) != true).ToList();
            await UpdateStateAsync(inbox.Id, s =>
            {
                s["phones"] = new JsonArray(now.Select(d => (JsonNode)d).ToArray());
                if (s["records"] is JsonObject records)
                    foreach (var old in records.Select(p => p.Key).Where(d => !now.Contains(d)).ToList()) records.Remove(old);
                if (others != null) s["otherPcs"] = new JsonArray(others.Select(d => (JsonNode)d).ToArray());
            }, "known phones");
            if (newOthers is { Count: > 0 })
            {
                app?.UIViewModel?.ShowNotice(new Notice { Key = "other-pc", AutomationId = "OtherPcNotice", Text = string.Format(F("otherPcJoined"), string.Join(", ", newOthers.Select(OtherPcName))), Timeout = TimeSpan.FromSeconds(30), InHistory = true });
                Log.Debug($"phone reading: {newOthers.Count} unknown computer(s) in the inbox: {string.Join(", ", newOthers)}");
            }
            if (gone is not { Count: > 0 }) return;
            app.UIViewModel.ShowNotice(new Notice { Key = "phone-gone", AutomationId = "PhoneGoneNotice", Text = string.Format(F("phoneGoneNamed"), names), Timeout = TimeSpan.FromSeconds(12), InHistory = true });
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

        /// <summary>The inbox's secrets are still where an earlier version kept them, Windows' credential locker, and it
        /// does not answer (2026-12-04, hp: its calls never came back): said so, with Start over as the way out if it stays.</summary>
        private sealed class SecretsUnavailableException(Exception inner) : Exception("the credential locker did not answer: " + inner.Message, inner);

        /// <summary>The cloud storage connection Phone reading sent through was removed (Settings > Cloud storage): said by
        /// its name when the state kept it, with Change… as the way on (a test PC's check of 1.4.5.9: "settings lost or
        /// cannot be read" and an empty "Sends through your storage:" line).</summary>
        private sealed class StorageGoneException(string name) : Exception($"the storage connection {(name ?? "(no name kept)")} was removed")
        {
            public string Name { get; } = name;
        }

        /// <summary>The own storage's connection has no password here (left in the credential locker, which did not give it back).</summary>
        private sealed class StorageSecretMissingException(string connection) : Exception($"the storage connection {connection} has no secret here");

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


        private static string StateMutexName =>
            @"Local\phone-reading-" + Convert.ToHexString(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(StatePath.ToLowerInvariant())))[..16];

        private static bool OnWindowThread => Microsoft.UI.Dispatching.DispatcherQueue.GetForCurrentThread() != null;

        // The state file is shared by every window and every running copy: each change is read, made and written under
        // one named mutex, so none writes back a copy read minutes ago over another's change. Taken on the thread pool
        // only (UpdateStateAsync, the inbox's own work), and there 3 s at most: a copy of the app hung while holding it
        // once kept the File menu from opening (2026-12-04, hp). A window's thread never waits for it: one that gets here
        // (a bug, said in the log) goes on at once without it.
        private static T WithStateLock<T>(Func<T> action)
        {
            using var mutex = new Mutex(false, StateMutexName);
            var owned = false;
            try
            {
                var onUi = OnWindowThread;
                if (onUi) Log.Debug("phone reading: the state file's lock asked for on a window's thread - not waited for");
                var wait = onUi ? TimeSpan.Zero : StateLockWait;
                try { owned = mutex.WaitOne(wait); } // ui-wait-ok: off the window's thread (3 s at most); on one it does not wait (0)
                catch (AbandonedMutexException) { owned = true; }
                if (!owned) Log.WriteLocal("PhoneReading", $"state file: not locked after {wait.TotalSeconds} s{(onUi ? " (a window's thread)" : "")}, going on without the lock");
                return action();
            }
            finally
            {
                if (owned) mutex.ReleaseMutex();
            }
        }

        private static readonly TimeSpan StateLockWait = TimeSpan.FromSeconds(3);
        // How long a window waits for a change of the state file to be written before it goes on (the change is in memory
        // already, and the write goes on by itself): the lock's 3 s, a slow disk's few more.
        private static readonly TimeSpan StateWriteLimit = TimeSpan.FromSeconds(8);

        // The state as this process last read or wrote it, with its own changes not written yet: what a window reads (the
        // menus, the status bar, the dialog), so nothing on a window's thread reads the file once it has been read (at the
        // start, off the window's thread: MoveSecretsFromLocker) and nothing there sees a change go missing while its
        // write is under way. Read again from the file on the thread pool (the inbox's own work), where another copy of the
        // app's change is taken up.
        private static readonly object memGate = new();
        private static JsonObject memState;
        private static bool memLoaded;
        // Changes made in memory whose write is not done: until then the memory is newer than the file.
        private static int pendingWrites;

        private static void Remember(JsonObject state)
        {
            lock (memGate) { memState = state?.DeepClone() as JsonObject; memLoaded = true; }
        }

        /// <summary>
        /// The state without the lock: on a window's thread the one in memory (the file only when none has been read yet);
        /// elsewhere the file, which is only ever replaced whole (written beside and moved over), so a read never sees half
        /// of one - unless a change of this process's is still being written, when memory is newer. A copy: the caller may
        /// change it. What only reads it - the menus, the status bar, a dialog's first look - waits on nothing (2026-12-04,
        /// hp: "Application Hang" with the File menu opening).
        /// </summary>
        private static JsonObject ReadStateQuietly()
        {
            lock (memGate)
            {
                if (memLoaded && (OnWindowThread || Volatile.Read(ref pendingWrites) > 0)) return memState?.DeepClone() as JsonObject;
            }
            JsonObject state;
            try { state = File.Exists(StatePath) ? JsonNode.Parse(File.ReadAllText(StatePath)) as JsonObject : null; }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Text.Json.JsonException) { return null; }
            if (Volatile.Read(ref pendingWrites) == 0) Remember(state);
            return state;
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
        // A whole new state (an inbox opened, rebuilt) is what memory holds from now; a change's write only while no other
        // change waits to be written (memory has that one's already).
        private static void WriteState(JsonObject state, bool change = false)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(StatePath)!);
            var temp = StatePath + ".tmp";
            File.WriteAllText(temp, state.ToJsonString());
            File.Move(temp, StatePath, overwrite: true);
            if (!change || Volatile.Read(ref pendingWrites) <= 1) Remember(state);
        }

        /// <summary>The state as it is on disk now, changed and written back, and the one in memory changed too; nothing
        /// when it no longer names this inbox (started over meanwhile). Off the window's thread (the lock); from a window,
        /// <see cref="UpdateStateAsync"/>.</summary>
        private static void UpdateState(string inbox, Action<JsonObject> change, bool inMemoryDone = false)
        {
            if (!inMemoryDone) ChangeInMemory(inbox, change, "a change");
            WithStateLock(() =>
            {
                var state = ReadState();
                if (state == null || Str(state["inbox"]) != inbox) return false;
                change(state);
                WriteState(state, change: true);
                return true;
            });
        }

        private static void ChangeInMemory(string inbox, Action<JsonObject> change, string what)
        {
            lock (memGate)
            {
                if (memState == null || Str(memState["inbox"]) != inbox) return;
                try { change(memState); }
                catch (Exception ex) { Log.WriteLocal("PhoneReading", $"{what} (in memory): {ex.Message}"); }
            }
        }

        /// <summary>
        /// A change of the state from a window (after a relay request, a rename): made in memory at once - what the window
        /// shows next reads it - and written on the thread pool under the lock; the window waits for the write
        /// <see cref="StateWriteLimit"/> at most (it goes on by itself after that) and never for the lock. The change is
        /// made twice (memory, then the file as it is then), so it sets values rather than adding to them. A failed write
        /// is logged, never thrown: the state is a cache of what the relay and the secrets say.
        /// </summary>
        private static async Task UpdateStateAsync(string inbox, Action<JsonObject> change, string what)
        {
            ChangeInMemory(inbox, change, what);
            Interlocked.Increment(ref pendingWrites);
            var write = Task.Run(() =>
            {
                try { UpdateState(inbox, change, inMemoryDone: true); }
                catch (Exception ex) { Log.WriteLocal("PhoneReading", $"{what}: {ex.Message}"); }
                finally { Interlocked.Decrement(ref pendingWrites); }
            });
            try { await write.WaitAsync(StateWriteLimit); }
            catch (TimeoutException) { Log.WriteLocal("PhoneReading", $"{what}: the state file not written in {StateWriteLimit.TotalSeconds} s, going on (written later)"); }
        }

        // The secrets: sealed for the Windows user in the app's secrets' file (SecretStore), never in the state file -
        // Windows' credential locker until 1.4.5.8, whose calls never came back on one PC (2026-12-04, hp). Null when there
        // are none; an entry an earlier version left in the locker is moved over when the locker answers in a few seconds,
        // and SecretsUnavailableException says it did not. Called off the window's thread.
        private static Secrets ReadSecrets(string inbox)
        {
            string json;
            try { json = SecretStore.Default.Get(VaultResource, inbox); }
            catch (SecretStore.UnreadableException ex) { throw new InvalidDataException("the inbox's secrets cannot be opened", ex); }
            if (json != null) return ParseSecrets(json);
            // Before the names were apart: this install's own inbox (its state names it) under the old name, taken over
            // (copied: another install may still read it there until it updates).
            json = LockerRead(VaultResource, inbox) ?? LockerRead(LegacyVaultResource, inbox);
            if (json == null) return null;
            var taken = ParseSecrets(json);
            WriteSecrets(inbox, taken);
            Log.Debug($"phone reading: inbox {inbox}'s secrets moved from the credential locker");
            return taken;
        }

        private static string LockerRead(string resource, string inbox)
        {
            try { return CredentialLocker.ReadAsync(resource, inbox).GetAwaiter().GetResult(); } // ui-wait-ok: off the window's thread, a few seconds at most (CredentialLocker.Limit)
            catch (CredentialLocker.NoAnswerException ex) { throw new SecretsUnavailableException(ex); }
        }

        /// <summary>The inbox's secrets an earlier version kept in the credential locker, moved to the secrets' file (in the
        /// background at the start; the first use does it too). A locker that does not answer is only logged.</summary>
        internal static void MoveSecretsFromLocker()
        {
            try
            {
                if (Str(ReadStateQuietly()?["inbox"]) is not { } inbox || SecretStore.Default.Has(VaultResource, inbox)) return;
                Log.Debug("phone reading: the inbox's secrets " + (ReadSecrets(inbox) != null ? "moved from the credential locker" : "are in neither place"));
            }
            catch (Exception ex) { Log.WriteLocal("PhoneReading", "moving the secrets from the credential locker: " + ex.Message); }
        }

        private static Secrets ParseSecrets(string json)
        {
            var o = JsonNode.Parse(json) as JsonObject ?? throw new InvalidDataException("the secrets' entry is not a JSON object");
            var own = o["own"]?.DeepClone() as JsonObject;
            var token = Str(o["token"]) ?? (own != null ? "" : throw new InvalidDataException("the secrets' entry has no token"));
            var key = Str(o["key"]) ?? throw new InvalidDataException("the secrets' entry has no key");
            return new Secrets(token, System.Buffers.Text.Base64Url.DecodeFromChars(key), Str(o["kid"]), o["pending"]?.DeepClone() as JsonObject, own);
        }

        // Put replaces the entry of the same resource and name: no Remove first, which left no secrets at all when the
        // write then failed.
        private static void WriteSecrets(string inbox, Secrets s)
        {
            var o = new JsonObject { ["token"] = s.Token, ["key"] = System.Buffers.Text.Base64Url.EncodeToString(s.Key), ["kid"] = s.KeyId };
            if (s.Pending != null) o["pending"] = s.Pending.DeepClone();
            if (s.Own != null) o["own"] = s.Own.DeepClone();
            SecretStore.Default.Put(VaultResource, inbox, o.ToJsonString());
        }

        /// <summary>Every inbox with secrets here (an earlier version's in the credential locker moved over when there are
        /// none here; a locker that does not answer throws SecretsUnavailableException).</summary>
        private static IReadOnlyList<(string Inbox, string Json)> AllSecrets()
        {
            var names = SecretStore.Default.Names(VaultResource);
            if (names.Count > 0) return names.Select(n => (n, SecretStore.Default.Get(VaultResource, n))).Where(e => e.Item2 != null).ToList();
            IReadOnlyList<(string Name, string Secret)> old;
            try { old = CredentialLocker.ReadAllAsync(VaultResource).GetAwaiter().GetResult(); } // ui-wait-ok: off the window's thread, a few seconds at most (CredentialLocker.Limit)
            catch (CredentialLocker.NoAnswerException ex) { throw new SecretsUnavailableException(ex); }
            foreach (var (name, secret) in old) SecretStore.Default.Put(VaultResource, name, secret);
            if (old.Count > 0) Log.Debug($"phone reading: {old.Count} inbox secrets moved from the credential locker");
            return old.Select(e => (e.Name, e.Secret)).ToList();
        }

        /// <summary>Every inbox's secrets but this one's removed (after a start over), here and in the credential locker.</summary>
        private static void RemoveOtherSecrets(string inbox)
        {
            try
            {
                foreach (var old in SecretStore.Default.Names(VaultResource).Where(n => n != inbox).ToList())
                {
                    SecretStore.Default.Remove(VaultResource, old);
                    CredentialLocker.ForgetLater(VaultResource, old);
                }
            }
            catch (Exception ex) { Log.WriteLocal("PhoneReading", "removing old inboxes' secrets: " + ex.Message); }
        }

        private static async Task<Inbox> EnsureInboxAsync()
        {
            await inboxLock.WaitAsync();
            // From the thread pool: the state file and the credential locker (which can take seconds) off the window's thread.
            try { return await Task.Run(LoadInboxAsync); }
            finally { inboxLock.Release(); }
        }

        /// <summary>The inbox (with the lock held): the state's, a key change left half done finished first; the state
        /// rebuilt from the credential locker when the file is gone; a new inbox only when there is none at all.</summary>
        private static async Task<Inbox> LoadInboxAsync()
        {
            var state = ReadStateQuietly();
            if (Str(state?["inbox"]) == null) state = RecoverState();
            if (state == null) return await OpenInboxAsync();
            var id = Str(state["inbox"]);
            Secrets s;
            try { s = ReadSecrets(id); }
            catch (SecretsUnavailableException) { throw; }
            catch (Exception ex) { throw new InboxLostException("the secrets cannot be read: " + ex.Message, ex); }
            if (s == null) throw new InboxLostException($"no secrets for inbox {id}");
            if (s.Own != null) return LoadOwnInbox(state, id, s);
            var inbox = new Inbox(Str(state["url"]) ?? RelayUri.ToString(), id, Str(state["pc"]) ?? s.Token.Split('.')[0],
                s.KeyId ?? Str(state["kid"]), s.Token, s.Key);
            if (inbox.KeyId == null) throw new InboxLostException($"no key id for inbox {id}");
            if (s.KeyId == null)
            {
                // An entry from before the key id went in with the secrets: it goes there now, with the key it belongs to.
                try { WriteSecrets(id, s with { KeyId = inbox.KeyId }); }
                catch (Exception ex) { Log.WriteLocal("PhoneReading", "adding the key id to the secrets: " + ex.Message); }
            }
            if (s.Pending != null) inbox = await CompleteRotationAsync(inbox, s.Pending);
            return inbox;
        }

        // No state file (or a corrupt one, now .bad) but the credential locker still holds one inbox: the state is rebuilt
        // from it (the documents' versions are not: each is sent as new), rather than a new inbox that cuts off every phone.
        private static JsonObject RecoverState()
        {
            IReadOnlyList<(string Inbox, string Json)> all;
            try { all = AllSecrets(); }
            catch (SecretsUnavailableException) { throw; }
            catch (Exception ex) { throw new InboxLostException("the secrets cannot be read: " + ex.Message, ex); }
            if (all.Count == 0) return null;
            if (all.Count > 1) throw new InboxLostException($"no state file and {all.Count} inboxes' secrets");
            var c = (UserName: all[0].Inbox, Password: all[0].Json);
            Secrets s;
            try { s = ParseSecrets(c.Password); }
            catch (Exception ex) { throw new InboxLostException("the secrets' entry cannot be read: " + ex.Message, ex); }
            if (s.KeyId == null) throw new InboxLostException("no state file, and the secrets' entry has no key id");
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
            Log.WriteLocal("PhoneReading", $"state rebuilt from the secrets for inbox {c.UserName}");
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
        internal static async Task<string> AddTestPhoneAsync(string phoneName = null)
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
#if AUTOMATION_TEST_HOST
            // Its token, for phone.fetchSent (the stand-in phone's download).
            testPhoneToken = Str((JsonNode.Parse(await response.Content.ReadAsStringAsync()) as JsonObject)?["token"]);
            testPhoneTokens[device] = testPhoneToken;
            if (!string.IsNullOrEmpty(phoneName)) await PutTestRecordAsync(inbox, device, phoneName);
#endif
            // Known here as a phone added through the dialog is (its watcher notes it): a send then goes to it.
            await UpdateStateAsync(inbox.Id, state =>
            {
                var known = (state["phones"] as JsonArray)?.Select(Str).Where(d => d != null).ToList() ?? new List<string>();
                if (!known.Contains(device)) known.Add(device);
                state["phones"] = new JsonArray(known.Select(d => (JsonNode)d).ToArray());
            }, "the test phone");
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
            try { await Task.Run(OpenInboxAsync); }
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
            var relay = new RelayClient(http, NewInboxRelay);
            // The E2E cases' test host opens a test inbox: its id starts with 777, which the admin page leaves out of the
            // count of real PCs (a real one, random, starts so once in 32,768).
            var inboxId = Ids.New();
            if (Typedown.Core.Config.IsAutomationTestHost) { inboxId[0] = 0xFF; inboxId[1] = 0xFF; }
            var inbox = Ids.ToText(inboxId);
            var pc = Ids.ToText(Ids.New());
            var keyId = Ids.ToText(Ids.New());
            var key = RandomNumberGenerator.GetBytes(32);
            var opened = await relay.Open(inbox, pc);
            var token = opened.Token;
            WriteSecrets(inbox, new Secrets(token, key, keyId, null));
            // Older inboxes' entries go (after a start over): with one entry only, a lost state file can be rebuilt from it.
            RemoveOtherSecrets(inbox);
            // A new inbox has no phone: said in the state, so Send to phone opens the dialog at once (SendAsync).
            var state = new JsonObject { ["v"] = 1, ["url"] = relay.BaseUri.ToString(), ["inbox"] = inbox, ["pc"] = pc, ["kid"] = keyId, ["docs"] = CarriedDocs(), ["phones"] = new JsonArray() };
            // The relay's limits for it, when it says them (protocol §9).
            if (opened.Limits is { } limits) state["limits"] = limits.ToJson();
            WithStateLock(() => { WriteState(state); return true; });
            Log.Debug($"phone reading: inbox {inbox} opened on {relay.BaseUri}");
            return new Inbox(relay.BaseUri.ToString(), inbox, pc, keyId, token, key);
        }

        /// <summary>
        /// The documents' ids and versions carried over to a new inbox (a start over, or another place): a phone paired again
        /// that still has a document from the old inbox takes the next version as the same document, not a second copy
        /// (the own-storage simulation's G4; versions go on, never back). Their objects stay with the old inbox.
        /// </summary>
        private static JsonObject CarriedDocs()
        {
            var docs = new JsonObject();
            if (ReadStateQuietly()?["docs"] is not JsonObject before) return docs;
            foreach (var (key, value) in before)
                if (value is JsonObject d && Str(d["doc"]) is { } doc && Number(d["version"]) is { } version)
                    docs[key] = new JsonObject { ["doc"] = doc, ["version"] = version, ["sha"] = Str(d["sha"]) };
            return docs;
        }

        private static async Task StartOverAsync()
        {
            await inboxLock.WaitAsync();
            // Own storage: a new inbox in the same folder (protocol §6.3), the old one's files gone.
            // On the thread pool: the secrets, the state file and the network, never on the window's thread.
            (string Url, string Id, string Token)? before = null;
            try
            {
                await Task.Run(async () =>
                {
                    // The relay: the inbox left behind has its phones removed (PhoneReading.Retire), after the new one is there.
                    before = RelayInboxBefore();
                    if (!await StartOverOwnAsync()) await OpenInboxAsync();
                    else before = null;
                });
            }
            finally { inboxLock.Release(); }
            if (before is { } old) await Task.Run(() => RetireAsync(old));
            Log.Debug("phone reading: started over with a new inbox");
        }

        // ------------------------------------------------------------------------------------- pairing and devices

        private static JsonObject QrPayload(Inbox inbox, string code) => new()
        {
            ["v"] = 1, ["t"] = "relay", ["name"] = PcName, ["url"] = inbox.Url, ["code"] = code,
            ["inbox"] = inbox.Id, ["kid"] = inbox.KeyId, ["key"] = System.Buffers.Text.Base64Url.EncodeToString(inbox.Key),
        };

        /// <summary>
        /// A phone removed and a new content key (R21): its access is cut first (Revoke), then the new key goes to the
        /// devices left in a key update sealed with the old one, which the removed phone can no longer fetch. The new key
        /// is written down (as pending) before either, so a removal cut short is finished later, not forgotten.
        /// </summary>
        private static async Task<Inbox> RemovePhoneAsync(string device)
        {
            await inboxLock.WaitAsync();
            // On the thread pool: the secrets, the state file and the network, never on the window's thread.
            try { return await Task.Run(() => RemovePhoneLockedAsync(device)); }
            finally { inboxLock.Release(); }
        }

        private static async Task<Inbox> RemovePhoneLockedAsync(string device)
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

        // In the interface language's way (Locale.Culture), not the Windows region's.
        private static string Local(string iso) => DateTimeOffset.TryParse(iso, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var t)
            ? FormatCulture.ShortDateTime(t, Locale.Culture) : iso;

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
        /// <param name="to">The phones chosen (protocol §4.6); null or none: every phone.</param>
        private static async Task SendAsync(AppViewModel app, Func<Task> rendered = null, List<string> to = null)
        {
            if (Interlocked.CompareExchange(ref sending, 1, 0) != 0)
            {
                app.UIViewModel.ShowNotice(new Notice { Key = "phone-busy", AutomationId = "PhoneBusyNotice", Text = F("alreadySending"), Timeout = TimeSpan.FromSeconds(5) });
                return;
            }
            bool sent;
            // This PC knows no phone (no inbox yet, or the last look found none): Phone reading's dialog at once, to add
            // one - nothing rendered or uploaded first, and nothing waited for before the dialog is up (2026-12-04, hp:
            // the status bar's icon showed nothing for a long time while the inbox's secrets were read). The relay is
            // still asked when the state has no list of phones (from before it kept one).
            // Only a state that lists no phone counts: without a state file (lost, or a new PC) the secrets may still name an
            // inbox with phones, which the relay is asked about first (a test PC's check of 1.4.5.9: a recovered inbox's three
            // phones were sent to only after "no phone added yet").
            var state = ReadStateQuietly();
            var noPhoneHere = Str(state?["inbox"]) != null && state["phones"] is JsonArray { Count: 0 };
            // The state may be behind: a phone that finished joining after the dialog stopped watching for it (2026-12-06,
            // the real check's BUG2: "No phone added yet" over a list of one phone, nothing sent). The dialog still comes
            // at once (nothing waited for before it, PR43), and its first look decides: phones there - it closes by
            // itself and the document is sent (below).
            if (noPhoneHere)
            {
                Volatile.Write(ref sending, 0);
                Log.Debug("phone reading: send: no phone known here, the dialog first");
                sent = false;
            }
            else
            {
                try { sent = await SendOnceAsync(app, rendered, to is { Count: > 0 } ? new List<string>(to) : null); }
                finally { Volatile.Write(ref sending, 0); }
            }
            if (sent) return;
            // No phone yet: the pairing first (the sending card would sit under it), then the send if a phone was added.
            app.UIViewModel.HideNotice("phone-sent");
            await PairingDialogAsync(app, sendAfter: true);
            Inbox inbox;
            IReadOnlyList<RelayDevice> devices;
            try
            {
                inbox = await EnsureInboxAsync();
                devices = await DevicesOf(inbox);
            }
            // The dialog said what went wrong already; nothing more after it is closed.
            catch (Exception ex) when (noPhoneHere) { Log.Debug($"phone reading: send: after the dialog, no inbox: {ex.GetType().Name}: {ex.Message}"); return; }
            await NotePhones(app, inbox, devices);
            if (devices.Any(d => d.Kind == "phone" && !d.Revoked))
                await SendAsync(app, rendered, to);
        }

        /// <summary>The document sealed and uploaded; false (nothing sent) when the inbox has no phone yet.</summary>
        private static async Task<bool> SendOnceAsync(AppViewModel app, Func<Task> rendered = null, List<string> chosen = null)
        {
            // Chosen phones only where they can be (the dialog of phones said so already; the state may have changed).
            if (chosen != null && ChoiceNow() is { Possible: false } no) throw new ChoiceUnavailableException(no.Why);
            // The document this send is about, named now: by the time it is done the reader may be in another one.
            var where = app.FileViewModel?.FileName;
            // At once: rendering and the relay take a few seconds, and nothing else says the click was taken.
            app.UIViewModel.ShowNotice(new Notice { Key = "phone-sent", AutomationId = "PhoneSendingNotice", Text = F("sending"), Where = where }, popUp: true);

            var inbox = await EnsureInboxAsync();
            RetryRetiredLater();
            // The phones are asked for separately only when this PC knows of none (the first send, or after the last
            // was removed): otherwise the upload's answer lists them (a request less per document, S2b).
            var knownPhones = (ReadStateQuietly()?["phones"] as JsonArray)?.Count ?? 0;
            if (knownPhones == 0)
            {
                var devices = await DevicesOf(inbox);
                await NotePhones(app, inbox, devices);
                if (!devices.Any(d => d.Kind == "phone" && !d.Revoked)) return false;
            }
            var editor = app.EditorViewModel;
            await editor.FlushContentAsync();
            var source = editor.Markdown ?? "";
            var xhtml = await editor.RenderXhtmlAsync(60000, diagramsAsPictures: false, mathAsTex: false, revisions: false)
                ?? throw new TimeoutException(F("renderTimeout"));
            var filePath = app.FileViewModel?.FilePath;
            var sent = await SendRenderedAsync(app, inbox, knownPhones, source, xhtml, filePath,
                filePath != null ? null : (object)app.FileViewModel?.TabsViewModel?.ActiveTab ?? (object)app.FileViewModel ?? app, chosen, rendered);
            if (sent == null) return false;
            var (title, blobLength, shrunk, skipped, dropped) = (sent.Title, sent.Bytes, sent.Shrunk, sent.Skipped, sent.Dropped);
            var text = string.Format(F("sent"), title, Math.Max(1, blobLength / 1024));
            if (chosen is { Count: > 0 }) text += "\n" + string.Format(F("sentOnlyTo"), NamesOf(chosen));
            if (dropped.Count > 0) text += "\n" + string.Format(F("sentDropped"), string.Join(", ", dropped));
            if (shrunk > 0) text += "\n" + string.Format(F("shrunk"), shrunk);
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

        /// <summary>A document sent: its title, the sealed object's size and id, the pictures made smaller and left out, the
        /// chosen phones that had left the inbox.</summary>
        private sealed record SentDocument(string Title, int Bytes, int Shrunk, int Skipped, List<string> Dropped, string ObjectId);

        /// <summary>
        /// A rendered document packed, sealed and uploaded (the relay or own storage), its version noted before and after,
        /// its previous version removed: what Send to phone does once the editor has rendered the document shown, and what
        /// the queue of several documents does for each (PhoneReading.Batch). Null: nothing sent, the inbox has no phone.
        /// </summary>
        /// <param name="untitledKey">For a document without a file: what its id is kept with (its tab) while the app runs.</param>
        /// <param name="ct">The reader stopped it: the upload is dropped (the version stays taken, as after any failed upload).</param>
        private static async Task<SentDocument> SendRenderedAsync(AppViewModel app, Inbox inbox, int knownPhones, string source, string xhtml, string filePath,
            object untitledKey, List<string> chosen, Func<Task> rendered = null, CancellationToken ct = default)
        {
            var relay = inbox.Own == null ? new RelayClient(http, new Uri(inbox.Url)) : null;

            // The document's id follows the file (R32), read from the state as it is now.
            var docKey = filePath?.ToLowerInvariant();
            var known = docKey != null
                ? (ReadStateQuietly()?["docs"] as JsonObject)?[docKey]?.DeepClone() as JsonObject
                : untitled.GetValue(untitledKey ?? app, _ => new JsonObject { ["doc"] = Ids.ToText(Ids.New()) });
            var doc = Str(known?["doc"]) ?? Ids.ToText(Ids.New());
            var previous = (int?)Number(known?["version"]);
            var version = (previous ?? 0) + 1;
            var previousSha = Str(known?["sha"]);
            var previousObject = Str(known?["object"]);
            var previousTo = (known?["to"] as JsonArray)?.Select(Str).Where(d => d != null).ToList();
            var previousExpires = Str(known?["expires"]);
            // The document's id and this version written down BEFORE anything is uploaded: a send that fails after its upload
            // (a 503 listing the devices, the app closed) must not reuse the number for other content next time (the
            // own-storage simulation's B2; a phone takes a version it has seen for a duplicate). The object and the list
            // are noted once it is there.
            if (docKey != null)
                await UpdateStateAsync(inbox.Id, state =>
                {
                    if (state["docs"] is not JsonObject docs) state["docs"] = docs = new JsonObject();
                    if (docs[docKey] is not JsonObject entry) docs[docKey] = entry = new JsonObject();
                    entry["doc"] = doc;
                    entry["version"] = version;
                }, "the document's version, before its upload");
            else
            {
                known["doc"] = doc;
                known["version"] = version;
            }
            if (rendered != null) await rendered();
            var fallbackTitle = filePath != null ? Path.GetFileNameWithoutExtension(filePath) : F("untitled");
            var machine = PcName;
            // The relay's limit per document as last told (none from an older relay, none on own storage): the pictures
            // packed smaller to fit it, else said before anything is uploaded.
            var limits = inbox.Own == null ? KnownLimits() : null;
            // Off the UI thread: reading the pictures, zipping and sealing take a while for a long document with many.
            var (html, toc, resources, skipped, title) = await Task.Run(() =>
            {
                var (page, outline, found, left) = Prepare(xhtml, filePath, fitted: limits != null);
                return (page, outline, found, left, outline.FirstOrDefault(t => t.Level == 1).Text ?? fallbackTitle);
            });
            var pictures = resources.Count;
            var id = Ids.New();
            var objectId = Ids.ToText(id);
            byte[] Seal(string page, IReadOnlyList<PackageResource> packed)
            {
                var (zip, _) = PackageWriter.Build(new PackageInput(doc, version, previous, previousSha, title, filePath,
                    inbox.PcDevice, machine, DateTimeOffset.Now, toc, page, source, packed));
                return ObjectCodec.Seal(ObjectType.Package, Ids.FromText(inbox.Id), id, Ids.FromText(inbox.KeyId), inbox.Key, zip);
            }
            Task<(byte[] Sealed, int Shrunk)> Fit(RelayLimits to) => Task.Run(() => FitAsync(html, resources, to, Seal));
            var (blob, shrunk) = await Fit(limits);
            // The chosen phones the relay said were no longer in the inbox (dropped, the rest sent to).
            var dropped = new List<string>();
            string sentExpires = null;
            if (inbox.Own != null)
            {
                ct.ThrowIfCancellationRequested();
                if (!await UploadOwnAsync(app, inbox, objectId, blob, previousObject, previousTo, chosen)) return null;
            }
            else
            {
                JsonObject marker;
                try { marker = await UploadToChosenAsync(app, inbox, objectId, blob, chosen, dropped, ct); }
                catch (RelayException r) when (r.Code == "file_too_large" && RelayLimits.From(r.Detail) is { } told && told.DocumentBytes < blob.Length)
                {
                    // Limits not known here yet (a state from before them), or changed since: fitted to the refusal's,
                    // once, and sent again - or said with the document's size.
                    Log.Debug($"phone reading: refused at {blob.Length} bytes, the relay takes {told.DocumentBytes}: fitted again");
                    (blob, shrunk) = await Fit(told);
                    marker = await UploadToChosenAsync(app, inbox, objectId, blob, chosen, dropped, ct);
                }
#if AUTOMATION_TEST_HOST
                lastSentObject = objectId;
#endif
                if (RelayClient.Phones(marker) is { } phones)
                {
                    await NotePhones(app, inbox, phones.Select(d => new RelayDevice(d, "phone", "", "", false)));
                    // Every phone gone since this PC last looked: nobody will read it - deleted, and the pairing offered.
                    if (phones.Count == 0)
                    {
                        try { await relay.DeleteObject(inbox.Id, inbox.Token, objectId); } catch (Exception ex) { Log.WriteLocal("PhoneReading", "delete unread: " + ex.Message); }
                        return null;
                    }
                }
                else if (knownPhones > 0)
                {
                    // An older relay (no phones in the answer): the separate look, as before.
                    await NotePhones(app, inbox, await DevicesOf(inbox));
                }
                // The document's previous version goes, now that this one is there for everyone it went to (protocol §6.4,
                // §4.6: not when it went to a phone this one does not).
                if (previousObject != null && previousObject != objectId && Recipients.Replaces(previousTo, chosen))
                {
                    // Not asked for when it is known gone (past its expiry: the relay has deleted it).
                    if (!Recipients.PreviousMayRemain(previousExpires, DateTimeOffset.UtcNow)) Log.Debug("phone reading: the previous version expired: not deleted again");
                    else
                    {
                        try { await relay.DeleteObject(inbox.Id, inbox.Token, previousObject); }
                        catch (Exception ex) { Log.WriteLocal("PhoneReading", "the previous version: " + ex.Message); }
                    }
                }
                sentExpires = Str(marker["expires"]);
            }
            var sha = Convert.ToHexStringLower(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(source)));
            if (docKey != null)
            {
                await UpdateStateAsync(inbox.Id, state =>
                {
                    if (state["docs"] is not JsonObject docs) state["docs"] = docs = new JsonObject();
                    docs[docKey] = new JsonObject { ["doc"] = doc, ["version"] = version, ["sha"] = sha, ["object"] = objectId };
                    // The relay's: when it deletes this version by itself (Recipients.PreviousMayRemain).
                    if (sentExpires != null) docs[docKey]["expires"] = sentExpires;
                    if (chosen is { Count: > 0 }) docs[docKey]["to"] = new JsonArray(chosen.Select(d => (JsonNode)d).ToArray());
                }, "the document's version");
            }
            else
            {
                known["version"] = version;
                known["sha"] = sha;
                known["object"] = objectId;
                known["expires"] = sentExpires;
                known["to"] = chosen is { Count: > 0 } ? new JsonArray(chosen.Select(d => (JsonNode)d).ToArray()) : null;
            }
            Log.Debug($"phone reading: sent {doc} v{version}, {blob.Length} bytes, {pictures} pictures, {shrunk} made smaller, {skipped} left out{(chosen is { Count: > 0 } ? $", to {chosen.Count} chosen phone(s)" : "")}");
            return new SentDocument(title, blob.Length, shrunk, skipped, dropped, objectId);
        }

        /// <summary>The rendered body as the package's HTML: local pictures put in the package (assets/), headings given an
        /// id where they lack one, the outline read off them (protocol §5).</summary>
        /// <param name="fitted">The relay's limits are known: the pictures are made smaller to fit them (FitAsync), so they
        /// are read up to a larger budget (a phone photo of 12 MB is not left out); else the fixed budget below.</param>
        private static (string Html, List<(int Level, string Text, string Anchor)> Toc, List<PackageResource> Resources, int Skipped) Prepare(string xhtml, string documentPath, bool fitted = false)
        {
            var maxPicture = fitted ? MaxPictureBytesFitted : MaxPictureBytes;
            var budget = fitted ? PictureBudgetFitted : PictureBudget;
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
                    // A picture on another computer's share is left out: opening it signs in to that computer.
                    if (!NetworkPath.MayOpenFor(path, documentPath)) { skipped++; img.SetAttributeValue("src", null); continue; }
                    if (!byPath.TryGetValue(path, out var inPackage))
                    {
                        var info = new FileInfo(path);
                        // Past the budget a picture is left out (and counted), not the whole document refused by the relay.
                        if (!info.Exists || info.Length > maxPicture || total + info.Length > budget) { skipped++; img.SetAttributeValue("src", null); continue; }
                        // Only a picture goes into the package: a document may name any file (audit 2026-12-23 M4).
                        if (!ImageFile.IsImage(path))
                        {
                            Log.Debug($"phone reading: not a picture, left out: {info.Name}");
                            skipped++;
                            img.SetAttributeValue("src", null);
                            continue;
                        }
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
