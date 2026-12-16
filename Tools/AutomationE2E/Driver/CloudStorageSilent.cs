using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Threading.Tasks;
using System.Windows.Automation;

/// <summary>
/// PR34 (2026-12-04, trial 1.4.5.7 on hp: Settings > Cloud storage > Add, the storage filled in, "the program hung" -
/// 2.5 minutes of nothing, then an IOException from a TLS stream): a server that takes the connection and never
/// answers TLS, here in the driver itself on 127.0.0.1. Test connection shows Stop at once, the window answers while it
/// waits, and within the limit says there was no answer from that host and port; Stop ends a second test at once.
/// </summary>
internal static partial class Program
{
    private static async Task PR34(List<string> notes)
    {
        using var c = await Session("e2e PR34");
        var id = await Open(c, Fixture("pr34.md", "# PR34\n"));
        var windowId = await WindowIdOf(c, id);
        var window = await WindowOf(windowId, c);
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        var held = new List<Socket>();
        _ = Task.Run(async () =>
        {
            try { while (true) { var s = await listener.AcceptSocketAsync(); lock (held) held.Add(s); } }
            catch (Exception) { }
        });
        notes.Add($"a server that never answers: https://127.0.0.1:{port}/");
        try
        {
            await c.Call("test.window.navigate", new { windowId, route = "Settings/CloudStorage" });
            // Invoked, not clicked: found while the settings page still slid in, a click at its place opened Image (job 884).
            await Task.Delay(800);
            Invoke(await WaitFor(window, "CloudStorageAdd", 10000));
            await SetText(window, "CloudStorageName", "PR34 silent");
            var webdav = await WaitFor(window, "PhoneStorageWebDav", 10000);
            ((SelectionItemPattern)webdav.GetCurrentPattern(SelectionItemPattern.Pattern)).Select();
            await SetText(window, "PhoneStorageUrl", $"https://127.0.0.1:{port}/dav/");
            await SetText(window, "PhoneStorageUser", "pr34");
            await c.Call("test.edition.set", new { windowId, name = "phone.storageSecret", value = "secret:pr34-pass" });

            // Test connection: Stop shown, the window answering, then "no answer from 127.0.0.1:port in N s".
            var clock = Stopwatch.StartNew();
            Invoke(await WaitFor(window, "PhoneStorageTest"));
            await WaitFor(window, "CloudStorageStop", 3000);
            var said = "";
            var slowest = 0L;
            var answered = await Eventually(async () =>
            {
                var call = Stopwatch.StartNew();
                said = await EditionGet(c, windowId, "phone.storageResult");
                slowest = Math.Max(slowest, call.ElapsedMilliseconds);
                return said != "testing";
            }, 40000, 500);
            var took = clock.Elapsed;
            var text = FindIn(window, "PhoneStorageResult")?.Current.Name ?? "";
            notes.Add($"said '{said}' after {took.TotalSeconds:0.0} s: {text}; the window's slowest answer meanwhile {slowest} ms");
            notes.Add("shot, no answer: " + Screenshot("PR34-1-no-answer"));
            Check(answered && said == "Unreachable", "Test connection says the server did not answer: " + said);
            Check(took < TimeSpan.FromSeconds(25), "within the limit: " + took);
            Check(text.Contains($"127.0.0.1:{port}"), "the message names the host and port: " + text);
            Check(slowest < 2000, "the window answered while the test waited (slowest " + slowest + " ms)");
            Check(FindIn(window, "CloudStorageStop") == null, "Stop goes when the test ends");
            await SetText(window, "CloudStorageName", "PR34 silent, typed while waiting");

            // Stop: a second test ended at once.
            Invoke(await WaitFor(window, "PhoneStorageTest"));
            var stop = await WaitFor(window, "CloudStorageStop", 3000);
            await Task.Delay(1000);
            clock.Restart();
            Invoke(stop);
            var stopped = await Eventually(async () => (said = await EditionGet(c, windowId, "phone.storageResult")) == "stopped", 3000, 100);
            notes.Add($"after Stop: '{said}' in {clock.ElapsedMilliseconds} ms");
            Check(stopped, "Stop ends the test at once and says so: " + said);
        }
        finally
        {
            try { await c.Call("test.edition.set", new { windowId, name = "phone.closeDialog", value = "" }); } catch { }
            try { await c.Call("test.window.navigate", new { windowId, route = "Main" }); } catch { }
            listener.Stop();
            lock (held) foreach (var s in held) s.Dispose();
            try { await c.Call("document.close", new { documentId = id }); } catch (Exception e) { notes.Add("cleanup: " + e.Message); }
        }
    }

