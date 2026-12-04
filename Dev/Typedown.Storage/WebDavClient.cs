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

    public override async Task Put(string path, byte[] data, CancellationToken ct = default)
    {
        var status = await PutOnce(path, data, ct);
        // The folder it goes in is not there (409; some servers say 404 or 403): made, and the file written again.
        if (status is HttpStatusCode.Conflict or HttpStatusCode.NotFound or HttpStatusCode.Forbidden && path.Contains('/'))
        {
            await CreateFolder(path[..(path.LastIndexOf('/') + 1)], ct);
            status = await PutOnce(path, data, ct);
        }
        if ((int)status is < 200 or > 299) throw Failure(status, "writing " + Shown(path));
    }

    async Task<HttpStatusCode> PutOnce(string path, byte[] data, CancellationToken ct)
    {
        var content = new ByteArrayContent(data);
        content.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        using var request = Request(HttpMethod.Put, path, content);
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
        // From the top: each folder of the root's path and then of the folder's (MKCOL makes one level at a time).
        var full = StorageConnection.NormalizeFolder(Connection.Folder + folder);
        var parts = full.Split('/', StringSplitOptions.RemoveEmptyEntries);
        var made = false;
        for (var i = 1; i <= parts.Length; i++)
        {
            var uri = new Uri(Connection.Url + EncodePath(string.Join('/', parts[..i])) + "/");
            using var request = new HttpRequestMessage(Mkcol, uri);
            request.Headers.Authorization = auth;
            using var response = await SendAsync(request, ct);
            // 405: there already (also what most servers say for a file of that name).
            if (response.StatusCode == HttpStatusCode.Created) made = true;
            else if (response.StatusCode != HttpStatusCode.MethodNotAllowed && !response.IsSuccessStatusCode)
                throw Failure(response.StatusCode, "making the folder " + string.Join('/', parts[..i]));
        }
        return made;
    }

    string Shown(string path) => Connection.Folder + path;
}
