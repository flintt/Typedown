using System;
using System.Net.Http;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Typedown.Core.Pages.SettingPages;
using Typedown.Core.Services;
using Typedown.Core.Utilities;
using Typedown.Storage;

namespace Typedown.Core.Models.UploadConfigModels
{
    /// <summary>
    /// Pictures onto a WebDAV connection saved in Settings > Cloud storage (2026-12-04). UploadPath is the folder under the
    /// connection's address (${year} ${month} ${day} ${filename} expand); ExternalURL, required, the address where the
    /// connection's address is read without signing in - the link is it, then the folder and the file's name
    /// (<see cref="StorageImageUpload.ToWebDav"/> says why the WebDAV address itself will not do).
    /// </summary>
    public class WebDavConfigModel : ConfigModel
    {
        public string ConnectionId { get; set; } = string.Empty;

        public override async Task<string> Upload(IServiceProvider serviceProvider, string filePath)
        {
            if (string.IsNullOrEmpty(ConnectionId) || string.IsNullOrWhiteSpace(ExternalURL))
                throw new InvalidOperationException(Locale.GetString("ImageUpload.WebDav.Incomplete"));
            var folder = serviceProvider.GetService<ImageAction>()?.ExpandPathVariables(UploadPath) ?? UploadPath;
            return await SavedStorageUpload.RunAsync(ConnectionId, StorageKind.WebDav,
                (http, connection) => StorageImageUpload.ToWebDav(http, connection, folder, ExternalURL, filePath));
        }
    }

    /// <summary>An upload through a saved connection: the connection read with its secret, a failure said as Settings > Cloud
    /// storage says it (wrong password, not allowed, not found with the address hint, the server busy and for how long).</summary>
    public static class SavedStorageUpload
    {
        private static readonly HttpClient http = StorageHttp.Create(TimeSpan.FromSeconds(60));

        public static async Task<string> RunAsync(string connectionId, StorageKind kind, Func<HttpClient, StorageConnection, Task<string>> upload)
        {
            var entry = await StorageConnectionStore.GetAsync(connectionId);
            if (entry == null || entry.Connection.Kind != kind)
                throw new InvalidOperationException(Locale.GetString("ImageUpload.Storage.Missing"));
            try
            {
                return await upload(http, entry.Connection);
            }
            catch (StorageException ex)
            {
                Log.WriteLocal("ImageUpload", $"{kind} upload: {ex.Kind} {ex.Message}");
                throw new InvalidOperationException(string.Format(Locale.GetString("ImageUpload.Storage.Failed"), entry.Shown, CloudStorageEditor.Explain(ex, entry.Shown)), ex);
            }
        }
    }
}
