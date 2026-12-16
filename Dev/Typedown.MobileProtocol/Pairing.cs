using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using Org.BouncyCastle.Asn1.X9;
using Org.BouncyCastle.Crypto.Generators;
using Org.BouncyCastle.Crypto.Parameters;
using Org.BouncyCastle.Math;
using ECPoint = Org.BouncyCastle.Math.EC.ECPoint;
using Org.BouncyCastle.Utilities;

namespace Typedown.MobileProtocol;

/// <summary>The pairing QR code: <c>typeleaf-pair:1:</c> and base64url JSON, optionally locked by a passphrase
/// through Argon2id (protocol §7).</summary>
public static class PairingQr
{
    public const string Prefix = "typeleaf-pair:1:";
    static readonly byte[] LockAad = "typeleaf-pair:1:lock"u8.ToArray();

    public static string Encode(JsonObject payload) => Prefix + Base64Url.EncodeToString(CanonicalJson.Serialize(payload));

    /// <summary>
    /// The compact relay code (protocol §7.1, 2026-12-03): <c>TLP2:R:</c>, then the inbox id, the key id, the content key
    /// (as two 26-letter halves), the registration code and the PC's name, separated by colons - all upper case, so the
    /// QR code takes its alphanumeric mode (5.5 bits a character, not 8): 41x41 or 45x45 modules where the JSON one was
    /// 69x69, readable by a poorer camera. Only for the default relay (R), whose address is implied; null otherwise (a
    /// relay of a build's own, own storage, a locked code), and the JSON form is used.
    /// </summary>
    public const string CompactPrefix = "TLP2:R:";

    /// <summary>What the PC's name may keep in the compact code (QR alphanumeric, ':' left out as the separator).</summary>
    static string CompactName(string? name)
    {
        var upper = (name ?? "").ToUpperInvariant();
        var kept = new string(upper.Where(c => c is (>= 'A' and <= 'Z') or (>= '0' and <= '9') or ' ' or '$' or '%' or '*' or '+' or '-' or '.' or '/').ToArray());
        kept = System.Text.RegularExpressions.Regex.Replace(kept, " {2,}", " ").Trim();
        return kept.Length > 40 ? kept[..40] : kept;
    }

    public static string? EncodeCompact(JsonObject payload, string defaultRelay)
    {
        try
        {
            if ((string?)payload["t"] != "relay" || (string?)payload["url"] != defaultRelay) return null;
            string inbox = (string)payload["inbox"]!, kid = (string)payload["kid"]!, code = (string)payload["code"]!;
            Ids.FromText(inbox); Ids.FromText(kid); Ids.FromText(code);
            var key = Base64Url.DecodeFromChars((string)payload["key"]!);
            if (key.Length != 32) return null;
            var keyText = Ids.ToText(key.AsSpan(0, 16)) + Ids.ToText(key.AsSpan(16, 16));
            return (CompactPrefix + string.Join(':', inbox, kid, keyText, code)).ToUpperInvariant() + ":" + CompactName((string?)payload["name"]);
        }
        catch (Exception) { return null; }
    }

    /// <summary>The compact code read back as the payload the JSON form carries (the phone does the same).</summary>
    public static JsonObject DecodeCompact(string text, string defaultRelay)
    {
        if (!text.StartsWith(CompactPrefix, StringComparison.OrdinalIgnoreCase)) throw new ProtocolRejectedException("not a pairing code");
        var parts = text[CompactPrefix.Length..].Split(':', 5);
        if (parts.Length != 5 || parts[2].Length != 52) throw new ProtocolRejectedException("not a pairing code");
        string inbox = parts[0].ToLowerInvariant(), kid = parts[1].ToLowerInvariant(), code = parts[3].ToLowerInvariant(), keyText = parts[2].ToLowerInvariant();
        Ids.FromText(inbox); Ids.FromText(kid); Ids.FromText(code);
        var key = Ids.FromText(keyText[..26]).Concat(Ids.FromText(keyText[26..])).ToArray();
        return new JsonObject
        {
            ["v"] = 1, ["t"] = "relay", ["name"] = parts[4].ToUpperInvariant(), ["url"] = defaultRelay, ["code"] = code,
            ["inbox"] = inbox, ["kid"] = kid, ["key"] = Base64Url.EncodeToString(key),
        };
    }

