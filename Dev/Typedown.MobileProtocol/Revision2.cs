using System.Buffers.Binary;
using System.Buffers.Text;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;

namespace Typedown.MobileProtocol;

// The protocol's second revision (docs/mobile-protocol.md, 2026-12-05; the format version is still 1): device records
// with names and features (§4.5), recipients (§4.6), batch acknowledgement on the relay (§9.1) and the compact own-storage
// QR code TLP2:L: in Base45 (§7.2). New optional fields only: what an old reader ignores.

/// <summary>What of the second revision a relay does (its answers' "features") or a device reads (its record's), §9.1,
/// §4.5: a client uses only what is named.</summary>
public static class Features
{
    public const string Acks = "acks", Records = "records", To = "to";

    /// <summary>The "features" of an answer or a record: the strings in it; none (an old relay, an old device) when absent.
    /// Names this version does not know are kept (and ignored by the caller).</summary>
    public static IReadOnlySet<string> Of(JsonObject? o) =>
        o?["features"] is JsonArray a
            ? a.Select(n => n is JsonValue v && v.TryGetValue<string>(out var s) ? s : null).OfType<string>().ToHashSet(StringComparer.Ordinal)
            : new HashSet<string>(StringComparer.Ordinal);
}

/// <summary>A device's record as read (§4.5): its kind, name, when written and what its reader honours.</summary>
public sealed record DeviceRecordInfo(string Device, string Kind, string Name, string Added, IReadOnlySet<string> Features);

/// <summary>A device's record (type 3; §4.3, §4.5): its name in the ciphertext, the object id its device id.</summary>
public static class DeviceRecord
{
    /// <summary>Characters (code points, not UTF-16 units) of a name, as written and as shown.</summary>
    public const int NameMax = 60;
    /// <summary>Bytes of a sealed record the relay takes.</summary>
    public const int RelayMax = 2048;

    /// <summary>A name as writers keep it: outer white space off, NFC, at most <see cref="NameMax"/> code points.</summary>
    public static string CleanName(string name) => TakeRunes(name.Trim().Normalize(NormalizationForm.FormC), NameMax);

    /// <summary>The plaintext: canonical JSON; "features" sorted, without repeats, only when there are any.</summary>
    public static byte[] Body(string device, string kind, string name, string added, IEnumerable<string>? features = null)
    {
        var o = new JsonObject { ["v"] = 1, ["device"] = device, ["kind"] = kind, ["name"] = CleanName(name), ["added"] = added };
        var list = (features ?? []).Distinct(StringComparer.Ordinal).OrderBy(f => f, StringComparer.Ordinal).ToList();
        if (list.Count > 0) o["features"] = new JsonArray(list.Select(f => (JsonNode)f).ToArray());
        return CanonicalJson.Serialize(o);
    }

    /// <summary>
    /// Opens a device's record: a type 3 object whose id is the device's, naming that device (v 1, kind phone or pc, a
    /// string name). Throws <see cref="ProtocolRejectedException"/> otherwise - another device's record, a command
    /// passed off as a record, anything altered.
    /// </summary>
    public static DeviceRecordInfo Read(byte[] blob, Func<byte[], byte[]?> keyFor, byte[] inbox, string device)
    {
        var opened = ObjectCodec.Open(blob, keyFor, inbox, Ids.FromText(device));
        if (opened.Type != ObjectType.Device) throw new ProtocolRejectedException("not a device record");
        JsonObject o;
        try { o = CanonicalJson.ParseObject(opened.Plaintext); }
        catch (System.Text.Json.JsonException) { throw new ProtocolRejectedException("not a device record"); }
        static string? Text(JsonObject o, string key) => o[key] is JsonValue v && v.TryGetValue<string>(out var s) ? s : null;
        var version = o["v"] is JsonValue vv && vv.TryGetValue<int>(out var n) ? n : -1;
        var kind = Text(o, "kind");
        var name = Text(o, "name");
        if (version != 1 || Text(o, "device") != device || kind is not ("phone" or "pc") || name == null)
            throw new ProtocolRejectedException("not a device record");
        return new DeviceRecordInfo(device, kind, name, Text(o, "added") ?? "", Features.Of(o));
    }

