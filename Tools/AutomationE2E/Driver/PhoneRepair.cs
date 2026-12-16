using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;

/// <summary>
/// PR54 (the user on a clean test PC, 2026-12-06, Store 1.4.5.16 on the relay): a phone removed in Phone reading's dialog and
/// paired again at once with the QR code the same dialog shows - the PC said nothing and did not list it (it was only
/// there after reopening the dialog): the dialog's watcher took the removed phone for one it already knew. Now, on the
/// staging relay and on own storage (WsgiDAV): add a phone, Remove it in the dialog (real click), Add phone in the same
/// dialog, the stand-in phone joins with the same device id - the dialog says it is added (its name), the notice says
/// so, it is listed within seconds; the server keeps it (own storage: its record is not removed again when the dialog
/// opens next) and a document sent then reaches it.
/// </summary>
internal static partial class Program
{
    private static async Task<bool> AddedSaid(IntPtr window, string name, int ms = 15000) =>
        await Eventually(() => Task.FromResult(PhoneStatusText(window).Contains("The phone is added") && PhoneStatusText(window).Contains(name)), ms, 300);

    /// <summary>The dialog opened again (the hook, as File > Export > Phone reading… does; the menu's own clicks are
    /// PR28's), once the one before is gone.</summary>
    private static async Task ReopenPhoneDialog(IntPtr window, Func<string, string, Task> set)
    {
        await WaitGone(window, "PhoneWhere", 8000);
        await set("phone.pairing", "");
        // With no phone left it opens on the QR code, without the list's heading (job 962).
        await WaitFor(window, "PhoneWhere", 15000);
    }

    /// <summary>The relay QR code the dialog draws now is another one than [before] (the mode says "qr" before its code
    /// is there: joining at once took the last one, used already - redeem 401, job 965).</summary>
    private static async Task NewRelayCode(Client c, string windowId, string before)
    {
        var now = "";
        Check(await Eventually(async () => (now = await EditionGet(c, windowId, "phone.relayCode")).Length > 0 && now != before, 20000, 300),
            "a new relay code on the screen");
    }

    private static bool AddedNoticeShown(IntPtr window, string name) =>
        ((FindIn(window, "PhoneAddedNoticeText") ?? FindAnywhereInHost(window, "PhoneAddedNoticeText"))?.Current.Name ?? "").Contains(name);

