using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Automation;
using Newtonsoft.Json.Linq;

/// <summary>
/// The user's 88 (2026-12-22, a reader's PC 1.4.6.9): folders moved by a drag in the side bar - the folder let go on stayed lit
/// (this PC's folders and remote ones), and on a remote folder a folder moved back and forth seemed to go missing.
/// </summary>
internal static partial class Program
{
    /// <summary>The tree row (TreeItem) an element found by its name is, or is in.</summary>
    private static AutomationElement TreeItemOf(AutomationElement element)
    {
        for (var node = element; node != null; node = TreeWalker.ControlViewWalker.GetParent(node))
            if (node.Current.ControlType == ControlType.TreeItem) return node;
        return element;
    }

    /// <summary>The mean colour of a patch at the right of a tree row, where no name, icon or arrow is: what the row is
    /// drawn as (lit when the pointer or a drag is over it).</summary>
    private static System.Drawing.Color RowBackground(AutomationElement row)
    {
        var r = TreeItemOf(row).Current.BoundingRectangle;
        var area = new System.Drawing.Rectangle((int)r.Right - 22, (int)(r.Top + r.Height / 2) - 4, 10, 8);
        using var bitmap = new System.Drawing.Bitmap(area.Width, area.Height);
        using (var g = System.Drawing.Graphics.FromImage(bitmap)) g.CopyFromScreen(area.Location, System.Drawing.Point.Empty, area.Size);
        long rs = 0, gs = 0, bs = 0;
        for (var x = 0; x < area.Width; x++) for (var y = 0; y < area.Height; y++) { var px = bitmap.GetPixel(x, y); rs += px.R; gs += px.G; bs += px.B; }
        var n = area.Width * area.Height;
        return System.Drawing.Color.FromArgb((int)(rs / n), (int)(gs / n), (int)(bs / n));
    }

    private static string Hex(System.Drawing.Color k) => $"#{k.R:X2}{k.G:X2}{k.B:X2}";

    /// <summary>Two colours apart by more than a step of rounding (a row lit by the pointer differs by 8 or more).</summary>
    private static bool Differ(System.Drawing.Color a, System.Drawing.Color b) =>
        Math.Max(Math.Abs(a.R - b.R), Math.Max(Math.Abs(a.G - b.G), Math.Abs(a.B - b.B))) > 4;

    /// <summary>The pointer away from the side bar, over the editing area (no row under it), and still a moment.</summary>
    private static async Task PointerAway(IntPtr window)
    {
        var w = AutomationElement.FromHandle(window).Current.BoundingRectangle;
        await MoveMouse(((int)(w.Right - 150), (int)(w.Top + w.Height / 2)), 8);
        await Task.Delay(1000);
    }

    /// <summary>
    /// A row dragged with the mouse onto a folder's row and let go; the folder's row is drawn as it was before the drag
    /// once the pointer has gone away (the user's 88: it stayed lit). While held over it, it is lit (what is measured
    /// sees the drag's mark). Where it goes is found after the press (a folder's row opens or closes on it).
    /// </summary>
    private static async Task DragOntoAndCheckUnlit(IntPtr window, List<string> notes, string what, Func<AutomationElement> dragged, Func<AutomationElement> target, Func<Task>? afterDrop = null)
    {
        await PointerAway(window);
        var before = RowBackground(target());
        System.Drawing.Color held = default;
        await DragFromRow(window, CenterOf(dragged()), () => CenterOf(target()), 40, async () =>
        {
            await Task.Delay(800);
            held = RowBackground(target());
        });
        if (afterDrop != null) await afterDrop();
        await Task.Delay(1200);
        await PointerAway(window);
        var after = RowBackground(target());
        notes.Add($"{what}: the folder's row before {Hex(before)}, held over {Hex(held)}, after (the pointer away) {Hex(after)}; " + Screenshot(what.Replace(' ', '-')));
        Check(Differ(before, held), $"{what}: while held over it the folder's row is lit ({Hex(before)} -> {Hex(held)}): what is measured sees the drag's mark");
        Check(!Differ(before, after), $"{what}: once let go and the pointer gone, the folder's row is not left lit (before {Hex(before)}, after {Hex(after)})");
    }

