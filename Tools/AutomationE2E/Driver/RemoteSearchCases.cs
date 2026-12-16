using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Automation;
using Newtonsoft.Json.Linq;

/// <summary>
/// RT21-RT23 (docs/remote-tree-design.md §2.1, §6 step 5b): the side bar's search on a remote folder, with the real mouse
/// and keys: names found in folders never opened (WebDAV walked level by level, never Depth: infinity); content searched
/// in the downloaded copies only until asked, then the whole folder (the rest downloaded and searched); stopped by Stop
/// (no request after it) and by a busy server (said). The proxy counts what the server was asked.
/// </summary>
internal static partial class Program
{
    private static async Task SearchFor(IntPtr window, string text)
    {
        // Open already (a second search in the same case): its box is used; else the side bar's search button opens it.
        var open = FindIn(window, "SearchTextBox");
        if (open == null || open.Current.IsOffscreen || open.Current.BoundingRectangle.IsEmpty)
            await Click(window, await WaitFor(window, "SearchButton", 5000));
        var box = await WaitFor(window, "SearchTextBox", 5000);
        await Eventually(() => { var r = box.Current.BoundingRectangle; return Task.FromResult(!r.IsEmpty && r.Width > 0); }, 5000);
        await Click(window, box);
        await Task.Delay(300);
        Chord("Ctrl+A");
        TypeText(text);
    }

    private static string SearchStatusText(IntPtr window) => FindIn(window, "SearchStatus")?.Current.Name ?? "";

    /// <summary>RT21: a file name found in folders the tree never opened (four levels down), and a folder by its name;
    /// Jianguoyun's limits on: no Depth: infinity; each folder listed once; a result opens the remote document.</summary>
    private static async Task RT21(List<string> notes)
    {
        using var c = await Session("e2e RT21");
        var run = Guid.NewGuid().ToString("N").Substring(0, 8);
        var local = await Open(c, Fixture($"rt21-{run}.md", "# RT21\n"));
        var windowId = await WindowIdOf(c, local);
        var window = await WindowOf(windowId, c);
        var top = $"e2e/rt21-{run}/";
        try
        {
            await DavFile(top + "a/b/c/d/kiwi-deep.md", "# deep\n");
            await DavFile(top + "a/other.md", "x");
            await DavFile(top + "kiwi-folder/x.md", "x");
            await DavFile(top + "top.md", "x");
            await c.Call("test.window.navigate", new { windowId, route = "Main" });
            await RemoteSetup(c, windowId, "RT21 " + run, top);
            await TreeWhen(c, windowId, t => RowNames(t).Contains("top.md"), "listed");
            await Proxy("mode=jianguoyun&reset=1");
            await SearchFor(window, "kiwi");
            Check(await Eventually(() => Task.FromResult(FindIn(window, "SearchName:a/b/c/d/kiwi-deep.md") != null && FindIn(window, "SearchName:kiwi-folder") != null), 30000, 300),
                "the deep file and the folder found: " + SearchStatusText(window));
            await Eventually(() => Task.FromResult(SearchStatusText(window).Contains("names found")), 15000);
            notes.Add("status: " + SearchStatusText(window));
            var propfinds = await ProxyCount("PROPFIND");
            notes.Add($"{propfinds} PROPFIND for the walk");
            Check(propfinds == 5, "each folder not listed asked once (a, a/b, a/b/c, a/b/c/d, kiwi-folder; the root's listing reused): " + propfinds);
            notes.Add("shot: " + SideBarShot("RT21-names"));
            await Click(window, FindIn(window, "SearchName:a/b/c/d/kiwi-deep.md")!);
            await RemoteDocWhen(c, windowId, d => ((string?)d["remote"] ?? "").EndsWith("a/b/c/d/kiwi-deep.md"), "the result opens the remote document", 20000);
        }
        finally
        {
            await RemoteCleanup(c, windowId, top, notes);
            try { await c.Call("document.close", new { documentId = local }); } catch { }
        }
    }

