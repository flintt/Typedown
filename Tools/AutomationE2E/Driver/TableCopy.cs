using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Newtonsoft.Json;

/// <summary>
/// CT01 (the user's no. 69, 2026-12-16: "支持将表格（或者表格部分区域）复制为纯文本、csv表格，tsv表格"): the context menu's
/// Copy Table As > Plain Text / CSV / TSV with the real mouse, the clipboard read back as Notepad reads it - in the visual
/// editor, reading mode and source mode; with a selection from one cell to another the submenu says "Copy Selected
/// Cells As" and copies those cells. Links as their text, code as its text, an escaped pipe as a pipe, a &lt;br&gt; as a
/// line break (plain text, CSV) or a space (TSV), CSV with CRLF between records; the clipboard holds no HTML for them; the
/// document is unchanged. Not offered outside a table.
/// </summary>
internal static partial class Program
{
    private const string Ct01Doc = "# Tables\n\nBefore the table.\n\n| Name | Note | Score |\n| :--- | :-: | ---: |\n| Ann | [site](https://a.com), \"quoted\" | `10` |\n| Bob \\| Jr | one<br>two | **7** |\n| 中文 | tab | 3 |\n\nAfter.\n";

    private static readonly Dictionary<string, string> Ct01Whole = new()
    {
        ["Text"] = "Name      Note            Score\n--------  --------------  -----\nAnn       site, \"quoted\"     10\nBob | Jr       one            7\n" + new string(' ', 15) + "two\n中文           tab            3",
        ["Csv"] = "Name,Note,Score\r\nAnn,\"site, \"\"quoted\"\"\",10\r\nBob | Jr,\"one\ntwo\",7\r\n中文,tab,3",
        ["Tsv"] = "Name\tNote\tScore\nAnn\tsite, \"quoted\"\t10\nBob | Jr\tone two\t7\n中文\ttab\t3",
    };

    private static readonly Dictionary<string, string> Ct01Part = new()
    {
        ["Text"] = "site, \"quoted\"  10\n     one         7\n     two",
        ["Csv"] = "\"site, \"\"quoted\"\"\",10\r\n\"one\ntwo\",7",
        ["Tsv"] = "site, \"quoted\"\t10\none two\t7",
    };

    /// <summary>The clipboard's text exactly as it is (CF_UNICODETEXT, line endings as they are).</summary>
    private static string? RawClipboardText() =>
        CaptureClipboard(n => n == "13").Select(f => Encoding.Unicode.GetString(f.bytes).TrimEnd('\0')).FirstOrDefault();

    /// <summary>"\n" in the expected text as Windows' text clipboard has it: the app writes "\n", and CF_UNICODETEXT keeps
    /// what it was given - both are accepted, the CSV's own "\r\n" must stay.</summary>
    private static bool SameText(string? got, string expected) =>
        got != null && (got == expected || got.Replace("\r\n", "\n") == expected.Replace("\r\n", "\n") && expected.Contains("\r\n") == got.Contains("\r\n"));

