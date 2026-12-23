using Microsoft.VisualStudio.TestTools.UnitTesting;
using Typedown.Core.Utilities;
using static Typedown.Core.Utilities.ElevatedStart;

namespace Typedown.ReliabilityTests
{
    /// <summary>
    /// A start as administrator (a reader's PC, 2026-12-21: a .md double-clicked in a search tool running as administrator started
    /// the app elevated, and an elevated window gets no drag and drop): handed to Explorer when only files are opened, each
    /// one by this app, and the shell is not elevated; otherwise a notice; nothing when not elevated.
    /// </summary>
    [TestClass]
    public class ElevatedStartTests
    {
        private static readonly Token Started = new(true, TypeFull, 1, false);
        private static readonly Token Normal = new(false, TypeLimited, 1, false);

        private static Facts With(Token token, bool? shellElevated = false, params OpenedFile[] files) =>
            new(token, files.Length == 0 ? new[] { new OpenedFile(@"C:\notes\a.md", true) } : files, shellElevated);

        [TestMethod]
        public void NotElevatedNothingIsDone()
        {
            Assert.AreEqual(Choice.None, Decide(With(Normal)));
            Assert.AreEqual(Choice.None, Decide(With(new Token(null, null, null, false))), "a token not read is not taken for elevated");
            Assert.AreEqual(Choice.None, Decide(null));
        }

        [TestMethod]
        public void StartedElevatedForOwnFilesWithTheShellNotElevatedIsHandedOver()
        {
            Assert.AreEqual(Choice.HandOver, Decide(With(Started)));
            Assert.AreEqual(Choice.HandOver, Decide(With(Started, false, new OpenedFile(@"C:\a.md", true), new OpenedFile(@"C:\b.txt", true))));
            Assert.AreEqual("", WhyNot(With(Started)));
        }

        [TestMethod]
        public void NoUnelevatedStartPossibleIsANotice()
        {
            // UAC off; UAC on but not restarted (unsplit token); the built-in Administrator; the type not read.
            foreach (var token in new[]
            {
                new Token(true, TypeDefault, 0, false), new Token(true, TypeDefault, 1, false),
                new Token(true, TypeDefault, 1, true), new Token(true, TypeFull, 1, true), new Token(true, null, 1, false),
                new Token(true, TypeFull, 0, false),
            })
            {
                Assert.AreEqual(Choice.Notice, Decide(With(token)), Describe(token));
                Assert.AreEqual(Reason.System, ReasonOf(token), Describe(token));
            }
            Assert.AreEqual(Reason.Started, ReasonOf(Started));
            Assert.AreEqual(Reason.Started, ReasonOf(new Token(true, TypeFull, null, false)), "EnableLUA not read: a split token says UAC is on");
        }

        [TestMethod]
        public void AnyDoubtIsANotice()
        {
            Assert.AreEqual(Choice.Notice, Decide(With(Started, shellElevated: true)), "the shell elevated would start it elevated again");
            Assert.AreEqual(Choice.Notice, Decide(With(Started, shellElevated: null)));
            Assert.AreEqual(Choice.Notice, Decide(new Facts(Started, new OpenedFile[0], false)), "no files: nothing to hand over");
            Assert.AreEqual(Choice.Notice, Decide(With(Started, false, new OpenedFile(@"C:\a.md", false))), "another program opens .md");
            Assert.AreEqual(Choice.Notice, Decide(With(Started, false, new OpenedFile(@"C:\a.md", null))), "not known what opens it");
            Assert.AreEqual(Choice.Notice, Decide(With(Started, false, new OpenedFile(@"C:\a.md", true), new OpenedFile(@"C:\b.txt", false))), "one of them not ours");
            Assert.AreEqual(Choice.Notice, Decide(With(Started, false, new OpenedFile("", null))), "something other than files");
            Assert.AreEqual(Choice.Notice, Decide(With(Started) with { HandedOverBefore = true }), "never twice in one start");
            Assert.AreEqual(Choice.Notice, Decide(With(Started) with { TestHost = true }), "never in the test host");
            StringAssert.Contains(WhyNot(With(Started, false, new OpenedFile(@"C:\a.md", false))), "another program opens .md");
            StringAssert.Contains(WhyNot(With(Started, shellElevated: true)), "shell is elevated");
        }

