using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Text.Json.Nodes;

namespace Typedown.Storage;

public enum StorageKind { WebDav, S3 }

/// <summary>
/// One connection to the user's storage: where (a WebDAV address and a folder under it, or an S3 endpoint, bucket and
/// prefix) and as whom. The secret (password, secret access key) travels with it in memory only: <see cref="ToJson"/>
/// leaves it out, so the place a connection is written down never holds it (the credential locker does).
/// </summary>
public sealed record StorageConnection
{
    public StorageKind Kind { get; init; }
    /// <summary>WebDAV: the server's address (https://nas.example/dav/). S3: the endpoint (https://s3.us-east-1.amazonaws.com).</summary>
    public string Url { get; init; } = "";
    /// <summary>The root inside it: WebDAV a folder under <see cref="Url"/>, S3 a key prefix; "/"-separated, ending in "/" or empty.</summary>
    public string Folder { get; init; } = "";
    /// <summary>WebDAV: the user name. S3: the access key id.</summary>
    public string User { get; init; } = "";
    /// <summary>WebDAV: the password. S3: the secret access key. Never written by <see cref="ToJson"/>.</summary>
    public string Secret { get; init; } = "";
    public string Bucket { get; init; } = "";
    /// <summary>us-east-1 when empty; R2 takes "auto".</summary>
    public string Region { get; init; } = "";
    /// <summary>endpoint/bucket/key (MinIO) rather than bucket.endpoint/key (Aliyun OSS, Tencent COS want the latter).</summary>
    public bool PathStyle { get; init; }

    /// <summary>The folder as the root wants it: "/"-separated, no leading "/", a trailing one unless empty.</summary>
    public static string NormalizeFolder(string? folder)
    {
        var f = (folder ?? "").Replace('\\', '/').Trim().Trim('/');
        while (f.Contains("//")) f = f.Replace("//", "/");
        return f.Length == 0 ? "" : f + "/";
    }

    /// <summary>The address normalized: a scheme (https when none), a trailing "/" for WebDAV.</summary>
    public static string NormalizeUrl(string? url, StorageKind kind)
    {
        var u = (url ?? "").Trim();
        if (u.Length > 0 && !u.Contains("://")) u = "https://" + u;
        if (kind == StorageKind.WebDav && u.Length > 0 && !u.EndsWith('/')) u += "/";
        if (kind == StorageKind.S3) u = u.TrimEnd('/');
        return u;
    }

    /// <remarks>A user name and password written into the address (https://user:pass@host/) are taken out of it - into
    /// User and Secret when those are empty, else dropped: the address goes into storage-connections.json and the log
    /// as it is, the secret only into the sealed secrets (the audit of 2026-12-23, L16).</remarks>
    public StorageConnection Normalized()
    {
        var (url, user, password) = WithoutUserInfo(NormalizeUrl(Url, Kind));
        return this with
        {
            Url = url, Folder = NormalizeFolder(Folder), User = User.Trim().Length > 0 ? User.Trim() : user,
            Secret = Secret.Length > 0 ? Secret : password, Bucket = Bucket.Trim(), Region = Region.Trim(),
        };
    }

    /// <summary>The address without a user name and password in it, and those (unescaped; "" when there were none).</summary>
    public static (string Url, string User, string Password) WithoutUserInfo(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.UserInfo.Length == 0) return (url, "", "");
        var colon = uri.UserInfo.IndexOf(':');
        var user = Uri.UnescapeDataString(colon < 0 ? uri.UserInfo : uri.UserInfo[..colon]);
        var password = colon < 0 ? "" : Uri.UnescapeDataString(uri.UserInfo[(colon + 1)..]);
        var at = url.IndexOf('@', url.IndexOf("://", StringComparison.Ordinal) + 3);
        return (url[..(url.IndexOf("://", StringComparison.Ordinal) + 3)] + url[(at + 1)..], user, password);
    }

    /// <summary>Where it points, for the reader: the WebDAV folder's address, or s3://bucket/prefix at the endpoint.</summary>
    public string Describe() => Kind == StorageKind.WebDav
        ? Url + Folder
        : $"s3://{Bucket}/{Folder} ({(Uri.TryCreate(Url, UriKind.Absolute, out var u) ? u.Authority : Url)})";

    /// <summary>Everything but the secret.</summary>
    public JsonObject ToJson() => new()
    {
        ["kind"] = Kind == StorageKind.WebDav ? "webdav" : "s3", ["url"] = Url, ["folder"] = Folder, ["user"] = User,
        ["bucket"] = Bucket, ["region"] = Region, ["pathStyle"] = PathStyle,
    };

    public static StorageConnection FromJson(JsonObject o, string secret = "") => new()
    {
        Kind = (string?)o["kind"] == "s3" ? StorageKind.S3 : StorageKind.WebDav,
        Url = (string?)o["url"] ?? "", Folder = (string?)o["folder"] ?? "", User = (string?)o["user"] ?? "",
        Bucket = (string?)o["bucket"] ?? "", Region = (string?)o["region"] ?? "",
        PathStyle = o["pathStyle"] is JsonValue v && v.TryGetValue<bool>(out var b) && b, Secret = secret,
    };
}

/// <summary>
/// A place under a saved connection (docs/remote-storage-design.md §1, §9 "StorageLocation"): the connection's id, and
/// under it a folder (WebDAV) or a bucket and prefix (S3). One connection serves several locations (Send to phone's inbox
/// now; the side bar's remote folders later). The connection itself holds where the service is and as whom.
/// </summary>
public sealed record StorageLocation(string ConnectionId, string Bucket, string Folder)
{
    /// <summary>The connection with this location's bucket and folder: what a <see cref="StorageClient"/> is made from.</summary>
    public StorageConnection On(StorageConnection connection) =>
        (connection with { Bucket = connection.Kind == StorageKind.S3 ? (Bucket ?? "").Trim() : "", Folder = StorageConnection.NormalizeFolder(Folder) }).Normalized();

    public JsonObject ToJson() => new() { ["connection"] = ConnectionId, ["bucket"] = Bucket ?? "", ["folder"] = StorageConnection.NormalizeFolder(Folder) };

    public static StorageLocation? FromJson(JsonNode? node) => node is JsonObject o && (string?)o["connection"] is { Length: > 0 } id
        ? new StorageLocation(id, (string?)o["bucket"] ?? "", (string?)o["folder"] ?? "") : null;
}

/// <summary>An entry of a folder: a file with its size, time and version tag (the server's ETag, as it gave it; null
/// when it gives none), or a folder.</summary>
public sealed record StorageEntry(string Name, long Size, DateTimeOffset? Modified, bool IsFolder, string? ETag = null)
{
    /// <summary>The file's version as the listing told it.</summary>
    public StorageVersion Version => new(ETag, Modified, Size);
}

