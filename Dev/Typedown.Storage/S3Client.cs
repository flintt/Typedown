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
            request.Content = new CountedContent(body);
            request.Content.Headers.ContentType = StorageClient.MediaType(contentType);
        }
        var hash = body == null ? EmptyHash : Convert.ToHexStringLower(SHA256.HashData(body));
        var amzDate = (UtcNow() + ClockSkew(Connection.Url)).ToString("yyyyMMdd'T'HHmmss'Z'", CultureInfo.InvariantCulture);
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

    /// <summary>At most this many entries from <see cref="List"/> (its pages of 1000 followed until then): a folder of a
    /// million objects is not read whole into memory. The tree uses <see cref="ListPage"/> and asks for more as shown.</summary>
    public const int MaxListed = 20_000;

    public override async Task<IReadOnlyList<StorageEntry>> List(string folder, CancellationToken ct = default)
    {
        var entries = new List<StorageEntry>();
        string? token = null;
        do
        {
            var page = await ListPageCore(folder, token, 1000, false, null, ct);
            entries.AddRange(page.Entries);
            token = page.Next;
        } while (token != null && entries.Count < MaxListed);
        return entries;
    }

    public override Task<StorageListPage> ListPage(string folder, string? next, int max = 1000, bool deep = false, CancellationToken ct = default) =>
        ListPageCore(StorageConnection.NormalizeFolder(folder), next, max, deep, Limits.List, ct);

    async Task<StorageListPage> ListPageCore(string folder, string? token, int max, bool deep, TimeSpan? limit, CancellationToken ct)
    {
        var prefix = Connection.Folder + folder;
        var entries = new List<StorageEntry>();
        var q = new SortedDictionary<string, string>(StringComparer.Ordinal) { ["list-type"] = "2", ["prefix"] = prefix };
        if (!deep) q["delimiter"] = "/";
        if (max is > 0 and < 1000) q["max-keys"] = max.ToString(CultureInfo.InvariantCulture);
        if (token != null) q["continuation-token"] = token;
        using var response = await SendSigned(() => Signed(HttpMethod.Get, ObjectUri("", SigV4.CanonicalQuery(q)), null), limit, ct);
        if (!response.IsSuccessStatusCode) throw await FailureOf(response, "listing " + prefix, ct);
        XElement root;
        try { root = XDocument.Parse(await response.Content.ReadAsStringAsync(ct)).Root ?? throw new System.Xml.XmlException(); }
        catch (System.Xml.XmlException) { throw new StorageException(StorageError.Unexpected, "listing " + prefix + ": the answer is not S3's", (int)response.StatusCode); }
        // Some services leave out the namespace: read either way.
        XName N(string name) => root.Name.Namespace == S3 ? S3 + name : name;
        foreach (var c in root.Elements(N("Contents")))
        {
            var key = c.Element(N("Key"))?.Value ?? "";
            // The folder's own marker ("prefix/" itself) is not an entry of it.
            if (key.Length <= prefix.Length || !key.StartsWith(prefix, StringComparison.Ordinal)) continue;
            long.TryParse(c.Element(N("Size"))?.Value, out var size);
            var name = key[prefix.Length..];
            // Deep: a marker below ("a/b/") is that folder.
            if (name.EndsWith('/')) { entries.Add(new StorageEntry(name.TrimEnd('/'), 0, null, true)); continue; }
            entries.Add(new StorageEntry(name, size, ParseTime(c.Element(N("LastModified"))?.Value), false, c.Element(N("ETag"))?.Value));
        }
        foreach (var p in root.Elements(N("CommonPrefixes")))
        {
            var key = p.Element(N("Prefix"))?.Value ?? "";
            if (key.Length > prefix.Length) entries.Add(new StorageEntry(key[prefix.Length..].TrimEnd('/'), 0, null, true));
        }
        var next = root.Element(N("IsTruncated"))?.Value == "true" ? root.Element(N("NextContinuationToken"))?.Value : null;
        return new StorageListPage(entries, next);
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
        var entries = await List(f, ct);
        foreach (var e in entries.Where(e => e.IsFolder)) await DeleteFolder(f + e.Name + "/", ct);
        await EachAtOnce(entries.Where(e => !e.IsFolder).ToList(), (e, t) => Delete(f + e.Name, t), ct);
    }

    /// <summary>
    /// How many object requests of one folder operation go at once: one each was a request's round trip after another
    /// (a folder of 200 moved took 600 in a row, the audit of 2026-12-23, P24). One at a time again once the server has
    /// said it is too busy (its budget turned strict, a 503 or 429 seen): its back-off is not run into four times over.
    /// </summary>
    public int FolderParallelism { get; init; } = 4;

    /// <summary>
    /// <paramref name="work"/> for each item, at most <see cref="FolderParallelism"/> at once. The first failure starts no
    /// more; those going are waited for, and it is thrown with what was done (<paramref name="done"/>, in the order each ended).
    /// </summary>
    async Task EachAtOnce<TItem>(IReadOnlyList<TItem> items, Func<TItem, CancellationToken, Task> work, CancellationToken ct, Action<TItem>? done = null)
    {
        var next = 0;
        Exception? failed = null;
        var gate = new object();
        async Task Worker()
        {
            while (true)
            {
                TItem item;
                lock (gate)
                {
                    if (failed != null || next >= items.Count) return;
                    item = items[next++];
                }
                try
                {
                    await work(item, ct);
                    lock (gate) done?.Invoke(item);
                }
                catch (Exception e)
                {
                    lock (gate) failed ??= e;
                    return;
                }
            }
        }
        var width = StorageRequestBudget.For(Connection).Strict ? 1 : Math.Max(1, FolderParallelism);
        await Task.WhenAll(Enumerable.Range(0, Math.Min(width, items.Count)).Select(_ => Task.Run(Worker, CancellationToken.None)));
        if (failed != null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failed).Throw();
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

    // Per endpoint: how far this PC's clock is from the server's, learnt from a RequestTimeTooSkewed answer's Date.
    static readonly System.Collections.Concurrent.ConcurrentDictionary<string, TimeSpan> skews = new(StringComparer.OrdinalIgnoreCase);

    static string EndpointOf(string url) => Uri.TryCreate(url, UriKind.Absolute, out var u) ? u.GetLeftPart(UriPartial.Authority) : url;

    /// <summary>The correction signatures to the endpoint use: the server's time less this PC's (zero until a server said
    /// the time was off). Over 15 minutes the reader is told (docs/remote-tree-design.md §4.1).</summary>
    public static TimeSpan ClockSkew(string url) => skews.TryGetValue(EndpointOf(url), out var s) ? s : TimeSpan.Zero;

    public static void ClearClockSkew() => skews.Clear();

    /// <summary>A signed request sent; one the server refuses for this PC's time (RequestTimeTooSkewed) signed again with
    /// the server's time from its answer's Date and sent once more.</summary>
    async Task<HttpResponseMessage> SendSigned(Func<HttpRequestMessage> make, TimeSpan? limit, CancellationToken ct)
    {
        var request = make();
        var sentAt = UtcNow();
        HttpResponseMessage response;
        try { response = await SendAsync(request, ct, limit); }
        finally { request.Dispose(); }
        if (response.StatusCode is not (HttpStatusCode.Forbidden or HttpStatusCode.BadRequest) || response.Headers.Date is not { } serverTime) return response;
        await response.Content.LoadIntoBufferAsync(ct);
        var body = await response.Content.ReadAsStringAsync(ct);
        if (!body.Contains("RequestTimeTooSkewed", StringComparison.Ordinal)) return response;
        skews[EndpointOf(Connection.Url)] = serverTime.UtcDateTime - sentAt;
        response.Dispose();
        using var again = make();
        return await SendAsync(again, ct, limit);
    }

    public override async Task<StorageFile?> GetFile(string path, long sizeHint = 0, CancellationToken ct = default)
    {
        using var response = await SendSigned(() =>
        {
            var r = Signed(HttpMethod.Get, ObjectUri(Connection.Folder + path), null);
            r.Headers.CacheControl = new CacheControlHeaderValue { NoCache = true };
            r.Headers.AcceptEncoding.Add(new StringWithQualityHeaderValue("identity"));
            return r;
        }, Limits.Transfer(sizeHint), ct);
        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            var failure = await FailureOf(response, "reading " + Connection.Folder + path, ct);
            if (failure.Detail == "NoSuchBucket") throw failure;
            return null;
        }
        if (!response.IsSuccessStatusCode) throw await FailureOf(response, "reading " + Connection.Folder + path, ct);
        var data = await response.Content.ReadAsByteArrayAsync(ct);
        var type = response.Content.Headers.ContentType?.MediaType;
        if (RemoteContent.LooksLikeHtmlPage(path, type, data)) throw new StorageException(StorageError.NotAFile, "reading " + Connection.Folder + path + ": the answer is an HTML page", (int)response.StatusCode, "html");
        return new StorageFile(data, new StorageVersion(response.Headers.ETag?.ToString(), response.Content.Headers.LastModified, data.Length), type);
    }

    public override async Task<StorageVersion?> Stat(string path, CancellationToken ct = default)
    {
        using var response = await SendSigned(() =>
        {
            var r = Signed(HttpMethod.Head, ObjectUri(Connection.Folder + path), null);
            r.Headers.CacheControl = new CacheControlHeaderValue { NoCache = true };
            return r;
        }, Limits.Small, ct);
        if (response.StatusCode == HttpStatusCode.NotFound) return null;
        if (!response.IsSuccessStatusCode) throw await FailureOf(response, "looking at " + Connection.Folder + path, ct);
        return new StorageVersion(response.Headers.ETag?.ToString(), response.Content.Headers.LastModified, response.Content.Headers.ContentLength ?? 0);
    }

    public override async Task<StorageWriteResult> PutIf(string path, byte[] data, string contentType, StorageCondition condition, CancellationToken ct = default)
    {
        KeyValuePair<string, string>[] extra = condition.Kind switch
        {
            StorageConditionKind.IfMatch => [new("If-Match", condition.ETag ?? "")],
            StorageConditionKind.IfNoneMatch => [new("If-None-Match", "*")],
            _ => [],
        };
        using var response = await SendSigned(() => Signed(HttpMethod.Put, ObjectUri(Connection.Folder + path), data, extra, contentType), Limits.Transfer(data.Length), ct);
        if (response.IsSuccessStatusCode)
            return new StorageWriteResult(StorageWrite.Written, new StorageVersion(response.Headers.ETag?.ToString(), response.Content.Headers.LastModified, data.Length));
        // 412: changed or there already; 409 ConditionalRequestConflict: being written by another at the same time.
        if (condition.Kind != StorageConditionKind.None && response.StatusCode is HttpStatusCode.PreconditionFailed or HttpStatusCode.Conflict)
            return new StorageWriteResult(StorageWrite.Changed, null);
        var failure = await FailureOf(response, "writing " + Connection.Folder + path, ct);
        if (condition.Kind != StorageConditionKind.None && (response.StatusCode == HttpStatusCode.NotImplemented || failure.Detail is "NotImplemented"))
            return new StorageWriteResult(StorageWrite.ConditionNotSupported, null);
        throw failure;
    }

    public override async Task<bool> MakeFolder(string folder, CancellationToken ct = default)
    {
        var marker = StorageConnection.NormalizeFolder(folder);
        var r = await PutIf(marker, [], "application/x-directory", StorageCondition.IfNoneMatch, ct);
        if (r.Outcome == StorageWrite.Written) return true;
        if (r.Outcome == StorageWrite.Changed) return false;
        if (await Stat(marker, ct) != null) return false;
        await Put(marker, [], "application/x-directory", ct);
        return true;
    }

    /// <summary>A server-side copy of one object (CopyObject); its 200 may still carry an error in the body.</summary>
    async Task Copy(string from, string to, CancellationToken ct)
    {
        var source = "/" + Uri.EscapeDataString(Connection.Bucket) + "/" + EncodePath(Connection.Folder + from);
        using var response = await SendSigned(() => Signed(HttpMethod.Put, ObjectUri(Connection.Folder + to), null, [new("x-amz-copy-source", source)]), Limits.Transfer(0), ct);
        if (!response.IsSuccessStatusCode) throw await FailureOf(response, "copying " + Connection.Folder + from, ct);
        var body = await response.Content.ReadAsStringAsync(ct);
        if (body.Contains("<Error>", StringComparison.Ordinal)) throw new StorageException(StorageError.Unexpected, "copying " + Connection.Folder + from + ": " + body, 200);
    }

    /// <summary>Copied, the copy checked (there, the same size), and only then the source deleted.</summary>
    async Task MoveChecked(string from, string to, long size, CancellationToken ct)
    {
        await Copy(from, to, ct);
        var copy = await Stat(to, ct);
        if (copy == null || copy.Size != size)
            throw new StorageException(StorageError.Unexpected, $"the copy of {Connection.Folder + from} is not there whole ({copy?.Size.ToString(CultureInfo.InvariantCulture) ?? "missing"} of {size} bytes); the original is kept");
        await Delete(from, ct);
    }

    public override async Task<bool> Rename(string from, string to, CancellationToken ct = default)
    {
        if (from == to) return true;
        var source = await Stat(from, ct) ?? throw new StorageException(StorageError.NotFound, "renaming " + Connection.Folder + from + ": not there", 404);
        // Keys tell cases apart: a name that differs only in case is another object, asked for like any other.
        if (await Stat(to, ct) != null) return false;
        await MoveChecked(from, to, source.Size, ct);
        return true;
    }

    public override async Task<bool> RenameFolder(string from, string to, int maxObjects = 200, CancellationToken ct = default)
    {
        var f = StorageConnection.NormalizeFolder(from);
        var t = StorageConnection.NormalizeFolder(to);
        if ((await ListPageCore(t, null, 1, true, Limits.List, ct)).Entries.Count > 0 || await Stat(t, ct) != null) return false;
        var all = new List<StorageEntry>();
        string? token = null;
        do
        {
            var page = await ListPageCore(f, token, 1000, true, Limits.List, ct);
            all.AddRange(page.Entries);
            token = page.Next;
            if (all.Count > maxObjects) throw new StorageException(StorageError.TooMany, $"moving {Connection.Folder + f}: more than {maxObjects} objects; nothing moved");
        } while (token != null);
        var done = new List<string>();
        try
        {
            if (await Stat(f, ct) is { } marker) { await MoveChecked(f, t, marker.Size, ct); done.Add(f); }
            // A deep listing has no common prefixes: a folder entry is a marker object.
            static string NameOf(StorageEntry e) => e.IsFolder ? e.Name + "/" : e.Name;
            await EachAtOnce(all, (e, c) => MoveChecked(f + NameOf(e), t + NameOf(e), e.Size, c), ct, e => done.Add(f + NameOf(e)));
        }
        catch (StorageException e) when (done.Count > 0)
        {
            throw new StorageException(e.Kind, $"moving {Connection.Folder + f} stopped after {done.Count} of {all.Count} objects: {e.Message}", e.Status, "partial", e, e.RetryAfter) { Done = done };
        }
        return true;
    }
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
