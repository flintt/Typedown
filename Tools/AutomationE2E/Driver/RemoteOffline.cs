using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;

/// <summary>
/// RT18-RT20 (docs/remote-tree-design.md §2, §3.4, §6 step 5): offline. The side bar comes back on its remote folder
/// after a restart without the server, showing the last list and saying since when, a cached document opening; an upload
/// that needs the reader for a document no longer shown is said in the notifications with a way to open it; quitting
/// waits up to 5 s for an upload going on, the window gone at once.
/// </summary>
internal static partial class Program
{
    /// <summary>RT18: rooted at a remote folder and a document opened there; started again with the server silent: the
    /// root is the remote folder again, its last list shown with "Cannot reach …; showing the list from …", the cached
    /// document opens from its working copy; the server back, the note's click lists again.</summary>
    private static async Task RT18(List<string> notes)
    {
        var c = await Session("e2e RT18");
        var run = Guid.NewGuid().ToString("N").Substring(0, 8);
        var local = await Open(c, Fixture($"rt18-{run}.md", "# RT18\n"));
        var windowId = await WindowIdOf(c, local);
        var window = await WindowOf(windowId, c);
        var top = $"e2e/rt18-{run}/";
        string? remote = null;
        try
        {
            await DavFile(top + "kept.md", "# kept " + run + "\n");
            await DavFile(top + "sub/x.md", "x");
            await c.Call("test.window.navigate", new { windowId, route = "Main" });
            var (_, location) = await RemoteSetup(c, windowId, "RT18 " + run, top);
            remote = $"remote:{location}/kept.md";
            await OpenRemoteByTree(c, windowId, window, remote, "kept.md");
            await Proxy("mode=silent");
            c.Dispose();
            await RestartHost(notes);
            c = await Session("e2e RT18 after");
            windowId = (string)((JArray)(await c.Call("window.list"))["windows"]!)[0]["windowId"]!;
            window = await WindowOf(windowId, c);
            await c.Call("window.setView", new { windowId, sidePane = new { open = true, page = "files" } });
            var state = await FolderState(c, windowId);
            notes.Add("after the restart: " + state.ToString(Newtonsoft.Json.Formatting.None));
            Check((string?)state["remoteRoot"] == $"remote:{location}/", "the side bar is on the remote folder again");
            var tree = await TreeWhen(c, windowId, t => RowNames(t).Contains("kept.md") && RowNames(t).Contains("sub"), "its last list is shown without the server", 30000);
            tree = await TreeWhen(c, windowId, t => ((string?)t["note"] ?? "").Contains("showing the list"), "the note says the server cannot be reached and since when", 40000);
            notes.Add("note: " + tree["note"]);
            notes.Add("shot, offline after a restart: " + SideBarShot("RT18-offline-restart"));
            await c.Call("test.remote.open", new { windowId, path = remote });
            await RemoteDocWhen(c, windowId, d => (string?)d["remote"] == remote, "the cached document opens without the server", 15000);
            var id = await ActiveDocument(c, windowId);
            Check(((string?)(await Get(c, id))["text"] ?? "").Contains("# kept " + run), "with its text");
            await Proxy("mode=forward");
            await Click(window, await WaitFor(window, "FolderRemoteNote", 5000));
            await TreeWhen(c, windowId, t => string.IsNullOrEmpty((string?)t["note"]), "listed again, the note gone", 30000);
        }
        finally
        {
            try { await RemoteCleanup(c, windowId, top, notes); } catch { }
            c.Dispose();
        }
    }

