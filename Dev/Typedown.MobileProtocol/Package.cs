using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json.Nodes;

namespace Typedown.MobileProtocol;

public sealed record PackageContents(JsonObject Meta, IReadOnlyDictionary<string, byte[]> Files);

/// <summary>A package's plaintext: a ZIP of meta.json, content.html, source.md and assets/ (protocol §5).</summary>
public static class PackageReader
{
    public static PackageContents Read(byte[] zip)
    {
        var files = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        using (var archive = new ZipArchive(new MemoryStream(zip), ZipArchiveMode.Read))
        {
            foreach (var entry in archive.Entries)
            {
                var name = entry.FullName;
                if (name.StartsWith('/') || name.Contains('\\') || name.Split('/').Contains(".."))
                    throw new ProtocolRejectedException($"unsafe path {name}");
                using var stream = entry.Open();
                using var copy = new MemoryStream();
                stream.CopyTo(copy);
                files[name] = copy.ToArray();
            }
        }
        if (!files.Remove("meta.json", out var metaBytes)) throw new ProtocolRejectedException("no meta.json");
        var meta = CanonicalJson.ParseObject(metaBytes);
        if ((int?)meta["v"] != 1) throw new ProtocolRejectedException("package version: update the app");
        var listed = new List<JsonNode?> { meta["html"], meta["source"] };
        listed.AddRange(meta["resources"]?.AsArray() ?? []);
        foreach (var entry in listed)
        {
            var path = (string?)entry?["path"] ?? throw new ProtocolRejectedException("an entry without a path");
            if (!files.TryGetValue(path, out var body) || body.Length != (long?)entry!["size"]
                || Convert.ToHexStringLower(SHA256.HashData(body)) != (string?)entry["sha256"])
                throw new ProtocolRejectedException($"missing or altered {path}");
        }
        return new PackageContents(meta, files);
    }
}
