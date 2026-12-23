using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Typedown.Core;
using Typedown.Core.Controls;
using Typedown.Core.Services;
using Typedown.Core.Utilities;
using Typedown.Core.ViewModels;
using Typedown.MobileProtocol;
using Typedown.Storage;

#if !NO_SEND_TO_PHONE
namespace Typedown.Mobile
{
    /// <summary>
    /// The Phone reading dialog (File > Export > Phone reading…), redone 2026-12-04 (the user: "混了太多元素": the pairing
    /// code and the QR code both offered at once, the QR code cut off). One state at a time (docs/mobile-companion-design.md,
    /// "手机阅读对话框"):
    /// - at the top where documents go (the relay, or one's own storage) with Change…, and one place for what went wrong;
    /// - the phones: each by its name (renamed here), Remove;
    /// - "Add a phone": ONE of the QR code (the default) or the 8-letter code, a link to switch; while either is up the
    ///   phones and the rest step aside, and the QR code is drawn as large as the window allows, whole, pixel
    ///   for pixel. Own storage asks for the QR code's passphrase first, as a step of its own. The phone app's download
    ///   page (a QR code too, labelled as not the pairing one) only while no phone is added.
    /// A phone is looked for only while a code is up: every 5 seconds on own storage (a listing of devices/ only), every 3
    /// on the relay; the list itself is read when the dialog opens and after a change.
    /// </summary>
    internal static partial class PhoneReading
    {
        private enum AddMode { Idle, Qr, Code }

        /// <summary>Pairing codes shown in place of a spoiled one, in one dialog, before the failure is said (audit L1).</summary>
        private const int MaxCodesReplaced = 3;

        /// <summary>The pairing QR code's largest side in the dialog (layout units, about 6-7 cm on a common screen);
        /// smaller when the view leaves less, never growing with the window beyond it.</summary>
        private const double QrMaxSide = 240;

#if AUTOMATION_TEST_HOST
        // What the dialog shows now, for the cases: idle, passphrase, qr, hidden, code (none when closed).
        private static string dialogMode = "";
#endif

        // How long the relay's QR code stays on the screen (R18: a code on the screen is the inbox's key).
        private static readonly TimeSpan QrShown = TimeSpan.FromSeconds(60);

        /// <param name="chooseWhere">Where documents go asked first (back from Settings > Cloud storage).</param>
        /// <param name="sendAfter">Opened by a send on a PC with no phone: it says the document goes once one is added.</param>
        private static async Task PairingDialogAsync(AppViewModel app, bool chooseWhere = false, bool sendAfter = false)
        {
            // An old inbox a start over left with phones in it: tried again (PhoneReading.Retire).
            RetryRetiredLater();
            while (true)
            {
                if (chooseWhere)
                {
                    // Change…: where documents go (one dialog at a time), then this one again, on whatever was chosen;
                    // nothing more when it went to Settings > Cloud storage (its way back opens this again).
                    await WhereDialogAsync(app);
                    if (WhereLeftForSettings) { WhereLeftForSettings = false; return; }
                }
                chooseWhere = await PairingDialogOnceAsync(app, sendAfter);
                if (!chooseWhere) return;
            }
        }

        // The where dialog's "Add cloud storage…" went to Settings: Phone reading waits for the way back.
        private static bool WhereLeftForSettings;

        /// <returns>True when Change… closed it (the storage dialog next).</returns>
        private static async Task<bool> PairingDialogOnceAsync(AppViewModel app, bool sendAfter = false)
        {
            var ownMode = OwnStorageState();
            var changeStorage = false;
            AppContentDialog dialogRef = null;
            // Cancelled when the dialog closes, never disposed: a look or a code run may still read its token after that.
            var closing = new CancellationTokenSource();
            // The current QR code's or pairing code's run (its watcher, its code): cancelled when it is replaced or put away.
            var pairing = CancellationTokenSource.CreateLinkedTokenSource(closing.Token);
            Inbox inbox = null;
            var phoneCount = 0;
            // The phones the dialog last listed: a code's watcher counts a phone new against these, not against its own first
            // look - a phone that joined before that look was never seen as added (PR28, job 895).
            HashSet<string> listedPhones = null;
            // The phones removed in this dialog: joining again by a code shown now is being added, also for a watcher whose
            // first look still had them (the user, 2026-12-06: removed and re-scanned at once, no "added", not listed).
            var removedHere = new HashSet<string>();
            var mode = AddMode.Idle;

            TextBlock Text(string text, double opacity = 1, string id = null)
            {
                var t = new TextBlock { Text = text ?? "", TextWrapping = TextWrapping.Wrap, Opacity = opacity };
                if (id != null) AutomationProperties.SetAutomationId(t, id);
                return t;
            }
            TextBlock Heading(string text) => new TextBlock { Text = text, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0) };
            HyperlinkButton Link(string text, string id)
            {
                var l = new HyperlinkButton { Content = text, Padding = new Thickness(0) };
                AutomationProperties.SetAutomationId(l, id);
                return l;
            }

            var panel = new StackPanel { Spacing = 10 };

            // ---- what went wrong (or a phone added): one place, at the top
            var status = new InfoBar { IsOpen = false, IsClosable = true };
            AutomationProperties.SetAutomationId(status, "PhoneStatus");
            panel.Children.Add(status);

            // While the inbox and its phones are read: said, with a ring (the user on 1.4.5.8: Add phone stayed grey and
            // nothing said why - the secrets were waited for in a credential locker that never answered).
            var loadingRing = new ProgressRing { IsActive = true, Width = 16, Height = 16, Margin = new Thickness(0, 0, 8, 0) };
            var loadingText = Text(F("phoneLoading"), 0.8, "PhoneLoading");
            var loading = new StackPanel { Orientation = Orientation.Horizontal, Children = { loadingRing, loadingText } };
            panel.Children.Add(loading);
            void DoneLoading() { loadingRing.IsActive = false; loading.Visibility = Visibility.Collapsed; }

            // Opened by Send to phone with no phone here: the document is sent once one is added.
            TextBlock sendAfterText = null;
            if (sendAfter)
            {
                sendAfterText = Text(F("sendAfterPhone"), 1, "PhoneSendAfter");
                sendAfterText.FontWeight = Microsoft.UI.Text.FontWeights.SemiBold;
                panel.Children.Add(sendAfterText);
            }

