using System.Collections.Concurrent;

namespace Typedown.Storage;

/// <summary>
/// A file's version as the server tells it (docs/remote-tree-design.md §3.3, §4.1): its ETag as given (sent back as it is
/// in If-Match), its time and size. Compared by <see cref="SameAs"/>: the ETags with a weak "W/" and a "-gzip" (Apache's
/// compressed answer) taken off; without ETags, time and size.
/// </summary>
public sealed record StorageVersion(string? ETag, DateTimeOffset? Modified, long Size)
{
    /// <summary>The ETag as compared: no "W/", no quotes, no "-gzip"/"-br" an encoding added.</summary>
    public static string? Comparable(string? etag)
    {
        if (string.IsNullOrWhiteSpace(etag)) return null;
        var e = etag.Trim();
        if (e.StartsWith("W/", StringComparison.Ordinal)) e = e[2..];
        e = e.Trim('"');
        foreach (var suffix in new[] { "-gzip", "-br", "-deflate", ";gzip" })
            if (e.EndsWith(suffix, StringComparison.OrdinalIgnoreCase)) e = e[..^suffix.Length];
        return e;
    }

    /// <summary>An ETag as a header carries it: quoted (WsgiDAV's &lt;getetag&gt; has no quotes, its ETag header does; an
    /// If-Match needs them), a weak one's "W/" kept. Null for none.</summary>
    public static string? Quoted(string? etag)
    {
        if (string.IsNullOrWhiteSpace(etag)) return null;
        var e = etag.Trim();
        if (e.StartsWith("W/", StringComparison.Ordinal)) return e.Length > 2 && e[2] == '"' ? e : "W/\"" + e[2..] + "\"";
        return e.StartsWith('"') ? e : "\"" + e + "\"";
    }

    /// <summary>Whether two answers describe the same version: ETags when both have one, else time (to the second) and size.
    /// Unknown (no tag, no time) is not the same.</summary>
    public bool SameAs(StorageVersion? other)
    {
        if (other == null) return false;
        if (Comparable(ETag) is { } a && Comparable(other.ETag) is { } b) return a == b;
        if (Modified is { } m && other.Modified is { } n) return m.ToUnixTimeSeconds() == n.ToUnixTimeSeconds() && Size == other.Size;
        return false;
    }

    public System.Text.Json.Nodes.JsonObject ToJson() => new()
    {
        ["etag"] = ETag, ["modified"] = Modified?.ToUnixTimeMilliseconds(), ["size"] = Size,
    };

    public static StorageVersion? FromJson(System.Text.Json.Nodes.JsonNode? node) => node is System.Text.Json.Nodes.JsonObject o
        ? new StorageVersion((string?)o["etag"], o["modified"] is System.Text.Json.Nodes.JsonValue v && v.TryGetValue<long>(out var ms) ? DateTimeOffset.FromUnixTimeMilliseconds(ms) : null,
            o["size"] is System.Text.Json.Nodes.JsonValue s && s.TryGetValue<long>(out var size) ? size : 0)
        : null;
}

/// <summary>A file read whole, with the version it is.</summary>
public sealed record StorageFile(byte[] Data, StorageVersion Version, string? ContentType);

public enum StorageConditionKind { None, IfMatch, IfNoneMatch }

/// <summary>The condition a write goes on: none, over a version (If-Match), or only when new (If-None-Match: *).</summary>
public readonly record struct StorageCondition(StorageConditionKind Kind, string? ETag)
{
    public static readonly StorageCondition None = new(StorageConditionKind.None, null);
    public static readonly StorageCondition IfNoneMatch = new(StorageConditionKind.IfNoneMatch, null);
    public static StorageCondition IfMatch(string etag) => new(StorageConditionKind.IfMatch, etag);
}

public enum StorageWrite
{
    Written,
    /// <summary>412: the file changed since the version given (If-Match), or one is there (If-None-Match).</summary>
    Changed,
    /// <summary>The server refused the condition itself (501, 400 NotImplemented): nothing written.</summary>
    ConditionNotSupported,
}

/// <summary>A write's outcome and, when written, the version it made (the answer's ETag; size always; null tag when the
/// server gave none, so the caller asks once with <see cref="StorageClient.Stat"/>).</summary>
public sealed record StorageWriteResult(StorageWrite Outcome, StorageVersion? Version);

/// <summary>A page of a folder: its entries and the token for the next page (null at the end).</summary>
public sealed record StorageListPage(IReadOnlyList<StorageEntry> Entries, string? Next);

