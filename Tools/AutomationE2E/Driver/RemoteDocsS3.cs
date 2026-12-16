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
/// RT11, RT12 (docs/remote-tree-design.md §6 step 3): remote documents on S3 (the test MinIO, path style), opened from
/// the side bar, edited and saved with the keyboard; what the bucket holds is read back directly with a signed GET.
/// </summary>
internal static partial class Program
{
    private static async Task<string?> MinioText(string key)
    {
        using var r = await Minio(HttpMethod.Get, key);
        return r.IsSuccessStatusCode ? await r.Content.ReadAsStringAsync() : null;
    }

    /// <summary>A connection to the test MinIO through the S3 fault proxy (8785) or directly (8781), a location on its
    /// bucket and prefix probed as Add does, and the side bar rooted there.</summary>
    private static async Task<(string Connection, string Location, string Mode)> S3Setup(Client c, string windowId, string name, string prefix, int port)
    {
        var connection = (string)(await c.Call("test.remote.connection", new
        {
            kind = "s3", name, url = $"http://{StorageHost}:{port}", user = MinioAccessKey, secret = MinioSecret, region = "us-east-1", pathStyle = true,
        }))["id"]!;
        var added = await c.Call("test.remote.add", new { connection, bucket = MinioBucket, folder = prefix, name, probe = true });
        // The side bar on its files (an earlier case may have left the search showing).
        await c.Call("window.setView", new { windowId, sidePane = new { open = true, page = "files" } });
        await c.Call("test.remote.root", new { windowId, path = $"remote:{(string)added["id"]!}/" });
        return (connection, (string)added["id"]!, (string?)added["mode"] ?? "");
    }

    /// <summary>
    /// RT11: an S3 document (MinIO, If-Match honoured: the probe says reliable) opened with a double-click, edited, saved
    /// with Ctrl+S twice: the bucket has exactly the editor's text each time (a signed GET); another client's change
    /// meanwhile is a conflict (Keep mine: mine in the bucket, theirs kept as a copy); a new folder's document (a prefix
    /// only, no marker) opens and saves as well.
    /// </summary>
    private static async Task RT11(List<string> notes)
    {
        using var c = await Session("e2e RT11");
        var run = Guid.NewGuid().ToString("N").Substring(0, 8);
        var local = await Open(c, Fixture($"rt11-{run}.md", "# RT11\n"));
        var windowId = await WindowIdOf(c, local);
        var window = await WindowOf(windowId, c);
        var prefix = $"e2e/rt11-{run}/";
        try
        {
            await MinioPut(prefix + "s.md", "# RT11\n\nbase\n");
            await MinioPut(prefix + "deep/d.md", "# deep\n");
            await c.Call("test.window.navigate", new { windowId, route = "Main" });
            var (_, location, mode) = await S3Setup(c, windowId, "RT11 S3 " + run, prefix, 8781);
            notes.Add("probe: " + mode);
            Check(mode == "Reliable", "MinIO keeps If-Match: reliable");
            var id = await OpenRemoteByTree(c, windowId, window, $"remote:{location}/s.md", "s.md");
            await TypeInto(c, id, "-one");
            await SaveByKeys(c, windowId);
            await RemoteDocWhen(c, windowId, d => (string?)d["state"] == "synced" && ((string?)d["status"] ?? "").Contains("RT11 S3"), "saved to the bucket", 30000);
            { string? inBucket = null, inEditor = null; await Eventually(async () => (inBucket = await MinioText(prefix + "s.md")) == (inEditor = (string)(await Get(c, id))["text"]!), 20000, 300); Check(inBucket == inEditor, "the bucket has the editor's text: " + Newtonsoft.Json.JsonConvert.SerializeObject(inBucket) + " vs " + Newtonsoft.Json.JsonConvert.SerializeObject(inEditor)); }
            await TypeInto(c, id, "-two");
            await SaveByKeys(c, windowId);
            Check(await Eventually(async () => await MinioText(prefix + "s.md") == (string)(await Get(c, id))["text"]!, 20000, 300), "and again");
            notes.Add("shot, S3 saved: " + SideBarShot("RT11-1-saved"));

            await MinioPut(prefix + "s.md", "# RT11\n\ntheirs\n");
            await TypeInto(c, id, "-mine");
            await SaveByKeys(c, windowId);
            Check(await Eventually(() => Task.FromResult(FindNamed(window, "Keep mine", ControlType.Button) != null), 20000, 200), "the conflict dialog");
            await ClickDialogButtonNamed(c, windowId, window, "Keep mine", DialogButton.Primary);
            await RemoteDocWhen(c, windowId, d => (string?)d["state"] == "synced", "kept mine: up", 30000);
            Check(await MinioText(prefix + "s.md") == (string)(await Get(c, id))["text"]!, "the bucket has mine");
            var kept = (string)(await RemoteDoc(c, windowId))["kept"]!;
            Check(Directory.GetFiles(kept).OrderByDescending(File.GetLastWriteTimeUtc).Select(File.ReadAllText).First().Contains("theirs"), "theirs kept as a copy");

            var deep = await OpenRemoteByTree(c, windowId, window, $"remote:{location}/deep/d.md", "deep", "d.md");
            await TypeInto(c, deep, "-edited");
            await SaveByKeys(c, windowId);
            Check(await Eventually(async () => (await MinioText(prefix + "deep/d.md"))?.Contains("edited") == true, 20000, 300), "a prefix-only folder's document saves too");
        }
        finally
        {
            try { await PressDialogButton(c, windowId, DialogButton.Close, 500); } catch { }
            await RemoteCleanup(c, windowId, null!, notes);
            try { await c.Call("document.close", new { documentId = local }); } catch { }
        }
    }

