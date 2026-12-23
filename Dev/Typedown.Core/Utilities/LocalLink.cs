using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace Typedown.Core.Utilities
{
    /// <summary>
    /// Where a link in a document leads on this computer: a file or a folder, by a path relative to the document's
    /// folder, an absolute path or a file:/// address. A Markdown destination is written as an address: "my%20notes.md",
    /// "%E4%B8%AD.md", "notes.md#part" (from flintt/Typedown#8). Taken as it was written, none of them was found and a
    /// click did nothing. A file's own name can hold a '%' or a '#' as well: the decoded path is taken when it exists,
    /// else the path as written.
    /// </summary>
    public static class LocalLink
    {
        public enum Kind
        {
            /// <summary>Not a place on this computer (a web address, mail, an anchor in the document): opened as a link.</summary>
            NotLocal,
            File,
            Folder,
            /// <summary>A local path with nothing there; Path is where it was looked for (or the path as written, with no folder to look in).</summary>
            Missing,
            /// <summary>
            /// A path on another computer than the document's (a network path, NetworkPath.MayOpenFor): not looked at -
            /// looking signs in to that computer - and opened only when the reader says so. Path is the path as resolved.
            /// </summary>
            OtherComputer,
        }

        public readonly record struct Target(Kind Kind, string Path);

        // Two letters or more: one letter and a colon is a drive, with a separator after it or not. "c:payload.exe" (relative
        // to the current folder of drive C) was taken as a scheme and handed to the shell as it was, never checked as a
        // program (the audit of 2026-12-23, M2 c); it is a path here, found from the document's folder.
        private static readonly Regex scheme = new(@"^[a-z][a-z0-9+.\-]+:", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        /// <summary>
        /// The link's destination as the page has it (the anchor's href), resolved against the document's folder; no folder
        /// (a document never saved) leaves a relative path missing.
        /// </summary>
        public static Target Resolve(string destination, string documentFolder)
        {
            var link = destination?.Trim();
            if (string.IsNullOrEmpty(link) || link.StartsWith("#")) return new(Kind.NotLocal, null);
            if (link.StartsWith("file:", StringComparison.OrdinalIgnoreCase))
            {
                // Uri decodes the path and leaves any ?query and #fragment out of LocalPath.
                if (!Uri.TryCreate(link, UriKind.Absolute, out var uri) || !uri.IsFile) return new(Kind.Missing, link);
                return Elsewhere(new[] { uri.LocalPath }, documentFolder) ?? Find(new[] { uri.LocalPath }, null) ?? new(Kind.Missing, uri.LocalPath);
            }
            // A scheme of more than one letter (C: is a drive): a web address, mailto:, an app's own protocol.
            if (scheme.IsMatch(link)) return new(Kind.NotLocal, null);
            var end = link.IndexOfAny(new[] { '?', '#' });
            var decoded = Uri.UnescapeDataString(end < 0 ? link : link[..end]);
            var candidates = decoded == link ? new[] { link } : new[] { decoded, link };
            return Elsewhere(candidates, documentFolder) ?? Find(candidates, documentFolder) ?? new(Kind.Missing, FullPath(decoded, documentFolder) ?? decoded);
        }

        // Any way of reading the link that leads to another computer than the document's: nothing is looked for, before
        // the reader is asked - File.Exists on \\host\share\x is already the sign-in to that host (the audit review of
        // 2026-12-23, 2.1 (2)). Weighed as written and as resolved against the document's folder.
        private static Target? Elsewhere(IEnumerable<string> candidates, string documentFolder)
        {
            foreach (var candidate in candidates)
            {
                var full = FullPath(candidate, documentFolder);
                if (!NetworkPath.MayOpenFor(candidate, documentFolder) || (full != null && !NetworkPath.MayOpenFor(full, documentFolder)))
                    return new(Kind.OtherComputer, full ?? candidate);
            }
            return null;
        }

        private static Target? Find(IEnumerable<string> candidates, string documentFolder)
        {
            foreach (var candidate in candidates)
            {
                var full = FullPath(candidate, documentFolder);
                if (full == null) continue;
                if (File.Exists(full)) return new(Kind.File, full);
                if (Directory.Exists(full)) return new(Kind.Folder, full);
            }
            return null;
        }

        private static string FullPath(string path, string documentFolder)
        {
            if (string.IsNullOrEmpty(path)) return null;
            try
            {
                if (Path.IsPathFullyQualified(path)) return Path.GetFullPath(path);
                return string.IsNullOrEmpty(documentFolder) ? null : Path.GetFullPath(path, documentFolder);
            }
            catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
            {
                return null;
            }
        }

        /// <summary>
        /// What Windows runs rather than opens: programs, scripts, installers, shortcuts and what registers or changes
        /// things (PATHEXT's defaults and the types Windows and Office block as attachments). A link to one asks first.
        /// </summary>
        public static IReadOnlyCollection<string> ProgramExtensions { get; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".exe", ".com", ".bat", ".cmd", ".scr", ".pif", ".cpl", ".msc",
            ".ps1", ".psm1", ".psd1", ".ps1xml", ".ps2", ".ps2xml", ".psc1", ".psc2",
            ".msh", ".msh1", ".msh2", ".mshxml", ".msh1xml", ".msh2xml",
            ".vb", ".vbs", ".vbe", ".js", ".jse", ".ws", ".wsf", ".wsc", ".wsh", ".sct", ".hta",
            ".msi", ".msp", ".mst", ".appx", ".appxbundle", ".msix", ".msixbundle", ".appinstaller",
            ".application", ".appref-ms", ".xbap", ".gadget", ".diagcab",
            ".lnk", ".url", ".scf", ".shb", ".shs", ".settingcontent-ms",
            ".reg", ".inf", ".jar", ".py", ".pyw", ".pyz",
            // What else runs, mounts, connects or changes settings when opened (the audit of 2026-12-23, M2 b): compiled
            // help (script inside), a remote desktop connection, a Windows Sandbox configuration, disk images (mounted, and
            // their files shown without the mark of the web), search and library definitions, themes, Excel add-ins.
            ".chm", ".hlp", ".rdp", ".wsb", ".iso", ".img", ".vhd", ".vhdx", ".library-ms", ".search-ms", ".searchconnector-ms",
            ".theme", ".themepack", ".deskthemepack", ".xll", ".xla", ".xlam", ".ppa", ".ppam",
        };

        /// <summary>
        /// The files a link opens without a question (the audit of 2026-12-23, M2: a list of what may, not of what may
        /// not - a type nobody thought of asks): documents without macros, pictures, sound and video, archives, plain
        /// data. Any other file asks first, in other words than a program does; a folder and a Markdown file never ask.
        /// </summary>
        public static IReadOnlyCollection<string> QuietExtensions { get; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".pdf", ".xps", ".oxps", ".epub", ".txt", ".text", ".log", ".csv", ".tsv", ".rtf",
            ".docx", ".xlsx", ".pptx", ".odt", ".ods", ".odp", ".json", ".yaml", ".yml", ".toml",
            ".png", ".jpg", ".jpeg", ".jfif", ".gif", ".bmp", ".webp", ".tif", ".tiff", ".ico", ".heic", ".heif", ".avif",
            ".mp3", ".m4a", ".wav", ".flac", ".ogg", ".opus", ".aac", ".mp4", ".m4v", ".mkv", ".webm", ".mov", ".avi",
            ".zip", ".7z", ".rar",
        };

        /// <summary>A file a link opens without asking (by its extension; see <see cref="QuietExtensions"/>).</summary>
        public static bool OpensQuietly(string path)
        {
            if (string.IsNullOrEmpty(path)) return false;
            var name = path.TrimEnd('.', ' ');
            // An alternate data stream ("a.pdf:x") is not the file it looks like.
            if (Path.GetFileName(name).Contains(':')) return false;
            return QuietExtensions.Contains(Path.GetExtension(name));
        }

        /// <summary>
        /// An address a link opens without a question: the web (http, https) and mail (mailto). Any other scheme - an
        /// app's protocol (ms-settings:, search-ms:, tel:, a third party's) - hands the address to whatever registered it,
        /// and asks first, showing the whole address (the audit of 2026-12-23, M2 a).
        /// </summary>
        public static bool IsWebAddress(string link)
        {
            var text = link?.Trim();
            if (string.IsNullOrEmpty(text) || !Uri.TryCreate(text, UriKind.Absolute, out var uri)) return false;
            if (uri.Scheme == Uri.UriSchemeMailto) return text.StartsWith("mailto:", StringComparison.OrdinalIgnoreCase);
            return (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps) && !string.IsNullOrEmpty(uri.Host)
                && text.StartsWith(uri.Scheme + "://", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>A file Windows would run rather than open (by its extension).</summary>
        public static bool IsProgramOrScript(string path)
        {
            if (string.IsNullOrEmpty(path)) return false;
            // Windows drops trailing dots and spaces from a name: "setup.exe. " is setup.exe.
            var name = path.TrimEnd('.', ' ');
            return ProgramExtensions.Contains(Path.GetExtension(name));
        }
    }
}