public enum StorageError
{
    /// <summary>The address is not one this app talks to (plain http off the local network, not http(s) at all).</summary>
    InsecureAddress,
    BadAddress,
    /// <summary>No answer: the name does not resolve, nothing listens, the network is down, a time-out.</summary>
    Unreachable,
    /// <summary>The TLS handshake failed (a self-signed or expired certificate).</summary>
    Tls,
    /// <summary>Wrong user name or password, access key or secret.</summary>
    Unauthorized,
    /// <summary>Signed in, but not allowed there.</summary>
    Forbidden,
    /// <summary>The bucket, or the folder the root is under, is not there.</summary>
    NotFound,
    /// <summary>S3: the bucket is in another region (the answer names it in <see cref="StorageException.Detail"/>).</summary>
    WrongRegion,
    /// <summary>The server answered something this client cannot use (not WebDAV, a login page, an error of its own).</summary>
    Unexpected,
    /// <summary>The server refuses requests for now (503, 429): most likely too many of them - Jianguoyun allows a free
    /// account about 600 in 30 minutes and answers 503 beyond (2026-12-04). <see cref="StorageException.RetryAfter"/> says
    /// how long; no request goes to that server before then (<see cref="StorageClient"/>'s back-off).</summary>
    Busy,
    /// <summary>Reached, and an upload cut off part way (the connection reset or ended while the body went, or its time ran
    /// out): <see cref="StorageException.Sent"/> of <see cref="StorageException.Total"/> bytes had gone. Not "can't connect"
    /// (2026-12-05, Transfer.Classify).</summary>
    Interrupted,
    /// <summary>423: the file is locked by another program on the server; asked again later (docs/remote-tree-design.md §4).</summary>
    Locked,
    /// <summary>507, S3 QuotaExceeded: the server's space is used up. Not retried by itself.</summary>
    NoSpace,
    /// <summary>413, S3 EntityTooLarge: the file is larger than the server takes. Not retried by itself.</summary>
    TooLarge,
    /// <summary>The server sent the request elsewhere (3xx) and it was not followed: another host, or a write.
    /// <see cref="StorageException.Detail"/> is the host it named (never with a user name or secret).</summary>
    Redirected,
    /// <summary>A read answered with something that is not the file (a Wi-Fi login page, an HTML error page).</summary>
    NotAFile,
    /// <summary>S3 RequestTimeTooSkewed after the clock was corrected once: this computer's time is far off.</summary>
    ClockSkew,
    /// <summary>A rename's or new folder's target is there already: nothing was replaced.</summary>
    Exists,
    /// <summary>More objects than an operation takes on at once (an S3 folder rename over its cap).</summary>
    TooMany,
}

public sealed class StorageException(StorageError kind, string message, int status = 0, string? detail = null, Exception? inner = null,
    TimeSpan? retryAfter = null) : Exception(message, inner)
{
    public StorageError Kind { get; } = kind;
    /// <summary><see cref="StorageError.Busy"/>: how long until the server is asked again.</summary>
    public TimeSpan? RetryAfter { get; } = retryAfter;
    /// <summary>The HTTP status, 0 when there was no answer.</summary>
    public int Status { get; } = status;
    /// <summary>The server's own code or the region it named, when it gave one; "timeout" when it did not answer in time.</summary>
    public string? Detail { get; } = detail;
    /// <summary>The step of a self-check (<see cref="StorageClient.Test"/>) that failed: PROPFIND, MKCOL, PUT, GET, LIST, DELETE.</summary>
    public string? Step { get; init; }
    /// <summary><see cref="StorageError.Unreachable"/>: the host and port that were tried (never a user name or secret).</summary>
    public string? Server { get; init; }
    /// <summary><see cref="StorageError.Unreachable"/> with "timeout": how long it was waited for.</summary>
    public TimeSpan? Waited { get; init; }
    /// <summary><see cref="StorageError.Interrupted"/>: the bytes of the body handed to the connection, and all of them.</summary>
    public long Sent { get; init; }
    public long Total { get; init; }
    /// <summary>An operation over several files that stopped part way (an S3 folder moved object by object): the paths
    /// done before it failed. Null when nothing of the kind.</summary>
    public IReadOnlyList<string>? Done { get; init; }

    /// <summary>The host and port of an address, as said to the reader and logged.</summary>
    public static string ServerOf(string? url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var u) ? $"{u.Host}:{u.Port}" : url ?? "";

    /// <summary>No answer from the server within <paramref name="waited"/> (a test's own limit, a connection that never
    /// completes its TLS handshake).</summary>
    public static StorageException NoAnswer(string server, TimeSpan waited, Exception? inner = null) =>
        new(StorageError.Unreachable, $"no answer from {server} in {(int)Math.Round(waited.TotalSeconds)} s", 0, "timeout", inner) { Server = server, Waited = waited };
}

/// <summary>The time a test took and what it found.</summary>
public sealed record StorageTestResult(TimeSpan Elapsed, bool FolderCreated);

/// <summary>
/// Files under the connection's root, by "/"-separated paths relative to it ("objects/x.tlm"; a folder ends in "/").
/// Every method is safe to repeat: deleting what is not there, creating a folder that is there, are not errors.
/// </summary>
public abstract class StorageClient
{
    protected readonly HttpClient Http;
    public StorageConnection Connection { get; }

    protected StorageClient(HttpClient http, StorageConnection connection)
    {
        Http = http;
        Connection = connection.Normalized();
        if (!Uri.TryCreate(Connection.Url, UriKind.Absolute, out var uri) || (uri.Scheme != "https" && uri.Scheme != "http"))
            throw new StorageException(StorageError.BadAddress, "not an http(s) address: " + Connection.Url);
        if (!PlainHttp.Allowed(uri))
            throw new StorageException(StorageError.InsecureAddress, "plain http only to the local network: " + uri.Host);
    }

    public static StorageClient Create(HttpClient http, StorageConnection connection) =>
        connection.Kind == StorageKind.WebDav ? new WebDavClient(http, connection) : new S3Client(http, connection);

    /// <summary>The folder's entries (folder "" is the root, else ends in "/"); empty when the folder is not there.</summary>
    public abstract Task<IReadOnlyList<StorageEntry>> List(string folder, CancellationToken ct = default);

    /// <summary>A file's bytes, or null when it is not there.</summary>
    public abstract Task<byte[]?> Get(string path, CancellationToken ct = default);

