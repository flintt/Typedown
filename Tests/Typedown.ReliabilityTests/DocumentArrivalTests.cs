using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Typedown.Core.Services;

namespace Typedown.ReliabilityTests;

/// <summary>
/// The audit of 2026-12-07, A5: with auto-save on, file B opened with a crash backup - while "restore the unsaved
/// changes?" was up, the save timer wrote the text of document A (still in the editor) into B and deleted B's backup:
/// the window's path and hashes were B's from before the question, its text only after it. The window as the save
/// timer sees it is modelled here on the production DocumentArrival, with the question held as long as a test likes;
/// and the production open is read for the order its steps are in (the app itself builds on Windows only - the same
/// race is driven in the real window by the end-to-end case AS01).
/// </summary>
[TestClass]
public class DocumentArrivalTests
{
    // What a save or a backup looks at: FileViewModel's FilePath, EditorViewModel's Markdown and hashes.
    private sealed class Window
    {
        public readonly DocumentArrival Arrival = new();
        public string Path;
        public string Text = "";
        public string SavedText = "";
        public readonly Dictionary<string, string> Disk = new();
        public readonly Dictionary<string, string> Backups = new();
        public readonly List<string> Writes = new();

        /// <summary>The save timer's tick with auto-save on (SaveFileTimerTick, AutoSaveFile, Save, CommitWritten).</summary>
        public void Tick(bool guarded)
        {
            if (guarded && Arrival.Pending) return;
            if (Path == null) return;
            if (Text != SavedText)
            {
                Disk[Path] = Text;
                Writes.Add(Path);
                SavedText = Text;
            }
            Backups.Remove(Path);
        }

        /// <summary>An open as LoadFileNow has it: the tab begun, the file read, the backup asked about, the file in place.</summary>
        public async Task Open(string path, Task<bool> restore, bool fixedOrder)
        {
            using (Arrival.Begin(path))
            {
                var text = Disk[path];
                if (!fixedOrder) { Path = path; SavedText = text; }           // before the fix: the path and hashes first
                var backup = Backups.TryGetValue(path, out var kept) && kept != text ? kept : null;
                var restored = backup != null && await restore;
                if (backup != null && !restored) Backups.Remove(path);
                Path = path; SavedText = text;                                // in one step with the text
                Text = restored ? backup : text;
            }
        }
    }

    private static Window WithAOpenAndBsBackup()
    {
        var w = new Window { Path = @"C:\a.md", Text = "document A", SavedText = "document A" };
        w.Disk[@"C:\a.md"] = "document A";
        w.Disk[@"C:\b.md"] = "document B on disk";
        w.Backups[@"C:\b.md"] = "document B, unsaved";
        return w;
    }

    [TestMethod]
    public async Task The_save_timer_writes_nothing_while_the_backup_is_asked_about_then_delete()
    {
        var w = WithAOpenAndBsBackup();
        var answer = new TaskCompletionSource<bool>();
        var open = w.Open(@"C:\b.md", answer.Task, fixedOrder: true);
        Assert.IsTrue(w.Arrival.Pending);
        for (var i = 0; i < 5; i++) w.Tick(guarded: true);
        Assert.AreEqual("document B on disk", w.Disk[@"C:\b.md"], "B on disk while the question is up");
        Assert.AreEqual("document B, unsaved", w.Backups[@"C:\b.md"], "B's backup while the question is up");
        Assert.AreEqual(0, w.Writes.Count);
        answer.SetResult(false); // Delete
        await open;
        Assert.IsFalse(w.Arrival.Pending);
        w.Tick(guarded: true);
        Assert.AreEqual("document B on disk", w.Disk[@"C:\b.md"]);
        Assert.AreEqual("document B on disk", w.Text);
        Assert.AreEqual("document A", w.Disk[@"C:\a.md"]);
    }

