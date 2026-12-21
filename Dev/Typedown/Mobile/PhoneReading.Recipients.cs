using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Typedown.Core.Controls;
using Typedown.Core.Utilities;
using Typedown.Core.ViewModels;
using Typedown.MobileProtocol;

#if !NO_SEND_TO_PHONE
namespace Typedown.Mobile
{
    /// <summary>
    /// The protocol's second revision on the PC (docs/mobile-protocol.md §4.5, §4.6, §9.1):
    /// - the phones' names from their device records: on the relay fetched (GET …/devices/&lt;id&gt;/record) only when the
    ///   SHA-256 the list of devices gives changes, on own storage read from devices/ (again only when its marker changes);
    ///   kept in the state ("records": by device its SHA-256, name and features - what the phone said of itself, no secret)
    ///   so a menu or a dialog shows them at once. No record (an older phone): "Phone XXXX", 4 characters of its id.
    /// - Send to chosen phones: a small dialog of the phones with a tick each (all ticked: every phone, as Send to phone).
    ///   On the relay only when its "features" has "to" (X-Recipients, the answer's "to" checked); on own storage only when
    ///   every phone's record says "to" (a phone that does not would take it anyway), the dialog naming the phones to update.
    /// </summary>
    internal static partial class PhoneReading
    {
        /// <summary>The state's records (a copy), by device.</summary>
        private static JsonObject RecordsOf(JsonObject state) => state?["records"]?.DeepClone() as JsonObject ?? new JsonObject();

        private static JsonArray Sorted(IEnumerable<string> items) =>
            new(items.Distinct(StringComparer.Ordinal).OrderBy(x => x, StringComparer.Ordinal).Select(x => (JsonNode)x).ToArray());

        private static JsonObject RecordEntry(string sha, string name, IEnumerable<string> features) =>
            new() { ["sha"] = sha, ["name"] = name, ["features"] = Sorted(features ?? Array.Empty<string>()) };

        /// <summary>
        /// The relay's list of devices noted: its features, and each phone's record fetched and opened where its SHA-256
        /// is not the one kept (a record that does not open - another key, altered - is kept as nameless until it changes).
        /// A record that cannot be fetched now is tried at the next look; the list itself never fails for it.
        /// </summary>
        private static async Task NoteRelayRecordsAsync(Inbox inbox, RelayClient relay, RelayLook look, CancellationToken ct)
        {
            var state = ReadStateQuietly();
            if (state == null || Str(state["inbox"]) != inbox.Id) return;
            var records = RecordsOf(state);
            var features = Sorted(look.Features);
            var changed = state["features"]?.ToJsonString() != features.ToJsonString();
            var phones = look.Devices.Where(d => d.Kind == "phone" && !d.Revoked).ToList();
            var kid = Ids.FromText(inbox.KeyId);
            foreach (var d in phones)
            {
                var kept = records[d.Device] as JsonObject;
                if (d.Record == null)
                {
                    if (kept != null) { records.Remove(d.Device); changed = true; }
                    continue;
                }
                if (Str(kept?["sha"]) == d.Record.Sha256) continue;
                string name = null;
                IReadOnlySet<string> said = null;
                try
                {
                    if (await relay.Record(inbox.Id, inbox.Token, d.Device, ct) is { } blob)
                    {
                        var r = DeviceRecord.Read(blob, id => id.AsSpan().SequenceEqual(kid) ? inbox.Key : null, Ids.FromText(inbox.Id), d.Device);
                        if (r.Kind == "phone") { name = r.Name; said = r.Features; }
                    }
                }
                catch (ProtocolRejectedException ex) { Log.Debug($"phone reading: phone {d.Device[..4]}'s record does not open: {ex.Message}"); }
                catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
                catch (Exception ex)
                {
                    // Not now (the network, the relay): at the next look.
                    Log.WriteLocal("PhoneReading", $"phone {d.Device[..4]}'s record: {ex.Message}");
                    continue;
                }
                records[d.Device] = RecordEntry(d.Record.Sha256, name, said);
                changed = true;
                Log.Debug($"phone reading: phone {d.Device[..4]}'s record {(name != null ? "read" : "not readable")}");
            }
            // A phone no longer listed keeps its entry until NotePhones has said it by its name (it prunes them).
            if (!changed) return;
            await UpdateStateAsync(inbox.Id, s => { s["records"] = records.DeepClone(); s["features"] = features.DeepClone(); }, "the phones' records");
        }

