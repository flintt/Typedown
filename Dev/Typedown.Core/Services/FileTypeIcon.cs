using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Microsoft.Win32;
using Typedown.Core.Enums;
using Typedown.Core.Utilities;
using Typedown.Core.ViewModels;
using Windows.Graphics.Imaging;
using Windows.Storage.Streams;

namespace Typedown.Core.Services
{
    /// <summary>
    /// Settings > General > Markdown file icon (todo 78): the icon Explorer shows .md files with when this app opens them.
    /// The installer's file type (Tools/Installer/Typedown.iss) has the Markdown document icon shipped beside the app
    /// (Assets\MarkdownFile.ico); the user's choice - that one, the app's icon or an icon file of their own - is written
    /// over it in their own classes (HKCU\Software\Classes\&lt;Brand&gt;.Markdown\DefaultIcon), which need no
    /// administrator. A copy run from a folder (the portable zip) has no installer: choosing an icon registers the file
    /// type for the user there (name, icon, open command, "Open with" of each Markdown extension), and Remove from
    /// Windows takes exactly that away. The Store's package is left alone: its manifest names its icon, and what it would
    /// write to HKCU\Software\Classes is its own (virtualized) and never seen by Explorer.
    /// </summary>
    public static class FileTypeIcon
    {
        /// <summary>The user's classes, where the setting writes; a test host gives a root of its own (test.fileIcon.setup).</summary>
        public const string UserClasses = @"Software\Classes";

        /// <summary>A test's own classes root under HKCU in place of <see cref="UserClasses"/>; nothing is said to Explorer then.</summary>
        public static string ClassesRootOverride { get; set; }

        /// <summary>A test's mode in place of the one found (the test host is never installed nor packaged).</summary>
        public static FileTypeMode? ModeOverride { get; set; }

        /// <summary>A test's file in place of the picker's (Custom...).</summary>
        public static string PickOverride { get; set; }

        private static string ClassesRoot => ClassesRootOverride ?? UserClasses;

        // The test host writes only under a root a test gave it, never in the user's own classes.
        private static bool Held()
        {
            if (!Config.IsAutomationTestHost || ClassesRootOverride != null) return false;
            Log.Debug("file icon: not written (a test host without a test's root)");
            return true;
        }

        private static string AppName => Config.AppName;

        private static string ExePath => Environment.ProcessPath;

        private static FileTypeMode? found;

        /// <summary>
        /// Store: the package. Installed: the machine's file type (HKLM, written by the installer) opens files with this very
        /// exe. Portable: anything else - a copy unzipped somewhere, or a second copy beside an installed one.
        /// </summary>
        public static FileTypeMode Mode => ModeOverride ?? (found ??= Find());

        private static FileTypeMode Find()
        {
            if (Config.IsPackaged) return FileTypeMode.Store;
            try
            {
                using var key = Registry.LocalMachine.OpenSubKey(FileTypeKeys.ProgIdKey(UserClasses, AppName) + @"\shell\open\command");
                var command = key?.GetValue("") as string;
                if (!string.IsNullOrEmpty(command) && !string.IsNullOrEmpty(ExePath) && command.IndexOf(ExePath, StringComparison.OrdinalIgnoreCase) >= 0)
                    return FileTypeMode.Installed;
            }
            catch (Exception ex)
            {
                Log.Debug($"file icon: the machine's file type could not be read: {ex.GetType().Name}");
            }
            return FileTypeMode.Portable;
        }

        /// <summary>The setting is offered: not in the Store's package.</summary>
        public static bool Available => Mode != FileTypeMode.Store;

        /// <summary>This copy registers the file type itself (and offers Remove from Windows).</summary>
        public static bool IsPortable => Mode == FileTypeMode.Portable;

        private static string CustomFolder => Config.GetLocalFolderPath();

        private const string CustomPrefix = "MarkdownFileIcon-";