        [TestMethod]
        public void TheFilesAreEveryArgumentWhenEachIsAFile()
        {
            var dir = Path.Combine(Path.GetTempPath(), "elevated-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                var a = Path.Combine(dir, "a.md");
                var b = Path.Combine(dir, "b b.md");
                File.WriteAllText(a, "#");
                File.WriteAllText(b, "#");
                CollectionAssert.AreEqual(new[] { a }, FilesOf(new[] { "app.exe", a, b }, File.Exists).ToArray(), "the first only: a start opens the first file");
                Assert.AreEqual(0, FilesOf(new[] { "app.exe" }, File.Exists).Count, "nothing to open");
                Assert.IsNull(FilesOf(new[] { "app.exe", a, "--new" }, File.Exists), "a switch");
                Assert.IsNull(FilesOf(new[] { "app.exe", dir }, File.Exists), "a folder");
                Assert.IsNull(FilesOf(new[] { "app.exe", Path.Combine(dir, "gone.md") }, File.Exists), "a file gone");
            }
            finally { Directory.Delete(dir, true); }
        }

        [TestMethod]
        public void OwnHandlerByAppIdOrExecutable()
        {
            const string aumid = "Typeleaf_abc123!App"; // brand-ok: a sample id
            // Packaged: the association's AppUserModelId.
            Assert.AreEqual(true, IsOwnHandler("typeleaf_ABC123!app", null, aumid, @"C:\Program Files\WindowsApps\x\app.exe")); // brand-ok
            Assert.AreEqual(false, IsOwnHandler("Microsoft.WindowsNotepad_8wekyb3d8bbwe!App", @"C:\Windows\notepad.exe", aumid, @"C:\Program Files\WindowsApps\x\app.exe"));
            // Unpackaged: the association's program, quoted or not, in any case.
            Assert.AreEqual(true, IsOwnHandler(null, "\"C:\\Apps\\Ed\\App.exe\"", null, @"C:\Apps\Ed\app.exe"));
            Assert.AreEqual(false, IsOwnHandler(null, @"C:\Other\other.exe", null, @"C:\Apps\Ed\app.exe"));
            // A packaged app whose association names its exe: that counts too.
            Assert.AreEqual(true, IsOwnHandler("Other!App", @"C:\Apps\Ed\app.exe", aumid, @"C:\Apps\Ed\app.exe"));
            // Nothing read: not known.
            Assert.IsNull(IsOwnHandler(null, null, aumid, @"C:\Apps\Ed\app.exe"));
            Assert.IsNull(IsOwnHandler("", "", null, null));
            // Read but this app's own not known: not ours.
            Assert.AreEqual(false, IsOwnHandler("X!App", null, null, null));
        }

        [TestMethod]
        public void TheTestHostsKinds()
        {
            Assert.AreEqual(Reason.Started, ReasonOf(FromTestName("full")));
            Assert.AreEqual(Reason.System, ReasonOf(FromTestName("uac-off")));
            Assert.AreEqual(Reason.System, ReasonOf(FromTestName("not-restarted")));
            Assert.AreEqual(Reason.System, ReasonOf(FromTestName("builtin")));
            Assert.IsFalse(IsElevated(FromTestName("false")));
            Assert.AreEqual("ElevatedNotice.Started", ReasonKey(Reason.Started));
            Assert.AreEqual("ElevatedNotice.System", ReasonKey(Reason.System));
            Assert.AreEqual("token full, elevated, EnableLUA 1", Describe(Started));
        }

        /// <summary>The audit of 2026-12-23, L11: no automation endpoint in a split token's elevated half; with everything
        /// elevated, not elevated, a token not read, or the test host, it listens as the setting says.</summary>
        [TestMethod]
        public void AutomationDoesNotListenStartedAsAdministrator()
        {
            Assert.IsFalse(AutomationMayListen(Started, testHost: false));
            Assert.IsTrue(AutomationMayListen(Normal, testHost: false));
            Assert.IsTrue(AutomationMayListen(new Token(null, null, null, false), testHost: false), "a token not read");
            Assert.IsTrue(AutomationMayListen(new Token(true, TypeDefault, 0, false), testHost: false), "User Account Control off: everything is elevated");
            Assert.IsTrue(AutomationMayListen(new Token(true, TypeDefault, 1, true), testHost: false), "the built-in Administrator");
            Assert.IsTrue(AutomationMayListen(Started, testHost: true), "the test host is always driven");
        }

        /// <summary>The user, 2026-12-23: Settings says so beside the switch when L11 keeps the endpoint closed - for the
        /// split token's elevated half only, the test host's simulated one too (EL01), never when it listens.</summary>
        [TestMethod]
        public void SettingsSaysAutomationIsNotAvailableOnlyWhenItIsWithheld()
        {
            Assert.IsTrue(AutomationWithheldFor(Started));
            Assert.IsTrue(AutomationWithheldFor(FromTestName("full")), "the test host's simulated start as administrator");
            foreach (var kind in new[] { "uac-off", "not-restarted", "builtin", "false" })
                Assert.IsFalse(AutomationWithheldFor(FromTestName(kind)), kind);
            Assert.IsFalse(AutomationWithheldFor(new Token(null, null, null, false)), "a token not read");
            Assert.IsFalse(AutomationWithheld(), "nothing withheld until the app says so");
        }
    }
}
