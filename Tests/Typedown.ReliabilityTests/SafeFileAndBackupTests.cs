using Microsoft.VisualStudio.TestTools.UnitTesting;
using System.Text;
using Typedown.Core.Services;
using Typedown.Core.Utilities;

namespace Typedown.ReliabilityTests
{
    [TestClass]
    public class SafeFileAndBackupTests
    {
        [TestMethod]
        public async Task AtomicWriteReplacesContentWithoutLeavingATemporaryFile()
        {
            using var directory = new TestDirectory();
            var path = directory.File("document.md");
            await File.WriteAllTextAsync(path, "old\n", new UTF8Encoding(false));

            await SafeFile.WriteAllTextAtomicAsync(path, "new\n", new UTF8Encoding(false));

            Assert.AreEqual("new\n", await File.ReadAllTextAsync(path));
            CollectionAssert.AreEqual(new[] { path }, Directory.GetFiles(directory.Path));
        }

        // A write that never finished (the app ended) or a failed replace's kept copy left a temp file beside the document
        // for good: one a week old goes with the next write, a newer one (a recovery copy to be found) stays (R05).
        [TestMethod]
        public async Task OldTempFilesGoNewOnesStay()
        {
            using var directory = new TestDirectory();
            var path = directory.File("document.md");
            await File.WriteAllTextAsync(path, "old\n");
            var stale = directory.File(".document.md.0123456789abcdef.tmp");
            var recent = directory.File(".document.md.fedcba9876543210.tmp");
            var other = directory.File(".another.md.0123456789abcdef.tmp");
            foreach (var f in new[] { stale, recent, other }) await File.WriteAllTextAsync(f, "left\n");
            File.SetLastWriteTimeUtc(stale, DateTime.UtcNow.AddDays(-8));
            File.SetLastWriteTimeUtc(other, DateTime.UtcNow.AddDays(-8));

            await SafeFile.WriteAllTextAtomicAsync(path, "new\n");

            Assert.IsFalse(File.Exists(stale), "this file's week-old temp file removed");
            Assert.IsTrue(File.Exists(recent), "a newer one kept");
            Assert.IsTrue(File.Exists(other), "another file's left alone");
            Assert.AreEqual("new\n", await File.ReadAllTextAsync(path));
        }

        // A temp whose file is not there may be the only copy of the last save (one cut off between the system's replace's
        // two renames: the file aside as "~RF", the new content in the temp): a week old or not, the cleanup leaves it.
        [TestMethod]
        public async Task AnOldTempWhoseFileIsNotThereStays()
        {
            using var directory = new TestDirectory();
            var path = directory.File("document.md");
            var only = directory.File(".document.md.0123456789abcdef.tmp");
            await File.WriteAllTextAsync(only, "the last save\n");
            File.SetLastWriteTimeUtc(only, DateTime.UtcNow.AddDays(-8));

            await SafeFile.WriteAllTextAtomicAsync(path, "new\n");

            Assert.IsTrue(File.Exists(only), "the temp of a file that was not there is not cleaned away");
            Assert.AreEqual("the last save\n", await File.ReadAllTextAsync(only));
            Assert.AreEqual("new\n", await File.ReadAllTextAsync(path));
        }

