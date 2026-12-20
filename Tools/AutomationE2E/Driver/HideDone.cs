using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;

/// <summary>
/// HD01 (the user's 18, 2026-11-20): View > Hide Done Items, turned on in the real menu: in reading mode the items struck
/// through whole and the ticked tasks are folded, each run one line that a real click opens; an ordered list keeps its
/// numbers; a paragraph with a few words struck stays; the text is never changed. Off again, nothing is hidden.
/// </summary>
internal static partial class Program
{
    private static async Task HD01(List<string> notes)
    {
        const string original = "# HD01\n\n1. one\n2. ~~two~~\n3. ~~three~~\n4. four\n\n- [x] done task\n- [ ] open task\n\nSome ~~partly~~ struck.\n";
        using var c = await Session("e2e HD01");
        var id = await Open(c, Fixture("hd01.md", original));
        var windowId = await WindowIdOf(c, id);
        var window = await WindowOf(windowId, c);
        // Each block by its own text: its height and the line standing for its run, as the page draws them.
        async Task<JObject> Shown()
        {
            var r = (string?)(await c.Call("test.editor.eval", new { windowId, script = @"JSON.stringify((() => {
                const own = el => { const c = el.cloneNode(true); c.querySelectorAll('ul, ol, .ag-hide').forEach(x => x.remove()); return [...c.querySelectorAll('.ag-paragraph-content')].map(p => p.textContent).join('').trim(); };
                const out = {};
                for (const el of document.querySelectorAll('#ag-editor-id li, #ag-editor-id p:not(li p)'))
                    out[own(el)] = { height: Math.round(el.getBoundingClientRect().height), run: el.dataset.hiddenRun || null };
                return out; })())" }))["result"];
            return JObject.Parse(r ?? "{}");
        }
        static int Height(JObject s, string key) => (int?)s[key]?["height"] ?? -1;
        static string? Run(JObject s, string key) => (string?)s[key]?["run"];
        try
        {
            await c.Call("window.setView", new { windowId, mode = "visual", bounds = new { x = 40, y = 40, width = 1300, height = 850 } });
            await Task.Delay(800);
            Check(await c.Call("test.settings.get", new { windowId, name = "HideDone" }) is { } off && (bool?)off["value"] == false, "the switch starts off");

            // View > Hide Done Items, by the real menu; then reading mode.
            await InvokeMenuBarItem(window, "HideDoneItem");
            await Task.Delay(400);
            // Right after the scratchpad's cases the switch stayed off (816, 817, 825): what the menu did, and who had the
            // keyboard.
            notes.Add($"the menu: {lastMenuBarItemSkipped ?? "the entry clicked"} at {lastPopupClick}; in front {(GetForegroundWindow() == window ? "the window" : GetForegroundWindow().ToString())}");
            Check((bool?)(await c.Call("test.settings.get", new { windowId, name = "HideDone" }))["value"] == true, "View > Hide Done Items turns the switch on");
            await c.Call("test.settings.set", new { windowId, name = "ReadOnly", value = true });
            JObject s = new();
            await Eventually(async () => Run(s = await Shown(), "two") != null, 5000, 200);
            notes.Add("reading mode: " + s.ToString(Newtonsoft.Json.Formatting.None));
            Check(Run(s, "two") is { } line && line.Contains('2') && Height(s, "three") == 0, "two struck items in a row: one line for both (\"" + Run(s, "two") + "\"), the second of no height");
            Check(Height(s, "one") > 0 && Height(s, "four") > 0, "the items around stay");
            Check(Run(s, "done task") != null && Height(s, "open task") > 0, "a ticked task folded, an open one shown");
            Check(Height(s, "Some partly struck.") > 0 && Run(s, "Some partly struck.") == null, "a paragraph with a few words struck stays");
            notes.Add("shot, reading mode folded: " + Screenshot("HD01-1-reading-folded"));

            // A real click on the line opens its run.
            // The line's box, and what the page has at the point clicked (run 687: the click came to the editor itself).
            var at = (await c.Call("test.editor.eval", new { windowId, script = "(() => { const li = [...document.querySelectorAll('#ag-editor-id li')].find(l => l.dataset.hiddenRun && l.textContent.includes('two')); const r = li.getBoundingClientRect(); const x = Math.round(r.left + 20), y = Math.round(r.top + r.height / 2); const e = document.elementFromPoint(x, y); return { x, y, box: [Math.round(r.left), Math.round(r.top), Math.round(r.width), Math.round(r.height)], there: e ? e.tagName + '#' + e.id + '.' + String(e.className).slice(0, 30) : null } })()" }))["result"]!;
            notes.Add("the line: " + at.ToString(Newtonsoft.Json.Formatting.None));
            var screen = await c.Call("test.editor.screenPoint", new { windowId, x = (int)at["x"]!, y = (int)at["y"]! });
            // Click takes the point on the screen as it is: the window's place taken off it, the click landed 40 px up and
            // left of the line (runs 686-691, the page got it at 102,92 for 142,132).
            SetProcessDpiAwarenessContext(new IntPtr(-4));
            // What the page gets of the click (run 686: a real click there did not open the run).
            await c.Call("test.editor.eval", new { windowId, script = "(() => { window.__hd01 = []; for (const t of ['pointerdown', 'mousedown', 'click']) document.addEventListener(t, e => window.__hd01.push(t + ' ' + e.target.tagName + '#' + (e.target.id || '') + '.' + String(e.target.className || '').slice(0, 40) + ' at ' + e.clientX + ',' + e.clientY), true); return true })()" });
            await Click(window, (int)screen["x"]!, (int)screen["y"]!);
            await Eventually(async () => Height(s = await Shown(), "three") > 0, 4000, 200);
            notes.Add($"clicked at page {at.ToString(Newtonsoft.Json.Formatting.None)}, screen {screen.ToString(Newtonsoft.Json.Formatting.None)}: the page got {(string?)(await c.Call("test.editor.eval", new { windowId, script = "JSON.stringify(window.__hd01 || [])" }))["result"]}");
            notes.Add("shot, after the click (opened, with its line to fold it again): " + Screenshot("HD01-2-opened"));
            Check(Height(s, "two") > 0 && Height(s, "three") > 0, "clicked, the run opens");
            Check(Run(s, "done task") != null, "the other runs stay folded");

            // Opened for a while (the user, 2026-11-21): a real click elsewhere ("four") folds it again.
            var four = (await c.Call("test.editor.eval", new { windowId, script = "(() => { const e = [...document.querySelectorAll('#ag-editor-id .ag-paragraph-content')].find(x => x.textContent.includes('four')); const r = e.getBoundingClientRect(); return { x: Math.round(r.left + 6), y: Math.round(r.top + r.height / 2) } })()" }))["result"]!;
            var point = await c.Call("test.editor.screenPoint", new { windowId, x = (int)four["x"]!, y = (int)four["y"]! });
            await Click(window, (int)point["x"]!, (int)point["y"]!);
            await Eventually(async () => Height(s = await Shown(), "three") == 0, 4000, 200);
            Check(Run(s, "two") != null && Height(s, "three") == 0, "a click elsewhere folds the run again");

            // The text never changed. The visual editor folds too (the caret elsewhere); off again, nothing hidden.
            Check((string)(await Get(c, id))["text"]! == original, "the text is unchanged");
            await c.Call("test.settings.set", new { windowId, name = "ReadOnly", value = false });
            await Task.Delay(800);
            notes.Add("shot, the visual editor folded: " + Screenshot("HD01-3-visual-folded"));
            await InvokeMenuBarItem(window, "HideDoneItem");
            notes.Add($"the menu again: {lastMenuBarItemSkipped ?? "the entry clicked"} at {lastPopupClick}");
            await c.Call("test.settings.set", new { windowId, name = "ReadOnly", value = true });
            await Task.Delay(800);
            s = await Shown();
            Check(Run(s, "done task") == null && Height(s, "done task") > 0, "the switch off: nothing hidden in reading mode");
        }
        finally
        {
            try { await c.Call("test.settings.set", new { windowId, name = "HideDone", value = false }); } catch { }
            try { await c.Call("test.settings.set", new { windowId, name = "ReadOnly", value = false }); } catch { }
            try { await c.Call("document.close", new { documentId = id, discard = true }); } catch { }
        }
    }