        /// <summary>
        /// An .ico or .png the user picked, as an icon file of the app's own in its data folder: an icon file as it is,
        /// a picture made into one of every size Explorer asks for. Named after its contents, so Explorer, which keeps
        /// icons by file name, shows a new one at once; the ones before are deleted. Null when it is no picture or icon
        /// Windows reads.
        /// </summary>
        public static async Task<string> ImportAsync(string source)
        {
            try
            {
                var bytes = await File.ReadAllBytesAsync(source);
                byte[] icon;
                if (IconFile.ReadSizes(bytes) != null) icon = bytes;
                else icon = IconFile.Write(await ScaleAsync(bytes));
                var name = CustomPrefix + Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(icon), 0, 6).ToLowerInvariant() + ".ico";
                var target = Path.Combine(CustomFolder, name);
                Directory.CreateDirectory(CustomFolder);
                if (!File.Exists(target)) await File.WriteAllBytesAsync(target, icon);
                foreach (var old in Directory.GetFiles(CustomFolder, CustomPrefix + "*.ico").Where(p => !string.Equals(p, target, StringComparison.OrdinalIgnoreCase)))
                {
                    try { File.Delete(old); } catch (Exception) { /* in use by Explorer: left, harmless */ }
                }
                Log.Debug($"file icon: {Path.GetExtension(source)} made into {name} ({IconFile.ReadSizes(icon).Count} sizes)");
                return target;
            }
            catch (Exception ex)
            {
                Log.Debug($"file icon: {Path.GetExtension(source)} could not be used: {ex.GetType().Name} {ex.Message}");
                return null;
            }
        }

