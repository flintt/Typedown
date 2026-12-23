using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Typedown.Core.Utilities;
using Typedown.Storage;

namespace Typedown.Core.Services
{
    /// <summary>A remote file: its location and its path under the location's folder.</summary>
    public sealed record RemoteIdentity(string LocationId, string Path)
    {
        public string AppPath => RemotePaths.Make(LocationId, Path);

        public static RemoteIdentity Of(string appPath) =>
            RemotePaths.TryParse(appPath, out var id, out var rel) && !RemotePaths.IsFolder(rel) ? new RemoteIdentity(id, rel) : null;
    }

    /// <summary>Where a remote document stands (docs/remote-tree-design.md §3.2's diagram).</summary>
    public enum RemoteDocState
    {
        /// <summary>The working copy is what the server has.</summary>
        Synced,
        /// <summary>Saved here, its upload waiting for its turn (the throttle, or the next try after a failure).</summary>
        Pending,
        Uploading,
        /// <summary>The server has another version than the one this was based on: the reader decides.</summary>
        Conflict,
        /// <summary>The upload cannot go on by itself (a password, permissions, space, size, the file gone): said, kept here.</summary>
        NeedsAction,
    }

    /// <summary>A remote document's state as the window shows it: its tab's mark and the status bar's words.</summary>
    public sealed record RemoteDocStatus(RemoteDocState State, DateTimeOffset? SavedAt = null, Exception Error = null, DateTimeOffset? RetryAt = null)
    {
        /// <summary>Its tab's mark: ↑ waiting or going up, ! a conflict or a failure the reader must see; none when synced.</summary>
        public string Mark => State switch
        {
            RemoteDocState.Pending or RemoteDocState.Uploading => Error == null ? "↑" : "!",
            RemoteDocState.Conflict or RemoteDocState.NeedsAction => "!",
            _ => null,
        };
    }

    /// <summary>What a version check of an open remote document found.</summary>
    /// <summary>What a version check found. NewerOnServer: a newer version that was not loaded (reloading is off).</summary>
    public enum RemoteCheck { Unchanged, ChangedRemotely, Conflict, Gone, Failed, NewerOnServer }

    /// <summary>
    /// Remote documents (docs/remote-tree-design.md §3): each opened into a working copy under RemoteCache (the editor's
    /// FilePath is that copy: saving, backups, encodings and the pictures' folder work as for any file), with its remote
    /// identity and the version it is based on kept in remote-documents.json; saved here first, then uploaded in the
    /// background - Ctrl+S at once, an automatic save 3 s after the last one and at most every 30 s per document - by a
    /// conditional write (If-Match the base version; compare-before-write where the server's conditions are not to be
    /// trusted; If-None-Match for a new file), one upload of a document at a time, the latest saved content each time.
    /// A refused version is a conflict for the reader (unless only the tag changed, the content the same); a failure to
    /// reach the server is tried again after 5 s, 15 s, 1 min, 5 min, then every 15 min; a refusal the reader must act on
    /// (password, permissions, space, size, gone) waits for them. Pending uploads are kept across restarts. Plain .NET: the
    /// window, the tests and the test host use the same.
    /// </summary>
    public sealed class RemoteDocuments
    {
        public static readonly TimeSpan AfterTyping = TimeSpan.FromSeconds(3);
        public static readonly TimeSpan MinBetweenUploads = TimeSpan.FromSeconds(30);
        public static readonly TimeSpan[] Backoff = { TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(15), TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(15) };
        /// <summary>A file larger than this is not opened (it would be asked first: docs §3.1).</summary>
        public const long LargeFile = 20L * 1024 * 1024;
        /// <summary>Every this many uploads to a location (and its first) the upload is read back and its hash compared.</summary>
        public const int ReadBackEvery = 20;

        private readonly string cacheRoot;
        private readonly string recordsFile;
        private readonly Func<string, RemoteSession> sessionOf;
        private readonly TimeProvider time;
        private readonly object gate = new();
        private readonly Dictionary<RemoteIdentity, Doc> docs = new();
        private readonly ConcurrentDictionary<string, int> uploadsPerLocation = new();
        private readonly ConcurrentDictionary<string, int> liesPerLocation = new();

        /// <summary>Raised on the thread that changed it (the window hands it to its own).</summary>
        public event Action<RemoteIdentity, RemoteDocStatus> StatusChanged;

        /// <summary>What it did, for the debug log (no credentials, no content).</summary>
        public Action<string> Trace { get; set; }

        public RemoteDocuments(string cacheRoot, Func<string, RemoteSession> sessionOf, TimeProvider time = null)
        {
            this.cacheRoot = cacheRoot;
            recordsFile = Path.Combine(cacheRoot, "remote-documents.json");
            this.sessionOf = sessionOf;
            this.time = time ?? TimeProvider.System;
            Load();
        }

        public string CacheRoot => cacheRoot;

        // ------------------------------------------------------------------------------------------------- the records

        private sealed class Doc
        {
            public RemoteIdentity Id;
            public string WorkingCopy;
            public StorageVersion Base;
            /// <summary>SHA-256 of what the base version holds (hex): compare-before-write and "only the tag changed".</summary>
            public string BaseHash;
            /// <summary>Saved here and not on the server yet (kept across restarts).</summary>
            public bool Pending;
            public DateTimeOffset LastOpened;
            public RemoteDocStatus Status = new(RemoteDocState.Synced);
            // The upload's timing.
            public DateTimeOffset DueAt;
            public DateTimeOffset LastUploadAt;
            public int Failures;
            /// <summary>A save by hand is waiting to go: an automatic save after it does not put it off.</summary>
            public bool ByHand;
            public Task Runner;
            public CancellationTokenSource Wake = new();
            public readonly SemaphoreSlim Turn = new(1, 1);
            /// <summary>The server's version found in a conflict, and its bytes.</summary>
            public StorageFile Theirs;
            /// <summary>Pictures it names that the server has (downloaded, or uploaded): not sent again.</summary>
            public readonly HashSet<string> Pictures = new(StringComparer.Ordinal);
        }

