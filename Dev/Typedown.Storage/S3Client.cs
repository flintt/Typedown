using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Xml.Linq;

namespace Typedown.Storage;

/// <summary>
/// An S3-compatible bucket (Amazon S3, Cloudflare R2, MinIO, Aliyun OSS, Tencent COS, ...) with Signature Version 4 and
/// no SDK: ListObjectsV2, GET, PUT, DELETE, and a copy for a rename. Path style (endpoint/bucket/key) or virtual host
/// (bucket.endpoint/key) as the connection says. Paths are keys under the connection's prefix.
/// </summary>
public sealed class S3Client(HttpClient http, StorageConnection connection) : StorageClient(http, connection)
{
    static readonly XNamespace S3 = "http://s3.amazonaws.com/doc/2006-03-01/";
    public static readonly string EmptyHash = Convert.ToHexStringLower(SHA256.HashData([]));

    /// <summary>Settable by the tests: the clock the signatures use.</summary>
    public Func<DateTime> UtcNow { get; init; } = () => DateTime.UtcNow;

    string Region => string.IsNullOrWhiteSpace(Connection.Region) ? "us-east-1" : Connection.Region;

    /// <summary>The address of a key (the bucket's own address for ""), with a query already canonical.</summary>
    public Uri ObjectUri(string key, string query = "")
    {
        var endpoint = new Uri(Connection.Url);
        var path = "/" + EncodePath(key);
        var q = query.Length > 0 ? "?" + query : "";
        return Connection.PathStyle
            ? new Uri($"{endpoint.Scheme}://{endpoint.Authority}/{Uri.EscapeDataString(Connection.Bucket)}{(key.Length > 0 ? path : "/")}{q}")
            : new Uri($"{endpoint.Scheme}://{Connection.Bucket}.{endpoint.Authority}{path}{q}");
    }

    HttpRequestMessage Signed(HttpMethod method, Uri uri, byte[]? body, IEnumerable<KeyValuePair<string, string>>? extra = null, string contentType = "application/octet-stream")
    {
        var request = new HttpRequestMessage(method, uri);
        if (body != null)
        {
            request.Content = new ByteArrayContent(body);
            request.Content.Headers.ContentType = new MediaTypeHeaderValue(contentType);
        }
        var hash = body == null ? EmptyHash : Convert.ToHexStringLower(SHA256.HashData(body));
        var amzDate = UtcNow().ToString("yyyyMMdd'T'HHmmss'Z'", CultureInfo.InvariantCulture);
        var headers = new SortedDictionary<string, string>(StringComparer.Ordinal)
        {
            ["host"] = uri.IsDefaultPort ? uri.Host : $"{uri.Host}:{uri.Port}",
            ["x-amz-content-sha256"] = hash,
            ["x-amz-date"] = amzDate,
        };
        foreach (var (k, v) in extra ?? []) headers[k.ToLowerInvariant()] = v;
        foreach (var (k, v) in headers) if (k != "host") request.Headers.TryAddWithoutValidation(k, v);
        request.Headers.TryAddWithoutValidation("Authorization",
            SigV4.Authorization(method.Method, uri.AbsolutePath, uri.Query.TrimStart('?'), headers, hash, Connection.User, Connection.Secret, Region, amzDate));
        return request;
    }

    async Task<StorageException> FailureOf(HttpResponseMessage response, string what, CancellationToken ct)
    {
        var body = await response.Content.ReadAsStringAsync(ct);
        string? code = null, message = null, region = null;
        try
        {
            var x = XDocument.Parse(body).Root;
            code = x?.Element("Code")?.Value;
            message = x?.Element("Message")?.Value;
            region = x?.Element("Region")?.Value;
        }
        catch (System.Xml.XmlException) { }
        region ??= response.Headers.TryGetValues("x-amz-bucket-region", out var r) ? r.FirstOrDefault() : null;
        var failure = Failure(response.StatusCode, what, code, message);
        return failure.Kind == StorageError.WrongRegion || (region != null && region != Region && (int)response.StatusCode is 301 or 400)
            ? new StorageException(StorageError.WrongRegion, failure.Message, failure.Status, region)
            : failure;
    }

