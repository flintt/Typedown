using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Xml.Linq;

namespace Typedown.Storage;

/// <summary>
/// WebDAV (RFC 4918) with basic authentication: PROPFIND (depth 1) to list, GET, PUT, DELETE, MOVE, MKCOL. No locks and no
/// ETags - what the phone's inbox needs works on any server that keeps files (Nextcloud, a NAS, Apache, WsgiDAV, rclone).
/// </summary>
public sealed class WebDavClient : StorageClient
{
    static readonly HttpMethod Propfind = new("PROPFIND"), Mkcol = new("MKCOL"), MoveMethod = new("MOVE");
    static readonly XNamespace Dav = "DAV:";
    const string PropfindBody = "<?xml version=\"1.0\" encoding=\"utf-8\"?><d:propfind xmlns:d=\"DAV:\"><d:prop><d:resourcetype/><d:getcontentlength/><d:getlastmodified/></d:prop></d:propfind>";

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

    public override async Task<IReadOnlyList<StorageEntry>> List(string folder, CancellationToken ct = default)
    {
        using var request = Request(Propfind, folder, new StringContent(PropfindBody, Encoding.UTF8, "application/xml"));
        request.Headers.Add("Depth", "1");
        using var response = await SendAsync(request, ct);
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
            var href = r.Element(Dav + "href")?.Value;
            if (href == null) continue;
            // A full address or a path (on Linux a bare path would parse as an absolute file: URI, escaped again).
            var isAddress = href.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || href.StartsWith("https://", StringComparison.OrdinalIgnoreCase);
            var path = Uri.UnescapeDataString(isAddress && Uri.TryCreate(href, UriKind.Absolute, out var abs) ? abs.AbsolutePath : href.Split('?')[0]).TrimEnd('/');
            if (path == own || path.Length == 0) continue;
            // Only the props that came with 200 OK (a server lists the ones it does not have under 404).
            var prop = r.Elements(Dav + "propstat").Where(p => (p.Element(Dav + "status")?.Value ?? " 200 ").Contains(" 200 "))
                .Select(p => p.Element(Dav + "prop")).FirstOrDefault(p => p != null);
            var isFolder = prop?.Element(Dav + "resourcetype")?.Element(Dav + "collection") != null;
            long.TryParse(prop?.Element(Dav + "getcontentlength")?.Value, out var size);
            entries.Add(new StorageEntry(path[(path.LastIndexOf('/') + 1)..], size, ParseTime(prop?.Element(Dav + "getlastmodified")?.Value), isFolder));
        }
        return entries;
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
        var content = new ByteArrayContent(data);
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
}