        private void Load()
        {
            try
            {
                if (!File.Exists(recordsFile) || JsonNode.Parse(File.ReadAllText(recordsFile)) is not JsonObject o || o["documents"] is not JsonArray a) return;
                foreach (var n in a.OfType<JsonObject>())
                {
                    if ((string)n["location"] is not { Length: > 0 } loc || (string)n["path"] is not { Length: > 0 } rel || (string)n["copy"] is not { Length: > 0 } copy) continue;
                    var id = new RemoteIdentity(loc, rel);
                    docs[id] = new Doc
                    {
                        Id = id, WorkingCopy = copy, Base = StorageVersion.FromJson(n["base"]), BaseHash = (string)n["baseHash"],
                        Pending = n["pending"] is JsonValue p && p.TryGetValue<bool>(out var pending) && pending,
                        LastOpened = n["opened"] is JsonValue t && t.TryGetValue<long>(out var ms) ? DateTimeOffset.FromUnixTimeMilliseconds(ms) : default,
                    };
                    if (docs[id].Pending) docs[id].Status = new RemoteDocStatus(RemoteDocState.Pending);
                }
            }
            catch (Exception ex) when (ex is IOException or System.Text.Json.JsonException or UnauthorizedAccessException)
            {
                try { File.Copy(recordsFile, recordsFile + ".bad", true); } catch { }
            }
        }

        // One write of the records at a time, each with the state as it is when its turn comes (see Save).
        private readonly object saving = new();

        /// <summary>
        /// The records written: one write at a time, the state taken when its turn comes, so the last one written has every
        /// change made before it - each wrote its own snapshot to one temp name outside any lock, two at once collided, and
        /// an older snapshot could land last, a waiting upload forgotten at the next start. Through SafeFile, flushed to disk
        /// before it takes the file's place: a power cut could leave the file empty, and the next start began with no
        /// records (the audit of 2026-12-23, P22).
        /// </summary>
        private void Save()
        {
            lock (saving)
            {
                JsonObject o;
                lock (gate)
                {
                    o = new JsonObject
                    {
                        ["v"] = 1,
                        ["documents"] = new JsonArray(docs.Values.Select(d => (JsonNode)new JsonObject
                        {
                            ["location"] = d.Id.LocationId, ["path"] = d.Id.Path, ["copy"] = d.WorkingCopy, ["base"] = d.Base?.ToJson(),
                            ["baseHash"] = d.BaseHash, ["pending"] = d.Pending, ["opened"] = d.LastOpened.ToUnixTimeMilliseconds(),
                        }).ToArray()),
                    };
                }
                try
                {
                    Directory.CreateDirectory(cacheRoot);
                    SafeFile.WriteAllTextAtomic(recordsFile, o.ToJsonString());
                }
                catch (Exception ex) { Trace?.Invoke($"remote documents: the records not written: {ex.GetType().Name}: {ex.Message}"); }
            }
        }

        // ------------------------------------------------------------------------------------------- working copies

        /// <summary>The working copy of a remote file: RemoteCache\&lt;connection&gt;\&lt;location&gt;\ and the remote path, the
        /// folders kept (a document's relative pictures sit beside it as on the server), each name made one Windows takes;
        /// a name that differs only in case from another file's, or a path too long, gets one of its own.</summary>
        public string WorkingCopyFor(RemoteIdentity id, string connectionId)
        {
            lock (gate)
            {
                if (docs.TryGetValue(id, out var known)) return known.WorkingCopy;
                var folder = Path.Combine(cacheRoot, SafeName(connectionId ?? "c"), SafeName(id.LocationId));
                var parts = id.Path.Split('/', StringSplitOptions.RemoveEmptyEntries).Select(SafeName).ToArray();
                var path = Path.Combine(new[] { folder }.Concat(parts).ToArray());
                var taken = docs.Values.Any(d => d.Id != id && string.Equals(d.WorkingCopy, path, StringComparison.OrdinalIgnoreCase));
                if (taken || path.Length > 240)
                {
                    var hash = Convert.ToHexString(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(id.LocationId + "/" + id.Path)))[..12].ToLowerInvariant();
                    var name = parts.Length > 0 ? parts[^1] : "file";
                    var stem = Path.GetFileNameWithoutExtension(name);
                    var ext = Path.GetExtension(name);
                    path = path.Length > 240
                        ? Path.Combine(folder, "~long", hash, stem.Length > 60 ? stem[..60] + ext : name)
                        : Path.Combine(Path.GetDirectoryName(path)!, stem + "~" + hash[..6] + ext);
                }
                return path;
            }
        }

        private static readonly HashSet<string> reserved = new(StringComparer.OrdinalIgnoreCase)
        {
            "CON", "PRN", "AUX", "NUL", "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
            "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9",
        };

        /// <summary>A name Windows takes: its forbidden characters (: ? * &lt; &gt; " | \ and controls) and a trailing dot or
        /// space as %XX, a reserved device name with "_" before it.</summary>
        public static string SafeName(string name)
        {
            var sb = new System.Text.StringBuilder();
            foreach (var ch in name)
                sb.Append(ch < 32 || "<>:\"|?*\\%".IndexOf(ch) >= 0 ? "%" + ((int)ch).ToString("X2") : ch.ToString());
            var s = sb.ToString();
            while (s.Length > 0 && (s[^1] == '.' || s[^1] == ' ')) s = s[..^1] + (s[^1] == '.' ? "%2E" : "%20");
            if (s.Length == 0) s = "_";
            var stem = s.Split('.')[0];
            if (reserved.Contains(stem)) s = "_" + s;
            return s;
        }

