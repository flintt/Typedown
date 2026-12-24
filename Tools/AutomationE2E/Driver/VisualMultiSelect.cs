using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;

/// <summary>
/// MV01 (the user, 2026-12-22: several places edited at once in the visual editor too): Ctrl+D with real keys in the visual
/// editor. The caret at the start of "alpha" (a click, Home); Ctrl+D selects the word, twice more adds the bold "alpha" and
/// the list item's; Ctrl+Shift+D lets the list item go and takes the next one ("beta alpha"); "gamma" typed goes into the
/// three, the bold one still bold, the skipped one and "alphabet" as they were (the host's copy); Esc, then one Ctrl+Z takes
/// the whole word back from all three. The page's places read back with test.editor.eval.
/// </summary>
internal static partial class Program
{
    private static async Task MV01(List<string> notes)
    {
        const string Start = "alpha one **alpha** two\n\n- alpha item\n- beta alpha\n\nalphabet alpha end\n";
        const string Typed = "gamma one **gamma** two\n\n- alpha item\n- beta gamma\n\nalphabet alpha end\n";
        var run = Guid.NewGuid().ToString("N").Substring(0, 8);
        var file = Fixture($"mv01-{run}.md", Start);
        using var c = await Session("e2e MV01");
        var id = await Open(c, file);
        var windowId = await WindowIdOf(c, id);
        var window = await WindowOf(windowId, c);
        async Task<JToken?> Eval(string script) => (await c.Call("test.editor.eval", new { windowId, script }))["result"];
        async Task<string> Saved() => (((string?)(await Get(c, id))["text"]) ?? "").Replace("\r\n", "\n");
        async Task<JArray> Places() => JArray.Parse((string?)await Eval("JSON.stringify(window.__typedownMulti ? window.__typedownMulti.places() : [])") ?? "[]");
        try
        {
            await WaitUntilDrawn(c, windowId, id, "alphabet");
            await ClickEditorTextOnce(c, windowId, window, "alpha one");
            await Task.Delay(300);
            Chord("Home");
            await Task.Delay(200);
            Chord("Ctrl+D");
            await Task.Delay(300);
            var selected = (string?)await Eval("getSelection().toString()");
            notes.Add($"Ctrl+D once: '{selected}'");
            Check(selected == "alpha", $"Ctrl+D selects the word at the caret ('{selected}')");
            Chord("Ctrl+D");
            await Task.Delay(300);
            Chord("Ctrl+D");
            await Task.Delay(300);
            var places = await Places();
            notes.Add("after three Ctrl+D: " + places.ToString(Newtonsoft.Json.Formatting.None));
            Check(places.Count == 3, $"Ctrl+D three times: three places ({places.Count})");
            Chord("Ctrl+Shift+D");
            await Task.Delay(300);
            places = await Places();
            var lastText = (string?)await Eval("(() => { const p = window.__typedownMulti.places().pop(); const b = p && window.__typedownMuya.contentState.getBlock(p.key); return b ? b.text : null })()");
            notes.Add($"after Ctrl+Shift+D: {places.Count} places, the last in '{lastText}'");
            Check(places.Count == 3 && lastText == "beta alpha", $"Ctrl+Shift+D: the list item let go, \"beta alpha\" taken ({places.Count}, '{lastText}')");
            Check((int?)await Eval("window.__typedownHighlightCount('tl-multi-select')") == 2, "the two others drawn as selected");
            TypeText("gamma");
            await Task.Delay(800);
            Check(await Eventually(async () => (await Saved()) == Typed, 4000), "gamma typed into the three places, the bold one still bold (the host's copy): " + (await Saved()).Replace("\n", "|"));
            Chord("Esc");
            await Task.Delay(300);
            Check((await Places()).Count == 0, "Esc: one place left");
            Chord("Ctrl+Z");
            await Task.Delay(1000);
            var undone = await Saved();
            notes.Add("after one Ctrl+Z: " + undone.Replace("\n", "|"));
            Check(await Eventually(async () => (await Saved()) == Start, 4000), "one Ctrl+Z takes the word back from all three: " + (await Saved()).Replace("\n", "|"));
        }
        finally
        {
            try { await c.Call("document.close", new { documentId = id, discard = true }); } catch { }
        }
    }
}
