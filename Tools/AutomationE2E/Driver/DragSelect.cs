using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;

/// <summary>
/// Selecting text by dragging with the left button held (the user's 70, 2026-12-16: "左键拖动选择区域文本进行复制时候，拖动老是
/// 丢失，好像左键松开了，其实并没有"). SEL01: a real press in the first paragraph, the mouse moved down slowly over paragraphs,
/// a list, a table and a code block, held still a second and a half now and then (a hand's small moves), right after a
/// letter typed (the edit's reports, the outline, the auto-save under way) - in the visual editor with the file tree
/// shown, with the outline shown, and in source mode. At every step the selection still starts in the first paragraph,
/// its far end is in the block under the pointer and it has grown; the page never heard the button go up (no mouseup,
/// pointerup, pointercancel, lost capture or blur before the real release). What the host logged while the button was
/// down is in the notes. Then out of the text and back with the button held: over the file tree, below the editor (it
/// scrolls), over the tabs, each held a moment - back in the text each time the selection follows the pointer again.
/// </summary>
internal static partial class Program
{
    private static string DragSelectFixture()
    {
        var lines = new List<string> { "# SEL01 drag to select", "" };
        for (var i = 1; i <= 5; i++) { lines.Add($"Paragraph P{i}: with **bold**, *italic*, `code` and a [link](https://example.com) to read."); lines.Add(""); }
        lines.AddRange(new[] { "- item L1 with *words*", "- item L2", "  - nested L3", "- [ ] task L4", "" });
        lines.AddRange(new[] { "| Head A | Head B |", "| --- | --- |", "| cell T1 | **x** |", "| cell T2 | y |", "| cell T3 | z |", "" });
        lines.AddRange(new[] { "```js", "const C1 = 1", "const C2 = 2", "```", "" });
        for (var i = 6; i <= 9; i++) { lines.Add($"Paragraph P{i}: words to fill the line and then some more."); lines.Add(""); }
        return string.Join("\n", lines) + "\n";
    }

