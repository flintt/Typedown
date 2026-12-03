using System.Buffers.Text;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Org.BouncyCastle.Math;
using Typedown.MobileProtocol;

namespace Typedown.MobileProtocolTests;

/// <summary>Every vector of docs/mobile-protocol-vectors.json reproduced: what the C# side writes must come out byte for
/// byte as the reference does, and what it reads must refuse anything altered.</summary>
[TestClass]
public class VectorTests
{
    static readonly JsonObject V = (JsonObject)JsonNode.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "mobile-protocol-vectors.json")))!;
    static byte[] Hex(JsonNode? n) => Convert.FromHexString((string)n!);
    static byte[] B64(JsonNode? n) => Base64Url.DecodeFromChars((string)n!);
    static byte[] Inbox => Hex(V["ids"]!["inbox_hex"]);
    static byte[] KeyId => Hex(V["ids"]!["key_id_hex"]);
    static byte[] ContentKey => Hex(V["ids"]!["content_key_hex"]);
    static byte[]? KeyFor(byte[] id) => id.AsSpan().SequenceEqual(KeyId) ? ContentKey : null;

    [TestMethod]
    public void Ids()
    {
        Assert.AreEqual((string)V["ids"]!["inbox_text"]!, Typedown.MobileProtocol.Ids.ToText(Inbox));
        CollectionAssert.AreEqual(Inbox, Typedown.MobileProtocol.Ids.FromText((string)V["ids"]!["inbox_text"]!));
        Assert.ThrowsException<ProtocolRejectedException>(() => Typedown.MobileProtocol.Ids.FromText(((string)V["ids"]!["inbox_text"]!).ToUpperInvariant()));
    }

    [TestMethod]
    public void PackageSealsAndOpens()
    {
        var p = V["package"]!;
        var objectId = Typedown.MobileProtocol.Ids.FromText((string)p["object_id_text"]!);
        CollectionAssert.AreEqual(Hex(p["subkey_hex"]), ObjectCodec.Subkey(ContentKey, Hex(p["salt_hex"]), ObjectType.Package));
        var zip = B64(p["plaintext_zip_b64u"]);
        var sealedBlob = ObjectCodec.Seal(ObjectType.Package, Inbox, objectId, KeyId, ContentKey, Hex(p["salt_hex"]), Hex(p["nonce_hex"]), zip);
        CollectionAssert.AreEqual(B64(p["object_b64u"]), sealedBlob);

        var opened = ObjectCodec.Open(sealedBlob, KeyFor, Inbox, objectId);
        Assert.AreEqual(ObjectType.Package, opened.Type);
        var contents = PackageReader.Read(opened.Plaintext);
        Assert.IsTrue(JsonNode.DeepEquals(p["meta"], contents.Meta));
        StringAssert.StartsWith(Encoding.UTF8.GetString(contents.Files["content.html"]), "<h1 id=\"h-1\">");

        var marker = ReadyMarker.Create(objectId, sealedBlob, "2026-12-01T08:00:00Z", "2026-12-04T08:00:00Z");
        Assert.AreEqual((string)p["ready_marker_text"]!, Encoding.UTF8.GetString(marker));
        ReadyMarker.Check(marker, objectId, sealedBlob);
    }

    [TestMethod]
    public void AlteredObjectsAreRefused()
    {
        var blob = B64(V["package"]!["object_b64u"]);
        byte[] With(Action<byte[]> change) { var b = (byte[])blob.Clone(); change(b); return b; }
        foreach (var bad in new[] {
            With(b => b[^1] ^= 1),                              // a ciphertext bit
            With(b => Array.Clear(b, 22, 16)),                  // another object id
            With(b => b[5] = 2),                                // another type
            With(b => b[40] ^= 1),                              // another key id
        })
            Assert.ThrowsException<ProtocolRejectedException>(() => ObjectCodec.Open(bad, KeyFor, Inbox));
        Assert.ThrowsException<ProtocolRejectedException>(() => ObjectCodec.Open(blob, KeyFor, new byte[16]));
        Assert.ThrowsException<ProtocolRejectedException>(() => ObjectCodec.Open(With(b => b[4] = 2), KeyFor, Inbox));
        Assert.ThrowsException<ProtocolRejectedException>(() => ReadyMarker.Check(
            Encoding.UTF8.GetBytes((string)V["package"]!["ready_marker_text"]!), new byte[16], blob));
    }

    [DataTestMethod]
    [DataRow("command_recall", ObjectType.Command)]
    [DataRow("device", ObjectType.Device)]
    [DataRow("key_update", ObjectType.KeyUpdate)]
    public void OtherObjects(string name, ObjectType type)
    {
        var o = V[name]!;
        var objectId = Typedown.MobileProtocol.Ids.FromText((string)o["object_id_text"]!);
        var blob = B64(o["object_b64u"]);
        var opened = ObjectCodec.Open(blob, KeyFor, Inbox, objectId);
        Assert.AreEqual(type, opened.Type);
        Assert.IsTrue(JsonNode.DeepEquals(o["body"], JsonNode.Parse(opened.Plaintext)));
        var body = CanonicalJson.Serialize(o["body"]!.DeepClone());
        CollectionAssert.AreEqual(blob, ObjectCodec.Seal(type, Inbox, objectId, KeyId, ContentKey, Hex(o["salt_hex"]), Hex(o["nonce_hex"]), body));
    }

    [TestMethod]
    public void QrCodes()
    {
        var q = V["qr"]!;
        foreach (var kind in new[] { "webdav", "relay" })
        {
            var payload = (JsonObject)q[kind + "_payload"]!.DeepClone();
            Assert.AreEqual((string)q[kind + "_text"]!, PairingQr.Encode(payload));
            Assert.IsTrue(JsonNode.DeepEquals(payload, PairingQr.Decode((string)q[kind + "_text"]!)));
        }
        var locked = q["locked"]!;
        var text = (string)locked["text"]!;
        Assert.IsTrue(PairingQr.IsLocked(text));
        Assert.IsTrue(JsonNode.DeepEquals(locked["payload"], PairingQr.Decode(text, (string)locked["passphrase_text"]!)));
        Assert.ThrowsException<ProtocolRejectedException>(() => PairingQr.Decode(text, "wrong horse"));
        Assert.ThrowsException<ProtocolRejectedException>(() => PairingQr.Decode(text));
        Assert.ThrowsException<ProtocolRejectedException>(() => PairingQr.Decode("typeleaf-pair:2:e30"));

        // The compact relay code (§7.1): the default relay only, all in the QR code's alphanumeric characters.
        var compact = (string)q["relay_compact_text"]!;
        var relay = (JsonObject)q["relay_payload"]!.DeepClone();
        relay["name"] = "DESKTOP-A5J02C2 (Typedown)";
        Assert.AreEqual(compact, PairingQr.EncodeCompact(relay, "https://send.typeleaf.uk/"));
        Assert.IsTrue(JsonNode.DeepEquals(q["relay_compact_payload"], PairingQr.Decode(compact)));
        Assert.IsTrue(JsonNode.DeepEquals(q["relay_compact_payload"], PairingQr.Decode(compact.ToLowerInvariant())), "read in any case");
        Assert.IsTrue(compact.All(c => "0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZ $%*+-./:".Contains(c)), "only QR alphanumeric characters: " + compact);
        Assert.IsNull(PairingQr.EncodeCompact((JsonObject)q["webdav_payload"]!.DeepClone(), "https://send.typeleaf.uk/"), "own storage keeps the JSON form");
        relay["url"] = "https://relay.example/";
        Assert.IsNull(PairingQr.EncodeCompact(relay, "https://send.typeleaf.uk/"), "another relay keeps the JSON form");
    }

    [TestMethod]
    public void QrLockKeyIsArgon2id()
    {
        var locked = V["qr"]!["locked"]!;
        var outer = JsonNode.Parse(Base64Url.DecodeFromChars(((string)locked["text"]!).AsSpan(PairingQr.Prefix.Length)))!["lock"]!;
        var key = PairingQr.LockKey((string)locked["passphrase_text"]!, B64(outer["salt"]), (int)outer["m"]!, (int)outer["t"]!, (int)outer["p"]!);
        CollectionAssert.AreEqual(Hex(locked["argon2id_key_hex"]), key);
    }

    [TestMethod]
    public void PairingCodeAndSpake2()
    {
        var pr = V["pairing"]!;
        var (slot, secret) = PairingCode.Parse((string)pr["typed_text"]!);
        Assert.AreEqual((string)pr["slot_text"]!, slot);
        Assert.AreEqual((string)pr["secret_text"]!, secret);
        Assert.AreEqual((slot, secret), PairingCode.Parse("KQPMTXRD"));
        foreach (var bad in new[] { "KQPM-TXR", "KQPM-TXRO", "KQPM-TXR1" })
            Assert.ThrowsException<ProtocolRejectedException>(() => PairingCode.Parse(bad));

        var w = PairingCode.W(slot, secret);
        Assert.AreEqual((string)pr["w_hex"]!, w.ToString(16).PadLeft(64, '0'));
        var aad = PairingCode.Aad(slot);
        CollectionAssert.AreEqual(Hex(pr["aad_hex"]), aad);

        var phone = new Spake2(Spake2.Role.A, w, Spake2.PhoneId, Spake2.PcId, aad, new BigInteger((string)pr["x_hex"]!, 16));
        var pc = new Spake2(Spake2.Role.B, w, Spake2.PhoneId, Spake2.PcId, aad, new BigInteger((string)pr["y_hex"]!, 16));
        CollectionAssert.AreEqual(Hex(pr["pA_hex"]), phone.Message);
        CollectionAssert.AreEqual(Hex(pr["pB_hex"]), pc.Message);
        var phoneKeys = phone.Finish(pc.Message);
        var pcKeys = pc.Finish(phone.Message);
        foreach (var keys in new[] { phoneKeys, pcKeys })
        {
            CollectionAssert.AreEqual(Hex(pr["TT_hex"]), keys.Transcript);
            CollectionAssert.AreEqual(Hex(pr["Ke_hex"]), keys.Ke);
            CollectionAssert.AreEqual(Hex(pr["Ka_hex"]), keys.Ka);
            CollectionAssert.AreEqual(Hex(pr["KcA_hex"]), keys.KcA);
            CollectionAssert.AreEqual(Hex(pr["KcB_hex"]), keys.KcB);
            CollectionAssert.AreEqual(Hex(pr["cA_hex"]), keys.ConfirmationA);
            CollectionAssert.AreEqual(Hex(pr["cB_hex"]), keys.ConfirmationB);
        }
        Assert.IsTrue(pc.CheckPeer(pcKeys, phone.MyConfirmation(phoneKeys)));
        Assert.IsTrue(phone.CheckPeer(phoneKeys, pc.MyConfirmation(pcKeys)));

        var bundle = Hex(pr["bundle_hex"]);
        CollectionAssert.AreEqual(bundle, KeyBundle.Seal(pcKeys.Ke, slot, bundle[..12], (JsonObject)pr["bundle_payload"]!.DeepClone()));
        Assert.IsTrue(JsonNode.DeepEquals(pr["bundle_payload"], KeyBundle.Open(phoneKeys.Ke, slot, bundle)));
        Assert.ThrowsException<ProtocolRejectedException>(() => KeyBundle.Open(phoneKeys.Ke, "AAA", bundle));
    }

    [TestMethod]
    public void WrongSecretIsCaughtByConfirmation()
    {
        var (slot, secret) = PairingCode.Parse("KQPM-TXRD");
        var aad = PairingCode.Aad(slot);
        var phone = new Spake2(Spake2.Role.A, PairingCode.W(slot, "AAAAA"), Spake2.PhoneId, Spake2.PcId, aad);
        var pc = new Spake2(Spake2.Role.B, PairingCode.W(slot, secret), Spake2.PhoneId, Spake2.PcId, aad);
        var phoneKeys = phone.Finish(pc.Message);
        var pcKeys = pc.Finish(phone.Message);
        Assert.IsFalse(pc.CheckPeer(pcKeys, phone.MyConfirmation(phoneKeys)));
        Assert.ThrowsException<ProtocolRejectedException>(() => pc.Finish(new byte[65]));
    }

    [TestMethod]
    public void Rfc9382AppendixB()
    {
        static BigInteger H(string s) => new(s, 16);
        var a = new Spake2(Spake2.Role.A, H("2ee57912099d31560b3a44b1184b9b4866e904c49d12ac5042c97dca461b1a5f"), "server"u8.ToArray(), "client"u8.ToArray(), [],
            H("43dd0fd7215bdcb482879fca3220c6a968e66d70b1356cac18bb26c84a78d729"));
        var b = new Spake2(Spake2.Role.B, H("2ee57912099d31560b3a44b1184b9b4866e904c49d12ac5042c97dca461b1a5f"), "server"u8.ToArray(), "client"u8.ToArray(), [],
            H("dcb60106f276b02606d8ef0a328c02e4b629f84f89786af5befb0bc75b6e66be"));
        var keys = a.Finish(b.Message);
        Assert.AreEqual("0e0672dc86f8e45565d338b0540abe69", Convert.ToHexStringLower(keys.Ke));
        Assert.AreEqual("00c12546835755c86d8c0db7851ae86f", Convert.ToHexStringLower(keys.KcA));
        Assert.AreEqual("a9fa3406c3b781b93d804485430ca27a", Convert.ToHexStringLower(keys.KcB));
        Assert.AreEqual("58ad4aa88e0b60d5061eb6b5dd93e80d9c4f00d127c65b3b35b1b5281fee38f0", Convert.ToHexStringLower(keys.ConfirmationA));
        Assert.AreEqual("d3e2e547f1ae04f2dbdbf0fc4b79f8ecff2dff314b5d32fe9fcef2fb26dc459b", Convert.ToHexStringLower(keys.ConfirmationB));
    }
}
