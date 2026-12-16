using System.Diagnostics;
using System.Text.Json.Nodes;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Typedown.Storage;

namespace Typedown.MobileProtocolTests;

/// <summary>
/// The storage client through the fault-injecting proxy on the test machine (Tools/MobileProtocol/storage-test/busy_proxy.py, port
/// 8784, in front of the test WsgiDAV), one failure class at a time - the user cannot try every service, so each way a
/// service has failed is made here (2026-12-04): a self-check either passes or says at which step and why, and nothing
/// waits longer than its limits. Run with TYPELEAF_STORAGE_E2E=1 (and TYPELEAF_STORAGE_HOST from this machine).
/// </summary>
[TestClass]
[DoNotParallelize]
public sealed class FaultProxyTests
{
    internal static string? Host()
    {
        if (Environment.GetEnvironmentVariable("TYPELEAF_STORAGE_E2E") != "1") return null;
        var dir = AppContext.BaseDirectory;
        while (dir != null && !File.Exists(Path.Combine(dir, "Tools", "MobileProtocol", "storage-test", "servers.json"))) dir = Path.GetDirectoryName(dir);
        var o = (JsonObject)JsonNode.Parse(File.ReadAllText(Path.Combine(dir!, "Tools", "MobileProtocol", "storage-test", "servers.json")))!;
        return Environment.GetEnvironmentVariable("TYPELEAF_STORAGE_HOST") ?? (string)o["host"]!;
    }

    static readonly HttpClient control = new() { Timeout = TimeSpan.FromSeconds(10) };

    static async Task Mode(string host, string query) => (await control.GetAsync($"http://{host}:8784/_ctl?{query}")).EnsureSuccessStatusCode();

    static StorageConnection Dav(string host, string folder) => new()
    {
        Kind = StorageKind.WebDav, Url = $"http://{host}:8784/dav/", User = "tl-pc", Secret = "tl-pc-test-pass", Folder = folder,
    };

    static async Task<(StorageException? Error, TimeSpan Took)> Check(HttpClient http, StorageConnection c)
    {
        var clock = Stopwatch.StartNew();
        try { await StorageClient.Create(http, c).Test(); return (null, clock.Elapsed); }
        catch (StorageException e) { return (e, clock.Elapsed); }
    }

    [TestMethod]
    public async Task EachFailureClassIsSaidWithinItsLimits()
    {
        if (Host() is not { } host) { Assert.Inconclusive("set TYPELEAF_STORAGE_E2E=1"); return; }
        StorageClient.ClearBackOff();
        var folder = "e2e/faults-" + Guid.NewGuid().ToString("N")[..8] + "/";
        var log = new List<string>();
        try
        {
            using var http = StorageHttp.Create(TimeSpan.FromSeconds(6), TimeSpan.FromSeconds(4));

            await Mode(host, "mode=forward");
            var (e, took) = await Check(http, Dav(host, folder));
            log.Add($"forward: {e?.Message ?? "ok"} {took.TotalSeconds:0.0} s");
            Assert.IsNull(e, "through the proxy as it is: " + e?.Message);

            // Kept-alive connections dropped without a word: the next request on one is sent again on a new one.
            await Mode(host, "mode=dropidle");
            var client = StorageClient.Create(http, Dav(host, folder));
            await client.Put("a.txt", "a"u8.ToArray());
            var clock = Stopwatch.StartNew();
            var back = await client.Get("a.txt");
            log.Add($"dropidle: read back after {clock.Elapsed.TotalSeconds:0.0} s");
            CollectionAssert.AreEqual("a"u8.ToArray(), back, "a request on a dropped connection is sent again");
            Assert.IsTrue(clock.Elapsed < TimeSpan.FromSeconds(15));

            // Slow but answering: fine.
            await Mode(host, "mode=slow&delay=1");
            (e, took) = await Check(http, Dav(host, folder));
            log.Add($"slow: {e?.Message ?? "ok"} {took.TotalSeconds:0.0} s");
            Assert.IsNull(e, "slow answers are waited for: " + e?.Message);

            // Occasional 500s: the check says at which step.
            await Mode(host, "mode=flaky&every=2");
            (e, took) = await Check(http, Dav(host, folder));
            log.Add($"flaky: {e?.Step} {e?.Kind} {e?.Message}");
            Assert.IsNotNull(e);
            Assert.IsNotNull(e.Step, "the failed step is named");
            Assert.AreEqual(500, e.Status);

            // A Synology-like 404 for a collection without its "/": every collection request here has it.
            await Mode(host, "mode=noslash");
            (e, _) = await Check(http, Dav(host, folder));
            log.Add($"noslash: {e?.Message ?? "ok"}");
            Assert.IsNull(e, "collections are asked for with their '/': " + e?.Message);

            // Jianguoyun-like: no Depth: infinity is ever sent; MKCOL at the top refused, below it fine.
            await Mode(host, "mode=jianguoyun");
            (e, _) = await Check(http, Dav(host, folder));
            log.Add($"jianguoyun, a folder below the top: {e?.Message ?? "ok"}");
            Assert.IsNull(e, e?.Message);
            (e, _) = await Check(http, Dav(host, "faults-top-" + Guid.NewGuid().ToString("N")[..6] + "/"));
            log.Add($"jianguoyun, a new folder at the top: {e?.Step} {e?.Kind} {e?.Status}");
            Assert.IsNotNull(e);
            Assert.AreEqual(StorageError.Forbidden, e.Kind);

            // Never answering: no answer within the client's limits, said with the server.
            await Mode(host, "mode=silent");
            StorageClient.ClearBackOff();
            (e, took) = await Check(http, Dav(host, folder));
            log.Add($"silent: {e?.Step} {e?.Kind}/{e?.Detail} {e?.Server} after {took.TotalSeconds:0.0} s");
            Assert.IsNotNull(e);
            Assert.AreEqual(StorageError.Unreachable, e.Kind);
            Assert.AreEqual($"{host}:8784", e.Server);
            Assert.IsTrue(took < TimeSpan.FromSeconds(20), "given up on within the limits (one retry): " + took);

            // 503 with Retry-After: said, and not asked again meanwhile.
            await Mode(host, "busy=1&retry=60");
            (e, _) = await Check(http, Dav(host, folder));
            log.Add($"busy: {e?.Kind} {e?.RetryAfter}");
            Assert.AreEqual(StorageError.Busy, e?.Kind);
        }
        finally
        {
            Console.WriteLine(string.Join("\n", log));
            try { await Mode(host, "mode=forward"); } catch { }
            StorageClient.ClearBackOff();
            try { await StorageClient.Create(StorageHttp.Create(TimeSpan.FromSeconds(20)), Dav(host, "")).DeleteFolder(folder); } catch { }
        }
    }
}