    private static Task PR54(List<string> notes) => OnStaging("PR54", notes, new string?[] { "PR54 Pixel" }, async (c, windowId, window, heading, phones, set) =>
    {
        var phone = phones[0];
        // The relay: the dialog as a person opens it, the phone listed by its name.
        await OpenPhoneDialog(window);
        await PhoneRowText(window, phone, t => t.Contains("PR54 Pixel"));
        // The code shown last, before anything here can show another (the dialog shows one at once when its last phone goes).
        var codeBefore = await EditionGet(c, windowId, "phone.relayCode");
        await Click(window, await WaitFor(window, "PhoneRemove-" + phone, 10000));
        Check(await Eventually(() => Task.FromResult(FindIn(window, "PhoneRow-" + phone) == null), 15000, 300), "Remove takes it off the list");
        Check(await Eventually(() => Task.FromResult(LogLines("key changed after removing " + phone).Count > 0), 15000, 500), "the removal changed the key");
        var addedBefore = LogLines("phone(s) added").Count;

        // Add phone in the same dialog: a new QR code; the same phone joins by it (its device id kept, as the app's).
        if (await EditionGet(c, windowId, "phone.mode") != "qr")
            await Click(window, await WaitFor(window, "PhoneAdd", 10000));
        Check(await Eventually(async () => await EditionGet(c, windowId, "phone.mode") == "qr" && FindIn(window, "PhoneQrImage") != null, 20000, 300), "a QR code in the same dialog");
        await NewRelayCode(c, windowId, codeBefore);
        await set("phone.joinShown", new JObject { ["device"] = phone, ["name"] = "PR54 Pixel" }.ToString());
        var said = "";
        await Eventually(async () => (said = await EditionGet(c, windowId, "phone.testPhone")) != "", 30000, 300);
        Check(said == phone, "the same phone joined by the code shown: " + said);
        var t0 = DateTime.UtcNow;
        var listed = await Eventually(() => Task.FromResult(FindIn(window, "PhoneRow-" + phone) != null), 15000, 300);
        notes.Add($"relay: listed again after {(DateTime.UtcNow - t0).TotalSeconds:0.0} s; the dialog says: " + PhoneStatusText(window));
        notes.Add("shot, the relay's phone paired again: " + Screenshot("PR54-1-relay-again"));
        Check(listed, "the phone paired again is listed in the same dialog");
        Check(await AddedSaid(window, "PR54 Pixel"), "the dialog says it is added, by its name: " + PhoneStatusText(window));
        Check(AddedNoticeShown(window, "PR54 Pixel") || await Eventually(() => Task.FromResult(AddedNoticeShown(window, "PR54 Pixel")), 5000, 300), "the notice says it is added");
        Check(LogLines("phone(s) added").Count > addedBefore, "the log says a phone was added");
        await CloseDialogs(window, set);

        // The relay has it as a phone of the inbox: a document sent reaches it.
        await Click(window, await WaitFor(window, "SendToPhoneStatus", 10000));
        await SentNotice(window, heading);
        var objects = await VisibleTo(c, windowId, phone);
        Check(objects.Count >= 1, "the relay lists the document to the phone paired again: " + objects.Count);
        // Reopened: still listed. Removed again, the dialog closed and opened again, paired again from that one.
        await ReopenPhoneDialog(window, set);
        Check((await PhoneRowText(window, phone, t => t.Contains("PR54 Pixel"))).Contains("PR54 Pixel"), "reopened, the dialog lists it");
        codeBefore = await EditionGet(c, windowId, "phone.relayCode");
        await Click(window, await WaitFor(window, "PhoneRemove-" + phone, 10000));
        Check(await Eventually(() => Task.FromResult(FindIn(window, "PhoneRow-" + phone) == null), 15000, 300), "removed again");
        await CloseDialogs(window, set);
        await ReopenPhoneDialog(window, set);
        addedBefore = LogLines("phone(s) added").Count;
        if (await EditionGet(c, windowId, "phone.mode") != "qr")
            await Click(window, await WaitFor(window, "PhoneAdd", 10000));
        Check(await Eventually(async () => await EditionGet(c, windowId, "phone.mode") == "qr" && FindIn(window, "PhoneQrImage") != null, 20000, 300), "a QR code in the dialog opened again");
        await NewRelayCode(c, windowId, codeBefore);
        await set("phone.joinShown", new JObject { ["device"] = phone, ["name"] = "PR54 Pixel" }.ToString());
        await Eventually(async () => (said = await EditionGet(c, windowId, "phone.testPhone")) != "", 30000, 300);
        Check(said == phone, "joined again from the reopened dialog: " + said);
        Check(await Eventually(() => Task.FromResult(FindIn(window, "PhoneRow-" + phone) != null), 15000, 300), "after reopening: listed again");
        Check(await AddedSaid(window, "PR54 Pixel"), "after reopening: the dialog says it is added: " + PhoneStatusText(window));
        Check(LogLines("phone(s) added").Count > addedBefore, "after reopening: the log says a phone was added");
        await CloseDialogs(window, set);

        // Left as found on the relay before own storage's half (OnStaging removes only what is still listed).
        await set("phone.removeTestPhone", phone);
        await Eventually(async () => (await EditionGet(c, windowId, "phone.testPhone")) != "", 30000, 300);
        phones.Clear();
        await PR54Own(c, windowId, window, notes, set);
    });

