using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Typedown.Core.Utilities;
using Typedown.Storage;

namespace Typedown.Core.Services
{
    /// <summary>Where a remote search got to (docs/remote-tree-design.md §2.1): folders looked at of those known, items,
    /// files downloaded of those to read, places found, and whether a cap or the server stopped it.</summary>
    public sealed record RemoteSearchProgress(int FoldersDone, int FoldersKnown, int Items, int Downloaded = 0, int ToDownload = 0, int Found = 0,
        bool AtCap = false, StorageException StoppedBy = null, bool Done = false);

    /// <summary>A whole-folder content search's estimate before it downloads (asked when over 500 files or 50 MB).</summary>
    public sealed record RemoteSearchEstimate(int Files, long Bytes, int Requests);

    /// <summary>
    /// Search in a remote folder (docs/remote-tree-design.md §2.1), plain .NET, every request through the location's
    /// session and its budget (bulk: 2 a second, Jianguoyun 1), cancellable, stopped by a 503/429:
    /// <list type="bullet">
    /// <item>names: the levels listed already at once, then the ones not listed walked level by level (WebDAV, never
    /// Depth: infinity) or listed deep by prefix (S3, a request per 1000) - at most 8 levels, 200 folders, 5000 items;</item>
    /// <item>content: the working copies downloaded already, no request;</item>
    /// <item>the whole folder's content, asked for explicitly: the text files listed as for names, estimated (asked over
    /// 500 files or 50 MB), those not here or changed downloaded two at a time (one on Jianguoyun), each at most 2 MB,
    /// kept as working copies, then searched; a stop keeps what was found.</item>
    /// </list>
    /// </summary>
    public sealed class RemoteSearch(RemoteSession session, RemoteDocuments documents)
    {
        public const int MaxDepth = 8, MaxFolders = 200, MaxItems = 5000, MaxFilesUnasked = 500;
        public const long MaxBytesUnasked = 50L * 1024 * 1024, MaxFileBytes = 2L * 1024 * 1024;

        private readonly List<(string Path, StorageEntry Entry)> files = new();
        private readonly HashSet<string> foldersListed = new(StringComparer.Ordinal);

        /// <summary>The files met by the last names pass (the whole-folder search reads them).</summary>
        public IReadOnlyList<(string Path, StorageEntry Entry)> Files => files;

        private static bool Matches(string name, string query) => name.Contains(query, StringComparison.CurrentCultureIgnoreCase);

        private FolderSearchHit NameHit(string root, string path, bool folder) => new()
        {
            Kind = FolderSearchHitKind.Name, FullPath = RemotePaths.Make(session.Location.Id, path), Name = RemotePaths.NameOf(path),
            RelativePath = path.Substring(root.Length).TrimEnd('/'), IsFolder = folder,
        };

