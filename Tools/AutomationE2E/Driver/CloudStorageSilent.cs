using System;
using System.Collections.Generic;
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
            await Click(window, await WaitFor(window, "CloudStorageAdd", 10000));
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
}
