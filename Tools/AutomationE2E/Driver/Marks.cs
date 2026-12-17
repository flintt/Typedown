using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;

/// <summary>
/// Marks in a document (the user's 54, 2026-12-03: "文档可以添加标记，快捷键在标记之间快速跳动"), through real keys and the
/// real menu. MK01: Ctrl+F2 marks three blocks (a paragraph, a list item far down, the last paragraph); a ribbon beside
/// each; F2 and Shift+F2 put the caret on the next and previous one, round the document, each brought into view; the file
/// on disk is not touched; a paragraph typed above moves them along; saved, closed and opened again they are there; the
/// file changed outside (lines added above, the last marked paragraph deleted) they are found by their text, the one whose
/// text is gone dropped; source mode shows them on their lines and jumps; reading mode jumps; Edit > Marks > Clear takes
/// them all, also after reopening. MK02: the keys are in Settings > Shortcuts and can be changed.
/// </summary>
internal static partial class Program
{
    private static string MarksFixture()
    {
        var lines = new List<string> { "# MK01 marks", "", "Intro paragraph.", "" };
        for (var i = 1; i <= 40; i++) { lines.Add($"Filler paragraph {i} with some words to fill the line."); lines.Add(""); }
        lines.AddRange(new[] { "- alpha item", "- beta item", "- gamma item", "" });
        for (var i = 41; i <= 80; i++) { lines.Add($"Filler paragraph {i} with some words to fill the line."); lines.Add(""); }
        lines.Add("Closing paragraph at the end.");
        return string.Join("\n", lines) + "\n";
    }

