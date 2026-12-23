using System.Net;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Typedown.Storage;

namespace Typedown.MobileProtocolTests;

/// <summary>
/// The storage layer for remote documents (docs/remote-tree-design.md §0, §4, §6 slice 0): versions (ETag, Last-Modified)
/// from listings, reads and writes; conditional writes; the version probe; renames that never replace; S3 pages, folder
/// markers and clock skew; redirects; time limits and cancellation; the per-server request budget. Against fakes in a
/// handler here; <see cref="RemoteStorageLiveTests"/> does the same against the test servers and the fault proxy.
/// </summary>
[TestClass]
[DoNotParallelize]
public sealed class RemoteStorageTests
{
    [TestInitialize]
    public void Clear()
    {
        StorageClient.ClearBackOff();
        StorageRequestBudget.Clear();
        S3Client.ClearClockSkew();
    }

    /// <summary>A server in a handler: what it saw (method, path, headers) and the answer each request gets.</summary>
    sealed class Fake(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> answer) : HttpMessageHandler
    {
        public readonly List<HttpRequestMessage> Seen = [];
        public readonly List<string> Bodies = [];
        public Fake(Func<HttpRequestMessage, HttpResponseMessage> answer) : this((r, _) => Task.FromResult(answer(r))) { }
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            lock (Seen) Seen.Add(request);
            var body = request.Content == null ? "" : await request.Content.ReadAsStringAsync(ct);
            lock (Bodies) Bodies.Add(body);
            return await answer(request, ct);
        }
        public IEnumerable<string> Lines => Seen.Select(r => r.Method.Method + " " + Uri.UnescapeDataString(r.RequestUri!.AbsolutePath));
    }

    static StorageConnection Dav(string host = "dav.example", string folder = "notes/") =>
        new() { Kind = StorageKind.WebDav, Url = $"https://{host}/dav/", User = "u", Secret = "p", Folder = folder };

    static StorageConnection S3(string host = "s3.example") =>
        new() { Kind = StorageKind.S3, Url = $"https://{host}", User = "AK", Secret = "SK", Bucket = "b", Folder = "notes/", PathStyle = true };

    static HttpClient Client(HttpMessageHandler h) => new(h) { Timeout = TimeSpan.FromMinutes(5) };

    static HttpResponseMessage Multi(string xml) => new((HttpStatusCode)207) { Content = new StringContent(xml, Encoding.UTF8, "application/xml") };

    static string Response(string href, bool folder, long size = 0, string? etag = null, string modified = "Wed, 16 Dec 2026 05:00:00 GMT") =>
        $"<d:response><d:href>{href}</d:href><d:propstat><d:prop><d:resourcetype>{(folder ? "<d:collection/>" : "")}</d:resourcetype>" +
        $"<d:getcontentlength>{size}</d:getcontentlength><d:getlastmodified>{modified}</d:getlastmodified>" +
        (etag != null ? $"<d:getetag>{etag.Replace("\"", "&quot;")}</d:getetag>" : "") + "</d:prop><d:status>HTTP/1.1 200 OK</d:status></d:propstat></d:response>";

    static string MultiStatus(params string[] responses) => "<?xml version=\"1.0\"?><d:multistatus xmlns:d=\"DAV:\">" + string.Concat(responses) + "</d:multistatus>";

    // ------------------------------------------------------------------------------------------------------ versions

    [TestMethod]
    public void VersionsCompareWithoutWeakMarksAndEncodings()
    {
        var plain = new StorageVersion("\"abc\"", null, 3);
        Assert.IsTrue(plain.SameAs(new StorageVersion("W/\"abc\"", null, 3)));
        Assert.IsTrue(plain.SameAs(new StorageVersion("\"abc-gzip\"", null, 3)));
        Assert.IsFalse(plain.SameAs(new StorageVersion("\"abd\"", null, 3)));
        var t = new DateTimeOffset(2026, 12, 16, 5, 0, 0, TimeSpan.Zero);
        Assert.IsTrue(new StorageVersion(null, t, 10).SameAs(new StorageVersion(null, t.AddMilliseconds(400), 10)), "to the second");
        Assert.IsFalse(new StorageVersion(null, t, 10).SameAs(new StorageVersion(null, t, 11)), "size differs");
        Assert.IsFalse(new StorageVersion(null, null, 10).SameAs(new StorageVersion(null, null, 10)), "nothing to tell by is not the same");
        Assert.AreEqual("\"abc\"", StorageVersion.Quoted("abc"), "a <getetag> without quotes, as a header has it");
        Assert.AreEqual("W/\"abc\"", StorageVersion.Quoted("W/abc"));
        Assert.AreEqual("\"abc\"", StorageVersion.Quoted("\"abc\""));
        Assert.IsNull(StorageVersion.Quoted(" "));
        var back = StorageVersion.FromJson(new StorageVersion("\"x\"", t, 5).ToJson());
        Assert.AreEqual(new StorageVersion("\"x\"", t, 5), back);
    }

    [TestMethod]
    public async Task WebDavListsAndStatsCarryETags()
    {
        var fake = new Fake(r => (string?)r.Headers.GetValues("Depth").First() == "1"
            ? Multi(MultiStatus(Response("/dav/notes/2026/", true), Response("/dav/notes/2026/a.md", false, 12, "\"e1\""), Response("/dav/notes/2026/sub/", true)))
            : Multi(MultiStatus(Response("/dav/notes/2026/a.md", false, 12, "W/\"e2\""))));
        var dav = StorageClient.Create(Client(fake), Dav());
        var page = await dav.ListPage("2026", null);
        Assert.IsNull(page.Next);
        Assert.AreEqual(2, page.Entries.Count);
        var a = page.Entries.Single(e => e.Name == "a.md");
        Assert.AreEqual("\"e1\"", a.ETag);
        Assert.AreEqual(12, a.Size);
        Assert.IsNull(page.Entries.Single(e => e.Name == "sub").ETag);
        Assert.IsTrue(fake.Seen[0].Headers.CacheControl?.NoCache, "a listing asked past caches");
        StringAssert.Contains(fake.Bodies[0], "getetag");
        var v = await dav.Stat("2026/a.md");
        Assert.AreEqual("W/\"e2\"", v?.ETag);
        Assert.AreEqual("0", fake.Seen[1].Headers.GetValues("Depth").Single());
        Assert.AreEqual("identity", fake.Seen[1].Headers.AcceptEncoding.Single().Value);
    }

    [TestMethod]
    public async Task WebDavReadGivesTheVersionAndRefusesALoginPage()
    {
        var html = false;
        var fake = new Fake(r =>
        {
            if (r.Method == HttpMethod.Get && r.RequestUri!.AbsolutePath.EndsWith("gone.md")) return new HttpResponseMessage(HttpStatusCode.NotFound);
            var res = new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = html ? new StringContent("<!DOCTYPE html><html><body>Sign in</body></html>", Encoding.UTF8, "text/html") : new ByteArrayContent("# hi"u8.ToArray()),
            };
            res.Headers.ETag = new System.Net.Http.Headers.EntityTagHeaderValue("\"v7\"");
            res.Content.Headers.LastModified = new DateTimeOffset(2026, 12, 16, 5, 0, 0, TimeSpan.Zero);
            return res;
        });
        var dav = StorageClient.Create(Client(fake), Dav());
        var f = await dav.GetFile("a.md");
        Assert.AreEqual("# hi", Encoding.UTF8.GetString(f!.Data));
        Assert.AreEqual("\"v7\"", f.Version.ETag);
        Assert.AreEqual(4, f.Version.Size);
        Assert.IsTrue(fake.Seen[0].Headers.CacheControl?.NoCache);
        Assert.IsNull(await dav.GetFile("gone.md"));
        html = true;
        var e = await Assert.ThrowsExceptionAsync<StorageException>(() => dav.GetFile("a.md"));
        Assert.AreEqual(StorageError.NotAFile, e.Kind);
        // An HTML file itself is a file.
        Assert.IsNotNull(await dav.GetFile("page.html"));
    }

    [TestMethod]
    public async Task WebDavConditionalWrites()
    {
        var status = HttpStatusCode.Created;
        var fake = new Fake(r =>
        {
            var res = new HttpResponseMessage(status);
            if ((int)status < 300) res.Headers.ETag = new System.Net.Http.Headers.EntityTagHeaderValue("\"new\"");
            return res;
        });
        var dav = StorageClient.Create(Client(fake), Dav());
        var w = await dav.PutIf("a.md", "x"u8.ToArray(), "text/markdown; charset=utf-8", StorageCondition.IfMatch("\"old\""));
        Assert.AreEqual("utf-8", fake.Seen[0].Content!.Headers.ContentType!.CharSet, "a content type with its parameters");
        Assert.AreEqual(StorageWrite.Written, w.Outcome);
        Assert.AreEqual("\"new\"", w.Version!.ETag);
        Assert.AreEqual("\"old\"", fake.Seen[0].Headers.GetValues("If-Match").Single());
        status = HttpStatusCode.PreconditionFailed;
        Assert.AreEqual(StorageWrite.Changed, (await dav.PutIf("a.md", "x"u8.ToArray(), "text/markdown", StorageCondition.IfMatch("\"old\""))).Outcome);
        Assert.AreEqual(StorageWrite.Changed, (await dav.PutIf("a.md", "x"u8.ToArray(), "text/markdown", StorageCondition.IfNoneMatch)).Outcome);
        Assert.AreEqual("*", fake.Seen[^1].Headers.GetValues("If-None-Match").Single());
        status = HttpStatusCode.NotImplemented;
        Assert.AreEqual(StorageWrite.ConditionNotSupported, (await dav.PutIf("a.md", "x"u8.ToArray(), "text/markdown", StorageCondition.IfMatch("\"old\""))).Outcome);
        // If-Match on a file that went: 404 is not taken for a missing folder (nothing is made).
        status = HttpStatusCode.NotFound;
        fake.Seen.Clear();
        var e = await Assert.ThrowsExceptionAsync<StorageException>(() => dav.PutIf("2026/a.md", "x"u8.ToArray(), "text/markdown", StorageCondition.IfMatch("\"old\"")));
        Assert.AreEqual(StorageError.NotFound, e.Kind);
        Assert.IsFalse(fake.Lines.Any(l => l.StartsWith("MKCOL")), string.Join(", ", fake.Lines));
        foreach (var (code, kind) in new[] { (423, StorageError.Locked), (507, StorageError.NoSpace), (413, StorageError.TooLarge), (401, StorageError.Unauthorized), (403, StorageError.Forbidden) })
        {
            status = (HttpStatusCode)code;
            e = await Assert.ThrowsExceptionAsync<StorageException>(() => dav.PutIf("a.md", "x"u8.ToArray(), "text/markdown", StorageCondition.IfMatch("\"old\"")));
            Assert.AreEqual(kind, e.Kind, code.ToString());
        }
    }

    [TestMethod]
    public async Task WebDavRenameNeverReplaces()
    {
        var taken = new HashSet<string> { "/dav/notes/b.md" };
        var fake = new Fake(r =>
        {
            var to = new Uri(r.Headers.GetValues("Destination").Single()).AbsolutePath;
            return new HttpResponseMessage(taken.Contains(Uri.UnescapeDataString(to)) ? HttpStatusCode.PreconditionFailed : HttpStatusCode.Created);
        });
        var dav = StorageClient.Create(Client(fake), Dav());
        Assert.IsFalse(await dav.Rename("a.md", "b.md"));
        Assert.AreEqual("F", fake.Seen[0].Headers.GetValues("Overwrite").Single());
        Assert.IsTrue(await dav.Rename("a.md", "c.md"));
        fake.Seen.Clear();
        Assert.IsTrue(await dav.Rename("a.md", "A.md"));
        Assert.AreEqual(2, fake.Seen.Count, "a change of case goes through a temporary name");
        StringAssert.Contains(Uri.UnescapeDataString(fake.Seen[0].Headers.GetValues("Destination").Single()), "A.md.rename-");
        StringAssert.EndsWith(Uri.UnescapeDataString(fake.Seen[1].Headers.GetValues("Destination").Single()), "/A.md");
        fake.Seen.Clear();
        Assert.IsTrue(await dav.RenameFolder("old", "new"));
        StringAssert.EndsWith(fake.Seen[0].RequestUri!.AbsolutePath, "/old/");
        StringAssert.EndsWith(fake.Seen[0].Headers.GetValues("Destination").Single(), "/new/");
    }

    /// <summary>The user's 88: a MOVE in the log says where it went (the destination's path under the address, never the
    /// user name, the password or the full address).</summary>
    [TestMethod]
    public async Task AMoveInTheLogSaysWhereItWent()
    {
        var fake = new Fake(_ => new HttpResponseMessage(HttpStatusCode.Created));
        var dav = StorageClient.Create(Client(fake), Dav(folder: "doc/"));
        var lines = new List<string>();
        var was = StorageClient.Trace;
        StorageClient.Trace = lines.Add;
        try { Assert.IsTrue(await dav.RenameFolder("license/New Folder", "iperf/New Folder")); }
        finally { StorageClient.Trace = was; }
        var move = lines.Single(l => l.Contains(" MOVE "));
        StringAssert.Contains(move, "MOVE /doc/license/New Folder/ to /doc/iperf/New Folder/ -> 201");
        Assert.IsFalse(move.Contains("https://") || move.Contains("u:p") || move.Contains("@"), move);
    }

    [TestMethod]
    public async Task RedirectsAreFollowedOnlyForReadsOnTheSameHost()
    {
        var fake = new Fake(r =>
        {
            var u = r.RequestUri!;
            if (u.Scheme == "http" && u.Host == "dav.local") return new HttpResponseMessage(HttpStatusCode.MovedPermanently) { Headers = { Location = new Uri("https://dav.local" + u.PathAndQuery) } };
            if (u.Host == "dav.local" && u.AbsolutePath.EndsWith("away.md")) return new HttpResponseMessage(HttpStatusCode.Found) { Headers = { Location = new Uri("https://login.example/portal") } };
            if (u.Host == "login.example") throw new InvalidOperationException("credentials sent to another host");
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent("ok"u8.ToArray()) };
        });
        var dav = StorageClient.Create(Client(fake), new StorageConnection { Kind = StorageKind.WebDav, Url = "http://dav.local/dav/", User = "u", Secret = "p" });
        Assert.AreEqual("ok", Encoding.UTF8.GetString((await dav.GetFile("a.md"))!.Data), "http to https on the same host, a read: followed");
        Assert.AreEqual("https", fake.Seen[1].RequestUri!.Scheme);
        Assert.IsNotNull(fake.Seen[1].Headers.Authorization);
        var e = await Assert.ThrowsExceptionAsync<StorageException>(() => dav.GetFile("away.md"));
        Assert.AreEqual(StorageError.Redirected, e.Kind);
        Assert.AreEqual("https://login.example", e.Detail);
        Assert.IsFalse(fake.Seen.Any(r => r.RequestUri!.Host == "login.example"));
        fake.Seen.Clear();
        e = await Assert.ThrowsExceptionAsync<StorageException>(() => dav.PutIf("a.md", "x"u8.ToArray(), "text/markdown", StorageCondition.IfMatch("\"v\"")));
        Assert.AreEqual(StorageError.Redirected, e.Kind, "a write is never sent again elsewhere");
        Assert.AreEqual(1, fake.Seen.Count);
    }

    /// <summary>The audit of 2026-12-23, L16: a user name and password written into the address go into User and
    /// Secret (when those are empty), never stay in the address that is saved as it is and logged.</summary>
    [TestMethod]
    public void AUserAndPasswordInTheAddressAreTakenOutOfIt()
    {
        var c = new StorageConnection { Kind = StorageKind.WebDav, Url = "https://me%40home:p%3Ass@nas.example:5006/dav" }.Normalized();
        Assert.AreEqual("https://nas.example:5006/dav/", c.Url);
        Assert.AreEqual("me@home", c.User);
        Assert.AreEqual("p:ss", c.Secret);
        Assert.IsFalse(c.ToJson().ToString().Contains("p:ss") || c.ToJson().ToString().Contains("p%3Ass"), c.ToJson().ToString());
        var kept = new StorageConnection { Kind = StorageKind.WebDav, Url = "nas.example/dav/", User = "u", Secret = "s" }.Normalized();
        Assert.AreEqual(("https://nas.example/dav/", "u", "s"), (kept.Url, kept.User, kept.Secret));
        var given = new StorageConnection { Kind = StorageKind.S3, Url = "http://ak:sk@192.168.1.5:9000/", User = "AK", Secret = "SK" }.Normalized();
        Assert.AreEqual(("http://192.168.1.5:9000", "AK", "SK"), (given.Url, given.User, given.Secret), "the fields' own win");
    }

    /// <summary>The audit of 2026-12-23, L15: a 307/308 is followed only to the same scheme, host and port; https to
    /// http on another port of the same host (the password in the clear) and https to another port are not sent.</summary>
    [TestMethod]
    public async Task RedirectsToAnotherPortOrSchemeOfTheSameHostAreNotFollowed()
    {
        var fake = new Fake(r =>
        {
            var u = r.RequestUri!;
            if (u.Scheme == "https" && u.Port == 443 && u.AbsolutePath.EndsWith("plain.md")) return new HttpResponseMessage(HttpStatusCode.TemporaryRedirect) { Headers = { Location = new Uri("http://nas:8080" + u.PathAndQuery) } };
            if (u.Scheme == "https" && u.Port == 443 && u.AbsolutePath.EndsWith("port.md")) return new HttpResponseMessage(HttpStatusCode.PermanentRedirect) { Headers = { Location = new Uri("https://nas:8443" + u.PathAndQuery) } };
            if (u.Scheme == "https" && u.Port == 443 && u.AbsolutePath.EndsWith("moved.md")) return new HttpResponseMessage(HttpStatusCode.TemporaryRedirect) { Headers = { Location = new Uri("/dav/other.md", UriKind.Relative) } };
            if (u.Port != 443) throw new InvalidOperationException("sent to another origin: " + u);
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent("ok"u8.ToArray()) };
        });
        var dav = StorageClient.Create(Client(fake), Dav(host: "nas", folder: ""));
        var e = await Assert.ThrowsExceptionAsync<StorageException>(() => dav.GetFile("plain.md"));
        Assert.AreEqual(StorageError.Redirected, e.Kind);
        Assert.AreEqual("http://nas:8080", e.Detail);
        e = await Assert.ThrowsExceptionAsync<StorageException>(() => dav.GetFile("port.md"));
        Assert.AreEqual(StorageError.Redirected, e.Kind);
        Assert.IsFalse(fake.Seen.Any(r => r.RequestUri!.Port != 443), "nothing went to another port or scheme");
        Assert.AreEqual("ok", Encoding.UTF8.GetString((await dav.GetFile("moved.md"))!.Data), "a 307 on the same origin: followed");
        Assert.IsNotNull(fake.Seen[^1].Headers.Authorization);
        Assert.AreEqual("/dav/other.md", fake.Seen[^1].RequestUri!.AbsolutePath);
    }

    /// <summary>The audit of 2026-12-23, L17: an answer is read into memory only up to the client's limit - a file, a
    /// listing, a server sending without end - and said as TooLarge; the app's clients have one (256 MB, files 512 MB).</summary>
    [TestMethod]
    public async Task AnAnswerLargerThanTheClientTakesIsTooLarge()
    {
        Assert.AreEqual(StorageHttp.MaxResponseBytes, StorageHttp.Create(TimeSpan.FromSeconds(5)).MaxResponseContentBufferSize);
        Assert.AreEqual(StorageHttp.MaxFileBytes, StorageHttp.CreateForFiles().MaxResponseContentBufferSize);
        // A server that says nothing of the length and sends without end (chunked), against the real client.
        var listener = new System.Net.Sockets.TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        long sent = 0;
        var serving = Task.Run(async () =>
        {
            for (var n = 0; n < 2; n++)
            {
                using var socket = await listener.AcceptSocketAsync();
                using var stream = new System.Net.Sockets.NetworkStream(socket);
                var buffer = new byte[4096];
                var head = "";
                while (!head.Contains("\r\n\r\n")) { var r = await stream.ReadAsync(buffer); if (r == 0) break; head += Encoding.ASCII.GetString(buffer, 0, r); }
                try
                {
                    await stream.WriteAsync(Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nContent-Type: text/markdown\r\nTransfer-Encoding: chunked\r\n\r\n"));
                    var chunk = Encoding.ASCII.GetBytes("10000\r\n" + new string('x', 0x10000) + "\r\n");
                    for (var i = 0; i < 1000; i++) { await stream.WriteAsync(chunk); Interlocked.Add(ref sent, 0x10000); }
                }
                catch (Exception) { }
            }
        });
        try
        {
            using var http = StorageHttp.Create(TimeSpan.FromSeconds(30), null, null, 1024 * 1024);
            var dav = StorageClient.Create(http, new StorageConnection { Kind = StorageKind.WebDav, Url = $"http://127.0.0.1:{port}/dav/", User = "u", Secret = "p" });
            var e = await Assert.ThrowsExceptionAsync<StorageException>(() => dav.GetFile("big.md"));
            Assert.AreEqual(StorageError.TooLarge, e.Kind, e.ToString());
            Assert.AreEqual("answer", e.Detail);
            Assert.IsTrue(Interlocked.Read(ref sent) < 64L * 1024 * 1024, "stopped reading: " + sent);
        }
        finally { listener.Stop(); }
    }

    [TestMethod]
    public async Task EachRequestHasItsOwnLimitAndTheCallersCancel()
    {
        var fake = new Fake(async (r, ct) => { await Task.Delay(Timeout.Infinite, ct); return new HttpResponseMessage(HttpStatusCode.OK); });
        var dav = StorageClient.Create(Client(fake), Dav());
        // The caller's cancel: an OperationCanceledException at once, not a failure to report.
        using (var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(200)))
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            await Assert.ThrowsExceptionAsync<TaskCanceledException>(() => dav.Stat("a.md", cts.Token));
            Assert.IsTrue(clock.Elapsed < TimeSpan.FromSeconds(3), clock.Elapsed.ToString());
        }
        Assert.AreEqual(TimeSpan.FromSeconds(30), StorageClient.Limits.Transfer(0));
        Assert.AreEqual(TimeSpan.FromSeconds(50), StorageClient.Limits.Transfer(20 * 50 * 1024));
    }

    [TestMethod]
    public async Task ALimitRunningOutIsNoAnswer()
    {
        // Limits.Small is 20 s; a listing 20 s: both are checked through the public limit with a server that never answers.
        var fake = new Fake(async (r, ct) => { await Task.Delay(Timeout.Infinite, ct); return new HttpResponseMessage(HttpStatusCode.OK); });
        var dav = StorageClient.Create(Client(fake), Dav());
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var e = await Assert.ThrowsExceptionAsync<StorageException>(() => dav.Stat("a.md"));
        Assert.AreEqual(StorageError.Unreachable, e.Kind);
        Assert.AreEqual("timeout", e.Detail);
        Assert.IsTrue(clock.Elapsed >= TimeSpan.FromSeconds(19) && clock.Elapsed < TimeSpan.FromSeconds(30), clock.Elapsed.ToString());
        Assert.AreEqual(1, fake.Seen.Count, "a time-out is not sent again");
    }

    // ------------------------------------------------------------------------------------------------------------ S3

    static HttpResponseMessage Xml(string xml, HttpStatusCode status = HttpStatusCode.OK) => new(status) { Content = new StringContent(xml, Encoding.UTF8, "application/xml") };

    [TestMethod]
    public async Task S3PagesAreCappedAndCarryETags()
    {
        var pages = 0;
        var fake = new Fake(r =>
        {
            pages++;
            var q = System.Web.HttpUtility.ParseQueryString(r.RequestUri!.Query);
            var at = int.Parse(q["continuation-token"] ?? "0");
            var items = string.Concat(Enumerable.Range(at, 1000).Select(i => $"<Contents><Key>notes/f{i:D6}.md</Key><Size>3</Size><ETag>&quot;e{i}&quot;</ETag><LastModified>2026-12-16T05:00:00Z</LastModified></Contents>"));
            return Xml($"<ListBucketResult xmlns=\"http://s3.amazonaws.com/doc/2006-03-01/\"><Contents><Key>notes/</Key><Size>0</Size></Contents>{items}<CommonPrefixes><Prefix>notes/sub/</Prefix></CommonPrefixes><IsTruncated>true</IsTruncated><NextContinuationToken>{at + 1000}</NextContinuationToken></ListBucketResult>");
        });
        var s3 = StorageClient.Create(Client(fake), S3());
        var page = await s3.ListPage("", null, 1000);
        Assert.AreEqual("1000", page.Next);
        Assert.AreEqual(1001, page.Entries.Count, "1000 files and the folder, not the folder's own marker");
        Assert.AreEqual("\"e0\"", page.Entries[0].ETag);
        Assert.IsTrue(page.Entries.Any(e => e.IsFolder && e.Name == "sub"));
        var q0 = System.Web.HttpUtility.ParseQueryString(fake.Seen[0].RequestUri!.Query);
        Assert.AreEqual("/", q0["delimiter"]);
        var next = await s3.ListPage("", page.Next, 1000);
        Assert.AreEqual("2000", next.Next);
        pages = 0;
        var all = await s3.List("");
        Assert.AreEqual(S3Client.MaxListed / 1000, pages, "a never-ending listing stops at the cap");
        await s3.ListPage("", null, 50, deep: true);
        var qd = System.Web.HttpUtility.ParseQueryString(fake.Seen[^1].RequestUri!.Query);
        Assert.IsNull(qd["delimiter"], "deep: no delimiter");
        Assert.AreEqual("50", qd["max-keys"]);
    }

    [TestMethod]
    public async Task S3ConditionsAreSignedAndFoldersAreMarkers()
    {
        var status = HttpStatusCode.OK;
        var fake = new Fake(r =>
        {
            var res = new HttpResponseMessage(status) { Content = new StringContent("") };
            if (status == HttpStatusCode.OK) res.Headers.ETag = new System.Net.Http.Headers.EntityTagHeaderValue("\"s3e\"");
            return res;
        });
        var s3 = StorageClient.Create(Client(fake), S3());
        var w = await s3.PutIf("a.md", "x"u8.ToArray(), "text/markdown", StorageCondition.IfMatch("\"s3old\""));
        Assert.AreEqual("\"s3e\"", w.Version!.ETag);
        var auth = fake.Seen[0].Headers.GetValues("Authorization").Single();
        StringAssert.Contains(auth, "if-match", "the condition is signed");
        Assert.IsTrue(await s3.MakeFolder("new"));
        StringAssert.EndsWith(fake.Seen[^1].RequestUri!.AbsolutePath, "/b/notes/new/");
        Assert.AreEqual("*", fake.Seen[^1].Headers.GetValues("If-None-Match").Single());
        status = HttpStatusCode.PreconditionFailed;
        Assert.IsFalse(await s3.MakeFolder("new"), "there already");
        Assert.AreEqual(StorageWrite.Changed, (await s3.PutIf("a.md", "x"u8.ToArray(), "text/markdown", StorageCondition.IfMatch("\"s3old\""))).Outcome);
        status = (HttpStatusCode)507;
        var e = await Assert.ThrowsExceptionAsync<StorageException>(() => s3.PutIf("a.md", "x"u8.ToArray(), "text/markdown", StorageCondition.None));
        Assert.AreEqual(StorageError.NoSpace, e.Kind);
    }

    [TestMethod]
    public async Task S3QuotaAndSizeCodesAreSaid()
    {
        var code = "QuotaExceeded";
        var fake = new Fake(r => Xml($"<Error><Code>{code}</Code><Message>m</Message></Error>", HttpStatusCode.Forbidden));
        var s3 = StorageClient.Create(Client(fake), S3());
        var e = await Assert.ThrowsExceptionAsync<StorageException>(() => s3.PutIf("a.md", "x"u8.ToArray(), "text/markdown", StorageCondition.None));
        Assert.AreEqual(StorageError.NoSpace, e.Kind);
        code = "EntityTooLarge";
        e = await Assert.ThrowsExceptionAsync<StorageException>(() => s3.PutIf("a.md", "x"u8.ToArray(), "text/markdown", StorageCondition.None));
        Assert.AreEqual(StorageError.TooLarge, e.Kind);
    }

    [TestMethod]
    public async Task S3ClockSkewIsCorrectedFromTheServersDate()
    {
        var server = DateTimeOffset.UtcNow.AddHours(2);
        var fake = new Fake(r =>
        {
            var date = r.Headers.GetValues("x-amz-date").Single();
            var sent = DateTimeOffset.ParseExact(date, "yyyyMMdd'T'HHmmss'Z'", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AssumeUniversal);
            if (Math.Abs((sent - server).TotalMinutes) > 15)
            {
                var res = Xml("<Error><Code>RequestTimeTooSkewed</Code><Message>The difference between the request time and the server's time is too large.</Message></Error>", HttpStatusCode.Forbidden);
                res.Headers.Date = server;
                return res;
            }
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent("ok"u8.ToArray()) };
        });
        var s3 = StorageClient.Create(Client(fake), S3());
        Assert.AreEqual("ok", Encoding.UTF8.GetString((await s3.GetFile("a.md"))!.Data));
        Assert.AreEqual(2, fake.Seen.Count);
        Assert.IsTrue(Math.Abs((S3Client.ClockSkew("https://s3.example") - TimeSpan.FromHours(2)).TotalMinutes) < 1, S3Client.ClockSkew("https://s3.example").ToString());
        // Remembered: the next request is right the first time.
        await s3.GetFile("b.md");
        Assert.AreEqual(3, fake.Seen.Count);
    }

    [TestMethod]
    public async Task S3RenameAsksFirstChecksTheCopyAndCapsFolders()
    {
        var objects = new Dictionary<string, int> { ["notes/a.md"] = 3, ["notes/b.md"] = 4 };
        for (var i = 0; i < 250; i++) objects[$"notes/big/f{i}.md"] = 1;
        var fake = new Fake(r => { lock (objects) return S3Objects(objects, r); });
        var s3 = StorageClient.Create(Client(fake), S3());
        Assert.IsFalse(await s3.Rename("a.md", "b.md"), "the target is there");
        Assert.AreEqual(3, objects["notes/a.md"]);
        Assert.AreEqual(4, objects["notes/b.md"]);
        Assert.IsFalse(fake.Seen.Any(r => r.Headers.Contains("x-amz-copy-source")));
        Assert.IsTrue(await s3.Rename("a.md", "c.md"));
        Assert.IsFalse(objects.ContainsKey("notes/a.md"));
        Assert.AreEqual(3, objects["notes/c.md"]);
        var e = await Assert.ThrowsExceptionAsync<StorageException>(() => s3.RenameFolder("big", "bigger", 200));
        Assert.AreEqual(StorageError.TooMany, e.Kind);
        Assert.AreEqual(250, objects.Keys.Count(k => k.StartsWith("notes/big/")), "nothing moved");
        Assert.IsTrue(await s3.RenameFolder("big", "bigger", 300));
        Assert.AreEqual(250, objects.Keys.Count(k => k.StartsWith("notes/bigger/")));
        Assert.AreEqual(0, objects.Keys.Count(k => k.StartsWith("notes/big/")));
    }

    /// <summary>A bucket of objects (key: size) answering HEAD, a listing, a copy and DELETE; its caller holds the lock.</summary>
    static HttpResponseMessage S3Objects(Dictionary<string, int> objects, HttpRequestMessage r)
    {
            var key = Uri.UnescapeDataString(r.RequestUri!.AbsolutePath)["/b/".Length..];
            if (r.Method == HttpMethod.Head)
                return objects.TryGetValue(key, out var size) ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(new byte[size]) } : new HttpResponseMessage(HttpStatusCode.NotFound);
            if (r.Method == HttpMethod.Get && key.Length == 0)
            {
                var prefix = System.Web.HttpUtility.ParseQueryString(r.RequestUri.Query)["prefix"]!;
                var items = objects.Keys.Where(k => k.StartsWith(prefix)).Select(k => $"<Contents><Key>{k}</Key><Size>{objects[k]}</Size></Contents>");
                return Xml($"<ListBucketResult>{string.Concat(items)}<IsTruncated>false</IsTruncated></ListBucketResult>");
            }
            if (r.Method == HttpMethod.Put && r.Headers.TryGetValues("x-amz-copy-source", out var src))
            {
                var from = Uri.UnescapeDataString(src.Single())["/b/".Length..];
                objects[key] = objects[from];
                return Xml("<CopyObjectResult/>");
            }
            if (r.Method == HttpMethod.Delete) { objects.Remove(key); return new HttpResponseMessage(HttpStatusCode.NoContent); }
            return new HttpResponseMessage(HttpStatusCode.BadRequest);
    }

    /// <summary>
    /// The audit of 2026-12-23, P24: a folder's objects moved and deleted a few at a time, not one round trip after
    /// another (60 objects, 30 ms a request: 180 requests in a row took 5.4 s); one at a time once the server said it was
    /// busy; a failure part way starts no more and says what was moved.
    /// </summary>
    [TestMethod]
    public async Task S3FolderOperationsSendAFewRequestsAtOnce()
    {
        var objects = new Dictionary<string, int>();
        for (var i = 0; i < 60; i++) objects[$"notes/big/f{i:00}.md"] = 1;
        var going = 0;
        var most = 0;
        var fake = new Fake(async (r, ct) =>
        {
            lock (objects) most = Math.Max(most, ++going);
            await Task.Delay(30, ct);
            lock (objects) { going--; return S3Objects(objects, r); }
        });
        var s3 = StorageClient.Create(Client(fake), S3());
        var clock = System.Diagnostics.Stopwatch.StartNew();
        Assert.IsTrue(await s3.RenameFolder("big", "bigger", 200));
        var moved = clock.ElapsedMilliseconds;
        Assert.AreEqual(60, objects.Keys.Count(k => k.StartsWith("notes/bigger/")));
        Assert.AreEqual(0, objects.Keys.Count(k => k.StartsWith("notes/big/")));
        clock.Restart();
        await s3.DeleteFolder("bigger");
        var deleted = clock.ElapsedMilliseconds;
        Assert.AreEqual(0, objects.Count);
        Console.WriteLine($"60 objects at 30 ms a request: moved in {moved} ms, deleted in {deleted} ms, at most {most} requests at once");
        Assert.IsTrue(most is > 1 and <= 4, $"a few requests at once, at most four: {most}");
        Assert.IsTrue(moved < 3000, $"moved in {moved} ms (180 requests one after another take 5.4 s)");
        Assert.IsTrue(deleted < 1200, $"deleted in {deleted} ms (60 one after another take 1.8 s)");

        // The server busy before: one at a time.
        StorageRequestBudget.For(S3()).Strict = true;
        for (var i = 0; i < 8; i++) objects[$"notes/small/f{i}.md"] = 1;
        most = 0;
        await s3.DeleteFolder("small");
        Assert.AreEqual(1, most, "one request at a time to a server that said it was busy");
        StorageRequestBudget.Clear();

        // A failure part way: no more started, what was moved said.
        for (var i = 0; i < 40; i++) objects[$"notes/part/f{i:00}.md"] = 1;
        var copies = 0;
        var failing = new Fake(async (r, ct) =>
        {
            await Task.Delay(10, ct);
            lock (objects)
            {
                if (r.Headers.Contains("x-amz-copy-source") && ++copies == 10) return new HttpResponseMessage(HttpStatusCode.Forbidden);
                return S3Objects(objects, r);
            }
        });
        var s3b = StorageClient.Create(Client(failing), S3());
        var e = await Assert.ThrowsExceptionAsync<StorageException>(() => s3b.RenameFolder("part", "parts", 200));
        Assert.AreEqual("partial", e.Detail);
        var movedNow = objects.Keys.Count(k => k.StartsWith("notes/parts/"));
        Assert.AreEqual(movedNow, e.Done!.Count, "Done names each object moved");
        Assert.IsTrue(copies < 20, $"no more started after the failure: {copies} copies asked");
        Assert.AreEqual(40, movedNow + objects.Keys.Count(k => k.StartsWith("notes/part/")), "nothing lost: each object is in one place or the other");
    }

    // ------------------------------------------------------------------------------------------------------- budget

    [TestMethod]
    public async Task TheBudgetSpacesBackgroundAndBulkRequests()
    {
        var budget = new StorageRequestBudget("https://dav.example") { BackgroundInterval = TimeSpan.FromMilliseconds(300), BulkInterval = TimeSpan.FromMilliseconds(100) };
        var clock = System.Diagnostics.Stopwatch.StartNew();
        for (var i = 0; i < 4; i++) await budget.Turn(RequestUse.Background, CancellationToken.None);
        Assert.IsTrue(clock.Elapsed >= TimeSpan.FromMilliseconds(850), "four background requests 300 ms apart: " + clock.Elapsed);
        clock.Restart();
        for (var i = 0; i < 4; i++) await budget.Turn(RequestUse.Interactive, CancellationToken.None);
        Assert.IsTrue(clock.Elapsed < TimeSpan.FromMilliseconds(100), "interactive ones are not held: " + clock.Elapsed);
        Assert.AreEqual(TimeSpan.Zero, new StorageRequestBudget("x").Reserve(RequestUse.Bulk));
        Assert.AreEqual(4, budget.Count[RequestUse.Background]);
        // Cancelled while waiting: at once.
        using var cts = new CancellationTokenSource(50);
        var slow = new StorageRequestBudget("y") { BackgroundInterval = TimeSpan.FromSeconds(30) };
        await slow.Turn(RequestUse.Background, CancellationToken.None);
        await Assert.ThrowsExceptionAsync<TaskCanceledException>(() => slow.Turn(RequestUse.Background, cts.Token));
    }

    [TestMethod]
    public async Task AStrictServerTakesARequestASecondWhateverItIsFor()
    {
        Assert.IsTrue(StorageRequestBudget.IsStrictHost("https://dav.jianguoyun.com/dav/"));
        Assert.IsFalse(StorageRequestBudget.IsStrictHost("https://nas.example/dav/"));
        Assert.IsTrue(StorageRequestBudget.For(new StorageConnection { Kind = StorageKind.WebDav, Url = "https://dav.jianguoyun.com/dav/" }).Strict);
        var budget = new StorageRequestBudget("s", strict: true) { StrictInterval = TimeSpan.FromMilliseconds(200) };
        var clock = System.Diagnostics.Stopwatch.StartNew();
        await budget.Turn(RequestUse.Interactive, CancellationToken.None);
        await budget.Turn(RequestUse.Bulk, CancellationToken.None);
        await budget.Turn(RequestUse.Interactive, CancellationToken.None);
        Assert.IsTrue(clock.Elapsed >= TimeSpan.FromMilliseconds(380), clock.Elapsed.ToString());
    }

    [TestMethod]
    public async Task A503MakesTheServerStrictAndBackgroundWaitsItOut()
    {
        var fake = new Fake(_ => new HttpResponseMessage(HttpStatusCode.ServiceUnavailable) { Headers = { RetryAfter = new System.Net.Http.Headers.RetryConditionHeaderValue(TimeSpan.FromSeconds(5)) } });
        var c = Dav("busy.example");
        var dav = StorageClient.Create(Client(fake), c);
        var budget = StorageRequestBudget.For(c);
        Assert.IsFalse(budget.Strict);
        await Assert.ThrowsExceptionAsync<StorageException>(() => dav.Stat("a.md"));
        Assert.IsTrue(budget.Strict, "a server that said 503 gets a request a second from then on");
        // Background waits for the back-off (cancellable), interactive is not held by the budget.
        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(500));
        await Assert.ThrowsExceptionAsync<TaskCanceledException>(() => budget.Turn(RequestUse.Background, cts.Token, () => dav.BackOffLeft()));
        await budget.Turn(RequestUse.Interactive, CancellationToken.None, () => dav.BackOffLeft());
    }

    // -------------------------------------------------------------------------------------------------------- probe

    /// <summary>A WebDAV server in memory with conditional writes, and switches for the ways servers get them wrong.</summary>
    sealed class MemoryDav
    {
        public readonly Dictionary<string, (byte[] Data, int Gen)> Files = [];
        public bool NoETag, IgnoreIfMatch, IgnoreIfNoneMatch, Lie, WeakETag, GzipGet;
        int gen;
        public readonly Fake Handler;

        public MemoryDav() => Handler = new Fake(Answer);

        string Tag(int g, bool get = false) => (WeakETag ? "W/" : "") + "\"g" + g + (get && GzipGet ? "-gzip" : "") + "\"";

        HttpResponseMessage Answer(HttpRequestMessage r)
        {
            var path = Uri.UnescapeDataString(r.RequestUri!.AbsolutePath);
            Files.TryGetValue(path, out var f);
            var exists = Files.ContainsKey(path);
            switch (r.Method.Method)
            {
                case "PUT":
                    if (!IgnoreIfNoneMatch && r.Headers.TryGetValues("If-None-Match", out _) && exists) return new HttpResponseMessage(HttpStatusCode.PreconditionFailed);
                    if (!IgnoreIfMatch && r.Headers.TryGetValues("If-Match", out var m) && (!exists || m.Single() != "\"g" + f.Gen + "\"")) return new HttpResponseMessage(HttpStatusCode.PreconditionFailed);
                    var res = new HttpResponseMessage(exists ? HttpStatusCode.NoContent : HttpStatusCode.Created);
                    if (!Lie) { Files[path] = (r.Content!.ReadAsByteArrayAsync().Result, ++gen); if (!NoETag) res.Headers.TryAddWithoutValidation("ETag", Tag(gen)); }
                    return res;
                case "GET":
                    if (!exists) return new HttpResponseMessage(HttpStatusCode.NotFound);
                    var get = new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(f.Data) };
                    if (!NoETag) get.Headers.TryAddWithoutValidation("ETag", Tag(f.Gen, true));
                    return get;
                case "PROPFIND":
                    return exists ? Multi(MultiStatus(Response(path, false, f.Data.Length, NoETag ? null : Tag(f.Gen)))) : new HttpResponseMessage(HttpStatusCode.NotFound);
                case "DELETE":
                    Files.Remove(path);
                    return new HttpResponseMessage(HttpStatusCode.NoContent);
                default:
                    return new HttpResponseMessage(HttpStatusCode.MethodNotAllowed);
            }
        }
    }

    static async Task<StorageProbeResult> Probe(Action<MemoryDav> set)
    {
        var server = new MemoryDav();
        set(server);
        var r = await StorageClient.Create(Client(server.Handler), Dav()).ProbeVersions("");
        Assert.AreEqual(0, server.Files.Count, "the probe's file is removed");
        return r;
    }

    [TestMethod]
    public async Task TheProbeTellsHowFarAServerCanBeTrusted()
    {
        var good = await Probe(_ => { });
        Assert.AreEqual(VersionMode.Reliable, good.Mode, good.Notes);
        Assert.IsTrue(good.HasETag && good.IfMatchWorks && good.PutGivesETag && !good.IgnoresIfNoneMatch);

        var noTag = await Probe(s => s.NoETag = true);
        Assert.AreEqual(VersionMode.CompareBeforeWrite, noTag.Mode);
        Assert.IsFalse(noTag.HasETag);

        var ignores = await Probe(s => s.IgnoreIfMatch = true);
        Assert.AreEqual(VersionMode.CompareBeforeWrite, ignores.Mode);
        Assert.IsTrue(ignores.IgnoresIfMatch, ignores.Notes);

        var ignoresNew = await Probe(s => s.IgnoreIfNoneMatch = true);
        Assert.IsTrue(ignoresNew.IgnoresIfNoneMatch);
        Assert.AreEqual(VersionMode.Reliable, ignoresNew.Mode, "If-Match still works: saves are safe, new names are asked first");

        var weak = await Probe(s => s.WeakETag = true);
        Assert.AreEqual(VersionMode.CompareBeforeWrite, weak.Mode, weak.Notes);

        var gzip = await Probe(s => s.GzipGet = true);
        Assert.AreEqual(VersionMode.CompareBeforeWrite, gzip.Mode);
        Assert.IsFalse(gzip.ETagsAgree);

        var lie = await Probe(s => s.Lie = true);
        Assert.AreEqual(VersionMode.ReadOnly, lie.Mode, lie.Notes);

        Assert.AreEqual(good, StorageProbeResult.FromJson(good.ToJson()));
    }
}
