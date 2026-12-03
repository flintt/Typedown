using System.Buffers.Binary;
using System.Text.Encodings.Web;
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

/// <summary>JSON as the protocol writes it: compact, keys in ordinal order, non-ASCII as UTF-8 (protocol §2).</summary>
public static class CanonicalJson
{
    static readonly JsonWriterOptions Options = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    public static byte[] Serialize(JsonNode node)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream, Options)) Write(writer, node);
        return stream.ToArray();
    }

    static void Write(Utf8JsonWriter writer, JsonNode? node)
    {
        switch (node)
        {
            case JsonObject obj:
                writer.WriteStartObject();
                foreach (var (key, value) in obj.OrderBy(p => p.Key, StringComparer.Ordinal))
                {
                    writer.WritePropertyName(key);
                    Write(writer, value);
                }
                writer.WriteEndObject();
                break;
            case JsonArray array:
                writer.WriteStartArray();
                foreach (var item in array) Write(writer, item);
                writer.WriteEndArray();
                break;
            case null:
                writer.WriteNullValue();
                break;
            default:
                node.WriteTo(writer);
                break;
        }
    }

    public static JsonObject ParseObject(ReadOnlySpan<byte> utf8) =>
        JsonNode.Parse(utf8) as JsonObject ?? throw new ProtocolRejectedException("not a JSON object");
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
