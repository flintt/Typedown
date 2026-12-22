using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

/// <summary>
/// MV02 (the user, 2026-12-22: Alt+Up/Down in the visual editor too, as source mode moves lines): real keys in the visual
/// editor. The caret at the start of the last paragraph (a click, Home); Alt+Up puts it above the list, and "Z" typed goes
/// in where the caret was (the caret kept, Alt let go took no keys for the menu); one Ctrl+Z takes the Z back, one more the
/// move. A list item ("banana", with its nested "berry") Alt+Down past "cherry", then Alt+Down again does nothing (the last
/// item stays in its list); one Ctrl+Z puts it back. Shift+Alt+Down copies the first paragraph below it; one Ctrl+Z takes
/// the copy back. The text read from the host (its copy) each time.
/// Then the view (the user's PC, trial 1.4.6.11: "可视模式下 alt 上下移动会导致跳动"): with Hide Done Items on, a long
/// numbered list with runs of done items folded (as the user's notes), the caret at the end of item 120 in the window's
/// middle; Alt+Up and Alt+Down, each press measured every frame for a second: the item's top moves on the screen by no
/// more than the distance to where it goes (it jumped 3,300 px and went off the screen), the caret stays in the window.
/// One Ctrl+Z after one move puts the list back as it was.
/// </summary>
internal static partial class Program
{
    private static async Task MV02(List<string> notes)
    {
        const string Start = "# MV02\n\nfirst para\n\n- apple\n- banana\n  - berry\n- cherry\n\nlast para\n";
        const string Moved = "# MV02\n\nfirst para\n\nlast para\n\n- apple\n- banana\n  - berry\n- cherry\n";
        const string Typed = "# MV02\n\nfirst para\n\nZlast para\n\n- apple\n- banana\n  - berry\n- cherry\n";
        const string ItemDown = "# MV02\n\nfirst para\n\n- apple\n- cherry\n- banana\n  - berry\n\nlast para\n";
        const string Copied = "# MV02\n\nfirst para\n\nfirst para\n\n- apple\n- banana\n  - berry\n- cherry\n\nlast para\n";
        var run = Guid.NewGuid().ToString("N").Substring(0, 8);
        var file = Fixture($"mv02-{run}.md", Start);
        using var c = await Session("e2e MV02");
        var id = await Open(c, file);
        var windowId = await WindowIdOf(c, id);
        var window = await WindowOf(windowId, c);
        async Task<string> Saved() => (((string?)(await Get(c, id))["text"]) ?? "").Replace("\r\n", "\n");
        string Flat(string s) => s.Replace("\n", "|");
        async Task<bool> Has(string text) => await Eventually(async () => (await Saved()) == text, 4000);
        try
        {
            await WaitUntilDrawn(c, windowId, id, "last para");

            await ClickEditorTextOnce(c, windowId, window, "last para");
            await Task.Delay(300);
            Chord("Home");
            await Task.Delay(200);
            Chord("Alt+Up");
            await Task.Delay(600);
            Check(await Has(Moved), "Alt+Up: the last paragraph above the list (the host's copy): " + Flat(await Saved()));
            TypeText("Z");
            await Task.Delay(800);
            Check(await Has(Typed), "Z typed where the caret was, at the moved paragraph's start: " + Flat(await Saved()));
            Chord("Ctrl+Z");
            await Task.Delay(800);
            var once = await Saved();
            notes.Add("after one Ctrl+Z: " + Flat(once));
            Check(await Has(Moved), "one Ctrl+Z takes the Z back, the move stays: " + Flat(await Saved()));
            Chord("Ctrl+Z");
            await Task.Delay(800);
            Check(await Has(Start), "a second Ctrl+Z takes the move back: " + Flat(await Saved()));

            await ClickEditorTextOnce(c, windowId, window, "banana");
            await Task.Delay(300);
            Chord("Alt+Down");
            await Task.Delay(600);
            Check(await Has(ItemDown), "Alt+Down on a list item: past the next item, its nested item with it: " + Flat(await Saved()));
            Chord("Alt+Down");
            await Task.Delay(600);
            Check(await Has(ItemDown), "Alt+Down on the last item: nothing (it stays in its list): " + Flat(await Saved()));
            Chord("Ctrl+Z");
            await Task.Delay(800);
            Check(await Has(Start), "one Ctrl+Z puts the item back: " + Flat(await Saved()));

            await ClickEditorTextOnce(c, windowId, window, "first para");
            await Task.Delay(300);
            Chord("Shift+Alt+Down");
            await Task.Delay(600);
            Check(await Has(Copied), "Shift+Alt+Down copies the paragraph below: " + Flat(await Saved()));
            Chord("Ctrl+Z");
            await Task.Delay(800);
            Check(await Has(Start), "one Ctrl+Z takes the copy back: " + Flat(await Saved()));
        }
        finally
        {
            try { await c.Call("document.close", new { documentId = id, discard = true }); } catch { }
        }
        await Mv02View(notes, run);
    }

