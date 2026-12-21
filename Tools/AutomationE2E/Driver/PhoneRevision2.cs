using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Automation;
using Newtonsoft.Json.Linq;

/// <summary>
/// PR46-PR49 (1.4.6, the protocol's second revision on the PC, docs/mobile-protocol.md §4.5, §4.6, §7.2): phones' names
/// from their device records, Send to chosen phones (on the relay with X-Recipients, its 409 when a chosen phone has left,
/// on own storage with the marker's "to"), and the smaller own-storage QR code. The relay's cases run against the STAGING
/// relay, whose address only TL_STAGING_RELAY gives (no default; without it they are skipped and say so): the test host opens its inbox there
/// (phone.relay) and goes back to the build's relay at the end. What is checked is what the relay or the storage holds
/// and what each phone gets, not only the clicks.
/// </summary>
internal static partial class Program
{
    private static string? StagingRelay => Environment.GetEnvironmentVariable("TL_STAGING_RELAY") is { Length: > 0 } relay ? relay : null;

    /// <summary>A session with a document open, a fresh test inbox on the staging relay, and test phones added (by name;
    /// null: one that writes no record, as an older phone). Runs <paramref name="body"/>, then removes the phones and
    /// leaves new inboxes to the build's relay again.</summary>
    private static async Task OnStaging(string label, List<string> notes, string?[] phoneNames,
        Func<Client, string, IntPtr, string, List<string>, Func<string, string, Task>, Task> body)
    {
        if (StagingRelay is not { } stagingRelay)
        {
            notes.Add($"skipped: TL_STAGING_RELAY not set - {label} needs a staging relay with the protocol's second revision");
            return;
        }
        using var c = await Session("e2e " + label);
        var run = Guid.NewGuid().ToString("N").Substring(0, 8);
        var heading = $"{label} document {run}";
        var id = await Open(c, Fixture($"{label.ToLowerInvariant()}-{run}.md", $"# {heading}\n\nfor some phones only {run}\n"));
        var windowId = await WindowIdOf(c, id);
        var window = await WindowOf(windowId, c);
        async Task Set(string hook, string value = "") => await c.Call("test.edition.set", new { windowId, name = hook, value });
        async Task<string> Result()
        {
            var said = "";
            await Eventually(async () => (said = await EditionGet(c, windowId, "phone.testPhone")) != "", 60000, 300);
            return said;
        }
        var phones = new List<string>();
        try
        {
            // A start over an earlier case began in its clean-up and did not wait for, finished first: it would replace
            // the staging inbox made here (job 958: PR54 after PR51 got the build's relay).
            await Eventually(async () => (await EditionGet(c, windowId, "phone.testPhone")) != "", 15000, 300);
            await Set("phone.consent", "given");
            await Set("phone.relay", stagingRelay);
            // The relay lets one address open only so many inboxes a minute, and the test PCs share one address: refused
            // for that (429), it is asked again after a while (jobs 1054, 1055: three cases ended here while two PCs ran).
            var opened = "";
            for (var attempt = 1; attempt <= 5; attempt++)
            {
                await Set("phone.reset");
                opened = await Result();
                if (opened == "reset" || !opened.Contains("429")) break;
                notes.Add($"the staging relay refused a new inbox ({opened}); asked again in 40 s (attempt {attempt})");
                await Task.Delay(40000);
            }
            Check(opened == "reset", "a new test inbox on the staging relay: " + opened);
            var inbox = JObject.Parse(await EditionGet(c, windowId, "phone.inbox"));
            Check(((string?)inbox["where"] ?? "").StartsWith(stagingRelay), "the inbox is on the staging relay: " + inbox);
            foreach (var name in phoneNames)
            {
                await Set("phone.addTestPhone", name ?? "");
                var phone = await Result();
                Check(phone.Length == 26, "a test phone in the inbox: " + phone);
                phones.Add(phone);
            }
            await body(c, windowId, window, heading, phones, Set);
        }
        finally
        {
            try { await Set("phone.closeDialog"); } catch { }
            try { await c.Call("test.dialog.press", new { windowId, button = "close" }); } catch { }
            try { await CloseMenus(); } catch { }
            foreach (var phone in phones)
            {
                try { await Set("phone.removeTestPhone", phone); await Result(); }
                catch (Exception ex) { notes.Add("test phone not removed: " + ex.Message); }
            }
            try { await Set("phone.relay", ""); } catch { }
            try { await Set("phone.reset"); await Result(); } catch (Exception ex) { notes.Add("back to the build's relay: " + ex.Message); }
            try { await c.Call("document.close", new { documentId = id }); } catch { }
        }
    }