            // ---- where documents go
            var where = Text(ownMode ? string.Format(F("whereOwn"), OwnStorageDescription()) : F("whereRelay"), 1, "PhoneWhere");
            var change = Link(F("change"), "PhoneStorageChange");
            change.VerticalAlignment = VerticalAlignment.Top;
            change.Click += (_, _) => { changeStorage = true; dialogRef?.Hide(); };
            var whereRow = new Grid { ColumnSpacing = 12 };
            whereRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            whereRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            whereRow.Children.Add(where);
            Grid.SetColumn(change, 1);
            whereRow.Children.Add(change);
            panel.Children.Add(whereRow);
            // What this is, in two sentences (it says the relay cannot read them: on own storage the line above says where).
            var intro = Text(ownMode ? "" : F("intro"), 0.75);
            if (ownMode) intro.Visibility = Visibility.Collapsed;
            panel.Children.Add(intro);
            // The relay's allowance for this inbox, small and factual, as it last said it (none from an older relay).
            var allowance = Text("", 0.75, "PhoneRelayLimits");
            allowance.FontSize = 12;
            allowance.Visibility = Visibility.Collapsed;
            panel.Children.Add(allowance);
            void ShowAllowance()
            {
                var limits = ownMode ? null : KnownLimits();
                allowance.Text = limits == null ? "" : AllowanceText(limits);
                allowance.Visibility = limits == null || mode != AddMode.Idle ? Visibility.Collapsed : Visibility.Visible;
            }

            // ---- the phones
            var phonesSection = new StackPanel { Spacing = 6 };
            // Shown once the phones are known: "No phone added yet" stood under "Loading…" while it loaded (a test PC's check
            // of 1.4.5.9).
            var phonesHeading = Heading(F("noPhones"));
            phonesHeading.Visibility = Visibility.Collapsed;
            AutomationProperties.SetAutomationId(phonesHeading, "PhoneListHeading");
            var phoneList = new StackPanel { Spacing = 6 };
            AutomationProperties.SetAutomationId(phoneList, "PhoneList");
            var removeOwnHint = Text(F("removeOwnHint"), 0.7);
            removeOwnHint.Visibility = Visibility.Collapsed;
            phonesSection.Children.Add(phonesHeading);
            phonesSection.Children.Add(phoneList);
            phonesSection.Children.Add(removeOwnHint);
            // Usable from the start: adding a phone reads the inbox itself (and says why when it cannot), so nothing waits
            // for the list of phones first (the user on 1.4.5.8: Add phone grey for good).
            var add = new Button { Content = F("addPhone") };
            if (Application.Current.Resources.TryGetValue("AccentButtonStyle", out var accent) && accent is Style accentStyle) add.Style = accentStyle;
            AutomationProperties.SetAutomationId(add, "PhoneAdd");
            phonesSection.Children.Add(add);
            panel.Children.Add(phonesSection);

            // ---- adding a phone: the QR code or the pairing code, one at a time
            var addArea = new StackPanel { Spacing = 10, Visibility = Visibility.Collapsed };
            AutomationProperties.SetAutomationId(addArea, "PhoneAddArea");
            var addHeading = Heading(F("addPhone"));
            var cancelAdd = Link(F("cancel"), "PhoneAddCancel");
            var addTop = new Grid { ColumnSpacing = 12 };
            addTop.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            addTop.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            addTop.Children.Add(addHeading);
            // The other way and Cancel at the top right, beside the heading: in reach however large the code below is.
            var addLinks = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 16, VerticalAlignment = VerticalAlignment.Bottom };
            Grid.SetColumn(addLinks, 1);
            addTop.Children.Add(addLinks);
            addArea.Children.Add(addTop);

            // The QR code's own step: own storage's passphrase first.
            var passStep = new StackPanel { Spacing = 8, Visibility = Visibility.Collapsed };
            passStep.Children.Add(Text(F("ownQrIntro"), 0.85));
            var passphrase = new PasswordBox { Header = F("qrPassphrase"), MaxWidth = 320, HorizontalAlignment = HorizontalAlignment.Left };
            AutomationProperties.SetAutomationId(passphrase, "PhoneQrPassphrase");
            AutomationProperties.SetName(passphrase, F("qrPassphrase"));
#if AUTOMATION_TEST_HOST
            openPassphraseBox = passphrase;
#endif
            var showQr = new Button { Content = F("showQr") };
            AutomationProperties.SetAutomationId(showQr, "PhoneQrShow");
            passStep.Children.Add(passphrase);
            passStep.Children.Add(showQr);
            addArea.Children.Add(passStep);

            // The QR code: a hint, the code (a ring until it is there), "hidden" with a new one once its minute is up.
            var qrStep = new StackPanel { Spacing = 8, Visibility = Visibility.Collapsed };
            var qrHint = Text(ownMode ? F("scanOwn") : F("scan"), 0.85, "PhoneQrHint");
            var image = new Image { Stretch = Microsoft.UI.Xaml.Media.Stretch.Fill, HorizontalAlignment = HorizontalAlignment.Left };
            AutomationProperties.SetAutomationId(image, "PhoneQrImage");
            AutomationProperties.SetName(image, F("title"));
            var ring = new ProgressRing { IsActive = false, Width = 40, Height = 40 };
            var qrBox = new Grid { HorizontalAlignment = HorizontalAlignment.Left, Width = 200, Height = 200 };
            qrBox.Children.Add(ring);
            qrBox.Children.Add(image);
            var hiddenRow = new StackPanel { Spacing = 8, Visibility = Visibility.Collapsed };
            var hiddenText = Text(F("hiddenNote"), 0.85);
            hiddenRow.Children.Add(hiddenText);
            var newQr = new Button { Content = F("showNewQr") };
            AutomationProperties.SetAutomationId(newQr, "PhoneNewQr");
            hiddenRow.Children.Add(newQr);
            qrStep.Children.Add(qrHint);
            qrStep.Children.Add(qrBox);
            // Larger, over the whole window (the user, 2026-12-04, 1.4.5.7: own storage's code "太小太密", click to enlarge).
            var larger = new HyperlinkButton { Content = F("showLarger"), Padding = new Thickness(0) };
            AutomationProperties.SetAutomationId(larger, "PhoneQrLarger");
            qrStep.Children.Add(larger);
            // Own storage: the smaller code (protocol §7.2) - fewer, larger modules, easier on a poor camera - which phones
            // before 0.9.19 cannot read; the JSON form by default for now, and either kept on offer (the user, 2026-12-05).
            var compactQr = new CheckBox { Content = F("qrCompact"), IsChecked = app.SettingsViewModel?.PhoneQrCompact == true, Visibility = Visibility.Collapsed };
            AutomationProperties.SetAutomationId(compactQr, "PhoneQrCompact");
            qrStep.Children.Add(compactQr);
            qrStep.Children.Add(hiddenRow);
            addArea.Children.Add(qrStep);

            // The pairing code.
            var codeStep = new StackPanel { Spacing = 8, Visibility = Visibility.Collapsed };
            var codeHint = Text(ownMode ? F("codeHintOwn") : F("codeHint"), 0.85);
            var codeRing = new ProgressRing { IsActive = false, Width = 28, Height = 28, HorizontalAlignment = HorizontalAlignment.Left };
            var codeText = new TextBlock { FontSize = 34, FontFamily = new Microsoft.UI.Xaml.Media.FontFamily("Consolas"), IsTextSelectionEnabled = true, HorizontalAlignment = HorizontalAlignment.Left };
            AutomationProperties.SetAutomationId(codeText, "PhonePairingCode");
            var newCode = new Button { Content = F("newPairingCode"), Visibility = Visibility.Collapsed };
            AutomationProperties.SetAutomationId(newCode, "PhoneNewCode");
            codeStep.Children.Add(codeHint);
            codeStep.Children.Add(codeRing);
            codeStep.Children.Add(codeText);
            codeStep.Children.Add(newCode);
            addArea.Children.Add(codeStep);

