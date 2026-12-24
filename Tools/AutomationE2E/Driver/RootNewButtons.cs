using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Automation;

/// <summary>
/// FT20 (the user, 2026-12-22, 87: "how do I make a folder at the root?"): the buttons beside the folder's name make a
/// file and a folder in the folder shown, with a list long enough to fill the pane; and under the last row, scrolled to
/// the end, there is free space whose right-click gives the folder's own menu (the list once filled the pane to its end).
/// </summary>
internal static partial class Program
{
    private static async Task FT20(List<string> notes)
    {
        using var c = await Session("e2e FT20");
        var run = Guid.NewGuid().ToString("N").Substring(0, 8);
        var top = Path.Combine(fixtures, $"ft20-{run}");
        Directory.CreateDirectory(top);
        for (var i = 0; i < 60; i++) File.WriteAllText(Path.Combine(top, $"file-{i:00}.md"), $"# file {i}\n");
        var id = await Open(c, Fixture($"ft20-{run}.md", "# FT20\n"));
        var windowId = await WindowIdOf(c, id);
        var window = await WindowOf(windowId, c);
        // The new row's name is being edited (a text box in the row): Enter once the box has the keyboard keeps the name.
        // An Esc sent before that went nowhere and the row stayed a text box (job 1352). No box: the row was looked for
        // once, before the folder's watcher had shown it, and the Enter pressed the button again, making a second one
        // ("Untitled (2).md"); the case went on and failed later on something else.
        async Task EndRename(string name)
        {
            var editing = await Eventually(() =>
            {
                var f = AutomationElement.FocusedElement;
                return Task.FromResult(f != null && f.Current.ControlType == ControlType.Edit);
            }, 5000);
            notes.Add($"{name}: its name box {(editing ? "had the keyboard" : "never had the keyboard")}");
            Check(editing, $"{name}: its name is there to type (a text box in its row, with the keyboard)");
            Chord("Enter");
            await Task.Delay(400);
        }

        try
        {
            Check((bool)(await c.Call("test.folder.open", new { windowId, path = top }))["opened"]!, "the folder opens in the tree");
            await CloseFolderSearch(window);
            await c.Call("window.setView", new { windowId, sidePane = new { open = true, page = "files" } });
            await Activate(window);
            Check(await Eventually(() => Task.FromResult(TreeRow(window, "file-00.md") != null), 10000), "the files are rows of the tree");

            // New folder: made at the root, its name being edited; Esc keeps "New Folder".
            await Click(window, await WaitFor(window, "FolderRootNewFolder"));
            Check(await Eventually(() => Task.FromResult(Directory.Exists(Path.Combine(top, "New Folder"))), 5000), "the New folder button makes \"New Folder\" in the folder shown");
            await EndRename("New Folder");
            Check(await Eventually(() => Task.FromResult(TreeRow(window, "New Folder") != null), 5000), "its row is in the tree, at the root");

            // New file: the same, "Untitled.md".
            await Click(window, await WaitFor(window, "FolderRootNewFile"));
            Check(await Eventually(() => Task.FromResult(File.Exists(Path.Combine(top, "Untitled.md"))), 5000), "the New file button makes \"Untitled.md\" in the folder shown");
            await EndRename("Untitled.md");
            Check(await Eventually(() => Task.FromResult(TreeRow(window, "Untitled.md") != null), 5000), "its row is in the tree");

            // Scrolled to the end: free space under the last row, its right-click the folder's menu.
            // The files tree (no automation id of its own): the Tree holding the rows, not the favourites' list.
            var tree = Deep.All(AutomationElement.FromHandle(window), new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Tree)).Cast<AutomationElement>()
                .FirstOrDefault(t => t.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.NameProperty, "file-00.md")) != null
                    || t.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.TreeItem)) != null)
                ?? throw new CaseFailed("no tree");
            var scroller = Deep.All(tree, Condition.TrueCondition).Cast<AutomationElement>().Prepend(tree)
                .FirstOrDefault(e => e.TryGetCurrentPattern(ScrollPattern.Pattern, out var p) && ((ScrollPattern)p).Current.VerticallyScrollable);
            Check(scroller != null, "the 62 rows fill the pane (the list scrolls)");
            ((ScrollPattern)scroller!.GetCurrentPattern(ScrollPattern.Pattern)).SetScrollPercent(ScrollPattern.NoScroll, 100);
            await Task.Delay(800);
            var treeRect = tree.Current.BoundingRectangle;
            var rows = Deep.All(tree, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.TreeItem)).Cast<AutomationElement>()
                .Where(e => !e.Current.IsOffscreen && e.Current.BoundingRectangle.Height > 0).ToList();
            var lastBottom = rows.Max(e => e.Current.BoundingRectangle.Bottom);
            var gap = treeRect.Bottom - lastBottom;
            notes.Add($"scrolled to the end: tree {treeRect.Top:0}-{treeRect.Bottom:0}, last row ends at {lastBottom:0}, free space {gap:0} px; shot {Screenshot("FT20-end")}");
            Check(gap >= 40, $"free space under the last row ({gap:0} px)");
            await Click(window, (int)(treeRect.Left + treeRect.Width / 2), (int)(lastBottom + gap / 2), Mouse.Right);
            AutomationElement? item = null;
            Check(await Eventually(() => Task.FromResult((item = FindIn(window, "TreeRootNewFolderItem")) != null && !item.Current.IsOffscreen), 4000),
                "a right-click there opens the folder's menu (New folder in it)");
            Chord("Esc");
        }
        finally
        {
            try { Chord("Esc"); } catch { }
            try { await c.Call("document.close", new { documentId = id, discard = true }); } catch { }
        }
    }
}
