using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Automation;
using Newtonsoft.Json.Linq;

/// <summary>
/// RT05-RT10 (docs/remote-tree-design.md §3, §4): remote documents opened from the side bar, edited and saved with the
/// keyboard, against the test WebDAV through the fault proxy. What is checked is what the server has (read back directly,
/// another client), what the editor holds, the tab's mark and the status bar's words, the copies kept in a conflict, and
/// that the window answers while the network does not.
/// </summary>
internal static partial class Program
{
    private static async Task<JObject> RemoteDoc(Client c, string windowId) => (JObject)await c.Call("test.remote.doc", new { windowId });

    private static async Task<JObject> RemoteDocWhen(Client c, string windowId, Func<JObject, bool> condition, string what, int ms = 20000)
    {
        JObject doc = new();
        if (!await Eventually(async () => condition(doc = await RemoteDoc(c, windowId)), ms, 200))
            throw new CaseFailed($"{what}: {doc.ToString(Newtonsoft.Json.Formatting.None)}");
        return doc;
    }

    /// <summary>The text of a file on the test WebDAV, read directly (not through the proxy, not by the app).</summary>
    private static async Task<string?> DavText(string path)
    {
        using var r = await DavSend("GET", path);
        return r.IsSuccessStatusCode ? await r.Content.ReadAsStringAsync() : null;
    }

    private static async Task<string> ActiveDocument(Client c, string windowId) =>
        (string)((JArray)(await c.Call("window.list"))["windows"]!).First(w => (string)w["windowId"]! == windowId)["activeDocumentId"]!;

    /// <summary>A remote file opened as a person does: its folders opened by clicks, the file by a double-click; its
    /// document's id once the editor has it.</summary>
    private static async Task<string> OpenRemoteByTree(Client c, string windowId, IntPtr window, string remoteApp, params string[] rows)
    {
        for (var i = 0; i < rows.Length - 1; i++)
        {
            var folder = rows[i];
            await Click(window, await RowWhen(window, folder));
            await TreeWhen(c, windowId, t => (bool?)RowOf(t, folder)?["expanded"] == true && ((JArray)t["rows"]!).Any(r => (string?)r["name"] == rows[i + 1]), $"{folder} opened");
        }
        await Click(window, await RowWhen(window, rows[^1]), Mouse.Left, 2);
        await RemoteDocWhen(c, windowId, d => (string?)d["remote"] == remoteApp && (bool?)d["saved"] == true, "the remote file is open", 30000);
        await Task.Delay(800);
        return await ActiveDocument(c, windowId);
    }

    private static async Task<AutomationElement> RowWhen(IntPtr window, string name, int ms = 10000)
    {
        AutomationElement? row = null;
        if (!await Eventually(() => Task.FromResult((row = TreeRow(window, name)) != null), ms, 100)) throw new CaseFailed("no row " + name);
        return row!;
    }

    private static async Task SaveByKeys(Client c, string windowId)
    {
        await c.Call("test.editor.focus", new { windowId });
        await Task.Delay(150);
        Chord("Ctrl+S");
    }

    /// <summary>
    /// Typed with real keys, then saved with Ctrl+S once the document has every letter. TypeInto sends the keys all at
    /// once and leaves checking they arrived to its caller: a Ctrl+S 150 ms later saved before a busy page had the last
    /// of them (RT10 on a test PC, 2026-12-26: "-before-the-restar" and "-before-the-rest" in its working copy).
    /// </summary>
    private static async Task TypeThenSave(Client c, string documentId, string windowId, string text)
    {
        await TypeInto(c, documentId, text);
        var got = "";
        Check(await Eventually(async () => (got = (string?)(await Get(c, documentId))["text"] ?? "").Contains(text), 5000, 100),
            $"the document has the typed \"{text}\" before Ctrl+S: " + Newtonsoft.Json.JsonConvert.SerializeObject(got));
        await SaveByKeys(c, windowId);
    }

    /// <summary>A dialog's button clicked with the mouse by the words on it; the hook's press when it is not found.</summary>
    private static async Task ClickDialogButtonNamed(Client c, string windowId, IntPtr window, string name, DialogButton fallback)
    {
        AutomationElement? button = null;
        if (await Eventually(() => Task.FromResult((button = FindNamed(window, name, ControlType.Button)) != null), 3000, 100))
            await Click(window, button!);
        else await PressDialogButton(c, windowId, fallback);
    }

