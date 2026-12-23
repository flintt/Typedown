using Microsoft.Extensions.DependencyInjection;
using System;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using Typedown.Core.Enums;
using Typedown.Core.Models;
using Typedown.Core.Utilities;
using Typedown.Core.ViewModels;

namespace Typedown.Core.Services
{
    public class ImageUpload
    {
        public ObservableCollection<ImageUploadConfig> ImageUploadConfigs { get; } = new();

        private IServiceProvider serviceProvider;

        public ImageUpload(IServiceProvider serviceProvider, SettingsViewModel settings)
        {
            this.serviceProvider = serviceProvider;
            settings.ResetSettingsCommand.OnExecute.Subscribe(async _ =>
            {
                try { await ResetDefaultConfigs(); }
                catch (Exception ex) { Utilities.Log.WriteLocal("ImageUploadReset", ex.ToString()); }
            });
            Ready = InitializeAsync(settings);
        }

        /// <summary>
        /// Completes once <see cref="ImageUploadConfigs"/> holds what the database has. The service is made for a window
        /// when it is first asked for, and the list is read in the background then: anything that looks a configuration
        /// up awaits this, or the first upload after a start (or in a new window) found none and said so.
        /// </summary>
        public Task Ready { get; }

        private async Task SeedAsync(SettingsViewModel settings)
        {
            await ResetDefaultConfigs();
            settings.ImageUploadDatabaseInitialized = true;
        }

        // Written once for all windows, marked once written (see FileExport).
        private static Task seeding;

        private async Task InitializeAsync(SettingsViewModel settings)
        {
            if (!settings.ImageUploadDatabaseInitialized)
            {
                seeding ??= SeedAsync(settings);
                await seeding;
                // Nothing to move: a new install starts with saved connections.
                settings.ImageUploadConnectionsMoved = true;
            }
            else
            {
                if (!settings.ImageUploadConnectionsMoved)
                {
                    lock (movingLock) moving ??= MoveOnceAsync(settings);
                    await moving;
                }
                await UpdateImageUploadConfigs();
            }
        }

        // Once for all windows (the first to read the configurations).
        private static readonly object movingLock = new();
        private static Task moving;

        private static async Task MoveOnceAsync(SettingsViewModel settings)
        {
            try
            {
                var (_, failed) = await MoveToSavedConnectionsAsync();
                // A locker that failed: tried again at the next start (the configurations are as they were).
                if (failed == 0) settings.ImageUploadConnectionsMoved = true;
            }
            catch (Exception ex) { Log.WriteLocal("ImageUploadMove", ex.ToString()); }
        }

        /// <summary>
        /// The first start with Settings > Cloud storage (todo 2026-12-04, "图片上传用已保存的连接"): each S3 upload with its
        /// own complete fields gets a saved S3 connection for them (one the same already saved, or a new one named as the
        /// upload; the secret key from the configuration's DPAPI copy into the credential locker) and uploads through it.
        /// Its own fields are left as they are - an older version, which knows nothing of connections, still uploads with
        /// them - and its bucket, folder and public URL stay its own. An upload not complete, or on a plain http endpoint
        /// off the local network (which a connection refuses), stays on its fields. Returns how many moved and failed.
        /// </summary>
        public static async Task<(int moved, int failed)> MoveToSavedConnectionsAsync()
        {
            int moved = 0, failed = 0;
            foreach (var config in await ConfigStore.UploadConfigsAsync())
            {
                if (config.Method != ImageUploadMethod.OSS) continue;
                try
                {
                    if (config.LoadUploadConfig() is not Models.UploadConfigModels.OSSConfigModel oss || oss.UsesConnection) continue;
                    var id = StorageImageUpload.ConnectionFor(oss.OwnFields, StorageImageUpload.NameFor(config.Name, oss.ServiceURL), LockerConnections.Instance, out var why);
                    if (id == null)
                    {
                        Log.Debug($"image upload: configuration {config.Id} stays on its own fields ({why})");
                        continue;
                    }
                    oss.ConnectionId = id;
                    config.StoreUploadConfig(oss);
                    await ConfigStore.SaveUploadConfigAsync(config);
                    moved++;
                    Log.Debug($"image upload: configuration {config.Id} now uploads through saved connection {id}");
                }
                catch (Exception ex)
                {
                    failed++;
                    Log.WriteLocal("ImageUploadMove", $"configuration {config.Id}: {ex.Message}");
                }
            }
            return (moved, failed);
        }

        /// <summary>Settings > Cloud storage's connections, for <see cref="StorageImageUpload.ConnectionFor"/>.</summary>
        private sealed class LockerConnections : StorageImageUpload.IConnections
        {
            public static readonly LockerConnections Instance = new();