    /// <summary>RT22: content: only the downloaded copies at first (said: "only the 1 files downloaded"; nothing
    /// downloaded for it); "Search the whole remote folder's content…" downloads the rest and finds what is in them; a
    /// second whole search downloads nothing again.</summary>
    private static async Task RT22(List<string> notes)
    {
        using var c = await Session("e2e RT22");
        var run = Guid.NewGuid().ToString("N").Substring(0, 8);
        var local = await Open(c, Fixture($"rt22-{run}.md", "# RT22\n"));
        var windowId = await WindowIdOf(c, local);
        var window = await WindowOf(windowId, c);
        var top = $"e2e/rt22-{run}/";
        try
        {
            await DavFile(top + "here.md", "# here\nthe mango is here\n");
            await DavFile(top + "sub/there.md", "# there\nanother mango there\n");
            await DavFile(top + "sub/none.md", "# none\n");
            await c.Call("test.window.navigate", new { windowId, route = "Main" });
            var (_, location) = await RemoteSetup(c, windowId, "RT22 " + run, top);
            await OpenRemoteByTree(c, windowId, window, $"remote:{location}/here.md", "here.md");
            await Proxy("reset=1");
            await SearchFor(window, "mango");
            Check(await Eventually(() => Task.FromResult(FindIn(window, "SearchContent:here.md") != null && SearchStatusText(window).Contains("only the")), 30000, 300), "the downloaded copy's content found, said as the only one searched: " + SearchStatusText(window));
            notes.Add("first: " + SearchStatusText(window));
            Check(FindIn(window, "SearchContent:sub/there.md") == null, "the one not downloaded is not searched yet");
            Check(await ProxyCount("GET") == 0, "nothing downloaded for it");
            await Click(window, await WaitFor(window, "SearchRemoteWhole", 5000));
            Check(await Eventually(() => Task.FromResult(FindIn(window, "SearchContent:sub/there.md") != null), 30000, 300), "the whole folder searched: the other found");
            // The whole pass's summary ("… names found … · content: 2 of 2 files downloaded, 2 found"), not its progress.
            static bool Summed(string t) => t.Contains("names found") && System.Text.RegularExpressions.Regex.IsMatch(t, @"\d+ of \d+ files downloaded");
            await Eventually(() => Task.FromResult(Summed(SearchStatusText(window))), 15000);
            await Task.Delay(500);
            notes.Add("whole: " + SearchStatusText(window));
            Check(Summed(SearchStatusText(window)), "it ends on the summary: " + SearchStatusText(window));
            var hereRows = Deep.All(AutomationElement.FromHandle(window), new PropertyCondition(AutomationElement.AutomationIdProperty, "SearchContent:here.md")).Count;
            Check(hereRows == 1, "the copy found first is listed once: " + hereRows);
            var gets = await ProxyCount("GET");
            Check(gets == 2, "the two not here downloaded: " + gets);
            notes.Add("shot: " + SideBarShot("RT22-content"));
            await Proxy("reset=1");
            await SearchFor(window, "mango ");
            await Eventually(() => Task.FromResult(SearchStatusText(window).Contains("only the")), 20000, 300);
            await Click(window, await WaitFor(window, "SearchRemoteWhole", 5000));
            await Eventually(() => Task.FromResult(SearchStatusText(window).Contains("downloaded")), 20000, 300);
            Check(await ProxyCount("GET") == 0, "kept: the second whole search downloads nothing");
        }
        finally
        {
            await RemoteCleanup(c, windowId, top, notes);
            try { await c.Call("document.close", new { documentId = local }); } catch { }
        }
    }

    /// <summary>RT23: a slow server: Stop ends the walk, and the server is asked nothing after it; a busy one (503) stops the
    /// walk and says so; the window answers throughout.</summary>
    private static async Task RT23(List<string> notes)
    {
        using var c = await Session("e2e RT23");
        var run = Guid.NewGuid().ToString("N").Substring(0, 8);
        var local = await Open(c, Fixture($"rt23-{run}.md", "# RT23\n"));
        var windowId = await WindowIdOf(c, local);
        var window = await WindowOf(windowId, c);
        var top = $"e2e/rt23-{run}/";
        try
        {
            for (var i = 0; i < 12; i++) await DavFile(top + $"f{i:D2}/a.md", "x");
            await c.Call("test.window.navigate", new { windowId, route = "Main" });
            await RemoteSetup(c, windowId, "RT23 " + run, top);
            await TreeWhen(c, windowId, t => RowNames(t).Count == 12, "listed");
            await Proxy("mode=slow&delay=1.5");
            await SearchFor(window, "nothing-like-this");
            await Task.Delay(3500);
            await Click(window, await WaitFor(window, "SearchRemoteStop", 5000));
            await Task.Delay(2500);
            var after = await ProxyCount("PROPFIND");
            await Task.Delay(4000);
            Check(await ProxyCount("PROPFIND") == after, "nothing asked after Stop");
            Check((await RoundTrip(c, windowId)) < 2000, "the window answers");
            notes.Add($"stopped after {after} listings");
            await Proxy("busy=1&retry=30");
            await SearchFor(window, "nothing-at-all");
            Check(await Eventually(() => Task.FromResult(SearchStatusText(window).Contains("asked to wait")), 20000, 300), "a busy server stops the walk and it is said: " + SearchStatusText(window));
            notes.Add("busy: " + SearchStatusText(window));
        }
        finally
        {
            await RemoteCleanup(c, windowId, top, notes);
            try { await c.Call("document.close", new { documentId = local }); } catch { }
        }
    }
}