/// <summary>How a location's saves guard against another device's change (docs/remote-tree-design.md §4.1).</summary>
public enum VersionMode
{
    /// <summary>ETag and If-Match work: a save is a conditional write.</summary>
    Reliable,
    /// <summary>Conditions not to be trusted: before a save the file is read and compared with what was opened (a short
    /// race remains, said in the connection's note).</summary>
    CompareBeforeWrite,
    /// <summary>What was written did not read back the same: advised read-only; the user decides.</summary>
    ReadOnly,
}

/// <summary>What <see cref="StorageClient.ProbeVersions"/> found.</summary>
public sealed record StorageProbeResult
{
    public VersionMode Mode { get; init; } = VersionMode.CompareBeforeWrite;
    public bool HasETag { get; init; }
    public bool PutGivesETag { get; init; }
    public bool WeakETag { get; init; }
    public bool HasModified { get; init; }
    public bool IfMatchWorks { get; init; }
    public bool IgnoresIfMatch { get; init; }
    public bool IgnoresIfNoneMatch { get; init; }
    public bool ETagsAgree { get; init; } = true;
    public bool ReadsBack { get; init; }
    /// <summary>What was unusual, for the log (English, no addresses or secrets).</summary>
    public string Notes { get; init; } = "";

    public System.Text.Json.Nodes.JsonObject ToJson() => new()
    {
        ["mode"] = Mode.ToString(), ["etag"] = HasETag, ["putEtag"] = PutGivesETag, ["weak"] = WeakETag, ["modified"] = HasModified,
        ["ifMatch"] = IfMatchWorks, ["ignoresIfMatch"] = IgnoresIfMatch, ["ignoresIfNoneMatch"] = IgnoresIfNoneMatch,
        ["etagsAgree"] = ETagsAgree, ["readsBack"] = ReadsBack, ["notes"] = Notes,
    };

    public static StorageProbeResult? FromJson(System.Text.Json.Nodes.JsonNode? node)
    {
        if (node is not System.Text.Json.Nodes.JsonObject o || !Enum.TryParse<VersionMode>((string?)o["mode"], out var mode)) return null;
        bool B(string k) => o[k] is System.Text.Json.Nodes.JsonValue v && v.TryGetValue<bool>(out var b) && b;
        return new StorageProbeResult
        {
            Mode = mode, HasETag = B("etag"), PutGivesETag = B("putEtag"), WeakETag = B("weak"), HasModified = B("modified"),
            IfMatchWorks = B("ifMatch"), IgnoresIfMatch = B("ignoresIfMatch"), IgnoresIfNoneMatch = B("ignoresIfNoneMatch"),
            ETagsAgree = !(o["etagsAgree"] is System.Text.Json.Nodes.JsonValue a && a.TryGetValue<bool>(out var agree) && !agree),
            ReadsBack = B("readsBack"), Notes = (string?)o["notes"] ?? "",
        };
    }
}

/// <summary>What a request is for, which sets how often it may go (<see cref="StorageRequestBudget"/>).</summary>
public enum RequestUse
{
    /// <summary>The user is waiting for it: opening, saving, a folder they expanded.</summary>
    Interactive,
    /// <summary>Many in a row the user started (a search walking folders, a whole-folder download): 2 a second.</summary>
    Bulk,
    /// <summary>Nobody waits: version checks of open documents, refreshes on focus - together at most one every 5 s.</summary>
    Background,
}

/// <summary>
/// How many requests a server is sent (docs/remote-tree-design.md §0, §2.1; 2026-12-04 Jianguoyun answered 503 after a
/// minute of a dialog's checks - a free account has about 600 requests in 30 minutes). One budget per server (scheme,
/// host, port), shared by every location on it: background requests at most one per 5 s, bulk ones 2 a second, and on a
/// strict server (Jianguoyun, or one that said 503/429 since the app started) every request at most one a second. While
/// the server's back-off after a 503/429 runs, background and bulk requests wait it out rather than fail; interactive
/// ones fail at once as <see cref="StorageError.Busy"/> (<see cref="StorageClient"/>'s back-off) and the user is told.
/// </summary>
public sealed class StorageRequestBudget
{
    static readonly ConcurrentDictionary<string, StorageRequestBudget> budgets = new(StringComparer.OrdinalIgnoreCase);

    readonly object gate = new();
    readonly Dictionary<RequestUse, DateTimeOffset> next = new();
    DateTimeOffset nextAny = DateTimeOffset.MinValue;
    readonly TimeProvider time;