        /// <summary>The identity of a working copy, or null (any other file).</summary>
        public RemoteIdentity IdentityOf(string workingCopy)
        {
            if (string.IsNullOrEmpty(workingCopy)) return null;
            lock (gate) return docs.Values.FirstOrDefault(d => string.Equals(d.WorkingCopy, workingCopy, StringComparison.OrdinalIgnoreCase))?.Id;
        }

        /// <summary>The documents known under a folder of a location: their remote paths and working copies.</summary>
        public IReadOnlyList<(string Path, string Copy)> KnownUnder(string locationId, string folder)
        {
            lock (gate) return docs.Values.Where(d => d.Id.LocationId == locationId && d.Id.Path.StartsWith(folder ?? "", StringComparison.Ordinal)).Select(d => (d.Id.Path, d.WorkingCopy)).ToList();
        }

        /// <summary>Whether the working copy here is the listed version (or newer: edited here, waiting to go up).</summary>
        public bool IsCurrent(RemoteIdentity id, StorageVersion listed)
        {
            lock (gate) return docs.TryGetValue(id, out var d) && File.Exists(d.WorkingCopy) && (d.Pending || d.Base != null && d.Base.SameAs(listed));
        }

        public string WorkingCopyOf(RemoteIdentity id)
        {
            lock (gate) return docs.TryGetValue(id, out var d) ? d.WorkingCopy : null;
        }

        public RemoteDocStatus StatusOf(RemoteIdentity id)
        {
            lock (gate) return docs.TryGetValue(id, out var d) ? d.Status : null;
        }

        /// <summary>The documents saved here and not uploaded (a restart resumes them; the notification centre counts them).</summary>
        public IReadOnlyList<RemoteIdentity> PendingUploads()
        {
            lock (gate) return docs.Values.Where(d => d.Pending).Select(d => d.Id).ToList();
        }

        /// <summary>The base version's tag and its content's hash (the tests; the log).</summary>
        public (StorageVersion Base, string Hash) BaseOf(RemoteIdentity id)
        {
            lock (gate) return docs.TryGetValue(id, out var d) ? (d.Base, d.BaseHash) : (null, null);
        }

        public static string Hash(byte[] data) => Convert.ToHexString(SHA256.HashData(data));

        private void SetStatus(Doc doc, RemoteDocStatus status)
        {
            lock (gate) doc.Status = status;
            Trace?.Invoke($"remote documents: {doc.Id.LocationId}/{doc.Id.Path}: {status.State}{(status.Error != null ? " (" + status.Error.GetType().Name + ": " + status.Error.Message + ")" : "")}{(status.RetryAt != null ? $", again at {status.RetryAt:HH:mm:ss}" : "")}");
            StatusChanged?.Invoke(doc.Id, status);
        }

        // ------------------------------------------------------------------------------------------------------- open

        /// <summary>
        /// The working copy of a remote file, ready to open: downloaded when there is none, or the server's version is not the
        /// one it is based on (asked with one query; the listing's version when given saves it); the one here as it is when
        /// it has an upload waiting (the upload's condition finds any change on the server). The download is written whole
        /// beside the copy and moved over it. Cancellable; the network on the thread pool.
        /// </summary>
        public async Task<string> OpenAsync(RemoteIdentity id, StorageVersion listed, CancellationToken ct, RequestUse use = RequestUse.Interactive)
        {
            var session = sessionOf(id.LocationId) ?? throw new RemoteConnectionMissingException(id.LocationId);
            Doc doc;
            lock (gate) docs.TryGetValue(id, out doc);
            var copy = doc?.WorkingCopy ?? WorkingCopyFor(id, session.Location.Location.ConnectionId);
            if (doc != null && doc.Pending && File.Exists(copy))
            {
                Trace?.Invoke($"remote documents: {id.LocationId}/{id.Path}: opened from here (an upload is waiting)");
                Touch(doc);
                return copy;
            }
            var version = listed;
            if (doc?.Base != null && File.Exists(copy))
            {
                // Without the server (known since its last request, or found now) the copy downloaded before opens; the
                // checks when it is shown find a newer one later.
                if (version == null && session.Unreachable != null)
                {
                    Trace?.Invoke($"remote documents: {id.LocationId}/{id.Path}: the server is not reached; opened from here");
                    Touch(doc);
                    return copy;
                }
                try { version ??= await session.Run(use, (c, t) => c.Stat(id.Path, t), ct); }
                catch (StorageException e) when (e.Kind is StorageError.Unreachable or StorageError.Busy or StorageError.Interrupted)
                {
                    Trace?.Invoke($"remote documents: {id.LocationId}/{id.Path}: the server is not reached ({e.Kind}); opened from here");
                    Touch(doc);
                    return copy;
                }
                if (version == null) throw new StorageException(StorageError.NotFound, "the file is not on the server", 404);
                if (version.SameAs(doc.Base))
                {
                    Trace?.Invoke($"remote documents: {id.LocationId}/{id.Path}: the working copy is the server's version");
                    Touch(doc);
                    return copy;
                }
            }
            var file = await session.Run(use, (c, t) => c.GetFile(id.Path, version?.Size ?? 0, t), ct)
                ?? throw new StorageException(StorageError.NotFound, "the file is not on the server", 404);
            ct.ThrowIfCancellationRequested();
            await WriteWhole(copy, file.Data);
            lock (gate)
            {
                if (!docs.TryGetValue(id, out doc)) docs[id] = doc = new Doc { Id = id, WorkingCopy = copy };
                doc.Base = file.Version.ETag != null || file.Version.Modified != null ? file.Version : version ?? file.Version;
                doc.BaseHash = Hash(file.Data);
                doc.Pending = false;
                doc.LastOpened = time.GetUtcNow();
                doc.Status = new RemoteDocStatus(RemoteDocState.Synced);
            }
            Save();
            Trace?.Invoke($"remote documents: {id.LocationId}/{id.Path}: downloaded {file.Data.Length} bytes");
            return copy;
        }