        // A save cut off between the system's replace's two renames (the power gone, the app ended): no file under the name,
        // the content before the save aside as "<name>~RF<hex>.TMP", the new content in the save's hidden temp. Each state
        // made by hand; the recovery puts the newest whole content back under the name and touches nothing else.
        private static async Task<(TestDirectory Directory, string Path, string Temp, string Aside, string Other)> CutOff(bool temp, bool aside)
        {
            var directory = new TestDirectory();
            var path = directory.File("notes.md");
            string tempPath = null, asidePath = null;
            if (aside)
            {
                asidePath = directory.File("notes.md~RF3a7c1.TMP");
                await File.WriteAllTextAsync(asidePath, "before the save\n");
                File.SetCreationTimeUtc(asidePath, DateTime.UtcNow.AddDays(-30));
                File.SetLastWriteTimeUtc(asidePath, DateTime.UtcNow.AddMinutes(-10));
            }
            if (temp)
            {
                tempPath = directory.File($".notes.md.{Guid.NewGuid():N}.tmp");
                await File.WriteAllTextAsync(tempPath, "the new content\n");
                try { File.SetAttributes(tempPath, FileAttributes.Hidden | FileAttributes.Temporary); } catch { }
            }
            // Another document's leftovers in the same folder: never touched.
            var other = directory.File("other.md~RF99.TMP");
            await File.WriteAllTextAsync(other, "another program's\n");
            return (directory, path, tempPath, asidePath, other);
        }

        private static string[] Names(TestDirectory directory) =>
            Directory.GetFiles(directory.Path).Select(Path.GetFileName).OrderBy(n => n, StringComparer.Ordinal).ToArray();

        [TestMethod]
        public async Task ACutOffSaveWithBothLeftoversComesBackWithTheNewContent()
        {
            var (directory, path, temp, aside, other) = await CutOff(temp: true, aside: true);
            using var _ = directory;

            Assert.IsTrue(SafeFile.HasUnfinishedSave(path));
            var recovered = SafeFile.RecoverUnfinishedSave(path);

            Assert.IsNotNull(recovered);
            Assert.IsTrue(recovered.FromTemp, "the temp, flushed before the replace began, is the newest whole content");
            Assert.AreEqual(temp, recovered.From);
            Assert.IsNull(recovered.KeptAside);
            Assert.AreEqual("the new content\n", await File.ReadAllTextAsync(path));
            if (OperatingSystem.IsWindows())
            {
                Assert.AreEqual(0, (int)(File.GetAttributes(path) & (FileAttributes.Hidden | FileAttributes.Temporary)), "not hidden or temporary");
                Assert.AreEqual(File.GetCreationTimeUtc(path).Date, DateTime.UtcNow.AddDays(-30).Date, "the file's own creation time, from the one aside");
            }
            CollectionAssert.AreEqual(new[] { "notes.md", "other.md~RF99.TMP" }, Names(directory), "the file aside goes as the replace would have taken it; another's stays");
            Assert.AreEqual("another program's\n", await File.ReadAllTextAsync(other));
            Assert.IsFalse(SafeFile.HasUnfinishedSave(path));
            Assert.IsNull(SafeFile.RecoverUnfinishedSave(path), "a second time: nothing to do");
        }

        [TestMethod]
        public async Task ACutOffSaveWithOnlyTheFileAsideComesBackWithTheContentBefore()
        {
            var (directory, path, _, aside, other) = await CutOff(temp: false, aside: true);
            using var _d = directory;

            var recovered = SafeFile.RecoverUnfinishedSave(path);

            Assert.IsNotNull(recovered);
            Assert.IsFalse(recovered.FromTemp);
            Assert.AreEqual(aside, recovered.From);
            Assert.AreEqual("before the save\n", await File.ReadAllTextAsync(path));
            CollectionAssert.AreEqual(new[] { "notes.md", "other.md~RF99.TMP" }, Names(directory));
        }

        [TestMethod]
        public async Task ACutOffSaveWithOnlyTheTempComesBackWithTheNewContent()
        {
            var (directory, path, temp, _, _) = await CutOff(temp: true, aside: false);
            using var _d = directory;

            var recovered = SafeFile.RecoverUnfinishedSave(path);

            Assert.IsNotNull(recovered);
            Assert.IsTrue(recovered.FromTemp);
            Assert.AreEqual("the new content\n", await File.ReadAllTextAsync(path));
            if (OperatingSystem.IsWindows())
                Assert.AreEqual(0, (int)(File.GetAttributes(path) & (FileAttributes.Hidden | FileAttributes.Temporary)), "not hidden or temporary");
            CollectionAssert.AreEqual(new[] { "notes.md", "other.md~RF99.TMP" }, Names(directory));
            Assert.IsFalse(File.Exists(temp));
        }

