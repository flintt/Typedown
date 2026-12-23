using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Typedown.Core.Services;
using Typedown.Core.Utilities;
using Typedown.Storage;
using Xunit;

namespace Typedown.Automation.Tests
{
    /// <summary>
    /// The side bar's remote folders without a window (docs/remote-tree-design.md §1, §2, §4): the app's names for remote
    /// paths, the list of locations, and a location's session - listings filtered as the local tree's, kept and shown
    /// again when the server cannot be reached, asked again only when older than two minutes; a missing secret sends
    /// nothing; a wrong password stops every request until the connection is changed.
    /// </summary>
    public class RemoteTreeTests
    {
        [Fact]
        public void RemotePathsAreNeverLocalPaths()
        {
            var p = RemotePaths.Make("abc123", "2026/a.md");
            Assert.Equal("remote:abc123/2026/a.md", p);
            Assert.True(RemotePaths.TryParse(p, out var id, out var rel));
            Assert.Equal(("abc123", "2026/a.md"), (id, rel));
            Assert.False(RemotePaths.IsRemote(@"C:\notes\a.md"));
            Assert.False(RemotePaths.TryParse("remote:/x", out _, out _));
            Assert.Equal("a.md", RemotePaths.NameOf("2026/a.md"));
            Assert.Equal("2026", RemotePaths.NameOf("2026/"));
            Assert.Equal("2026/", RemotePaths.ParentOf("2026/a.md"));
            Assert.Equal("", RemotePaths.ParentOf("2026/"));
            Assert.Null(RemotePaths.ParentOf(""));
            Assert.Equal(new[] { "a/b/", "a/", "" }, RemotePaths.Ancestors("a/b/c/"));
            Assert.True(RemotePaths.IsInside("remote:x/a/b.md", "remote:x/a/"));
            Assert.True(RemotePaths.IsInside("remote:x/a/b.md", "remote:x/"));
            Assert.False(RemotePaths.IsInside("remote:x/ab.md", "remote:x/a/"));
            Assert.False(RemotePaths.IsInside("remote:y/a/b.md", "remote:x/a/"));
            Assert.Equal("NAS › 2026 › a.md", RemotePaths.Shown("NAS", "2026/a.md"));
            Assert.Equal("NAS", RemotePaths.Shown("NAS", ""));
        }

        /// <summary>
        /// A remote level's rows made what a listing says (ExplorerItem.SyncChildren): the tree on screen (WinUI's TreeView)
        /// does not follow a Move of its items' collection - after a remote b.md was moved into a folder, the rows were
        /// target, c.md and the screen said target, b.md (E2E RT27, jobs 1244, 1245). So rows are only put in and taken
        /// out, the level never empty on the way, the rows kept the same objects.
        /// </summary>
        [Fact]
        public void ARemoteLevelsRowsAreNeverMovedOnlyPutInAndTakenOut()
        {
            void Case(string[] before, string[] after)
            {
                var rows = before.ToDictionary(x => x, x => new object[] { x });
                object[] Row(string x) => rows.TryGetValue(x, out var r) ? r : rows[x] = new object[] { x };
                var items = new System.Collections.ObjectModel.ObservableCollection<object[]>(before.Select(Row));
                var actions = new List<System.Collections.Specialized.NotifyCollectionChangedAction>();
                var emptied = false;
                items.CollectionChanged += (_, e) => { actions.Add(e.Action); if (items.Count == 0) emptied = true; };
                var gone = new List<string>();
                var wanted = after.Select(Row).ToList();
                CollectionSync.Apply(items, wanted, x => gone.Add((string)x[0]));
                var what = $"{string.Join(",", before)} -> {string.Join(",", after)}";
                Assert.True(items.SequenceEqual(wanted), $"{what}: the rows are {string.Join(",", items.Select(x => x[0]))}");
                Assert.DoesNotContain(System.Collections.Specialized.NotifyCollectionChangedAction.Move, actions);
                Assert.DoesNotContain(System.Collections.Specialized.NotifyCollectionChangedAction.Reset, actions);
                if (after.Length > 0) Assert.False(emptied, $"{what}: the level was empty on the way");
                Assert.Equal(before.Except(after).OrderBy(x => x), gone.OrderBy(x => x));
            }
            // RT27: b.md moved into target.
            Case(new[] { "target/", "b.md", "c.md" }, new[] { "target/", "c.md" });
            // A rename (a new row in the old one's place), a row added before the others, a placeholder's level listed.
            Case(new[] { "a.md", "b.md", "c.md" }, new[] { "a.md", "bb.md", "c.md" });
            Case(new[] { "b.md", "c.md" }, new[] { "a.md", "b.md", "c.md" });
            Case(new[] { "" }, new[] { "a/", "b.md" });
            // Another order (sorted by time), and everything else.
            Case(new[] { "a.md", "b.md", "c.md", "d.md" }, new[] { "d.md", "b.md", "a.md", "c.md" });
            Case(new[] { "a.md", "b.md", "c.md" }, new[] { "x.md", "c.md", "a.md", "y.md" });
            Case(new[] { "a.md" }, new[] { "a.md" });
            Case(new[] { "a.md", "b.md" }, Array.Empty<string>());
        }