    [TestMethod]
    public async Task Restored_the_backup_is_what_is_saved_into_B_and_A_stays_As()
    {
        var w = WithAOpenAndBsBackup();
        var answer = new TaskCompletionSource<bool>();
        var open = w.Open(@"C:\b.md", answer.Task, fixedOrder: true);
        w.Tick(guarded: true);
        answer.SetResult(true); // Restore
        await open;
        w.Tick(guarded: true);
        Assert.AreEqual("document B, unsaved", w.Disk[@"C:\b.md"]);
        Assert.AreEqual("document A", w.Disk[@"C:\a.md"]);
        CollectionAssert.AreEqual(new[] { @"C:\b.md" }, w.Writes);
    }

    [TestMethod]
    public async Task The_order_alone_keeps_A_out_of_B_even_with_no_pause_and_a_dirty_A()
    {
        // The second line of defence taken away (a tick that does not look at the arrival): with the path and hashes
        // set in one step with the text, a tick during the question saves A into A.
        var w = WithAOpenAndBsBackup();
        w.Text = "document A, typed into";
        var answer = new TaskCompletionSource<bool>();
        var open = w.Open(@"C:\b.md", answer.Task, fixedOrder: true);
        w.Tick(guarded: false);
        Assert.AreEqual("document B on disk", w.Disk[@"C:\b.md"]);
        Assert.AreEqual("document A, typed into", w.Disk[@"C:\a.md"]);
        answer.SetResult(false);
        await open;
    }

    [TestMethod]
    public async Task The_order_before_the_fix_put_A_into_B_and_took_its_backup()
    {
        // What the audit read, shown: the model fails the way the app did, so the tests above test something.
        var w = WithAOpenAndBsBackup();
        var answer = new TaskCompletionSource<bool>();
        var open = w.Open(@"C:\b.md", answer.Task, fixedOrder: false);
        w.Tick(guarded: false);
        Assert.AreEqual("document A", w.Disk[@"C:\b.md"]);
        Assert.IsFalse(w.Backups.ContainsKey(@"C:\b.md"));
        answer.SetResult(false);
        await open;
    }

    [TestMethod]
    public void An_arrival_is_pending_until_each_one_begun_has_ended_once()
    {
        var arrival = new DocumentArrival();
        Assert.IsFalse(arrival.Pending);
        var first = arrival.Begin(@"C:\Docs\b.md");
        var second = arrival.Begin(null);
        Assert.IsTrue(arrival.Pending);
        Assert.IsTrue(arrival.IsArriving(@"c:\docs\B.md"), "another window asking for the file finds it here");
        Assert.IsFalse(arrival.IsArriving(@"C:\Docs\c.md"));
        Assert.IsFalse(arrival.IsArriving(null));
        Assert.IsFalse(arrival.IsArriving(""));
        first.Dispose();
        first.Dispose(); // a second time takes nothing from the other one
        Assert.IsTrue(arrival.Pending);
        Assert.IsFalse(arrival.IsArriving(@"C:\Docs\b.md"));
        second.Dispose();
        Assert.IsFalse(arrival.Pending);
    }

    // ---- the production code's order ----

    private static string Source => File.ReadAllText(Path.Combine(Repository.Root, "Dev", "Typedown.Core", "ViewModels", "FileViewModel.cs"));

    // A method's body, by its braces (the source has none in strings that do not pair up within these methods).
    private static string Body(string source, string signature)
    {
        var at = source.IndexOf(signature, StringComparison.Ordinal);
        Assert.IsTrue(at >= 0, signature);
        var open = source.IndexOf('{', at);
        var depth = 0;
        for (var i = open; i < source.Length; i++)
        {
            if (source[i] == '{') depth++;
            else if (source[i] == '}' && --depth == 0) return source.Substring(open, i - open + 1);
        }
        Assert.Fail("no end of " + signature);
        return null;
    }

    private static string WithoutComments(string code) => Regex.Replace(code, @"^\s*//.*$", "", RegexOptions.Multiline);

    private static int At(string code, string what, string where)
    {
        var at = code.IndexOf(what, StringComparison.Ordinal);
        Assert.IsTrue(at >= 0, $"{where}: no '{what}'");
        return at;
    }

