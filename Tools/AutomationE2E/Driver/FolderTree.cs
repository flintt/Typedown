using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Automation;
using Newtonsoft.Json.Linq;

/// <summary>
/// FT02: a folder in the file tree is shown as a folder after the tree's root changed. A reader saw a folder listed as a
/// file (a file's icon, no arrow, nothing opened on a click) in the folder above the one they had been in: the listing
/// knew it was a folder, the row did not. Here the root goes from a folder of files up to a folder of folders, and back
/// and forth between the two, and every folder row the tree shows must be one that expands.
/// </summary>
internal static partial class Program
{
    private static async Task FT02(List<string> notes)
    {
        using var c = await Session("e2e FT02");
        var top = Path.Combine(fixtures, "ft02");
        var folders = Path.Combine(top, "folders");
        // Twenty folders, each with a Markdown file (so each has children to expand to); the first holds twenty files.
        for (var i = 0; i < 20; i++)
        {
            var dir = Path.Combine(folders, $"dir-{i:00}");
            Directory.CreateDirectory(dir);
            File.WriteAllText(Path.Combine(dir, "inner.md"), "# inner\n");
        }
        var files = Path.Combine(folders, "dir-00");
        for (var i = 0; i < 20; i++) File.WriteAllText(Path.Combine(files, $"file-{i:00}.md"), $"# file {i}\n");
        var doc = await Open(c, Fixture("ft02.md", "# FT02\n"));
        var windowId = await WindowIdOf(c, doc);
        var window = await WindowOf(windowId, c);
        async Task<bool> RootIs(string folder) => await Eventually(async () => SamePath((string?)(await FolderState(c, windowId))["root"], folder), 5000);

        // The tree's rows now: each name and whether it expands (a folder's row has children; a file's is a leaf).
        async Task<List<(string Name, bool Leaf)>> Rows(string expectPrefix)
        {
            List<(string, bool)> rows = new();
            for (var i = 0; i < 30; i++)
            {
                await Task.Delay(200);
                rows = Deep.All(AutomationElement.FromHandle(window), new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.TreeItem))
                    .Cast<AutomationElement>()
                    .Select(e =>
                    {
                        var leaf = !e.TryGetCurrentPattern(ExpandCollapsePattern.Pattern, out var p)
                            || ((ExpandCollapsePattern)p).Current.ExpandCollapseState == ExpandCollapseState.LeafNode;
                        // The row's own name is its item's type; the name shown is its text.
                        var text = e.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Text));
                        return (text?.Current.Name ?? e.Current.Name, leaf);
                    }).ToList();
                if (rows.Count > 0 && rows.All(r => r.Item1.StartsWith(expectPrefix) || r.Item1.EndsWith(".md"))) break;
            }
            return rows;
        }

        async Task CheckFolders(string what)
        {
            var rows = await Rows("dir-");
            var shown = rows.Where(r => r.Name.StartsWith("dir-")).ToList();
            notes.Add($"{what}: {rows.Count} rows, {shown.Count(r => r.Leaf)} folders shown as leaves");
            Check(shown.Count >= 5, $"{what}: the folders are listed ({string.Join(", ", rows.Select(r => r.Name))})");
            var wrong = shown.Where(r => r.Leaf).Select(r => r.Name).ToList();
            Check(wrong.Count == 0, $"{what}: every folder row expands; shown as a file: {string.Join(", ", wrong)}");
        }

        try
        {
            Check((bool)(await c.Call("test.folder.open", new { windowId, path = files }))["opened"]!, "the folder of files opens");
            Check(await RootIs(files), "the tree is rooted at the folder of files");
            var fileRows = await Rows("file-");
            notes.Add($"the folder of files: {fileRows.Count} rows");

            // Up a level, with the arrow, as the reader went.
            await Click(window, await WaitFor(window, "FolderUpButton"));
            Check(await RootIs(folders), "the up arrow goes to the folder of folders");
            await CheckFolders("after the up arrow");

            // Back and forth a few times: the rows are reused each time the root changes.
            for (var round = 1; round <= 3; round++)
            {
                Check((bool)(await c.Call("test.folder.open", new { windowId, path = files }))["opened"]!, "the folder of files opens again");
                Check(await RootIs(files), "the tree is rooted at the folder of files again");
                await Rows("file-");
                Check((bool)(await c.Call("test.folder.open", new { windowId, path = folders }))["opened"]!, "the folder of folders opens");
                Check(await RootIs(folders), "the tree is rooted at the folder of folders");
                await CheckFolders($"round {round}");
            }
        }
        finally
        {
            try { await c.Call("document.close", new { documentId = doc }); } catch { }
        }
    }
    /// <summary>
    /// FT03: the same after the other ways a folder's row comes about: a big folder expanded and the root changed under
    /// it, a folder moved in while the tree shows the root (a sync client fetching it), and one made under a temporary
    /// name and renamed (how a sync client usually writes it). Each folder made here has a file in it, so its row expands.
    /// </summary>
    private static async Task FT03(List<string> notes)
    {
        using var c = await Session("e2e FT03");
        var top = Path.Combine(fixtures, "ft03");
        if (Directory.Exists(top)) Directory.Delete(top, true);
        var root = Path.Combine(top, "root");
        var outside = Path.Combine(top, "outside");
        for (var i = 0; i < 8; i++)
        {
            Directory.CreateDirectory(Path.Combine(root, $"dir-{i:00}"));
            File.WriteAllText(Path.Combine(root, $"dir-{i:00}", "inner.md"), "# inner\n");
        }
        var big = Path.Combine(root, "big");
        Directory.CreateDirectory(big);
        for (var i = 0; i < 30; i++) File.WriteAllText(Path.Combine(big, $"file-{i:00}.md"), $"# file {i}\n");
        Directory.CreateDirectory(outside);
        File.WriteAllText(Path.Combine(outside, "keep.md"), "# keep\n");
        var doc = await Open(c, Fixture("ft03.md", "# FT03\n"));
        var windowId = await WindowIdOf(c, doc);
        var window = await WindowOf(windowId, c);
        async Task<bool> RootIs(string folder) => await Eventually(async () => SamePath((string?)(await FolderState(c, windowId))["root"], folder), 5000);

        List<(string Name, bool Leaf, AutomationElement Row)> Rows() =>
            Deep.All(AutomationElement.FromHandle(window), new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.TreeItem))
                .Cast<AutomationElement>()
                .Select(e =>
                {
                    var leaf = !e.TryGetCurrentPattern(ExpandCollapsePattern.Pattern, out var p)
                        || ((ExpandCollapsePattern)p).Current.ExpandCollapseState == ExpandCollapseState.LeafNode;
                    var text = e.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Text));
                    return (text?.Current.Name ?? e.Current.Name, leaf, e);
                }).ToList();

        // Every row named like a folder made here expands; the names expected are all there.
        async Task CheckFolders(string what, params string[] expected)
        {
            List<(string Name, bool Leaf, AutomationElement Row)> rows = new();
            for (var i = 0; i < 40; i++)
            {
                await Task.Delay(200);
                rows = Rows();
                if (expected.All(n => rows.Any(r => r.Name == n)) && rows.Where(r => r.Name.StartsWith("dir-") || expected.Contains(r.Name)).All(r => !r.Leaf)) break;
            }
            var wrong = rows.Where(r => (r.Name.StartsWith("dir-") || expected.Contains(r.Name)) && r.Leaf).Select(r => r.Name).ToList();
            notes.Add($"{what}: {rows.Count} rows, shown as files: {string.Join(", ", wrong)}");
            var missing = expected.Where(n => !rows.Any(r => r.Name == n)).ToList();
            if (missing.Count > 0)
            {
                // The side bar's items behind the rows: missing there too (the watcher), or only from the rows (the tree view).
                var items = (JArray)(await c.Call("test.remote.tree", new { windowId }))["rows"]!;
                notes.Add($"{what}: the folder pane's items {string.Join(", ", items.Select(r => $"{r["depth"]}:{r["name"]}"))}; the log: {string.Join(" | ", LogLines("folder pane:").TakeLast(6))}");
            }
            Check(missing.Count == 0, $"{what}: listed ({string.Join(", ", missing)} missing; rows {string.Join(", ", rows.Select(r => r.Name))})");
            Check(wrong.Count == 0, $"{what}: every folder row expands; shown as a file: {string.Join(", ", wrong)}");
        }

        try
        {
            Check((bool)(await c.Call("test.folder.open", new { windowId, path = root }))["opened"]!, "the root opens");
            Check(await RootIs(root), "the tree is rooted there");
            await CheckFolders("at first", "big", "dir-00");

            // The big folder expanded: its thirty files are rows of the tree now. Then up and back, and once more.
            var bigRow = Rows().First(r => r.Name == "big").Row;
            ((ExpandCollapsePattern)bigRow.GetCurrentPattern(ExpandCollapsePattern.Pattern)).Expand();
            Check(await Eventually(async () => { await Task.CompletedTask; return Rows().Count(r => r.Name.StartsWith("file-")) > 5; }, 5000), "the big folder's files are shown");
            await Click(window, await WaitFor(window, "FolderUpButton"));
            Check(await RootIs(top), "up to the folder above");
            await CheckFolders("up from the expanded folder", "root", "outside");
            Check((bool)(await c.Call("test.folder.open", new { windowId, path = root }))["opened"]!, "the root opens again");
            Check(await RootIs(root), "back at the root");
            await CheckFolders("back at the root", "big", "dir-00");
            // Folded again, so the rows below it are in view (the tree makes rows only for what is shown).
            var bigAgain = Rows().FirstOrDefault(r => r.Name == "big").Row;
            if (bigAgain != null && bigAgain.TryGetCurrentPattern(ExpandCollapsePattern.Pattern, out var fold)) ((ExpandCollapsePattern)fold).Collapse();
            Check(await Eventually(async () => { await Task.CompletedTask; return !Rows().Any(r => r.Name.StartsWith("file-")); }, 5000), "the big folder folds");

            // A folder with a file in it moved in from outside while the tree shows the root.
            var fetched = Path.Combine(outside, "fetched");
            Directory.CreateDirectory(fetched);
            File.WriteAllText(Path.Combine(fetched, "a.md"), "# a\n");
            Directory.Move(fetched, Path.Combine(root, "fetched"));
            await CheckFolders("a folder moved in", "fetched");

            // Made under a temporary name with its file, then renamed.
            var temp = Path.Combine(root, "~sync-tmp");
            Directory.CreateDirectory(temp);
            File.WriteAllText(Path.Combine(temp, "b.md"), "# b\n");
            await Task.Delay(300);
            Directory.Move(temp, Path.Combine(root, "synced"));
            await CheckFolders("a folder renamed from a temporary name", "synced");

            // Its attributes touched, as a sync client marks what it has fetched.
            var synced = new DirectoryInfo(Path.Combine(root, "synced"));
            synced.Attributes |= FileAttributes.Archive;
            synced.Attributes |= FileAttributes.NotContentIndexed;
            await CheckFolders("a folder's attributes changed", "synced", "fetched");

            // Up and back with all of that there.
            await Click(window, await WaitFor(window, "FolderUpButton"));
            Check(await RootIs(top), "up again");
            Check((bool)(await c.Call("test.folder.open", new { windowId, path = root }))["opened"]!, "the root opens once more");
            Check(await RootIs(root), "back at the root once more");
            await CheckFolders("back again", "big", "fetched", "synced", "dir-00");
        }
        finally
        {
            try { await c.Call("document.close", new { documentId = doc }); } catch { }
        }
    }
    /// <summary>
    /// FT04: what a reader did (2026-10-17): a file opened in top/Repo/docs (a folder of forty files), the tree following
    /// it to docs, and at once the root two levels up (the start-up's last folder, 2 ms later in their log); Repo
    /// expanded there, docs was shown as a file. Again with the two roots set straight after each other, and with time
    /// between them. Run on its own: the tree must still follow the file (no folder opened before in the window).
    /// </summary>
    private static async Task FT04(List<string> notes)
    {
        using var c = await Session("e2e FT04");
        var top = Path.Combine(fixtures, "ft04");
        if (Directory.Exists(top)) Directory.Delete(top, true);
        var repo = Path.Combine(top, "Repo");
        var docs = Path.Combine(repo, "docs");
        Directory.CreateDirectory(docs);
        for (var i = 0; i < 40; i++) File.WriteAllText(Path.Combine(docs, $"{i:00}-spec.md"), $"# spec {i}\n");
        foreach (var name in new[] { "alpha", "beta", "deno", "zeta" })
        {
            Directory.CreateDirectory(Path.Combine(repo, name));
            File.WriteAllText(Path.Combine(repo, name, "x.md"), "# x\n");
        }
        foreach (var name in new[] { "Books", "Notes" })
        {
            Directory.CreateDirectory(Path.Combine(top, name));
            File.WriteAllText(Path.Combine(top, name, "y.md"), "# y\n");
        }
        // The folder pane open, as the reader had it, before the file (the tree is made with the pane).
        var firstWindow = await FirstWindowId(c);
        await c.Call("test.settings.set", new { windowId = firstWindow, name = "SidePaneIndex", value = 0 });
        await c.Call("test.settings.set", new { windowId = firstWindow, name = "SidePaneOpen", value = true });
        await Task.Delay(500);
        var doc = await Open(c, Path.Combine(docs, "01-spec.md"));
        var windowId = await WindowIdOf(c, doc);
        var window = await WindowOf(windowId, c);
        async Task<bool> RootIs(string folder) => await Eventually(async () => SamePath((string?)(await FolderState(c, windowId))["root"], folder), 5000);

        List<(string Name, bool Leaf, AutomationElement Row)> Rows() =>
            Deep.All(AutomationElement.FromHandle(window), new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.TreeItem))
                .Cast<AutomationElement>()
                .Select(e =>
                {
                    var leaf = !e.TryGetCurrentPattern(ExpandCollapsePattern.Pattern, out var p)
                        || ((ExpandCollapsePattern)p).Current.ExpandCollapseState == ExpandCollapseState.LeafNode;
                    var text = e.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Text));
                    return (text?.Current.Name ?? e.Current.Name, leaf, e);
                }).ToList();

        // Repo expanded (as the reader clicked its arrow) and its rows read: docs and the other folders must expand.
        async Task CheckRepo(string what)
        {
            Check(await Eventually(async () => { await Task.CompletedTask; return Rows().Any(r => r.Name == "Repo"); }, 5000), $"{what}: Repo is listed");
            var repoRow = Rows().First(r => r.Name == "Repo").Row;
            var pattern = (ExpandCollapsePattern)repoRow.GetCurrentPattern(ExpandCollapsePattern.Pattern);
            if (pattern.Current.ExpandCollapseState != ExpandCollapseState.Expanded) pattern.Expand();
            List<(string Name, bool Leaf, AutomationElement Row)> rows = new();
            for (var i = 0; i < 30; i++)
            {
                await Task.Delay(200);
                rows = Rows();
                if (rows.Any(r => r.Name == "docs") && rows.Where(r => r.Name is "docs" or "alpha" or "beta" or "deno" or "zeta").All(r => !r.Leaf)) break;
            }
            var wrong = rows.Where(r => r.Name is "docs" or "alpha" or "beta" or "deno" or "zeta" or "Books" or "Notes" or "Repo" && r.Leaf).Select(r => r.Name).ToList();
            notes.Add($"{what}: {string.Join(", ", rows.Select(r => r.Name + (r.Leaf ? "(leaf)" : "")))}");
            Check(rows.Any(r => r.Name == "docs"), $"{what}: docs is listed under Repo");
            Check(wrong.Count == 0, $"{what}: every folder row expands; shown as a file: {string.Join(", ", wrong)}");
            pattern.Collapse();
            await Task.Delay(300);
        }

        try
        {
            var state = await FolderState(c, windowId);
            notes.Add($"at the start: root {state["root"]}, explicit {state["explicit"]}, pane open {state["paneOpen"]}");
            // The tree follows the file to docs - or, after a case that opened a folder in this window, docs opened as
            // the root, which leaves the same rows behind.
            if (!await RootIs(docs))
            {
                notes.Add("the tree no longer follows files in this window: docs opened as the root");
                Check((bool)(await c.Call("test.folder.open", new { windowId, path = docs }))["opened"]!, "docs opens");
                Check(await RootIs(docs), "the tree is rooted at docs");
            }
            // Straight two levels up from the root's menu, as the reader went (the folders above, the second one).
            var menu = ((JArray)(await c.Call("test.folder.menu", new { windowId }))["entries"]!).ToList();
            var entry = menu.FirstOrDefault(e => SamePath((string?)e["path"], top)) ?? throw new CaseFailed("the root's menu has no entry for the top folder: " + string.Join(", ", menu.Select(e => $"{e["id"]}={e["path"]}")));
            await Click(window, await WaitFor(window, "FolderRootButton"));
            await Task.Delay(600);
            await ClickInPopup(window, await MenuEntry(window, (string)entry["id"]!));
            Check(await RootIs(top), "the tree is rooted two levels up");
            await CheckRepo("straight after the file");

            for (var round = 1; round <= 3; round++)
            {
                // docs as the root and its forty files shown, then the top at once, or after a moment.
                Check((bool)(await c.Call("test.folder.open", new { windowId, path = docs }))["opened"]!, "docs opens");
                Check(await RootIs(docs), "rooted at docs");
                if (round == 2) await Task.Delay(1500);
                Check((bool)(await c.Call("test.folder.open", new { windowId, path = top }))["opened"]!, "the top opens");
                Check(await RootIs(top), "rooted at the top");
                await CheckRepo($"round {round}{(round == 2 ? " (docs shown first)" : "")}");
            }
        }
        finally
        {
            try { await c.Call("document.close", new { documentId = doc }); } catch { }
        }
    }
}