        // Two copies of the app (two processes) changing the list at once: both wrote one temp name and moved it over the
        // file, and one failed (an IOException out of Add) - the file not flushed to disk either, a power cut could leave it
        // empty (the audit of 2026-12-23, P22). Through SafeFile: each write whole, its own temp.
        [Fact]
        public async Task TwoProcessesChangingTheListAtOnceDoNotFail()
        {
            var dir = Path.Combine(Path.GetTempPath(), "rt-" + Guid.NewGuid().ToString("N"));
            var file = Path.Combine(dir, "remote-locations.json");
            try
            {
                var one = new RemoteLocationStore(file);
                var two = new RemoteLocationStore(file);
                _ = one.All;
                _ = two.All;
                await Task.WhenAll(
                    Task.Run(() => { for (var i = 0; i < 100; i++) one.Add($"one {i}", new StorageLocation("c1", "", $"a{i}")); }),
                    Task.Run(() => { for (var i = 0; i < 100; i++) two.Add($"two {i}", new StorageLocation("c2", "", $"b{i}")); }));
                // The last write is whole: one store's list (each keeps its own in memory, as before).
                Assert.Equal(100, new RemoteLocationStore(file).All.Count);
                Assert.Empty(Directory.GetFiles(dir, "*.tmp"));
            }
            finally
            {
                try { Directory.Delete(dir, true); } catch { }
            }
        }

        [Fact]
        public void LocationsAreKeptAndTheSamePlaceIsOneEntry()
        {
            var dir = Path.Combine(Path.GetTempPath(), "rt-" + Guid.NewGuid().ToString("N"));
            var file = Path.Combine(dir, "remote-locations.json");
            try
            {
                var store = new RemoteLocationStore(file);
                var changed = 0;
                store.Changed += () => changed++;
                var probe = new StorageProbeResult { Mode = VersionMode.CompareBeforeWrite, HasETag = false, ReadsBack = true, Notes = "no ETag" };
                var a = store.Add("NAS · notes", new StorageLocation("c1", "", "notes"), probe, DateTimeOffset.UnixEpoch);
                var b = store.Add("S3 · work", new StorageLocation("c2", "bucket", "notes/work/"));
                Assert.NotEqual(a, b);
                Assert.Equal(a, store.Add("Renamed", new StorageLocation("c1", "", "/notes/")));
                Assert.Equal(3, changed);
                var again = new RemoteLocationStore(file);
                Assert.Equal(2, again.All.Count);
                var e = again.Get(a);
                Assert.Equal("Renamed", e.Name);
                Assert.Equal("notes/", e.Location.Folder);
                Assert.Equal(VersionMode.CompareBeforeWrite, e.Mode);
                Assert.Equal(probe, e.Probe);
                Assert.True(e.ProbeDue(DateTimeOffset.UtcNow));
                Assert.Single(again.OnConnection("c2"));
                Assert.True(again.Remove(b));
                Assert.False(again.Remove(b));
                Assert.Single(new RemoteLocationStore(file).All);
                Assert.Equal("NAS · notes", RemoteLocationStore.DefaultName("NAS", new StorageLocation("c", "", "a/notes/")));
                Assert.Equal("S3 · bucket", RemoteLocationStore.DefaultName("S3", new StorageLocation("c", "bucket", "")));
                // A file that cannot be read is kept aside, not overwritten by the next change.
                File.WriteAllText(file, "{ not json");
                var broken = new RemoteLocationStore(file);
                Assert.Empty(broken.All);
                Assert.True(File.Exists(file + ".bad"));
            }
            finally { try { Directory.Delete(dir, true); } catch { } }
        }

