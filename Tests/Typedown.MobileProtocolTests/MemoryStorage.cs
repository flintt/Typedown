using Typedown.Storage;

namespace Typedown.MobileProtocolTests;

/// <summary>Storage in memory, as S3 behaves (no folders, a prefix lists what is under it), with a clock the tests set
/// for the files' times and a switch that makes listings lag (what eventual consistency looks like).</summary>
sealed class MemoryStorage() : StorageClient(new HttpClient(), new StorageConnection { Kind = StorageKind.S3, Url = "http://localhost/", Bucket = "b" })
{
    public readonly SortedDictionary<string, (byte[] Data, DateTimeOffset Modified)> Files = new(StringComparer.Ordinal);
    public DateTimeOffset Now = DateTimeOffset.UtcNow;
    /// <summary>Files written while set are readable but not listed until it is cleared.</summary>
    public bool LagListing;
    readonly HashSet<string> unlisted = [];
    public int Requests;

    public override Task<IReadOnlyList<StorageEntry>> List(string folder, CancellationToken ct = default)
    {
        Requests++;
        if (!LagListing) unlisted.Clear();
        var entries = new List<StorageEntry>();
        var folders = new HashSet<string>();
        foreach (var (path, f) in Files)
        {
            if (!path.StartsWith(folder, StringComparison.Ordinal) || unlisted.Contains(path)) continue;
            var rest = path[folder.Length..];
            var slash = rest.IndexOf('/');
            if (slash < 0) entries.Add(new StorageEntry(rest, f.Data.Length, f.Modified, false));
            else if (folders.Add(rest[..slash])) entries.Add(new StorageEntry(rest[..slash], 0, null, true));
        }
        return Task.FromResult<IReadOnlyList<StorageEntry>>(entries);
    }

    public override Task<byte[]?> Get(string path, CancellationToken ct = default)
    {
        Requests++;
        return Task.FromResult(Files.TryGetValue(path, out var f) ? f.Data.ToArray() : null);
    }

    public override Task Put(string path, byte[] data, CancellationToken ct = default)
    {
        Requests++;
        lock (Files) Files[path] = (data.ToArray(), Now);
        if (LagListing) unlisted.Add(path);
        return Task.CompletedTask;
    }

    public override Task Delete(string path, CancellationToken ct = default)
    {
        Requests++;
        lock (Files) Files.Remove(path);
        return Task.CompletedTask;
    }

    public override Task DeleteFolder(string folder, CancellationToken ct = default)
    {
        lock (Files) foreach (var k in Files.Keys.Where(k => k.StartsWith(folder, StringComparison.Ordinal)).ToList()) Files.Remove(k);
        return Task.CompletedTask;
    }

    public override Task Move(string from, string to, CancellationToken ct = default)
    {
        lock (Files) { Files[to] = Files[from]; Files.Remove(from); }
        return Task.CompletedTask;
    }

    public override Task<bool> CreateFolder(string folder, CancellationToken ct = default) => Task.FromResult(false);
}