    /// <summary>Writes a file whole (replacing one of the name); WebDAV's missing folders are made first.</summary>
    public abstract Task Put(string path, byte[] data, CancellationToken ct = default);

    /// <summary>The same, sent as <paramref name="contentType"/> rather than application/octet-stream: a picture uploaded
    /// for a document (image/png) is shown by a browser that opens its address, not downloaded.</summary>
    public virtual Task Put(string path, byte[] data, string contentType, CancellationToken ct = default) => Put(path, data, ct);

    /// <summary>
    /// Written only if nothing of the name is there (If-None-Match: *): false when something already was, which is left
    /// as it is. A server that does not take the condition (501, or 400 NotImplemented) gets a plain write instead.
    /// For files whose name carries their content's hash (pictures): one that is there holds the same picture, and a
    /// different one is never written over (the user, 2026-12-04: two PCs pasting "image.png" into one folder).
    /// </summary>
    public virtual async Task<bool> PutNew(string path, byte[] data, string contentType, CancellationToken ct = default)
    {
        await Put(path, data, contentType, ct);
        return true;
    }

    /// <summary>Deletes a file; one not there is no error.</summary>
    public abstract Task Delete(string path, CancellationToken ct = default);

    /// <summary>Deletes a folder and all in it (S3: every key under the prefix).</summary>
    public abstract Task DeleteFolder(string folder, CancellationToken ct = default);

    /// <summary>Renames a file (WebDAV MOVE; S3 a copy then a delete, not atomic), replacing one at the target.</summary>
    public abstract Task Move(string from, string to, CancellationToken ct = default);

    /// <summary>Makes the folder and those above it, up to the root (WebDAV MKCOL; nothing on S3); true if one was made.</summary>
    public abstract Task<bool> CreateFolder(string folder, CancellationToken ct = default);

    /// <summary>The folder made only if it is not there (WebDAV: one PROPFIND when it is); true if one was made.</summary>
    public virtual Task<bool> EnsureFolder(string folder, CancellationToken ct = default) => CreateFolder(folder, ct);

    // ----------------------------------------------------------------------------------------------------------------
    // Remote documents (docs/remote-tree-design.md): versions, conditional writes, a page of a folder, renames that never
    // replace. The defaults serve clients that only keep an inbox (the tests' in-memory ones); WebDAV and S3 override all.

    /// <summary>A file's bytes and the version they are (the answer's ETag, Last-Modified and length), or null when it is
    /// not there. Asked past caches (Cache-Control: no-cache) and unencoded (Accept-Encoding: identity: a compressed
    /// answer's ETag is not the file's). <paramref name="sizeHint"/>: the size the listing gave, for the time limit.
    /// An HTML page where a file was asked for (a Wi-Fi login page) is <see cref="StorageError.NotAFile"/>.</summary>
    public virtual async Task<StorageFile?> GetFile(string path, long sizeHint = 0, CancellationToken ct = default) =>
        await Get(path, ct) is { } data ? new StorageFile(data, new StorageVersion(null, null, data.Length), null) : null;

    /// <summary>One file's version without its bytes (WebDAV PROPFIND depth 0, S3 HEAD); null when it is not there.</summary>
    public virtual Task<StorageVersion?> Stat(string path, CancellationToken ct = default) =>
        throw new NotSupportedException("no single-file query on this storage");

    /// <summary>
    /// Writes a file whole on a condition: <see cref="StorageCondition.IfMatch"/> only over the version given (412 when
    /// the file changed since - <see cref="StorageWrite.Changed"/>), <see cref="StorageCondition.IfNoneMatch"/> only when
    /// nothing of the name is there. Nothing is written plainly in place of a condition the server refuses:
    /// <see cref="StorageWrite.ConditionNotSupported"/> says so and the caller decides. WebDAV's missing folders are made.
    /// </summary>
    public virtual async Task<StorageWriteResult> PutIf(string path, byte[] data, string contentType, StorageCondition condition, CancellationToken ct = default)
    {
        if (condition.Kind == StorageConditionKind.None) { await Put(path, data, contentType, ct); return new StorageWriteResult(StorageWrite.Written, new StorageVersion(null, null, data.Length)); }
        if (condition.Kind == StorageConditionKind.IfNoneMatch)
            return await PutNew(path, data, contentType, ct) ? new StorageWriteResult(StorageWrite.Written, new StorageVersion(null, null, data.Length)) : new StorageWriteResult(StorageWrite.Changed, null);
        throw new NotSupportedException("no conditional write on this storage");
    }

    /// <summary>A page of a folder's entries: at most <paramref name="max"/> (S3 pages of up to 1000; WebDAV answers a
    /// folder whole in one request, so its page is all of it) and the token for the next page, null at the end.
    /// <paramref name="deep"/>: everything under the folder at any depth, as paths relative to it (S3 only: one prefix
    /// listing; WebDAV is walked level by level by the caller - Jianguoyun refuses Depth: infinity).</summary>
    public virtual async Task<StorageListPage> ListPage(string folder, string? next, int max = 1000, bool deep = false, CancellationToken ct = default)
    {
        if (deep) throw new NotSupportedException("no deep listing on this storage");
        return new StorageListPage(await List(folder, ct), null);
    }

    /// <summary>A new folder the user asked for, one level (its parent is there): WebDAV MKCOL, S3 an empty "name/" object
    /// (how a bucket shows an empty folder). False when one of the name is there already (nothing changed).</summary>
    public virtual Task<bool> MakeFolder(string folder, CancellationToken ct = default) => CreateFolder(folder, ct);

    /// <summary>
    /// Renames or moves a file without ever replacing one at the target: false when something is there already (WebDAV
    /// MOVE with Overwrite: F; S3 asks first, copies, checks the copy's size and only then deletes the source). A change
    /// of case only goes through a temporary name (servers and this PC's disk that do not tell cases apart).
    /// </summary>
    public virtual async Task<bool> Rename(string from, string to, CancellationToken ct = default)
    {
        await Move(from, to, ct);
        return true;
    }

    /// <summary>Renames or moves a folder and all in it, never onto one that is there (false then). S3 moves object by
    /// object, at most <paramref name="maxObjects"/> (<see cref="StorageError.TooMany"/> beyond, nothing done); one failing
    /// part way throws with <see cref="StorageException.Done"/> naming the objects already moved.</summary>
    public virtual Task<bool> RenameFolder(string from, string to, int maxObjects = 200, CancellationToken ct = default) =>
        throw new NotSupportedException("no folder rename on this storage");

