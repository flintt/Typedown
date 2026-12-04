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
        }

        public readonly record struct Target(Kind Kind, string Path);

        private static readonly Regex scheme = new(@"^[a-z][a-z0-9+.\-]*:", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        private static readonly Regex drive = new(@"^[a-z]:([\\/]|$)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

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
                return Find(new[] { uri.LocalPath }, null) ?? new(Kind.Missing, uri.LocalPath);
            }
            // A scheme of more than one letter (C: is a drive): a web address, mailto:, an app's own protocol.
            if (scheme.IsMatch(link) && !drive.IsMatch(link)) return new(Kind.NotLocal, null);
            var end = link.IndexOfAny(new[] { '?', '#' });
            var decoded = Uri.UnescapeDataString(end < 0 ? link : link[..end]);
            var candidates = decoded == link ? new[] { link } : new[] { decoded, link };
            return Find(candidates, documentFolder) ?? new(Kind.Missing, FullPath(decoded, documentFolder) ?? decoded);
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
        };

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
