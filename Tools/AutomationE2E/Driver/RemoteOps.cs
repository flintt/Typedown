using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Automation;
using Newtonsoft.Json.Linq;

/// <summary>
/// RT13-RT17 (docs/remote-tree-design.md §3.6, §6 step 4): the side bar's operations on remote files with the real mouse
/// and keys - new file and folder, rename, delete, drags (a remote row onto a folder of its location; files from this
/// PC onto a remote folder), Save as remote. What is checked is what the server has afterwards (read directly).
/// </summary>
internal static partial class Program
{
    private static async Task<bool> DavExists(string path)
    {
        using var r = await DavSend("PROPFIND", path);
        return (int)r.StatusCode == 207;
    }

    private static async Task RowMenu(IntPtr window, string row, string entry)
    {
        await Click(window, await RowWhen(window, row), Mouse.Right);
        await Task.Delay(600);
        await ClickInPopup(window, await MenuEntry(window, entry));
    }

    /// <summary>
    /// RT13: a remote folder's menu: New file twice (Untitled.md, then Untitled (2).md - the first not replaced), New folder;
    /// each on the server, each in the tree.
    /// </summary>
    private static async Task RT13(List<string> notes)
    {
        using var c = await Session("e2e RT13");
        var run = Guid.NewGuid().ToString("N").Substring(0, 8);
        var local = await Open(c, Fixture($"rt13-{run}.md", "# RT13\n"));
        var windowId = await WindowIdOf(c, local);
        var window = await WindowOf(windowId, c);
        var top = $"e2e/rt13-{run}/";
        try
        {
            await DavFile(top + "sub/keep.md", "keep");
            await c.Call("test.window.navigate", new { windowId, route = "Main" });
            await RemoteSetup(c, windowId, "RT13 " + run, top);
            await TreeWhen(c, windowId, t => RowNames(t).Contains("sub"), "listed");
            await RowMenu(window, "sub", "TreeNewFileItem");
            Check(await Eventually(() => DavExists(top + "sub/Untitled.md"), 15000, 300), "a new file on the server");
            await TreeWhen(c, windowId, t => ((JArray)t["rows"]!).Any(r => (string?)r["name"] == "Untitled.md"), "and in the tree");
            await Task.Delay(1000);
            await RowMenu(window, "sub", "TreeNewFileItem");
            Check(await Eventually(() => DavExists(top + "sub/Untitled (2).md"), 15000, 300), "the second is Untitled (2).md");
            await RowMenu(window, "sub", "TreeNewFolderItem");
            Check(await Eventually(() => DavExists(top + "sub/New Folder/"), 15000, 300), "a new folder on the server");
            await TreeWhen(c, windowId, t => ((JArray)t["rows"]!).Any(r => (string?)r["name"] == "New Folder"), "and in the tree");
            Check(await DavText(top + "sub/keep.md") == "keep", "nothing else touched");
            notes.Add("shot: " + SideBarShot("RT13-new"));
        }
        finally
        {
            await RemoteCleanup(c, windowId, top, notes);
            try { await c.Call("document.close", new { documentId = local }); } catch { }
        }
    }

