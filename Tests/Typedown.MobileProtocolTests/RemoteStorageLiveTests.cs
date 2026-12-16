using System.Diagnostics;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Typedown.Storage;

namespace Typedown.MobileProtocolTests;

/// <summary>
/// The remote documents' storage layer (docs/remote-tree-design.md §4.1, §6 slice 0) against the test machine's WsgiDAV and MinIO,
/// directly and through the fault proxy (busy_proxy.py: WebDAV on 8784, S3 on 8785 with --keep-host), one fault at a
/// time. Each write is read back with another client (directly on the server, not through the proxy). On when the fault
/// proxy's tests are (<see cref="FaultProxyTests"/>).
/// </summary>
[TestClass]
[DoNotParallelize]
public sealed class RemoteStorageLiveTests
{
    /// <summary>The test machine's address when the live tests are on (as the fault proxy's tests have it), else null.</summary>
    static string? Host() => FaultProxyTests.Host();

    static readonly HttpClient control = new() { Timeout = TimeSpan.FromSeconds(10) };
    static readonly HttpClient http = StorageHttp.CreateForFiles();

    static async Task Mode(string host, int port, string query) =>
        (await control.GetAsync($"http://{host}:{port}/_ctl?{query}")).EnsureSuccessStatusCode();

    static async Task<JsonObject> State(string host, int port) =>
        (JsonObject)JsonNode.Parse(await control.GetStringAsync($"http://{host}:{port}/_ctl"))!;

    static StorageConnection Dav(string host, int port, string folder) => new()
    {
        Kind = StorageKind.WebDav, Url = $"http://{host}:{port}/dav/", User = "tl-pc", Secret = "tl-pc-test-pass", Folder = folder,
    };

    static StorageConnection S3(string host, int port, string folder) => new()
    {
        Kind = StorageKind.S3, Url = $"http://{host}:{port}", User = "tladmin", Secret = "tladmin-test-secret", Bucket = "tl-inbox", Folder = folder, PathStyle = true,
    };

    static string NewFolder(string what) => $"e2e/rt-{what}-{Guid.NewGuid().ToString("N")[..8]}/";

    [TestInitialize]
    public void Clear()
    {
        StorageClient.ClearBackOff();
        StorageRequestBudget.Clear();
    }

    static async Task Cleanup(StorageConnection direct)
    {
        try { await StorageClient.Create(StorageHttp.Create(TimeSpan.FromSeconds(30)), direct with { Folder = "" }).DeleteFolder(direct.Folder); } catch { }
    }

