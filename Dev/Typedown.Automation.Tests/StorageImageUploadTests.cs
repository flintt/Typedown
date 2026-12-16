using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Typedown.Core.Services;
using Typedown.Storage;
using Xunit;

namespace Typedown.Automation.Tests
{
    /// <summary>Image upload through a connection saved in Settings > Cloud storage: the S3 and WebDAV uploads, and an
    /// older S3 configuration's own fields moved over to a saved connection at the first start.</summary>
    public class StorageImageUploadTests
    {
        private sealed class Connections : StorageImageUpload.IConnections
        {
            public readonly List<(string Id, string Name, StorageConnection Connection)> Saved = new();
            public IReadOnlyList<(string Id, StorageConnection Connection)> All() => Saved.Select(s => (s.Id, s.Connection with { Secret = "" })).ToList();
            public string Secret(string id) => Saved.First(s => s.Id == id).Connection.Secret;
            public string Save(string name, StorageConnection connection)
            {
                var id = "c" + (Saved.Count + 1);
                Saved.Add((id, name, connection));
                return id;
            }
        }

        private static StorageImageUpload.OssFields R2 => new("https://acct.r2.cloudflarestorage.com/", "auto", "AKID", "SECRET", false);

        [Fact]
        public void A_complete_S3_configuration_becomes_a_saved_connection_with_its_secret()
        {
            var store = new Connections();
            var id = StorageImageUpload.ConnectionFor(R2, "My R2", store, out var why);
            Assert.Null(why);
            Assert.Equal("c1", id);
            var (_, name, c) = Assert.Single(store.Saved);
            Assert.Equal("My R2", name);
            Assert.Equal(StorageKind.S3, c.Kind);
            Assert.Equal("https://acct.r2.cloudflarestorage.com", c.Url);
            Assert.Equal("auto", c.Region);
            Assert.Equal("AKID", c.User);
            Assert.Equal("SECRET", c.Secret);
            Assert.False(c.PathStyle);
            // The bucket stays the upload's own (a location under the connection).
            Assert.Equal("", c.Bucket);
            Assert.Equal("", c.Folder);
        }

        [Fact]
        public void The_same_account_saved_already_is_used_not_saved_twice()
        {
            var store = new Connections();
            store.Saved.Add(("phone", "", new StorageConnection { Kind = StorageKind.S3, Url = "acct.r2.cloudflarestorage.com", Region = "auto", User = "AKID", Secret = "SECRET", Bucket = "inbox", Folder = "Typeleaf Inbox/" }));
            Assert.Equal("phone", StorageImageUpload.ConnectionFor(R2, "R2", store, out _));
            Assert.Single(store.Saved);
            // Run again (a second configuration with the same account, or the next start): still the one.
            Assert.Equal("phone", StorageImageUpload.ConnectionFor(R2 with { Endpoint = "HTTPS://acct.r2.cloudflarestorage.com" }, "R2", store, out _));
            Assert.Single(store.Saved);
        }

        [Fact]
        public void Another_secret_region_addressing_or_kind_is_another_connection()
        {
            var store = new Connections();
            store.Saved.Add(("dav", "", new StorageConnection { Kind = StorageKind.WebDav, Url = "https://acct.r2.cloudflarestorage.com/", User = "AKID", Secret = "SECRET" }));
            store.Saved.Add(("old", "", R2.ToConnection() with { Secret = "OLD" }));
            store.Saved.Add(("region", "", R2.ToConnection() with { Region = "us-east-1" }));
            store.Saved.Add(("path", "", R2.ToConnection() with { PathStyle = true }));
            var id = StorageImageUpload.ConnectionFor(R2, "R2", store, out _);
            Assert.Equal("c5", id);
            Assert.Equal(5, store.Saved.Count);
        }

        [Fact]
        public void An_empty_region_is_us_east_1_on_both_sides()
        {
            var store = new Connections();
            store.Saved.Add(("east", "", R2.ToConnection() with { Region = "us-east-1" }));
            Assert.Equal("east", StorageImageUpload.ConnectionFor(R2 with { Region = "" }, "R2", store, out _));
        }

        [Fact]
        public void An_incomplete_or_plain_http_configuration_stays_on_its_fields()
        {
            var store = new Connections();
            Assert.Null(StorageImageUpload.ConnectionFor(R2 with { SecretKey = "" }, "x", store, out var why));
            Assert.Equal(StorageImageUpload.NotMoved.Incomplete, why);
            Assert.Null(StorageImageUpload.ConnectionFor(R2 with { AccessKey = " " }, "x", store, out why));
            Assert.Equal(StorageImageUpload.NotMoved.Incomplete, why);
            Assert.Null(StorageImageUpload.ConnectionFor(R2 with { Endpoint = "" }, "x", store, out why));
            Assert.Equal(StorageImageUpload.NotMoved.Incomplete, why);
            // The upload took plain http anywhere; a connection only on the local network.
            Assert.Null(StorageImageUpload.ConnectionFor(R2 with { Endpoint = "http://s3.example.com" }, "x", store, out why));
            Assert.Equal(StorageImageUpload.NotMoved.PlainHttp, why);
            Assert.Empty(store.Saved);
            Assert.Equal("c1", StorageImageUpload.ConnectionFor(R2 with { Endpoint = "http://192.168.1.5:9000", PathStyle = true }, "x", store, out why));
            Assert.Null(why);
        }

