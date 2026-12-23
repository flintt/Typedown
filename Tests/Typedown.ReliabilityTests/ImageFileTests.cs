using System.IO;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Typedown.Core.Utilities;

namespace Typedown.ReliabilityTests
{
    /// <summary>Audit 2026-12-23 M4: picture commands act only on files that are pictures by name and by content.</summary>
    [TestClass]
    public class ImageFileTests
    {
        private string folder;

        [TestInitialize]
        public void Setup()
        {
            folder = Path.Combine(Path.GetTempPath(), "imagefile-" + System.Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
        }

        [TestCleanup]
        public void Cleanup()
        {
            try { Directory.Delete(folder, true); } catch { }
        }

        private string Write(string name, byte[] bytes)
        {
            var path = Path.Combine(folder, name);
            File.WriteAllBytes(path, bytes);
            return path;
        }

        private static byte[] Hex(string hex) => System.Convert.FromHexString(hex);

        private static readonly byte[] Png = Hex("89504E470D0A1A0A0000000D49484452");
        private static readonly byte[] Jpeg = Hex("FFD8FFE1001845786966");
        private static readonly byte[] Gif = Encoding.ASCII.GetBytes("GIF89a\x01\0\x01\0");
        private static readonly byte[] Webp = Encoding.ASCII.GetBytes("RIFF\0\0\0\0WEBPVP8 ");
        private static readonly byte[] Bmp = Hex("424D3600000000000000");
        private static readonly byte[] Ico = Hex("00000100010010100000");
        private static readonly byte[] TiffLe = Hex("49492A0008000000");
        private static readonly byte[] TiffBe = Hex("4D4D002A00000008");
        private static readonly byte[] Avif = Hex("0000001C66747970617669660000000061766966");
        private static readonly byte[] Heic = Hex("00000018667479706865696300000000");
        private static readonly byte[] Key = Encoding.ASCII.GetBytes("-----BEGIN OPENSSH PRIVATE KEY-----\nb3BlbnNzaC1rZXktdjEAAAAA\n");

        [TestMethod]
        public void EachKindOfPictureUnderItsOwnName()
        {
            Assert.AreEqual(ImageFile.Verdict.Image, ImageFile.Check(Write("a.png", Png)));
            Assert.AreEqual(ImageFile.Verdict.Image, ImageFile.Check(Write("a.JPG", Jpeg)));
            Assert.AreEqual(ImageFile.Verdict.Image, ImageFile.Check(Write("a.jfif", Jpeg)));
            Assert.AreEqual(ImageFile.Verdict.Image, ImageFile.Check(Write("a.gif", Gif)));
            Assert.AreEqual(ImageFile.Verdict.Image, ImageFile.Check(Write("a.webp", Webp)));
            Assert.AreEqual(ImageFile.Verdict.Image, ImageFile.Check(Write("a.bmp", Bmp)));
            Assert.AreEqual(ImageFile.Verdict.Image, ImageFile.Check(Write("a.ico", Ico)));
            Assert.AreEqual(ImageFile.Verdict.Image, ImageFile.Check(Write("a.tif", TiffLe)));
            Assert.AreEqual(ImageFile.Verdict.Image, ImageFile.Check(Write("b.tiff", TiffBe)));
            Assert.AreEqual(ImageFile.Verdict.Image, ImageFile.Check(Write("a.avif", Avif)));
            Assert.AreEqual(ImageFile.Verdict.Image, ImageFile.Check(Write("a.heic", Heic)));
        }

        [DataTestMethod]
        [DataRow("<svg xmlns=\"http://www.w3.org/2000/svg\"/>")]
        [DataRow("\uFEFF<?xml version=\"1.0\"?>\n<svg/>")]
        [DataRow("<!DOCTYPE svg PUBLIC \"-//W3C//DTD SVG 1.1//EN\" \"x\">\n<svg/>")]
        [DataRow("<!-- made by hand -->\n<svg/>")]
        public void SvgIsText(string text) =>
            Assert.AreEqual(ImageFile.Verdict.Image, ImageFile.Check(Write("a.svg", Encoding.UTF8.GetBytes(text))));

        [TestMethod]
        public void ANonPictureIsRefusedWhateverItIsCalled()
        {
            // The audit's case: a key file named in a document, as it is or renamed.
            Assert.AreEqual(ImageFile.Verdict.NotImage, ImageFile.Check(Write("id_rsa", Key)));
            Assert.AreEqual(ImageFile.Verdict.NotImage, ImageFile.Check(Write("credentials", Encoding.ASCII.GetBytes("[default]\naws_access_key_id=AKIA\n"))));
            Assert.AreEqual(ImageFile.Verdict.NotImage, ImageFile.Check(Write("id_rsa.png", Key)));
            Assert.AreEqual(ImageFile.Verdict.NotImage, ImageFile.Check(Write("notes.svg", Encoding.UTF8.GetBytes("<html><body>no picture</body></html>"))));
            Assert.AreEqual(ImageFile.Verdict.NotImage, ImageFile.Check(Write("empty.png", new byte[0])));
            // A picture's content under a name that is no picture's is not taken either.
            Assert.AreEqual(ImageFile.Verdict.NotImage, ImageFile.Check(Write("a.txt", Png)));
            Assert.AreEqual(ImageFile.Verdict.NotImage, ImageFile.Check(Write("a", Png)));
        }

        [TestMethod]
        public void AShortSignatureCountsOnlyUnderItsOwnName()
        {
            // A text that happens to start "BM" or "GIF" is no picture by being called .png.
            Assert.AreEqual(ImageFile.Verdict.NotImage, ImageFile.Check(Write("bm.png", Encoding.ASCII.GetBytes("BM is my initials\n"))));
            Assert.AreEqual(ImageFile.Verdict.NotImage, ImageFile.Check(Write("gif.png", Encoding.ASCII.GetBytes("GIFT list\n"))));
            Assert.AreEqual(ImageFile.Verdict.NotImage, ImageFile.Check(Write("svg.png", Encoding.UTF8.GetBytes("<svg/>"))));
            // A JPEG or GIF saved as .png (as browsers often do) still is one.
            Assert.AreEqual(ImageFile.Verdict.Image, ImageFile.Check(Write("photo.png", Jpeg)));
            Assert.AreEqual(ImageFile.Verdict.Image, ImageFile.Check(Write("anim.png", Gif)));
        }

        [TestMethod]
        public void MissingFoldersAndWildcards()
        {
            Assert.AreEqual(ImageFile.Verdict.Missing, ImageFile.Check(Path.Combine(folder, "none.png")));
            Directory.CreateDirectory(Path.Combine(folder, "dir.png"));
            Assert.AreEqual(ImageFile.Verdict.Missing, ImageFile.Check(Path.Combine(folder, "dir.png")));
            Write("a.png", Png);
            Assert.AreEqual(ImageFile.Verdict.Missing, ImageFile.Check(Path.Combine(folder, "*.png")));
            Assert.AreEqual(ImageFile.Verdict.Missing, ImageFile.Check(Path.Combine(folder, "?.png")));
            Assert.AreEqual(ImageFile.Verdict.Missing, ImageFile.Check(""));
            Assert.AreEqual(ImageFile.Verdict.Missing, ImageFile.Check(null));
        }

        [TestMethod]
        public void FilesOutsideTheDocumentsFolder()
        {
            var doc = Path.Combine(folder, "notes", "n.md");
            var inside = Path.Combine(folder, "notes", "images", "a.png");
            var beside = Path.Combine(folder, "notes-old", "b.png");
            var above = Path.Combine(folder, "c.png");
            CollectionAssert.AreEqual(new[] { beside, above }, ImageFile.OutsideFolderOf(new[] { inside, beside, above }, doc));
            CollectionAssert.AreEqual(new[] { inside, above }, ImageFile.OutsideFolderOf(new[] { inside, above }, null),
                "a document never saved has no folder: every file is outside it");
            Assert.IsTrue(ImageFile.IsInside(Path.Combine(folder, "notes", "..", "notes", "x.png"), Path.Combine(folder, "notes")));
            Assert.IsFalse(ImageFile.IsInside(Path.Combine(folder, "notes", "..", "x.png"), Path.Combine(folder, "notes")));
        }
    }
}