    [TestMethod]
    public void An_open_takes_the_windows_path_and_hashes_only_after_the_backup_question_and_with_no_wait_before_the_text()
    {
        var body = WithoutComments(Body(Source, "private async Task<bool> LoadFileNow("));
        var begin = At(body, "using (arrival.Begin(path))", "LoadFileNow");
        var newTab = At(body, "TabsViewModel.BeginNewTab()", "LoadFileNow");
        var read = At(body, "await TextFileFormat.ReadAsync(path)", "LoadFileNow");
        var ask = At(body, "await CheckBackup(path, fileHash)", "LoadFileNow");
        var path = At(body, "FilePath = path;", "LoadFileNow");
        var applied = At(body, "ApplyLoadedState(backup ?? text", "LoadFileNow");
        Assert.IsTrue(begin < newTab && newTab < read && read < ask, "the arrival begins before the tab is made and covers the read and the question");
        Assert.IsTrue(ask < path && path < applied, "the window's path is set after the question, before the text");
        // Everything of the window that says which file this is: after the question.
        foreach (var assignment in new[] { "FileFormat = format;", "EditorViewModel.FileHash = fileHash;", "DiskHash = fileHash;" })
        {
            var at = At(body, assignment, "LoadFileNow");
            Assert.IsTrue(ask < at && at < applied, $"'{assignment}' between the question and the text");
        }
        var commit = body.Substring(ask + "await CheckBackup(path, fileHash)".Length, applied - ask);
        var afterPutAway = commit.Substring(commit.LastIndexOf("return false;", StringComparison.Ordinal) + 1);
        Assert.IsFalse(afterPutAway.Contains("await "), "no wait between the question's answer and the text in place:\n" + afterPutAway);
        // The arrival's block ends after the text is in place.
        var blockEnd = begin + Body(body.Substring(begin), "using (arrival.Begin(path))").Length;
        Assert.IsTrue(applied < blockEnd + "using (arrival.Begin(path))".Length + 8, "the text is put in place inside the arrival");
    }

    [TestMethod]
    public void A_new_document_takes_the_windows_path_only_after_its_backup_question()
    {
        var body = WithoutComments(Body(Source, "private async Task NewFileCore("));
        var begin = At(body, "using var arriving = arrival.Begin(null);", "NewFileCore");
        var ask = At(body, "await CheckBackup(null,", "NewFileCore");
        var path = At(body, "FilePath = null;", "NewFileCore");
        var applied = At(body, "ApplyLoadedState(", "NewFileCore");
        Assert.IsTrue(begin < ask && ask < path && path < applied);
        Assert.IsFalse(body.Substring(path, applied - path).Contains("await "), "no wait between the path and the text");
    }

    [TestMethod]
    public void Every_way_to_write_the_document_shown_looks_at_the_arrival()
    {
        var source = Source;
        foreach (var (signature, what) in new[]
        {
            ("private async void SaveFileTimerTick(", "the save timer"),
            ("public async Task<bool> AutoSaveFile()", "auto-save"),
            ("private async Task<bool> AutoBackupFile()", "the backup"),
            ("private async Task<bool> Save(bool alert = true, bool automatic = false)", "a save"),
        })
            StringAssert.Contains(WithoutComments(Body(source, signature)), "arrival.Pending", what);
        // The save looks before SaveCore, the backup before it writes or deletes one.
        var save = WithoutComments(Body(source, "private async Task<bool> Save(bool alert = true, bool automatic = false)"));
        Assert.IsTrue(At(save, "arrival.Pending", "Save") < At(save, "await SaveCore(", "Save"));
        var backup = WithoutComments(Body(source, "private async Task<bool> AutoBackupFile()"));
        Assert.IsTrue(At(backup, "arrival.Pending", "AutoBackupFile") < At(backup, "AutoBackup.Backup(", "AutoBackupFile"));
        Assert.IsTrue(At(backup, "arrival.Pending", "AutoBackupFile") < At(backup, "AutoBackup.DeleteBackup(", "AutoBackupFile"));
    }
}
