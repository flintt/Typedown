using Microsoft.VisualStudio.TestTools.UnitTesting;
using Typedown.Core.Utilities;

namespace Typedown.ReliabilityTests
{
    /// <summary>
    /// The audit of 2026-12-23, P8: the folder tree's watcher events were each handled alone on the window's thread, each
    /// with a look at the disk. They are gathered for a moment and looked at together off that thread; what each name is
    /// now decides what its row does.
    /// </summary>
    [TestClass]
    public class FolderChangeBatchTests
    {
        [TestMethod]
        public async Task NamesReportedTogetherAreHandedOnOnceOffTheCallersThread()
        {
            var flushes = new List<(int Count, int Thread)>();
            var done = new TaskCompletionSource();
            var batch = new FolderChangeBatch(TimeSpan.FromMilliseconds(100), names =>
            {
                lock (flushes) flushes.Add((names.Count, Environment.CurrentManagedThreadId));
                done.TrySetResult();
            });
            var caller = Environment.CurrentManagedThreadId;
            for (var i = 0; i < 1500; i++) batch.Add($"n{i:0000}.md");
            batch.Add("n0001.md");
            batch.Add(null);
            await done.Task.WaitAsync(TimeSpan.FromSeconds(5));
            await Task.Delay(300);
            Assert.AreEqual(1, flushes.Count, "1500 events, one look");
            Assert.AreEqual(1500, flushes[0].Count, "each name once");

            // Later names, a batch of their own; none after Stop.
            batch.Add("later.md");
            await Task.Delay(400);
            Assert.AreEqual(2, flushes.Count);
            batch.Stop();
            batch.Add("after.md");
            await Task.Delay(400);
            Assert.AreEqual(2, flushes.Count);
        }

        [TestMethod]
        public void WhatANameIsNowDecidesItsRow()
        {
            var rows = new HashSet<string> { "kept.md", "deleted.md", "hidden-now.md", "old-name.md" };
            static bool Wanted(FileAttributes a, string name) => !a.HasFlag(FileAttributes.Hidden) && (a.HasFlag(FileAttributes.Directory) || name.EndsWith(".md"));
            var changes = FolderChangeBatch.Decide(new (string, FileAttributes?)[]
            {
                ("new.md", FileAttributes.Archive),            // made: a row
                ("new folder", FileAttributes.Directory),      // a folder made: a row, as a folder
                ("kept.md", FileAttributes.Archive),           // changed, still wanted: as it is
                ("deleted.md", null),                          // gone: out
                ("hidden-now.md", FileAttributes.Hidden),      // hidden: out
                ("old-name.md", null),                         // renamed: out under the old name
                ("new-name.md", FileAttributes.Archive),       //          and in under the new
                ("made-and-gone.md", null),                    // made and deleted within the moment: nothing
                ("picture.png", FileAttributes.Archive),       // not a file the tree shows: nothing
            }, rows.Contains, Wanted);
            CollectionAssert.AreEqual(new[]
            {
                new FolderChange("new.md", true, false),
                new FolderChange("new folder", true, true),
                new FolderChange("deleted.md", false, false),
                new FolderChange("hidden-now.md", false, false),
                new FolderChange("old-name.md", false, false),
                new FolderChange("new-name.md", true, false),
            }, changes);
        }

        [TestMethod]
        public void AttributesOfANameNotThereAreNone()
        {
            var folder = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "fcb-" + Guid.NewGuid().ToString("N"))).FullName;
            try
            {
                File.WriteAllText(Path.Combine(folder, "a.md"), "x");
                Directory.CreateDirectory(Path.Combine(folder, "sub"));
                Assert.IsNotNull(FolderChangeBatch.AttributesOf(folder, "a.md"));
                Assert.IsTrue(FolderChangeBatch.AttributesOf(folder, "sub")!.Value.HasFlag(FileAttributes.Directory));
                Assert.IsNull(FolderChangeBatch.AttributesOf(folder, "gone.md"));
            }
            finally { Directory.Delete(folder, true); }
        }
    }
}
