using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Time.Testing;
using Typedown.Core.Services;
using Typedown.Storage;
using Xunit;

namespace Typedown.Automation.Tests
{
    /// <summary>
    /// Remote documents without a window (docs/remote-tree-design.md §3, §4.1): the working copy downloaded once and used
    /// while the server's version is the same; saves uploaded in the background - by hand at once, automatic ones 3 s after
    /// the last and at most every 30 s - with If-Match on the version the copy is based on; a change on the server is a
    /// conflict (unless only its tag changed); keep mine and theirs; compare-before-write where the server ignores If-Match;
    /// failures to reach it tried again after 5 s, 15 s...; a refusal waits for the reader; a save during an upload sent
    /// after it; a server that answers saved and keeps nothing caught; uploads left at exit resumed; the version check of
    /// an open document. Times are a fake clock; the uploads run on the thread pool as in the app.
    /// </summary>
    public class RemoteDocumentsTests : IDisposable
    {
        private readonly string root = Path.Combine(Path.GetTempPath(), "rd-" + Guid.NewGuid().ToString("N"));

        public void Dispose()
        {
            try { Directory.Delete(root, true); } catch { }
        }

        /// <summary>A server in memory: files with a version tag each, conditional writes, and its faults.</summary>
        private sealed class Server() : StorageClient(new HttpClient(), new StorageConnection { Kind = StorageKind.WebDav, Url = "http://localhost/dav/" })
        {
            public readonly Dictionary<string, (byte[] Data, int Gen)> Files = new();
            public bool IgnoreIfMatch, Lie, TouchOnly;
            public Exception Fail;
            public int Puts, Gets, Stats;
            private int gen;

            public string Text(string path) => Files.TryGetValue(path, out var f) ? Encoding.UTF8.GetString(f.Data) : null;

            /// <summary>Another client writes it.</summary>
            public void Write(string path, string text) { lock (Files) Files[path] = (Encoding.UTF8.GetBytes(text), ++gen); }

            /// <summary>A sync client touches it: a new tag, the same content.</summary>
            public void Touch(string path) { lock (Files) Files[path] = (Files[path].Data, ++gen); }

            private static StorageVersion V((byte[] Data, int Gen) f) => new("\"g" + f.Gen + "\"", null, f.Data.Length);

            public override Task<StorageFile> GetFile(string path, long sizeHint = 0, CancellationToken ct = default)
            {
                Gets++;
                if (Fail != null) throw Fail;
                lock (Files) return Task.FromResult(Files.TryGetValue(path, out var f) ? new StorageFile(f.Data.ToArray(), V(f), null) : null);
            }

            public override Task<StorageVersion> Stat(string path, CancellationToken ct = default)
            {
                Stats++;
                if (Fail != null) throw Fail;
                lock (Files) return Task.FromResult(Files.TryGetValue(path, out var f) ? V(f) : null);
            }

            public override Task<StorageWriteResult> PutIf(string path, byte[] data, string contentType, StorageCondition condition, CancellationToken ct = default)
            {
                Puts++;
                if (Fail != null) throw Fail;
                lock (Files)
                {
                    var exists = Files.TryGetValue(path, out var f);
                    if (condition.Kind == StorageConditionKind.IfNoneMatch && exists) return Task.FromResult(new StorageWriteResult(StorageWrite.Changed, null));
                    if (condition.Kind == StorageConditionKind.IfMatch && !IgnoreIfMatch && (!exists || "\"g" + f.Gen + "\"" != condition.ETag))
                        return Task.FromResult(new StorageWriteResult(StorageWrite.Changed, null));
                    if (Lie) return Task.FromResult(new StorageWriteResult(StorageWrite.Written, new StorageVersion("\"lie\"", null, data.Length)));
                    Files[path] = (data.ToArray(), ++gen);
                    return Task.FromResult(new StorageWriteResult(StorageWrite.Written, V(Files[path])));
                }
            }

