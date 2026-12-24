using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Automation;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

/// <summary>
/// DS01-DS12: several documents sent to the phone at once (docs/testing/drag-send-journeys.md, a case for every row of
/// its matrix). Files are dragged as Explorer drags them (an OLE drag of CF_HDROP from the driver's own window, the
/// mouse really moved: DragFiles), rows of the side bar are dragged, Ctrl- and Shift-clicked and right-clicked with the
/// real mouse and keyboard; only what the staging relay cannot be made to do (not reached, 429, an allowance used up) is
/// set through the test host (phone.fault, phone.limits, phone.usage). What the phone gets is read by the stand-in
/// phone (phone.fetchSent on the relay, the storage test machine's stand-in on own storage).
/// </summary>
internal static partial class Program
{
    private static async Task<JObject> Batch(Client c, string windowId) => JObject.Parse(await EditionGet(c, windowId, "phone.batch"));

    /// <summary>The card once it shows this mode (checking, ready, nophone, toomany, closed): what it shows.</summary>
    private static async Task<JObject> BatchCard(Client c, string windowId, string mode, int ms = 90000)
    {
        JObject? card = null;
        var there = await Eventually(async () => (card = (await Batch(c, windowId))["card"] as JObject) != null && (string?)card["mode"] == mode, ms, 250);
        Check(there, $"the card is '{mode}': " + (card?.ToString(Formatting.None) ?? "none"));
        return card!;
    }

    private static async Task<int> BatchRuns(Client c, string windowId) => (int)(await Batch(c, windowId))["runs"]!;

    /// <summary>The results of the queue's run that ends after <paramref name="runsBefore"/> runs had ended.</summary>
    private static async Task<JArray> BatchRun(Client c, string windowId, int runsBefore, int ms = 180000)
    {
        JObject? batch = null;
        var ended = await Eventually(async () => (int)(batch = await Batch(c, windowId))["runs"]! > runsBefore && !(bool)batch["running"]!, ms, 300);
        Check(ended, "the queue's run ended: " + batch?.ToString(Formatting.None));
        return (JArray)batch!["last"]!;
    }

    private static string States(JArray run) => string.Join(" ", run.Select(r => $"{Path.GetFileName((string?)r["path"])}:{r["state"]}{((string?)r["failure"] is { } f and not "None" ? "/" + f : "")}{((bool?)r["notTried"] == true ? "!" : "")}"));

    /// <summary>An object of the inbox downloaded and opened as the test phone: title, source, html, resources, doc, version.</summary>
    private static async Task<JObject> FetchObject(Client c, string windowId, string? objectId)
    {
        Check(!string.IsNullOrEmpty(objectId), "the document has an object on the relay");
        await c.Call("test.edition.set", new { windowId, name = "phone.fetchSent", value = objectId });
        var said = "";
        await Eventually(async () => (said = await EditionGet(c, windowId, "phone.testPhone")) != "", 60000, 300);
        Check(said.StartsWith("{"), "the stand-in phone downloads and opens it: " + said);
        return JObject.Parse(said);
    }

    /// <summary>What the drop areas showed since the record was cleared (phone.dropTrace), with the editing area's place
    /// on screen ("area": left, top, right, bottom), the strip's height and the colours.</summary>
    private static async Task<JObject> DropTrace(Client c, string windowId) => JObject.Parse(await EditionGet(c, windowId, "phone.dropTrace"));

    /// <summary>A point on the "Send to phone" strip: along the bottom edge of the editing area, in screen pixels.</summary>
    private static async Task<(int x, int y)> StripAt(Client c, string windowId)
    {
        var trace = await DropTrace(c, windowId);
        var area = trace["area"] as JArray ?? throw new CaseFailed("the window has no editing area: " + trace.ToString(Formatting.None));
        return (((int)area[0] + (int)area[2]) / 2, (int)area[3] - (int)trace["strip"]! / 2);
    }

    private static async Task<(int x, int y)> EditorPoint(Client c, string windowId)
    {
        var at = await c.Call("test.editor.screenPoint", new { windowId, x = 300, y = 200 });
        return ((int)at["x"]!, (int)at["y"]!);
    }

    /// <summary>Documents of a case in a folder of their own: "ds01-run-1.md" with the heading "DS01 run 1".</summary>
    private static (string Folder, List<string> Files) DsDocs(string label, string run, int count, string? folderName = null)
    {
        var folder = Path.Combine(fixtures, folderName ?? $"{label.ToLowerInvariant()}-{run}");
        Directory.CreateDirectory(folder);
        var files = new List<string>();
        for (var i = 1; i <= count; i++)
        {
            var file = Path.Combine(folder, $"{label.ToLowerInvariant()}-{run}-{i}.md");
            File.WriteAllText(file, $"# {label} {run} {i}\n\ndocument {i} of {count}, {run}\n");
            files.Add(file);
        }
        return (folder, files);
    }

    private static string DsHeading(string label, string run, int i) => $"{label} {run} {i}";

    private static string DropLabel(IntPtr window, string id) => FindIn(window, id) is { } label ? label.Current.Name + "|" + label.Current.ItemStatus : "";

    private static string BatchNotice(IntPtr window) => FindIn(window, "PhoneBatchNoticeText")?.Current.Name ?? "";

