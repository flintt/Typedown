using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;

/// <summary>
/// LK01: a link to another Markdown file, clicked in reading mode, opens it the way the settings say: with "open files
/// in a new tab" on (the default), as a tab of the same window, not in a window of its own.
/// LK02: a link to a file on this computer, written four ways - a relative path as an address ("lk02%20%E4%B8%AD...%231.pdf"),
/// a drive's path, a file:/// address, a reference link - goes to Windows as the file's absolute path: with Ctrl+click in
/// the visual editor (a plain click there places the caret and opens nothing) and with a plain click in reading mode
/// (from flintt/Typedown#8: the relative path was not decoded, the drive's path and the file:/// address had no href, and
/// the click did nothing).
/// LK03: a link to a file that is not there says so; a link to a program or a script asks first - Cancel runs nothing,
/// Open hands it over; a link to a folder opens it.
/// LK04 (the audit of 2026-12-23, M2): a web link opens at once; a link of another kind (tel:) shows its whole address
/// and asks first - Cancel hands nothing over, Open hands it over; and the page asking for a link to be opened with no
/// click or key just before (a script in the page) is asked about too, not opened.
/// The test host opens nothing: what would have opened is kept (test.links.opened).
/// </summary>
internal static partial class Program
{
    private static async Task LK01(List<string> notes)
    {
        using var c = await Session("e2e LK01");
        var target = Fixture("lk01-b.md", "# LK01 B\n\nthe linked file\n");
        var id = await Open(c, Fixture("lk01-a.md", "# LK01 A\n\n[go to b](lk01-b.md)\n"));
        var windowId = await WindowIdOf(c, id);
        var window = await WindowOf(windowId, c);
        var windowsBefore = ((JArray)(await c.Call("window.list"))["windows"]!).Count;
        await c.Call("window.setView", new { windowId, mode = "reading" });
        await Task.Delay(1500);
        await Activate(window);
        var at = (await c.Call("test.editor.eval", new { windowId, script = "(() => { const a = [...document.querySelectorAll('#ag-editor-id a')].find(x => (x.getAttribute('href') || '').endsWith('lk01-b.md')); if (!a) return null; const r = a.getBoundingClientRect(); return { x: Math.round(r.left + r.width / 2), y: Math.round(r.top + r.height / 2) } })()" }))["result"];
        Check(at != null && at.Type == JTokenType.Object, "the link is on the page");
        var screen = await c.Call("test.editor.screenPoint", new { windowId, x = (int)at!["x"]!, y = (int)at["y"]! });
        SetProcessDpiAwarenessContext(new IntPtr(-4));
        SetCursorPos((int)screen["x"]!, (int)screen["y"]!);
        await Task.Delay(150);
        Send(new INPUT { type = 0, u = new InputUnion { mi = new MOUSEINPUT { dwFlags = 0x0002 } } });
        await Task.Delay(60);
        Send(new INPUT { type = 0, u = new InputUnion { mi = new MOUSEINPUT { dwFlags = 0x0004 } } });
        string? opened = null; var windowsAfter = windowsBefore;
        for (var i = 0; i < 40 && opened == null; i++)
        {
            await Task.Delay(150);
            var all = (JArray)(await c.Call("window.list"))["windows"]!;
            windowsAfter = all.Count;
            foreach (var w in all)
                if (((JArray)(await c.Call("document.list", new { windowId = (string)w["windowId"]! }))["documents"]!).Any(d => string.Equals((string?)d["path"], target, StringComparison.OrdinalIgnoreCase)))
                    opened = (string)w["windowId"]!;
        }
        notes.Add($"windows {windowsBefore} -> {windowsAfter}; the linked file is in {(opened == null ? "no window" : opened == windowId ? "the same window" : "another window")}");
        try
        {
            Check(opened != null, "the linked file opened");
            Check(opened == windowId && windowsAfter == windowsBefore, "it opened as a tab of the same window, not in a new window");
        }
        finally
        {
            await c.Call("window.setView", new { windowId, mode = "visual" });
            if (opened != null && opened != windowId) PostMessage(await WindowOf(opened, c), 0x0010, IntPtr.Zero, IntPtr.Zero);
        }
    }

    private static async Task<List<string>> LinksOpened(Client c) =>
        ((JArray)(await c.Call("test.links.opened"))["links"]!).Select(x => (string)x!).ToList();

