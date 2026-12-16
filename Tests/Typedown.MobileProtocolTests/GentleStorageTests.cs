using System.Net;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Typedown.MobileProtocol;
using Typedown.Storage;

namespace Typedown.MobileProtocolTests;

/// <summary>
/// Own storage asked as little as it can be (2026-12-04: a WebDAV with a request limit, Jianguoyun's, answered 503 after
/// a minute of the dialog): a server that says 503 or 429 is not asked again before the time it gave; Test connection
/// makes no folder that is there; a folder is made from the deepest level up only as far as missing; the pairing code's
/// looks are 5 seconds apart, 2 just after the PC wrote.
/// </summary>
[TestClass]
public sealed class GentleStorageTests
{
    /// <summary>A WebDAV server in a handler: the requests it saw, and the answer each gets.</summary>
    sealed class FakeDav(Func<HttpRequestMessage, HttpResponseMessage> answer) : HttpMessageHandler
    {
        public readonly List<string> Seen = [];
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Seen.Add(request.Method.Method + " " + Uri.UnescapeDataString(request.RequestUri!.AbsolutePath));
            return Task.FromResult(answer(request));
        }
    }

    static StorageConnection Dav(string host, string folder = "Typeleaf Inbox/") =>
        new() { Kind = StorageKind.WebDav, Url = $"https://{host}/dav/", User = "u", Secret = "p", Folder = folder };

    [TestInitialize]
    public void Clear() => StorageClient.ClearBackOff();

    [TestMethod]
    public async Task A503StopsEveryRequestToThatServerForItsRetryAfter()
    {
        var fake = new FakeDav(_ =>
        {
            var r = new HttpResponseMessage(HttpStatusCode.ServiceUnavailable);
            r.Headers.RetryAfter = new System.Net.Http.Headers.RetryConditionHeaderValue(TimeSpan.FromSeconds(120));
            return r;
        });
        var client = StorageClient.Create(new HttpClient(fake), Dav("busy.example"));
        var e = await Assert.ThrowsExceptionAsync<StorageException>(() => client.List("devices/"));
        Assert.AreEqual(StorageError.Busy, e.Kind);
        Assert.AreEqual(503, e.Status);
        Assert.AreEqual(TimeSpan.FromSeconds(120), e.RetryAfter);
        // Asked again (another client of the same server too): refused here, nothing goes out.
        var other = StorageClient.Create(new HttpClient(fake), Dav("busy.example", "other/"));
        e = await Assert.ThrowsExceptionAsync<StorageException>(() => other.Get("tlm-inbox.json"));
        Assert.AreEqual(StorageError.Busy, e.Kind);
        Assert.IsTrue(e.RetryAfter > TimeSpan.FromSeconds(100), e.RetryAfter?.ToString());
        Assert.AreEqual(1, fake.Seen.Count, string.Join(", ", fake.Seen));
        Assert.IsTrue(client.BackOffLeft() > TimeSpan.FromSeconds(100));
        // Another server is not held up.
        Assert.AreEqual(TimeSpan.Zero, StorageClient.Create(new HttpClient(fake), Dav("other.example")).BackOffLeft());
    }

    [TestMethod]
    public async Task A429WithoutRetryAfterWaitsAMinute()
    {
        var fake = new FakeDav(_ => new HttpResponseMessage((HttpStatusCode)429));
        var client = StorageClient.Create(new HttpClient(fake), Dav("limited.example"));
        var e = await Assert.ThrowsExceptionAsync<StorageException>(() => client.Put("a.json", [1]));
        Assert.AreEqual(StorageError.Busy, e.Kind);
        Assert.AreEqual(StorageClient.DefaultBackOff, e.RetryAfter);
        Assert.AreEqual(1, fake.Seen.Count);
    }

    [TestMethod]
    public async Task TestConnectionMakesNoFolderThatIsThere()
    {
        var files = new Dictionary<string, byte[]>();
        var fake = new FakeDav(r =>
        {
            var path = Uri.UnescapeDataString(r.RequestUri!.AbsolutePath);
            switch (r.Method.Method)
            {
                case "PROPFIND":
                    var name = path.TrimEnd('/')[(path.TrimEnd('/').LastIndexOf('/') + 1)..];
                    var body = "<?xml version=\"1.0\"?><d:multistatus xmlns:d=\"DAV:\"><d:response><d:href>" + path + "</d:href><d:propstat><d:prop><d:resourcetype><d:collection/></d:resourcetype></d:prop><d:status>HTTP/1.1 200 OK</d:status></d:propstat></d:response>"
                        + string.Concat(files.Keys.Where(k => k.StartsWith(path, StringComparison.Ordinal)).Select(k => "<d:response><d:href>" + k + "</d:href><d:propstat><d:prop><d:resourcetype/><d:getcontentlength>1</d:getcontentlength></d:prop><d:status>HTTP/1.1 200 OK</d:status></d:propstat></d:response>"))
                        + "</d:multistatus>";
                    return new HttpResponseMessage((HttpStatusCode)207) { Content = new StringContent(body) };
                case "PUT":
                    files[path] = r.Content!.ReadAsByteArrayAsync().Result;
                    return new HttpResponseMessage(HttpStatusCode.Created);
                case "GET":
                    return files.TryGetValue(path, out var data) ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(data) } : new HttpResponseMessage(HttpStatusCode.NotFound);
                case "DELETE":
                    files.Remove(path);
                    return new HttpResponseMessage(HttpStatusCode.NoContent);
                default:
                    return new HttpResponseMessage(HttpStatusCode.MethodNotAllowed);
            }
        });
        var client = StorageClient.Create(new HttpClient(fake), Dav("there.example", "a/b/Typeleaf Inbox/"));
        for (var i = 0; i < 3; i++)
        {
            var result = await client.Test();
            Assert.IsFalse(result.FolderCreated);
        }
        // The chosen folder is not made again: only the check's own folder in it.
        Assert.IsTrue(fake.Seen.Where(s => s.StartsWith("MKCOL")).All(s => s.Contains("/tlm-check-")), string.Join(", ", fake.Seen));
        // PROPFIND (is it there), MKCOL (the check's folder), PUT, GET, PROPFIND (listed), DELETE (the check's folder): six a test.
        Assert.AreEqual(18, fake.Seen.Count, string.Join(", ", fake.Seen));
    }

    [TestMethod]
    public async Task AFolderIsMadeFromTheDeepestLevelUpOnlyAsFarAsMissing()
    {
        // "dav/a/" is there; "a/b/" and below are not.
        var there = new HashSet<string> { "/dav/a/" };
        var fake = new FakeDav(r =>
        {
            var path = Uri.UnescapeDataString(r.RequestUri!.AbsolutePath);
            if (r.Method.Method != "MKCOL") return new HttpResponseMessage(HttpStatusCode.NotFound);
            if (there.Contains(path)) return new HttpResponseMessage(HttpStatusCode.MethodNotAllowed);
            var parent = path.TrimEnd('/')[..(path.TrimEnd('/').LastIndexOf('/') + 1)];
            if (parent != "/dav/" && !there.Contains(parent)) return new HttpResponseMessage(HttpStatusCode.Conflict);
            there.Add(path);
            return new HttpResponseMessage(HttpStatusCode.Created);
        });
        var client = StorageClient.Create(new HttpClient(fake), Dav("deep.example", "a/b/"));
        Assert.IsTrue(await client.CreateFolder("pair/xyz/"));
        CollectionAssert.AreEqual(new[]
        {
            "MKCOL /dav/a/b/pair/xyz/", "MKCOL /dav/a/b/pair/", "MKCOL /dav/a/b/", "MKCOL /dav/a/b/pair/", "MKCOL /dav/a/b/pair/xyz/",
        }, fake.Seen);
        // Its parent there now: a new slot is one request.
        fake.Seen.Clear();
        Assert.IsTrue(await client.CreateFolder("pair/abc/"));
        CollectionAssert.AreEqual(new[] { "MKCOL /dav/a/b/pair/abc/" }, fake.Seen);
        fake.Seen.Clear();
        Assert.IsFalse(await client.CreateFolder("pair/abc/"));
        Assert.AreEqual(1, fake.Seen.Count);
    }

    [TestMethod]
    public void ThePairingCodesLooksAreFiveSecondsApartTwoJustAfterAWrite()
    {
        var now = DateTimeOffset.UtcNow;
        Assert.AreEqual(TimeSpan.FromSeconds(5), StoragePairing.PauseAfter(null, now));
        Assert.AreEqual(TimeSpan.FromSeconds(2), StoragePairing.PauseAfter(now.AddSeconds(-10), now));
        Assert.AreEqual(TimeSpan.FromSeconds(5), StoragePairing.PauseAfter(now.AddSeconds(-40), now));
    }

    [TestMethod]
    public void TheQrCodesWidthCountsItsQuietZone()
    {
        var text = "typeleaf-pair:1:" + new string('A', 300);
        var modules = QrImage.Modules(text);
        var png = QrImage.Png(text, 3);
        // The PNG's width (bytes 16-19 of its IHDR) is the modules times the pixels each.
        var width = (png[16] << 24) | (png[17] << 16) | (png[18] << 8) | png[19];
        Assert.AreEqual(modules * 3, width);
        Assert.AreEqual(0, (modules - 8 - 21) % 4, "a QR code's side is 21 + 4n modules, and 8 of quiet zone");
    }

    [TestMethod]
    public async Task AnAddressThatIsNotThereIsToldAsSuch()
    {
        // A Synology share typed without its folder (2026-12-04): the address itself answers 404.
        var fake = new FakeDav(_ => new HttpResponseMessage(HttpStatusCode.NotFound));
        var client = StorageClient.Create(new HttpClient(fake), Dav("nas.example", ""));
        var e = await Assert.ThrowsExceptionAsync<StorageException>(() => client.Test());
        Assert.AreEqual(StorageError.NotFound, e.Kind);
        Assert.AreEqual("base", e.Detail, e.Message);
        // Every request went to a collection's address with its "/".
        Assert.IsTrue(fake.Seen.All(s => s.EndsWith("/")), string.Join(", ", fake.Seen));
        // Under a folder: its top level's MKCOL meets 409 (the address's own folder missing): the same.
        fake = new FakeDav(r => new HttpResponseMessage(r.Method.Method == "MKCOL" ? HttpStatusCode.Conflict : HttpStatusCode.NotFound));
        client = StorageClient.Create(new HttpClient(fake), Dav("nas2.example", "Typeleaf Inbox/"));
        e = await Assert.ThrowsExceptionAsync<StorageException>(() => client.Test());
        Assert.AreEqual("base", e.Detail, e.Message);
        e = await Assert.ThrowsExceptionAsync<StorageException>(() => StorageClient.TestAccount(new HttpClient(new FakeDav(_ => new HttpResponseMessage(HttpStatusCode.NotFound))), Dav("nas3.example", "")));
        Assert.AreEqual("base", e.Detail, e.Message);
    }
}
