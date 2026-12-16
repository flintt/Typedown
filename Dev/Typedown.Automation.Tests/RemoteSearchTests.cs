using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Typedown.Core.Services;
using Typedown.Core.Utilities;
using Typedown.Storage;
using Xunit;

namespace Typedown.Automation.Tests
{
    /// <summary>
    /// Search in a remote folder (docs/remote-tree-design.md §2.1): names found in the levels listed and by walking the
    /// ones not listed (WebDAV level by level, S3 by prefix) within 8 levels, 200 folders and 5000 items; content of the
    /// downloaded copies without a request; the whole folder's content downloading what is not here (two at a time), each
    /// searched; a 503 stops it and says so; a cancel stops it.
    /// </summary>
    public class RemoteSearchTests : IDisposable
    {
        private readonly string root = Path.Combine(Path.GetTempPath(), "rs-" + Guid.NewGuid().ToString("N"));

        public void Dispose()
        {
            try { Directory.Delete(root, true); } catch { }
        }

        private sealed class Server(bool s3) : StorageClient(new HttpClient(), new StorageConnection { Kind = s3 ? StorageKind.S3 : StorageKind.WebDav, Url = "http://localhost/dav/", Bucket = "b" })
        {
            public readonly SortedDictionary<string, string> Files = new(StringComparer.Ordinal);
            public int Lists, DeepLists, Gets;
            public StorageException BusyAfter;
            public int BusyAt = int.MaxValue;

            public override Task<StorageListPage> ListPage(string folder, string next, int max = 1000, bool deep = false, CancellationToken ct = default)
            {
                if (deep) DeepLists++; else Lists++;
                if (Lists + DeepLists >= BusyAt) throw new StorageException(StorageError.Busy, "503", 503, null, null, TimeSpan.FromSeconds(60));
                var under = Files.Keys.Where(k => k.StartsWith(folder, StringComparison.Ordinal)).Select(k => k[folder.Length..]).ToList();
                var entries = deep
                    ? under.Select(r => new StorageEntry(r, Files[folder + r].Length, null, false, "\"" + Files[folder + r].GetHashCode() + "\"")).ToList()
                    : under.Select(r => r.Contains('/') ? r[..r.IndexOf('/')] + "/" : r).Distinct().Select(r => r.EndsWith('/')
                        ? new StorageEntry(r.TrimEnd('/'), 0, null, true) : new StorageEntry(r, Files[folder + r].Length, null, false, "\"" + Files[folder + r].GetHashCode() + "\"")).ToList();
                var from = next == null ? 0 : int.Parse(next);
                var page = entries.Skip(from).Take(max).ToList();
                return Task.FromResult(new StorageListPage(page, from + max < entries.Count ? (from + max).ToString() : null));
            }

            public override Task<StorageFile> GetFile(string path, long sizeHint = 0, CancellationToken ct = default)
            {
                Gets++;
                return Task.FromResult(Files.TryGetValue(path, out var t) ? new StorageFile(Encoding.UTF8.GetBytes(t), new StorageVersion("\"" + t.GetHashCode() + "\"", null, t.Length), null) : null);
            }

            public override Task<StorageVersion> Stat(string path, CancellationToken ct = default) =>
                Task.FromResult(Files.TryGetValue(path, out var t) ? new StorageVersion("\"" + t.GetHashCode() + "\"", null, t.Length) : null);

            public override Task<IReadOnlyList<StorageEntry>> List(string folder, CancellationToken ct = default) => throw new NotSupportedException();
            public override Task<byte[]> Get(string path, CancellationToken ct = default) => throw new NotSupportedException();
            public override Task Put(string path, byte[] data, CancellationToken ct = default) => throw new NotSupportedException();
            public override Task Delete(string path, CancellationToken ct = default) => throw new NotSupportedException();
            public override Task DeleteFolder(string folder, CancellationToken ct = default) => throw new NotSupportedException();
            public override Task Move(string from, string to, CancellationToken ct = default) => throw new NotSupportedException();
            public override Task<bool> CreateFolder(string folder, CancellationToken ct = default) => throw new NotSupportedException();
        }

        private (RemoteSearch Search, RemoteSession Session, RemoteDocuments Docs, Server Server) Make(bool s3 = false)
        {
            StorageRequestBudget.Clear();
            var server = new Server(s3);
            var session = new RemoteSession(new RemoteLocationEntry("loc", "NAS", new StorageLocation("c", "", "")), _ => Task.FromResult(((StorageClient)server, "NAS")));
            var docs = new RemoteDocuments(Path.Combine(root, "RemoteCache"), _ => session);
            // A budget without waits (the tests are about what is asked, not when).
            StorageRequestBudget.For(server.Connection).BulkInterval = TimeSpan.Zero;
            return (new RemoteSearch(session, docs), session, docs, server);
        }