    private static async Task<AutomationElement> DsTreeRow(IntPtr window, string namePart, int ms = 10000)
    {
        AutomationElement? row = null;
        await Eventually(() => Task.FromResult((row = Deep.All(AutomationElement.FromHandle(window),
            new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.TreeItem)).Cast<AutomationElement>()
            .FirstOrDefault(e => (e.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Text))?.Current.Name
                ?? e.Current.Name).Contains(namePart))) != null), ms);
        return row ?? throw new CaseFailed($"no row '{namePart}' in the folder tree");
    }

    private static async Task ShowTree(Client c, string windowId, IntPtr window, string folder)
    {
        Check((bool)(await c.Call("test.folder.open", new { windowId, path = folder }))["opened"]!, "the folder opens in the tree");
        await CloseFolderSearch(window);
        await c.Call("window.setView", new { windowId, sidePane = new { open = true, page = "files" } });
    }

    /// <summary>A click on a row of the tree with Ctrl (0x11) or Shift (0x10) held, as a hand does it.</summary>
    private static async Task ModifiedClick(IntPtr window, AutomationElement row, ushort key)
    {
        await Activate(window);
        Send(Key(key, false));
        try
        {
            await Task.Delay(120);
            await Click(window, row);
            await Task.Delay(120);
        }
        finally { Send(Key(key, true)); }
        await Task.Delay(300);
    }

    /// <summary>Whether the open menu has this entry (MenuEntry fails the case when it has not).</summary>
    private static async Task<bool> HasMenuEntry(IntPtr window, string id)
    {
        try { return await MenuEntry(window, id) != null; }
        catch (CaseFailed) { return false; }
    }

    /// <summary>The card's Send (or Phone reading…) clicked with the mouse.</summary>
    private static async Task ClickBatchSend(IntPtr window) => await Click(window, await WaitFor(window, "PhoneBatchSend", 10000));

    // ------------------------------------------------------------------------------------------------- DS01

    /// <summary>
    /// DS01 (rows 1, 2): one Markdown file dragged from Explorer. Over the window two areas show - "Open" lit over the
    /// main area, "Send to phone" lit over the strip along the bottom - and are gone after. Dropped on the main area it
    /// opens as before, no card. Dropped on the strip nothing is sent at once: the card lists it with its size; Send
    /// (clicked) sends it - the status bar says "Sending 1/1", a notice says it was sent, the reader's tab is the same
    /// and the file is not opened - and the stand-in phone gets it.
    /// </summary>
    private static Task DS01(List<string> notes) => OnStaging("DS01", notes, new string?[] { "DS01 phone" }, async (c, windowId, window, heading, phones, set) =>
    {
        SetProcessDpiAwarenessContext(new IntPtr(-4));
        var run = Guid.NewGuid().ToString("N").Substring(0, 8);
        var (_, files) = DsDocs("DS01", run, 2);
        async Task<JArray> Docs() => (JArray)(await c.Call("document.list", new { windowId }))["documents"]!;
        async Task<string> Active() => (string?)(await Docs()).FirstOrDefault(d => (bool?)d["active"] == true)?["path"] ?? "";
        Check(FindIn(window, "SendDropStripLabel") == null && FindIn(window, "SendDropOpenLabel") == null, "no drop areas while nothing is dragged");

        // Onto the main area, by way of the strip: each area lit under the pointer, both gone after; the file opens.
        var main = await EditorPoint(c, windowId);
        var strip = await StripAt(c, windowId);
        var seen = new List<string>();
        await DragFiles(new[] { files[0] }, new[] { strip, main }, async p =>
        {
            await Task.Delay(300);
            seen.Add($"open[{DropLabel(window, "SendDropOpenLabel")}] strip[{DropLabel(window, "SendDropStripLabel")}]");
        });
        notes.Add("during the drag: over the strip " + seen[0] + "; over the main area " + seen[1]);
        Check(seen[0].Contains("strip[") && seen[0].Split("strip[")[1].Contains("|lit") && !seen[0].Split("strip[")[0].Contains("|lit"), "over the strip, \"Send to phone\" is lit and \"Open\" is not: " + seen[0]);
        Check(seen[1].Split("strip[")[0].Contains("|lit") && !seen[1].Split("strip[")[1].Contains("|lit"), "over the main area, \"Open\" is lit and the strip is not: " + seen[1]);
        Check(seen.All(s => s.Contains("open[") && !s.Contains("open[]") && !s.Contains("strip[]")), "both areas show during the drag: " + string.Join("; ", seen));
        Check(await Eventually(async () => (await Docs()).Any(d => string.Equals((string?)d["path"], files[0], StringComparison.OrdinalIgnoreCase)), 8000), "dropped on the main area the file opens, as before");
        Check(FindIn(window, "SendDropStripLabel") == null, "the areas are gone after the drop");
        Check((await Batch(c, windowId))["card"] is not JObject { } none || (string?)none["mode"] == "closed", "no card for a drop on the main area");

        // Onto the strip: the card, never a send at once.
        var runs = await BatchRuns(c, windowId);
        var activeBefore = await Active();
        var tabsBefore = (await Docs()).Count;
        await set("phone.fault", "slow:1500");
        await DragFiles(new[] { files[1] }, new[] { strip }, async _ => { await Task.Delay(200); seen.Add(DropLabel(window, "SendDropStripLabel")); });
        Check(seen[^1].EndsWith("|lit"), "the strip is lit under the pointer: " + seen[^1]);
        var card = await BatchCard(c, windowId, "ready");
        notes.Add("card: " + card.ToString(Formatting.None));
        notes.Add("shot, the card: " + Screenshot("DS01-1-card"));
        Check(((JArray)card["rows"]!).Count == 1 && (string?)card["rows"]![0]!["state"] == "ok" && (int)card["send"]! == 1, "the card lists the one document as ready to send");
        Check(((string?)card["rows"]![0]!["text"] ?? "").Contains("KB"), "with its size: " + card["rows"]![0]!["text"]);
        Check(await BatchRuns(c, windowId) == runs && !(bool)(await Batch(c, windowId))["running"]!, "nothing is sent before Send is clicked");
        await ClickBatchSend(window);
        var status = "";
        await Eventually(() => Task.FromResult((status = FindIn(window, "PhoneBatchStatus")?.Current.Name ?? "").Contains("1/1")), 10000, 100);
        Check(status.Contains("1/1"), "the status bar says Sending 1/1: " + status);
        notes.Add("shot, sending: " + Screenshot("DS01-2-sending"));
        var done = await BatchRun(c, windowId, runs);
        await set("phone.fault", "");
        Check(States(done) == $"{Path.GetFileName(files[1])}:Sent", "the document is sent: " + States(done));
        var notice = "";
        await Eventually(() => Task.FromResult((notice = BatchNotice(window)).Contains(Path.GetFileName(files[1]))), 10000);
        Check(notice.Contains(Path.GetFileName(files[1])), "a notice says what was sent: " + notice);
        Check(FindIn(window, "PhoneBatchRetry") == null, "nothing to try again");
        Check(await Eventually(() => Task.FromResult(FindIn(window, "PhoneBatchStatus") == null || (FindIn(window, "PhoneBatchStatus")!.Current.IsOffscreen)), 5000), "the status bar's progress is gone");
        Check(await Active() == activeBefore && (await Docs()).Count == tabsBefore, "the reader's tab is the same and no tab was opened for it");
        var got = await FetchObject(c, windowId, (string?)done[0]["object"]);
        Check((string?)got["title"] == DsHeading("DS01", run, 2) && ((string?)got["source"] ?? "").Contains($"document 2 of 2, {run}"), "the phone gets the document: " + got["title"]);
        Check((await VisibleTo(c, windowId, phones[0])).Count == 1, "one object on the relay");
        notes.Add("render: " + (await Batch(c, windowId))["render"]!.ToString(Formatting.None));
        Check(LogLines("the page off screen did not render").Count == 0, "the page off screen answered every time");
        foreach (var d in (await Docs()).Where(d => files.Contains((string?)d["path"] ?? "", StringComparer.OrdinalIgnoreCase)))
            try { await c.Call("document.close", new { documentId = (string)d["documentId"]! }); } catch { }
    });

    // ------------------------------------------------------------------------------------------------- DS02

    /// <summary>
    /// DS02 (rows 3, 4, 29): three files (.md, .markdown, .txt) dragged to the strip and sent - the status bar counts
    /// 1/3, 2/3, 3/3; meanwhile words typed in the document shown all arrive, the tab is never switched and no document
    /// of the batch is opened; all three reach the phone. The first one dragged again is the same document's next version,
    /// and its previous object is gone from the relay.
    /// </summary>
    private static Task DS02(List<string> notes) => OnStaging("DS02", notes, new string?[] { "DS02 phone" }, async (c, windowId, window, heading, phones, set) =>
    {
        SetProcessDpiAwarenessContext(new IntPtr(-4));
        var run = Guid.NewGuid().ToString("N").Substring(0, 8);
        var (folder, files) = DsDocs("DS02", run, 1);
        var second = Path.Combine(folder, $"ds02-{run}-2.markdown");
        File.WriteAllText(second, $"# {DsHeading("DS02", run, 2)}\n\na .markdown file {run}\n");
        var third = Path.Combine(folder, $"ds02-{run}-3.txt");
        File.WriteAllText(third, $"plain text {run}\nsecond line\n");
        files.Add(second);
        files.Add(third);
        async Task<JArray> Docs() => (JArray)(await c.Call("document.list", new { windowId }))["documents"]!;
        var shown = (JObject)(await Docs()).First(d => (bool?)d["active"] == true);
        var shownId = (string)shown["documentId"]!;
        // A new tab is a document without a file that was not there before: an earlier case can leave one of its own in
        // the window (MK05's untitled document, unsaved, with its marks), and "none without a file" failed before
        // anything was dragged (job 1563).
        var untitledBefore = (await Docs()).Where(d => string.IsNullOrEmpty((string?)d["path"])).Select(d => (string)d["documentId"]!).ToHashSet();
        bool NewTab(JArray docs) => docs.Any(d => string.IsNullOrEmpty((string?)d["path"]) && !untitledBefore.Contains((string)d["documentId"]!));
        notes.Add($"documents without a file in the window before: {untitledBefore.Count}");

        var runs = await BatchRuns(c, windowId);
        await set("phone.fault", "slow:1800");
        await DragFiles(files.ToArray(), await StripAt(c, windowId));
        var card = await BatchCard(c, windowId, "ready");
        Check(((JArray)card["rows"]!).Count == 3 && (int)card["send"]! == 3, "the card lists the three documents: " + card.ToString(Formatting.None));
        await ClickBatchSend(window);
        // Typed while it sends, into the document shown.
        var typed = $" typed while sending {run}";
        var point = await EditorPoint(c, windowId);
        await Click(window, point.x, point.y);
        Chord("Ctrl+End");
        await Task.Delay(200);
        Check(!NewTab(await Docs()), "no new tab comes of it");
        var progress = new List<string>();
        var actives = new HashSet<string>();
        foreach (var ch in typed)
        {
            TypeText(ch.ToString());
            await Task.Delay(120);
            var status = FindIn(window, "PhoneBatchStatus")?.Current.Name ?? "";
            if (status.Length > 0 && (progress.Count == 0 || progress[^1] != status)) progress.Add(status);
            actives.Add((string?)(await Docs()).FirstOrDefault(d => (bool?)d["active"] == true)?["documentId"] ?? "");
        }
        var done = await BatchRun(c, windowId, runs);
        await set("phone.fault", "");
        notes.Add("status bar while sending: " + string.Join(", ", progress));
        Check(States(done) == string.Join(" ", files.Select(f => Path.GetFileName(f) + ":Sent")), "all three are sent, in order: " + States(done));
        Check(progress.Any(s => s.Contains("/3")) && progress.Select(s => s).Distinct().Count() >= 2, "the status bar counted through the three: " + string.Join(", ", progress));
        Check(actives.Count == 1 && actives.Contains(shownId), "the tab shown never changed while it sent: " + string.Join(", ", actives) + " (shown " + shownId + ")");
        Check(!NewTab(await Docs()), "and typing after the card went into the document, not into a button that had the keyboard (no new tab)");
        Check(!(await Docs()).Any(d => files.Contains((string?)d["path"] ?? "", StringComparer.OrdinalIgnoreCase)), "none of the three was opened in a tab");
        var text = (string?)(await Get(c, shownId))["text"] ?? "";
        Check(text.Contains(typed.Trim()), "every character typed meanwhile is in the document: " + text.Replace("\n", "\\n"));
        // Saved, so the case's end can close it (a close refuses unsaved changes, and one left open asks when the window closes).
        try { await c.Call("document.save", new { documentId = shownId }); } catch (Exception ex) { notes.Add("the typed-in document not saved: " + ex.Message.Split('\n')[0]); }
        var first = await FetchObject(c, windowId, (string?)done[0]["object"]);
        Check((string?)first["title"] == DsHeading("DS02", run, 1), "the .md arrives: " + first["title"]);
        Check((string?)(await FetchObject(c, windowId, (string?)done[1]["object"]))["title"] == DsHeading("DS02", run, 2), "the .markdown arrives");
        var txt = await FetchObject(c, windowId, (string?)done[2]["object"]);
        Check(((string?)txt["source"] ?? "").Contains($"plain text {run}"), "the .txt arrives: " + txt["title"]);
        Check((await VisibleTo(c, windowId, phones[0])).Count == 3, "three objects on the relay");
        notes.Add("shot, the result: " + Screenshot("DS02-1-result"));

        // The same file again: the same document, the next version, the old object gone.
        runs = await BatchRuns(c, windowId);
        await DragFiles(new[] { files[0] }, await StripAt(c, windowId));
        await BatchCard(c, windowId, "ready");
        await ClickBatchSend(window);
        var again = await BatchRun(c, windowId, runs);
        var next = await FetchObject(c, windowId, (string?)again[0]["object"]);
        Check((string?)next["doc"] == (string?)first["doc"] && (long?)next["version"] == (long?)first["version"] + 1, $"sent again it is the same document's next version: v{first["version"]} then v{next["version"]}");
        var visible = await VisibleTo(c, windowId, phones[0]);
        Check(visible.Count == 3 && !visible.Contains((string)done[0]["object"]!) && visible.Contains((string)again[0]["object"]!), "its previous version is gone from the relay: " + visible.Count);
    });

    // ------------------------------------------------------------------------------------------------- DS03

    /// <summary>
    /// DS03 (rows 5-8): what a drop comes to. Documents among other files and one there twice: the card lists the
    /// document once and says how many others were left out. A picture alone: no strip at all, as before. A folder: the
    /// documents directly in it, not its subfolder's, named with the folder. 25 documents: the card says to split them
    /// and none is sent. 500 files: the card is there in a few seconds.
    /// </summary>
    private static Task DS03(List<string> notes) => OnStaging("DS03", notes, new string?[] { "DS03 phone" }, async (c, windowId, window, heading, phones, set) =>
    {
        SetProcessDpiAwarenessContext(new IntPtr(-4));
        var run = Guid.NewGuid().ToString("N").Substring(0, 8);
        var (folder, files) = DsDocs("DS03", run, 2);
        var png = Path.Combine(folder, "picture.png");
        File.WriteAllBytes(png, Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAABAAAAAICAIAAAB/FOjAAAAAE0lEQVR4nGPQqDhBEmIY1UALDQCJj7QBup2ubwAAAABJRU5ErkJggg=="));
        var pdf = Path.Combine(folder, "other.pdf");
        File.WriteAllText(pdf, "%PDF-1.4 not really");
        var strip = await StripAt(c, windowId);
        var runs = await BatchRuns(c, windowId);

        // Mixed, with a duplicate.
        await DragFiles(new[] { files[0], png, pdf, files[0] }, strip);
        var card = await BatchCard(c, windowId, "ready");
        Check(((JArray)card["rows"]!).Count == 1 && (int)card["others"]! == 2, "one document, two others left out, the duplicate once: " + card.ToString(Formatting.None));
        var others = FindIn(window, "PhoneBatchOthers")?.Current.Name ?? "";
        Check(others.Contains("2"), "the card says two files were left out: " + others);
        notes.Add("shot, others left out: " + Screenshot("DS03-1-others"));
        await PressDialogButton(c, windowId, DialogButton.Close);
        await BatchCard(c, windowId, "closed", 10000);

        // A picture alone: no strip (it goes into the document, as before).
        var during = "x";
        // (The drag is given up with Esc: dropped, the picture would go into the document, as DR01 checks.)
        await DragFiles(new[] { png }, new[] { strip }, async _ => { await Task.Delay(300); during = DropLabel(window, "SendDropStripLabel"); Chord("Esc"); await Task.Delay(300); });
        Check(during == "", "a picture alone shows no \"Send to phone\" strip: " + during);
        await Task.Delay(1000);
        Check((string?)((await Batch(c, windowId))["card"] as JObject)?["mode"] == "closed", "and no card");

        // A folder: its own documents only.
        var sub = Path.Combine(folder, "deeper");
        Directory.CreateDirectory(sub);
        File.WriteAllText(Path.Combine(sub, "inner.md"), "# inner\n\nnot sent\n");
        await DragFiles(new[] { folder }, strip);
        card = await BatchCard(c, windowId, "ready");
        var names = ((JArray)card["rows"]!).Select(r => (string?)r["name"] ?? "").ToList();
        Check(names.Count == 2 && names.All(n => n.StartsWith(Path.GetFileName(folder) + "\\")) && !names.Any(n => n.Contains("inner")), "the folder's own two documents, named with the folder, not its subfolder's: " + string.Join(", ", names));
        notes.Add("shot, a folder: " + Screenshot("DS03-2-folder"));
        await ClickBatchSend(window);
        var done = await BatchRun(c, windowId, runs);
        Check(done.Count == 2 && done.All(r => (string?)r["state"] == "Sent"), "the folder's two documents are sent: " + States(done));
        Check((await VisibleTo(c, windowId, phones[0])).Count == 2, "two objects on the relay");

        // 25 documents: none taken.
        runs = await BatchRuns(c, windowId);
        var (_, many) = DsDocs("DS03M", run, 25);
        await DragFiles(many.ToArray(), strip);
        card = await BatchCard(c, windowId, "toomany", 20000);
        var (_, said) = await PressDialogButton(c, windowId, DialogButton.Close);
        notes.Add("too many: " + said);
        Check((said ?? "").Contains("25") && (said ?? "").Contains("20"), "the card says 25 were dropped and 20 go at a time: " + said);
        await Task.Delay(1500);
        Check(await BatchRuns(c, windowId) == runs && !(bool)(await Batch(c, windowId))["running"]!, "none of them is sent");

        // 500 files, two documents among them: the card comes quickly.
        var bulk = Path.Combine(folder, "bulk");
        Directory.CreateDirectory(bulk);
        var five = new List<string>();
        for (var i = 0; i < 498; i++) { var f = Path.Combine(bulk, $"f{i:000}.png"); File.WriteAllBytes(f, new byte[] { 1, 2, 3 }); five.Add(f); }
        five.Insert(100, files[0]);
        five.Add(files[1]);
        var clock = Stopwatch.StartNew();
        await DragFiles(five.ToArray(), strip);
        var dropped = clock.ElapsedMilliseconds;
        card = await BatchCard(c, windowId, "ready", 30000);
        notes.Add($"500 files: the drag took {dropped} ms, the card was ready {clock.ElapsedMilliseconds - dropped} ms after the drop");
        Check(((JArray)card["rows"]!).Count == 2 && (int)card["others"]! == 498, "500 files: the two documents, 498 left out: rows " + ((JArray)card["rows"]!).Count + ", others " + card["others"]);
        Check(clock.ElapsedMilliseconds - dropped < 15000, "the card is ready within seconds of the drop");
        await PressDialogButton(c, windowId, DialogButton.Close);
    });

    // ------------------------------------------------------------------------------------------------- DS04

    /// <summary>
    /// DS04 (rows 9, 10): from the side bar. A file's row dragged (the real mouse) to the strip: the strip shows during
    /// the drag, the card lists the file, it is sent and the file is where it was (not moved). Three rows chosen with
    /// Ctrl and a click (marked, nothing opened) and one of them dragged: the card lists all three.
    /// </summary>
    private static Task DS04(List<string> notes) => OnStaging("DS04", notes, new string?[] { "DS04 phone" }, async (c, windowId, window, heading, phones, set) =>
    {
        SetProcessDpiAwarenessContext(new IntPtr(-4));
        var run = Guid.NewGuid().ToString("N").Substring(0, 8);
        var (folder, files) = DsDocs("DS04", run, 4);
        await ShowTree(c, windowId, window, folder);
        async Task<JArray> Docs() => (JArray)(await c.Call("document.list", new { windowId }))["documents"]!;
        var runs = await BatchRuns(c, windowId);

        var row = await DsTreeRow(window, $"ds04-{run}-1");
        var during = "";
        await Drag(window, CenterOf(row), await StripAt(c, windowId), 25, async () => { await Task.Delay(500); during = DropLabel(window, "SendDropStripLabel"); });
        notes.Add("during the drag from the tree: " + during);
        Check(during.EndsWith("|lit"), "the strip shows, lit, while a row of the tree is dragged over it: " + during);
        var card = await BatchCard(c, windowId, "ready");
        Check(((JArray)card["rows"]!).Count == 1 && ((string?)card["rows"]![0]!["path"] ?? "").Equals(files[0], StringComparison.OrdinalIgnoreCase), "the card lists the dragged file: " + card.ToString(Formatting.None));
        await ClickBatchSend(window);
        var done = await BatchRun(c, windowId, runs);
        Check(States(done) == Path.GetFileName(files[0]) + ":Sent", "it is sent: " + States(done));
        Check(File.Exists(files[0]) && Directory.GetFiles(folder).Length == 4, "the file is where it was: nothing moved");
        Check((string?)(await FetchObject(c, windowId, (string?)done[0]["object"]))["title"] == DsHeading("DS04", run, 1), "the phone gets it");

        // Three chosen with Ctrl, one of them dragged.
        var tabs = (await Docs()).Count;
        foreach (var i in new[] { 2, 3, 4 }) await ModifiedClick(window, await DsTreeRow(window, $"ds04-{run}-{i}"), 0x11);
        var marks = new List<string>();
        foreach (var i in new[] { 1, 2, 3, 4 }) marks.Add((await DsTreeRow(window, $"ds04-{run}-{i}")).Current.ItemStatus);
        notes.Add("marks: " + string.Join(",", marks));
        notes.Add("shot, three chosen: " + Screenshot("DS04-1-chosen"));
        Check(marks[0] != "marked" && marks.Skip(1).All(m => m == "marked"), "Ctrl and a click marks the three rows: " + string.Join(",", marks));
        Check((await Docs()).Count == tabs && !(await Docs()).Any(d => ((string?)d["path"] ?? "").Contains($"ds04-{run}-3")), "choosing rows opens nothing");
        runs = await BatchRuns(c, windowId);
        await Drag(window, CenterOf(await DsTreeRow(window, $"ds04-{run}-3")), await StripAt(c, windowId), 25, async () => await Task.Delay(500));
        card = await BatchCard(c, windowId, "ready");
        var listed = ((JArray)card["rows"]!).Select(r => Path.GetFileName((string?)r["path"] ?? "")).ToList();
        Check(listed.SequenceEqual(new[] { 2, 3, 4 }.Select(i => $"ds04-{run}-{i}.md")), "dragging one of the chosen rows offers all three: " + string.Join(", ", listed));
        await ClickBatchSend(window);
        done = await BatchRun(c, windowId, runs);
        Check(done.Count == 3 && done.All(r => (string?)r["state"] == "Sent"), "the three are sent: " + States(done));
        Check(Directory.GetFiles(folder).Length == 4, "the files are where they were");
        Check((await VisibleTo(c, windowId, phones[0])).Count == 4, "four objects on the relay");
    });

    // ------------------------------------------------------------------------------------------------- DS05

    /// <summary>
    /// DS05 (rows 11, 12): several chosen in the side bar (Ctrl and a click, then Shift and a click for the rows between)
    /// and their menu's "Send 3 documents to phone…". With two phones the card has a tick for each; one unticked, the
    /// documents go to the other only (the notice says so, the relay lists them to that phone alone); the next card
    /// remembers the choice.
    /// </summary>
    private static Task DS05(List<string> notes) => OnStaging("DS05", notes, new string?[] { "DS05 Alpha", "DS05 Beta" }, async (c, windowId, window, heading, phones, set) =>
    {
        SetProcessDpiAwarenessContext(new IntPtr(-4));
        var run = Guid.NewGuid().ToString("N").Substring(0, 8);
        var (alpha, beta) = (phones[0], phones[1]);
        var (folder, files) = DsDocs("DS05", run, 4);
        await ShowTree(c, windowId, window, folder);
        var runs = await BatchRuns(c, windowId);
        await ModifiedClick(window, await DsTreeRow(window, $"ds05-{run}-1"), 0x11);
        await ModifiedClick(window, await DsTreeRow(window, $"ds05-{run}-3"), 0x10);
        var marks = new List<string>();
        foreach (var i in new[] { 1, 2, 3, 4 }) marks.Add((await DsTreeRow(window, $"ds05-{run}-{i}")).Current.ItemStatus);
        Check(marks.Take(3).All(m => m == "marked") && marks[3] != "marked", "Ctrl+click then Shift+click marks rows 1 to 3: " + string.Join(",", marks));
        await Click(window, await DsTreeRow(window, $"ds05-{run}-2"), Mouse.Right);
        await Task.Delay(600);
        var entry = await MenuEntry(window, "TreeSendSelectedToPhoneItem");
        notes.Add("shot, the menu of three: " + Screenshot("DS05-1-menu"));
        Check(entry != null && entry.Current.Name.Contains("3"), "the chosen rows' menu offers to send the three: " + entry?.Current.Name);
        Check(!await HasMenuEntry(window, "TreeRenameItem"), "and nothing of one file's own (no Rename)");
        Invoke(entry!);
        var card = await BatchCard(c, windowId, "ready");
        Check(((JArray)card["rows"]!).Count == 3, "the card lists the three: " + card.ToString(Formatting.None));
        var ticks = (JArray)card["phones"]!;
        Check(ticks.Count == 2 && ticks.All(t => (bool)t["ticked"]!), "both phones ticked at first: " + ticks.ToString(Formatting.None));
        await Click(window, await WaitFor(window, "PhoneBatchPhone-" + beta, 5000));
        await Task.Delay(300);
        notes.Add("shot, one phone unticked: " + Screenshot("DS05-2-card"));
        await ClickBatchSend(window);
        var done = await BatchRun(c, windowId, runs);
        Check(done.Count == 3 && done.All(r => (string?)r["state"] == "Sent"), "the three are sent: " + States(done));
        var notice = "";
        await Eventually(() => Task.FromResult((notice = BatchNotice(window)).Contains("DS05 Alpha")), 10000);
        Check(notice.Contains("DS05 Alpha") && !notice.Contains("DS05 Beta"), "the notice says they went to the one phone only: " + notice);
        var ids = done.Select(r => (string)r["object"]!).ToList();
        var forAlpha = await VisibleTo(c, windowId, alpha);
        var forBeta = await VisibleTo(c, windowId, beta);
        Check(ids.All(forAlpha.Contains), "the chosen phone sees all three on the relay");
        Check(!ids.Any(forBeta.Contains), "the other phone sees none of them");

        // The next card remembers.
        await set("phone.batchOffer", new JArray(files[3]).ToString(Formatting.None));
        card = await BatchCard(c, windowId, "ready");
        ticks = (JArray)card["phones"]!;
        Check((bool)ticks.First(t => (string?)t["device"] == alpha)["ticked"]! && !(bool)ticks.First(t => (string?)t["device"] == beta)["ticked"]!, "the next card has the phones as chosen last time: " + ticks.ToString(Formatting.None));
        await PressDialogButton(c, windowId, DialogButton.Close);
        // A plain click ends the choice.
        await Click(window, await DsTreeRow(window, $"ds05-{run}-4"));
        await Task.Delay(800);
        Check((await DsTreeRow(window, $"ds05-{run}-1")).Current.ItemStatus != "marked", "a plain click ends the choice");
    });

    // ------------------------------------------------------------------------------------------------- DS06

    /// <summary>
    /// DS06 (rows 13, 14, 31): no phone - the card says so and its button opens Phone reading; with a phone added there
    /// the card comes back ready. Cancel: nothing sent, no notice, and the document's version is not used up (sent
    /// after, it is version 1). Send to phone switched off in the settings: no strip during a drag, the file opens as
    /// before, and several rows' menu has no send.
    /// </summary>
    private static Task DS06(List<string> notes) => OnStaging("DS06", notes, Array.Empty<string?>(), async (c, windowId, window, heading, phones, set) =>
    {
        SetProcessDpiAwarenessContext(new IntPtr(-4));
        var run = Guid.NewGuid().ToString("N").Substring(0, 8);
        var (folder, files) = DsDocs("DS06", run, 3);
        async Task<JArray> Docs() => (JArray)(await c.Call("document.list", new { windowId }))["documents"]!;
        var runs = await BatchRuns(c, windowId);
        // The result's notice of a case before this one goes by itself (12 s): this case looks for none of its own.
        await Eventually(() => Task.FromResult(BatchNotice(window) == ""), 20000, 500);
        try
        {
            await DragFiles(new[] { files[0] }, await StripAt(c, windowId));
            var card = await BatchCard(c, windowId, "nophone");
            var said = FindIn(window, "PhoneBatchNoPhone")?.Current.Name ?? "";
            notes.Add("no phone: " + said + " / button: " + FindIn(window, "PhoneBatchSend")?.Current.Name);
            notes.Add("shot, no phone: " + Screenshot("DS06-1-nophone"));
            Check(said.Length > 0, "the card says there is no phone yet");
            var shownBefore = await EditionGet(c, windowId, "phone.relayCode");
            await ClickBatchSend(window);
            await WaitFor(window, "PhoneWhere", 20000);
            // The dialog's QR code on the screen first, as a phone would find it: showing one voids the relay's codes not
            // yet redeemed (audit M1), and the test phone's own code, made before it, was voided too (redeem: 401).
            var shownCode = "";
            Check(await Eventually(async () => (shownCode = await EditionGet(c, windowId, "phone.relayCode")) != "" && shownCode != shownBefore, 20000, 300),
                "Phone reading shows its QR code: " + await EditionGet(c, windowId, "phone.mode"));
            await set("phone.addTestPhone", "DS06 phone");
            var phone = "";
            await Eventually(async () => (phone = await EditionGet(c, windowId, "phone.testPhone")) != "", 60000, 300);
            Check(phone.Length == 26, "a test phone added while Phone reading is open: " + phone);
            phones.Add(phone);
            await CloseDialogs(window, set);
            card = await BatchCard(c, windowId, "ready");
            Check((int)card["send"]! == 1, "after Phone reading the card is back, ready: " + card.ToString(Formatting.None));

            // Cancel.
            await PressDialogButton(c, windowId, DialogButton.Close);
            await BatchCard(c, windowId, "closed", 10000);
            await Task.Delay(1500);
            Check(await BatchRuns(c, windowId) == runs && !(bool)(await Batch(c, windowId))["running"]!, "cancelled: nothing is sent");
            Check(BatchNotice(window) == "" && FindIn(window, "PhoneBatchStatus") is not { Current.IsOffscreen: false }, "no notice and no progress after a cancel");
            Check((await VisibleTo(c, windowId, phone)).Count == 0, "nothing on the relay");
            // Sent now, it is the document's first version.
            await DragFiles(new[] { files[0] }, await StripAt(c, windowId));
            await BatchCard(c, windowId, "ready");
            await ClickBatchSend(window);
            var done = await BatchRun(c, windowId, runs);
            Check((long?)(await FetchObject(c, windowId, (string?)done[0]["object"]))["version"] == 1, "the cancelled card used no version: this is version 1");

            // Switched off: as before the feature.
            await c.Call("test.settings.set", new { windowId, name = "SendToPhone", value = false });
            var during = "x";
            var main = await EditorPoint(c, windowId);
            await DragFiles(new[] { files[1] }, new[] { await StripAt(c, windowId), main }, async p => { if (p == 0) { await Task.Delay(300); during = DropLabel(window, "SendDropStripLabel") + DropLabel(window, "SendDropOpenLabel"); } });
            Check(during == "", "with Send to phone off no drop area shows: " + during);
            Check(await Eventually(async () => (await Docs()).Any(d => string.Equals((string?)d["path"], files[1], StringComparison.OrdinalIgnoreCase)), 8000), "and the file opens as before");
            await ShowTree(c, windowId, window, folder);
            await ModifiedClick(window, await DsTreeRow(window, $"ds06-{run}-1"), 0x11);
            await ModifiedClick(window, await DsTreeRow(window, $"ds06-{run}-3"), 0x11);
            await Click(window, await DsTreeRow(window, $"ds06-{run}-3"), Mouse.Right);
            await Task.Delay(600);
            Check(!await HasMenuEntry(window, "TreeSendSelectedToPhoneItem"), "several rows' menu has no send while it is off");
            Check(await HasMenuEntry(window, "TreeRenameItem"), "it is the row's own menu");
            await CloseMenus();
        }
        finally
        {
            try { await CloseMenus(); } catch { }
            try { await c.Call("test.settings.set", new { windowId, name = "SendToPhone", value = true }); } catch { }
            foreach (var d in (await Docs()).Where(d => files.Contains((string?)d["path"] ?? "", StringComparer.OrdinalIgnoreCase)))
                try { await c.Call("document.close", new { documentId = (string)d["documentId"]! }); } catch { }
        }
    });

    // ------------------------------------------------------------------------------------------------- DS07

    /// <summary>
    /// DS07 (rows 15, 30): what is sent is what the editor has. A document shown with words typed and not saved, another
    /// in a background tab with unsaved words, and one not open at all with a Mermaid diagram, a sequence diagram, a
    /// formula and a local picture: the card says the two go as they are in the editor; the phone gets the unsaved words
    /// of both, and both are still unsaved after. The third, rendered off screen, has its diagrams drawn, the formula
    /// typeset and the picture in the package - the same as sent from the editor with it shown. With the page off screen
    /// out of use (phone.render page) the window's own page renders it, the tab still not switched.
    /// </summary>
    private static Task DS07(List<string> notes) => OnStaging("DS07", notes, new string?[] { "DS07 phone" }, async (c, windowId, window, heading, phones, set) =>
    {
        SetProcessDpiAwarenessContext(new IntPtr(-4));
        var run = Guid.NewGuid().ToString("N").Substring(0, 8);
        var folder = Path.Combine(fixtures, $"ds07-{run}");
        Directory.CreateDirectory(Path.Combine(folder, "images"));
        GrainyPicture(Path.Combine(folder, "images", "p.png"), 300, 200, 7);
        var shownFile = Path.Combine(folder, $"ds07-{run}-shown.md");
        File.WriteAllText(shownFile, $"# DS07 shown {run}\n\non disk\n");
        var backFile = Path.Combine(folder, $"ds07-{run}-back.md");
        File.WriteAllText(backFile, $"# DS07 back {run}\n\non disk\n");
        var richFile = Path.Combine(folder, $"ds07-{run}-rich.md");
        File.WriteAllText(richFile, $"# DS07 rich {run}\n\nText {run}.\n\n```mermaid\ngraph TD\n  A[Start {run}] --> B[End]\n```\n\n```sequence\nAlice->Bob: Hello {run}\n```\n\n$$E = mc^2$$\n\n![p](images/p.png)\n\n| a | b |\n| - | - |\n| 1 | 2 |\n");
        async Task<JArray> Docs() => (JArray)(await c.Call("document.list", new { windowId }))["documents"]!;
        async Task<string> ActivePath() => (string?)(await Docs()).FirstOrDefault(d => (bool?)d["active"] == true)?["path"] ?? "";
        var backId = await Open(c, backFile);
        var shownId = await Open(c, shownFile);
        string? richId = null;
        var autoSave = (bool?)(await c.Call("test.settings.get", new { windowId, name = "AutoSave" }))["value"] ?? false;
        var autoSaveSet = false;
        try
        {
            // Words typed into each, not saved: the background one first, then the one shown.
            async Task TypeInto(string id, string words)
            {
                await c.Call("document.focus", new { documentId = id });
                await Task.Delay(700);
                var at = await EditorPoint(c, windowId);
                await Click(window, at.x, at.y);
                Chord("Ctrl+End");
                await Task.Delay(200);
                TypeText(words);
                await Task.Delay(500);
            }
            await c.Call("test.settings.set", new { windowId, name = "AutoSave", value = false });
            autoSaveSet = true;
            await TypeInto(backId, $" unsaved in the back {run}");
            await TypeInto(shownId, $" unsaved in front {run}");
            Check(!Disk(shownFile).Contains("unsaved in front") && !Disk(backFile).Contains("unsaved in the back"), "the typed words are not on the disk");
            var runs = await BatchRuns(c, windowId);
            await DragFiles(new[] { shownFile, backFile, richFile }, await StripAt(c, windowId));
            var card = await BatchCard(c, windowId, "ready");
            notes.Add("card: " + card.ToString(Formatting.None));
            notes.Add("shot, the card: " + Screenshot("DS07-1-card"));
            var rows = (JArray)card["rows"]!;
            Check((bool)rows[0]["unsaved"]! && (bool)rows[1]["unsaved"]! && !(bool)rows[2]["unsaved"]!, "the card says the two open documents go as they are in the editor");
            await ClickBatchSend(window);
            var done = await BatchRun(c, windowId, runs);
            Check(done.All(r => (string?)r["state"] == "Sent"), "all three are sent: " + States(done));
            Check(string.Equals(await ActivePath(), shownFile, StringComparison.OrdinalIgnoreCase), "the tab shown is the same");
            var front = await FetchObject(c, windowId, (string?)done[0]["object"]);
            Check(((string?)front["source"] ?? "").Contains($"unsaved in front {run}"), "the phone gets the shown document's unsaved words: " + ((string?)front["source"])?.Replace("\n", "\\n"));
            var back = await FetchObject(c, windowId, (string?)done[1]["object"]);
            Check(((string?)back["source"] ?? "").Contains($"unsaved in the back {run}"), "and the background tab's: " + ((string?)back["source"])?.Replace("\n", "\\n"));
            Check(!Disk(shownFile).Contains("unsaved in front") && !Disk(backFile).Contains("unsaved in the back"), "sending saved neither file");
            var rich = await FetchObject(c, windowId, (string?)done[2]["object"]);
            var html = (string?)rich["html"] ?? "";
            int Count(string text, string what) => text.Split(what).Length - 1;
            notes.Add($"rich, off screen: {html.Length} chars, {Count(html, "<svg")} svg, katex {html.Contains("katex")}, resources {((JArray)rich["resources"]!).Count}");
            Check(Count(html, "<svg") >= 2, "the Mermaid and the sequence diagram are drawn (two SVGs at least): " + Count(html, "<svg"));
            Check(html.Contains("katex"), "the formula is typeset");
            Check(((JArray)rich["resources"]!).Count == 1 && html.Contains("assets/1.png"), "the local picture is in the package");
            Check(html.Contains("<table"), "the table is a table");
            var render = (JObject)(await Batch(c, windowId))["render"]!;
            notes.Add("render: " + render.ToString(Formatting.None));
            Check((int)render["offscreen"]! >= 3 && (int)render["started"]! >= 1, "rendered by the page off screen: " + render.ToString(Formatting.None));

            // The same document sent from the editor, shown: the same page.
            richId = await Open(c, richFile);
            await Task.Delay(1500);
            Invoke(await WaitFor(window, "SendToPhoneStatus", 10000));
            await SentNotice(window, $"DS07 rich {run}");
            var shownRich = await FetchObject(c, windowId, await EditionGet(c, windowId, "phone.lastSent"));
            var shownHtml = (string?)shownRich["html"] ?? "";
            string Plain(string page) => System.Text.RegularExpressions.Regex.Replace(System.Text.RegularExpressions.Regex.Replace(page, "<[^>]+>", " "), "\\s+", " ").Trim();
            notes.Add($"rich, from the editor: {shownHtml.Length} chars, {Count(shownHtml, "<svg")} svg");
            Check(Count(shownHtml, "<svg") == Count(html, "<svg") && ((JArray)shownRich["resources"]!).Count == 1, "as many diagrams and pictures as off screen");
            if (Plain(shownHtml) != Plain(html)) notes.Add("off screen: " + Plain(html) + " /// from the editor: " + Plain(shownHtml));
            Check(Plain(shownHtml) == Plain(html), "and the same words, in the same order, as rendered off screen");
            Check((string?)shownRich["doc"] == (string?)rich["doc"] && (long?)shownRich["version"] == (long?)rich["version"] + 1, "it is the same document's next version");
            await c.Call("document.close", new { documentId = richId });
            richId = null;

            // The page off screen out of use: the window's own page renders it, the tab not switched.
            await c.Call("document.focus", new { documentId = shownId });
            await Task.Delay(500);
            await set("phone.render", "page");
            runs = await BatchRuns(c, windowId);
            await set("phone.batchOffer", new JArray(richFile).ToString(Formatting.None));
            await BatchCard(c, windowId, "ready");
            await ClickBatchSend(window);
            done = await BatchRun(c, windowId, runs);
            Check(States(done).EndsWith(":Sent"), "sent with the window's page rendering: " + States(done));
            var byPage = await FetchObject(c, windowId, (string?)done[0]["object"]);
            Check(Plain((string?)byPage["html"] ?? "") == Plain(html) && Count((string?)byPage["html"] ?? "", "<svg") == Count(html, "<svg"), "the same page as off screen");
            Check((int)(await Batch(c, windowId))["render"]!["page"]! >= 1, "it was the window's page that rendered");
            Check(string.Equals(await ActivePath(), shownFile, StringComparison.OrdinalIgnoreCase), "the tab shown is still the same");
            Check(((string?)(await Get(c, shownId))["text"] ?? "").Contains($"unsaved in front {run}"), "and its unsaved words are still there");
        }
        finally
        {
            try { await set("phone.render", ""); } catch { }
            if (autoSaveSet) try { await c.Call("test.settings.set", new { windowId, name = "AutoSave", value = autoSave }); } catch { }
            foreach (var id in new[] { shownId, backId, richId })
                if (id != null)
                {
                    // Saved first: a close refuses a document with unsaved changes (and one left open asks at the next close of the window).
                    try { await c.Call("document.save", new { documentId = id }); } catch { }
                    try { await c.Call("document.close", new { documentId = id }); } catch (Exception ex) { notes.Add("not closed: " + ex.Message.Split('\n')[0]); }
                }
            notes.Add("the page off screen, in the log: " + string.Join(" | ", LogLines("offscreen renderer").TakeLast(6)));
        }
    });

    // ------------------------------------------------------------------------------------------------- DS08

    /// <summary>
    /// DS08 (rows 16-20): the relay's allowance against the whole batch, before anything is sent. With small limits (300 KB
    /// a document, 20 a day of which 17 are used): a document too large even with its pictures packed smaller is greyed
    /// with both sizes, one that fits only with its picture made smaller goes (and arrives smaller), and of the rest
    /// only as many as today has left - "3 of 6 can be sent"; Send sends exactly those. With little space left, the one
    /// that does not fit is greyed and a smaller one goes. With today's uploads used up there is nothing to send.
    /// </summary>
    private static Task DS08(List<string> notes) => OnStaging("DS08", notes, new string?[] { "DS08 phone" }, async (c, windowId, window, heading, phones, set) =>
    {
        SetProcessDpiAwarenessContext(new IntPtr(-4));
        var run = Guid.NewGuid().ToString("N").Substring(0, 8);
        var (folder, small) = DsDocs("DS08", run, 4);
        Directory.CreateDirectory(Path.Combine(folder, "images"));
        var random = new Random(8);
        var noise = new byte[700 * 1024];
        random.NextBytes(noise);
        var big = Path.Combine(folder, $"ds08-{run}-big.md");
        File.WriteAllText(big, $"# DS08 big {run}\n\n" + string.Join("\n\n", Enumerable.Range(0, 70).Select(i => Convert.ToBase64String(noise, i * 10000, 10000))) + "\n");
        GrainyPicture(Path.Combine(folder, "images", "photo.png"), 1000, 700, 3);
        var pictured = Path.Combine(folder, $"ds08-{run}-pictured.md");
        File.WriteAllText(pictured, $"# DS08 pictured {run}\n\n![photo](images/photo.png)\n");
        notes.Add($"the picture: {new FileInfo(Path.Combine(folder, "images", "photo.png")).Length / 1024} KB as PNG; the big text: {new FileInfo(big).Length / 1024} KB");
        string Limits(int perDay) => new JObject { ["tier"] = "free", ["document_bytes"] = 300 * 1024, ["stored_bytes"] = 1024 * 1024, ["days"] = 3, ["per_day"] = perDay }.ToString(Formatting.None);
        try
        {
            await set("phone.limits", Limits(20));
            await set("phone.usage", "{\"today\":17,\"stored\":0}");
            var runs = await BatchRuns(c, windowId);
            await DragFiles(new[] { big, pictured }.Concat(small).ToArray(), await StripAt(c, windowId));
            var card = await BatchCard(c, windowId, "ready", 120000);
            notes.Add("card: " + card.ToString(Formatting.None));
            notes.Add("shot, the allowance: " + Screenshot("DS08-1-allowance"));
            var states = ((JArray)card["rows"]!).Select(r => (string?)r["state"]).ToList();
            Check(string.Join(",", states) == "OverDocument,ok,ok,ok,OverPerDay,OverPerDay", "too large / fits smaller / two more / the day's rest: " + string.Join(",", states));
            var allowance = (string?)card["allowance"] ?? "";
            Check(allowance.Contains("3") && allowance.Contains("6"), "the card says 3 of 6 can be sent: " + allowance);
            Check(((string?)card["rows"]![0]!["text"] ?? "").Contains("MB"), "the one too large says its size and the limit: " + card["rows"]![0]!["text"]);
            Check(FindIn(window, "PhoneBatchSend")?.Current.Name.Contains("3") == true, "Send says 3: " + FindIn(window, "PhoneBatchSend")?.Current.Name);
            await ClickBatchSend(window);
            var done = await BatchRun(c, windowId, runs);
            Check(done.Count == 3 && done.All(r => (string?)r["state"] == "Sent"), "exactly the three that can go are sent: " + States(done));
            var notice = "";
            await Eventually(() => Task.FromResult((notice = BatchNotice(window)).Length > 0), 10000);
            notes.Add("notice: " + notice.Replace("\n", " / "));
            var photo = await FetchObject(c, windowId, (string?)done[0]["object"]);
            Check((long)photo["bytes"]! <= 300 * 1024 && ((JArray)photo["resources"]!).Count == 1, $"the pictured one arrives within the limit, its picture smaller: {photo["bytes"]} bytes, {photo["resources"]!.ToString(Formatting.None)}");
            Check((await VisibleTo(c, windowId, phones[0])).Count == 3, "three objects on the relay");

            // Little space left: the larger one does not fit, the small one does.
            await set("phone.usage", "{\"today\":0,\"stored\":" + (1024 * 1024 - 20 * 1024) + "}");
            await set("phone.batchOffer", new JArray(pictured, small[0]).ToString(Formatting.None));
            card = await BatchCard(c, windowId, "ready", 120000);
            states = ((JArray)card["rows"]!).Select(r => (string?)r["state"]).ToList();
            Check(string.Join(",", states) == "OverSpace,ok", "over the space left / fits: " + string.Join(",", states) + " " + card["allowance"]);
            notes.Add("space: " + card["allowance"]);
            await PressDialogButton(c, windowId, DialogButton.Close);

            // Today's uploads used up: nothing to send.
            await set("phone.usage", "{\"today\":20,\"stored\":0}");
            runs = await BatchRuns(c, windowId);
            await set("phone.batchOffer", new JArray(small[0], small[1]).ToString(Formatting.None));
            card = await BatchCard(c, windowId, "ready", 60000);
            Check((int)card["send"]! == 0 && ((JArray)card["rows"]!).All(r => (string?)r["state"] == "OverPerDay"), "nothing can be sent today: " + card.ToString(Formatting.None));
            notes.Add("shot, nothing today: " + Screenshot("DS08-2-none"));
            Check(FindIn(window, "PhoneBatchSend")?.Current.IsEnabled == false, "Send is not enabled");
            await PressDialogButton(c, windowId, DialogButton.Close);
            Check(await BatchRuns(c, windowId) == runs, "and nothing was sent");
        }
        finally
        {
            try { await set("phone.limits", ""); } catch { }
            try { await set("phone.usage", ""); } catch { }
        }
    });

    // ------------------------------------------------------------------------------------------------- DS09

    /// <summary>
    /// DS09 (own storage; rows 2-4, 11, 12, 22): on one's own WebDAV with two stand-in phones. Three files dragged to the
    /// strip: the card has no allowance line (own storage has no such limits) and a tick for each phone; sent, both
    /// phones receive the three. One sent again: received again as the same title. Sent to one phone only: the other
    /// receives nothing. The storage not reached from the second document on: the first arrives, the rest are said not
    /// sent, and Try again sends them once it is reached.
    /// </summary>
    private static async Task DS09(List<string> notes)
    {
        using var c = await Session("e2e DS09");
        SetProcessDpiAwarenessContext(new IntPtr(-4));
        var run = Guid.NewGuid().ToString("N").Substring(0, 8);
        var (_, files) = DsDocs("DS09", run, 3);
        var id = await Open(c, Fixture($"ds09-{run}.md", $"# DS09 shown {run}\n\nthe document the reader is on\n"));
        var windowId = await WindowIdOf(c, id);
        var window = await WindowOf(windowId, c);
        async Task Set(string name, string value = "") => await c.Call("test.edition.set", new { windowId, name, value });
        try
        {
            await Eventually(async () => (await EditionGet(c, windowId, "phone.testPhone")) != "", 15000, 300);
            await Set("phone.consent", "given");
            await Set("phone.qrCompact", "off");
            await Set("phone.storage", new JObject { ["kind"] = "webdav", ["url"] = DavUrl, ["folder"] = $"e2e/ds09-{run}/", ["user"] = DavUser, ["secret"] = DavPass, ["name"] = $"DS09 dav {run}" }.ToString());
            await Eventually(async () => (await EditionGet(c, windowId, "phone.testPhone")) != "", 30000, 300);
            Check(await EditionGet(c, windowId, "phone.testPhone") == "reset", "own storage set");
            await Set("phone.pairing");
            await Eventually(async () => await EditionGet(c, windowId, "phone.mode") == "passphrase", 15000, 300);
            var before = await EditionGet(c, windowId, "phone.qrText");
            await Set("phone.storageSecret", "qr:ds09 passphrase");
            await Click(window, await WaitFor(window, "PhoneQrShow"));
            var qr = "";
            await Eventually(async () => (qr = await EditionGet(c, windowId, "phone.qrText")).Length > 0 && qr != before, 20000, 300);
            var one = (string)(await Standin("join", new { qr, passphrase = "ds09 passphrase", name = "DS09 One", features = new[] { "to" } }))["device"]!;
            var two = (string)(await Standin("join", new { qr, passphrase = "ds09 passphrase", name = "DS09 Two", features = new[] { "to" } }))["device"]!;
            // The dialog sees them (the state then lists both), then it is closed.
            await WaitFor(window, "PhoneRow-" + one, 60000);
            await WaitFor(window, "PhoneRow-" + two, 60000);
            await CloseDialogs(window, Set);
            async Task<List<string>> Received(string device) => ((JArray)(await Standin("receive", new { device }))["received"]!).Select(r => (string?)r["title"] ?? "").ToList();

            var runs = await BatchRuns(c, windowId);
            await DragFiles(files.ToArray(), await StripAt(c, windowId));
            var card = await BatchCard(c, windowId, "ready");
            notes.Add("card: " + card.ToString(Formatting.None));
            notes.Add("shot, own storage: " + Screenshot("DS09-1-card"));
            Check(((JArray)card["rows"]!).Count == 3 && (int)card["send"]! == 3 && (string?)card["allowance"] == "", "three documents, no allowance line on own storage");
            Check(((JArray)card["phones"]!).Count == 2 && ((JArray)card["phones"]!).All(t => (bool)t["ticked"]!), "a tick for each of the two phones");
            await ClickBatchSend(window);
            var done = await BatchRun(c, windowId, runs);
            Check(done.All(r => (string?)r["state"] == "Sent"), "the three are sent: " + States(done));
            var expected = Enumerable.Range(1, 3).Select(i => DsHeading("DS09", run, i)).ToList();
            var gotOne = await Received(one);
            var gotTwo = await Received(two);
            Check(expected.All(gotOne.Contains) && gotOne.Count == 3, "the first phone receives the three: " + string.Join(", ", gotOne));
            Check(expected.All(gotTwo.Contains) && gotTwo.Count == 3, "the second phone too: " + string.Join(", ", gotTwo));

            // Again, to the first phone only.
            runs = await BatchRuns(c, windowId);
            await DragFiles(new[] { files[0] }, await StripAt(c, windowId));
            await BatchCard(c, windowId, "ready");
            await Click(window, await WaitFor(window, "PhoneBatchPhone-" + two, 5000));
            await ClickBatchSend(window);
            done = await BatchRun(c, windowId, runs);
            Check(States(done).EndsWith(":Sent"), "sent again: " + States(done));
            gotOne = await Received(one);
            gotTwo = await Received(two);
            Check(gotOne.Count == 1 && gotOne[0] == expected[0], "the chosen phone receives the new version: " + string.Join(", ", gotOne));
            Check(gotTwo.Count == 0, "the other phone receives nothing: " + string.Join(", ", gotTwo));

            // The storage not reached from the second upload on.
            runs = await BatchRuns(c, windowId);
            await Set("phone.fault", "offline@2");
            await Set("phone.batchOffer", new JArray(files.ToArray()).ToString(Formatting.None));
            card = await BatchCard(c, windowId, "ready");
            // Both phones again.
            if (!(bool)((JArray)card["phones"]!).First(t => (string?)t["device"] == two)["ticked"]!) await Click(window, await WaitFor(window, "PhoneBatchPhone-" + two, 5000));
            await ClickBatchSend(window);
            done = await BatchRun(c, windowId, runs);
            notes.Add("not reached from the second: " + States(done));
            Check(States(done) == $"{Path.GetFileName(files[0])}:Sent {Path.GetFileName(files[1])}:Failed/Offline {Path.GetFileName(files[2])}:Failed/Offline!", "the first arrives, the second fails after one more try, the third is not tried: " + States(done));
            var retry = await WaitFor(window, "PhoneBatchRetry", 10000);
            notes.Add("shot, not reached: " + Screenshot("DS09-2-offline"));
            await Set("phone.fault", "");
            runs = await BatchRuns(c, windowId);
            await Click(window, retry);
            done = await BatchRun(c, windowId, runs);
            Check(done.Count == 2 && done.All(r => (string?)r["state"] == "Sent"), "Try again sends the two: " + States(done));
            gotOne = await Received(one);
            Check(gotOne.Count == 3 && expected.All(gotOne.Contains), "the phone has each of the three once: " + string.Join(", ", gotOne));
        }
        finally
        {
            try { await Set("phone.fault", ""); } catch { }
            try { await Set("phone.closeDialog"); } catch { }
            try { await c.Call("test.dialog.press", new { windowId, button = "close" }); } catch { }
            try { await Set("phone.reset"); await Eventually(async () => (await EditionGet(c, windowId, "phone.testPhone")) != "", 60000, 300); } catch { }
            try { await c.Call("document.close", new { documentId = id }); } catch { }
        }
    }

    // ------------------------------------------------------------------------------------------------- DS10

    /// <summary>
    /// DS10 (rows 21-24): what goes wrong part way. Cancelled from the status bar (clicked) while the second of five is
    /// under way: the first is sent, the rest are not, nothing half-sent is on the relay, and "Try the unsent again"
    /// sends them. The relay not reached from the third on: two arrive, the third fails after one more try, the rest
    /// are not tried (no timeout waited out for each); tried again once it is reached, each arrives once. The day's
    /// uploads used up at the second: said, and the rest not tried. A short wait the relay asks for: "Waiting for the
    /// relay…", then all arrive.
    /// </summary>
    private static Task DS10(List<string> notes) => OnStaging("DS10", notes, new string?[] { "DS10 phone" }, async (c, windowId, window, heading, phones, set) =>
    {
        SetProcessDpiAwarenessContext(new IntPtr(-4));
        var run = Guid.NewGuid().ToString("N").Substring(0, 8);
        var (_, files) = DsDocs("DS10", run, 5);
        async Task<int> Offer(IEnumerable<string> which)
        {
            var before = await BatchRuns(c, windowId);
            await set("phone.batchOffer", new JArray(which.ToArray()).ToString(Formatting.None));
            await BatchCard(c, windowId, "ready");
            await ClickBatchSend(window);
            return before;
        }
        try
        {
            // Cancel while the second is under way.
            await set("phone.fault", "slow:3000");
            var runs = await Offer(files);
            Check(await Eventually(async () => (int)(await Batch(c, windowId))["position"]! == 2, 30000, 150), "the second document is under way");
            await Click(window, await WaitFor(window, "PhoneBatchCancel", 5000));
            var done = await BatchRun(c, windowId, runs);
            await set("phone.fault", "");
            notes.Add("cancelled: " + States(done));
            Check((string?)done[0]["state"] == "Sent" && done.Skip(2).All(r => (string?)r["state"] == "Canceled") && (string?)done[1]["state"] is "Canceled" or "Sent", "the first is sent, the rest are cancelled: " + States(done));
            var sentNow = done.Where(r => (string?)r["state"] == "Sent").Select(r => (string)r["object"]!).ToList();
            var visible = await VisibleTo(c, windowId, phones[0]);
            Check(visible.Count == sentNow.Count && sentNow.All(visible.Contains), $"only what was sent is on the relay: {visible.Count} object(s)");
            var notice = "";
            await Eventually(() => Task.FromResult((notice = BatchNotice(window)).Length > 0), 10000);
            notes.Add("notice: " + notice.Replace("\n", " / "));
            notes.Add("shot, cancelled: " + Screenshot("DS10-1-cancelled"));
            Check(done.All(r => notice.Contains(Path.GetFileName((string)r["path"]!))), "the notice names every document with its result");
            Check(FindIn(window, "PhoneBatchStatus") is not { Current.IsOffscreen: false }, "the status bar's progress is gone");
            runs = await BatchRuns(c, windowId);
            await Click(window, await WaitFor(window, "PhoneBatchRetry", 5000));
            var retried = await BatchRun(c, windowId, runs);
            Check(retried.Count == 5 - sentNow.Count && retried.All(r => (string?)r["state"] == "Sent"), "Try again sends the unsent ones: " + States(retried));
            Check((await VisibleTo(c, windowId, phones[0])).Count == 5, "each of the five is on the relay once");

            // Not reached from the third upload on.
            await set("phone.fault", "offline@3");
            var clock = Stopwatch.StartNew();
            runs = await Offer(files);
            done = await BatchRun(c, windowId, runs);
            notes.Add($"not reached from the third: {States(done)} in {clock.ElapsedMilliseconds / 1000} s");
            var names = files.Select(Path.GetFileName).ToList();
            Check(States(done) == $"{names[0]}:Sent {names[1]}:Sent {names[2]}:Failed/Offline {names[3]}:Failed/Offline! {names[4]}:Failed/Offline!", "two arrive, the third fails after one more try, the rest are not tried: " + States(done));
            Check(clock.ElapsedMilliseconds < 60000, "no timeout is waited out for each of the rest");
            await Eventually(() => Task.FromResult((notice = BatchNotice(window)).Contains(names[4]!)), 10000);
            notes.Add("notice: " + notice.Replace("\n", " / "));
            notes.Add("shot, not reached: " + Screenshot("DS10-2-offline"));
            await set("phone.fault", "");
            runs = await BatchRuns(c, windowId);
            await Click(window, await WaitFor(window, "PhoneBatchRetry", 5000));
            retried = await BatchRun(c, windowId, runs);
            Check(retried.Count == 3 && retried.All(r => (string?)r["state"] == "Sent"), "reached again, Try again sends the three: " + States(retried));
            Check((await VisibleTo(c, windowId, phones[0])).Count == 5, "still five objects: each document once, the new versions in the old ones' place");

            // The day's uploads used up at the second.
            await set("phone.fault", "perday@2");
            runs = await Offer(files.Take(3));
            done = await BatchRun(c, windowId, runs);
            notes.Add("the day used up: " + States(done) + " / " + done[1]["said"]);
            Check(States(done) == $"{names[0]}:Sent {names[1]}:Failed/PerDay {names[2]}:Failed/PerDay!", "the first arrives, the second meets the day's limit, the third is not tried: " + States(done));
            Check(((string?)done[1]["said"] ?? "").Length > 0 && ((string?)done[2]["said"] ?? "").Length > 0, "each says why in words");
            await set("phone.fault", "");

            // A short wait the relay asks for.
            await set("phone.fault", "burst:4@2");
            clock.Restart();
            runs = await Offer(files.Take(3));
            var waiting = await Eventually(async () => (bool)(await Batch(c, windowId))["waiting"]!, 30000, 100);
            var status = FindIn(window, "PhoneBatchStatus")?.Current.Name ?? "";
            done = await BatchRun(c, windowId, runs);
            notes.Add($"a wait asked for: {States(done)} in {clock.ElapsedMilliseconds / 1000} s; the status bar meanwhile: {status}");
            Check(waiting, "the queue waits for the relay");
            Check(done.All(r => (string?)r["state"] == "Sent"), "after the wait all arrive: " + States(done));
            Check(clock.ElapsedMilliseconds >= 4000, "the wait was waited out");
            Check(LogLines("the page off screen did not render").Count == 0, "the page off screen answered every time in this run");
        }
        finally
        {
            try { await set("phone.fault", ""); } catch { }
        }
    });

    // ------------------------------------------------------------------------------------------------- DS11

    /// <summary>
    /// DS11 (rows 25-27): a file deleted and one locked by another program between the card and the send: each is said
    /// plainly, the others go. A text file of 9 MB: greyed on the card, never rendered. A second drop while the queue
    /// runs: its documents go to the queue's end - the status bar's total grows, one notice has both drops' results.
    /// </summary>
    private static Task DS11(List<string> notes) => OnStaging("DS11", notes, new string?[] { "DS11 phone" }, async (c, windowId, window, heading, phones, set) =>
    {
        SetProcessDpiAwarenessContext(new IntPtr(-4));
        var run = Guid.NewGuid().ToString("N").Substring(0, 8);
        var (folder, files) = DsDocs("DS11", run, 6);
        FileStream? held = null;
        try
        {
            var runs = await BatchRuns(c, windowId);
            await DragFiles(files.Take(3).ToArray(), await StripAt(c, windowId));
            var card = await BatchCard(c, windowId, "ready");
            Check((int)card["send"]! == 3, "three ready on the card");
            File.Delete(files[1]);
            held = new FileStream(files[2], FileMode.Open, FileAccess.ReadWrite, FileShare.None);
            await ClickBatchSend(window);
            var done = await BatchRun(c, windowId, runs);
            held.Dispose();
            held = null;
            notes.Add("deleted and locked: " + States(done) + " / " + done[1]["said"] + " / " + done[2]["said"]);
            Check(States(done) == $"{Path.GetFileName(files[0])}:Sent {Path.GetFileName(files[1])}:Failed/Item {Path.GetFileName(files[2])}:Failed/Item", "the first goes, the deleted and the locked one fail on their own: " + States(done));
            Check((string?)done[1]["said"] != (string?)done[2]["said"] && ((string?)done[1]["said"] ?? "").Length > 0, "each says what is wrong with it");
            var notice = "";
            await Eventually(() => Task.FromResult((notice = BatchNotice(window)).Length > 0), 10000);
            notes.Add("shot, deleted and locked: " + Screenshot("DS11-1-files"));
            Check((await VisibleTo(c, windowId, phones[0])).Count == 1, "one object on the relay");
            try { await Click(window, await WaitFor(window, "PhoneBatchNoticeClose", 3000)); } catch { }

            // A very large text file.
            var huge = Path.Combine(folder, "huge.txt");
            using (var writer = new StreamWriter(huge)) for (var i = 0; i < 9 * 1024; i++) writer.WriteLine(new string((char)('a' + i % 26), 1023));
            var clock = Stopwatch.StartNew();
            await set("phone.batchOffer", new JArray(huge, files[0]).ToString(Formatting.None));
            card = await BatchCard(c, windowId, "ready");
            notes.Add($"9 MB of text: the card ready in {clock.ElapsedMilliseconds} ms: " + card["rows"]![0]!["text"]);
            Check((string?)card["rows"]![0]!["state"] == "SourceTooLarge" && (string?)card["rows"]![1]!["state"] == "ok" && (int)card["send"]! == 1, "the huge file is greyed, the other can go: " + card.ToString(Formatting.None));
            Check(clock.ElapsedMilliseconds < 20000, "it was not rendered (the card came quickly)");
            await PressDialogButton(c, windowId, DialogButton.Close);

            // A second drop while the queue runs.
            runs = await BatchRuns(c, windowId);
            await set("phone.fault", "slow:6000");
            await DragFiles(new[] { files[0], files[3] }, await StripAt(c, windowId));
            await BatchCard(c, windowId, "ready");
            await ClickBatchSend(window);
            Check(await Eventually(async () => (bool)(await Batch(c, windowId))["running"]!, 10000, 100), "the queue runs");
            await DragFiles(new[] { files[4], files[5] }, await StripAt(c, windowId));
            await BatchCard(c, windowId, "ready");
            await ClickBatchSend(window);
            var total = 0;
            var status = "";
            await Eventually(async () => { status = FindIn(window, "PhoneBatchStatus")?.Current.Name ?? status; return (total = (int)(await Batch(c, windowId))["total"]!) == 4; }, 10000, 100);
            notes.Add("after the second drop the status bar says: " + status);
            Check(total == 4 && status.Contains("/4"), "the second drop's documents are added to the queue: total " + total + ", " + status);
            done = await BatchRun(c, windowId, runs);
            await set("phone.fault", "");
            Check(done.Count == 4 && done.All(r => (string?)r["state"] == "Sent"), "one run with both drops' four documents, all sent: " + States(done));
            Check(await BatchRuns(c, windowId) == runs + 1, "it was one run");
            await Eventually(() => Task.FromResult((notice = BatchNotice(window)).Contains(Path.GetFileName(files[5]))), 10000);
            Check(new[] { files[0], files[3], files[4], files[5] }.All(f => notice.Contains(Path.GetFileName(f))), "one notice names all four: " + notice.Replace("\n", " / "));
        }
        finally
        {
            held?.Dispose();
            try { await set("phone.fault", ""); } catch { }
        }
    });

    // ------------------------------------------------------------------------------------------------- DS12

    /// <summary>
    /// DS12 (row 28): closing while the queue runs. With a second window open, closing it asks nothing and the queue
    /// goes on. Closing the last window (Alt+F4) asks: what is not sent yet, by name. "Keep sending": the window stays
    /// and the queue goes on. Asked again, "Stop sending and close": the one under way is dropped, the app closes, and
    /// what was sent before is on the relay - nothing half-sent.
    /// </summary>
    private static async Task DS12(List<string> notes)
    {
        if (StagingRelay is not { } stagingRelay)
        {
            notes.Add("skipped: TL_STAGING_RELAY not set - DS12 sends through a staging relay");
            return;
        }
        var c = await Session("e2e DS12");
        SetProcessDpiAwarenessContext(new IntPtr(-4));
        var run = Guid.NewGuid().ToString("N").Substring(0, 8);
        var (_, files) = DsDocs("DS12", run, 6);
        var id = await Open(c, Fixture($"ds12-{run}.md", $"# DS12 shown {run}\n\nthe document the reader is on\n"));
        var windowId = await WindowIdOf(c, id);
        var window = await WindowOf(windowId, c);
        async Task Set(string name, string value = "") => await c.Call("test.edition.set", new { windowId, name, value });
        async Task<string> Result()
        {
            var said = "";
            await Eventually(async () => (said = await EditionGet(c, windowId, "phone.testPhone")) != "", 60000, 300);
            return said;
        }
        string? phone = null;
        var closed = false;
        try
        {
            await Eventually(async () => (await EditionGet(c, windowId, "phone.testPhone")) != "", 15000, 300);
            await Set("phone.consent", "given");
            await Set("phone.relay", stagingRelay);
            await Set("phone.reset");
            Check(await Result() == "reset", "a new test inbox on the staging relay");
            await Set("phone.addTestPhone", "DS12 phone");
            phone = await Result();
            Check(phone.Length == 26, "a test phone in the inbox: " + phone);

            // Documents an earlier case left with unsaved changes are saved first: the window's own "save?" would come
            // after this case's question and keep the window open (job 1000, after DR01 and DS02).
            foreach (var d in (JArray)(await c.Call("document.list"))["documents"]!)
                if (!string.IsNullOrEmpty((string?)d["path"])) try { await c.Call("document.save", new { documentId = (string)d["documentId"]! }); } catch { }
            await Set("phone.fault", "slow:5000");
            var runs = await BatchRuns(c, windowId);
            await DragFiles(files.ToArray(), await StripAt(c, windowId));
            await BatchCard(c, windowId, "ready");
            await ClickBatchSend(window);
            Check(await Eventually(async () => (bool)(await Batch(c, windowId))["running"]!, 10000, 100), "the queue runs");

            // A second window, closed: nothing asked, the queue goes on.
            var other = (string)(await c.Call("test.window.open"))["windowId"]!;
            var otherWindow = await WindowOf(other, c);
            await Task.Delay(1500);
            await Activate(otherWindow);
            Chord("Alt+F4");
            Check(await Eventually(async () => ((JArray)(await c.Call("window.list"))["windows"]!).Count == 1, 15000, 300), "the second window closes without a question");
            Check((bool)(await Batch(c, windowId))["running"]!, "and the queue goes on");

            // The last window: asked.
            await Activate(window);
            Chord("Alt+F4");
            JToken? asked = null;
            Check(await Eventually(async () => { try { asked = await c.Call("test.dialog.press", new { windowId, button = "none" }); return true; } catch { return false; } }, 10000, 300), "closing the last window asks first");
            var content = (string?)asked?["content"] ?? "";
            notes.Add("asked: " + content.Replace("\n", " / "));
            notes.Add("shot, asked: " + Screenshot("DS12-1-asked"));
            Check(content.Contains(Path.GetFileName(files[5])), "it names what is not sent yet: " + content.Replace("\n", " / "));
            await PressDialogButton(c, windowId, DialogButton.Close);
            await Task.Delay(1000);
            Check(((JArray)(await c.Call("window.list"))["windows"]!).Count == 1 && (bool)(await Batch(c, windowId))["running"]!, "Keep sending: the window stays and the queue goes on");

            // Again, and stopped.
            Check(await Eventually(async () => (int)(await Batch(c, windowId))["position"]! >= 2, 30000, 200), "the first document is done");
            async Task<List<string>> Objects()
            {
                await Set("phone.objects");
                var said = await Result();
                Check(said.StartsWith("["), "the relay lists the inbox's objects to the PC: " + said);
                return JArray.Parse(said).Select(t => (string)t!).ToList();
            }
            var sentBefore = await Objects();
            await Activate(window);
            Chord("Alt+F4");
            Check(await Eventually(async () => { try { asked = await c.Call("test.dialog.press", new { windowId, button = "none" }); return true; } catch { return false; } }, 10000, 300), "asked again");
            try { await c.Call("test.dialog.press", new { windowId, button = "primary" }); } catch { }
            // The queue stopped, the window goes on closing as it always does: a document an earlier case left with unsaved
            // changes is asked about then ("save?") - answered Don't save, for each.
            closed = await Eventually(async () =>
            {
                if (Process.GetProcesses().All(p => p.Id != hostPid)) return true;
                try { await c.Call("test.dialog.press", new { windowId, button = "secondary" }); } catch { }
                return false;
            }, 40000, 700);
            Check(closed, "Stop sending and close: the app closes");
            notes.Add($"closed with {sentBefore.Count} object(s) on the relay");
            Check(LogLines("the window closes, the queue stopped with").Count > 0, "the log says the queue was stopped for the close");
            c.Dispose();
            c = await StartHostAgain(notes, "e2e DS12 after");
            windowId = (string)(await c.Call("window.list"))["windows"]![0]!["windowId"]!;
            var after = await Objects();
            Check(after.Count >= sentBefore.Count && after.Count < 6, $"what was sent before is on the relay, not all six: {after.Count}");
            Check(!(bool)(await Batch(c, windowId))["running"]!, "nothing runs after the restart");
        }
        finally
        {
            try
            {
                if (Process.GetProcesses().All(p => p.Id != hostPid)) { c.Dispose(); c = await StartHostAgain(notes, "e2e DS12 cleanup"); }
                windowId = (string)(await c.Call("window.list"))["windows"]![0]!["windowId"]!;
                try { await Set("phone.fault", ""); } catch { }
                try { await c.Call("test.dialog.press", new { windowId, button = "close" }); } catch { }
                if (phone is { Length: 26 }) try { await Set("phone.removeTestPhone", phone); await Result(); } catch (Exception ex) { notes.Add("test phone not removed: " + ex.Message); }
                try { await Set("phone.relay", ""); } catch { }
                try { await Set("phone.reset"); await Result(); } catch (Exception ex) { notes.Add("back to the build's relay: " + ex.Message); }
                foreach (var d in (JArray)(await c.Call("document.list"))["documents"]!)
                    if (((string?)d["path"] ?? "").Contains($"ds12-{run}")) try { await c.Call("document.close", new { documentId = (string)d["documentId"]! }); } catch { }
            }
            catch (Exception ex) { notes.Add("clean-up: " + ex.Message); }
            c.Dispose();
        }
    }
}