    /// <summary>Phone reading's dialog closed as its Close button does - asked again when a phone just added keeps it
    /// busy a moment (PR49, job 912).</summary>
    private static async Task CloseDialogs(IntPtr window, Func<string, string, Task> set)
    {
        for (var i = 0; i < 3 && FindIn(window, "PhoneWhere") != null; i++)
        {
            await set("phone.closeDialog", "");
            if (await Eventually(() => Task.FromResult(FindIn(window, "PhoneWhere") == null), 8000, 300)) return;
        }
        await WaitGone(window, "PhoneWhere", 2000);
    }

    private static async Task<string> PhoneRowText(IntPtr window, string phone, Func<string, bool> until, int ms = 20000)
    {
        var text = "";
        await Eventually(() => Task.FromResult(until(text = FindIn(window, "PhoneRow-" + phone)?.Current.Name ?? "")), ms, 300);
        return text;
    }

    private static async Task OpenPhoneDialog(IntPtr window)
    {
        await ClickInPopup(window, await MenuEntry(window, "MenuBarFileItem", "ExportSubMenu", "PhoneReading"));
        await WaitFor(window, "PhoneListHeading", 15000);
    }

    /// <summary>The test host's view of what the relay lists to a test phone (its own token): object ids.</summary>
    private static async Task<List<string>> VisibleTo(Client c, string windowId, string phone)
    {
        await c.Call("test.edition.set", new { windowId, name = "phone.visibleTo", value = phone });
        var said = "";
        await Eventually(async () => (said = await EditionGet(c, windowId, "phone.testPhone")) != "", 30000, 300);
        Check(said.StartsWith("["), $"the relay lists {phone[..4]}'s objects: " + said);
        return JArray.Parse(said).Select(t => (string)t!).ToList();
    }

    /// <summary>The dialog of phones (Send to chosen phones…), its list filled again behind it, these unticked, Send.</summary>
    private static async Task PickAndSend(IntPtr window, Func<string, string, Task> set, IEnumerable<string> untick, Func<Task>? beforeSend = null)
    {
        await set("phone.pick", "");
        await WaitFor(window, "PhonePickSend", 15000);
        // Its list looked at again behind it (a name or a phone that came since): settled before clicking.
        await Task.Delay(2500);
        if (beforeSend != null) await beforeSend();
        foreach (var phone in untick) await Click(window, await WaitFor(window, "PhonePick-" + phone, 5000));
        await Task.Delay(300);
        await Click(window, await WaitFor(window, "PhonePickSend", 5000));
    }

    private static async Task<string> SentNotice(IntPtr window, string heading, int ms = 90000)
    {
        var text = "";
        await Eventually(() => Task.FromResult((text = FindIn(window, "PhoneSentNoticeText")?.Current.Name ?? "").Contains(heading)), ms, 300);
        return text;
    }

