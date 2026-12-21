using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using UIA = System.Windows.Automation;

/// <summary>
/// SX01: Settings > Editor > Superscript and subscript (a Store review, todo F07). Off (the default), ^2^ and ~2~ are text;
/// the switch on the settings page turned on, the document shows them raised and lowered, and an HTML export has
/// &lt;sup&gt; and &lt;sub&gt;; ~~text~~ is strikethrough either way. Turned off with the document shown (the setting
/// changed while it is there), they are text again at once. The document's text is the file's throughout.
/// DE01: Settings > General > Default Markdown editor (todo F23): its button opens Windows' Default apps settings; the
/// Settings window is closed again at the end.
/// </summary>
internal static partial class Program
{
    private static async Task SX01(List<string> notes)
    {
        const string source = "# SX01\n\nWater is H~2~O and E = mc^2^.\n\n~~struck~~ and 1~6 stay.\n\nEnd.\n";
        using var c = await Session("e2e SX01");
        var path = Fixture("sx01.md", source);
        var id = await Open(c, path);
        var windowId = await WindowIdOf(c, id);
        var window = await WindowOf(windowId, c);
        var before = (bool)(await c.Call("test.settings.get", new { windowId, name = "SuperSubScript" }))["value"]!;
        const string lookScript = "(() => { const r = document.querySelector('#ag-editor-id'); return { sup: [...r.querySelectorAll('sup')].map(e => e.textContent), sub: [...r.querySelectorAll('sub')].map(e => e.textContent), del: r.querySelectorAll('del').length } })()";
        async Task<(string[] sup, string[] sub, int del)> Look()
        {
            var r = (await c.Call("test.editor.eval", new { windowId, script = lookScript }))["result"]!;
            return (r["sup"]!.Select(x => (string)x!).ToArray(), r["sub"]!.Select(x => (string)x!).ToArray(), (int)r["del"]!);
        }
        string Show((string[] sup, string[] sub, int del) s) => $"sup [{string.Join(",", s.sup)}], sub [{string.Join(",", s.sub)}], del {s.del}";
        async Task<string> Export(string name)
        {
            var file = Path.Combine(testRoot, name);
            if (File.Exists(file)) File.Delete(file);
            await c.Call("test.export.run", new { windowId, type = "html", path = file });
            for (var i = 0; i < 75 && !File.Exists(file); i++) await Task.Delay(200);
            await Task.Delay(500);
            return File.Exists(file) ? File.ReadAllText(file) : throw new CaseFailed($"the export {name} was not written");
        }
        // The switch on Settings > Editor, as a reader turns it; back to the document after.
        async Task Toggle(bool on)
        {
            await c.Call("test.window.navigate", new { windowId, route = "Settings" });
            await Task.Delay(1500);
            await Activate(window);
            var root = UIA.AutomationElement.FromHandle(window);
            var nav = Deep.First(root, new UIA.PropertyCondition(UIA.AutomationElement.AutomationIdProperty, "SettingsNavEditor")) ?? throw new CaseFailed("no Editor item on the settings page");
            if (nav.TryGetCurrentPattern(UIA.SelectionItemPattern.Pattern, out var select)) ((UIA.SelectionItemPattern)select).Select();
            else ((UIA.InvokePattern)nav.GetCurrentPattern(UIA.InvokePattern.Pattern)).Invoke();
            await Task.Delay(1500);
            var toggle = Deep.First(root, new UIA.PropertyCondition(UIA.AutomationElement.AutomationIdProperty, "SuperSubScriptToggle")) ?? throw new CaseFailed("no \"Superscript and subscript\" switch on the Editor settings");
            var pattern = (UIA.TogglePattern)toggle.GetCurrentPattern(UIA.TogglePattern.Pattern);
            if ((pattern.Current.ToggleState == UIA.ToggleState.On) != on) pattern.Toggle();
            await Task.Delay(300);
            Check((bool)(await c.Call("test.settings.get", new { windowId, name = "SuperSubScript" }))["value"]! == on, $"the switch turns the setting {(on ? "on" : "off")}");
            await c.Call("test.window.navigate", new { windowId, route = "Main" });
            await WaitUntilDrawn(c, windowId, id, "End.");
        }
        try
        {
            await c.Call("test.settings.set", new { windowId, name = "SuperSubScript", value = false });
            await WaitUntilDrawn(c, windowId, id, "End.");
            await Task.Delay(500);
            var off = await Look();
            var htmlOff = await Export("sx01-off.html");
            notes.Add("off: " + Show(off));
            Check(off.sup.Length == 0 && off.sub.Length == 0 && off.del == 1, $"off (the default), ^2^ and ~2~ are text, ~~struck~~ strikethrough ({Show(off)})");
            Check(!htmlOff.Contains("<sup>2</sup>") && !htmlOff.Contains("<sub>2</sub>") && htmlOff.Contains("<del>struck</del>"), "off, the HTML export has them as text too");

            await Toggle(true);
            (string[] sup, string[] sub, int del) on = (Array.Empty<string>(), Array.Empty<string>(), 0);
            await Eventually(async () => { on = await Look(); return on.sup.Length == 1 && on.sub.Length == 1; }, 10000, 200);
            var htmlOn = await Export("sx01-on.html");
            notes.Add("on (the switch): " + Show(on));
            Check(on.sup.SequenceEqual(new[] { "2" }) && on.sub.SequenceEqual(new[] { "2" }) && on.del == 1, $"turned on with the switch, ^2^ is raised and ~2~ lowered, ~~struck~~ still strikethrough, 1~6 text ({Show(on)})");
            Check(htmlOn.Contains("<sup>2</sup>") && htmlOn.Contains("<sub>2</sub>") && htmlOn.Contains("<del>struck</del>"), "on, the HTML export has <sup> and <sub> as the editor shows them");

            // Turned off with the document shown: drawn again at once.
            await c.Call("test.settings.set", new { windowId, name = "SuperSubScript", value = false });
            (string[] sup, string[] sub, int del) again = (Array.Empty<string>(), Array.Empty<string>(), 0);
            await Eventually(async () => { again = await Look(); return again.sup.Length == 0 && again.sub.Length == 0; }, 10000, 200);
            notes.Add("off again (document shown): " + Show(again));
            Check(again.sup.Length == 0 && again.sub.Length == 0 && again.del == 1, $"turned off with the document shown, they are text again at once ({Show(again)})");
            var held = ((string?)(await Get(c, id))["text"] ?? "").Replace("\r\n", "\n");
            Check(held == source, $"the text the host holds is the file's ({held.Length} against {source.Length} chars)");
        }
        finally
        {
            try { await c.Call("test.window.navigate", new { windowId, route = "Main" }); } catch { }
            try { await c.Call("test.settings.set", new { windowId, name = "SuperSubScript", value = before }); } catch { }
            try { await c.Call("document.close", new { documentId = id }); } catch { }
        }
    }

