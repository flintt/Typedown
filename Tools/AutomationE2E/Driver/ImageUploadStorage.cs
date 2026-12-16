using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Automation;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

/// <summary>
/// IU07-IU10 (the user, 2026-12-04: "图片也可以使用配置的账户"): image upload through a connection saved in Settings >
/// Cloud storage, against the real test servers on the test machine (Tools/MobileProtocol/storage-test: MinIO on :8781, bucket
/// tl-inbox, path style; WsgiDAV on :8780/dav/). What is checked is what happened: the object on the server with the
/// picture's bytes (read back signed in: the servers are not public), and the address the document got.
/// </summary>
internal static partial class Program
{
    private const string MinioAccessKey = "tladmin", MinioSecret = "tladmin-test-secret", MinioBucket = "tl-inbox";
    private const string DavUser = "tl-pc", DavPass = "tl-pc-test-pass";
    private static string MinioEndpoint => $"http://{StorageHost}:8781";
    private static string DavUrl => $"http://{StorageHost}:8780/dav/";
    private static readonly HttpClient storageCheck = new() { Timeout = TimeSpan.FromSeconds(30) };

    /// <summary>A signed request to the test MinIO (GET to read an object back, DELETE to clean up).</summary>
    private static async Task<HttpResponseMessage> Minio(HttpMethod method, string key)
    {
        var target = new Typedown.Core.Services.S3Uploader.Target { Endpoint = MinioEndpoint, Bucket = MinioBucket, PathStyle = true };
        var url = Typedown.Core.Services.S3Uploader.ObjectUrl(target, key);
        var request = new HttpRequestMessage(method, url);
        var amzDate = DateTime.UtcNow.ToString("yyyyMMdd'T'HHmmss'Z'", System.Globalization.CultureInfo.InvariantCulture);
        const string empty = "e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855";
        var headers = new SortedDictionary<string, string>(StringComparer.Ordinal) { ["host"] = url.Authority, ["x-amz-content-sha256"] = empty, ["x-amz-date"] = amzDate };
        request.Headers.TryAddWithoutValidation("x-amz-content-sha256", empty);
        request.Headers.TryAddWithoutValidation("x-amz-date", amzDate);
        request.Headers.TryAddWithoutValidation("Authorization", Typedown.Core.Services.S3Uploader.Authorization(method.Method, url.AbsolutePath, "", headers, empty, MinioAccessKey, MinioSecret, "us-east-1", "s3", amzDate));
        return await storageCheck.SendAsync(request);
    }