        /// <summary>A server in memory: folders and files, pages of a given size, and the failure the next request meets.</summary>
        private sealed class Server() : StorageClient(new HttpClient(), new StorageConnection { Kind = StorageKind.S3, Url = "http://localhost/", Bucket = "b" })
        {
            public readonly List<string> Paths = new();
            public int PageSize = 1000;
            public StorageException Fail;
            public int Requests;

            public override Task<StorageListPage> ListPage(string folder, string next, int max = 1000, bool deep = false, CancellationToken ct = default)
            {
                Requests++;
                if (Fail != null) throw Fail;
                var names = Paths.Where(p => p.StartsWith(folder, StringComparison.Ordinal) && p.Length > folder.Length)
                    .Select(p => p[folder.Length..]).Select(r => r.Contains('/') ? r[..(r.IndexOf('/') + 1)] : r).Distinct().OrderBy(x => x, StringComparer.Ordinal).ToList();
                var from = next == null ? 0 : int.Parse(next);
                var page = names.Skip(from).Take(PageSize).Select(n => new StorageEntry(n.TrimEnd('/'), 1, null, n.EndsWith('/'), n.EndsWith('/') ? null : "\"e\"")).ToList();
                return Task.FromResult(new StorageListPage(page, from + PageSize < names.Count ? (from + PageSize).ToString() : null));
            }

            public override Task<IReadOnlyList<StorageEntry>> List(string folder, CancellationToken ct = default) => throw new NotSupportedException();
            public override Task<byte[]> Get(string path, CancellationToken ct = default) => throw new NotSupportedException();
            public override Task Put(string path, byte[] data, CancellationToken ct = default) => throw new NotSupportedException();
            public override Task Delete(string path, CancellationToken ct = default) => throw new NotSupportedException();
            public override Task DeleteFolder(string folder, CancellationToken ct = default) => throw new NotSupportedException();
            public override Task Move(string from, string to, CancellationToken ct = default) => throw new NotSupportedException();
            public override Task<bool> CreateFolder(string folder, CancellationToken ct = default) => throw new NotSupportedException();
        }

        private sealed class Clock : TimeProvider
        {
            public DateTimeOffset Now = new(2026, 12, 16, 12, 3, 0, TimeSpan.Zero);
            public override DateTimeOffset GetUtcNow() => Now;
        }

        private static (RemoteSession Session, Server Server, Clock Clock) Session(Func<CancellationToken, Task<(StorageClient, string)>> connect = null)
        {
            StorageRequestBudget.Clear();
            var server = new Server();
            var clock = new Clock();
            var location = new RemoteLocationEntry("loc1", "NAS · notes", new StorageLocation("c1", "", "notes/"));
            return (new RemoteSession(location, connect ?? (_ => Task.FromResult(((StorageClient)server, "NAS"))), clock), server, clock);
        }

        [Fact]
        public async Task AListingIsFilteredAsTheLocalTreeAndKeptForTwoMinutes()
        {
            var (session, server, clock) = Session();
            server.Paths.AddRange(new[] { "a.md", "b.txt", "photo.png", ".hidden.md", ".git/config", "2026/x.md", "Notes/", "~RF12ab.TMP" });
            Assert.True(session.IsStale(""));
            var l = await session.List("", RequestUse.Interactive, CancellationToken.None);
            Assert.Equal(new[] { "2026", "Notes", "a.md", "b.txt" }, l.Entries.Select(e => e.Name).OrderBy(x => x, StringComparer.Ordinal));
            Assert.Equal(4, l.Hidden);
            Assert.False(session.IsStale(""));
            clock.Now += TimeSpan.FromMinutes(2) + TimeSpan.FromSeconds(1);
            Assert.True(session.IsStale(""), "over two minutes old: listed again when opened");
            Assert.Equal(clock.Now - TimeSpan.FromMinutes(2) - TimeSpan.FromSeconds(1), session.LastListed);
            Assert.Equal(new[] { "A.md", "a.md" }, RemoteSession.CaseTwins(new[] { new StorageEntry("A.md", 1, null, false), new StorageEntry("a.md", 1, null, false), new StorageEntry("b.md", 1, null, false) }).OrderBy(x => x, StringComparer.Ordinal));
        }

