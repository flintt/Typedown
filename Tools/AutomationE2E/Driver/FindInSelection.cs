using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Automation;
using Newtonsoft.Json.Linq;

/// <summary>
/// FI01 (the user, 2026-12-22: several places edited at once, the range kept in hand): the find bar's "In selection only",
/// with real keys, in the visual editor and in source mode. A selection over several blocks (a paragraph and a list's
/// items; in source mode two lines) made in the page, then Ctrl+H: the bar opens with the toggle on (a selection of more
/// than one line); "kiwi" typed counts the matches inside only (1 of 3, of 5 in the document); "lime" typed as the
/// replacement and Ctrl+Alt+Enter (Replace all): the three inside replaced, the two after the range as they were; Esc and
/// one Ctrl+Z take the whole replace back. Then the bar opened on no selection: the toggle off, every match counted.
/// </summary>
internal static partial class Program
{
    private static async Task FI01(List<string> notes)
    {
        const string Start = "kiwi para one\n\n- kiwi item\n- kiwi item2\n\nkiwi after\n\nkiwi outside\n";
        const string Replaced = "lime para one\n\n- lime item\n- lime item2\n\nkiwi after\n\nkiwi outside\n";
        var run = Guid.NewGuid().ToString("N").Substring(0, 8);
        var file = Fixture($"fi01-{run}.md", Start);
        using var c = await Session("e2e FI01");
        var id = await Open(c, file);
        var windowId = await WindowIdOf(c, id);
        var window = await WindowOf(windowId, c);
        async Task<JToken?> Eval(string script) => (await c.Call("test.editor.eval", new { windowId, script }))["result"];
        async Task<string> Saved() => (((string?)(await Get(c, id))["text"]) ?? "").Replace("\r\n", "\n");
        static int[] Numbers(string? s) => Regex.Matches(s ?? "", @"\d+").Select(m => int.Parse(m.Value)).ToArray();
        string Count() => FindIn(window, "FindCount")?.Current.Name ?? "";
        ToggleState? Toggle()
        {
            try { return FindIn(window, "FindInSelection") is { } t && t.TryGetCurrentPattern(TogglePattern.Pattern, out var p) ? ((TogglePattern)p).Current.ToggleState : null; }
            catch (ElementNotAvailableException) { return null; }
        }
        async Task<bool> CountIs(int index, int total) => await Eventually(async () => { await Task.CompletedTask; return Numbers(Count()).SequenceEqual(new[] { index, total }); }, 5000);
        // Ctrl+H (the bar for replacing), the word typed in its box, the replacement in the other, Replace all by its key.
        async Task OpenBar(string chord)
        {
            Chord(chord);
            Check(await Eventually(async () => { await Task.CompletedTask; return FocusedAutomationId() == "TextBoxSearch"; }, 3000), $"{chord} puts the keyboard in the find bar ({FocusInfo(window)})");
            await Task.Delay(300);
        }
        async Task ReplaceAllWith(string text)
        {
            var box = await WaitFor(window, "TextBoxReplace");
            await Click(window, box);
            await Task.Delay(300);
            Chord("Ctrl+A");
            TypeText(text);
            await Task.Delay(300);
            Chord("Ctrl+Alt+Enter");
            await Task.Delay(800);
        }
        async Task CloseBarAndUndo()
        {
            Chord("Esc");
            await Task.Delay(500);
            Chord("Ctrl+Z");
            await Task.Delay(1000);
        }
        // A selection made in the page and told to the host as a reader's is (a key that moves its end there and back).
        async Task Select(string script)
        {
            await Activate(window);
            await Eval(script);
            await Task.Delay(300);
            Chord("Shift+Right");
            await Task.Delay(150);
            Chord("Shift+Left");
            await Task.Delay(500);
        }
        try
        {
            await WaitUntilDrawn(c, windowId, id, "kiwi outside");
            await ClickEditorTextOnce(c, windowId, window, "kiwi after");
            await Task.Delay(300);

            // ---- the visual editor: from the start of the paragraph to the end of the list's second item ----
            await Select("(() => { const cs = window.__typedownMuya.contentState; const leaves = []; const walk = bs => bs.forEach(b => { if (typeof b.text === 'string' && !b.children.length) leaves.push(b); if (b.children && b.children.length) walk(b.children) }); walk(cs.blocks);" +
                " const a = leaves.find(b => b.text === 'kiwi para one'), z = leaves.find(b => b.text === 'kiwi item2'); const start = { key: a.key, offset: 0 }, end = { key: z.key, offset: z.text.length };" +
                " cs.cursor = { start, end, anchor: start, focus: end }; cs.setCursor(); return true })()");
            var selected = (string?)await Eval("getSelection().toString()");
            notes.Add($"visual: selected '{selected?.Replace("\n", "|")}'");
            await OpenBar("Ctrl+H");
            Check(Toggle() == ToggleState.On, $"the bar opened on several lines: In selection only on ({Toggle()})");
            TypeText("kiwi");
            Check(await CountIs(1, 3), $"visual: the bar counts the three inside, not five ('{Count()}')");
            Check((int?)await Eval("window.__typedownHighlightCount('tl-find-scope')") == 1, "visual: the range drawn");
            await ReplaceAllWith("lime");
            var text = await Saved();
            notes.Add("visual, after Replace all: " + text.Replace("\n", "|"));
            Check(await Eventually(async () => (await Saved()) == Replaced, 4000), "visual: Replace all inside the range only: " + (await Saved()).Replace("\n", "|"));
            await CloseBarAndUndo();
            Check(await Eventually(async () => (await Saved()) == Start, 4000), "visual: one Ctrl+Z takes the whole replace back: " + (await Saved()).Replace("\n", "|"));

            // The bar opened on no selection: off, every match; the toggle clicked with nothing to take stays off.
            await ClickEditorTextOnce(c, windowId, window, "kiwi after");
            await Task.Delay(300);
            await OpenBar("Ctrl+F");
            Check(Toggle() == ToggleState.Off, $"no selection: the toggle off ({Toggle()})");
            TypeText("kiwi");
            Check(await Eventually(async () => { await Task.CompletedTask; return Numbers(Count()).Skip(1).FirstOrDefault() == 5; }, 5000), $"no selection: every match counted ('{Count()}')");
            Chord("Esc");
            await Task.Delay(500);

            // ---- source mode: lines 1 to 3 ("kiwi para one", "", "- kiwi item") ----
            await c.Call("window.setView", new { windowId, mode = "source" });
            await Task.Delay(1500);
            const string Cm = "document.querySelector('.CodeMirror').CodeMirror";
            await Select($"{Cm}.focus(); {Cm}.setSelection({{ line: 0, ch: 0 }}, {{ line: 2, ch: 11 }}); true");
            await OpenBar("Ctrl+H");
            Check(Toggle() == ToggleState.On, $"source: In selection only on ({Toggle()})");
            TypeText("kiwi");
            Check(await CountIs(1, 2), $"source: the bar counts the two inside ('{Count()}')");
            await ReplaceAllWith("lime");
            const string SourceReplaced = "lime para one\n\n- lime item\n- kiwi item2\n\nkiwi after\n\nkiwi outside\n";
            Check(await Eventually(async () => (await Saved()) == SourceReplaced, 4000), "source: Replace all inside the range only: " + (await Saved()).Replace("\n", "|"));
            await CloseBarAndUndo();
            Check(await Eventually(async () => (await Saved()) == Start, 4000), "source: one Ctrl+Z takes it back: " + (await Saved()).Replace("\n", "|"));
        }
        finally
        {
            try { Chord("Esc"); } catch { }
            try { await c.Call("window.setView", new { windowId, mode = "visual" }); } catch { }
            try { await c.Call("document.close", new { documentId = id, discard = true }); } catch { }
        }
    }
}