    /// <summary>
    /// What a PC shows for a device: its record's name (control and format characters dropped, <see cref="NameMax"/>
    /// code points), else <paramref name="word"/> ("Phone", "手机" - the user's language) and the first 4 characters of its
    /// id, upper case.
    /// </summary>
    public static string DisplayName(string? name, string device, string word = "Phone")
    {
        var kept = new StringBuilder();
        foreach (var rune in (name ?? "").EnumerateRunes())
            if (Rune.GetUnicodeCategory(rune) is not (UnicodeCategory.Control or UnicodeCategory.Format or UnicodeCategory.Surrogate
                or UnicodeCategory.PrivateUse or UnicodeCategory.OtherNotAssigned))
                kept.Append(rune.ToString());
        var shown = TakeRunes(kept.ToString().Trim(), NameMax);
        return shown.Length > 0 ? shown : $"{word} {device[..Math.Min(4, device.Length)].ToUpperInvariant()}";
    }

    /// <summary>The relay's checks of a record (the header only, never the content): "" or its error code.</summary>
    public static string RelayRefusal(byte[] blob, byte[] inbox, byte[] device)
    {
        if (blob.Length > RelayMax) return "file_too_large";
        if (blob.Length < ObjectCodec.PrefixLength + ObjectCodec.TagLength || !blob.AsSpan(0, 4).SequenceEqual("TLM1"u8) || blob[5] != (byte)ObjectType.Device)
            return "not_an_object";
        if (blob[4] != ObjectCodec.FormatVersion) return "upgrade_required";
        if (!blob.AsSpan(6, 16).SequenceEqual(inbox) || !blob.AsSpan(22, 16).SequenceEqual(device)) return "wrong_header";
        return "";
    }

    internal static string TakeRunes(string text, int n)
    {
        var count = 0;
        var index = 0;
        foreach (var rune in text.EnumerateRunes())
        {
            if (count == n) return text[..index];
            count++;
            index += rune.Utf16SequenceLength;
        }
        return text;
    }
}

/// <summary>
/// Recipients (§4.6): the phones an object is for; none - every phone. Only who sees it (the relay lists it to them
/// alone; on own storage the phones skip what is not theirs), not cryptographic: every device has the same key.
/// </summary>
public static class Recipients
{
    public const int Max = 8;

    /// <summary>As written: canonical ids, no repeats, sorted; more than <see cref="Max"/> refused; none - empty.</summary>
    public static List<string> Normalize(IEnumerable<string>? ids)
    {
        var list = (ids ?? []).Distinct(StringComparer.Ordinal).OrderBy(i => i, StringComparer.Ordinal).ToList();
        foreach (var i in list) Ids.FromText(i);
        if (list.Count > Max) throw new ProtocolRejectedException("too many recipients");
        return list;
    }

    /// <summary>The relay's X-Recipients: the ids joined by ',', or null for every phone.</summary>
    public static string? Header(IEnumerable<string>? to) => Normalize(to) is { Count: > 0 } list ? string.Join(',', list) : null;

    /// <summary>The relay's reading of X-Recipients: absent or empty - every phone; else comma-separated canonical ids.</summary>
    public static List<string> ParseHeader(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return [];
        try { return Normalize(value.Split(',').Select(x => x.Trim())); }
        catch (ProtocolRejectedException) { throw new ProtocolRejectedException("bad_recipients"); }
    }

    /// <summary>A marker's "to": null when it has none; its ids, else the marker is malformed (throws).</summary>
    public static List<string>? OfMarker(JsonObject marker)
    {
        if (!marker.TryGetPropertyValue("to", out var node) || node == null) return null;
        if (node is not JsonArray a) throw new ProtocolRejectedException("bad marker");
        return a.Select(n => n is JsonValue v && v.TryGetValue<string>(out var s) ? s : throw new ProtocolRejectedException("bad marker")).ToList();
    }

    /// <summary>A reader takes an object only if it has no list or the list names it.</summary>
    public static bool ForMe(IReadOnlyCollection<string>? to, string device) => to is not { Count: > 0 } || to.Contains(device);

    /// <summary>Whom an object waits for: its listed phones still in the inbox, or every phone when it has no list.</summary>
    public static HashSet<string> DeliverableTo(IReadOnlyCollection<string>? to, IEnumerable<string> phones) =>
        to is { Count: > 0 } ? phones.Where(to.Contains).ToHashSet() : phones.ToHashSet();

    /// <summary>§6.4 with recipients: every phone it waits for has acknowledged it, and it waits for one at least - but an
    /// object with a list none of whose phones is left may go: nobody can take it any more.</summary>
    public static bool MayDelete(IReadOnlyCollection<string>? to, IEnumerable<string> phones, IEnumerable<string> ackedBy)
    {
        var waiting = DeliverableTo(to, phones);
        if (waiting.Count == 0) return to is { Count: > 0 };
        return waiting.IsSubsetOf(ackedBy);
    }