    private static async Task CT01(List<string> notes)
    {
        using var c = await Session("e2e CT01");
        var run = Guid.NewGuid().ToString("N").Substring(0, 8);
        var id = await Open(c, Fixture($"ct01-{run}.md", Ct01Doc));
        var windowId = await WindowIdOf(c, id);
        var window = await WindowOf(windowId, c);
        await Task.Delay(1500);

        // One copy through the menu, as a person does it: right-click, the submenu, the format; the clipboard read back.
        async Task<string?> CopyAs(string where, string selector, string format, string expectedMenu)
        {
            var menu = await ContextMenuAt(c, windowId, window, selector, "CopyTableAsSubItem");
            if (!menu.TryGetValue("CopyTableAsSubItem", out var sub))
            {
                Send(Key(0x1B, false), Key(0x1B, true));
                throw new CaseFailed($"{where}: no Copy Table As in the menu (it had {string.Join(", ", menu.Keys)}); screen: {Screenshot("ct01-nomenu-" + where.Replace(' ', '-'))}");
            }
            Check(sub.Current.Name == expectedMenu, $"{where}: the submenu reads \"{expectedMenu}\" (it reads \"{sub.Current.Name}\")");
            SetClipboardText("CT01 before " + run);
            await ClickInPopup(window, sub);
            await Task.Delay(400);
            var item = FindAnywhereInHost(window, "CopyTableAs" + format + "Item");
            if (item == null && !await Eventually(() => Task.FromResult((item = FindAnywhereInHost(window, "CopyTableAs" + format + "Item")) != null), 3000, 100))
                throw new CaseFailed($"{where}: the submenu has no {format}; screen: {Screenshot("ct01-nosub-" + format)}");
            await ClickInPopup(window, item!);
            string? text = null;
            await Eventually(() => Task.FromResult((text = RawClipboardText()) is { } t && !t.StartsWith("CT01 before")), 5000, 100);
            notes.Add($"{where}, {format}: {JsonConvert.SerializeObject(text)}");
            Check(ClipboardHtml() == null, $"{where}, {format}: the clipboard holds no HTML, only the text");
            return text;
        }
        const string cell = "#ag-editor-id figure[data-role=TABLE] tbody tr:nth-of-type(1) td:nth-child(1)";
        try
        {
            foreach (var reading in new[] { false, true })
            {
                var where = reading ? "reading mode" : "visual editor";
                await c.Call("test.settings.set", new { windowId, name = "ReadOnly", value = reading });
                await Task.Delay(1500);
                var outside = await ContextMenuAt(c, windowId, window, "#ag-editor-id p");
                Send(Key(0x1B, false), Key(0x1B, true));
                await Task.Delay(300);
                Check(!outside.ContainsKey("CopyTableAsSubItem"), $"{where}: no Copy Table As on a paragraph");
                foreach (var format in new[] { "Text", "Csv", "Tsv" })
                {
                    var got = await CopyAs(where, cell, format, "Copy Table As");
                    Check(SameText(got, Ct01Whole[format]), $"{where}: the whole table as {format}: {JsonConvert.SerializeObject(got)}");
                }
                // A selection from Ann's Note to Bob's Score: those four cells.
                await c.Call("test.editor.eval", new
                {
                    windowId,
                    script = "(() => { const rows = document.querySelectorAll('#ag-editor-id figure[data-role=TABLE] tbody tr'); const a = rows[0].children[1].querySelector('.ag-cell-content') || rows[0].children[1]; const b = rows[1].children[2].querySelector('.ag-cell-content') || rows[1].children[2]; const r = document.createRange(); r.setStart(a.firstChild || a, 0); r.setEnd(b, b.childNodes.length); const s = window.getSelection(); s.removeAllRanges(); s.addRange(r); return true })()",
                });
                // Muya takes the selection in on a key: a Shift press that moves nothing.
                Send(Key(0x10, false), Key(0x10, true));
                await Task.Delay(500);
                var part = await CopyAs(where + ", cells selected", "#ag-editor-id figure[data-role=TABLE] tbody tr:nth-of-type(2) td:nth-child(3)", "Tsv", "Copy Selected Cells As");
                Check(SameText(part, Ct01Part["Tsv"]), $"{where}: the four cells selected as TSV: {JsonConvert.SerializeObject(part)}");
                notes.Add("shot: " + Screenshot("CT01-" + (reading ? "reading" : "visual")));
                // Nothing selected again for what follows.
                await c.Call("test.editor.eval", new { windowId, script = "(() => { window.getSelection().removeAllRanges(); return true })()" });
                await Task.Delay(400);
            }
            await c.Call("test.settings.set", new { windowId, name = "ReadOnly", value = false });

            // Source mode: right-clicked in a table row of the Markdown.
            await c.Call("test.settings.set", new { windowId, name = "SourceCode", value = true });
            await Task.Delay(1800);
            var paragraph = await ContextMenuAt(c, windowId, window, ".CodeMirror-code > :nth-child(3)");
            Send(Key(0x1B, false), Key(0x1B, true));
            await Task.Delay(300);
            Check(!paragraph.ContainsKey("CopyTableAsSubItem"), "source mode: no Copy Table As on a paragraph line");
            foreach (var format in new[] { "Csv", "Text" })
            {
                var got = await CopyAs("source mode", ".CodeMirror-code > :nth-child(7)", format, "Copy Table As");
                Check(SameText(got, Ct01Whole[format]), $"source mode: the whole table as {format}: {JsonConvert.SerializeObject(got)}");
            }
            await c.Call("test.editor.eval", new
            {
                windowId,
                script = "(() => { const cm = document.querySelector('.CodeMirror').CodeMirror; const a = cm.getLine(6), b = cm.getLine(7); cm.setSelection({ line: 6, ch: a.indexOf('[site') + 1 }, { line: 7, ch: b.indexOf('**7') + 2 }); return true })()",
            });
            await Task.Delay(300);
            var sourcePart = await CopyAs("source mode, cells selected", ".CodeMirror-code > :nth-child(8)", "Csv", "Copy Selected Cells As");
            Check(SameText(sourcePart, Ct01Part["Csv"]), $"source mode: the four cells selected as CSV: {JsonConvert.SerializeObject(sourcePart)}");
            notes.Add("shot: " + Screenshot("CT01-source"));
            await c.Call("test.settings.set", new { windowId, name = "SourceCode", value = false });
            await Task.Delay(1500);
            Check((string)(await Get(c, id))["text"]! == Ct01Doc, "the document is unchanged");
        }
        finally
        {
            try { Send(Key(0x1B, false), Key(0x1B, true)); } catch { }
            try { await c.Call("test.settings.set", new { windowId, name = "ReadOnly", value = false }); } catch { }
            try { await c.Call("test.settings.set", new { windowId, name = "SourceCode", value = false }); } catch { }
            try { await c.Call("document.close", new { documentId = id }); } catch { }
        }
    }
    /// <summary>
    /// CT02 (the user's 69 follow-up, 2026-12-17: "选择表格区域有高亮，但是单击右键后选择区域就消失，不知道复制的内容是否是选中区域的"):
    /// cells selected by a real drag across them (Ann's Note to Bob's Score, Muya's cell selection, highlighted), then a
    /// real right-click on one of them: the four cells stay highlighted while the menu is open, the submenu reads "Copy
    /// Selected Cells As" and copies those four; still highlighted after; a second right-click on them the same. A
    /// right-click on a cell outside them: the whole table.
    /// </summary>
    private static async Task CT02(List<string> notes)
    {
        using var c = await Session("e2e CT02");
        var run = Guid.NewGuid().ToString("N").Substring(0, 8);
        var id = await Open(c, Fixture($"ct02-{run}.md", Ct01Doc));
        var windowId = await WindowIdOf(c, id);
        var window = await WindowOf(windowId, c);
        await c.Call("window.setView", new { windowId, mode = "visual", bounds = new { x = 40, y = 40, width = 1200, height = 800 } });
        await Task.Delay(1500);
        int screenW = GetSystemMetrics(0), screenH = GetSystemMetrics(1);
        void MoveTo(int x, int y) => Send(new INPUT { type = 0, u = new InputUnion { mi = new MOUSEINPUT { dx = x * 65535 / (screenW - 1), dy = y * 65535 / (screenH - 1), dwFlags = 0x0001 | 0x8000 } } });
        SetProcessDpiAwarenessContext(new IntPtr(-4));
        const string highlighted = "[...document.querySelectorAll('#ag-editor-id .ag-cell-selected')].map(c => c.textContent.trim()).join('|')";
        async Task<string> Highlighted() => (string?)(await c.Call("test.editor.eval", new { windowId, script = highlighted }))["result"] ?? "";
        async Task<(int X, int Y)> CellPoint(int row, int column)
        {
            var p = (await c.Call("test.editor.eval", new { windowId, script = $"(() => {{ const r = document.querySelectorAll('#ag-editor-id figure[data-role=TABLE] tbody tr')[{row}].children[{column}].getBoundingClientRect(); return {{ x: Math.round(r.left + r.width / 2), y: Math.round(r.top + r.height / 2) }} }})()" }))["result"]!;
            var s = await c.Call("test.editor.screenPoint", new { windowId, x = (int)p["x"]!, y = (int)p["y"]! });
            return ((int)s["x"]!, (int)s["y"]!);
        }
        var pressed = false;
        try
        {
            await ClickEditorText(c, windowId, window, "Before the table.");
            await Task.Delay(300);
            var from = await CellPoint(0, 1);
            var to = await CellPoint(1, 2);
            await Activate(window);
            foreach (var dx in new[] { -6, -3, 0 }) { MoveTo(from.X + dx, from.Y); await Task.Delay(40); }
            Send(new INPUT { type = 0, u = new InputUnion { mi = new MOUSEINPUT { dwFlags = 0x0002 } } });
            pressed = true;
            for (var k = 1; k <= 12; k++) { MoveTo(from.X + (to.X - from.X) * k / 12, from.Y + (to.Y - from.Y) * k / 12); await Task.Delay(40); }
            await Task.Delay(200);
            Send(new INPUT { type = 0, u = new InputUnion { mi = new MOUSEINPUT { dwFlags = 0x0004 } } });
            pressed = false;
            await Task.Delay(500);
            var before = await Highlighted();
            notes.Add($"highlighted after the drag: {before}");
            Check(before.Split('|').Length == 4, $"a real drag across the cells highlights four ({before})");

            async Task<string?> CopyCells(string where, string selector, string format, string expectedMenu, bool keepHighlight)
            {
                var menu = await ContextMenuAt(c, windowId, window, selector, "CopyTableAsSubItem");
                var during = await Highlighted();
                notes.Add($"{where}: highlighted while the menu is open: {during}; shot: {Screenshot("CT02-" + where.Replace(' ', '-').Replace(",", ""))}");
                if (keepHighlight) Check(during == before, $"{where}: the cells still highlighted while the menu is open (\"{during}\", before \"{before}\")");
                if (!menu.TryGetValue("CopyTableAsSubItem", out var sub))
                {
                    Send(Key(0x1B, false), Key(0x1B, true));
                    throw new CaseFailed($"{where}: no Copy Table As in the menu (it had {string.Join(", ", menu.Keys)})");
                }
                Check(sub.Current.Name == expectedMenu, $"{where}: the submenu reads \"{expectedMenu}\" (it reads \"{sub.Current.Name}\")");
                SetClipboardText("CT02 before " + run);
                await ClickInPopup(window, sub);
                await Task.Delay(400);
                var item = FindAnywhereInHost(window, "CopyTableAs" + format + "Item");
                if (item == null && !await Eventually(() => Task.FromResult((item = FindAnywhereInHost(window, "CopyTableAs" + format + "Item")) != null), 3000, 100))
                    throw new CaseFailed($"{where}: the submenu has no {format}");
                await ClickInPopup(window, item!);
                string? text = null;
                await Eventually(() => Task.FromResult((text = RawClipboardText()) is { } t && !t.StartsWith("CT02 before")), 5000, 100);
                notes.Add($"{where}, {format}: {JsonConvert.SerializeObject(text)}");
                return text;
            }
            // (The selectors are the cells' own: Bob's Score, then Bob's Note - not Ann's link, whose menu is longer and put
            // its submenu off the screen.)
            var got = await CopyCells("right-click on a selected cell", "#ag-editor-id figure[data-role=TABLE] tbody tr:nth-of-type(2) td:nth-child(3)", "Csv", "Copy Selected Cells As", true);
            Check(SameText(got, Ct01Part["Csv"]), $"the four selected cells as CSV: {JsonConvert.SerializeObject(got)}");
            await Task.Delay(300);
            var after = await Highlighted();
            Check(after == before, $"the cells still highlighted after copying (\"{after}\")");
            got = await CopyCells("right-click on them again", "#ag-editor-id figure[data-role=TABLE] tbody tr:nth-of-type(2) td:nth-child(2)", "Tsv", "Copy Selected Cells As", true);
            Check(SameText(got, Ct01Part["Tsv"]), $"again: the four selected cells as TSV: {JsonConvert.SerializeObject(got)}");
            got = await CopyCells("right-click on a cell outside them", "#ag-editor-id figure[data-role=TABLE] tbody tr:nth-of-type(3) td:nth-child(1)", "Tsv", "Copy Table As", false);
            Check(SameText(got, Ct01Whole["Tsv"]), $"outside them: the whole table as TSV: {JsonConvert.SerializeObject(got)}");
            Check((string)(await Get(c, id))["text"]! == Ct01Doc, "the document is unchanged");
        }
        finally
        {
            if (pressed) Send(new INPUT { type = 0, u = new InputUnion { mi = new MOUSEINPUT { dwFlags = 0x0004 } } });
            try { Send(Key(0x1B, false), Key(0x1B, true)); } catch { }
            try { await c.Call("document.close", new { documentId = id }); } catch { }
        }
    }
}
