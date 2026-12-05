using Typedown.Storage;

namespace Typedown.MobileProtocolTests.OwnStorageSim;

/// <summary>
/// One simulated storage account (docs/testing/own-storage-simulation.md; the Python twin is
/// Tools/MobileProtocol/sim/simstore.py): every file with its bytes, its server mtime and when listings show it; and the
/// misbehaviour real services show, each a knob - listing lag for new files, deleted files still listed (their GET a
/// 404), stale reads after an overwrite, per-request faults (503/429, no answer before or AFTER the server applied a
/// write, a PUT cut off half way leaving a truncated file), a server clock of its own. Deterministic: one seeded Random.
/// </summary>
public sealed class SimAccount(int seed)
{
    public sealed class Entry
    {
        public byte[] Data = [];
        public DateTimeOffset Modified;
        public DateTimeOffset ListedFrom;
        public byte[]? Previous;
        public DateTimeOffset PreviousUntil;
    }

    public readonly Random Rng = new(seed * 7919 + 1);
    public readonly SortedDictionary<string, Entry> Files = new(StringComparer.Ordinal);
    public readonly Dictionary<string, (long Size, DateTimeOffset Modified, DateTimeOffset Until)> Ghosts = new(StringComparer.Ordinal);
    public DateTimeOffset Now = new(2026, 12, 1, 0, 0, 0, TimeSpan.Zero);
    public TimeSpan ServerSkew = TimeSpan.Zero;
    public TimeSpan ListLag, GhostLag, StaleLag;
    public double FaultRate;
    public bool PartialLeavesFile = true;
    public int Requests, Faults;
    /// <summary>Called before every request of a client that has a name: the harness interleaves other actors there, or
    /// crashes this one (by throwing).</summary>
    public Action<string, string, string>? Before;
    /// <summary>Called when a file is really deleted (who, path): the invariants check deletions as they happen.</summary>
    public Action<string, string>? Deleted;
    /// <summary>One-shot faults: (predicate on who, method, path; the fault).</summary>
    public readonly List<(Func<string, string, string, bool> When, Fault Fault)> Scheduled = [];
    public readonly List<string> Log = [];

    public enum Fault { None, Busy, DropBefore, DropAfter, Partial }

    public void Calm() { FaultRate = 0; Scheduled.Clear(); ListLag = GhostLag = StaleLag = TimeSpan.Zero; }

    public void Settle()
    {
        foreach (var e in Files.Values) { e.ListedFrom = DateTimeOffset.MinValue; e.Previous = null; }
        Ghosts.Clear();
    }

    TimeSpan Lag(TimeSpan max) => max <= TimeSpan.Zero ? TimeSpan.Zero : TimeSpan.FromSeconds(Rng.NextDouble() * max.TotalSeconds);

    internal Fault Decide(string who, string method, string path)
    {
        for (var i = 0; i < Scheduled.Count; i++)
            if (Scheduled[i].When(who, method, path)) { var f = Scheduled[i].Fault; Scheduled.RemoveAt(i); return f; }
        if (FaultRate <= 0 || Rng.NextDouble() >= FaultRate) return Fault.None;
        return Rng.Next(4) switch { 0 => Fault.Busy, 1 => Fault.DropBefore, 2 => Fault.DropAfter, _ => method == "PUT" ? Fault.Partial : Fault.DropBefore };
    }

    internal static StorageException Error(Fault f, string method, string path) => f == Fault.Busy
        ? new StorageException(StorageError.Busy, $"{method} {path}: 503", 503, null, null, TimeSpan.FromSeconds(60))
        : new StorageException(StorageError.Unreachable, $"{method} {path}: no answer ({f})");

    internal void Write(string key, byte[] data)
    {
        if (Files.TryGetValue(key, out var e))
        {
            if (StaleLag > TimeSpan.Zero) { e.Previous = e.Data; e.PreviousUntil = Now + Lag(StaleLag); }
            e.Data = data; e.Modified = Now + ServerSkew;
        }
        else
        {
            Files[key] = new Entry { Data = data, Modified = Now + ServerSkew, ListedFrom = Now + Lag(ListLag) };
            Ghosts.Remove(key);
        }
    }

    internal bool Remove(string who, string key)
    {
        if (!Files.Remove(key, out var e)) return false;
        if (GhostLag > TimeSpan.Zero && e.ListedFrom <= Now) Ghosts[key] = (e.Data.Length, e.Modified, Now + Lag(GhostLag));
        Deleted?.Invoke(who, key);
        return true;
    }

    /// <summary>The true file (no lag), or null.</summary>
    public byte[]? Peek(string key) => Files.TryGetValue(key, out var e) ? e.Data : null;
}