    /// <summary>The link whose text is <paramref name="label"/> clicked with the real mouse (Ctrl held when asked): its href.</summary>
    private static Task<string?> ClickLink(Client c, string windowId, string label, bool ctrl) =>
        ClickIn(c, windowId, "#ag-editor-id a", label, ctrl);

    /// <summary>The element of <paramref name="selector"/> whose text is <paramref name="text"/>, clicked near its start: its href.</summary>
    private static async Task<string?> ClickIn(Client c, string windowId, string selector, string text, bool ctrl)
    {
        var script = "(() => { const a = [...document.querySelectorAll('" + selector + "')].find(x => x.textContent.trim() === " + JToken.FromObject(text).ToString(Newtonsoft.Json.Formatting.None) +
            "); if (!a) return null; a.scrollIntoView({ block: 'center' }); const r = a.getBoundingClientRect(); return { x: Math.round(r.left + Math.min(8, r.width / 2)), y: Math.round(r.top + r.height / 2), href: a.getAttribute('href') } })()";
        var at = (await c.Call("test.editor.eval", new { windowId, script }))["result"];
        Check(at?.Type == JTokenType.Object, $"\"{text}\" is on the page");
        var screen = await c.Call("test.editor.screenPoint", new { windowId, x = (int)at!["x"]!, y = (int)at["y"]! });
        SetProcessDpiAwarenessContext(new IntPtr(-4));
        SetCursorPos((int)screen["x"]!, (int)screen["y"]!);
        await Task.Delay(120);
        if (ctrl) { Send(Key(0x11, false)); await Task.Delay(50); }
        try
        {
            Send(new INPUT { type = 0, u = new InputUnion { mi = new MOUSEINPUT { dwFlags = 0x0002 } } });
            await Task.Delay(50);
            Send(new INPUT { type = 0, u = new InputUnion { mi = new MOUSEINPUT { dwFlags = 0x0004 } } });
            await Task.Delay(50);
        }
        finally { if (ctrl) Send(Key(0x11, true)); }
        return (string?)at["href"];
    }

    /// <summary>What was handed over since <paramref name="before"/> links had been, waiting up to <paramref name="ms"/> for one.</summary>
    private static async Task<List<string>> OpenedSince(Client c, int before, int ms = 3000)
    {
        var all = await LinksOpened(c);
        for (var waited = 0; waited < ms && all.Count == before; waited += 100)
        {
            await Task.Delay(100);
            all = await LinksOpened(c);
        }
        return all.Skip(before).ToList();
    }

    private static async Task LK02(List<string> notes)
    {
        using var c = await Session("e2e LK02");
        var target = Fixture("lk02 中文 #1.pdf", "not a real pdf");
        Directory.CreateDirectory(Path.Combine(Path.GetDirectoryName(target)!, "lk02 sub"));
        var referenced = Fixture(Path.Combine("lk02 sub", "lk02 ref.pdf"), "not a real pdf");
        var relative = Uri.EscapeDataString(Path.GetFileName(target));
        var markdown = $"# LK02\n\n[Relative file]({relative})\n\n[Drive path](<{target.Replace('\\', '/').Replace("#", "%23")}>)\n\n" +
            $"[File address]({new Uri(target).AbsoluteUri})\n\n[Reference file][target]\n\nlast line\n\n[target]: lk02%20sub/lk02%20ref.pdf\n";
        var id = await Open(c, Fixture("lk02.md", markdown));
        var windowId = await WindowIdOf(c, id);
        var window = await WindowOf(windowId, c);
        var forms = new (string Label, string Path)[] { ("Relative file", target), ("Drive path", target), ("File address", target), ("Reference file", referenced) };
        try
        {
            foreach (var mode in new[] { "visual", "reading" })
            {
                await c.Call("window.setView", new { windowId, mode });
                await Task.Delay(800);
                await Activate(window);
                foreach (var (label, path) in forms)
                {
                    if (mode == "visual")
                    {
                        // A plain click while editing: the caret goes into the link, nothing opens.
                        var count = (await LinksOpened(c)).Count;
                        await ClickLink(c, windowId, label, ctrl: false);
                        var plain = await OpenedSince(c, count, 1200);
                        var caret = (string?)(await c.Call("test.editor.eval", new { windowId, script = "(() => { const s = getSelection(); const n = s && s.anchorNode; const e = n && (n.nodeType === 1 ? n : n.parentElement); const b = e && e.closest('#ag-editor-id .ag-paragraph'); return b ? b.textContent : null })()" }))["result"];
                        Check(plain.Count == 0, $"visual: a plain click on \"{label}\" opens nothing (got {string.Join(", ", plain)})");
                        Check(caret != null && caret.Contains(label), $"visual: a plain click on \"{label}\" puts the caret in its paragraph (caret in: {caret ?? "nothing"})");
                        // The caret away from the link, so the next click finds the link drawn, not its Markdown.
                        await ClickIn(c, windowId, "#ag-editor-id .ag-paragraph", "last line", ctrl: false);
                        await Task.Delay(400);
                    }
                    var before = (await LinksOpened(c)).Count;
                    var href = await ClickLink(c, windowId, label, ctrl: mode == "visual");
                    var got = await OpenedSince(c, before);
                    notes.Add($"{mode} {label} ({href}) -> {string.Join(" | ", got)}");
                    Check(got.Count == 1 && string.Equals(got[0], path, StringComparison.OrdinalIgnoreCase),
                        $"{mode}: {(mode == "visual" ? "Ctrl+click" : "a click")} on \"{label}\" ({href}) hands {path} to Windows once (got {string.Join(", ", got)})");
                }
            }
        }
        finally
        {
            await c.Call("window.setView", new { windowId, mode = "visual" });
            try { await c.Call("test.dialogs.dismiss"); } catch { }
        }
    }