    /// <summary>PR46: a phone without a record shows as "Phone XXXX"; once it uploads one, by its name (fetched because the
    /// record's SHA-256 in the list changed); one that joins with its record shows by its name at once; Remove says the name.</summary>
    private static Task PR46(List<string> notes) => OnStaging("PR46", notes, new string?[] { null, "PR46 Pixel" }, async (c, windowId, window, heading, phones, set) =>
    {
        var (plain, named) = (phones[0], phones[1]);
        await OpenPhoneDialog(window);
        var fallback = "Phone " + plain[..4].ToUpperInvariant();
        var row = await PhoneRowText(window, plain, t => t.StartsWith(fallback));
        notes.Add("no record: " + row);
        Check(row.StartsWith(fallback + ", last seen "), $"a phone with no record shows as \"{fallback}\": " + row);
        var namedRow = await PhoneRowText(window, named, t => t.StartsWith("PR46 Pixel"));
        Check(namedRow.StartsWith("PR46 Pixel, last seen "), "a phone with its record shows by its name: " + namedRow);
        notes.Add("shot, names: " + Screenshot("PR46-1-names"));
        await set("phone.closeDialog", "");
        await WaitGone(window, "PhoneWhere", 5000);

        // The first one uploads its record now (as a phone updated to 0.9.19 does at its next pull).
        await set("phone.testRecord", new JObject { ["device"] = plain, ["name"] = "  Kitchen　tablet " }.ToString());
        Check(await EditionGet(c, windowId, "phone.testPhone") is var r && (r == "recorded" || r == "") , "the record uploaded");
        await Eventually(async () => await EditionGet(c, windowId, "phone.testPhone") == "recorded", 20000, 300);
        await OpenPhoneDialog(window);
        row = await PhoneRowText(window, plain, t => t.StartsWith("Kitchen"));
        notes.Add("after its record: " + row);
        Check(row.StartsWith("Kitchen　tablet, last seen "), "after it uploads its record the phone shows by its name (trimmed): " + row);
        var records = JObject.Parse(await EditionGet(c, windowId, "phone.records"));
        Check((string?)records[plain]?["name"] == "Kitchen　tablet" && ((string?)records[plain]?["sha"])?.Length == 64,
            "the state keeps its name and the record's SHA-256: " + records[plain]);
        // The log is written in batches: its line of this read waited for first.
        await Eventually(() => Task.FromResult(LogLines($"phone {plain[..4]}'s record read").Count > 0), 15000, 500);
        await Task.Delay(3000);
        var logged = LogLines($"phone {plain[..4]}'s record read").Count;
        await set("phone.closeDialog", "");
        await WaitGone(window, "PhoneWhere", 5000);
        await OpenPhoneDialog(window);
        await PhoneRowText(window, plain, t => t.StartsWith("Kitchen"));
        await Task.Delay(5000);
        Check(LogLines($"phone {plain[..4]}'s record read").Count == logged, "the record is not fetched again while its SHA-256 is the same");
        notes.Add("shot, the name from its record: " + Screenshot("PR46-2-record-name"));

        // Removed: said by its name.
        await Click(window, await WaitFor(window, "PhoneRemove-" + named, 5000));
        var said = "";
        await Eventually(() => Task.FromResult((said = PhoneStatusText(window)).Contains("PR46 Pixel")), 30000, 300);
        notes.Add("removed: " + said);
        Check(said.Contains("PR46 Pixel is removed"), "the removal is said by the phone's name: " + said);
        phones.Remove(named);
    });

    /// <summary>PR47: Send to chosen phones… with two phones: one ticked off, sent - the notice says to whom, the relay lists
    /// it to the chosen phone and not to the other; Send to phone (all) after it reaches both, and the one-click default is
    /// unchanged.</summary>
    private static Task PR47(List<string> notes) => OnStaging("PR47", notes, new string?[] { "PR47 Alpha", "PR47 Beta" }, async (c, windowId, window, heading, phones, set) =>
    {
        var (alpha, beta) = (phones[0], phones[1]);
        // The names known (the dialog lists them), then the File menu offers the choice.
        await OpenPhoneDialog(window);
        await PhoneRowText(window, beta, t => t.StartsWith("PR47 Beta"));
        await set("phone.closeDialog", "");
        await WaitGone(window, "PhoneWhere", 5000);
        var entry = await MenuEntry(window, "MenuBarFileItem", "ExportSubMenu", "SendToChosenPhones");
        Check(entry != null, "File > Export has Send to chosen phones… with two phones");
        await CloseMenus();

        await set("phone.pick", "");
        await WaitFor(window, "PhonePickSend", 15000);
        await Task.Delay(2500);
        var a = FindIn(window, "PhonePick-" + alpha)?.Current.Name ?? "";
        var b = FindIn(window, "PhonePick-" + beta)?.Current.Name ?? "";
        notes.Add($"the dialog of phones: {a} | {b}");
        Check(a == "PR47 Alpha" && b == "PR47 Beta", "the dialog of phones lists them by name");
        Check(FindIn(window, "PhonePickWhy") is not { } why || why.Current.IsOffscreen || why.Current.Name.Length == 0, "the staging relay can send to chosen phones: nothing said against it");
        notes.Add("shot, the dialog of phones: " + Screenshot("PR47-1-pick"));
        await Click(window, await WaitFor(window, "PhonePick-" + beta, 5000));
        await Task.Delay(300);
        await Click(window, await WaitFor(window, "PhonePickSend", 5000));
        var text = await SentNotice(window, heading);
        notes.Add("sent: " + text);
        Check(text.Contains("Only to: PR47 Alpha"), "the notice says it went to the chosen phone only: " + text);
        var sent = await EditionGet(c, windowId, "phone.lastSent");
        Check(sent.Length == 26, "an object sent: " + sent);
        Check((await VisibleTo(c, windowId, alpha)).Contains(sent), "the chosen phone sees it on the relay");
        Check(!(await VisibleTo(c, windowId, beta)).Contains(sent), "the other phone does not see it");
        notes.Add("shot, sent to one: " + Screenshot("PR47-2-sent"));

        // Send to phone, as before: every phone (no list), the earlier one for Alpha replaced (it goes to all it went to).
        await Click(window, await WaitFor(window, "SendToPhoneStatus", 10000));
        await Eventually(async () => await EditionGet(c, windowId, "phone.lastSent") != sent, 90000, 300);
        var all = await EditionGet(c, windowId, "phone.lastSent");
        text = await SentNotice(window, heading);
        Check(!text.Contains("Only to"), "the one-click send names no phones: " + text);
        Check((await VisibleTo(c, windowId, alpha)).Contains(all) && (await VisibleTo(c, windowId, beta)).Contains(all), "the one-click send reaches both phones");
        Check(!(await VisibleTo(c, windowId, alpha)).Contains(sent), "the version for Alpha alone is replaced by the one for every phone");
    });

