using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace Typedown.Core.Utilities
{
    /// <summary>
    /// Whether a file a document names is a picture, before a picture command reads, uploads, packs, moves or deletes it.
    /// A document is text anyone can write: one received from someone else may name any file -
    /// ![](C:/Users/me/.ssh/id_rsa) - and "Upload local images" sent it to a public bucket (audit 2026-12-23 M4). A
    /// picture command now acts only on a file whose name says picture and whose first bytes say so too; a renamed key
    /// file is no picture by its content, a picture without a picture's name is left alone as well.
    /// </summary>
    public static class ImageFile
    {
        public enum Verdict
        {
            Image,
            /// <summary>Not there, a folder, or a path the file system does not take (a wildcard, a stray colon).</summary>
            Missing,
            /// <summary>A file, but not a picture by its name or by its content.</summary>
            NotImage,
        }

        /// <summary>The names a picture may have: what the editor shows and the file pickers offer, and a few more.</summary>
        public static IReadOnlyCollection<string> Extensions { get; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".png", ".jpg", ".jpeg", ".jfif", ".gif", ".webp", ".bmp", ".svg", ".ico", ".tif", ".tiff", ".avif", ".heic", ".heif",
        };

        private const int HeadBytes = 4096;

        public static bool HasImageExtension(string path) =>
            !string.IsNullOrEmpty(path) && ((HashSet<string>)Extensions).Contains(Path.GetExtension(path));

        /// <summary>The kind of picture the first bytes of a file are ("png", "jpg", "svg"...), or null when they are none.</summary>
        public static string KindOf(byte[] head)
        {
            if (head == null || head.Length < 4) return null;
            if (LooksLikeSvg(head)) return "svg";
            var kind = ImageData.Sniff(head, null);
            if (kind != null && kind != "svg") return kind;
            // Big-endian TIFF (MM, 42), which ImageData.Sniff does not know.
            if (head[0] == 0x4D && head[1] == 0x4D && head[2] == 0x00 && head[3] == 0x2A) return "tiff";
            // HEIF/HEIC (an iPhone's photo): an ISO box "ftyp" with one of the HEIF brands.
            if (head.Length >= 12 && Encoding.ASCII.GetString(head, 4, 4) == "ftyp" &&
                Encoding.ASCII.GetString(head, 8, 4) is "heic" or "heix" or "hevc" or "hevx" or "heim" or "heis" or "hevm" or "hevs" or "mif1" or "msf1")
                return "heic";
            return null;
        }

        // An SVG is text: after a byte-order mark and white space it starts with markup (<svg, <?xml, <!DOCTYPE svg, or
        // a comment) and has an <svg element near the start. ImageData.Sniff wants <svg or <?xml first.
        private static bool LooksLikeSvg(byte[] head)
        {
            var text = Encoding.UTF8.GetString(head, 0, Math.Min(head.Length, HeadBytes)).TrimStart('\uFEFF', ' ', '\t', '\r', '\n');
            return text.StartsWith("<", StringComparison.Ordinal) && text.IndexOf("<svg", StringComparison.OrdinalIgnoreCase) >= 0 &&
                   (text.StartsWith("<svg", StringComparison.OrdinalIgnoreCase) || text.StartsWith("<?xml", StringComparison.OrdinalIgnoreCase) ||
                    text.StartsWith("<!DOCTYPE svg", StringComparison.OrdinalIgnoreCase) || text.StartsWith("<!--", StringComparison.Ordinal));
        }

        /// <summary>
        /// Whether the file at <paramref name="path"/> (a full path) is a picture: there, a file and not a folder, named as
        /// a picture and starting as one. Only its first bytes are read. A caller still applies
        /// <see cref="NetworkPath.MayOpenFor"/> first: this opens the file.
        /// </summary>
        public static Verdict Check(string path)
        {
            try
            {
                if (string.IsNullOrEmpty(path) || path.IndexOfAny(new[] { '*', '?' }) >= 0 && !path.StartsWith(@"\\?\", StringComparison.Ordinal))
                    return Verdict.Missing;
                if (!File.Exists(path)) return Verdict.Missing;
                if (!HasImageExtension(path)) return Verdict.NotImage;
                return IsPicture(ReadHead(path), Path.GetExtension(path)) ? Verdict.Image : Verdict.NotImage;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
            {
                return Verdict.Missing;
            }
        }

        public static bool IsImage(string path) => Check(path) == Verdict.Image;

        /// <summary>
        /// Whether a file's first bytes are a picture for a file of that extension. A picture saved under another
        /// picture's name (a JPEG called .png, as browsers often save them) is one when its signature is long enough to
        /// say so; the short ones - BMP's "BM", ICO's four bytes, SVG's text - count only under their own name, so a text
        /// file that happens to start "BM" is not a picture by being called .png.
        /// </summary>
        public static bool IsPicture(byte[] head, string extension)
        {
            var kind = KindOf(head);
            if (kind == null) return false;
            var ext = (extension ?? "").TrimStart('.').ToLowerInvariant();
            var own = kind switch
            {
                "jpg" => ext is "jpg" or "jpeg" or "jfif",
                "tiff" => ext is "tif" or "tiff",
                "heic" => ext is "heic" or "heif" or "avif",
                "avif" => ext is "avif" or "heic" or "heif",
                _ => ext == kind,
            };
            if (own) return true;
            return kind switch
            {
                "png" or "jpg" or "webp" or "avif" or "heic" or "tiff" => true,
                "gif" => head.Length >= 6 && Encoding.ASCII.GetString(head, 0, 6) is "GIF87a" or "GIF89a",
                _ => false,
            };
        }

        private static byte[] ReadHead(string path)
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            var buffer = new byte[HeadBytes];
            var read = 0;
            int n;
            while (read < buffer.Length && (n = stream.Read(buffer, read, buffer.Length - read)) > 0) read += n;
            return buffer.Take(read).ToArray();
        }

        /// <summary>
        /// Whether a file lies in a folder or below it (the document's folder: its own pictures). A document never saved has
        /// none, and no file is inside it.
        /// </summary>
        public static bool IsInside(string path, string folder)
        {
            if (string.IsNullOrEmpty(path) || string.IsNullOrEmpty(folder)) return false;
            try
            {
                var full = Path.GetFullPath(path);
                var root = Path.GetFullPath(folder);
                if (!root.EndsWith(Path.DirectorySeparatorChar)) root += Path.DirectorySeparatorChar;
                return full.StartsWith(root, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
            }
            catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
            {
                return false;
            }
        }

        /// <summary>Of the files, those outside the document's folder (all of them for a document never saved), in order.</summary>
        public static List<string> OutsideFolderOf(IEnumerable<string> files, string documentPath)
        {
            var folder = string.IsNullOrEmpty(documentPath) ? null : Path.GetDirectoryName(documentPath);
            return files.Where(f => !IsInside(f, folder)).ToList();
        }
    }
}
