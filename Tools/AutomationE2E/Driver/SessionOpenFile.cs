using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;

internal static partial class Program
{
    /// <summary>
    /// SR04 (the user's 79, 2026-12-20): with several tabs open the app was closed, then a document opened with a
    /// double-click - every tab open before was gone, only that one there. A start with a file did not read the session,
    /// and the close then wrote the opened one alone over it. Wanted: the opened document shown first, at the right end
    /// of the tabs that were open, those brought back too.
    /// Keep unsaved changes when closing on; tabs a, an untitled one unsaved, b. Round 1: started with d - the four, d
    /// rightmost and shown, its text on screen. Round 2: started plainly - the same four. Round 3: started with b, which
    /// the session has - not twice, b shown in its place. Round 4: the setting off and the start a new file - d alone, as
    /// before, and how soon its text is on screen compared with round 1 (the session behind it costs the opened one
    /// nothing).
    /// </summary>
    private static async Task SR04(List<string> notes)
    {
        var a = Fixture("sr04-a.md", "# SR04 a\n\nA file open before.\n");
        var b = Fixture("sr04-b.md", "# SR04 b\n\nAnother file open before.\n");
        var d = Fixture("sr04-d.md", "# SR04 d\n\nThe file opened with a double-click.\n");
        string? windowId = null;
        bool? keepBefore = null, runBefore = null;
        int? startupBefore = null;
        Client c = await Session("e2e SR04");
        SetProcessDpiAwarenessContext(new IntPtr(-4));
        GetWindowRect(await WindowOf(await FirstWindowId(c), c), out var placed);
        async Task<string> Window()
        {
            var all = (JArray)(await c.Call("window.list"))["windows"]!;
            return all.Any(x => (string?)x["windowId"] == windowId) ? windowId! : (string)all.First()["windowId"]!;
        }
        // The window's tabs as names (a file's name, an untitled one's first line), this case's only; the shown one marked.
        async Task<List<string>> Tabs()
        {
            var w = await Window();
            var named = new List<(string Id, string Name)>();
            // document.get waits for the window's session (its tabs in, read): the shown one asked for after.
            foreach (var doc in (JArray)(await c.Call("document.list", new { windowId = w }))["documents"]!)
            {
                var id = (string)doc["documentId"]!;
                var text = ((string?)(await Get(c, id))["text"]) ?? "";
                named.Add((id, (string?)doc["path"] is string p ? Path.GetFileName(p) : text.Split('\n')[0]));
            }
            var active = (string?)((JArray)(await c.Call("window.list"))["windows"]!).First(x => (string?)x["windowId"] == w)["activeDocumentId"];
            return named.Select(x => x.Name + (x.Id == active ? " *" : "")).Where(n => n.Contains("sr04") || n.Contains("SR04")).ToList();
        }
        async Task<bool> Shows(string text)
        {
            var w = await Window();
            return (bool?)(await c.Call("test.editor.eval", new { windowId = w, script = $"(document.querySelector('#ag-editor-id')?.textContent || '').includes({Newtonsoft.Json.JsonConvert.SerializeObject(text)})" }))["result"] == true;
        }
        try
        {
            windowId = (string)(await c.Call("test.window.open"))["windowId"]!;
            await Task.Delay(3000);
            keepBefore = (bool?)(await c.Call("test.settings.get", new { windowId, name = "KeepUnsavedOnClose" }))["value"];
            runBefore = (bool?)(await c.Call("test.settings.get", new { windowId, name = "KeepRun" }))["value"];
            startupBefore = (int?)(await c.Call("test.settings.get", new { windowId, name = "FileStartupAction" }))["value"];
            // Keep unsaved changes when closing brings the session back whatever the start setting: the start a new file.
            await c.Call("test.settings.set", new { windowId, name = "KeepUnsavedOnClose", value = true });
            await c.Call("test.settings.set", new { windowId, name = "KeepRun", value = false });
            await c.Call("test.settings.set", new { windowId, name = "FileStartupAction", value = 0 });
            var idA = (string)(await c.Call("document.open", new { path = a, windowId, reveal = "document" }))["documentId"]!;
            var idU = (string)(await c.Call("document.create", new { windowId, text = "SR04 untitled, kept unsaved\n", reveal = "document" }))["documentId"]!;
            await WaitForPage(c, idU, t => t.Contains("SR04 untitled"), "the untitled one");
            await c.Call("document.open", new { path = b, windowId, reveal = "document" });
            await c.Call("document.focus", new { documentId = idA });
            await Task.Delay(800);
            var before = await Tabs();
            notes.Add("tabs before closing: " + string.Join(" | ", before));
            var four = new[] { "sr04-a.md", "SR04 untitled, kept unsaved", "sr04-b.md", "sr04-d.md" };
            List<string> Names(List<string> tabs) => tabs.Select(t => t.TrimEnd(' ', '*')).ToList();

            // Round 1: started with d.
            c = await CloseAllAndStart(c, windowId, notes, "SR04 round 1, started with sr04-d.md", d, "The file opened with a double-click");
            var withSession = startShownMs;
            var shownAtOnce = await Shows("The file opened with a double-click");
            var after1 = await Tabs();
            notes.Add("round 1, after the start: " + string.Join(" | ", after1));
            Check(withSession >= 0 && shownAtOnce, $"started with sr04-d.md, its text is on screen ({withSession} ms)");
            Check(Names(after1).SequenceEqual(four), $"the three tabs open before are back, sr04-d.md rightmost ({string.Join(" | ", after1)})");
            Check(after1.LastOrDefault() == "sr04-d.md *", "sr04-d.md is the one shown");
            Check(await Shows("The file opened with a double-click"), "the editor still shows sr04-d.md once the others are in");

            // Round 2: closed on d, started plainly.
            windowId = await Window();
            c = await CloseAllAndStart(c, windowId, notes, "SR04 round 2, started plainly");
            var after2 = await Tabs();
            notes.Add("round 2, after the start: " + string.Join(" | ", after2));
            Check(Names(after2).SequenceEqual(four), $"started again, the same four tabs ({string.Join(" | ", after2)})");
            Check(after2.Contains("sr04-d.md *"), "closed on sr04-d.md, the start shows it");

            // Round 3: started with b, which the session has.
            windowId = await Window();
            c = await CloseAllAndStart(c, windowId, notes, "SR04 round 3, started with sr04-b.md", b, "Another file open before");
            var after3 = await Tabs();
            notes.Add("round 3, after the start: " + string.Join(" | ", after3));
            Check(Names(after3).SequenceEqual(four), $"started with a file the session has: not twice, the tabs in their order ({string.Join(" | ", after3)})");
            Check(after3.Contains("sr04-b.md *") && await Shows("Another file open before"), "sr04-b.md is the one shown");

            // Round 4: the untitled one saved, Keep unsaved changes off and the start a new file: the opened one alone.
            windowId = await Window();
            foreach (var doc in (JArray)(await c.Call("document.list", new { windowId }))["documents"]!)
                if ((string?)doc["path"] == null && (((string?)(await Get(c, (string)doc["documentId"]!))["text"]) ?? "").Contains("SR04 untitled"))
                {
                    await c.Call("document.focus", new { documentId = (string)doc["documentId"]! });
                    await Task.Delay(500);
                    await c.Call("test.file.saveAs", new { windowId, path = Path.Combine(Path.GetDirectoryName(a)!, "sr04-untitled.md") });
                }
            await c.Call("test.settings.set", new { windowId, name = "KeepUnsavedOnClose", value = false });
            c = await CloseAllAndStart(c, windowId, notes, "SR04 round 4, the start a new file, started with sr04-d.md", d, "The file opened with a double-click");
            var alone = startShownMs;
            var after4 = await Tabs();
            notes.Add("round 4, after the start: " + string.Join(" | ", after4));
            Check(after4.SequenceEqual(new[] { "sr04-d.md *" }), $"the start a new file: only the opened one, as before ({string.Join(" | ", after4)})");
            Check(alone >= 0 && withSession <= alone + 1500, $"with the session to come behind it, the opened document is on screen about as soon as alone ({withSession} ms, alone {alone} ms)");
            notes.Add("lines: " + string.Join(" | ", LogLines("behind the opened").TakeLast(3)));
        }
        finally
        {
            try
            {
                var w = await Window();
                foreach (var doc in (JArray)(await c.Call("document.list", new { windowId = w }))["documents"]!)
                {
                    if ((string?)doc["path"] == null && (((string?)(await Get(c, (string)doc["documentId"]!))["text"]) ?? "").Contains("SR04 untitled"))
                    {
                        await c.Call("document.focus", new { documentId = (string)doc["documentId"]! });
                        await Task.Delay(500);
                        await c.Call("test.file.saveAs", new { windowId = w, path = Path.Combine(Path.GetDirectoryName(a)!, "sr04-untitled.md") });
                    }
                }
                foreach (var doc in (JArray)(await c.Call("document.list", new { windowId = w }))["documents"]!)
                    if (Path.GetFileName((string?)doc["path"] ?? "").StartsWith("sr04-")) try { await c.Call("document.close", new { documentId = (string)doc["documentId"]! }); } catch { }
                await c.Call("test.settings.set", new { windowId = w, name = "KeepUnsavedOnClose", value = keepBefore ?? false });
                await c.Call("test.settings.set", new { windowId = w, name = "KeepRun", value = runBefore ?? false });
                await c.Call("test.settings.set", new { windowId = w, name = "FileStartupAction", value = startupBefore ?? 0 });
                var window = await WindowOf(w, c);
                GetWindowRect(window, out var now);
                if (now.Left != placed.Left || now.Top != placed.Top || now.Right != placed.Right || now.Bottom != placed.Bottom)
                    MbSetWindowPos(window, IntPtr.Zero, placed.Left, placed.Top, placed.Right - placed.Left, placed.Bottom - placed.Top, 0x0004 | 0x0010);
            }
            catch (Exception e) { notes.Add("clean-up: " + e.Message.Split('\n')[0]); }
            c.Dispose();
        }
    }
}