        // An empty temp beside a file aside that is not empty: which one is whole is not plain. The temp takes the name (the
        // newer), and the one aside is left for the caller to keep as a copy, not deleted.
        [TestMethod]
        public async Task AnEmptyTempBesideAFileAsideKeepsBoth()
        {
            var (directory, path, temp, aside, _) = await CutOff(temp: true, aside: true);
            using var _d = directory;
            File.SetAttributes(temp, FileAttributes.Normal);
            await File.WriteAllTextAsync(temp, "");

            var recovered = SafeFile.RecoverUnfinishedSave(path);

            Assert.IsNotNull(recovered);
            Assert.IsTrue(recovered.FromTemp);
            Assert.AreEqual(aside, recovered.KeptAside);
            Assert.AreEqual("", await File.ReadAllTextAsync(path));
            Assert.AreEqual("before the save\n", await File.ReadAllTextAsync(aside), "the content before the save is still there");
        }

        // The file is there: a "~RF" file of another program's save beside it (a word processor names its own so), old, and
        // a temp, are left as they are - a leftover never replaces a file.
        [TestMethod]
        public async Task AFileThatIsThereIsNeverReplacedByALeftover()
        {
            var (directory, path, temp, aside, other) = await CutOff(temp: true, aside: true);
            using var _d = directory;
            await File.WriteAllTextAsync(path, "the file\n");
            File.SetLastWriteTimeUtc(aside, DateTime.UtcNow.AddDays(-40));
            var before = Names(directory);

            Assert.IsFalse(SafeFile.HasUnfinishedSave(path));
            Assert.IsNull(SafeFile.RecoverUnfinishedSave(path));

            Assert.AreEqual("the file\n", await File.ReadAllTextAsync(path));
            CollectionAssert.AreEqual(before, Names(directory), "nothing beside it touched");
            Assert.AreEqual("before the save\n", await File.ReadAllTextAsync(aside));
        }

        // The temp a week old and more with its file not there: put back by the recovery, not cleaned away.
        [TestMethod]
        public async Task AWeekOldTempWhoseFileIsNotThereIsPutBack()
        {
            var (directory, path, temp, _, _) = await CutOff(temp: true, aside: false);
            using var _d = directory;
            File.SetLastWriteTimeUtc(temp, DateTime.UtcNow.AddDays(-9));

            var recovered = SafeFile.RecoverUnfinishedSave(path);

            Assert.IsNotNull(recovered);
            Assert.AreEqual("the new content\n", await File.ReadAllTextAsync(path));
        }

        // A name that only looks like a leftover's (another extension after .TMP, the copy fallback's ".before.tmp") is not one.
        [TestMethod]
        public async Task OnlyTheSavesOwnNamesCount()
        {
            using var directory = new TestDirectory();
            var path = directory.File("notes.md");
            await File.WriteAllTextAsync(directory.File("notes.md~RF12.TMPX"), "x");
            await File.WriteAllTextAsync(directory.File(".notes.md.0123abcd.before.tmp"), "x");
            await File.WriteAllTextAsync(directory.File("notes.md.bak~RF12.TMP"), "x");

            Assert.IsFalse(SafeFile.HasUnfinishedSave(path));
            Assert.IsNull(SafeFile.RecoverUnfinishedSave(path));
            Assert.IsFalse(File.Exists(path));
        }