    /// <summary>Against the servers as they are: both reliable; conditional writes, versions, renames and markers.</summary>
    [TestMethod]
    public async Task BothServersAreReliableAndKeepTheirConditions()
    {
        if (Host() is not { } host) { Assert.Inconclusive("the live storage tests are off"); return; }
        foreach (var c in new[] { Dav(host, 8780, NewFolder("dav")), S3(host, 8781, NewFolder("s3")) })
        {
            try
            {
                var client = StorageClient.Create(http, c);
                var probe = await client.ProbeVersions("");
                Assert.AreEqual(VersionMode.Reliable, probe.Mode, c.Kind + ": " + probe.Notes);
                Assert.IsFalse(probe.IgnoresIfNoneMatch, c.Kind.ToString());

                var first = await client.PutIf("doc.md", "# one"u8.ToArray(), "text/markdown", StorageCondition.IfNoneMatch);
                Assert.AreEqual(StorageWrite.Written, first.Outcome);
                var v1 = first.Version?.ETag != null ? first.Version : await client.Stat("doc.md");
                Assert.IsNotNull(v1?.ETag, c.Kind + ": a version after the write");
                var listed = (await client.ListPage("", null)).Entries.Single(e => e.Name == "doc.md");
                Assert.IsTrue(listed.Version.SameAs(v1), $"{c.Kind}: listing {listed.ETag} vs write {v1!.ETag}");
                var read = await client.GetFile("doc.md");
                Assert.IsTrue(read!.Version.SameAs(v1), $"{c.Kind}: GET {read.Version.ETag} vs {v1.ETag}");

                // Another client changes it: a save over the old version is refused, nothing replaced.
                await Task.Delay(1100); // WsgiDAV's ETag has the time to the second
                await StorageClient.Create(http, c).Put("doc.md", "# theirs!"u8.ToArray(), "text/markdown");
                var mine = await client.PutIf("doc.md", "# mine"u8.ToArray(), "text/markdown", StorageCondition.IfMatch(v1.ETag!));
                Assert.AreEqual(StorageWrite.Changed, mine.Outcome, c.Kind.ToString());
                Assert.AreEqual("# theirs!", Encoding.UTF8.GetString((await StorageClient.Create(http, c).Get("doc.md"))!));
                var v2 = await client.Stat("doc.md");
                Assert.IsFalse(v2!.SameAs(v1));
                mine = await client.PutIf("doc.md", "# mine"u8.ToArray(), "text/markdown", StorageCondition.IfMatch(v2.ETag!));
                Assert.AreEqual(StorageWrite.Written, mine.Outcome);
                Assert.AreEqual("# mine", Encoding.UTF8.GetString((await StorageClient.Create(http, c).Get("doc.md"))!));

                // Rename never replaces; a change of case works.
                await client.Put("other.md", "other"u8.ToArray(), "text/markdown");
                Assert.IsFalse(await client.Rename("doc.md", "other.md"), c.Kind.ToString());
                Assert.AreEqual("other", Encoding.UTF8.GetString((await client.Get("other.md"))!));
                Assert.IsTrue(await client.Rename("doc.md", "Doc.md"), c.Kind.ToString());
                var names = (await client.List("")).Select(e => e.Name).ToList();
                CollectionAssert.Contains(names, "Doc.md");
                CollectionAssert.DoesNotContain(names, "doc.md");
                Assert.AreEqual("# mine", Encoding.UTF8.GetString((await client.Get("Doc.md"))!));

                // A new folder shows, empty.
                Assert.IsTrue(await client.MakeFolder("empty"));
                Assert.IsFalse(await client.MakeFolder("empty"), "there already");
                Assert.IsTrue((await client.List("")).Any(e => e.IsFolder && e.Name == "empty"), c.Kind + ": the new folder is listed");
                Assert.AreEqual(0, (await client.List("empty/")).Count, c.Kind + ": and is empty");

                // A folder moved with what is in it, never onto one that is there.
                await client.Put("dir/a.md", "a"u8.ToArray(), "text/markdown");
                await client.Put("dir/sub/b.md", "b"u8.ToArray(), "text/markdown");
                Assert.IsFalse(await client.RenameFolder("dir", "empty"), c.Kind + ": onto a folder that is there");
                Assert.IsTrue(await client.RenameFolder("dir", "moved"));
                Assert.AreEqual("b", Encoding.UTF8.GetString((await client.Get("moved/sub/b.md"))!));
                Assert.IsNull(await client.Get("dir/a.md"));
            }
            finally { await Cleanup(c); }
        }
    }

    [TestMethod]
    public async Task S3ListsAThousandAtATime()
    {
        if (Host() is not { } host) { Assert.Inconclusive("the live storage tests are off"); return; }
        var c = S3(host, 8781, NewFolder("page"));
        try
        {
            var client = StorageClient.Create(http, c);
            await Parallel.ForEachAsync(Enumerable.Range(0, 1005), new ParallelOptions { MaxDegreeOfParallelism = 16 },
                async (i, ct) => await client.Put($"f{i:D4}.md", "x"u8.ToArray(), "text/markdown", ct));
            var first = await client.ListPage("", null, 1000);
            Assert.AreEqual(1000, first.Entries.Count);
            Assert.IsNotNull(first.Next);
            var second = await client.ListPage("", first.Next, 1000);
            Assert.AreEqual(5, second.Entries.Count);
            Assert.IsNull(second.Next);
            Assert.IsTrue(first.Entries.All(e => e.ETag != null));
        }
        finally { await Cleanup(c); }
    }