    // The block the caret is in (its text) and whether it is in the window, in the visual editor.
    private const string MarkCaretScript = @"JSON.stringify((() => {
        const n = getSelection().anchorNode; const e = n && (n.nodeType === 1 ? n : n.parentElement);
        const b = e && e.closest('#ag-editor-id li, #ag-editor-id p, #ag-editor-id h1');
        if (!b) return { text: null };
        const r = b.getBoundingClientRect();
        return { text: b.textContent.trim(), top: Math.round(r.top), bottom: Math.round(r.bottom), inView: r.top >= 0 && r.bottom <= innerHeight, focus: document.hasFocus() };
    })())";

    // The marks the page has, and the ribbons drawn: each with the text of the block beside it.
    private const string MarksShownScript = @"JSON.stringify((() => {
        const m = window.__typedownMarks || { marks: [] };
        const ribbons = [...document.querySelectorAll('.td-marks .td-mark')].map(x => {
            const r = x.getBoundingClientRect(); const y = r.top + r.height / 2;
            const beside = [...document.querySelectorAll('#ag-editor-id li, #ag-editor-id p, #ag-editor-id h1')].filter(b => { const q = b.getBoundingClientRect(); return q.height && y >= q.top && y <= q.bottom && !b.querySelector('li') }).map(b => b.textContent.trim());
            return { top: Math.round(r.top), left: Math.round(r.left), beside: beside[beside.length - 1] || null };
        });
        return { marks: m.marks, ribbons, cm: (() => { const e = document.querySelector('.CodeMirror'); if (!e) return 0; const cm = e.CodeMirror; let n = 0; for (let i = 0; i < cm.lineCount(); i++) if ((cm.lineInfo(i).wrapClass || '').includes('cm-td-mark')) n++; return n })() };
    })())";

    private static async Task MK01(List<string> notes)
    {
        var original = MarksFixture();
        var path = Fixture("mk01.md", original);
        using var c = await Session("e2e MK01");
        var id = await Open(c, path);
        var windowId = await WindowIdOf(c, id);
        var window = await WindowOf(windowId, c);
        async Task<JObject> Eval(string script) => JObject.Parse((string?)(await c.Call("test.editor.eval", new { windowId, script }))["result"] ?? "{}");
        async Task<JObject> Shown() => await Eval(MarksShownScript);
        async Task<string[]> MarkTexts() => ((JArray?)(await Shown())["marks"] ?? new JArray()).Select(m => (string)m["text"]!).ToArray();
        async Task<JObject> Caret() => await Eval(MarkCaretScript);
        async Task Focus()
        {
            await Activate(window);
            await c.Call("test.editor.focus", new { windowId });
            await Task.Delay(300);
        }
        // A key, then the caret's block once it is the one expected (or 3 s).
        async Task<JObject> PressFor(string chord, string expected)
        {
            Chord(chord);
            JObject at = new();
            await Eventually(async () => ((string?)(at = await Caret())["text"] ?? "").Contains(expected), 3000, 150);
            notes.Add($"{chord}: {at.ToString(Newtonsoft.Json.Formatting.None)}");
            return at;
        }
        async Task Reopen()
        {
            await c.Call("document.close", new { documentId = id, discard = true });
            await Task.Delay(800);
            id = await Open(c, path);
            windowId = await WindowIdOf(c, id);
            await Task.Delay(1500);
        }
        var wanted = new[] { "Intro paragraph.", "beta item", "Closing paragraph at the end." };
        try
        {
            await c.Call("window.setView", new { windowId, mode = "visual", bounds = new { x = 40, y = 40, width = 1300, height = 850 } });
            await Task.Delay(800);

            // Ctrl+F2 on three blocks: a paragraph at the top, a list item far down (clicked once scrolled to), the last one.
            await ClickEditorText(c, windowId, window, "Intro paragraph");
            Chord("Ctrl+F2");
            await Eval("JSON.stringify((() => { [...document.querySelectorAll('#ag-editor-id li')].find(l => l.textContent.includes('beta item')).scrollIntoView({ block: 'center' }); return {} })())");
            await Task.Delay(500);
            await ClickEditorText(c, windowId, window, "beta item");
            Chord("Ctrl+F2");
            await Focus();
            Chord("Ctrl+End");
            await Task.Delay(400);
            Chord("Ctrl+F2");
            string[] texts = Array.Empty<string>();
            await Eventually(async () => (texts = await MarkTexts()).Length == 3, 4000);
            Check(texts.SequenceEqual(wanted), $"Ctrl+F2 marked the three blocks ({string.Join(" | ", texts)})");
            await Task.Delay(500);
            var shown = await Shown();
            notes.Add("shown at the end: " + shown.ToString(Newtonsoft.Json.Formatting.None));
            Check(((JArray)shown["ribbons"]!).Any(r => ((string?)r["beside"] ?? "").Contains("Closing paragraph at the end.")), "a ribbon beside the last paragraph, in the margin");
            notes.Add("shot, marks: " + Screenshot("MK01-1-marked"));

            // F2 from the top: the list item (scrolled into view), the last paragraph, round to the first; Shift+F2 back.
            await Focus();
            Chord("Ctrl+Home");
            await Task.Delay(400);
            var at = await PressFor("F2", "Intro paragraph");
            Check(((string?)at["text"] ?? "").Contains("Intro paragraph"), "F2 from the heading: the caret on the first mark");
            at = await PressFor("F2", "beta item");
            Check(((string?)at["text"] ?? "").Contains("beta item") && (bool?)at["inView"] == true, $"F2 again: the caret on the list item far down, in the window ({at})");
            at = await PressFor("F2", "Closing");
            Check(((string?)at["text"] ?? "").Contains("Closing") && (bool?)at["inView"] == true, $"F2 again: the last paragraph ({at})");
            at = await PressFor("F2", "Intro paragraph");
            Check(((string?)at["text"] ?? "").Contains("Intro paragraph") && (bool?)at["inView"] == true, $"F2 at the last mark goes round to the first ({at})");
            at = await PressFor("Shift+F2", "Closing");
            Check(((string?)at["text"] ?? "").Contains("Closing"), $"Shift+F2 from the first mark goes round to the last ({at})");
            notes.Add("shot, after Shift+F2: " + Screenshot("MK01-2-previous"));

            // Not in the file: the file and the document as they were.
            Check(File.ReadAllText(path).Replace("\r", "") == original, "the file on disk is unchanged");
            Check(((string?)(await Get(c, id))["text"] ?? "").Replace("\r", "") == original, "the document's text is unchanged");

            // A paragraph typed above them: they move along.
            // (Paragraph > Insert paragraph before, by its key, with the caret in the marked paragraph: Ctrl+Home, End, Enter
            // left the caret at the heading's start now and then, the typing went into the heading - job 832.)
            // The page back at its top first: Shift+F2 left it at the end, the intro off screen (a click there: y outOfRange, job 837).
            await Focus();
            Chord("Ctrl+Home");
            await Task.Delay(500);
            await ClickEditorText(c, windowId, window, "Intro paragraph");
            Chord("Ctrl+Shift+Enter");
            await Task.Delay(300);
            TypeText("Added line above.");
            await Eventually(async () => ((string?)(await Get(c, id))["text"] ?? "").Contains("Added line above."), 4000);
            await Task.Delay(800);
            var lines = ((string?)(await Get(c, id))["text"] ?? "").Replace("\r", "").Split('\n');
            var marks = (JArray?)(await Shown())["marks"] ?? new JArray();
            notes.Add("after the edit above: " + marks.ToString(Newtonsoft.Json.Formatting.None));
            Check(marks.Count == 3 && marks.All(m => (int)m["line"]! < lines.Length && lines[(int)m["line"]!].Contains((string)m["text"]!)), "the marks moved with their blocks after a paragraph typed above");
            at = await PressFor("F2", "Intro paragraph");
            Check(((string?)at["text"] ?? "").Contains("Intro paragraph"), "F2 from the new paragraph: the first mark, below it");

            // Saved, closed and opened again: still there.
            Chord("Ctrl+S");
            await Eventually(async () => File.ReadAllText(path).Contains("Added line above."), 4000);
            var saved = File.ReadAllText(path).Replace("\r", "");
            notes.Add("saved, its start: " + string.Join("\\n", saved.Split('\n').Take(6)));
            // What the editor wrote is its own business (the blank lines it puts round the new paragraph); the marks are in none of it.
            Check(saved.Contains("Added line above.") && System.Text.RegularExpressions.Regex.Replace(saved.Replace("Added line above.", ""), "\n{3,}", "\n\n") == original, "the saved file is the text with the typed paragraph, nothing of the marks");
            await Reopen();
            await Eventually(async () => (texts = await MarkTexts()).Length == 3, 6000);
            Check(texts.SequenceEqual(wanted), $"closed and opened again, the three marks are there ({string.Join(" | ", texts)})");

            // Changed outside: lines added at the top, the last marked paragraph gone.
            await c.Call("document.close", new { documentId = id, discard = true });
            await Task.Delay(800);
            var outside = "# MK01 marks\n\nOne.\n\nTwo.\n\nThree.\n\n" + saved.Substring(saved.IndexOf("Added line above.", StringComparison.Ordinal)).Replace("Closing paragraph at the end.\n", "");
            File.WriteAllText(path, outside);
            id = await Open(c, path);
            windowId = await WindowIdOf(c, id);
            await Eventually(async () => (texts = await MarkTexts()).Length == 2, 6000);
            marks = (JArray?)(await Shown())["marks"] ?? new JArray();
            lines = outside.Split('\n');
            notes.Add("after the change outside: " + marks.ToString(Newtonsoft.Json.Formatting.None));
            Check(texts.SequenceEqual(new[] { "Intro paragraph.", "beta item" }), $"changed outside: the two whose text is there found again, the deleted one dropped ({string.Join(" | ", texts)})");
            Check(marks.All(m => lines[(int)m["line"]!].Contains((string)m["text"]!)), "each on the line its text is on now");

            // Source mode: on their lines, and F2 goes there.
            await c.Call("window.setView", new { windowId, mode = "source" });
            await Task.Delay(1200);
            var cm = await Shown();
            Check((int?)cm["cm"] == 2, $"source mode: the two lines marked ({cm["cm"]})");
            await Focus();
            Chord("Ctrl+Home");
            await Task.Delay(300);
            const string cmLine = "JSON.stringify((() => { const cm = document.querySelector('.CodeMirror').CodeMirror; const l = cm.getCursor().line; const r = cm.cursorCoords(null, 'window'); return { line: l, text: cm.getLine(l), inView: r.top >= 0 && r.bottom <= innerHeight } })())";
            Chord("F2");
            JObject src = new();
            await Eventually(async () => ((string?)(src = await Eval(cmLine))["text"] ?? "").Contains("Intro"), 3000);
            Chord("F2");
            await Eventually(async () => ((string?)(src = await Eval(cmLine))["text"] ?? "").Contains("beta"), 3000);
            notes.Add("source mode after F2 F2: " + src.ToString(Newtonsoft.Json.Formatting.None));
            Check((string?)src["text"] == "- beta item" && (bool?)src["inView"] == true, "source mode: F2 twice puts the caret on the list item's line, in view");
            notes.Add("shot, source mode: " + Screenshot("MK01-3-source"));

            // Reading mode: F2 brings the mark into the window.
            await c.Call("window.setView", new { windowId, mode = "visual" });
            await c.Call("test.settings.set", new { windowId, name = "ReadOnly", value = true });
            await Task.Delay(1200);
            await Eval("JSON.stringify((() => { scrollTo(0, 0); return {} })())");
            await Focus();
            Chord("F2");
            Chord("F2");
            JObject reading = new();
            const string betaView = "JSON.stringify((() => { const b = [...document.querySelectorAll('#ag-editor-id li')].find(l => l.textContent.includes('beta item')); const r = b.getBoundingClientRect(); return { top: Math.round(r.top), inView: r.top >= 0 && r.bottom <= innerHeight, y: Math.round(scrollY) } })())";
            await Eventually(async () => (bool?)(reading = await Eval(betaView))["inView"] == true, 3000);
            notes.Add("reading mode after F2 F2: " + reading.ToString(Newtonsoft.Json.Formatting.None));
            Check((bool?)reading["inView"] == true && (int?)reading["y"] > 0, "reading mode: F2 twice scrolls the list item into the window");
            notes.Add("shot, reading mode: " + Screenshot("MK01-4-reading"));
            await c.Call("test.settings.set", new { windowId, name = "ReadOnly", value = false });
            await Task.Delay(800);

            // Edit > Marks > Clear marks in this document, by the real menu: none, and none after reopening.
            await InvokeMenuBarItem(window, "ClearMarksItem", submenu: "MarksMenu");
            notes.Add($"Edit > Marks > Clear: {lastMenuBarItemSkipped ?? "invoked"}");
            await Eventually(async () => (await MarkTexts()).Length == 0, 3000);
            shown = await Shown();
            Check(((JArray)shown["marks"]!).Count == 0 && ((JArray)shown["ribbons"]!).Count == 0, "Edit > Marks > Clear: no marks, no ribbons");
            await Reopen();
            await Task.Delay(800);
            Check((await MarkTexts()).Length == 0, "opened again after clearing: none");
        }
        finally
        {
            try { await c.Call("test.settings.set", new { windowId, name = "ReadOnly", value = false }); } catch { }
            try { await c.Call("document.close", new { documentId = id, discard = true }); } catch { }
        }
    }

    private static async Task MK02(List<string> notes)
    {
        using var c = await Session("e2e MK02");
        var path = Fixture("mk02.md", "# MK02\n\nFirst.\n\nSecond.\n\nThird.\n");
        var id = await Open(c, path);
        var windowId = await WindowIdOf(c, id);
        var window = await WindowOf(windowId, c);
        async Task<string> Section() => (string?)(await c.Call("test.settings.layout", new { windowId }))["section"] ?? "";
        async Task<string> CaretText() => (string?)JObject.Parse((string?)(await c.Call("test.editor.eval", new { windowId, script = MarkCaretScript }))["result"] ?? "{}")["text"] ?? "";
        var before = (await c.Call("test.settings.get", new { windowId, name = "ShortcutNextMark" }))["value"];
        try
        {
            // The rows of the shortcuts page: the four commands there, by their settings.
            await c.Call("test.window.navigate", new { windowId, route = "Settings/Shortcut" });
            Check(await Eventually(async () => await Section() == "Shortcut", 4000), "the shortcuts page shown");
            var box = await WaitFor(window, "ShortcutSearchBox");
            var edit = box.FindFirst(System.Windows.Automation.TreeScope.Descendants, new System.Windows.Automation.PropertyCondition(System.Windows.Automation.AutomationElement.ControlTypeProperty, System.Windows.Automation.ControlType.Edit)) ?? box;
            foreach (var (setting, zh, en) in new[] { ("ShortcutToggleMark", "添加/取消标记", "Toggle Mark"), ("ShortcutNextMark", "下一个标记", "Next Mark"), ("ShortcutPreviousMark", "上一个标记", "Previous Mark"), ("ShortcutClearMarks", "清除本文档", "Clear Marks") })
            {
                var found = false;
                foreach (var search in new[] { zh, en })
                {
                    ((System.Windows.Automation.ValuePattern)edit.GetCurrentPattern(System.Windows.Automation.ValuePattern.Pattern)).SetValue(search);
                    await Task.Delay(600);
                    try { await WaitFor(window, "Shortcut." + setting, 2500); found = true; break; } catch (CaseFailed) { }
                }
                Check(found, $"Settings > Shortcuts lists {setting}");
            }
            // Next mark given Alt+Shift+F2 (Alt is Menu: 2, Shift 4).
            await c.Call("test.settings.set", new { windowId, name = "ShortcutNextMark", value = new { Modifiers = 6, Key = 113 } });
            await c.Call("test.window.navigate", new { windowId, route = "Settings/General" });
            await Eventually(async () => await Section() == "", 4000);
            await Task.Delay(1000);

            await ClickEditorText(c, windowId, window, "Third.");
            Chord("Ctrl+F2");
            await Activate(window);
            await c.Call("test.editor.focus", new { windowId });
            await Task.Delay(300);
            Chord("Ctrl+Home");
            var top = "";
            await Eventually(async () => (top = await CaretText()).Contains("MK02"), 3000);
            Check(top.Contains("MK02"), $"Ctrl+Home: the caret on the heading ('{top}')");
            Chord("F2");
            await Task.Delay(800);
            var afterF2 = await CaretText();
            Check(!afterF2.Contains("Third."), $"F2 given away does nothing (the caret in '{afterF2}')");
            Chord("Alt+Shift+F2");
            var afterNew = "";
            await Eventually(async () => (afterNew = await CaretText()).Contains("Third."), 3000);
            Check(afterNew.Contains("Third."), $"Alt+Shift+F2, given to Next mark, goes to the mark ('{afterNew}')");
            Check(File.ReadAllText(path).Replace("\r", "") == "# MK02\n\nFirst.\n\nSecond.\n\nThird.\n", "the file unchanged");
        }
        finally
        {
            try { await c.Call("test.settings.set", new { windowId, name = "ShortcutNextMark", value = before }); } catch { }
            try { if (await Section() != "") { await c.Call("test.window.navigate", new { windowId, route = "Settings/General" }); await Task.Delay(500); } } catch { }
            try { await c.Call("document.close", new { documentId = id, discard = true }); } catch { }
        }
    }

    /// <summary>
    /// MK03 (the user, 2026-12-04, trial 1.4.5.5: "F2添加标记不是在光标的位置"): Ctrl+F2 marks the block the caret is in, in
    /// a long document with Hide Done Items on (struck items folded above) and a code fence in a quotation that is a list item's text
    /// ("1. > ```text") - the page did not see that fence, took its closing one for an opening, and marked that line for
    /// every block below.
    /// A real click on a paragraph far down, Ctrl+F2: the stored mark is that paragraph's and its ribbon is beside it; a
    /// list item after the fence likewise; after switching tabs away and back, Ctrl+F2 with no click toggles the block the
    /// caret is in.
    /// </summary>
    private static async Task MK03(List<string> notes)
    {
        var lines = new List<string> { "# MK03", "", "1. First item", "2. Second item", "   1. > ```text", "      > code in a quote", "      > ```", "3. Second item after the fence", "" };
        for (var i = 1; i <= 30; i++)
        {
            lines.Add($"- ~~done item {i} struck through~~");
            if (i % 5 == 0) { lines.Add($"- open item {i}"); lines.Add(""); lines.Add($"Filler paragraph {i} with some words to fill the line."); lines.Add(""); }
        }
        lines.AddRange(new[] { "", "Target paragraph far down.", "", "Closing words." });
        var original = string.Join("\n", lines) + "\n";
        var path = Fixture("mk03.md", original);
        using var c = await Session("e2e MK03");
        var other = await Open(c, Fixture("mk03-other.md", "# Other\n\nSomething else.\n"));
        var id = await Open(c, path);
        var windowId = await WindowIdOf(c, id);
        var window = await WindowOf(windowId, c);
        async Task<JObject> Eval(string script) => JObject.Parse((string?)(await c.Call("test.editor.eval", new { windowId, script }))["result"] ?? "{}");
        async Task<string[]> MarkTexts() => ((JArray?)(await Eval(MarksShownScript))["marks"] ?? new JArray()).Select(m => (string)m["text"]!).ToArray();
        try
        {
            await c.Call("window.setView", new { windowId, mode = "visual", bounds = new { x = 40, y = 40, width = 1300, height = 850 } });
            await c.Call("test.settings.set", new { windowId, name = "HideDone", value = true });
            await Task.Delay(1200);

            // A real click on the paragraph far down (brought on screen first), Ctrl+F2.
            await Eval("JSON.stringify((() => { [...document.querySelectorAll('#ag-editor-id p')].find(p => p.textContent.includes('Target paragraph')).scrollIntoView({ block: 'center' }); return {} })())");
            await Task.Delay(500);
            await ClickEditorText(c, windowId, window, "Target paragraph far down");
            Chord("Ctrl+F2");
            string[] texts = Array.Empty<string>();
            await Eventually(async () => (texts = await MarkTexts()).Length == 1, 3000);
            // The ribbons are placed a moment after the marks change (once the typing pauses, then the next frame).
            var shown = await Eval(MarksShownScript);
            await Eventually(async () => ((JArray)(shown = await Eval(MarksShownScript))["ribbons"]!).Count > 0, 3000);
            notes.Add("after Ctrl+F2 on the target: " + shown.ToString(Newtonsoft.Json.Formatting.None));
            Check(texts.SequenceEqual(new[] { "Target paragraph far down." }), $"the mark is the clicked paragraph's ({string.Join(" | ", texts)})");
            Check(((JArray)shown["ribbons"]!).Any(r => ((string?)r["beside"] ?? "").Contains("Target paragraph far down.")), "its ribbon is beside that paragraph");
            notes.Add("shot: " + Screenshot("MK03-1-target"));

            // The list item after the unclosed fence.
            await Eval("JSON.stringify((() => { scrollTo(0, 0); return {} })())");
            await Task.Delay(400);
            await ClickEditorText(c, windowId, window, "Second item after the fence");
            Chord("Ctrl+F2");
            await Eventually(async () => (texts = await MarkTexts()).Length == 2, 3000);
            Check(texts.SequenceEqual(new[] { "Second item after the fence", "Target paragraph far down." }), $"the list item after the fence marked as itself ({string.Join(" | ", texts)})");

            // Away and back: Ctrl+F2 with no click toggles the block the caret is in.
            await c.Call("document.focus", new { documentId = other });
            await Task.Delay(1000);
            await c.Call("document.focus", new { documentId = id });
            await Task.Delay(1500);
            await Activate(window);
            await c.Call("test.editor.focus", new { windowId });
            await Task.Delay(400);
            var caret = await Eval(MarkCaretScript);
            var before = await MarkTexts();
            Chord("Ctrl+F2");
            await Eventually(async () => !(texts = await MarkTexts()).SequenceEqual(before), 3000);
            notes.Add($"back on the tab: caret {caret.ToString(Newtonsoft.Json.Formatting.None)}, marks {string.Join(" | ", before)} -> {string.Join(" | ", texts)}");
            var caretText = (string?)caret["text"] ?? "";
            var changed = texts.Except(before).Concat(before.Except(texts)).ToArray();
            Check(changed.Length == 1 && caretText.Contains(changed[0]), $"back on the tab, Ctrl+F2 toggles the caret's block ('{caretText}'; changed: {string.Join(" | ", changed)})");

            Check(File.ReadAllText(path).Replace("\r", "") == original, "the file on disk is unchanged");
        }
        finally
        {
            try { await c.Call("test.settings.set", new { windowId, name = "HideDone", value = false }); } catch { }
            foreach (var d in new[] { id, other }) try { await c.Call("document.close", new { documentId = d, discard = true }); } catch { }
        }
    }
    /// <summary>
    /// MK04 (the user's 68, 2026-12-16: "在一些情况下标记去不掉；标记表格的时候行数不对，只能标记到表格的顶部"): real clicks and
    /// Ctrl+F2. A table's row marks that row (not the table's first line), its ribbon beside it, two rows each their own;
    /// Ctrl+F2 in a marked row takes that row's mark off. An HTML block's rendering clicked after a paragraph: Ctrl+F2 marks
    /// the HTML block (the caret had stayed in the paragraph, and the paragraph's mark came and went instead), and again
    /// takes it off. Closed and opened again, the row's mark is on its row; source mode marks the caret's row line.
    /// </summary>
    private static async Task MK04(List<string> notes)
    {
        var lines = new List<string> { "# MK04", "", "Intro paragraph.", "", "| Name | Value |", "| --- | --- |" };
        for (var i = 1; i <= 6; i++) lines.Add($"| r{i} | value {i} |");
        lines.AddRange(new[] { "", "Paragraph before the HTML.", "", "<div>html block here</div>", "", "Closing words." });
        var original = string.Join("\n", lines) + "\n";
        var path = Fixture("mk04.md", original);
        int Line(string s) => lines.IndexOf(s);
        using var c = await Session("e2e MK04");
        var id = await Open(c, path);
        var windowId = await WindowIdOf(c, id);
        var window = await WindowOf(windowId, c);
        async Task<JToken?> Eval(string script) => (await c.Call("test.editor.eval", new { windowId, script }))["result"];
        async Task<int[]> MarkLines() => (JArray.Parse((string?)await Eval("JSON.stringify((window.__typedownMarks || { marks: [] }).marks)") ?? "[]")).Select(m => (int)m["line"]!).ToArray();
        // The ribbons beside a row (its cell with this text), counted.
        async Task<int> RibbonsBeside(string cell) => (int?)await Eval("(() => { const td = [...document.querySelectorAll('#ag-editor-id td, #ag-editor-id th')].find(t => t.textContent.trim() === " + Newtonsoft.Json.JsonConvert.ToString(cell) + "); if (!td) return -1; const q = td.getBoundingClientRect(); return [...document.querySelectorAll('.td-marks .td-mark')].filter(x => { const r = x.getBoundingClientRect(); return r.bottom > q.top && r.top < q.bottom }).length })()") ?? -1;
        async Task<int[]> Toggled(int[] before)
        {
            Chord("Ctrl+F2");
            int[] now = before;
            await Eventually(async () => !(now = await MarkLines()).SequenceEqual(before), 3000);
            await Task.Delay(300);
            return now;
        }
        try
        {
            await c.Call("window.setView", new { windowId, mode = "visual", bounds = new { x = 40, y = 40, width = 1300, height = 850 } });
            await Task.Delay(1000);

            // A table's row: that row.
            await ClickEditorText(c, windowId, window, "value 4");
            var m = await Toggled(Array.Empty<int>());
            notes.Add("r4: " + string.Join(",", m));
            Check(m.SequenceEqual(new[] { Line("| r4 | value 4 |") }), $"Ctrl+F2 in row r4 marks that row's line {Line("| r4 | value 4 |")}, not the table's top {Line("| Name | Value |")} (marks: {string.Join(",", m)})");
            Check(await RibbonsBeside("value 4") == 1 && await RibbonsBeside("Value") == 0, $"the ribbon beside row r4, none at the header ({await RibbonsBeside("value 4")}, {await RibbonsBeside("Value")})");
            await ClickEditorText(c, windowId, window, "value 2");
            m = await Toggled(m);
            Check(m.SequenceEqual(new[] { Line("| r2 | value 2 |"), Line("| r4 | value 4 |") }), $"row r2 marked too, each its own ({string.Join(",", m)})");
            Check(await RibbonsBeside("value 2") == 1, "a ribbon beside row r2");
            notes.Add("shot, two rows: " + Screenshot("MK04-1-rows"));
            await ClickEditorText(c, windowId, window, "value 4");
            m = await Toggled(m);
            Check(m.SequenceEqual(new[] { Line("| r2 | value 2 |") }), $"Ctrl+F2 in row r4 again takes its mark off, r2's kept ({string.Join(",", m)})");
            Check(await RibbonsBeside("value 4") == 0, "r4's ribbon gone");

            // An HTML block's rendering clicked after the paragraph before it.
            await ClickEditorText(c, windowId, window, "Paragraph before the HTML");
            var at = await Eval("(() => { const e = document.querySelector('#ag-editor-id [data-role=HTML] .ag-html-preview'); if (!e) return null; const r = e.getBoundingClientRect(); return { x: Math.round(r.left + 30), y: Math.round(r.top + Math.min(10, r.height / 2)) } })()");
            Check(at is JObject, "the HTML block is drawn");
            var screen = await c.Call("test.editor.screenPoint", new { windowId, x = (int)at!["x"]!, y = (int)at["y"]! });
            SetProcessDpiAwarenessContext(new IntPtr(-4));
            await Click(window, (int)screen["x"]!, (int)screen["y"]!);
            await Task.Delay(500);
            m = await Toggled(m);
            notes.Add("html: " + string.Join(",", m));
            Check(m.SequenceEqual(new[] { Line("| r2 | value 2 |"), Line("<div>html block here</div>") }), $"Ctrl+F2 after a click on the HTML block marks the HTML block, not the paragraph the caret was in ({string.Join(",", m)})");
            await Click(window, (int)screen["x"]!, (int)screen["y"]!);
            await Task.Delay(500);
            m = await Toggled(m);
            Check(m.SequenceEqual(new[] { Line("| r2 | value 2 |") }), $"Ctrl+F2 there again takes the HTML block's mark off ({string.Join(",", m)})");

            // Closed and opened again: r2's mark on r2.
            await c.Call("document.close", new { documentId = id, discard = true });
            await Task.Delay(800);
            id = await Open(c, path);
            windowId = await WindowIdOf(c, id);
            window = await WindowOf(windowId, c);
            await Eventually(async () => (m = await MarkLines()).Length == 1, 6000);
            await Task.Delay(500);
            Check(m.SequenceEqual(new[] { Line("| r2 | value 2 |") }) && await RibbonsBeside("value 2") == 1, $"opened again: the mark on row r2, beside it ({string.Join(",", m)})");

            // Source mode: the caret's row line.
            await c.Call("window.setView", new { windowId, mode = "source" });
            await Task.Delay(1200);
            await Eval("(() => { const e = document.querySelector('.CodeMirror').CodeMirror; e.setCursor({ line: " + Line("| r5 | value 5 |") + ", ch: 5 }); return true })()");
            await Activate(window);
            await c.Call("test.editor.focus", new { windowId });
            await Task.Delay(300);
            m = await Toggled(m);
            Check(m.SequenceEqual(new[] { Line("| r2 | value 2 |"), Line("| r5 | value 5 |") }), $"source mode: Ctrl+F2 on row r5's line marks that line ({string.Join(",", m)})");
            Check(File.ReadAllText(path).Replace("\r", "") == original, "the file on disk is unchanged");
        }
        finally
        {
            try { await c.Call("window.setView", new { windowId, mode = "visual" }); } catch { }
            try { await c.Call("document.close", new { documentId = id, discard = true }); } catch { }
        }
    }
    /// <summary>
    /// MK05 (todo 54's follow-ups): an untitled document (never saved) marked by Ctrl+F2 in two places, another tab shown
    /// and this one again - its marks are still there, with their ribbons (they were gone: kept by the file's path, and it
    /// has none). Reading mode with nothing selected: Ctrl+F2 marks the block at the window's top (it did nothing, or took
    /// the caret the editor last had, out of sight); again takes it off. A ribbon clicked with the real mouse takes its
    /// mark off.
    /// </summary>
    private static async Task MK05(List<string> notes)
    {
        var lines = new List<string> { "# MK05 untitled", "" };
        for (var i = 1; i <= 60; i++) { lines.Add($"Untitled paragraph {i} with some words to fill the line."); lines.Add(""); }
        var text = string.Join("\n", lines) + "\n";
        using var c = await Session("e2e MK05");
        var other = await Open(c, Fixture("mk05-other.md", "# Other\n\nSomething else.\n"));
        var id = (string)(await c.Call("document.create", new { text, reveal = "document" }))["documentId"]!;
        var windowId = await WindowIdOf(c, id);
        var window = await WindowOf(windowId, c);
        async Task<JObject> Eval(string script) => JObject.Parse((string?)(await c.Call("test.editor.eval", new { windowId, script }))["result"] ?? "{}");
        async Task<string[]> MarkTexts() => ((JArray?)(await Eval(MarksShownScript))["marks"] ?? new JArray()).Select(m => (string)m["text"]!).ToArray();
        try
        {
            await c.Call("window.setView", new { windowId, mode = "visual", bounds = new { x = 40, y = 40, width = 1300, height = 850 } });
            await Task.Delay(1200);
            await ClickEditorText(c, windowId, window, "Untitled paragraph 2 ");
            Chord("Ctrl+F2");
            string[] texts = Array.Empty<string>();
            await Eventually(async () => (texts = await MarkTexts()).Length == 1, 3000);
            await ClickEditorText(c, windowId, window, "Untitled paragraph 5 ");
            Chord("Ctrl+F2");
            await Eventually(async () => (texts = await MarkTexts()).Length == 2, 3000);
            var marked = texts;
            notes.Add("marked: " + string.Join(" | ", marked));
            Check(marked.Length == 2, $"Ctrl+F2 twice in the untitled document: two marks ({string.Join(" | ", marked)})");
            await Task.Delay(800);

            // Away and back.
            await c.Call("document.focus", new { documentId = other });
            await Task.Delay(1200);
            await c.Call("document.focus", new { documentId = id });
            await Task.Delay(1500);
            var shown = await Eval(MarksShownScript);
            await Eventually(async () => ((JArray)(shown = await Eval(MarksShownScript))["ribbons"]!).Count >= 2, 3000);
            texts = await MarkTexts();
            notes.Add("back on the untitled tab: " + shown.ToString(Newtonsoft.Json.Formatting.None));
            notes.Add("shot: " + Screenshot("MK05-1-back"));
            Check(texts.SequenceEqual(marked), $"back on the untitled tab, its marks are still there ({string.Join(" | ", texts)})");
            Check(((JArray)shown["ribbons"]!).Count == 2, $"with their two ribbons ({((JArray)shown["ribbons"]!).Count})");

            // Reading mode, nothing selected, the window scrolled down: Ctrl+F2 marks the block at its top.
            await c.Call("test.settings.set", new { windowId, name = "ReadOnly", value = true });
            await Task.Delay(1200);
            await Eval("JSON.stringify((() => { const p = [...document.querySelectorAll('#ag-editor-id p')].find(x => x.textContent.includes('Untitled paragraph 30 ')); scrollTo(0, scrollY + p.getBoundingClientRect().top - 2); getSelection().removeAllRanges(); return {} })())");
            await Task.Delay(500);
            await Activate(window);
            await c.Call("test.editor.focus", new { windowId });
            await Eval("JSON.stringify((() => { getSelection().removeAllRanges(); return {} })())");
            await Task.Delay(300);
            Chord("Ctrl+F2");
            await Eventually(async () => (texts = await MarkTexts()).Length == 3, 3000);
            notes.Add("reading mode, Ctrl+F2 with nothing selected: " + string.Join(" | ", texts));
            Check(texts.Any(t => t.Contains("Untitled paragraph 30 ")), $"reading mode, nothing selected: Ctrl+F2 marks the block at the window's top ({string.Join(" | ", texts)})");
            Chord("Ctrl+F2");
            await Eventually(async () => (texts = await MarkTexts()).Length == 2, 3000);
            Check(texts.SequenceEqual(marked), $"reading mode: Ctrl+F2 again takes it off ({string.Join(" | ", texts)})");
            await c.Call("test.settings.set", new { windowId, name = "ReadOnly", value = false });
            await Task.Delay(1000);

            // A ribbon clicked with the real mouse.
            await Eval("JSON.stringify((() => { scrollTo(0, 0); return {} })())");
            await Task.Delay(600);
            var at = await Eval("JSON.stringify((() => { const x = document.querySelector('.td-marks .td-mark'); if (!x) return {}; const r = x.getBoundingClientRect(); return { x: Math.round(r.left + r.width / 2), y: Math.round(r.top + r.height / 2) } })())");
            if (at["x"] == null) throw new CaseFailed("no ribbon on screen to click");
            var screen = await c.Call("test.editor.screenPoint", new { windowId, x = (int)at["x"]!, y = (int)at["y"]! });
            SetProcessDpiAwarenessContext(new IntPtr(-4));
            await Activate(window);
            SetCursorPos((int)screen["x"]! - 2, (int)screen["y"]!);
            await Task.Delay(80);
            Send(new INPUT { type = 0, u = new InputUnion { mi = new MOUSEINPUT { dx = 1, dy = 0, dwFlags = 0x0001 } } });
            await Task.Delay(120);
            Send(new INPUT { type = 0, u = new InputUnion { mi = new MOUSEINPUT { dwFlags = 0x0002 } } });
            await Task.Delay(60);
            Send(new INPUT { type = 0, u = new InputUnion { mi = new MOUSEINPUT { dwFlags = 0x0004 } } });
            await Eventually(async () => (texts = await MarkTexts()).Length == 1, 3000);
            notes.Add("after a click on the first ribbon: " + string.Join(" | ", texts));
            Check(texts.Length == 1 && texts[0] == marked[1], $"a real click on the first ribbon takes that mark off ({string.Join(" | ", texts)})");
            Check(((string?)(await Get(c, id))["text"] ?? "").Replace("\r", "") == text, "the document's text is unchanged");
        }
        finally
        {
            try { await c.Call("test.settings.set", new { windowId, name = "ReadOnly", value = false }); } catch { }
            foreach (var d in new[] { id, other }) try { await c.Call("document.close", new { documentId = d, discard = true }); } catch { }
        }
    }
}
