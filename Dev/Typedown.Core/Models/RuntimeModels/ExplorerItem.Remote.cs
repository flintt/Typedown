using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Typedown.Core.Services;
using Typedown.Core.Utilities;
using Typedown.Core.ViewModels;
using Typedown.Storage;

namespace Typedown.Core.Models
{
    /// <summary>
    /// A row of a remote folder (docs/remote-tree-design.md §2): its level listed when it is opened, never before (no
    /// prefetch, no watching - there is none remotely); the listing on the thread pool through the location's session,
    /// cancelled when the folder is closed or the tree goes elsewhere; "Loading…" only after a second; a thousand entries
    /// at a time; a failure said on this level only, with a retry; the last listing kept when the server cannot be reached.
    /// </summary>
    public partial class ExplorerItem
    {
        /// <summary>The location's session; null for a local row.</summary>
        public RemoteSession Remote { get; init; }

        /// <summary>The path under the location ("" its own folder, "2026/", "2026/a.md").</summary>
        public string RemotePath { get; init; }

        public bool IsRemote => Remote != null;

        /// <summary>The entry as the last listing gave it (size, time, version).</summary>
        public StorageEntry RemoteEntry { get; set; }

        /// <summary>A name of its own (the remote root: "My NAS › 2026").</summary>
        public string DisplayName { get; init; }

        /// <summary>A notice row's action when clicked (retry, show more, enter the password).</summary>
        public Action NoticeAction { get; init; }

        /// <summary>A notice row's icon (a warning, more), else the file's.</summary>
        public string NoticeGlyph { get; set; }

        /// <summary>An operation on this row is going (rename, delete, upload): the row is dimmed until it ends.</summary>
        public bool IsBusy { get; set; }

        /// <summary>Said beside the name: "Names differ only in case".</summary>
        public string Warning { get; set; }

        /// <summary>The last failure listing this level (the rows of the last listing stay).</summary>
        public Exception RemoteError { get; private set; }

        /// <summary>Raised on the window's thread when a remote level was listed or failed (the root's note is made again).</summary>
        public static event Action<ExplorerItem> RemoteListed;

        private CancellationTokenSource remoteListing;
        private bool remoteShown;
        private int remoteLimit = RemoteSession.PageSize;

        /// <summary>How long a level may take before "Loading…" is shown (a quick answer does not flash it).</summary>
        internal static TimeSpan LoadingAfter = TimeSpan.FromSeconds(1);

        /// <summary>The side bar's root at a remote folder: named "location › folder", open, its level listed.</summary>
        public static ExplorerItem RemoteRoot(FileViewModel viewModel, RemoteSession session, string relative) => new(viewModel)
        {
            Remote = session,
            RemotePath = relative ?? "",
            knownType = ExplorerItemType.Folder,
            DisplayName = RemotePaths.Shown(session.Location.Name, relative),
            FullPath = RemotePaths.Make(session.Location.Id, relative ?? ""),
            // Last: opened once it knows where it is (its level listed then).
            IsExpanded = true,
        };

        private ExplorerItem RemoteChild(StorageEntry entry) => new(ViewModel)
        {
            Remote = Remote,
            RemotePath = RemotePaths.Join(RemotePath, entry.Name, entry.IsFolder),
            knownType = entry.IsFolder ? ExplorerItemType.Folder : ExplorerItemType.File,
            RemoteEntry = entry,
            Comparer = Comparer,
            // Set last: it names the row and, for a folder opened before, opens it again (its level listed).
            FullPath = RemotePaths.Make(Remote.Location.Id, RemotePaths.Join(RemotePath, entry.Name, entry.IsFolder)),
        };

        /// <summary>A row that only says something, and does something when clicked.</summary>
        private ExplorerItem RemoteNotice(string text, Action action = null, string glyph = null) =>
            new(ViewModel) { knownType = ExplorerItemType.File, Notice = text, Name = text, Comparer = Comparer, NoticeAction = action, NoticeGlyph = glyph };