    public static string EncodeLocked(JsonObject payload, string passphrase, int memoryKiB = 65536, int iterations = 3, int parallelism = 1) =>
        EncodeLocked(payload, passphrase, RandomNumberGenerator.GetBytes(16), RandomNumberGenerator.GetBytes(12), memoryKiB, iterations, parallelism);

    /// <summary>With the salt and nonce given: for the test vectors.</summary>
    public static string EncodeLocked(JsonObject payload, string passphrase, byte[] salt, byte[] nonce, int memoryKiB, int iterations, int parallelism)
    {
        var inner = CanonicalJson.Serialize(payload);
        var ct = new byte[inner.Length + 16];
        using (var gcm = new AesGcm(LockKey(passphrase, salt, memoryKiB, iterations, parallelism), 16))
            gcm.Encrypt(nonce, inner, ct.AsSpan(0, inner.Length), ct.AsSpan(inner.Length), LockAad);
        var outer = new JsonObject
        {
            ["lock"] = new JsonObject
            {
                ["kdf"] = "argon2id", ["m"] = memoryKiB, ["t"] = iterations, ["p"] = parallelism,
                ["salt"] = Base64Url.EncodeToString(salt), ["nonce"] = Base64Url.EncodeToString(nonce), ["ct"] = Base64Url.EncodeToString(ct),
            },
        };
        return Prefix + Base64Url.EncodeToString(CanonicalJson.Serialize(outer));
    }

    public static bool IsLocked(string text) => OwnCompactQr.IsCompact(text) || Outer(text).ContainsKey("lock");

    /// <summary>Any form of the pairing code read as its payload: the JSON form (locked or not), the compact relay code
    /// (TLP2:R:) and the compact own-storage one (TLP2:L:, always locked, protocol §7.2).</summary>
    public static JsonObject Decode(string text, string? passphrase = null)
    {
        if (OwnCompactQr.IsCompact(text)) return OwnCompactQr.Decode(text, passphrase);
        var obj = Outer(text);
        if (obj["lock"] is not JsonObject lockObj) return obj;
        if ((string?)lockObj["kdf"] != "argon2id") throw new ProtocolRejectedException("unknown lock");
        if (passphrase == null) throw new ProtocolRejectedException("passphrase needed");
        var key = LockKey(passphrase, Base64Url.DecodeFromChars((string)lockObj["salt"]!), (int)lockObj["m"]!, (int)lockObj["t"]!, (int)lockObj["p"]!);
        var ct = Base64Url.DecodeFromChars((string)lockObj["ct"]!);
        var inner = new byte[ct.Length - 16];
        try
        {
            using var gcm = new AesGcm(key, 16);
            gcm.Decrypt(Base64Url.DecodeFromChars((string)lockObj["nonce"]!), ct.AsSpan(0, inner.Length), ct.AsSpan(inner.Length), inner, LockAad);
        }
        catch (CryptographicException)
        {
            throw new ProtocolRejectedException("wrong passphrase");
        }
        return CanonicalJson.ParseObject(inner);
    }

    public static byte[] LockKey(string passphrase, byte[] salt, int memoryKiB, int iterations, int parallelism)
    {
        var parameters = new Argon2Parameters.Builder(Argon2Parameters.Argon2id).WithVersion(Argon2Parameters.Version13)
            .WithSalt(salt).WithMemoryAsKB(memoryKiB).WithIterations(iterations).WithParallelism(parallelism).Build();
        var generator = new Argon2BytesGenerator();
        generator.Init(parameters);
        var key = new byte[32];
        generator.GenerateBytes(Encoding.UTF8.GetBytes(passphrase.Normalize(NormalizationForm.FormC)), key);
        return key;
    }