        [Fact]
        public void A_moved_connection_is_named_as_the_upload_or_by_its_host()
        {
            Assert.Equal("Blog pictures", StorageImageUpload.NameFor(" Blog pictures ", "x"));
            Assert.Equal("acct.r2.cloudflarestorage.com", StorageImageUpload.NameFor("", "acct.r2.cloudflarestorage.com/"));
        }

        private sealed class Server : HttpMessageHandler
        {
            public readonly List<(string Method, string Url, string? Type, byte[]? Body, string? Auth)> Seen = new();
            public Func<HttpRequestMessage, HttpStatusCode> Status = _ => HttpStatusCode.OK;
            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                Seen.Add((request.Method.Method, request.RequestUri!.AbsoluteUri, request.Content?.Headers.ContentType?.MediaType,
                    request.Content == null ? null : await request.Content.ReadAsByteArrayAsync(cancellationToken), request.Headers.TryGetValues("Authorization", out var a) ? string.Join(",", a) : null));
                return new HttpResponseMessage(Status(request)) { Content = new StringContent("") };
            }
        }

        private static string Picture(string name, byte[] bytes)
        {
            var folder = Path.Combine(Path.GetTempPath(), "storage-image-upload-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            var file = Path.Combine(folder, name);
            File.WriteAllBytes(file, bytes);
            return file;
        }

        [Fact]
        public async Task S3_through_a_connection_puts_what_the_own_fields_put_and_says_the_same_address()
        {
            var file = Picture("我的 图.PNG", new byte[] { 1, 2, 3 });
            var connection = new StorageConnection { Kind = StorageKind.S3, Url = "http://127.0.0.1:9000", User = "AK", Secret = "SK", PathStyle = true, Bucket = "ignored", Folder = "ignored/" };
            foreach (var publicBase in new[] { "", "https://img.example.test/" })
            {
                var server = new Server();
                var url = await StorageImageUpload.ToS3(new HttpClient(server), connection, "pics", "blog/2026", publicBase, file);
                var target = new S3Uploader.Target { Endpoint = "http://127.0.0.1:9000", Bucket = "pics", PathStyle = true, KeyPrefix = "blog/2026", PublicBaseUrl = publicBase };
                var key = S3Uploader.KeyFor(target, "我的 图.PNG", new byte[] { 1, 2, 3 });
                Assert.Equal(S3Uploader.PublicUrl(target, key), url);
                var put = Assert.Single(server.Seen);
                Assert.Equal("PUT", put.Method);
                Assert.Equal(S3Uploader.ObjectUrl(target, key).AbsoluteUri, put.Url);
                Assert.Equal("image/png", put.Type);
                Assert.Equal(new byte[] { 1, 2, 3 }, put.Body);
                Assert.StartsWith("AWS4-HMAC-SHA256 Credential=AK/", put.Auth);
            }
        }

        [Fact]
        public async Task S3_refusals_are_storage_errors_and_a_busy_server_is_left_alone()
        {
            StorageClient.ClearBackOff();
            var file = Picture("a.png", new byte[] { 9 });
            var connection = new StorageConnection { Kind = StorageKind.S3, Url = "https://s3.busy.test", User = "AK", Secret = "SK" };
            var server = new Server { Status = _ => HttpStatusCode.ServiceUnavailable };
            var busy = await Assert.ThrowsAsync<StorageException>(() => StorageImageUpload.ToS3(new HttpClient(server), connection, "b", "", "", file));
            Assert.Equal(StorageError.Busy, busy.Kind);
            // Not asked again for now.
            var again = await Assert.ThrowsAsync<StorageException>(() => StorageImageUpload.ToS3(new HttpClient(server), connection, "b", "", "", file));
            Assert.Equal(StorageError.Busy, again.Kind);
            Assert.Single(server.Seen);
            StorageClient.ClearBackOff();
        }

        [Fact]
        public async Task WebDAV_puts_into_the_folder_making_it_when_missing_and_links_the_public_address()
        {
            var file = Picture("shot one.png", new byte[] { 4, 5 });
            var connection = new StorageConnection { Kind = StorageKind.WebDav, Url = "http://192.168.1.2:8780/dav", User = "u", Secret = "p", Folder = "Typeleaf Inbox/" };
            var made = new HashSet<string>();
            var server = new Server
            {
                // The folder is not there until made (409 to a PUT into it; MKCOL 409 while the level above is missing).
                Status = r => r.Method.Method == "PUT" ? (made.Contains("http://192.168.1.2:8780/dav/img/2026/") ? HttpStatusCode.Created : HttpStatusCode.Conflict)
                    : r.Method.Method == "MKCOL" ? (r.RequestUri!.AbsoluteUri == "http://192.168.1.2:8780/dav/img/" || made.Contains("http://192.168.1.2:8780/dav/img/")
                        ? Made(r.RequestUri!.AbsoluteUri) : HttpStatusCode.Conflict) : HttpStatusCode.OK,
            };
            HttpStatusCode Made(string url) { made.Add(url); return HttpStatusCode.Created; }
            var url = await StorageImageUpload.ToWebDav(new HttpClient(server), connection, "/img/2026/", "https://pics.example.test/files/", file);
            var name = S3Uploader.KeyFor(new S3Uploader.Target(), "shot one.png", new byte[] { 4, 5 });
            Assert.Equal("https://pics.example.test/files/img/2026/" + Uri.EscapeDataString(name), url);
            var puts = server.Seen.Where(s => s.Method == "PUT").ToList();
            Assert.Equal(2, puts.Count);
            Assert.All(puts, p => Assert.Equal("http://192.168.1.2:8780/dav/img/2026/" + Uri.EscapeDataString(name), p.Url));
            Assert.Equal("image/png", puts[1].Type);
            Assert.Equal(new byte[] { 4, 5 }, puts[1].Body);
            Assert.StartsWith("Basic ", puts[1].Auth);
            Assert.Contains("http://192.168.1.2:8780/dav/img/2026/", made);
        }

        [Fact]
        public async Task WebDAV_without_a_public_address_or_with_a_wrong_password_is_refused()
        {
            var file = Picture("a.png", new byte[] { 1 });
            var connection = new StorageConnection { Kind = StorageKind.WebDav, Url = "https://dav.example.test/", User = "u", Secret = "wrong" };
            var server = new Server { Status = _ => HttpStatusCode.Unauthorized };
            await Assert.ThrowsAsync<ArgumentException>(() => StorageImageUpload.ToWebDav(new HttpClient(server), connection, "", " ", file));
            Assert.Empty(server.Seen);
            var e = await Assert.ThrowsAsync<StorageException>(() => StorageImageUpload.ToWebDav(new HttpClient(server), connection, "", "https://pub.test", file));
            Assert.Equal(StorageError.Unauthorized, e.Kind);
        }

        [Fact]
        public async Task Two_pictures_of_one_name_get_two_keys_and_one_there_already_is_never_written_over()
        {
            // Two PCs pasting "image.png" into one folder: different pictures, different keys.
            var a = S3Uploader.KeyFor(new S3Uploader.Target { KeyPrefix = "img" }, "image.png", new byte[] { 1 });
            var b = S3Uploader.KeyFor(new S3Uploader.Target { KeyPrefix = "img" }, "image.png", new byte[] { 2 });
            Assert.NotEqual(a, b);

            var file = Picture("image.png", new byte[] { 1 });
            var s3 = new StorageConnection { Kind = StorageKind.S3, Url = "https://s3.example.test", User = "AK", Secret = "SK" };
            var dav = new StorageConnection { Kind = StorageKind.WebDav, Url = "https://dav.example.test/", User = "u", Secret = "p" };
            foreach (var connection in new[] { s3, dav })
            {
                // Something of the name there: 412 to the conditional write, nothing written over, the address all the same.
                var server = new Server { Status = r => r.Headers.TryGetValues("If-None-Match", out var v) && v.Single() == "*" ? HttpStatusCode.PreconditionFailed : HttpStatusCode.OK };
                var url = connection.Kind == StorageKind.S3
                    ? await StorageImageUpload.ToS3(new HttpClient(server), connection, "b", "img", "https://pub.test/", file)
                    : await StorageImageUpload.ToWebDav(new HttpClient(server), connection, "img", "https://pub.test/", file);
                Assert.Equal("https://pub.test/" + a, url);
                Assert.Single(server.Seen);
                // A service that does not take the condition (501): written plainly.
                server = new Server { Status = r => r.Headers.Contains("If-None-Match") ? HttpStatusCode.NotImplemented : HttpStatusCode.OK };
                if (connection.Kind == StorageKind.S3) await StorageImageUpload.ToS3(new HttpClient(server), connection, "b", "img", "", file);
                else await StorageImageUpload.ToWebDav(new HttpClient(server), connection, "img", "https://pub.test/", file);
                Assert.Equal(2, server.Seen.Count(x => x.Method == "PUT"));
            }
        }

        [Fact]
        public async Task The_uploads_own_fields_write_only_new_objects_too()
        {
            var file = Picture("image.png", new byte[] { 7 });
            var target = new S3Uploader.Target { Endpoint = "https://s3.example.test", Bucket = "pics", AccessKey = "AK", SecretKey = "SK" };
            var server = new Server { Status = r => HttpStatusCode.PreconditionFailed };
            var url = await S3Uploader.UploadAsync(new HttpClient(server), target, file);
            Assert.StartsWith("https://pics.s3.example.test/image-", url);
            Assert.Single(server.Seen);
        }
    }
}
