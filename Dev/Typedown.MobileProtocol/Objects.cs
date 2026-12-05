using System.Security.Cryptography;
using System.Text.Json.Nodes;

namespace Typedown.MobileProtocol;

public enum ObjectType : byte { Package = 1, Command = 2, Device = 3, KeyUpdate = 4 }

public sealed record OpenedObject(ObjectType Type, byte[] ObjectId, byte[] KeyId, byte[] Plaintext);

/// <summary>The encrypted objects of an inbox (protocol §4.1): a 54-byte header bound as associated data, a salt and a
/// nonce, then AES-256-GCM under a subkey made for this object alone.</summary>
public static class ObjectCodec
{
    public const byte FormatVersion = 1;
    public const int HeaderLength = 54, PrefixLength = 82, TagLength = 16;
    static readonly byte[] Magic = "TLM1"u8.ToArray();

    public static byte[] Subkey(byte[] contentKey, byte[] salt, ObjectType type) =>
        HKDF.DeriveKey(HashAlgorithmName.SHA256, contentKey, 32, salt, Bytes.Concat("typeleaf-mobile/1 object"u8.ToArray(), [(byte)type]));

    public static byte[] Seal(ObjectType type, byte[] inbox, byte[] objectId, byte[] keyId, byte[] contentKey, byte[] plaintext) =>
        Seal(type, inbox, objectId, keyId, contentKey, RandomNumberGenerator.GetBytes(16), RandomNumberGenerator.GetBytes(12), plaintext);

    /// <summary>With the salt and nonce given: for the test vectors. Everywhere else use the overload that draws them.</summary>
    public static byte[] Seal(ObjectType type, byte[] inbox, byte[] objectId, byte[] keyId, byte[] contentKey, byte[] salt, byte[] nonce, byte[] plaintext)
    {
        if (inbox.Length != 16 || objectId.Length != 16 || keyId.Length != 16 || contentKey.Length != 32 || salt.Length != 16 || nonce.Length != 12)
            throw new ArgumentException("ids 16 bytes, key 32, salt 16, nonce 12");
        var blob = new byte[PrefixLength + plaintext.Length + TagLength];
        Magic.CopyTo(blob, 0);
        blob[4] = FormatVersion;
        blob[5] = (byte)type;
        inbox.CopyTo(blob, 6);
        objectId.CopyTo(blob, 22);
        keyId.CopyTo(blob, 38);
        salt.CopyTo(blob, 54);
        nonce.CopyTo(blob, 70);
        using var gcm = new AesGcm(Subkey(contentKey, salt, type), TagLength);
        gcm.Encrypt(nonce, plaintext, blob.AsSpan(PrefixLength, plaintext.Length), blob.AsSpan(PrefixLength + plaintext.Length), blob.AsSpan(0, HeaderLength));
        return blob;
    }

    /// <param name="keyFor">The content key of a key id, or null when this device has not got it.</param>
    public static OpenedObject Open(byte[] blob, Func<byte[], byte[]?> keyFor, byte[] expectInbox, byte[]? expectId = null)
    {
        if (blob.Length < PrefixLength + TagLength || !blob.AsSpan(0, 4).SequenceEqual(Magic)) throw new ProtocolRejectedException("not an object");
        if (blob[4] != FormatVersion) throw new ProtocolRejectedException($"format version {blob[4]}: update the app");
        if (!Enum.IsDefined(typeof(ObjectType), blob[5])) throw new ProtocolRejectedException($"unknown type {blob[5]}");
        var type = (ObjectType)blob[5];
        var inbox = blob[6..22];
        var objectId = blob[22..38];
        var keyId = blob[38..54];
        if (!inbox.AsSpan().SequenceEqual(expectInbox) || (expectId != null && !objectId.AsSpan().SequenceEqual(expectId)))
            throw new ProtocolRejectedException("object belongs elsewhere");
        var key = keyFor(keyId) ?? throw new ProtocolRejectedException("no such key");
        var plaintext = new byte[blob.Length - PrefixLength - TagLength];
        try
        {
            using var gcm = new AesGcm(Subkey(key, blob[54..70], type), TagLength);
            gcm.Decrypt(blob.AsSpan(70, 12), blob.AsSpan(PrefixLength, plaintext.Length), blob.AsSpan(blob.Length - TagLength), plaintext, blob.AsSpan(0, HeaderLength));
        }
        catch (CryptographicException)
        {
            throw new ProtocolRejectedException("authentication failed");
        }
        return new OpenedObject(type, objectId, keyId, plaintext);
    }
}

/// <summary>The completion marker written after an object (protocol §4.2).</summary>
public static class ReadyMarker
{
    /// <param name="to">The recipients (protocol §4.6, the second revision): the phones it is for, written sorted and
    /// without repeats; none - every phone, and the marker byte for byte the first revision's.</param>
    public static byte[] Create(byte[] objectId, byte[] blob, string created, string expires, IEnumerable<string>? to = null)
    {
        var marker = new JsonObject
        {
            ["v"] = 1,
            ["id"] = Ids.ToText(objectId),
            ["size"] = blob.Length,
            ["sha256"] = Convert.ToHexStringLower(SHA256.HashData(blob)),
            ["created"] = created,
            ["expires"] = expires,
        };
        if (Recipients.Normalize(to) is { Count: > 0 } list) marker["to"] = new JsonArray(list.Select(d => (JsonNode)d).ToArray());
        return CanonicalJson.Serialize(marker);
    }

    /// <summary>The marker matches the downloaded object: same id, size and SHA-256 (protocol §4.4, 1).</summary>
    public static void Check(byte[] marker, byte[] objectId, byte[] blob)
    {
        var m = CanonicalJson.ParseObject(marker);
        if (!(m["v"] is JsonValue v && v.TryGetValue<int>(out var version)) || version != 1) throw new ProtocolRejectedException("marker version: update the app");
        static string? Text(JsonNode? n) => n is JsonValue x && x.TryGetValue<string>(out var t) ? t : null;
        if (Text(m["id"]) != Ids.ToText(objectId) || !(m["size"] is JsonValue sv && sv.TryGetValue<long>(out var size) && size == blob.Length)
            || Text(m["sha256"]) != Convert.ToHexStringLower(SHA256.HashData(blob)))
            throw new ProtocolRejectedException("object does not match its marker");
    }
}
