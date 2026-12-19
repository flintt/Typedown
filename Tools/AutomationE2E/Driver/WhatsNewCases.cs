using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;

/// <summary>
/// WE01: "What's new" after an update (Services.WhatsNew). The version last seen is put back to an older one and the
/// test host started again, as an update leaves it: a card says the app was updated to this version; See what's new
/// opens the release's document in reading mode (letters typed do not change it; another tab is back in the reader's
/// mode); the next start shows nothing; No thanks closes the card and keeps the version as seen; turned off in
/// Settings > About, an update shows nothing; Help > What's new opens the document at any time. The test host says
/// what is new only while the case's file is in its test root (whats-new-armed.txt): the other cases' restarts never
/// see a card.
/// </summary>
internal static partial class Program
{
    private static async Task WE01(List<string> notes)
    {
        var armed = Path.Combine(testRoot, "whats-new-armed.txt");
        string current;
        bool enabledBefore;
        using (var c = await Session("e2e WE01"))
        {
            var first = await FirstWindowId(c);
            current = (string?)(await c.Call("test.settings.get", new { windowId = first, name = "WhatsNewSeen" }))["value"] ?? "";
            enabledBefore = (bool?)(await c.Call("test.settings.get", new { windowId = first, name = "ShowWhatsNew" }))["value"] ?? true;
            notes.Add("this build, as written at the start: " + current);
            Check(Version.TryParse(current, out _), "the start wrote this build's version down as seen: " + current);
        }
        var version = Version.Parse(current);
        var release = new Version(version.Major, version.Minor, Math.Max(version.Build, 0)).ToString(3);
        // The release before, as a trial of it: 1.4.7.0 after 1.4.6.2.
        var older = (version.Build > 0 ? new Version(version.Major, version.Minor, version.Build - 1, 2) : new Version(version.Major, Math.Max(0, version.Minor - 1), 9, 2)).ToString(4);

        async Task<Client> StartAs(string seen, bool on, string name)
        {
            using (var pre = await Session("e2e WE01 set"))
            {
                var w = await FirstWindowId(pre);
                await pre.Call("test.settings.set", new { windowId = w, name = "WhatsNewSeen", value = seen });
                await pre.Call("test.settings.set", new { windowId = w, name = "ShowWhatsNew", value = on });
            }
            await RestartHost(notes);
            return await Session(name);
        }
        async Task<JObject> Notices(Client c, string w) => (JObject)await c.Call("test.notices.state", new { windowId = w });
        async Task<bool> CardShown(Client c, string w) => ((JArray)(await Notices(c, w))["cards"]!).Any(k => (string?)k == "card:whatsNew");
        async Task<string> Seen(Client c, string w) => (string?)(await c.Call("test.settings.get", new { windowId = w, name = "WhatsNewSeen" }))["value"] ?? "";
        async Task<JToken?> WhatsNewDocument(Client c, string w) =>
            ((JArray)(await c.Call("document.list", new { windowId = w }))["documents"]!)
                .FirstOrDefault(d => ((string?)d["path"] ?? "").Contains(@"\whats-new\", StringComparison.OrdinalIgnoreCase));
        async Task<string> Mode(Client c, string w) => (string?)(await c.Call("window.getView", new { windowId = w }))["mode"] ?? "";

        File.WriteAllText(armed, "WE01");
        try
        {
            // 1. Updated: the card, with this release's number; See what's new opens the document in reading mode.
            using (var c = await StartAs(older, true, "e2e WE01 updated"))
            {
                var windowId = await FirstWindowId(c);
                var window = await WindowOf(windowId, c);
                await c.Call("window.setView", new { windowId, mode = "visual", bounds = new { x = 40, y = 40, width = 1300, height = 850 } });
                Check(await Eventually(() => CardShown(c, windowId), 15000, 250), "after the update the card shows: " + (await Notices(c, windowId)).ToString(Newtonsoft.Json.Formatting.None));
                var text = await WaitFor(window, "WhatsNewCardText", 5000);
                notes.Add("the card says: " + text.Current.Name);
                Check(text.Current.Name.Contains(release), $"the card names this release ({release}): {text.Current.Name}");
                Check(await Seen(c, windowId) == current, "shown, this version counts as seen: " + await Seen(c, windowId));
                var entry = ((JArray)(await Notices(c, windowId))["entries"]!).FirstOrDefault(e => (string?)e["key"] == "card:whatsNew");
                Check(entry != null && ((JArray)entry["actions"]!).Any(a => (string?)a == "NoticeWhatsNewShow"), "its line is in the notices list, with See what's new: " + entry?.ToString(Newtonsoft.Json.Formatting.None));
                Check(await WhatsNewDocument(c, windowId) == null, "the document is not opened by itself");
                await Task.Delay(500);
                notes.Add("shot, the card: " + Screenshot("WE01-1-card"));

                var docsBefore = ((JArray)(await c.Call("document.list", new { windowId }))["documents"]!).Count;
                await Click(window, await WaitFor(window, "WhatsNewCardShow", 3000));
                JToken? doc = null;
                Check(await Eventually(async () => (doc = await WhatsNewDocument(c, windowId)) != null, 10000, 200), "See what's new opened the document");
                var path = (string)doc!["path"]!;
                notes.Add("opened: " + path);
                Check(path.EndsWith(@"\whats-new.md", StringComparison.OrdinalIgnoreCase) || path.EndsWith(@"\whats-new.en.md", StringComparison.OrdinalIgnoreCase), "the Chinese or the English document: " + path);
                var documentId = (string)doc["documentId"]!;
                var body = (string?)(await Get(c, documentId))["text"] ?? "";
                Check(body.TrimStart('﻿').StartsWith("# ") && body.Length > 500, $"the whole document ({body.Length} characters): {body.Split('\n')[0]}");
                Check(await Eventually(async () => !await CardShown(c, windowId), 3000, 200), "the card went");
                Check(await Eventually(async () => await Mode(c, windowId) == "reading", 5000, 200), "the document is shown in reading mode: " + await Mode(c, windowId));
                await Task.Delay(1500);
                notes.Add("shot, the document: " + Screenshot("WE01-2-document"));
                // Letters typed into it change nothing (reading mode).
                await TypeIntoWindow(c, windowId, "zq");
                await Task.Delay(800);
                var after = (string?)(await Get(c, documentId))["text"] ?? "";
                Check(after == body, "letters typed did not change it");
                // Another document: the reader's own mode, visual; back to it, reading again.
                var other = await Open(c, Fixture("we01-other.md", "# WE01\n\nAnother document.\n"));
                Check(await Eventually(async () => await Mode(c, windowId) == "visual", 5000, 200), "another document is in the reader's mode (visual): " + await Mode(c, windowId));
                await c.Call("document.focus", new { documentId });
                Check(await Eventually(async () => await Mode(c, windowId) == "reading", 5000, 200), "back on the document, reading mode again");
                Check((bool?)(await c.Call("test.settings.get", new { windowId, name = "ShowWhatsNew" }))["value"] == true, "(still on)");
                try { await c.Call("document.close", new { documentId = other }); } catch { }
                await Task.Delay(300);
                await c.Call("document.close", new { documentId });
                Check(await Eventually(async () => await Mode(c, windowId) == "visual", 5000, 200), "closed, the window is in visual mode again: " + await Mode(c, windowId));
                notes.Add($"documents: {docsBefore} before, the document opened as one more");
            }

            // 2. The next start: nothing.
            await RestartHost(notes);
            using (var c = await Session("e2e WE01 second start"))
            {
                var windowId = await FirstWindowId(c);
                await Task.Delay(5000);
                Check(!await CardShown(c, windowId), "the second start shows no card");
                Check(await Seen(c, windowId) == current, "and the version seen is this one");
            }

            // 3. No thanks: the card goes, nothing opened, the version kept as seen.
            using (var c = await StartAs(older, true, "e2e WE01 no thanks"))
            {
                var windowId = await FirstWindowId(c);
                var window = await WindowOf(windowId, c);
                Check(await Eventually(() => CardShown(c, windowId), 15000, 250), "updated again, the card shows");
                await Click(window, await WaitFor(window, "WhatsNewCardDismiss", 3000));
                Check(await Eventually(async () => !await CardShown(c, windowId), 3000, 200), "No thanks closes the card");
                await Task.Delay(800);
                Check(await WhatsNewDocument(c, windowId) == null, "and opens nothing");
                Check(await Seen(c, windowId) == current, "this version is kept as seen");
                await c.Call("test.settings.flush", new { windowId });
            }
            await RestartHost(notes);
            using (var c = await Session("e2e WE01 after no thanks"))
            {
                var windowId = await FirstWindowId(c);
                await Task.Delay(5000);
                Check(!await CardShown(c, windowId), "after No thanks the next start shows nothing");
            }

            // 4. Turned off in Settings > About (a real click on its box): an update shows nothing, and is still written down.
            using (var c = await Session("e2e WE01 about"))
            {
                var windowId = await FirstWindowId(c);
                var window = await WindowOf(windowId, c);
                await c.Call("test.window.navigate", new { windowId, route = "Settings/About" });
                var box = await WaitFor(window, "ShowWhatsNewCheck", 8000);
                Check(FindIn(window, "WhatsNewButton") != null, "About has What's new");
                await Task.Delay(500);
                notes.Add("shot, About: " + Screenshot("WE01-3-about"));
                await Click(window, box);
                Check(await Eventually(async () => (bool?)(await c.Call("test.settings.get", new { windowId, name = "ShowWhatsNew" }))["value"] == false, 3000, 200), "its box clicked, the card is off");
                // What's new on the About page opens the document, back in the document area.
                await Click(window, FindIn(window, "WhatsNewButton")!);
                JToken? doc = null;
                Check(await Eventually(async () => (doc = await WhatsNewDocument(c, windowId)) != null, 10000, 200), "About > What's new opened the document");
                await c.Call("document.close", new { documentId = (string)doc!["documentId"]! });
                await c.Call("test.window.navigate", new { windowId, route = "Main" });
            }
            using (var c = await StartAs(older, false, "e2e WE01 off"))
            {
                var windowId = await FirstWindowId(c);
                await Task.Delay(5000);
                Check(!await CardShown(c, windowId), "turned off, an update shows no card");
                Check(await Seen(c, windowId) == current, "but this version is written down as seen");

                // 5. Help > What's new at any time.
                var window = await WindowOf(windowId, c);
                await Activate(window);
                await InvokeMenuBarItem(window, "WhatsNewItem");
                JToken? doc = null;
                Check(await Eventually(async () => (doc = await WhatsNewDocument(c, windowId)) != null, 10000, 200), "Help > What's new opened the document");
                Check(await Eventually(async () => await Mode(c, windowId) == "reading", 5000, 200), "in reading mode");
                await c.Call("document.close", new { documentId = (string)doc!["documentId"]! });
            }
        }
        finally
        {
            try { File.Delete(armed); } catch { }
            try
            {
                using var c = await Session("e2e WE01 cleanup");
                var w = await FirstWindowId(c);
                await c.Call("test.settings.set", new { windowId = w, name = "ShowWhatsNew", value = enabledBefore });
                await c.Call("test.settings.set", new { windowId = w, name = "WhatsNewSeen", value = current });
                await c.Call("window.setView", new { windowId = w, mode = "visual" });
            }
            catch (Exception e) { notes.Add("cleanup: " + e.Message.Split('\n')[0]); }
        }
    }
}