    private static async Task DE01(List<string> notes)
    {
        using var c = await Session("e2e DE01");
        var windowId = (string)((Newtonsoft.Json.Linq.JArray)(await c.Call("window.list"))["windows"]!)[0]["windowId"]!;
        var window = await WindowOf(windowId, c);
        // Windows' Settings app: closed first, so that the one the button opens is seen starting.
        static Process[] SettingsApp() => Process.GetProcessesByName("SystemSettings");
        static void CloseSettingsApp()
        {
            foreach (var p in SettingsApp())
            {
                try { p.Kill(); p.WaitForExit(5000); } catch { }
                p.Dispose();
            }
        }
        CloseSettingsApp();
        try
        {
            await c.Call("test.window.navigate", new { windowId, route = "Main" });
            await Task.Delay(800);
            await c.Call("test.window.navigate", new { windowId, route = "Settings/General" });
            await Activate(window);
            await WaitFor(window, "LanguageComboBox", 8000);
            await Task.Delay(500);
            var button = await WaitFor(window, "OpenDefaultApps", 5000);
            notes.Add($"button: \"{button.Current.Name}\"");
            Check(!string.IsNullOrWhiteSpace(button.Current.Name), "the button has its text");
            Invoke(button);
            var opened = await Eventually(async () => { await Task.CompletedTask; return SettingsApp().Any(); }, 15000, 250);
            notes.Add(opened ? $"Windows Settings running (pid {string.Join(",", SettingsApp().Select(p => p.Id))})" : "Windows Settings not seen");
            Check(opened, "the button opens Windows' Settings (SystemSettings.exe started)");
        }
        finally
        {
            CloseSettingsApp();
            try { await c.Call("test.window.navigate", new { windowId, route = "Main" }); } catch { }
        }
    }
}