    /// <summary>
    /// RT14: rename in the tree (its menu, the name typed, Enter): the server has the new name with the same content and not
    /// the old one; a rename onto a name that is there says so and changes nothing; an open document renamed: its tab
    /// follows and its next save goes to the new name.
    /// </summary>
    private static async Task RT14(List<string> notes)
    {
        using var c = await Session("e2e RT14");
        var run = Guid.NewGuid().ToString("N").Substring(0, 8);
        var local = await Open(c, Fixture($"rt14-{run}.md", "# RT14\n"));
        var windowId = await WindowIdOf(c, local);
        var window = await WindowOf(windowId, c);
        var top = $"e2e/rt14-{run}/";
        try
        {
            await DavFile(top + "a.md", "# a\n");
            await DavFile(top + "b.md", "# b\n");
            await c.Call("test.window.navigate", new { windowId, route = "Main" });
            var (_, location) = await RemoteSetup(c, windowId, "RT14 " + run, top);
            await TreeWhen(c, windowId, t => RowNames(t).Contains("a.md"), "listed");
            async Task Rename(string row, string to)
            {
                await RowMenu(window, row, "TreeRenameItem");
                await Task.Delay(800);
                Chord("Ctrl+A");
                TypeText(to);
                Chord("Enter");
            }
            await Rename("a.md", "b.md");
            Check(await Eventually(() => Task.FromResult(FindNamed(window, "OK", ControlType.Button) != null || FindNamed(window, "Ok", ControlType.Button) != null), 10000), "a rename onto b.md is refused and said");
            await PressDialogButton(c, windowId, DialogButton.Close);
            Check(await DavText(top + "a.md") == "# a\n" && await DavText(top + "b.md") == "# b\n", "both unchanged");

            var id = await OpenRemoteByTree(c, windowId, window, $"remote:{location}/a.md", "a.md");
            await Rename("a.md", "renamed.md");
            Check(await Eventually(async () => await DavText(top + "renamed.md") == "# a\n" && !await DavExists(top + "a.md"), 15000, 300), "renamed on the server, the content the same");
            var doc = await RemoteDocWhen(c, windowId, d => (string?)d["remote"] == $"remote:{location}/renamed.md", "the open tab follows", 10000);
            Check(((string?)doc["tabTitle"] ?? "").Contains("renamed.md"), "its tab says the new name: " + doc["tabTitle"]);
            await TypeInto(c, id, "-edited");
            await SaveByKeys(c, windowId);
            Check(await Eventually(async () => (await DavText(top + "renamed.md"))?.Contains("edited") == true, 20000, 300), "its next save goes to the new name");
            Check(!await DavExists(top + "a.md"), "and not to the old one");
        }
        finally
        {
            try { await PressDialogButton(c, windowId, DialogButton.Close, 300); } catch { }
            await RemoteCleanup(c, windowId, top, notes);
            try { await c.Call("document.close", new { documentId = local }); } catch { }
        }
    }

    /// <summary>RT15: delete in the tree: asked first (Cancel deletes nothing); confirmed, gone from the server and the tree;
    /// an open document's cached copy kept; a folder deleted with what is in it.</summary>
    private static async Task RT15(List<string> notes)
    {
        using var c = await Session("e2e RT15");
        var run = Guid.NewGuid().ToString("N").Substring(0, 8);
        var local = await Open(c, Fixture($"rt15-{run}.md", "# RT15\n"));
        var windowId = await WindowIdOf(c, local);
        var window = await WindowOf(windowId, c);
        var top = $"e2e/rt15-{run}/";
        try
        {
            await DavFile(top + "gone.md", "# gone " + run + "\n");
            await DavFile(top + "dir/x.md", "x");
            await c.Call("test.window.navigate", new { windowId, route = "Main" });
            var (_, location) = await RemoteSetup(c, windowId, "RT15 " + run, top);
            await OpenRemoteByTree(c, windowId, window, $"remote:{location}/gone.md", "gone.md");
            var kept = (string)(await RemoteDoc(c, windowId))["kept"]!;
            await RowMenu(window, "gone.md", "TreeDeleteItem");
            await PressDialogButton(c, windowId, DialogButton.Close);
            await Task.Delay(1000);
            Check(await DavExists(top + "gone.md"), "Cancel deletes nothing");
            await RowMenu(window, "gone.md", "TreeDeleteItem");
            var (_, content) = await PressDialogButton(c, windowId, DialogButton.Primary);
            notes.Add("asked: " + content);
            Check((content ?? "").Contains("RT15 " + run), "the question names the server");
            Check(await Eventually(async () => !await DavExists(top + "gone.md"), 15000, 300), "deleted on the server");
            await TreeWhen(c, windowId, t => !RowNames(t).Contains("gone.md"), "and gone from the tree");
            Check(Directory.GetFiles(kept).Any(f => File.ReadAllText(f).Contains("# gone " + run)), "its cached copy kept");
            await RowMenu(window, "dir", "TreeDeleteItem");
            await PressDialogButton(c, windowId, DialogButton.Primary);
            Check(await Eventually(async () => !await DavExists(top + "dir/"), 15000, 300), "a folder deleted with what is in it");
        }
        finally
        {
            await RemoteCleanup(c, windowId, top, notes);
            try { await c.Call("document.close", new { documentId = local }); } catch { }
        }
    }