    /// <summary>A new version deletes the previous one (§6.4) only if it goes to everyone the previous one went to.</summary>
    public static bool Replaces(IReadOnlyCollection<string>? previousTo, IReadOnlyCollection<string>? newTo)
    {
        if (newTo is not { Count: > 0 }) return true;
        if (previousTo is not { Count: > 0 }) return false;
        return previousTo.All(newTo.Contains);
    }

    /// <summary>
    /// Whether the previous version may still be on the relay, so a new version that replaces it deletes it (network
    /// measurement, 2026-12-06: a DELETE each time a document is sent again). Known gone: past the expiry its upload's
    /// marker gave ([expires], RFC 3339) - the relay has deleted it. Anything else (no expiry noted, one that does not
    /// parse, not yet past) - may be there: deleted, correctness first (the relay answers no PC request with which
    /// objects the phones have acknowledged).
    /// </summary>
    public static bool PreviousMayRemain(string? expires, DateTimeOffset now) =>
        !(DateTimeOffset.TryParse(expires, System.Globalization.CultureInfo.InvariantCulture,
            System.Globalization.DateTimeStyles.AssumeUniversal, out var until) && until < now);
}

/// <summary>Batch acknowledgement on the relay (§9.1): POST …/acks {"ids":[…]}, 1 to <see cref="Max"/> ids.</summary>
public static class BatchAck
{
    public const int Max = 100;

    /// <summary>The request's body: canonical ids, repeats dropped (the order kept).</summary>
    public static string Body(IEnumerable<string> ids)
    {
        var list = new List<string>();
        foreach (var i in ids)
        {
            Ids.FromText(i);
            if (!list.Contains(i)) list.Add(i);
        }
        if (list.Count is 0 or > Max) throw new ProtocolRejectedException($"1 to {Max} ids");
        return System.Text.Encoding.UTF8.GetString(CanonicalJson.Serialize(new JsonObject { ["ids"] = new JsonArray(list.Select(i => (JsonNode)i).ToArray()) }));
    }

    /// <summary>The relay's answer: each id and whether it is deleted now, in the request's order.</summary>
    public static IReadOnlyList<(string Id, bool Deleted)> Results(JsonObject answer) =>
        (answer["results"] as JsonArray ?? throw new ProtocolRejectedException("no results")).Select(n =>
        {
            var o = n as JsonObject ?? throw new ProtocolRejectedException("bad result");
            var id = o["id"] is JsonValue v && v.TryGetValue<string>(out var s) ? s : throw new ProtocolRejectedException("bad result");
            return (id, o["deleted"] is JsonValue d && d.TryGetValue<bool>(out var b) && b);
        }).ToList();
}

/// <summary>Base45 (RFC 9285): bytes as the 45 characters of a QR code's alphanumeric mode.</summary>
public static class Base45
{
    public const string Alphabet = "0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZ $%*+-./:";

    public static string Encode(ReadOnlySpan<byte> data)
    {
        var sb = new StringBuilder(data.Length * 3 / 2 + 2);
        int i;
        for (i = 0; i + 1 < data.Length; i += 2)
        {
            var n = data[i] * 256 + data[i + 1];
            sb.Append(Alphabet[n % 45]).Append(Alphabet[n / 45 % 45]).Append(Alphabet[n / 2025]);
        }
        if (i < data.Length) sb.Append(Alphabet[data[i] % 45]).Append(Alphabet[data[i] / 45]);
        return sb.ToString();
    }

    /// <summary>Refuses a character outside the alphabet (upper case only), a lone last character, a group of three over
    /// 65535 and one of two over 255.</summary>
    public static byte[] Decode(string text)
    {
        if (text.Length % 3 == 1) throw new ProtocolRejectedException("not Base45");
        var output = new List<byte>(text.Length * 2 / 3);
        for (var i = 0; i < text.Length; i += 3)
        {
            var len = Math.Min(3, text.Length - i);
            var n = 0;
            var weight = 1;
            for (var k = 0; k < len; k++)
            {
                var v = Alphabet.IndexOf(text[i + k]);
                if (v < 0) throw new ProtocolRejectedException("not Base45");
                n += v * weight;
                weight *= 45;
            }
            if (len == 3)
            {
                if (n > 0xFFFF) throw new ProtocolRejectedException("not Base45");
                output.Add((byte)(n >> 8));
                output.Add((byte)n);
            }
            else
            {
                if (n > 0xFF) throw new ProtocolRejectedException("not Base45");
                output.Add((byte)n);
            }
        }
        return output.ToArray();
    }
}

