using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Automation;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

/// <summary>
/// DS13, DS14: where the drop areas show and that they are steady (docs/testing/drag-send-journeys.md, rows 33-44). "Open"
/// and "Send to phone" cover the editing area only and show only while the pointer is over it - for a drag from the
/// side bar and for one from Explorer alike; over the side bar a drag is what it was before the feature. The drags are
/// real (the mouse moved in steps with the button held); the app records every change of what the areas show with where
/// the pointer was (phone.dropTrace), so a flicker - a change anywhere but at the editing area's edge - is seen however
/// short, and pictures are taken while the button is held.
/// </summary>
internal static partial class Program
{
    private sealed record DropEvent(long Ms, string What, int X, int Y);

    private static List<DropEvent> DropEvents(JObject trace) => ((JArray)trace["events"]!).Select(e =>
    {
        var parts = ((string)e!).Split('|');
        var at = parts[2].Split(',');
        return new DropEvent(long.Parse(parts[0]), parts[1], int.Parse(at[0]), int.Parse(at[1]));
    }).ToList();

    private static string Whats(IEnumerable<DropEvent> events) => string.Join(",", events.Select(e => e.What));

    private static async Task ClearDropTrace(Client c, string windowId) => await c.Call("test.edition.set", new { windowId, name = "phone.dropTrace", value = "" });

    /// <summary>What the two labels show now: "open[text|lit] strip[text|]", empty brackets when one is not there.</summary>
    private static string DropLabels(IntPtr window) => $"open[{DropLabel(window, "SendDropOpenLabel")}] strip[{DropLabel(window, "SendDropStripLabel")}]";

