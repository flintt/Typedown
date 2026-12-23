using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;

internal static partial class Program
{
    [DllImport("user32.dll", EntryPoint = "SendMessageTimeoutW")]
    private static extern IntPtr Sr05SendMessageTimeout(IntPtr window, uint message, IntPtr wParam, IntPtr lParam, uint flags, uint timeout, out IntPtr result);

    /// <summary>
    /// SR05 (the audit of 2026-12-23, P13): the session was written only as the window closed - Windows shutting down, a
    /// crash or the app ended from outside brought back the tabs of the close before. Round 1: two files opened in the one
    /// window and the save timer given its five seconds, the process killed: the start brings both back, the one shown
    /// shown. Round 2: a third opened and at once the window told Windows is signing out (WM_QUERYENDSESSION, then
    /// WM_ENDSESSION), the process killed: the start brings the three back, and the log says the end of the session wrote it.
    /// </summary>
    private static async Task SR05(List<string> notes)
    {
        var a = Fixture("sr05-a.md", "# SR05 a\n\nThe file shown.\n");
        var b = Fixture("sr05-b.md", "# SR05 b\n\nAnother file.\n");
        var d = Fixture("sr05-c.md", "# SR05 c\n\nOpened just before Windows signs out.\n");
        string? windowId = null;
        bool? keepBefore = null, runBefore = null;
        int? startupBefore = null;
        Client c = await Session("e2e SR05");
        SetProcessDpiAwarenessContext(new IntPtr(-4));
        GetWindowRect(await WindowOf(await FirstWindowId(c), c), out var placed);
        async Task<string> Window()
        {
            var all = (JArray)(await c.Call("window.list"))["windows"]!;
            return all.Any(x => (string?)x["windowId"] == windowId) ? windowId! : (string)all.First()["windowId"]!;
        }
        // This case's tabs as file names, the shown one marked.
        async Task<List<string>> Tabs()
        {
            var w = await Window();
            var active = (string?)((JArray)(await c.Call("window.list"))["windows"]!).First(x => (string?)x["windowId"] == w)["activeDocumentId"];
            var names = new List<string>();
            foreach (var doc in (JArray)(await c.Call("document.list", new { windowId = w }))["documents"]!)
                if ((string?)doc["path"] is string p && Path.GetFileName(p).StartsWith("sr05-"))
                    names.Add(Path.GetFileName(p) + ((string)doc["documentId"]! == active ? " *" : ""));
            return names;
        }
        async Task<Client> KillAndStart(string label)
        {
            var w = await Window();
            await c.Call("test.settings.flush", new { windowId = w });
            c.Dispose();
            using (var dying = System.Diagnostics.Process.GetProcessById(hostPid))
            {
                dying.Kill();
                dying.WaitForExit(10000);
            }
            notes.Add($"{label}: the process killed");
            return await StartHostAgain(notes, label);
        }
        try
        {
            windowId = (string)(await c.Call("test.window.open"))["windowId"]!;
            await Task.Delay(3000);
            keepBefore = (bool?)(await c.Call("test.settings.get", new { windowId, name = "KeepUnsavedOnClose" }))["value"];
            runBefore = (bool?)(await c.Call("test.settings.get", new { windowId, name = "KeepRun" }))["value"];
            startupBefore = (int?)(await c.Call("test.settings.get", new { windowId, name = "FileStartupAction" }))["value"];
            // The other windows closed without a question (their unsaved documents kept): the session is written while
            // open only with one window, as it is the last one closed's.
            await c.Call("test.settings.set", new { windowId, name = "KeepUnsavedOnClose", value = true });
            await c.Call("test.settings.set", new { windowId, name = "KeepRun", value = false });
            await c.Call("test.settings.set", new { windowId, name = "FileStartupAction", value = 2 });
            foreach (var w in (JArray)(await c.Call("window.list"))["windows"]!)
            {
                var id = (string)w["windowId"]!;
                if (id == windowId) continue;
                var other = await WindowOf(id, c);
                PostMessage(other, 0x0010, IntPtr.Zero, IntPtr.Zero);
                await Eventually(async () => { await Task.CompletedTask; return !IsWindow(other); }, 10000);
            }

            // Round 1: two files, the first shown; the save timer's five seconds; killed.
            var idA = (string)(await c.Call("document.open", new { path = a, windowId, reveal = "document" }))["documentId"]!;
            await c.Call("document.open", new { path = b, windowId, reveal = "document" });
            await c.Call("document.focus", new { documentId = idA });
            var writtenBefore = LogLines("session: written while open").Count;
            await Task.Delay(7000);
            var written = LogLines("session: written while open").Skip(writtenBefore).ToList();
            notes.Add($"round 1: tabs {string.Join(" | ", await Tabs())}; written while open: {written.Count} ({written.LastOrDefault()})");
            c = await KillAndStart("SR05 round 1");
            windowId = null;
            var after1 = await Tabs();
            notes.Add("round 1, after the start: " + string.Join(" | ", after1));
            Check(after1.SequenceEqual(new[] { "sr05-a.md *", "sr05-b.md" }), $"killed after the save timer's tick, the start brings both files back, the first shown ({string.Join(" | ", after1)})");

            // Round 2: a third opened, Windows signing out at once - before the timer's next tick; killed.
            windowId = await Window();
            var endingBefore = LogLines("windows session ending").Count;
            await c.Call("document.open", new { path = d, windowId, reveal = "document" });
            var window = await WindowOf(windowId, c);
            // SMTO_ABORTIFHUNG: a hung window does not hold the driver.
            var queried = Sr05SendMessageTimeout(window, 0x0011, IntPtr.Zero, new IntPtr(1) /* ENDSESSION_CLOSEAPP */, 0x0002, 10000, out var answer);
            Sr05SendMessageTimeout(window, 0x0016, new IntPtr(1), new IntPtr(1), 0x0002, 10000, out _);
            await Task.Delay(1500);
            var ending = LogLines("windows session ending").Skip(endingBefore).ToList();
            notes.Add($"round 2: WM_QUERYENDSESSION answered {(queried == IntPtr.Zero ? "not at all" : answer.ToString())}; the log: {string.Join(" / ", ending)}");
            Check(ending.Any(l => l.Contains("WM_QUERYENDSESSION") && l.Contains("the session and the caret places written")), "Windows signing out: the window wrote the session");
            Check(queried != IntPtr.Zero && answer != IntPtr.Zero, "and let Windows go on (WM_QUERYENDSESSION answered TRUE)");
            c = await KillAndStart("SR05 round 2");
            windowId = null;
            var after2 = await Tabs();
            notes.Add("round 2, after the start: " + string.Join(" | ", after2));
            Check(after2.Select(t => t.TrimEnd(' ', '*')).SequenceEqual(new[] { "sr05-a.md", "sr05-b.md", "sr05-c.md" }) && after2.Last().EndsWith("*"),
                $"opened just before Windows signed out, the third comes back too, shown ({string.Join(" | ", after2)})");
        }
        finally
        {
            try
            {
                var w = await Window();
                foreach (var doc in (JArray)(await c.Call("document.list", new { windowId = w }))["documents"]!)
                    if (((string?)doc["path"] ?? "").Contains("sr05-")) try { await c.Call("document.close", new { documentId = (string)doc["documentId"]! }); } catch { }
                await c.Call("test.settings.set", new { windowId = w, name = "KeepUnsavedOnClose", value = keepBefore ?? false });
                await c.Call("test.settings.set", new { windowId = w, name = "KeepRun", value = runBefore ?? false });
                await c.Call("test.settings.set", new { windowId = w, name = "FileStartupAction", value = startupBefore ?? 0 });
                var handle = await WindowOf(w, c);
                GetWindowRect(handle, out var now);
                if (now.Left != placed.Left || now.Top != placed.Top || now.Right != placed.Right || now.Bottom != placed.Bottom)
                    MbSetWindowPos(handle, IntPtr.Zero, placed.Left, placed.Top, placed.Right - placed.Left, placed.Bottom - placed.Top, 0x0004 | 0x0010);
            }
            catch (Exception e) { notes.Add("clean-up: " + e.Message.Split('\n')[0]); }
            c.Dispose();
        }
    }
}
