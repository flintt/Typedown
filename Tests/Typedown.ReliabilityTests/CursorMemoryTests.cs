using System;
using System.IO;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Typedown.Core.Models;
using Typedown.Core.Services;
using Typedown.Core.Utilities;

namespace Typedown.ReliabilityTests;

/// <summary>
/// The caret places' file (Services.CursorMemory.Flush, written every few seconds by the save timer): a write that failed
/// marked them written all the same, and they were lost until the next caret move - at the window's close, for good (the
/// audit of 2026-12-23, P24; R09 before it).
/// </summary>
[TestClass]
[DoNotParallelize]
public class CursorMemoryTests
{
    private string dir = "";

    [TestInitialize]
    public void Setup()
    {
        dir = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "cursors-" + Guid.NewGuid().ToString("N"))).FullName;
        CursorMemory.StoreFolder = dir;
    }

    [TestCleanup]
    public void Cleanup()
    {
        CursorMemory.StoreFolder = null;
        try { Directory.Delete(dir, true); } catch { }
    }

    [TestMethod]
    public void AFailedWriteIsTriedAgainAndLogged()
    {
        var file = Path.Combine(dir, "cursors.json");
        // Something has the file's name that a file cannot replace: the write fails.
        Directory.CreateDirectory(file);
        CursorMemory.Set(Path.Combine(dir, "a.md"), new CursorState(new CursorState.Pos(3, 4), new CursorState.Pos(3, 4)));
        int logged;
        lock (Log.Lines) logged = Log.Lines.Count;

        CursorMemory.Flush();

        bool said;
        lock (Log.Lines) said = Log.Lines.Count > logged && Log.Lines[^1].Contains("cursor");
        Directory.Delete(file, true);
        CursorMemory.Flush();
        Assert.IsTrue(File.Exists(file), "written by the next flush: still to be written after the failure");
        StringAssert.Contains(File.ReadAllText(file), "\"Line\":3");
        Assert.IsTrue(said, "the failure is in the log");
    }

    [TestMethod]
    public void NothingChangedWritesNothing()
    {
        var file = Path.Combine(dir, "cursors.json");
        CursorMemory.Set(Path.Combine(dir, "a.md"), new CursorState(new CursorState.Pos(1, 0), new CursorState.Pos(1, 0)));
        CursorMemory.Flush();
        File.Delete(file);

        CursorMemory.Flush();

        Assert.IsFalse(File.Exists(file), "a flush with nothing new does not write");
    }
}