    /// <summary>PR48: a chosen phone removed from the inbox behind this PC's back (409 unknown_recipients): the phones listed
    /// again, it dropped and the rest sent to, the notice saying so; when it was the only one chosen, nothing is sent and
    /// the message names it.</summary>
    private static Task PR48(List<string> notes) => OnStaging("PR48", notes, new string?[] { "PR48 One", "PR48 Two", "PR48 Three" }, async (c, windowId, window, heading, phones, set) =>
    {
        var (one, two, three) = (phones[0], phones[1], phones[2]);
        async Task RevokeBehind(string phone)
        {
            await set("phone.revokeBehind", phone);
            await Eventually(async () => await EditionGet(c, windowId, "phone.testPhone") != "", 30000, 300);
            Check(await EditionGet(c, windowId, "phone.testPhone") == "revoked", $"{phone[..4]} removed on the relay behind the PC's back");
        }
        await OpenPhoneDialog(window);
        await PhoneRowText(window, three, t => t.StartsWith("PR48 Three"));
        await set("phone.closeDialog", "");
        await WaitGone(window, "PhoneWhere", 5000);

        // One and Two chosen; Two leaves while the dialog is up.
        await PickAndSend(window, set, new[] { three }, () => RevokeBehind(two));
        var text = await SentNotice(window, heading);
        notes.Add("sent after 409: " + text);
        Check(text.Contains("Only to: PR48 One") && !text.Contains("Only to: PR48 One, PR48 Two"), "sent to the phone left: " + text);
        Check(text.Contains("Not to PR48 Two"), "the notice says the one that left: " + text);
        Check(LogLines("chosen phone(s) not in the inbox any more").Count > 0, "the 409 path was taken (log)");
        var sent = await EditionGet(c, windowId, "phone.lastSent");
        Check((await VisibleTo(c, windowId, one)).Contains(sent) && !(await VisibleTo(c, windowId, three)).Contains(sent), "One has it, Three not");
        phones.Remove(two);

        // Only Three chosen, and it leaves: nothing sent, said by its name.
        await PickAndSend(window, set, new[] { one }, () => RevokeBehind(three));
        string? message = null;
        await Eventually(async () =>
        {
            try { message = (string?)(await c.Call("test.dialog.press", new { windowId, button = "none" }))["content"]; }
            catch (Exception) { }
            return !string.IsNullOrEmpty(message);
        }, 60000, 500);
        notes.Add("none left: " + message);
        notes.Add("shot, none left: " + Screenshot("PR48-1-none-left"));
        Check(message != null && message.Contains("PR48 Three") && message.Contains("nothing was sent"), "the message names the phone and says nothing was sent: " + message);
        Check(await EditionGet(c, windowId, "phone.lastSent") == sent, "nothing more was sent");
        await c.Call("test.dialog.press", new { windowId, button = "close" });
        phones.Remove(three);
    });

