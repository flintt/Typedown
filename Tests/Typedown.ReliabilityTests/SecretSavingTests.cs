using System.Diagnostics;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Typedown.Core.Services;
using Typedown.Core.Utilities;

namespace Typedown.ReliabilityTests
{
    /// <summary>
    /// The secrets' file (SecretStore, with a stand-in for DPAPI) and a save in two steps given a time limit
    /// (SecretSaving): on hp, 2026-12-04, Settings > Cloud storage's Save waited for good on a credential locker that never
    /// answered. Whatever is slow or fails now, the save ends within its limit, says which step, and leaves nothing half
    /// saved - also when the step it gave up on finishes later.
    /// </summary>
    [TestClass]
    public class SecretSavingTests
    {
        /// <summary>Reversible and not the identity; optionally slow, or failing.</summary>
        private sealed class StandIn : SecretStore.IProtector
        {
            public TimeSpan Delay;
            public bool Fail;
            public byte[] Protect(byte[] plain)
            {
                if (Delay > TimeSpan.Zero) Thread.Sleep(Delay);
                if (Fail) throw new InvalidOperationException("the protector failed");
                return plain.Select(b => (byte)(b ^ 0x5A)).Reverse().ToArray();
            }
            public byte[] Unprotect(byte[] sealedBytes) => sealedBytes.Reverse().Select(b => (byte)(b ^ 0x5A)).ToArray();
        }

        private static string NewPath() => Path.Combine(Path.GetTempPath(), "secret-saving-" + Guid.NewGuid().ToString("N"), "secrets.json");

        [TestMethod]
        public void SecretsAreKeptSealedAndComeBack()
        {
            var path = NewPath();
            var store = new SecretStore(path, new StandIn());
            Assert.IsNull(store.Get("storage-x", "a"));
            store.Put("storage-x", "a", "pässword-1");
            store.Put("storage-x", "b", "second");
            store.Put("phone-x", "a", "{\"token\":\"t\"}");
            Assert.AreEqual("pässword-1", store.Get("storage-x", "a"));
            Assert.AreEqual("{\"token\":\"t\"}", new SecretStore(path, new StandIn()).Get("phone-x", "a"));
            CollectionAssert.AreEquivalent(new[] { "a", "b" }, store.Names("storage-x").ToList());
            Assert.IsTrue(store.Has("storage-x", "b"));
            Assert.IsFalse(File.ReadAllText(path).Contains("pässword-1"), "the file holds no secret in plain text");
            store.Put("storage-x", "a", "replaced");
            Assert.AreEqual("replaced", store.Get("storage-x", "a"));
            Assert.IsTrue(store.Remove("storage-x", "a"));
            Assert.IsFalse(store.Remove("storage-x", "a"));
            Assert.IsNull(store.Get("storage-x", "a"));
            Assert.AreEqual("second", store.Get("storage-x", "b"));
        }

        [TestMethod]
        public void ASecretThatCannotBeOpenedSaysSo()
        {
            var path = NewPath();
            new SecretStore(path, new StandIn()).Put("r", "n", "x");
            File.WriteAllText(path, File.ReadAllText(path).Replace("\"r\":{\"n\":\"", "\"r\":{\"n\":\"!!"));
            Assert.ThrowsException<SecretStore.UnreadableException>(() => new SecretStore(path, new StandIn()).Get("r", "n"));
        }

        [TestMethod]
        public void AFailingProtectorLeavesTheFileAsItWas()
        {
            var path = NewPath();
            var protector = new StandIn();
            var store = new SecretStore(path, protector);
            store.Put("r", "n", "old");
            protector.Fail = true;
            Assert.ThrowsException<InvalidOperationException>(() => store.Put("r", "n", "new"));
            protector.Fail = false;
            Assert.AreEqual("old", store.Get("r", "n"));
        }

        private static (List<string> Log, Action<string> Write) Logger()
        {
            var lines = new List<string>();
            return (lines, line => { lock (lines) lines.Add(line); });
        }

        [TestMethod]
        public async Task ASaveKeepsTheSecretThenWritesTheFile()
        {
            var store = new SecretStore(NewPath(), new StandIn());
            var written = false;
            var (log, write) = Logger();
            await SecretSaving.RunAsync(() => store.Put("r", "id", "s"), () => store.Remove("r", "id"), () => written = true, TimeSpan.FromSeconds(5), write);
            Assert.IsTrue(written);
            Assert.AreEqual("s", store.Get("r", "id"));
            Assert.IsTrue(log.Any(l => l.StartsWith("save: secret kept")) && log.Any(l => l.StartsWith("save: file written")), string.Join("\n", log));
            Assert.IsFalse(log.Any(l => l.Contains("\"s\"")), "no secret in the log");
        }

        [TestMethod]
        public async Task ASlowSecretStepEndsWithinTheLimitAndIsTakenBackWhenItFinishes()
        {
            var protector = new StandIn();
            var store = new SecretStore(NewPath(), protector);
            store.Put("r", "id", "before");
            protector.Delay = TimeSpan.FromSeconds(2);
            var written = false;
            var (log, write) = Logger();
            var clock = Stopwatch.StartNew();
            var failed = await Assert.ThrowsExceptionAsync<SecretSaving.FailedException>(() =>
                SecretSaving.RunAsync(() => store.Put("r", "id", "after"), () => { protector.Delay = TimeSpan.Zero; store.Put("r", "id", "before"); }, () => written = true, TimeSpan.FromMilliseconds(400), write));
            Assert.IsTrue(clock.Elapsed < TimeSpan.FromSeconds(1.5), "given up at the limit: " + clock.Elapsed);
            Assert.IsTrue(failed.TimedOut);
            Assert.AreEqual(SecretSaving.Step.Secret, failed.Step);
            // The slow step finishes later: the secret goes back as it was, the file is never written.
            var until = DateTime.UtcNow.AddSeconds(10);
            while (DateTime.UtcNow < until && !log.Any(l => l.StartsWith("save: the secret put back"))) await Task.Delay(50);
            Assert.IsFalse(written, "the file is not written after the save was given up");
            Assert.AreEqual("before", store.Get("r", "id"), string.Join("\n", log));
        }

        [TestMethod]
        public async Task AFailedFileStepTakesTheSecretBack()
        {
            var store = new SecretStore(NewPath(), new StandIn());
            var (log, write) = Logger();
            var failed = await Assert.ThrowsExceptionAsync<SecretSaving.FailedException>(() =>
                SecretSaving.RunAsync(() => store.Put("r", "new", "s"), () => store.Remove("r", "new"), () => throw new IOException("disk full"), TimeSpan.FromSeconds(5), write));
            Assert.AreEqual(SecretSaving.Step.File, failed.Step);
            Assert.IsFalse(failed.TimedOut);
            Assert.IsNull(store.Get("r", "new"), "no secret left for a connection that was not saved");
        }

        [TestMethod]
        public async Task AFailingSecretStepSaysSoAndWritesNothing()
        {
            var store = new SecretStore(NewPath(), new StandIn { Fail = true });
            var written = false;
            var (_, write) = Logger();
            var failed = await Assert.ThrowsExceptionAsync<SecretSaving.FailedException>(() =>
                SecretSaving.RunAsync(() => store.Put("r", "id", "s"), () => { }, () => written = true, TimeSpan.FromSeconds(5), write));
            Assert.AreEqual(SecretSaving.Step.Secret, failed.Step);
            Assert.IsFalse(failed.TimedOut);
            Assert.IsFalse(written);
        }
    }
}