        /// <summary>The names under <paramref name="root"/> containing <paramref name="query"/>, reported as found; the
        /// files met kept for a content search after. The last progress says whether a cap or the server stopped it.</summary>
        public async Task<RemoteSearchProgress> NamesAsync(string root, string query, Action<FolderSearchHit> report, Action<RemoteSearchProgress> progress, CancellationToken ct)
        {
            files.Clear();
            foldersListed.Clear();
            root = StorageConnection.NormalizeFolder(root);
            var queue = new Queue<(string Folder, int Depth)>();
            queue.Enqueue((root, 0));
            var known = 1;
            var items = 0;
            var atCap = false;
            StorageException stopped = null;
            var client = await session.ClientAsync(ct);
            var deep = client.Connection.Kind == StorageKind.S3;
            while (queue.Count > 0)
            {
                ct.ThrowIfCancellationRequested();
                var (folder, depth) = queue.Dequeue();
                if (foldersListed.Count >= MaxFolders || items >= MaxItems) { atCap = true; break; }
                IReadOnlyList<StorageEntry> entries;
                try
                {
                    if (deep && session.Cached(folder) == null)
                    {
                        // S3: everything under the prefix, a page of 1000 at a time, up to the item cap.
                        var all = new List<StorageEntry>();
                        string next = null;
                        do
                        {
                            var page = await session.Run(RequestUse.Bulk, (c, t) => c.ListPage(folder, next, 1000, true, t), ct);
                            all.AddRange(page.Entries);
                            next = page.Next;
                            if (items + all.Count >= MaxItems) { atCap = next != null || items + all.Count > MaxItems; break; }
                        } while (next != null);
                        foreach (var e in all.Where(RemoteSession.Visible).Take(MaxItems - items))
                        {
                            items++;
                            var path = folder + e.Name + (e.IsFolder ? "/" : "");
                            if (path.TrimEnd('/').Count(ch => ch == '/') - root.TrimEnd('/').Count(ch => ch == '/') > MaxDepth) continue;
                            if (!e.IsFolder) files.Add((path, e));
                            if (Matches(RemotePaths.NameOf(path), query)) report(NameHit(root, path, e.IsFolder));
                        }
                        foldersListed.Add(folder);
                        progress(new RemoteSearchProgress(foldersListed.Count, known, items, AtCap: atCap));
                        continue;
                    }
                    entries = session.Cached(folder)?.Entries ?? (await session.Run(RequestUse.Bulk, (c, t) => c.ListPage(folder, null, 1000, false, t), ct)).Entries.Where(RemoteSession.Visible).ToList();
                }
                catch (StorageException e) when (e.Kind is StorageError.Busy)
                {
                    stopped = e;
                    break;
                }
                foldersListed.Add(folder);
                foreach (var e in entries)
                {
                    if (items >= MaxItems) { atCap = true; break; }
                    items++;
                    var path = RemotePaths.Join(folder, e.Name, e.IsFolder);
                    if (e.IsFolder)
                    {
                        if (depth + 1 <= MaxDepth) { queue.Enqueue((path, depth + 1)); known++; }
                    }
                    else files.Add((path, e));
                    if (Matches(e.Name, query)) report(NameHit(root, path, e.IsFolder));
                }
                progress(new RemoteSearchProgress(foldersListed.Count, known, items, AtCap: atCap));
            }
            if (queue.Count > 0 && stopped == null) atCap = true;
            var last = new RemoteSearchProgress(foldersListed.Count, known, items, AtCap: atCap, StoppedBy: stopped, Done: true);
            progress(last);
            return last;
        }

        /// <summary>The working copies already here under <paramref name="root"/> searched for the text (no request): how
        /// many were read.</summary>
        // The content hits the first pass (the copies here) reported, by query: the whole folder's pass counts them and
        // does not show them again.
        private readonly HashSet<(string Query, string Path)> shownContent = new();

        public int ContentInCache(string root, string query, Action<FolderSearchHit> report)
        {
            var read = 0;
            foreach (var (path, copy) in documents.KnownUnder(session.Location.Id, StorageConnection.NormalizeFolder(root)))
            {
                if (!File.Exists(copy) || !FileTypeHelper.IsEditableTextFile(path)) continue;
                read++;
                string text;
                try { text = File.ReadAllText(copy); } catch { continue; }
                if (Snippet(text, query) is { } snippet)
                {
                    lock (shownContent) shownContent.Add((query, path));
                    report(ContentHit(root, path, snippet));
                }
            }
            return read;
        }

        private FolderSearchHit ContentHit(string root, string path, string snippet)
        {
            var hit = new FolderSearchHit
            {
                Kind = FolderSearchHitKind.Content, FullPath = RemotePaths.Make(session.Location.Id, path), Name = RemotePaths.NameOf(path),
                RelativePath = path.Substring(StorageConnection.NormalizeFolder(root).Length), IsFolder = false,
            };
            return hit.WithSnippet(snippet);
        }