/// <summary>
/// The compact own-storage QR code (§7.2): <c>TLP2:L:</c> and Base45 of a binary lock (format, Argon2id's t, p, m, the
/// salt and the nonce) and the AES-256-GCM of a binary inner part (kind, inbox, key id, key, then tag-length-value
/// fields). Every character in the QR code's alphanumeric mode: about 0.55-0.6 the modules of the JSON form. Read as the
/// same payload the JSON form carries; phones before 0.9.19 cannot read it (the PC keeps the JSON form on offer).
/// </summary>
public static class OwnCompactQr
{
    public const string Prefix = "TLP2:L:";
    public const byte Format = 1;
    public const int HeaderLength = 3 + 4 + 16 + 12;
    const int Extra = 15;
    static readonly string[] Fixed = ["v", "t", "inbox", "kid", "key"];
    // Tag -> the field it carries for WebDAV and for S3 (null: none).
    static readonly (byte Tag, string? WebDav, string S3)[] Tags =
    [
        (1, "name", "name"), (2, "url", "url"), (3, "dir", "prefix"), (4, "user", "akid"), (5, "pass", "secret"),
        (6, null, "bucket"), (7, null, "region"), (8, null, "style"),
    ];
    // What readers accept of Argon2id (the phone's limits since 0.9.14): refused before any is computed.
    const int MaxMemoryKiB = 262144, MaxIterations = 10, MaxParallelism = 16;

