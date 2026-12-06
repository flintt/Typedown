using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Typedown.MobileProtocol;
using Typedown.Storage;

namespace Typedown.MobileProtocolTests;

/// <summary>Own storage (protocol §6, §7.0, §8.3): the clients against the vectors, the inbox's rules in memory, and -
/// with TYPELEAF_STORAGE_E2E=1 - both clients and a whole send against the test servers
/// (Tools/MobileProtocol/storage-test; TYPELEAF_STORAGE_HOST: their machine's address).</summary>
[TestClass]
public class StorageTests
{
    static readonly JsonObject V = (JsonObject)JsonNode.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "mobile-protocol-vectors.json")))!;
    static JsonNode S => V["storage"]!;

    // ------------------------------------------------------------------------------------------------- vectors

    [TestMethod]
    public void SigV4MatchesTheVectors()
    {
        foreach (var name in new[] { "aws_get_object", "list_path_style" })
        {
            var t = S["sigv4"]![name]!;
            var uri = new Uri((string)t["url"]!);
            var headers = new SortedDictionary<string, string>(StringComparer.Ordinal) { ["host"] = uri.IsDefaultPort ? uri.Host : $"{uri.Host}:{uri.Port}" };
            foreach (var (k, v) in (JsonObject)t["headers"]!) headers[k] = (string)v!;
            var query = uri.Query.TrimStart('?');
            // The query canonical as SigV4 wants it, from its parts.
            var canonicalQuery = SigV4.CanonicalQuery(query.Length == 0 ? [] : query.Split('&').Select(p => p.Split('=', 2))
                .Select(p => new KeyValuePair<string, string>(Uri.UnescapeDataString(p[0]), Uri.UnescapeDataString(p.Length > 1 ? p[1] : ""))));
            var canonical = SigV4.CanonicalRequest((string)t["method"]!, uri.AbsolutePath, canonicalQuery, headers, (string)t["headers"]!["x-amz-content-sha256"]!);
            Assert.AreEqual((string)t["canonical_request"]!, canonical, name);
            var signature = SigV4.Signature(canonical, (string)t["secret"]!, (string)t["region"]!, (string)t["amz_date"]!, out _, out var toSign);
            Assert.AreEqual((string)t["string_to_sign"]!, toSign, name);
            Assert.AreEqual((string)t["signature"]!, signature, name);
            Assert.AreEqual((string)t["authorization"]!, SigV4.Authorization((string)t["method"]!, uri.AbsolutePath, canonicalQuery, headers,
                (string)t["headers"]!["x-amz-content-sha256"]!, (string)t["akid"]!, (string)t["secret"]!, (string)t["region"]!, (string)t["amz_date"]!), name);
        }
    }

    [TestMethod]
    public void AddressesMatchTheVectors()
    {
        foreach (var (url, allowed) in (JsonObject)S["plain_http"]!)
            Assert.AreEqual((bool)allowed!, PlainHttp.Allowed(new Uri(url)), url);
        var w = S["webdav_url"]!;
        var dav = new WebDavClient(new HttpClient(), new StorageConnection { Kind = StorageKind.WebDav, Url = (string)w["url"]!, Folder = (string)w["dir"]! });
        Assert.AreEqual((string)w["address"]!, dav.Address((string)w["path"]!).AbsoluteUri);
        var path = new S3Client(new HttpClient(), new StorageConnection { Kind = StorageKind.S3, Url = "http://192.168.1.5:9000", Bucket = "notes", PathStyle = true });
        Assert.AreEqual((string)S["s3_urls"]!["path"]!, path.ObjectUri("typeleaf-inbox/objects/x.tlm").AbsoluteUri);
        var host = new S3Client(new HttpClient(), new StorageConnection { Kind = StorageKind.S3, Url = "https://oss-cn-hangzhou.aliyuncs.com", Bucket = "notes" });
        Assert.AreEqual((string)S["s3_urls"]!["host"]!, host.ObjectUri("typeleaf-inbox/objects/x.tlm").AbsoluteUri);
        Assert.ThrowsException<StorageException>(() => new WebDavClient(new HttpClient(), new StorageConnection { Url = "http://dav.example.com/" }));
    }

    [TestMethod]
    public void QrCodesAndBundlesMatchTheVectors()
    {
        var s3 = (JsonObject)S["s3_payload"]!;
        var key = System.Buffers.Text.Base64Url.DecodeFromChars((string)s3["key"]!);
        var pc = new StorageConnection
        {
            Kind = StorageKind.S3, Url = (string)s3["url"]!, Region = (string)s3["region"]!, Bucket = (string)s3["bucket"]!,
            Folder = (string)s3["prefix"]!, User = "AKIAPCOWN", Secret = "pc-secret",
        };
        var payload = OwnStorageQr.Payload(pc, ((string)s3["akid"]!, (string)s3["secret"]!), (string)s3["name"]!, (string)s3["inbox"]!, (string)s3["kid"]!, key);
        Assert.IsTrue(JsonNode.DeepEquals(s3, payload), payload.ToJsonString());
        Assert.AreEqual((string)S["s3_text"]!, PairingQr.Encode(payload));
        var back = OwnStorageQr.Connection(PairingQr.Decode((string)S["s3_text"]!));
        Assert.AreEqual("AKIAEXAMPLEPHONE", back.User);
        Assert.IsFalse(back.PathStyle);
        var webdav = (JsonObject)V["qr"]!["webdav_payload"]!;
        Assert.IsTrue(JsonNode.DeepEquals(S["bundle_payload"], OwnStorageQr.Bundle(webdav)));
        // The phone's own credentials, or the PC's when none are given.
        var dav = new StorageConnection { Kind = StorageKind.WebDav, Url = "https://nas.example/dav", Folder = "Typeleaf Inbox", User = "pc", Secret = "pw" };
        var own = OwnStorageQr.Payload(dav, null, "NAS", (string)webdav["inbox"]!, (string)webdav["kid"]!, key);
        Assert.AreEqual("pc", (string)own["user"]!);
        Assert.AreEqual("https://nas.example/dav/", (string)own["url"]!);
        Assert.AreEqual("Typeleaf Inbox/", (string)own["dir"]!);
    }

    [TestMethod]
    public void PathsMatchTheVectors()
    {
        var p = S["paths"]!;
        var obj = (string)V["package"]!["object_id_text"]!;
        var phone = (string)V["ids"]!["phone_device_text"]!;
        Assert.AreEqual((string)p["object"]!, StorageInbox.ObjectPath(obj));
        Assert.AreEqual((string)p["marker"]!, StorageInbox.MarkerPath(obj));
        Assert.AreEqual((string)p["device"]!, StorageInbox.DevicePath(phone));
        Assert.AreEqual((string)p["device_marker"]!, StorageInbox.DeviceMarkerPath(phone));
        Assert.AreEqual((string)p["ack"]!, StorageInbox.AckPath(obj, phone));
    }

    // --------------------------------------------------------------------------------------------- the inbox's rules

    sealed record Fixture(MemoryStorage Storage, StorageInbox Inbox, string Pc, string KeyId, byte[] Key)
    {
        public byte[]? KeyFor(byte[] id) => id.AsSpan().SequenceEqual(Ids.FromText(KeyId)) ? Key : null;

        public async Task<string> Send(string text)
        {
            var id = Ids.ToText(Ids.New());
            var blob = ObjectCodec.Seal(ObjectType.Package, Ids.FromText(Inbox.Id), Ids.FromText(id), Ids.FromText(KeyId), Key, Encoding.UTF8.GetBytes(text));
            await Inbox.Upload(id, blob, Storage.Now);
            return id;
        }

        public async Task<string> AddPhone(string name)
        {
            var device = Ids.ToText(Ids.New());
            await Inbox.WriteDevice(device, "phone", name, KeyId, Key, Storage.Now);
            return device;
        }

        public async Task<IReadOnlyCollection<string>> Phones() => (await Inbox.Devices(KeyFor)).Where(d => d.Kind == "phone").Select(d => d.Device).ToList();
    }

    static async Task<Fixture> NewInbox(MemoryStorage? storage = null)
    {
        storage ??= new MemoryStorage();
        var inbox = await StorageInbox.Create(storage, Ids.ToText(Ids.New()), storage.Now);
        var f = new Fixture(storage, inbox, Ids.ToText(Ids.New()), Ids.ToText(Ids.New()), RandomNumberGenerator.GetBytes(32));
        await inbox.WriteDevice(f.Pc, "pc", "DESKTOP-1", f.KeyId, f.Key, storage.Now);
        return f;
    }

    [TestMethod]
    public async Task RecipientsOnOwnStorage()
    {
        // Protocol §4.6: an object for some phones waits for those only; once they are all gone it may go too.
        var f = await NewInbox();
        var a = Ids.ToText(Ids.New());
        await f.Inbox.WriteDevice(a, "phone", "A", f.KeyId, f.Key, f.Storage.Now, [Features.To]);
        var b = await f.AddPhone("B");
        var devices = await f.Inbox.Devices(f.KeyFor);
        Assert.IsTrue(devices.Single(d => d.Device == a).Features!.Contains(Features.To));
        Assert.AreEqual(0, devices.Single(d => d.Device == b).Features!.Count, "a record without features: none");

        var id = Ids.ToText(Ids.New());
        var blob = ObjectCodec.Seal(ObjectType.Package, Ids.FromText(f.Inbox.Id), Ids.FromText(id), Ids.FromText(f.KeyId), f.Key, "for A"u8.ToArray());
        await f.Inbox.Upload(id, blob, f.Storage.Now, [a]);
        var marker = CanonicalJson.ParseObject(f.Storage.Files[StorageInbox.MarkerPath(id)].Data);
        CollectionAssert.AreEqual(new[] { a }, Recipients.OfMarker(marker));
        Assert.AreEqual(0, (await f.Inbox.Cleanup(await f.Phones(), f.Storage.Now)).Objects, "A has not read it: kept");
        await f.Inbox.Ack(id, a, f.Storage.Now);
        Assert.AreEqual(1, (await f.Inbox.Cleanup(await f.Phones(), f.Storage.Now)).Objects, "A has it; B never waited for: deleted");

        var second = Ids.ToText(Ids.New());
        await f.Inbox.Upload(second, blob, f.Storage.Now, [a]);
        await f.Inbox.RemoveDevice(a);
        Assert.AreEqual(1, (await f.Inbox.Cleanup(await f.Phones(), f.Storage.Now)).Objects, "its only phone removed: nobody can take it");
    }

    [TestMethod]
    public async Task CleanupWaitsLongerWhileNothingChanges()
    {
        // Network measurement, 2026-12-06 (P6b): a document one phone does not take kept the PC cleaning up every
        // 30 minutes. A round that sees what the one before saw waits longer: 30 min, 1 h, 2 h, 4 h, 6 h at most.
        var f = await NewInbox();
        var a = await f.AddPhone("A");
        var b = await f.AddPhone("B");
        var id = await f.Send("for both");
        var first = await f.Inbox.Cleanup(await f.Phones(), f.Storage.Now);
        Assert.AreEqual(1, first.Left);
        Assert.IsTrue(CleanupBackoff.Changed(first, null), "the first round: nothing before it");
        var same = await f.Inbox.Cleanup(await f.Phones(), f.Storage.Now);
        Assert.IsFalse(CleanupBackoff.Changed(same, first.Seen), "nothing changed");
        var wait = CleanupBackoff.First;
        var waits = new List<double>();
        for (var i = 0; i < 6; i++) waits.Add((wait = CleanupBackoff.Next(wait, false)).TotalHours);
        CollectionAssert.AreEqual(new[] { 1.0, 2, 4, 6, 6, 6 }, waits);
        Assert.AreEqual(CleanupBackoff.First, CleanupBackoff.Next(TimeSpan.FromHours(6), true), "a change: 30 minutes again");

        // A's ack (the object still waits for B): new - back to 30 minutes.
        await f.Inbox.Ack(id, a, f.Storage.Now);
        var acked = await f.Inbox.Cleanup(await f.Phones(), f.Storage.Now);
        Assert.AreEqual(0, acked.Objects);
        Assert.IsTrue(CleanupBackoff.Changed(acked, same.Seen), "a new ack");
        // A phone more: new.
        await f.AddPhone("C");
        var phone = await f.Inbox.Cleanup(await f.Phones(), f.Storage.Now);
        Assert.IsTrue(CleanupBackoff.Changed(phone, acked.Seen), "a new phone");
        // A send: new.
        await f.Send("another");
        var sent = await f.Inbox.Cleanup(await f.Phones(), f.Storage.Now);
        Assert.IsTrue(CleanupBackoff.Changed(sent, phone.Seen), "a new object");
        // Expiry still applies: past it the object goes, which is a change too.
        var late = await f.Inbox.Cleanup(await f.Phones(), f.Storage.Now + TimeSpan.FromDays(40));
        Assert.AreEqual(2, late.Objects, "expired: deleted, however long the wait");
        Assert.IsTrue(late.Removed && CleanupBackoff.Changed(late, sent.Seen));
        var after = await f.Inbox.Cleanup(await f.Phones(), f.Storage.Now + TimeSpan.FromDays(40));
        Assert.IsFalse(CleanupBackoff.Changed(after, late.Seen), "the round after a removal sees what it left: unchanged");
        _ = b;
    }

    [TestMethod]
    public async Task RecordsReadAgainOnlyWhenTheyChange()
    {
        var f = await NewInbox();
        var a = await f.AddPhone("Pixel 8");
        var first = await f.Inbox.Devices(f.KeyFor);
        var known = first.ToDictionary(d => d.Device);
        var before = f.Storage.Requests;
        var again = await f.Inbox.Devices(f.KeyFor, default, known);
        Assert.AreEqual(1 + first.Count, f.Storage.Requests - before, "the listing and each marker, no record downloaded");
        Assert.AreEqual("Pixel 8", again.Single(d => d.Device == a).Name);
        // Renamed on the phone: the marker changes, the record is read again.
        f.Storage.Now = f.Storage.Now.AddSeconds(5);
        await f.Inbox.WriteDevice(a, "phone", "Kitchen", f.KeyId, f.Key, f.Storage.Now, [Features.To]);
        var renamed = (await f.Inbox.Devices(f.KeyFor, default, known)).Single(d => d.Device == a);
        Assert.AreEqual("Kitchen", renamed.Name);
        Assert.IsTrue(renamed.Features!.Contains(Features.To));
    }

    [TestMethod]
    public async Task ObjectsGoOnceEveryPhoneHasThem()
    {
        var f = await NewInbox();
        Assert.AreEqual(f.Inbox.Id, await StorageInbox.ReadId(f.Storage));
        var a = await f.AddPhone("Pixel 8");
        var b = await f.AddPhone("小米");
        var devices = await f.Inbox.Devices(f.KeyFor);
        Assert.AreEqual(3, devices.Count);
        Assert.AreEqual("小米", devices.Single(d => d.Device == b).Name);
        var sent = await f.Send("hello");
        // Content first, marker last; the reader opens it.
        Assert.IsTrue(f.Storage.Files.ContainsKey(StorageInbox.ObjectPath(sent)) && f.Storage.Files.ContainsKey(StorageInbox.MarkerPath(sent)));
        CollectionAssert.AreEqual(new[] { sent }, (await f.Inbox.ReadyObjects()).ToArray());
        Assert.AreEqual("hello", Encoding.UTF8.GetString((await f.Inbox.Read(sent, f.KeyFor))!.Plaintext));

        await f.Inbox.Ack(sent, a, f.Storage.Now);
        var r = await f.Inbox.Cleanup(await f.Phones(), f.Storage.Now);
        Assert.AreEqual(0, r.Objects, "one phone of two: kept");
        await f.Inbox.Ack(sent, b, f.Storage.Now);
        await f.Inbox.Ack(sent, b, f.Storage.Now); // twice: harmless
        r = await f.Inbox.Cleanup(await f.Phones(), f.Storage.Now);
        Assert.AreEqual(1, r.Objects, "both phones: deleted");
        Assert.IsFalse(f.Storage.Files.Keys.Any(k => k.StartsWith("objects/") || k.StartsWith("acks/")), string.Join(", ", f.Storage.Files.Keys));
    }

    [TestMethod]
    public async Task AnObjectWithNoPhoneOrPastItsExpiryOrHalfWritten()
    {
        var f = await NewInbox();
        var unread = await f.Send("nobody yet");
        Assert.AreEqual(0, (await f.Inbox.Cleanup([], f.Storage.Now)).Objects, "no phone: nothing counts as read");
        // Half written: content without its marker.
        var half = Ids.ToText(Ids.New());
        await f.Storage.Put(StorageInbox.ObjectPath(half), [1, 2, 3]);
        Assert.AreEqual(0, (await f.Inbox.Cleanup([], f.Storage.Now)).Partial, "a fresh half-written object may still be being written");
        CollectionAssert.DoesNotContain((await f.Inbox.ReadyObjects()).ToArray(), half, "readers see no object without its marker");
        f.Storage.Now += TimeSpan.FromDays(2);
        Assert.AreEqual(1, (await f.Inbox.Cleanup([], f.Storage.Now)).Partial, "a day old: gone");
        f.Storage.Now += StorageInbox.Retention;
        var r = await f.Inbox.Cleanup([], f.Storage.Now);
        Assert.AreEqual(1, r.Objects, "past its expiry: gone");
        Assert.IsFalse(f.Storage.Files.ContainsKey(StorageInbox.ObjectPath(unread)));
    }

    [TestMethod]
    public async Task RemovingAPhoneStopsWaitingForIt()
    {
        var f = await NewInbox();
        var a = await f.AddPhone("A");
        var b = await f.AddPhone("B");
        var sent = await f.Send("x");
        await f.Inbox.Ack(sent, a, f.Storage.Now);
        await f.Inbox.Ack(sent, b, f.Storage.Now);
        var kept = await f.Send("y");
        await f.Inbox.Ack(kept, b, f.Storage.Now);
        await f.Inbox.RemoveDevice(b);
        Assert.IsFalse(f.Storage.Files.ContainsKey(StorageInbox.AckPath(kept, b)), "the removed phone's acks go with it");
        CollectionAssert.AreEquivalent(new[] { a }, (await f.Phones()).ToArray());
        await f.Inbox.Ack(kept, a, f.Storage.Now);
        var r = await f.Inbox.Cleanup(await f.Phones(), f.Storage.Now);
        Assert.AreEqual(2, r.Objects, "both now read by every phone left");
        // An ack of a device no longer there (written late) goes too.
        var late = await f.Send("z");
        await f.Inbox.Ack(late, b, f.Storage.Now);
        Assert.AreEqual(1, (await f.Inbox.Cleanup(await f.Phones(), f.Storage.Now)).Acks);
    }

    [TestMethod]
    public async Task ASlowListingDelaysDeletionButNeverDeletesEarly()
    {
        var f = await NewInbox();
        var a = await f.AddPhone("A");
        var sent = await f.Send("x");
        // A phone registers while listings lag: the PC does not see it, and an ack it cannot see yet keeps the object.
        f.Storage.LagListing = true;
        var b = await f.AddPhone("B");
        await f.Inbox.Ack(sent, a, f.Storage.Now);
        Assert.AreEqual(0, (await f.Inbox.Cleanup(await f.Phones(), f.Storage.Now)).Objects, "A's ack not listed yet: kept");
        f.Storage.LagListing = false;
        Assert.AreEqual(0, (await f.Inbox.Cleanup(await f.Phones(), f.Storage.Now)).Objects, "B is listed now and has not read it: kept");
        await f.Inbox.Ack(sent, b, f.Storage.Now);
        Assert.AreEqual(1, (await f.Inbox.Cleanup(await f.Phones(), f.Storage.Now)).Objects);
    }

    [TestMethod]
    public async Task StartingOverEmptiesTheFolderAndOldPhonesNotice()
    {
        var f = await NewInbox();
        var a = await f.AddPhone("A");
        await f.Send("old");
        var fresh = await StorageInbox.Create(f.Storage, Ids.ToText(Ids.New()), f.Storage.Now);
        Assert.AreEqual(fresh.Id, await StorageInbox.ReadId(f.Storage));
        CollectionAssert.AreEqual(new[] { StorageInbox.InboxFile }, f.Storage.Files.Keys.ToArray());
        await Assert.ThrowsExceptionAsync<InboxReplacedException>(() => f.Inbox.CheckId());
        await fresh.CheckId();
    }

    [TestMethod]
    public async Task OldPairingSlotsGoButNotOneUnderWay()
    {
        var f = await NewInbox();
        await f.Storage.Put("pair/ABC/a", [1]);
        await f.Storage.Put("pair/DEF/a", [1]);
        f.Storage.Now += TimeSpan.FromMinutes(11);
        await f.Storage.Put("pair/GHJ/a", [1]);
        var r = await f.Inbox.Cleanup([], f.Storage.Now, keepSlots: ["DEF"]);
        Assert.AreEqual(1, r.Slots);
        Assert.IsFalse(f.Storage.Files.ContainsKey("pair/ABC/a"));
        Assert.IsTrue(f.Storage.Files.ContainsKey("pair/DEF/a") && f.Storage.Files.ContainsKey("pair/GHJ/a"));
    }

    /// <summary>The phone's side of a pairing by code (A), as the app will do it, over the inbox's folder.</summary>
    static async Task<string> PhonePairs(StorageClient storage, string typed, string name, bool wrong = false)
    {
        var (slot, secret) = PairingCode.Parse(typed);
        if (wrong) secret = secret == "AAAAA" ? "BBBBB" : "AAAAA";
        var phone = new Spake2(Spake2.Role.A, PairingCode.W(slot, secret), Spake2.PhoneId, Spake2.PcId, PairingCode.Aad(slot));
        async Task<byte[]> Wait(string file)
        {
            var until = DateTime.UtcNow.AddSeconds(wrong ? 12 : 60); // the PC looks every 5 s at first (StoragePairing.Poll)
            while (DateTime.UtcNow < until)
            {
                if (await storage.Get($"pair/{slot}/{file}") is { } data) return data;
                await Task.Delay(100);
            }
            throw new TimeoutException(file);
        }
        await storage.Put($"pair/{slot}/a", phone.Message);
        var keys = phone.Finish(await Wait("b"));
        await storage.Put($"pair/{slot}/ca", phone.MyConfirmation(keys));
        if (!phone.CheckPeer(keys, await Wait("cb"))) throw new ProtocolRejectedException("the PC's confirmation does not match");
        var bundle = KeyBundle.Open(keys.Ke, slot, await Wait("k"));
        Assert.IsNull(bundle["pass"] ?? bundle["secret"], "no credentials in the bundle");
        var inbox = new StorageInbox(storage, (string)bundle["inbox"]!);
        var device = Ids.ToText(Ids.New());
        await inbox.WriteDevice(device, "phone", name, (string)bundle["kid"]!, System.Buffers.Text.Base64Url.DecodeFromChars((string)bundle["key"]!), DateTimeOffset.UtcNow);
        return device;
    }

    [TestMethod]
    public async Task PairByCodeThroughTheFolder()
    {
        var f = await NewInbox();
        var code = await StoragePairing.NewCodeAsync(f.Inbox);
        Assert.IsNotNull(code);
        var dav = new StorageConnection { Kind = StorageKind.WebDav, Url = "https://nas.example/dav/", User = "pc", Secret = "pw" };
        var bundle = OwnStorageQr.Bundle(OwnStorageQr.Payload(dav, null, "PC", f.Inbox.Id, f.KeyId, f.Key));
        var pc = StoragePairing.RunPcAsync(f.Inbox, code!, bundle);
        var phone = await PhonePairs(f.Storage, PairingCode.Display(code!).ToLowerInvariant(), "Pixel");
        Assert.AreEqual(phone, await pc);
        Assert.IsFalse(f.Storage.Files.Keys.Any(k => k.StartsWith("pair/")), "the slot is deleted");
        Assert.AreEqual("Pixel", (await f.Inbox.Devices(f.KeyFor)).Single(d => d.Device == phone).Name);

        // A wrong code: the PC refuses and the slot goes.
        code = await StoragePairing.NewCodeAsync(f.Inbox);
        pc = StoragePairing.RunPcAsync(f.Inbox, code!, bundle);
        var phoneSide = PhonePairs(f.Storage, code!, "Other", wrong: true);
        await Assert.ThrowsExceptionAsync<ProtocolRejectedException>(() => pc);
        await Assert.ThrowsExceptionAsync<TimeoutException>(() => phoneSide);
        Assert.IsFalse(f.Storage.Files.Keys.Any(k => k.StartsWith("pair/")));
    }

    // --------------------------------------------------------------------------------------------- real servers

    static JsonObject? Servers()
    {
        if (Environment.GetEnvironmentVariable("TYPELEAF_STORAGE_E2E") != "1") return null;
        var dir = AppContext.BaseDirectory;
        while (dir != null && !File.Exists(Path.Combine(dir, "Tools", "MobileProtocol", "storage-test", "servers.json"))) dir = Path.GetDirectoryName(dir);
        var text = File.ReadAllText(Path.Combine(dir!, "Tools", "MobileProtocol", "storage-test", "servers.json"));
        var o = (JsonObject)JsonNode.Parse(text)!;
        return (JsonObject)JsonNode.Parse(text.Replace("{host}", Environment.GetEnvironmentVariable("TYPELEAF_STORAGE_HOST") ?? (string)o["host"]!))!;
    }

    static IEnumerable<(string Name, StorageConnection Connection)> Live(JsonObject s, string folder)
    {
        var w = s["webdav"]!;
        yield return ("webdav", new StorageConnection { Kind = StorageKind.WebDav, Url = (string)w["url"]!, Folder = folder, User = (string)w["user"]!, Secret = (string)w["pass"]! });
        var b = s["s3"]!;
        yield return ("s3", new StorageConnection
        {
            Kind = StorageKind.S3, Url = (string)b["url"]!, Region = (string)b["region"]!, Bucket = (string)b["bucket"]!, Folder = folder,
            User = (string)b["akid"]!, Secret = (string)b["secret"]!, PathStyle = (string)b["style"]! == "path",
        });
    }

    [TestMethod]
    public async Task TheClientsAgainstRealServers()
    {
        if (Servers() is not { } s) { Assert.Inconclusive("set TYPELEAF_STORAGE_E2E=1 (test servers: Tools/MobileProtocol/storage-test)"); return; }
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
        var folder = "unit tests/" + Guid.NewGuid().ToString("N")[..8] + " 中文/";
        foreach (var (name, connection) in Live(s, folder))
        {
            var c = StorageClient.Create(http, connection);
            var test = await c.Test();
            Assert.AreEqual(name == "webdav", test.FolderCreated, name + ": the folder made by the test");
            await c.Put("a/b/one.json", [1, 2, 3]);
            await c.Put("a/two file.tlm", Encoding.UTF8.GetBytes("二"));
            var a = await c.List("a/");
            CollectionAssert.AreEquivalent(new[] { "b", "two file.tlm" }, a.Select(e => e.Name).ToArray(), name);
            Assert.IsTrue(a.Single(e => e.Name == "b").IsFolder);
            var two = a.Single(e => e.Name == "two file.tlm");
            Assert.AreEqual(3, two.Size);
            Assert.IsTrue(two.Modified > DateTimeOffset.UtcNow.AddMinutes(-10), name + ": " + two.Modified);
            CollectionAssert.AreEqual(new byte[] { 1, 2, 3 }, await c.Get("a/b/one.json"));
            Assert.IsNull(await c.Get("a/none"));
            Assert.AreEqual(0, (await c.List("nothing/")).Count);
            await c.Move("a/two file.tlm", "c/two.tlm");
            Assert.IsNull(await c.Get("a/two file.tlm"));
            Assert.AreEqual("二", Encoding.UTF8.GetString((await c.Get("c/two.tlm"))!));
            await c.Delete("c/two.tlm");
            await c.Delete("c/two.tlm");
            await c.DeleteFolder("a/");
            Assert.AreEqual(0, (await c.List("a/")).Count, name);

            // Wrong credentials and a missing bucket say so.
            var bad = StorageClient.Create(http, connection with { Secret = "wrong" });
            var e = await Assert.ThrowsExceptionAsync<StorageException>(() => bad.Test());
            Assert.AreEqual(StorageError.Unauthorized, e.Kind, name + ": " + e.Message);
            if (name == "s3")
            {
                var missing = StorageClient.Create(http, connection with { Bucket = "no-such-bucket-" + Guid.NewGuid().ToString("N")[..6] });
                e = await Assert.ThrowsExceptionAsync<StorageException>(() => missing.Test());
                Assert.AreEqual(StorageError.NotFound, e.Kind, e.Message);
            }
            var down = StorageClient.Create(http, connection with { Url = "http://127.0.0.1:9/" });
            e = await Assert.ThrowsExceptionAsync<StorageException>(() => down.Test());
            Assert.AreEqual(StorageError.Unreachable, e.Kind, e.Message);
            await c.DeleteFolder("");
        }
    }

    [TestMethod]
    public async Task AnInboxOnRealServers()
    {
        if (Servers() is not { } s) { Assert.Inconclusive("set TYPELEAF_STORAGE_E2E=1"); return; }
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
        foreach (var (name, connection) in Live(s, "unit tests/inbox-" + Guid.NewGuid().ToString("N")[..8] + "/"))
        {
            var c = StorageClient.Create(http, connection);
            var inbox = await StorageInbox.Create(c, Ids.ToText(Ids.New()), DateTimeOffset.UtcNow);
            var keyId = Ids.ToText(Ids.New());
            var key = RandomNumberGenerator.GetBytes(32);
            byte[]? KeyFor(byte[] id) => id.AsSpan().SequenceEqual(Ids.FromText(keyId)) ? key : null;
            await inbox.WriteDevice(Ids.ToText(Ids.New()), "pc", "PC", keyId, key, DateTimeOffset.UtcNow);
            var code = await StoragePairing.NewCodeAsync(inbox);
            var pcSide = StoragePairing.RunPcAsync(inbox, code!, OwnStorageQr.Bundle(OwnStorageQr.Payload(connection, null, "PC", inbox.Id, keyId, key)));
            var phone = await PhonePairs(c, code!, "Phone " + name);
            Assert.AreEqual(phone, await pcSide, name);
            var (zip, meta) = PackageWriter.Build(new PackageInput(Ids.ToText(Ids.New()), 1, null, null, "标题", null, Ids.ToText(Ids.New()), "PC",
                DateTimeOffset.UtcNow, [(1, "标题", "h-1")], "<h1 id=\"h-1\">标题</h1>", "# 标题\n", []));
            var objectId = Ids.ToText(Ids.New());
            await inbox.Upload(objectId, ObjectCodec.Seal(ObjectType.Package, Ids.FromText(inbox.Id), Ids.FromText(objectId), Ids.FromText(keyId), key, zip), DateTimeOffset.UtcNow);
            var opened = await inbox.Read((await inbox.ReadyObjects()).Single(), KeyFor);
            Assert.IsTrue(JsonNode.DeepEquals(meta, PackageReader.Read(opened!.Plaintext).Meta), name);
            await inbox.Ack(objectId, phone, DateTimeOffset.UtcNow);
            var phones = (await inbox.Devices(KeyFor)).Where(d => d.Kind == "phone").Select(d => d.Device).ToList();
            Assert.AreEqual(1, (await inbox.Cleanup(phones, DateTimeOffset.UtcNow)).Objects, name);
            var left = (await c.List("objects/")).Concat(await c.List("acks/")).Select(e => e.Name).ToList();
            Assert.AreEqual(0, left.Count, name + ": all gone after the ack: " + string.Join(", ", left));
            await c.DeleteFolder("");
        }
    }
}