    private static async Task LK03(List<string> notes)
    {
        using var c = await Session("e2e LK03");
        var program = Fixture("lk03 tool.cmd", "@echo LK03 must never run\r\n");
        var folder = Path.Combine(Path.GetDirectoryName(program)!, "lk03 folder");
        Directory.CreateDirectory(folder);
        var missing = Path.Combine(Path.GetDirectoryName(program)!, "lk03 gone away.pdf");
        if (File.Exists(missing)) File.Delete(missing);
        var markdown = "# LK03\n\n[Missing file](lk03%20gone%20away.pdf)\n\n[The tool](lk03%20tool.cmd)\n\n[The folder](lk03%20folder)\n";
        var id = await Open(c, Fixture("lk03.md", markdown));
        var windowId = await WindowIdOf(c, id);
        var window = await WindowOf(windowId, c);
        async Task<JToken?> Dialog()
        {
            JToken? seen = null;
            await Eventually(async () => { try { seen = await c.Call("test.dialog.press", new { windowId, button = "none" }); return true; } catch { return false; } }, 3000, 100);
            return seen;
        }
        try
        {
            await c.Call("window.setView", new { windowId, mode = "reading" });
            await Task.Delay(800);
            await Activate(window);

            var before = (await LinksOpened(c)).Count;
            await ClickLink(c, windowId, "Missing file", ctrl: false);
            var said = await Dialog();
            notes.Add($"missing: {said?.ToString(Newtonsoft.Json.Formatting.None)}");
            Check(said != null && string.Equals((string?)said["content"], missing, StringComparison.OrdinalIgnoreCase),
                $"a link to a file that is not there says so, with where it was looked for ({said?.ToString(Newtonsoft.Json.Formatting.None) ?? "no dialog"})");
            if (said != null) await c.Call("test.dialog.press", new { windowId, button = "close" });
            Check((await OpenedSince(c, before, 500)).Count == 0, "and nothing is handed to Windows");

            for (var round = 0; round < 2; round++)
            {
                var open = round == 1;
                before = (await LinksOpened(c)).Count;
                await ClickLink(c, windowId, "The tool", ctrl: false);
                var asked = await Dialog();
                notes.Add($"program ({(open ? "Open" : "Cancel")}): {asked?.ToString(Newtonsoft.Json.Formatting.None)}");
                Check(asked != null, "a link to a program asks first");
                Check(((string?)asked!["title"] ?? "").Contains("lk03 tool.cmd") && ((string?)asked["content"] ?? "").Contains(program),
                    "the question names the program and its path");
                Check((string?)asked["defaultButton"] == "close", $"Cancel is the default (default: {asked["defaultButton"]})");
                Check((await LinksOpened(c)).Count == before, "nothing is handed over while it asks");
                await c.Call("test.dialog.press", new { windowId, button = open ? "primary" : "close" });
                var got = await OpenedSince(c, before, open ? 3000 : 1000);
                if (open)
                    Check(got.Count == 1 && string.Equals(got[0], program, StringComparison.OrdinalIgnoreCase), $"Open hands the program to Windows (got {string.Join(", ", got)})");
                else
                    Check(got.Count == 0, $"Cancel runs nothing (got {string.Join(", ", got)})");
            }

            before = (await LinksOpened(c)).Count;
            await ClickLink(c, windowId, "The folder", ctrl: false);
            var shown = await OpenedSince(c, before);
            Check(shown.Count == 1 && string.Equals(shown[0].TrimEnd('\\'), folder, StringComparison.OrdinalIgnoreCase), $"a link to a folder opens it (got {string.Join(", ", shown)})");
        }
        finally
        {
            try { await c.Call("test.dialogs.dismiss"); } catch { }
            await c.Call("window.setView", new { windowId, mode = "visual" });
        }
    }