        // A picture made into PNGs of each icon size, kept in its proportions and centred on a clear square.
        private static async Task<System.Collections.Generic.List<(int, byte[])>> ScaleAsync(byte[] picture)
        {
            using var input = new InMemoryRandomAccessStream();
            await input.WriteAsync(Windows.Security.Cryptography.CryptographicBuffer.CreateFromByteArray(picture));
            input.Seek(0);
            var decoder = await BitmapDecoder.CreateAsync(input);
            var images = new System.Collections.Generic.List<(int, byte[])>();
            foreach (var size in IconFile.Sizes)
            {
                var scale = Math.Min((double)size / decoder.OrientedPixelWidth, (double)size / decoder.OrientedPixelHeight);
                var width = (uint)Math.Max(1, Math.Round(decoder.OrientedPixelWidth * scale));
                var height = (uint)Math.Max(1, Math.Round(decoder.OrientedPixelHeight * scale));
                var transform = new BitmapTransform { ScaledWidth = width, ScaledHeight = height, InterpolationMode = BitmapInterpolationMode.Fant };
                var data = await decoder.GetPixelDataAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Straight, transform, ExifOrientationMode.RespectExifOrientation, ColorManagementMode.ColorManageToSRgb);
                var pixels = data.DetachPixelData();
                var square = new byte[size * size * 4];
                var left = (size - (int)width) / 2;
                var top = (size - (int)height) / 2;
                for (var y = 0; y < height; y++)
                    System.Buffer.BlockCopy(pixels, y * (int)width * 4, square, ((top + y) * size + left) * 4, (int)width * 4);
                using var output = new InMemoryRandomAccessStream();
                var encoder = await BitmapEncoder.CreateAsync(BitmapEncoder.PngEncoderId, output);
                encoder.SetPixelData(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Straight, (uint)size, (uint)size, 96, 96, square);
                await encoder.FlushAsync();
                var png = new byte[output.Size];
                using (var reader = new DataReader(output.GetInputStreamAt(0)))
                {
                    await reader.LoadAsync((uint)output.Size);
                    reader.ReadBytes(png);
                }
                images.Add((size, png));
            }
            return images;
        }

        /// <summary>
        /// The choice written for Explorer: an installed copy's override of the icon (taken away for the Markdown icon,
        /// the installer's own), a portable copy's whole file type when <paramref name="register"/> (or it is registered
        /// already). False when the custom icon file is not usable: nothing written, the caller goes back to the default.
        /// </summary>
        public static bool Apply(MarkdownFileIcon choice, string customPath, bool register)
        {
            if (!Available) return true;
            if (choice == MarkdownFileIcon.Custom && !IconFile.IsUsable(customPath)) return false;
            var mode = Mode;
            if (mode == FileTypeMode.Portable && !register) return true;
            if (Held()) return true;
            var appFolder = AppContext.BaseDirectory.TrimEnd('\\', '/');
            var icon = FileTypeKeys.IconValue(choice, mode, appFolder, ExePath, customPath);
            try
            {
                if (mode == FileTypeMode.Installed)
                    // Only the user's override: written whole each time, gone for the installer's icon.
                    Registry.CurrentUser.DeleteSubKeyTree(FileTypeKeys.ProgIdKey(ClassesRoot, AppName), throwOnMissingSubKey: false);
                foreach (var value in FileTypeKeys.Values(ClassesRoot, AppName, mode, icon, ExePath))
                {
                    using var key = Registry.CurrentUser.CreateSubKey(value.Key);
                    key.SetValue(value.Name, value.Data, RegistryValueKind.String);
                }
                Log.Debug($"file icon: {choice} written ({mode}{(ClassesRootOverride != null ? ", a test's root" : "")})");
            }
            catch (Exception ex)
            {
                Log.Debug($"file icon: could not be written: {ex.GetType().Name} {ex.Message}");
            }
            TellExplorer();
            return true;
        }

        /// <summary>A portable copy's registration taken away: its file type, and its entry in each extension's "Open with" (keys left empty go).</summary>
        public static void Unregister()
        {
            if (Held()) return;
            try
            {
                Registry.CurrentUser.DeleteSubKeyTree(FileTypeKeys.ProgIdKey(ClassesRoot, AppName), throwOnMissingSubKey: false);
                foreach (var ext in FileTypeKeys.MarkdownExtensions)
                {
                    var extKey = ClassesRoot + "\\" + ext;
                    using (var openWith = Registry.CurrentUser.OpenSubKey(extKey + @"\OpenWithProgids", writable: true))
                        openWith?.DeleteValue(FileTypeKeys.ProgId(AppName), throwOnMissingValue: false);
                    DeleteIfEmpty(extKey + @"\OpenWithProgids");
                    DeleteIfEmpty(extKey);
                }
                Log.Debug("file icon: the file type registered for this user taken away");
            }
            catch (Exception ex)
            {
                Log.Debug($"file icon: could not be taken away: {ex.GetType().Name} {ex.Message}");
            }
            TellExplorer();
        }

        private static void DeleteIfEmpty(string path)
        {
            using (var key = Registry.CurrentUser.OpenSubKey(path))
                if (key == null || key.SubKeyCount > 0 || key.ValueCount > 0) return;
            Registry.CurrentUser.DeleteSubKey(path, throwOnMissingSubKey: false);
        }

        /// <summary>The open command this user's classes have for the file type, or null (a portable copy not registered).</summary>
        public static string RegisteredCommand()
        {
            try
            {
                using var key = Registry.CurrentUser.OpenSubKey(FileTypeKeys.ProgIdKey(ClassesRoot, AppName) + @"\shell\open\command");
                return key?.GetValue("") as string;
            }
            catch (Exception) { return null; }
        }

        /// <summary>
        /// At start: a custom icon file gone or broken goes back to the Markdown icon (the setting too); a portable copy
        /// registered from another folder (moved, or a new version unzipped elsewhere) registers this one in its place.
        /// Off the UI thread: it reads files and the registry.
        /// </summary>
        public static void CheckAtStart(SettingsViewModel settings)
        {
            if (!Available || (Config.IsAutomationTestHost && ClassesRootOverride == null)) return;
            var choice = settings.MarkdownFileIcon;
            var path = settings.MarkdownFileIconPath;
            var registered = settings.MarkdownFileTypeRegistered;
            // The settings are set on the window's thread, as their bindings ask.
            var context = System.Threading.SynchronizationContext.Current;
            _ = Task.Run(() =>
            {
                try
                {
                    if (choice == MarkdownFileIcon.Custom && !IconFile.IsUsable(path))
                    {
                        Log.Debug("file icon: the custom icon file is gone or unreadable; back to the Markdown icon");
                        Apply(MarkdownFileIcon.Markdown, null, registered);
                        void Reset()
                        {
                            settings.MarkdownFileIcon = MarkdownFileIcon.Markdown;
                            settings.MarkdownFileIconPath = "";
                        }
                        if (context != null) context.Post(_ => Reset(), null); else Reset();
                    }
                    else if (IsPortable && registered && RegisteredCommand() != FileTypeKeys.OpenCommand(ExePath))
                    {
                        Log.Debug("file icon: registered from another folder; registered again from this one");
                        Apply(choice, path, register: true);
                    }
                }
                catch (Exception ex)
                {
                    Log.Debug($"file icon: start check failed: {ex.GetType().Name} {ex.Message}");
                }
            });
        }

        [DllImport("shell32.dll")]
        private static extern void SHChangeNotify(int eventId, uint flags, IntPtr item1, IntPtr item2);

        private const int SHCNE_ASSOCCHANGED = 0x08000000;
        private const uint SHCNF_IDLIST = 0;

        // Explorer reads file types again (and drops the icons it kept); not for a test's own root.
        private static void TellExplorer()
        {
            if (ClassesRootOverride != null) return;
            try { SHChangeNotify(SHCNE_ASSOCCHANGED, SHCNF_IDLIST, IntPtr.Zero, IntPtr.Zero); }
            catch (Exception ex) { Log.Debug($"file icon: Explorer not told: {ex.GetType().Name}"); }
        }
    }
}
