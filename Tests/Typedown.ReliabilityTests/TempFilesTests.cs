using Microsoft.VisualStudio.TestTools.UnitTesting;
using Typedown.Core.Utilities;

namespace Typedown.ReliabilityTests
{
    /// <summary>
    /// The audit of 2026-12-23, L13: the print preview's and the PDF export's pages (the whole document) and upload scripts
    /// left by a crash stayed for good. At start what is older than a day goes: all of our own temp folder, and in %TEMP%
    /// only what is named as ours; nothing newer, nothing else.
    /// </summary>
    [TestClass]
    public class TempFilesTests
    {
        private string root;

        [TestInitialize]
        public void Make() => root = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "td-tempfiles-" + Guid.NewGuid().ToString("N"))).FullName;

        [TestCleanup]
        public void Remove() { try { Directory.Delete(root, true); } catch { } }

        private static string Touch(string path, DateTime writtenUtc)
        {
            File.WriteAllText(path, "# the whole document");
            File.SetLastWriteTimeUtc(path, writtenUtc);
            return path;
        }

        [TestMethod]
        public void LeftOverPagesAndScriptsOlderThanADayAreDeletedNothingElse()
        {
            var now = new DateTime(2026, 12, 23, 12, 0, 0, DateTimeKind.Utc);
            var old = now.AddDays(-2);
            var own = Directory.CreateDirectory(Path.Combine(root, "data", "temp")).FullName;
            var temp = Directory.CreateDirectory(Path.Combine(root, "TEMP")).FullName;
            var oldPage = Touch(Path.Combine(own, Guid.NewGuid() + ".html"), old);
            var newPage = Touch(Path.Combine(own, Guid.NewGuid() + ".html"), now.AddMinutes(-5));
            var oldScript = Touch(Path.Combine(temp, $"upload-script-{Guid.NewGuid():N}.ps1"), old);
            var newScript = Touch(Path.Combine(temp, $"upload-script-{Guid.NewGuid():N}.ps1"), now.AddHours(-1));
            var notOurs = Touch(Path.Combine(temp, "upload-script-mine.ps1"), old);
            var someoneElses = Touch(Path.Combine(temp, Guid.NewGuid() + ".html"), old);
            var picture = Directory.CreateDirectory(Path.Combine(temp, "image-upload-" + Guid.NewGuid().ToString("N")));
            Touch(Path.Combine(picture.FullName, "image.png"), old);
            Directory.SetLastWriteTimeUtc(picture.FullName, old);

            Assert.AreEqual(3, TempFiles.Sweep(own, temp, now, TempFiles.MaxAge));

            Assert.IsFalse(File.Exists(oldPage));
            Assert.IsFalse(File.Exists(oldScript));
            Assert.IsFalse(Directory.Exists(picture.FullName));
            Assert.IsTrue(File.Exists(newPage), "a print preview open now");
            Assert.IsTrue(File.Exists(newScript));
            Assert.IsTrue(File.Exists(notOurs), "not named as ours");
            Assert.IsTrue(File.Exists(someoneElses), "%TEMP% is not ours");
        }

        [TestMethod]
        public void MissingFoldersAreNothing() =>
            Assert.AreEqual(0, TempFiles.Sweep(Path.Combine(root, "none"), null, DateTime.UtcNow, TempFiles.MaxAge));
    }
}
