using System;

namespace Typedown.Core.Utilities
{
    /// <summary>
    /// Network (UNC) paths a document may make the app open without the user asking for that file.
    /// Opening \\host\share\x - even only to check that it exists - makes Windows sign in to that host with the
    /// user's credentials (an NTLM handshake an attacker's server can capture). A document's pictures may therefore
    /// come from the computer the document itself is on, and from no other.
    /// </summary>
    public static class NetworkPath
    {
        /// <summary>
        /// The host of a UNC path (\\host\share\..., //host/share/..., \\?\UNC\host\...), or null when the path is not
        /// one. WebDAV forms (\\host@SSL@443\...) keep their whole first segment: that is what Windows connects to.
        /// </summary>
        public static string HostOf(string path)
        {
            if (string.IsNullOrEmpty(path)) return null;
            var p = path.Replace('/', '\\');
            if (!p.StartsWith(@"\\", StringComparison.Ordinal)) return null;
            if (p.StartsWith(@"\\?\UNC\", StringComparison.OrdinalIgnoreCase) || p.StartsWith(@"\\.\UNC\", StringComparison.OrdinalIgnoreCase))
                p = @"\\" + p.Substring(8);
            else if (p.StartsWith(@"\\?\", StringComparison.Ordinal) || p.StartsWith(@"\\.\", StringComparison.Ordinal) ||
                     p.StartsWith(@"\??\", StringComparison.Ordinal))
                return null;
            // \\\\host\share: the separators run together, as Windows reads them.
            var rest = p.Substring(2).TrimStart('\\');
            var end = rest.IndexOf('\\');
            var host = (end < 0 ? rest : rest.Substring(0, end)).Trim();
            return host.Length == 0 ? null : host;
        }

        /// <summary>
        /// Whether a file a document names may be opened on the document's behalf: any path that is not a network path,
        /// and a network path only on the host the document is on (a document never saved, or saved on a local disk,
        /// reaches no host). A device path (\\.\..., \\?\..., \??\...) is refused - Windows hands
        /// \\.\GLOBALROOT\Device\Mup\host\... to the network redirector while HostOf sees no host in it (the audit
        /// review of 2026-12-23, 2.1 (4)) - except a drive's own path written long, \\?\X:\..., and the long form of a
        /// network path, \\?\UNC\host\..., which is weighed by its host.
        /// </summary>
        public static bool MayOpenFor(string path, string documentPath)
        {
            if (IsDevicePath(path) && !IsLongDrivePath(path) && !IsLongUncPath(path)) return false;
            var host = HostOf(path);
            if (host == null) return true;
            var own = HostOf(documentPath);
            return own != null && string.Equals(host, own, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>A path in Windows' device namespace: \\.\, \\?\ or \??\ at its start (either slash, as Windows reads it).</summary>
        public static bool IsDevicePath(string path)
        {
            if (string.IsNullOrEmpty(path) || path.Length < 4) return false;
            static bool Slash(char c) => c == '\\' || c == '/';
            return Slash(path[0]) && Slash(path[3]) &&
                ((Slash(path[1]) && (path[2] == '.' || path[2] == '?')) || (path[1] == '?' && path[2] == '?'));
        }

        // \\?\C:\... : a drive letter, its colon and a separator, nothing else first.
        private static bool IsLongDrivePath(string path)
        {
            var p = path.Replace('/', '\\');
            return p.Length >= 7 && p.StartsWith(@"\\?\", StringComparison.Ordinal) &&
                ((p[4] >= 'A' && p[4] <= 'Z') || (p[4] >= 'a' && p[4] <= 'z')) && p[5] == ':' && p[6] == '\\';
        }

        // \\?\UNC\host\... or \\.\UNC\host\...: HostOf finds the host in it.
        private static bool IsLongUncPath(string path)
        {
            var p = path.Replace('/', '\\');
            return (p.StartsWith(@"\\?\UNC\", StringComparison.OrdinalIgnoreCase) || p.StartsWith(@"\\.\UNC\", StringComparison.OrdinalIgnoreCase))
                && HostOf(p) != null;
        }
    }
}
