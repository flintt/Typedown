using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;

/// <summary>
/// UN03 (the user's 45, 2026-12-01, trial 1.4.4.2 on hp88: "Ctrl+Z still jumps", also with the caret on the screen): with
/// Hide Done Items on, in a long document shaped as the user's (EditorBench fixtures/undo-steady-notes.md: a long list of
/// notes, most struck through and folded), a note on the screen typed into, then Ctrl+Z, Ctrl+Y, Ctrl+Z, Ctrl+Y with real
/// keys. An undo put into the document shown drew the whole list again unfolded, the caret was taken for far below the
/// window and the page went there, then the folds came back and the keys' release brought the page back up: 415 -> 1016,
/// 688 -> 1905 -> 990. Each key: the page's scroll, the note's place and that of a line near the top of the window,
/// every frame for 1.5 s - nothing may move. Then the window taken 1500 px away from the note and Ctrl+Z: the page goes to
/// the note in one step.
/// </summary>
internal static partial class Program
{
    private static string Un03Fixture()
    {
        using var stream = typeof(Program).Assembly.GetManifestResourceStream("undo-steady-notes.md") ?? throw new InvalidOperationException("no resource undo-steady-notes.md");
        using var reader = new StreamReader(stream, new UTF8Encoding(false));
        return reader.ReadToEnd().Replace("\r\n", "\n");
    }