    /// <summary>The time limits of docs/remote-tree-design.md §4 (the HttpClient's own limit is set long for the remote
    /// files' client, so these govern): a listing 20 s, a transfer 30 s and a second per 50 kB, anything else 20 s.</summary>
    public static class Limits
    {
        public static readonly TimeSpan List = TimeSpan.FromSeconds(20);
        public static readonly TimeSpan Small = TimeSpan.FromSeconds(20);
        public static TimeSpan Transfer(long bytes) => TimeSpan.FromSeconds(30 + Math.Max(0, bytes) / (50 * 1024));
    }

    /// <summary>
    /// What a location's server does with versions (docs/remote-tree-design.md §4.1), tried once on a temporary file in
    /// <paramref name="folder"/> and removed again: written only if new (If-None-Match: *) and again (412 expected), with
    /// a wrong If-Match (412 expected), with the right one (2xx expected), read back and compared, its version asked both
    /// ways. Seven or eight requests. The answer: <see cref="VersionMode.Reliable"/>, <see cref="VersionMode.CompareBeforeWrite"/>
    /// or <see cref="VersionMode.ReadOnly"/> (only advised: what was written did not read back the same).
    /// </summary>
    public async Task<StorageProbeResult> ProbeVersions(string folder, CancellationToken ct = default)
    {
        var f = StorageConnection.NormalizeFolder(folder);
        var name = f + ".remote-probe-" + Guid.NewGuid().ToString("N")[..10] + ".tmp";
        byte[] Body(string what) => System.Text.Encoding.UTF8.GetBytes("version probe " + what + " " + DateTimeOffset.UtcNow.ToString("O", CultureInfo.InvariantCulture));
        var notes = new List<string>();
        var r = new StorageProbeResult();
        try
        {
            var a = Body("a");
            var first = await PutIf(name, a, "text/plain", StorageCondition.IfNoneMatch, ct);
            byte[]? current = a;
            if (first.Outcome == StorageWrite.ConditionNotSupported)
            {
                notes.Add("If-None-Match refused");
                r = r with { IgnoresIfNoneMatch = true };
                await Put(name, a, "text/plain", ct);
            }
            else if (first.Outcome == StorageWrite.Changed) throw new StorageException(StorageError.Unexpected, "a new file's name was taken: " + name);
            r = r with { PutGivesETag = first.Version?.ETag != null };
            var again = await PutIf(name, Body("a2"), "text/plain", StorageCondition.IfNoneMatch, ct);
            if (again.Outcome != StorageWrite.Changed) { notes.Add("If-None-Match ignored"); r = r with { IgnoresIfNoneMatch = true }; }
            if (again.Outcome == StorageWrite.Written) current = null; // replaced: read back from the server below
            var stat = await Stat(name, ct);
            r = r with { HasETag = stat?.ETag != null || first.Version?.ETag != null, HasModified = stat?.Modified != null, WeakETag = stat?.ETag?.StartsWith("W/", StringComparison.Ordinal) == true };
            var wrong = await PutIf(name, Body("b"), "text/plain", StorageCondition.IfMatch("\"probe-not-this-version\""), ct);
            if (wrong.Outcome == StorageWrite.Written) { notes.Add("If-Match ignored"); r = r with { IgnoresIfMatch = true }; stat = await Stat(name, ct); current = null; }
            if (r.HasETag && stat?.ETag is { } etag)
            {
                var c = Body("c");
                var right = await PutIf(name, c, "text/plain", StorageCondition.IfMatch(etag), ct);
                if (right.Outcome == StorageWrite.Written) { current = c; r = r with { IfMatchWorks = !r.IgnoresIfMatch }; }
                else notes.Add("If-Match with the file's own ETag refused (" + right.Outcome + ")");
            }
            var back = await GetFile(name, 0, ct);
            var afterStat = await Stat(name, ct);
            r = r with
            {
                ReadsBack = back != null && (current == null || back.Data.AsSpan().SequenceEqual(current)),
                ETagsAgree = back?.Version.ETag == null || afterStat?.ETag == null || back.Version.ETag == afterStat.ETag,
            };
            if (!r.ETagsAgree) notes.Add($"ETag of GET {back?.Version.ETag} and of the query {afterStat?.ETag} differ");
            if (!r.ReadsBack) notes.Add("what was written did not read back the same");
        }
        finally
        {
            try { await Delete(name, CancellationToken.None); } catch (StorageException) { }
        }
        var mode = !r.ReadsBack ? VersionMode.ReadOnly
            : r.HasETag && r.IfMatchWorks && !r.IgnoresIfMatch && r.ETagsAgree && !r.WeakETag ? VersionMode.Reliable
            : VersionMode.CompareBeforeWrite;
        return r with { Mode = mode, Notes = string.Join("; ", notes) };
    }