    // Every frame until stopped: the caret's item's top (its list item), and whether the caret is in the window.
    private const string Mv02Start = @"(() => {
        const item = () => { const n = getSelection().anchorNode; const e = n && (n.nodeType === 1 ? n : n.parentElement); return e && e.closest('li') };
        const li = item();
        if (!li || !li.id) return JSON.stringify({ none: true });
        // By its id: the list is drawn anew by the move, the item a new element with the same id.
        const id = li.id;
        window.__mv02 = { frames: [], on: true };
        const tick = () => { const s = window.__mv02; if (!s.on) return; const e = document.getElementById(id); s.frames.push(e ? Math.round(e.getBoundingClientRect().top) : null); requestAnimationFrame(tick); };
        requestAnimationFrame(tick);
        // Where it goes: the next item shown (not folded) up or down, the distance to it as drawn now.
        const reach = down => { const sibs = [...li.parentElement.children]; let j = sibs.indexOf(li); for (j += down ? 1 : -1; j >= 0 && j < sibs.length; j += down ? 1 : -1) { if (!sibs[j].closest('.td-done')) { const a = li.getBoundingClientRect(), b = sibs[j].getBoundingClientRect(); return Math.round(Math.max(Math.abs(a.top - b.top), Math.abs(a.bottom - b.bottom))) } } return 0 };
        return JSON.stringify({ top: Math.round(li.getBoundingClientRect().top), up: reach(false), down: reach(true), y: Math.round(window.scrollY) }); })()";

    private static async Task Mv02View(List<string> notes, string run)
    {
        var items = Enumerable.Range(1, 160).Select(n =>
        {
            var text = n == 120 ? "item 120 the moved one " + string.Concat(Enumerable.Repeat("word ", 60)).Trim() : n % 7 == 3 ? $"item {n} " + string.Concat(Enumerable.Repeat("long ", 40)).Trim() : $"item {n}";
            return $"{n}. " + (n % 5 >= 2 && n != 120 && n < 150 ? $"~~{text}~~" : text);
        });
        var doc = "# MV02 view\n\n" + string.Join("\n", items) + "\n\nend\n";
        var file = Fixture($"mv02v-{run}.md", doc);
        using var c = await Session("e2e MV02 view");
        var id = await Open(c, file);
        var windowId = await WindowIdOf(c, id);
        var window = await WindowOf(windowId, c);
        async Task<string> Saved() => (((string?)(await Get(c, id))["text"]) ?? "").Replace("\r\n", "\n");
        try
        {
            await c.Call("window.setView", new { windowId, mode = "visual", bounds = new { x = 40, y = 40, width = 1300, height = 850 } });
            await c.Call("test.settings.set", new { windowId, name = "HideDone", value = true });
            await WaitUntilDrawn(c, windowId, id, "item 120 the moved one");
            await Task.Delay(1500);
            var folded = (string?)(await c.Call("test.editor.eval", new { windowId, script = "String(document.querySelectorAll('#ag-editor-id .td-done-first').length)" }))["result"];
            notes.Add("view: runs folded " + folded);
            Check(int.TryParse(folded, out var runs) && runs >= 20, $"Hide Done Items on: the done items folded ({folded} runs)");
            // Item 120 in the window's middle, the end of its text clicked for real.
            var at = (await c.Call("test.editor.eval", new { windowId, script = "(() => { const e = [...document.querySelectorAll('#ag-editor-id .ag-paragraph-content')].find(x => x.textContent.startsWith('item 120 the moved one')); window.scrollTo(0, window.scrollY + e.getBoundingClientRect().top - window.innerHeight / 2); const r = e.getBoundingClientRect(); return { x: Math.round(r.right - 4), y: Math.round(r.bottom - 8) } })()" }))["result"]!;
            await Task.Delay(400);
            await Activate(window);
            var screen = await c.Call("test.editor.screenPoint", new { windowId, x = (int)at["x"]!, y = (int)at["y"]! });
            SetProcessDpiAwarenessContext(new IntPtr(-4));
            await Click(window, (int)screen["x"]!, (int)screen["y"]!);
            await Task.Delay(300);
            Chord("End");
            await Task.Delay(300);
            var start = await Saved();
            var first = true;
            foreach (var key in new[] { "Alt+Up", "Alt+Up", "Alt+Up", "Alt+Up", "Alt+Down", "Alt+Down", "Alt+Down", "Alt+Down" })
            {
                var before = Newtonsoft.Json.Linq.JObject.Parse((string?)(await c.Call("test.editor.eval", new { windowId, script = Mv02Start }))["result"] ?? "{}");
                if (before["none"] != null) throw new CaseFailed($"{key}: the caret is not in a list item");
                await Task.Delay(100);
                Chord(key);
                await Task.Delay(1000);
                var framesText = (string?)(await c.Call("test.editor.eval", new { windowId, script = "(() => { window.__mv02.on = false; return JSON.stringify(window.__mv02.frames) })()" }))["result"];
                var frames = Newtonsoft.Json.Linq.JArray.Parse(framesText ?? "[]").Select(t => t.Type == Newtonsoft.Json.Linq.JTokenType.Integer ? (int?)t : null).ToList();
                var caretIn = (bool?)(await c.Call("test.editor.eval", new { windowId, script = "(() => { const r = getSelection().getRangeAt(0).getBoundingClientRect(); return r.top >= 0 && r.bottom <= innerHeight })()" }))["result"];
                int top0 = (int)before["top"]!, limit = (int)before[key == "Alt+Up" ? "up" : "down"]! + 6;
                var worst = frames.Count == 0 ? -1 : frames.Max(f => f is int t ? Math.Abs(t - top0) : 99999);
                notes.Add($"{key}: the item at {top0}, frames {string.Join(" ", frames.Distinct().Take(6))}, moved at most {worst} px (allowed {limit})");
                Check(frames.Count > 10, $"{key}: frames sampled ({frames.Count})");
                Check(worst >= 0 && worst <= limit, $"{key}: the item moves on the screen no more than to where it goes ({worst} px, allowed {limit})");
                Check(caretIn == true, $"{key}: the caret in the window");
                if (first)
                {
                    first = false;
                    var moved = await Saved();
                    Check(moved != start, "Alt+Up moved the item (the host's copy changed)");
                    Chord("Ctrl+Z");
                    await Task.Delay(800);
                    Check(await Eventually(async () => (await Saved()) == start, 4000), "one Ctrl+Z puts the list back as it was");
                    Chord("Ctrl+Y");
                    await Task.Delay(800);
                    Check(await Eventually(async () => (await Saved()) == moved, 4000), "Ctrl+Y moves it again");
                }
            }
        }
        finally
        {
            try { await c.Call("test.settings.set", new { windowId, name = "HideDone", value = false }); } catch { }
            try { await c.Call("document.close", new { documentId = id, discard = true }); } catch { }
        }
    }
}