        /// <summary>The row a closed folder has, so it shows its arrow; nothing is listed until it is opened.</summary>
        private bool isPlaceholder;

        /// <summary>
        /// The rows made what they are to be in place: the new ones put in their places first, then the ones not wanted
        /// taken out (and stopped). Never cleared: a level emptied for a moment is closed by the tree, its two-way
        /// binding opens it again, and opening lists it - a level that failed listed itself twenty times a second (E2E
        /// job 1161), and rows came twice.
        /// </summary>
        private void SyncChildren(List<ExplorerItem> rows)
        {
            var wanted = rows.OrderBy(x => x.IsNotice).ThenBy(x => x, Comparer).ToList();
            for (var i = 0; i < wanted.Count; i++)
            {
                var at = Children.IndexOf(wanted[i]);
                if (at == i) continue;
                if (at < 0) Children.Insert(i, wanted[i]);
                else Children.Move(at, i);
            }
            while (Children.Count > wanted.Count)
            {
                var gone = Children[Children.Count - 1];
                Children.RemoveAt(Children.Count - 1);
                gone.Dispose();
            }
        }

        // A level that failed is not asked again by itself for a while (the user's retry is): a guard against any loop.
        private DateTimeOffset lastRemoteFailure;
        internal static TimeSpan RetryAfterFailure = TimeSpan.FromSeconds(5);

        private ExplorerItem Placeholder() =>
            new(ViewModel) { knownType = ExplorerItemType.File, Notice = "", Name = "", Comparer = Comparer, isPlaceholder = true };

        /// <summary>
        /// This level as it should be now: closed, a placeholder row for its arrow (and its listing stopped); open, its last
        /// listing shown at once and, when that is older than two minutes or <paramref name="force"/>d, listed again.
        /// </summary>
        internal async void UpdateRemoteChildren(bool force = false, RequestUse use = RequestUse.Interactive)
        {
            if (disposed || Type != ExplorerItemType.Folder) return;
            if (!IsExpanded)
            {
                remoteListing?.Cancel();
                remoteListing = null;
                // Its arrow until it was listed (a folder listed empty has none, as a local one).
                if (!remoteShown && !(Children.Count == 1 && Children[0].isPlaceholder)) SyncChildren(new List<ExplorerItem> { Placeholder() });
                // A placeholder that said "Loading…" says nothing again (opened again, it waits its second first).
                if (Children.Count == 1 && Children[0].isPlaceholder) { Children[0].Name = ""; Children[0].NoticeGlyph = null; }
                return;
            }
            var cached = Remote.Cached(RemotePath);
            if (cached != null && !remoteShown) ShowListing(cached);
            if (!force && cached != null && !Remote.IsStale(RemotePath)) return;
            if (!force && DateTimeOffset.UtcNow - lastRemoteFailure < RetryAfterFailure)
            {
                Log.Debug($"remote tree: {Remote.Location.Id}/{RemotePath} failed {(int)(DateTimeOffset.UtcNow - lastRemoteFailure).TotalMilliseconds} ms ago: not asked again by itself");
                return;
            }
            remoteListing?.Cancel();
            var cts = remoteListing = new CancellationTokenSource();
            var version = ++childrenUpdateVersion;
            _ = SayLoadingLater(cts.Token, version);
            var clock = System.Diagnostics.Stopwatch.StartNew();
            try
            {
                var listing = await Remote.List(RemotePath, use, cts.Token);
                if (disposed || version != childrenUpdateVersion || cts.IsCancellationRequested) return;
                Log.Debug($"remote tree: {Remote.Location.Id}/{RemotePath} listed, {listing.Entries.Count} shown ({listing.Hidden} hidden{(listing.Next != null ? ", more" : "")}) in {clock.ElapsedMilliseconds} ms");
                RemoteError = null;
                lastRemoteFailure = default;
                ShowListing(listing);
            }
            catch (OperationCanceledException) when (cts.IsCancellationRequested)
            {
                // Closed, or the tree went elsewhere: what was shown stays as it was.
                if (!disposed && version == childrenUpdateVersion && !remoteShown && IsExpanded) SyncChildren(new List<ExplorerItem> { Placeholder() });
            }
            catch (Exception ex)
            {
                if (disposed || version != childrenUpdateVersion) return;
                Log.Debug($"remote tree: {Remote.Location.Id}/{RemotePath} not listed after {clock.ElapsedMilliseconds} ms: {ex.GetType().Name}: {ex.Message}");
                RemoteError = ex;
                lastRemoteFailure = DateTimeOffset.UtcNow;
                // The server not reached: the last listing stays (the root says since when). Anything else, or nothing
                // shown before: this level says so, with what to do.
                // A password refused or missing on a level already shown: its rows stay too, and the note under the root
                // offers to fix the connection (a level never shown says it on its own row).
                var offline = ex is StorageException { Kind: StorageError.Unreachable or StorageError.Busy or StorageError.Interrupted or StorageError.Unauthorized }
                    or RemoteCredentialsMissingException;
                if (!(offline && remoteShown)) { remoteShown = false; SyncChildren(new List<ExplorerItem> { ProblemNotice(ex) }); }
            }
            finally
            {
                if (remoteListing == cts) remoteListing = null;
                // "Loading…" called off: it would take the place of a failure's row a second later.
                try { cts.Cancel(); } catch (ObjectDisposedException) { }
                cts.Dispose();
                if (!disposed && version == childrenUpdateVersion) RemoteListed?.Invoke(this);
            }
        }