    /// <summary>
    /// HD02 (the user's 77, 2026-12-20): the line of a folded run ("2 hidden · Show") follows the interface language. Hide
    /// Done Items on, a run folded in reading mode and in the visual editor; the language changed in Settings > General by
    /// its list, picked with the mouse; back to the document, the line is in the new language in both - it stayed in the
    /// language the window started in.
    /// </summary>
    private static async Task HD02(List<string> notes)
    {
        const string original = "# HD02\n\n- one\n- ~~two~~\n- ~~three~~\n- four\n";
        using var c = await Session("e2e HD02");
        var id = await Open(c, Fixture("hd02.md", original));
        var windowId = await WindowIdOf(c, id);
        var window = await WindowOf(windowId, c);
        var language = (string)(await c.Call("test.settings.get", new { windowId, name = "Language" }))["value"]!;
        async Task<string?> Line() => (string?)(await c.Call("test.editor.eval", new { windowId, script =
            "(() => { const li = [...document.querySelectorAll('#ag-editor-id li')].find(l => l.dataset.hiddenRun); return li ? li.dataset.hiddenRun : null })()" }))["result"];
        try
        {
            await c.Call("window.setView", new { windowId, mode = "visual", bounds = new { x = 40, y = 40, width = 1300, height = 850 } });
            await Task.Delay(800);
            await c.Call("test.settings.set", new { windowId, name = "HideDone", value = true });
            await c.Call("test.settings.set", new { windowId, name = "ReadOnly", value = true });
            string? before = null;
            await Eventually(async () => (before = await Line()) != null, 5000, 200);
            notes.Add($"language {language}; the line before: \"{before}\"");
            Check(before != null && before.Contains('2'), "reading mode: the two struck items fold into one line");
            // To the other of English and Chinese, whichever the line is not in now.
            var chinese = before!.Contains("已隐藏");
            var (target, targetName, expected) = chinese ? ("en", "English", "2 hidden · Show") : ("zh-Hans", "中文 (简体)", "已隐藏 2 项 · 显示");

            // Settings > General, the language's list opened with a click and the language clicked in it.
            await c.Call("test.window.navigate", new { windowId, route = "Settings/General" });
            var box = await WaitFor(window, "LanguageComboBox", 8000);
            // Scrolled to, as a reader scrolls to it: General is taller than the window, and the list is near its end
            // (run 1307 clicked below the window).
            if (box.TryGetCurrentPattern(System.Windows.Automation.ScrollItemPattern.Pattern, out var scroll))
                try { ((System.Windows.Automation.ScrollItemPattern)scroll).ScrollIntoView(); } catch (InvalidOperationException) { }
            await Task.Delay(600);
            notes.Add($"the language list at {box.Current.BoundingRectangle}");
            await Click(window, box);
            await Task.Delay(600);
            System.Windows.Automation.AutomationElement? item = null;
            var offered = new List<string>();
            for (var i = 0; i < 15 && item == null; i++)
            {
                var items = System.Windows.Automation.AutomationElement.RootElement.FindAll(System.Windows.Automation.TreeScope.Children,
                        new System.Windows.Automation.PropertyCondition(System.Windows.Automation.AutomationElement.ProcessIdProperty, hostPid))
                    .Cast<System.Windows.Automation.AutomationElement>()
                    .SelectMany(w => Deep.All(w, new System.Windows.Automation.PropertyCondition(System.Windows.Automation.AutomationElement.ControlTypeProperty, System.Windows.Automation.ControlType.ListItem)))
                    .ToList();
                offered = items.Select(Deep.Name).ToList();
                item = items.FirstOrDefault(e => Deep.Name(e) is var n && (n == target || n == targetName));
                if (item == null) await Task.Delay(200);
            }
            notes.Add("the list offers: " + string.Join(", ", offered.Take(6)));
            Check(item != null, $"the language list offers {targetName}");
            await ClickInPopup(window, item!);
            await Eventually(async () => (string?)(await c.Call("test.settings.get", new { windowId, name = "Language" }))["value"] == target, 5000, 200);
            Check((string?)(await c.Call("test.settings.get", new { windowId, name = "Language" }))["value"] == target, $"the click sets the language to {target}");
            await Task.Delay(1500);

            // Back to the document.
            await c.Call("test.window.navigate", new { windowId, route = "Main" });
            string? after = null;
            await Eventually(async () => (after = await Line()) == expected, 6000, 200);
            notes.Add($"reading mode, the line after: \"{after}\"");
            notes.Add("shot, reading mode after the change: " + Screenshot("HD02-1-reading"));
            Check(after == expected, $"reading mode: the folded run's line is in the new language (\"{expected}\"), not \"{after}\"");

            await c.Call("test.settings.set", new { windowId, name = "ReadOnly", value = false });
            await c.Call("document.focus", new { documentId = id });
            await Eventually(async () => (after = await Line()) == expected, 6000, 200);
            notes.Add($"visual editor, the line: \"{after}\"");
            Check(after == expected, $"the visual editor: the line is in the new language too, not \"{after}\"");
            Check((string)(await Get(c, id))["text"]! == original, "the text is unchanged");
        }
        finally
        {
            try { await c.Call("test.settings.set", new { windowId, name = "Language", value = language }); await Task.Delay(1500); } catch { }
            try { await c.Call("test.window.navigate", new { windowId, route = "Main" }); } catch { }
            try { await c.Call("test.settings.set", new { windowId, name = "HideDone", value = false }); } catch { }
            try { await c.Call("test.settings.set", new { windowId, name = "ReadOnly", value = false }); } catch { }
            try { await c.Call("document.close", new { documentId = id, discard = true }); } catch { }
        }
    }
}