        /// <summary>Own storage's phones' records (read with the list of devices) noted in the state when they changed.</summary>
        private static async Task NoteOwnRecordsAsync(Inbox inbox, IEnumerable<StorageDevice> phones)
        {
            var state = ReadStateQuietly();
            if (state == null || Str(state["inbox"]) != inbox.Id) return;
            var records = RecordsOf(state);
            // A record that does not open now keeps the name it had (shown by it), not its features (V2-a).
            foreach (var d in phones)
                records[d.Device] = RecordEntry(d.RecordSha ?? "", d.Name is { Length: > 0 } n ? n : Str(records[d.Device]?["name"]), d.Features);
            if (state["records"]?.ToJsonString() == records.ToJsonString()) return;
            await UpdateStateAsync(inbox.Id, s => s["records"] = records.DeepClone(), "the phones' records");
        }

        /// <summary>A phone's own name (its record's), else "Phone XXXX" in the reader's language.</summary>
        private static string PhoneName(string device) =>
            DeviceRecord.DisplayName(Str((ReadStateQuietly()?["records"] as JsonObject)?[device]?["name"]), device, F("phoneWord"));

        /// <summary>The names of these phones as the dialog shows them, joined.</summary>
        private static string NamesOf(IEnumerable<string> devices) => string.Join(", ", devices.Select(DisplayName));

        /// <summary>The phones this PC knows (the state's) and whether a document can go to some of them only - with what
        /// to say when it cannot, or when some of them cannot be left out. <paramref name="Always"/>: the phones that take
        /// every document whatever is chosen (own storage: a phone that does not read "to", §4.6) - shown ticked and greyed,
        /// and put in every list of chosen phones (it takes the document anyway; listed, its reading counts like the others').
        /// Before, one such phone took the choice away from all of them (the user, 2026-12-21: a Xiaomi phone on an old
        /// version greyed the two that could).</summary>
        private sealed record PhoneChoice(List<string> Phones, bool Possible, string Why, IReadOnlySet<string> Always)
        {
            /// <summary>The chosen phones with the ones that cannot be left out; empty (every phone) when that is all of
            /// them, or when none was chosen to begin with.</summary>
            public IReadOnlyList<string> WithAlways(IReadOnlyList<string> chosen)
            {
                if (chosen is not { Count: > 0 }) return chosen;
                var all = chosen.Union(Always).ToList();
                return Phones.All(all.Contains) ? new List<string>() : all;
            }
        }

        private static readonly IReadOnlySet<string> NoPhones = new HashSet<string>();

        private static PhoneChoice ChoiceNow()
        {
            var state = ReadStateQuietly();
            var phones = (state?["phones"] as JsonArray)?.Select(Str).Where(d => d != null).ToList() ?? new List<string>();
            var records = state?["records"] as JsonObject;
            bool Says(JsonNode list) => (list as JsonArray)?.Any(n => Str(n) == Features.To) == true;
            if (Str(state?["t"]) is "webdav" or "s3")
            {
                // Own storage: every phone must skip what is not for it, or the ones that do not take it anyway (§4.6).
                // A choice while one phone at least reads "to"; the others take every document.
                var old = phones.Where(d => !Says(records?[d]?["features"])).ToList();
                if (old.Count == 0) return new PhoneChoice(phones, true, null, NoPhones);
                if (old.Count < phones.Count) return new PhoneChoice(phones, true, string.Format(F("pickOwnSome"), NamesOf(old)), old.ToHashSet());
                return new PhoneChoice(phones, false, string.Format(F("pickOwnOld"), NamesOf(old)), NoPhones);
            }
            var relayDoes = Says(state?["features"]);
            return new PhoneChoice(phones, relayDoes, relayDoes ? null : F("pickRelayNo"), NoPhones);
        }

