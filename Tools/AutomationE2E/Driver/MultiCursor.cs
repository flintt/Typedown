using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;

/// <summary>
/// MU01 (the user, 2026-12-21: editing several places at once): source mode with a real mouse and keyboard. Ctrl+click
/// adds a cursor, and a letter typed goes in at each; Esc leaves one cursor; one Ctrl+Z takes the whole edit back.
/// Ctrl+D selects the word at the cursor, then its next occurrence each time, and a word typed replaces each. Alt+drag
/// makes a column of cursors (Alt let go, no menu taken the keys). Alt+Up/Down moves the line, Shift+Alt+Down copies it
/// (F12). Each step's text read back from the document.
/// </summary>
internal static partial class Program
{
    private static async Task MU01(List<string> notes)
    {
        const string Start = "# MU01\n\nalpha one\nalpha two\nalpha three\nbeta\n";
        var run = Guid.NewGuid().ToString("N").Substring(0, 8);
        var file = Fixture($"mu01-{run}.md", Start);
        using var c = await Session("e2e MU01");
        var id = await Open(c, file);
        var windowId = await WindowIdOf(c, id);
        var window = await WindowOf(windowId, c);
        async Task<JToken?> Eval(string script) => (await c.Call("test.editor.eval", new { windowId, script }))["result"];
        const string Cm = "document.querySelector('.CodeMirror').CodeMirror";
        async Task<(int Count, string Text)> State()
        {
            var s = JObject.Parse((string?)await Eval($"JSON.stringify({{ n: {Cm}.listSelections().length, t: {Cm}.getValue() }})") ?? "{}");
            return ((int?)s["n"] ?? -1, ((string?)s["t"] ?? "").Replace("\r\n", "\n"));
        }
        async Task<string> Saved() => (((string?)(await Get(c, id))["text"]) ?? "").Replace("\r\n", "\n");
        // A place in the text (line, column) as a point on the screen: the page's point scaled to the screen's.
        async Task<(int X, int Y)> At(int line, int ch)
        {
            var p = JObject.Parse((string?)await Eval($"JSON.stringify((() => {{ const r = {Cm}.charCoords({{ line: {line}, ch: {ch} }}, 'window'); return {{ x: Math.round(r.left + 1), y: Math.round((r.top + r.bottom) / 2) }} }})())") ?? "{}");
            var o = await c.Call("test.editor.screenPoint", new { windowId, x = 100, y = 100 });
            var f = await c.Call("test.editor.screenPoint", new { windowId, x = 300, y = 300 });
            var scale = ((int)f["x"]! - (int)o["x"]!) / 200.0;
            return ((int)Math.Round((int)o["x"]! + ((int)p["x"]! - 100) * scale), (int)Math.Round((int)o["y"]! + ((int)p["y"]! - 100) * scale));
        }
        const ushort Ctrl = 0x11, Alt = 0x12;
        async Task Reset()
        {
            Chord("Esc");
            await c.Call("document.replace", new { documentId = id, baseRevision = await Revision(c, id), text = Start, reveal = "document" });
            await Task.Delay(800);
        }
        try
        {
            await c.Call("window.setView", new { windowId, mode = "source", bounds = new { x = 40, y = 40, width = 1200, height = 760 } });
            await Task.Delay(1500);
            Check(await Eval("!!document.querySelector('.CodeMirror')") is JValue { Value: true }, "source mode shown");

            // Ctrl+click: a cursor at the end of each "alpha" line; "X" typed goes in at all three.
            var ends = new[] { await At(2, 9), await At(3, 9), await At(4, 11) };
            await Click(window, ends[0].X, ends[0].Y);
            await Task.Delay(300);
            foreach (var p in new[] { ends[1], ends[2] })
            {
                Send(Key(Ctrl, false));
                await Task.Delay(60);
                await Click(window, p.X, p.Y);
                await Task.Delay(60);
                Send(Key(Ctrl, true));
                await Task.Delay(250);
            }
            var (n, _) = await State();
            notes.Add($"Ctrl+click: {n} cursors");
            Check(n == 3, $"Ctrl+click twice: three cursors ({n})");
            TypeText("X");
            await Task.Delay(600);
            var (_, text) = await State();
            Check(text == "# MU01\n\nalpha oneX\nalpha twoX\nalpha threeX\nbeta\n", "X typed at each cursor: " + text.Replace("\n", "|"));
            Chord("Esc");
            await Task.Delay(300);
            (n, _) = await State();
            Check(n == 1, $"Esc: one cursor ({n})");
            Check(await Eventually(async () => (await Saved()) == text, 4000), "the document has the edit (the host's copy)");
            Chord("Ctrl+Z");
            await Task.Delay(800);
            (_, text) = await State();
            notes.Add("after one Ctrl+Z: " + text.Replace("\n", "|"));
            Check(text == Start, "one Ctrl+Z takes the three X back");

            // Ctrl+D: the word at the cursor, then the next "alpha", then the third; "gamma" typed over each.
            await Reset();
            var inWord = await At(2, 2);
            await Click(window, inWord.X, inWord.Y);
            await Task.Delay(300);
            Chord("Ctrl+D");
            await Task.Delay(200);
            var first = (string?)await Eval($"{Cm}.getSelection()");
            notes.Add($"Ctrl+D once: '{first}'");
            Check(first == "alpha", $"Ctrl+D selects the word at the cursor ({first})");
            Chord("Ctrl+D");
            await Task.Delay(200);
            Chord("Ctrl+D");
            await Task.Delay(300);
            (n, _) = await State();
            Check(n == 3, $"Ctrl+D three times: three selections ({n})");
            TypeText("gamma");
            await Task.Delay(600);
            (_, text) = await State();
            Check(text == "# MU01\n\ngamma one\ngamma two\ngamma three\nbeta\n", "gamma typed over each alpha: " + text.Replace("\n", "|"));
            Check(text.Contains("beta"), "Ctrl+D deletes no line (CodeMirror's own Ctrl+D)");

            // Alt+drag: a column from the start of line 2 down to line 4; "Z" typed at each.
            await Reset();
            var top = await At(2, 0);
            var bottom = await At(4, 0);
            await Eval("(() => { window.__mu01 = []; for (const t of ['keydown', 'keyup', 'mousedown', 'mouseup', 'mousemove']) document.addEventListener(t, e => window.__mu01.push(t + (e.altKey ? '+alt' : '') + (e.key ? ':' + e.key : '')), true); return true })()");
            await Activate(window);
            // Moved as a mouse moves (absolute moves sent as input; SetCursorPos made no mousemove the page heard: job 1335).
            int screenW = GetSystemMetrics(0), screenH = GetSystemMetrics(1);
            void MoveTo(int x, int y) => Send(new INPUT { type = 0, u = new InputUnion { mi = new MOUSEINPUT { dx = x * 65535 / (screenW - 1), dy = y * 65535 / (screenH - 1), dwFlags = 0x0001 | 0x8000 } } });
            foreach (var dx in new[] { -6, -3, 0 }) { MoveTo(top.X + dx, top.Y); await Task.Delay(40); }
            await Task.Delay(100);
            Send(Key(Alt, false));
            await Task.Delay(60);
            Send(new INPUT { type = 0, u = new InputUnion { mi = new MOUSEINPUT { dwFlags = 0x0002 } } });
            for (var k = 1; k <= 12; k++) { MoveTo(top.X + 2, top.Y + (bottom.Y - top.Y) * k / 12); await Task.Delay(40); }
            await Task.Delay(150);
            Send(new INPUT { type = 0, u = new InputUnion { mi = new MOUSEINPUT { dwFlags = 0x0004 } } });
            await Task.Delay(60);
            Send(Key(Alt, true));
            await Task.Delay(400);
            (n, _) = await State();
            notes.Add($"Alt+drag: {n} cursors; the page heard: {(string?)await Eval("(window.__mu01 || []).filter((e, i, a) => !(e.startsWith('mousemove') && a[i - 1] === e)).join(' ')")}");
            Check(n == 3, $"Alt+drag over three lines: three cursors ({n})");
            TypeText("Z");
            await Task.Delay(600);
            (_, text) = await State();
            Check(text == "# MU01\n\nZalpha one\nZalpha two\nZalpha three\nbeta\n", "Z typed at the start of each line (Alt let go took no keys): " + text.Replace("\n", "|"));

            // Lines moved and copied (F12, a store review): Alt+Down moves the line under the cursor one down, Alt+Up
            // back; Shift+Alt+Down copies it below; one Ctrl+Z takes the copy back. Real keys: the window's menu keys
            // must not take Alt.
            await Reset();
            await Eval($"{Cm}.focus(); {Cm}.setCursor({{ line: 2, ch: 3 }})");
            await Task.Delay(300);
            Chord("Alt+Down");
            await Task.Delay(500);
            (n, text) = await State();
            Check(text == "# MU01\n\nalpha two\nalpha one\nalpha three\nbeta\n", "Alt+Down moves the line one down: " + text.Replace("\n", "|"));
            Chord("Alt+Up");
            await Task.Delay(500);
            (n, text) = await State();
            Check(text == Start, "Alt+Up moves it back: " + text.Replace("\n", "|"));
            Chord("Shift+Alt+Down");
            await Task.Delay(500);
            (n, text) = await State();
            Check(text == "# MU01\n\nalpha one\nalpha one\nalpha two\nalpha three\nbeta\n", "Shift+Alt+Down copies the line below: " + text.Replace("\n", "|"));
            var line = (int?)await Eval($"{Cm}.getCursor().line");
            Check(line == 3, $"the cursor on the copy (line {line})");
            Check(await Eventually(async () => (await Saved()) == text, 4000), "the document has the copy (the host's copy)");
            Chord("Ctrl+Z");
            await Task.Delay(800);
            (n, text) = await State();
            Check(text == Start, "one Ctrl+Z takes the copy back: " + text.Replace("\n", "|"));
        }
        finally
        {
            try { Send(Key(Ctrl, true), Key(Alt, true)); } catch { }
            try { await c.Call("window.setView", new { windowId, mode = "visual" }); } catch { }
            try { await c.Call("document.close", new { documentId = id, discard = true }); } catch { }
        }
    }
}