        // The typography designer, version history and writing statistics wait for the write on the window's thread
        // (GetResult). A write completing later must not need that thread to go on: the window hung for good when it did
        // (the user's x280, 2026-11-05). Here a thread whose context runs nothing it is handed while it waits, as a
        // window's thread blocked in GetResult.
        [TestMethod]
        public void AWriteWaitedForOnABusyThreadEnds()
        {
            using var directory = new TestDirectory();
            var path = directory.File("preset.json");
            Exception failure = null;
            var worker = new Thread(() =>
            {
                SynchronizationContext.SetSynchronizationContext(new HeldContext());
                try { SafeFile.WriteAllTextAtomicAsync(path, new string('x', 4 << 20)).GetAwaiter().GetResult(); }
                catch (Exception ex) { failure = ex; }
            }) { IsBackground = true };
            worker.Start();
            Assert.IsTrue(worker.Join(TimeSpan.FromSeconds(20)), "the write waited for on a thread that is held never ended");
            Assert.IsNull(failure, failure?.ToString());
            Assert.AreEqual(4 << 20, new FileInfo(path).Length);
        }

        // A context that keeps what it is handed and never runs it (its thread is busy waiting).
        private sealed class HeldContext : SynchronizationContext
        {
            public override void Post(SendOrPostCallback d, object state) { }
            public override void Send(SendOrPostCallback d, object state) { }
        }

        // A file on the desktop, saved, had its icon somewhere else on the desktop (the user, 2026-12-05): the temp file
        // renamed over it made Explorer see the file deleted and a new one take its name, and the new one got the first free
        // place. Moved aside by name instead (the system's replace), the file is never deleted under its own name, and its
        // icon stays where it was (E2E DESK01). Its attributes, alternate streams (where a download came from) and creation
        // time are the file's own still; nothing is left beside it.
        [TestMethod]
        public async Task ASaveNeverDeletesTheFileUnderItsOwnName()
        {
            if (!OperatingSystem.IsWindows())
                Assert.Inconclusive("The replace that keeps the file's place is Windows'.");

            using var directory = new TestDirectory();
            var path = directory.File("desktop.md");
            await File.WriteAllTextAsync(path, "old\n");
            var created = DateTime.UtcNow.AddDays(-30);
            File.SetCreationTimeUtc(path, created);
            File.SetAttributes(path, FileAttributes.Archive);
            await File.WriteAllTextAsync(path + ":Zone.Identifier", "[ZoneTransfer]\r\nZoneId=3\r\n");
            var events = new List<string>();
            using (var watcher = new FileSystemWatcher(directory.Path) { NotifyFilter = NotifyFilters.FileName, EnableRaisingEvents = true })
            {
                watcher.Deleted += (_, e) => { lock (events) events.Add("deleted " + e.Name); };
                watcher.Renamed += (_, e) => { lock (events) events.Add("renamed " + e.OldName + " > " + e.Name); };

                await SafeFile.WriteAllTextAtomicAsync(path, "new\n");
                await Task.Delay(500);
            }

            lock (events)
                Assert.IsFalse(events.Contains("deleted desktop.md"), "the file was deleted under its own name: " + string.Join("; ", events));
            Assert.AreEqual("new\n", await File.ReadAllTextAsync(path));
            CollectionAssert.AreEqual(new[] { path }, Directory.GetFiles(directory.Path), "nothing left beside it");
            Assert.AreEqual(FileAttributes.Archive, File.GetAttributes(path));
            Assert.AreEqual(created, File.GetCreationTimeUtc(path), "its creation time");
            Assert.IsTrue((await File.ReadAllTextAsync(path + ":Zone.Identifier")).Contains("ZoneId=3"), "its alternate stream");
        }

        // A new file (nothing to replace) and a file saved twice in a row: written whole, nothing left beside them.
        [TestMethod]
        public async Task ANewFileAndASecondSaveLeaveNothingBeside()
        {
            using var directory = new TestDirectory();
            var path = directory.File("new.md");

            await SafeFile.WriteAllTextAtomicAsync(path, "one\n");
            await SafeFile.WriteAllTextAtomicAsync(path, "two\n");
            await SafeFile.WriteAllTextAtomicAsync(path, "three\n");

            Assert.AreEqual("three\n", await File.ReadAllTextAsync(path));
            CollectionAssert.AreEqual(new[] { path }, Directory.GetFiles(directory.Path));
        }

