using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Typedown.Core.Utilities;
using Typedown.Storage;

namespace Typedown.Core.Services
{
    /// <summary>What stops a location's requests until the user does something (docs/remote-tree-design.md §4).</summary>
    public enum RemoteProblem
    {
        None,
        /// <summary>The connection is not in Settings > Cloud storage any more.</summary>
        ConnectionMissing,
        /// <summary>Its password or secret key cannot be read here (another Windows user, the secrets' file lost): no
        /// request is sent; "re-enter the password".</summary>
        CredentialsMissing,
        /// <summary>The server said 401: nothing more is sent on this connection until it is changed (a NAS blocks an
        /// address after a few wrong passwords).</summary>
        AuthFailed,
    }

    /// <summary>A folder as last listed: its entries as the tree shows them (filtered), the token for more (S3), when.</summary>
    public sealed record RemoteListing(IReadOnlyList<StorageEntry> Entries, string Next, DateTimeOffset ListedAt, int Hidden = 0);

    /// <summary>The connection's password or key cannot be read here: nothing was sent.</summary>
    public sealed class RemoteCredentialsMissingException(string connection) : Exception("the secret of " + connection + " is not here")
    {
        public string Connection { get; } = connection;
    }

    /// <summary>The location's connection is gone from the saved ones.</summary>
    public sealed class RemoteConnectionMissingException(string id) : Exception("no saved connection " + id);

    /// <summary>
    /// One remote location as the app uses it (docs/remote-tree-design.md §2, §4): its client (made when first needed,
    /// again after the connection changed), the request budget of its server, the folders listed and when (the tree
    /// shows the last listing when the server cannot be reached, and lists a folder again only when its listing is over
    /// two minutes old unless asked), and what stops its requests (no secret, a wrong password). Plain .NET: the tree,
    /// the dialogs and the tests use the same.
    /// </summary>
    public sealed class RemoteSession
    {
        /// <summary>A listing older than this is asked again when its folder is opened or the window comes back.</summary>
        public static readonly TimeSpan FreshFor = TimeSpan.FromMinutes(2);

        /// <summary>A page of the tree: S3 asks for this many; a WebDAV folder (one answer) is shown this many at a time.</summary>
        public const int PageSize = 1000;

        private readonly Func<CancellationToken, Task<(StorageClient Client, string Name)>> connect;
        private readonly TimeProvider time;
        private readonly object gate = new();
        private readonly Dictionary<string, RemoteListing> listings = new(StringComparer.Ordinal);
        private Task<(StorageClient Client, string Name)> client;

        public RemoteSession(RemoteLocationEntry location, Func<CancellationToken, Task<(StorageClient Client, string Name)>> connect, TimeProvider time = null, string listingsFile = null)
        {
            Location = location;
            this.connect = connect;
            this.time = time ?? TimeProvider.System;
            this.listingsFile = listingsFile;
            LoadListings();
        }

        // The last listings kept on disk (docs/remote-tree-design.md §2 "离线"): a start without the server shows the tree
        // as it was, said as the list of that time. At most this many folders and entries are kept.
        private readonly string listingsFile;
        public const int KeptFolders = 200, KeptEntries = 5000;

        private void LoadListings()
        {
            if (listingsFile == null || !System.IO.File.Exists(listingsFile)) return;
            try
            {
                if (System.Text.Json.Nodes.JsonNode.Parse(System.IO.File.ReadAllText(listingsFile)) is not System.Text.Json.Nodes.JsonObject o || o["folders"] is not System.Text.Json.Nodes.JsonObject folders) return;
                foreach (var (folder, node) in folders)
                {
                    if (node is not System.Text.Json.Nodes.JsonObject f || f["entries"] is not System.Text.Json.Nodes.JsonArray a) continue;
                    var at = f["at"] is System.Text.Json.Nodes.JsonValue v && v.TryGetValue<long>(out var ms) ? DateTimeOffset.FromUnixTimeMilliseconds(ms) : DateTimeOffset.MinValue;
                    var entries = a.OfType<System.Text.Json.Nodes.JsonObject>().Select(e => new StorageEntry((string)e["n"] ?? "", e["s"] is System.Text.Json.Nodes.JsonValue sv && sv.TryGetValue<long>(out var size) ? size : 0,
                        e["m"] is System.Text.Json.Nodes.JsonValue mv && mv.TryGetValue<long>(out var mod) ? DateTimeOffset.FromUnixTimeMilliseconds(mod) : null,
                        e["d"] is System.Text.Json.Nodes.JsonValue dv && dv.TryGetValue<bool>(out var dir) && dir, (string)e["e"])).Where(e => e.Name.Length > 0).ToList();
                    listings[folder] = new RemoteListing(entries, null, at);
                    // Shown as it was, but asked again once this run (the server may be gone since, however recent it is).
                    fromLastRun.Add(folder);
                    if (LastListed == null || at > LastListed) LastListed = at;
                }
            }
            catch (Exception) { }
        }