            // The other way: one link, to the one not shown.
            var useCode = Link(F("useCode"), "PhoneUseCode");
            var useQr = Link(F("useQr"), "PhoneUseQr");
            addLinks.Children.Add(useCode);
            addLinks.Children.Add(useQr);
            addLinks.Children.Add(cancelAdd);

            // Where the phone app comes from, while no phone is added: a small QR code of the download page, said not
            // to be the pairing code, and the address as a link.
            var appRow = AppRow();
            addArea.Children.Add(appRow);
            panel.Children.Add(addArea);

            // ---- the guide, and (own storage) Start over
            var footer = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 20, Margin = new Thickness(0, 4, 0, 0) };
            var guide = Link(F("guide"), "PhoneReadingGuide");
            guide.Click += async (_, _) => { dialogRef?.Hide(); await OpenGuideAsync(app); };
            footer.Children.Add(guide);
            // Own storage: Start over is always there (the only way to cut a phone off, protocol §6.3), asked first.
            var startOver = Link(F("startOver") + "…", "PhoneStartOver");
            startOver.Visibility = ownMode ? Visibility.Visible : Visibility.Collapsed;
            footer.Children.Add(startOver);
            panel.Children.Add(footer);

            var scroller = new ScrollViewer { Content = panel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(0, 0, 16, 0) };
            AutomationProperties.SetAutomationId(scroller, "PhoneDialogContent");

            // ---- the states

            string lastQrPng = null; // the text of the QR code shown now, drawn again when the window's size changes
            Popup largePopup = null; // the QR code enlarged over the window (ShowLargeAsync)
            var qrTimer = new DispatcherTimer { Interval = QrShown };

            void SetMode(AddMode next, string shown)
            {
                mode = next;
#if AUTOMATION_TEST_HOST
                dialogMode = shown;
#endif
                var adding = next != AddMode.Idle;
                // While a code is up nothing else is offered: the phones, the guide and Start over step aside.
                phonesSection.Visibility = adding ? Visibility.Collapsed : Visibility.Visible;
                addArea.Visibility = adding ? Visibility.Visible : Visibility.Collapsed;
                footer.Visibility = adding ? Visibility.Collapsed : Visibility.Visible;
                intro.Visibility = adding || ownMode ? Visibility.Collapsed : Visibility.Visible;
                allowance.Visibility = adding || ownMode || allowance.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
                // (Change… stays: where documents go is chosen before a phone is added, the code put away for it.)
                passStep.Visibility = shown == "passphrase" ? Visibility.Visible : Visibility.Collapsed;
                qrStep.Visibility = shown is "qr" or "hidden" ? Visibility.Visible : Visibility.Collapsed;
                qrBox.Visibility = shown == "qr" ? Visibility.Visible : Visibility.Collapsed;
                qrHint.Visibility = shown == "qr" ? Visibility.Visible : Visibility.Collapsed;
                hiddenRow.Visibility = shown == "hidden" ? Visibility.Visible : Visibility.Collapsed;
                hiddenText.Visibility = Visibility.Visible;
                codeStep.Visibility = next == AddMode.Code ? Visibility.Visible : Visibility.Collapsed;
                useCode.Visibility = next == AddMode.Qr ? Visibility.Visible : Visibility.Collapsed;
                useQr.Visibility = next == AddMode.Code ? Visibility.Visible : Visibility.Collapsed;
                appRow.Visibility = adding && phoneCount == 0 ? Visibility.Visible : Visibility.Collapsed;
                larger.Visibility = shown == "qr" ? Visibility.Visible : Visibility.Collapsed;
                compactQr.Visibility = shown == "qr" && ownMode ? Visibility.Visible : Visibility.Collapsed;
                if (shown != "qr") { lastQrPng = null; qrTimer.Stop(); image.Source = null; CloseLarge(); }
            }

            // The run of the code shown now stopped: its watcher, its pairing code's slot.
            CancellationToken NewRun()
            {
                pairing.Cancel();
                pairing = CancellationTokenSource.CreateLinkedTokenSource(closing.Token);
                return pairing.Token;
            }

            void Say(string text, InfoBarSeverity severity, ButtonBase action = null)
            {
                status.Severity = severity;
                status.Title = "";
                status.Message = text;
                status.ActionButton = action;
                status.IsOpen = true;
                scroller.ChangeView(null, 0, null, true);
            }
            void Quiet() { status.IsOpen = false; status.ActionButton = null; }

            void ShowProblem(Exception ex)
            {
                Log.WriteLocal("PhoneReading", ex.ToString());
                NoteRelayNotice(app, ex);
                if (ex is StorageGoneException)
                {
                    // The storage it sent through was removed: another one, or the relay, chosen with Change….
                    var choose = new Button { Content = F("change") };
                    AutomationProperties.SetAutomationId(choose, "PhoneStatusChange");
                    choose.Click += (_, _) => { changeStorage = true; dialogRef?.Hide(); };
                    Say(Explain(ex), InfoBarSeverity.Error, choose);
                }
                else if (NeedsStartOver(ex))
                {
                    var again = new Button { Content = F("startOver") };
                    AutomationProperties.SetAutomationId(again, "PhoneStartOverConfirm");
                    again.Click += async (_, _) => await StartOverNowAsync();
                    Say(Explain(ex) + "\n\n" + F("startOverHint"), InfoBarSeverity.Error, again);
                }
                else Say(Explain(ex), InfoBarSeverity.Error);
                // A storage that refuses requests (503, 429) is left alone: no code stays up to be watched.
                if (mode != AddMode.Idle && ex is StorageException { Kind: StorageError.Busy } or RelayException { Status: (System.Net.HttpStatusCode)429 })
                {
                    NewRun();
                    SetMode(AddMode.Idle, "idle");
                }
            }

            // The size the QR code may have: what the dialog's view leaves once the rest of what is shown is laid out,
            // as wide as the panel at most; the code is then brought into view, whole.
            double QrRoom()
            {
                qrBox.Width = qrBox.Height = 1;
                panel.UpdateLayout();
                // The most the view may be (Fit: the window's height less the dialog's title and buttons), not what it is
                // now: it is as tall as what it holds, and measured with the code at one pixel it left the code ~160 (job 871).
                var view = scroller.MaxHeight;
                if (double.IsNaN(view) || double.IsInfinity(view) || view <= 0) view = scroller.ViewportHeight > 0 ? scroller.ViewportHeight : 420;
                var others = panel.ActualHeight - 1;
                var byHeight = view - others - 4;
                var byWidth = panel.ActualWidth > 0 ? panel.ActualWidth : 400;
                return Math.Min(byHeight, byWidth);
            }

            async Task DrawQrAsync(string text)
            {
                lastQrPng = text;
                var scale = scroller.XamlRoot?.RasterizationScale ?? 1.0;
                var modules = QrImage.Modules(text);
                // Pixel for pixel: a whole number of the screen's pixels a module (a code scaled by the layout blurs), 2 at
                // least; the image's size in the layout's units is what that comes to.
                // At most QrMaxSide: a phone scans a code of about 6 cm easily, and a bigger one only crowds the dialog and
                // grows with the window (the user, 2026-12-05: "配对用的二维码太大了，而且还会随窗口大小变大"); a click shows
                // it over the whole window when a bigger one is wanted.
                var room = Math.Min(QrRoom(), QrMaxSide);
                // Three screen pixels a module at least where the view allows (the rest scrolls, the code brought into view
                // whole): what the rest left was ~210 at 1280x800 (job 870), two pixels a module for own storage's code.
                var view = double.IsInfinity(scroller.MaxHeight) || double.IsNaN(scroller.MaxHeight) ? 420 : scroller.MaxHeight;
                var widest = panel.ActualWidth > 0 ? panel.ActualWidth : 400;
                if (room * scale / modules < 3) room = Math.Min(Math.Min(Math.Min(view - 8, widest), QrMaxSide), Math.Max(room, 3 * modules / scale));
                var perModule = Math.Max(2, (int)Math.Floor(room * scale / modules));
                var side = modules * perModule / scale;
                qrBox.Width = qrBox.Height = side;
                image.Width = image.Height = side;
                image.Source = await BitmapAsync(QrImage.Png(text, perModule));
                ring.IsActive = false;
                ring.Visibility = Visibility.Collapsed;
                panel.UpdateLayout();
                qrBox.StartBringIntoView(new BringIntoViewOptions { AnimationDesired = false });
                Log.Debug($"phone reading: QR code {modules} modules, {perModule} px each, {side:0} wide");
            }

            // The QR code over the whole window: as large as its shorter side allows less a margin, a whole number of screen
            // pixels a module, its white quiet zone round it; a click anywhere or Esc closes it, and it goes with the code
            // (its minute up, the code replaced, the dialog closed).
            void CloseLarge()
            {
                if (largePopup == null) return;
                largePopup.IsOpen = false;
                largePopup = null;
            }
            async Task ShowLargeAsync()
            {
                if (lastQrPng is not { } text || scroller.XamlRoot is not { } root) return;
                CloseLarge();
                var scale = root.RasterizationScale;
                var modules = QrImage.Modules(text);
                var room = Math.Min(root.Size.Width, root.Size.Height) - 72;
                var perModule = Math.Max(2, (int)Math.Floor(room * scale / modules));
                var side = modules * perModule / scale;
                var big = new Image { Width = side, Height = side, Stretch = Microsoft.UI.Xaml.Media.Stretch.Fill, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
                AutomationProperties.SetAutomationId(big, "PhoneQrLargeImage");
                AutomationProperties.SetName(big, F("title"));
                var source = await BitmapAsync(QrImage.Png(text, perModule));
                if (lastQrPng != text) return;
                big.Source = source;
                var layer = new Grid
                {
                    Width = root.Size.Width, Height = root.Size.Height, IsTabStop = true,
                    Background = new Microsoft.UI.Xaml.Media.SolidColorBrush(global::Windows.UI.Color.FromArgb(0xE6, 0x10, 0x10, 0x10)),
                };
                AutomationProperties.SetAutomationId(layer, "PhoneQrLarge");
                AutomationProperties.SetName(layer, F("largeClose"));
                layer.Children.Add(big);
                var note = new TextBlock { Text = F("largeClose"), Foreground = new Microsoft.UI.Xaml.Media.SolidColorBrush(Microsoft.UI.Colors.White), Opacity = 0.8, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, 8) };
                layer.Children.Add(note);
                layer.Tapped += (_, _) => CloseLarge();
                layer.KeyDown += (_, e) =>
                {
                    if (e.Key is global::Windows.System.VirtualKey.Escape or global::Windows.System.VirtualKey.Enter or global::Windows.System.VirtualKey.Space) { e.Handled = true; CloseLarge(); }
                };
                largePopup = new Popup { XamlRoot = root, Child = layer };
                largePopup.IsOpen = true;
                layer.Focus(FocusState.Programmatic);
                Log.Debug($"phone reading: QR code enlarged, {perModule} px a module, {side:0} wide");
            }
            larger.Click += async (_, _) => await ShowLargeAsync();
            image.Tapped += async (_, _) => await ShowLargeAsync();

            void HideQr()
            {
                qrTimer.Stop();
                if (mode != AddMode.Qr) return;
                // The relay's code stays valid 10 minutes after it is hidden: a phone that read it may still join, and is
                // watched for (WatchAsync) while the dialog is open. Own storage's code has no end; its watcher stops here.
                if (ownMode) NewRun();
                SetMode(AddMode.Qr, ownMode ? "passphrase" : "hidden");
                if (ownMode) Say(F("hiddenNote"), InfoBarSeverity.Informational);
            }
            qrTimer.Tick += (_, _) => HideQr();

            async Task RefreshPhonesAsync(CancellationToken ct)
            {
                var listed = await DevicesOf(inbox, ct);
                var phones = listed.Where(d => d.Kind == "phone" && !d.Revoked).ToList();
                phoneCount = phones.Count;
                // On the relay every device of the inbox but this PC (audit M1): one that joined as a PC was not listed,
                // and could not be removed. Own storage lists its phones as before (no code there redeems as a PC).
                var shown = inbox.Own == null ? InboxDevices.Listed(listed, inbox.PcDevice) : phones;
                listedPhones = phones.Select(p => p.Device).ToHashSet();
                // "No phone added yet" never over a list of phones (the real check's BUG2): the document goes once the
                // dialog is closed (SendAsync sends when the inbox has a phone).
                if (sendAfterText != null) sendAfterText.Visibility = phoneCount > 0 ? Visibility.Collapsed : Visibility.Visible;
                FillPhones(app, inbox, shown, phoneList, phonesHeading, removeOwnHint, KeyChanged, ShowProblem,
                    name => Say(string.Format(F("phoneRemoved"), name), InfoBarSeverity.Success));
                phonesHeading.Visibility = Visibility.Visible;
                DoneLoading();
                // The list's answer had the relay's limits (kept by DevicesOf, in memory at once).
                ShowAllowance();
                // Noted in the state after the list is shown (in memory; the file written on the thread pool).
                await NotePhones(app, inbox, listed);
                add.IsEnabled = true;
            }

            void KeyChanged(Inbox changed, string device)
            {
                inbox = changed;
                // Another PC removed: the phones' count stays.
                if (listedPhones?.Remove(device) == true) phoneCount = Math.Max(0, phoneCount - 1);
                removedHere.Add(device);
                phonesHeading.Text = phoneCount == 0 ? F("noPhones") : string.Format(F("phones"), phoneCount);
            }

            // A phone not there before is one just added: said at the top and in the notices, the list read again.
            async Task AddedAsync(IEnumerable<string> fresh)
            {
                var ids = fresh.ToList();
                // The relay: a phone uploads its record just after it joins - looked for a few seconds, so the notice says
                // its name, not "Phone XXXX" (the real check: the record came 2 s after the join was seen).
                if (inbox?.Own == null && (ReadStateQuietly()?["features"] as JsonArray)?.Any(f => Str(f) == Features.Records) == true)
                {
                    for (var i = 0; i < 4 && ids.Any(d => Str((ReadStateQuietly()?["records"] as JsonObject)?[d]?["name"]) == null); i++)
                    {
                        try
                        {
                            await Task.Delay(1500, closing.Token);
                            await DevicesOf(inbox, closing.Token);
                        }
                        catch (OperationCanceledException) { break; }
                        catch (Exception ex) { Log.WriteLocal("PhoneReading", "a new phone's record: " + ex.Message); break; }
                    }
                }
                // One this PC removed before, joining again by the code shown: no longer to be removed again (§6.3).
                await ForgetRemovedAsync(inbox, ids);
                await RefreshPhonesAsync(closing.Token);
                var names = string.Join(", ", ids.Select(DisplayName));
                NewRun();
                SetMode(AddMode.Idle, "idle");
                Say(F("codeDone") + " " + names, InfoBarSeverity.Success);
                app.UIViewModel.ShowNotice(new Notice { Key = "phone-added", AutomationId = "PhoneAddedNotice", Text = F("codeDone") + " " + names, Timeout = TimeSpan.FromSeconds(10), InHistory = true });
                Log.Debug($"phone reading: {ids.Count} phone(s) added");
            }

            // While a QR code is up and a little after (a phone still joining): own storage every 5 seconds, by the listing
            // of devices/ alone; the relay every 3 (it counts requests). Stopped when the code goes or the dialog closes.
            async Task WatchAsync(CancellationToken ct)
            {
                Interlocked.Increment(ref watchers);
                try
                {
                    // The relay: as long as the registration code shown is valid (10 minutes); own storage: while the code
                    // is up and a little after (a phone that re-pairs later is told apart by its record, §6.3).
                    var started = DateTimeOffset.Now;
                    var until = started + (inbox?.Own == null ? RelayCodeValid : QrShown + TimeSpan.FromSeconds(30));
                    // On the relay; own storage's listing has the PC's own record too, so its first look stands.
                    var known = listedPhones != null && inbox?.Own == null ? new HashSet<string>(listedPhones) : null;
                    while (!ct.IsCancellationRequested && DateTimeOffset.Now < until)
                    {
                        try
                        {
                            var now = inbox.Own != null
                                ? await inbox.Own.Store.DeviceIds(ct)
                                : ActivePhones(await DevicesOf(inbox, ct));
                            // Own storage's first look: a phone removed here is not known (its record may be back from a
                            // rename that crossed the removal); it counts once its record says it paired again (§6.3).
                            if (known == null) { known = now; if (inbox.Own != null) known.ExceptWith(RemovedPhones(inbox).Keys); }
                            else
                            {
                                // Removed in this dialog since the first look: joining again is being added.
                                known.ExceptWith(removedHere);
                                var fresh = now.Where(d => !known.Contains(d)).ToList();
                                if (inbox.Own != null && fresh.Count > 0) fresh = await PairedNowAsync(inbox, fresh, ct);
                                if (fresh.Count > 0)
                                {
                                    removedHere.ExceptWith(fresh);
                                    await AddedAsync(fresh);
                                    return;
                                }
                            }
                            // The relay every 3 s while the code is on the screen, every 10 s after (it counts requests).
                            await Task.Delay(inbox.Own != null ? OwnWatchEvery : DateTimeOffset.Now - started < QrShown ? RelayWatchEvery : RelayWatchLater, ct);
                        }
                        catch (OperationCanceledException) when (ct.IsCancellationRequested) { return; }
                        catch (Exception ex) when (ex is StorageException { Kind: StorageError.Busy } or RelayException { Status: (System.Net.HttpStatusCode)429 })
                        {
                            // Asked to wait: no more looks from this dialog, and the code goes (a phone could not join anyway).
                            Log.WriteLocal("PhoneReading", "watching for phones: asked to wait: " + ex.Message);
                            ShowProblem(ex);
                            return;
                        }
                        catch (Exception ex)
                        {
                            Log.WriteLocal("PhoneReading", "watching for phones: " + ex.Message);
                            try { await Task.Delay(inbox.Own != null ? OwnWatchEvery : RelayWatchEvery, ct); }
                            catch (OperationCanceledException) { return; }
                        }
                    }
                }
                finally { Interlocked.Decrement(ref watchers); }
            }

            // A relay registration code shown in this dialog (a QR code's, or the one a pairing code hands the phone).
            var codesShown = false;
            // The relay's codes not yet redeemed made void (audit M1): one shown on the screen could otherwise be redeemed
            // for its 10 minutes by whoever saw it, after the QR code was replaced or the dialog closed. Before a new code
            // and when the dialog closes. Best effort and quiet: a relay from before (404/405), the network - one line in
            // the log, and the code expires as before.
            static async Task VoidCodesAsync(Inbox at, string why)
            {
                if (at == null || at.Own != null) return;
                try
                {
                    using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(8));
                    var n = await new RelayClient(http, new Uri(at.Url)).DeleteCodes(at.Id, at.Token, limit.Token);
                    Log.Debug($"phone reading: {n} registration code(s) voided ({why})");
                }
                catch (Exception ex) { Log.WriteLocal("PhoneReading", $"registration codes not voided ({why}): {ex.Message}"); }
            }

            // The relay's QR code: a new one-time code, at once (the ones shown before made void first).
            async Task ShowRelayQrAsync()
            {
                var ct = NewRun();
                Quiet();
                SetMode(AddMode.Qr, "qr");
                ring.Visibility = Visibility.Visible;
                ring.IsActive = true;
                try
                {
                    inbox = await EnsureInboxAsync();
                    var relay = new RelayClient(http, new Uri(inbox.Url));
                    await VoidCodesAsync(inbox, "a new QR code");
                    if (ct.IsCancellationRequested) return;
                    codesShown = true;
                    var (code, _) = await relay.NewCode(inbox.Id, inbox.Token, ct);
                    if (ct.IsCancellationRequested) return;
                    // The compact form for the default relay (a sparser QR code, protocol §7.1); the JSON one otherwise.
                    var payload = QrPayload(inbox, code);
                    await DrawQrAsync(PairingQr.EncodeCompact(payload, RelayClient.DefaultUri.ToString()) ?? PairingQr.Encode(payload));
#if AUTOMATION_TEST_HOST
                    // Once it is on the screen, as a phone would see it.
                    lastRelayQr = (JsonObject)payload.DeepClone();
#endif
                    qrTimer.Start();
                    _ = WatchAsync(ct);
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
                catch (Exception ex)
                {
                    ShowProblem(ex);
                    // No code to show: "Show a new QR code" to try again, without saying one was hidden.
                    if (mode == AddMode.Qr) { SetMode(AddMode.Qr, "hidden"); hiddenText.Visibility = Visibility.Collapsed; }
                }
            }

            // Own storage's QR code: locked by the passphrase typed in its own step (protocol §7.0).
            async Task ShowOwnQrAsync()
            {
                if (passphrase.Password.Length < MinPassphrase) { Say(F("passphraseShort"), InfoBarSeverity.Warning); passphrase.Focus(FocusState.Programmatic); return; }
                var ct = NewRun();
                Quiet();
                showQr.IsEnabled = false;
                try
                {
                    inbox = await EnsureInboxAsync();
                    var text = await OwnQrTextAsync(inbox, passphrase.Password, compactQr.IsChecked == true);
                    if (ct.IsCancellationRequested) return;
                    SetMode(AddMode.Qr, "qr");
                    await DrawQrAsync(text);
                    qrTimer.Start();
                    _ = WatchAsync(ct);
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
                catch (Exception ex) { ShowProblem(ex); }
                finally { showQr.IsEnabled = true; }
            }

            void StartQr()
            {
                if (ownMode)
                {
                    NewRun();
                    Quiet();
                    SetMode(AddMode.Qr, "passphrase");
                    passphrase.Focus(FocusState.Programmatic);
                }
                else _ = ShowRelayQrAsync();
            }

            // Codes put in place of a spoiled one in this dialog (audit L1): a few, then the failure is said as before (and New
            // code is there) - someone who keeps writing into the slots is not answered with codes for ever.
            var codesReplaced = 0;

            // No camera, or one that cannot read the screen: the 8-letter code instead (R20, protocol §8.3). replaced: shown
            // in place of a code spoiled in its slot, said so.
            async Task StartCodeAsync(bool replaced = false)
            {
                var ct = NewRun();
                Quiet();
                if (replaced) Say(F("codeReplaced"), InfoBarSeverity.Informational);
                SetMode(AddMode.Code, "code");
                codeText.Text = "";
                codeText.Opacity = 1;
                newCode.Visibility = Visibility.Collapsed;
                codeRing.Visibility = Visibility.Visible;
                codeRing.IsActive = true;
                var again = false;
                Interlocked.Increment(ref watchers);
                try
                {
                    // Read afresh: a phone removed since the dialog opened changed the key, and the new phone must get it.
                    inbox = await EnsureInboxAsync();
                    var before = inbox.Own != null ? await inbox.Own.Store.DeviceIds(ct) : ActivePhones(await DevicesOf(inbox, ct));
                    void Show(string code) { codeRing.IsActive = false; codeRing.Visibility = Visibility.Collapsed; codeText.Text = PairingCode.Display(code); }
                    if (inbox.Own != null) await PairOwnByCodeAsync(inbox, Show, ct);
                    else
                    {
                        var relay = new RelayClient(http, new Uri(inbox.Url));
                        // A QR code's code shown before goes; the phone gets a registration code of its own once paired.
                        await VoidCodesAsync(inbox, "a pairing code");
                        codesShown = true;
                        var code = await RelayPairing.NewCodeAsync(relay, inbox.Id, inbox.Token, ct)
                            ?? throw new RelayException(System.Net.HttpStatusCode.Conflict, "busy", null);
                        Show(code);
                        await RelayPairing.RunPcAsync(relay, inbox.Id, inbox.Token, code, registration => QrPayload(inbox, registration), ct);
                    }
                    Log.Debug("phone reading: a phone added by pairing code");
                    var after = inbox.Own != null ? await inbox.Own.Store.DeviceIds(ct) : ActivePhones(await DevicesOf(inbox, ct));
                    // A phone removed here (in this dialog, or on own storage with its record back) is being added again.
                    before.ExceptWith(removedHere);
                    if (inbox.Own != null) before.ExceptWith(RemovedPhones(inbox).Keys);
                    var joined = after.Where(d => !before.Contains(d)).ToList();
                    if (inbox.Own != null && joined.Count > 0) joined = await PairedNowAsync(inbox, joined, ct);
                    removedHere.ExceptWith(joined);
                    await AddedAsync(joined);
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
                catch (PairingCodeSpoiledException ex) when (codesReplaced < MaxCodesReplaced)
                {
                    // Someone wrote into the code's slot (or the phone's code was typed wrong): the code is spent, its slot
                    // closed. A new one at once, rather than a dead code the phone would be refused with.
                    codesReplaced++;
                    Log.Debug($"phone reading: pairing code spoiled ({ex.Message}), a new one shown ({codesReplaced} of {MaxCodesReplaced})");
                    again = true;
                }
                catch (Exception ex) when (ex is ProtocolRejectedException or PairingCodeSpoiledException or RelayException { Code: "gone" } or PhoneNotJoinedException)
                {
                    // A failed check spends the code; a slot gone is the code's time up.
                    codeRing.IsActive = false;
                    codeRing.Visibility = Visibility.Collapsed;
                    codeText.Opacity = 0.35;
                    newCode.Visibility = Visibility.Visible;
                    Say(ex is RelayException ? F("codeExpired") : ex is PhoneNotJoinedException ? F("notJoined") : F("codeFailed"), InfoBarSeverity.Warning);
                    Log.Debug($"phone reading: pairing code failed ({ex.Message})");
                }
                catch (Exception ex)
                {
                    codeRing.IsActive = false;
                    codeRing.Visibility = Visibility.Collapsed;
                    codeText.Opacity = 0.35;
                    newCode.Visibility = Visibility.Visible;
                    ShowProblem(ex);
                }
                finally { Interlocked.Decrement(ref watchers); }
                if (again && !ct.IsCancellationRequested) await StartCodeAsync(replaced: true);
            }

            async Task StartOverNowAsync()
            {
                Quiet();
                startOver.IsEnabled = false;
                try
                {
                    NewRun();
                    await StartOverAsync();
                    inbox = await EnsureInboxAsync();
                    await RefreshPhonesAsync(closing.Token);
                    SetMode(AddMode.Idle, "idle");
                    StartQr();
                }
                catch (Exception ex) { ShowProblem(ex); }
                finally { startOver.IsEnabled = true; }
            }

            add.Click += (_, _) => StartQr();
            cancelAdd.Click += (_, _) => { NewRun(); Quiet(); SetMode(AddMode.Idle, "idle"); };
            showQr.Click += async (_, _) => await ShowOwnQrAsync();
            // The other form at once, with the same passphrase (still in its box), the choice remembered.
            async void CompactChanged()
            {
                if (app.SettingsViewModel is { } settings) settings.PhoneQrCompact = compactQr.IsChecked == true;
                Log.Debug("phone reading: the own-storage QR code " + (compactQr.IsChecked == true ? "smaller (TLP2:L:)" : "in its JSON form"));
                if (mode == AddMode.Qr && lastQrPng != null && passphrase.Password.Length >= MinPassphrase) await ShowOwnQrAsync();
            }
            compactQr.Checked += (_, _) => CompactChanged();
            compactQr.Unchecked += (_, _) => CompactChanged();
            passphrase.KeyDown += async (_, e) => { if (e.Key == global::Windows.System.VirtualKey.Enter) { e.Handled = true; await ShowOwnQrAsync(); } };
            newQr.Click += (_, _) => StartQr();
            useCode.Click += async (_, _) => await StartCodeAsync();
            useQr.Click += (_, _) => StartQr();
            newCode.Click += async (_, _) => await StartCodeAsync();
            startOver.Click += (_, _) =>
            {
                // Asked first: it cuts off every phone.
                var confirm = new Button { Content = F("startOver") };
                AutomationProperties.SetAutomationId(confirm, "PhoneStartOverConfirm");
                confirm.Click += async (_, _) => await StartOverNowAsync();
                Say(F("startOverOwnHint"), InfoBarSeverity.Warning, confirm);
            };

            async Task FillAsync()
            {
                try
                {
                    inbox = await EnsureInboxAsync();
                    await RefreshPhonesAsync(closing.Token);
                    DoneLoading();
                    // Opened by a send because this PC knew no phone, and there is one after all (it finished joining after
                    // the last look, BUG2): closed at once, and the send goes on to it (SendAsync).
                    if (sendAfter && phoneCount > 0)
                    {
                        Log.Debug("phone reading: send: phones found that this PC had not noted yet: sending");
                        dialogRef?.Hide();
                        return;
                    }
                    // Own storage: what the phones have acknowledged goes now too, not only after the next send (§6.5).
                    if (inbox.Own != null) CleanUpOwnLater(inbox, "the dialog opened");
                    // No phone yet: straight to adding one.
                    if (phoneCount == 0) StartQr();
                }
                // Only the dialog closing is quiet: the HTTP client's time-out is a cancellation too.
                catch (OperationCanceledException) when (closing.IsCancellationRequested) { }
                // Said, with Start over where only a new inbox helps (the secrets cannot be read); Add phone usable.
                catch (Exception ex) { DoneLoading(); add.IsEnabled = true; ShowProblem(ex); }
            }

            // The view's height follows the window's (the dialog's title and buttons take ~180, a margin more), and a QR code up is
            // drawn again for it.
            void Fit()
            {
                if (scroller.XamlRoot is not { } root) return;
                scroller.MaxHeight = Math.Max(220, root.Size.Height - 200);
                panel.Width = Math.Max(280, Math.Min(560, root.Size.Width - 120));
            }
            var resizing = false;
            async void OnRootChanged(XamlRoot sender, XamlRootChangedEventArgs e)
            {
                Fit();
                if (lastQrPng == null || resizing) return;
                resizing = true;
                try { await Task.Delay(150); if (lastQrPng != null) await DrawQrAsync(lastQrPng); }
                catch (Exception ex) { Log.WriteLocal("PhoneReading", "QR code redrawn: " + ex.Message); }
                finally { resizing = false; }
            }
            scroller.Loaded += (_, _) => { Fit(); if (scroller.XamlRoot is { } r) r.Changed += OnRootChanged; };
            scroller.Unloaded += (_, _) => { if (scroller.XamlRoot is { } r) r.Changed -= OnRootChanged; };

            var dialog = AppContentDialog.Create(F("title"), scroller, F("close"));
            dialog.Resources["ContentDialogMaxWidth"] = 660.0;
            // As tall as the window (the view's own MaxHeight, Fit, is what limits it): the default 756 cut a code sized
            // for a taller window.
            dialog.Resources["ContentDialogMaxHeight"] = 4000.0;
            dialogRef = dialog;
#if AUTOMATION_TEST_HOST
            openDialog = dialog;
#endif
            SetMode(AddMode.Idle, "idle");
            ShowAllowance();
            // Filled once it is on the screen: a dialog waiting behind another one asks nothing.
            var filled = false;
            dialog.Loaded += (_, _) => { if (filled) return; filled = true; _ = FillAsync(); };
            try { await dialog.ShowAsync(app.XamlRoot); }
            finally
            {
                qrTimer.Stop();
                CloseLarge();
                closing.Cancel();
                // Not waited for: the dialog is gone at once.
                if (codesShown) _ = VoidCodesAsync(inbox, "the dialog closed");
#if AUTOMATION_TEST_HOST
                dialogMode = "";
#endif
            }
            return changeStorage;
        }

        // How often a QR code's phone is looked for: own storage (a listing of devices/) every 5 seconds - a free
        // Jianguoyun account answers 503 beyond ~600 requests in 30 minutes (2026-12-04) - the relay every 3 while the QR
        // is shown, then every 30 s for the rest of the code's 10 minutes: about 40 looks a dialog, well inside the relay's
        // 300 requests an hour a device (CAP) even when the dialog is opened several times an hour (2026-12-06).
        private static readonly TimeSpan OwnWatchEvery = TimeSpan.FromSeconds(5), RelayWatchEvery = TimeSpan.FromSeconds(3), RelayWatchLater = TimeSpan.FromSeconds(30);
        // How long the relay's one-time registration code in a QR code is valid (the relay's NewCode: about 10 minutes).
        private static readonly TimeSpan RelayCodeValid = TimeSpan.FromMinutes(10);

        /// <summary>The phones' rows: each by its name, when it was added or last seen, Rename (a name this PC keeps)
        /// and Remove.</summary>
        private static void FillPhones(AppViewModel app, Inbox inbox, List<RelayDevice> phones, StackPanel list, TextBlock heading,
            TextBlock removeOwnHint, Action<Inbox, string> keyChanged, Action<Exception> problem, Action<string> removed)
        {
            list.Children.Clear();
            var phoneCount = phones.Count(d => d.Kind == "phone");
            heading.Text = phoneCount == 0 ? F("noPhones") : string.Format(F("phones"), phoneCount);
            removeOwnHint.Visibility = inbox.Own != null && phoneCount > 0 ? Visibility.Visible : Visibility.Collapsed;
            var buttons = new List<Control>();
            foreach (var p in phones)
            {
                // The text takes what is left and wraps; the buttons keep their width at the right (a long translation
                // pushed Remove out of the dialog in a horizontal StackPanel, 2026-12-02).
                var row = new Grid { ColumnSpacing = 6 };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                var label = new TextBlock { Text = PhoneLine(inbox, p), VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap };
                AutomationProperties.SetAutomationId(label, "PhoneRow-" + p.Device);
                var nameBox = new TextBox { Text = DisplayName(p.Device), Visibility = Visibility.Collapsed, VerticalAlignment = VerticalAlignment.Center, MaxLength = 40 };
                AutomationProperties.SetAutomationId(nameBox, "PhoneNameBox-" + p.Device);
                AutomationProperties.SetName(nameBox, F("renamePhone"));
                row.Children.Add(label);
                row.Children.Add(nameBox);
                var rename = new Button { Content = new FontIcon { Glyph = "", FontSize = 14 }, Padding = new Thickness(8, 6, 8, 6), VerticalAlignment = VerticalAlignment.Center };
                AutomationProperties.SetAutomationId(rename, "PhoneRename-" + p.Device);
                AutomationProperties.SetName(rename, F("renamePhone"));
                ToolTipService.SetToolTip(rename, F("renamePhone"));
                Grid.SetColumn(rename, 1);
                // Another PC (audit M1): said as one this PC does not know, its id's start shown; removed, not renamed.
                var otherPc = p.Kind != "phone";
                if (otherPc) rename.Visibility = Visibility.Collapsed;
                row.Children.Add(rename);
                var remove = new Button { Content = F("remove"), VerticalAlignment = VerticalAlignment.Center };
                AutomationProperties.SetAutomationId(remove, "PhoneRemove-" + p.Device);
                Grid.SetColumn(remove, 2);
                row.Children.Add(remove);
                buttons.Add(rename);
                buttons.Add(remove);

                void Edit(bool on)
                {
                    label.Visibility = on ? Visibility.Collapsed : Visibility.Visible;
                    nameBox.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
                    if (on) { nameBox.Text = DisplayName(p.Device); nameBox.SelectAll(); nameBox.Focus(FocusState.Programmatic); }
                }
                var savedAt = 0L;
                void Save()
                {
                    if (nameBox.Visibility != Visibility.Visible) return;
                    savedAt = Environment.TickCount64;
                    SetLocalName(inbox, p.Device, nameBox.Text);
                    label.Text = PhoneLine(inbox, p);
                    Edit(false);
                }
                // The pencil saves what is typed (the box losing the focus to it saved it a moment before: not opened again).
                rename.Click += (_, _) =>
                {
                    if (nameBox.Visibility == Visibility.Visible) Save();
                    else if (Environment.TickCount64 - savedAt > 400) Edit(true);
                };
                nameBox.KeyDown += (_, e) =>
                {
                    if (e.Key == global::Windows.System.VirtualKey.Enter) { e.Handled = true; Save(); }
                    else if (e.Key == global::Windows.System.VirtualKey.Escape) { e.Handled = true; Edit(false); }
                };
                nameBox.LostFocus += (_, _) => Save();
                remove.Click += async (_, _) =>
                {
                    // One removal at a time (on the relay each changes the key).
                    foreach (var b in buttons) b.IsEnabled = false;
                    try
                    {
                        // Said by the name it had (the name given here goes with it).
                        var name = otherPc ? OtherPcName(p.Device) : DisplayName(p.Device);
                        keyChanged(await RemovePhoneAsync(p.Device), p.Device);
                        SetLocalName(inbox, p.Device, null);
                        list.Children.Remove(row);
                        buttons.Remove(rename);
                        buttons.Remove(remove);
                        removed(name);
                    }
                    catch (Exception ex) { problem(ex); }
                    finally { foreach (var b in buttons) b.IsEnabled = true; }
                };
                list.Children.Add(row);
            }
        }

        /// <summary>A phone's line: its name (the one given here, else its record's, else "Phone XXXX") and when it was
        /// added (own storage) or last seen (the relay).</summary>
        private static string PhoneLine(Inbox inbox, RelayDevice p)
        {
            if (p.Kind != "phone") return string.Format(F("otherPc"), OtherPcName(p.Device), Local(p.Seen));
            if (inbox.Own != null) return string.Format(F("ownPhone"), DisplayName(p.Device), Local(p.Added));
            var text = string.Format(F("phoneSeen"), DisplayName(p.Device), Local(p.Seen));
            // Silent for a month: perhaps reset or uninstalled (a phone whose data was cleared tells nobody).
            var silentDays = DateTimeOffset.TryParse(p.Seen, out var seen) ? (int)(DateTimeOffset.UtcNow - seen).TotalDays : 0;
            if (silentDays >= 30) text += "\n" + string.Format(F("phoneSilent"), silentDays);
            return text;
        }

        /// <summary>Another PC of the inbox, by the start of its id ("Unknown computer 7F3A"): never by a name it gave itself,
        /// which could pass it for this one or a phone.</summary>
        private static string OtherPcName(string device) => DeviceRecord.DisplayName(null, device, F("unknownPcWord"));

        /// <summary>A phone's name: the one given here, else its own (its device record, protocol §4.5), else "Phone XXXX".</summary>
        private static string DisplayName(string device) => LocalName(device) ?? PhoneName(device);

        /// <summary>The name this PC gave a phone (the state's "names"), or null.</summary>
        private static string LocalName(string device) =>
            Str((ReadStateQuietly()?["names"] as JsonObject)?[device]) is { Length: > 0 } name ? name : null;

        private static void SetLocalName(Inbox inbox, string device, string name)
        {
            name = name?.Trim();
            // In memory at once (the row shows it next), written on the thread pool.
            _ = UpdateStateAsync(inbox.Id, state =>
            {
                var names = state["names"] as JsonObject ?? new JsonObject();
                // The phone's own name, or none given: nothing kept.
                if (string.IsNullOrEmpty(name) || name == PhoneName(device)) names.Remove(device);
                else names[device] = name;
                state["names"] = names;
            }, "a phone's name");
        }

        /// <summary>"No app on the phone yet?": a small QR code of <see cref="AppPage"/>, said not to be the pairing code,
        /// and the page's address as a link.</summary>
        private static UIElement AppRow()
        {
            var qr = new Image { Width = 72, Height = 72, VerticalAlignment = VerticalAlignment.Top };
            AutomationProperties.SetName(qr, AppPage);
            _ = SetAsync();
            async Task SetAsync()
            {
                try { qr.Source = await BitmapAsync(QrImage.Png(AppPage, 3)); }
                catch (Exception ex) { Log.WriteLocal("PhoneReading", "app page QR: " + ex.Message); }
            }
            var link = new HyperlinkButton { Content = "typeleaf.uk/phone", NavigateUri = new Uri(AppPage), Padding = new Thickness(0) };
            AutomationProperties.SetAutomationId(link, "PhoneAppPage");
            var text = new StackPanel { Spacing = 2, VerticalAlignment = VerticalAlignment.Center };
            text.Children.Add(new TextBlock { TextWrapping = TextWrapping.Wrap, Text = F("getAppShort") });
            text.Children.Add(link);
            text.Children.Add(new TextBlock { TextWrapping = TextWrapping.Wrap, Text = F("appQrNote"), Opacity = 0.7, FontSize = 12 });
            var row = new Grid { ColumnSpacing = 12, Padding = new Thickness(10), CornerRadius = new CornerRadius(6), Margin = new Thickness(0, 6, 0, 0) };
            if (Application.Current.Resources.TryGetValue("CardBackgroundFillColorSecondaryBrush", out var bg) && bg is Microsoft.UI.Xaml.Media.Brush brush) row.Background = brush;
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.Children.Add(qr);
            Grid.SetColumn(text, 1);
            row.Children.Add(text);
            AutomationProperties.SetAutomationId(row, "PhoneAppRow");
            return row;
        }
    }
}
#endif
