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

    public StorageConnection Normalized() => this with
    {
        Url = NormalizeUrl(Url, Kind), Folder = NormalizeFolder(Folder), User = User.Trim(), Bucket = Bucket.Trim(),
        Region = Region.Trim(),
    };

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

/// <summary>An entry of a folder: a file with its size and time, or a folder.</summary>
public sealed record StorageEntry(string Name, long Size, DateTimeOffset? Modified, bool IsFolder);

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
}

public sealed class StorageException(StorageError kind, string message, int status = 0, string? detail = null, Exception? inner = null)
    : Exception(message, inner)
{
    public StorageError Kind { get; } = kind;
    /// <summary>The HTTP status, 0 when there was no answer.</summary>
    public int Status { get; } = status;
    /// <summary>The server's own code or the region it named, when it gave one.</summary>
    public string? Detail { get; } = detail;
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

    /// <summary>Deletes a file; one not there is no error.</summary>
    public abstract Task Delete(string path, CancellationToken ct = default);

    /// <summary>Deletes a folder and all in it (S3: every key under the prefix).</summary>
    public abstract Task DeleteFolder(string folder, CancellationToken ct = default);

    /// <summary>Renames a file (WebDAV MOVE; S3 a copy then a delete, not atomic), replacing one at the target.</summary>
    public abstract Task Move(string from, string to, CancellationToken ct = default);

    /// <summary>Makes the folder and those above it, up to the root (WebDAV MKCOL; nothing on S3); true if one was made.</summary>
    public abstract Task<bool> CreateFolder(string folder, CancellationToken ct = default);

    /// <summary>
    /// The connection tried as it will be used: the root made if it is not there, a small file written, read back,
    /// listed and deleted. Throws a <see cref="StorageException"/> saying what failed.
    /// </summary>
    public async Task<StorageTestResult> Test(CancellationToken ct = default)
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var created = await CreateFolder("", ct);
        var name = "tlm-test-" + Guid.NewGuid().ToString("N")[..12] + ".tmp";
        var probe = System.Text.Encoding.UTF8.GetBytes("typeleaf storage test " + DateTimeOffset.UtcNow.ToString("O", CultureInfo.InvariantCulture));
        await Put(name, probe, ct);
        try
        {
            var back = await Get(name, ct);
            if (back == null || !back.AsSpan().SequenceEqual(probe))
                throw new StorageException(StorageError.Unexpected, "a file written could not be read back the same");
            var listed = await List("", ct);
            if (!listed.Any(e => e.Name == name))
                throw new StorageException(StorageError.Unexpected, "a file written does not show in its folder's list");
        }
        finally
        {
            try { await Delete(name, CancellationToken.None); } catch (StorageException) { }
        }
        return new StorageTestResult(clock.Elapsed, created);
    }

    /// <summary>A request sent, network failures told as <see cref="StorageException"/>s.</summary>
    protected async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        try { return await Http.SendAsync(request, HttpCompletionOption.ResponseContentRead, ct); }
        catch (HttpRequestException ex) when (Find<AuthenticationException>(ex) != null)
        {
            throw new StorageException(StorageError.Tls, "the server's certificate was not accepted: " + Find<AuthenticationException>(ex)!.Message, 0, null, ex);
        }
        catch (HttpRequestException ex)
        {
            throw new StorageException(StorageError.Unreachable, "no answer from " + request.RequestUri?.Authority + ": " + (Find<SocketException>(ex)?.Message ?? ex.Message), 0, null, ex);
        }
        catch (TaskCanceledException ex) when (!ct.IsCancellationRequested)
        {
            throw new StorageException(StorageError.Unreachable, "no answer from " + request.RequestUri?.Authority + " in time", 0, null, ex);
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
            _ => StorageError.Unexpected,
        };
        // S3 says "403" for a wrong secret too: the code tells them apart.
        if (code is "SignatureDoesNotMatch" or "InvalidAccessKeyId" or "InvalidToken" or "ExpiredToken") kind = StorageError.Unauthorized;
        if (code is "NoSuchBucket") kind = StorageError.NotFound;
        return new StorageException(kind, $"{what}: {(int)status}{(code != null ? " " + code : "")}{(string.IsNullOrEmpty(message) ? "" : " - " + message)}", (int)status, code);
    }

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