        private void SaveListings()
        {
            if (listingsFile == null) return;
            System.Text.Json.Nodes.JsonObject folders;
            lock (gate)
            {
                folders = new System.Text.Json.Nodes.JsonObject();
                var kept = 0;
                foreach (var (folder, l) in listings.OrderByDescending(x => x.Value.ListedAt).Take(KeptFolders))
                {
                    if (kept >= KeptEntries) break;
                    var entries = l.Entries.Take(KeptEntries - kept).ToList();
                    kept += entries.Count;
                    folders[folder] = new System.Text.Json.Nodes.JsonObject
                    {
                        ["at"] = l.ListedAt.ToUnixTimeMilliseconds(),
                        ["entries"] = new System.Text.Json.Nodes.JsonArray(entries.Select(e => (System.Text.Json.Nodes.JsonNode)new System.Text.Json.Nodes.JsonObject
                        {
                            ["n"] = e.Name, ["s"] = e.Size, ["m"] = e.Modified?.ToUnixTimeMilliseconds(), ["d"] = e.IsFolder, ["e"] = e.ETag,
                        }).ToArray()),
                    };
                }
            }
            try
            {
                System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(listingsFile)!);
                var temp = listingsFile + ".tmp";
                System.IO.File.WriteAllText(temp, new System.Text.Json.Nodes.JsonObject { ["v"] = 1, ["folders"] = folders }.ToJsonString());
                System.IO.File.Move(temp, listingsFile, overwrite: true);
            }
            catch (Exception) { }
        }

        public RemoteLocationEntry Location { get; set; }

        /// <summary>The connection's name as last known (for "cannot reach X").</summary>
        public string ConnectionName { get; private set; } = "";

        public RemoteProblem Problem { get; private set; }

        /// <summary>The last failure to reach the server (no answer, busy), and since when; null after a success.</summary>
        public StorageException Unreachable { get; private set; }
        public DateTimeOffset? UnreachableSince { get; private set; }

        /// <summary>When the server last answered a listing (the offline note: "showing the list of 12:03").</summary>
        public DateTimeOffset? LastListed { get; private set; }

        /// <summary>Its state changed (a problem, reached again): the tree's notes are made again.</summary>
        public event Action Changed;

        /// <summary>The requests asked for, by use (the tests; the log).</summary>
        public int Requests;

        /// <summary>Made again on next use (the connection was edited: a new password ends <see cref="RemoteProblem.AuthFailed"/>).</summary>
        public void Reset()
        {
            lock (gate) client = null;
            Problem = RemoteProblem.None;
            Changed?.Invoke();
        }