            public System.Collections.Generic.IReadOnlyList<(string Id, Typedown.Storage.StorageConnection Connection)> All() =>
                StorageConnectionStore.All().Select(e => (e.Id, e.Connection)).ToList();

            public string Secret(string id) => StorageConnectionStore.Get(id)?.Connection.Secret ?? "";

            public string Save(string name, Typedown.Storage.StorageConnection connection) => StorageConnectionStore.Save(null, name, connection);
        }

        private async Task ResetDefaultConfigs()
        {
            await ConfigStore.ClearUploadConfigsAsync();
            await UpdateImageUploadConfigs();
        }

        public async Task<ImageUploadConfig> AddImageUploadConfig(string name = null, ImageUploadMethod method = 0)
        {
            // Enabled from the start: switched off, a new configuration was in neither Settings > Image > Upload with nor
            // the image's Upload menu, and nothing on its page said why.
            var res = await ConfigStore.AddUploadConfigAsync(new ImageUploadConfig() { Name = name ?? string.Empty, Method = method, IsEnable = true });
            await UpdateImageUploadConfigs();
            return res;
        }

        public async Task RemoveImageUploadConfig(int id)
        {
            await ConfigStore.RemoveUploadConfigAsync(id);
            await UpdateImageUploadConfigs();
        }

        public async Task<bool> SaveImageUploadConfig(ImageUploadConfig config)
        {
            try
            {
                await ConfigStore.SaveUploadConfigAsync(config);
                await UpdateImageUploadConfigs();
                return true;
            }
            catch (Exception ex)
            {
                Utilities.Log.WriteLocal("ImageUploadConfigSave", ex.ToString());
                return false;
            }
        }

        public async Task<ImageUploadConfig> GetImageUploadConfig(int id)
        {
            return await ConfigStore.UploadConfigAsync(id);
        }

        public async Task UpdateImageUploadConfigs()
        {
            var newItems = await ConfigStore.UploadConfigsAsync();
            ImageUploadConfigs.UpdateCollection(newItems, (a, b) => a.Id == b.Id);
        }

        /// <summary>The configuration uploads use (Settings > Image > Upload with), or null when none is chosen and enabled.</summary>
        public ImageUploadConfig DefaultConfig
        {
            get
            {
                var id = serviceProvider.GetService<SettingsViewModel>().DefaultImageUploadConfigId;
                return id.HasValue ? ImageUploadConfigs.FirstOrDefault(x => x.IsEnable && x.Id == id.Value) : null;
            }
        }

        /// <summary>What was uploaded with which configuration, for every window (Settings > Image > Upload history).</summary>
        public static UploadHistory History { get; } = new(System.IO.Path.Combine(Config.GetLocalFolderPath(), "ImageUploadHistory.json"));

        /// <summary><see cref="DefaultConfig"/> once the configurations have been read (<see cref="Ready"/>).</summary>
        public async Task<ImageUploadConfig> GetDefaultConfigAsync()
        {
            try { await Ready; }
            catch (Exception ex) { Log.Debug($"image upload: reading the configurations failed: {ex.Message}"); }
            return DefaultConfig;
        }

        public async Task<string> Upload(ImageAction.InsertImageSource source, string filePath)
        {
            if (await GetDefaultConfigAsync() is not ImageUploadConfig config)
                throw new InvalidOperationException(Locale.GetDialogString("UploadImages.NoConfig"));
            return (await UploadRemembered(config, filePath)).url;
        }

        /// <summary>
        /// The file's address under this configuration: the one it got before (same content, configuration unchanged),
        /// or a new upload. Test upload does not come here: it always uploads.
        /// </summary>
        public Task<(string url, bool reused)> UploadRemembered(ImageUploadConfig config, string filePath)
        {
            EnsurePicture(filePath);
            return History.UploadAsync(UploadHistory.Scope(config.Method.ToString(), config.Config), filePath,
                () => config.LoadUploadConfig().Upload(serviceProvider, filePath));
        }

        public async Task<string> Upload(ImageUploadConfig config, string filePath)
        {
            EnsurePicture(filePath);
            return await config.LoadUploadConfig().Upload(serviceProvider, filePath);
        }

        /// <summary>
        /// Every upload of a file comes here: only a picture goes up (audit 2026-12-23 M4). A document names its pictures
        /// by path, and one received from someone else may name any file on this computer.
        /// </summary>
        public static void EnsurePicture(string filePath)
        {
            switch (ImageFile.Check(filePath))
            {
                case ImageFile.Verdict.Missing:
                    throw new System.IO.FileNotFoundException(Locale.GetDialogString("UploadImages.FileNotFound"), filePath);
                case ImageFile.Verdict.NotImage:
                    throw new System.IO.InvalidDataException(string.Format(Locale.GetDialogString("Image.NotAPictureFile"), System.IO.Path.GetFileName(filePath)));
            }
        }
    }
}