    /// <summary>
    /// The connection tried as it will be used, in a folder of its own under the chosen one (2026-12-04: a self-check
    /// that says which step failed): the chosen folder made if it is not there, a folder made in it (WebDAV), a small file
    /// written there, read back and compared, the folder listed, and all of it removed. Six requests on WebDAV, four or
    /// five on S3 - services count them (Jianguoyun: about 600 in 30 minutes). Throws a <see cref="StorageException"/>
    /// whose <see cref="StorageException.Step"/> names the step (PROPFIND, MKCOL, PUT, GET, LIST, DELETE).
    /// </summary>
    public async Task<StorageTestResult> Test(CancellationToken ct = default)
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        // Made only when it is not there: a test run again (and again) asks once whether it is (2026-12-04: a WebDAV with
        // a request limit saw MKCOL for every level of the folder at each test).
        var created = await Step("PROPFIND", () => EnsureFolder("", ct));
        var folder = "tlm-check-" + Guid.NewGuid().ToString("N")[..10] + "/";
        var name = folder + "probe.tmp";
        var probe = System.Text.Encoding.UTF8.GetBytes("typeleaf storage test " + DateTimeOffset.UtcNow.ToString("O", CultureInfo.InvariantCulture));
        var isDav = this is WebDavClient;
        if (isDav) await Step("MKCOL", () => CreateFolder(folder, ct));
        try
        {
            await Step("PUT", async () => { await Put(name, probe, ct); return true; });
            var back = await Step("GET", () => Get(name, ct));
            if (back == null || !back.AsSpan().SequenceEqual(probe))
                throw new StorageException(StorageError.Unexpected, "a file written could not be read back the same") { Step = "GET" };
            var listed = await Step("LIST", () => List(folder, ct));
            if (!listed.Any(e => e.Name == "probe.tmp"))
            {
                // S3 may list a new object a moment later (eventual consistency): asked once more; WebDAV lists at once.
                if (isDav) throw new StorageException(StorageError.Unexpected, "a file written does not show in its folder's list") { Step = "LIST" };
                await Task.Delay(1000, ct);
                await Step("LIST", () => List(folder, ct));
            }
        }
        finally
        {
            // One request on WebDAV (the folder and what is in it), the object on S3.
            try { if (isDav) await DeleteFolder(folder, CancellationToken.None); else await Delete(name, CancellationToken.None); }
            catch (StorageException) { }
        }
        return new StorageTestResult(clock.Elapsed, created);
    }

    /// <summary>A step of <see cref="Test"/>: its failure says which.</summary>
    static async Task<T> Step<T>(string step, Func<Task<T>> action)
    {
        try { return await action(); }
        catch (StorageException e) when (e.Step == null)
        {
            throw new StorageException(e.Kind, e.Message, e.Status, e.Detail, e, e.RetryAfter) { Server = e.Server, Waited = e.Waited, Step = step };
        }
    }

    /// <summary>How long a server that said 503 or 429 without a Retry-After is left alone.</summary>
    public static readonly TimeSpan DefaultBackOff = TimeSpan.FromSeconds(60);

    // Per server (scheme, host and port): until when it is not asked again, and what it said. Shared by every client of
    // the process - the dialog's watcher, a send, the clean-up - so one refusal stops them all, not only the one that met it.
    static readonly System.Collections.Concurrent.ConcurrentDictionary<string, (DateTimeOffset Until, int Status)> backOff = new();

    static string ServerOf(Uri? uri) => uri == null ? "" : uri.GetLeftPart(UriPartial.Authority).ToLowerInvariant();

    /// <summary>The time left before this connection's server is asked again (zero when it may be now).</summary>
    public TimeSpan BackOffLeft(DateTimeOffset? now = null) =>
        backOff.TryGetValue(ServerOf(Uri.TryCreate(Connection.Url, UriKind.Absolute, out var u) ? u : null), out var b) && b.Until > (now ?? DateTimeOffset.UtcNow)
            ? b.Until - (now ?? DateTimeOffset.UtcNow) : TimeSpan.Zero;

    /// <summary>Forgets every server's back-off (the tests).</summary>
    public static void ClearBackOff() => backOff.Clear();

    /// <summary>The wait a 503 or 429 asks for: its Retry-After (seconds or a date), else <see cref="DefaultBackOff"/>;
    /// at least 5 seconds and at most an hour.</summary>
    public static TimeSpan RetryAfterOf(HttpResponseMessage response, DateTimeOffset now)
    {
        var wait = response.Headers.RetryAfter is { } r
            ? r.Delta ?? (r.Date is { } date ? date - now : DefaultBackOff)
            : DefaultBackOff;
        return wait < TimeSpan.FromSeconds(5) ? TimeSpan.FromSeconds(5) : wait > TimeSpan.FromHours(1) ? TimeSpan.FromHours(1) : wait;
    }

    /// <summary>
    /// The connection alone, before any location is chosen (Settings > Cloud storage's Test connection): signed in at the
    /// service - WebDAV a PROPFIND (depth 0) of its address, S3 the list of buckets. Nothing is written. An S3 key limited
    /// to one bucket may not list them (403 AccessDenied): signed in all the same; its bucket is tested where it is used.
    /// </summary>
    public static async Task<TimeSpan> TestAccount(HttpClient http, StorageConnection connection, CancellationToken ct = default)
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var c = connection.Normalized();
        if (c.Kind == StorageKind.WebDav) await new WebDavClient(http, c with { Folder = "" }).EnsureFolderExists("", ct);
        else await new S3Client(http, c with { Bucket = "", Folder = "" }).ListBuckets(ct);
        return clock.Elapsed;
    }

    /// <summary>A request sent, network failures told as <see cref="StorageException"/>s. A server that said 503 or 429 is
    /// not asked again before the time it gave (or a minute): until then every request fails at once as
    /// <see cref="StorageError.Busy"/>, without going out.</summary>
    protected async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct, TimeSpan? limit)
    {
        if (limit is not { } l) return await SendAsync(request, ct);
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(l);
        var clock = System.Diagnostics.Stopwatch.StartNew();
        HttpResponseMessage response;
        try { response = await SendAsync(request, cts.Token); }
        catch (OperationCanceledException e) when (!ct.IsCancellationRequested)
        {
            var server = request.RequestUri is { } at ? $"{at.Host}:{at.Port}" : "";
            // An upload whose time ran out while its body went: cut off, not "no answer" (Transfer.Classify).
            if (request.Content is CountedContent body && body.Sent > 0)
                throw new StorageException(StorageError.Interrupted, $"the upload to {server} ran out of its {(int)l.TotalSeconds} s after {body.Sent} of {body.Length} bytes", 0, "timeout", e)
                { Server = server, Sent = body.Sent, Total = body.Length, Waited = clock.Elapsed };
            throw StorageException.NoAnswer(server, clock.Elapsed, e);
        }
        return await Redirected(request, response, ct, l);
    }

    /// <summary>Whether a 3xx may be followed once by this client (WebDAV: a read, http to https on the same host or a 307/308
    /// to the same scheme, host and port;
    /// S3's signature names the host and path, so never).</summary>
    protected virtual bool FollowsRedirects => false;

    static readonly HashSet<string> reads = new(StringComparer.OrdinalIgnoreCase) { "GET", "HEAD", "PROPFIND", "OPTIONS" };

    /// <summary>
    /// A redirect the remote files' client sees (it does not follow them itself: docs/remote-tree-design.md §4.1): a read
    /// sent once more to the same host when it only moved from http to https, or to the same origin when it said 307/308,
    /// the credentials never to another host, port or scheme; anything else <see cref="StorageError.Redirected"/> naming where it pointed. Clients that let
    /// HttpClient follow redirects never get here with one.
    /// </summary>
    async Task<HttpResponseMessage> Redirected(HttpRequestMessage request, HttpResponseMessage response, CancellationToken ct, TimeSpan limit)
    {
        var status = (int)response.StatusCode;
        if (status is not (301 or 302 or 303 or 307 or 308) || response.Headers.Location is not { } location || request.RequestUri is not { } from) return response;
        var to = location.IsAbsoluteUri ? location : new Uri(from, location);
        var sameHost = string.Equals(to.Host, from.Host, StringComparison.OrdinalIgnoreCase);
        // The same origin (scheme, host and port), or the same host moving from http to https at the same path: the
        // credentials already went to it in the clear, and now go over TLS checked against the same name. Anything else
        // - another port, https to http (the audit of 2026-12-23, L15: https://nas/dav/ to http://nas:8080/ sent the
        // password in the clear) - is not followed, so no request, and no Authorization, goes there.
        var sameOrigin = sameHost && to.Scheme == from.Scheme && to.Port == from.Port;
        var upgrade = sameHost && from.Scheme == "http" && to.Scheme == "https" && to.PathAndQuery == from.PathAndQuery;
        var path = Uri.UnescapeDataString(from.AbsolutePath);
        if (FollowsRedirects && PlainHttp.Allowed(to) && reads.Contains(request.Method.Method) && (upgrade || (sameOrigin && status is 307 or 308)))
        {
            response.Dispose();
            using var again = await StorageHttp.CopyOf(request);
            again.RequestUri = to;
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(limit);
            var second = await SendAsync(again, cts.Token);
            if ((int)second.StatusCode is 301 or 302 or 303 or 307 or 308)
            {
                var further = second.Headers.Location is { } l2 ? (l2.IsAbsoluteUri ? l2 : new Uri(to, l2)) : to;
                var code = (int)second.StatusCode;
                second.Dispose();
                throw new StorageException(StorageError.Redirected, $"{request.Method} {path}: redirected again ({code}) to {further.Scheme}://{further.Authority}", code, further.Scheme + "://" + further.Authority);
            }
            return second;
        }
        response.Dispose();
        throw new StorageException(StorageError.Redirected, $"{request.Method} {path}: {status} to {to.Scheme}://{to.Authority}{Uri.UnescapeDataString(to.AbsolutePath)}", status, to.Scheme + "://" + to.Authority);
    }

    protected async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        var server = ServerOf(request.RequestUri);
        var now = DateTimeOffset.UtcNow;
        if (backOff.TryGetValue(server, out var held) && held.Until > now)
        {
            Told(request, "not sent", 0, $"backing off {(int)(held.Until - now).TotalSeconds} s after {held.Status}");
            throw new StorageException(StorageError.Busy, $"{server} refused requests ({held.Status}); not asked again for {(int)(held.Until - now).TotalSeconds} s",
                held.Status, null, null, held.Until - now) { Server = request.RequestUri?.Host };
        }
        HttpResponseMessage response;
        // A request that may be sent twice (it changes nothing more the second time) is, once, on a new connection, when
        // the first got no answer: a kept-alive connection the server or a gateway dropped without a word is reused by
        // the pool and only fails at a time-out or a reset (2026-12-04, Jianguoyun: Test connection fine, Save then hung).
        try { response = await SendOnceAsync(request, ct); }
        catch (StorageException e) when (e.Kind is StorageError.Unreachable or StorageError.Interrupted && StorageHttp.Idempotent(request.Method) && !ct.IsCancellationRequested)
        {
            // Copied once it is needed (the body is still there: HttpClient leaves a request's content undisposed).
            var again = await StorageHttp.CopyOf(request);
            response = await SendOnceAsync(again, ct, "sent again on a new connection");
        }
        if ((int)response.StatusCode is 503 or 429)
        {
            var wait = RetryAfterOf(response, now);
            var status = (int)response.StatusCode;
            backOff[server] = (now + wait, status);
            // From now on this server gets at most a request a second (docs/remote-tree-design.md §0).
            StorageRequestBudget.For(Connection).Strict = true;
            response.Dispose();
            throw new StorageException(StorageError.Busy, $"{request.Method} {Uri.UnescapeDataString(request.RequestUri?.AbsolutePath ?? "")}: {status}, asked to wait {(int)wait.TotalSeconds} s",
                status, null, null, wait) { Server = request.RequestUri?.Host };
        }
        return response;
    }

    /// <summary>
    /// Where each request is told (the app's debug log): host, method, the path under the connection's address, the
    /// status or what went wrong, the time, and a retry or back-off - never a user name, password, key, query or full
    /// address (2026-12-04: a hang on hp left nothing to read). Null: not told.
    /// </summary>
    public static Action<string>? Trace { get; set; }

    void Told(HttpRequestMessage request, string outcome, long ms, string? note = null)
    {
        if (Trace is not { } trace) return;
        try
        {
            var root = Uri.TryCreate(Connection.Url, UriKind.Absolute, out var u) ? Uri.UnescapeDataString(u.AbsolutePath) : "/";
            string Under(Uri? address)
            {
                var p = Uri.UnescapeDataString(address?.AbsolutePath ?? "");
                if (root.Length > 1 && p.StartsWith(root, StringComparison.Ordinal)) p = p[root.Length..];
                return "/" + p.TrimStart('/');
            }
            // A MOVE's or COPY's destination, its path only (the user's 88: where a moved folder went was not in the log).
            var to = request.Headers.TryGetValues("Destination", out var d) && d.FirstOrDefault() is { } dest && Uri.TryCreate(dest, UriKind.Absolute, out var du)
                ? " to " + Under(du) : "";
            trace($"storage: {request.RequestUri?.Host}:{request.RequestUri?.Port} {request.Method} {Under(request.RequestUri)}{to} -> {outcome} in {ms} ms{(note != null ? " (" + note + ")" : "")}");
        }
        catch (Exception) { }
    }

    async Task<HttpResponseMessage> SendOnceAsync(HttpRequestMessage request, CancellationToken ct, string? note = null)
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        try
        {
            var response = await SendRawAsync(request, ct);
            Told(request, ((int)response.StatusCode).ToString(CultureInfo.InvariantCulture), clock.ElapsedMilliseconds, note);
            return response;
        }
        catch (Exception e)
        {
            Told(request, e is StorageException se ? se.Kind + (se.Detail != null ? "/" + se.Detail : "") : e is OperationCanceledException ? "cancelled" : e.GetType().Name, clock.ElapsedMilliseconds, note);
            throw;
        }
    }

    async Task<HttpResponseMessage> SendRawAsync(HttpRequestMessage request, CancellationToken ct)
    {
        var server = request.RequestUri is { } at ? $"{at.Host}:{at.Port}" : "";
        var clock = System.Diagnostics.Stopwatch.StartNew();
        // Sent from the thread pool: what HttpClient does before its first await - the system proxy's lookup (WPAD, a PAC
        // script), which can take seconds - ran on the caller's thread, a window's UI thread when a dialog awaits it.
        try { return await Task.Run(() => Http.SendAsync(request, HttpCompletionOption.ResponseContentRead, ct), ct); }
        // Cancelled by the caller (a test's limit, its Stop): theirs to say.
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        // Reached, and the upload cut off part way (reset, ended, or its time out while the body went): not "no answer"
        // (2026-12-05) - how far it got, and try again.
        catch (Exception ex) when (request.Content is CountedContent body && ex is HttpRequestException or IOException or SocketException or OperationCanceledException
            && Transfer.Classify(ex, body.Sent) == TransferFailure.Interrupted)
        {
            var sent = body.Sent;
            throw new StorageException(StorageError.Interrupted, $"the upload to {server} was cut off after {sent} of {body.Length} bytes in {(int)clock.Elapsed.TotalSeconds} s: {Find<SocketException>(ex)?.Message ?? ex.Message}", 0, null, ex)
            { Server = server, Sent = sent, Total = body.Length };
        }
        // The connection's or the client's time-out: a server that accepts the connection and never answers (2026-12-04:
        // a TLS port that never completed the handshake left Add cloud storage "testing" for minutes, then an IOException
        // nothing caught).
        catch (Exception ex) when (ex is OperationCanceledException || Find<TimeoutException>(ex) != null)
        {
            throw StorageException.NoAnswer(server, clock.Elapsed, ex);
        }
        // An answer larger than the client takes (StorageHttp.MaxResponseBytes, MaxFileBytes): not read further.
        catch (HttpRequestException ex) when (ex.HttpRequestError == HttpRequestError.ConfigurationLimitExceeded)
        {
            throw new StorageException(StorageError.TooLarge, $"{request.Method} {Uri.UnescapeDataString(request.RequestUri?.AbsolutePath ?? "")}: the answer from {server} is larger than {Http.MaxResponseContentBufferSize / (1024 * 1024)} MB", 0, "answer", ex) { Server = server };
        }
        catch (HttpRequestException ex) when (Find<AuthenticationException>(ex) != null)
        {
            // Detail: what was wrong with it (StorageHttp): "chain" (no intermediate certificate sent), "name", ...
            var fault = StorageHttp.CertificateFault(request.RequestUri?.IdnHost ?? "");
            throw new StorageException(StorageError.Tls, "the server's certificate was not accepted" + (fault != null ? $" ({fault})" : "") + ": " + Find<AuthenticationException>(ex)!.Message, 0, fault, ex);
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or SocketException)
        {
            throw new StorageException(StorageError.Unreachable, "no answer from " + server + ": " + (Find<SocketException>(ex)?.Message ?? ex.Message), 0, null, ex) { Server = server };
        }
    }

    static T? Find<T>(Exception? ex) where T : Exception
    {
        for (; ex != null; ex = ex.InnerException) if (ex is T t) return t;
        return null;
    }

    /// <summary>An answer that is not a success, as the error it is.</summary>
    protected static StorageException Failure(HttpStatusCode status, string what, string? code = null, string? message = null)
    {
        var kind = (int)status switch
        {
            401 => StorageError.Unauthorized,
            403 => StorageError.Forbidden,
            404 or 409 or 410 => StorageError.NotFound,
            301 or 307 or 400 when code is "PermanentRedirect" or "AuthorizationHeaderMalformed" or "IllegalLocationConstraintException" => StorageError.WrongRegion,
            423 => StorageError.Locked,
            507 => StorageError.NoSpace,
            413 => StorageError.TooLarge,
            301 or 302 or 303 or 307 or 308 => StorageError.Redirected,
            _ => StorageError.Unexpected,
        };
        if (code is "QuotaExceeded" or "XMinioStorageFull" or "StorageFull" or "InsufficientStorage") kind = StorageError.NoSpace;
        if (code is "EntityTooLarge") kind = StorageError.TooLarge;
        if (code is "RequestTimeTooSkewed") kind = StorageError.ClockSkew;
        // S3 says "403" for a wrong secret too: the code tells them apart.
        if (code is "SignatureDoesNotMatch" or "InvalidAccessKeyId" or "InvalidToken" or "ExpiredToken") kind = StorageError.Unauthorized;
        if (code is "NoSuchBucket") kind = StorageError.NotFound;
        return new StorageException(kind, $"{what}: {(int)status}{(code != null ? " " + code : "")}{(string.IsNullOrEmpty(message) ? "" : " - " + message)}", (int)status, code);
    }

    /// <summary>A content type as given, parameters too ("text/markdown; charset=utf-8": the constructor refused them, and
    /// every upload of a remote document failed, E2E job 1174); application/octet-stream for one that does not parse.</summary>
    public static System.Net.Http.Headers.MediaTypeHeaderValue MediaType(string contentType) =>
        System.Net.Http.Headers.MediaTypeHeaderValue.TryParse(contentType, out var parsed) ? parsed : new System.Net.Http.Headers.MediaTypeHeaderValue("application/octet-stream");

    /// <summary>Each segment URI-encoded (RFC 3986 unreserved characters kept), the slashes between them kept.</summary>
    public static string EncodePath(string path) => string.Join("/", path.Split('/').Select(Uri.EscapeDataString));

    protected static DateTimeOffset? ParseTime(string? text) =>
        DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var t) ? t : null;
}