    /// <summary>RT19: a remote document edited and saved, its tab closed while the server refuses it (full): the
    /// notifications say it was not uploaded and why, with Open; Open brings it back with the edited text.</summary>
    private static async Task RT19(List<string> notes)
    {
        using var c = await Session("e2e RT19");
        var run = Guid.NewGuid().ToString("N").Substring(0, 8);
        var local = await Open(c, Fixture($"rt19-{run}.md", "# RT19\n"));
        var windowId = await WindowIdOf(c, local);
        var window = await WindowOf(windowId, c);
        var top = $"e2e/rt19-{run}/";
        try
        {
            await DavFile(top + "f.md", "# RT19\n");
            await c.Call("test.window.navigate", new { windowId, route = "Main" });
            await c.Call("test.notices.clear", new { windowId });
            var (_, location) = await RemoteSetup(c, windowId, "RT19 " + run, top);
            var remote = $"remote:{location}/f.md";
            var id = await OpenRemoteByTree(c, windowId, window, remote, "f.md");
            // A 500 first (tried again in 5 s), the tab closed meanwhile, then the server full: the retry is refused while
            // the document is not shown.
            await Proxy("mode=flaky&every=1");
            await TypeInto(c, id, " unsent");
            await SaveByKeys(c, windowId);
            await RemoteDocWhen(c, windowId, d => (string?)d["state"] == "retrying", "the first try failed, waiting", 20000);
            await c.Call("document.close", new { documentId = id });
            await Proxy("mode=full");
            // This document's notice (by its key in the log), not one an earlier case left.
            Check(await Eventually(() => Task.FromResult(LogLines($"notices: remote:remote:{location}/f.md|NeedsAction").Count > 0), 40000, 300),
                "the notifications say it was not uploaded");
            Check(FindAnywhereInHost(window, "RemoteTroubleOpen") != null, "with Open");
            notes.Add("shot, the notice: " + SideBarShot("RT19-notice"));
            await Proxy("mode=forward");
            await Click(window, await WaitForAnywhere(window, "RemoteTroubleOpen", 5000));
            await RemoteDocWhen(c, windowId, d => (string?)d["remote"] == remote, "Open brings it back", 15000);
            Check(((string?)(await Get(c, await ActiveDocument(c, windowId)))["text"] ?? "").Contains("unsent"), "with the edited text");
        }
        finally
        {
            await RemoteCleanup(c, windowId, top, notes);
            try { await c.Call("document.close", new { documentId = local }); } catch { }
        }
    }

    /// <summary>RT20: saved by hand while the server is slow (2 s an answer), then every window closed: the window goes at
    /// once, the process stays at most 5 s more, and the server has the text.</summary>
    private static async Task RT20(List<string> notes)
    {
        var c = await Session("e2e RT20");
        var run = Guid.NewGuid().ToString("N").Substring(0, 8);
        var local = await Open(c, Fixture($"rt20-{run}.md", "# RT20\n"));
        var windowId = await WindowIdOf(c, local);
        var window = await WindowOf(windowId, c);
        var top = $"e2e/rt20-{run}/";
        try
        {
            await DavFile(top + "q.md", "# RT20\n");
            await c.Call("test.window.navigate", new { windowId, route = "Main" });
            var (_, location) = await RemoteSetup(c, windowId, "RT20 " + run, top);
            var id = await OpenRemoteByTree(c, windowId, window, $"remote:{location}/q.md", "q.md");
            await Proxy("mode=slow&delay=2");
            await TypeInto(c, id, " at-the-exit"); // no spaces: a burst of typed spaces is sometimes lost (E2E job 1177)
            await SaveByKeys(c, windowId);
            await Task.Delay(300);
            var typed = (string?)(await Get(c, id))["text"];
            using var host = Process.GetProcessById(hostPid);
            var clock = Stopwatch.StartNew();
            foreach (var w in ((JArray)(await c.Call("window.list"))["windows"]!).Select(w => (string)w["windowId"]!).ToList())
            {
                var handle = await WindowOf(w, c);
                PostMessage(handle, 0x0010, IntPtr.Zero, IntPtr.Zero);
                for (var i = 0; i < 40 && IsWindow(handle); i++) await Task.Delay(100);
            }
            var gone = clock.ElapsedMilliseconds;
            Check(host.WaitForExit(15000), "the app exits");
            notes.Add($"window gone after {gone} ms, process after {clock.ElapsedMilliseconds} ms");
            Check(clock.Elapsed < TimeSpan.FromSeconds(12), "within the 5 s wait (and closing): " + clock.Elapsed);
            var onServer = await DavText(top + "q.md");
            Check(onServer?.Contains("at-the-exit") == true, "the server has the text saved at the exit: " + Newtonsoft.Json.JsonConvert.SerializeObject(onServer) + "; the editor had " + Newtonsoft.Json.JsonConvert.SerializeObject(typed));
        }
        finally
        {
            try { await Proxy("mode=forward"); } catch { }
            try
            {
                if (Process.GetProcesses().All(p => p.Id != hostPid)) { c.Dispose(); c = await StartHostAgain(notes, "e2e RT20 after"); windowId = (string)((JArray)(await c.Call("window.list"))["windows"]!)[0]["windowId"]!; }
                await RemoteCleanup(c, windowId, top, notes);
            }
            catch (Exception ex) { notes.Add("cleanup: " + ex.Message.Split('\n')[0]); }
            c.Dispose();
        }
    }
}
