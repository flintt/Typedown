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
/// RT01-RT04 (docs/remote-tree-design.md §1, §2, §6): the side bar's remote folders against the test servers (WsgiDAV
/// through the fault proxy on 8784, MinIO on 8781). The files are put on the servers by the driver itself (another
/// client); what is checked is what the tree shows, what the servers were asked (the proxy counts requests), and that
/// the window answers throughout.
/// </summary>
internal static partial class Program
{
    private static string DavProxyUrl => $"http://{StorageHost}:8784/dav/";

    /// <summary>A request to the test WebDAV directly (not through the proxy), with a body when given.</summary>
    private static async Task<HttpResponseMessage> DavSend(string method, string path, string? body = null)
    {
        var request = new HttpRequestMessage(new HttpMethod(method), DavUrl + string.Join("/", path.Split('/').Select(Uri.EscapeDataString)));
        request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes(DavUser + ":" + DavPass)));
        if (body != null) request.Content = new StringContent(body, Encoding.UTF8, "text/markdown");
        return await storageCheck.SendAsync(request);
    }

    /// <summary>A file on the test WebDAV, its folders made first.</summary>
    private static async Task DavFile(string path, string text)
    {
        var parts = path.Split('/');
        for (var i = 1; i < parts.Length; i++) (await DavSend("MKCOL", string.Join("/", parts.Take(i)) + "/")).Dispose();
        using var put = await DavSend("PUT", path, text);
        if (!put.IsSuccessStatusCode) throw new CaseFailed($"could not put {path} on the test WebDAV: {(int)put.StatusCode}");
    }

    /// <summary>An object in the test MinIO.</summary>
    private static async Task MinioPut(string key, string text, string type = "text/markdown")
    {
        var target = new Typedown.Core.Services.S3Uploader.Target { Endpoint = MinioEndpoint, Bucket = MinioBucket, PathStyle = true, AccessKey = MinioAccessKey, SecretKey = MinioSecret };
        using var request = Typedown.Core.Services.S3Uploader.CreatePut(target, key, Encoding.UTF8.GetBytes(text), type, DateTime.UtcNow);
        using var response = await storageCheck.SendAsync(request);
        if (!response.IsSuccessStatusCode) throw new CaseFailed($"could not put {key} in the test MinIO: {(int)response.StatusCode}");
    }

    /// <summary>The fault proxy told what to do (mode=…, busy=…, reset=1); its state.</summary>
    private static async Task<JObject> Proxy(string query, int port = 8784) =>
        JObject.Parse(await storageCheck.GetStringAsync($"http://{StorageHost}:{port}/_ctl?{query}"));

    private static async Task<int> ProxyCount(string method, int port = 8784) =>
        (int?)(await Proxy("x=0", port))["methods"]?[method] ?? 0;

    private static async Task<JObject> RemoteTree(Client c, string windowId) => (JObject)await c.Call("test.remote.tree", new { windowId });

    /// <summary>The rows under the root at a depth (0: the root's own level), by name, as the tree has them.</summary>
    private static List<string> RowNames(JObject tree, int depth = 0) =>
        ((JArray)tree["rows"]!).Where(r => (int)r["depth"]! == depth).Select(r => (string)r["name"]!).ToList();

    private static JObject? RowOf(JObject tree, string name) => ((JArray)tree["rows"]!).OfType<JObject>().FirstOrDefault(r => (string?)r["name"] == name);

    /// <summary>The tree's rows once a condition on them holds; a failure naming what it showed when it does not.</summary>
    private static async Task<JObject> TreeWhen(Client c, string windowId, Func<JObject, bool> condition, string what, int ms = 20000)
    {
        JObject tree = new();
        if (!await Eventually(async () => condition(tree = await RemoteTree(c, windowId)), ms, 200))
            throw new CaseFailed($"{what}: the tree shows {string.Join(", ", ((JArray?)tree["rows"])?.Select(r => $"{r["depth"]}:{r["name"]}") ?? Array.Empty<string>())} (note: {tree["note"]})");
        return tree;
    }

    /// <summary>A saved connection, a remote folder on it and the side bar rooted there (set-up through the test host).</summary>
    private static async Task<(string Connection, string Location)> RemoteSetup(Client c, string windowId, string name, string folder, bool s3 = false, bool probe = false, int davPort = 8784)
    {
        var connection = (string)(await c.Call("test.remote.connection", s3
            ? new { kind = "s3", name, url = MinioEndpoint, user = MinioAccessKey, secret = MinioSecret, region = "us-east-1", pathStyle = true }
            : (object)new { kind = "webdav", name, url = $"http://{StorageHost}:{davPort}/dav/", user = DavUser, secret = DavPass, region = "", pathStyle = false }))["id"]!;
        var location = (string)(await c.Call("test.remote.add", new { connection, bucket = s3 ? MinioBucket : "", folder, name, probe }))["id"]!;
        // The side bar on its files (an earlier case may have left the search showing).
        await c.Call("window.setView", new { windowId, sidePane = new { open = true, page = "files" } });
        await c.Call("test.remote.root", new { windowId, path = $"remote:{location}/" });
        return (connection, location);
    }

    private static async Task RemoteCleanup(Client c, string windowId, string davFolder, List<string> notes)
    {
        try { await Proxy("mode=forward"); } catch (Exception ex) { notes.Add("proxy: " + ex.Message); }
        try { await c.Call("test.remote.root", new { windowId, path = "" }); } catch { }
        try { await c.Call("test.remote.reset", new { }); } catch (Exception ex) { notes.Add("reset: " + ex.Message); }
        if (davFolder != null) try { (await DavSend("DELETE", davFolder)).Dispose(); } catch { }
    }

    /// <summary>The picture of the side bar for the report, kept beside the run's results.</summary>
    private static string SideBarShot(string name) => Screenshot(name);

    /// <summary>
    /// RT01: Add remote folder… with the real mouse: the root's menu, the dialog (a connection picked, two folders entered
    /// by clicking their rows, the name it proposes, Add); the tree is then rooted at the folder - its own level listed,
    /// the documents and folders shown as the local tree shows them (hidden names, pictures left out), the root named by
    /// the location; a folder opened lists its level only (one request; the folder inside it is not listed until opened);
    /// the location is kept (remote-locations.json), offered in the root's menu and in Settings > Cloud storage.
    /// </summary>
    private static async Task RT01(List<string> notes)
    {
        using var c = await Session("e2e RT01");
        var run = Guid.NewGuid().ToString("N").Substring(0, 8);
        var id = await Open(c, Fixture($"rt01-{run}.md", "# RT01\n"));
        var windowId = await WindowIdOf(c, id);
        var window = await WindowOf(windowId, c);
        var box = $"e2e/rt01-box-{run}/";
        var top = box + $"rt01-{run}/";
        var name = "RT01 NAS " + run;
        try
        {
            foreach (var f in new[] { "2026/产品方案.md", "2026/会议记录.md", "2026/草稿/x.md", "图片/a.png", ".hidden.md", "readme.md", "中文 空格.md", "笔记.txt" })
                await DavFile(top + f, "# " + f + "\n");
            // The connection's address is a folder of this run's (the shared e2e folder has more entries than the dialog's list
            // shows at once, and the list makes rows only near what is shown).
            await DavFile(box + "keep.md", "x");
            var connection = (string)(await c.Call("test.remote.connection", new { kind = "webdav", name, url = DavProxyUrl + box, user = DavUser, secret = DavPass }))["id"]!;
            await c.Call("test.window.navigate", new { windowId, route = "Main" });
            await c.Call("window.setView", new { windowId, sidePane = new { open = true, page = "files" } });
            await Task.Delay(800);

            // The root's menu: Add remote folder…
            await Click(window, await WaitFor(window, "FolderRootButton", 10000));
            AutomationElement? add = null;
            Check(await Eventually(() => Task.FromResult((add = FindAnywhereInHost(window, "FolderNav-AddRemote")) != null), 5000), "the root's menu offers Add remote folder");
            await ClickInPopup(window, add!);

            // The dialog: the connection, then e2e and the run's folder, entered by clicking.
            var connectionBox = await WaitForAnywhere(window, "RemoteFolderConnection", 10000);
            await Click(window, connectionBox);
            AutomationElement? item = null;
            Check(await Eventually(() => Task.FromResult((item = FindAnywhereInHost(window, "RemoteFolderConnection-" + connection)) != null), 5000), "the connection is offered");
            // Clicked when the open list shows it; chosen through the list's own selection when it lies off its view.
            await Task.Delay(400);
            var rect = item!.Current.BoundingRectangle;
            if (!rect.IsEmpty && rect.Width > 0 && !item.Current.IsOffscreen) await ClickInPopup(window, item);
            else
            {
                notes.Add("the connection's entry is off the list's view: chosen through its selection");
                ((SelectionItemPattern)item.GetCurrentPattern(SelectionItemPattern.Pattern)).Select();
                if (connectionBox.TryGetCurrentPattern(ExpandCollapsePattern.Pattern, out var ec)) ((ExpandCollapsePattern)ec).Collapse();
            }
            // The list closed before the rows are clicked: with one saved connection the dialog has chosen it already, and
            // the driver's click on its entry in the open list does not always land (jobs 1180-1182: the box was still
            // Expanded, so the first click on a row only closed it - WinUI's light dismiss, not the dialog). Said when so.
            await Task.Delay(400);
            if (connectionBox.TryGetCurrentPattern(ExpandCollapsePattern.Pattern, out var listPattern) && ((ExpandCollapsePattern)listPattern).Current.ExpandCollapseState == ExpandCollapseState.Expanded)
            {
                notes.Add("DRIVER: the click on the connection's entry left the list open; closed through UI Automation");
                ((ExpandCollapsePattern)listPattern).Collapse();
                await Task.Delay(400);
            }
            var chosenState = (await c.Call("test.remote.tree", new { windowId }))["dialog"];
            Check((string?)chosenState?["result"] == "listed", "the connection chosen and its folder listed: " + chosenState?.ToString(Newtonsoft.Json.Formatting.None));
            async Task Enter(string folder)
            {
                AutomationElement? row = null;
                if (!await Eventually(() => Task.FromResult((row = FindAnywhereInHost(window, "RemoteFolderRow-" + folder)) != null), 20000))
                {
                    var state = await c.Call("test.remote.tree", new { windowId });
                    throw new CaseFailed($"the dialog lists the folder '{folder}': {state["dialog"]?.ToString(Newtonsoft.Json.Formatting.None)}");
                }
                var before = (string?)(await c.Call("test.remote.tree", new { windowId }))["dialog"]?["folder"];
                await Click(window, row!);
                // One click enters it.
                Check(await Eventually(async () => (string?)(await c.Call("test.remote.tree", new { windowId }))["dialog"]?["folder"] != before, 3000, 150),
                    $"one click on the row {folder} enters it");
            }
            // The name proposed follows the folder shown at each step, until typed over (it once stayed at the first one
            // proposed: WinUI's TextChanged comes after the setting, and the dialog took its own name for one typed).
            async Task NameFollows(string folder)
            {
                var want = name + " · " + folder;
                string? seen = null;
                var ok = await Eventually(async () =>
                {
                    await Task.CompletedTask;
                    seen = (string?)((ValuePattern)(await WaitForAnywhere(window, "RemoteFolderName", 5000)).GetCurrentPattern(ValuePattern.Pattern)).Current.Value;
                    return seen == want;
                }, 3000, 150);
                Check(ok, $"the name proposed follows the folder ({folder}): {seen}");
            }
            await Enter("rt01-" + run);
            await NameFollows("rt01-" + run);
            await Enter("2026");
            await NameFollows("2026");
            await Enter("..");
            var tree = await TreeWhen(c, windowId, t => (string?)t["dialog"]?["folder"] == $"rt01-{run}/" && (string?)t["dialog"]?["result"] == "listed", "the dialog shows the run's folder (in, in again, up)");
            var folders = ((JArray)tree["dialog"]!["folders"]!).Select(x => (string)x!).ToList();
            notes.Add("the dialog lists: " + string.Join(", ", folders));
            Check(folders.SequenceEqual(new[] { "2026", "图片" }), "its folders, not .hidden ones: " + string.Join(", ", folders));
            var proposed = (string?)((ValuePattern)(await WaitForAnywhere(window, "RemoteFolderName", 5000)).GetCurrentPattern(ValuePattern.Pattern)).Current.Value;
            Check(proposed == name + " · rt01-" + run, "the name proposed is the connection's and the folder's: " + proposed);
            notes.Add("shot, the dialog: " + SideBarShot("RT01-1-dialog"));
            await Click(window, await WaitForAnywhere(window, "RemoteFolderAdd", 5000));
            tree = await TreeWhen(c, windowId, t => (bool?)t["dialog"]?["open"] == false && (bool?)t["remote"] == true, "Add closes the dialog and roots the tree there", 30000);
            var location = (string)((JArray)tree["locations"]!).First(l => (string?)l["connection"] == connection)["id"]!;
            notes.Add($"added {location}: {tree["dialog"]!["result"]}, mode {((JArray)tree["locations"]!).First(l => (string?)l["id"] == location)["mode"]}");
            Check((string?)((JArray)tree["locations"]!).First(l => (string?)l["id"] == location)["mode"] == "Reliable", "WsgiDAV through the proxy is reliable for versions");
            Check((string?)tree["root"] == $"remote:{location}/", "the tree's root is the remote folder: " + tree["root"]);
            Check((string?)tree["rootName"] == proposed, "the root is named by the location: " + tree["rootName"]);

            tree = await TreeWhen(c, windowId, t => RowNames(t).Count == 5, "the folder's level is listed");
            var rows = RowNames(tree);
            notes.Add("the root's rows: " + string.Join(", ", rows));
            Check(rows.SequenceEqual(new[] { "2026", "图片", "readme.md", "笔记.txt", "中文 空格.md" }) || rows.Take(2).SequenceEqual(new[] { "2026", "图片" }) && rows.Skip(2).OrderBy(x => x).SequenceEqual(new[] { "readme.md", "中文 空格.md", "笔记.txt" }.OrderBy(x => x)),
                "folders first, then the documents; no .hidden.md, no picture: " + string.Join(", ", rows));
            Check(TreeRow(window, "readme.md") != null, "the rows are on the screen");
            notes.Add("shot, the remote root: " + SideBarShot("RT01-2-root"));

            // A folder opened lists its own level, once; the folder inside it is not listed until opened.
            await Proxy("reset=1");
            await Click(window, TreeRow(window, "2026") ?? throw new CaseFailed("no row 2026"));
            tree = await TreeWhen(c, windowId, t => RowNames(t, 1).Count == 3, "2026 opened lists its level");
            var inner = RowNames(tree, 1);
            notes.Add("2026: " + string.Join(", ", inner));
            Check(inner[0] == "草稿" && inner.Skip(1).OrderBy(x => x).SequenceEqual(new[] { "产品方案.md", "会议记录.md" }.OrderBy(x => x)), "2026's rows: " + string.Join(", ", inner));
            Check((bool?)RowOf(tree, "草稿")?["expanded"] == false, "草稿 is not opened");
            await Task.Delay(1500);
            var propfinds = await ProxyCount("PROPFIND");
            notes.Add($"requests for opening 2026: {propfinds} PROPFIND");
            Check(propfinds == 1, "one listing for the folder opened, none for the folder inside it: " + propfinds);
            notes.Add("shot, 2026 opened: " + SideBarShot("RT01-3-opened"));

            // Kept, and offered again: the file, the root's menu, Settings > Cloud storage.
            var kept = ReadQuietly(Path.Combine(testRoot, "remote-locations.json"));
            Check(kept.Contains(location) && kept.Contains(connection) && !kept.Contains(DavPass), "remote-locations.json keeps it (no password): " + kept);
            var menu = (JArray)(await c.Call("test.folder.menu", new { windowId }))["entries"]!;
            Check(menu.Any(e => ((string?)e["id"] ?? "").StartsWith("FolderNav-Remote-") && (string?)e["text"] == proposed), "the root's menu lists it");
            Check(menu.Any(e => (string?)e["id"] == "FolderNav-AddRemote"), "and Add remote folder");
            await c.Call("test.window.navigate", new { windowId, route = "Settings/CloudStorage" });
            await WaitFor(window, "CloudStorageLocation-" + location, 10000);
            notes.Add("shot, Settings > Cloud storage: " + SideBarShot("RT01-4-settings"));
            await c.Call("test.window.navigate", new { windowId, route = "Main" });
            await Task.Delay(800);
            Check((await RoundTrip(c, windowId)) < 2000, "the window answers");
        }
        finally
        {
            try { await CloseMenus(); } catch { }
            await RemoteCleanup(c, windowId, box, notes);
            try { await c.Call("document.close", new { documentId = id }); } catch { }
        }
    }

    /// <summary>An element by automation id in the window or a popup of its process, once it is there.</summary>
    private static async Task<AutomationElement> WaitForAnywhere(IntPtr window, string automationId, int ms = 5000)
    {
        AutomationElement? found = null;
        if (!await Eventually(() => Task.FromResult((found = FindAnywhereInHost(window, automationId)) != null), ms, 100))
            throw new CaseFailed($"'{automationId}' did not appear within {ms} ms");
        return found!;
    }

    /// <summary>
    /// RT02: no polling, and a refresh asks for what is open only. Files added and removed by another client are not seen
    /// by themselves; the refresh button lists the root again (the new one shown, the gone one taken out); a folder kept
    /// open is listed again with it (F5, the tree focused), a closed one is not asked; Jianguoyun's limits (no Depth:
    /// infinity, no MKCOL at the top) are never met by browsing.
    /// </summary>
    private static async Task RT02(List<string> notes)
    {
        using var c = await Session("e2e RT02");
        var run = Guid.NewGuid().ToString("N").Substring(0, 8);
        var id = await Open(c, Fixture($"rt02-{run}.md", "# RT02\n"));
        var windowId = await WindowIdOf(c, id);
        var window = await WindowOf(windowId, c);
        var top = $"e2e/rt02-{run}/";
        try
        {
            await DavFile(top + "a.md", "a");
            await DavFile(top + "sub/b.md", "b");
            await c.Call("test.window.navigate", new { windowId, route = "Main" });
            await RemoteSetup(c, windowId, "RT02 " + run, top);
            await TreeWhen(c, windowId, t => RowNames(t).SequenceEqual(new[] { "sub", "a.md" }), "the root listed");

            await DavFile(top + "c.md", "c");
            (await DavSend("DELETE", top + "a.md")).Dispose();
            await Proxy("reset=1");
            await Task.Delay(3000);
            var tree = await RemoteTree(c, windowId);
            Check(RowNames(tree).SequenceEqual(new[] { "sub", "a.md" }), "nothing asked by itself: the tree is as it was " + string.Join(", ", RowNames(tree)));
            Check(await ProxyCount("PROPFIND") == 0, "and the server was not asked");

            await Click(window, await WaitFor(window, "FolderRemoteRefresh", 5000));
            tree = await TreeWhen(c, windowId, t => RowNames(t).SequenceEqual(new[] { "sub", "c.md" }), "the refresh button lists the root again");
            Check(await ProxyCount("PROPFIND") == 1, "one request");

            await Click(window, TreeRow(window, "sub") ?? throw new CaseFailed("no row sub"));
            await TreeWhen(c, windowId, t => RowNames(t, 1).SequenceEqual(new[] { "b.md" }), "sub opened");
            await DavFile(top + "sub/d.md", "d");
            // A click on a file opens it: done first, and the count started after it (a click on the open file asks nothing).
            await Click(window, TreeRow(window, "c.md") ?? throw new CaseFailed("no row c.md"));
            await RemoteDocWhen(c, windowId, d => ((string?)d["remote"] ?? "").EndsWith("/c.md"), "c.md opened", 15000);
            await Proxy("mode=jianguoyun");
            await Click(window, TreeRow(window, "c.md") ?? throw new CaseFailed("no row c.md"));
            await Task.Delay(800);
            Chord("F5");
            tree = await TreeWhen(c, windowId, t => RowNames(t, 1).SequenceEqual(new[] { "b.md", "d.md" }), "F5 lists the open folder again");
            await Task.Delay(1000);
            var both = await ProxyCount("PROPFIND");
            notes.Add($"F5 with sub open: {both} PROPFIND (Jianguoyun's limits on)");
            Check(both == 2, "the root and the open folder, each once (none refused for Depth: infinity): " + both);

            await Proxy("mode=forward");
            await Click(window, TreeRow(window, "sub") ?? throw new CaseFailed("no row sub"));
            await TreeWhen(c, windowId, t => (bool?)RowOf(t, "sub")?["expanded"] == false, "sub closed");
            await Proxy("reset=1");
            await Click(window, await WaitFor(window, "FolderRemoteRefresh", 5000));
            await Task.Delay(2500);
            var one = await ProxyCount("PROPFIND");
            Check(one == 1, "a closed folder is not listed by a refresh: " + one);
            Check((await RoundTrip(c, windowId)) < 2000, "the window answers");
            notes.Add("shot: " + SideBarShot("RT02-refreshed"));
        }
        finally
        {
            await RemoteCleanup(c, windowId, top, notes);
            try { await c.Call("document.close", new { documentId = id }); } catch { }
        }
    }

    /// <summary>
    /// RT03: large folders and S3. A WebDAV folder of 1,205 documents shows 1,000 and "Show 205 more (1,205 in all)",
    /// which shows the rest; "Loading…" only when a listing takes over a second, and a folder closed while it is listed
    /// stops the request (the log says cancelled) and shows nothing late. S3: 1,005 objects come a page of 1,000 at a time
    /// ("Show 1,000 more" asks for the next page); an empty folder (its "name/" marker) and a folder that is only a
    /// prefix both show as folders; the marker itself is not a row.
    /// </summary>
    private static async Task RT03(List<string> notes)
    {
        using var c = await Session("e2e RT03");
        var run = Guid.NewGuid().ToString("N").Substring(0, 8);
        var id = await Open(c, Fixture($"rt03-{run}.md", "# RT03\n"));
        var windowId = await WindowIdOf(c, id);
        var window = await WindowOf(windowId, c);
        var top = $"e2e/rt03-{run}/";
        var prefix = $"e2e/rt03-{run}/";
        try
        {
            var clock = Stopwatch.StartNew();
            await DavFile(top + "slow/s.md", "s");
            await DavFile(top + "quick/q.md", "q");
            (await DavSend("MKCOL", top + "big/")).Dispose();
            var throttle = new System.Threading.SemaphoreSlim(16);
            await Task.WhenAll(Enumerable.Range(0, 1205).Select(async i =>
            {
                await throttle.WaitAsync();
                try
                {
                    using var r = await DavSend("PUT", $"{top}big/f{i:D4}.md", "x");
                    if (!r.IsSuccessStatusCode) throw new CaseFailed($"could not put big/f{i:D4}.md: {(int)r.StatusCode}");
                }
                finally { throttle.Release(); }
            }));
            notes.Add($"1205 files put in {clock.Elapsed.TotalSeconds:0} s");
            await c.Call("test.window.navigate", new { windowId, route = "Main" });
            await RemoteSetup(c, windowId, "RT03 dav " + run, top);
            await TreeWhen(c, windowId, t => RowNames(t).SequenceEqual(new[] { "big", "quick", "slow" }), "the root listed");

            await Click(window, TreeRow(window, "big") ?? throw new CaseFailed("no row big"));
            var tree = await TreeWhen(c, windowId, t => RowNames(t, 1).Count == 1001, "big shows 1000 and a row for more", 30000);
            var more = RowNames(tree, 1).Last();
            notes.Add("big's last row: " + more);
            Check((bool?)RowOf(tree, more)?["notice"] == true && (bool?)RowOf(tree, more)?["action"] == true && more.Contains("205") && more.Contains("1205"), "the last row offers the 205 more of 1205: " + more);
            notes.Add("shot, 1000 shown: " + SideBarShot("RT03-1-thousand"));
            await Click(window, TreeRow(window, "big") ?? throw new CaseFailed("no row big"));
            await TreeWhen(c, windowId, t => (bool?)RowOf(t, "big")?["expanded"] == false, "big closed");
            // Opened again: the same rows at once (no listing in two minutes), the row for more at the end.
            await Proxy("reset=1");
            await Click(window, TreeRow(window, "big") ?? throw new CaseFailed("no row big"));
            await TreeWhen(c, windowId, t => RowNames(t, 1).Count == 1001, "big opened again");
            Check(await ProxyCount("PROPFIND") == 0, "opened again within two minutes: not asked again");
            await c.Call("test.remote.showMore", new { windowId, folder = "big/" });
            await TreeWhen(c, windowId, t => RowNames(t, 1).Count == 1205 && !RowNames(t, 1).Any(n => n.Contains("1205")), "Show more shows the rest");
            await Click(window, TreeRow(window, "big") ?? throw new CaseFailed("no row big"));
            await TreeWhen(c, windowId, t => (bool?)RowOf(t, "big")?["expanded"] == false, "big closed");

            // A quick answer shows no "Loading…"; a slow one does after a second, and closing the folder stops it.
            await Proxy("mode=slow&delay=0.3");
            var sawLoading = false;
            await Click(window, TreeRow(window, "quick") ?? throw new CaseFailed("no row quick"));
            await Eventually(async () =>
            {
                var t = await RemoteTree(c, windowId);
                sawLoading |= RowNames(t, 1).Any(n => (string?)RowOf(t, n)?["glyph"] == "");
                return RowNames(t, 1).SequenceEqual(new[] { "q.md" });
            }, 10000, 50);
            Check(!sawLoading, "a listing of 0.3 s shows no Loading row");
            await Click(window, TreeRow(window, "quick") ?? throw new CaseFailed("no row quick"));
            await TreeWhen(c, windowId, t => (bool?)RowOf(t, "quick")?["expanded"] == false, "quick closed");
            await Proxy("mode=slow&delay=6");
            var cancelledBefore = LogLines("-> cancelled").Count;
            clock.Restart();
            await Click(window, TreeRow(window, "slow") ?? throw new CaseFailed("no row slow"));
            await Task.Delay(400);
            tree = await RemoteTree(c, windowId);
            Check(!RowNames(tree, 1).Any(n => n.Length > 0), "nothing said in the first second: " + string.Join(", ", RowNames(tree, 1)));
            tree = await TreeWhen(c, windowId, t => RowNames(t, 1).Any(n => (string?)RowOf(t, n)?["glyph"] == ""), "Loading… after a second", 4000);
            notes.Add($"Loading shown after {clock.ElapsedMilliseconds} ms: {RowNames(tree, 1).FirstOrDefault()}");
            await Task.Delay(300);
            notes.Add("shot, loading: " + SideBarShot("RT03-2-loading"));
            await Click(window, TreeRow(window, "slow") ?? throw new CaseFailed("no row slow"));
            await Task.Delay(7000);
            tree = await RemoteTree(c, windowId);
            Check((bool?)RowOf(tree, "slow")?["expanded"] == false, "slow stays closed");
            Check(!((JArray)tree["rows"]!).Any(r => (string?)r["name"] == "s.md"), "its late listing shows nothing");
            Check(LogLines("-> cancelled").Count > cancelledBefore, "the listing was called off (the log says cancelled)");
            Check((await RoundTrip(c, windowId)) < 2000, "the window answers");
            await Proxy("mode=forward");
            await c.Call("test.remote.root", new { windowId, path = "" });
            await c.Call("test.remote.reset", new { });

            // S3: pages of 1000, markers and prefixes.
            clock.Restart();
            await Task.WhenAll(Enumerable.Range(0, 1005).Select(async i =>
            {
                await throttle.WaitAsync();
                try { await MinioPut($"{prefix}f{i:D4}.md", "x"); }
                finally { throttle.Release(); }
            }));
            await MinioPut(prefix + "empty/", "", "application/x-directory");
            await MinioPut(prefix + "implicit/x.md", "x");
            notes.Add($"1007 objects put in {clock.Elapsed.TotalSeconds:0} s");
            await RemoteSetup(c, windowId, "RT03 s3 " + run, prefix, s3: true);
            tree = await TreeWhen(c, windowId, t => RowNames(t).Count == 1001, "the first page of 1000 and a row for more", 30000);
            var next = RowNames(tree).Last();
            Check((bool?)RowOf(tree, next)?["notice"] == true && next.Contains("1000"), "a row offers the next 1000: " + next);
            // The page is in the keys' order: "empty/" (the marker's folder) is in it, "implicit/" (a prefix only) on the next.
            Check(RowNames(tree)[0] == "empty" && (bool?)RowOf(tree, "empty")?["folder"] == true, "the marker's folder is a folder, first: " + string.Join(", ", RowNames(tree).Take(3)));
            notes.Add("shot, S3: " + SideBarShot("RT03-3-s3"));
            await c.Call("test.remote.showMore", new { windowId, folder = "" });
            tree = await TreeWhen(c, windowId, t => RowNames(t).Count == 1007, "the next page comes", 30000);
            Check(RowNames(tree).Take(2).SequenceEqual(new[] { "empty", "implicit" }), "the prefix's folder is a folder too: " + string.Join(", ", RowNames(tree).Take(3)));
            await Click(window, TreeRow(window, "empty") ?? throw new CaseFailed("no row empty"));
            await Click(window, TreeRow(window, "implicit") ?? throw new CaseFailed("no row implicit"));
            tree = await TreeWhen(c, windowId, t => RowNames(t, 1).SequenceEqual(new[] { "x.md" }), "the prefix's folder lists its object; the empty one nothing");
            Check(!RowNames(tree, 1).Contains(""), "the marker is not a row");
        }
        finally
        {
            await RemoteCleanup(c, windowId, top, notes);
            try { await c.Call("document.close", new { documentId = id }); } catch { }
        }
    }

    /// <summary>
    /// RT04: failures said where they are, the window answering throughout. A level that cannot be listed (500) says so on
    /// that level only, with a retry that lists it once the server is well; a server that does not answer leaves the last
    /// list and says since when ("showing the list of 12:03"), the note's click lists again; a busy server (503) is said
    /// with its wait; a password refused (401) stops the connection's requests and the row offers to edit it - the editor,
    /// the password saved, the level listed. No watchdog record.
    /// </summary>
    private static async Task RT04(List<string> notes)
    {
        using var c = await Session("e2e RT04");
        var run = Guid.NewGuid().ToString("N").Substring(0, 8);
        var id = await Open(c, Fixture($"rt04-{run}.md", "# RT04\n"));
        var windowId = await WindowIdOf(c, id);
        var window = await WindowOf(windowId, c);
        var top = $"e2e/rt04-{run}/";
        var watchdogBefore = LogLines("UI watchdog: the").Count;
        var slowest = 0L;
        async Task Answering(string what)
        {
            var ms = await RoundTrip(c, windowId);
            slowest = Math.Max(slowest, ms);
            Check(ms < 2000, $"the window answers ({ms} ms) {what}");
        }
        try
        {
            await DavFile(top + "a.md", "a");
            await DavFile(top + "sub/b.md", "b");
            await DavFile(top + "other/c.md", "c");
            await c.Call("test.window.navigate", new { windowId, route = "Main" });
            await RemoteSetup(c, windowId, "RT04 " + run, top);
            await TreeWhen(c, windowId, t => RowNames(t).SequenceEqual(new[] { "other", "sub", "a.md" }), "the root listed");

            // One level fails: said there only, retried there.
            await Proxy("mode=flaky&every=1");
            await Click(window, TreeRow(window, "sub") ?? throw new CaseFailed("no row sub"));
            var tree = await TreeWhen(c, windowId, t => RowNames(t, 1).Count == 1 && (bool?)RowOf(t, RowNames(t, 1)[0])?["action"] == true, "sub says it could not be listed");
            var failed = RowNames(tree, 1)[0];
            notes.Add("sub's row: " + failed);
            Check(RowNames(tree).SequenceEqual(new[] { "other", "sub", "a.md" }), "the root's rows stay");
            Check(string.IsNullOrEmpty((string?)tree["note"]), "a level's failure is not the server unreachable");
            notes.Add("shot, a level failed: " + SideBarShot("RT04-1-level"));
            await Proxy("mode=forward");
            await Click(window, TreeRow(window, failed) ?? throw new CaseFailed("no row " + failed));
            await TreeWhen(c, windowId, t => RowNames(t, 1).SequenceEqual(new[] { "b.md" }), "the retry lists sub");

            // The server does not answer: the last list stays, and says since when.
            await Proxy("mode=silent");
            await Click(window, await WaitFor(window, "FolderRemoteRefresh", 5000));
            var clock = Stopwatch.StartNew();
            for (var i = 0; i < 6; i++) { await Task.Delay(1000); await Answering("while the server does not answer"); }
            tree = await TreeWhen(c, windowId, t => !string.IsNullOrEmpty((string?)t["note"]), "the note says the server cannot be reached", 30000);
            var note = (string)tree["note"]!;
            notes.Add($"after {clock.Elapsed.TotalSeconds:0} s: {note}");
            Check(System.Text.RegularExpressions.Regex.IsMatch(note, @"\d{1,2}:\d{2}"), "the note says when the list was made: " + note);
            Check(RowNames(tree).SequenceEqual(new[] { "other", "sub", "a.md" }) && RowNames(tree, 1).SequenceEqual(new[] { "b.md" }), "the last list stays");
            Check(clock.Elapsed < TimeSpan.FromSeconds(30), "said within the listing's limit");
            notes.Add("shot, offline: " + SideBarShot("RT04-2-offline"));
            await Proxy("mode=forward");
            await Click(window, await WaitFor(window, "FolderRemoteNote", 5000));
            await TreeWhen(c, windowId, t => string.IsNullOrEmpty((string?)t["note"]), "the note's click lists again and the note goes");

            // Busy.
            await Proxy("busy=1&retry=5");
            await Click(window, await WaitFor(window, "FolderRemoteRefresh", 5000));
            tree = await TreeWhen(c, windowId, t => ((string?)t["note"] ?? "").Contains("5"), "the note says the server is busy and for how long");
            notes.Add("busy: " + tree["note"]);
            await Proxy("busy=0");
            await Task.Delay(5500);
            await Click(window, await WaitFor(window, "FolderRemoteNote", 5000));
            await TreeWhen(c, windowId, t => string.IsNullOrEmpty((string?)t["note"]), "listed again after the wait");

            // The password refused: the connection stops; the row opens the editor; saved, the level is listed.
            await Proxy("mode=auth&reset=1");
            await Click(window, TreeRow(window, "other") ?? throw new CaseFailed("no row other"));
            string OtherRow(JObject t)
            {
                var rows = ((JArray)t["rows"]!).OfType<JObject>().ToList();
                var at = rows.FindIndex(r => (string?)r["name"] == "other");
                return at >= 0 && at + 1 < rows.Count && (int)rows[at + 1]["depth"]! == 1 && (bool?)rows[at + 1]["action"] == true ? (string)rows[at + 1]["name"]! : "";
            }
            tree = await TreeWhen(c, windowId, t => (string?)t["problem"] == "AuthFailed" && OtherRow(t).Length > 0, "other says the password was refused");
            var refused = OtherRow(tree);
            notes.Add("other's row: " + refused);
            await Click(window, await WaitFor(window, "FolderRemoteRefresh", 5000));
            await Task.Delay(1500);
            var asked = (int?)(await Proxy("x=0"))["count"] ?? -1;
            Check(asked == 1, "after the refusal nothing more is sent (a NAS blocks an address after a few): " + asked);
            tree = await RemoteTree(c, windowId);
            Check(RowNames(tree).SequenceEqual(new[] { "other", "sub", "a.md" }), "the rows shown stay");
            Check(!string.IsNullOrEmpty((string?)tree["note"]), "the note says the password was refused: " + tree["note"]);
            notes.Add("refused, the note: " + tree["note"]);
            notes.Add("shot, refused: " + SideBarShot("RT04-3-refused"));
            await Proxy("mode=forward");
            await Click(window, TreeRow(window, refused) ?? throw new CaseFailed("no row " + refused));
            await WaitFor(window, "CloudStorageName", 10000);
            await c.Call("test.edition.set", new { windowId, name = "phone.storageSecret", value = "secret:" + DavPass });
            await Click(window, await WaitFor(window, "CloudStorageSave"));
            await WaitGone(window, "CloudStorageName", 20000);
            await TreeWhen(c, windowId, t => (string?)t["problem"] == "None" && RowNames(t, 1).Contains("c.md") && string.IsNullOrEmpty((string?)t["note"]), "saved: other is listed", 20000);
            await Answering("at the end");

            var blocked = LogLines("UI watchdog: the").Skip(watchdogBefore).ToList();
            notes.Add($"watchdog: {(blocked.Count == 0 ? "nothing logged" : string.Join(" | ", blocked.TakeLast(5)))}; slowest answer {slowest} ms");
            Check(blocked.Count == 0, "the UI watchdog logged no block");
        }
        finally
        {
            try { await CloseMenus(); } catch { }
            await RemoteCleanup(c, windowId, top, notes);
            try { await c.Call("document.close", new { documentId = id }); } catch { }
        }
    }

    /// <summary>
    /// RT24: the user's list, 71, on a remote root - the pointer resting on a remote folder or file brought up the refresh
    /// key's tooltip (F5); none now, and F5 still lists the root again.
    /// </summary>
    private static async Task RT24(List<string> notes)
    {
        using var c = await Session("e2e RT24");
        var run = Guid.NewGuid().ToString("N").Substring(0, 8);
        var id = await Open(c, Fixture($"rt24-{run}.md", "# RT24\n"));
        var windowId = await WindowIdOf(c, id);
        var window = await WindowOf(windowId, c);
        var top = $"e2e/rt24-{run}/";
        try
        {
            await DavFile(top + "folder/a.md", "a");
            await DavFile(top + "b.md", "b");
            await c.Call("test.window.navigate", new { windowId, route = "Main" });
            await RemoteSetup(c, windowId, "RT24 " + run, top);
            await TreeWhen(c, windowId, t => RowNames(t).SequenceEqual(new[] { "folder", "b.md" }), "the root listed");
            await Activate(window);
            await NoKeyTipOnRows(window, notes, "a remote tree", await RowWhen(window, "folder"), await RowWhen(window, "b.md"));
            await DavFile(top + "c.md", "c");
            await Click(window, await RowWhen(window, "folder"));
            await TreeWhen(c, windowId, t => (bool?)RowOf(t, "folder")?["expanded"] == true, "folder opened");
            Chord("F5");
            await TreeWhen(c, windowId, t => RowNames(t).Contains("c.md"), "F5 still lists the root again");
        }
        finally
        {
            await RemoteCleanup(c, windowId, top, notes);
            try { await c.Call("document.close", new { documentId = id }); } catch { }
        }
    }

    /// <summary>
    /// RT25: how remote folders and documents are marked (the user's list, 73: the cloud was hard to see; the badge
    /// chosen) - the side bar on a remote folder, a remote document's tab beside a local one, the root's menu open; in the
    /// light and the dark theme, a picture of each with where the root button, the tab and the menu's entry are. The
    /// tab's title has no ☁ of its own (its badge marks it); the local tab has no badge.
    /// </summary>
    private static async Task RT25(List<string> notes)
    {
        using var c = await Session("e2e RT25");
        var run = Guid.NewGuid().ToString("N").Substring(0, 8);
        var id = await Open(c, Fixture($"本地笔记-{run}.md", "# 本地笔记\n"));
        var windowId = await WindowIdOf(c, id);
        var window = await WindowOf(windowId, c);
        var top = $"e2e/rt25-{run}/";
        var themeBefore = (int?)(await c.Call("test.settings.get", new { windowId, name = "AppTheme" }))["value"];
        string Rect(AutomationElement? e) { if (e == null) return "none"; var r = e.Current.BoundingRectangle; return $"{(int)r.Left},{(int)r.Top},{(int)r.Width},{(int)r.Height}"; }
        try
        {
            await DavFile(top + "2026/会议记录.md", "# 会议记录\n");
            await DavFile(top + "产品方案.md", "# 产品方案\n\n远程文档\n");
            await c.Call("test.window.navigate", new { windowId, route = "Main" });
            var (_, location) = await RemoteSetup(c, windowId, "我的 NAS", top);
            await TreeWhen(c, windowId, t => RowNames(t).SequenceEqual(new[] { "2026", "产品方案.md" }), "the root listed");
            await Activate(window);
            await OpenRemoteByTree(c, windowId, window, $"remote:{location}/产品方案.md", "产品方案.md");
            foreach (var (theme, themeName) in new[] { (1, "light"), (2, "dark") })
            {
                await c.Call("test.settings.set", new { windowId, name = "AppTheme", value = theme });
                await Task.Delay(1200);
                foreach (var style in new[] { "badge" })
                {
                    await Activate(window);
                    await MoveMouse((10, 10), 4);
                    await Task.Delay(400);
                    var plain = Screenshot($"RT25-{themeName}-{style}");
                    await Click(window, await WaitFor(window, "FolderRootButton", 5000));
                    AutomationElement? entry = null;
                    Check(await Eventually(() => Task.FromResult((entry = FindAnywhereInHost(window, "FolderNav-Remote-0")) != null), 5000), "the root menu lists the remote folder");
                    await Task.Delay(600);
                    var menu = Screenshot($"RT25-{themeName}-{style}-menu");
                    var tab = FindNamed(window, "产品方案.md", ControlType.TabItem) ?? Deep.All(AutomationElement.FromHandle(window), new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.TabItem))
                        .Cast<AutomationElement>().FirstOrDefault(t => t.Current.Name.Contains("产品方案"));
                    Check(tab != null && !tab.Current.Name.Contains("☁"), "the remote tab is there, its title without ☁: " + tab?.Current.Name);
                    notes.Add($"shots {themeName} {style}: {plain} | {menu}; window {Rect(AutomationElement.FromHandle(window))}; root {Rect(FindIn(window, "FolderRootButton"))}; tab {Rect(tab)}; entry {Rect(entry)}");
                    Chord("Esc");
                    await Task.Delay(400);
                }
            }
        }
        finally
        {
            if (themeBefore != null) try { await c.Call("test.settings.set", new { windowId, name = "AppTheme", value = themeBefore }); } catch { }
            foreach (var d in (JArray)(await c.Call("document.list", new { windowId }))["documents"]!)
                if ((string?)d["documentId"] != id) try { await c.Call("document.close", new { documentId = (string)d["documentId"]! }); } catch { }
            await RemoteCleanup(c, windowId, top, notes);
            try { await c.Call("document.close", new { documentId = id }); } catch { }
        }
    }

    /// <summary>
    /// RT26: adding network storage as a new user (the user's list, 72: a message with no next step). No connection saved:
    /// the root menu's Add remote folder… says what to do first and offers only New connection…; the connection's editor
    /// (Test connection, Save) comes back to the dialog with it chosen; a folder clicked into, Add, and the side bar is on
    /// it. Then the steps a message offers: a refused password - Edit connection… opens the connection's editor; a server
    /// that answers a test write untruthfully - Add becomes Add read-only and adds it read-only. Every step pictured.
    /// </summary>
    private static async Task RT26(List<string> notes)
    {
        using var c = await Session("e2e RT26");
        var run = Guid.NewGuid().ToString("N").Substring(0, 8);
        var id = await Open(c, Fixture($"rt26-{run}.md", "# RT26\n"));
        var windowId = await WindowIdOf(c, id);
        var window = await WindowOf(windowId, c);
        var box = $"e2e/rt26-box-{run}/";
        var name = "RT26 NAS " + run;
        var shot = 0;
        string Shot(string what) => Screenshot($"RT26-{++shot}-{what}");
        async Task<JObject> Dialog() => (JObject)(await c.Call("test.remote.tree", new { windowId }))["dialog"]!;
        async Task<JObject> DialogWhen(Func<JObject, bool> condition, string what, int ms = 20000)
        {
            JObject d = new();
            if (!await Eventually(async () => condition(d = await Dialog()), ms, 200)) throw new CaseFailed($"{what}: {d.ToString(Newtonsoft.Json.Formatting.None)}");
            return d;
        }
        async Task OpenAdd()
        {
            await Click(window, await WaitFor(window, "FolderRootButton", 10000));
            AutomationElement? add = null;
            Check(await Eventually(() => Task.FromResult((add = FindAnywhereInHost(window, "FolderNav-AddRemote")) != null), 5000), "the root's menu offers Add remote folder");
            await ClickInPopup(window, add!);
            await DialogWhen(d => (bool?)d["open"] == true, "the dialog opens");
            await Task.Delay(600);
        }
        try
        {
            await DavFile(box + "笔记/2026/a.md", "# a\n");
            await c.Call("test.remote.reset", new { connections = true });
            await c.Call("test.window.navigate", new { windowId, route = "Main" });
            await c.Call("window.setView", new { windowId, sidePane = new { open = true, page = "files" } });
            await Task.Delay(800);

            // 1. No connection yet: what to do first, and the button that does it - nothing else to pick, no Add.
            await OpenAdd();
            Check(FindAnywhereInHost(window, "RemoteFolderNoConnections") != null, "it says a connection comes first");
            Check(FindAnywhereInHost(window, "RemoteFolderConnection") == null, "no empty connection list");
            var add0 = FindAnywhereInHost(window, "RemoteFolderAdd");
            Check(add0 == null || add0.Current.IsOffscreen, "no Add to look for");
            notes.Add("shot, no connection yet: " + Shot("no-connection"));

            // 2. New connection…: the editor; filled, tested, saved.
            await Click(window, await WaitForAnywhere(window, "RemoteFolderNewConnection", 5000));
            await DialogWhen(d => (bool?)d["editorOpen"] == true, "New connection… opens the connection's editor");
            await Task.Delay(500);
            await FillConnection(c, windowId, window, name, DavProxyUrl + box, DavUser, DavPass);
            await Click(window, await WaitForAnywhere(window, "PhoneStorageTest", 5000));
            await DialogWhen(d => (string?)d["editorResult"] == "connected", "Test connection connects");
            notes.Add("shot, the connection tested: " + Shot("connection-tested"));
            await Click(window, await WaitForAnywhere(window, "CloudStorageSave", 5000));

            // 3. Back in the dialog with it chosen and its top listed; a folder clicked into; Add.
            var d3 = await DialogWhen(d => (bool?)d["open"] == true && (string?)d["result"] == "listed", "back in the dialog, the new connection chosen and listed", 30000);
            Check(((JArray)d3["folders"]!).Any(f => (string?)f == "笔记"), "its folders listed: " + d3["folders"]);
            notes.Add("shot, the connection chosen: " + Shot("chosen"));
            AutomationElement? row = null;
            Check(await Eventually(() => Task.FromResult((row = FindAnywhereInHost(window, "RemoteFolderRow-笔记")) != null), 10000), "the folder's row");
            await Click(window, row!);
            await DialogWhen(d => (string?)d["folder"] == "笔记/" && (string?)d["result"] == "listed", "one click goes into the folder");
            notes.Add("shot, the folder picked: " + Shot("folder"));
            await Click(window, await WaitForAnywhere(window, "RemoteFolderAdd", 5000));
            var tree = await TreeWhen(c, windowId, t => (bool?)t["dialog"]?["open"] == false && (bool?)t["remote"] == true && RowNames(t).Contains("2026"), "Add closes the dialog and the side bar is on the folder", 30000);
            notes.Add("shot, the side bar on it: " + Shot("added"));
            var connection = (string)((JArray)tree["locations"]!).First()["connection"]!;

            // 4. A refused password: the message offers Edit connection…, which opens the connection's editor.
            await Proxy("mode=auth&reset=1");
            await OpenAdd();
            var d4 = await DialogWhen(d => (string?)d["result"] == "Unauthorized", "the refused password said");
            var action = await WaitForAnywhere(window, "RemoteFolderAction", 5000);
            notes.Add($"refused: the button says '{action.Current.Name}'");
            notes.Add("shot, a refused password: " + Shot("refused"));
            await Click(window, action);
            await DialogWhen(d => (bool?)d["editorOpen"] == true, "Edit connection… opens the connection's editor");
            notes.Add("shot, the editor from the message: " + Shot("edit-connection"));
            await Proxy("mode=forward");
            // Its Cancel (the dialog's close button), as a hand closes it.
            await c.Call("test.dialog.press", new { windowId, button = "close" });
            await DialogWhen(d => (bool?)d["editorOpen"] == false && (bool?)d["open"] == true && (string?)d["result"] == "listed", "the editor closed, back in the dialog, listed again");

            // 5. A server that says it saved the test file and did not: Add read-only, with Edit connection… beside it.
            await Proxy("mode=lie200");
            await Click(window, await WaitForAnywhere(window, "RemoteFolderAdd", 5000));
            await DialogWhen(d => (string?)d["result"] is "ReadOnly" or "NoWrite", "the folder cannot be written as it is: said", 30000);
            var addButton = await WaitForAnywhere(window, "RemoteFolderAdd", 5000);
            notes.Add($"read-only: Add says '{addButton.Current.Name}', beside it '{FindAnywhereInHost(window, "RemoteFolderAction")?.Current.Name}'");
            Check(FindAnywhereInHost(window, "RemoteFolderAction") is { } a5 && !a5.Current.IsOffscreen, "a step offered beside it");
            notes.Add("shot, read-only: " + Shot("read-only"));
            await Proxy("mode=forward");
            await Click(window, addButton);
            tree = await TreeWhen(c, windowId, t => (bool?)t["dialog"]?["open"] == false && ((JArray)t["locations"]!).Any(l => (string?)l["mode"] == "ReadOnly"), "added read-only", 30000);
            notes.Add("locations: " + tree["locations"]!.ToString(Newtonsoft.Json.Formatting.None));
        }
        finally
        {
            try { if (FindAnywhereInHost(window, "RemoteFolderAdd") != null) Chord("Esc"); } catch { }
            await RemoteCleanup(c, windowId, box, notes);
            try { await c.Call("document.close", new { documentId = id }); } catch { }
        }
    }
}