            public override Task<IReadOnlyList<StorageEntry>> List(string folder, CancellationToken ct = default) => throw new NotSupportedException();
            public override Task<byte[]> Get(string path, CancellationToken ct = default) => throw new NotSupportedException();
            public override Task Put(string path, byte[] data, CancellationToken ct = default) => throw new NotSupportedException();
            public override Task Delete(string path, CancellationToken ct = default) => throw new NotSupportedException();
            public override Task DeleteFolder(string folder, CancellationToken ct = default) => throw new NotSupportedException();
            public override Task Move(string from, string to, CancellationToken ct = default) => throw new NotSupportedException();
            public override Task<bool> CreateFolder(string folder, CancellationToken ct = default) => throw new NotSupportedException();
        }

        private (RemoteDocuments Docs, Server Server, FakeTimeProvider Clock, RemoteSession Session) Make(VersionMode mode = VersionMode.Reliable, Server server = null)
        {
            StorageRequestBudget.Clear();
            server ??= new Server();
            var clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 16, 12, 0, 0, TimeSpan.Zero));
            var entry = new RemoteLocationEntry("loc", "NAS", new StorageLocation("conn", "", "notes/"), new StorageProbeResult { Mode = mode, ReadsBack = true });
            var session = new RemoteSession(entry, _ => Task.FromResult(((StorageClient)server, "NAS")), clock);
            var docs = new RemoteDocuments(Path.Combine(root, "RemoteCache"), id => id == "loc" ? session : null, clock);
            return (docs, server, clock, session);
        }

        private static readonly RemoteIdentity A = new("loc", "2026/a.md");

        /// <summary>Polled in real time (the uploads are on the thread pool) for a short while.</summary>
        private static async Task Until(Func<bool> condition, string what, int ms = 5000)
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            while (!condition())
            {
                if (clock.ElapsedMilliseconds > ms) throw new Xunit.Sdk.XunitException("not within " + ms + " ms: " + what);
                await Task.Delay(10);
            }
        }

        /// <summary>The fake clock moved on, and the uploads given a moment to notice.</summary>
        private static async Task Advance(FakeTimeProvider clock, TimeSpan by)
        {
            await Task.Delay(30);
            clock.Advance(by);
            await Task.Delay(60);
        }

        private static void Edit(string copy, string text) => File.WriteAllText(copy, text);

        [Fact]
        public async Task AFileIsDownloadedOnceAndUsedWhileTheServersVersionIsTheSame()
        {
            var (docs, server, _, _) = Make();
            server.Write("2026/a.md", "# one");
            var copy = await docs.OpenAsync(A, null, CancellationToken.None);
            Assert.Equal("# one", File.ReadAllText(copy));
            Assert.StartsWith(Path.Combine(root, "RemoteCache", "conn", "loc", "2026"), copy);
            Assert.Equal(A, docs.IdentityOf(copy));
            Assert.Equal(1, server.Gets);
            Assert.Equal(copy, await docs.OpenAsync(A, null, CancellationToken.None));
            Assert.Equal(1, server.Gets);
            Assert.Equal(1, server.Stats);
            server.Write("2026/a.md", "# two");
            await docs.OpenAsync(A, null, CancellationToken.None);
            Assert.Equal("# two", File.ReadAllText(copy));
            Assert.Equal(2, server.Gets);
        }

        [Fact]
        public async Task ASaveByHandGoesUpAtOnceWithItsCondition()
        {
            var (docs, server, _, _) = Make();
            server.Write("2026/a.md", "# one");
            var copy = await docs.OpenAsync(A, null, CancellationToken.None);
            var states = new List<RemoteDocState>();
            docs.StatusChanged += (_, s) => { lock (states) states.Add(s.State); };
            Edit(copy, "# mine");
            docs.NoteSaved(copy, byHand: true);
            await Until(() => docs.StatusOf(A).State == RemoteDocState.Synced && server.Text("2026/a.md") == "# mine", "uploaded");
            Assert.Contains(RemoteDocState.Uploading, states);
            Assert.Null(docs.StatusOf(A).Mark);
            Assert.Equal(RemoteDocuments.Hash(Encoding.UTF8.GetBytes("# mine")), docs.BaseOf(A).Hash);
            Assert.Empty(docs.PendingUploads());
        }

        [Fact]
        public async Task AutomaticSavesWaitThreeSecondsAndThirtyBetweenUploads()
        {
            var (docs, server, clock, _) = Make();
            server.Write("2026/a.md", "# one");
            var copy = await docs.OpenAsync(A, null, CancellationToken.None);
            Edit(copy, "# a");
            docs.NoteSaved(copy, byHand: false);
            Assert.Equal("↑", docs.StatusOf(A).Mark);
            await Advance(clock, TimeSpan.FromSeconds(2));
            Edit(copy, "# ab");
            docs.NoteSaved(copy, byHand: false);
            await Advance(clock, TimeSpan.FromSeconds(2));
            Assert.Equal(0, server.Puts);
            await Advance(clock, TimeSpan.FromSeconds(1.5));
            await Until(() => server.Text("2026/a.md") == "# ab", "the first upload, 3 s after the last save");
            Assert.Equal(1, server.Puts);
            Edit(copy, "# abc");
            docs.NoteSaved(copy, byHand: false);
            await Advance(clock, TimeSpan.FromSeconds(10));
            Assert.Equal(1, server.Puts);
            Assert.Equal(RemoteDocState.Pending, docs.StatusOf(A).State);
            await Advance(clock, TimeSpan.FromSeconds(21));
            await Until(() => server.Text("2026/a.md") == "# abc", "the next one, 30 s after the first");
            // Ctrl+S does not wait for the throttle.
            Edit(copy, "# abcd");
            docs.NoteSaved(copy, byHand: true);
            await Until(() => server.Text("2026/a.md") == "# abcd", "by hand: at once");
        }

        [Fact]
        public async Task AChangeOnTheServerIsAConflictAndBothChoicesWork()
        {
            var (docs, server, _, _) = Make();
            server.Write("2026/a.md", "# one");
            var copy = await docs.OpenAsync(A, null, CancellationToken.None);
            server.Write("2026/a.md", "# theirs");
            Edit(copy, "# mine");
            docs.NoteSaved(copy, byHand: true);
            await Until(() => docs.StatusOf(A).State == RemoteDocState.Conflict, "a conflict");
            Assert.Equal("!", docs.StatusOf(A).Mark);
            Assert.Equal("# theirs", Encoding.UTF8.GetString(docs.TheirsOf(A).Data));
            Assert.Equal("# theirs", server.Text("2026/a.md"));
            docs.KeepMine(A);
            await Until(() => docs.StatusOf(A).State == RemoteDocState.Synced && server.Text("2026/a.md") == "# mine", "keep mine goes over theirs");

            server.Write("2026/a.md", "# theirs again");
            Edit(copy, "# mine again");
            docs.NoteSaved(copy, byHand: true);
            await Until(() => docs.StatusOf(A).State == RemoteDocState.Conflict, "a second conflict");
            var theirs = await docs.TakeTheirsAsync(A);
            Assert.Equal("# theirs again", Encoding.UTF8.GetString(theirs));
            Assert.Equal("# theirs again", File.ReadAllText(copy));
            Assert.Equal(RemoteDocState.Synced, docs.StatusOf(A).State);
            Assert.Equal("# theirs again", server.Text("2026/a.md"));
        }

        [Fact]
        public async Task OnlyATagChangedIsNoConflict()
        {
            var (docs, server, _, _) = Make();
            server.Write("2026/a.md", "# one");
            var copy = await docs.OpenAsync(A, null, CancellationToken.None);
            server.Touch("2026/a.md");
            Edit(copy, "# mine");
            docs.NoteSaved(copy, byHand: true);
            await Until(() => docs.StatusOf(A).State == RemoteDocState.Synced && server.Text("2026/a.md") == "# mine", "sent again after the tag moved");
        }

        [Fact]
        public async Task AServerThatIgnoresIfMatchIsComparedFirst()
        {
            var server = new Server { IgnoreIfMatch = true };
            var (docs, _, _, _) = Make(VersionMode.CompareBeforeWrite, server);
            server.Write("2026/a.md", "# one");
            var copy = await docs.OpenAsync(A, null, CancellationToken.None);
            server.Write("2026/a.md", "# theirs");
            Edit(copy, "# mine");
            docs.NoteSaved(copy, byHand: true);
            await Until(() => docs.StatusOf(A).State == RemoteDocState.Conflict, "the comparison finds the other change");
            Assert.Equal("# theirs", server.Text("2026/a.md"));
            docs.KeepMine(A);
            await Until(() => server.Text("2026/a.md") == "# mine", "kept mine");
        }

        [Fact]
        public async Task NoAnswerIsTriedAgainAndARefusalWaitsForTheReader()
        {
            var (docs, server, clock, _) = Make();
            server.Write("2026/a.md", "# one");
            var copy = await docs.OpenAsync(A, null, CancellationToken.None);
            server.Fail = StorageException.NoAnswer("nas:443", TimeSpan.FromSeconds(20));
            Edit(copy, "# mine");
            docs.NoteSaved(copy, byHand: true);
            await Until(() => docs.StatusOf(A).Error != null, "the failure said");
            var status = docs.StatusOf(A);
            Assert.Equal(RemoteDocState.Pending, status.State);
            Assert.Equal("!", status.Mark);
            Assert.Equal(clock.GetUtcNow() + TimeSpan.FromSeconds(5), status.RetryAt);
            server.Fail = null;
            await Advance(clock, TimeSpan.FromSeconds(5));
            await Until(() => server.Text("2026/a.md") == "# mine", "tried again after 5 s");

            server.Fail = new StorageException(StorageError.NoSpace, "507", 507);
            Edit(copy, "# full");
            docs.NoteSaved(copy, byHand: true);
            await Until(() => docs.StatusOf(A).State == RemoteDocState.NeedsAction, "a full server waits for the reader");
            var puts = server.Puts;
            await Advance(clock, TimeSpan.FromMinutes(20));
            Assert.Equal(puts, server.Puts);
            server.Fail = null;
            docs.RetryNow();
            await Until(() => server.Text("2026/a.md") == "# full", "the reader's retry");
        }

        [Fact]
        public async Task ASaveWhileUploadingGoesUpAfter()
        {
            var (docs, server, clock, _) = Make();
            server.Write("2026/a.md", "# one");
            var copy = await docs.OpenAsync(A, null, CancellationToken.None);
            Edit(copy, "# first");
            docs.NoteSaved(copy, byHand: true);
            // Saved again before the first upload's result is in.
            Edit(copy, "# second");
            docs.NoteSaved(copy, byHand: false);
            await Until(() => server.Puts >= 1, "the first went");
            await Advance(clock, TimeSpan.FromSeconds(31));
            await Until(() => server.Text("2026/a.md") == "# second" && docs.StatusOf(A).State == RemoteDocState.Synced, "the latest went up too");
        }

        [Fact]
        public async Task AServerThatSaysSavedAndKeepsNothingIsCaught()
        {
            var (docs, server, clock, _) = Make();
            server.Write("2026/a.md", "# one");
            var copy = await docs.OpenAsync(A, null, CancellationToken.None);
            server.Lie = true;
            Edit(copy, "# mine");
            docs.NoteSaved(copy, byHand: true);
            await Until(() => docs.StatusOf(A).Error is StorageException { Detail: "lie" }, "the first lie caught");
            Assert.Equal(RemoteDocState.Pending, docs.StatusOf(A).State);
            Assert.Contains(A, docs.PendingUploads());
            await Advance(clock, TimeSpan.FromSeconds(5));
            await Until(() => docs.StatusOf(A).State == RemoteDocState.NeedsAction, "the second stops it");
        }

        [Fact]
        public async Task UploadsLeftAtExitAreResumed()
        {
            var (docs, server, clock, session) = Make();
            server.Write("2026/a.md", "# one");
            var copy = await docs.OpenAsync(A, null, CancellationToken.None);
            server.Fail = StorageException.NoAnswer("nas:443", TimeSpan.FromSeconds(20));
            Edit(copy, "# offline");
            docs.NoteSaved(copy, byHand: true);
            await Until(() => docs.StatusOf(A).Error != null, "failed");
            Assert.False(await docs.FlushAsync(TimeSpan.FromMilliseconds(200)));
            server.Fail = null;
            // A new start.
            var again = new RemoteDocuments(Path.Combine(root, "RemoteCache"), id => session, clock);
            Assert.Equal(A, again.IdentityOf(copy));
            Assert.Equal(RemoteDocState.Pending, again.StatusOf(A).State);
            Assert.Equal(1, again.Resume());
            await Until(() => server.Text("2026/a.md") == "# offline" && again.StatusOf(A).State == RemoteDocState.Synced, "resumed and uploaded");
        }

        [Fact]
        public async Task TheVersionCheckOfAnOpenDocument()
        {
            var (docs, server, _, _) = Make();
            server.Write("2026/a.md", "# one");
            var copy = await docs.OpenAsync(A, null, CancellationToken.None);
            Assert.Equal(RemoteCheck.Unchanged, (await docs.CheckAsync(A, false, CancellationToken.None)).Result);
            server.Touch("2026/a.md");
            Assert.Equal(RemoteCheck.Unchanged, (await docs.CheckAsync(A, false, CancellationToken.None)).Result);
            server.Write("2026/a.md", "# two");
            var changed = await docs.CheckAsync(A, false, CancellationToken.None);
            Assert.Equal(RemoteCheck.ChangedRemotely, changed.Result);
            Assert.Equal("# two", File.ReadAllText(copy));
            server.Write("2026/a.md", "# three");
            var conflict = await docs.CheckAsync(A, editorHasUnsaved: true, CancellationToken.None);
            Assert.Equal(RemoteCheck.Conflict, conflict.Result);
            Assert.Equal(RemoteDocState.Conflict, docs.StatusOf(A).State);
            Assert.Equal("# two", File.ReadAllText(copy));
            server.Files.Remove("2026/a.md");
            var (docs2, server2, _, _) = Make(server: server);
            server.Write("2026/b.md", "b");
            var b = new RemoteIdentity("loc", "2026/b.md");
            await docs2.OpenAsync(b, null, CancellationToken.None);
            server.Files.Remove("2026/b.md");
            Assert.Equal(RemoteCheck.Gone, (await docs2.CheckAsync(b, false, CancellationToken.None)).Result);
        }

        // Reloading off (Settings): a newer version is said, not loaded - the working copy and its base stay, so the next
        // check says it again and a save of the old text is a conflict; asked to load it, it is loaded as before.
        [Fact]
        public async Task ANewerVersionIsOnlySaidWhenReloadingIsOff()
        {
            var (docs, server, _, _) = Make();
            server.Write("2026/a.md", "# one");
            var copy = await docs.OpenAsync(A, null, CancellationToken.None);
            server.Write("2026/a.md", "# two");
            var said = await docs.CheckAsync(A, false, CancellationToken.None, load: false);
            Assert.Equal(RemoteCheck.NewerOnServer, said.Result);
            Assert.Equal("# one", File.ReadAllText(copy));
            Assert.Equal(RemoteCheck.NewerOnServer, (await docs.CheckAsync(A, false, CancellationToken.None, load: false)).Result);
            Assert.Equal(RemoteDocState.Synced, docs.StatusOf(A).State);
            var loaded = await docs.CheckAsync(A, false, CancellationToken.None);
            Assert.Equal(RemoteCheck.ChangedRemotely, loaded.Result);
            Assert.Equal("# two", File.ReadAllText(copy));
            Assert.Equal(RemoteCheck.Unchanged, (await docs.CheckAsync(A, false, CancellationToken.None, load: false)).Result);
        }

        [Fact]
        public void RelativePicturesAreFoundUnderTheLocationOnly()
        {
            var md = "![a](images/a.png)\n![b](../shared/b.png)\n![c](https://x/c.png)\n![d](C:\\d.png)\n![e](../../../e.png)\n![f](my%20pic.png?x=1)\n![g](./g.png)\n<img src=\"h.png\">\n";
            Assert.Equal(new[] { "2026/images/a.png", "shared/b.png", "2026/my pic.png", "2026/g.png", "2026/h.png" }, RemoteDocuments.RelativePictures("2026/a.md", md));
        }

        [Fact]
        public async Task PicturesComeWithTheDocumentAndGoUpBeforeIt()
        {
            var (docs, server, _, _) = Make();
            server.Write("2026/a.md", "# one\n![p](img/p.png)\n");
            server.Write("2026/img/p.png", "PNG1");
            var copy = await docs.OpenAsync(A, null, CancellationToken.None);
            Assert.Equal(1, await docs.DownloadPicturesAsync(A, File.ReadAllText(copy), CancellationToken.None));
            Assert.Equal("PNG1", File.ReadAllText(Path.Combine(Path.GetDirectoryName(copy)!, "img", "p.png")));
            Assert.Equal(0, await docs.DownloadPicturesAsync(A, File.ReadAllText(copy), CancellationToken.None));
            // A new picture pasted beside it: up before the document; the one the server has is not sent again.
            Directory.CreateDirectory(Path.Combine(Path.GetDirectoryName(copy)!, "img"));
            File.WriteAllText(Path.Combine(Path.GetDirectoryName(copy)!, "img", "q.png"), "PNG2");
            var order = new List<string>();
            Edit(copy, "# one\n![p](img/p.png)\n![q](img/q.png)\n");
            var puts = server.Puts;
            docs.NoteSaved(copy, byHand: true);
            await Until(() => docs.StatusOf(A).State == RemoteDocState.Synced && server.Text("2026/a.md")?.Contains("q.png") == true, "both up");
            Assert.Equal("PNG2", server.Text("2026/img/q.png"));
            Assert.Equal(puts + 2, server.Puts);
        }

        [Fact]
        public void WorkingCopyNamesAreOnesWindowsTakes()
        {
            Assert.Equal("a%3Fb%2A.md", RemoteDocuments.SafeName("a?b*.md"));
            Assert.Equal("_CON.md", RemoteDocuments.SafeName("CON.md"));
            Assert.Equal("end%2E", RemoteDocuments.SafeName("end."));
            Assert.Equal("sp%20", RemoteDocuments.SafeName("sp "));
            Assert.Equal("100%25.md", RemoteDocuments.SafeName("100%.md"));
            var (docs, _, _, _) = Make();
            var upper = docs.Adopt(new RemoteIdentity("loc", "A.md"), "conn");
            var lower = docs.WorkingCopyFor(new RemoteIdentity("loc", "a.md"), "conn");
            Assert.NotEqual(upper.ToLowerInvariant(), lower.ToLowerInvariant());
            Assert.Matches(@"a~[0-9a-f]{6}\.md$", lower);
            var deep = docs.WorkingCopyFor(new RemoteIdentity("loc", string.Join("/", Enumerable.Repeat("long-folder-name-here", 14)) + "/x.md"), "conn");
            Assert.Contains("~long", deep);
            Assert.True(deep.Length < 260);
        }

        [Fact]
        public async Task ADownloadedCopyOpensWhenTheServerCannotBeReached()
        {
            // E2E job 1176 (RT18): started again without the server, a document opened before waited on its server and
            // did not open.
            var (docs, server, _, _) = Make();
            server.Write("2026/a.md", "# a\n");
            var copy = await docs.OpenAsync(A, null, CancellationToken.None);
            server.Fail = StorageException.NoAnswer("nas:443", TimeSpan.FromSeconds(20));
            Assert.Equal(copy, await docs.OpenAsync(A, null, CancellationToken.None));
            Assert.Equal("# a\n", File.ReadAllText(copy));
            // Never downloaded: there is nothing to open, and it says why.
            await Assert.ThrowsAsync<StorageException>(() => docs.OpenAsync(new RemoteIdentity("loc", "other.md"), null, CancellationToken.None));
        }

        [Fact]
        public void AnAdoptedCopysFolderIsThereToBeSavedInto()
        {
            // Save as remote writes the copy at once (E2E job 1175: "Could not find a part of the path").
            var (docs, _, _, _) = Make();
            var copy = docs.Adopt(new RemoteIdentity("loc", "new/deeper/saved.md"), "conn");
            Assert.True(Directory.Exists(Path.GetDirectoryName(copy)));
            File.WriteAllText(copy, "# saved\n");
        }

        [Fact]
        public async Task CleanUpKeepsWhatIsWaitingAndWhatIsOpen()
        {
            var (docs, server, clock, _) = Make();
            server.Write("old.md", "o");
            server.Write("open.md", "p");
            server.Write("waiting.md", "w");
            var old = await docs.OpenAsync(new RemoteIdentity("loc", "old.md"), null, CancellationToken.None);
            var open = await docs.OpenAsync(new RemoteIdentity("loc", "open.md"), null, CancellationToken.None);
            var waiting = await docs.OpenAsync(new RemoteIdentity("loc", "waiting.md"), null, CancellationToken.None);
            server.Fail = StorageException.NoAnswer("nas:443", TimeSpan.FromSeconds(1));
            Edit(waiting, "w2");
            docs.NoteSaved(waiting, byHand: true);
            await Until(() => docs.StatusOf(new RemoteIdentity("loc", "waiting.md")).Error != null, "failed");
            clock.Advance(TimeSpan.FromDays(31));
            Assert.Equal(1, docs.CleanUp(p => p == open));
            Assert.False(File.Exists(old));
            Assert.True(File.Exists(open));
            Assert.True(File.Exists(waiting));
        }

        // The records (remote-documents.json) written from several threads at once - the uploads end on the thread pool,
        // saves come from the window: each wrote its own snapshot to one temp name, outside any lock, and moved it over
        // the file without flushing it to disk. Two at once collided on the temp, and the older snapshot could land last,
        // a document's waiting upload forgotten at the next start (the audit of 2026-12-23, P22). One write at a time
        // now, each with the state as it is when its turn comes, through SafeFile.
        [Fact]
        public async Task RecordsWrittenFromManyThreadsAtOnceKeepEveryDocument()
        {
            var (docs, _, _, _) = Make();
            var failures = new System.Collections.Concurrent.ConcurrentBag<string>();
            docs.Trace = line => { if (line.Contains("not written")) failures.Add(line); };
            var ids = Enumerable.Range(0, 200).Select(i => new RemoteIdentity("loc", $"many/{i}.md")).ToList();

            // Eight threads at once, as the uploads' and the window's could be.
            await Task.WhenAll(Enumerable.Range(0, 8).Select(t => Task.Run(() =>
            {
                for (var i = t; i < ids.Count; i += 8) docs.Adopt(ids[i], "conn");
            })));

            Assert.Empty(failures);
            var again = new RemoteDocuments(Path.Combine(root, "RemoteCache"), _ => null);
            Assert.All(ids, id => Assert.NotNull(again.WorkingCopyOf(id)));
            Assert.Empty(Directory.GetFiles(Path.Combine(root, "RemoteCache"), "*.tmp"));
        }
    }
}
