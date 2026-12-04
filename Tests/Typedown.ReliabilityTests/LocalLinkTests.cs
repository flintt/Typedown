using System;
using System.IO;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Typedown.Core.Utilities;

namespace Typedown.ReliabilityTests
{
    /// <summary>
    /// Where a link in a document leads on this computer (LocalLink, from flintt/Typedown#8): a relative destination is an
    /// address, decoded and its ?query / #fragment left out, unless a file is named as written; absolute paths and file:///
    /// addresses as they are; a link to a program or a script is one that asks first. The E2E cases LK02 and LK03 click them.
    /// </summary>
    [TestClass]
    public class LocalLinkTests
    {
        private string folder;

        [TestInitialize]
        public void Make()
        {
            folder = Path.Combine(Path.GetTempPath(), "locallink-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path.Combine(folder, "sub folder"));
        }

        [TestCleanup]
        public void Remove() => Directory.Delete(folder, true);

        private string Touch(string name)
        {
            var path = Path.Combine(folder, name);
            File.WriteAllText(path, "x");
            return path;
        }

        private void IsFile(string expected, string destination, string documentFolder = null)
        {
            var target = LocalLink.Resolve(destination, documentFolder ?? folder);
            Assert.AreEqual(LocalLink.Kind.File, target.Kind, destination);
            Assert.AreEqual(expected, target.Path, destination);
        }

        [TestMethod]
        public void APercentEncodedRelativeDestinationIsDecoded()
        {
            IsFile(Touch("my notes.md"), "my%20notes.md");
            IsFile(Touch("中文.pdf"), "%E4%B8%AD%E6%96%87.pdf");
            IsFile(Path.Combine(folder, "my notes.md"), "  my%20notes.md  ");
            IsFile(Path.Combine(folder, "my notes.md"), "./sub%20folder/../my%20notes.md");
        }

        [TestMethod]
        public void AQueryOrAFragmentIsLeftOutButAnEncodedHashIsPartOfTheName()
        {
            var notes = Touch("notes.md");
            IsFile(notes, "notes.md#part-two");
            IsFile(notes, "notes.md?view=1");
            IsFile(Touch("lk #1.md"), "lk%20%231.md");
        }

        [TestMethod]
        public void ALiteralPercentOrHashInAFileNameIsFoundAsWritten()
        {
            IsFile(Touch("100%.txt"), "100%.txt");
            IsFile(Touch("a%20b.txt"), "a%20b.txt");
            IsFile(Touch("c#.txt"), "c#.txt");
            // Both there: the decoded one first.
            var decoded = Touch("x y.txt");
            Touch("x%20y.txt");
            IsFile(decoded, "x%20y.txt");
        }

        [TestMethod]
        public void AbsolutePathsAndFileAddresses()
        {
            var file = Touch("a b #1.pdf");
            IsFile(file, file);
            IsFile(file, new Uri(file).AbsoluteUri, documentFolder: "");
            IsFile(file, new Uri(file).AbsoluteUri + "#page=2");
            var plain = Touch("plain.pdf");
            IsFile(plain, plain.Replace('\\', '/'), documentFolder: "");
        }

        [TestMethod]
        public void AFolderIsAFolder()
        {
            var target = LocalLink.Resolve("sub%20folder", folder);
            Assert.AreEqual(LocalLink.Kind.Folder, target.Kind);
            Assert.AreEqual(Path.Combine(folder, "sub folder"), target.Path);
        }

        [TestMethod]
        public void NothingThereIsMissingWithWhereItWasLookedFor()
        {
            var target = LocalLink.Resolve("gone%20away.md#x", folder);
            Assert.AreEqual(LocalLink.Kind.Missing, target.Kind);
            Assert.AreEqual(Path.Combine(folder, "gone away.md"), target.Path);
            Assert.AreEqual(LocalLink.Kind.Missing, LocalLink.Resolve(new Uri(Path.Combine(folder, "nope.pdf")).AbsoluteUri, folder).Kind);
        }

        [TestMethod]
        public void ARelativeDestinationWithoutADocumentFolderIsMissing()
        {
            Touch("notes.md");
            foreach (var none in new[] { null, "" })
            {
                var target = LocalLink.Resolve("my%20notes.md", none);
                Assert.AreEqual(LocalLink.Kind.Missing, target.Kind);
                Assert.AreEqual("my notes.md", target.Path);
            }
        }

        [TestMethod]
        public void WebAddressesAnchorsAndOtherSchemesAreNotLocal()
        {
            foreach (var link in new[] { "https://example.com/a.exe", "http://x", "mailto:a@b.c", "ms-settings:display", "#heading", "", "  ", null })
                Assert.AreEqual(LocalLink.Kind.NotLocal, LocalLink.Resolve(link, folder).Kind, link ?? "null");
        }

        [TestMethod]
        public void ProgramsAndScriptsAreKnownByTheirExtension()
        {
            foreach (var name in new[] { "setup.exe", "RUN.BAT", "a.cmd", "a.com", "x.ps1", "x.psm1", "x.vbs", "x.vbe", "x.js", "x.jse", "x.wsf", "x.wsh",
                "x.msi", "x.msp", "x.scr", "x.pif", "x.lnk", "x.url", "x.hta", "x.cpl", "x.reg", "x.jar", "x.appref-ms", "setup.exe.", "setup.exe . ",
                @"C:\Tools\a b.cmd" })
                Assert.IsTrue(LocalLink.IsProgramOrScript(name), name);
            foreach (var name in new[] { "a.md", "a.pdf", "a.txt", "a.docx", "a.png", "exe", "a.exe.txt", "", null })
                Assert.IsFalse(LocalLink.IsProgramOrScript(name), name ?? "null");
        }
    }
}