    /// <summary>PR49: own storage (the test WsgiDAV, the stand-in phone): the smaller QR code (TLP2:L:) when switched on,
    /// remembered, read by the stand-in (paired, listed by name); the JSON form when switched off; with a phone whose
    /// record does not say "to" no choice is offered and the dialog names it; once it says "to", a document sent to one
    /// phone has "to" in its marker and only that phone takes it.</summary>
    private static async Task PR49(List<string> notes)
    {
        using var c = await Session("e2e PR49");
        var run = Guid.NewGuid().ToString("N").Substring(0, 8);
        var heading = $"PR49 for one {run}";
        var id = await Open(c, Fixture($"pr49-{run}.md", $"# {heading}\n\nown storage, one phone\n"));
        var windowId = await WindowIdOf(c, id);
        var window = await WindowOf(windowId, c);
        var folder = $"e2e/pr49-{run}/";
        var storage = new { t = "webdav", url = DavUrl, dir = folder, user = DavUser, pass = DavPass };
        async Task Set(string name, string value = "") => await c.Call("test.edition.set", new { windowId, name, value });
        try
        {
            await Set("phone.consent", "given");
            await Set("phone.storage", new JObject { ["kind"] = "webdav", ["url"] = DavUrl, ["folder"] = folder, ["user"] = DavUser, ["secret"] = DavPass, ["name"] = $"PR49 dav {run}" }.ToString());
            await Eventually(async () => (await EditionGet(c, windowId, "phone.testPhone")) != "", 30000, 300);
            Check(await EditionGet(c, windowId, "phone.testPhone") == "reset", "own storage set");

            string? alphaId = null;
            async Task<string> ShowQr(bool compact)
            {
                await Set("phone.pairing");
                // No phone yet: straight to the passphrase; with phones the list first ("idle" is also what it shows while
                // it loads), Add phone then.
                if (!await Eventually(async () => await EditionGet(c, windowId, "phone.mode") == "passphrase" || FindIn(window, "PhoneRemove-" + (alphaId ?? "-")) != null, 15000, 300)
                    || await EditionGet(c, windowId, "phone.mode") != "passphrase")
                    await Click(window, await WaitFor(window, "PhoneAdd", 10000));
                await WaitFor(window, "PhoneQrPassphrase", 10000);
                var before = await EditionGet(c, windowId, "phone.qrText");
                await Set("phone.storageSecret", "qr:pr49 passphrase");
                await Click(window, await WaitFor(window, "PhoneQrShow"));
                var qr = "";
                await Eventually(async () => (qr = await EditionGet(c, windowId, "phone.qrText")).Length > 0 && qr != before, 20000, 300);
                var box = await WaitFor(window, "PhoneQrCompact", 5000);
                var on = ((TogglePattern)box.GetCurrentPattern(TogglePattern.Pattern)).Current.ToggleState == ToggleState.On;
                if (on != compact)
                {
                    before = qr;
                    await Click(window, box);
                    await Eventually(async () => (qr = await EditionGet(c, windowId, "phone.qrText")) != before, 20000, 300);
                }
                return qr;
            }

            var small = await ShowQr(true);
            notes.Add($"the smaller code: {small.Length} characters");
            Check(small.StartsWith("TLP2:L:"), "switched on: the smaller code TLP2:L: " + small[..Math.Min(12, small.Length)]);
            Check(small.Skip(7).All(ch => "0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZ $%*+-./:".Contains(ch)), "all in the QR code's alphanumeric characters");
            notes.Add("shot, the smaller QR code: " + Screenshot("PR49-1-compact-qr"));
            await Click(window, await WaitFor(window, "PhoneQrLarger"));
            var large = await WaitFor(window, "PhoneQrLargeImage", 10000);
            await Task.Delay(800);
            Check(large.Current.BoundingRectangle.Width > 300, "the smaller code enlarges too: " + large.Current.BoundingRectangle.Width);
            notes.Add("shot, the smaller code enlarged: " + Screenshot("PR49-2-compact-large"));
            Chord("Esc");
            await WaitGone(window, "PhoneQrLargeImage", 5000);
            var alpha = (string)(await Standin("join", new { qr = small, passphrase = "pr49 passphrase", name = "PR49 Alpha", features = new[] { "to" } }))["device"]!;
            alphaId = alpha;
            var row = await PhoneRowText(window, alpha, t => t.Contains("PR49 Alpha"));
            Check(row.Contains("PR49 Alpha"), "the stand-in phone read the smaller code and is listed by its name: " + row);
            await CloseDialogs(window, Set);

            // Remembered: the next QR code is the smaller one at once; switched off, the JSON form (an older phone's).
            var again = await ShowQr(true);
            Check(again.StartsWith("TLP2:L:"), "the choice is remembered");
            // One dialog at a time: the next is opened afresh (a second one waits behind the first, job 913).
            await CloseDialogs(window, Set);
            var json = await ShowQr(false);
            Check(json.StartsWith("typeleaf-pair:1:"), "switched off: the JSON form: " + json[..Math.Min(16, json.Length)]);
            var beta = (string)(await Standin("join", new { qr = json, passphrase = "pr49 passphrase", name = "PR49 Beta" }))["device"]!;
            await PhoneRowText(window, beta, t => t.Contains("PR49 Beta"));
            await CloseDialogs(window, Set);

            // Beta's record says nothing of "to" (a phone before 0.9.19): it takes every document - ticked and greyed, named
            // under the list - and Alpha can still be chosen (before 2026-12-21 one such phone greyed them all).
            var listed = await c.Call("phone.list", new { refresh = false });
            notes.Add("phone.list with an older phone: canChoose " + listed["canChoose"] + ", chooseNote " + listed["chooseNote"]);
            Check((bool?)listed["canChoose"] == true && ((string?)listed["chooseNote"] ?? "").Contains("PR49 Beta"), "phone.list: a choice, and the note names the older phone");
            await Set("phone.pick");
            var why = "";
            await Eventually(() => Task.FromResult((why = FindIn(window, "PhonePickWhy")?.Current.Name ?? "").Contains("PR49 Beta")), 20000, 300);
            notes.Add("with an older phone: " + why);
            notes.Add("shot, an older phone among them: " + Screenshot("PR49-3-older-phone"));
            Check(why.Contains("PR49 Beta") && !why.Contains("PR49 Alpha"), "the dialog names the phone that takes every document: " + why);
            var betaBox = await WaitFor(window, "PhonePick-" + beta, 5000);
            Check(!betaBox.Current.IsEnabled && ((TogglePattern)betaBox.GetCurrentPattern(TogglePattern.Pattern)).Current.ToggleState == ToggleState.On, "the older phone: ticked, and it cannot be unticked");
            var alphaBox = await WaitFor(window, "PhonePick-" + alpha, 5000);
            Check(alphaBox.Current.IsEnabled, "the phone that reads \"to\" can be chosen");
            await Click(window, alphaBox);
            // Found afresh each time: the list is filled again when the phones have been listed behind it (the ticks kept).
            ToggleState AlphaState() { try { return FindIn(window, "PhonePick-" + alpha) is { } e ? ((TogglePattern)e.GetCurrentPattern(TogglePattern.Pattern)).Current.ToggleState : ToggleState.Indeterminate; } catch (ElementNotAvailableException) { return ToggleState.Indeterminate; } }
            Check(await Eventually(() => Task.FromResult(AlphaState() == ToggleState.Off), 5000, 200), "Alpha unticked");
            Check((await WaitFor(window, "PhonePickSend", 5000)).Current.IsEnabled, "Alpha unticked: Send still offered (Beta is ticked)");
            await Set("phone.closeDialog");
            await Task.Delay(800);

            // Beta updated (its record now says "to"): Alpha only.
            await Standin("record", new { device = beta, features = new[] { "to" } });
            await PickAndSend(window, Set, new[] { beta });
            var text = await SentNotice(window, heading);
            notes.Add("sent: " + text);
            Check(text.Contains("Only to: PR49 Alpha"), "sent to Alpha only: " + text);
            var files = await StorageFiles(storage);
            var markers = files.Where(f => f.StartsWith("objects/") && f.EndsWith(".json")).ToList();
            Check(markers.Count == 1, "one object on the storage: " + string.Join(", ", files));
            var gotBeta = (JArray)(await Standin("receive", new { device = beta }))["received"]!;
            Check(gotBeta.Count == 0, "Beta skips it (not for it): " + gotBeta);
            var gotAlpha = (JArray)(await Standin("receive", new { device = alpha }))["received"]!;
            Check(gotAlpha.Count == 1 && (string?)gotAlpha[0]["title"] == heading, "Alpha receives it: " + gotAlpha);
            var marker = JObject.Parse((string)(await Standin("get", new { storage, path = markers[0] }))["text"]!);
            notes.Add("the marker: " + marker.ToString(Newtonsoft.Json.Formatting.None));
            Check(marker["to"] is JArray to && to.Count == 1 && (string?)to[0] == alpha, "its marker says it is for Alpha only");
        }
        finally
        {
            try { await Set("phone.closeDialog"); } catch { }
            try { await c.Call("test.dialog.press", new { windowId, button = "close" }); } catch { }
            // The JSON form again, as by default (the other cases read it).
            try { await Set("phone.qrCompact", "off"); } catch { }
            try { await Set("phone.reset"); await Eventually(async () => (await EditionGet(c, windowId, "phone.testPhone")) != "", 60000, 300); } catch { }
            try { await c.Call("document.close", new { documentId = id }); } catch { }
        }
    }
}