    /// <summary>
    /// FT09: the user's 88 on this PC's folders - a folder dragged with the real mouse onto another folder of the tree moves
    /// there, and the folder let go on is not left lit (it stayed drawn as dragged over until the pointer went over it
    /// again); dragged back, the same; its file is with it each time, and nothing else moved.
    /// </summary>
    private static async Task FT09(List<string> notes)
    {
        using var c = await Session("e2e FT09");
        var run = Guid.NewGuid().ToString("N").Substring(0, 8);
        var top = Path.Combine(fixtures, $"ft09-{run}");
        var a = Path.Combine(top, $"a-{run}");
        var b = Path.Combine(top, $"b-{run}");
        var moving = $"m-{run}";
        Directory.CreateDirectory(Path.Combine(a, moving));
        Directory.CreateDirectory(b);
        File.WriteAllText(Path.Combine(a, moving, "in.md"), "# in\n");
        File.WriteAllText(Path.Combine(b, "b.md"), "# b\n");
        var shown = Path.Combine(top, $"ft09-{run}.md");
        File.WriteAllText(shown, "# FT09\n");
        var id = await Open(c, shown);
        var windowId = await WindowIdOf(c, id);
        var window = await WindowOf(windowId, c);
        AutomationElement? RowOf(string part) => Deep.All(AutomationElement.FromHandle(window), new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.TreeItem))
            .Cast<AutomationElement>().FirstOrDefault(e => (e.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Text))?.Current.Name ?? e.Current.Name) == part);
        async Task Expand(string part)
        {
            Check(await Eventually(() => Task.FromResult(RowOf(part) != null), 8000), $"the row {part} is there");
            if (RowOf(part)!.TryGetCurrentPattern(ExpandCollapsePattern.Pattern, out var p) && ((ExpandCollapsePattern)p).Current.ExpandCollapseState == ExpandCollapseState.Collapsed)
                ((ExpandCollapsePattern)p).Expand();
        }
        try
        {
            Check((bool)(await c.Call("test.folder.open", new { windowId, path = top }))["opened"]!, "the folder opens in the tree");
            await CloseFolderSearch(window);
            await c.Call("window.setView", new { windowId, sidePane = new { open = true, page = "files" } });
            await Expand($"a-{run}");
            Check(await Eventually(() => Task.FromResult(RowOf(moving) != null && RowOf($"b-{run}") != null), 10000), "the folder to move and the folder to move it into are shown");
            foreach (var (from, to, toName) in new[] { (a, b, $"b-{run}"), (b, a, $"a-{run}") })
            {
                await Task.Delay(800);
                await DragOntoAndCheckUnlit(window, notes, $"FT09 {moving} onto {toName}", () => RowOf(moving)!, () => RowOf(toName)!, async () =>
                {
                    Check(await Eventually(() => Task.FromResult(File.Exists(Path.Combine(to, moving, "in.md")) && !Directory.Exists(Path.Combine(from, moving))), 10000),
                        $"{moving} moved into {toName} with its file");
                });
                Check(File.Exists(Path.Combine(b, "b.md")) && File.Exists(shown), "nothing else moved");
                await Expand(toName);
                Check(await Eventually(() => Task.FromResult(RowOf(moving) != null), 8000), $"{moving} shows in {toName}");
            }
            notes.Add("the log: " + string.Join(" | ", LogLines("side bar:").TakeLast(4)));
        }
        finally
        {
            try { await c.Call("document.close", new { documentId = id }); } catch { }
        }
    }

    /// <summary>
    /// RT28: the user's 88 on a remote folder (a reader's PC, Jianguoyun) - "New Folder" dragged with the real mouse from iperf to
    /// license and back, three times: each time it is on the server in the folder let go on, with its file, and not in
    /// the other; the tree shows it there (the folder it went into opened and listed - a closed iperf showed its old,
    /// empty listing and the folder seemed gone); the folder let go on is not left lit. Let go on the folder it is in,
    /// nothing is asked of the server.
    /// </summary>
    private static async Task RT28(List<string> notes)
    {
        using var c = await Session("e2e RT28");
        var run = Guid.NewGuid().ToString("N").Substring(0, 8);
        var local = await Open(c, Fixture($"rt28-{run}.md", "# RT28\n"));
        var windowId = await WindowIdOf(c, local);
        var window = await WindowOf(windowId, c);
        var top = $"e2e/rt28-{run}/";
        const string moving = "New Folder";
        // The row of a name in the tree (a TreeItem), found again each time (rows are made again as folders are listed).
        AutomationElement Row(string name) => TreeItemOf(TreeRow(window, name) ?? throw new CaseFailed("no row " + name));
        async Task OpenFolder(string folder)
        {
            var row = TreeItemOf(await RowWhen(window, folder));
            if (row.TryGetCurrentPattern(ExpandCollapsePattern.Pattern, out var p) && ((ExpandCollapsePattern)p).Current.ExpandCollapseState == ExpandCollapseState.Collapsed)
                ((ExpandCollapsePattern)p).Expand();
        }
        static bool Under(JToken r, string path) => ((string?)r["path"] ?? "").EndsWith(path, StringComparison.Ordinal);
        try
        {
            await DavFile(top + "iperf/i.md", "i");
            await DavFile(top + $"iperf/{moving}/n.md", "n");
            await DavFile(top + "license/l.md", "l");
            await c.Call("test.window.navigate", new { windowId, route = "Main" });
            await RemoteSetup(c, windowId, "RT28 " + run, top);
            await TreeWhen(c, windowId, t => RowNames(t).Contains("iperf") && RowNames(t).Contains("license"), "listed");
            await OpenFolder("iperf");
            await TreeWhen(c, windowId, t => ((JArray)t["rows"]!).Any(r => Under(r, $"iperf/{moving}/")), "New Folder shown in iperf");

            {
                var tree = FindIn(window, "TreeView");
                var found = TreeRow(window, moving);
                var b = found?.Current.BoundingRectangle;
                notes.Add($"the row of {moving}: tree by id {(tree != null ? "found" : "not found (a Tree is looked for)")}; found {found?.Current.ControlType.ProgrammaticName} id '{found?.Current.AutomationId}' at {b}; its tree item {TreeItemOf(found!).Current.ControlType.ProgrammaticName} at {TreeItemOf(found!).Current.BoundingRectangle}");
            }
            // Let go on the folder it is in: nothing moves, no MOVE is sent.
            var moves = await ProxyCount("MOVE");
            await Task.Delay(800);
            await DragFromRow(window, CenterOf(Row(moving)), () => CenterOf(Row("iperf")), 40, async () => await Task.Delay(800));
            await Task.Delay(2500);
            Check(await ProxyCount("MOVE") == moves, $"let go on the folder it is in: no MOVE sent ({await ProxyCount("MOVE") - moves})");
            Check(await DavText(top + $"iperf/{moving}/n.md") == "n", "let go on the folder it is in: it is where it was");
            notes.Add("on its own folder, the log: " + string.Join(" | ", LogLines("remote tree:").TakeLast(2)));

            for (var round = 1; round <= 3; round++)
            {
                foreach (var (from, to) in new[] { ("iperf", "license"), ("license", "iperf") })
                {
                    await Task.Delay(800);
                    var what = $"RT28 round {round} {from} to {to}";
                    async Task OnServerAndInTree()
                    {
                        Check(await Eventually(async () => await DavText(top + $"{to}/{moving}/n.md") == "n" && !await DavExists(top + $"{from}/{moving}/"), 15000, 300),
                            $"{what}: on the server it is in {to} with its file, and not in {from}");
                        await TreeWhen(c, windowId, t => ((JArray)t["rows"]!).Any(r => Under(r, $"{to}/{moving}/")) && !((JArray)t["rows"]!).Any(r => Under(r, $"{from}/{moving}/")),
                            $"{what}: the tree shows it in {to} (and not in {from})", 20000);
                    }
                    // The folder let go on checked for its light on the first round (both ways); the moves every round.
                    if (round == 1) await DragOntoAndCheckUnlit(window, notes, what, () => Row(moving), () => Row(to), OnServerAndInTree);
                    else
                    {
                        await DragFromRow(window, CenterOf(Row(moving)), () => CenterOf(Row(to)), 40, async () => await Task.Delay(800));
                        await OnServerAndInTree();
                    }
                }
            }
            Check(await DavText(top + "iperf/i.md") == "i" && await DavText(top + "license/l.md") == "l", "the folders' own files are where they were");
            var sent = LogLines(" MOVE ").TakeLast(2).ToList();
            notes.Add("the last moves in the log: " + string.Join(" | ", sent));
            Check(sent.Count > 0 && sent.All(l => l.Contains(" to /")), "a MOVE in the log says where it went");
        }
        finally
        {
            await RemoteCleanup(c, windowId, top, notes);
            try { await c.Call("document.close", new { documentId = local }); } catch { }
        }
    }
}