    public string Server { get; }
    /// <summary>Every request at most one per <see cref="StrictInterval"/>.</summary>
    public bool Strict { get; set; }
    public TimeSpan StrictInterval { get; init; } = TimeSpan.FromSeconds(1);
    public TimeSpan BulkInterval { get; init; } = TimeSpan.FromMilliseconds(500);
    public TimeSpan BackgroundInterval { get; init; } = TimeSpan.FromSeconds(5);
    /// <summary>The requests let through, by use (the tests, the log).</summary>
    public readonly ConcurrentDictionary<RequestUse, int> Count = new();

    public StorageRequestBudget(string server, bool strict = false, TimeProvider? time = null)
    {
        Server = server;
        Strict = strict;
        this.time = time ?? TimeProvider.System;
    }

    /// <summary>The server's key: scheme, host and port of the connection's address.</summary>
    public static string ServerOf(StorageConnection c) =>
        Uri.TryCreate(c.Url, UriKind.Absolute, out var u) ? u.GetLeftPart(UriPartial.Authority).ToLowerInvariant() : c.Url;

    /// <summary>Jianguoyun's WebDAV (dav.jianguoyun.com): 1 request a second at most, whatever it is for.</summary>
    public static bool IsStrictHost(string? url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var u) && (u.Host.Equals("jianguoyun.com", StringComparison.OrdinalIgnoreCase) || u.Host.EndsWith(".jianguoyun.com", StringComparison.OrdinalIgnoreCase));

    /// <summary>The budget of the connection's server (made on first use).</summary>
    public static StorageRequestBudget For(StorageConnection c) =>
        budgets.GetOrAdd(ServerOf(c), s => new StorageRequestBudget(s, IsStrictHost(c.Url)));

    /// <summary>Forgets every server's budget (the tests).</summary>
    public static void Clear() => budgets.Clear();

    TimeSpan IntervalOf(RequestUse use) => use switch
    {
        RequestUse.Background => BackgroundInterval,
        RequestUse.Bulk => Strict ? StrictInterval : BulkInterval,
        _ => TimeSpan.Zero,
    };

    /// <summary>The wait before a request of this use may go (reserving its turn), without waiting.</summary>
    public TimeSpan Reserve(RequestUse use)
    {
        lock (gate)
        {
            var now = time.GetUtcNow();
            var at = now;
            if (next.TryGetValue(use, out var n) && n > at) at = n;
            if (Strict && nextAny > at) at = nextAny;
            next[use] = at + IntervalOf(use);
            if (Strict) nextAny = at + StrictInterval;
            Count.AddOrUpdate(use, 1, (_, c) => c + 1);
            return at - now;
        }
    }

    /// <summary>Waits for this request's turn (cancellable); background and bulk requests also wait out the server's
    /// back-off after a 503/429 (<paramref name="backOffLeft"/>), checked again after each wait.</summary>
    public async Task Turn(RequestUse use, CancellationToken ct, Func<TimeSpan>? backOffLeft = null)
    {
        var wait = Reserve(use);
        if (wait > TimeSpan.Zero) await Task.Delay(wait, time, ct);
        if (use == RequestUse.Interactive || backOffLeft == null) return;
        for (var held = backOffLeft(); held > TimeSpan.Zero; held = backOffLeft())
            await Task.Delay(held + TimeSpan.FromMilliseconds(50), time, ct);
    }
}

/// <summary>Checks on what a server answered for a file.</summary>
public static class RemoteContent
{
    /// <summary>
    /// An HTML page where a file was asked for (a public Wi-Fi's login page, a gateway's error page): the answer says
    /// text/html and starts like a page, and the file is not itself an HTML file (docs/remote-tree-design.md §4.1).
    /// </summary>
    public static bool LooksLikeHtmlPage(string path, string? mediaType, byte[] data)
    {
        var ext = Path.GetExtension(path).ToLowerInvariant();
        if (ext is ".html" or ".htm" or ".xhtml") return false;
        if (!string.Equals(mediaType, "text/html", StringComparison.OrdinalIgnoreCase)) return false;
        var head = System.Text.Encoding.UTF8.GetString(data, 0, Math.Min(data.Length, 512)).TrimStart('﻿', ' ', '\t', '\r', '\n');
        return head.StartsWith("<!doctype html", StringComparison.OrdinalIgnoreCase) || head.StartsWith("<html", StringComparison.OrdinalIgnoreCase)
            || head.StartsWith("<head", StringComparison.OrdinalIgnoreCase);
    }
}
