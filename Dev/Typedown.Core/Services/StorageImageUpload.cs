#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Typedown.Storage;

namespace Typedown.Core.Services
{
    /// <summary>
    /// Image upload through a connection saved in Settings > Cloud storage (the user, 2026-12-04: "图片也可以使用配置的账户";
    /// docs/remote-storage-design.md §1: the connection says where the service is and as whom, the upload keeps its own
    /// location under it - S3 a bucket and folder, WebDAV a folder - and the public address its links use). Plain .NET, so
    /// the tests run it anywhere; the settings pages and the credential locker are the Windows side's.
    /// </summary>
    public static class StorageImageUpload
    {
        /// <summary>
        /// The picture into the bucket through the saved S3 connection, as the S3 upload with its own fields puts it
        /// (<see cref="S3Uploader"/>): the same key (the folder, the file's name with 8 hex digits of its SHA-256), the
        /// same content type, the same address back (the public URL and the key, or the object's address at the endpoint).
        /// Written only where nothing of the name is (If-None-Match: *): the name carries the picture's hash, so one there
        /// is the same picture, and another PC's picture of the same name is never written over.
        /// Throws <see cref="StorageException"/> saying what failed; a server that said 503 or 429 is left alone for the
        /// time it asked (<see cref="StorageClient"/>'s back-off).
        /// </summary>
        public static async Task<string> ToS3(HttpClient http, StorageConnection connection, string bucket, string folder, string? publicBaseUrl,
            string filePath, CancellationToken ct = default)
        {
            var content = await File.ReadAllBytesAsync(filePath, ct).ConfigureAwait(false);
            var key = S3Uploader.KeyFor(new S3Uploader.Target { KeyPrefix = folder }, Path.GetFileName(filePath), content);
            var at = new StorageLocation("", bucket, "").On(connection with { Kind = StorageKind.S3 });
            await new S3Client(http, at).PutNew(key, content, S3Uploader.ContentType(filePath), ct).ConfigureAwait(false);
            return S3Uploader.PublicUrl(new S3Uploader.Target { Endpoint = at.Url, Bucket = at.Bucket, PathStyle = at.PathStyle, PublicBaseUrl = publicBaseUrl ?? "" }, key);
        }

        /// <summary>
        /// The picture into the folder under the saved WebDAV connection's address (missing folders made: MKCOL when the
        /// server says 409), named as on S3; its address is <paramref name="publicBaseUrl"/> - where the connection's
        /// address can be read without signing in - then the folder and the name. Required: the editor (a web page that
        /// shows pictures without asking for passwords), other devices and readers open the link without the WebDAV
        /// password, so the WebDAV address itself would show a broken picture everywhere.
        /// </summary>
        public static async Task<string> ToWebDav(HttpClient http, StorageConnection connection, string folder, string publicBaseUrl,
            string filePath, CancellationToken ct = default)
        {
            if (string.IsNullOrWhiteSpace(publicBaseUrl)) throw new ArgumentException("a public address is required", nameof(publicBaseUrl));
            var content = await File.ReadAllBytesAsync(filePath, ct).ConfigureAwait(false);
            var path = S3Uploader.KeyFor(new S3Uploader.Target { KeyPrefix = folder }, Path.GetFileName(filePath), content);
            var at = new StorageLocation("", "", "").On(connection with { Kind = StorageKind.WebDav });
            await new WebDavClient(http, at).PutNew(path, content, S3Uploader.ContentType(filePath), ct).ConfigureAwait(false);
            return PublicUrl(publicBaseUrl, path);
        }

        /// <summary>The public address of a path under the connection's address: the base, "/", each segment encoded.</summary>
        public static string PublicUrl(string publicBaseUrl, string path) =>
            publicBaseUrl.Trim().TrimEnd('/') + "/" + StorageClient.EncodePath(path.TrimStart('/'));

        /// <summary>The S3 upload's own fields (endpoint, region, keys, addressing), as an older version saved them.</summary>
        public sealed record OssFields(string Endpoint, string Region, string AccessKey, string SecretKey, bool PathStyle)
        {
            /// <summary>Enough to sign in with (the bucket is the upload's own, kept where it is).</summary>
            public bool Complete => !string.IsNullOrWhiteSpace(Endpoint) && !string.IsNullOrWhiteSpace(AccessKey) && !string.IsNullOrEmpty(SecretKey);

            public StorageConnection ToConnection() => new StorageConnection
            {
                Kind = StorageKind.S3, Url = Endpoint, Region = Region ?? "", User = AccessKey, Secret = SecretKey, PathStyle = PathStyle,
            }.Normalized();
        }

        /// <summary>Where the saved connections are (Settings > Cloud storage's store; a list in memory in the tests).</summary>
        public interface IConnections
        {
            /// <summary>Every connection, without its secret.</summary>
            IReadOnlyList<(string Id, StorageConnection Connection)> All();
            /// <summary>The connection's secret ("" when it has none).</summary>
            string Secret(string id);
            /// <summary>Saved as a new connection, its secret to the credential locker; its id back.</summary>
            string Save(string name, StorageConnection connection);
        }

        /// <summary>Why a configuration was not moved over (null when it was).</summary>
        public enum NotMoved { Incomplete, PlainHttp }

        /// <summary>
        /// The first start with saved connections: an S3 upload that has its own complete fields gets a connection for them
        /// - one already saved with the same endpoint, region, addressing, access key and secret, or a new one named
        /// <paramref name="name"/> (its secret into the credential locker). Returns the connection's id, or null with
        /// <paramref name="why"/> when it stays as it is: fields not complete, or a plain http endpoint off the local network
        /// (the upload took it; a connection does not).
        /// </summary>
        public static string? ConnectionFor(OssFields fields, string name, IConnections store, out NotMoved? why)
        {
            why = null;
            if (!fields.Complete) { why = NotMoved.Incomplete; return null; }
            var wanted = fields.ToConnection();
            if (!Uri.TryCreate(wanted.Url, UriKind.Absolute, out var uri) || !PlainHttp.Allowed(uri)) { why = NotMoved.PlainHttp; return null; }
            static string Region(string r) => string.IsNullOrWhiteSpace(r) ? "us-east-1" : r.Trim();
            foreach (var (id, saved) in store.All())
            {
                var c = saved.Normalized();
                if (c.Kind == StorageKind.S3 && string.Equals(c.Url, wanted.Url, StringComparison.OrdinalIgnoreCase) && Region(c.Region) == Region(wanted.Region)
                    && c.PathStyle == wanted.PathStyle && c.User == wanted.User && store.Secret(id) == wanted.Secret)
                    return id;
            }
            return store.Save(name ?? "", wanted);
        }

        /// <summary>The name a moved-over upload's connection gets: the upload configuration's, else the endpoint's host.</summary>
        public static string NameFor(string configName, string endpoint)
        {
            if (!string.IsNullOrWhiteSpace(configName)) return configName.Trim();
            var url = StorageConnection.NormalizeUrl(endpoint, StorageKind.S3);
            return Uri.TryCreate(url, UriKind.Absolute, out var u) ? u.Host : url;
        }
    }
}