        private async Task SayLoadingLater(CancellationToken ct, int version)
        {
            try { await Task.Delay(LoadingAfter, ct); }
            catch (OperationCanceledException) { return; }
            if (disposed || version != childrenUpdateVersion || remoteShown) return;
            var loading = Locale.GetString("RemoteTree.Loading") ?? "Loading…";
            // The closed folder's placeholder row says it (no rows taken out or put in: the tree redraws one row).
            if (Children.Count == 1 && Children[0].isPlaceholder) { Children[0].Name = loading; Children[0].NoticeGlyph = "\uE895"; }
            else SyncChildren(new List<ExplorerItem> { RemoteNotice(loading, null, "\uE895") });
        }

        /// <summary>What a level that could not be listed says, and what a click on it does.</summary>
        private ExplorerItem ProblemNotice(Exception ex)
        {
            var name = Remote.ConnectionName is { Length: > 0 } n ? n : Remote.Location.Name;
            void Retry() => UpdateRemoteChildren(force: true);
            void Fix() => RemoteTreeActions.FixConnection?.Invoke(this, Remote);
            const string warning = "";
            return ex switch
            {
                RemoteCredentialsMissingException => RemoteNotice(string.Format(Locale.GetString("RemoteTree.NeedsSecret") ?? "{0}: enter the password again · Enter…", name), Fix, warning),
                RemoteConnectionMissingException => RemoteNotice(Locale.GetString("RemoteTree.ConnectionMissing") ?? "The connection of this folder was removed", null, warning),
                StorageException { Kind: StorageError.Unauthorized } => RemoteNotice(string.Format(Locale.GetString("RemoteTree.AuthFailed") ?? "{0}: the password is wrong or was changed · Edit connection…", name), Fix, warning),
                StorageException { Kind: StorageError.Forbidden } => RemoteNotice(Locale.GetString("RemoteTree.NoPermission") ?? "No permission · Retry", Retry, warning),
                StorageException { Kind: StorageError.NotFound } => RemoteNotice(string.Format(Locale.GetString("RemoteTree.FolderMissing") ?? "This folder is not on {0} · Retry", name), Retry, warning),
                _ => RemoteNotice(Locale.GetString("RemoteTree.ListFailed") ?? "Could not list this folder · Retry", Retry, warning),
            };
        }

