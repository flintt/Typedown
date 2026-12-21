using Microsoft.VisualStudio.TestTools.UnitTesting;
using Typedown.Core.Enums;
using Typedown.Core.Utilities;

namespace Typedown.ReliabilityTests
{
    /// <summary>The Markdown file icon (todo 78): icon files read and written, and what the setting writes for Explorer.</summary>
    [TestClass]
    public class IconFileTests
    {
        // A PNG's signature with some bytes after it: what the icon file holds of it is only its bytes.
        private static byte[] Png(int length)
        {
            var data = new byte[length];
            new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }.CopyTo(data, 0);
            for (var i = 8; i < length; i++) data[i] = (byte)i;
            return data;
        }

        [TestMethod]
        public void AnIconFileWrittenIsReadBackWithItsSizes()
        {
            var images = IconFile.Sizes.Select(s => (s, Png(20 + s))).ToList();
            var icon = IconFile.Write(images);
            CollectionAssert.AreEqual(IconFile.Sizes.ToArray(), IconFile.ReadSizes(icon)!.ToArray());
            // The header: reserved 0, type 1 (an icon), six images; 256 written as 0 in the directory.
            Assert.AreEqual(0, BitConverter.ToUInt16(icon, 0));
            Assert.AreEqual(1, BitConverter.ToUInt16(icon, 2));
            Assert.AreEqual(6, BitConverter.ToUInt16(icon, 4));
            var last = 6 + 16 * 5;
            Assert.AreEqual(0, icon[last]);
            Assert.AreEqual(32, BitConverter.ToUInt16(icon, last + 6));
            // Each image's bytes where its entry says, one after another.
            var at = (int)BitConverter.ToUInt32(icon, 6 + 12);
            Assert.AreEqual(6 + 16 * 6, at);
            CollectionAssert.AreEqual(images[0].Item2, icon.Skip(at).Take(images[0].Item2.Length).ToArray());
            Assert.AreEqual(6 + 16 * 6 + images.Sum(i => i.Item2.Length), icon.Length);
        }

        [TestMethod]
        public void WhatIsNoIconFileIsNotTakenForOne()
        {
            var icon = IconFile.Write(new[] { (16, Png(40)), (256, Png(90)) });
            Assert.IsNull(IconFile.ReadSizes(null!));
            Assert.IsNull(IconFile.ReadSizes(Png(200)), "a picture renamed .ico");
            Assert.IsNull(IconFile.ReadSizes(icon.Take(icon.Length - 1).ToArray()), "a file cut short");
            var cursor = (byte[])icon.Clone();
            cursor[2] = 2;
            Assert.IsNull(IconFile.ReadSizes(cursor), "a cursor");
            var none = (byte[])icon.Clone();
            none[4] = 0;
            Assert.IsNull(IconFile.ReadSizes(none), "no images");
            Assert.ThrowsException<ArgumentException>(() => IconFile.Write(new[] { (16, new byte[] { 1, 2, 3 }) }), "only PNGs are written");
            Assert.ThrowsException<ArgumentOutOfRangeException>(() => IconFile.Write(new[] { (512, Png(40)) }));
        }

        [TestMethod]
        public void AnIconFileOnDiskIsUsableUntilItIsGoneOrBroken()
        {
            var path = Path.Combine(Path.GetTempPath(), "iconfile-" + Guid.NewGuid().ToString("N") + ".ico");
            try
            {
                File.WriteAllBytes(path, IconFile.Write(new[] { (32, Png(64)) }));
                Assert.IsTrue(IconFile.IsUsable(path));
                File.WriteAllBytes(path, new byte[] { 0, 0, 1, 0 });
                Assert.IsFalse(IconFile.IsUsable(path));
                File.Delete(path);
                Assert.IsFalse(IconFile.IsUsable(path));
                Assert.IsFalse(IconFile.IsUsable(""));
            }
            finally { File.Delete(path); }
        }

        private const string Root = @"Software\Classes";
        private const string Exe = @"C:\Apps\Example\Example.exe";
        private const string Folder = @"C:\Apps\Example";

        [TestMethod]
        public void TheIconIsTheShippedOneTheAppsOrTheUsersOwn()
        {
            Assert.AreEqual(@"C:\Apps\Example\Assets\MarkdownFile.ico", FileTypeKeys.IconValue(MarkdownFileIcon.Markdown, FileTypeMode.Portable, Folder, Exe, null));
            // Installed: the installer's own value is the Markdown icon; the user's override is taken away instead.
            Assert.IsNull(FileTypeKeys.IconValue(MarkdownFileIcon.Markdown, FileTypeMode.Installed, Folder, Exe, null));
            Assert.AreEqual(Exe + ",0", FileTypeKeys.IconValue(MarkdownFileIcon.App, FileTypeMode.Installed, Folder, Exe, null));
            Assert.AreEqual(@"D:\Me\MarkdownFileIcon-ab.ico", FileTypeKeys.IconValue(MarkdownFileIcon.Custom, FileTypeMode.Installed, Folder, Exe, @"D:\Me\MarkdownFileIcon-ab.ico"));
            // Custom without a file: the default.
            Assert.AreEqual(@"C:\Apps\Example\Assets\MarkdownFile.ico", FileTypeKeys.IconValue(MarkdownFileIcon.Custom, FileTypeMode.Portable, Folder, Exe, ""));
        }

        [TestMethod]
        public void AnInstalledCopyWritesTheIconOnlyAPortableOneTheWholeFileType()
        {
            Assert.AreEqual(0, FileTypeKeys.Values(Root, "Example", FileTypeMode.Store, Exe + ",0", Exe).Count);
            Assert.AreEqual(0, FileTypeKeys.Values(Root, "Example", FileTypeMode.Installed, null, Exe).Count);

            var installed = FileTypeKeys.Values(Root, "Example", FileTypeMode.Installed, Exe + ",0", Exe);
            CollectionAssert.AreEqual(new[]
            {
                new RegistryValue(@"Software\Classes\Example.Markdown", "", "Example Markdown"),
                new RegistryValue(@"Software\Classes\Example.Markdown\DefaultIcon", "", Exe + ",0"),
            }, installed.ToArray());

            // Typedown's own names, and a test's root.
            var portable = FileTypeKeys.Values(@"Software\Test\Classes", "Typedown", FileTypeMode.Portable, @"C:\T\Assets\MarkdownFile.ico", @"C:\T\Typedown.exe");
            Assert.AreEqual(3 + 9, portable.Count);
            CollectionAssert.Contains(portable.ToArray(), new RegistryValue(@"Software\Test\Classes\Typedown.Markdown\shell\open\command", "", "\"C:\\T\\Typedown.exe\" \"%1\""));
            CollectionAssert.Contains(portable.ToArray(), new RegistryValue(@"Software\Test\Classes\.md\OpenWithProgids", "Typedown.Markdown", ""));
            CollectionAssert.Contains(portable.ToArray(), new RegistryValue(@"Software\Test\Classes\.rmd\OpenWithProgids", "Typedown.Markdown", ""));
            Assert.IsFalse(portable.Any(v => v.Key.Contains(@"\.txt")), "plain text files are not taken");
        }
    }
}

namespace Typedown.Core.Utilities
{
    // The enum's texts are looked up by the app (Locale); here they are only named.
    internal sealed class LocaleAttribute : Attribute
    {
        public LocaleAttribute(params string[] keys) { }
    }
}