/// <summary>Which addresses may be plain http (protocol §7.0): the local network only; https anywhere.</summary>
public static class PlainHttp
{
    static readonly (IPAddress Network, int Bits)[] Local =
    [
        (IPAddress.Parse("127.0.0.0"), 8), (IPAddress.Parse("10.0.0.0"), 8), (IPAddress.Parse("100.64.0.0"), 10),
        (IPAddress.Parse("172.16.0.0"), 12), (IPAddress.Parse("192.168.0.0"), 16), (IPAddress.Parse("169.254.0.0"), 16),
        (IPAddress.Parse("fc00::"), 7), (IPAddress.Parse("fe80::"), 10),
    ];

    public static bool Allowed(Uri uri)
    {
        if (uri.Scheme == "https") return true;
        if (uri.Scheme != "http") return false;
        var host = uri.Host.Trim('[', ']').ToLowerInvariant();
        if (host == "localhost" || host.EndsWith(".local", StringComparison.Ordinal)) return true;
        if (!IPAddress.TryParse(host, out var ip)) return false;
        if (IPAddress.IPv6Loopback.Equals(ip)) return true;
        return Local.Any(n => InNetwork(ip, n.Network, n.Bits));
    }

    static bool InNetwork(IPAddress ip, IPAddress network, int bits)
    {
        var a = ip.GetAddressBytes();
        var b = network.GetAddressBytes();
        if (a.Length != b.Length) return false;
        for (var i = 0; i < bits; i++)
        {
            var mask = 0x80 >> (i % 8);
            if ((a[i / 8] & mask) != (b[i / 8] & mask)) return false;
        }
        return true;
    }
}