    public static bool IsCompact(string text) => text.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase);

    /// <summary>The binary inner part of an own-storage payload; null when it cannot be written so (not WebDAV or S3, a
    /// value over 255 bytes, a field that is not a string): the JSON form then.</summary>
    public static byte[]? Inner(JsonObject payload)
    {
        static string? Text(JsonNode? n) => n is JsonValue v && v.TryGetValue<string>(out var s) ? s : null;
        var t = Text(payload["t"]);
        if (!(payload["v"] is JsonValue vv && vv.TryGetValue<int>(out var version) && version == 1) || t is not ("webdav" or "s3")) return null;
        byte[] key, inbox, kid;
        try
        {
            key = Base64Url.DecodeFromChars(Text(payload["key"]) ?? "");
            inbox = Ids.FromText(Text(payload["inbox"]) ?? "");
            kid = Ids.FromText(Text(payload["kid"]) ?? "");
        }
        catch (Exception e) when (e is FormatException or ProtocolRejectedException) { return null; }
        if (key.Length != 32) return null;
        var output = new List<byte> { t == "webdav" ? (byte)1 : (byte)2 };
        output.AddRange(inbox);
        output.AddRange(kid);
        output.AddRange(key);
        var used = new HashSet<string>(Fixed, StringComparer.Ordinal);
        foreach (var (tag, webdav, s3) in Tags)
        {
            var field = t == "webdav" ? webdav : s3;
            if (field == null || !payload.ContainsKey(field)) continue;
            if (Text(payload[field]) is not { } value) return null;
            var raw = Encoding.UTF8.GetBytes(value);
            if (raw.Length > 255) return null;
            output.Add(tag);
            output.Add((byte)raw.Length);
            output.AddRange(raw);
            used.Add(field);
        }
        var extra = new JsonObject();
        foreach (var (k, v) in payload)
            if (!used.Contains(k)) extra[k] = v?.DeepClone();
        if (extra.Count > 0)
        {
            var raw = CanonicalJson.Serialize(extra);
            if (raw.Length > 255) return null;
            output.Add(Extra);
            output.Add((byte)raw.Length);
            output.AddRange(raw);
        }
        return output.ToArray();
    }

    /// <summary>The payload a binary inner part carries, as the JSON form's. Refuses a repeated tag or a short field;
    /// skips a tag it does not know; tag 15's fields never over one already there.</summary>
    public static JsonObject ReadInner(byte[] data)
    {
        if (data.Length < 65 || data[0] is not (1 or 2)) throw new ProtocolRejectedException("not a pairing code");
        var webdav = data[0] == 1;
        var o = new JsonObject
        {
            ["v"] = 1, ["t"] = webdav ? "webdav" : "s3", ["inbox"] = Ids.ToText(data.AsSpan(1, 16)), ["kid"] = Ids.ToText(data.AsSpan(17, 16)),
            ["key"] = Base64Url.EncodeToString(data.AsSpan(33, 32)),
        };
        var seen = new HashSet<byte>();
        var i = 65;
        while (i < data.Length)
        {
            if (i + 2 > data.Length) throw new ProtocolRejectedException("not a pairing code");
            var tag = data[i];
            var n = data[i + 1];
            if (i + 2 + n > data.Length || !seen.Add(tag)) throw new ProtocolRejectedException("not a pairing code");
            var value = data.AsSpan(i + 2, n);
            i += 2 + n;
            if (tag == Extra)
            {
                JsonObject extra;
                try { extra = CanonicalJson.ParseObject(value); }
                catch (System.Text.Json.JsonException) { throw new ProtocolRejectedException("not a pairing code"); }
                foreach (var (k, v) in extra.ToList())
                    if (!o.ContainsKey(k)) o[k] = v?.DeepClone();
            }
            else if (Tags.FirstOrDefault(x => x.Tag == tag) is { Tag: > 0 } known && (webdav ? known.WebDav : known.S3) is { } field)
                o[field] = Encoding.UTF8.GetString(value);
            // Any other tag: a field this reader does not know, skipped (as JSON readers skip unknown fields, §2.1).
        }
        return o;
    }

    public static string? Encode(JsonObject payload, string passphrase, int memoryKiB = 65536, int iterations = 3, int parallelism = 1) =>
        Encode(payload, passphrase, RandomNumberGenerator.GetBytes(16), RandomNumberGenerator.GetBytes(12), memoryKiB, iterations, parallelism);

    /// <summary>With the salt and nonce given: for the test vectors. Null when the payload cannot be written so.</summary>
    public static string? Encode(JsonObject payload, string passphrase, byte[] salt, byte[] nonce, int memoryKiB, int iterations, int parallelism)
    {
        if (salt.Length != 16 || nonce.Length != 12) throw new ArgumentException("salt 16 bytes, nonce 12");
        if (Inner(payload) is not { } inner) return null;
        var header = new byte[HeaderLength];
        header[0] = Format;
        header[1] = (byte)iterations;
        header[2] = (byte)parallelism;
        BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(3), (uint)memoryKiB);
        salt.CopyTo(header, 7);
        nonce.CopyTo(header, 23);
        var key = PairingQr.LockKey(passphrase, salt, memoryKiB, iterations, parallelism);
        var blob = new byte[HeaderLength + inner.Length + 16];
        header.CopyTo(blob, 0);
        using (var gcm = new AesGcm(key, 16))
            gcm.Encrypt(nonce, inner, blob.AsSpan(HeaderLength, inner.Length), blob.AsSpan(HeaderLength + inner.Length), Aad(header));
        return Prefix + Base45.Encode(blob);
    }

    /// <summary>The payload of a compact code (any case), as the JSON form's; the passphrase needed. Refuses a format it
    /// does not know (update the app), Argon2id's parameters out of bounds (before computing it), a wrong passphrase.</summary>
    public static JsonObject Decode(string text, string? passphrase)
    {
        if (!IsCompact(text)) throw new ProtocolRejectedException("not a pairing code");
        var blob = Base45.Decode(text[Prefix.Length..].ToUpperInvariant());
        if (blob.Length == 0) throw new ProtocolRejectedException("not a pairing code");
        if (blob[0] != Format) throw new ProtocolRejectedException("pairing code version: update the app");
        if (blob.Length < HeaderLength + 16 + 65) throw new ProtocolRejectedException("not a pairing code");
        int t = blob[1], p = blob[2];
        var m = BinaryPrimitives.ReadUInt32BigEndian(blob.AsSpan(3));
        if (m < 8 || m > MaxMemoryKiB || t < 1 || t > MaxIterations || p < 1 || p > MaxParallelism || m < 8u * (uint)p)
            throw new ProtocolRejectedException("not a pairing code");
        if (passphrase == null) throw new ProtocolRejectedException("passphrase needed");
        var key = PairingQr.LockKey(passphrase, blob[7..23], (int)m, t, p);
        var inner = new byte[blob.Length - HeaderLength - 16];
        try
        {
            using var gcm = new AesGcm(key, 16);
            gcm.Decrypt(blob.AsSpan(23, 12), blob.AsSpan(HeaderLength, inner.Length), blob.AsSpan(blob.Length - 16), inner, Aad(blob.AsSpan(0, HeaderLength)));
        }
        catch (CryptographicException) { throw new ProtocolRejectedException("wrong passphrase"); }
        return ReadInner(inner);
    }

    static byte[] Aad(ReadOnlySpan<byte> header) => [.. Encoding.ASCII.GetBytes(Prefix), .. header];
}