    // What the page heard of the mouse and the focus from now on (the button going up, the capture lost, a blur).
    private const string DragRecorderScript = @"(() => {
        const d = window.__dragRec || (window.__dragRec = { events: [], held: false, installed: false });
        d.events = []; d.t0 = performance.now(); d.unpressed = 0;
        if (!d.installed) {
            d.installed = true;
            const rec = e => { if (d.events.length < 200) d.events.push({ t: Math.round(performance.now() - d.t0), type: e.type, trusted: e.isTrusted, buttons: typeof e.buttons === 'number' ? e.buttons : null, held: d.held }); };
            for (const k of ['mousedown', 'mouseup', 'pointerdown', 'pointerup', 'pointercancel', 'lostpointercapture', 'dragstart', 'contextmenu']) document.addEventListener(k, rec, true);
            window.addEventListener('blur', rec, true);
            window.addEventListener('focus', rec, true);
            document.addEventListener('visibilitychange', rec);
            // A move the page sees with no button down while the button is held: the page counts it as let go.
            document.addEventListener('mousemove', e => { if (d.held && e.buttons === 0 && d.unpressed++ < 3) rec({ type: 'move-without-button', isTrusted: e.isTrusted, buttons: 0 }); }, true);
        }
        return true;
    })()";

    // The selection: its length, the block of each end, and the block at a point of the page.
    private static string DragSelectionScript(int x, int y) => @"JSON.stringify((() => {
        const blockOf = n => { const e = n && (n.nodeType === 1 ? n : n.parentElement); const b = e && e.closest('#ag-editor-id p, #ag-editor-id li, #ag-editor-id td, #ag-editor-id th, #ag-editor-id h1, #ag-editor-id pre, .CodeMirror-line'); return b ? b.textContent.trim().slice(0, 24) : null; };
        const cm = document.querySelector('.CodeMirror');
        if (cm) {
            const e = cm.CodeMirror; const a = e.getCursor('anchor'), h = e.getCursor('head');
            return { length: e.getSelection().length, anchor: e.getLine(a.line).slice(0, 24), focus: e.getLine(h.line).slice(0, 24), under: e.getLine(e.coordsChar({ left: " + x + ", top: " + y + @" }, 'window').line).slice(0, 24), focused: document.hasFocus() };
        }
        const s = getSelection();
        return { length: s.toString().length, anchor: blockOf(s.anchorNode), focus: blockOf(s.focusNode), under: blockOf(document.elementFromPoint(" + x + ", " + y + @")), focused: document.hasFocus() };
    })())";

    // The test host's log: its length now, and the lines written since.
    private static long DebugLogLength() { try { return new FileInfo(Path.Combine(testRoot, "logs", "debug.log")).Length; } catch { return 0; } }

    private static List<string> DebugLogSince(long from)
    {
        try
        {
            using var stream = new FileStream(Path.Combine(testRoot, "logs", "debug.log"), FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            stream.Seek(Math.Min(from, stream.Length), SeekOrigin.Begin);
            using var reader = new StreamReader(stream);
            return reader.ReadToEnd().Split('\n').Select(l => l.TrimEnd('\r')).Where(l => l.Length > 0).ToList();
        }
        catch (IOException) { return new List<string>(); }
    }

    private static async Task SEL01(List<string> notes)
    {
        var path = Fixture("sel01.md", DragSelectFixture());
        using var c = await Session("e2e SEL01");
        var id = await Open(c, path);
        var windowId = await WindowIdOf(c, id);
        var window = await WindowOf(windowId, c);
        async Task<JToken?> Eval(string script) => (await c.Call("test.editor.eval", new { windowId, script }))["result"];
        int screenW = GetSystemMetrics(0), screenH = GetSystemMetrics(1);
        void MoveTo(int x, int y) => Send(new INPUT { type = 0, u = new InputUnion { mi = new MOUSEINPUT { dx = x * 65535 / (screenW - 1), dy = y * 65535 / (screenH - 1), dwFlags = 0x0001 | 0x8000 } } });
        var failures = new List<string>();
        SetProcessDpiAwarenessContext(new IntPtr(-4));
        var pressed = false;
        try
        {
            foreach (var (label, mode, pane) in new[] { ("visual, file tree shown", "visual", "files"), ("visual, outline shown", "visual", "outline"), ("source mode", "source", "outline") })
            {
                await c.Call("window.setView", new { windowId, mode, bounds = new { x = 40, y = 40, width = 1300, height = 900 }, sidePane = new { open = true, page = pane } });
                await Task.Delay(1200);
                await Eval("(() => { scrollTo(0, 0); const s = document.querySelector('.CodeMirror-scroll'); if (s) s.scrollTop = 0; return true })()");
                // A letter typed at the end of P1 just before: the edit's reports, outline and auto-save come during the drag.
                await ClickEditorTextOrLine(c, windowId, window, "Paragraph P1:");
                Chord("End");
                TypeText("x");
                await Task.Delay(150);
                await DragSelectDown(c, windowId, window, label, failures, notes);
                notes.Add("shot: " + Screenshot($"SEL01-{mode}-{pane}"));
                // Back as it was: the letter typed taken off.
                Chord("Ctrl+Z");
                await Task.Delay(300);
            }

            // Out of the text and back, the button held: left over the file tree, down past the editor's bottom (it
            // scrolls), up over the tabs - each held there a second and a half - and back into the text each time.
            await c.Call("window.setView", new { windowId, mode = "visual", sidePane = new { open = true, page = "files" } });
            await Task.Delay(1200);
            await Eval("(() => { scrollTo(0, 0); return true })()");
            await ClickEditorText(c, windowId, window, "Paragraph P1:");
            Chord("End");
            TypeText("y");
            await Task.Delay(150);
            var view = JObject.Parse((string?)await Eval("JSON.stringify((() => { const e = [...document.querySelectorAll('#ag-editor-id p')].find(p => p.textContent.includes('Paragraph P3:')); const r = e.getBoundingClientRect(); const ed = document.getElementById('ag-editor-id').getBoundingClientRect(); return { x: Math.round(r.left + 80), y: Math.round(r.top + 10), left: Math.round(ed.left), mid: Math.round(innerHeight / 2), bottom: innerHeight, width: innerWidth } })())") ?? "{}");
            // Points outside the page too (over the file tree, below and above it): from two points in it, by its scale
            // (test.editor.screenPoint takes the page's points only).
            var o = await c.Call("test.editor.screenPoint", new { windowId, x = 100, y = 100 });
            var f = await c.Call("test.editor.screenPoint", new { windowId, x = 300, y = 300 });
            double scale = ((int)f["x"]! - (int)o["x"]!) / 200.0;
            Task<(int X, int Y)> Screen(int x, int y) => Task.FromResult(((int)Math.Round((int)o["x"]! + (x - 100) * scale), (int)Math.Round((int)o["y"]! + (y - 100) * scale)));
            var press = await Screen((int)view["x"]!, (int)view["y"]!);
            int midX = (int)view["x"]! + 120, midY = (int)view["mid"]!;
            var mid = await Screen(midX, midY);
            var stops = new (string Name, (int X, int Y) At, bool Back)[]
            {
                ("over the file tree", await Screen((int)view["left"]! - 150, (int)view["y"]! + 60), false),
                ("back in the text", mid, true),
                ("below the editor", await Screen(midX, (int)view["bottom"]! + 12), false),
                ("back in the text", mid, true),
                ("over the tabs", await Screen(midX, -20), false),
                ("back in the text", mid, true),
            };
            await Eval(DragRecorderScript);
            var edgeLog = DebugLogLength();
            await Activate(window);
            foreach (var dx in new[] { -6, -3, 0 }) { MoveTo(press.X + dx, press.Y); await Task.Delay(40); }
            await Task.Delay(100);
            Send(new INPUT { type = 0, u = new InputUnion { mi = new MOUSEINPUT { dwFlags = 0x0002 } } });
            pressed = true;
            await Eval("(() => { window.__dragRec.held = true; return true })()");
            var from = press;
            var edgeSamples = new List<JObject>();
            foreach (var (name, to, back) in stops)
            {
                for (var k = 1; k <= 12; k++) { MoveTo(from.X + (to.X - from.X) * k / 12, from.Y + (to.Y - from.Y) * k / 12); await Task.Delay(30); }
                from = to;
                for (var k = 0; k < 15; k++) { MoveTo(to.X + (k % 2), to.Y); await Task.Delay(100); }
                var sample = JObject.Parse((string?)await Eval(DragSelectionScript(midX, midY)) ?? "{}");
                sample["at"] = name;
                edgeSamples.Add(sample);
                if (back && ((string?)sample["focus"] != (string?)sample["under"] || !((string?)sample["anchor"] ?? "").Contains("P3:")))
                    failures.Add($"out and back: {name} after the previous stop the selection does not follow the pointer ({sample.ToString(Newtonsoft.Json.Formatting.None)})");
            }
            var edgeHeard = (string?)await Eval("JSON.stringify(window.__dragRec.events)") ?? "[]";
            Send(new INPUT { type = 0, u = new InputUnion { mi = new MOUSEINPUT { dwFlags = 0x0004 } } });
            pressed = false;
            await Eval("(() => { window.__dragRec.held = false; return true })()");
            await Task.Delay(400);
            notes.Add($"out and back: samples {string.Join(" ", edgeSamples.Select(s => s.ToString(Newtonsoft.Json.Formatting.None)))}");
            notes.Add($"out and back: the page heard while held: {edgeHeard}");
            notes.Add($"out and back: the host's log while held: {string.Join(" || ", DebugLogSince(edgeLog).Take(60))}");
            var edgeLost = JArray.Parse(edgeHeard).Where(e => (string?)e["type"] is "mouseup" or "pointerup" or "pointercancel" or "lostpointercapture" or "blur" or "move-without-button" or "dragstart" or "visibilitychange").ToList();
            if (edgeLost.Count > 0) failures.Add($"out and back: the page heard the drag end while the button was held: {string.Join(", ", edgeLost.Select(e => $"{e["type"]} at {e["t"]} ms"))}");
            Chord("Ctrl+Z");
        }
        finally
        {
            if (pressed) Send(new INPUT { type = 0, u = new InputUnion { mi = new MOUSEINPUT { dwFlags = 0x0004 } } });
            try { await c.Call("window.setView", new { windowId, mode = "visual", sidePane = new { open = false } }); } catch { }
            try { await c.Call("document.close", new { documentId = id, discard = true }); } catch { }
        }
        Check(failures.Count == 0, string.Join("; ", failures));
    }

    /// <summary>
    /// The drag of SEL01 (and the edition's review-mode case): pressed at the start of P1, moved slowly down over the
    /// blocks, held still now and then, sampled at each; what went wrong added to <paramref name="failures"/>.
    /// </summary>
    private static async Task DragSelectDown(Client c, string windowId, IntPtr window, string label, List<string> failures, List<string> notes, string[]? stops = null)
    {
        async Task<JToken?> Eval(string script) => (await c.Call("test.editor.eval", new { windowId, script }))["result"];
        int screenW = GetSystemMetrics(0), screenH = GetSystemMetrics(1);
        void MoveTo(int x, int y) => Send(new INPUT { type = 0, u = new InputUnion { mi = new MOUSEINPUT { dx = x * 65535 / (screenW - 1), dy = y * 65535 / (screenH - 1), dwFlags = 0x0001 | 0x8000 } } });
        SetProcessDpiAwarenessContext(new IntPtr(-4));
        var pressed = false;
        try
        {
                // The points: the first paragraph's start, then blocks down the page (their middle, a little in).
                // (A stop "sel:<selector>": that element, near its start - a revision's deleted text, drawn before it.)
            var labels = stops ?? new[] { "Paragraph P2:", "Paragraph P3:", "Paragraph P5:", "item L1", "nested L3", "task L4", "cell T1", "cell T3", "const C2", "Paragraph P6:", "Paragraph P7:" };
                var pointsScript = "JSON.stringify((() => { const find = t => { if (t.startsWith('sel:')) { const e = document.querySelector(t.slice(4)); if (!e) return null; const r = e.getBoundingClientRect(); return { x: Math.round(r.left + 6), y: Math.round(r.top + Math.min(r.height / 2, 11)), left: Math.round(r.left + 2) } } const cm = document.querySelector('.CodeMirror'); const all = [...document.querySelectorAll(cm ? '.CodeMirror-line' : '#ag-editor-id p, #ag-editor-id li, #ag-editor-id td, #ag-editor-id pre code span, #ag-editor-id .ag-paragraph-content')].filter(e => e.textContent.includes(t) && e.getBoundingClientRect().height); const e = all.filter(e => !all.some(o => o !== e && e.contains(o)))[0]; if (!e) return null; const r = e.getBoundingClientRect(); return { x: Math.round(r.left + Math.min(60, r.width / 2)), y: Math.round(r.top + Math.min(r.height / 2, 11)), left: Math.round(r.left + 2) } }; return " + Newtonsoft.Json.JsonConvert.SerializeObject(new[] { "Paragraph P1:" }.Concat(labels)) + ".map(find) })())";
                var points = JArray.Parse((string?)await Eval(pointsScript) ?? "[]");
                if (points.Any(p => p.Type != JTokenType.Object)) { failures.Add($"{label}: a block not on the page ({points})"); return; }
                var screen = new List<(int X, int Y, int Cx, int Cy)>();
                for (var i = 0; i < points.Count; i++)
                {
                    var p = points[i];
                    int cx = i == 0 ? (int)p["left"]! : (int)p["x"]!, cy = (int)p["y"]!;
                    var s = await c.Call("test.editor.screenPoint", new { windowId, x = cx, y = cy });
                    screen.Add(((int)s["x"]!, (int)s["y"]!, cx, cy));
                }
                await Eval(DragRecorderScript);
                var logFrom = DebugLogLength();
                var clock = Stopwatch.StartNew();
                await Activate(window);
                foreach (var dx in new[] { -6, -3, 0 }) { MoveTo(screen[0].X + dx, screen[0].Y); await Task.Delay(40); }
                await Task.Delay(100);
                Send(new INPUT { type = 0, u = new InputUnion { mi = new MOUSEINPUT { dwFlags = 0x0002 } } });
                pressed = true;
                await Eval("(() => { window.__dragRec.held = true; return true })()");
                var samples = new List<JObject>();
                var at = (screen[0].X, screen[0].Y);
                for (var i = 1; i < screen.Count; i++)
                {
                    var to = screen[i];
                    for (var k = 1; k <= 10; k++)
                    {
                        MoveTo(at.Item1 + (to.X - at.Item1) * k / 10, at.Item2 + (to.Y - at.Item2) * k / 10);
                        await Task.Delay(30);
                    }
                    at = (to.X, to.Y);
                    // Held still now and then, as a hand holds: a pixel to and fro.
                    if (i % 3 == 1)
                        for (var k = 0; k < 15; k++) { MoveTo(to.X + (k % 2), to.Y); await Task.Delay(100); }
                    await Task.Delay(120);
                    var sample = JObject.Parse((string?)await Eval(DragSelectionScript(to.Cx, to.Cy)) ?? "{}");
                    sample["to"] = labels[i - 1];
                    sample["ms"] = clock.ElapsedMilliseconds;
                    samples.Add(sample);
                }
                var heard = (string?)await Eval("JSON.stringify(window.__dragRec.events)") ?? "[]";
                Send(new INPUT { type = 0, u = new InputUnion { mi = new MOUSEINPUT { dwFlags = 0x0004 } } });
                pressed = false;
                await Eval("(() => { window.__dragRec.held = false; return true })()");
                await Task.Delay(400);
                var log = DebugLogSince(logFrom);
                notes.Add($"{label}: samples {string.Join(" ", samples.Select(s => s.ToString(Newtonsoft.Json.Formatting.None)))}");
                notes.Add($"{label}: the page heard while held: {heard}");
                notes.Add($"{label}: the host's log while held ({log.Count} lines): {string.Join(" || ", log.Take(60))}");
                var lost = JArray.Parse(heard).Where(e => (string?)e["type"] is "mouseup" or "pointerup" or "pointercancel" or "lostpointercapture" or "blur" or "move-without-button" or "dragstart" or "visibilitychange").ToList();
                if (lost.Count > 0) failures.Add($"{label}: the page heard the drag end while the button was held: {string.Join(", ", lost.Select(e => $"{e["type"]} at {e["t"]} ms"))}");
                for (var i = 0; i < samples.Count; i++)
                {
                    var s = samples[i];
                    var anchor = (string?)s["anchor"] ?? "";
                    if (!anchor.Contains("P1:")) { failures.Add($"{label}: at {s["to"]} the selection no longer starts in P1 ({s.ToString(Newtonsoft.Json.Formatting.None)})"); break; }
                    if ((string?)s["focus"] != (string?)s["under"] || s["under"] == null) { failures.Add($"{label}: at {s["to"]} the selection's end is not under the pointer ({s.ToString(Newtonsoft.Json.Formatting.None)})"); break; }
                    if (i > 0 && (int)s["length"]! <= (int)samples[i - 1]["length"]!) { failures.Add($"{label}: at {s["to"]} the selection stopped growing ({samples[i - 1]["length"]} then {s["length"]})"); break; }
                }
        }
        finally
        {
            if (pressed) Send(new INPUT { type = 0, u = new InputUnion { mi = new MOUSEINPUT { dwFlags = 0x0004 } } });
        }
    }

    /// <summary>
    /// SEL03 (the user's 70, 2026-12-16 again: "拖动到滚动时候就会丢" - the drag is lost once it makes the page scroll): a
    /// long document, a real press in the third paragraph, the mouse taken to the editor's bottom edge and held there
    /// (the page scrolls under it, the selection growing), then further down out of the editor and held, then back up
    /// into the text - with the outline shown (its mark follows the headings scrolled past), with no side pane, with Hide
    /// Done Items on (the user has it on; done items are among the paragraphs), and in source mode. At each sample while held the page has scrolled further and the selection is longer, its start still
    /// in the paragraph pressed; back in the text its end is under the pointer; the page hears no button-up, lost
    /// capture or blur before the release.
    /// </summary>
    private static Task SEL03(List<string> notes) => DragScrollCase(notes, "SEL03", 220);

    /// <summary>
    /// SEL04: SEL03 in a very long document (the user's: the outline open, hundreds of KB): 3600 paragraphs, a heading
    /// every ten (360 in the outline) - past the long-document size, its blocks off screen not laid out - the outline's
    /// mark following the headings the drag scrolls past.
    /// </summary>
    private static Task SEL04(List<string> notes) => DragScrollCase(notes, "SEL04", 3600);

    private static async Task DragScrollCase(List<string> notes, string name, int paragraphs)
    {
        var lines = new List<string> { $"# {name} a long drag", "" };
        for (var i = 1; i <= paragraphs; i++)
        {
            if (i % 10 == 0) { lines.Add($"## Section {i / 10}"); lines.Add(""); }
            // Done items among open ones (struck through, ticked), as a to-do list has them: Hide Done Items folds them.
            if (i % 6 == 0) { lines.AddRange(new[] { $"- ~~done item {i} one~~", $"- ~~done item {i} two~~", $"- [x] ticked item {i}", $"- open item {i}", "" }); }
            lines.Add($"Long paragraph Q{i}: with **bold** and *italic* words, more words to fill the line and wrap it once in the window.");
            lines.Add("");
        }
        var path = Fixture($"{name.ToLowerInvariant()}.md", string.Join("\n", lines) + "\n");
        using var c = await Session($"e2e {name}");
        var id = await Open(c, path);
        var windowId = await WindowIdOf(c, id);
        var window = await WindowOf(windowId, c);
        async Task<JToken?> Eval(string script) => (await c.Call("test.editor.eval", new { windowId, script }))["result"];
        int screenW = GetSystemMetrics(0), screenH = GetSystemMetrics(1);
        void MoveTo(int x, int y) => Send(new INPUT { type = 0, u = new InputUnion { mi = new MOUSEINPUT { dx = x * 65535 / (screenW - 1), dy = y * 65535 / (screenH - 1), dwFlags = 0x0001 | 0x8000 } } });
        SetProcessDpiAwarenessContext(new IntPtr(-4));
        var failures = new List<string>();
        var pressed = false;
        const string sample = @"JSON.stringify((() => {
            const cm = document.querySelector('.CodeMirror');
            if (cm) { const e = cm.CodeMirror; return { length: e.getSelection().length, anchor: e.getLine(e.getCursor('anchor').line).slice(0, 22), focus: e.getLine(e.getCursor('head').line).slice(0, 22), y: Math.round(cm.querySelector('.CodeMirror-scroll').scrollTop) } }
            const s = getSelection(); const b = n => { const e = n && (n.nodeType === 1 ? n : n.parentElement); const p = e && e.closest('#ag-editor-id p, #ag-editor-id h2'); return p ? p.textContent.trim().slice(0, 22) : null };
            return { length: s.toString().length, anchor: b(s.anchorNode), focus: b(s.focusNode), y: Math.round(scrollY) };
        })())";
        try
        {
            // (elsewhere: the outline's tab clicked last, the keyboard there, as the user's log had it, and the press in the
            // text the first click in it.)
            foreach (var (label, mode, pane, hideDone, elsewhere) in new[] { ("visual, outline shown", "visual", "outline", false, false), ("visual, outline shown, its tab clicked last", "visual", "outline", false, true), ("visual, no side pane", "visual", "", false, false), ("visual, outline shown, Hide Done Items on", "visual", "outline", true, false), ("source mode, outline shown", "source", "outline", false, false), ("source mode, outline shown, its tab clicked last", "source", "outline", false, true) })
            {
                await c.Call("test.settings.set", new { windowId, name = "HideDone", value = hideDone });
                await c.Call("window.setView", new { windowId, mode, bounds = new { x = 40, y = 40, width = 1300, height = 800 }, sidePane = pane == "" ? (object)new { open = false } : new { open = true, page = pane } });
                await Task.Delay(1200);
                await Eval("(() => { scrollTo(0, 0); const s = document.querySelector('.CodeMirror-scroll'); if (s) s.scrollTop = 0; return true })()");
                if (elsewhere)
                {
                    // The last drag's selection taken away first (a press inside a selection drags the text instead).
                    await ClickEditorTextOrLine(c, windowId, window, "Long paragraph Q1:");
                    await Task.Delay(300);
                    var tab = Deep.All(System.Windows.Automation.AutomationElement.FromHandle(window), new System.Windows.Automation.PropertyCondition(System.Windows.Automation.AutomationElement.AutomationIdProperty, "Toc"))
                        .Cast<System.Windows.Automation.AutomationElement>().FirstOrDefault(e => e.Current.BoundingRectangle.Width > 0);
                    if (tab == null) { failures.Add($"{label}: no outline tab to click"); continue; }
                    await Click(window, tab);
                    await Task.Delay(800);
                    notes.Add($"{label}: the keyboard before the press: {(string?)await Eval("String(document.hasFocus())")}");
                }
                else
                {
                    await ClickEditorTextOrLine(c, windowId, window, "Long paragraph Q3:");
                    await Task.Delay(300);
                }
                var at = JObject.Parse((string?)await Eval("JSON.stringify((() => { const cm = document.querySelector('.CodeMirror'); const e = cm ? [...document.querySelectorAll('.CodeMirror-line')].find(l => l.textContent.includes('Q3:')) : [...document.querySelectorAll('#ag-editor-id .ag-paragraph-content')].find(p => p.textContent.includes('Q3:')); const r = e.getBoundingClientRect(); const box = (cm || document.documentElement).getBoundingClientRect(); return { x: Math.round(r.left + 40), y: Math.round(r.top + 10), bottom: Math.round(Math.min(innerHeight, box.bottom)) } })())") ?? "{}");
                var o = await c.Call("test.editor.screenPoint", new { windowId, x = 100, y = 100 });
                var f = await c.Call("test.editor.screenPoint", new { windowId, x = 300, y = 300 });
                double scale = ((int)f["x"]! - (int)o["x"]!) / 200.0;
                (int X, int Y) Screen(int x, int y) => ((int)Math.Round((int)o["x"]! + (x - 100) * scale), (int)Math.Round((int)o["y"]! + (y - 100) * scale));
                var press = Screen((int)at["x"]!, (int)at["y"]!);
                var edge = Screen((int)at["x"]! + 120, (int)at["bottom"]! - 4);
                var outside = Screen((int)at["x"]! + 120, (int)at["bottom"]! + 70);
                var back = Screen((int)at["x"]! + 120, (int)at["bottom"]! / 2);
                await Eval(DragRecorderScript);
                await Activate(window);
                foreach (var dx in new[] { -6, -3, 0 }) { MoveTo(press.X + dx, press.Y); await Task.Delay(40); }
                await Task.Delay(100);
                Send(new INPUT { type = 0, u = new InputUnion { mi = new MOUSEINPUT { dwFlags = 0x0002 } } });
                pressed = true;
                await Eval("(() => { window.__dragRec.held = true; return true })()");
                var samples = new List<JObject>();
                var cur = press;
                async Task Hold((int X, int Y) to, string where, int ms)
                {
                    var from = cur;
                    cur = to;
                    for (var k = 1; k <= 12; k++) { MoveTo(from.X + (to.X - from.X) * k / 12, from.Y + (to.Y - from.Y) * k / 12); await Task.Delay(30); }
                    for (var t = 0; t < ms; t += 500)
                    {
                        for (var k = 0; k < 5; k++) { MoveTo(to.X + (k % 2), to.Y); await Task.Delay(100); }
                        var s = JObject.Parse((string?)await Eval(sample) ?? "{}");
                        s["at"] = where;
                        samples.Add(s);
                    }
                }
                await Hold(edge, "at the editor's bottom edge", 3000);
                await Hold(outside, "below the editor", 2000);
                for (var k = 1; k <= 12; k++) { MoveTo(outside.X + (back.X - outside.X) * k / 12, outside.Y + (back.Y - outside.Y) * k / 12); await Task.Delay(30); }
                await Task.Delay(400);
                var last = JObject.Parse((string?)await Eval(sample) ?? "{}");
                last["at"] = "back in the text";
                samples.Add(last);
                // The wheel turned with the button still held (down five notches, then up three), the mouse moved a
                // little after each: the selection follows, from Q3 still.
                var wheel = new List<JObject>();
                foreach (var notch in new[] { -120, -120, -120, -120, -120, 120, 120, 120 })
                {
                    Send(new INPUT { type = 0, u = new InputUnion { mi = new MOUSEINPUT { dwFlags = 0x0800, mouseData = unchecked((uint)notch) } } });
                    await Task.Delay(250);
                    MoveTo(back.X + 3, back.Y); await Task.Delay(60); MoveTo(back.X, back.Y); await Task.Delay(150);
                    var w = JObject.Parse((string?)await Eval(sample) ?? "{}");
                    w["at"] = notch < 0 ? "wheel down" : "wheel up";
                    wheel.Add(w);
                }
                notes.Add($"{label}, the wheel while held: {string.Join(" ", wheel.Select(x => x.ToString(Newtonsoft.Json.Formatting.None)))}");
                var wheelLost = wheel.FirstOrDefault(x => !((string?)x["anchor"] ?? "").Contains("Q3:") || (int)x["length"]! < 50);
                if (wheelLost != null) failures.Add($"{label}: the wheel turned with the button held lost the selection ({wheelLost.ToString(Newtonsoft.Json.Formatting.None)})");
                var bottom = (int?)await Eval("(() => { const s = document.querySelector('.CodeMirror-scroll'); return Math.round(s ? s.scrollHeight - s.clientHeight : document.documentElement.scrollHeight - innerHeight) })()") ?? 0;
                // (Not where the drag had already reached the document's end - a test VM scrolls faster, job 1168.)
                if (wheel.Count >= 5 && (int)last["y"]! < bottom - 600 && (int)wheel[4]["y"]! <= (int)last["y"]!) failures.Add($"{label}: the wheel with the button held did not scroll ({last["y"]} to {wheel[4]["y"]})");
                var heard = (string?)await Eval("JSON.stringify(window.__dragRec.events)") ?? "[]";
                Send(new INPUT { type = 0, u = new InputUnion { mi = new MOUSEINPUT { dwFlags = 0x0004 } } });
                pressed = false;
                await Eval("(() => { window.__dragRec.held = false; return true })()");
                notes.Add($"{label}: {string.Join(" ", samples.Select(x => x.ToString(Newtonsoft.Json.Formatting.None)))}");
                notes.Add($"{label}: the page heard while held: {heard}");
                var lost = JArray.Parse(heard).Where(e => (string?)e["type"] is "mouseup" or "pointerup" or "pointercancel" or "lostpointercapture" or "blur" or "move-without-button" or "dragstart" or "visibilitychange").ToList();
                if (lost.Count > 0) failures.Add($"{label}: the page heard the drag end while the button was held: {string.Join(", ", lost.Select(e => $"{e["type"]} at {e["t"]} ms"))}");
                var held = samples.Take(samples.Count - 1).ToList();
                for (var i = 0; i < held.Count; i++)
                {
                    if (!((string?)held[i]["anchor"] ?? "").Contains("Q3:")) { failures.Add($"{label}: {held[i]["at"]} the selection no longer starts in Q3 ({held[i].ToString(Newtonsoft.Json.Formatting.None)})"); break; }
                    // (Source mode scrolls only once the pointer is out of the editor, as CodeMirror does: at its edge the
                    // selection may stand still - it must never shrink or go.)
                    if (i > 0 && ((int)held[i]["y"]! < (int)held[i - 1]["y"]! || (int)held[i]["length"]! < (int)held[i - 1]["length"]!))
                    { failures.Add($"{label}: {held[i]["at"]} the page went back or the selection shrank ({held[i - 1].ToString(Newtonsoft.Json.Formatting.None)} then {held[i].ToString(Newtonsoft.Json.Formatting.None)})"); break; }
                }
                var below = held.Where(x => (string?)x["at"] == "below the editor").ToList();
                if (below.Count > 1 && (int)below[^1]["y"]! - (int)held[0]["y"]! < 1500) failures.Add($"{label}: held below the editor the page did not scroll on ({held[0]["y"]} to {below[^1]["y"]})");
                if (!((string?)last["anchor"] ?? "").Contains("Q3:") || (int)last["length"]! < 50) failures.Add($"{label}: back in the text the selection is gone ({last.ToString(Newtonsoft.Json.Formatting.None)})");
                notes.Add("shot: " + Screenshot($"{name}-{mode}-{(pane == "" ? "none" : pane)}{(hideDone ? "-hidedone" : "")}{(elsewhere ? "-elsewhere" : "")}"));
            }
        }
        finally
        {
            if (pressed) Send(new INPUT { type = 0, u = new InputUnion { mi = new MOUSEINPUT { dwFlags = 0x0004 } } });
            try { await c.Call("test.settings.set", new { windowId, name = "HideDone", value = false }); } catch { }
            try { await c.Call("window.setView", new { windowId, mode = "visual", sidePane = new { open = false } }); } catch { }
            try { await c.Call("document.close", new { documentId = id, discard = true }); } catch { }
        }
        Check(failures.Count == 0, string.Join("; ", failures));
    }

    /// <summary>
    /// SEL05 (the user's 70): a selection made by a real drag (P2 to P5), then a press inside it and a drag down to P7 -
    /// a new selection from the press, as anywhere else. The browser took the press for the start of a drag of the
    /// selected text, which the editor drops nowhere: nothing was selected, nothing moved, the old selection stayed - as
    /// if the button had been let go. The document is unchanged after it.
    /// </summary>
    private static async Task SEL05(List<string> notes)
    {
        var text = DragSelectFixture();
        var path = Fixture("sel05.md", text);
        using var c = await Session("e2e SEL05");
        var id = await Open(c, path);
        var windowId = await WindowIdOf(c, id);
        var window = await WindowOf(windowId, c);
        async Task<JToken?> Eval(string script) => (await c.Call("test.editor.eval", new { windowId, script }))["result"];
        int screenW = GetSystemMetrics(0), screenH = GetSystemMetrics(1);
        void MoveTo(int x, int y) => Send(new INPUT { type = 0, u = new InputUnion { mi = new MOUSEINPUT { dx = x * 65535 / (screenW - 1), dy = y * 65535 / (screenH - 1), dwFlags = 0x0001 | 0x8000 } } });
        void Down() => Send(new INPUT { type = 0, u = new InputUnion { mi = new MOUSEINPUT { dwFlags = 0x0002 } } });
        void Up() => Send(new INPUT { type = 0, u = new InputUnion { mi = new MOUSEINPUT { dwFlags = 0x0004 } } });
        SetProcessDpiAwarenessContext(new IntPtr(-4));
        var pressed = false;
        try
        {
            await c.Call("window.setView", new { windowId, mode = "visual", bounds = new { x = 40, y = 40, width = 1300, height = 900 }, sidePane = new { open = true, page = "outline" } });
            await Task.Delay(1200);
            await ClickEditorText(c, windowId, window, "Paragraph P1:");
            async Task<(int X, int Y)> Point(string label, int dx)
            {
                var p = JObject.Parse((string?)await Eval("JSON.stringify((() => { const e = [...document.querySelectorAll('#ag-editor-id .ag-paragraph-content')].find(x => x.textContent.includes(" + Newtonsoft.Json.JsonConvert.ToString(label) + ")); const r = e.getBoundingClientRect(); return { x: Math.round(r.left + " + dx + "), y: Math.round(r.top + 11) } })())") ?? "{}");
                var s = await c.Call("test.editor.screenPoint", new { windowId, x = (int)p["x"]!, y = (int)p["y"]! });
                return ((int)s["x"]!, (int)s["y"]!);
            }
            const string state = "JSON.stringify((() => { const s = getSelection(); const b = n => { const e = n && (n.nodeType === 1 ? n : n.parentElement); const p = e && e.closest('#ag-editor-id p, #ag-editor-id li'); return p ? p.textContent.trim().slice(0, 16) : null }; return { length: s.toString().length, anchor: b(s.anchorNode), focus: b(s.focusNode) } })())";
            async Task Drag((int X, int Y) from, (int X, int Y) to)
            {
                await Activate(window);
                foreach (var dx in new[] { -6, -3, 0 }) { MoveTo(from.X + dx, from.Y); await Task.Delay(40); }
                await Task.Delay(100);
                Down();
                pressed = true;
                for (var k = 1; k <= 16; k++) { MoveTo(from.X + (to.X - from.X) * k / 16, from.Y + (to.Y - from.Y) * k / 16); await Task.Delay(40); }
                await Task.Delay(300);
            }
            await Drag(await Point("Paragraph P2:", 4), await Point("Paragraph P5:", 200));
            Up(); pressed = false;
            await Task.Delay(400);
            var first = JObject.Parse((string?)await Eval(state) ?? "{}");
            notes.Add($"the first selection: {first.ToString(Newtonsoft.Json.Formatting.None)}");
            Check((int)first["length"]! > 100 && ((string?)first["anchor"] ?? "").Contains("P2:"), $"a real drag selected P2 to P5 ({first})");
            await Eval(DragRecorderScript);
            await Eval("(() => { window.__dragRec.held = true; return true })()");
            await Drag(await Point("Paragraph P3:", 120), await Point("Paragraph P7:", 60));
            var during = JObject.Parse((string?)await Eval(state) ?? "{}");
            var heard = (string?)await Eval("JSON.stringify(window.__dragRec.events)") ?? "[]";
            Up(); pressed = false;
            await Eval("(() => { window.__dragRec.held = false; return true })()");
            await Task.Delay(600);
            var after = JObject.Parse((string?)await Eval(state) ?? "{}");
            notes.Add($"a press inside it and a drag to P7: during {during.ToString(Newtonsoft.Json.Formatting.None)}, after {after.ToString(Newtonsoft.Json.Formatting.None)}; heard {heard}");
            notes.Add("shot: " + Screenshot("SEL05-after"));
            var dragged = JArray.Parse(heard).Any(e => (string?)e["type"] is "dragstart" or "pointercancel");
            Check(!dragged, $"the press inside the selection did not start a drag of the text (heard {heard})");
            Check(((string?)during["anchor"] ?? "").Contains("P3:") && ((string?)during["focus"] ?? "").Contains("P7:") && (int)during["length"]! > 50, $"a new selection from P3 to P7 while the button is held ({during})");
            Check(((string?)after["anchor"] ?? "").Contains("P3:") && ((string?)after["focus"] ?? "").Contains("P7:"), $"and after the release ({after})");
            Check(((string?)(await Get(c, id))["text"] ?? "").Replace("\r", "") == text, "the document is unchanged");
        }
        finally
        {
            if (pressed) Up();
            try { await c.Call("window.setView", new { windowId, mode = "visual", sidePane = new { open = false } }); } catch { }
            try { await c.Call("document.close", new { documentId = id, discard = true }); } catch { }
        }
    }

    /// <summary>
    /// SEL06 (the user's 70b, 2026-12-17: "长距离拖动（带有滚动）松开拖动后会跳到最开始，应该保持最后的位置不动"): a long
    /// document with headings, the outline shown; a real press near the top, the mouse taken to the editor's bottom edge
    /// and held there (the page scrolls under it), then released right there. The page stays where the drag left it
    /// (the selection's far end in view) and does not go back up to the selection's start; the selection is kept. In
    /// the visual editor (outline shown, no side pane) and in source mode (held just below the editor, where
    /// CodeMirror scrolls).
    /// </summary>
    private static async Task SEL06(List<string> notes)
    {
        var lines = new List<string> { "# SEL06 a long drag let go", "" };
        for (var i = 1; i <= 400; i++)
        {
            if (i % 10 == 0) { lines.Add($"## Section {i / 10}"); lines.Add(""); }
            lines.Add($"Long paragraph Q{i}: with **bold** and *italic* words, more words to fill the line and wrap it once in the window.");
            lines.Add("");
        }
        var path = Fixture("sel06.md", string.Join("\n", lines) + "\n");
        using var c = await Session("e2e SEL06");
        var id = await Open(c, path);
        var windowId = await WindowIdOf(c, id);
        var window = await WindowOf(windowId, c);
        async Task<JToken?> Eval(string script) => (await c.Call("test.editor.eval", new { windowId, script }))["result"];
        int screenW = GetSystemMetrics(0), screenH = GetSystemMetrics(1);
        void MoveTo(int x, int y) => Send(new INPUT { type = 0, u = new InputUnion { mi = new MOUSEINPUT { dx = x * 65535 / (screenW - 1), dy = y * 65535 / (screenH - 1), dwFlags = 0x0001 | 0x8000 } } });
        SetProcessDpiAwarenessContext(new IntPtr(-4));
        var failures = new List<string>();
        var pressed = false;
        const string sample = @"JSON.stringify((() => {
            const cm = document.querySelector('.CodeMirror');
            if (cm) { const e = cm.CodeMirror; const sc = cm.querySelector('.CodeMirror-scroll'); const h = e.getCursor('head'); const hy = e.charCoords(h, 'window').top; return { length: e.getSelection().length, anchor: e.getLine(e.getCursor('anchor').line).slice(0, 22), focus: e.getLine(h.line).slice(0, 22), y: Math.round(Math.max(sc.scrollTop, scrollY)), focusShown: hy >= -5 && hy <= innerHeight } }
            const s = getSelection(); const b = n => { const e = n && (n.nodeType === 1 ? n : n.parentElement); const p = e && e.closest('#ag-editor-id p, #ag-editor-id h2'); return p ? p.textContent.trim().slice(0, 22) : null };
            let fy = null; try { const r = document.createRange(); r.setStart(s.focusNode, s.focusOffset); r.collapse(true); const rs = r.getClientRects(); fy = rs.length ? rs[0].top : (s.focusNode.nodeType === 1 ? s.focusNode : s.focusNode.parentElement).getBoundingClientRect().top } catch { }
            return { length: s.toString().length, anchor: b(s.anchorNode), focus: b(s.focusNode), y: Math.round(scrollY), focusShown: fy !== null && fy >= -5 && fy <= innerHeight };
        })())";
        try
        {
            foreach (var (label, mode, pane) in new[] { ("visual, outline shown", "visual", "outline"), ("visual, no side pane", "visual", ""), ("source mode, outline shown", "source", "outline") })
            {
                await c.Call("window.setView", new { windowId, mode, bounds = new { x = 40, y = 40, width = 1300, height = 800 }, sidePane = pane == "" ? (object)new { open = false } : new { open = true, page = pane } });
                await Task.Delay(1200);
                await Eval("(() => { scrollTo(0, 0); const s = document.querySelector('.CodeMirror-scroll'); if (s) s.scrollTop = 0; return true })()");
                await ClickEditorTextOrLine(c, windowId, window, "Long paragraph Q1:");
                await Task.Delay(300);
                var at = JObject.Parse((string?)await Eval("JSON.stringify((() => { const cm = document.querySelector('.CodeMirror'); const e = cm ? [...document.querySelectorAll('.CodeMirror-line')].find(l => l.textContent.includes('Q3:')) : [...document.querySelectorAll('#ag-editor-id .ag-paragraph-content')].find(p => p.textContent.includes('Q3:')); const r = e.getBoundingClientRect(); const box = (cm || document.documentElement).getBoundingClientRect(); return { x: Math.round(r.left + 40), y: Math.round(r.top + 10), bottom: Math.round(Math.min(innerHeight, box.bottom)) } })())") ?? "{}");
                var o = await c.Call("test.editor.screenPoint", new { windowId, x = 100, y = 100 });
                var f = await c.Call("test.editor.screenPoint", new { windowId, x = 300, y = 300 });
                double scale = ((int)f["x"]! - (int)o["x"]!) / 200.0;
                (int X, int Y) Screen(int x, int y) => ((int)Math.Round((int)o["x"]! + (x - 100) * scale), (int)Math.Round((int)o["y"]! + (y - 100) * scale));
                var press = Screen((int)at["x"]!, (int)at["y"]!);
                // (Source mode: CodeMirror scrolls only once the pointer is out of it - just below the editor there.)
                var edge = Screen((int)at["x"]! + 120, (int)at["bottom"]! + (mode == "source" ? 12 : -4));
                await Activate(window);
                foreach (var dx in new[] { -6, -3, 0 }) { MoveTo(press.X + dx, press.Y); await Task.Delay(40); }
                await Task.Delay(100);
                Send(new INPUT { type = 0, u = new InputUnion { mi = new MOUSEINPUT { dwFlags = 0x0002 } } });
                pressed = true;
                for (var k = 1; k <= 12; k++) { MoveTo(press.X + (edge.X - press.X) * k / 12, press.Y + (edge.Y - press.Y) * k / 12); await Task.Delay(30); }
                for (var k = 0; k < 30; k++) { MoveTo(edge.X + (k % 2), edge.Y); await Task.Delay(100); }
                var before = JObject.Parse((string?)await Eval(sample) ?? "{}");
                Send(new INPUT { type = 0, u = new InputUnion { mi = new MOUSEINPUT { dwFlags = 0x0004 } } });
                pressed = false;
                var after = new List<JObject>();
                foreach (var ms in new[] { 100, 400, 1500 }) { await Task.Delay(ms); after.Add(JObject.Parse((string?)await Eval(sample) ?? "{}")); }
                notes.Add($"{label}: before the release {before.ToString(Newtonsoft.Json.Formatting.None)}; after {string.Join(" ", after.Select(x => x.ToString(Newtonsoft.Json.Formatting.None)))}");
                notes.Add("shot: " + Screenshot($"SEL06-{mode}-{(pane == "" ? "none" : pane)}"));
                // (Source mode scrolls slower, held just below the editor: 914 px in one run.)
                if ((int)before["y"]! < (mode == "source" ? 600 : 1500) || (int)before["length"]! < 500) { failures.Add($"{label}: the page did not scroll under the drag ({before.ToString(Newtonsoft.Json.Formatting.None)})"); continue; }
                var moved = after.FirstOrDefault(x => Math.Abs((int)x["y"]! - (int)before["y"]!) > 100);
                if (moved != null) failures.Add($"{label}: the page moved at the release, {before["y"]} to {moved["y"]} (the selection's start is in {before["anchor"]})");
                var last = after[^1];
                if ((int)last["length"]! < (int)before["length"]! || !((string?)last["anchor"] ?? "").Contains("Q3:")) failures.Add($"{label}: the selection not kept ({last.ToString(Newtonsoft.Json.Formatting.None)})");
                if (last["focusShown"]?.Type == JTokenType.Boolean && !(bool)last["focusShown"]!) failures.Add($"{label}: the selection's end out of view after the release ({last.ToString(Newtonsoft.Json.Formatting.None)})");
            }
        }
        finally
        {
            if (pressed) Send(new INPUT { type = 0, u = new InputUnion { mi = new MOUSEINPUT { dwFlags = 0x0004 } } });
            try { await c.Call("window.setView", new { windowId, mode = "visual", sidePane = new { open = false } }); } catch { }
            try { await c.Call("document.close", new { documentId = id, discard = true }); } catch { }
        }
        Check(failures.Count == 0, string.Join("; ", failures));
    }

    // A click at a line's start in either editor: the visual one's paragraph, source mode's line.
    private static async Task ClickEditorTextOrLine(Client c, string windowId, IntPtr window, string text)
    {
        var isSource = (bool?)(await c.Call("test.editor.eval", new { windowId, script = "!!document.querySelector('.CodeMirror')" }))["result"] == true;
        if (!isSource) { await ClickEditorText(c, windowId, window, text); return; }
        await c.Call("test.editor.eval", new { windowId, script = "(() => { const e = document.querySelector('.CodeMirror').CodeMirror; for (let i = 0; i < e.lineCount(); i++) if (e.getLine(i).includes(" + Newtonsoft.Json.JsonConvert.ToString(text) + ")) { e.setCursor({ line: i, ch: 0 }); e.focus(); return true } return false })()" });
        await Activate(window);
        await c.Call("test.editor.focus", new { windowId });
        await Task.Delay(300);
    }
}