    /// <summary>
    /// RT12: S3 behind a proxy that takes the ETags away: the probe says compare-before-write; a save reads the object
    /// first and goes up when it is the version opened; another client's change is still a conflict (Reload: theirs in the
    /// editor); a full bucket (507) is said and waits for the reader, the text kept here; the bucket unchanged by it.
    /// </summary>
    private static async Task RT12(List<string> notes)
    {
        using var c = await Session("e2e RT12");
        var run = Guid.NewGuid().ToString("N").Substring(0, 8);
        var local = await Open(c, Fixture($"rt12-{run}.md", "# RT12\n"));
        var windowId = await WindowIdOf(c, local);
        var window = await WindowOf(windowId, c);
        var prefix = $"e2e/rt12-{run}/";
        try
        {
            await MinioPut(prefix + "x.md", "# RT12\n\nbase\n");
            await c.Call("test.window.navigate", new { windowId, route = "Main" });
            await Proxy("mode=noetag", 8785);
            var (_, location, mode) = await S3Setup(c, windowId, "RT12 S3 " + run, prefix, 8785);
            notes.Add("probe without ETags: " + mode);
            Check(mode == "CompareBeforeWrite", "no ETags: compare before writing");
            var id = await OpenRemoteByTree(c, windowId, window, $"remote:{location}/x.md", "x.md");
            await TypeInto(c, id, "-one");
            await SaveByKeys(c, windowId);
            await RemoteDocWhen(c, windowId, d => (string?)d["state"] == "synced", "saved", 30000);
            { string? inBucket = null, inEditor = null; await Eventually(async () => (inBucket = await MinioText(prefix + "x.md")) == (inEditor = (string)(await Get(c, id))["text"]!), 20000, 300); Check(inBucket == inEditor, "the bucket has the editor's text: " + Newtonsoft.Json.JsonConvert.SerializeObject(inBucket) + " vs " + Newtonsoft.Json.JsonConvert.SerializeObject(inEditor)); }

            await MinioPut(prefix + "x.md", "# RT12\n\ntheirs\n");
            await TypeInto(c, id, "-mine");
            await SaveByKeys(c, windowId);
            Check(await Eventually(() => Task.FromResult(FindNamed(window, "Reload", ControlType.Button) != null), 20000, 200), "the comparison finds their change: the conflict dialog");
            await ClickDialogButtonNamed(c, windowId, window, "Reload", DialogButton.Secondary);
            Check(await Eventually(async () => ((string?)(await Get(c, id))["text"] ?? "").Contains("theirs"), 10000), "Reload: theirs in the editor");
            Check(await MinioText(prefix + "x.md") == "# RT12\n\ntheirs\n", "the bucket keeps theirs");

            await Proxy("mode=full", 8785);
            await TypeInto(c, id, "-full");
            await SaveByKeys(c, windowId);
            var doc = await RemoteDocWhen(c, windowId, d => (string?)d["state"] == "action", "a full bucket waits for the reader", 30000);
            notes.Add("full: " + doc["status"]);
            Check(((string?)doc["status"] ?? "").Contains("full"), "said: full");
            Check(await MinioText(prefix + "x.md") == "# RT12\n\ntheirs\n", "the bucket unchanged");
            await Proxy("mode=forward", 8785);
            await Click(window, await WaitFor(window, "StatusBarSaveState", 5000));
            Check(await Eventually(async () => (await MinioText(prefix + "x.md"))?.Contains("full") == true, 30000, 300), "retried by the reader: up");
        }
        finally
        {
            try { await Proxy("mode=forward", 8785); } catch { }
            try { await PressDialogButton(c, windowId, DialogButton.Close, 500); } catch { }
            await RemoteCleanup(c, windowId, null!, notes);
            try { await c.Call("document.close", new { documentId = local }); } catch { }
        }
    }
}
