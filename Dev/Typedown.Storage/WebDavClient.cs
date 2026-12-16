using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Xml.Linq;

namespace Typedown.Storage;

/// <summary>
/// WebDAV (RFC 4918) with basic authentication: PROPFIND (depth 1) to list, GET, PUT, DELETE, MOVE, MKCOL. No locks -
/// what the phone's inbox needs works on any server that keeps files (Nextcloud, a NAS, Apache, WsgiDAV, rclone). Remote
/// documents (docs/remote-tree-design.md) add ETags (getetag, the answers' ETag header), If-Match / If-None-Match on PUT,
/// a single file's PROPFIND (depth 0) and MOVE with Overwrite: F.
/// </summary>
public sealed class WebDavClient : StorageClient
{
    static readonly HttpMethod Propfind = new("PROPFIND"), Mkcol = new("MKCOL"), MoveMethod = new("MOVE");
    static readonly XNamespace Dav = "DAV:";
    const string PropfindBody = "<?xml version=\"1.0\" encoding=\"utf-8\"?><d:propfind xmlns:d=\"DAV:\"><d:prop><d:resourcetype/><d:getcontentlength/><d:getlastmodified/><d:getetag/></d:prop></d:propfind>";

    readonly AuthenticationHeaderValue auth;

    public WebDavClient(HttpClient http, StorageConnection connection) : base(http, connection)
    {
        auth = new AuthenticationHeaderValue("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes(Connection.User + ":" + Connection.Secret)));
    }

    /// <summary>The address of a path under the root: the connection's address, its folder and the path, each segment encoded.</summary>
    public Uri Address(string path) => new(Connection.Url + EncodePath(Connection.Folder + path));

    HttpRequestMessage Request(HttpMethod method, string path, HttpContent? content = null)
    {
        var r = new HttpRequestMessage(method, Address(path)) { Content = content };
        r.Headers.Authorization = auth;
        return r;
    }

    public override Task<IReadOnlyList<StorageEntry>> List(string folder, CancellationToken ct = default) => ListCore(folder, null, ct);

    async Task<IReadOnlyList<StorageEntry>> ListCore(string folder, TimeSpan? limit, CancellationToken ct)
    {
        using var request = Request(Propfind, folder, new StringContent(PropfindBody, Encoding.UTF8, "application/xml"));
        request.Headers.Add("Depth", "1");
        if (limit != null) request.Headers.CacheControl = new CacheControlHeaderValue { NoCache = true };
        using var response = await SendAsync(request, ct, limit);
        if (response.StatusCode == HttpStatusCode.NotFound) return [];
        var body = await response.Content.ReadAsStringAsync(ct);
        if ((int)response.StatusCode != 207) throw Failure(response.StatusCode, "listing " + Shown(folder));
        XDocument doc;
        try { doc = XDocument.Parse(body); }
        catch (System.Xml.XmlException) { throw new StorageException(StorageError.Unexpected, "listing " + Shown(folder) + ": the answer is not WebDAV", 207); }
        var own = Uri.UnescapeDataString(Address(folder).AbsolutePath).TrimEnd('/');
        var entries = new List<StorageEntry>();
        foreach (var r in doc.Root?.Elements(Dav + "response") ?? [])
        {
            if (EntryOf(r) is not { } e || e.Path == own || e.Path.Length == 0) continue;
            entries.Add(e.Entry);
        }
        return entries;
    }

    /// <summary>One &lt;response&gt; of a PROPFIND: its path (unescaped, no trailing "/") and the entry it describes.</summary>
    static (string Path, StorageEntry Entry)? EntryOf(XElement r)
    {
        var href = r.Element(Dav + "href")?.Value;
        if (href == null) return null;
        // A full address or a path (on Linux a bare path would parse as an absolute file: URI, escaped again).
        var isAddress = href.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || href.StartsWith("https://", StringComparison.OrdinalIgnoreCase);
        var path = Uri.UnescapeDataString(isAddress && Uri.TryCreate(href, UriKind.Absolute, out var abs) ? abs.AbsolutePath : href.Split('?')[0]).TrimEnd('/');
        // Only the props that came with 200 OK (a server lists the ones it does not have under 404).
        var prop = r.Elements(Dav + "propstat").Where(p => (p.Element(Dav + "status")?.Value ?? " 200 ").Contains(" 200 "))
            .Select(p => p.Element(Dav + "prop")).FirstOrDefault(p => p != null);
        var isFolder = prop?.Element(Dav + "resourcetype")?.Element(Dav + "collection") != null;
        long.TryParse(prop?.Element(Dav + "getcontentlength")?.Value, out var size);
        var etag = StorageVersion.Quoted(prop?.Element(Dav + "getetag")?.Value);
        return (path, new StorageEntry(path[(path.LastIndexOf('/') + 1)..], size, ParseTime(prop?.Element(Dav + "getlastmodified")?.Value), isFolder, isFolder ? null : etag));
    }

    public override async Task<StorageListPage> ListPage(string folder, string? next, int max = 1000, bool deep = false, CancellationToken ct = default)
    {
        // One PROPFIND answers the whole level (shown 1000 at a time by the tree); Depth: infinity is never sent.
        if (deep) throw new NotSupportedException("WebDAV folders are walked a level at a time");
        return new StorageListPage(await ListCore(StorageConnection.NormalizeFolder(folder), Limits.List, ct), null);
    }

    public override async Task<byte[]?> Get(string path, CancellationToken ct = default)
    {
        using var request = Request(HttpMethod.Get, path);
        using var response = await SendAsync(request, ct);
        if (response.StatusCode == HttpStatusCode.NotFound || response.StatusCode == HttpStatusCode.Gone) return null;
        if (!response.IsSuccessStatusCode) throw Failure(response.StatusCode, "reading " + Shown(path));
        return await response.Content.ReadAsByteArrayAsync(ct);
    }

    public override Task Put(string path, byte[] data, CancellationToken ct = default) => Put(path, data, "application/octet-stream", ct);

    public override async Task Put(string path, byte[] data, string contentType, CancellationToken ct = default) =>
        await PutAs(path, data, contentType, false, ct);

    public override async Task<bool> PutNew(string path, byte[] data, string contentType, CancellationToken ct = default)
    {
        var status = await PutAs(path, data, contentType, true, ct);
        if (status == HttpStatusCode.PreconditionFailed) return false;
        // A server that does not take the condition: written plainly.
        if (status is HttpStatusCode.NotImplemented or HttpStatusCode.BadRequest) await PutAs(path, data, contentType, false, ct);
        return true;
    }

    async Task<HttpStatusCode> PutAs(string path, byte[] data, string contentType, bool onlyNew, CancellationToken ct)
    {
        var status = await PutOnce(path, data, contentType, onlyNew, ct);
        // The folder it goes in is not there (409; some servers say 404 or 403): made, and the file written again.
        if (status is HttpStatusCode.Conflict or HttpStatusCode.NotFound or HttpStatusCode.Forbidden && (path.Contains('/') || Connection.Folder.Length > 0))
        {
            await CreateFolder(path[..(path.LastIndexOf('/') + 1)], ct);
            status = await PutOnce(path, data, contentType, onlyNew, ct);
        }
        if (onlyNew && status is HttpStatusCode.PreconditionFailed or HttpStatusCode.NotImplemented or HttpStatusCode.BadRequest) return status;
        if ((int)status is < 200 or > 299) throw Failure(status, "writing " + Shown(path));
        return status;
    }

    async Task<HttpStatusCode> PutOnce(string path, byte[] data, string contentType, bool onlyNew, CancellationToken ct)
    {
        var content = new CountedContent(data);
        content.Headers.ContentType = new MediaTypeHeaderValue(contentType);
        using var request = Request(HttpMethod.Put, path, content);
        if (onlyNew) request.Headers.TryAddWithoutValidation("If-None-Match", "*");
        using var response = await SendAsync(request, ct);
        return response.StatusCode;
    }

    public override async Task Delete(string path, CancellationToken ct = default)
    {
        using var request = Request(HttpMethod.Delete, path);
        using var response = await SendAsync(request, ct);
        if (response.IsSuccessStatusCode || response.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Gone) return;
        throw Failure(response.StatusCode, "deleting " + Shown(path));
    }

    public override Task DeleteFolder(string folder, CancellationToken ct = default) =>
        Delete(StorageConnection.NormalizeFolder(folder), ct);

    public override async Task Move(string from, string to, CancellationToken ct = default)
    {
        using var request = Request(MoveMethod, from);
        request.Headers.Add("Destination", Address(to).AbsoluteUri);
        request.Headers.Add("Overwrite", "T");
        using var response = await SendAsync(request, ct);
        if (response.StatusCode == HttpStatusCode.Conflict && to.Contains('/'))
        {
            await CreateFolder(to[..(to.LastIndexOf('/') + 1)], ct);
            await Move(from, to, ct);
            return;
        }
        if (!response.IsSuccessStatusCode) throw Failure(response.StatusCode, "renaming " + Shown(from));
    }

    public override async Task<bool> CreateFolder(string folder, CancellationToken ct = default)
    {
        // The folder itself first, then up only as far as missing (MKCOL makes one level at a time and says 409 when the
        // one above is not there), then down again: one request when only the last level is new, not one per level of
        // the whole path each time (2026-12-04: every pairing code made "Typeleaf Inbox/", "pair/" and its slot again).
        var full = StorageConnection.NormalizeFolder(Connection.Folder + folder);
        var parts = full.Split('/', StringSplitOptions.RemoveEmptyEntries);
        var level = parts.Length;
        var made = false;
        while (level > 0)
        {
            var status = await MakeCollection(parts, level, ct);
            if (status == HttpStatusCode.Created) { made = true; break; }
            // 405: there already (also what most servers say for a file of that name).
            if (status == HttpStatusCode.MethodNotAllowed) break;
            // The level above is missing (409; some servers say 404 or 403).
            if (status is HttpStatusCode.Conflict or HttpStatusCode.NotFound or HttpStatusCode.Forbidden && level > 1) { level--; continue; }
            // The top level's parent is the address itself: not there (a shared folder's name missing from it, say).
            if (status is HttpStatusCode.Conflict or HttpStatusCode.NotFound) throw BaseNotFound((int)status);
            throw Failure(status, "making the folder " + string.Join('/', parts[..level]));
        }
        for (level++; level <= parts.Length; level++)
        {
            var status = await MakeCollection(parts, level, ct);
            if (status == HttpStatusCode.Created) made = true;
            else if (status != HttpStatusCode.MethodNotAllowed && (int)status is < 200 or > 299)
                throw Failure(status, "making the folder " + string.Join('/', parts[..level]));
        }
        return made;
    }

    async Task<HttpStatusCode> MakeCollection(string[] parts, int level, CancellationToken ct)
    {
        var uri = new Uri(Connection.Url + EncodePath(string.Join('/', parts[..level])) + "/");
        using var request = new HttpRequestMessage(Mkcol, uri);
        request.Headers.Authorization = auth;
        using var response = await SendAsync(request, ct);
        return response.StatusCode;
    }

    /// <summary>Throws unless the folder is there (and readable as this user): a PROPFIND, depth 0.</summary>
    public async Task EnsureFolderExists(string folder, CancellationToken ct = default)
    {
        using var request = Request(Propfind, StorageConnection.NormalizeFolder(folder), new StringContent(PropfindBody, Encoding.UTF8, "application/xml"));
        request.Headers.Add("Depth", "0");
        using var response = await SendAsync(request, ct);
        if (response.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Conflict && folder.Length == 0 && Connection.Folder.Length == 0) throw BaseNotFound((int)response.StatusCode);
        if ((int)response.StatusCode != 207) throw Failure(response.StatusCode, "looking at " + Connection.Url);
    }

    /// <summary>The address itself answers 404: <see cref="StorageError.NotFound"/> with the detail "base", which the
    /// reader is told as "check the address" (2026-12-04: a Synology NAS's https://nas:5006/share without the shared
    /// folder's "/" answered 404 to a GET; every collection request here ends in "/", and one that still finds nothing
    /// says so).</summary>
    StorageException BaseNotFound(int status) =>
        new(StorageError.NotFound, $"the address {Connection.Url} was not found ({status})", status, "base");

    public override async Task<bool> EnsureFolder(string folder, CancellationToken ct = default)
    {
        // PROPFIND depth 0: a folder there answers 207, and nothing is made.
        using (var request = Request(Propfind, StorageConnection.NormalizeFolder(folder), new StringContent(PropfindBody, Encoding.UTF8, "application/xml")))
        {
            request.Headers.Add("Depth", "0");
            using var response = await SendAsync(request, ct);
            if ((int)response.StatusCode == 207) return false;
            if (response.StatusCode is not (HttpStatusCode.NotFound or HttpStatusCode.Conflict))
                throw Failure(response.StatusCode, "looking for the folder " + Shown(StorageConnection.NormalizeFolder(folder)));
            if (StorageConnection.NormalizeFolder(Connection.Folder + folder).Length == 0) throw BaseNotFound((int)response.StatusCode);
        }
        return await CreateFolder(folder, ct);
    }

    string Shown(string path) => Connection.Folder + path;

    protected override bool FollowsRedirects => true;

    static StorageVersion VersionOf(HttpResponseMessage response, long size) => new(
        response.Headers.ETag?.ToString() ?? (response.Headers.TryGetValues("ETag", out var e) ? e.FirstOrDefault() : null),
        response.Content.Headers.LastModified, size);

    public override async Task<StorageFile?> GetFile(string path, long sizeHint = 0, CancellationToken ct = default)
    {
        using var request = Request(HttpMethod.Get, path);
        request.Headers.CacheControl = new CacheControlHeaderValue { NoCache = true };
        request.Headers.AcceptEncoding.Add(new StringWithQualityHeaderValue("identity"));
        using var response = await SendAsync(request, ct, Limits.Transfer(sizeHint));
        if (response.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Gone) return null;
        if (!response.IsSuccessStatusCode) throw Failure(response.StatusCode, "reading " + Shown(path));
        var data = await response.Content.ReadAsByteArrayAsync(ct);
        var type = response.Content.Headers.ContentType?.MediaType;
        if (RemoteContent.LooksLikeHtmlPage(path, type, data)) throw new StorageException(StorageError.NotAFile, "reading " + Shown(path) + ": the answer is an HTML page", (int)response.StatusCode, "html");
        return new StorageFile(data, VersionOf(response, data.Length), type);
    }

    public override async Task<StorageVersion?> Stat(string path, CancellationToken ct = default)
    {
        using var request = Request(Propfind, path, new StringContent(PropfindBody, Encoding.UTF8, "application/xml"));
        request.Headers.Add("Depth", "0");
        request.Headers.CacheControl = new CacheControlHeaderValue { NoCache = true };
        request.Headers.AcceptEncoding.Add(new StringWithQualityHeaderValue("identity"));
        using var response = await SendAsync(request, ct, Limits.Small);
        if (response.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Gone) return null;
        var body = await response.Content.ReadAsStringAsync(ct);
        if ((int)response.StatusCode != 207) throw Failure(response.StatusCode, "looking at " + Shown(path));
        try
        {
            var r = XDocument.Parse(body).Root?.Elements(Dav + "response").Select(EntryOf).FirstOrDefault(x => x != null);
            if (r is not { } found) throw new System.Xml.XmlException();
            return found.Entry.IsFolder ? new StorageVersion(null, found.Entry.Modified, -1) : found.Entry.Version;
        }
        catch (System.Xml.XmlException) { throw new StorageException(StorageError.Unexpected, "looking at " + Shown(path) + ": the answer is not WebDAV", 207); }
    }

    public override async Task<StorageWriteResult> PutIf(string path, byte[] data, string contentType, StorageCondition condition, CancellationToken ct = default)
    {
        var (status, version) = await PutConditional(path, data, contentType, condition, ct);
        // The folder it goes in is not there (409; some servers say 404 or 403 - not with If-Match, where a missing file
        // is the version gone, 412): made, and the file written again.
        if ((status == HttpStatusCode.Conflict || status is HttpStatusCode.NotFound or HttpStatusCode.Forbidden && condition.Kind != StorageConditionKind.IfMatch)
            && (path.Contains('/') || Connection.Folder.Length > 0))
        {
            await CreateFolder(path[..(path.LastIndexOf('/') + 1)], ct);
            (status, version) = await PutConditional(path, data, contentType, condition, ct);
        }
        if (status == HttpStatusCode.PreconditionFailed) return new StorageWriteResult(StorageWrite.Changed, null);
        if (condition.Kind != StorageConditionKind.None && status is HttpStatusCode.NotImplemented) return new StorageWriteResult(StorageWrite.ConditionNotSupported, null);
        if ((int)status is < 200 or > 299) throw Failure(status, "writing " + Shown(path));
        return new StorageWriteResult(StorageWrite.Written, version);
    }

    async Task<(HttpStatusCode, StorageVersion)> PutConditional(string path, byte[] data, string contentType, StorageCondition condition, CancellationToken ct)
    {
        var content = new CountedContent(data);
        content.Headers.ContentType = new MediaTypeHeaderValue(contentType);
        using var request = Request(HttpMethod.Put, path, content);
        if (condition.Kind == StorageConditionKind.IfNoneMatch) request.Headers.TryAddWithoutValidation("If-None-Match", "*");
        if (condition.Kind == StorageConditionKind.IfMatch) request.Headers.TryAddWithoutValidation("If-Match", condition.ETag);
        using var response = await SendAsync(request, ct, Limits.Transfer(data.Length));
        return (response.StatusCode, VersionOf(response, data.Length));
    }

    public override async Task<bool> MakeFolder(string folder, CancellationToken ct = default)
    {
        var parts = StorageConnection.NormalizeFolder(Connection.Folder + folder).Split('/', StringSplitOptions.RemoveEmptyEntries);
        var status = await MakeCollection(parts, parts.Length, ct);
        if (status == HttpStatusCode.Created) return true;
        if (status == HttpStatusCode.MethodNotAllowed) return false;
        throw Failure(status, "making the folder " + Shown(StorageConnection.NormalizeFolder(folder)));
    }

    public override async Task<bool> Rename(string from, string to, CancellationToken ct = default)
    {
        if (from == to) return true;
        // Only the case differs: through a temporary name, so a server (or its disk) that does not tell cases apart does
        // not take the target for the file itself.
        if (string.Equals(from, to, StringComparison.OrdinalIgnoreCase))
        {
            var temp = to + ".rename-" + Guid.NewGuid().ToString("N")[..6];
            if (!await MoveNoReplace(from, temp, ct)) return false;
            if (await MoveNoReplace(temp, to, ct)) return true;
            await MoveNoReplace(temp, from, ct);
            return false;
        }
        return await MoveNoReplace(from, to, ct);
    }

    public override Task<bool> RenameFolder(string from, string to, int maxObjects = 200, CancellationToken ct = default) =>
        Rename(StorageConnection.NormalizeFolder(from), StorageConnection.NormalizeFolder(to), ct);

    /// <summary>MOVE with Overwrite: F: false when the target is there (412). A missing folder above the target is made.</summary>
    async Task<bool> MoveNoReplace(string from, string to, CancellationToken ct, bool again = false)
    {
        HttpStatusCode status;
        using (var request = Request(MoveMethod, from))
        {
            request.Headers.Add("Destination", Address(to).AbsoluteUri);
            request.Headers.Add("Overwrite", "F");
            using var response = await SendAsync(request, ct, Limits.Small);
            status = response.StatusCode;
        }
        if (status == HttpStatusCode.PreconditionFailed) return false;
        if (status == HttpStatusCode.Conflict && !again && to.TrimEnd('/').Contains('/'))
        {
            var trimmed = to.TrimEnd('/');
            await CreateFolder(trimmed[..(trimmed.LastIndexOf('/') + 1)], ct);
            return await MoveNoReplace(from, to, ct, true);
        }
        if ((int)status is < 200 or > 299) throw Failure(status, "renaming " + Shown(from));
        return true;
    }
}
