using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Automation;
using Newtonsoft.Json.Linq;

/// <summary>
/// TM02: a tab's Show in Side Bar finds its file in the tree (the user's list, 53, 2026-12-03: "it should scroll to the
/// file and highlight it"). A folder opened as the root with eighty files and a subfolder two levels deep holding sixty
/// more; the tree scrolled to its top by the wheel and the subfolder folded. Show in Side Bar on the tab of the last file
/// at the top level, then on the tab of the last file two folders down: each time the file's row is made, selected and
/// inside the tree's box on the screen, the folders down to it open, and the root where it was.
/// </summary>
internal static partial class Program
{
    private static async Task TM02(List<string> notes)
    {
        var folder = Path.Combine(fixtures, "tm02");
        if (Directory.Exists(folder)) Directory.Delete(folder, true);
        var deeper = Path.Combine(folder, "sub", "deeper");
        Directory.CreateDirectory(deeper);
        var first = Path.Combine(folder, "a-first.md");
        File.WriteAllText(first, "# tm02 first\n");
        for (var i = 0; i < 80; i++) File.WriteAllText(Path.Combine(folder, $"f-{i:00}.md"), $"# f {i}\n");
        for (var i = 0; i < 60; i++) File.WriteAllText(Path.Combine(deeper, $"g-{i:00}.md"), $"# g {i}\n");
        var top = Path.Combine(folder, "f-79.md");
        var nested = Path.Combine(deeper, "g-59.md");

        using var c = await Session("e2e TM02");
        // The three documents opened before the folder: opened after it, each took the last one's tab (a test PC, job 822).
        var ids = new List<string> { await Open(c, first), await Open(c, top), await Open(c, nested) };
        var windowId = await WindowIdOf(c, ids[0]);
        var window = await WindowOf(windowId, c);
        await c.Call("test.settings.set", new { windowId, name = "AlwaysShowTabBar", value = true });
        List<AutomationElement> Tabs() => Deep.All(AutomationElement.FromHandle(window), new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.TabItem)).Cast<AutomationElement>().ToList();
        AutomationElement? TreeItemOf(string name)
        {
            var found = TreeRow(window, name);
            while (found != null && found.Current.ControlType != ControlType.TreeItem) found = TreeWalker.ControlViewWalker.GetParent(found);
            return found;
        }
        ExpandCollapseState? StateOf(string name) =>
            TreeItemOf(name) is { } item && item.TryGetCurrentPattern(ExpandCollapsePattern.Pattern, out var p) ? ((ExpandCollapsePattern)p).Current.ExpandCollapseState : null;
        bool Selected(string name) => TreeItemOf(name) is { } row && row.TryGetCurrentPattern(SelectionItemPattern.Pattern, out var sel) && ((SelectionItemPattern)sel).Current.IsSelected;
        // The tree holding the rows (it has no automation id of its own): a row's Tree ancestor, whichever rows are made.
        AutomationElement? Tree()
        {
            var found = Deep.First(AutomationElement.FromHandle(window), new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.TreeItem));
            while (found != null && found.Current.ControlType != ControlType.Tree) found = TreeWalker.ControlViewWalker.GetParent(found);
            return found;
        }
        // In the tree's box on the screen: a row the tree made but left scrolled away is outside it (or off the screen).
        string Placed(string name)
        {
            var row = TreeItemOf(name);
            AutomationElement? tree = row;
            while (tree != null && tree.Current.ControlType != ControlType.Tree) tree = TreeWalker.ControlViewWalker.GetParent(tree);
            if (tree == null || row == null) return row == null ? "no row" : "no tree";
            var t = tree.Current.BoundingRectangle;
            var r = row.Current.BoundingRectangle;
            if (row.Current.IsOffscreen || r.IsEmpty) return "off the screen";
            return r.Top >= t.Top - 1 && r.Bottom <= t.Bottom + 1 ? "in view" : $"outside the tree (row {r.Top:0}-{r.Bottom:0}, tree {t.Top:0}-{t.Bottom:0})";
        }
        // The tree as a reader leaves it: scrolled to its top with the wheel, the subfolder folded.
        async Task TreeToTop()
        {
            if (StateOf("sub") == ExpandCollapseState.Expanded && TreeItemOf("sub") is { } sub)
                ((ExpandCollapsePattern)sub.GetCurrentPattern(ExpandCollapsePattern.Pattern)).Collapse();
            var tree = Tree();
            Check(tree != null, "the file tree is there");
            var box = tree!.Current.BoundingRectangle;
            for (var i = 0; i < 40; i++) { Wheel((int)(box.Left + box.Width / 2), (int)(box.Top + box.Height / 2), 360); await Task.Delay(30); }
            await Task.Delay(600);
        }
        async Task ShowInSideBar(string name)
        {
            AutomationElement? tab = null;
            await Eventually(() => Task.FromResult((tab = Tabs().FirstOrDefault(t => t.Current.Name.Contains(name))) != null), 5000);
            Check(tab != null, $"the tab of {name} is in the strip");
            await Click(window, tab!, Mouse.Right);
            await Task.Delay(600);
            var item = await MenuEntry(window, "TabShowInSideBarItem");
            await ClickInPopup(window, item);
        }
        async Task Found(string name, string what)
        {
            var placed = "";
            var ok = await Eventually(async () => { await Task.CompletedTask; placed = Placed(name); return placed == "in view" && Selected(name); }, 6000);
            notes.Add($"{what}: {name} {placed}, selected {Selected(name)}");
            Check(ok, $"{what}: {name}'s row is shown in the tree and selected ({placed}, selected {Selected(name)})");
            Check(SamePath((string?)(await FolderState(c, windowId))["root"], folder), $"{what}: the tree's root stays the folder opened ({(string?)(await FolderState(c, windowId))["root"]})");
        }
        try
        {
            Check((bool)(await c.Call("test.folder.open", new { windowId, path = folder }))["opened"]!, "the fixture folder opens as the root");
            await c.Call("window.setView", new { windowId, sidePane = new { open = true, page = "files" } });
            Check(await Eventually(async () => SamePath((string?)(await FolderState(c, windowId))["root"], folder), 5000), "the tree is rooted at the fixture folder");
            Check(await Eventually(() => Task.FromResult(Tabs().Count(t => t.Current.Name.Contains("a-first") || t.Current.Name.Contains("f-79") || t.Current.Name.Contains("g-59")) == 3), 8000),
                $"the three documents are in three tabs ({string.Join(" | ", Tabs().Select(t => t.Current.Name))}; documents {((JArray)(await c.Call("document.list", new { windowId }))["documents"]!).Count})");

            // The first file shown, the tree at its top: the files far below are not rows yet.
            await ShowInSideBar("a-first");
            await Found("a-first.md", "the first file");
            await TreeToTop();
            notes.Add($"before: f-79.md {Placed("f-79.md")}, sub {StateOf("sub")}");
            Check(Placed("f-79.md") != "in view", "the last file at the top level is out of view before (the case would show nothing otherwise)");

            await ShowInSideBar("f-79");
            await Found("f-79.md", "the last file at the top level");

            await TreeToTop();
            notes.Add($"before: g-59.md {Placed("g-59.md")}, sub {StateOf("sub")}");
            await ShowInSideBar("g-59");
            await Found("g-59.md", "the last file two folders down");
            // The folders' rows are far above it (not made while it is shown): looked at from the top again.
            var tree = Tree()!.Current.BoundingRectangle;
            for (var i = 0; i < 40; i++) { Wheel((int)(tree.Left + tree.Width / 2), (int)(tree.Top + tree.Height / 2), 360); await Task.Delay(30); }
            await Eventually(() => Task.FromResult(StateOf("deeper") != null), 3000);
            Check(StateOf("sub") == ExpandCollapseState.Expanded && StateOf("deeper") == ExpandCollapseState.Expanded,
                $"the folders down to it are open (sub: {StateOf("sub")}, deeper: {StateOf("deeper")})");
        }
        finally
        {
            await CloseMenus();
            foreach (var id in ids) try { await c.Call("document.close", new { documentId = id }); } catch { }
            try { await c.Call("test.settings.set", new { windowId, name = "AlwaysShowTabBar", value = false }); } catch { }
        }
    }
}