        /// <summary>The client, made once (the secret read off the caller's thread by <c>connect</c>).</summary>
        public async Task<StorageClient> ClientAsync(CancellationToken ct)
        {
            if (Problem == RemoteProblem.AuthFailed) throw new StorageException(StorageError.Unauthorized, "the password was refused; not asked again until the connection is changed", 401);
            Task<(StorageClient Client, string Name)> made;
            lock (gate) made = client ??= Started(() => connect(CancellationToken.None));
            try
            {
                var (c, name) = await made.WaitAsync(ct);
                ConnectionName = name;
                return c;
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
            catch (Exception ex)
            {
                // Made again next time (the secret may be there by then).
                lock (gate) if (client == made) client = null;
                if (ex is RemoteCredentialsMissingException m) { ConnectionName = m.Connection; SetProblem(RemoteProblem.CredentialsMissing); }
                else if (ex is RemoteConnectionMissingException) SetProblem(RemoteProblem.ConnectionMissing);
                throw;
            }
        }

        // A connect that throws before its first await fails as its task does.
        private static Task<T> Started<T>(Func<Task<T>> start)
        {
            try { return start(); }
            catch (Exception ex) { return Task.FromException<T>(ex); }
        }

        private void SetProblem(RemoteProblem problem)
        {
            if (Problem == problem) return;
            Problem = problem;
            Changed?.Invoke();
        }

        /// <summary>A request made through the session: its budget's turn first, the outcome noted (401 stops the
        /// connection; no answer or busy marks it unreachable; anything that answered marks it reachable).</summary>
        public async Task<T> Run<T>(RequestUse use, Func<StorageClient, CancellationToken, Task<T>> request, CancellationToken ct)
        {
            var c = await ClientAsync(ct);
            await StorageRequestBudget.For(c.Connection).Turn(use, ct, use == RequestUse.Interactive ? null : () => c.BackOffLeft());
            // A password refused while this one waited for its turn: not sent either (E2E job 1174: two 401s).
            if (Problem == RemoteProblem.AuthFailed) throw new StorageException(StorageError.Unauthorized, "the password was refused; not asked again until the connection is changed", 401);
            Interlocked.Increment(ref Requests);
            try
            {
                var result = await request(c, ct);
                Reached();
                return result;
            }
            catch (StorageException e) when (e.Kind == StorageError.Unauthorized)
            {
                SetProblem(RemoteProblem.AuthFailed);
                throw;
            }
            catch (StorageException e) when (e.Kind is StorageError.Unreachable or StorageError.Busy or StorageError.Interrupted)
            {
                if (Unreachable == null) UnreachableSince = time.GetUtcNow();
                Unreachable = e;
                Changed?.Invoke();
                throw;
            }
            catch (StorageException) { Reached(); throw; }
        }

        /// <summary>A request with no answer to keep (a delete), made as <see cref="Run{T}"/> makes one.</summary>
        public Task Run(RequestUse use, Func<StorageClient, CancellationToken, Task> request, CancellationToken ct) =>
            Run<bool>(use, async (c, t) => { await request(c, t); return true; }, ct);

        private void Reached()
        {
            if (Unreachable == null) return;
            Unreachable = null;
            UnreachableSince = null;
            Changed?.Invoke();
        }

        /// <summary>The folder's listing as last known, or null.</summary>
        public RemoteListing Cached(string folder)
        {
            lock (gate) return listings.TryGetValue(Norm(folder), out var l) ? l : null;
        }

        /// <summary>
        /// The files under a folder that the listings already known have (the levels opened in the tree, this run or kept
        /// from the last): paths under the location, nearer ones first, at most <paramref name="max"/>. Nothing is asked of
        /// the server (quick open, Ctrl+P: the request budget is the tree's and the search's).
        /// </summary>
        public List<string> KnownFiles(string under, int max = 5000)
        {
            var found = new List<string>();
            var pending = new Queue<string>();
            pending.Enqueue(Norm(under));
            lock (gate)
            {
                while (pending.Count > 0 && found.Count < max)
                {
                    var folder = pending.Dequeue();
                    if (!listings.TryGetValue(folder, out var l)) continue;
                    foreach (var e in l.Entries.OrderBy(e => e.Name, StringComparer.OrdinalIgnoreCase))
                    {
                        if (e.IsFolder) pending.Enqueue(Norm(folder + e.Name + "/"));
                        else if (found.Count < max) found.Add(folder + e.Name);
                    }
                }
            }
            return found;
        }

        /// <summary>Whether the folder is to be listed again: never listed, or longer ago than <see cref="FreshFor"/>.</summary>
        public bool IsStale(string folder)
        {
            lock (gate) if (fromLastRun.Contains(Norm(folder)) || changedHere.Contains(Norm(folder))) return true;
            return Cached(folder) is not { } l || time.GetUtcNow() - l.ListedAt > FreshFor;
        }

        // The folders whose listing came from the last run's file and has not been asked again.
        private readonly HashSet<string> fromLastRun = new(StringComparer.Ordinal);

        // The folders the app changed itself (a move, a rename, a new folder) since they were last listed: their listing is
        // kept (shown at once) but asked again when next opened, however recent it is - a folder closed when something was
        // moved into it showed its old listing (empty) when opened, for two minutes (the user's 88: a folder dragged back
        // into its first folder seemed gone, and a refresh did not reach the closed folder).
        private readonly HashSet<string> changedHere = new(StringComparer.Ordinal);

        /// <summary>The folder's listing is not to be trusted any more (the app changed what is in it): listed again when next
        /// opened. With <paramref name="under"/>, every folder known below it too (a folder moved away or back).</summary>
        public void MarkStale(string folder, bool under = false)
        {
            if (folder == null) return;
            var f = Norm(folder);
            lock (gate)
            {
                changedHere.Add(f);
                if (under) foreach (var known in listings.Keys) if (known.StartsWith(f, StringComparison.Ordinal)) changedHere.Add(known);
            }
        }

        private static string Norm(string folder) => StorageConnection.NormalizeFolder(folder);

        /// <summary>
        /// The folder listed (its first page), kept as its last listing. A server that cannot be reached throws as it
        /// failed; the last listing stays (<see cref="Cached"/>) for the tree to go on showing.
        /// </summary>
        public async Task<RemoteListing> List(string folder, RequestUse use, CancellationToken ct)
        {
            var f = Norm(folder);
            var page = await Run(use, (c, t) => c.ListPage(f, null, PageSize, false, t), ct);
            var listing = Filtered(page.Entries, page.Next);
            lock (gate) { listings[f] = listing; fromLastRun.Remove(f); changedHere.Remove(f); }
            LastListed = listing.ListedAt;
            _ = Task.Run(SaveListings);
            return listing;
        }

        /// <summary>The next page of an S3 folder (its continuation token), added to its listing.</summary>
        public async Task<RemoteListing> More(string folder, CancellationToken ct)
        {
            var f = Norm(folder);
            var known = Cached(f);
            if (known?.Next == null) return known;
            var page = await Run(RequestUse.Interactive, (c, t) => c.ListPage(f, known.Next, PageSize, false, t), ct);
            var more = Filtered(page.Entries, page.Next);
            var merged = known with { Entries = known.Entries.Concat(more.Entries).ToList(), Next = more.Next, Hidden = known.Hidden + more.Hidden };
            lock (gate) listings[f] = merged;
            return merged;
        }

        /// <summary>A listing as the tree has it: the hidden ones left out (as the local tree: names starting with ".",
        /// a save's temporary files, files that are not documents), folders kept.</summary>
        public RemoteListing Filtered(IReadOnlyList<StorageEntry> entries, string next)
        {
            var shown = entries.Where(Visible).ToList();
            return new RemoteListing(shown, next, time.GetUtcNow(), entries.Count - shown.Count);
        }

        public static bool Visible(StorageEntry e)
        {
            if (string.IsNullOrEmpty(e.Name) || e.Name.StartsWith('.')) return false;
            if (e.IsFolder) return true;
            if (e.Name.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase) && e.Name.Contains("~RF", StringComparison.Ordinal)) return false;
            return FileTypeHelper.IsEditableTextFile(e.Name);
        }

        /// <summary>Names in the listing that differ only in case (S3, a Linux server): shown both, with a warning.</summary>
        public static ISet<string> CaseTwins(IEnumerable<StorageEntry> entries) =>
            entries.GroupBy(e => e.Name, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1).SelectMany(g => g.Select(e => e.Name)).ToHashSet(StringComparer.Ordinal);

        /// <summary>The app made a change itself (a new file, a rename): the folder's listing updated without asking.</summary>
        public void Edit(string folder, Func<IReadOnlyList<StorageEntry>, IReadOnlyList<StorageEntry>> change)
        {
            lock (gate)
                if (listings.TryGetValue(Norm(folder), out var l)) listings[Norm(folder)] = l with { Entries = change(l.Entries) };
        }
    }
}