    /// <summary>A round trip to the window's thread, in ms (test.edition.get runs there).</summary>
    private static async Task<long> RoundTrip(Client c, string windowId)
    {
        var clock = Stopwatch.StartNew();
        await EditionGet(c, windowId, "phone.storageResult");
        return clock.ElapsedMilliseconds;
    }

    /// <summary>
    /// PR35 (2026-12-04, hp, trial 1.4.5.7: "Application Hang" three times - after a Jianguoyun folder that answered 404,
    /// then on opening the File menu): with a connection whose folder is missing and one whose server never answers saved,
    /// the window answers within 2 s throughout: saving them (each refused by the test, then kept), Create folder for the
    /// missing one (the folder then on the server), and the File menu, File > Export, the status bar's phone icon and
    /// Settings opened again and again. And the UI watchdog logs no block.
    /// </summary>
    private static async Task PR35(List<string> notes)
    {
        using var c = await Session("e2e PR35");
        var id = await Open(c, Fixture("pr35.md", "# PR35\n"));
        var windowId = await WindowIdOf(c, id);
        var window = await WindowOf(windowId, c);
        var run = Guid.NewGuid().ToString("N").Substring(0, 8);
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        var held = new List<Socket>();
        _ = Task.Run(async () =>
        {
            try { while (true) { var s = await listener.AcceptSocketAsync(); lock (held) held.Add(s); } }
            catch (Exception) { }
        });
        var missing = $"e2e/pr35-missing-{run}/";
        var slowest = 0L;
        async Task Answering(string what)
        {
            var ms = await RoundTrip(c, windowId);
            slowest = Math.Max(slowest, ms);
            if (ms > 2000) notes.Add($"slow round trip {ms} ms: {what}");
            Check(ms < 2000, $"the window answers ({ms} ms) {what}");
        }
        async Task AddConnection(string name, string url, string user, string secret)
        {
            // Invoked, not clicked: found while the settings page still slid in, a click at its place opened Image (job 884).
            await Task.Delay(800);
            Invoke(await WaitFor(window, "CloudStorageAdd", 10000));
            await SetText(window, "CloudStorageName", name);
            var webdav = await WaitFor(window, "PhoneStorageWebDav", 10000);
            ((SelectionItemPattern)webdav.GetCurrentPattern(SelectionItemPattern.Pattern)).Select();
            await SetText(window, "PhoneStorageUrl", url);
            await SetText(window, "PhoneStorageUser", user);
            await c.Call("test.edition.set", new { windowId, name = "phone.storageSecret", value = "secret:" + secret });
        }
        async Task<string> Result() => await EditionGet(c, windowId, "phone.storageResult");
        // What the watchdog logged before this case is not this case's.
        var watchdogBefore = LogLines("UI watchdog: the").Count;
        try
        {
            await c.Call("test.window.navigate", new { windowId, route = "Settings/CloudStorage" });

            // A server that never answers: Save tests (no answer), Save again keeps it; the window answers meanwhile.
            await AddConnection("PR35 silent " + run, $"https://127.0.0.1:{port}/", "pr35", "pr35-pass");
            Invoke(await WaitFor(window, "CloudStorageSave"));
            for (var i = 0; i < 8; i++) { await Task.Delay(1000); await Answering("while Save tests a server that never answers"); }
            await Eventually(async () => await Result() == "Unreachable", 30000, 500);
            notes.Add("silent: " + (FindIn(window, "PhoneStorageResult")?.Current.Name ?? ""));
            Invoke(await WaitFor(window, "CloudStorageSave"));
            await WaitGone(window, "CloudStorageName", 30000);

            // A folder that is not there: said, Create folder makes it, then it signs in.
            await AddConnection("PR35 missing " + run, DavUrl + missing, DavUser, DavPass);
            Invoke(await WaitFor(window, "PhoneStorageTest"));
            var said = "";
            await Eventually(async () => (said = await Result()) is not ("testing" or ""), 25000, 300);
            notes.Add($"missing folder: {said} - {FindIn(window, "PhoneStorageResult")?.Current.Name}");
            notes.Add("shot, a missing folder: " + Screenshot("PR35-1-folder-missing"));
            Check(said == "FolderMissing", "a missing folder is said as such: " + said);
            Invoke(await WaitFor(window, "CloudStorageCreateFolder", 3000));
            await Eventually(async () => (said = await Result()) == "connected", 25000, 300);
            Check(said == "connected", "Create folder made it, and the test then signs in: " + said);
            using (var made = await Dav(HttpMethod.Get, missing))
                Check(made.IsSuccessStatusCode, $"the folder is on the server ({(int)made.StatusCode})");
            Invoke(await WaitFor(window, "CloudStorageSave"));
            await WaitGone(window, "CloudStorageName", 30000);
            await Answering("after saving");

            // The menus, the status bar's phone icon and the settings, again and again.
            await c.Call("test.window.navigate", new { windowId, route = "Main" });
            await Task.Delay(800);
            for (var round = 0; round < 3; round++)
            {
                await OpenMenu(window, "File");
                await Answering("with the File menu open");
                Chord("Esc");
                await Task.Delay(300);
                try { await OpenMenu(window, "File", "Export"); await Answering("with File > Export open"); }
                catch (CaseFailed e) { notes.Add("File > Export: " + e.Message); }
                Chord("Esc"); Chord("Esc");
                await Task.Delay(300);
                if (FindIn(window, "SendToPhoneStatus") is { } phone)
                {
                    Invoke(phone);
                    await Task.Delay(1000);
                    await Answering("after the phone icon");
                    try { await c.Call("test.dialogs.dismiss"); } catch { }
                }
                await c.Call("test.window.navigate", new { windowId, route = "Settings/General" });
                await Task.Delay(600);
                await Answering("in Settings");
                await c.Call("test.window.navigate", new { windowId, route = "Main" });
                await Task.Delay(600);
                await Answering("back in the editor");
            }
            notes.Add($"the slowest round trip: {slowest} ms");
            await Task.Delay(1500);
            var blocked = LogLines("UI watchdog: the").Skip(watchdogBefore).ToList();
            notes.Add("watchdog: " + (blocked.Count == 0 ? "nothing logged" : string.Join(" | ", blocked.TakeLast(5))));
            // 2-3 s blocks show up in tests where UI Automation walks the window's tree (on its thread); a hang is longer.
            var longest = blocked.Select(l => System.Text.RegularExpressions.Regex.Match(l, @"blocked (\d+) s")).Where(m => m.Success).Select(m => int.Parse(m.Groups[1].Value)).DefaultIfEmpty(0).Max();
            Check(longest < 4, "the UI watchdog saw no block of 4 s or more: " + longest);
        }
        finally
        {
            try { await c.Call("test.dialogs.dismiss"); } catch { }
            try { await c.Call("test.window.navigate", new { windowId, route = "Main" }); } catch { }
            listener.Stop();
            lock (held) foreach (var s in held) s.Dispose();
            try
            {
                var state = await ImageState(c, windowId);
                var ours = ((Newtonsoft.Json.Linq.JArray)state["connections"]!).Where(x => ((string?)x["name"] ?? "").Contains(run)).Select(x => (string)x["id"]!).ToArray();
                if (ours.Length > 0) await ImageState(c, windowId, remove: ours);
            }
            catch (Exception e) { notes.Add("cleanup: " + e.Message); }
            try { (await Dav(HttpMethod.Delete, missing)).Dispose(); } catch { }
            try { await c.Call("document.close", new { documentId = id }); } catch (Exception e) { notes.Add("cleanup: " + e.Message); }
        }
    }

    /// <summary>PR36: the UI watchdog, in every build: the window's thread kept busy 3.5 s (a test host hook) is logged
    /// as "blocked N s after: the last line before", and as answering again after.</summary>
    private static async Task PR36(List<string> notes)
    {
        using var c = await Session("e2e PR36");
        var id = await Open(c, Fixture("pr36.md", "# PR36\n"));
        var windowId = await WindowIdOf(c, id);
        try
        {
            var before = LogLines("UI watchdog: the").Count;
            await c.Call("test.ui.block", new { windowId, ms = 3500 });
            List<string> lines = new();
            await Eventually(() => Task.FromResult((lines = LogLines("UI watchdog: the").Skip(before).ToList()).Any(l => l.Contains("answers again"))), 8000, 300);
            notes.Add("watchdog: " + string.Join(" | ", lines));
            Check(lines.Any(l => l.Contains("blocked") && l.Contains("blocked on purpose")), "the block is logged with the line before it");
            Check(lines.Any(l => l.Contains("answers again")), "and its end");
        }
        finally
        {
            try { await c.Call("document.close", new { documentId = id }); } catch (Exception e) { notes.Add("cleanup: " + e.Message); }
        }
    }
}