    /// <summary>The service's buckets (ListBuckets at the endpoint): what Test connection asks before a bucket is chosen.
    /// A key that may not list them (403 AccessDenied) is signed in all the same: an empty list then.</summary>
    public async Task<IReadOnlyList<string>> ListBuckets(CancellationToken ct = default)
    {
        var endpoint = new Uri(Connection.Url);
        using var request = Signed(HttpMethod.Get, new Uri($"{endpoint.Scheme}://{endpoint.Authority}/"), null);
        using var response = await SendAsync(request, ct);
        if (!response.IsSuccessStatusCode)
        {
            var failure = await FailureOf(response, "listing the buckets", ct);
            if (failure.Kind == StorageError.Forbidden) return [];
            throw failure;
        }
        try
        {
            var root = XDocument.Parse(await response.Content.ReadAsStringAsync(ct)).Root;
            return root?.Descendants().Where(e => e.Name.LocalName == "Name").Select(e => e.Value).ToList() ?? [];
        }
        catch (System.Xml.XmlException) { throw new StorageException(StorageError.Unexpected, "listing the buckets: the answer is not S3's", (int)response.StatusCode); }
    }

    public override async Task<IReadOnlyList<StorageEntry>> List(string folder, CancellationToken ct = default)
    {
        var prefix = Connection.Folder + folder;
        var entries = new List<StorageEntry>();
        string? token = null;
        do
        {
            var q = new SortedDictionary<string, string>(StringComparer.Ordinal) { ["delimiter"] = "/", ["list-type"] = "2", ["prefix"] = prefix };
            if (token != null) q["continuation-token"] = token;
            using var request = Signed(HttpMethod.Get, ObjectUri("", SigV4.CanonicalQuery(q)), null);
            using var response = await SendAsync(request, ct);
            if (!response.IsSuccessStatusCode) throw await FailureOf(response, "listing " + prefix, ct);
            XElement root;
            try { root = XDocument.Parse(await response.Content.ReadAsStringAsync(ct)).Root ?? throw new System.Xml.XmlException(); }
            catch (System.Xml.XmlException) { throw new StorageException(StorageError.Unexpected, "listing " + prefix + ": the answer is not S3's", (int)response.StatusCode); }
            // Some services leave out the namespace: read either way.
            XName N(string name) => root.Name.Namespace == S3 ? S3 + name : name;
            foreach (var c in root.Elements(N("Contents")))
            {
                var key = c.Element(N("Key"))?.Value ?? "";
                if (key.Length <= prefix.Length || !key.StartsWith(prefix, StringComparison.Ordinal)) continue;
                long.TryParse(c.Element(N("Size"))?.Value, out var size);
                entries.Add(new StorageEntry(key[prefix.Length..], size, ParseTime(c.Element(N("LastModified"))?.Value), false));
            }
            foreach (var p in root.Elements(N("CommonPrefixes")))
            {
                var key = p.Element(N("Prefix"))?.Value ?? "";
                if (key.Length > prefix.Length) entries.Add(new StorageEntry(key[prefix.Length..].TrimEnd('/'), 0, null, true));
            }
            token = root.Element(N("IsTruncated"))?.Value == "true" ? root.Element(N("NextContinuationToken"))?.Value : null;
        } while (token != null);
        return entries;
    }

