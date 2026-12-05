using System.Buffers.Binary;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Typedown.MobileProtocol;

/// <summary>Refused input: not ours, altered, from a newer version, or a wrong passphrase or code.</summary>
public sealed class ProtocolRejectedException(string message) : Exception(message);

/// <summary>The 16-byte ids as 26 lowercase base32 characters (RFC 4648 alphabet, no padding): any storage takes them
/// as file names (protocol §2).</summary>
public static class Ids
{
    const string Alphabet = "abcdefghijklmnopqrstuvwxyz234567";

    public static byte[] New() => System.Security.Cryptography.RandomNumberGenerator.GetBytes(16);

    public static string ToText(ReadOnlySpan<byte> id)
    {
        if (id.Length != 16) throw new ArgumentException("an id is 16 bytes", nameof(id));
        var chars = new char[26];
        int buffer = 0, bits = 0, n = 0;
        foreach (var b in id)
        {
            buffer = (buffer << 8) | b;
            bits += 8;
            while (bits >= 5) { chars[n++] = Alphabet[(buffer >> (bits - 5)) & 31]; bits -= 5; }
        }
        chars[n] = Alphabet[(buffer << (5 - bits)) & 31];
        return new string(chars);
    }

    /// <summary>Only the canonical form: what encodes back to the same text.</summary>
    public static byte[] FromText(string text)
    {
        if (text is not { Length: 26 }) throw new ProtocolRejectedException("an id is 26 characters");
        var id = new byte[16];
        int buffer = 0, bits = 0, n = 0;
        foreach (var c in text)
        {
            var v = Alphabet.IndexOf(c);
            if (v < 0) throw new ProtocolRejectedException("not an id");
            buffer = (buffer << 5) | v;
            bits += 5;
            if (bits >= 8 && n < 16) { id[n++] = (byte)(buffer >> (bits - 8)); bits -= 8; }
        }
        if (ToText(id) != text) throw new ProtocolRejectedException("not a canonical id");
        return id;
    }
}

/// <summary>JSON as the protocol writes it: compact, keys in ordinal order, non-ASCII as UTF-8 (protocol §2) - as the
/// reference's json.dumps(ensure_ascii=False, sort_keys=True) writes it, byte for byte: only '"', '\\' and the control
/// characters below U+0020 escaped. (The relaxed JavaScript encoder escaped U+3000 and other spaces, which a device
/// name may have: the second revision's vector caught it.)</summary>
public static class CanonicalJson
{
    public static byte[] Serialize(JsonNode node)
    {
        var sb = new System.Text.StringBuilder();
        Write(sb, node);
        return System.Text.Encoding.UTF8.GetBytes(sb.ToString());
    }

    static void Write(System.Text.StringBuilder sb, JsonNode? node)
    {
        switch (node)
        {
            case JsonObject obj:
                sb.Append('{');
                var first = true;
                foreach (var (key, value) in obj.OrderBy(p => p.Key, StringComparer.Ordinal))
                {
                    if (!first) sb.Append(',');
                    first = false;
                    String(sb, key);
                    sb.Append(':');
                    Write(sb, value);
                }
                sb.Append('}');
                break;
            case JsonArray array:
                sb.Append('[');
                for (var i = 0; i < array.Count; i++)
                {
                    if (i > 0) sb.Append(',');
                    Write(sb, array[i]);
                }
                sb.Append(']');
                break;
            case null:
                sb.Append("null");
                break;
            case JsonValue v when v.TryGetValue<string>(out var text):
                String(sb, text);
                break;
            default:
                sb.Append(node.ToJsonString());
                break;
        }
    }

    static void String(System.Text.StringBuilder sb, string text)
    {
        sb.Append('"');
        foreach (var c in text)
        {
            switch (c)
            {
                case '"': sb.Append("\\\""); break;
                case '\\': sb.Append("\\\\"); break;
                case '\n': sb.Append("\\n"); break;
                case '\r': sb.Append("\\r"); break;
                case '\t': sb.Append("\\t"); break;
                case '\b': sb.Append("\\b"); break;
                case '\f': sb.Append("\\f"); break;
                default:
                    if (c < ' ') sb.Append("\\u").Append(((int)c).ToString("x4"));
                    else sb.Append(c);
                    break;
            }
        }
        sb.Append('"');
    }

    /// <summary>A JSON object, or <see cref="ProtocolRejectedException"/> for anything else - a file cut off, a stray file:
    /// one such file is refused like any file that does not check, never an exception of the parser's that breaks a whole
    /// send or list (the own-storage simulation, B6).</summary>
    public static JsonObject ParseObject(ReadOnlySpan<byte> utf8)
    {
        try { return JsonNode.Parse(utf8) as JsonObject ?? throw new ProtocolRejectedException("not a JSON object"); }
        catch (System.Text.Json.JsonException) { throw new ProtocolRejectedException("not JSON"); }
    }
}

static class Bytes
{
    public static byte[] Utf8(string s) => System.Text.Encoding.UTF8.GetBytes(s);

    public static byte[] Concat(params byte[][] parts)
    {
        var result = new byte[parts.Sum(p => p.Length)];
        var offset = 0;
        foreach (var p in parts) { p.CopyTo(result, offset); offset += p.Length; }
        return result;
    }

    public static byte[] LengthPrefixed(byte[] data)
    {
        var result = new byte[8 + data.Length];
        BinaryPrimitives.WriteUInt64LittleEndian(result, (ulong)data.Length);
        data.CopyTo(result, 8);
        return result;
    }
}
