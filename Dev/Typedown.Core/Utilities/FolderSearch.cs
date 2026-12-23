#nullable disable
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;

namespace Typedown.Core.Utilities
{
    /// <summary>What a folder search found: a name, a file's content, or the content of a file already listed by its name.</summary>
    public enum FolderSearchHitKind { Name, Content, AlsoContent }

    /// <summary>
    /// One result of the side pane's folder search. A file whose name and content both match is one result in the
    /// names group, its <see cref="AlsoContent"/> set when the content pass gets to it (the list shows a marker then).
    /// </summary>
    public sealed class FolderSearchHit : INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler PropertyChanged;

        public FolderSearchHitKind Kind { get; init; }

        public string FullPath { get; init; }

        public string Name { get; init; }

        /// <summary>The path under the search's root, with the system's separators.</summary>
        public string RelativePath { get; init; }

        public bool IsFolder { get; init; }

        /// <summary>The matching line around the query (content matches); null for a name match.</summary>
        public string Snippet => snippet;

        /// <summary>A name match whose content matches too.</summary>
        public bool AlsoContent => alsoContent;

        /// <summary>Opening it runs the in-document find for the query: its content matched.</summary>
        public bool ContentMatched => Kind == FolderSearchHitKind.Content || alsoContent;

        // Fields with get-only properties, raised by hand: the host's property weaver leaves these alone.
        private string snippet;
        private bool alsoContent;

        internal void MarkAlsoContent(string line)
        {
            if (alsoContent) return;
            alsoContent = true;
            snippet = line;
            OnPropertyChanged(nameof(AlsoContent));
            OnPropertyChanged(nameof(Snippet));
            OnPropertyChanged(nameof(ContentMatched));
        }

        internal FolderSearchHit WithSnippet(string line)
        {
            snippet = line;
            return this;
        }

