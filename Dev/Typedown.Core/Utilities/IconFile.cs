using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Typedown.Core.Utilities
{
    /// <summary>
    /// A Windows icon file (.ico) read and written without Windows: the custom Markdown file icon (Settings > General,
    /// Services.FileTypeIcon) is one the reader picked, checked here before it is used, or made here from a picture.
    /// Every image in a file written here is a PNG (Windows Vista and later read PNG entries at any size).
    /// </summary>
    public static class IconFile
    {
        /// <summary>The sizes a picture is made into: what Explorer asks for from small icons to extra large ones.</summary>
        public static IReadOnlyList<int> Sizes { get; } = new[] { 16, 24, 32, 48, 64, 256 };

        private static readonly byte[] PngSignature = { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A };

        /// <summary>The bytes start as a PNG file does.</summary>
        public static bool IsPng(byte[] data) => data != null && data.Length >= PngSignature.Length && data.Take(PngSignature.Length).SequenceEqual(PngSignature);

        /// <summary>An icon file of PNG images, one per (size, PNG) given, in that order.</summary>
        public static byte[] Write(IEnumerable<(int Size, byte[] Png)> images)
        {
            var list = images?.ToList() ?? throw new ArgumentNullException(nameof(images));
            if (list.Count == 0 || list.Count > ushort.MaxValue) throw new ArgumentException("an icon has 1 to 65535 images", nameof(images));
            using var stream = new MemoryStream();
            using var writer = new BinaryWriter(stream);
            writer.Write((ushort)0);          // reserved
            writer.Write((ushort)1);          // 1: an icon (2 would be a cursor)
            writer.Write((ushort)list.Count);
            var offset = 6 + 16 * list.Count;
            foreach (var (size, png) in list)
            {
                if (size < 1 || size > 256) throw new ArgumentOutOfRangeException(nameof(images), size, "an icon image is 1 to 256 pixels");
                if (!IsPng(png)) throw new ArgumentException("not a PNG", nameof(images));
                writer.Write((byte)(size == 256 ? 0 : size)); // width, 0 for 256
                writer.Write((byte)(size == 256 ? 0 : size)); // height
                writer.Write((byte)0);        // no palette
                writer.Write((byte)0);        // reserved
                writer.Write((ushort)1);      // colour planes
                writer.Write((ushort)32);     // bits per pixel
                writer.Write((uint)png.Length);
                writer.Write((uint)offset);
                offset += png.Length;
            }
            foreach (var (_, png) in list) writer.Write(png);
            writer.Flush();
            return stream.ToArray();
        }

        /// <summary>
        /// The images' sizes in an icon file (256 for a 0 in its directory), or null when the bytes are not an icon file
        /// Windows can read: the header, at least one image, each image's bytes within the file. A file cut short, a
        /// picture renamed .ico or a cursor is not.
        /// </summary>
        public static IReadOnlyList<int> ReadSizes(byte[] data)
        {
            if (data == null || data.Length < 6 + 16) return null;
            if (BitConverter.ToUInt16(data, 0) != 0 || BitConverter.ToUInt16(data, 2) != 1) return null;
            int count = BitConverter.ToUInt16(data, 4);
            if (count == 0 || data.Length < 6 + 16L * count) return null;
            var sizes = new List<int>(count);
            for (var i = 0; i < count; i++)
            {
                var entry = 6 + 16 * i;
                var length = BitConverter.ToUInt32(data, entry + 8);
                var at = BitConverter.ToUInt32(data, entry + 12);
                if (length == 0 || at < 6 + 16L * count || at + (long)length > data.Length) return null;
                sizes.Add(data[entry] == 0 ? 256 : data[entry]);
            }
            return sizes;
        }

        /// <summary>The file is an icon file Windows can read (<see cref="ReadSizes"/>); false when it is gone or unreadable.</summary>
        public static bool IsUsable(string path)
        {
            try
            {
                return !string.IsNullOrEmpty(path) && File.Exists(path) && ReadSizes(File.ReadAllBytes(path)) != null;
            }
            catch (Exception)
            {
                return false;
            }
        }
    }

    /// <summary>How this copy of the app stands to Windows' file types.</summary>
    public enum FileTypeMode
    {
        /// <summary>The Store's package: its manifest names the icon, and what it writes to HKCU\Software\Classes is its own (virtualized).</summary>
        Store,

        /// <summary>Installed by the setup program, which registered the file type for the machine: only the icon is the user's.</summary>
        Installed,

        /// <summary>Run from a folder (the portable zip): nothing registered unless the user does it here, for their own account.</summary>
        Portable,
    }

    /// <summary>One registry value under HKEY_CURRENT_USER: the key's path, the value's name ("" the default) and its text.</summary>
    public sealed record RegistryValue(string Key, string Name, string Data);

    /// <summary>
    /// What the Markdown file icon setting writes under the user's classes (HKCU\Software\Classes, or the root a test
    /// gives), and what it takes away again - worked out here, written by Services.FileTypeIcon.
    /// </summary>
    public static class FileTypeKeys
    {
        /// <summary>
        /// The Markdown extensions the installer offers the app for (Tools/Installer/Typedown.iss, MarkdownExtensions);
        /// .txt and .text left out: a copy registered per user is offered for Markdown files only.
        /// </summary>
        public static IReadOnlyList<string> MarkdownExtensions { get; } = new[] { ".md", ".markdown", ".mdown", ".mkdn", ".mkd", ".mdwn", ".mdtxt", ".mdtext", ".rmd" };

        /// <summary>The file type's name, as the installer names it (MyAppAssocKey): "&lt;brand&gt;.Markdown".</summary>
        public static string ProgId(string appName) => appName + ".Markdown";

        /// <summary>The file type's description Explorer shows, as the installer has it (MyAppAssocName).</summary>
        public static string TypeName(string appName) => appName + " Markdown";

        /// <summary>The key of the file type under the classes root.</summary>
        public static string ProgIdKey(string classesRoot, string appName) => classesRoot + "\\" + ProgId(appName);

        /// <summary>The open command, as the installer writes it.</summary>
        public static string OpenCommand(string exePath) => "\"" + exePath + "\" \"%1\"";

        /// <summary>
        /// The icon Explorer is to show, as a DefaultIcon value: the Markdown document icon shipped beside the app, the
        /// app's own icon, or the custom icon file. Null for the Markdown icon of an installed copy: the installer's own
        /// value (HKLM) is that icon, and the user's override is taken away instead.
        /// </summary>
        public static string IconValue(Enums.MarkdownFileIcon choice, FileTypeMode mode, string appFolder, string exePath, string customPath) => choice switch
        {
            Enums.MarkdownFileIcon.App => exePath + ",0",
            Enums.MarkdownFileIcon.Custom when !string.IsNullOrEmpty(customPath) => customPath,
            _ when mode == FileTypeMode.Installed => null,
            _ => appFolder + @"\Assets\MarkdownFile.ico",
        };

        /// <summary>
        /// The values to write. Installed: the file type's name and its DefaultIcon only (the name too: a key the user's
        /// classes have shows its own values, and without it Explorer would call the type "MD File"). Portable: the file
        /// type whole - name, icon, open command - and the app in each Markdown extension's "Open with" list. Nothing for
        /// the Store's package, nor for an installed copy without an icon of the user's (<see cref="IconValue"/> null).
        /// </summary>
        public static IReadOnlyList<RegistryValue> Values(string classesRoot, string appName, FileTypeMode mode, string iconValue, string exePath)
        {
            var list = new List<RegistryValue>();
            if (mode == FileTypeMode.Store || (mode == FileTypeMode.Installed && iconValue == null)) return list;
            var progIdKey = ProgIdKey(classesRoot, appName);
            list.Add(new RegistryValue(progIdKey, "", TypeName(appName)));
            if (iconValue != null) list.Add(new RegistryValue(progIdKey + "\\DefaultIcon", "", iconValue));
            if (mode == FileTypeMode.Portable)
            {
                list.Add(new RegistryValue(progIdKey + "\\shell\\open\\command", "", OpenCommand(exePath)));
                foreach (var ext in MarkdownExtensions)
                    list.Add(new RegistryValue(classesRoot + "\\" + ext + "\\OpenWithProgids", ProgId(appName), ""));
            }
            return list;
        }
    }
}