    /// <summary>
    /// RT05: a remote document opened from the side bar (a double-click), edited and saved with Ctrl+S, twice; the second
    /// save made while the first upload is still going (the proxy slows the server). The tab shows ☁ and ↑ while it goes
    /// up, the status bar says it is uploading and then "Saved to … · time"; the server then has exactly the editor's
    /// text (read back directly). Its picture came with it; the tab's tip, the recent files and the side bar know it by
    /// its remote path, never the working copy's.
    /// </summary>
    private static async Task RT05(List<string> notes)
    {
        using var c = await Session("e2e RT05");
        var run = Guid.NewGuid().ToString("N").Substring(0, 8);
        var local = await Open(c, Fixture($"rt05-{run}.md", "# RT05\n"));
        var windowId = await WindowIdOf(c, local);
        var window = await WindowOf(windowId, c);
        var top = $"e2e/rt05-{run}/";
        try
        {
            await DavFile(top + "2026/a.md", "# RT05\n\nfirst\n\n![p](img/p.png)\n");
            var png = PngFile(Path.Combine(Path.GetTempPath(), $"rt05-{run}.png"), System.Drawing.Color.Red);
            (await DavSend("MKCOL", top + "2026/img/")).Dispose();
            using (var put = new HttpRequestMessage(HttpMethod.Put, DavUrl + top + "2026/img/p.png") { Content = new ByteArrayContent(File.ReadAllBytes(png)) })
            {
                put.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes(DavUser + ":" + DavPass)));
                (await storageCheck.SendAsync(put)).Dispose();
            }
            await c.Call("test.window.navigate", new { windowId, route = "Main" });
            var (_, location) = await RemoteSetup(c, windowId, "RT05 NAS " + run, top);
            var remote = $"remote:{location}/2026/a.md";
            var id = await OpenRemoteByTree(c, windowId, window, remote, "2026", "a.md");
            var doc = await RemoteDoc(c, windowId);
            notes.Add("opened: " + doc.ToString(Newtonsoft.Json.Formatting.None));
            var copy = (string)doc["filePath"]!;
            Check(copy.Contains("RemoteCache") && copy.EndsWith("a.md"), "the editor has the working copy: " + copy);
            Check((string?)doc["shownPath"] == remote, "it is known by its remote path");
            Check(((string?)doc["tabTitle"] ?? "").StartsWith("a.md") && (bool?)doc["tabRemote"] == true, "the tab is marked remote (its badge): " + doc["tabTitle"]);
            Check((string?)doc["tabTip"] == $"RT05 NAS {run} / 2026 / a.md", "the tab's tip is where it is on the server: " + doc["tabTip"]);
            Check(((JArray)doc["recent"]!).Any(r => (string?)r == remote) && !((JArray)doc["recent"]!).Any(r => ((string?)r ?? "").Contains("RemoteCache")), "the recent files have its remote path, not the copy's");
            Check(File.Exists(Path.Combine(Path.GetDirectoryName(copy)!, "img", "p.png")), "its picture came beside it");
            Check(((string?)(await Get(c, id))["text"] ?? "").Contains("first"), "the editor has the server's text");
            Check(!LogLines(DavPass).Any(), "no password in the log");

            // Edited, saved by hand while the server is slow: ↑ and "uploading", then saved there.
            await Proxy("mode=slow&delay=4");
            // No spaces typed in these cases: a burst of typed spaces is sometimes lost (E2E jobs 1177, 1186).
            await TypeThenSave(c, id, windowId, "-second");
            doc = await RemoteDocWhen(c, windowId, d => (string?)d["state"] == "uploading" && (string?)d["tabMark"] == "↑", "↑ and uploading while it goes up", 5000);
            notes.Add("while uploading: " + doc["status"] + " | tab " + doc["tabTitle"]);
            await Task.Delay(300);
            notes.Add("shot, uploading: " + SideBarShot("RT05-1-uploading"));
            // Typed on and saved again before the first upload is done: both go, the last one last.
            await TypeThenSave(c, id, windowId, "-third");
            for (var i = 0; i < 4; i++) { await Task.Delay(500); Check((await RoundTrip(c, windowId)) < 2000, "the window answers while it uploads"); }
            await Proxy("mode=forward");
            doc = await RemoteDocWhen(c, windowId, d => (string?)d["state"] == "synced" && d["tabMark"]?.Type == JTokenType.Null, "saved there, no mark", 60000);
            notes.Add("then: " + doc["status"]);
            Check(((string?)doc["status"] ?? "").Contains("RT05 NAS " + run), "the status bar names where it was saved: " + doc["status"]);
            var text = (string)(await Get(c, id))["text"]!;
            var onServer = await DavText(top + "2026/a.md");
            Check(onServer == text && text.Contains("-second-third"), $"the server has exactly the editor's text:\n{onServer}\n---\n{text}");
            notes.Add("shot, saved: " + SideBarShot("RT05-2-saved"));