        private void Touch(Doc doc)
        {
            lock (gate) doc.LastOpened = time.GetUtcNow();
            Save();
        }

        /// <summary>Written beside and moved over: a working copy is never half written.</summary>
        private static async Task WriteWhole(string path, byte[] data)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var temp = path + ".download";
            await File.WriteAllBytesAsync(temp, data);
            File.Move(temp, path, overwrite: true);
        }

        /// <summary>A new remote file made from what is here (Save as remote, a new file in the tree): uploaded only if nothing
        /// of the name is there.</summary>
        public string Adopt(RemoteIdentity id, string connectionId)
        {
            var copy = WorkingCopyFor(id, connectionId);
            // Written straight away by the caller (Save as remote): its folder made here.
            Directory.CreateDirectory(Path.GetDirectoryName(copy)!);
            lock (gate) if (!docs.ContainsKey(id)) docs[id] = new Doc { Id = id, WorkingCopy = copy, LastOpened = time.GetUtcNow() };
            Save();
            return copy;
        }

        // ---------------------------------------------------------------------------------------------------- upload

        /// <summary>
        /// The working copy was written: its upload is due at once (<paramref name="byHand"/>: Ctrl+S, Save) or 3 s after
        /// this save and no sooner than 30 s after the last upload. Returns at once; the upload runs in the background.
        /// </summary>
        public void NoteSaved(string workingCopy, bool byHand)
        {
            var id = IdentityOf(workingCopy);
            if (id == null) return;
            Doc doc;
            lock (gate)
            {
                doc = docs[id];
                doc.Pending = true;
                var now = time.GetUtcNow();
                var due = byHand ? now : Max(now + AfterTyping, doc.LastUploadAt + MinBetweenUploads);
                // A save by hand goes at once; an automatic save puts a waiting one off to 3 s after it (typing goes on),
                // but never a save by hand's.
                if (byHand) { doc.DueAt = now; doc.ByHand = true; doc.Failures = 0; }
                else if (!doc.ByHand) doc.DueAt = doc.Status.State == RemoteDocState.Pending && doc.DueAt != default ? Max(doc.DueAt, now + AfterTyping) : due;
                if (doc.Status.State is RemoteDocState.Synced or RemoteDocState.Pending && doc.Status.Error == null)
                    doc.Status = new RemoteDocStatus(RemoteDocState.Pending, doc.Status.SavedAt);
            }
            Save();
            if (doc.Status.State == RemoteDocState.Pending) StatusChanged?.Invoke(id, doc.Status);
            Kick(doc, byHand);
        }

        /// <summary>Tried again now (the reader's Retry, the network back): every waiting upload, or one.</summary>
        public void RetryNow(RemoteIdentity only = null)
        {
            List<Doc> list;
            lock (gate) list = docs.Values.Where(d => d.Pending && (only == null || d.Id == only) && d.Status.State != RemoteDocState.Conflict).ToList();
            foreach (var d in list)
            {
                lock (gate) { d.DueAt = time.GetUtcNow(); d.Failures = 0; }
                if (d.Status.State == RemoteDocState.NeedsAction) SetStatus(d, new RemoteDocStatus(RemoteDocState.Pending, d.Status.SavedAt));
                Kick(d, true);
            }
        }

        /// <summary>The uploads left from the last run started (the app's start).</summary>
        public int Resume()
        {
            List<Doc> list;
            lock (gate) list = docs.Values.Where(d => d.Pending).ToList();
            foreach (var d in list) { lock (gate) d.DueAt = time.GetUtcNow(); Kick(d, false); }
            if (list.Count > 0) Trace?.Invoke($"remote documents: {list.Count} upload(s) left from the last run resumed");
            return list.Count;
        }

        private static DateTimeOffset Max(DateTimeOffset a, DateTimeOffset b) => a > b ? a : b;
        private static DateTimeOffset Min(DateTimeOffset a, DateTimeOffset b) => a < b ? a : b;

        private void Kick(Doc doc, bool now)
        {
            lock (gate)
            {
                if (doc.Runner != null && !doc.Runner.IsCompleted)
                {
                    // Waiting: woken to look at its due time again.
                    var wake = doc.Wake;
                    doc.Wake = new CancellationTokenSource();
                    try { wake.Cancel(); } catch (ObjectDisposedException) { }
                    return;
                }
                doc.Runner = Task.Run(() => RunAsync(doc));
            }
        }

        /// <summary>Every upload going or due, waited for at most <paramref name="limit"/> (the app quitting: docs §3.4).
        /// True when none is left waiting.</summary>
        public async Task<bool> FlushAsync(TimeSpan limit)
        {
            List<Doc> list;
            lock (gate) list = docs.Values.Where(d => d.Pending && d.Status.State is RemoteDocState.Pending or RemoteDocState.Uploading).ToList();
            foreach (var d in list) { lock (gate) d.DueAt = time.GetUtcNow(); Kick(d, true); }
            Task[] runners;
            lock (gate) runners = list.Select(d => d.Runner).Where(r => r != null).ToArray();
            await Task.WhenAny(Task.WhenAll(runners), Task.Delay(limit));
            lock (gate) return !docs.Values.Any(d => d.Pending);
        }

        private async Task RunAsync(Doc doc)
        {
            while (true)
            {
                DateTimeOffset due;
                CancellationToken wake;
                lock (gate)
                {
                    if (!doc.Pending || doc.Status.State is RemoteDocState.Conflict or RemoteDocState.NeedsAction) { doc.Runner = null; return; }
                    due = doc.DueAt;
                    wake = doc.Wake.Token;
                }
                var wait = due - time.GetUtcNow();
                if (wait > TimeSpan.Zero)
                {
                    try { await Task.Delay(wait, time, wake); }
                    catch (OperationCanceledException) { }
                    continue;
                }
                await doc.Turn.WaitAsync();
                try { await UploadOnce(doc); }
                catch (Exception ex) { Trace?.Invoke($"remote documents: {doc.Id.Path}: {ex}"); Failed(doc, ex); }
                finally { doc.Turn.Release(); }
            }
        }

        /// <summary>The kinds of failure that are tried again by themselves; any other waits for the reader.</summary>
        public static bool Retryable(Exception ex) => ex is OperationCanceledException or IOException or TimeoutException
            || ex is StorageException { Kind: StorageError.Unreachable or StorageError.Busy or StorageError.Interrupted or StorageError.Locked or StorageError.Unexpected };

        private void Failed(Doc doc, Exception ex)
        {
            // A 4xx the client did not expect waits for the reader; a 5xx, no answer, a lie told once are tried again.
            if (ex is StorageException { Detail: "lie" } || Retryable(ex) && ex is not StorageException { Kind: StorageError.Unexpected, Status: < 500 and > 0 })
            {
                DateTimeOffset at;
                lock (gate)
                {
                    var wait = Backoff[Math.Min(doc.Failures, Backoff.Length - 1)];
                    if (ex is StorageException { RetryAfter: { } after } && after > wait) wait = after;
                    doc.Failures++;
                    at = time.GetUtcNow() + wait;
                    doc.DueAt = at;
                }
                SetStatus(doc, new RemoteDocStatus(RemoteDocState.Pending, doc.Status.SavedAt, ex, at));
            }
            else SetStatus(doc, new RemoteDocStatus(RemoteDocState.NeedsAction, doc.Status.SavedAt, ex));
        }

        private async Task UploadOnce(Doc doc)
        {
            var session = sessionOf(doc.Id.LocationId) ?? throw new RemoteConnectionMissingException(doc.Id.LocationId);
            byte[] data;
            try { data = await File.ReadAllBytesAsync(doc.WorkingCopy); }
            catch (FileNotFoundException) { lock (gate) doc.Pending = false; Save(); SetStatus(doc, new RemoteDocStatus(RemoteDocState.Synced)); return; }
            var hash = Hash(data);
            StorageVersion baseVersion;
            string baseHash;
            lock (gate) { baseVersion = doc.Base; baseHash = doc.BaseHash; }
            if (hash == baseHash)
            {
                // Saved back to what the server has: nothing to send.
                lock (gate) doc.Pending = false;
                Save();
                SetStatus(doc, new RemoteDocStatus(RemoteDocState.Synced, doc.Status.SavedAt ?? time.GetUtcNow()));
                return;
            }
            lock (gate) doc.ByHand = false;
            SetStatus(doc, new RemoteDocStatus(RemoteDocState.Uploading, doc.Status.SavedAt));
            var mode = session.Location.Mode;
            using var limit = new CancellationTokenSource(StorageClient.Limits.Transfer(data.Length) + StorageClient.Limits.Small + TimeSpan.FromSeconds(10));
            var ct = limit.Token;
            // The pictures first, then the document (one naming a picture not there yet is never up alone).
            using (var pictures = new CancellationTokenSource(TimeSpan.FromMinutes(5))) await UploadPicturesAsync(doc, session, data, pictures.Token);
            StorageCondition condition;
            if (baseVersion == null) condition = StorageCondition.IfNoneMatch;
            else if (mode == VersionMode.Reliable && baseVersion.ETag != null) condition = StorageCondition.IfMatch(baseVersion.ETag);
            else
            {
                // Compare before write: what the server has now must be what this is based on.
                var now = await session.Run(RequestUse.Interactive, (c, t) => c.GetFile(doc.Id.Path, baseVersion.Size, t), ct);
                if (now == null) { Gone(doc); return; }
                if (Hash(now.Data) != baseHash) { Conflict(doc, now); return; }
                condition = StorageCondition.None;
            }
            var written = await session.Run(RequestUse.Interactive, (c, t) => c.PutIf(doc.Id.Path, data, ContentTypeOf(doc.Id.Path), condition, t), ct);
            if (written.Outcome == StorageWrite.ConditionNotSupported)
            {
                Trace?.Invoke($"remote documents: {doc.Id.Path}: the server refused the condition; compared before writing instead");
                var now = await session.Run(RequestUse.Interactive, (c, t) => c.GetFile(doc.Id.Path, baseVersion?.Size ?? 0, t), ct);
                if (now != null && baseVersion != null && Hash(now.Data) != baseHash) { Conflict(doc, now); return; }
                if (now != null && baseVersion == null) { Conflict(doc, now); return; }
                written = await session.Run(RequestUse.Interactive, (c, t) => c.PutIf(doc.Id.Path, data, ContentTypeOf(doc.Id.Path), StorageCondition.None, t), ct);
            }
            if (written.Outcome == StorageWrite.Changed)
            {
                var theirs = await session.Run(RequestUse.Interactive, (c, t) => c.GetFile(doc.Id.Path, baseVersion?.Size ?? 0, t), ct);
                if (theirs == null) { Gone(doc); return; }
                if (baseHash != null && Hash(theirs.Data) == baseHash)
                {
                    // Only the tag changed (a sync client touched it): the base moves, and this is sent again at once.
                    Trace?.Invoke($"remote documents: {doc.Id.Path}: its tag changed, its content did not; sent again");
                    lock (gate) { doc.Base = theirs.Version; doc.DueAt = time.GetUtcNow(); }
                    Save();
                    return;
                }
                Conflict(doc, theirs);
                return;
            }
            // Written: the version it made (asked once when the answer had none), its size checked; now and then read back.
            var version = written.Version;
            var stat = await session.Run(RequestUse.Interactive, (c, t) => c.Stat(doc.Id.Path, t), ct);
            if (stat != null && (version?.ETag == null || version.Modified == null)) version = stat;
            var count = uploadsPerLocation.AddOrUpdate(doc.Id.LocationId, 1, (_, n) => n + 1);
            var lie = stat == null || stat.Size >= 0 && stat.Size != data.Length;
            if (!lie && (count == 1 || count % ReadBackEvery == 0))
            {
                var back = await session.Run(RequestUse.Interactive, (c, t) => c.GetFile(doc.Id.Path, data.Length, t), ct);
                lie = back == null || Hash(back.Data) != hash;
            }
            if (lie)
            {
                var lies = liesPerLocation.AddOrUpdate(doc.Id.LocationId, 1, (_, n) => n + 1);
                Trace?.Invoke($"remote documents: {doc.Id.Path}: the server said it was saved, and it does not read back the same ({lies} time(s))");
                if (lies >= 2) { SetStatus(doc, new RemoteDocStatus(RemoteDocState.NeedsAction, doc.Status.SavedAt, new StorageException(StorageError.Unexpected, "the server answered saved and does not read back the same", 200, "lie"))); return; }
                throw new StorageException(StorageError.Unexpected, "the server answered saved and does not read back the same", 200, "lie");
            }
            liesPerLocation.TryRemove(doc.Id.LocationId, out _);
            bool again;
            lock (gate)
            {
                doc.Base = version ?? new StorageVersion(null, null, data.Length);
                doc.BaseHash = hash;
                doc.LastUploadAt = time.GetUtcNow();
                doc.Failures = 0;
                // Saved again while it went: the latest goes up next, after the throttle.
                var nowHash = File.Exists(doc.WorkingCopy) ? Hash(File.ReadAllBytes(doc.WorkingCopy)) : hash;
                again = nowHash != hash;
                doc.Pending = again;
                if (again) doc.DueAt = Max(time.GetUtcNow() + AfterTyping, doc.LastUploadAt + MinBetweenUploads);
            }
            Save();
            SetStatus(doc, new RemoteDocStatus(again ? RemoteDocState.Pending : RemoteDocState.Synced, time.GetUtcNow()));
        }

        private static string ContentTypeOf(string path) => Path.GetExtension(path).ToLowerInvariant() switch
        {
            ".md" or ".markdown" => "text/markdown; charset=utf-8",
            ".txt" => "text/plain; charset=utf-8",
            _ => "application/octet-stream",
        };

        private void Conflict(Doc doc, StorageFile theirs)
        {
            lock (gate) doc.Theirs = theirs;
            SetStatus(doc, new RemoteDocStatus(RemoteDocState.Conflict, doc.Status.SavedAt));
        }

        private void Gone(Doc doc) =>
            SetStatus(doc, new RemoteDocStatus(RemoteDocState.NeedsAction, doc.Status.SavedAt, new StorageException(StorageError.NotFound, "the file is not on the server any more", 404)));

        // ---------------------------------------------------------------------------------------- renames, deletes

        /// <summary>A working copy moved because its remote file was renamed or moved (old path, new path): the window
        /// gives its tab the new one.</summary>
        public event Action<string, string> WorkingCopyMoved;

        /// <summary>
        /// A file (or a folder: everything under it) renamed or moved on the server by this app: the documents known there
        /// take their new identities, their working copies moved to match (a tab open on one follows:
        /// <see cref="WorkingCopyMoved"/>).
        /// </summary>
        public void Renamed(string locationId, string from, string to, string connectionId)
        {
            var moved = new List<(string Old, string New)>();
            lock (gate)
            {
                var folder = RemotePaths.IsFolder(from);
                foreach (var doc in docs.Values.Where(d => d.Id.LocationId == locationId && (folder ? d.Id.Path.StartsWith(from, StringComparison.Ordinal) : d.Id.Path == from)).ToList())
                {
                    var newId = new RemoteIdentity(locationId, folder ? to + doc.Id.Path.Substring(from.Length) : to);
                    docs.Remove(doc.Id);
                    var oldCopy = doc.WorkingCopy;
                    var newCopy = WorkingCopyFor(newId, connectionId);
                    try
                    {
                        if (File.Exists(oldCopy))
                        {
                            Directory.CreateDirectory(Path.GetDirectoryName(newCopy)!);
                            File.Move(oldCopy, newCopy, overwrite: true);
                        }
                    }
                    catch (Exception ex) { Trace?.Invoke($"remote documents: moving the working copy of {doc.Id.Path}: {ex.Message}"); newCopy = oldCopy; }
                    doc.Id = newId;
                    doc.WorkingCopy = newCopy;
                    docs[newId] = doc;
                    moved.Add((oldCopy, newCopy));
                }
            }
            Save();
            foreach (var (o, n) in moved) WorkingCopyMoved?.Invoke(o, n);
        }

        /// <summary>A file (or a folder and all in it) deleted on the server by this app: forgotten here (its working copy
        /// stays where it is; the caller has kept a copy of it). An upload waiting for it is dropped.</summary>
        public void Forget(string locationId, string path)
        {
            lock (gate)
            {
                var folder = RemotePaths.IsFolder(path);
                foreach (var doc in docs.Values.Where(d => d.Id.LocationId == locationId && (folder ? d.Id.Path.StartsWith(path, StringComparison.Ordinal) : d.Id.Path == path)).ToList())
                {
                    doc.Pending = false;
                    docs.Remove(doc.Id);
                }
            }
            Save();
        }

        // ------------------------------------------------------------------------------------------------- pictures

        public const int MaxPictures = 50;
        public const long MaxPictureBytes = 20L * 1024 * 1024;

        /// <summary>
        /// The pictures a document names by a relative address, as paths under the location ("2026/images/x.png" for
        /// "images/x.png" in "2026/a.md"; "../" taken up, never above the location's folder), at most <see cref="MaxPictures"/>.
        /// </summary>
        public static IReadOnlyList<string> RelativePictures(string documentPath, string markdown)
        {
            var folder = RemotePaths.ParentOf(documentPath) ?? "";
            var list = new List<string>();
            foreach (var reference in MarkdownImages.Find(markdown ?? ""))
            {
                var address = reference.Address.Trim().Trim('<', '>');
                if (!MarkdownImages.IsLocal(address) || address.StartsWith('/') || address.StartsWith('\\') || System.Text.RegularExpressions.Regex.IsMatch(address, @"^[A-Za-z]:|^file:", System.Text.RegularExpressions.RegexOptions.IgnoreCase)) continue;
                address = address.Split('#', '?')[0];
                try { address = Uri.UnescapeDataString(address); } catch (UriFormatException) { }
                var parts = new List<string>(folder.Split('/', StringSplitOptions.RemoveEmptyEntries));
                var ok = true;
                foreach (var part in address.Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries))
                {
                    if (part == ".") continue;
                    if (part == "..") { if (parts.Count == 0) { ok = false; break; } parts.RemoveAt(parts.Count - 1); continue; }
                    parts.Add(part);
                }
                var path = string.Join('/', parts);
                if (ok && path.Length > 0 && !list.Contains(path)) list.Add(path);
                if (list.Count >= MaxPictures) break;
            }
            return list;
        }

        /// <summary>A picture's place beside the working copy (its folders as the document's: the editor finds it there).</summary>
        private string PictureCopy(Doc doc, string picture)
        {
            var docParts = doc.Id.Path.Split('/', StringSplitOptions.RemoveEmptyEntries);
            var picParts = picture.Split('/', StringSplitOptions.RemoveEmptyEntries);
            // The location's folder, as the working copy's path has it: the copy's folder taken up once per folder of the document.
            var root = Path.GetDirectoryName(doc.WorkingCopy)!;
            for (var i = 0; i < docParts.Length - 1; i++) root = Path.GetDirectoryName(root)!;
            return Path.Combine(new[] { root }.Concat(picParts.Select(SafeName)).ToArray());
        }

        /// <summary>
        /// The pictures a remote document names, downloaded beside its working copy when not there yet (at most 50, each at
        /// most 20 MB, a bulk request each). How many came; the ones the server has are remembered (not uploaded again).
        /// </summary>
        public async Task<int> DownloadPicturesAsync(RemoteIdentity id, string markdown, CancellationToken ct)
        {
            Doc doc;
            lock (gate) if (!docs.TryGetValue(id, out doc)) return 0;
            var session = sessionOf(id.LocationId);
            if (session == null) return 0;
            var came = 0;
            foreach (var picture in RelativePictures(id.Path, markdown))
            {
                ct.ThrowIfCancellationRequested();
                var local = PictureCopy(doc, picture);
                if (File.Exists(local)) { lock (gate) doc.Pictures.Add(picture); continue; }
                try
                {
                    var file = await session.Run(RequestUse.Bulk, (c, t) => c.GetFile(picture, 0, t), ct);
                    if (file == null || file.Data.Length > MaxPictureBytes) continue;
                    await WriteWhole(local, file.Data);
                    lock (gate) doc.Pictures.Add(picture);
                    came++;
                }
                catch (OperationCanceledException) { throw; }
                catch (Exception ex) { Trace?.Invoke($"remote documents: the picture {picture}: {ex.GetType().Name}: {ex.Message}"); }
            }
            if (came > 0) Trace?.Invoke($"remote documents: {id.Path}: {came} picture(s) downloaded");
            return came;
        }

        /// <summary>The pictures a document names that are here and not known on the server, uploaded first (only if new:
        /// one of the name there is the server's own). A failure leaves the document waiting too (docs §3.5).</summary>
        private async Task UploadPicturesAsync(Doc doc, RemoteSession session, byte[] data, CancellationToken ct)
        {
            string markdown;
            try { markdown = new System.Text.UTF8Encoding(false).GetString(data); } catch { return; }
            foreach (var picture in RelativePictures(doc.Id.Path, markdown))
            {
                lock (gate) if (doc.Pictures.Contains(picture)) continue;
                var local = PictureCopy(doc, picture);
                if (!File.Exists(local)) continue;
                var bytes = await File.ReadAllBytesAsync(local, ct);
                if (bytes.Length > MaxPictureBytes) continue;
                var result = await session.Run(RequestUse.Interactive, (c, t) => c.PutIf(picture, bytes, PictureType(picture), StorageCondition.IfNoneMatch, t), ct);
                if (result.Outcome == StorageWrite.ConditionNotSupported)
                    await session.Run(RequestUse.Interactive, (c, t) => c.PutIf(picture, bytes, PictureType(picture), StorageCondition.None, t), ct);
                lock (gate) doc.Pictures.Add(picture);
                Trace?.Invoke($"remote documents: {doc.Id.Path}: the picture {picture} {(result.Outcome == StorageWrite.Changed ? "was there already" : "uploaded")}");
            }
        }

        private static string PictureType(string path) => Path.GetExtension(path).ToLowerInvariant() switch
        {
            ".png" => "image/png", ".jpg" or ".jpeg" => "image/jpeg", ".gif" => "image/gif", ".webp" => "image/webp", ".svg" => "image/svg+xml",
            _ => "application/octet-stream",
        };

        // ------------------------------------------------------------------------------------------------ conflicts

        /// <summary>The server's version found in the conflict (its text for the kept copy), or null.</summary>
        public StorageFile TheirsOf(RemoteIdentity id)
        {
            lock (gate) return docs.TryGetValue(id, out var d) ? d.Theirs : null;
        }

        /// <summary>Keep mine: this goes over the server's version (which the caller keeps as a copy first), uploaded now.</summary>
        public void KeepMine(RemoteIdentity id)
        {
            Doc doc;
            lock (gate)
            {
                if (!docs.TryGetValue(id, out doc) || doc.Theirs == null) return;
                doc.Base = doc.Theirs.Version;
                doc.BaseHash = Hash(doc.Theirs.Data);
                doc.Theirs = null;
                doc.Pending = true;
                doc.DueAt = time.GetUtcNow();
                doc.Failures = 0;
                doc.Status = new RemoteDocStatus(RemoteDocState.Pending, doc.Status.SavedAt);
            }
            Save();
            StatusChanged?.Invoke(id, doc.Status);
            Kick(doc, true);
        }

        /// <summary>Theirs: the server's version written into the working copy and taken as the base (the caller keeps
        /// mine as a copy first and puts theirs into the editor). Their bytes, or null.</summary>
        public async Task<byte[]> TakeTheirsAsync(RemoteIdentity id)
        {
            Doc doc;
            StorageFile theirs;
            lock (gate)
            {
                if (!docs.TryGetValue(id, out doc) || doc.Theirs == null) return null;
                theirs = doc.Theirs;
            }
            await WriteWhole(doc.WorkingCopy, theirs.Data);
            lock (gate)
            {
                doc.Base = theirs.Version;
                doc.BaseHash = Hash(theirs.Data);
                doc.Theirs = null;
                doc.Pending = false;
                doc.Status = new RemoteDocStatus(RemoteDocState.Synced, time.GetUtcNow());
            }
            Save();
            StatusChanged?.Invoke(id, doc.Status);
            return theirs.Data;
        }

        // ---------------------------------------------------------------------------------------------- version check

        /// <summary>
        /// The server's version of an open document looked at (one query; a background request): unchanged; changed and this
        /// has nothing waiting (<see cref="RemoteCheck.ChangedRemotely"/>: the new bytes in <paramref name="theirs"/> and
        /// already the working copy's, for the window to load); changed while this has an upload waiting (a conflict); gone.
        /// A change of tag alone (content the same) moves the base quietly.
        /// </summary>
        /// <param name="load">False when reloading is off (Settings > Automatic reload): a newer version with nothing waiting
        /// here is only said (NewerOnServer), the working copy and its base left as they are.</param>
        public async Task<(RemoteCheck Result, byte[] Theirs)> CheckAsync(RemoteIdentity id, bool editorHasUnsaved, CancellationToken ct, bool load = true)
        {
            Doc doc;
            lock (gate) if (!docs.TryGetValue(id, out doc)) return (RemoteCheck.Failed, null);
            // Going up, a conflict being decided, or never on the server yet (Save as remote: its first upload is coming).
            if (doc.Status.State is RemoteDocState.Uploading or RemoteDocState.Conflict || doc.Base == null) return (RemoteCheck.Unchanged, null);
            var session = sessionOf(id.LocationId);
            if (session == null) return (RemoteCheck.Failed, null);
            try
            {
                var version = await session.Run(RequestUse.Background, (c, t) => c.Stat(id.Path, t), ct);
                if (version == null) return (RemoteCheck.Gone, null);
                StorageVersion baseVersion;
                lock (gate) baseVersion = doc.Base;
                if (version.SameAs(baseVersion)) return (RemoteCheck.Unchanged, null);
                var file = await session.Run(RequestUse.Background, (c, t) => c.GetFile(id.Path, version.Size, t), ct);
                if (file == null) return (RemoteCheck.Gone, null);
                if (Hash(file.Data) == doc.BaseHash)
                {
                    lock (gate) doc.Base = file.Version.ETag != null ? file.Version : version;
                    Save();
                    return (RemoteCheck.Unchanged, null);
                }
                bool waiting;
                lock (gate) waiting = doc.Pending || editorHasUnsaved;
                if (waiting)
                {
                    Conflict(doc, file);
                    return (RemoteCheck.Conflict, file.Data);
                }
                if (!load) return (RemoteCheck.NewerOnServer, file.Data);
                await WriteWhole(doc.WorkingCopy, file.Data);
                lock (gate) { doc.Base = file.Version.ETag != null ? file.Version : version; doc.BaseHash = Hash(file.Data); }
                Save();
                return (RemoteCheck.ChangedRemotely, file.Data);
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception ex)
            {
                Trace?.Invoke($"remote documents: checking {id.Path}: {ex.GetType().Name}: {ex.Message}");
                return (RemoteCheck.Failed, null);
            }
        }

        // ------------------------------------------------------------------------------------------------ clean-up

        /// <summary>Working copies synced and not opened for 30 days, and the oldest beyond 500 MB in all, deleted; never one
        /// with an upload waiting or one open now (<paramref name="open"/>). How many went.</summary>
        public int CleanUp(Func<string, bool> open, long maxBytes = 500L * 1024 * 1024)
        {
            List<Doc> candidates;
            lock (gate) candidates = docs.Values.Where(d => !d.Pending && d.Status.State == RemoteDocState.Synced && !open(d.WorkingCopy)).OrderBy(d => d.LastOpened).ToList();
            long total = 0;
            lock (gate) foreach (var d in docs.Values) try { if (File.Exists(d.WorkingCopy)) total += new FileInfo(d.WorkingCopy).Length; } catch { }
            var removed = 0;
            foreach (var d in candidates)
            {
                var old = time.GetUtcNow() - d.LastOpened > TimeSpan.FromDays(30);
                if (!old && total <= maxBytes) continue;
                try
                {
                    var size = File.Exists(d.WorkingCopy) ? new FileInfo(d.WorkingCopy).Length : 0;
                    File.Delete(d.WorkingCopy);
                    total -= size;
                    lock (gate) docs.Remove(d.Id);
                    removed++;
                }
                catch (Exception ex) { Trace?.Invoke($"remote documents: clean-up of {d.Id.Path}: {ex.Message}"); }
            }
            if (removed > 0) Save();
            return removed;
        }
    }
}