    /// <summary>
    /// RT16: drags. A remote file dragged with the mouse onto a folder of its location: moved there on the server. A file of
    /// this PC dragged onto a remote folder: a copy uploaded (the local file stays); dragged again: asked, Keep both makes
    /// "name (2).md".
    /// </summary>
    private static async Task RT16(List<string> notes)
    {
        using var c = await Session("e2e RT16");
        var run = Guid.NewGuid().ToString("N").Substring(0, 8);
        var local = await Open(c, Fixture($"rt16-{run}.md", "# RT16\n"));
        var windowId = await WindowIdOf(c, local);
        var window = await WindowOf(windowId, c);
        var top = $"e2e/rt16-{run}/";
        try
        {
            await DavFile(top + "m.md", "# move me\n");
            await DavFile(top + "target/t.md", "t");
            await c.Call("test.window.navigate", new { windowId, route = "Main" });
            await RemoteSetup(c, windowId, "RT16 " + run, top);
            await TreeWhen(c, windowId, t => RowNames(t).Contains("m.md") && RowNames(t).Contains("target"), "listed");
            await Drag(window, CenterOf(await RowWhen(window, "m.md")), CenterOf(await RowWhen(window, "target")), 16);
            Check(await Eventually(async () => await DavText(top + "target/m.md") == "# move me\n" && !await DavExists(top + "m.md"), 15000, 300), "the remote file moved into the folder on the server");

            var file = Fixture($"rt16-up-{run}.md", "# from this PC\n");
            var to = CenterOf(await RowWhen(window, "target"));
            await DragFiles(new[] { file }, to);
            Check(await Eventually(async () => await DavText(top + $"target/rt16-up-{run}.md") == "# from this PC\n", 15000, 300), "a file of this PC uploaded as a copy");
            Check(File.Exists(file), "the local file stays");
            await DragFiles(new[] { file }, CenterOf(await RowWhen(window, "target")));
            var (title, _) = await PressDialogButton(c, windowId, DialogButton.Secondary, 10000);
            notes.Add("asked: " + title);
            Check(await Eventually(() => DavExists(top + $"target/rt16-up-{run} (2).md"), 15000, 300), "Keep both: a second copy beside it");
        }
        finally
        {
            await RemoteCleanup(c, windowId, top, notes);
            try { await c.Call("document.close", new { documentId = local }); } catch { }
        }
    }

