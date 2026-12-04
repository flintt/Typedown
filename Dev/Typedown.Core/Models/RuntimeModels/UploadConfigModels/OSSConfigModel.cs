using System;
using System.Net.Http;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Newtonsoft.Json;
using Typedown.Core.Services;
using Typedown.Core.Utilities;

namespace Typedown.Core.Models.UploadConfigModels
{
    /// <summary>
    /// An S3-compatible bucket (Amazon S3, Cloudflare R2, Aliyun OSS, Tencent COS, MinIO, ...). The stored names are the
    /// upstream ones: ServiceURL is the endpoint, RegionEndpoint the region, UploadPath the folder in the bucket
    /// (${year} ${month} ${day} ${filename} expand), ExternalURL the public address of the bucket (a CDN or a custom
    /// domain; empty: the object's address at the endpoint).
    /// </summary>
    public class OSSConfigModel : ConfigModel
    {
        public string AccessKey { get; set; } = string.Empty;

        /// <summary>Kept encrypted for this Windows user (DPAPI) in the configuration, like the HedgeDoc password.</summary>
        [JsonIgnore]
        public string SecretKey { get => Secret.Unprotect(ProtectedSecretKey); set => ProtectedSecretKey = Secret.Protect(value ?? string.Empty); }

        public string ProtectedSecretKey { get; set; } = string.Empty;

        public string BucketName { get; set; } = string.Empty;

        public string ServiceURL { get; set; } = string.Empty;

        public string RegionEndpoint { get; set; } = string.Empty;

        /// <summary>endpoint/bucket/key instead of bucket.endpoint/key.</summary>
        public bool PathStyle { get; set; }

        /// <summary>
        /// A connection saved in Settings > Cloud storage to upload through (its endpoint, region, addressing and keys),
        /// or empty for the fields above. The bucket, the folder and the public URL stay this upload's own. The fields
        /// above are kept as they were when one is chosen: an older version, which does not know this, still uploads.
        /// </summary>
        public string ConnectionId { get; set; } = string.Empty;

        [JsonIgnore]
        public bool UsesConnection => !string.IsNullOrEmpty(ConnectionId);

        [JsonIgnore]
        public StorageImageUpload.OssFields OwnFields => new(ServiceURL ?? "", RegionEndpoint ?? "", (AccessKey ?? "").Trim(), SecretKey ?? "", PathStyle);

        private static readonly HttpClient client = Typedown.Storage.StorageHttp.Create(TimeSpan.FromSeconds(60));

        public override async Task<string> Upload(IServiceProvider serviceProvider, string filePath)
        {
            if (UsesConnection)
            {
                if (string.IsNullOrWhiteSpace(BucketName))
                    throw new InvalidOperationException(Locale.GetString("ImageUpload.S3.BucketMissing"));
                var folder = serviceProvider.GetService<ImageAction>()?.ExpandPathVariables(UploadPath) ?? UploadPath;
                return await SavedStorageUpload.RunAsync(ConnectionId, Typedown.Storage.StorageKind.S3,
                    (http, connection) => StorageImageUpload.ToS3(http, connection, BucketName.Trim(), folder, ExternalURL, filePath));
            }
            if (string.IsNullOrWhiteSpace(ServiceURL) || string.IsNullOrWhiteSpace(BucketName) || string.IsNullOrWhiteSpace(AccessKey) || string.IsNullOrEmpty(SecretKey))
                throw new InvalidOperationException(Locale.GetString("ImageUpload.S3.Incomplete"));
            var prefix = serviceProvider.GetService<ImageAction>()?.ExpandPathVariables(UploadPath) ?? UploadPath;
            var target = new S3Uploader.Target
            {
                Endpoint = ServiceURL.Trim(),
                Region = RegionEndpoint,
                Bucket = BucketName.Trim(),
                AccessKey = AccessKey.Trim(),
                SecretKey = SecretKey,
                PathStyle = PathStyle,
                KeyPrefix = prefix,
                PublicBaseUrl = ExternalURL,
            };
            var host = Uri.TryCreate(target.Endpoint.Contains("://") ? target.Endpoint : "https://" + target.Endpoint, UriKind.Absolute, out var u) ? u.Host : target.Endpoint;
            try { return await S3Uploader.UploadAsync(client, target, filePath); }
            // Said as Settings > Cloud storage says it, the storage named (the status and code in the log).
            catch (S3Uploader.RefusedException ex)
            {
                var kind = ex.Code is "SignatureDoesNotMatch" or "InvalidAccessKeyId" || ex.Status == 401 ? Typedown.Storage.StorageError.Unauthorized
                    : ex.Code is "NoSuchBucket" || ex.Status == 404 ? Typedown.Storage.StorageError.NotFound
                    : ex.Status == 403 ? Typedown.Storage.StorageError.Forbidden
                    : ex.Status is 503 or 429 ? Typedown.Storage.StorageError.Busy
                    : Typedown.Storage.StorageError.Unexpected;
                var e = new Typedown.Storage.StorageException(kind, ex.Message, ex.Status, ex.Code, ex);
                throw new InvalidOperationException(string.Format(Locale.GetString("ImageUpload.Storage.Failed"), host, Typedown.Core.Pages.SettingPages.CloudStorageEditor.Explain(e, host)), ex);
            }
            catch (HttpRequestException ex)
            {
                throw new InvalidOperationException(string.Format(Locale.GetString("ImageUpload.Storage.Failed"), host, Typedown.Core.Pages.SettingPages.CloudStorageEditor.ExplainOther(ex)), ex);
            }
            catch (TaskCanceledException ex)
            {
                throw new InvalidOperationException(string.Format(Locale.GetString("ImageUpload.Storage.Failed"), host,
                    Typedown.Core.Pages.SettingPages.CloudStorageEditor.Explain(Typedown.Storage.StorageException.NoAnswer(host, client.Timeout, ex), host)), ex);
            }
        }
    }
}
