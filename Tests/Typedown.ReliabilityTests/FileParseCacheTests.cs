using Microsoft.VisualStudio.TestTools.UnitTesting;
using Typedown.Core.Utilities;

namespace Typedown.ReliabilityTests
{
    /// <summary>
    /// The audit of 2026-12-23, P24: the custom themes were read and parsed again on every look-up. Each file is read once
    /// and again only when its time or size changed; a file added is read, one removed forgotten, a broken one tried again.
    /// </summary>
    [TestClass]
    public class FileParseCacheTests
    {
        private string folder;

        [TestInitialize]
        public void Make() => folder = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "fpc-" + Guid.NewGuid().ToString("N"))).FullName;

        [TestCleanup]
        public void Remove() { try { Directory.Delete(folder, true); } catch { } }

        private string Put(string name, string text, DateTime? written = null)
        {
            var path = Path.Combine(folder, name);
            File.WriteAllText(path, text);
            File.SetLastWriteTimeUtc(path, written ?? new DateTime(2026, 12, 23, 10, 0, 0, DateTimeKind.Utc));
            return path;
        }

        [TestMethod]
        public void EachFileIsReadOnceUntilItChanges()
        {
            var parsed = 0;
            var cache = new FileParseCache<string>((path, text) => { parsed++; return Path.GetFileName(path) + "=" + text; });
            Put("a.css", "one");
            Put("b.css", "two");
            Put("note.txt", "not a theme");
            for (var i = 0; i < 30; i++)
                CollectionAssert.AreEqual(new[] { "a.css=one", "b.css=two" }, cache.Collect(folder, "*.css").Select(x => x.Value).ToList());
            Assert.AreEqual(2, cache.Reads, "thirty look-ups read each file once");
            Assert.AreEqual(2, parsed);
            Assert.AreEqual("one", cache.Collect(folder, "*.css")[0].Text, "the text read is kept with it");

            // Changed: its time, or its size at the same time.
            Put("a.css", "uno", new DateTime(2026, 12, 23, 11, 0, 0, DateTimeKind.Utc));
            Put("b.css", "twos");
            CollectionAssert.AreEqual(new[] { "a.css=uno", "b.css=twos" }, cache.Collect(folder, "*.css").Select(x => x.Value).ToList());
            Assert.AreEqual(4, cache.Reads);

            // Added and removed.
            Put("c.css", "three");
            File.Delete(Path.Combine(folder, "a.css"));
            CollectionAssert.AreEqual(new[] { "b.css=twos", "c.css=three" }, cache.Collect(folder, "*.css").Select(x => x.Value).ToList());
            Assert.AreEqual(5, cache.Reads);

            // Forgotten: all read again.
            cache.Clear();
            cache.Collect(folder, "*.css");
            Assert.AreEqual(7, cache.Reads);
        }

        [TestMethod]
        public void ABrokenFileIsLeftOutAndTriedAgain()
        {
            var failures = new List<string>();
            var cache = new FileParseCache<string>((path, text) => text == "bad" ? throw new FormatException("bad") : text) { Failed = (p, e) => failures.Add(Path.GetFileName(p)) };
            Put("a.css", "bad");
            Put("b.css", "good");
            CollectionAssert.AreEqual(new[] { "good" }, cache.Collect(folder, "*.css").Select(x => x.Value).ToList());
            cache.Collect(folder, "*.css");
            CollectionAssert.AreEqual(new[] { "a.css", "a.css" }, failures, "tried again on the next look-up (it may be being written)");
            Assert.AreEqual(0, cache.Collect(Path.Combine(folder, "none"), "*.css").Count, "a folder that is not there has none");
        }

        [TestMethod]
        public void ReadsAreCounted()
        {
            var cache = new FileParseCache<string>((p, t) => t, "test.fileParseCache");
            var before = WorkCount.Get("test.fileParseCache");
            Put("a.css", "x");
            cache.Collect(folder, "*.css");
            cache.Collect(folder, "*.css");
            Assert.AreEqual(before + 1, WorkCount.Get("test.fileParseCache"));
        }
    }
}
