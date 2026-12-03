using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;

/// <summary>
/// LK01: a plain click on a local link hands Windows the absolute file path in every Markdown view.
/// </summary>
internal static partial class Program
{
    private static async Task LK01(List<string> notes)
    {
        using var c = await Session("e2e LK01");
        var target = Fixture("lk01 中文 #1.md", "# LK01 B\n");
        var relative = Uri.EscapeDataString(Path.GetFileName(target));
        var fileUri = new Uri(target).AbsoluteUri;
        var drivePath = target.Replace('\\', '/').Replace("#", "%23");
        var markdown = $"# LK01 A\n\n[Relative file]({relative})\n\n[File URI]({fileUri})\n\n" +
            $"[Drive path](<{drivePath}>)\n\n[Reference file][target]\n\n[target]: {relative}\n";
        var id = await Open(c, Fixture("lk01-a.md", markdown));
        var windowId = await WindowIdOf(c, id);
        var window = await WindowOf(windowId, c);
        async Task<JArray> Opened() => (JArray)(await c.Call("test.links.opened"))["links"]!;

        try
        {
            foreach (var mode in new[] { "visual", "reading", "source" })
            {
                await c.Call("window.setView", new { windowId, mode });
                await Task.Delay(400);
                await Activate(window);
                var selector = mode == "source" ? ".CodeMirror .cm-link" : "#ag-editor-id a[href]";
                foreach (var label in new[] { "Relative file", "File URI", "Drive path", "Reference file" })
                {
                    var before = (await Opened()).Count;
                    var script = $$"""
                        (() => {
                            const link = [...document.querySelectorAll('{{selector}}')].find(x =>
                                x.textContent === '{{label}}' || x.textContent === '[{{label}}]');
                            if (!link) return null;
                            const r = link.getBoundingClientRect();
                            return { x: Math.round(r.left + r.width / 2), y: Math.round(r.top + r.height / 2), href: link.getAttribute('href') };
                        })()
                        """;
                    var at = (await c.Call("test.editor.eval", new { windowId, script }))["result"];
                    Check(at?.Type == JTokenType.Object, $"{mode}: {label} is on the page");
                    var screen = await c.Call("test.editor.screenPoint", new { windowId, x = (int)at!["x"]!, y = (int)at["y"]! });
                    SetProcessDpiAwarenessContext(new IntPtr(-4));
                    SetCursorPos((int)screen["x"]!, (int)screen["y"]!);
                    await Task.Delay(50);
                    Send(new INPUT { type = 0, u = new InputUnion { mi = new MOUSEINPUT { dwFlags = 0x0002 } } });
                    await Task.Delay(50);
                    Send(new INPUT { type = 0, u = new InputUnion { mi = new MOUSEINPUT { dwFlags = 0x0004 } } });
                    var opened = await Opened();
                    for (var attempt = 0; attempt < 50 && opened.Count == before; attempt++)
                    {
                        await Task.Delay(100);
                        opened = await Opened();
                    }
                    Check(opened.Count == before + 1 &&
                        string.Equals((string?)opened[before], target, StringComparison.OrdinalIgnoreCase),
                        $"{mode}: {label} ({(string?)at["href"]}) passed the absolute path to Windows once; received {opened.Count - before}");
                }
                notes.Add($"{mode}: all four link forms reached the shell with the target path");
            }
        }
        finally
        {
            await c.Call("window.setView", new { windowId, mode = "visual" });
        }
    }
}