        /// <summary>
        /// A listing shown: the rows already there kept (their open folders stay open), new ones added, gone ones taken
        /// out; at most <see cref="remoteLimit"/> rows, then "Show 1,000 more" (the rest of a WebDAV answer, or the
        /// next page of an S3 folder).
        /// </summary>
        private void ShowListing(RemoteListing listing)
        {
            remoteShown = true;
            var entries = listing.Entries.Take(remoteLimit).ToList();
            var twins = RemoteSession.CaseTwins(entries);
            var existing = Children.Where(c => c.IsRemote && !c.IsNotice).GroupBy(c => (c.RemotePath)).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
            var rows = new List<ExplorerItem>();
            foreach (var entry in entries)
            {
                var path = RemotePaths.Join(RemotePath, entry.Name, entry.IsFolder);
                var row = existing.TryGetValue(path, out var kept) ? kept : RemoteChild(entry);
                row.RemoteEntry = entry;
                row.Warning = twins.Contains(entry.Name) ? Locale.GetString("RemoteTree.CaseTwin") ?? "Names differ only in case" : null;
                rows.Add(row);
            }
            var step = RemoteSession.PageSize;
            if (listing.Entries.Count > remoteLimit)
            {
                var left = listing.Entries.Count - remoteLimit;
                rows.Add(RemoteNotice(string.Format(Locale.GetString("RemoteTree.ShowMoreOf") ?? "Show {0} more ({1} in all)", Math.Min(step, left), listing.Entries.Count),
                    () => { remoteLimit += step; ShowListing(Remote.Cached(RemotePath) ?? listing); }, ""));
            }
            else if (listing.Next != null)
            {
                rows.Add(RemoteNotice(string.Format(Locale.GetString("RemoteTree.ShowMore") ?? "Show {0} more", step), () => _ = ShowMore(), ""));
            }
            SyncChildren(rows);
            // A folder kept open lists its own level again too (a refresh reaches every open level).
            foreach (var row in rows) if (row.IsExpanded && row.Type == ExplorerItemType.Folder && Remote.IsStale(row.RemotePath)) row.UpdateRemoteChildren();
        }

        /// <summary>The row offering more, acted on (the test host: a row a thousand rows down is not on the screen).</summary>
        public bool ShowMoreForTests()
        {
            var row = Children.LastOrDefault(c => c.IsNotice && c.NoticeAction != null);
            row?.NoticeAction();
            return row != null;
        }

        private async Task ShowMore()
        {
            var cts = new CancellationTokenSource();
            remoteListing = cts;
            var version = childrenUpdateVersion;
            try
            {
                var listing = await Remote.More(RemotePath, cts.Token);
                if (disposed || version != childrenUpdateVersion || listing == null) return;
                remoteLimit = Math.Max(remoteLimit, listing.Entries.Count);
                ShowListing(listing);
            }
            catch (OperationCanceledException) { }
            catch (Exception ex)
            {
                Log.Debug($"remote tree: more of {RemotePath}: {ex.Message}");
                if (!disposed && version == childrenUpdateVersion) Children.Add(ProblemNotice(ex));
            }
            finally { if (remoteListing == cts) remoteListing = null; cts.Dispose(); }
        }

        /// <summary>Every open level under this one (itself included) listed again: the refresh button, F5; or only those
        /// listed over two minutes ago (the window came back: <paramref name="staleOnly"/>, a background request).</summary>
        public void RefreshRemote(bool staleOnly = false)
        {
            if (!IsRemote || disposed || Type != ExplorerItemType.Folder || !IsExpanded) return;
            if (!staleOnly) UpdateRemoteChildren(force: true);
            else if (Remote.IsStale(RemotePath)) UpdateRemoteChildren(force: true, use: RequestUse.Background);
            foreach (var child in Children.ToList())
                if (child.IsRemote && child.IsExpanded && child.Type == ExplorerItemType.Folder) child.RefreshRemote(staleOnly);
        }
    }

    /// <summary>What the remote rows ask the window for (set by the side bar: the dialogs need its window).</summary>
    public static class RemoteTreeActions
    {
        /// <summary>A connection's password to enter again or correct: Settings > Cloud storage's editor, then the session
        /// made again and the level listed.</summary>
        public static Action<ExplorerItem, RemoteSession> FixConnection { get; set; }
    }
}
