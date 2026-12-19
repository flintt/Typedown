using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;

/// <summary>
/// TB02: typing and moving the caret in a 400-row table (the performance review's P1). Every caret move told the host the
/// whole table (some 800,000 characters a message); the host's UI thread spent about 106 ms parsing each one, so arrow keys
/// held down left the window behind. Real keys: a click in a cell of row 200, End, typing - the text goes into that cell;
/// 20 arrow keys - the host's process spends under 40 ms of CPU a key; Shift+Left five times - the status
/// bar counts five selected; typing replaces them; the Paragraph menu's Table is checked (the host's menuState).
/// </summary>
internal static partial class Program
{
    private static async Task TB02(List<string> notes)
    {
        using var c = await Session("e2e TB02");
        var sb = new StringBuilder("# TB02\n\nBefore the table.\n\n| h0 | h1 | h2 | h3 | h4 |\n| --- | --- | --- | --- | --- |\n");
        for (var r = 0; r < 400; r++) sb.Append("| ").Append(string.Join(" | ", Enumerable.Range(0, 5).Select(col => $"row{r:000}col{col}"))).Append(" |\n");
        sb.Append("\nAfter the table.\n");
        var text0 = sb.ToString();
        var id = await Open(c, Fixture("tb02.md", text0));
        var windowId = await WindowIdOf(c, id);
        var window = await WindowOf(windowId, c);
        await WaitUntilDrawn(c, windowId, id, "row200col2");
        await c.Call("test.editor.eval", new { windowId, script = "(() => { const td = [...document.querySelectorAll('#ag-editor-id td')].find(x => x.textContent.includes('row200col2')); td.scrollIntoView({ block: 'center' }); return true })()" });
        await Task.Delay(500);
        await ClickEditorTextOnce(c, windowId, window, "row200col2");
        await Task.Delay(400);
        Chord("End");
        await Task.Delay(200);
        TypeText(" typed");
        string text = "";
        var typed = await Eventually(async () => (text = (string)(await Get(c, id))["text"]!).Contains("| row200col2 typed |"), 5000);
        Check(typed, "typing after a click in row 200's third cell goes into that cell");
        Check(text.Replace("row200col2 typed", "row200col2") == text0, "nothing else in the document changed");

        // What a caret move costs the host: its process's CPU time over 20 arrow keys a tenth of a second apart (the page's
        // work is in WebView2's own processes). Before the fix about 127 ms a key in this table (the review).
        var status = async () => ((JArray)(await c.Call("test.window.statusTexts", new { windowId }))["texts"]!).Select(t => (string)t!).ToList();
        TimeSpan Cpu() { using var p = Process.GetProcessById(hostPid); return p.TotalProcessorTime; }
        await status();
        await Task.Delay(1000);
        var costs = new List<double>();
        for (var round = 0; round < 2; round++)
        {
            var before = Cpu();
            for (var i = 0; i < 20; i++) { Chord(i % 2 == 0 ? "Left" : "Right"); await Task.Delay(100); }
            await Task.Delay(1000);
            await status();
            costs.Add((Cpu() - before).TotalMilliseconds / 20);
        }
        notes.Add($"the host's CPU a caret move (20 arrow keys, two rounds, 1 s after included): {string.Join(", ", costs.Select(x => x.ToString("F1")))} ms");
        Check(costs.Min() < 40, $"a caret move costs the host under 40 ms of CPU ({string.Join(", ", costs.Select(x => x.ToString("F1")))} ms)");

        // The caret is where the keys left it (back at the end of the cell): Shift+Left five times selects "typed".
        Chord("End");
        await Task.Delay(200);
        for (var i = 0; i < 5; i++) { Chord("Shift+Left"); await Task.Delay(80); }
        List<string> texts = new();
        var counted = await Eventually(async () => (texts = await status()).Any(t => t.StartsWith("已选 5 /") || t.StartsWith("5 of ")), 3000);
        notes.Add("status bar: " + string.Join(" | ", texts));
        Check(counted, "the status bar counts the five characters selected");
        var selected = (string?)(await c.Call("test.editor.eval", new { windowId, script = "window.getSelection().toString()" }))["result"];
        Check(selected == "typed", $"the selection is the word typed ({selected})");
        TypeText("done");
        var replaced = await Eventually(async () => (text = (string)(await Get(c, id))["text"]!).Contains("| row200col2 done |"), 5000);
        Check(replaced, "typing replaces the selection, in that cell");
        Check(text.Replace("row200col2 done", "row200col2") == text0, "nothing else in the document changed");

        // The Paragraph menu follows the caret: in a table, its Table entry is checked (menuState.isTable).
        var table = await MenuToggleEventually(window, "TableItem", System.Windows.Automation.ToggleState.On);
        notes.Add($"Table with the caret in the table: {table}");
        Check(table == System.Windows.Automation.ToggleState.On, "the Paragraph menu's Table is checked with the caret in the table");
    }
}