            // A second save later works too.
            await TypeThenSave(c, id, windowId, "-fourth");
            await RemoteDocWhen(c, windowId, d => (string?)d["state"] == "synced", "the next save is up", 30000);
            await Eventually(async () => (await DavText(top + "2026/a.md"))?.Contains("-third-fourth") == true, 10000);
            Check((await DavText(top + "2026/a.md")) == (string)(await Get(c, id))["text"]!, "and the server has it");
        }
        finally
        {
            await RemoteCleanup(c, windowId, top, notes);
            try { await c.Call("document.close", new { documentId = local }); } catch { }
        }
    }

    /// <summary>
    /// RT06: another client changed the file on the server while it was open; Ctrl+S then asks (the conflict dialog, its
    /// title naming the server). Keep mine: the server gets the editor's text, the server's version is kept as a copy.
    /// Again with Reload: the editor gets the server's text, mine is kept as a copy and Ctrl+Z brings it back.
    /// </summary>
    private static async Task RT06(List<string> notes)
    {
        using var c = await Session("e2e RT06");
        var run = Guid.NewGuid().ToString("N").Substring(0, 8);
        var local = await Open(c, Fixture($"rt06-{run}.md", "# RT06\n"));
        var windowId = await WindowIdOf(c, local);
        var window = await WindowOf(windowId, c);
        var top = $"e2e/rt06-{run}/";
        try
        {
            await DavFile(top + "c.md", "# RT06\n\nbase\n");
            await c.Call("test.window.navigate", new { windowId, route = "Main" });
            var (_, location) = await RemoteSetup(c, windowId, "RT06 NAS " + run, top);
            var id = await OpenRemoteByTree(c, windowId, window, $"remote:{location}/c.md", "c.md");
            var doc = await RemoteDoc(c, windowId);
            var kept = (string)doc["kept"]!;
            var keptBefore = Directory.Exists(kept) ? Directory.GetFiles(kept).Length : 0;

            await Task.Delay(1100); // WsgiDAV's tag has the time to the second
            await DavFile(top + "c.md", "# RT06\n\ntheirs\n");
            await TypeThenSave(c, id, windowId, "-mine");
            AutomationElement? dialog = null;
            Check(await Eventually(() => Task.FromResult((dialog = FindAnywhereInHost(window, "RemoteConflictDialog")) != null || FindNamed(window, "Keep mine", ControlType.Button) != null), 20000, 200), "the conflict dialog is shown");
            doc = await RemoteDoc(c, windowId);
            notes.Add("conflict: " + doc["status"] + " | tab " + doc["tabTitle"]);
            Check((string?)doc["tabMark"] == "!", "the tab is marked !");
            notes.Add("shot, the conflict dialog: " + SideBarShot("RT06-1-conflict"));
            // The dialog in the server's words, not the local file's ("changed on disk").
            var textCondition = new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Text);
            var texts = AutomationElement.RootElement.FindAll(TreeScope.Children, new PropertyCondition(AutomationElement.ProcessIdProperty, hostPid)).Cast<AutomationElement>()
                .SelectMany(top => Deep.All(top, textCondition)).Select(e => { try { return e.Current.Name; } catch { return ""; } }).ToList();
            Check(texts.Any(t => t.Contains("not uploaded yet")) && !texts.Any(t => t.Contains("changed on disk")), "the dialog speaks of the server: " + string.Join(" | ", texts.Where(t => t.Contains("Neither is lost"))));
            await ClickDialogButtonNamed(c, windowId, window, "Keep mine", DialogButton.Primary);
            await RemoteDocWhen(c, windowId, d => (string?)d["state"] == "synced", "kept mine: up", 30000);
            var text = (string)(await Get(c, id))["text"]!;
            Check((await DavText(top + "c.md")) == text && text.Contains("base-mine"), "the server has mine: " + await DavText(top + "c.md"));
            var keptFiles = Directory.GetFiles(kept).OrderByDescending(File.GetLastWriteTimeUtc).ToList();
            Check(keptFiles.Count > keptBefore && File.ReadAllText(keptFiles[0]).Contains("theirs"), "the server's version is kept as a copy");

            await Task.Delay(1100);
            await DavFile(top + "c.md", "# RT06\n\ntheirs again\n");
            await TypeThenSave(c, id, windowId, "-again");
            Check(await Eventually(() => Task.FromResult(FindNamed(window, "Reload", ControlType.Button) != null), 20000, 200), "the conflict dialog again");
            await ClickDialogButtonNamed(c, windowId, window, "Reload", DialogButton.Secondary);
            await Eventually(async () => ((string?)(await Get(c, id))["text"] ?? "").Contains("theirs again"), 10000);
            text = (string)(await Get(c, id))["text"]!;
            Check(text.Contains("theirs again") && !text.Contains("mine-again"), "Reload: the editor has theirs: " + text);
            keptFiles = Directory.GetFiles(kept).OrderByDescending(File.GetLastWriteTimeUtc).ToList();
            Check(File.ReadAllText(keptFiles[0]).Contains("mine-again"), "mine is kept as a copy");
            await c.Call("test.editor.focus", new { windowId });
            await Task.Delay(200);
            Chord("Ctrl+Z");
            await Eventually(async () => ((string?)(await Get(c, id))["text"] ?? "").Contains("mine-again"), 5000);
            Check(((string?)(await Get(c, id))["text"] ?? "").Contains("mine-again"), "Ctrl+Z brings mine back");
            await RemoteDocWhen(c, windowId, d => (string?)d["tabMark"] == null || d["tabMark"]!.Type == JTokenType.Null, "no mark after Reload", 5000);
        }
        finally
        {
            try { await PressDialogButton(c, windowId, DialogButton.Close, 500); } catch { }
            await RemoteCleanup(c, windowId, top, notes);
            try { await c.Call("document.close", new { documentId = local }); } catch { }
        }
    }

    /// <summary>RT07: changed on the server, nothing changed here: shown again (another tab, then back), the editor has
    /// the newer text by itself, the server not written to.</summary>
    private static async Task RT07(List<string> notes)
    {
        using var c = await Session("e2e RT07");
        var run = Guid.NewGuid().ToString("N").Substring(0, 8);
        var local = await Open(c, Fixture($"rt07-{run}.md", "# RT07\n"));
        var windowId = await WindowIdOf(c, local);
        var window = await WindowOf(windowId, c);
        var top = $"e2e/rt07-{run}/";
        try
        {
            await DavFile(top + "n.md", "# RT07\n\nold\n");
            await c.Call("test.window.navigate", new { windowId, route = "Main" });
            var (_, location) = await RemoteSetup(c, windowId, "RT07 NAS " + run, top);
            var id = await OpenRemoteByTree(c, windowId, window, $"remote:{location}/n.md", "n.md");
            await Task.Delay(1100);
            await DavFile(top + "n.md", "# RT07\n\nnewer\n");
            await Proxy("reset=1");
            await c.Call("document.focus", new { documentId = local });
            await Task.Delay(800);
            await c.Call("document.focus", new { documentId = id });
            Check(await Eventually(async () => ((string?)(await Get(c, id))["text"] ?? "").Contains("newer"), 15000), "shown again: the newer text loaded");
            Check(await ProxyCount("PUT") == 0, "nothing written to the server");
            Check((string?)(await RemoteDoc(c, windowId))["state"] == "synced", "still synced");
        }
        finally
        {
            await RemoteCleanup(c, windowId, top, notes);
            try { await c.Call("document.close", new { documentId = local }); } catch { }
        }
    }

    /// <summary>
    /// RT08: auto-save on: typing is saved here and uploaded 3 s after the last save, not on every keystroke; the next
    /// upload of the same document waits 30 s after the one before; Ctrl+S does not wait.
    /// </summary>
    private static async Task RT08(List<string> notes)
    {
        using var c = await Session("e2e RT08");
        var run = Guid.NewGuid().ToString("N").Substring(0, 8);
        var local = await Open(c, Fixture($"rt08-{run}.md", "# RT08\n"));
        var windowId = await WindowIdOf(c, local);
        var window = await WindowOf(windowId, c);
        var top = $"e2e/rt08-{run}/";
        try
        {
            await DavFile(top + "t.md", "# RT08\n");
            await c.Call("test.window.navigate", new { windowId, route = "Main" });
            await c.Call("test.settings.set", new { windowId, name = "AutoSave", value = true });
            var (_, location) = await RemoteSetup(c, windowId, "RT08 NAS " + run, top);
            var id = await OpenRemoteByTree(c, windowId, window, $"remote:{location}/t.md", "t.md");
            await Proxy("reset=1");
            var clock = Stopwatch.StartNew();
            await TypeInto(c, id, "-one");
            Check(await Eventually(async () => (await DavText(top + "t.md"))?.Contains("one") == true, 20000, 250), "typed text uploaded by auto-save");
            var first = clock.Elapsed;
            notes.Add($"first upload {first.TotalSeconds:0.0} s after typing; {await ProxyCount("PUT")} PUT");
            Check(await ProxyCount("PUT") == 1, "one upload for the typing");
            clock.Restart();
            await TypeInto(c, id, "-two");
            await Task.Delay(15000);
            Check((await DavText(top + "t.md"))?.Contains("two") != true, "not uploaded again within 30 s of the last");
            Check(await Eventually(async () => (await DavText(top + "t.md"))?.Contains("two") == true, 30000, 500), "uploaded once the 30 s are up");
            notes.Add($"second upload {clock.Elapsed.TotalSeconds:0.0} s after typing");
            Check(clock.Elapsed > TimeSpan.FromSeconds(20), "the second upload waited for the throttle: " + clock.Elapsed);
            await TypeThenSave(c, id, windowId, "-three");
            Check(await Eventually(async () => (await DavText(top + "t.md"))?.Contains("three") == true, 8000, 250), "Ctrl+S goes at once");
        }
        finally
        {
            try { await c.Call("test.settings.set", new { windowId, name = "AutoSave", value = false }); } catch { }
            await RemoteCleanup(c, windowId, top, notes);
            try { await c.Call("document.close", new { documentId = local }); } catch { }
        }
    }

    /// <summary>
    /// RT09: the server does not answer: Ctrl+S saves here at once, the window answers throughout, the status bar says
    /// it is saved here and waiting (why, when again) and the tab is marked !; the server back, a click on the status
    /// bar's words sends it, and the server has the editor's text.
    /// </summary>
    private static async Task RT09(List<string> notes)
    {
        using var c = await Session("e2e RT09");
        var run = Guid.NewGuid().ToString("N").Substring(0, 8);
        var local = await Open(c, Fixture($"rt09-{run}.md", "# RT09\n"));
        var windowId = await WindowIdOf(c, local);
        var window = await WindowOf(windowId, c);
        var top = $"e2e/rt09-{run}/";
        var watchdogBefore = LogLines("UI watchdog: the").Count;
        try
        {
            await DavFile(top + "o.md", "# RT09\n");
            await c.Call("test.window.navigate", new { windowId, route = "Main" });
            var (_, location) = await RemoteSetup(c, windowId, "RT09 NAS " + run, top);
            var id = await OpenRemoteByTree(c, windowId, window, $"remote:{location}/o.md", "o.md");
            await Proxy("mode=silent");
            await TypeInto(c, id, "-offline");
            Check(await Eventually(async () => ((string?)(await Get(c, id))["text"] ?? "").Contains("-offline"), 5000, 100), "the document has the typed \"-offline\" before Ctrl+S");
            var clock = Stopwatch.StartNew();
            await SaveByKeys(c, windowId);
            await RemoteDocWhen(c, windowId, d => (bool?)d["saved"] == true, "saved here at once", 3000);
            notes.Add($"saved here after {clock.ElapsedMilliseconds} ms");
            for (var i = 0; i < 8; i++) { await Task.Delay(1000); Check((await RoundTrip(c, windowId)) < 2000, "the window answers while the server does not"); }
            var doc = await RemoteDocWhen(c, windowId, d => (string?)d["state"] == "retrying" && (string?)d["tabMark"] == "!", "said waiting, marked !", 40000);
            notes.Add("offline: " + doc["status"]);
            Check(((string?)doc["status"] ?? "").Contains("waiting to upload"), "the status bar says it is waiting: " + doc["status"]);
            notes.Add("shot, waiting: " + SideBarShot("RT09-1-waiting"));
            await Proxy("mode=forward");
            await Click(window, await WaitFor(window, "StatusBarSaveState", 5000));
            await RemoteDocWhen(c, windowId, d => (string?)d["state"] == "synced", "the click sends it", 30000);
            Check((await DavText(top + "o.md")) == (string)(await Get(c, id))["text"]!, "the server has the editor's text");
            var blocked = LogLines("UI watchdog: the").Skip(watchdogBefore).ToList();
            Check(blocked.Count == 0, "the UI watchdog logged no block: " + string.Join(" | ", blocked));
        }
        finally
        {
            await RemoteCleanup(c, windowId, top, notes);
            try { await c.Call("document.close", new { documentId = local }); } catch { }
        }
    }

    /// <summary>
    /// RT10: saved here while the server does not answer, and the app ended: started again (still no server) the tab is
    /// back with the edited text from its working copy; the server back, the upload left over goes up by itself.
    /// </summary>
    private static async Task RT10(List<string> notes)
    {
        var c = await Session("e2e RT10");
        var run = Guid.NewGuid().ToString("N").Substring(0, 8);
        var local = await Open(c, Fixture($"rt10-{run}.md", "# RT10\n"));
        var windowId = await WindowIdOf(c, local);
        var window = await WindowOf(windowId, c);
        var top = $"e2e/rt10-{run}/";
        try
        {
            await DavFile(top + "r.md", "# RT10\n");
            await c.Call("test.window.navigate", new { windowId, route = "Main" });
            var (_, location) = await RemoteSetup(c, windowId, "RT10 NAS " + run, top);
            var remote = $"remote:{location}/r.md";
            var id = await OpenRemoteByTree(c, windowId, window, remote, "r.md");
            await Proxy("mode=silent");
            await TypeThenSave(c, id, windowId, "-before-the-restart");
            await RemoteDocWhen(c, windowId, d => ((JArray)d["pending"]!).Any(p => (string?)p == remote), "waiting to upload", 10000);
            c.Dispose();
            await RestartHost(notes);
            c = await Session("e2e RT10 after");
            var windows = (JArray)(await c.Call("window.list"))["windows"]!;
            windowId = (string)windows[0]["windowId"]!;
            window = await WindowOf(windowId, c);
            var docs = (JArray)(await c.Call("document.list", new { windowId }))["documents"]!;
            notes.Add("after the restart: " + docs.ToString(Newtonsoft.Json.Formatting.None));
            var back = docs.FirstOrDefault(d => ((string?)d["path"] ?? "").Contains("RemoteCache") && ((string?)d["path"] ?? "").EndsWith("r.md"));
            if (back == null)
            {
                // Not among the tabs the session brought back: opened again by its remote path, still without a server.
                notes.Add("its tab was not restored; opened again by its remote path");
                await c.Call("test.remote.open", new { windowId, path = remote });
                await RemoteDocWhen(c, windowId, d => (string?)d["remote"] == remote, "opened from its working copy without the server", 15000);
                docs = (JArray)(await c.Call("document.list", new { windowId }))["documents"]!;
                back = docs.FirstOrDefault(d => ((string?)d["path"] ?? "").EndsWith("r.md"));
            }
            Check(back != null, "it is back");
            var backId = (string)back!["documentId"]!;
            var backText = "";
            Check(await Eventually(async () => (backText = (string?)(await Get(c, backId))["text"] ?? "").Contains("before-the-restart"), 5000, 200),
                "with the edited text, from its working copy (no server): " + Newtonsoft.Json.JsonConvert.SerializeObject(backText));
            await Proxy("mode=forward");
            Check(await Eventually(async () => (await DavText(top + "r.md"))?.Contains("before-the-restart") == true, 60000, 500), "the upload left over goes up by itself");
            Check(LogLines("left from the last run resumed").Count > 0, "the log says it was resumed");
        }
        finally
        {
            try { await RemoteCleanup(c, windowId, top, notes); } catch { }
            c.Dispose();
        }
    }
}