/// <summary>A client of one folder of the account, as one actor (PC or phone) sees it: StorageClient's contract
/// (a 404 is null, deleting what is not there is fine), with the account's faults thrown as StorageExceptions.</summary>
public sealed class SimStorage(SimAccount account, string root, string who)
    : StorageClient(new HttpClient(), new StorageConnection { Kind = StorageKind.S3, Url = "http://localhost/", Bucket = "sim", Folder = root })
{
    public SimAccount Account { get; } = account;
    public string Root { get; } = root;
    public string Who { get; } = who;

    SimAccount.Fault Begin(string method, string path)
    {
        Account.Before?.Invoke(Who, method, Root + path);
        Account.Requests++;
        var f = Account.Decide(Who, method, Root + path);
        if (f != SimAccount.Fault.None) Account.Faults++;
        if (f is SimAccount.Fault.Busy or SimAccount.Fault.DropBefore)
        {
            Account.Log.Add($"{Account.Now:O} {Who} {method} {path} {f}");
            throw SimAccount.Error(f, method, path);
        }
        return f;
    }

    void End(SimAccount.Fault f, string method, string path)
    {
        Account.Log.Add($"{Account.Now:O} {Who} {method} {path} {(f == SimAccount.Fault.None ? "ok" : f + " (applied)")}");
        if (Account.Log.Count > 4000) Account.Log.RemoveRange(0, 2000);
        if (f != SimAccount.Fault.None) throw SimAccount.Error(f, method, path);
    }

    public override Task<IReadOnlyList<StorageEntry>> List(string folder, CancellationToken ct = default)
    {
        var f = Begin("LIST", folder);
        var prefix = Root + folder;
        var now = Account.Now;
        var entries = new List<StorageEntry>();
        var seen = new HashSet<string>();
        void Add(string key, long size, DateTimeOffset modified)
        {
            var rest = key[prefix.Length..];
            var slash = rest.IndexOf('/');
            if (slash >= 0) { if (seen.Add(rest[..slash] + "/")) entries.Add(new StorageEntry(rest[..slash], 0, null, true)); }
            else if (rest.Length > 0 && seen.Add(rest)) entries.Add(new StorageEntry(rest, size, modified, false));
        }
        foreach (var (key, e) in Account.Files)
            if (key.StartsWith(prefix, StringComparison.Ordinal) && e.ListedFrom <= now) Add(key, e.Data.Length, e.Modified);
        foreach (var (key, g) in Account.Ghosts.ToList())
            if (g.Until <= now) Account.Ghosts.Remove(key);
            else if (key.StartsWith(prefix, StringComparison.Ordinal)) Add(key, g.Size, g.Modified);
        End(f, "LIST", folder);
        return Task.FromResult<IReadOnlyList<StorageEntry>>(entries);
    }

    public override Task<byte[]?> Get(string path, CancellationToken ct = default)
    {
        var f = Begin("GET", path);
        byte[]? data = null;
        if (Account.Files.TryGetValue(Root + path, out var e))
            data = e.Previous != null && Account.Now < e.PreviousUntil && Account.Rng.Next(2) == 0 ? e.Previous : e.Data;
        End(f, "GET", path);
        return Task.FromResult(data?.ToArray());
    }

    public override Task Put(string path, byte[] data, CancellationToken ct = default)
    {
        var f = Begin("PUT", path);
        if (f == SimAccount.Fault.Partial && !Account.PartialLeavesFile) f = SimAccount.Fault.DropBefore;
        if (f != SimAccount.Fault.DropBefore)
            Account.Write(Root + path, f == SimAccount.Fault.Partial ? data[..(data.Length / 2)] : data.ToArray());
        End(f, "PUT", path);
        return Task.CompletedTask;
    }

    public override Task Delete(string path, CancellationToken ct = default)
    {
        var f = Begin("DELETE", path);
        Account.Remove(Who, Root + path);
        End(f, "DELETE", path);
        return Task.CompletedTask;
    }

    public override Task DeleteFolder(string folder, CancellationToken ct = default)
    {
        var f = Begin("DELETE", folder);
        foreach (var k in Account.Files.Keys.Where(k => k.StartsWith(Root + folder, StringComparison.Ordinal)).ToList()) Account.Remove(Who, k);
        End(f, "DELETE", folder);
        return Task.CompletedTask;
    }

    public override Task Move(string from, string to, CancellationToken ct = default) => throw new NotSupportedException("the inbox never moves files");

    public override Task<bool> CreateFolder(string folder, CancellationToken ct = default)
    {
        var f = Begin("MKCOL", folder);
        End(f, "MKCOL", folder);
        return Task.FromResult(false);
    }
}