    /// <summary>Each fault of the proxy (WebDAV on 8784, S3 on 8785): the probe's answer or the error it is said as, in time.</summary>
    [TestMethod]
    public async Task EachFaultIsFoundOrSaid()
    {
        if (Host() is not { } host) { Assert.Inconclusive("the live storage tests are off"); return; }
        var log = new List<string>();
        foreach (var (port, kind) in new[] { (8784, StorageKind.WebDav), (8785, StorageKind.S3) })
        {
            var folder = NewFolder("fault");
            var c = kind == StorageKind.WebDav ? Dav(host, port, folder) : S3(host, port, folder);
            var direct = kind == StorageKind.WebDav ? Dav(host, 8780, folder) : S3(host, 8781, folder);
            var client = StorageClient.Create(http, c);
            var other = StorageClient.Create(http, direct);
            async Task<StorageProbeResult> ProbeIn(string mode)
            {
                await Mode(host, port, "mode=" + mode);
                StorageClient.ClearBackOff();
                var p = await client.ProbeVersions("");
                log.Add($"{kind} {mode}: {p.Mode} ({p.Notes})");
                return p;
            }
            async Task<StorageException> FailsIn(string mode, Func<Task> action)
            {
                await Mode(host, port, "mode=" + mode);
                StorageClient.ClearBackOff();
                var clock = Stopwatch.StartNew();
                var e = await Assert.ThrowsExceptionAsync<StorageException>(action, kind + " " + mode);
                log.Add($"{kind} {mode}: {e.Kind}/{e.Detail} {e.Status} in {clock.Elapsed.TotalSeconds:0.0} s");
                Assert.IsTrue(clock.Elapsed < TimeSpan.FromSeconds(70), $"{kind} {mode}: said in time ({clock.Elapsed})");
                return e;
            }
            try
            {
                Assert.AreEqual(VersionMode.Reliable, (await ProbeIn("forward")).Mode);
                var noetag = await ProbeIn("noetag");
                Assert.AreEqual(VersionMode.CompareBeforeWrite, noetag.Mode);
                Assert.IsFalse(noetag.HasETag);
                Assert.AreEqual(VersionMode.CompareBeforeWrite, (await ProbeIn("weaketag")).Mode);
                // A proxy cannot take a signed header off an S3 request (the signature breaks): WebDAV only.
                if (kind == StorageKind.WebDav)
                {
                    var ignores = await ProbeIn("ignoreifmatch");
                    Assert.AreEqual(VersionMode.CompareBeforeWrite, ignores.Mode);
                    Assert.IsTrue(ignores.IgnoresIfMatch);
                    Assert.IsTrue((await ProbeIn("ignoreifnonematch")).IgnoresIfNoneMatch);
                }
                Assert.AreEqual(VersionMode.ReadOnly, (await ProbeIn("lie200")).Mode);
                if (kind == StorageKind.WebDav)
                {
                    var gzip = await ProbeIn("gzipetag");
                    Assert.AreEqual(VersionMode.CompareBeforeWrite, gzip.Mode);
                    Assert.IsFalse(gzip.ETagsAgree);
                }

                // ETag changes, content does not (a sync client touched it).
                await Mode(host, port, "mode=touchetag");
                await other.Put("touched.md", "same"u8.ToArray(), "text/markdown");
                var before = await client.GetFile("touched.md");
                await Mode(host, port, "touch=1");
                var after = await client.Stat("touched.md");
                Assert.IsFalse(after!.SameAs(before!.Version), "the version changed");
                Assert.AreEqual(StorageWrite.Changed, (await client.PutIf("touched.md", "mine"u8.ToArray(), "text/markdown", StorageCondition.IfMatch(before.Version.ETag!))).Outcome);
                Assert.AreEqual("same", Encoding.UTF8.GetString((await client.GetFile("touched.md"))!.Data), "its content did not");

                await other.Put("f.md", "kept"u8.ToArray(), "text/markdown");
                var v = await other.Stat("f.md");
                var data = Encoding.UTF8.GetBytes(new string('x', 200_000));
                Assert.AreEqual(StorageError.NoSpace, (await FailsIn("full", () => client.PutIf("f.md", data, "text/markdown", StorageCondition.IfMatch(v!.ETag!)))).Kind);
                Assert.AreEqual(StorageError.Locked, (await FailsIn("locked", () => client.PutIf("f.md", data, "text/markdown", StorageCondition.IfMatch(v!.ETag!)))).Kind);
                Assert.AreEqual(StorageError.Unauthorized, (await FailsIn("auth", () => client.Stat("f.md"))).Kind);
                Assert.AreEqual(StorageError.NotAFile, (await FailsIn("html200", () => client.GetFile("f.md"))).Kind);
                var redirect = await FailsIn("redirect", () => client.GetFile("f.md"));
                Assert.AreEqual(StorageError.Redirected, redirect.Kind);
                Assert.AreEqual("http://elsewhere.invalid", redirect.Detail);
                var cut = await FailsIn("cutput", () => client.PutIf("f.md", data, "text/markdown", StorageCondition.IfMatch(v!.ETag!)));
                Assert.IsTrue(cut.Kind is StorageError.Interrupted or StorageError.Unreachable, cut.Kind.ToString());
                await Mode(host, port, "mode=forward");
                Assert.AreEqual("kept", Encoding.UTF8.GetString((await other.Get("f.md"))!), $"{kind}: none of the failed writes changed the file");

                // Busy: background requests wait the back-off out; the server is strict afterwards.
                await Mode(host, port, "busy=1&retry=5");
                var e = await FailsIn("busy", () => client.Stat("f.md"));
                Assert.AreEqual(StorageError.Busy, e.Kind);
                var budget = StorageRequestBudget.For(c);
                Assert.IsTrue(budget.Strict);
                await Mode(host, port, "busy=0");
                var waited = Stopwatch.StartNew();
                await budget.Turn(RequestUse.Background, CancellationToken.None, () => client.BackOffLeft());
                Assert.IsNotNull(await client.Stat("f.md"));
                log.Add($"{kind} busy: background waited {waited.Elapsed.TotalSeconds:0.0} s");
                Assert.IsTrue(waited.Elapsed >= TimeSpan.FromSeconds(3), "the back-off was waited out");
            }
            finally
            {
                Console.WriteLine(string.Join("\n", log));
                try { await Mode(host, port, "mode=forward"); } catch { }
                StorageClient.ClearBackOff();
                await Cleanup(direct);
            }
        }
    }