        // Quick open (Ctrl+P) on a remote root: the files of the levels already listed, under the folder asked for, nearer
        // ones first - and no request for it, however many folders were never opened.
        [Fact]
        public async Task QuickOpenTakesTheFilesAlreadyListedAndAsksNothing()
        {
            var (session, server, _) = Session();
            server.Paths.AddRange(new[] { "a.md", "2026/b.md", "2026/deep/c.md", "2026/never/d.md", "other/e.md", "photo.png" });
            await session.List("", RequestUse.Interactive, CancellationToken.None);
            await session.List("2026/", RequestUse.Interactive, CancellationToken.None);
            await session.List("2026/deep/", RequestUse.Interactive, CancellationToken.None);
            var asked = server.Requests;
            Assert.Equal(new[] { "a.md", "2026/b.md", "2026/deep/c.md" }, session.KnownFiles(""));
            Assert.Equal(new[] { "2026/b.md", "2026/deep/c.md" }, session.KnownFiles("2026/"));
            Assert.Equal(new[] { "a.md", "2026/b.md" }, session.KnownFiles("", max: 2));
            Assert.Equal(asked, server.Requests);
        }

        [Fact]
        public async Task ALargeFolderComesAPageAtATime()
        {
            var (session, server, _) = Session();
            server.PageSize = 1000;
            server.Paths.AddRange(Enumerable.Range(0, 2500).Select(i => $"f{i:D4}.md"));
            var first = await session.List("", RequestUse.Interactive, CancellationToken.None);
            Assert.Equal(1000, first.Entries.Count);
            Assert.NotNull(first.Next);
            var more = await session.More("", CancellationToken.None);
            Assert.Equal(2000, more.Entries.Count);
            more = await session.More("", CancellationToken.None);
            Assert.Equal(2500, more.Entries.Count);
            Assert.Null(more.Next);
            Assert.Equal(3, server.Requests);
            Assert.Same(more, await session.More("", CancellationToken.None));
            Assert.Equal(3, server.Requests);
        }

        [Fact]
        public async Task AnUnreachableServerKeepsTheLastListing()
        {
            var (session, server, clock) = Session();
            server.Paths.Add("a.md");
            await session.List("", RequestUse.Interactive, CancellationToken.None);
            var changed = 0;
            session.Changed += () => changed++;
            server.Fail = StorageException.NoAnswer("nas:443", TimeSpan.FromSeconds(20));
            clock.Now += TimeSpan.FromMinutes(5);
            var e = await Assert.ThrowsAsync<StorageException>(() => session.List("", RequestUse.Interactive, CancellationToken.None));
            Assert.Equal(StorageError.Unreachable, e.Kind);
            Assert.Same(e, session.Unreachable);
            Assert.Equal(clock.Now, session.UnreachableSince);
            Assert.Equal("a.md", session.Cached("").Entries.Single().Name);
            Assert.Equal(1, changed);
            server.Fail = null;
            await session.List("", RequestUse.Interactive, CancellationToken.None);
            Assert.Null(session.Unreachable);
            Assert.Equal(2, changed);
        }

        [Fact]
        public async Task AWrongPasswordStopsEveryRequestUntilTheConnectionChanges()
        {
            var (session, server, _) = Session();
            server.Fail = new StorageException(StorageError.Unauthorized, "401", 401);
            await Assert.ThrowsAsync<StorageException>(() => session.List("", RequestUse.Interactive, CancellationToken.None));
            Assert.Equal(RemoteProblem.AuthFailed, session.Problem);
            server.Fail = null;
            var e = await Assert.ThrowsAsync<StorageException>(() => session.List("", RequestUse.Interactive, CancellationToken.None));
            Assert.Equal(StorageError.Unauthorized, e.Kind);
            Assert.Equal(1, server.Requests);
            session.Reset();
            Assert.Equal(RemoteProblem.None, session.Problem);
            await session.List("", RequestUse.Interactive, CancellationToken.None);
            Assert.Equal(2, server.Requests);
        }

