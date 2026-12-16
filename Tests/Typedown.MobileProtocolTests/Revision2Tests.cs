using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Typedown.MobileProtocol;

namespace Typedown.MobileProtocolTests;

/// <summary>The protocol's second revision (docs/mobile-protocol.md §4.5, §4.6, §7.2, §9.1) against every new key of
/// docs/mobile-protocol-vectors.json: device_record, recipients, batch_ack, base45, qr_own_compact.</summary>
[TestClass]
public class Revision2Tests
{
    static readonly JsonObject V = (JsonObject)JsonNode.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "mobile-protocol-vectors.json")))!;
    static byte[] Hex(JsonNode? n) => Convert.FromHexString((string)n!);
    static byte[] B64(JsonNode? n) => Base64Url.DecodeFromChars((string)n!);
    static byte[] Inbox => Hex(V["ids"]!["inbox_hex"]);
    static string InboxText => (string)V["ids"]!["inbox_text"]!;
    static byte[] KeyId => Hex(V["ids"]!["key_id_hex"]);
    static byte[] ContentKey => Hex(V["ids"]!["content_key_hex"]);
    static byte[]? KeyFor(byte[] id) => id.AsSpan().SequenceEqual(KeyId) ? ContentKey : null;
    static string S(JsonNode? n) => (string)n!;

    [TestMethod]
    public void DeviceRecordWithFeatures()
    {
        var r = V["device_record"]!;
        var device = S(r["own_paths"]!["record"])["devices/".Length..^4];
        var body = JsonNode.Parse(S(r["body_text"]))!;
        var written = DeviceRecord.Body(device, "phone", S(r["name_typed_text"]), S(body["added"]), ["to", "to"]);
        Assert.AreEqual(S(r["body_text"]), Encoding.UTF8.GetString(written), "name trimmed, features sorted without repeats");
        var blob = ObjectCodec.Seal(ObjectType.Device, Inbox, Ids.FromText(device), KeyId, ContentKey, Hex(r["salt_hex"]), Hex(r["nonce_hex"]), written);
        CollectionAssert.AreEqual(B64(r["object_b64u"]), blob);

        var read = DeviceRecord.Read(blob, KeyFor, Inbox, device);
        Assert.AreEqual("phone", read.Kind);
        Assert.AreEqual(S(body["name"]), read.Name);
        Assert.IsTrue(read.Features.Contains(Features.To));

        // The relay's request (§9.1) and the own-storage paths.
        var put = r["relay_put"]!;
        Assert.AreEqual(blob.Length.ToString(), S(put["headers"]!["content-length"]));
        Assert.AreEqual(S(put["headers"]!["x-content-sha256"]), Convert.ToHexStringLower(SHA256.HashData(blob)));
        Assert.AreEqual($"/v1/inboxes/{InboxText}/devices/me/record", S(put["path"]));
        Assert.AreEqual(S(r["own_paths"]!["record"]), StorageInbox.DevicePath(device));
        Assert.AreEqual(S(r["own_paths"]!["marker"]), StorageInbox.DeviceMarkerPath(device));

        // What the PC shows: the name; else "Phone XXXX" in the reader's language.
        var phones = V["recipients"]!["phones"]!.AsArray().Select(S).ToList();
        Assert.AreEqual(S(r["display"]!["with_record"]), DeviceRecord.DisplayName(read.Name, device));
        Assert.AreEqual(S(r["display"]!["without_record"]), DeviceRecord.DisplayName(null, phones[1]));
        Assert.AreEqual(S(r["display"]!["control_characters"]), DeviceRecord.DisplayName("\u0007\n", phones[2], "手机"));

        // The relay's three refusals, as the reference judges them (the header only).
        var refuses = r["relay_refuses"]!;
        var package = B64(V["package"]!["object_b64u"]);
        Assert.AreEqual(S(refuses["type 1"]), DeviceRecord.RelayRefusal(package, Inbox, Ids.FromText(S(V["package"]!["object_id_text"]))));
        Assert.AreEqual(S(refuses["another device's id"]), DeviceRecord.RelayRefusal(blob, Inbox, Ids.FromText(phones[1])));
        Assert.AreEqual(S(refuses["too large"]), DeviceRecord.RelayRefusal([.. blob[..82], .. new byte[DeviceRecord.RelayMax]], Inbox, Ids.FromText(device)));
        Assert.AreEqual("", DeviceRecord.RelayRefusal(blob, Inbox, Ids.FromText(device)));

        // Refused: another device's id, a command passed off as a record, altered.
        Assert.ThrowsException<ProtocolRejectedException>(() => DeviceRecord.Read(blob, KeyFor, Inbox, phones[1]));
        var recall = V["command_recall"]!;
        Assert.ThrowsException<ProtocolRejectedException>(() => DeviceRecord.Read(B64(recall["object_b64u"]), KeyFor, Inbox, S(recall["object_id_text"])));
        var altered = (byte[])blob.Clone();
        altered[^1] ^= 1;
        Assert.ThrowsException<ProtocolRejectedException>(() => DeviceRecord.Read(altered, KeyFor, Inbox, device));
        // A first-revision record (no features, as phones up to 0.9.18 write it) reads as "knows none".
        var oldBody = DeviceRecord.Body(device, "phone", "Pixel 8", "2026-12-01T08:00:00Z");
        StringAssert.DoesNotMatch(Encoding.UTF8.GetString(oldBody), new System.Text.RegularExpressions.Regex("features"));
        var oldBlob = ObjectCodec.Seal(ObjectType.Device, Inbox, Ids.FromText(device), KeyId, ContentKey, oldBody);
        Assert.AreEqual(0, DeviceRecord.Read(oldBlob, KeyFor, Inbox, device).Features.Count);
    }

    [TestMethod]
    public void DisplayNameKeepsCodePoints()
    {
        var device = "abcdefghijklmnopqrstuvwxyz";
        var emoji = string.Concat(Enumerable.Repeat("😀", 70));
        Assert.AreEqual(60, DeviceRecord.DisplayName(emoji, device).EnumerateRunes().Count(), "60 code points, not UTF-16 units");
        Assert.AreEqual("Pixel", DeviceRecord.DisplayName("​Pixel\u0000 ", device), "format and control characters dropped");
        Assert.AreEqual("Phone ABCD", DeviceRecord.DisplayName("   ", device));
        Assert.AreEqual(60, DeviceRecord.CleanName(" " + emoji).EnumerateRunes().Count());
    }

    [TestMethod]
    public void RecipientsMarkerAndRules()
    {
        var r = V["recipients"]!;
        var p = V["package"]!;
        var objectId = Ids.FromText(S(p["object_id_text"]));
        var blob = B64(p["object_b64u"]);
        var to = r["to"]!.AsArray().Select(S).ToList();
        var phones = r["phones"]!.AsArray().Select(S).ToList();
        var marker = ReadyMarker.Create(objectId, blob, "2026-12-01T08:00:00Z", "2026-12-04T08:00:00Z", to.AsEnumerable().Reverse());
        Assert.AreEqual(S(r["marker_text"]), Encoding.UTF8.GetString(marker));
        Assert.AreEqual(S(r["marker_without_to_text"]), Encoding.UTF8.GetString(ReadyMarker.Create(objectId, blob, "2026-12-01T08:00:00Z", "2026-12-04T08:00:00Z")));
        Assert.AreEqual(S(p["ready_marker_text"]), S(r["marker_without_to_text"]), "without a list, the first revision's marker");
        ReadyMarker.Check(marker, objectId, blob);
        CollectionAssert.AreEqual(to, Recipients.OfMarker(CanonicalJson.ParseObject(marker)));
        Assert.IsNull(Recipients.OfMarker(CanonicalJson.ParseObject(Encoding.UTF8.GetBytes(S(r["marker_without_to_text"])))));

        var put = r["relay_put"]!;
        Assert.AreEqual(S(put["headers"]!["x-recipients"]), Recipients.Header(to.AsEnumerable().Reverse().Append(to[0])));
        CollectionAssert.AreEqual(to, Recipients.ParseHeader(S(put["headers"]!["x-recipients"])));
        Assert.AreEqual(0, Recipients.ParseHeader(" ").Count);
        Assert.IsNull(Recipients.Header([]));

        foreach (var (phone, visible) in r["visible"]!.AsObject())
            Assert.AreEqual((bool)visible!, Recipients.ForMe(to, phone), phone);

        var del = r["may_delete"]!;
        Assert.AreEqual((bool)del["listed phones both acked"]!, Recipients.MayDelete(to, phones, [phones[0], phones[1]]));
        Assert.AreEqual((bool)del["one listed phone acked"]!, Recipients.MayDelete(to, phones, [phones[0], phones[2]]));
        Assert.AreEqual((bool)del["no list, two of three acked"]!, Recipients.MayDelete([], phones, [phones[0], phones[1]]));
        Assert.AreEqual((bool)del["listed phones all removed"]!, Recipients.MayDelete(to, [phones[2]], []));
        Assert.AreEqual((bool)del["no list, no phones"]!, Recipients.MayDelete([], [], []));

        var rep = r["replaces"]!;
        Assert.AreEqual((bool)rep["all after one"]!, Recipients.Replaces([phones[0]], []));
        Assert.AreEqual((bool)rep["one after all"]!, Recipients.Replaces([], [phones[0]]));
        Assert.AreEqual((bool)rep["superset"]!, Recipients.Replaces([phones[0]], to));
        Assert.AreEqual((bool)rep["other phone"]!, Recipients.Replaces([phones[0]], [phones[1]]));

        // The previous version's DELETE (network measurement, 2026-12-06): skipped only when it is known gone - past
        // the expiry its upload gave; unknown (none noted, unreadable) or not yet past: deleted.
        var now = DateTimeOffset.Parse("2026-12-06T12:00:00Z");
        Assert.IsFalse(Recipients.PreviousMayRemain("2026-12-06T11:59:59Z", now), "expired: the relay deleted it");
        Assert.IsTrue(Recipients.PreviousMayRemain("2026-12-13T12:00:00Z", now), "not yet expired");
        Assert.IsTrue(Recipients.PreviousMayRemain(null, now), "not known (a state from before)");
        Assert.IsTrue(Recipients.PreviousMayRemain("soon", now), "unreadable");

        // Refused: a bad id, more than 8.
        Assert.ThrowsException<ProtocolRejectedException>(() => Recipients.ParseHeader("abc," + to[0]));
        Assert.ThrowsException<ProtocolRejectedException>(() => Recipients.Normalize(Enumerable.Range(0, 9).Select(i => Ids.ToText(SHA256.HashData([(byte)i])[..16]))));
    }

    [TestMethod]
    public void BatchAckShapes()
    {
        var b = V["batch_ack"]!;
        var ids = b["ids"]!.AsArray().Select(S).ToList();
        Assert.AreEqual(S(b["request"]!["body"]), BatchAck.Body(ids));
        Assert.AreEqual($"/v1/inboxes/{InboxText}/acks", S(b["request"]!["path"]));
        var results = BatchAck.Results(CanonicalJson.ParseObject(Encoding.UTF8.GetBytes(S(b["answer_text"]))));
        CollectionAssert.AreEqual(new[] { (ids[0], true), (ids[1], false) }, results.ToArray());
        Assert.ThrowsException<ProtocolRejectedException>(() => BatchAck.Body([]));
        Assert.ThrowsException<ProtocolRejectedException>(() => BatchAck.Body(Enumerable.Range(0, 101).Select(i => Ids.ToText(SHA256.HashData([(byte)i])[..16]))));
    }

    [TestMethod]
    public void Base45Rfc9285()
    {
        foreach (var (text, encoded) in V["base45"]!.AsObject())
        {
            Assert.AreEqual(S(encoded), Base45.Encode(Encoding.UTF8.GetBytes(text)), text);
            Assert.AreEqual(text, Encoding.UTF8.GetString(Base45.Decode(S(encoded))));
        }
        Assert.ThrowsException<ProtocolRejectedException>(() => Base45.Decode("GGW"), "a group over 65535");
        Assert.ThrowsException<ProtocolRejectedException>(() => Base45.Decode(":::"));
        Assert.ThrowsException<ProtocolRejectedException>(() => Base45.Decode("ZZ"), "a pair over 255");
        Assert.ThrowsException<ProtocolRejectedException>(() => Base45.Decode("A"), "a lone character");
        Assert.ThrowsException<ProtocolRejectedException>(() => Base45.Decode("bb8"), "lower case is the reader's to upper");
        var random = new Random(7);
        for (var n = 0; n < 64; n++)
        {
            var data = new byte[n];
            random.NextBytes(data);
            var e = Base45.Encode(data);
            CollectionAssert.AreEqual(data, Base45.Decode(e));
            if (e.Length > 0) Assert.AreNotEqual(' ', e[^1], "never ends in a space");
        }
    }

    [TestMethod]
    public void CompactOwnStorageQr()
    {
        var q = V["qr_own_compact"]!;
        string pass = S(q["passphrase_text"]);
        byte[] salt = Hex(q["salt_hex"]), nonce = Hex(q["nonce_hex"]);
        int m = (int)q["m"]!, t = (int)q["t"]!, p = (int)q["p"]!;
        CollectionAssert.AreEqual(Hex(q["argon2id_key_hex"]), PairingQr.LockKey(pass, salt, m, t, p));
        foreach (var kind in new[] { "webdav", "s3" })
        {
            var payload = (JsonObject)q[kind]!["payload"]!.DeepClone();
            Assert.AreEqual(S(q[kind]!["inner_hex"]), Convert.ToHexStringLower(OwnCompactQr.Inner(payload)!), kind);
            var text = S(q[kind]!["text"]);
            Assert.AreEqual(text, OwnCompactQr.Encode(payload, pass, salt, nonce, m, t, p), kind);
            Assert.IsTrue(text.All(c => Base45.Alphabet.Contains(c)), "only QR alphanumeric characters");
            Assert.IsTrue(JsonNode.DeepEquals(payload, OwnCompactQr.Decode(text, pass)), kind);
            Assert.IsTrue(JsonNode.DeepEquals(payload, PairingQr.Decode(text.ToLowerInvariant(), pass)), "read in any case, as any pairing code");
            Assert.IsTrue(PairingQr.IsLocked(text));
            Assert.AreEqual(kind == "webdav" ? Typedown.Storage.StorageKind.WebDav : Typedown.Storage.StorageKind.S3, OwnStorageQr.Connection(OwnCompactQr.Decode(text, pass)).Kind);
        }
        var extra = q["extra"]!;
        var withExtra = (JsonObject)extra["payload"]!.DeepClone();
        Assert.AreEqual(S(extra["inner_hex"]), Convert.ToHexStringLower(OwnCompactQr.Inner(withExtra)!));
        Assert.IsTrue(JsonNode.DeepEquals(withExtra, OwnCompactQr.ReadInner(Hex(extra["inner_hex"]))), "tag 15 carries the other fields");

        // Refused: wrong passphrase, none, cut short, an unknown format (update the app), Argon2id out of bounds, a repeated
        // tag; an unknown tag skipped. A relay payload or a value over 255 bytes stays in the JSON form.
        var webdav = S(q["webdav"]!["text"]);
        var blob = Base45.Decode(webdav[OwnCompactQr.Prefix.Length..]);
        string With(Action<byte[]> change) { var b = (byte[])blob.Clone(); change(b); return OwnCompactQr.Prefix + Base45.Encode(b); }
        Assert.ThrowsException<ProtocolRejectedException>(() => OwnCompactQr.Decode(webdav, "wrong horse"));
        Assert.ThrowsException<ProtocolRejectedException>(() => OwnCompactQr.Decode(webdav, null));
        Assert.ThrowsException<ProtocolRejectedException>(() => OwnCompactQr.Decode(OwnCompactQr.Prefix + Base45.Encode(blob[..80]), pass));
        var update = Assert.ThrowsException<ProtocolRejectedException>(() => OwnCompactQr.Decode(With(b => b[0] = 2), pass));
        StringAssert.Contains(update.Message, "update the app");
        Assert.ThrowsException<ProtocolRejectedException>(() => OwnCompactQr.Decode(With(b => b[1] = 11), pass));
        Assert.ThrowsException<ProtocolRejectedException>(() => OwnCompactQr.Decode(With(b => { b[3] = 0x10; }), pass));
        var inner = Hex(q["webdav"]!["inner_hex"]);
        Assert.ThrowsException<ProtocolRejectedException>(() => OwnCompactQr.ReadInner([.. inner, 1, 1, (byte)'x']));
        var unknown = OwnCompactQr.ReadInner([.. inner, 9, 2, (byte)'h', (byte)'i']);
        Assert.IsTrue(JsonNode.DeepEquals(q["webdav"]!["payload"], unknown), "an unknown tag is skipped");
        Assert.IsNull(OwnCompactQr.Inner((JsonObject)V["qr"]!["relay_payload"]!.DeepClone()));
        var long1 = (JsonObject)q["webdav"]!["payload"]!.DeepClone();
        long1["pass"] = new string('x', 256);
        Assert.IsNull(OwnCompactQr.Inner(long1));
        Assert.ThrowsException<ProtocolRejectedException>(() => PairingQr.Decode("TLP2:X:ABC"), "a TLP2 letter not known: update the app");
    }

    [TestMethod]
    public void RelayFeatures()
    {
        var answer = CanonicalJson.ParseObject("{\"features\":[\"acks\",\"records\",\"to\",\"later\"],\"limits\":{}}"u8);
        var f = Features.Of(answer);
        Assert.IsTrue(f.Contains(Features.To) && f.Contains(Features.Records) && f.Contains(Features.Acks));
        Assert.AreEqual(0, Features.Of(CanonicalJson.ParseObject("{\"limits\":{}}"u8)).Count, "an older relay: none");
        Assert.AreEqual(0, Features.Of(CanonicalJson.ParseObject("{\"features\":\"to\"}"u8)).Count, "not a list: none");
    }
}