        /// <summary>Whether "Send to chosen phones…" is offered: two phones at least.</summary>
        private static bool ChoiceOffered() => (ReadStateQuietly()?["phones"] as JsonArray)?.Count >= 2;

        /// <summary>
        /// The phones to send to, ticked in a small dialog (every one at first): null when it is closed; an empty list for
        /// every phone (all ticked, or no choice possible - the dialog says why). Shown at once from what this PC knows; the
        /// phones are listed again behind it (names that came since, a phone added or removed) and the ticks follow.
        /// </summary>
        private static async Task<List<string>> PickPhonesAsync(AppViewModel app, string what)
        {
            var panel = new StackPanel { Spacing = 8, MinWidth = 300 };
            panel.Children.Add(new TextBlock { Text = string.Format(F("pickIntro"), what), TextWrapping = TextWrapping.Wrap });
            var list = new StackPanel { Spacing = 2 };
            AutomationProperties.SetAutomationId(list, "PhonePickList");
            panel.Children.Add(list);
            var why = new TextBlock { TextWrapping = TextWrapping.Wrap, Opacity = 0.8, FontSize = 12, Visibility = Visibility.Collapsed };
            AutomationProperties.SetAutomationId(why, "PhonePickWhy");
            panel.Children.Add(why);
            var dialog = AppContentDialog.Create(F("pickTitle"), panel, F("cancel"), F("pickSend"));
            dialog.DefaultButton = ContentDialogButton.Primary;
            var boxes = new List<(string Device, CheckBox Box)>();
            var unticked = new HashSet<string>();
            var choice = ChoiceNow();

            void Fill()
            {
                list.Children.Clear();
                boxes.Clear();
                foreach (var d in choice.Phones)
                {
                    var always = choice.Always.Contains(d);
                    var box = new CheckBox { Content = DisplayName(d), IsChecked = !choice.Possible || always || !unticked.Contains(d), IsEnabled = choice.Possible && !always };
                    AutomationProperties.SetAutomationId(box, "PhonePick-" + d);
                    void Follow()
                    {
                        if (box.IsChecked == true) unticked.Remove(d); else unticked.Add(d);
                        dialog.IsPrimaryButtonEnabled = boxes.Any(b => b.Box.IsChecked == true);
                    }
                    box.Checked += (_, _) => Follow();
                    box.Unchecked += (_, _) => Follow();
                    boxes.Add((d, box));
                    list.Children.Add(box);
                }
                why.Text = choice.Why ?? "";
                why.Visibility = choice.Why == null ? Visibility.Collapsed : Visibility.Visible;
                dialog.IsPrimaryButtonEnabled = boxes.Count == 0 || boxes.Any(b => b.Box.IsChecked == true);
            }
            Fill();

            var closing = new CancellationTokenSource();
            async Task RefreshAsync()
            {
                try
                {
                    var inbox = await EnsureInboxAsync();
                    var devices = await DevicesOf(inbox, closing.Token);
                    await NotePhones(app, inbox, devices);
                    if (closing.IsCancellationRequested) return;
                    choice = ChoiceNow();
                    Fill();
                }
                catch (OperationCanceledException) when (closing.IsCancellationRequested) { }
                catch (Exception ex) { Log.WriteLocal("PhoneReading", "choosing phones, the phones listed again: " + ex.Message); }
            }
            dialog.Loaded += (_, _) =>
            {
                if (dialog.PrimaryButton is { } send) AutomationProperties.SetAutomationId(send, "PhonePickSend");
                _ = RefreshAsync();
            };
#if AUTOMATION_TEST_HOST
            openDialog = dialog;
#endif
            ContentDialogResult answer;
            try { answer = await dialog.ShowAsync(app.XamlRoot); }
            finally { closing.Cancel(); }
            if (answer != ContentDialogResult.Primary) return null;
            var ticked = boxes.Where(b => b.Box.IsChecked == true).Select(b => b.Device).ToList();
            Log.Debug($"phone reading: chosen {ticked.Count} of {boxes.Count} phones{(choice.Possible ? "" : " (no choice here: every phone)")}");
            return !choice.Possible || ticked.Count == boxes.Count ? new List<string>() : ticked;
        }

