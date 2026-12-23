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

        /// <summary>
        /// Audit review 2026-12-23, 2.1 (2): a path on another computer was looked for (File.Exists) before the question -
        /// the handshake with that computer made before the reader said anything. Now it is not looked at: OtherComputer,
        /// and the click asks first. Every way of writing one, a device path to the network redirector too. (Missing, as it
        /// was, means it was looked for.)
        /// </summary>
        [TestMethod]
        public void APathOnAnotherComputerIsNotLookedFor()
        {
            foreach (var link in new[] { @"\\attacker\s\x.pdf", "//attacker/s/x.pdf", "file://attacker/s/x.pdf", "file:////attacker/s/x.pdf",
                @"\\?\UNC\attacker\s\x.pdf", @"\\.\UNC\attacker\s\x.pdf", @"\\.\GLOBALROOT\Device\Mup\attacker\s\x.pdf", @"\??\UNC\attacker\s\x.pdf",
                "%5C%5Cattacker%5Cs%5Cx.pdf", @"\\attacker@SSL@443\s\x.md#part" })
            {
                foreach (var document in new[] { folder, @"\\nas\docs", null })
                    Assert.AreEqual(LocalLink.Kind.OtherComputer, LocalLink.Resolve(link, document).Kind, $"{link} from {document ?? "an unsaved document"}");
            }
        }

        [TestMethod]
        public void APathOnTheDocumentsOwnComputerIsLookedFor()
        {
            // The document is on \\nas: its neighbours there are looked for (and not found here), not asked about.
            foreach (var link in new[] { @"\\nas\docs\x.pdf", "//NAS/docs/x.pdf", @"\\?\UNC\nas\docs\x.pdf", "x.pdf" })
                Assert.AreNotEqual(LocalLink.Kind.OtherComputer, LocalLink.Resolve(link, @"\\nas\docs").Kind, link);
            // A drive's own path written long is a local path.
            Assert.AreNotEqual(LocalLink.Kind.OtherComputer, LocalLink.Resolve(@"\\?\C:\notes\x.pdf", folder).Kind);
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

        [TestMethod]
        public void ADriveLetterWithoutASeparatorIsAPathNotAScheme()
        {
            // "c:payload.exe" was a scheme to the regex and went to the shell unchecked (the audit of 2026-12-23, M2 c).
            foreach (var link in new[] { "c:payload.exe", "C:payload.exe", "d:sub\\x.cmd", "c:" })
                Assert.AreNotEqual(LocalLink.Kind.NotLocal, LocalLink.Resolve(link, folder).Kind, link);
        }

        [TestMethod]
        public void ADriveRelativePathIsFoundFromTheDocumentsFolderOnItsDrive()
        {
            if (!OperatingSystem.IsWindows())
                Assert.Inconclusive("Windows paths are resolved on Windows only.");
            var tool = Touch("lk tool.cmd");
            var drive = Path.GetPathRoot(folder)![0];
            var target = LocalLink.Resolve($"{drive}:lk%20tool.cmd", folder);
            Assert.AreEqual(LocalLink.Kind.File, target.Kind);
            Assert.AreEqual(tool, target.Path);
            Assert.IsTrue(LocalLink.IsProgramOrScript(target.Path));
        }

        [TestMethod]
        public void OnlyTheWebAndMailOpenWithoutAQuestion()
        {
            foreach (var link in new[] { "https://example.com/a.exe", "http://x", "HTTPS://Example.com/a?b=1#c", "mailto:a@b.c", " https://example.com " })
                Assert.IsTrue(LocalLink.IsWebAddress(link), link);
            foreach (var link in new[] { "ms-settings:display", "search-ms:query=x&crumb=location:\\\\attacker\\share", "tel:+15550100", "callto:x",
                "xmpp:a@b.c", "ftp://example.com/a", "file:///C:/a.exe", "shell:startup", "javascript:alert(1)", "https:example.com", "http:/x",
                "c:payload.exe", "notes.md", "#heading", "", "  ", null })
                Assert.IsFalse(LocalLink.IsWebAddress(link), link ?? "null");
        }

        [TestMethod]
        public void OnlyHarmlessTypesOfFileOpenWithoutAQuestion()
        {
            foreach (var name in new[] { "a.pdf", "A.PNG", "x.jpg", "x.txt", "x.docx", "x.xlsx", "x.mp4", "x.zip", "sub/a b.pdf", "a.pdf. " })
                Assert.IsTrue(LocalLink.OpensQuietly(name), name);
            // Asked about: what a page or a viewer can run script in, old Office types that carry macros, a name with no type,
            // an alternate data stream, and every program.
            foreach (var name in new[] { "a.html", "a.htm", "a.mht", "a.svg", "a.xml", "a.doc", "a.docm", "a.xlsm", "README", "a.pdf:x", "setup.exe", "x.chm", "", null })
                Assert.IsFalse(LocalLink.OpensQuietly(name), name ?? "null");
        }

        [TestMethod]
        public void WhatRunsMountsOrConnectsIsAProgram()
        {
            // The audit of 2026-12-23, M2 b: these opened without a question.
            foreach (var name in new[] { "help.chm", "x.rdp", "x.wsb", "x.iso", "x.img", "x.vhd", "x.vhdx", "x.library-ms", "x.search-ms",
                "x.searchConnector-ms", "x.theme", "x.themepack", "x.deskthemepack", "x.xll", "x.xlam" })
                Assert.IsTrue(LocalLink.IsProgramOrScript(name), name);
        }
    }
}