    static JsonObject Outer(string text)
    {
        if (text.StartsWith(CompactPrefix, StringComparison.OrdinalIgnoreCase)) return DecodeCompact(text, RelayClient.DefaultUri.ToString());
        // TLP2: with a letter this version does not know.
        if (text.StartsWith("TLP2:", StringComparison.OrdinalIgnoreCase)) throw new ProtocolRejectedException("pairing code version: update the app");
        if (!text.StartsWith("typeleaf-pair:", StringComparison.Ordinal)) throw new ProtocolRejectedException("not a pairing code");
        if (!text.StartsWith(Prefix, StringComparison.Ordinal)) throw new ProtocolRejectedException("pairing code version: update the app");
        return CanonicalJson.ParseObject(Base64Url.DecodeFromChars(text.AsSpan(Prefix.Length)));
    }
}

/// <summary>The 8-letter pairing code (protocol §8.1): 3 letters name the mailbox slot, 5 are the secret.</summary>
public static class PairingCode
{
    public const string Alphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ";

    public static string New()
    {
        var chars = new char[8];
        for (var i = 0; i < 8; i++) chars[i] = Alphabet[RandomNumberGenerator.GetInt32(Alphabet.Length)];
        return new string(chars);
    }

    public static string Display(string code) => code[..4] + "-" + code[4..];

    public static (string Slot, string Secret) Parse(string typed)
    {
        var code = new string(typed.ToUpperInvariant().Where(c => c != '-' && c != ' ').ToArray());
        if (code.Length != 8 || code.Any(c => !Alphabet.Contains(c))) throw new ProtocolRejectedException("a pairing code is 8 letters");
        return (code[..3], code[3..]);
    }

    public static BigInteger W(string slot, string secret)
    {
        var digest = SHA512.HashData(Bytes.Utf8("typeleaf-mobile/1 pairing w|" + slot + "|" + secret));
        return new BigInteger(1, digest, 0, 40).Mod(Spake2.Order);
    }

    public static byte[] Aad(string slot) => Bytes.Utf8("typeleaf-mobile/1 pairing " + slot);
}

public sealed record Spake2Keys(byte[] Ke, byte[] Ka, byte[] KcA, byte[] KcB, byte[] Transcript, byte[] ConfirmationA, byte[] ConfirmationB);

/// <summary>SPAKE2 over P-256 (RFC 9382, SPAKE2-P256-SHA256-HKDF-HMAC). The phone is A and goes first with M; the PC is
/// B with N (protocol §8.2). One instance per handshake.</summary>
public sealed class Spake2
{
    public enum Role { A, B }

    static readonly X9ECParameters Curve = ECNamedCurveTable.GetByName("secp256r1");
    public static readonly BigInteger Order = Curve.N;
    static readonly ECPoint M = Curve.Curve.DecodePoint(Convert.FromHexString("02886e2f97ace46e55ba9dd7242579f2993b64e16ef3dcab95afd497333d8fa12f"));
    static readonly ECPoint N = Curve.Curve.DecodePoint(Convert.FromHexString("03d8bbd6c639c62937b04d997f38c3770719c629d7014d49a24b4f98baa1292b49"));
    public static readonly byte[] PhoneId = "typeleaf-phone"u8.ToArray(), PcId = "typeleaf-pc"u8.ToArray();

    readonly Role role;
    readonly BigInteger w, scalar;
    readonly byte[] idA, idB, aad;

    /// <summary>This side's message: pA for A, pB for B (65 bytes, uncompressed).</summary>
    public byte[] Message { get; }

    public Spake2(Role role, BigInteger w, byte[] idA, byte[] idB, byte[] aad) : this(role, w, idA, idB, aad, RandomScalar()) { }

    /// <summary>With the scalar given: for the test vectors.</summary>
    public Spake2(Role role, BigInteger w, byte[] idA, byte[] idB, byte[] aad, BigInteger scalar)
    {
        (this.role, this.w, this.scalar, this.idA, this.idB, this.aad) = (role, w, scalar, idA, idB, aad);
        Message = (role == Role.A ? M : N).Multiply(w).Add(Curve.G.Multiply(scalar)).Normalize().GetEncoded(false);
    }