        [Fact]
        public async Task AMissingSecretSendsNothing()
        {
            var tries = 0;
            var (session, server, _) = Session(_ => { tries++; throw new RemoteCredentialsMissingException("NAS"); });
            await Assert.ThrowsAsync<RemoteCredentialsMissingException>(() => session.List("", RequestUse.Interactive, CancellationToken.None));
            Assert.Equal(RemoteProblem.CredentialsMissing, session.Problem);
            Assert.Equal("NAS", session.ConnectionName);
            Assert.Equal(0, server.Requests);
            // Asked again next time (the password may have been entered since).
            await Assert.ThrowsAsync<RemoteCredentialsMissingException>(() => session.List("", RequestUse.Interactive, CancellationToken.None));
            Assert.Equal(2, tries);
        }

        [Fact]
        public async Task TheLastListingsAreKeptForAStartWithoutTheServer()
        {
            StorageRequestBudget.Clear();
            var server = new Server();
            server.Paths.AddRange(new[] { "a.md", "sub/b.md" });
            var file = Path.Combine(Path.GetTempPath(), "rt-listings-" + Guid.NewGuid().ToString("N") + ".json");
            try
            {
                var clock = new Clock();
                var location = new RemoteLocationEntry("loc1", "NAS", new StorageLocation("c1", "", ""));
                var first = new RemoteSession(location, _ => Task.FromResult(((StorageClient)server, "NAS")), clock, file);
                await first.List("", RequestUse.Interactive, CancellationToken.None);
                await first.List("sub/", RequestUse.Interactive, CancellationToken.None);
                for (var i = 0; i < 100 && !File.Exists(file); i++) await Task.Delay(20);
                await Task.Delay(100);
                // The next start, the server gone.
                server.Fail = StorageException.NoAnswer("nas:443", TimeSpan.FromSeconds(20));
                clock.Now += TimeSpan.FromHours(5);
                var again = new RemoteSession(location, _ => Task.FromResult(((StorageClient)server, "NAS")), clock, file);
                Assert.Equal(new[] { "a.md", "sub" }, again.Cached("").Entries.Select(e => e.Name).OrderBy(x => x, StringComparer.Ordinal));
                Assert.Equal("b.md", again.Cached("sub/").Entries.Single().Name);
                Assert.True(again.IsStale(""), "listed again when it can be");
                Assert.Equal(clock.Now - TimeSpan.FromHours(5), again.LastListed);
                await Assert.ThrowsAsync<StorageException>(() => again.List("", RequestUse.Interactive, CancellationToken.None));
                Assert.NotNull(again.Cached(""));
            }
            finally { try { File.Delete(file); } catch { } }
        }

        [Fact]
        public async Task ALastRunsListingIsListedAgainHoweverRecent()
        {
            // E2E job 1175 (RT18): restarted 4 s after a listing, the tree took it as fresh, asked nothing and never said
            // the server was gone.
            StorageRequestBudget.Clear();
            var server = new Server();
            server.Paths.Add("a.md");
            var file = Path.Combine(Path.GetTempPath(), "rt-listings-" + Guid.NewGuid().ToString("N") + ".json");
            try
            {
                var clock = new Clock();
                var location = new RemoteLocationEntry("loc1", "NAS", new StorageLocation("c1", "", ""));
                var first = new RemoteSession(location, _ => Task.FromResult(((StorageClient)server, "NAS")), clock, file);
                await first.List("", RequestUse.Interactive, CancellationToken.None);
                Assert.False(first.IsStale(""));
                for (var i = 0; i < 100 && !File.Exists(file); i++) await Task.Delay(20);
                await Task.Delay(100);
                clock.Now += TimeSpan.FromSeconds(4);
                var again = new RemoteSession(location, _ => Task.FromResult(((StorageClient)server, "NAS")), clock, file);
                Assert.NotNull(again.Cached(""));
                Assert.True(again.IsStale(""));
                await again.List("", RequestUse.Interactive, CancellationToken.None);
                Assert.False(again.IsStale(""));
            }
            finally { try { File.Delete(file); } catch { } }
        }

        [Fact]
        public async Task ACancelledListingLeavesNothingBehind()
        {
            var gate = new TaskCompletionSource();
            var (session, server, _) = Session(async ct => { await gate.Task; return (new Server(), "NAS"); });
            using var cts = new CancellationTokenSource();
            var listing = session.List("", RequestUse.Interactive, cts.Token);
            cts.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => listing);
            Assert.Null(session.Cached(""));
            gate.SetResult();
        }
    }
}
