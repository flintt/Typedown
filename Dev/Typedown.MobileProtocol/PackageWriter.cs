using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json.Nodes;

namespace Typedown.MobileProtocol;

public sealed record PackageResource(string Path, byte[] Body, string Type, string? Variant = null);

public sealed record PackageInput(string Doc, int Version, int? BaseVersion, string? BaseSourceSha256, string Title, string? FilePath,
    string FromDevice, string FromName, DateTimeOffset Sent, IReadOnlyList<(int Level, string Text, string Anchor)> Toc,
    string Html, string Source, IReadOnlyList<PackageResource> Resources);

/// <summary>Builds a package's plaintext (protocol §5): meta.json, content.html, source.md and assets/, deflated.</summary>
public static class PackageWriter
{
    public static string Time(DateTimeOffset t) => t.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss'Z'");

    public static (byte[] Zip, JsonObject Meta) Build(PackageInput p)
    {
        var html = Bytes.Utf8(p.Html);
        var source = Bytes.Utf8(p.Source);
        JsonObject Describe(string path, byte[] body) => new() { ["path"] = path, ["size"] = body.Length, ["sha256"] = Convert.ToHexStringLower(SHA256.HashData(body)) };
        var resources = new JsonArray();
        foreach (var r in p.Resources)
        {
            var d = Describe(r.Path, r.Body);
            d["type"] = r.Type;
            d["variant"] = r.Variant;
            resources.Add(d);
        }
        var meta = new JsonObject
        {
            ["v"] = 1, ["doc"] = p.Doc, ["version"] = p.Version,
            ["base"] = p.BaseVersion is int b ? new JsonObject { ["version"] = b, ["source_sha256"] = p.BaseSourceSha256 } : null,
            ["direction"] = "pc-to-phone", ["title"] = p.Title, ["path"] = p.FilePath,
            ["from"] = new JsonObject { ["device"] = p.FromDevice, ["name"] = p.FromName }, ["sent"] = Time(p.Sent),
            ["toc"] = new JsonArray(p.Toc.Select(t => (JsonNode)new JsonObject { ["level"] = t.Level, ["text"] = t.Text, ["anchor"] = t.Anchor }).ToArray()),
            ["html"] = Describe("content.html", html), ["source"] = Describe("source.md", source), ["resources"] = resources,
        };
        using var stream = new MemoryStream();
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            void Add(string name, byte[] body)
            {
                using var s = zip.CreateEntry(name, CompressionLevel.Optimal).Open();
                s.Write(body);
            }
            Add("meta.json", CanonicalJson.Serialize(meta));
            Add("content.html", html);
            Add("source.md", source);
            foreach (var r in p.Resources) Add(r.Path, r.Body);
        }
        return (stream.ToArray(), meta);
    }
}