/// <summary>
/// The HTTP client storage uses: certificates checked as always (nothing is let through that Windows would refuse), but
/// what was wrong with one is kept per server, so a failed handshake can say why - a chain the server sent without its
/// intermediate certificate (2026-12-04: a NAS serving its wildcard certificate alone), a name that does not
/// match (an IP address against a certificate for a name), or another fault (expired, self-signed).
/// </summary>
public static class StorageHttp
{
    static readonly System.Collections.Concurrent.ConcurrentDictionary<string, string> certificateFaults = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>A client whose requests end after <paramref name="timeout"/>, and whose connections - TCP and the TLS
    /// handshake - after <paramref name="connectTimeout"/> (10 s when not given): a server that takes the connection and
    /// never answers is given up on, not waited for (the system's own limit is minutes).</summary>
    /// <remarks>The app's one HTTP configuration (the user, 2026-12-04): storage, the relay, the uploaders, the update
    /// check, HedgeDoc and web pictures all make their clients here; <paramref name="configure"/> adds a client's own
    /// (no redirects, cookies, decompression).</remarks>
    /// <remarks>An answer larger than <paramref name="maxResponseBytes"/> (<see cref="MaxResponseBytes"/> when not given)
    /// is not read further: every answer is read whole into memory, and the default limit (2 GB) let a server - or a web
    /// picture's - send without end (the audit of 2026-12-23, L17). Storage says it as <see cref="StorageError.TooLarge"/>.</remarks>
    public static HttpClient Create(TimeSpan timeout, TimeSpan? connectTimeout = null, Action<SocketsHttpHandler>? configure = null, long maxResponseBytes = MaxResponseBytes)
    {
        var handler = new SocketsHttpHandler
        {
            ConnectTimeout = connectTimeout ?? TimeSpan.FromSeconds(10),
            // A kept-alive connection idle for a while is not trusted again, nor any after two minutes: some services and
            // gateways drop them without closing (Jianguoyun, 2026-12-04), and a request on one waits for nothing.
            PooledConnectionIdleTimeout = TimeSpan.FromSeconds(15),
            PooledConnectionLifetime = TimeSpan.FromMinutes(2),
        };
        configure?.Invoke(handler);
        handler.SslOptions.RemoteCertificateValidationCallback = (sender, certificate, chain, errors) =>
        {
            var host = (sender as System.Net.Security.SslStream)?.TargetHostName ?? "";
            if (errors == System.Net.Security.SslPolicyErrors.None) { certificateFaults.TryRemove(host, out _); return true; }
            certificateFaults[host] = (errors & System.Net.Security.SslPolicyErrors.RemoteCertificateNameMismatch) != 0 ? "name"
                : chain?.ChainStatus.Any(s => s.Status == System.Security.Cryptography.X509Certificates.X509ChainStatusFlags.PartialChain) == true ? "chain"
                : chain?.ChainStatus.Any(s => s.Status is System.Security.Cryptography.X509Certificates.X509ChainStatusFlags.NotTimeValid) == true ? "expired"
                : "untrusted";
            return false;
        };
        return new HttpClient(handler) { Timeout = timeout, MaxResponseContentBufferSize = maxResponseBytes };
    }