    /// <summary>
    /// RT27: the user's list, 74, on a remote tree - a remote file dragged with the mouse and let go over another remote
    /// file opens neither (the drag's release was taken for a click: on the row under the pointer, or on the dragged row,
    /// as a remote row's drag was never noted); the server is as it was. Let go over a folder: moved there, nothing opens.
    /// A click on a file afterwards opens it. After the move the rows on screen say what the tree's rows say (the row
    /// left showed the moved file's name, b.md, where the tree had c.md: jobs 1244, 1245). A remote folder dragged onto
    /// another moves into it on the server (folders could not be dragged at all), and the screen follows again.
    /// </summary>
    private static async Task RT27(List<string> notes)
    {
        using var c = await Session("e2e RT27");
        var run = Guid.NewGuid().ToString("N").Substring(0, 8);
        var local = await Open(c, Fixture($"rt27-{run}.md", "# RT27\n"));
        var windowId = await WindowIdOf(c, local);
        var window = await WindowOf(windowId, c);
        var top = $"e2e/rt27-{run}/";
        async Task<JArray> Docs() => (JArray)(await c.Call("document.list", new { windowId }))["documents"]!;
        async Task<bool> HasTab(string name) => (await Docs()).Any(d => ((string?)d["path"] ?? "").EndsWith(name));
        // The rows on screen (their texts, top to bottom) are the tree's rows (by name, every level shown).
        async Task ScreenAsTree(string what, string shot)
        {
            List<string> data = new(), screen = new();
            var same = await Eventually(async () =>
            {
                data = ((JArray)(await RemoteTree(c, windowId))["rows"]!).Select(r => (string?)r["name"] ?? "").Where(n => n.Length > 0).OrderBy(n => n, StringComparer.Ordinal).ToList();
                screen = ScreenRowTexts(window).OrderBy(n => n, StringComparer.Ordinal).ToList();
                return data.SequenceEqual(screen);
            }, 8000, 300);
            notes.Add($"{what}: the tree's rows {string.Join(", ", data)}; on screen {string.Join(", ", screen)}; " + Screenshot(shot));
            Check(same, $"{what}: the rows on screen say what the tree's rows say (tree: {string.Join(", ", data)}; screen: {string.Join(", ", screen)})");
        }
        try
        {
            await DavFile(top + "b.md", "# b\n");
            await DavFile(top + "c.md", "# c\n");
            await DavFile(top + "target/t.md", "t");
            await DavFile(top + "sub/s.md", "s");
            await c.Call("test.window.navigate", new { windowId, route = "Main" });
            await RemoteSetup(c, windowId, "RT27 " + run, top);
            await TreeWhen(c, windowId, t => RowNames(t).Contains("b.md") && RowNames(t).Contains("c.md") && RowNames(t).Contains("target") && RowNames(t).Contains("sub"), "listed");
            var tabs = (await Docs()).Count;
            async Task CheckNothingOpened(string what)
            {
                await Task.Delay(1500);
                notes.Add($"let go {what}: active {await ActiveDocument(c, windowId)} (the local one {local}); tabs {(await Docs()).Count}; the log: {string.Join(" | ", LogLines("side bar:").TakeLast(3))}; opens: {string.Join(" | ", LogLines("open in the current tab").TakeLast(3))}");
                Check(!await HasTab("b.md") && !await HasTab("c.md"), $"let go {what}: no tab opened b.md or c.md");
                Check(await ActiveDocument(c, windowId) == local && (await Docs()).Count == tabs, $"let go {what}: the tab shown is the same, none added");
            }
            // Held over c.md longer than the double-click time before it is let go; checked once the button is up.
            var heldOpened = false; string? heldActive = null;
            await Drag(window, CenterOf(await RowWhen(window, "b.md")), CenterOf(await RowWhen(window, "c.md")), 40, async () =>
            {
                await Task.Delay(2500);
                heldOpened = await HasTab("b.md") || await HasTab("c.md"); heldActive = await ActiveDocument(c, windowId);
                notes.Add("shot, over c.md, held: " + Screenshot("RT27-1-over-file"));
            });
            Check(!heldOpened && heldActive == local, $"held over c.md (the button down): nothing opened (shown {heldActive})");
            await CheckNothingOpened("over c.md");
            Check(await DavText(top + "b.md") == "# b\n" && await DavText(top + "c.md") == "# c\n", "the server is as it was");
            // A click after the drag opens as a click does.
            await Task.Delay(800);
            await Click(window, await RowWhen(window, "c.md"));
            Check(await Eventually(() => HasTab("c.md"), 15000, 300), "a click on c.md after the drag opens it");
            var shown = await ActiveDocument(c, windowId);
            var tabsNow = (await Docs()).Count;
            await Task.Delay(800);
            await Drag(window, CenterOf(await RowWhen(window, "b.md")), CenterOf(await RowWhen(window, "target")), 40, async () => { await Task.Delay(700); });
            Check(await Eventually(async () => await DavText(top + "target/b.md") == "# b\n" && !await DavExists(top + "b.md"), 15000, 300), "let go over the folder, b.md moves into it on the server");
            await Task.Delay(1500);
            notes.Add($"let go over the folder: active {await ActiveDocument(c, windowId)} (c.md's {shown}); tabs {(await Docs()).Count}; opens: {string.Join(" | ", LogLines("open in the current tab").TakeLast(3))}");
            Check(!await HasTab("b.md") && await ActiveDocument(c, windowId) == shown && (await Docs()).Count == tabsNow, "let go over the folder: nothing opened, the tab shown is the same");
            // After the move the tree's rows had c.md, the screen's row still said b.md (jobs 1244, 1245): what is on
            // screen is what the tree's rows say.
            await TreeWhen(c, windowId, t => RowNames(t).Contains("c.md") && !RowNames(t).Contains("b.md"), "c.md listed after the move, b.md not at the top", 20000);
            await ScreenAsTree("after the file's move", "RT27-2-after-move");

            // A remote folder dragged onto another folder: moved into it on the server, nothing opens.
            await Task.Delay(800);
            await Drag(window, CenterOf(await RowWhen(window, "sub")), CenterOf(await RowWhen(window, "target")), 40, async () => { await Task.Delay(700); });
            Check(await Eventually(async () => await DavText(top + "target/sub/s.md") == "s" && !await DavExists(top + "sub/s.md"), 15000, 300), "a remote folder let go over another folder moves into it on the server");
            await Task.Delay(1500);
            Check(!await HasTab("s.md") && await ActiveDocument(c, windowId) == shown && (await Docs()).Count == tabsNow, "the folder's move opened nothing");
            await TreeWhen(c, windowId, t => !RowNames(t).Contains("sub"), "sub not at the top after its move", 20000);
            await ScreenAsTree("after the folder's move", "RT27-3-after-folder-move");
        }
        finally
        {
            await RemoteCleanup(c, windowId, top, notes);
            foreach (var d in await Docs())
                if ((string?)d["documentId"] != local && (((string?)d["path"] ?? "").EndsWith("b.md") || ((string?)d["path"] ?? "").EndsWith("c.md"))) try { await c.Call("document.close", new { documentId = (string)d["documentId"]! }); } catch { }
            try { await c.Call("document.close", new { documentId = local }); } catch { }
        }
    }