    private static async Task LK04(List<string> notes)
    {
        using var c = await Session("e2e LK04");
        const string web = "https://lk04.invalid/page", phone = "tel:+15550104", unasked = "https://lk04-noclick.invalid/";
        var markdown = $"# LK04\n\n[Web link]({web})\n\n[Phone link]({phone})\n\nlast line\n";
        var id = await Open(c, Fixture("lk04.md", markdown));
        var windowId = await WindowIdOf(c, id);
        var window = await WindowOf(windowId, c);
        async Task<JToken?> Dialog(int ms = 3000)
        {
            JToken? seen = null;
            await Eventually(async () => { try { seen = await c.Call("test.dialog.press", new { windowId, button = "none" }); return true; } catch { return false; } }, ms, 100);
            return seen;
        }
        try
        {
            await c.Call("window.setView", new { windowId, mode = "reading" });
            await Task.Delay(800);
            await Activate(window);

            // A web link: no question, handed over once.
            var before = (await LinksOpened(c)).Count;
            await ClickLink(c, windowId, "Web link", ctrl: false);
            var got = await OpenedSince(c, before);
            notes.Add($"web: {string.Join(" | ", got)}");
            Check(got.Count == 1 && got[0] == web, $"a click on a web link hands it over at once (got {string.Join(", ", got)})");
            Check(await Dialog(500) == null, "with no question");

            // Another kind of address: asked about, with the whole address shown.
            for (var round = 0; round < 2; round++)
            {
                var open = round == 1;
                before = (await LinksOpened(c)).Count;
                await ClickLink(c, windowId, "Phone link", ctrl: false);
                var asked = await Dialog();
                notes.Add($"tel ({(open ? "Open" : "Cancel")}): {asked?.ToString(Newtonsoft.Json.Formatting.None) ?? "no dialog"}; handed over: {string.Join(" | ", (await LinksOpened(c)).Skip(before))}");
                Check(asked != null, "a tel: link asks first");
                Check(((string?)asked!["content"] ?? "").Contains(phone), "the question shows the whole address");
                Check((string?)asked["defaultButton"] == "close", $"Cancel is the default (default: {asked["defaultButton"]})");
                Check((await LinksOpened(c)).Count == before, "nothing is handed over while it asks");
                await c.Call("test.dialog.press", new { windowId, button = open ? "primary" : "close" });
                got = await OpenedSince(c, before, open ? 3000 : 1000);
                if (open)
                    Check(got.Count == 1 && got[0] == phone, $"Open hands it over (got {string.Join(", ", got)})");
                else
                    Check(got.Count == 0, $"Cancel hands nothing over (got {string.Join(", ", got)})");
            }

            // The page asking with no click or key before it: a web address, which a click opens at once, is asked about.
            await Task.Delay(3000);
            before = (await LinksOpened(c)).Count;
            await c.Call("test.editor.eval", new { windowId, script = "window.chrome.webview.postMessage(JSON.stringify({type:'invoke',id:'lk04-noclick',name:'OpenNewWindow',args:'" + unasked + "'})), true" });
            var noClick = await Dialog();
            notes.Add($"no click: {noClick?.ToString(Newtonsoft.Json.Formatting.None) ?? "no dialog"}; handed over: {string.Join(" | ", (await LinksOpened(c)).Skip(before))}");
            Check((await LinksOpened(c)).Count == before, "a link the page asks for with no click or key is not handed over");
            Check(noClick != null && ((string?)noClick["content"] ?? "").Contains(unasked), "it is asked about, with its address");
            if (noClick != null) await c.Call("test.dialog.press", new { windowId, button = "close" });
            Check((await OpenedSince(c, before, 800)).Count == 0, "and Cancel hands nothing over");
        }
        finally
        {
            try { await c.Call("test.dialogs.dismiss"); } catch { }
            await c.Call("window.setView", new { windowId, mode = "visual" });
        }
    }
}