    /// <summary>The same on own storage (WsgiDAV, the stand-in phone), in the same session.</summary>
    private static async Task PR54Own(Client c, string windowId, IntPtr window, List<string> notes, Func<string, string, Task> set)
    {
        var run = Guid.NewGuid().ToString("N").Substring(0, 8);
        var folder = $"e2e/pr54-{run}/";
        var storage = new { t = "webdav", url = DavUrl, dir = folder, user = DavUser, pass = DavPass };
        await set("phone.qrCompact", "off");
        await set("phone.storage", new JObject { ["kind"] = "webdav", ["url"] = DavUrl, ["folder"] = folder, ["user"] = DavUser, ["secret"] = DavPass, ["name"] = $"PR54 dav {run}" }.ToString());
        await Eventually(async () => (await EditionGet(c, windowId, "phone.testPhone")) != "", 30000, 300);
        Check(await EditionGet(c, windowId, "phone.testPhone") == "reset", "own storage set");

        async Task<string> ShowQr()
        {
            if (!await Eventually(async () => await EditionGet(c, windowId, "phone.mode") == "passphrase", 3000, 300))
                await Click(window, await WaitFor(window, "PhoneAdd", 15000));
            await WaitFor(window, "PhoneQrPassphrase", 10000);
            var before = await EditionGet(c, windowId, "phone.qrText");
            await set("phone.storageSecret", "qr:pr54 passphrase");
            await Click(window, await WaitFor(window, "PhoneQrShow"));
            var qr = "";
            await Eventually(async () => (qr = await EditionGet(c, windowId, "phone.qrText")).Length > 0 && qr != before, 20000, 300);
            return qr;
        }

        await set("phone.pairing", "");
        var first = await ShowQr();
        var phone = (string)(await Standin("join", new { qr = first, passphrase = "pr54 passphrase", name = "PR54 Own", features = new[] { "to" } }))["device"]!;
        await PhoneRowText(window, phone, t => t.Contains("PR54 Own"));
        await Click(window, await WaitFor(window, "PhoneRemove-" + phone, 10000));
        Check(await Eventually(() => Task.FromResult(FindIn(window, "PhoneRow-" + phone) == null), 15000, 300), "own storage: Remove takes it off the list");
        Check(await Eventually(async () => !(await StorageFiles(storage)).Any(f => f.Contains(phone)), 15000, 500), "own storage: Remove deletes its record");
        var addedBefore = LogLines("phone(s) added").Count;

        // Add phone in the same dialog; the same phone joins again (a new record, its "added" now).
        var second = await ShowQr();
        var again = (string)(await Standin("join", new { qr = second, passphrase = "pr54 passphrase", name = "PR54 Own", device = phone, features = new[] { "to" } }))["device"]!;
        Check(again == phone, "the stand-in joined with the same device id");
        var t0 = DateTime.UtcNow;
        var listed = await Eventually(() => Task.FromResult(FindIn(window, "PhoneRow-" + phone) != null), 20000, 300);
        notes.Add($"own storage: listed again after {(DateTime.UtcNow - t0).TotalSeconds:0.0} s; the dialog says: " + PhoneStatusText(window));
        notes.Add("shot, own storage's phone paired again: " + Screenshot("PR54-2-own-again"));
        Check(listed, "own storage: the phone paired again is listed in the same dialog");
        Check(await AddedSaid(window, "PR54 Own"), "own storage: the dialog says it is added, by its name: " + PhoneStatusText(window));
        Check(AddedNoticeShown(window, "PR54 Own") || await Eventually(() => Task.FromResult(AddedNoticeShown(window, "PR54 Own")), 5000, 300), "own storage: the notice says it is added");
        Check(LogLines("phone(s) added").Count > addedBefore, "own storage: the log says a phone was added");
        await CloseDialogs(window, set);

        // Reopened: kept (its record not taken for one back from a rename), still on the server; a send reaches it.
        await ReopenPhoneDialog(window, set);
        Check((await PhoneRowText(window, phone, t => t.Contains("PR54 Own"))).Contains("PR54 Own"), "own storage: reopened, the dialog lists it");
        await Task.Delay(3000);
        Check((await StorageFiles(storage)).Any(f => f == $"devices/{phone}.json"), "own storage: its record stays on the server");
        Check(LogLines("removed phone(s) had written their record again").Count == 0, "own storage: not removed again");
        await CloseDialogs(window, set);
        var heading = $"PR54 own {run}";
        var id = await Open(c, Fixture($"pr54-own-{run}.md", $"# {heading}\n\nto the phone paired again\n"));
        try
        {
            await SendShown(c, window, id, heading);
            var got = (JArray)(await Standin("receive", new { device = phone }))["received"]!;
            Check(got.Count == 1 && (string?)got[0]["title"] == heading, "own storage: the phone paired again receives it: " + got);
        }
        finally { try { await c.Call("document.close", new { documentId = id }); } catch { } }
    }
}

internal static partial class Program
{
    /// <summary>
    /// PR55 (the journeys' B4, 2026-12-06): Start over on the relay (staging) - the inbox left behind has its phones removed:
    /// the old phone is answered 401 there (it says the PC removed it, and paired again the new inbox takes its place, the
    /// phone app 0.9.20), the new inbox is a fresh one, and the log says so.
    /// </summary>
    private static Task PR55(List<string> notes) => OnStaging("PR55", notes, new string?[] { "PR55 Pixel" }, async (c, windowId, window, heading, phones, set) =>
    {
        var phone = phones[0];
        var before = JObject.Parse(await EditionGet(c, windowId, "phone.inbox"));
        var oldInbox = (string)before["inbox"]!;
        var url = (string)before["where"]!;
        async Task<string> StatusIn(string inbox)
        {
            await set("phone.statusIn", new JObject { ["url"] = url, ["inbox"] = inbox, ["device"] = phone }.ToString());
            var said = "";
            await Eventually(async () => (said = await EditionGet(c, windowId, "phone.testPhone")) != "", 30000, 300);
            return said;
        }
        Check(await StatusIn(oldInbox) == "200", "before: the phone lists the inbox");

        // On the relay Start over is offered when the inbox has a problem (PR43 reaches it with a hung credential
        // locker); done here as that offer does it.
        await set("phone.startOver", "");
        var done = "";
        await Eventually(async () => (done = await EditionGet(c, windowId, "phone.testPhone")) != "", 60000, 300);
        Check(done == "started", "started over: " + done);
        var after = "";
        Check(await Eventually(async () => (string?)JObject.Parse(after = await EditionGet(c, windowId, "phone.inbox"))["inbox"] != oldInbox, 20000, 500),
            "a new inbox: " + after);
        Check(((string?)JObject.Parse(after)["where"] ?? "").StartsWith(StagingRelay!), "still on the staging relay: " + after);
        Check(await Eventually(() => Task.FromResult(LogLines($"the inbox before the start over ({oldInbox}): 1 phone(s) removed").Count > 0), 30000, 500),
            "the log says the old inbox's phone was removed");
        var status = await StatusIn(oldInbox);
        notes.Add("the old phone in the old inbox after Start over: " + status);
        Check(status == "401", "the old phone is cut off there (401): " + status);
        // Gone with the old inbox: nothing for OnStaging to remove.
        phones.Clear();
    });
}
