using System;

namespace Typedown.Core.Utilities
{
    /// <summary>
    /// How a remote file or folder is named inside the app (docs/remote-tree-design.md §1, §3.2): "remote:" + the location's
    /// id + "/" + the path under the location's folder, "/"-separated, a folder ending in "/" ("remote:3f2a9c/2026/a.md",
    /// "remote:3f2a9c/2026/", the location's own folder "remote:3f2a9c/"). Never a local path (no drive, no backslash), so
    /// nothing that takes paths mistakes it for one; never an address with credentials. The tree's rows and the side bar's
    /// root carry it; what the reader sees is the location's name and the path (<see cref="Shown"/>).
    /// </summary>
    public static class RemotePaths
    {
        public const string Prefix = "remote:";

        public static bool IsRemote(string path) => path != null && path.StartsWith(Prefix, StringComparison.Ordinal);

        /// <summary>The app's name of <paramref name="relative"/> under the location (a folder ends in "/").</summary>
        public static string Make(string locationId, string relative) => Prefix + locationId + "/" + (relative ?? "").TrimStart('/');

        public static bool TryParse(string path, out string locationId, out string relative)
        {
            locationId = relative = null;
            if (!IsRemote(path)) return false;
            var rest = path.Substring(Prefix.Length);
            var slash = rest.IndexOf('/');
            if (slash <= 0) return false;
            locationId = rest.Substring(0, slash);
            relative = rest.Substring(slash + 1);
            return true;
        }

        public static string LocationOf(string path) => TryParse(path, out var id, out _) ? id : null;

        public static string RelativeOf(string path) => TryParse(path, out _, out var rel) ? rel : null;

        public static bool IsFolder(string relative) => string.IsNullOrEmpty(relative) || relative.EndsWith('/');

        /// <summary>The last part's name ("a.md", "2026"); "" for the location's own folder.</summary>
        public static string NameOf(string relative)
        {
            var r = (relative ?? "").TrimEnd('/');
            var cut = r.LastIndexOf('/');
            return cut < 0 ? r : r.Substring(cut + 1);
        }

        /// <summary>The folder it is in ("2026/" for "2026/a.md", "" for "a.md"); null for the location's own folder.</summary>
        public static string ParentOf(string relative)
        {
            var r = (relative ?? "").TrimEnd('/');
            if (r.Length == 0) return null;
            var cut = r.LastIndexOf('/');
            return cut < 0 ? "" : r.Substring(0, cut + 1);
        }

        /// <summary>An entry of <paramref name="folder"/>: its path under the location.</summary>
        public static string Join(string folder, string name, bool isFolder) =>
            (folder ?? "") + name + (isFolder ? "/" : "");

        /// <summary>
        /// Where an entry dropped on <paramref name="folder"/> goes: the folder's path and the entry's own name ("b/a/" for
        /// "x/a/" into "b/"); null when it is in that folder already (nothing to move), or when a folder would go into
        /// itself or a folder inside it. Both paths are under the same location; a folder's ends in "/".
        /// </summary>
        public static string MoveInto(string path, string folder)
        {
            if (string.IsNullOrEmpty(path) || folder == null) return null;
            var isFolder = path.EndsWith('/');
            var to = Join(folder, NameOf(path), isFolder);
            if (to == path || ParentOf(path) == folder) return null;
            if (isFolder && folder.StartsWith(path, StringComparison.Ordinal)) return null;
            return to;
        }

        /// <summary>The folders above a remote folder, nearest first, up to the location's own folder ("" last).</summary>
        public static System.Collections.Generic.IReadOnlyList<string> Ancestors(string relative)
        {
            var list = new System.Collections.Generic.List<string>();
            for (var p = ParentOf(relative); p != null; p = ParentOf(p)) list.Add(p);
            return list;
        }

        /// <summary>Whether <paramref name="path"/> is <paramref name="folder"/> or under it (both remote, the same location).</summary>
        public static bool IsInside(string path, string folder)
        {
            if (!TryParse(path, out var a, out var ra) || !TryParse(folder, out var b, out var rb) || a != b) return false;
            var f = rb.Length == 0 || rb.EndsWith('/') ? rb : rb + "/";
            return ra.StartsWith(f, StringComparison.Ordinal);
        }

        /// <summary>As the reader is shown it: "My NAS › 2026 › a.md" (the location's name, then the path's parts).</summary>
        public static string Shown(string locationName, string relative, string separator = " › ")
        {
            var r = (relative ?? "").Trim('/');
            return r.Length == 0 ? locationName : locationName + separator + r.Replace("/", separator);
        }
    }
}