internal static partial class Program
{
    /// <summary>
    /// PR50 (the own-storage simulation's G1, Jianguoyun 2026-12-05): a document sent through own storage (the test
    /// WsgiDAV) and acknowledged by the stand-in phone, nothing more sent - opening Phone reading (File > Export, real
    /// clicks) cleans it up: its content, marker and ack are gone from the server.
    /// </summary>
    private static async Task PR50(List<string> notes)
    {
        using var c = await Session("e2e PR50");
        var run = Guid.NewGuid().ToString("N").Substring(0, 8);
        var heading = $"PR50 acknowledged {run}";
        var id = await Open(c, Fixture($"pr50-{run}.md", $"# {heading}\n\nread on the phone, then nothing more sent\n"));
        var windowId = await WindowIdOf(c, id);
        var window = await WindowOf(windowId, c);
        var folder = $"e2e/pr50-{run}/";
        var storage = new { t = "webdav", url = DavUrl, dir = folder, user = DavUser, pass = DavPass };
        async Task Set(string name, string value = "") => await c.Call("test.edition.set", new { windowId, name, value });
        try
        {
            await Set("phone.consent", "given");
            await Set("phone.storage", new JObject { ["kind"] = "webdav", ["url"] = DavUrl, ["folder"] = folder, ["user"] = DavUser, ["secret"] = DavPass, ["name"] = $"PR50 dav {run}" }.ToString());
            await Eventually(async () => (await EditionGet(c, windowId, "phone.testPhone")) != "", 30000, 300);
            Check(await EditionGet(c, windowId, "phone.testPhone") == "reset", "own storage set");
            await Set("phone.pairing");
            await Eventually(async () => await EditionGet(c, windowId, "phone.mode") == "passphrase", 15000, 300);
            var before = await EditionGet(c, windowId, "phone.qrText");
            await Set("phone.storageSecret", "qr:pr50 passphrase");
            await Click(window, await WaitFor(window, "PhoneQrShow"));
            var qr = "";
            await Eventually(async () => (qr = await EditionGet(c, windowId, "phone.qrText")).Length > 0 && qr != before, 20000, 300);
            var phone = (string)(await Standin("join", new { qr, passphrase = "pr50 passphrase", name = "PR50 phone", features = new[] { "to" } }))["device"]!;
            await PhoneRowText(window, phone, t => t.Contains("PR50 phone"));
            await Set("phone.closeDialog");
            await WaitGone(window, "PhoneWhere", 5000);

            await SendShown(c, window, id, heading);
            var got = (JArray)(await Standin("receive", new { device = phone }))["received"]!;
            Check(got.Count == 1 && (string?)got[0]["title"] == heading, "the stand-in phone receives and acknowledges it: " + got);
            var files = await StorageFiles(storage);
            notes.Add("after the ack: " + string.Join(", ", files.Where(f => !f.StartsWith("devices/"))));
            Check(files.Any(f => f.StartsWith("objects/")) && files.Any(f => f.StartsWith("acks/")), "the object and its ack are on the server, nothing else sent");

            // Phone reading opened as a person does: File > Export > Phone reading….
            await ClickInPopup(window, await MenuEntry(window, "MenuBarFileItem", "ExportSubMenu", "PhoneReading"));
            await WaitFor(window, "PhoneListHeading", 15000);
            var gone = await Eventually(async () => !(await StorageFiles(storage)).Any(f => f.StartsWith("objects/") || f.StartsWith("acks/")), 30000, 1000);
            files = await StorageFiles(storage);
            notes.Add("after the dialog opened: " + string.Join(", ", files));
            notes.Add("shot, the dialog after its clean-up: " + Screenshot("PR50-1-cleaned"));
            Check(gone, "opening the dialog cleaned up the acknowledged object, its marker and ack: " + string.Join(", ", files));
            Check(files.Contains("tlm-inbox.json") && files.Count(f => f.StartsWith("devices/")) == 4, "the inbox and its devices stay: " + string.Join(", ", files));
            Check(LogLines("own storage cleaned up (the dialog opened").Count > 0 || await Eventually(() => Task.FromResult(LogLines("own storage cleaned up (the dialog opened").Count > 0), 15000, 1000),
                "the log says the dialog's clean-up");
        }
        finally
        {
            try { await Set("phone.closeDialog"); } catch { }
            try { await Set("phone.reset"); await Eventually(async () => (await EditionGet(c, windowId, "phone.testPhone")) != "", 60000, 300); } catch { }
            try { await c.Call("document.close", new { documentId = id }); } catch { }
        }
    }
}

