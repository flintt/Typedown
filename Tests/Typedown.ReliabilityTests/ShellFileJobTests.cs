using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Typedown.Core.Utilities;

namespace Typedown.ReliabilityTests
{
    /// <summary>
    /// B11 (a store review): a move in the side bar hung the window - SHFileOperation on the window's thread, its question
    /// of a file of the same name with no owner. The operation now runs on a thread of its own; its pieces are checked here.
    /// </summary>
    [TestClass]
    public class ShellFileJobTests
    {
        [TestMethod]
        public void PathsAreEachEndedByANull()
        {
            Assert.AreEqual("C:\\a.md\0C:\\b\0", ShellFileJob.PathList(new[] { "C:\\a.md", "C:\\b" }));
            Assert.AreEqual("C:\\a.md\0", ShellFileJob.PathList(new[] { "C:\\a.md", "", null }), "nothing for an empty path");
            Assert.AreEqual("", ShellFileJob.PathList(Array.Empty<string>()));
        }

        [TestMethod]
        public async Task TheWorkRunsOffTheCallersThread()
        {
            var caller = Environment.CurrentManagedThreadId;
            var (thread, background, apartment) = await ShellFileJob.RunAsync(() =>
                (Environment.CurrentManagedThreadId, Thread.CurrentThread.IsBackground, Thread.CurrentThread.GetApartmentState()));
            Assert.AreNotEqual(caller, thread);
            Assert.IsTrue(background, "a background thread: it never keeps the app from ending");
            if (OperatingSystem.IsWindows()) Assert.AreEqual(ApartmentState.STA, apartment, "the Shell's dialogs want STA");
        }

        [TestMethod]
        public async Task TheCallerIsNotHeldWhileTheWorkWaits()
        {
            // As a question of Windows' open: the work waits, the caller goes on.
            using var answered = new ManualResetEventSlim();
            var job = ShellFileJob.RunAsync(() => { answered.Wait(TimeSpan.FromSeconds(10)); return true; });
            Assert.IsFalse(job.IsCompleted, "the call returned while the work waits");
            answered.Set();
            Assert.IsTrue(await job);
        }

        [TestMethod]
        public async Task AnExceptionComesBack()
        {
            var job = ShellFileJob.RunAsync<bool>(() => throw new IOException("locked"));
            var ex = await Assert.ThrowsExceptionAsync<IOException>(() => job);
            Assert.AreEqual("locked", ex.Message);
        }

        [TestMethod]
        public void OnlyWhatMovedIsSaidMoved()
        {
            var from = Path.Combine("root", "a");
            var into = Path.Combine("root", "into");
            var there = new HashSet<string>
            {
                Path.Combine(into, "moved.md"),
                Path.Combine(into, "folder"),
                // skipped at the question: still where it was, and one of its name in the folder
                Path.Combine(from, "skipped.md"), Path.Combine(into, "skipped.md"),
            };
            var moved = ShellFileJob.Moved(new[]
            {
                Path.Combine(from, "moved.md"),
                Path.Combine(from, "folder") + Path.DirectorySeparatorChar,
                Path.Combine(from, "skipped.md"),
                Path.Combine(from, "failed.md"),
                "",
            }, into, there.Contains);
            CollectionAssert.AreEqual(new[] { "moved.md", "folder" }, moved.Select(m => Path.GetFileName(m.To)).ToArray());
            Assert.AreEqual(Path.Combine(from, "moved.md"), moved[0].From);
        }
    }
}