    /// <summary>
    /// RT17: File > Save as Remote…: a local document saved into a remote folder (the dialog: the location, a folder
    /// entered, the name): the server has its text, the tab is that remote document from then on (its next save goes
    /// there); a name that is there is refused.
    /// </summary>
    private static async Task RT17(List<string> notes)
    {
        using var c = await Session("e2e RT17");
        var run = Guid.NewGuid().ToString("N").Substring(0, 8);
        var local = await Open(c, Fixture($"rt17-{run}.md", "# RT17 " + run + "\n"));
        var windowId = await WindowIdOf(c, local);
        var window = await WindowOf(windowId, c);
        var top = $"e2e/rt17-{run}/";
        try
        {
            await DavFile(top + "docs/old.md", "old");
            await c.Call("test.window.navigate", new { windowId, route = "Main" });
            var (_, location) = await RemoteSetup(c, windowId, "RT17 " + run, top);
            await c.Call("document.focus", new { documentId = local });
            await ClickInPopup(window, await MenuEntry(window, "MenuBarFileItem", "SaveAsRemoteItem"));
            AutomationElement? folder = null;
            Check(await Eventually(() => Task.FromResult((folder = FindAnywhereInHost(window, "RemoteSaveFolder-docs")) != null), 15000), "the dialog lists the location's folders");
            await Click(window, folder!);
            await Task.Delay(1500);
            var nameBox = await WaitForAnywhere(window, "RemoteSaveName", 5000);
            ((ValuePattern)nameBox.GetCurrentPattern(ValuePattern.Pattern)).SetValue("saved.md");
            await Click(window, await WaitForAnywhere(window, "RemoteSaveSave", 5000));
            Check(await Eventually(async () => (await DavText(top + "docs/saved.md"))?.Contains("# RT17 " + run) == true, 20000, 300), "the server has the document");
            var doc = await RemoteDocWhen(c, windowId, d => (string?)d["remote"] == $"remote:{location}/docs/saved.md", "the tab is the remote document now", 10000);
            notes.Add("after Save as remote: " + doc["tabTitle"] + " | " + doc["status"]);
            await TypeInto(c, local, "-more");
            await SaveByKeys(c, windowId);
            Check(await Eventually(async () => (await DavText(top + "docs/saved.md"))?.Contains("more") == true, 20000, 300), "its next save goes there");
        }
        finally
        {
            await RemoteCleanup(c, windowId, top, notes);
            try { await c.Call("document.close", new { documentId = local }); } catch { }
        }
    }
}