        private void OnPropertyChanged(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));

        public override string ToString() => RelativePath ?? Name ?? "";
    }

    /// <summary>
    /// The counts at the end of a pass (or of the whole search). <see cref="OnlineOnly"/>: files whose content is not on
    /// this PC (a cloud folder's online-only files), not read; <see cref="FilesAtCap"/>: more files than
    /// <see cref="FolderSearch.MaxFilesRead"/>, the rest not read.
    /// </summary>
    public sealed record FolderSearchSummary(int Names, bool NamesAtCap, int Contents, bool ContentsAtCap, int FilesRead, int OnlineOnly = 0, bool FilesAtCap = false);

    /// <summary>
    /// The side pane's search through a folder, in two passes. The first reads only the directory listings and
    /// reports the folders and the Markdown/plain-text files whose names contain the query (any size, at most
    /// <see cref="NameCap"/>); the second reads those files' contents (up to <see cref="MaxFileBytes"/> each) and
    /// reports each one with a line that contains the query (at most <see cref="ContentCap"/>). A file the first pass
    /// listed is reported by the second as <see cref="FolderSearchHitKind.AlsoContent"/>, not again.
    /// Hidden and system entries, folders whose names start with a dot and node_modules are left out, their insides
    /// too; the root's own name is not matched. Case-insensitive substring, as the in-document find.
    /// No UI here: the side pane runs it off the UI thread and gets the hits through <c>report</c>, in order.
    /// </summary>
    public sealed class FolderSearch
    {
        public const int DefaultNameCap = 100;
        public const int DefaultContentCap = 200;
        public const long DefaultMaxFileBytes = 8 * 1024 * 1024;

        public int NameCap { get; init; } = DefaultNameCap;

        public int ContentCap { get; init; } = DefaultContentCap;

        public long MaxFileBytes { get; init; } = DefaultMaxFileBytes;

        public const int DefaultMaxFilesRead = 20000;

        /// <summary>The files whose contents are read at most, in the order met.</summary>
        public int MaxFilesRead { get; init; } = DefaultMaxFilesRead;

        /// <summary>
        /// Searches <paramref name="root"/> for <paramref name="query"/>. <paramref name="namesDone"/> is told the
        /// first pass's counts before the second starts. Throws <see cref="OperationCanceledException"/> when cancelled.
        /// </summary>
        public FolderSearchSummary Run(string root, string query, Action<FolderSearchHit> report, CancellationToken token, Action<FolderSearchSummary> namesDone = null) =>
            Run(new[] { root }, query, report, token, namesDone);

        /// <summary>
        /// Searches several folders as one list: each root walked whole before the next (the first one's hits come
        /// first, and the caps fill with them first), the caps counted over all of them, and a folder met again (one
        /// root inside another) not searched twice. A hit under <paramref name="shownFrom"/> has its path relative to
        /// it; one elsewhere, relative to its root and led by the root's name ("notes\plan.md").
        /// </summary>
        public FolderSearchSummary Run(IReadOnlyList<string> roots, string query, Action<FolderSearchHit> report, CancellationToken token, Action<FolderSearchSummary> namesDone = null, string shownFrom = null)
        {
            if (string.IsNullOrEmpty(query)) return new FolderSearchSummary(0, false, 0, false, 0);
            var listed = new Dictionary<string, string>(StringComparer.Ordinal); // a listed file's path -> its relative path
            var toRead = new List<(string Path, string Name, string Relative)>();
            var names = 0;
            var onlineOnly = 0;

            // Pass 1: the listings, breadth first (the nearer a name is to the root, the earlier), each folder's entries by name.
            var pending = new Queue<(string Dir, string Root)>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var nextRoot = 0;
            while (true)
            {
                if (pending.Count == 0)
                {
                    while (nextRoot < roots.Count && string.IsNullOrEmpty(roots[nextRoot])) nextRoot++;
                    if (nextRoot == roots.Count) break;
                    pending.Enqueue((roots[nextRoot], roots[nextRoot]));
                    nextRoot++;
                }
                token.ThrowIfCancellationRequested();
                var (dir, root) = pending.Dequeue();
                if (!seen.Add(dir.TrimEnd('\\', '/'))) continue;
                List<FileSystemInfo> entries;
                try { entries = new DirectoryInfo(dir).EnumerateFileSystemInfos().OrderBy(e => e.Name, StringComparer.OrdinalIgnoreCase).ToList(); }
                catch (Exception) { continue; }
                foreach (var entry in entries)
                {
                    token.ThrowIfCancellationRequested();
                    if (!Included(entry)) continue;
                    var isFolder = entry is DirectoryInfo;
                    var relative = Relative(root, shownFrom, entry.FullName);
                    // A link to a folder (a junction, a symbolic link) is not followed: one to a folder above was walked
                    // again and again down to the longest path there can be.
                    if (isFolder) { if (!IsLink(entry)) pending.Enqueue((entry.FullName, root)); }
                    // A file whose content is not on this PC (a cloud folder's online-only file) is not read: reading it
                    // fetches the whole file from the cloud, for each search.
                    else if (IsOnlineOnly(entry.Attributes)) onlineOnly++;
                    else if (((FileInfo)entry).Length <= MaxFileBytes) toRead.Add((entry.FullName, entry.Name, relative));
                    if (names >= NameCap || entry.Name.IndexOf(query, StringComparison.OrdinalIgnoreCase) < 0) continue;
                    names++;
                    var hit = new FolderSearchHit { Kind = FolderSearchHitKind.Name, FullPath = entry.FullName, Name = entry.Name, RelativePath = relative, IsFolder = isFolder };
                    if (!isFolder) listed[entry.FullName] = hit.RelativePath;
                    report(hit);
                }
            }
            var namesAtCap = names >= NameCap;
            namesDone?.Invoke(new FolderSearchSummary(names, namesAtCap, 0, false, 0, onlineOnly));

            // Pass 2: the contents, in the order the files were met.
            var contents = 0;
            var read = 0;
            foreach (var (path, name, inRoot) in toRead)
            {
                if (contents >= ContentCap || read >= MaxFilesRead) break;
                token.ThrowIfCancellationRequested();
                read++;
                var snippet = FindLine(path, query, token);
                if (snippet == null) continue;
                if (listed.TryGetValue(path, out var relative))
                {
                    // The listed hit is marked by whoever shows it (FolderSearchResults, on its own thread).
                    report(new FolderSearchHit { Kind = FolderSearchHitKind.AlsoContent, FullPath = path, Name = name, RelativePath = relative }.WithSnippet(snippet));
                    continue;
                }
                contents++;
                report(new FolderSearchHit { Kind = FolderSearchHitKind.Content, FullPath = path, Name = name, RelativePath = inRoot }.WithSnippet(snippet));
            }
            return new FolderSearchSummary(names, namesAtCap, contents, contents >= ContentCap, read, onlineOnly, toRead.Count > read && read >= MaxFilesRead);
        }

        // FILE_ATTRIBUTE_RECALL_ON_OPEN and FILE_ATTRIBUTE_RECALL_ON_DATA_ACCESS (not in FileAttributes): the cloud files'
        // placeholders whose data is elsewhere; Offline is the older mark of the same.
        private const FileAttributes RecallOnOpen = (FileAttributes)0x00040000, RecallOnDataAccess = (FileAttributes)0x00400000;

        /// <summary>A file whose content is not on this PC: reading it fetches it (OneDrive's online-only files, offline files).</summary>
        internal static bool IsOnlineOnly(FileAttributes attributes) => (attributes & (FileAttributes.Offline | RecallOnOpen | RecallOnDataAccess)) != 0;

        /// <summary>A folder that is a link to another (a junction, a symbolic link) - not a cloud folder's placeholder, also a reparse point.</summary>
        private static bool IsLink(FileSystemInfo entry)
        {
            if (!entry.Attributes.HasFlag(FileAttributes.ReparsePoint)) return false;
            try { return entry.LinkTarget != null; }
            catch (Exception) { return true; }
        }

        /// <summary>What the search looks at: no hidden or system entry, no dot folder or node_modules; files the editor opens.</summary>
        internal static bool Included(FileSystemInfo entry)
        {
            if (entry.Attributes.HasFlag(FileAttributes.Hidden) || entry.Attributes.HasFlag(FileAttributes.System)) return false;
            if (entry is DirectoryInfo) return !entry.Name.StartsWith(".") && entry.Name != "node_modules";
            return FileTypeHelper.IsEditableTextFile(entry.Name);
        }

        /// <summary>The first line holding the query, cut to about 120 characters around it; null when none does or the file cannot be read.</summary>
        private static string FindLine(string path, string query, CancellationToken token)
        {
            try
            {
                foreach (var text in Readings(File.ReadAllBytes(path)))
                {
                    token.ThrowIfCancellationRequested();
                    // Looked for in the whole text first: most files have it nowhere, and were split into lines for nothing.
                    var at = text.IndexOf(query, StringComparison.OrdinalIgnoreCase);
                    while (at >= 0)
                    {
                        token.ThrowIfCancellationRequested();
                        var lineStart = at == 0 ? 0 : text.LastIndexOf('\n', at - 1) + 1;
                        var lineEnd = text.IndexOf('\n', at);
                        var line = text.Substring(lineStart, (lineEnd < 0 ? text.Length : lineEnd) - lineStart);
                        var index = IndexOutsidePictures(line, query);
                        if (index >= 0)
                        {
                            var start = Math.Max(0, index - 40);
                            return (start > 0 ? "…" : "") + line.Substring(start, Math.Min(line.Length - start, 120)).Trim();
                        }
                        // Only inside a picture on this line: the next line on.
                        if (lineEnd < 0) break;
                        at = text.IndexOf(query, lineEnd + 1, StringComparison.OrdinalIgnoreCase);
                    }
                }
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception) { }
            return null;
        }

        private static readonly string[] legacyEncodings = { "gb18030", "big5", "shift_jis", "euc-kr" };

        /// <summary>
        /// A file's text as the editor would open it (TextFileFormat: its mark, else the encoding it is found to be in),
        /// then, for one that is not UTF-8, as each legacy encoding of East Asia that reads it without loss. The contents
        /// were read as UTF-8, and a GBK, Big5 or Shift-JIS file's Chinese or Japanese was never found (the audit of
        /// 2026-11-24, F5); and a few characters do not tell those three apart, so each reading is looked in.
        /// </summary>
        internal static IEnumerable<string> Readings(byte[] bytes)
        {
            var (text, format) = TextFileFormat.Read(bytes);
            yield return text;
            if (!format.LossyDecode && (format.Encoding is UTF8Encoding || format.Encoding is UnicodeEncoding)) yield break;
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
            var seen = new HashSet<string> { text };
            foreach (var name in legacyEncodings)
            {
                string other;
                try { other = TextFileFormat.Normalize(Encoding.GetEncoding(name, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback).GetString(bytes)); }
                catch (Exception) { continue; }
                if (seen.Add(other)) yield return other;
            }
        }

        private static readonly System.Text.RegularExpressions.Regex picturePayload =
            new(@"data:image/[\w.+-]+(?:;[\w.+-]+=[^;,)\s]*)*;base64,(?<data>[A-Za-z0-9+/=]+)", System.Text.RegularExpressions.RegexOptions.Compiled);

        // The first place of the query in a line, not inside a picture's base64 (#52): a word found there is noise, and a
        // file with a screenshot in it matched nearly any short query.
        internal static int IndexOutsidePictures(string line, string query)
        {
            var index = line.IndexOf(query, StringComparison.OrdinalIgnoreCase);
            if (index < 0 || !line.Contains("data:image/", StringComparison.OrdinalIgnoreCase)) return index;
            var payloads = picturePayload.Matches(line).Select(m => (Start: m.Groups["data"].Index, End: m.Groups["data"].Index + m.Groups["data"].Length)).ToList();
            while (index >= 0 && payloads.Any(p => index < p.End && index + query.Length > p.Start))
                index = line.IndexOf(query, index + 1, StringComparison.OrdinalIgnoreCase);
            return index;
        }

        private static string Relative(string root, string shownFrom, string path)
        {
            if (Under(shownFrom ?? root, path)) return path.Substring((shownFrom ?? root).TrimEnd('\\', '/').Length).TrimStart('\\', '/');
            if (!Under(root, path)) return path;
            return Path.Combine(Path.GetFileName(root.TrimEnd('\\', '/')), path.Substring(root.TrimEnd('\\', '/').Length).TrimStart('\\', '/'));
        }

        private static bool Under(string folder, string path)
        {
            if (string.IsNullOrEmpty(folder)) return false;
            var root = folder.TrimEnd('\\', '/');
            return path.StartsWith(root, StringComparison.OrdinalIgnoreCase) && path.Length > root.Length && (path[root.Length] == '\\' || path[root.Length] == '/');
        }
    }
}