internal static partial class Program
{
    /// <summary>
    /// PR51 (the real check's BUG2, 2026-12-06): on own storage a phone finishes pairing after Phone reading stopped
    /// watching (the dialog closed with the QR code up); this PC's state still knows no phone. Send to phone from the
    /// status bar (real click) looks once, finds it and sends - no "No phone added yet" - and the stand-in phone receives
    /// the document.
    /// </summary>
    private static async Task PR51(List<string> notes)
    {
        using var c = await Session("e2e PR51");
        var run = Guid.NewGuid().ToString("N").Substring(0, 8);
        var heading = $"PR51 after a late join {run}";
        var id = await Open(c, Fixture($"pr51-{run}.md", $"# {heading}\n\nthe phone joined after the dialog stopped looking\n"));
        var windowId = await WindowIdOf(c, id);
        var window = await WindowOf(windowId, c);
        var folder = $"e2e/pr51-{run}/";
        async Task Set(string name, string value = "") => await c.Call("test.edition.set", new { windowId, name, value });
        try
        {
            await Set("phone.consent", "given");
            await Set("phone.qrCompact", "off");
            await Set("phone.storage", new JObject { ["kind"] = "webdav", ["url"] = DavUrl, ["folder"] = folder, ["user"] = DavUser, ["secret"] = DavPass, ["name"] = $"PR51 dav {run}" }.ToString());
            await Eventually(async () => (await EditionGet(c, windowId, "phone.testPhone")) != "", 30000, 300);
            Check(await EditionGet(c, windowId, "phone.testPhone") == "reset", "own storage set");
            await Set("phone.pairing");
            await Eventually(async () => await EditionGet(c, windowId, "phone.mode") == "passphrase", 15000, 300);
            var before = await EditionGet(c, windowId, "phone.qrText");
            await Set("phone.storageSecret", "qr:pr51 passphrase");
            await Click(window, await WaitFor(window, "PhoneQrShow"));
            var qr = "";
            await Eventually(async () => (qr = await EditionGet(c, windowId, "phone.qrText")).Length > 0 && qr != before, 20000, 300);
            // The dialog closed before the phone joins: nothing is watching for it any more.
            await CloseDialogs(window, Set);
            Check(await Eventually(async () => await EditionGet(c, windowId, "phone.watchers") == "0", 8000), "nothing watching once the dialog is closed");
            var phone = (string)(await Standin("join", new { qr, passphrase = "pr51 passphrase", name = "PR51 late phone", features = new[] { "to" } }))["device"]!;
            notes.Add("the stand-in phone joined after the dialog closed: " + phone[..6]);

            await Click(window, await WaitFor(window, "SendToPhoneStatus", 10000));
            var text = "";
            var sent = await Eventually(() => Task.FromResult((text = FindIn(window, "PhoneSentNoticeText")?.Current.Name ?? "").Contains(heading)), 60000, 300);
            notes.Add("after the click: " + (sent ? text : "no sent notice; dialog: " + (FindIn(window, "PhoneSendAfter")?.Current.Name ?? "none")));
            notes.Add("shot, after the send: " + Screenshot("PR51-1-sent"));
            Check(sent, "the status bar's send reaches the phone that joined late: " + text);
            Check(FindIn(window, "PhoneSendAfter") == null, "no \"No phone added yet\"");
            Check(LogLines("phones found that this PC had not noted yet").Count > 0 || await Eventually(() => Task.FromResult(LogLines("phones found that this PC had not noted yet").Count > 0), 15000, 1000),
                "the log says the phones were looked for and found");
            var got = (JArray)(await Standin("receive", new { device = phone }))["received"]!;
            Check(got.Count == 1 && (string?)got[0]["title"] == heading, "the stand-in phone receives it: " + got);
        }
        finally
        {
            try { await Set("phone.closeDialog"); } catch { }
            try { await c.Call("test.dialog.press", new { windowId, button = "close" }); } catch { }
            try { await Set("phone.reset"); await Eventually(async () => (await EditionGet(c, windowId, "phone.testPhone")) != "", 60000, 300); } catch { }
            try { await c.Call("document.close", new { documentId = id }); } catch { }
        }
    }
}
