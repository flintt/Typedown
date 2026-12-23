using Microsoft.VisualStudio.TestTools.UnitTesting;
using Typedown.Core.Utilities;

namespace Typedown.ReliabilityTests
{
    [TestClass]
    public class LocalImageResourceTests
    {
        private const string Endpoint = "https://editor.invalid/__local_image";
        private static string Address(string source) => Endpoint + "?src=" + Uri.EscapeDataString(source);

        [TestMethod]
        public async Task LocalReadsPreserveBytesRejectOversizeAndHonorCancellation()
        {
            var path = Path.GetTempFileName();
            try
            {
                var bytes = new byte[] { 1, 2, 3, 4 };
                await File.WriteAllBytesAsync(path, bytes);
                CollectionAssert.AreEqual(bytes, await LocalImageResource.ReadAsync(path, default));
                using (var file = new FileStream(path, FileMode.Open, FileAccess.Write)) file.SetLength(LocalImageResource.MaxBytes + 1L);
                Assert.IsNull(await LocalImageResource.ReadAsync(path, default));
                using var canceled = new CancellationTokenSource();
                canceled.Cancel();
                await Assert.ThrowsExceptionAsync<TaskCanceledException>(() => LocalImageResource.ReadAsync(path, canceled.Token));
            }
            finally { File.Delete(path); }
        }

        // A picture read into one array of its size (the audit's P16, 2026-12-23): through a growing MemoryStream and
        // ToArray an 8 MB picture allocated about three times its size.
        [TestMethod]
        public async Task LocalReadsAllocateAboutTheFileOnce()
        {
            var path = Path.GetTempFileName();
            try
            {
                var bytes = new byte[8 * 1024 * 1024 + 123];
                new Random(1223).NextBytes(bytes);
                await File.WriteAllBytesAsync(path, bytes);
                CollectionAssert.AreEqual(bytes, await LocalImageResource.ReadAsync(path, default));
                await File.WriteAllBytesAsync(path, Array.Empty<byte>());
                Assert.AreEqual(0, (await LocalImageResource.ReadAsync(path, default)).Length);
                await File.WriteAllBytesAsync(path, bytes);
                var before = GC.GetTotalAllocatedBytes(true);
                var read = await LocalImageResource.ReadAsync(path, default);
                var allocated = GC.GetTotalAllocatedBytes(true) - before;
                Assert.AreEqual(bytes.Length, read.Length);
                Assert.IsTrue(allocated < bytes.Length * 1.5, $"allocated {allocated} bytes to read {bytes.Length}");
            }
            finally { File.Delete(path); }
        }

        [DataTestMethod]
        [DataRow(@"C:\notes\a + b#1.png", "image/png")]
        [DataRow(@"D:\图\流程 图.svg", "image/svg+xml")]
        [DataRow(@"\\server\share\a.jpg", "image/jpeg")]
        [DataRow(@"C:\notes\%23.png", "image/png")]
        [DataRow(@"C:\notes\sub\..\a.webp", "image/webp")]
        [DataRow("file:///C:/notes/a%20b.png", "image/png")]
        public void AcceptsAbsoluteImageReferencesWithoutDoubleDecoding(string source, string mime)
        {
            // Windows paths (C:\..., \\server\share): read as Windows reads them only there (the gates run on Linux).
            if (!OperatingSystem.IsWindows())
                Assert.Inconclusive("Windows paths are resolved on Windows only.");
            Assert.IsTrue(LocalImageResource.TryResolve(Address(source), Endpoint, "GET", true, @"\\server\docs\note.md", out var path, out var contentType));
            Assert.AreEqual(mime, contentType);
            if (source.Contains("%23")) StringAssert.Contains(path, "%23.png");
            if (source.StartsWith("file:")) StringAssert.Contains(path, "a b.png");
        }

        [DataTestMethod]
        [DataRow(@"C:\notes\secret.txt")]
        [DataRow(@"C:\notes\page.html")]
        [DataRow(@"C:\notes\a.png:secret.png")]
        [DataRow(@"\\?\C:\notes\a.png")]
        [DataRow(@"\\.\C:\notes\a.png")]
        [DataRow(@"\??\C:\notes\a.png")]
        [DataRow(@"C:a.png")]
        [DataRow("../a.png")]
        [DataRow("https://evil.example/a.png")]
        [DataRow("data:image/png;base64,AA==")]
        public void RefusesNonImagesDevicesStreamsAndRelativePaths(string source) =>
            Assert.IsFalse(LocalImageResource.TryResolve(Address(source), Endpoint, "GET", true, null, out _, out _));

        [TestMethod]
        public void AnImageCannotBeReadAsTextOrExecuted()
        {
            var url = Address(@"C:\notes\a.svg");
            Assert.IsFalse(LocalImageResource.TryResolve(url, Endpoint, "GET", false, null, out _, out _), "fetch, script and frame contexts");
            Assert.IsFalse(LocalImageResource.TryResolve(url, Endpoint, "POST", true, null, out _, out _));
            Assert.IsFalse(LocalImageResource.TryResolve(url.Replace("editor.invalid/", "editor.invalid.evil/"), Endpoint, "GET", true, null, out _, out _));
            Assert.IsFalse(LocalImageResource.TryResolve(url.Replace("/__local_image?", "/__local_image/other?"), Endpoint, "GET", true, null, out _, out _));
            Assert.IsFalse(LocalImageResource.TryResolve(url + "&src=other.png", Endpoint, "GET", true, null, out _, out _));
            Assert.IsFalse(LocalImageResource.TryResolve(Endpoint, Endpoint, "GET", true, null, out _, out _));
        }

        [DataTestMethod]
        [DataRow(@"\\attacker\s\a.png", @"C:\notes\note.md")]
        [DataRow(@"\\attacker\s\a.png", null)]
        [DataRow(@"\\attacker\s\a.png", @"\\nas\docs\note.md")]
        [DataRow(@"\\attacker@SSL@443\s\a.png", @"\\attacker\docs\note.md")]
        [DataRow("//attacker/s/a.png", @"C:\notes\note.md")]
        [DataRow("file://attacker/s/a.png", @"C:\notes\note.md")]
        public void RefusesPicturesOnAnotherComputer(string source, string document)
        {
            // Opening \\host\share\x signs in to host with the user's credentials: a picture a document names may be on
            // the computer the document is on, no other (audit 2026-12-23 H1).
            if (!OperatingSystem.IsWindows())
                Assert.Inconclusive("Windows paths are resolved on Windows only.");
            Assert.IsFalse(LocalImageResource.TryResolve(Address(source), Endpoint, "GET", true, document, out _, out _));
        }

        [DataTestMethod]
        [DataRow(@"\\nas\docs\images\a.png", @"\\NAS\docs\note.md")]
        [DataRow(@"\\nas\pictures\a.png", @"\\nas\docs\note.md")]
        [DataRow("file://nas/docs/a.png", @"\\nas\docs\note.md")]
        [DataRow(@"C:\notes\a.png", @"\\nas\docs\note.md")]
        public void ReadsPicturesOnTheDocumentsOwnComputer(string source, string document)
        {
            if (!OperatingSystem.IsWindows())
                Assert.Inconclusive("Windows paths are resolved on Windows only.");
            Assert.IsTrue(LocalImageResource.TryResolve(Address(source), Endpoint, "GET", true, document, out _, out _));
        }
    }
}