    /// <summary>A server that never answers: each kind of request gives up at its own limit, and a cancel is at once.</summary>
    [TestMethod]
    public async Task ASilentServerIsGivenUpOnAtTheLimitsAndCancelledAtOnce()
    {
        if (Host() is not { } host) { Assert.Inconclusive("the live storage tests are off"); return; }
        var c = Dav(host, 8784, NewFolder("silent"));
        try
        {
            await Mode(host, 8784, "mode=silent");
            var client = StorageClient.Create(http, c);
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(1));
            var clock = Stopwatch.StartNew();
            await Assert.ThrowsExceptionAsync<TaskCanceledException>(() => client.ListPage("", null, ct: cts.Token));
            Assert.IsTrue(clock.Elapsed < TimeSpan.FromSeconds(3), "cancelled at once: " + clock.Elapsed);
            clock.Restart();
            var e = await Assert.ThrowsExceptionAsync<StorageException>(() => client.ListPage("", null));
            Assert.AreEqual(StorageError.Unreachable, e.Kind);
            Assert.IsTrue(clock.Elapsed >= TimeSpan.FromSeconds(19) && clock.Elapsed < TimeSpan.FromSeconds(25), "a listing's 20 s: " + clock.Elapsed);
        }
        finally
        {
            await Mode(host, 8784, "mode=forward");
            await Cleanup(Dav(host, 8780, c.Folder));
        }
    }
}