        /// <summary>"Send to chosen phones…" in File > Export: the dialog of phones, then the document shown sent to them.</summary>
        private static async Task SendToChosenAsync(AppViewModel app)
        {
            var chosen = await PickPhonesAsync(app, app.FileViewModel?.FileName ?? F("untitled"));
            if (chosen != null) await SendAsync(app, null, chosen);
        }

        /// <summary>The relay did not echo the phones chosen: an older relay (or another) that took it for every phone.
        /// The object is deleted at once.</summary>
        private sealed class RecipientsNotTakenException() : Exception("the relay's answer has no 'to': the object was for every phone and is deleted");

        /// <summary>Every phone chosen has left the inbox (409 unknown_recipients, the list read again): their names.</summary>
        private sealed class ChosenPhonesGoneException(IReadOnlyList<string> names) : Exception($"none of the {names.Count} chosen phone(s) is in the inbox any more")
        {
            public IReadOnlyList<string> Names { get; } = names;
        }

        /// <summary>No choice of phones where documents go now (said as the dialog says it).</summary>
        private sealed class ChoiceUnavailableException(string said) : Exception("no choice of phones here: " + said)
        {
            public string Said { get; } = said;
        }

        /// <summary>
        /// An upload for the chosen phones (none: every phone). 409 unknown_recipients: the phones listed again, those
        /// no longer there dropped (their names in <paramref name="dropped"/>, taken before the list forgets them), sent once more to the rest - or, none left, said. The
        /// answer must say the same phones ("to"): else the relay did not do it, and the object goes at once.
        /// </summary>
        private static async Task<JsonObject> UploadToChosenAsync(AppViewModel app, Inbox inbox, string objectId, byte[] blob, List<string> chosen, List<string> dropped, CancellationToken ct = default)
        {
            JsonObject marker;
            try { marker = await UploadToRelayAsync(inbox, objectId, blob, chosen, ct); }
            catch (RelayException r) when (chosen is { Count: > 0 } && r.Code == "unknown_recipients")
            {
                var unknown = RelayClient.UnknownRecipients(r);
                var names = chosen.ToDictionary(d => d, DisplayName);
                var devices = await DevicesOf(inbox);
                await NotePhones(app, inbox, devices);
                var active = ActivePhones(devices);
                var left = chosen.Where(d => active.Contains(d) && !unknown.Contains(d)).ToList();
                dropped.AddRange(chosen.Except(left).Select(d => names[d]));
                Log.Debug($"phone reading: {dropped.Count} chosen phone(s) not in the inbox any more, {left.Count} left");
                if (left.Count == 0) throw new ChosenPhonesGoneException(dropped);
                chosen.Clear();
                chosen.AddRange(left);
                marker = await UploadToRelayAsync(inbox, objectId, blob, chosen, ct);
            }
            if (chosen is { Count: > 0 })
            {
                List<string> echoed = null;
                try { echoed = Recipients.OfMarker(marker); }
                catch (ProtocolRejectedException) { }
                if (echoed == null || !Recipients.Normalize(echoed).SequenceEqual(Recipients.Normalize(chosen)))
                {
                    try { await new RelayClient(http, new Uri(inbox.Url)).DeleteObject(inbox.Id, inbox.Token, objectId); }
                    catch (Exception ex) { Log.WriteLocal("PhoneReading", "deleting the object the relay took for every phone: " + ex.Message); }
                    throw new RecipientsNotTakenException();
                }
            }
            return marker;
        }
    }
}
#endif