/// <summary>
/// FT05: a file of the tree dragged onto a folder of the tree with the real mouse moves into it, and the drag opens
/// nothing. The release a drag's start brings was taken for a click: the dragged file opened half a second into the
/// drag, the tree was rebuilt under it and the drag died - no move (found by DS13, 2026-12-08); and the drag's file was
/// put in after its handler had returned, so a folder had nothing to take.
/// </summary>
internal static partial class Program
{
    private static async Task FT05(List<string> notes)
    {
        using var c = await Session("e2e FT05");
        var run = Guid.NewGuid().ToString("N").Substring(0, 8);
        var top = Path.Combine(fixtures, $"ft05-{run}");
        var inside = Path.Combine(top, $"inside-{run}");
        Directory.CreateDirectory(inside);
        var file = Path.Combine(top, $"ft05-{run}-moved.md");
        File.WriteAllText(file, "# FT05 moved\n\ndragged into the folder\n");
        File.WriteAllText(Path.Combine(top, $"ft05-{run}-stays.md"), "# FT05 stays\n");
        var id = await Open(c, Fixture($"ft05-{run}.md", "# FT05\n\nthe document shown\n"));
        var windowId = await WindowIdOf(c, id);
        var window = await WindowOf(windowId, c);
        async Task<JArray> Docs() => (JArray)(await c.Call("document.list", new { windowId }))["documents"]!;
        try
        {
            Check((bool)(await c.Call("test.folder.open", new { windowId, path = top }))["opened"]!, "the folder opens in the tree");
            await CloseFolderSearch(window);
            await c.Call("window.setView", new { windowId, sidePane = new { open = true, page = "files" } });
            AutomationElement? RowOf(string part) => Deep.All(AutomationElement.FromHandle(window), new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.TreeItem))
                .Cast<AutomationElement>().FirstOrDefault(e => (e.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Text))?.Current.Name ?? e.Current.Name).Contains(part));
            AutomationElement? from = null, to = null;
            Check(await Eventually(() => Task.FromResult((from = RowOf($"ft05-{run}-moved")) != null && (to = RowOf($"inside-{run}")) != null), 10000), "the file's and the folder's rows are in the tree");
            var shownBefore = (string?)(await Docs()).FirstOrDefault(d => (bool?)d["active"] == true)?["path"];
            // Slowly, as a hand drags: the open a click would make comes after the double-click time, inside the drag.
            await Drag(window, CenterOf(from!), CenterOf(to!), 40, async () => { await Task.Delay(1200); notes.Add("shot, over the folder: " + Screenshot("FT05-1-over-folder")); });
            var target = Path.Combine(inside, Path.GetFileName(file));
            var moved = await Eventually(() => Task.FromResult(File.Exists(target) && !File.Exists(file)), 8000);
            notes.Add($"after the drop: in the folder {File.Exists(target)}, where it was {File.Exists(file)}; the log: {string.Join(" | ", LogLines("side bar:").TakeLast(4))}");
            Check(!(await Docs()).Any(d => ((string?)d["path"] ?? "").Contains($"ft05-{run}-moved")), "the drag opened nothing: no tab for the dragged file");
            Check((string?)(await Docs()).FirstOrDefault(d => (bool?)d["active"] == true)?["path"] == shownBefore, "the document shown is the same");
            Check(moved, "dropped on the folder, the file moves into it");
            // A click after the drag opens as a click does.
            await Task.Delay(800);
            await Click(window, RowOf($"ft05-{run}-stays")!);
            Check(await Eventually(async () => (await Docs()).Any(d => ((string?)d["path"] ?? "").Contains($"ft05-{run}-stays")), 5000), "a click on a row after the drag opens it, as always");
        }
        finally
        {
            foreach (var d in await Docs())
                if (((string?)d["path"] ?? "").Contains($"ft05-{run}")) try { await c.Call("document.close", new { documentId = (string)d["documentId"]! }); } catch { }
            try { await c.Call("document.close", new { documentId = id }); } catch { }
        }
    }
    /// <summary>
    /// FT07: the user's list, 74 - a file of the tree dragged with the real mouse and let go over another file opened that
    /// other file in the current tab (the drop refused, the release that ended the drag was taken for a click on the row
    /// under the pointer). Let go over a file, over the tree's empty space below its rows, and over a folder (it moves
    /// there): after the double-click time the tab shown is still the same, no tab has either file, the files are as they
    /// were; a folder's row dragged over a file the same (it starts no drag: pressed on the folder, let go on the file) (the user: "when
    /// working with a folder"); and so while it is held there, before it is let go (the user, later: it opens with the button still down).
    /// Then a click on a file still opens it in the current tab (a second click on another file replaces it), and a
    /// double click opens one in a tab of its own.
    /// </summary>
    private static async Task FT07(List<string> notes)
    {
        using var c = await Session("e2e FT07");
        var run = Guid.NewGuid().ToString("N").Substring(0, 8);
        var top = Path.Combine(fixtures, $"ft07-{run}");
        var inside = Path.Combine(top, $"inside-{run}");
        Directory.CreateDirectory(inside);
        // A folder dragged too (the user: "when working with a folder"), over a file.
        var fold = Path.Combine(top, $"fold-{run}");
        Directory.CreateDirectory(fold);
        File.WriteAllText(Path.Combine(fold, $"ft07-{run}-f.md"), "# FT07 f\n");
        string N(string x) => $"ft07-{run}-{x}.md";
        foreach (var x in new[] { "b", "c", "d", "e" }) File.WriteAllText(Path.Combine(top, N(x)), $"# FT07 {x}\n");
        var a = Path.Combine(top, N("a"));
        File.WriteAllText(a, "# FT07 a\n\nthe document shown\n");
        var id = await Open(c, a);
        var windowId = await WindowIdOf(c, id);
        var window = await WindowOf(windowId, c);
        async Task<JArray> Docs() => (JArray)(await c.Call("document.list", new { windowId }))["documents"]!;
        async Task<string?> Active() => (string?)(await Docs()).FirstOrDefault(d => (bool?)d["active"] == true)?["path"];
        async Task<bool> HasTab(string x) => (await Docs()).Any(d => ((string?)d["path"] ?? "").EndsWith(N(x)));
        // A tab with any of the case's files but a.md.
        async Task<bool> AnyOpened() => (await Docs()).Any(d => ((string?)d["path"] ?? "").Contains($"ft07-{run}") && !((string?)d["path"] ?? "").EndsWith(N("a")));
        Dictionary<string, string?> Files() => Directory.GetFiles(top, "*", SearchOption.AllDirectories).ToDictionary(f => Path.GetRelativePath(top, f), f => (string?)File.ReadAllText(f));
        string Show(Dictionary<string, string?> files) => string.Join(", ", files.Keys.OrderBy(k => k));
        try
        {
            Check((bool)(await c.Call("test.folder.open", new { windowId, path = top }))["opened"]!, "the folder opens in the tree");
            await CloseFolderSearch(window);
            await c.Call("window.setView", new { windowId, sidePane = new { open = true, page = "files" } });
            AutomationElement? RowOf(string part) => Deep.All(AutomationElement.FromHandle(window), new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.TreeItem))
                .Cast<AutomationElement>().FirstOrDefault(e => (e.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Text))?.Current.Name ?? e.Current.Name).Contains(part));
            Check(await Eventually(() => Task.FromResult(RowOf(N("e")) != null && RowOf($"inside-{run}") != null), 10000), "the files' and the folder's rows are in the tree");
            Check((await Active())?.EndsWith(N("a")) == true, "a.md is shown");
            var tabs = (await Docs()).Count;

            // Each drag slow, as a hand drags (the open a click would make comes after the double-click time), held over
            // where it is let go; then longer than the double-click time.
            async Task DragAndCheck(string row, string what, Func<(int X, int Y)> to, string shot, bool moves)
            {
                var before = Files();
                // Held there longer than the double-click time and a second before it is let go: the user saw the file
                // under the pointer open while the button was still down. What it was then is checked once the button is
                // up (a failure while held would leave it down).
                string? heldActive = null; var heldTabs = 0; var heldOpened = false;
                await DragFromRow(window, CenterOf(RowOf(row)!), to, 40, async () =>
                {
                    await Task.Delay(2500);
                    heldActive = await Active(); heldTabs = (await Docs()).Count; heldOpened = await AnyOpened();
                    notes.Add($"shot, {what}, held: " + Screenshot(shot));
                });
                notes.Add($"held {what}: active {heldActive}; tabs {heldTabs}; a file opened {heldOpened}; the log: {string.Join(" | ", LogLines("side bar:").TakeLast(3))}; opens: {string.Join(" | ", LogLines("open in the current tab").TakeLast(3))}");
                Check(!heldOpened && heldActive?.EndsWith(N("a")) == true && heldTabs == tabs, $"held {what} (the button down): nothing opened (shown: {heldActive}, tabs {heldTabs})");
                await Task.Delay(1500);
                var after = Files();
                notes.Add($"let go {what}: active {await Active()}; tabs {(await Docs()).Count}; files {Show(after)}; the log: {string.Join(" | ", LogLines("side bar:").TakeLast(3))}; opens: {string.Join(" | ", LogLines("open in the current tab").TakeLast(3))}");
                Check(!await AnyOpened(), $"let go {what}: no tab opened any of the files");
                Check((await Active())?.EndsWith(N("a")) == true, $"let go {what}: the tab shown is still a.md (shown: {await Active()})");
                Check((await Docs()).Count == tabs, $"let go {what}: no tab added");
                if (!moves)
                    Check(before.Count == after.Count && before.All(kv => after.TryGetValue(kv.Key, out var t) && t == kv.Value), $"let go {what}: the files are as they were ({Show(after)})");
            }
            await DragAndCheck(N("b"), "b.md over c.md", () => CenterOf(RowOf(N("c"))!), "FT07-1-over-file", false);
            (int, int) Below() { var last = RowOf(N("e"))!.Current.BoundingRectangle; return ((int)(last.Left + last.Width / 2), (int)(last.Bottom + last.Height * 2.5)); }
            await DragAndCheck(N("b"), "b.md below the rows", Below, "FT07-2-below-rows", false);
            // A folder's row: its press opens or closes it (the rows below move), so where it goes is found after the press.
            // It starts no drag: the button went down on the folder and up on c.md - c.md opened (the user's list, 74).
            await DragAndCheck($"fold-{run}", "a folder over c.md", () => CenterOf(RowOf(N("c"))!), "FT07-3-folder-over-file", false);
            await DragAndCheck(N("b"), "b.md over a folder", () => CenterOf(RowOf($"inside-{run}")!), "FT07-4-over-folder", true);
            Check(await Eventually(() => Task.FromResult(File.Exists(Path.Combine(inside, N("b"))) && !File.Exists(Path.Combine(top, N("b")))), 8000), "let go over the folder, b.md moves into it");

            // A folder's click opens or closes it, as it always did; a double click leaves it as it was (opened and closed).
            ExpandCollapseState? StateOf(string part) => RowOf(part) is { } r && r.TryGetCurrentPattern(ExpandCollapsePattern.Pattern, out var p) ? ((ExpandCollapsePattern)p).Current.ExpandCollapseState : null;
            bool IsOpen(ExpandCollapseState? s) => s == ExpandCollapseState.Expanded || s == ExpandCollapseState.PartiallyExpanded;
            var folderRow = $"fold-{run}";
            await Task.Delay(800);
            var was = IsOpen(StateOf(folderRow));
            await Click(window, RowOf(folderRow)!);
            Check(await Eventually(() => Task.FromResult(IsOpen(StateOf(folderRow)) != was), 3000), $"a click on a folder {(was ? "closes" : "opens")} it");
            await Task.Delay(800);
            await Click(window, RowOf(folderRow)!);
            Check(await Eventually(() => Task.FromResult(IsOpen(StateOf(folderRow)) == was), 3000), $"a second click {(was ? "opens" : "closes")} it again");
            await Task.Delay(800);
            await Click(window, RowOf(folderRow)!, Mouse.Left, 2);
            await Task.Delay(1200);
            notes.Add($"folder: open at first {was}; after a double click {IsOpen(StateOf(folderRow))}");
            Check(IsOpen(StateOf(folderRow)) == was, "a double click on a folder leaves it as it was (opened and closed again)");
            Check(!await AnyOpened() && (await Active())?.EndsWith(N("a")) == true, "the folder's clicks open no file");

            // A folder dragged onto another folder moves into it (the user's list, 74: folders could not be dragged at all).
            await Task.Delay(800);
            await DragAndCheck(folderRow, "a folder over a folder", () => CenterOf(RowOf($"inside-{run}")!), "FT07-5-folder-over-folder", true);
            var foldMoved = Path.Combine(inside, $"fold-{run}");
            Check(await Eventually(() => Task.FromResult(Directory.Exists(foldMoved) && !Directory.Exists(fold) && File.Exists(Path.Combine(foldMoved, $"ft07-{run}-f.md"))), 8000), "let go over the folder, the folder moves into it with its file");
            // Not into itself, nor into a folder inside it: the drop is refused, nothing moves.
            await Task.Delay(800);
            if (!IsOpen(StateOf($"inside-{run}")) && RowOf($"inside-{run}")!.TryGetCurrentPattern(ExpandCollapsePattern.Pattern, out var ip)) ((ExpandCollapsePattern)ip).Expand();
            Check(await Eventually(() => Task.FromResult(RowOf(folderRow) != null), 8000), "the folder moved shows inside the other");
            var insideOpen = IsOpen(StateOf($"inside-{run}"));
            await DragAndCheck($"inside-{run}", "a folder over a folder inside it", () => CenterOf(RowOf(folderRow)!), "FT07-6-folder-into-its-own", false);
            Check(Directory.Exists(foldMoved) && Directory.Exists(inside) && !Directory.Exists(Path.Combine(foldMoved, $"inside-{run}")), "a folder let go over a folder inside it: nothing moved");
            await Task.Delay(800);
            (int, int) Aside() { var r = RowOf($"inside-{run}")!.Current.BoundingRectangle; return ((int)(r.Left + r.Width / 2 + 60), (int)(r.Top + r.Height / 2)); }
            await DragAndCheck($"inside-{run}", "a folder over itself", Aside, "FT07-7-folder-over-itself", false);
            Check(IsOpen(StateOf($"inside-{run}")) == insideOpen, "a folder dragged and let go over itself is not opened or closed (a drag is no click)");

            // A click still opens in the current tab: c, then d in c's place; a double click opens e in a tab of its own.
            await Task.Delay(800);
            await Click(window, RowOf(N("c"))!);
            Check(await Eventually(async () => (await Active())?.EndsWith(N("c")) == true, 5000), "a click on c.md opens it");
            var withC = (await Docs()).Count;
            await Task.Delay(800);
            await Click(window, RowOf(N("d"))!);
            Check(await Eventually(async () => (await Active())?.EndsWith(N("d")) == true, 5000), "a click on d.md opens it");
            Check(!await HasTab("c") && (await Docs()).Count == withC, "in the current tab: c.md's tab is d.md's now");
            await Task.Delay(800);
            await Click(window, RowOf(N("e"))!, Mouse.Left, 2);
            Check(await Eventually(async () => (await Active())?.EndsWith(N("e")) == true, 5000), "a double click on e.md opens it");
            Check(await HasTab("d") && (await Docs()).Count == withC + 1, "in a tab of its own: d.md's tab stays");
        }
        finally
        {
            foreach (var d in await Docs())
                if (((string?)d["path"] ?? "").Contains($"ft07-{run}")) try { await c.Call("document.close", new { documentId = (string)d["documentId"]! }); } catch { }
        }
    }

    /// <summary>Drag sent as Drag does, but where it goes is asked for after the press: a folder's row opens or closes on
    /// its press, and the rows under it move.</summary>
    private static async Task DragFromRow(IntPtr window, (int X, int Y) from, Func<(int X, int Y)> to, int steps, Func<Task> whileHeld)
    {
        await Activate(window);
        int screenW = GetSystemMetrics(0), screenH = GetSystemMetrics(1);
        void MoveTo(int x, int y) => Send(new INPUT { type = 0, u = new InputUnion { mi = new MOUSEINPUT { dx = x * 65535 / (screenW - 1), dy = y * 65535 / (screenH - 1), dwFlags = 0x0001 | 0x8000 } } });
        foreach (var dx in new[] { 6, 3, 0 })
        {
            MoveTo(from.X + dx, from.Y);
            await Task.Delay(40);
        }
        await Task.Delay(100);
        Send(new INPUT { type = 0, u = new InputUnion { mi = new MOUSEINPUT { dwFlags = 0x0002 } } });
        try
        {
            await Task.Delay(400);
            var (tx, ty) = to();
            for (var i = 1; i <= steps; i++)
            {
                MoveTo(from.X + (tx - from.X) * i / steps, from.Y + (ty - from.Y) * i / steps);
                await Task.Delay(25);
            }
            await Task.Delay(100);
            await whileHeld();
        }
        finally
        {
            Send(new INPUT { type = 0, u = new InputUnion { mi = new MOUSEINPUT { dwFlags = 0x0004 } } });
        }
    }

    /// <summary>The tooltips the test host shows now (in its windows or popups of its own): their texts.</summary>
    private static List<string> ToolTipsShown(IntPtr window)
    {
        var condition = new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.ToolTip);
        var found = Deep.All(AutomationElement.FromHandle(window), condition).Cast<AutomationElement>().ToList();
        foreach (AutomationElement top in AutomationElement.RootElement.FindAll(TreeScope.Children, new PropertyCondition(AutomationElement.ProcessIdProperty, hostPid)))
            found.AddRange(Deep.All(top, condition).Cast<AutomationElement>());
        var texts = new List<string>();
        foreach (var tip in found)
        {
            try
            {
                if (tip.Current.IsOffscreen) continue;
                var words = string.Join(" ", new[] { tip.Current.Name }.Concat(Deep.All(tip, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Text))
                    .Cast<AutomationElement>().Select(t => t.Current.Name)).Where(w => !string.IsNullOrEmpty(w)).Distinct());
                texts.Add(words);
            }
            catch (ElementNotAvailableException) { }
        }
        return texts;
    }

    /// <summary>
    /// The pointer rested on each of the rows named (as a hand does, then still for two seconds): the tooltips shown on
    /// each, one line per row; a failure when one of them says F5 (the user's list, 71: the refresh key's tooltip came up
    /// on every folder and file of the side bar).
    /// </summary>
    private static async Task NoKeyTipOnRows(IntPtr window, List<string> notes, string what, params AutomationElement[] rows)
    {
        foreach (var row in rows)
        {
            var name = row.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Text))?.Current.Name ?? row.Current.Name;
            var (x, y) = CenterOf(row);
            // From the editor's side of the window into the side bar, as a hand comes to the tree.
            var w = AutomationElement.FromHandle(window).Current.BoundingRectangle;
            await MoveMouse(((int)(w.Right - 150), (int)(w.Top + w.Height / 2)), 6);
            await Task.Delay(400);
            await MoveMouse((x - 40, y + 3), 6);
            await MoveMouse((x, y), 6);
            var seen = new List<string>();
            for (var i = 0; i < 10; i++)
            {
                await Task.Delay(250);
                foreach (var t in ToolTipsShown(window)) if (!seen.Contains(t)) seen.Add(t);
            }
            notes.Add($"{what}, pointer on '{name}': tooltips [{string.Join(" | ", seen)}]");
            Check(!seen.Any(t => t.Contains("F5")), $"{what}: no F5 tooltip on '{name}' (shown: {string.Join(" | ", seen)})");
        }
    }

    /// <summary>
    /// FT06: the user's list, 71 - the pointer resting on a folder or a file of the side bar's tree brought up a tooltip
    /// saying F5 (the refresh key of the folder pane, shown by WinUI on whatever under the pane had no tooltip of its own).
    /// A folder and a file of a local tree, and the pane's empty space below them; F5 still lists nothing wrong.
    /// </summary>
    private static async Task FT06(List<string> notes)
    {
        using var c = await Session("e2e FT06");
        var run = Guid.NewGuid().ToString("N").Substring(0, 8);
        var top = Path.Combine(fixtures, $"ft06-{run}");
        Directory.CreateDirectory(Path.Combine(top, "a folder"));
        File.WriteAllText(Path.Combine(top, "a folder", "in.md"), "# in\n");
        File.WriteAllText(Path.Combine(top, "a file.md"), "# a file\n");
        var id = await Open(c, Fixture($"ft06-{run}.md", "# FT06\n"));
        var windowId = await WindowIdOf(c, id);
        var window = await WindowOf(windowId, c);
        try
        {
            Check((bool)(await c.Call("test.folder.open", new { windowId, path = top }))["opened"]!, "the folder opens in the tree");
            await CloseFolderSearch(window);
            await c.Call("window.setView", new { windowId, sidePane = new { open = true, page = "files" } });
            await Activate(window);
            AutomationElement? folder = null, file = null;
            Check(await Eventually(() => Task.FromResult((folder = TreeRow(window, "a folder")) != null && (file = TreeRow(window, "a file.md")) != null), 10000), "the folder's and the file's rows are in the tree");
            await NoKeyTipOnRows(window, notes, "a local tree", folder!, file!);
            notes.Add("shot, pointer on the file: " + Screenshot("FT06-1-hover"));
        }
        finally
        {
            try { await c.Call("document.close", new { documentId = id }); } catch { }
        }
    }
}