    public Spake2Keys Finish(byte[] peerMessage)
    {
        ECPoint peer;
        try { peer = Curve.Curve.DecodePoint(peerMessage); } catch (ArgumentException) { throw new ProtocolRejectedException("bad point"); }
        if (peerMessage.Length != 65 || peer.IsInfinity || !peer.IsValid()) throw new ProtocolRejectedException("bad point");
        var k = peer.Subtract((role == Role.A ? N : M).Multiply(w)).Multiply(scalar).Normalize();
        if (k.IsInfinity) throw new ProtocolRejectedException("bad point");
        var (pA, pB) = role == Role.A ? (Message, peerMessage) : (peerMessage, Message);
        var tt = Bytes.Concat(Bytes.LengthPrefixed(idA), Bytes.LengthPrefixed(idB), Bytes.LengthPrefixed(pA), Bytes.LengthPrefixed(pB),
            Bytes.LengthPrefixed(k.GetEncoded(false)), Bytes.LengthPrefixed(BigIntegers.AsUnsignedByteArray(32, w)));
        var h = SHA256.HashData(tt);
        var kc = HKDF.DeriveKey(HashAlgorithmName.SHA256, h[16..], 32, [], Bytes.Concat("ConfirmationKeys"u8.ToArray(), aad));
        return new Spake2Keys(h[..16], h[16..], kc[..16], kc[16..], tt, HMACSHA256.HashData(kc[..16], tt), HMACSHA256.HashData(kc[16..], tt));
    }

    /// <summary>The peer's confirmation, compared in constant time. False means a wrong code or someone in the middle:
    /// the code is spent (protocol §8.3).</summary>
    public bool CheckPeer(Spake2Keys keys, byte[] confirmation) =>
        CryptographicOperations.FixedTimeEquals(role == Role.A ? keys.ConfirmationB : keys.ConfirmationA, confirmation);

    public byte[] MyConfirmation(Spake2Keys keys) => role == Role.A ? keys.ConfirmationA : keys.ConfirmationB;

    static BigInteger RandomScalar()
    {
        while (true)
        {
            var k = new BigInteger(1, RandomNumberGenerator.GetBytes(40)).Mod(Order);
            if (k.SignValue != 0) return k;
        }
    }
}

/// <summary>The inbox key handed over at the end of the handshake (protocol §8.3, step 5).</summary>
public static class KeyBundle
{
    static byte[] Key(byte[] ke) => HKDF.DeriveKey(HashAlgorithmName.SHA256, ke, 32, [], "typeleaf-mobile/1 pairing bundle"u8.ToArray());
    static byte[] Aad(string slot) => Bytes.Utf8("typeleaf-mobile/1 pairing bundle " + slot);

    public static byte[] Seal(byte[] ke, string slot, JsonObject payload) => Seal(ke, slot, RandomNumberGenerator.GetBytes(12), payload);

    public static byte[] Seal(byte[] ke, string slot, byte[] nonce, JsonObject payload)
    {
        var plain = CanonicalJson.Serialize(payload);
        var blob = new byte[12 + plain.Length + 16];
        nonce.CopyTo(blob, 0);
        using var gcm = new AesGcm(Key(ke), 16);
        gcm.Encrypt(nonce, plain, blob.AsSpan(12, plain.Length), blob.AsSpan(12 + plain.Length), Aad(slot));
        return blob;
    }

    public static JsonObject Open(byte[] ke, string slot, byte[] blob)
    {
        if (blob.Length < 12 + 16) throw new ProtocolRejectedException("bundle too short");
        var plain = new byte[blob.Length - 28];
        try
        {
            using var gcm = new AesGcm(Key(ke), 16);
            gcm.Decrypt(blob.AsSpan(0, 12), blob.AsSpan(12, plain.Length), blob.AsSpan(blob.Length - 16), plain, Aad(slot));
        }
        catch (CryptographicException)
        {
            throw new ProtocolRejectedException("bundle authentication failed");
        }
        return CanonicalJson.ParseObject(plain);
    }
}