    /// <summary>
    /// A real drag with the mouse along several points, the left button held all the way: pressed on
    /// <paramref name="from"/>, moved to each point in steps (each a mouse move the app sees), <paramref name="at"/> run
    /// at each point reached, released at the last (or where a check failed).
    /// </summary>
    private static async Task DragAlong(IntPtr window, (int X, int Y) from, (int x, int y)[] path, int stepsPerLeg, int stepMs, Func<int, Task>? at)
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
            var current = (x: from.X, y: from.Y);
            for (var p = 0; p < path.Length; p++)
            {
                for (var i = 1; i <= stepsPerLeg; i++)
                {
                    MoveTo(current.x + (path[p].x - current.x) * i / stepsPerLeg, current.y + (path[p].y - current.y) * i / stepsPerLeg);
                    await Task.Delay(stepMs);
                }
                current = path[p];
                await Task.Delay(250);
                if (at != null) await at(p);
            }
        }
        finally { Send(new INPUT { type = 0, u = new InputUnion { mi = new MOUSEINPUT { dwFlags = 0x0004 } } }); }
        await Task.Delay(400);
    }

    private static bool InArea(JArray area, int x, int y) => x >= (int)area[0] && x < (int)area[2] && y >= (int)area[1] && y < (int)area[3];

    /// <summary>The areas are put away: nothing shown, no layer left for a drag, no label in the window.</summary>
    private static async Task CheckAreasGone(Client c, string windowId, IntPtr window, string after)
    {
        JObject? trace = null;
        var gone = await Eventually(async () => !(bool)(trace = await DropTrace(c, windowId))["shown"]! && !(bool)trace["armed"]! && FindIn(window, "SendDropStripLabel") == null && FindIn(window, "SendDropOpenLabel") == null, 4000, 150);
        Check(gone, $"after {after} no drop area is left: shown {trace?["shown"]}, layer {trace?["armed"]}, labels {DropLabels(window)}");
    }

    // ------------------------------------------------------------------------------------------------- DS13

    /// <summary>
    /// DS13 (rows 33-39): a drag from the side bar, steady. While the pointer is over the side bar nothing shows; over the
    /// editing area "Open" and "Send to phone" show, inside the editing area only; back over the side bar they are gone;
    /// over the editing area again, then on the strip, the strip is lit; dropped there the card comes. The record of
    /// every change has exactly those - no flicker while the pointer moves within an area. The same with three chosen
    /// rows moved fast; given up with Esc; out of the window and back, then dropped on "Open" (the file opens); dropped on
    /// a folder of the tree (the file moves there, as before, and no area ever shows). Nothing is left after any of them.
    /// </summary>
    private static Task DS13(List<string> notes) => OnStaging("DS13", notes, new string?[] { "DS13 phone" }, async (c, windowId, window, heading, phones, set) =>
    {
        SetProcessDpiAwarenessContext(new IntPtr(-4));
        var run = Guid.NewGuid().ToString("N").Substring(0, 8);
        var (folder, files) = DsDocs("DS13", run, 5);
        var inside = Path.Combine(folder, $"inside-{run}");
        Directory.CreateDirectory(inside);
        await c.Call("test.settings.set", new { windowId, name = "SidePaneOnRight", value = false });
        await ShowTree(c, windowId, window, folder);
        async Task<JArray> Docs() => (JArray)(await c.Call("document.list", new { windowId }))["documents"]!;
        var trace = await DropTrace(c, windowId);
        var area = (JArray)trace["area"]!;
        var strip = await StripAt(c, windowId);
        var main = (x: ((int)area[0] + (int)area[2]) / 2, y: ((int)area[1] + (int)area[3]) / 2 - 40);
        (int x, int y) Row(AutomationElement row) { var p = CenterOf(row); return (p.X, p.Y); }
        var row4 = Row(await DsTreeRow(window, $"ds13-{run}-4"));
        Check(!InArea(area, row4.x, row4.y), "the tree's rows are outside the editing area");
        notes.Add($"editing area {area.ToString(Formatting.None)}, strip {trace["strip"]} px, a tree row at {row4}");

        // Slowly: side bar, editing area (moved about in it), side bar, editing area, the strip (moved along it), dropped.
        await ClearDropTrace(c, windowId);
        var seen = new Dictionary<int, string>();
        var labelBounds = "";
        var path = new[] { row4, main, (main.x + 120, main.y + 60), (main.x - 150, main.y - 30), row4, main, strip, (strip.x + 140, strip.y), strip };
        await DragAlong(window, CenterOf(await DsTreeRow(window, $"ds13-{run}-1")), path, 30, 25, async p =>
        {
            seen[p] = DropLabels(window);
            if (p is 0 or 1 or 4 or 8) notes.Add($"shot, during the drag at point {p}: " + Screenshot($"DS13-slow-{p}"));
            if (p == 8 && FindIn(window, "SendDropStripLabel") is { } label) { var r = label.Current.BoundingRectangle; labelBounds = $"{(int)r.Left},{(int)r.Top},{(int)r.Right},{(int)r.Bottom}"; }
            await Task.CompletedTask;
        });
        var events = DropEvents(await DropTrace(c, windowId));
        notes.Add("slow drag, every change: " + string.Join(" ", events.Select(e => $"{e.Ms}:{e.What}")));
        notes.Add("labels at the points: " + string.Join("; ", seen.OrderBy(k => k.Key).Select(k => $"{k.Key} {k.Value}")));
        Check(seen[0] == "open[] strip[]", "over the side bar nothing shows: " + seen[0]);
        Check(seen[1].Contains("open[Open|lit]") && seen[1].Contains("strip[") && !seen[1].Contains("strip[]") && !seen[1].EndsWith("|lit]"), "over the editing area both show, Open lit: " + seen[1]);
        Check(seen[2] == seen[1] && seen[3] == seen[1], "moving about in the editing area changes nothing: " + seen[2] + " / " + seen[3]);
        Check(seen[4] == "open[] strip[]", "back over the side bar they are gone: " + seen[4]);
        Check(seen[6].EndsWith("|lit]") && !seen[6].Contains("open[Open|lit]") && seen[7] == seen[6] && seen[8] == seen[6], "over the strip the strip is lit, steady along it: " + seen[6] + " / " + seen[7]);
        Check(Whats(events) == "armed,show,open,hide,show,open,strip,hide,disarmed", "the areas changed at the editing area's edge and between the two areas only (no flicker): " + Whats(events));
        var lb = labelBounds.Split(',').Select(int.Parse).ToArray();
        Check(lb.Length == 4 && lb[0] >= (int)area[0] && lb[2] <= (int)area[2] && lb[1] >= (int)area[1] && lb[3] <= (int)area[3], $"the strip's label is inside the editing area: {labelBounds} in {area.ToString(Formatting.None)}");
        var card = await BatchCard(c, windowId, "ready");
        Check(((JArray)card["rows"]!).Count == 1 && ((string?)card["rows"]![0]!["path"] ?? "").Equals(files[0], StringComparison.OrdinalIgnoreCase), "dropped on the strip, the card lists the file");
        await PressDialogButton(c, windowId, DialogButton.Close);
        await CheckAreasGone(c, windowId, window, "the drop on the strip");
        Check(File.Exists(files[0]), "the file is where it was");

        // Three chosen rows, fast, straight to the strip.
        foreach (var i in new[] { 2, 3, 4 }) await ModifiedClick(window, await DsTreeRow(window, $"ds13-{run}-{i}"), 0x11);
        await ClearDropTrace(c, windowId);
        await DragAlong(window, CenterOf(await DsTreeRow(window, $"ds13-{run}-3")), new[] { strip }, 6, 12, null);
        events = DropEvents(await DropTrace(c, windowId));
        notes.Add("fast drag of three: " + Whats(events));
        Check(events.Count(e => e.What == "show") == 1 && events.Count(e => e.What == "hide") == 1 && Whats(events).StartsWith("armed,show,") && Whats(events).EndsWith("strip,hide,disarmed"), "shown once, hidden once: " + Whats(events));
        card = await BatchCard(c, windowId, "ready");
        Check(((JArray)card["rows"]!).Count == 3, "the card lists the three chosen files: " + ((JArray)card["rows"]!).Count);
        await PressDialogButton(c, windowId, DialogButton.Close);
        await CheckAreasGone(c, windowId, window, "the fast drag");
        await Click(window, await DsTreeRow(window, $"ds13-{run}-5"));
        await Task.Delay(900);

        // Given up with Esc over the editing area.
        var tabs = (await Docs()).Count;
        await ClearDropTrace(c, windowId);
        var atEsc = "";
        await DragAlong(window, CenterOf(await DsTreeRow(window, $"ds13-{run}-1")), new[] { main }, 20, 20, async _ =>
        {
            atEsc = DropLabels(window);
            // Esc as a finger presses it: down for a moment, then up.
            Send(Key(0x1B, false));
            await Task.Delay(150);
            Send(Key(0x1B, true));
            await Task.Delay(600);
            atEsc += " -> " + DropLabels(window);
            notes.Add("shot, after Esc with the button still held: " + Screenshot("DS13-esc"));
        });
        events = DropEvents(await DropTrace(c, windowId));
        notes.Add("Esc: " + atEsc + "; " + Whats(events) + "; in the log: " + LogLines("Esc during the side bar's drag").Count + " time(s)");
        Check(atEsc.EndsWith("-> open[] strip[]"), "Esc puts the areas away at once: " + atEsc);
        Check(Whats(events) == "armed,show,open,hide,disarmed", "shown, then put away: " + Whats(events));
        await CheckAreasGone(c, windowId, window, "Esc");
        await Task.Delay(800);
        notes.Add("after Esc and the button let go: " + ((await Docs()).Count == tabs ? "no tab opened" : "a tab opened"));
        Check((string?)((await Batch(c, windowId))["card"] as JObject)?["mode"] == "closed" && (await Docs()).Count == tabs, "a drag given up sends nothing and opens nothing");

        // Out of the window and back, then dropped on Open: the file opens.
        GetWindowRect(window, out var bounds);
        var outside = bounds.Right + 80 < GetSystemMetrics(0) ? (x: bounds.Right + 60, y: main.y) : (x: main.x, y: bounds.Bottom + 60 < GetSystemMetrics(1) ? bounds.Bottom + 50 : Math.Max(5, bounds.Top - 50));
        await ClearDropTrace(c, windowId);
        var outsideSeen = "";
        await DragAlong(window, CenterOf(await DsTreeRow(window, $"ds13-{run}-2")), new[] { main, outside, main }, 25, 20, async p => { if (p == 1) outsideSeen = DropLabels(window); await Task.CompletedTask; });
        events = DropEvents(await DropTrace(c, windowId));
        notes.Add($"out of the window at {outside} and back: {Whats(events)}; outside: {outsideSeen}");
        Check(outsideSeen == "open[] strip[]", "outside the window nothing shows: " + outsideSeen);
        Check(Whats(events) == "armed,show,open,hide,show,open,hide,disarmed", "gone on leaving, back on coming back, once each: " + Whats(events));
        Check(await Eventually(async () => (await Docs()).Any(d => string.Equals((string?)d["path"], files[1], StringComparison.OrdinalIgnoreCase)), 8000), "dropped on Open, the file opens");
        await CheckAreasGone(c, windowId, window, "the drop on Open");

        // Onto a folder of the tree: the tree's own move, no area at any time.
        await ClearDropTrace(c, windowId);
        var folderRow = Row(await DsTreeRow(window, $"inside-{run}"));
        var treeSeen = "";
        // Held over the folder a moment before it is let go, as a hand does (and as FT05 does).
        await DragAlong(window, CenterOf(await DsTreeRow(window, $"ds13-{run}-5")), new[] { folderRow }, 40, 25, async _ => { await Task.Delay(1000); treeSeen = DropLabels(window); });
        notes.Add("the tree's drag, in the log: " + string.Join(" | ", LogLines("side bar:").TakeLast(4)));
        await CheckAreasGone(c, windowId, window, "the move in the tree");
        events = DropEvents(await DropTrace(c, windowId));
        var moved = Path.Combine(inside, Path.GetFileName(files[4]));
        Check(await Eventually(() => Task.FromResult(File.Exists(moved) && !File.Exists(files[4])), 8000), "dropped on a folder of the tree, the file moves into it, as before");
        Check(treeSeen == "open[] strip[]" && Whats(events) == "armed,disarmed", "and no drop area shows for it: " + treeSeen + " " + Whats(events));
        await CheckAreasGone(c, windowId, window, "the move in the tree");
        Check(LogLines("the mouse buttons are up and the drag's end was not said").Count == 0, "every drag's end was heard (nothing had to be put away by the watch)");
        foreach (var d in (await Docs()).Where(d => ((string?)d["path"] ?? "").Contains($"ds13-{run}")))
            try { await c.Call("document.close", new { documentId = (string)d["documentId"]! }); } catch { }
    });

    // ------------------------------------------------------------------------------------------------- DS14

    /// <summary>
    /// DS14 (rows 40-44): files dragged from Explorer. Over the side bar nothing shows and a drop there opens the file, as
    /// before the feature; over the editing area the areas show; side bar, editing area, side bar, editing area, strip -
    /// they change at the edge only. With the side bar on the right the same, the areas beside it; with the side bar
    /// hidden the areas take the whole width. In a light, a dark, two built-in custom themes and one of the reader's own the
    /// areas take that theme's accent and page and the words read against them (contrast 4.5 at least), a picture of each taken
    /// during the drag.
    /// </summary>
    private static Task DS14(List<string> notes) => OnStaging("DS14", notes, new string?[] { "DS14 phone" }, async (c, windowId, window, heading, phones, set) =>
    {
        SetProcessDpiAwarenessContext(new IntPtr(-4));
        var run = Guid.NewGuid().ToString("N").Substring(0, 8);
        var (folder, files) = DsDocs("DS14", run, 4);
        var themeBefore = (int?)(await c.Call("test.settings.get", new { windowId, name = "AppTheme" }))["value"];
        string? userTheme = null, paleTheme = null, duskTheme = null;
        var customBefore = (string?)(await c.Call("test.settings.get", new { windowId, name = "CustomTheme" }))["value"];
        async Task<JArray> Docs() => (JArray)(await c.Call("document.list", new { windowId }))["documents"]!;
        async Task CloseDropped()
        {
            foreach (var d in (await Docs()).Where(d => ((string?)d["path"] ?? "").Contains($"ds14-{run}-")))
                try { await c.Call("document.close", new { documentId = (string)d["documentId"]! }); } catch { }
        }
        async Task<(JArray Area, (int x, int y) Main, (int x, int y) Strip, (int x, int y) Tree)> Places()
        {
            var trace = await DropTrace(c, windowId);
            var area = (JArray)trace["area"]!;
            var p = CenterOf(await DsTreeRow(window, $"ds14-{run}-3"));
            return (area, (((int)area[0] + (int)area[2]) / 2, ((int)area[1] + (int)area[3]) / 2 - 40), await StripAt(c, windowId), (p.X, p.Y));
        }
        void CheckByPlace(List<DropEvent> events, JArray area, int stripTop, string when)
        {
            // Each change where it belongs: shown with the pointer in the editing area, the strip lit below its top edge,
            // Open above it, hidden with the pointer outside (or at the drop).
            foreach (var (e, i) in events.Select((e, i) => (e, i)))
            {
                var inside = InArea(area, e.X, e.Y);
                var right = e.What switch
                {
                    "show" => inside,
                    "strip" => inside && e.Y >= stripTop,
                    "open" => inside && e.Y < stripTop,
                    "hide" => !inside || i == events.Count - 1,
                    _ => false,
                };
                Check(right, $"{when}: '{e.What}' with the pointer at {e.X},{e.Y} (editing area {area.ToString(Formatting.None)}, strip from {stripTop})");
            }
        }
        try
        {
            await c.Call("test.settings.set", new { windowId, name = "SidePaneOnRight", value = false });
            await ShowTree(c, windowId, window, folder);
            var (area, main, strip, tree) = await Places();
            var stripTop = (int)area[3] - (int)(await DropTrace(c, windowId))["strip"]!;
            Check(!InArea(area, tree.x, tree.y) && tree.x < (int)area[0], "the side bar is at the left of the editing area");

            // Side bar, editing area, side bar, editing area, strip.
            await ClearDropTrace(c, windowId);
            var seen = new Dictionary<int, string>();
            await DragFiles(new[] { files[0] }, new[] { tree, main, (main.x + 100, main.y + 50), tree, main, strip }, async p =>
            {
                seen[p] = DropLabels(window);
                if (p is 0 or 1 or 5) notes.Add($"shot, during the drag at point {p}: " + Screenshot($"DS14-left-{p}"));
                await Task.CompletedTask;
            });
            var events = DropEvents(await DropTrace(c, windowId));
            notes.Add("from Explorer, every change: " + string.Join(" ", events.Select(e => $"{e.Ms}:{e.What}@{e.X},{e.Y}")));
            notes.Add("labels at the points: " + string.Join("; ", seen.OrderBy(k => k.Key).Select(k => $"{k.Key} {k.Value}")));
            Check(seen[0] == "open[] strip[]" && seen[3] == "open[] strip[]", "over the side bar nothing shows: " + seen[0] + " / " + seen[3]);
            Check(seen[1].Contains("open[Open|lit]") && !seen[1].Contains("strip[]") && seen[2] == seen[1] && seen[4] == seen[1], "over the editing area both show, Open lit, steady: " + seen[1] + " / " + seen[2]);
            Check(seen[5].EndsWith("|lit]") && !seen[5].Contains("open[Open|lit]"), "over the strip the strip is lit: " + seen[5]);
            Check(Whats(events) == "show,open,hide,show,open,strip,hide", "they changed at the editing area's edge and between the two areas only: " + Whats(events));
            CheckByPlace(events, area, stripTop, "side bar at the left");
            await BatchCard(c, windowId, "ready");
            await PressDialogButton(c, windowId, DialogButton.Close);
            await CheckAreasGone(c, windowId, window, "the drop on the strip");

            // Dropped on the side bar: as before the feature, the file opens; no area, no card.
            await ClearDropTrace(c, windowId);
            await DragFiles(new[] { files[1] }, new[] { tree }, null);
            Check(await Eventually(async () => (await Docs()).Any(d => string.Equals((string?)d["path"], files[1], StringComparison.OrdinalIgnoreCase)), 8000), "dropped on the side bar the file opens, as it did before");
            Check(DropEvents(await DropTrace(c, windowId)).Count == 0 && (string?)((await Batch(c, windowId))["card"] as JObject)?["mode"] == "closed", "with no drop area and no card");
            await CloseDropped();

            // The side bar on the right.
            await c.Call("test.settings.set", new { windowId, name = "SidePaneOnRight", value = true });
            await Task.Delay(1200);
            (area, main, strip, tree) = await Places();
            stripTop = (int)area[3] - (int)(await DropTrace(c, windowId))["strip"]!;
            notes.Add($"side bar on the right: editing area {area.ToString(Formatting.None)}, a tree row at {tree}");
            Check(tree.x >= (int)area[2], "the side bar is at the right of the editing area now");
            await ClearDropTrace(c, windowId);
            seen.Clear();
            var bounds = "";
            // (To the side bar by way of the title bar: straight from the drag's start at the screen's corner the pointer
            // would cross the editing area, and the areas show there - rightly.)
            await DragFiles(new[] { files[2] }, new[] { (tree.x, Math.Max(2, (int)area[1] - 70)), tree, main, strip }, async at =>
            {
                var p = at - 1;
                if (p < 0) return;
                seen[p] = DropLabels(window);
                notes.Add($"shot, side bar on the right, point {p}: " + Screenshot($"DS14-right-{p}"));
                if (p == 2 && FindIn(window, "SendDropStripLabel") is { } label) { var r = label.Current.BoundingRectangle; bounds = $"{(int)r.Left},{(int)r.Right}"; }
                await Task.CompletedTask;
            });
            events = DropEvents(await DropTrace(c, windowId));
            Check(seen[0] == "open[] strip[]" && seen[1].Contains("open[Open|lit]") && seen[2].EndsWith("|lit]"), "nothing over the side bar, the areas over the editing area: " + string.Join("; ", seen.Values));
            Check(Whats(events) == "show,open,strip,hide", "changed at the edges only: " + Whats(events));
            CheckByPlace(events, area, stripTop, "side bar at the right");
            var lr = bounds.Split(',').Select(int.Parse).ToArray();
            Check(lr.Length == 2 && lr[0] >= (int)area[0] && lr[1] <= (int)area[2], $"the strip is beside the side bar, not over it: label {bounds}, editing area {area[0]}..{area[2]}");
            await BatchCard(c, windowId, "ready");
            await PressDialogButton(c, windowId, DialogButton.Close);

            // The side bar hidden: the editing area, and the areas with it, take its place.
            await c.Call("test.settings.set", new { windowId, name = "SidePaneOnRight", value = false });
            await c.Call("window.setView", new { windowId, sidePane = new { open = false } });
            await Task.Delay(1200);
            var wide = (JArray)(await DropTrace(c, windowId))["area"]!;
            notes.Add($"side bar hidden: editing area {wide.ToString(Formatting.None)}");
            Check((int)wide[2] - (int)wide[0] > (int)area[2] - (int)area[0], "with the side bar hidden the editing area is wider");
            await ClearDropTrace(c, windowId);
            var whereItWas = "";
            await DragFiles(new[] { files[3] }, new[] { ((int)wide[0] + 40, ((int)wide[1] + (int)wide[3]) / 2) }, async _ =>
            {
                whereItWas = DropLabels(window);
                notes.Add("shot, side bar hidden: " + Screenshot("DS14-hidden"));
                Chord("Esc");
                await Task.Delay(400);
            });
            Check(whereItWas.Contains("open[Open|lit]"), "where the side bar was the areas show now: " + whereItWas);
            await CheckAreasGone(c, windowId, window, "a drag given up");

            // The words read in every theme: light, dark, two custom ones (a light and a dark page).
            static double Luminance(string hex)
            {
                double Channel(int v) { var x = v / 255.0; return x <= 0.03928 ? x / 12.92 : Math.Pow((x + 0.055) / 1.055, 2.4); }
                return 0.2126 * Channel(Convert.ToInt32(hex.Substring(1, 2), 16)) + 0.7152 * Channel(Convert.ToInt32(hex.Substring(3, 2), 16)) + 0.0722 * Channel(Convert.ToInt32(hex.Substring(5, 2), 16));
            }
            static double Contrast(string a, string b) { var (x, y) = (Luminance(a), Luminance(b)); return (Math.Max(x, y) + 0.05) / (Math.Min(x, y) + 0.05); }
            var centre = (((int)wide[0] + (int)wide[2]) / 2, ((int)wide[1] + (int)wide[3]) / 2);
            // A theme of the reader's own too, from the themes folder, with an accent and a page of its own.
            var themesFolder = (string)(await c.Call("test.theme.menu", new { windowId, reload = false }))["folder"]!;
            Directory.CreateDirectory(themesFolder);
            userTheme = Path.Combine(themesFolder, $"ds14-own-{run}.css");
            // And two whose accent all but is their page (a light one and a dark one): the borders must still be seen.
            paleTheme = Path.Combine(themesFolder, $"ds14-pale-{run}.css");
            File.WriteAllText(paleTheme, "/* Typedown theme\n * name: DS14 pale\n * base: light\n * accent: #ededed\n * background: #f4f4f4\n * foreground: #222222\n */\n:root { --editorBgColor: #f4f4f4; --editorColor: #222222; }\n", new System.Text.UTF8Encoding(false));
            duskTheme = Path.Combine(themesFolder, $"ds14-dusk-{run}.css");
            File.WriteAllText(duskTheme, "/* Typedown theme\n * name: DS14 dusk\n * base: dark\n * accent: #303030\n * background: #282828\n * foreground: #e8e8e8\n */\n:root { --editorBgColor: #282828; --editorColor: #e8e8e8; }\n", new System.Text.UTF8Encoding(false));
            File.WriteAllText(userTheme, "/* Typedown theme\n * name: DS14 own\n * base: light\n * accent: #2e8b57\n * background: #fff8e7\n * surface: #f3ead2\n * foreground: #2b2b2b\n * border: #e0d4b0\n */\n:root { --editorBgColor: #fff8e7; --editorColor: #2b2b2b; }\n", new System.Text.UTF8Encoding(false));
            await c.Call("test.theme.menu", new { windowId, reload = true });
            // What each must show: the theme's own accent and page (the app's light and dark: Windows' accent, the app's
            // page colours), and words that read on both.
            var systemAccent = (string)(await DropTrace(c, windowId))["colors"]!["system"]!;
            foreach (var (theme, custom, name, accent, page) in new[]
            {
                (1, "", "light", systemAccent, "#F9F9F9"), (2, "", "dark", systemAccent, "#282828"),
                (1, "sepia", "sepia", "#A1683A", "#F4ECD8"), (2, "dracula", "dracula", "#BD93F9", "#282A36"),
                (1, Path.GetFileNameWithoutExtension(userTheme), "own", "#2E8B57", "#FFF8E7"),
                (1, Path.GetFileNameWithoutExtension(paleTheme), "pale", "#EDEDED", "#F4F4F4"),
                (2, Path.GetFileNameWithoutExtension(duskTheme), "dusk", "#303030", "#282828"),
            })
            {
                await c.Call("test.settings.set", new { windowId, name = "AppTheme", value = theme });
                await c.Call("test.settings.set", new { windowId, name = "CustomTheme", value = custom });
                await Task.Delay(1500);
                JObject? colors = null;
                var shown = new List<string>();
                // Over Open, then over the strip: a picture of each, the button held.
                var stripHere = await StripAt(c, windowId);
                await DragFiles(new[] { files[3] }, new[] { centre, stripHere }, async p =>
                {
                    await Task.Delay(300);
                    colors ??= (JObject)(await DropTrace(c, windowId))["colors"]!;
                    shown.Add(DropLabels(window));
                    notes.Add($"shot, {name}, {(p == 0 ? "Open" : "Send to phone")} lit: " + Screenshot($"DS14-theme-{name}-{(p == 0 ? "open" : "send")}"));
                    if (p == 1) { Chord("Esc"); await Task.Delay(400); }
                });
                var onLit = Contrast((string)colors!["onLit"]!, (string)colors["litFill"]!);
                var onIdle = Contrast((string)colors["onIdle"]!, (string)colors["idleFill"]!);
                var tint = Contrast((string)colors["litFill"]!, (string)colors["page"]!);
                var solid = Contrast((string)colors["accent"]!, (string)colors["page"]!);
                notes.Add($"{name}: {colors.ToString(Formatting.None)}; words on the lit fill {onLit:0.0}, on the other {onIdle:0.0}; the lit fill against the page {tint:0.00} (the accent itself {solid:0.00})");
                Check(shown.Count == 2 && shown[0].Contains("open[Open|lit]") && shown[1].EndsWith("|lit]") && !shown[1].Contains("open[Open|lit]"), $"{name}: Open lit, then Send to phone lit: " + string.Join(" / ", shown));
                Check(string.Equals((string?)colors["theme"], accent, StringComparison.OrdinalIgnoreCase), $"{name}: the areas take the theme's accent {accent}: {colors["theme"]}");
                Check(string.Equals((string?)colors["page"], page, StringComparison.OrdinalIgnoreCase), $"{name}: and its page colour {page}: {colors["page"]}");
                Check((double)colors["litShare"]! <= 0.2 && (double)colors["idleShare"]! < (double)colors["litShare"]!, $"{name}: the fills are tints of the accent, the lit one stronger: {colors["litShare"]} and {colors["idleShare"]}");
                Check(tint < 1.6 && !string.Equals((string?)colors["litFill"], (string?)colors["accent"], StringComparison.OrdinalIgnoreCase), $"{name}: the lit fill is a light tint over the page, not a block of the accent ({tint:0.00} against the page)");
                var border = Contrast((string)colors["border"]!, (string)colors["page"]!);
                var idleBorder = Contrast((string)colors["idleBorder"]!, (string)colors["page"]!);
                notes.Add($"{name}: the lit border {colors["border"]} at {border:0.00} against the page, the other {colors["idleBorder"]} at {idleBorder:0.00}");
                Check(border >= 3 && idleBorder >= 1.5, $"{name}: the borders are seen on the page - the lit one {border:0.00} (3 at least), the other {idleBorder:0.00} (1.5 at least)");
                Check(!string.Equals((string?)colors["litFill"], (string?)colors["idleFill"], StringComparison.OrdinalIgnoreCase), $"{name}: the lit fill is told from the other");
                Check(onLit >= 4.5 && onIdle >= 4.5, $"{name}: the words read on the lit fill ({onLit:0.0}) and on the other ({onIdle:0.0})");
            }
        }
        finally
        {
            try { await c.Call("test.settings.set", new { windowId, name = "AppTheme", value = themeBefore ?? 0 }); } catch { }
            try { await c.Call("test.settings.set", new { windowId, name = "CustomTheme", value = customBefore ?? "" }); } catch { }
            try { await c.Call("test.settings.set", new { windowId, name = "SidePaneOnRight", value = false }); } catch { }
            try { await CloseDropped(); } catch { }
            foreach (var made in new[] { userTheme, paleTheme, duskTheme }) if (made != null) try { File.Delete(made); } catch { }
            try { await c.Call("test.theme.menu", new { windowId, reload = true }); } catch { }
        }
    });

    // ------------------------------------------------------------------------------------------------- DS15

    /// <summary>
    /// DS15 (rows 45-48, a reader's report on 1.4.5.20: "after a drag enters the editing area, even held still, Open or Send
    /// goes away"): a drag held still over the editing area keeps its areas for as long as it is held - from Explorer
    /// and from the side bar, the side bar at the left and at the right. Held 6 s over Open, then 4 s over the strip,
    /// what shows is read every half second; dropped on the strip after that, the card comes.
    /// </summary>
    private static Task DS15(List<string> notes) => OnStaging("DS15", notes, new string?[] { "DS15 phone" }, async (c, windowId, window, heading, phones, set) =>
    {
        SetProcessDpiAwarenessContext(new IntPtr(-4));
        var run = Guid.NewGuid().ToString("N").Substring(0, 8);
        var (folder, files) = DsDocs("DS15", run, 4);
        try
        {
            foreach (var right in new[] { false, true })
            {
                await c.Call("test.settings.set", new { windowId, name = "SidePaneOnRight", value = right });
                await ShowTree(c, windowId, window, folder);
                await Task.Delay(1000);
                var side = right ? "right" : "left";
                var area = (JArray)(await DropTrace(c, windowId))["area"]!;
                var main = (x: ((int)area[0] + (int)area[2]) / 2, y: ((int)area[1] + (int)area[3]) / 2 - 40);
                var strip = await StripAt(c, windowId);
                foreach (var source in new[] { "Explorer", "side bar" })
                {
                    var samples = new List<string>();
                    async Task Hold(int p)
                    {
                        // Over Open for 6 s, then over the strip for 4 s: read every half second, nothing moved.
                        var (count, want) = p == 0 ? (12, "open[Open|lit]") : (8, "|lit]");
                        for (var i = 0; i < count; i++)
                        {
                            await Task.Delay(500);
                            var now = DropLabels(window);
                            samples.Add($"{(p == 0 ? "open" : "strip")}+{(i + 1) * 500}ms {now}");
                            if (i == count / 2) notes.Add($"shot, {source}, side bar {side}, held over {(p == 0 ? "Open" : "the strip")}: " + Screenshot($"DS15-{side}-{(source == "Explorer" ? "explorer" : "sidebar")}-{p}"));
                        }
                    }
                    var runs = await BatchRuns(c, windowId);
                    await ClearDropTrace(c, windowId);
                    if (source == "Explorer") await DragFiles(new[] { files[0] }, new[] { main, strip }, Hold);
                    else await DragAlong(window, CenterOf(await DsTreeRow(window, $"ds15-{run}-2")), new[] { main, strip }, 25, 20, Hold);
                    var events = DropEvents(await DropTrace(c, windowId));
                    notes.Add($"{source}, side bar {side}: {Whats(events)}; held: " + string.Join("; ", samples.Where((_, i) => i % 4 == 0 || i == samples.Count - 1)));
                    var openGone = samples.Where(x => x.StartsWith("open+") && !x.Contains("open[Open|lit]")).ToList();
                    var stripGone = samples.Where(x => x.StartsWith("strip+") && !x.EndsWith("|lit]")).ToList();
                    Check(openGone.Count == 0, $"{source}, side bar {side}: held still over the editing area, Open stays lit the whole 6 s: " + string.Join("; ", openGone.Take(3)));
                    Check(stripGone.Count == 0, $"{source}, side bar {side}: held still over the strip, it stays lit the whole 4 s: " + string.Join("; ", stripGone.Take(3)));
                    Check(events.Count(e => e.What == "hide") == 1 && events[^1].What is "hide" or "disarmed", $"{source}, side bar {side}: put away once, at the drop: " + Whats(events));
                    var card = await BatchCard(c, windowId, "ready");
                    Check(((JArray)card["rows"]!).Count == 1, $"{source}, side bar {side}: dropped on the strip after the hold, the card comes");
                    await PressDialogButton(c, windowId, DialogButton.Close);
                    await CheckAreasGone(c, windowId, window, $"the {source} drag");
                    Check(await BatchRuns(c, windowId) == runs, "nothing sent");
                }
            }
        }
        finally
        {
            try { await c.Call("test.settings.set", new { windowId, name = "SidePaneOnRight", value = false }); } catch { }
        }
    });

    // ------------------------------------------------------------------------------------------------- DS16

    /// <summary>
    /// DS16 (row 49): the editor's web view made again after the window was up (its browser process ended: the app makes a
    /// new one, as it does after a crash; on a slow start the first is made late the same way) - a drag from Explorer held
    /// still over the editing area keeps its areas, dropped on the strip the card comes, dropped on Open the file opens.
    /// A web view whose window was made after the window's drop targets were set took the drag itself: the areas showed
    /// at the editing area's edge and went as the pointer came over the page (a reader on 1.4.5.20, from Explorer).
    /// </summary>
    private static Task DS16(List<string> notes) => OnStaging("DS16", notes, new string?[] { "DS16 phone" }, async (c, windowId, window, heading, phones, set) =>
    {
        SetProcessDpiAwarenessContext(new IntPtr(-4));
        var run = Guid.NewGuid().ToString("N").Substring(0, 8);
        var (_, files) = DsDocs("DS16", run, 2);
        async Task<JArray> Docs() => (JArray)(await c.Call("document.list", new { windowId }))["documents"]!;
        var wrappedBefore = LogLines("FileDropTarget: hwnd=").Count;
        try { await c.Call("test.webview.cdp", new { windowId, method = "Browser.crash" }); } catch (Exception ex) { notes.Add("Browser.crash: " + ex.Message.Split('\n')[0]); }
        Check(await Eventually(() => Task.FromResult(LogLines("editor: new web view made, page loading").Count > 0 || LogLines("new web view after the browser exited").Count > 0), 30000, 500), "the browser ended and the app made a new web view");
        await Task.Delay(4000);
        notes.Add($"drop targets set before: {wrappedBefore} line(s), now: {LogLines("FileDropTarget: hwnd=").Count}");
        var area = (JArray)(await DropTrace(c, windowId))["area"]!;
        var main = (x: ((int)area[0] + (int)area[2]) / 2, y: ((int)area[1] + (int)area[3]) / 2 - 40);
        var strip = await StripAt(c, windowId);
        var samples = new List<string>();
        await ClearDropTrace(c, windowId);
        await DragFiles(new[] { files[0] }, new[] { main, strip }, async p =>
        {
            for (var i = 0; i < (p == 0 ? 8 : 6); i++)
            {
                await Task.Delay(500);
                samples.Add($"{(p == 0 ? "open" : "strip")}+{(i + 1) * 500}ms {DropLabels(window)}");
            }
            notes.Add($"shot, the new web view, held over {(p == 0 ? "Open" : "the strip")}: " + Screenshot($"DS16-{p}"));
        });
        var events = DropEvents(await DropTrace(c, windowId));
        notes.Add("after the new web view: " + Whats(events) + "; held: " + string.Join("; ", samples.Where((_, i) => i % 3 == 0)));
        Check(samples.Where(x => x.StartsWith("open+")).All(x => x.Contains("open[Open|lit]")), "held over the new web view, Open shows and stays: " + string.Join("; ", samples.Where(x => x.StartsWith("open+")).Take(3)));
        Check(samples.Where(x => x.StartsWith("strip+")).All(x => x.EndsWith("|lit]")), "held over the strip, it stays lit: " + string.Join("; ", samples.Where(x => x.StartsWith("strip+")).Take(3)));
        var card = await BatchCard(c, windowId, "ready");
        Check(((JArray)card["rows"]!).Count == 1, "dropped on the strip, the card comes");
        await PressDialogButton(c, windowId, DialogButton.Close);
        await DragFiles(new[] { files[1] }, new[] { main }, null);
        Check(await Eventually(async () => (await Docs()).Any(d => string.Equals((string?)d["path"], files[1], StringComparison.OrdinalIgnoreCase)), 8000), "dropped on Open over the new web view, the file opens");
        foreach (var d in (await Docs()).Where(d => ((string?)d["path"] ?? "").Contains($"ds16-{run}")))
            try { await c.Call("document.close", new { documentId = (string)d["documentId"]! }); } catch { }
    });
}