        /// <summary>The line around the first place the text is found, or null.</summary>
        public static string Snippet(string text, string query)
        {
            var at = text.IndexOf(query, StringComparison.CurrentCultureIgnoreCase);
            if (at < 0) return null;
            var start = text.LastIndexOf('\n', Math.Max(0, at - 1)) + 1;
            var end = text.IndexOf('\n', at);
            var line = text.Substring(start, (end < 0 ? text.Length : end) - start).Trim();
            if (line.Length > 120)
            {
                var from = Math.Max(0, Math.Min(at - start - 40, line.Length - 120));
                line = "…" + line.Substring(from, Math.Min(120, line.Length - from)) + "…";
            }
            return line;
        }

        /// <summary>What reading every text file the names pass met would cost: those not here, or here in another version.</summary>
        public RemoteSearchEstimate Estimate()
        {
            var todo = ToDownload();
            return new RemoteSearchEstimate(todo.Count, todo.Sum(f => f.Entry.Size), todo.Count);
        }

        private List<(string Path, StorageEntry Entry)> ToDownload() => files
            .Where(f => FileTypeHelper.IsEditableTextFile(f.Path) && f.Entry.Size <= MaxFileBytes)
            .Where(f => !documents.IsCurrent(new RemoteIdentity(session.Location.Id, f.Path), f.Entry.Version))
            .ToList();

        /// <summary>
        /// The text files the names pass met, those not here or changed downloaded (two at a time; one where every request
        /// waits a second), each searched as it comes; the ones here searched as they are. Stopped by the token or a
        /// 503/429 (what was found stays). The last progress says how far it got.
        /// </summary>
        public async Task<RemoteSearchProgress> WholeContentAsync(string root, string query, Action<FolderSearchHit> report, Action<RemoteSearchProgress> progress, CancellationToken ct)
        {
            var todo = ToDownload();
            var all = files.Where(f => FileTypeHelper.IsEditableTextFile(f.Path)).ToList();
            var found = 0;
            var downloaded = 0;
            StorageException stopped = null;
            var reported = new HashSet<string>(StringComparer.Ordinal);
            void Look(string path, string text)
            {
                if (Snippet(text, query) is not { } snippet) return;
                lock (reported) { if (!reported.Add(path)) return; found++; }
                bool shown;
                lock (shownContent) shown = shownContent.Contains((query, path));
                if (!shown) report(ContentHit(root, path, snippet));
            }
            // The ones here first: no request.
            foreach (var f in all.Except(todo))
            {
                var copy = documents.WorkingCopyOf(new RemoteIdentity(session.Location.Id, f.Path));
                if (copy != null && File.Exists(copy)) { try { Look(f.Path, File.ReadAllText(copy)); } catch { } }
            }
            var strict = StorageRequestBudget.For((await session.ClientAsync(ct)).Connection).Strict;
            using var gate = new SemaphoreSlim(strict ? 1 : 2);
            using var stop = CancellationTokenSource.CreateLinkedTokenSource(ct);
            var tasks = todo.Select(async f =>
            {
                await gate.WaitAsync(stop.Token);
                try
                {
                    var copy = await documents.OpenAsync(new RemoteIdentity(session.Location.Id, f.Path), f.Entry.Version, stop.Token, RequestUse.Bulk);
                    Interlocked.Increment(ref downloaded);
                    Look(f.Path, await File.ReadAllTextAsync(copy, stop.Token));
                    progress(new RemoteSearchProgress(foldersListed.Count, foldersListed.Count, files.Count, downloaded, todo.Count, found));
                }
                catch (StorageException e) when (e.Kind == StorageError.Busy) { stopped = e; stop.Cancel(); }
                catch (OperationCanceledException) { }
                catch (Exception) { }
                finally { gate.Release(); }
            }).ToList();
            try { await Task.WhenAll(tasks); } catch (OperationCanceledException) { }
            var last = new RemoteSearchProgress(foldersListed.Count, foldersListed.Count, files.Count, downloaded, todo.Count, found, StoppedBy: stopped, Done: true);
            progress(last);
            ct.ThrowIfCancellationRequested();
            return last;
        }
    }
}
