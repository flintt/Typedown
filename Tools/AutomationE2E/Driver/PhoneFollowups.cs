using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Automation;
using Newtonsoft.Json.Linq;

/// <summary>
/// PR44 (the real-click check of the packaged 1.4.5.9 on a test PC, 2026-12-05): (1) with the state file gone and the inbox's
/// keys kept, the status bar's icon said "no phone added yet" although the inbox had phones, and sent to them only
/// after that dialog was closed - now the relay is asked first and the document is sent; (2) "No phone added yet" stood
/// under "Loading…" for a second - now the list shows when it is known, and the loading line goes then; closing the
/// dialog logs no burst of aborted reads; (3) with the cloud storage Phone reading sent through removed, the dialog
/// said the settings were lost, beside an empty "Sends through your storage:" - now it names the storage removed and
/// Change… chooses another.
/// </summary>
internal static partial class Program
{
    private static bool SaysStorageRemoved(string text, string name) =>
        text.Contains(name) && (text.Contains("was removed") || text.Contains("已被移除"));

    private static async Task PR44(List<string> notes)
    {
        using var c = await Session("e2e PR44");
        var run = Guid.NewGuid().ToString("N").Substring(0, 8);
        var heading = $"PR44 {run}";
        var id = await Open(c, Fixture($"pr44-{run}.md", $"# {heading}\n\nrecovered and sent\n"));
        var windowId = await WindowIdOf(c, id);
        var window = await WindowOf(windowId, c);
        async Task Set(string hook, string value = "") => await c.Call("test.edition.set", new { windowId, name = hook, value });
        async Task<string> TestPhone() => await EditionGet(c, windowId, "phone.testPhone");
        string? phone = null;
        try
        {
            await Set("phone.consent", "given");
            await Set("phone.reset");
            await Eventually(async () => (await TestPhone()) != "", 30000, 300);
            await Set("phone.addTestPhone");
            await Eventually(async () => (await TestPhone()) is var t && (t.Length == 26 || t.StartsWith("error")), 30000, 300);
            phone = await TestPhone();
            Check(phone.Length == 26, "a test phone in the inbox: " + phone);

            // (1) The state file gone, the keys kept: the status bar's icon sends, no "no phone added yet".
            await Set("phone.forgetState");
            var clock = Stopwatch.StartNew();
            await Click(window, await WaitFor(window, "SendToPhoneStatus", 10000));
            var sentText = "";
            var askedForPhone = false;
            var sent = await Eventually(() =>
            {
                askedForPhone |= FindIn(window, "PhoneSendAfter") != null;
                sentText = FindIn(window, "PhoneSentNoticeText")?.Current.Name ?? "";
                return Task.FromResult(sentText.Contains(heading));
            }, 60000, 200);
            notes.Add($"recovered state: {(sent ? "sent" : "not sent")} after {clock.ElapsedMilliseconds} ms: {sentText}");
            Check(!askedForPhone, "no \"no phone added yet\" dialog for an inbox with a phone");
            Check(sent, "the document is sent to the inbox's phone: " + sentText);

            // (2) The dialog from the menu: the list and the loading line never at once; closing it logs no burst.
            await Task.Delay(1000);
            var abortedBefore = LogLines("Unable to read data from the transport connection").Count;
            await ClickInPopup(window, await MenuEntry(window, "MenuBarFileItem", "ExportSubMenu", "PhoneReading"));
            int both = 0, samples = 0;
            var listed = false;
            clock.Restart();
            while (clock.ElapsedMilliseconds < 6000)
            {
                var head = FindIn(window, "PhoneListHeading");
                var shown = head != null && !head.Current.IsOffscreen;
                var loading = FindIn(window, "PhoneLoading") != null;
                samples++;
                if (shown && loading) both++;
                if (shown && !listed) { listed = true; notes.Add($"the list after {clock.ElapsedMilliseconds} ms: {head!.Current.Name}"); }
                if (listed && clock.ElapsedMilliseconds > 3000) break;
                await Task.Delay(50);
            }
            Check(listed, "the dialog lists the phones");
            Check(both == 0, $"the list and \"Loading…\" never at once ({both} of {samples} looks)");
            await Set("phone.closeDialog");
            await WaitGone(window, "PhoneWhere", 5000);
            await Task.Delay(3000);
            var abortedAfter = LogLines("Unable to read data from the transport connection").Count;
            notes.Add($"aborted reads logged in full: {abortedAfter - abortedBefore}; plain lines: {LogLines("network: a connection's read ended by the app").Count}");
            Check(abortedAfter == abortedBefore, "closing the dialog logs no aborted-read exceptions");
            await Set("phone.removeTestPhone", phone);
            await Eventually(async () => (await TestPhone()) != "", 30000, 300);
            phone = null;

            // (3) Own storage, then its connection removed in Settings > Cloud storage.
            var name = $"PR44 dav {run}";
            await Set("phone.storage", new JObject
            {
                ["kind"] = "webdav", ["url"] = DavUrl, ["folder"] = $"e2e/pr44-{run}/", ["user"] = DavUser, ["secret"] = DavPass, ["name"] = name,
            }.ToString());
            await Eventually(async () => (await TestPhone()) != "", 30000, 300);
            Check(await TestPhone() == "reset", "own storage set: " + await TestPhone());
            await c.Call("test.window.navigate", new { windowId, route = "Settings/CloudStorage" });
            await Task.Delay(1500);
            var connection = ConnectionRow(window, name);
            Check(connection != null, "the connection is listed");
            await Click(window, await WaitFor(window, "CloudStorageRemove-" + connection, 5000));
            await Task.Delay(500);
            await c.Call("test.dialog.press", new { windowId, button = "primary" });
            await Eventually(() => Task.FromResult(ConnectionRow(window, name) == null), 10000, 300);
            Check(ConnectionRow(window, name) == null, "the connection is removed");
            await c.Call("test.window.navigate", new { windowId, route = "Main" });
            await Task.Delay(800);
            await ClickInPopup(window, await MenuEntry(window, "MenuBarFileItem", "ExportSubMenu", "PhoneReading"));
            var said = "";
            var told = await Eventually(() => Task.FromResult(SaysStorageRemoved(said = PhoneStatusText(window), name)), 10000, 200);
            var where = (await WaitFor(window, "PhoneWhere", 5000)).Current.Name;
            notes.Add("removed storage, the dialog says: " + said);
            notes.Add("removed storage, where: " + where);
            notes.Add("shot, storage removed: " + Screenshot("PR44-1-storage-removed"));
            Check(told, "the dialog names the storage removed: " + said);
            Check(where.Contains(name) && (where.Contains("removed") || where.Contains("已移除")), "the where line says it was removed: " + where);
            Check(!said.Contains("cannot be read") && !said.Contains("无法读取"), "not \"settings lost or cannot be read\"");
            await Click(window, await WaitFor(window, "PhoneStatusChange", 3000));
            var choose = await Eventually(() => Task.FromResult(FindIn(window, "PhoneWhereRelay") != null), 10000, 200);
            Check(choose, "Change… opens where documents go (another storage or the relay)");
            notes.Add("shot, where documents go: " + Screenshot("PR44-2-where"));
            await Set("phone.closeDialog");
        }
        finally
        {
            try { await Set("phone.closeDialog"); } catch { }
            try { await CloseMenus(); } catch { }
            try { if (phone is { Length: 26 }) await Set("phone.removeTestPhone", phone); } catch { }
            try
            {
                await Set("phone.reset");
                await Eventually(async () => (await TestPhone()) != "", 30000, 300);
            }
            catch (Exception ex) { notes.Add("not back to the relay: " + ex.Message); }
            try { await c.Call("test.window.navigate", new { windowId, route = "Main" }); } catch { }
            try { await c.Call("document.close", new { documentId = id }); } catch { }
        }
    }
}