    public override async Task<byte[]?> Get(string path, CancellationToken ct = default)
    {
        using var request = Signed(HttpMethod.Get, ObjectUri(Connection.Folder + path), null);
        using var response = await SendAsync(request, ct);
        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            // A missing bucket is not a missing file.
            var failure = await FailureOf(response, "reading " + Connection.Folder + path, ct);
            if (failure.Detail == "NoSuchBucket") throw failure;
            return null;
        }
        if (!response.IsSuccessStatusCode) throw await FailureOf(response, "reading " + Connection.Folder + path, ct);
        return await response.Content.ReadAsByteArrayAsync(ct);
    }

    public override Task Put(string path, byte[] data, CancellationToken ct = default) => Put(path, data, "application/octet-stream", ct);

    public override async Task Put(string path, byte[] data, string contentType, CancellationToken ct = default)
    {
        using var request = Signed(HttpMethod.Put, ObjectUri(Connection.Folder + path), data, null, contentType);
        using var response = await SendAsync(request, ct);
        if (!response.IsSuccessStatusCode) throw await FailureOf(response, "writing " + Connection.Folder + path, ct);
    }

    public override async Task<bool> PutNew(string path, byte[] data, string contentType, CancellationToken ct = default)
    {
        using (var request = Signed(HttpMethod.Put, ObjectUri(Connection.Folder + path), data, [new("If-None-Match", "*")], contentType))
        {
            using var response = await SendAsync(request, ct);
            if (response.IsSuccessStatusCode) return true;
            // 412: there already (409 ConditionalRequestConflict: being written by another at the same time).
            if (response.StatusCode is HttpStatusCode.PreconditionFailed or HttpStatusCode.Conflict) return false;
            var failure = await FailureOf(response, "writing " + Connection.Folder + path, ct);
            // A service that does not take the condition (older S3-compatible ones): written plainly.
            if (!(response.StatusCode == HttpStatusCode.NotImplemented || failure.Detail is "NotImplemented" or "InvalidArgument")) throw failure;
        }
        await Put(path, data, contentType, ct);
        return true;
    }

    public override async Task Delete(string path, CancellationToken ct = default)
    {
        using var request = Signed(HttpMethod.Delete, ObjectUri(Connection.Folder + path), null);
        using var response = await SendAsync(request, ct);
        if (response.IsSuccessStatusCode || response.StatusCode == HttpStatusCode.NotFound) return;
        throw await FailureOf(response, "deleting " + Connection.Folder + path, ct);
    }

    public override async Task DeleteFolder(string folder, CancellationToken ct = default)
    {
        var f = StorageConnection.NormalizeFolder(folder);
        foreach (var e in await List(f, ct))
        {
            if (e.IsFolder) await DeleteFolder(f + e.Name + "/", ct);
            else await Delete(f + e.Name, ct);
        }
    }

    public override async Task Move(string from, string to, CancellationToken ct = default)
    {
        var source = "/" + Uri.EscapeDataString(Connection.Bucket) + "/" + EncodePath(Connection.Folder + from);
        using (var request = Signed(HttpMethod.Put, ObjectUri(Connection.Folder + to), null, [new("x-amz-copy-source", source)]))
        using (var response = await SendAsync(request, ct))
        {
            if (!response.IsSuccessStatusCode) throw await FailureOf(response, "copying " + Connection.Folder + from, ct);
            // A copy can fail after its 200 (the error in the body).
            var body = await response.Content.ReadAsStringAsync(ct);
            if (body.Contains("<Error>", StringComparison.Ordinal)) throw new StorageException(StorageError.Unexpected, "copying " + Connection.Folder + from + ": " + body, 200);
        }
        await Delete(from, ct);
    }

    /// <summary>No folders in a bucket: nothing to make. The bucket itself is the user's to create.</summary>
    public override Task<bool> CreateFolder(string folder, CancellationToken ct = default) => Task.FromResult(false);
}

/// <summary>AWS Signature Version 4 for S3 (protocol test vector storage.sigv4).</summary>
public static class SigV4
{
    /// <summary>A query string as SigV4 wants it: keys sorted, keys and values RFC 3986-encoded ("/" too).</summary>
    public static string CanonicalQuery(IEnumerable<KeyValuePair<string, string>> query) =>
        string.Join("&", query.OrderBy(p => Uri.EscapeDataString(p.Key), StringComparer.Ordinal).ThenBy(p => p.Value, StringComparer.Ordinal)
            .Select(p => Uri.EscapeDataString(p.Key) + "=" + Uri.EscapeDataString(p.Value)));

    /// <summary>The canonical request: <paramref name="canonicalPath"/> as sent (encoded once), <paramref name="canonicalQuery"/>
    /// already canonical, <paramref name="headers"/> the signed headers with lower-case names.</summary>
    public static string CanonicalRequest(string method, string canonicalPath, string canonicalQuery, SortedDictionary<string, string> headers, string payloadHash) =>
        string.Join("\n", method, canonicalPath.Length == 0 ? "/" : canonicalPath, canonicalQuery,
            string.Concat(headers.Select(h => $"{h.Key}:{h.Value.Trim()}\n")), string.Join(";", headers.Keys), payloadHash);

    public static string Signature(string canonicalRequest, string secretKey, string region, string amzDate, out string scope, out string stringToSign)
    {
        var date = amzDate[..8];
        scope = $"{date}/{region}/s3/aws4_request";
        stringToSign = string.Join("\n", "AWS4-HMAC-SHA256", amzDate, scope, Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(canonicalRequest))));
        var key = Encoding.UTF8.GetBytes("AWS4" + secretKey);
        foreach (var part in new[] { date, region, "s3", "aws4_request" }) key = HMACSHA256.HashData(key, Encoding.UTF8.GetBytes(part));
        return Convert.ToHexStringLower(HMACSHA256.HashData(key, Encoding.UTF8.GetBytes(stringToSign)));
    }

    public static string Authorization(string method, string canonicalPath, string canonicalQuery, SortedDictionary<string, string> headers,
        string payloadHash, string accessKey, string secretKey, string region, string amzDate)
    {
        var signature = Signature(CanonicalRequest(method, canonicalPath, canonicalQuery, headers, payloadHash), secretKey, region, amzDate, out var scope, out _);
        return $"AWS4-HMAC-SHA256 Credential={accessKey}/{scope},SignedHeaders={string.Join(";", headers.Keys)},Signature={signature}";
    }
}