        [TestMethod]
        public async Task FailedTemporaryWriteLeavesTheOriginalUntouched()
        {
            using var directory = new TestDirectory();
            var path = directory.File(new string('x', 245) + ".md");
            await File.WriteAllTextAsync(path, "original\n");

            await AssertAtomicWriteFailure(() => SafeFile.WriteAllTextAtomicAsync(path, "replacement\n"));

            Assert.AreEqual("original\n", await File.ReadAllTextAsync(path));
        }

        [TestMethod]
        public async Task LockedWindowsTargetFailsWithoutTruncatingTheOriginal()
        {
            if (!OperatingSystem.IsWindows())
                Assert.Inconclusive("Windows sharing locks are required for this assertion.");

            using var directory = new TestDirectory();
            var path = directory.File("locked.md");
            await File.WriteAllTextAsync(path, "original\n");

            using (new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                await AssertAtomicWriteFailure(() => SafeFile.WriteAllTextAtomicAsync(path, "replacement\n"));

            Assert.AreEqual("original\n", await File.ReadAllTextAsync(path));
            var recovery = Directory.GetFiles(directory.Path, ".locked.md.*.tmp");
            Assert.IsTrue(recovery.Length > 0, "the completed recovery copy was not retained");
            Assert.AreEqual("replacement\n", await File.ReadAllTextAsync(recovery[0]));
        }

        // A save whose replace keeps failing (the file read-only, held by another program, a sync client's lock) while
        // the folder is writable: each failure kept its finished temp as the recovery copy, and the automatic save tried
        // every five seconds - a new full-size hidden file each time, about 12 a minute (the audit of 2026-12-23, P1).
        // Only the newest is kept: each holds the document as it was saved, the newer ones all it had and more.
        [TestMethod]
        public async Task RepeatedFailedReplacesKeepOneRecoveryCopy()
        {
            using var directory = new TestDirectory();
            var path = directory.File("document.md");
            // A name the replace cannot take on any system: a folder is there. (On Windows a locked file does the same:
            // LockedWindowsTargetKeepsOneRecoveryCopy.)
            Directory.CreateDirectory(path);
            File.WriteAllText(Path.Combine(path, "inside.txt"), "x");

            for (var i = 1; i <= 3; i++)
            {
                await AssertAtomicWriteFailure(() => SafeFile.WriteAllTextAtomicAsync(path, $"save {i}\n"));
                // The automatic save's next try comes seconds later.
                foreach (var temp in Directory.GetFiles(directory.Path, ".document.md.*.tmp"))
                    File.SetLastWriteTimeUtc(temp, DateTime.UtcNow.AddSeconds(-10));
            }

            var kept = Directory.GetFiles(directory.Path, ".document.md.*.tmp");
            Assert.AreEqual(1, kept.Length, "one recovery copy, not one per failed save");
            Assert.AreEqual("save 3\n", await File.ReadAllTextAsync(kept[0]), "the newest kept");
            Assert.AreEqual("x", File.ReadAllText(Path.Combine(path, "inside.txt")), "what had the name left as it was");
        }

        // The same with the file there and held open without sharing (Windows): the original whole, one recovery copy.
        [TestMethod]
        public async Task LockedWindowsTargetKeepsOneRecoveryCopy()
        {
            if (!OperatingSystem.IsWindows())
                Assert.Inconclusive("Windows sharing locks are required for this assertion.");

            using var directory = new TestDirectory();
            var path = directory.File("locked.md");
            await File.WriteAllTextAsync(path, "original\n");

            using (new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                for (var i = 1; i <= 3; i++)
                {
                    await AssertAtomicWriteFailure(() => SafeFile.WriteAllTextAtomicAsync(path, $"save {i}\n"));
                    foreach (var temp in Directory.GetFiles(directory.Path, ".locked.md.*.tmp"))
                        File.SetLastWriteTimeUtc(temp, DateTime.UtcNow.AddSeconds(-10));
                }

            Assert.AreEqual("original\n", await File.ReadAllTextAsync(path));
            var kept = Directory.GetFiles(directory.Path, ".locked.md.*.tmp");
            Assert.AreEqual(1, kept.Length, "one recovery copy, not one per failed save");
            Assert.AreEqual("save 3\n", await File.ReadAllTextAsync(kept[0]));
        }

        // A save of the same file going on in another window at the same moment has its temp beside the file too, written
        // just now: not taken for an older recovery copy.
        [TestMethod]
        public async Task AFailedReplaceLeavesAnotherSavesFreshTempAlone()
        {
            using var directory = new TestDirectory();
            var path = directory.File("document.md");
            Directory.CreateDirectory(path);
            var fresh = directory.File(".document.md.0123456789abcdef.tmp");
            await File.WriteAllTextAsync(fresh, "another save, under way\n");

            await AssertAtomicWriteFailure(() => SafeFile.WriteAllTextAtomicAsync(path, "mine\n"));

            Assert.IsTrue(File.Exists(fresh), "a temp written in the last seconds is not an old recovery copy");
            Assert.AreEqual(2, Directory.GetFiles(directory.Path, ".document.md.*.tmp").Length);
        }

        [TestMethod]
        public async Task BackupCanBeReadOverwrittenAndDeleted()
        {
            using var directory = new TestDirectory();
            var backup = new AutoBackup(directory.Path);
            const string document = @"C:\docs\guide.md";

            Assert.IsTrue(await backup.Backup(document, "first"));
            Assert.AreEqual("first", await backup.GetBackup(document));
            Assert.IsTrue(await backup.Backup(document, "second"));
            Assert.AreEqual("second", await backup.GetBackup(document));

            backup.DeleteBackup(document);
            Assert.IsNull(await backup.GetBackup(document));
        }

        [TestMethod]
        public async Task AGoneFilesBackupComesBackAsAnUntitledDocument()
        {
            using var directory = new TestDirectory();
            var backup = new AutoBackup(directory.Path);
            const string document = @"C:\docs\gone.md";
            Assert.IsTrue(await backup.Backup(document, "unsaved words"));

            Assert.IsTrue(backup.AdoptAsUntitled(document));
            Assert.IsNull(await backup.GetBackup(document), "the file's own backup is moved, not copied");
            var untitled = backup.UntitledBackups();
            Assert.AreEqual(1, untitled.Count);
            Assert.AreEqual("unsaved words", await File.ReadAllTextAsync(untitled[0].file));
            Assert.IsFalse(backup.AdoptAsUntitled(document), "nothing left to take over");
        }

        [TestMethod]
        public void BackupFileNameRemainsCompatibleWithStableBuild()
        {
            using var directory = new TestDirectory();
            var backup = new AutoBackup(directory.Path);

            Assert.AreEqual(
                "2nfnd9_guide.md",
                Path.GetFileName(backup.GetBackupFilePath("guide.md")));
            Assert.AreEqual(
                "untitled_0123456789abcdef0123456789abcdef.md",
                Path.GetFileName(backup.GetBackupFilePath(null, "0123456789abcdef0123456789abcdef")));
        }

        private static async Task AssertAtomicWriteFailure(Func<Task> action)
        {
            Exception failure = null;
            try
            {
                await action();
            }
            catch (Exception ex)
            {
                failure = ex;
            }

            Assert.IsTrue(failure is IOException || failure is UnauthorizedAccessException,
                $"expected an I/O failure, got {failure?.GetType().FullName ?? "no exception"}");
        }
    }
}