    // Started before a key: every frame, the page's scroll, the note's top and that of the line that was first on the
    // screen when it started, until stopped.
    private const string Un03Start = @"(() => {
        const note = () => [...document.querySelectorAll('#ag-editor-id .ag-paragraph-content')].find(e => e.textContent.startsWith('Undo here'));
        const first = [...document.querySelectorAll('#ag-editor-id .ag-paragraph-content[id]')].find(e => { const r = e.getBoundingClientRect(); return r.height > 0 && r.top >= 0; });
        const top = el => el && el.isConnected ? Math.round(el.getBoundingClientRect().top) : null;
        window.__un03 = { frames: [], on: true, firstId: first ? first.id : null };
        const tick = () => { const s = window.__un03; if (!s.on) return; const f = s.firstId ? document.getElementById(s.firstId) : null; s.frames.push([Math.round(window.scrollY), top(note()), top(f)]); requestAnimationFrame(tick); };
        requestAnimationFrame(tick);
        return 'ok'; })()";

    private static async Task UN03(List<string> notes)
    {
        var original = Un03Fixture();
        using var c = await Session("e2e UN03");
        var id = await Open(c, Fixture("un03.md", original));
        var windowId = await WindowIdOf(c, id);
        var window = await WindowOf(windowId, c);
        async Task<string> Text() => ((string?)(await Get(c, id))["text"] ?? "").Replace("\r\n", "\n");
        async Task<JArray> Frames()
        {
            var r = (string?)(await c.Call("test.editor.eval", new { windowId, script = "(() => { window.__un03.on = false; return JSON.stringify(window.__un03.frames) })()" }))["result"];
            return JArray.Parse(r ?? "[]");
        }
        // The note's line in the window's middle (or `away` px from there), its end clicked for real.
        async Task<(int x, int y)> NoteAt(int away)
        {
            var at = (await c.Call("test.editor.eval", new { windowId, script = "(() => { const e = [...document.querySelectorAll('#ag-editor-id .ag-paragraph-content')].find(x => x.textContent.startsWith('Undo here')); window.scrollTo(0, window.scrollY + e.getBoundingClientRect().top - window.innerHeight / 2 + " + away + "); const r = e.getBoundingClientRect(); return { x: Math.round(r.right - 4), y: Math.round(r.bottom - 8) } })()" }))["result"]!;
            return ((int)at["x"]!, (int)at["y"]!);
        }
        try
        {
            await c.Call("window.setView", new { windowId, mode = "visual", bounds = new { x = 40, y = 40, width = 1300, height = 850 } });
            await c.Call("test.settings.set", new { windowId, name = "HideDone", value = true });
            await Task.Delay(1500);
            var folded = (string?)(await c.Call("test.editor.eval", new { windowId, script = "String(document.querySelectorAll('#ag-editor-id .td-done-first').length)" }))["result"];
            notes.Add("runs folded: " + folded);
            Check(int.TryParse(folded, out var runs) && runs >= 20, $"Hide Done Items on: the struck notes folded ({folded} runs)");
            var (x, y) = await NoteAt(0);
            await Task.Delay(400);
            await Activate(window);
            var screen = await c.Call("test.editor.screenPoint", new { windowId, x, y });
            SetProcessDpiAwarenessContext(new IntPtr(-4));
            await Click(window, (int)screen["x"]!, (int)screen["y"]!);
            await Task.Delay(300);
            Chord("End");
            TypeText(" XYZ");
            if (!await Eventually(async () => (await Text()).Contains(" XYZ"), 5000)) throw new CaseFailed("the letters typed did not go in");
            // The pause that ends a typing step.
            await Task.Delay(1500);

            foreach (var (key, typedAfter) in new[] { ("Ctrl+Z", false), ("Ctrl+Y", true), ("Ctrl+Z", false), ("Ctrl+Y", true) })
            {
                await c.Call("test.editor.eval", new { windowId, script = Un03Start });
                await Task.Delay(100);
                Chord(key);
                await Task.Delay(1500);
                var frames = await Frames();
                var text = await Text();
                Check(text.Contains(" XYZ") == typedAfter, $"{key}: the text {(typedAfter ? "has the letters again" : "without the letters")}");
                int Spread(int i) { var v = frames.Select(f => f[i]).Where(t => t.Type == JTokenType.Integer).Select(t => (int)t).ToList(); return v.Count == 0 ? -1 : v.Max() - v.Min(); }
                var scrolls = string.Join(" ", frames.Select(f => (int)f[0]!).Distinct().Take(10));
                notes.Add($"{key}, the note on the screen: {frames.Count} frames, scroll {scrolls}; the note moved {Spread(1)} px, the first line {Spread(2)} px");
                Check(frames.Count > 10, $"{key}: frames sampled ({frames.Count})");
                Check(Spread(0) <= 1, $"{key} with the note on the screen: the page does not scroll (it went {scrolls})");
                Check(Spread(1) is >= 0 and <= 2, $"{key}: the note stays where it is in the window ({Spread(1)} px)");
                Check(Spread(2) is >= 0 and <= 2, $"{key}: and the line at the top of the window ({Spread(2)} px)");
            }

            // The reader scrolled away from the note (it is above the window now): Ctrl+Z brings the page to it, once.
            await NoteAt(1500);
            await Task.Delay(500);
            await c.Call("test.editor.eval", new { windowId, script = Un03Start });
            await Task.Delay(100);
            Chord("Ctrl+Z");
            await Task.Delay(1500);
            var away = await Frames();
            var steps = away.Select(f => (int)f[0]!).Distinct().ToList();
            var last = away.Count > 0 ? away[away.Count - 1] : null;
            var noteTop = last != null && last[1]!.Type == JTokenType.Integer ? (int)last[1]! : -9999;
            notes.Add($"Ctrl+Z, the window 1500 px below the note: scroll {string.Join(" ", steps.Take(10))}, the note at {noteTop}");
            Check(steps.Count <= 2, $"the window away from the note: Ctrl+Z takes the page to it in one step (it went {string.Join(" ", steps.Take(10))})");
            Check(noteTop is >= 0 and <= 800, $"and the note is in the window ({noteTop})");
        }
        finally
        {
            try { await c.Call("test.settings.set", new { windowId, name = "HideDone", value = false }); } catch { }
            try { await c.Call("document.close", new { documentId = id, discard = true }); } catch { }
        }
    }
}