    /// <summary>A request to the test WebDAV as the PC's account (GET to read a file back, DELETE to clean up).</summary>
    private static async Task<HttpResponseMessage> Dav(HttpMethod method, string path)
    {
        var request = new HttpRequestMessage(method, DavUrl + string.Join("/", path.Split('/').Select(Uri.EscapeDataString)));
        request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes(DavUser + ":" + DavPass)));
        return await storageCheck.SendAsync(request);
    }

    /// <summary>A small real PNG (the clipboard decodes and encodes it again; the bytes inserted from a file stay).</summary>
    private static string PngFile(string path, System.Drawing.Color colour)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using var bitmap = new System.Drawing.Bitmap(3, 2);
        bitmap.SetPixel(1, 1, colour);
        bitmap.Save(path, System.Drawing.Imaging.ImageFormat.Png);
        return path;
    }

    private static string EncodeKey(string key) => string.Join("/", key.Split('/').Select(Uri.EscapeDataString));

    private static async Task<JObject> ImageState(Client c, string windowId, bool move = false, string[]? remove = null, string? secretIs = null) =>
        (JObject)await c.Call("test.images.state", new { windowId, move, remove = remove ?? new string[0], secretIs });

    private static JObject StoredModel(JObject state, int configId, string key) =>
        JObject.Parse((string)((JArray)state["configs"]!).First(x => (int)x["id"]! == configId)["config"]!)[key] as JObject ?? new JObject();

    /// <summary>
    /// IU07: S3 through a saved connection (MinIO, path style): a pasted screenshot and an inserted picture file each go up
    /// under the upload's folder as image/png, read back from the server with their bytes, and the document gets the public
    /// URL and the key; the secret is not in the upload's configuration (it is the connection's, in the locker).
    /// </summary>
    private static async Task IU07(List<string> notes)
    {
        using var c = await Session("e2e IU07");
        var run = Guid.NewGuid().ToString("N").Substring(0, 8);
        var doc = Fixture($"iu07-{run}.md", "# IU07\n\n");
        var folder = Path.Combine(Path.GetDirectoryName(doc)!, "iu07-" + run);
        var id = await Open(c, doc);
        var windowId = await WindowIdOf(c, id);
        var prefix = $"e2e/iu07-{run}";
        var publicUrl = "https://img.iu07.test/";
        string? connectionId = null;
        var keys = new List<string>();
        try
        {
            var configured = await c.Call("test.images.configure", new
            {
                windowId, method = "s3",
                config = new
                {
                    name = "IU07 " + run, bucket = MinioBucket, prefix, publicUrl,
                    connection = new { name = "IU07 MinIO " + run, url = MinioEndpoint, user = MinioAccessKey, secret = MinioSecret, region = "us-east-1", pathStyle = true },
                },
            });
            connectionId = (string?)configured["connectionId"];
            var stored = (string)configured["stored"]!;
            notes.Add("stored: " + stored);
            Check(!string.IsNullOrEmpty(connectionId) && stored.Contains(connectionId!), "the upload names the saved connection");
            Check(!stored.Contains(MinioSecret), "the secret is not in the upload's configuration");

            // A screenshot pasted: up as image-<hash>.png under the folder, the public URL in front.
            await c.Call("test.settings.set", new { windowId, name = "InsertClipboardImageAction", value = "Upload" });
            var pasted = await c.Call("test.images.paste", new { windowId, path = PngFile(Path.Combine(folder, "shot.png"), System.Drawing.Color.Red) });
            var address = (string?)pasted["address"] ?? "";
            notes.Add("pasted: " + address);
            Check(address.StartsWith(publicUrl + prefix + "/image-") && address.EndsWith(".png"), "the pasted screenshot's address is the public URL, the folder and image-<hash>.png: " + address);
            var key = Uri.UnescapeDataString(address.Substring(publicUrl.Length));
            keys.Add(key);
            using (var back = await Minio(HttpMethod.Get, key))
            {
                var bytes = await back.Content.ReadAsByteArrayAsync();
                notes.Add($"read back {key}: {(int)back.StatusCode} {back.Content.Headers.ContentType} {bytes.Length} bytes");
                Check(back.IsSuccessStatusCode && bytes.Length > 8 && bytes[0] == 0x89 && bytes[1] == 0x50, "the screenshot is in the bucket, a PNG");
                Check(back.Content.Headers.ContentType?.MediaType == "image/png", "stored as image/png: " + back.Content.Headers.ContentType);
            }

            // A picture file inserted: its own bytes, under its own name.
            await c.Call("test.settings.set", new { windowId, name = "InsertLocalImageAction", value = "Upload" });
            var file = PngFile(Path.Combine(folder, "iu07 pic.png"), System.Drawing.Color.Blue);
            var content = File.ReadAllBytes(file);
            await c.Call("test.images.insert", new { windowId, paths = new[] { file } });
            var expectedKey = Typedown.Core.Services.S3Uploader.KeyFor(new Typedown.Core.Services.S3Uploader.Target { KeyPrefix = prefix }, "iu07 pic.png", content);
            keys.Add(expectedKey);
            var expected = publicUrl + EncodeKey(expectedKey);
            var text = "";
            await Eventually(async () => (text = (string)(await Get(c, id))["text"]!).Contains(expected), 20000, 300);
            notes.Add("text: " + JsonConvert.SerializeObject(text));
            Check(text.Contains($"]({expected})"), "the inserted picture's link is the public URL and its key: " + expected);
            using (var back = await Minio(HttpMethod.Get, expectedKey))
                Check(back.IsSuccessStatusCode && (await back.Content.ReadAsByteArrayAsync()).SequenceEqual(content), "the inserted picture is in the bucket with its bytes");
        }
        finally
        {
            await c.Call("test.settings.set", new { windowId, name = "InsertClipboardImageAction", value = "None" });
            await c.Call("test.settings.set", new { windowId, name = "InsertLocalImageAction", value = "None" });
            foreach (var k in keys) { try { (await Minio(HttpMethod.Delete, k)).Dispose(); } catch { } }
            if (connectionId != null) { try { await ImageState(c, windowId, remove: new[] { connectionId }); } catch (Exception e) { notes.Add("cleanup: " + e.Message); } }
            try { await c.Call("document.save", new { documentId = id, baseRevision = await Revision(c, id) }); await c.Call("document.close", new { documentId = id }); } catch (Exception e) { notes.Add("cleanup: " + e.Message); }
        }
    }

    /// <summary>
    /// IU08: WebDAV through a saved connection (WsgiDAV): without a public URL nothing is uploaded and it says why; a wrong
    /// password is refused and said; then a pasted screenshot and an inserted file go into the folder (made on the server
    /// level by level, ${year} expanded), read back with their bytes, the link the public URL, the folder and the name.
    /// </summary>
    private static async Task IU08(List<string> notes)
    {
        using var c = await Session("e2e IU08");
        var run = Guid.NewGuid().ToString("N").Substring(0, 8);
        var doc = Fixture($"iu08-{run}.md", "# IU08\n\n![c](iu08-c.png)\n");
        var original = File.ReadAllText(doc);
        var picture = File.ReadAllBytes(PngFile(Path.Combine(Path.GetDirectoryName(doc)!, "iu08-c.png"), System.Drawing.Color.Green));
        var id = await Open(c, doc);
        var windowId = await WindowIdOf(c, id);
        var top = $"e2e/iu08-{run}/";
        var folder = top + DateTime.Now.Year + "/";
        var publicUrl = "https://pics.iu08.test/files/";
        var connections = new List<string>();
        async Task<JToken> Configure(string url, string secret, string pub)
        {
            var configured = await c.Call("test.images.configure", new
            {
                windowId, method = "webdav",
                config = new { name = "IU08 " + run, prefix = top + "${year}", publicUrl = pub, connection = new { name = "IU08 dav " + run, url, user = DavUser, secret } },
            });
            connections.Add((string)configured["connectionId"]!);
            return configured;
        }
        try
        {
            // No public URL: refused before anything is sent, and said.
            await Configure(DavUrl, DavPass, "");
            var refused = await c.Call("test.images.uploadAll", new { windowId });
            notes.Add("no public URL: " + refused.ToString(Formatting.None));
            Check((int)refused["Uploaded"]! == 0 && ((string?)refused["Failures"]?[0]?["Reason"] ?? "").Length > 0, "without a public URL nothing is uploaded and the reason is given");
            Check((string)(await Get(c, id))["text"]! == original, "the document is unchanged");
            using (var listed = await Dav(HttpMethod.Get, top + DateTime.Now.Year + "/"))
                Check(!listed.IsSuccessStatusCode, "nothing was made on the server");

            // A wrong password: refused by the server, said as Settings > Cloud storage says it.
            await Configure(DavUrl, "wrong-password", publicUrl);
            var wrong = await c.Call("test.images.uploadAll", new { windowId });
            notes.Add("wrong password: " + wrong.ToString(Formatting.None));
            Check((int)wrong["Uploaded"]! == 0 && ((string?)wrong["Failures"]?[0]?["Reason"] ?? "").Contains("IU08 dav " + run), "a wrong password is refused, the connection named in the reason");
            Check((string)(await Get(c, id))["text"]! == original, "the document is still unchanged");

            // Right: the local picture uploaded, the folder made.
            await Configure(DavUrl, DavPass, publicUrl);
            var result = await c.Call("test.images.uploadAll", new { windowId });
            notes.Add("upload: " + result.ToString(Formatting.None));
            Check((int)result["Uploaded"]! == 1, "the picture is uploaded");
            var name = Typedown.Core.Services.S3Uploader.KeyFor(new Typedown.Core.Services.S3Uploader.Target(), "iu08-c.png", picture);
            var expected = publicUrl + EncodeKey(folder + name);
            var text = (string)(await Get(c, id))["text"]!;
            notes.Add("text: " + JsonConvert.SerializeObject(text));
            Check(text == $"# IU08\n\n![c]({expected})\n", "the link is the public URL, the folder and the name: " + expected);
            using (var back = await Dav(HttpMethod.Get, folder + name))
            {
                var bytes = await back.Content.ReadAsByteArrayAsync();
                notes.Add($"read back: {(int)back.StatusCode} {back.Content.Headers.ContentType} {bytes.Length} bytes");
                Check(back.IsSuccessStatusCode && bytes.SequenceEqual(picture), "the picture is on the WebDAV server with its bytes");
            }

            // A screenshot pasted into the same folder.
            await c.Call("test.settings.set", new { windowId, name = "InsertClipboardImageAction", value = "Upload" });
            var pasted = await c.Call("test.images.paste", new { windowId, path = PngFile(Path.Combine(Path.GetDirectoryName(doc)!, $"iu08-shot-{run}.png"), System.Drawing.Color.Red) });
            var address = (string?)pasted["address"] ?? "";
            notes.Add("pasted: " + address);
            Check(address.StartsWith(publicUrl + EncodeKey(folder) + "image-") && address.EndsWith(".png"), "the pasted screenshot's address: " + address);
            using (var back = await Dav(HttpMethod.Get, Uri.UnescapeDataString(address.Substring(publicUrl.Length))))
            {
                var bytes = await back.Content.ReadAsByteArrayAsync();
                Check(back.IsSuccessStatusCode && bytes.Length > 8 && bytes[0] == 0x89 && bytes[1] == 0x50, "the screenshot is on the server, a PNG");
            }
        }
        finally
        {
            await c.Call("test.settings.set", new { windowId, name = "InsertClipboardImageAction", value = "None" });
            try { (await Dav(HttpMethod.Delete, top)).Dispose(); } catch { }
            try { await ImageState(c, windowId, remove: connections.ToArray()); } catch (Exception e) { notes.Add("cleanup: " + e.Message); }
            try { await c.Call("document.save", new { documentId = id, baseRevision = await Revision(c, id) }); await c.Call("document.close", new { documentId = id }); } catch (Exception e) { notes.Add("cleanup: " + e.Message); }
        }
    }

    /// <summary>
    /// IU09: an S3 upload saved by an older version (its own endpoint, keys, the secret DPAPI-protected) moved over as the
    /// first start moves it: a saved connection with the endpoint, region, addressing, access key and the secret in the
    /// locker; the upload names it and keeps every old field (a downgrade still uploads); an incomplete one stays as it was;
    /// moving again saves no second connection; and the upload goes through the connection to the bucket.
    /// </summary>
    private static async Task IU09(List<string> notes)
    {
        using var c = await Session("e2e IU09");
        var run = Guid.NewGuid().ToString("N").Substring(0, 8);
        var doc = Fixture($"iu09-{run}.md", "# IU09\n\n![c](iu09-c.png)\n");
        var picture = File.ReadAllBytes(PngFile(Path.Combine(Path.GetDirectoryName(doc)!, "iu09-c.png"), System.Drawing.Color.Yellow));
        var id = await Open(c, doc);
        var windowId = await WindowIdOf(c, id);
        var prefix = $"e2e/iu09-{run}";
        string? connectionId = null;
        // Moving moves every S3 upload of the test host (IU02's too): the connections it saves are this case's to remove.
        var before = ((JArray)(await ImageState(c, windowId))["connections"]!).Select(x => (string)x["id"]!).ToHashSet();
        var made = new List<string>();
        try
        {
            var incomplete = (int)(await c.Call("test.images.configure", new { windowId, method = "s3", config = new { name = "IU09 incomplete " + run, endpoint = MinioEndpoint, bucket = MinioBucket, accessKey = MinioAccessKey, pathStyle = true } }))["id"]!;
            var old = await c.Call("test.images.configure", new { windowId, method = "s3", config = new { name = "IU09 " + run, endpoint = MinioEndpoint, bucket = MinioBucket, accessKey = MinioAccessKey, secretKey = MinioSecret, pathStyle = true, prefix } });
            var oldId = (int)old["id"]!;
            Check(((string)old["stored"]!).Contains("dp1:") && !((string)old["stored"]!).Contains(MinioSecret), "the older configuration: own fields, the secret DPAPI-protected");

            var state = await ImageState(c, windowId, move: true, secretIs: MinioSecret);
            made.AddRange(((JArray)state["connections"]!).Select(x => (string)x["id"]!).Where(id => !before.Contains(id)));
            var oss = StoredModel(state, oldId, "OSS");
            notes.Add($"moved {state["moved"]}, failed {state["failed"]}; the configuration now: " + oss.ToString(Formatting.None).Replace(MinioSecret, "***"));
            connectionId = (string?)oss["ConnectionId"];
            Check(!string.IsNullOrEmpty(connectionId), "the upload now names a saved connection");
            var connection = ((JArray)state["connections"]!).FirstOrDefault(x => (string?)x["id"] == connectionId) as JObject;
            notes.Add("the connection: " + connection?.ToString(Formatting.None));
            Check(connection != null && (string?)connection["kind"] == "S3" && (string?)connection["url"] == MinioEndpoint && (string?)connection["user"] == MinioAccessKey
                && (bool?)connection["pathStyle"] == true && (string?)connection["name"] == "IU09 " + run, "the connection has the endpoint, access key, addressing and the upload's name");
            Check((bool?)connection!["hasSecret"] == true && (bool?)connection["secretIs"] == true, "its secret, in the credential locker, is the upload's secret key");
            Check((string?)oss["ServiceURL"] == MinioEndpoint && (string?)oss["AccessKey"] == MinioAccessKey && ((string?)oss["ProtectedSecretKey"] ?? "").StartsWith("dp1:")
                && (string?)oss["BucketName"] == MinioBucket && (string?)oss["UploadPath"] == prefix && (bool?)oss["PathStyle"] == true, "the old fields are all kept (an older version still uploads)");
            Check(string.IsNullOrEmpty((string?)StoredModel(state, incomplete, "OSS")["ConnectionId"]), "an incomplete configuration stays on its own fields");

            var again = await ImageState(c, windowId, move: true);
            var same = ((JArray)again["connections"]!).Count(x => (string?)x["url"] == MinioEndpoint && (string?)x["user"] == MinioAccessKey);
            notes.Add($"moved again: {again["moved"]}; connections for the endpoint: {same}");
            Check((string?)StoredModel(again, oldId, "OSS")["ConnectionId"] == connectionId, "moving again leaves it on the same connection");
            Check(((JArray)again["connections"]!).Count == ((JArray)state["connections"]!).Count, "and saves no other connection");

            // The upload through the moved connection (it is Upload with: configured last): the object's address.
            var result = await c.Call("test.images.uploadAll", new { windowId });
            notes.Add("upload: " + result.ToString(Formatting.None));
            var key = Typedown.Core.Services.S3Uploader.KeyFor(new Typedown.Core.Services.S3Uploader.Target { KeyPrefix = prefix }, "iu09-c.png", picture);
            var url = Typedown.Core.Services.S3Uploader.ObjectUrl(new Typedown.Core.Services.S3Uploader.Target { Endpoint = MinioEndpoint, Bucket = MinioBucket, PathStyle = true }, key).AbsoluteUri;
            Check((int)result["Uploaded"]! == 1 && (string)(await Get(c, id))["text"]! == $"# IU09\n\n![c]({url})\n", "uploaded through the connection, the object's address in the document: " + url);
            using (var back = await Minio(HttpMethod.Get, key))
                Check(back.IsSuccessStatusCode && (await back.Content.ReadAsByteArrayAsync()).SequenceEqual(picture), "the object is in the bucket with the picture's bytes");
            try { (await Minio(HttpMethod.Delete, key)).Dispose(); } catch { }
        }
        finally
        {
            if (connectionId != null && !made.Contains(connectionId)) made.Add(connectionId);
            if (made.Count > 0) { try { await ImageState(c, windowId, remove: made.ToArray()); } catch (Exception e) { notes.Add("cleanup: " + e.Message); } }
            try { await c.Call("document.save", new { documentId = id, baseRevision = await Revision(c, id) }); await c.Call("document.close", new { documentId = id }); } catch (Exception e) { notes.Add("cleanup: " + e.Message); }
        }
    }

    /// <summary>The selected item's name of a combo box.</summary>
    private static string Selected(AutomationElement box) =>
        box.GetCurrentPattern(SelectionPattern.Pattern) is SelectionPattern s && s.Current.GetSelection() is { Length: > 0 } items ? items[0].Current.Name : "";

    /// <summary>
    /// IU10: the settings of an upload, as a person uses them. WebDAV: no connection chosen, "Add cloud storage…" opens
    /// Settings > Cloud storage with a way back; a WebDAV connection added there; back, it is chosen; the folder and the
    /// public URL typed, the help under it shown; left, the upload names the connection, and uploads through it. S3: an
    /// upload on a saved connection shows only the bucket, folder and public URL; "its own fields" brings the endpoint
    /// and keys back.
    /// </summary>
    private static async Task IU10(List<string> notes)
    {
        using var c = await Session("e2e IU10");
        var run = Guid.NewGuid().ToString("N").Substring(0, 8);
        var doc = Fixture($"iu10-{run}.md", "# IU10\n\n![c](iu10-c.png)\n");
        var picture = File.ReadAllBytes(PngFile(Path.Combine(Path.GetDirectoryName(doc)!, "iu10-c.png"), System.Drawing.Color.Purple));
        var id = await Open(c, doc);
        var windowId = await WindowIdOf(c, id);
        var window = await WindowOf(windowId, c);
        var name = "IU10 dav " + run;
        var folder = $"e2e/iu10-{run}/";
        var publicUrl = "https://pics.iu10.test/";
        var connections = new List<string>();
        try
        {
            var configId = (int)(await c.Call("test.images.configure", new { windowId, method = "webdav", config = new { name = "IU10 " + run } }))["id"]!;
            await c.Call("test.window.navigate", new { windowId, route = "Settings/ImageUpload" });
            await Task.Delay(800);
            await c.Call("test.window.navigate", new { windowId, route = "Settings/UploadConfig?" + configId });
            var add = await WaitFor(window, "ImageUploadAddCloud", 15000);
            await WaitFor(window, "ImageUploadWebDavPublicUrlHelp", 5000);
            notes.Add("no WebDAV storage saved yet shown: " + (FindIn(window, "ImageUploadNoConnection") is { } none ? none.Current.Name : "(some saved before)"));
            notes.Add("shot, the WebDAV upload's settings: " + Screenshot("IU10-1-webdav-empty"));

            // Add cloud storage…: Settings > Cloud storage, with a way back to the upload.
            await Click(window, add);
            var back = await WaitFor(window, "CloudStorageBack", 10000);
            notes.Add("the way back: " + back.Current.Name);
            await Click(window, await WaitFor(window, "CloudStorageAdd", 10000));
            await SetText(window, "CloudStorageName", name);
            var webdav = await WaitFor(window, "PhoneStorageWebDav", 10000);
            ((SelectionItemPattern)webdav.GetCurrentPattern(SelectionItemPattern.Pattern)).Select();
            await SetText(window, "PhoneStorageUrl", DavUrl);
            await SetText(window, "PhoneStorageUser", DavUser);
            await c.Call("test.edition.set", new { windowId, name = "phone.storageSecret", value = "secret:" + DavPass });
            Invoke(await WaitFor(window, "CloudStorageSave"));
            await WaitGone(window, "CloudStorageName", 20000);
            notes.Add("shot, Settings > Cloud storage with the way back: " + Screenshot("IU10-2-cloud-storage"));
            await Click(window, await WaitFor(window, "CloudStorageBack", 5000));

            // Back on the upload: the connection added is chosen.
            var box = await WaitFor(window, "ImageUploadConnection", 15000);
            var chosen = "";
            await Eventually(() => Task.FromResult((chosen = Selected(box)).Contains(name)), 5000, 200);
            Check(chosen.Contains(name), "back on the upload, the connection added is chosen: " + chosen);
            await SetText(window, "ImageUploadWebDavFolder", folder);
            await SetText(window, "ImageUploadWebDavPublicUrl", publicUrl);
            notes.Add("shot, the WebDAV upload set up: " + Screenshot("IU10-3-webdav-chosen"));
            await c.Call("test.window.navigate", new { windowId, route = "Main" });
            await Task.Delay(1500);

            var state = await ImageState(c, windowId);
            var connection = ((JArray)state["connections"]!).FirstOrDefault(x => (string?)x["name"] == name);
            Check(connection != null, "the connection added is saved");
            connections.Add((string)connection!["id"]!);
            var dav = StoredModel(state, configId, "WebDav");
            notes.Add("the upload: " + dav.ToString(Formatting.None));
            Check((string?)dav["ConnectionId"] == (string?)connection["id"] && (string?)dav["UploadPath"] == folder && (string?)dav["ExternalURL"] == publicUrl, "the upload names it, with the folder and public URL typed");

            var result = await c.Call("test.images.uploadAll", new { windowId });
            notes.Add("upload: " + result.ToString(Formatting.None));
            var file = Typedown.Core.Services.S3Uploader.KeyFor(new Typedown.Core.Services.S3Uploader.Target { KeyPrefix = folder }, "iu10-c.png", picture);
            Check((int)result["Uploaded"]! == 1 && (string)(await Get(c, id))["text"]! == $"# IU10\n\n![c]({publicUrl}{EncodeKey(file)})\n", "it uploads through the connection chosen there");
            using (var read = await Dav(HttpMethod.Get, file))
                Check(read.IsSuccessStatusCode && (await read.Content.ReadAsByteArrayAsync()).SequenceEqual(picture), "the picture is on the server");

            // S3: on a saved connection only the location is the upload's; its own fields come back when chosen.
            var s3 = await c.Call("test.images.configure", new
            {
                windowId, method = "s3",
                config = new { name = "IU10 s3 " + run, bucket = MinioBucket, prefix = folder, connection = new { name = "IU10 MinIO " + run, url = MinioEndpoint, user = MinioAccessKey, secret = MinioSecret, pathStyle = true } },
            });
            connections.Add((string)s3["connectionId"]!);
            var s3Id = (int)s3["id"]!;
            await c.Call("test.window.navigate", new { windowId, route = "Settings/ImageUpload" });
            await Task.Delay(800);
            await c.Call("test.window.navigate", new { windowId, route = "Settings/UploadConfig?" + s3Id });
            box = await WaitFor(window, "ImageUploadConnection", 15000);
            await WaitFor(window, "BucketBox", 5000);
            Check(Selected(box).Contains("IU10 MinIO " + run), "the S3 upload shows its connection chosen: " + Selected(box));
            Check(FindIn(window, "EndpointBox") == null && FindIn(window, "SecretKeyBox") == null, "the endpoint and keys are not shown (they are the connection's)");
            notes.Add("shot, the S3 upload on a connection: " + Screenshot("IU10-4-s3-connection"));
            ((ExpandCollapsePattern)box.GetCurrentPattern(ExpandCollapsePattern.Pattern)).Expand();
            var own = await WaitFor(window, "ImageUploadConnection-own", 5000);
            ((SelectionItemPattern)own.GetCurrentPattern(SelectionItemPattern.Pattern)).Select();
            try { ((ExpandCollapsePattern)box.GetCurrentPattern(ExpandCollapsePattern.Pattern)).Collapse(); } catch { }
            await WaitFor(window, "EndpointBox", 5000);
            notes.Add("shot, the S3 upload on its own fields: " + Screenshot("IU10-5-s3-own"));
            await c.Call("test.window.navigate", new { windowId, route = "Main" });
            await Task.Delay(1500);
            Check(string.IsNullOrEmpty((string?)StoredModel(await ImageState(c, windowId), s3Id, "OSS")["ConnectionId"]), "its own fields chosen: the upload names no connection");
        }
        finally
        {
            try { await c.Call("test.window.navigate", new { windowId, route = "Main" }); } catch { }
            try { (await Dav(HttpMethod.Delete, folder)).Dispose(); } catch { }
            try { await ImageState(c, windowId, remove: connections.ToArray()); } catch (Exception e) { notes.Add("cleanup: " + e.Message); }
            try { await c.Call("document.save", new { documentId = id, baseRevision = await Revision(c, id) }); await c.Call("document.close", new { documentId = id }); } catch (Exception e) { notes.Add("cleanup: " + e.Message); }
        }
    }
}