    /// <summary>The most an answer may be, by default: listings, the relay's and the inbox's objects, uploaders' and
    /// HedgeDoc's answers are far smaller.</summary>
    public const long MaxResponseBytes = 256L * 1024 * 1024;

    /// <summary>The most a remote file may be (opened, downloaded or copied whole in memory): 25 times the size above
    /// which opening one is asked first (RemoteDocuments.LargeFile, 20 MB).</summary>
    public const long MaxFileBytes = 512L * 1024 * 1024;

    /// <summary>
    /// The client for remote documents (docs/remote-tree-design.md §4): no redirects followed by HttpClient (the storage
    /// client decides: same host, reads only, credentials never elsewhere), no decompression (a compressed answer's ETag is
    /// not the file's), and a long overall limit - each request has its own (<see cref="StorageClient.Limits"/>), so a
    /// large file is not cut off at a fixed time.
    /// </summary>
    public static HttpClient CreateForFiles() => Create(TimeSpan.FromMinutes(30), null, h =>
    {
        h.AllowAutoRedirect = false;
        h.AutomaticDecompression = DecompressionMethods.None;
    }, MaxFileBytes);

    static readonly HashSet<string> idempotent = new(StringComparer.OrdinalIgnoreCase) { "GET", "HEAD", "PROPFIND", "MKCOL", "DELETE", "PUT", "OPTIONS" };

    /// <summary>A request that may be sent twice (it changes nothing more the second time).</summary>
    public static bool Idempotent(HttpMethod method) => idempotent.Contains(method.Method);

    /// <summary>The same request again (its body read into memory: these requests are small or already bytes).</summary>
    public static async Task<HttpRequestMessage> CopyOf(HttpRequestMessage request)
    {
        var copy = new HttpRequestMessage(request.Method, request.RequestUri) { Version = request.Version };
        foreach (var h in request.Headers) copy.Headers.TryAddWithoutValidation(h.Key, h.Value);
        if (request.Content is CountedContent counted)
            copy.Content = counted.Again(); // counted on, from nothing (Transfer)
        else if (request.Content != null)
        {
            var body = await request.Content.ReadAsByteArrayAsync();
            copy.Content = new ByteArrayContent(body);
            foreach (var h in request.Content.Headers) copy.Content.Headers.TryAddWithoutValidation(h.Key, h.Value);
        }
        return copy;
    }

    /// <summary>
    /// The app's way to send for clients that are not a <see cref="StorageClient"/> (the relay): from the thread pool (the
    /// system proxy's lookup before HttpClient's first await ran on a window's thread), and a request that may be repeated
    /// sent once more on a new connection when the first failed without an answer (a kept-alive connection dropped without
    /// a word) - not after the caller's own cancellation or the client's time-out.
    /// </summary>
    public static async Task<HttpResponseMessage> SendAsync(HttpClient http, HttpRequestMessage request, CancellationToken ct,
        HttpCompletionOption completion = HttpCompletionOption.ResponseContentRead)
    {
        try { return await Task.Run(() => http.SendAsync(request, completion, ct), ct); }
        catch (Exception ex) when (Idempotent(request.Method) && !ct.IsCancellationRequested && ex is HttpRequestException or IOException)
        {
            // Copied once it is needed (the body is still there: HttpClient leaves a request's content undisposed).
            using var again = await CopyOf(request);
            return await Task.Run(() => http.SendAsync(again, completion, ct), ct);
        }
    }

    /// <summary>What was wrong with the host's certificate at the last handshake that failed: name, chain, expired,
    /// untrusted; null when nothing was seen (another client, or the handshake failed before the certificate).</summary>
    public static string? CertificateFault(string host) => certificateFaults.TryGetValue(host, out var f) ? f : null;
}
