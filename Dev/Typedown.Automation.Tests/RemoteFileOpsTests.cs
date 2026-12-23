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
    /// The side bar's operations on remote files (docs/remote-tree-design.md §3.6): new files and folders never over one
    /// of the name, renames and moves never over one that is there with the open documents following, deletes forgetting
    /// what was known, and copies between this PC and locations with Replace / Keep both / Skip.
    /// </summary>
    public class RemoteFileOpsTests : IDisposable
    {
        private readonly string root = Path.Combine(Path.GetTempPath(), "ops-" + Guid.NewGuid().ToString("N"));

        public void Dispose()
        {
            try { Directory.Delete(root, true); } catch { }
        }

        /// <summary>A server in memory with folders: paths ending in "/" are folders.</summary>
        private sealed class Server() : StorageClient(new HttpClient(), new StorageConnection { Kind = StorageKind.WebDav, Url = "http://localhost/dav/" })
        {
            public readonly SortedDictionary<string, byte[]> Items = new(StringComparer.Ordinal);
            private int gen;
            public string Text(string p) => Items.TryGetValue(p, out var d) ? Encoding.UTF8.GetString(d) : null;
            public void Write(string p, string text) { Items[p] = Encoding.UTF8.GetBytes(text); gen++; }

            public override Task<StorageFile> GetFile(string path, long sizeHint = 0, CancellationToken ct = default) =>
                Task.FromResult(Items.TryGetValue(path, out var d) && !path.EndsWith('/') ? new StorageFile(d.ToArray(), new StorageVersion("\"" + gen + "\"", null, d.Length), null) : null);

            public override Task<StorageVersion> Stat(string path, CancellationToken ct = default) =>
                Task.FromResult(Items.ContainsKey(path) || Items.Keys.Any(k => k.StartsWith(path.TrimEnd('/') + "/")) ? new StorageVersion("\"" + gen + "\"", null, Items.TryGetValue(path, out var d) ? d.Length : 0) : null);

            public override Task<StorageWriteResult> PutIf(string path, byte[] data, string contentType, StorageCondition condition, CancellationToken ct = default)
            {
                if (condition.Kind == StorageConditionKind.IfNoneMatch && Items.ContainsKey(path)) return Task.FromResult(new StorageWriteResult(StorageWrite.Changed, null));
                Items[path] = data.ToArray();
                gen++;
                return Task.FromResult(new StorageWriteResult(StorageWrite.Written, new StorageVersion("\"" + gen + "\"", null, data.Length)));
            }

            /// <summary>MKCOL on a folder that is there answered "made" (Jianguoyun does).</summary>
            public bool MadeEvenWhenThere;

            public override Task<bool> MakeFolder(string folder, CancellationToken ct = default)
            {
                if (Items.ContainsKey(folder)) return Task.FromResult(MadeEvenWhenThere);
                Items[folder] = [];
                return Task.FromResult(true);
            }

            public override Task<bool> Rename(string from, string to, CancellationToken ct = default)
            {
                if (Items.ContainsKey(to)) return Task.FromResult(false);
                Items[to] = Items[from];
                Items.Remove(from);
                return Task.FromResult(true);
            }

            public override Task<bool> RenameFolder(string from, string to, int maxObjects = 200, CancellationToken ct = default)
            {
                if (Items.Keys.Any(k => k.StartsWith(to, StringComparison.Ordinal))) return Task.FromResult(false);
                foreach (var k in Items.Keys.Where(k => k.StartsWith(from, StringComparison.Ordinal)).ToList()) { Items[to + k[from.Length..]] = Items[k]; Items.Remove(k); }
                return Task.FromResult(true);
            }

            public override Task Delete(string path, CancellationToken ct = default) { Items.Remove(path); return Task.CompletedTask; }

            public override Task DeleteFolder(string folder, CancellationToken ct = default)
            {
                foreach (var k in Items.Keys.Where(k => k.StartsWith(folder, StringComparison.Ordinal)).ToList()) Items.Remove(k);
                return Task.CompletedTask;
            }

            /// <summary>A folder's own level: its files, and its folders (a "name/" marker or anything under one).</summary>
            public override Task<IReadOnlyList<StorageEntry>> List(string folder, CancellationToken ct = default)
            {
                var entries = new Dictionary<string, StorageEntry>(StringComparer.Ordinal);
                foreach (var (k, d) in Items)
                {
                    if (!k.StartsWith(folder, StringComparison.Ordinal) || k.Length == folder.Length) continue;
                    var rest = k[folder.Length..];
                    var cut = rest.IndexOf('/');
                    if (cut < 0) entries[rest] = new StorageEntry(rest, d.Length, null, false);
                    else entries[rest[..cut]] = new StorageEntry(rest[..cut], 0, null, true);
                }
                return Task.FromResult<IReadOnlyList<StorageEntry>>(entries.Values.ToList());
            }
            public override Task<byte[]> Get(string path, CancellationToken ct = default) => throw new NotSupportedException();
            public override Task Put(string path, byte[] data, CancellationToken ct = default) => throw new NotSupportedException();
            public override Task Move(string from, string to, CancellationToken ct = default) => throw new NotSupportedException();
            public override Task<bool> CreateFolder(string folder, CancellationToken ct = default) => throw new NotSupportedException();
        }

        // The session of location "a" of the last Make (its listings known).
        private RemoteSession sessionA = null!;

        private (RemoteFileOps Ops, RemoteDocuments Docs, Server A, Server B) Make()
        {
            StorageRequestBudget.Clear();
            var a = new Server();
            var b = new Server();
            RemoteSession Session(string id, Server s) => new(new RemoteLocationEntry(id, id, new StorageLocation("c-" + id, "", "")), _ => Task.FromResult(((StorageClient)s, id)));
            var sa = sessionA = Session("a", a);
            var sb = Session("b", b);
            RemoteSession Of(string id) => id == "a" ? sa : id == "b" ? sb : null;
            var docs = new RemoteDocuments(Path.Combine(root, "RemoteCache"), Of);
            return (new RemoteFileOps(Of, docs), docs, a, b);
        }

        [Fact]
        public async Task NewFilesAndFoldersNeverReplaceOneOfTheName()
        {
            var (ops, _, a, _) = Make();
            a.Write("notes/Untitled.md", "mine");
            Assert.Equal("notes/Untitled (2).md", await ops.NewFileAsync("a", "notes/", "Untitled.md", Encoding.UTF8.GetBytes("# new"), CancellationToken.None));
            Assert.Equal("mine", a.Text("notes/Untitled.md"));
            Assert.Equal("# new", a.Text("notes/Untitled (2).md"));
            Assert.Equal("notes/New Folder/", await ops.NewFolderAsync("a", "notes/", "New Folder", CancellationToken.None));
            Assert.Equal("notes/New Folder (2)/", await ops.NewFolderAsync("a", "notes/", "New Folder", CancellationToken.None));
        }

        [Fact]
        public async Task ANewFolderIsNotOneThereOnAServerThatSaysMadeForIt()
        {
            // a reader's PC 2026-12-22 (Jianguoyun): MKCOL /doc/New Folder/ -> 201 five times, the folder there all along.
            var (ops, _, a, _) = Make();
            a.MadeEvenWhenThere = true;
            a.Write("doc/New Folder/n.md", "n");
            Assert.Equal("doc/New Folder (2)/", await ops.NewFolderAsync("a", "doc/", "New Folder", CancellationToken.None));
            Assert.Equal("doc/New Folder (3)/", await ops.NewFolderAsync("a", "doc/", "New Folder", CancellationToken.None));
            Assert.Equal("n", a.Text("doc/New Folder/n.md"));
        }

        [Fact]
        public async Task ARenameNeverReplacesAndOpenDocumentsFollow()
        {
            var (ops, docs, a, _) = Make();
            a.Write("x/a.md", "a");
            a.Write("x/b.md", "b");
            var copy = await docs.OpenAsync(new RemoteIdentity("a", "x/a.md"), null, CancellationToken.None);
            var moves = new List<(string, string)>();
            docs.WorkingCopyMoved += (o, n) => moves.Add((o, n));
            await Assert.ThrowsAsync<RemoteExistsException>(() => ops.MoveAsync("a", "x/a.md", "x/b.md", CancellationToken.None));
            Assert.Equal("a", a.Text("x/a.md"));
            Assert.Equal("b", a.Text("x/b.md"));
            Assert.Empty(moves);
            Assert.Equal("x/c.md", await ops.MoveAsync("a", "x/a.md", "x/c.md", CancellationToken.None));
            Assert.Equal("a", a.Text("x/c.md"));
            Assert.Null(a.Text("x/a.md"));
            var (old, now) = Assert.Single(moves);
            Assert.Equal(copy, old);
            Assert.EndsWith("c.md", now);
            Assert.True(File.Exists(now));
            Assert.Equal(new RemoteIdentity("a", "x/c.md"), docs.IdentityOf(now));
            Assert.Null(docs.IdentityOf(copy));
            // A folder with an open document in it.
            Assert.Equal("y/", await ops.MoveAsync("a", "x/", "y/", CancellationToken.None));
            Assert.Equal(new RemoteIdentity("a", "y/c.md"), docs.IdentityOf(moves[^1].Item2));
            await Assert.ThrowsAsync<InvalidOperationException>(() => ops.MoveAsync("a", "y/", "y/z/", CancellationToken.None));
        }

        /// <summary>
        /// The user's 88 (a reader's PC, a Jianguoyun folder): a folder dragged from iperf to license and back, three times. Each
        /// move goes to the folder dropped on, under the folder's own name, from where it is now; dropped on the folder it
        /// is in, nothing moves; it is always in exactly one place with what is in it. The listings known follow at once,
        /// and both folders - closed ones too - are listed again when next opened (a closed iperf kept its empty listing
        /// and the folder moved back into it seemed gone).
        /// </summary>
        [Fact]
        public async Task AFolderMovedBackAndForthIsAlwaysSomewhereAndTheListingsFollow()
        {
            var (ops, _, a, _) = Make();
            var s = sessionA;
            a.Write("iperf/iperf3.exe", "x");
            a.Items["iperf/New Folder/"] = [];
            a.Write("iperf/New Folder/n.md", "n");
            a.Items["license/"] = [];
            a.Write("license/l.md", "l");
            foreach (var f in new[] { "", "iperf/", "license/", "iperf/New Folder/" }) await s.List(f, RequestUse.Interactive, CancellationToken.None);
            var at = "iperf/New Folder/";
            for (var round = 0; round < 3; round++)
            {
                foreach (var target in new[] { "license/", "iperf/" })
                {
                    var parent = RemotePaths.ParentOf(at)!;
                    Assert.Null(RemotePaths.MoveInto(at, parent));
                    var to = RemotePaths.MoveInto(at, target);
                    Assert.Equal(target + "New Folder/", to);
                    Assert.Equal(to, await ops.MoveAsync("a", at, to!, CancellationToken.None));
                    Assert.Equal("n", a.Text(to + "n.md"));
                    Assert.DoesNotContain(a.Items.Keys, k => k.StartsWith(at, StringComparison.Ordinal));
                    Assert.Single(a.Items.Keys, k => k.EndsWith("/New Folder/n.md", StringComparison.Ordinal));
                    // The listings known say where it is now, and both folders are to be listed again.
                    Assert.Contains(s.Cached(target)!.Entries, e => e.Name == "New Folder" && e.IsFolder);
                    Assert.DoesNotContain(s.Cached(parent)!.Entries, e => e.Name == "New Folder");
                    Assert.True(s.IsStale(target), "the folder it went into is listed again when opened");
                    Assert.True(s.IsStale(parent), "the folder it left is listed again when opened");
                    Assert.True(s.IsStale(to), "the moved folder's own level is listed again where it is now");
                    // Listed (the tree opens the folder it went into): what the server has, and fresh again.
                    var listed = await s.List(target, RequestUse.Interactive, CancellationToken.None);
                    Assert.Contains(listed.Entries, e => e.Name == "New Folder");
                    Assert.False(s.IsStale(target));
                    at = to!;
                }
            }
            Assert.Equal("iperf/New Folder/", at);
            Assert.Equal("l", a.Text("license/l.md"));
            Assert.Equal("x", a.Text("iperf/iperf3.exe"));
        }

        [Fact]
        public void WhereADropMovesTo()
        {
            Assert.Equal("license/New Folder/", RemotePaths.MoveInto("iperf/New Folder/", "license/"));
            Assert.Equal("New Folder/", RemotePaths.MoveInto("iperf/New Folder/", ""));
            Assert.Equal("b/a.md", RemotePaths.MoveInto("a.md", "b/"));
            Assert.Null(RemotePaths.MoveInto("iperf/New Folder/", "iperf/"));
            Assert.Null(RemotePaths.MoveInto("a.md", ""));
            Assert.Null(RemotePaths.MoveInto("x/", "x/"));
            Assert.Null(RemotePaths.MoveInto("x/", "x/y/"));
            Assert.Equal("xy/x/", RemotePaths.MoveInto("x/", "xy/"));
        }

        [Fact]
        public async Task ADeleteForgetsTheDocument()
        {
            var (ops, docs, a, _) = Make();
            a.Write("d/a.md", "a");
            var copy = await docs.OpenAsync(new RemoteIdentity("a", "d/a.md"), null, CancellationToken.None);
            await ops.DeleteAsync("a", "d/", CancellationToken.None);
            Assert.Null(a.Text("d/a.md"));
            Assert.Null(docs.IdentityOf(copy));
            Assert.True(File.Exists(copy), "the cached copy is the caller's to keep");
        }

        [Fact]
        public async Task CopiesBetweenPlacesAskReplaceKeepBothOrSkip()
        {
            var (ops, _, a, b) = Make();
            var local = Path.Combine(root, "pc");
            Directory.CreateDirectory(Path.Combine(local, "img"));
            File.WriteAllText(Path.Combine(local, "doc.md"), "# doc\n![p](img/p.png)\n");
            File.WriteAllText(Path.Combine(local, "img", "p.png"), "PNG");
            Assert.Equal("in/doc.md", await ops.UploadAsync(Path.Combine(local, "doc.md"), "a", "in/", RemoteCollision.Ask, CancellationToken.None));
            Assert.Equal("PNG", a.Text("in/img/p.png"));
            await Assert.ThrowsAsync<RemoteExistsException>(() => ops.UploadAsync(Path.Combine(local, "doc.md"), "a", "in/", RemoteCollision.Ask, CancellationToken.None));
            Assert.Null(await ops.UploadAsync(Path.Combine(local, "doc.md"), "a", "in/", RemoteCollision.Skip, CancellationToken.None));
            Assert.Equal("in/doc (2).md", await ops.UploadAsync(Path.Combine(local, "doc.md"), "a", "in/", RemoteCollision.KeepBoth, CancellationToken.None));
            File.WriteAllText(Path.Combine(local, "doc.md"), "# changed");
            Assert.Equal("in/doc.md", await ops.UploadAsync(Path.Combine(local, "doc.md"), "a", "in/", RemoteCollision.Replace, CancellationToken.None));
            Assert.Equal("# changed", a.Text("in/doc.md"));

            var down = Path.Combine(root, "down");
            Assert.EndsWith("doc.md", await ops.DownloadAsync("a", "in/doc.md", down, RemoteCollision.Ask, CancellationToken.None));
            Assert.Equal("# changed", File.ReadAllText(Path.Combine(down, "doc.md")));
            await Assert.ThrowsAsync<RemoteExistsException>(() => ops.DownloadAsync("a", "in/doc.md", down, RemoteCollision.Ask, CancellationToken.None));
            Assert.EndsWith("doc (2).md", await ops.DownloadAsync("a", "in/doc.md", down, RemoteCollision.KeepBoth, CancellationToken.None));

            Assert.Equal("there/doc.md", await ops.CopyAsync("a", "in/doc.md", "b", "there/", RemoteCollision.Ask, CancellationToken.None));
            Assert.Equal("# changed", b.Text("there/doc.md"));
            Assert.Equal("# changed", a.Text("in/doc.md"));
        }

        [Fact]
        public async Task ADownloadCopyStaysInTheFolderWhateverTheServerNamesIt()
        {
            // Audit 2026-12-23 M5: a WebDAV name with %5C turns into "\\", and an S3 key may hold "\\" and ":" - the name was
            // combined with the folder as it came, and the server's bytes landed outside the folder chosen.
            var (ops, _, a, _) = Make();
            var down = Path.Combine(root, "down");
            var outside = Path.Combine(root, "escaped.md");
            foreach (var hostile in new[] { @"in/..\..\escaped.md", @"in/C:\Users\Public\x.md", "in/..", "in/con.md" })
            {
                a.Write(hostile, "# from the server");
                var target = await ops.DownloadAsync("a", hostile, down, RemoteCollision.KeepBoth, CancellationToken.None);
                Assert.NotNull(target);
                Assert.Equal(Path.GetFullPath(down), Path.GetDirectoryName(Path.GetFullPath(target)));
                Assert.Equal("# from the server", File.ReadAllText(target));
            }
            Assert.False(File.Exists(outside));
            // A plain name, "%" and all, stays as it is.
            a.Write("in/50% off.md", "x");
            Assert.EndsWith("50% off.md", await ops.DownloadAsync("a", "in/50% off.md", down, RemoteCollision.Ask, CancellationToken.None));
        }
    }
}