        [Fact]
        public async Task NamesAreFoundByWalkingTheFoldersNotListed()
        {
            var (search, session, _, server) = Make();
            server.Files["notes/plan.md"] = "a";
            server.Files["notes/2026/plan-b.md"] = "b";
            server.Files["notes/2026/x/deep plan.md"] = "c";
            server.Files["notes/other.md"] = "d";
            server.Files["notes/plans/readme.md"] = "e";
            // The top level was listed already (the tree had it): not asked again.
            await session.List("notes/", RequestUse.Interactive, CancellationToken.None);
            var listsBefore = server.Lists;
            var hits = new List<FolderSearchHit>();
            var last = await search.NamesAsync("notes/", "plan", hits.Add, _ => { }, CancellationToken.None);
            Assert.Equal(new[] { "2026/plan-b.md", "2026/x/deep plan.md", "plan.md", "plans" }, hits.Select(h => h.RelativePath).OrderBy(x => x, StringComparer.Ordinal));
            Assert.Equal(3, server.Lists - listsBefore);
            Assert.True(last.Done);
            Assert.False(last.AtCap);
            Assert.Equal("remote:loc/notes/plan.md", hits.First(h => h.Name == "plan.md").FullPath);
            Assert.True(hits.Single(h => h.Name == "plans").IsFolder);
        }

        [Fact]
        public async Task S3IsListedByPrefix()
        {
            var (search, _, _, server) = Make(s3: true);
            for (var i = 0; i < 30; i++) server.Files[$"p/d{i % 3}/f{i}.md"] = "x";
            server.Files["p/d1/find-me.md"] = "y";
            var hits = new List<FolderSearchHit>();
            await search.NamesAsync("p/", "find", hits.Add, _ => { }, CancellationToken.None);
            Assert.Equal("d1/find-me.md", Assert.Single(hits).RelativePath);
            Assert.Equal(1, server.DeepLists);
            Assert.Equal(0, server.Lists);
        }

        [Fact]
        public async Task TheCapsAndA503StopIt()
        {
            var (search, _, _, server) = Make();
            for (var i = 0; i < 250; i++) server.Files[$"r/f{i:D3}/a.md"] = "x";
            var last = await search.NamesAsync("r/", "zzz", _ => { }, _ => { }, CancellationToken.None);
            Assert.True(last.AtCap);
            Assert.Equal(RemoteSearch.MaxFolders, last.FoldersDone);
            var (search2, _, _, server2) = Make();
            for (var i = 0; i < 20; i++) server2.Files[$"r/f{i:D3}/a.md"] = "x";
            server2.BusyAt = 5;
            var stopped = await search2.NamesAsync("r/", "zzz", _ => { }, _ => { }, CancellationToken.None);
            Assert.NotNull(stopped.StoppedBy);
            Assert.Equal(5, server2.Lists);
            using var cts = new CancellationTokenSource();
            cts.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => search.NamesAsync("r/", "zzz", _ => { }, _ => { }, cts.Token));
        }

        [Fact]
        public async Task ContentIsSearchedInTheCopiesHereOrTheWholeFolderWhenAsked()
        {
            var (search, _, docs, server) = Make();
            server.Files["n/a.md"] = "# a\nthe needle is here\n";
            server.Files["n/b.md"] = "# b\nnothing\n";
            server.Files["n/c/c.md"] = "# c\nanother needle\n";
            await docs.OpenAsync(new RemoteIdentity("loc", "n/a.md"), null, CancellationToken.None);
            var gets = server.Gets;
            var cached = new List<FolderSearchHit>();
            Assert.Equal(1, search.ContentInCache("n/", "needle", cached.Add));
            Assert.Equal("the needle is here", Assert.Single(cached).Snippet);
            Assert.Equal(gets, server.Gets);

            await search.NamesAsync("n/", "needle", _ => { }, _ => { }, CancellationToken.None);
            var estimate = search.Estimate();
            Assert.Equal(2, estimate.Files);
            var whole = new List<FolderSearchHit>();
            var last = await search.WholeContentAsync("n/", "needle", whole.Add, _ => { }, CancellationToken.None);
            // a.md was shown by the first pass: not again (E2E job 1185's picture had it twice); both counted as found.
            Assert.Equal(new[] { "c/c.md" }, whole.Select(h => h.RelativePath));
            Assert.Equal(2, last.Downloaded);
            Assert.Equal(2, last.Found);
            // Kept: next time nothing to download.
            await search.NamesAsync("n/", "needle", _ => { }, _ => { }, CancellationToken.None);
            Assert.Equal(0, search.Estimate().Files);
        }
    }
}
