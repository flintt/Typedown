using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Automation;
using Newtonsoft.Json.Linq;

internal static partial class Program
{
    /// <summary>
    /// KB01: shortcuts that could not be changed before, changed. Last used tab (Alt+0) and zoom in (View > Zoom in) given
    /// other keys answer those, and Alt+0 then does nothing; reset zoom answers its default. A key the editor page acts on
    /// (indent, Tab) is the picker's "better not to change": its warning shows, a key without a modifier (F4) is taken, the
    /// page indents on that key and Tab no longer does; "Restore default" in the picker puts Tab back. An ordinary
    /// shortcut's picker has no warning.
    /// </summary>
    private static async Task KB01(List<string> notes)
    {
        using var c = await Session("e2e KB01");
        var a = await Open(c, Fixture("kb01-a.md", "# KB01 A\n"));
        var windowId = await WindowIdOf(c, a);
        var window = await WindowOf(windowId, c);
        var b = await Open(c, Fixture("kb01-b.md", "# KB01 B\n\n- one\n- two\n"));
        async Task<JToken> Setting(string name) => (await c.Call("test.settings.get", new { windowId, name }))["value"]!;
        async Task Set(string name, object? value) => await c.Call("test.settings.set", new { windowId, name, value });
        async Task<string> Active() => (string)((JArray)(await c.Call("window.list"))["windows"]!).First(w => (string)w["windowId"]! == windowId)["activeDocumentId"]!;
        async Task<string> WaitActive(Func<string, bool> done)
        {
            var now = await Active();
            for (var i = 0; i < 30 && !done(now); i++) { await Task.Delay(100); now = await Active(); }
            return now;
        }
        async Task<string> Section() => (string?)(await c.Call("test.settings.layout", new { windowId }))["section"] ?? "";
        // The settings page left: the menu bar made again, its shortcuts registered with the keys set now.
        async Task LeaveSettings()
        {
            if (await Section() != "") await c.Call("test.window.navigate", new { windowId, route = "Settings/General" });
            await Eventually(async () => await Section() == "", 4000);
            await Task.Delay(800);
        }
        async Task<string> Text(string id) => ((string?)(await Get(c, id))["text"] ?? "").Replace("\r", "");
        // A shortcut's row on the shortcuts page, found by its search box (its name in Chinese, else in English: the
        // interface's language), and its picker opened; the picker's warning, if it has one.
        async Task<AutomationElement?> OpenPicker(string setting, params string[] searches)
        {
            var box = await WaitFor(window, "ShortcutSearchBox");
            var edit = box.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Edit)) ?? box;
            AutomationElement? row = null;
            foreach (var search in searches)
            {
                ((ValuePattern)edit.GetCurrentPattern(ValuePattern.Pattern)).SetValue(search);
                await Task.Delay(600);
                try { row = await WaitFor(window, "Shortcut." + setting, 2500); break; }
                catch (CaseFailed) { }
            }
            Invoke(row ?? throw new CaseFailed($"no row Shortcut.{setting} found by searching {string.Join(" or ", searches)}"));
            // Its dialog open before anything is looked for in it or pressed (it came up late now and then, and the
            // warning found was the closed picker's: F4 went to nothing, jobs 1255, 1265, 1281).
            await WaitForDialog(c, windowId);
            try { return await WaitFor(window, "WarningText", 3000); }
            catch (CaseFailed) { return null; }
        }
        var defaults = new Dictionary<string, JToken>();
        foreach (var name in new[] { "ShortcutLastUsedTab", "ShortcutZoomIn", "ShortcutIndent", "FontSize" }) defaults[name] = await Setting(name);
        try
        {
            await Activate(window);
            // Last used tab and zoom in on other keys: Ctrl+Alt+F9 and Ctrl+Alt+F10.
            await c.Call("test.window.navigate", new { windowId, route = "Settings/Shortcut" });
            // The settings shown before they are left: asked at once, the page had no section yet, LeaveSettings took it
            // for the document and stayed, and the keys below were pressed on the settings page, where the menu bar's
            // shortcuts are not (Ctrl+Alt+F9 taken by nothing, the settings left only by the finally).
            Check(await Eventually(async () => await Section() == "Shortcut", 4000), "the shortcuts page shown first");
            await Set("ShortcutLastUsedTab", new { Modifiers = 3, Key = 120 });
            await Set("ShortcutZoomIn", new { Modifiers = 3, Key = 121 });
            await LeaveSettings();
            Check(await Section() == "" && await Eventually(() => Task.FromResult(FindIn(window, "MenuBarFileItem") != null), 4000), "the settings left: the menu bar is back");
            await c.Call("document.focus", new { documentId = a });
            Check(await WaitActive(d => d == a) == a, "A shown");
            await c.Call("document.focus", new { documentId = b });
            Check(await WaitActive(d => d == b) == b, "B shown after A");
            await Activate(window);
            await c.Call("test.editor.focus", new { windowId });
            await Task.Delay(300);
            Chord("Alt+0");
            await Task.Delay(800);
            Check(await Active() == b, "Alt+0 given away does nothing (still on B)");
            Chord("Ctrl+Alt+F9");
            Check(await WaitActive(d => d == a) == a, "Ctrl+Alt+F9, given to Last used tab, goes back to A");
            Chord("Ctrl+Alt+F9");
            Check(await WaitActive(d => d == b) == b, "Ctrl+Alt+F9 again goes to B");

            var size = (double)await Setting("FontSize");
            Chord("Ctrl+Alt+F10");
            var bigger = size;
            await Eventually(async () => (bigger = (double)await Setting("FontSize")) > size, 3000);
            notes.Add($"font size {size}, after Ctrl+Alt+F10 {bigger}");
            Check(bigger > size, $"Ctrl+Alt+F10, given to Zoom in, makes the text larger ({size} -> {bigger})");
            Chord("Ctrl+Shift+0");
            Check(await Eventually(async () => (double)await Setting("FontSize") == 16, 3000), $"Ctrl+Shift+0 (Reset zoom) goes back to 16 ({await Setting("FontSize")})");
            await InvokeMenuBarItem(window, "ZoomInItem");
            Check(await Eventually(async () => (double)await Setting("FontSize") > 16, 3000), $"View > Zoom in makes the text larger ({await Setting("FontSize")})");

            // An ordinary shortcut's picker: no warning.
            await c.Call("test.window.navigate", new { windowId, route = "Settings/Shortcut" });
            Check(await Eventually(async () => await Section() == "Shortcut", 4000), "the shortcuts page shown");
            var none = await OpenPicker("ShortcutLastUsedTab", "上次使用", "Last Used");
            Check(none == null, "an ordinary shortcut's picker has no warning");
            await PressDialogButton(c, windowId, DialogButton.Close);

            // Indent, a key better not changed: the warning, and F4 alone taken (F2 is the next mark's since 2026-12-03, F8
            // and F9 are Focus and Typewriter mode; F6, F7 and F10 the browser's own).
            var warning = await OpenPicker("ShortcutIndent", "缩进", "Indent");
            Check(warning != null, "the indent shortcut's picker warns that it is better not changed");
            notes.Add("warning: " + warning?.Current.Name);
            Chord("F4");
            await Task.Delay(400);
            await PressDialogButton(c, windowId, DialogButton.Primary);
            var indent = await Setting("ShortcutIndent");
            notes.Add("indent set to " + indent.ToString(Newtonsoft.Json.Formatting.None));
            Check((int?)indent["Key"] == 115 && (int?)indent["Modifiers"] == 0, $"F4 without a modifier saved for indent ({indent.ToString(Newtonsoft.Json.Formatting.None)})");
            await LeaveSettings();

            // The page indents on F4, and Tab does nothing.
            await ClickEditorTextOnce(c, windowId, window, "two");
            await Task.Delay(300);
            Chord("Tab");
            await Task.Delay(600);
            var afterTab = await Text(b);
            Check(afterTab.Contains("\n- two"), $"Tab given away does not indent ({afterTab.Replace("\n", "\\n")})");
            Chord("F4");
            var afterF4 = afterTab;
            await Eventually(async () => !(afterF4 = await Text(b)).Contains("\n- two"), 3000);
            notes.Add("after F4: " + afterF4.Replace("\n", "\\n"));
            Check(!afterF4.Contains("\n- two") && afterF4.Contains("- two"), $"F4, given to indent, indents the list item ({afterF4.Replace("\n", "\\n")})");

            // Restore default in the picker: Tab again.
            await c.Call("test.window.navigate", new { windowId, route = "Settings/Shortcut" });
            Check(await Eventually(async () => await Section() == "Shortcut", 4000), "the shortcuts page shown again");
            await OpenPicker("ShortcutIndent", "缩进", "Indent");
            Invoke(await WaitFor(window, "RestoreDefaultButton"));
            await Task.Delay(300);
            await PressDialogButton(c, windowId, DialogButton.Primary);
            var restored = await Setting("ShortcutIndent");
            Check((int?)restored["Key"] == 9 && (int?)restored["Modifiers"] == 0, $"Restore default puts Tab back ({restored.ToString(Newtonsoft.Json.Formatting.None)})");
        }
        finally
        {
            try { await LeaveSettings(); } catch { }
            foreach (var (name, value) in defaults)
                try { await Set(name, value); } catch (Exception e) { notes.Add($"{name} not put back: {e.Message.Split('\n')[0]}"); }
            // The menu bar made again with the keys put back.
            try { await c.Call("test.window.navigate", new { windowId, route = "Settings/Shortcut" }); await Task.Delay(800); await LeaveSettings(); } catch { }
            // Its documents let go: B's list, indented by the key Indent was given, stayed open unsaved for the cases after.
            await Discard(c, notes, a, b);
        }
    }

    /// <summary>
    /// KB02: a shortcut changed in Settings applies to the windows open already. The menu bar registered its shortcuts
    /// once, as it loaded: another window kept the old key until its menu bar was made again (OL08 had to open its window
    /// after setting the key). File > New given Ctrl+Alt+F11 with the picker in one window; in a second window opened
    /// before, Ctrl+Alt+F11 opens a new tab and Ctrl+N no longer does; back to the default, Ctrl+N again (Restore default
    /// reaches the open windows too).
    /// </summary>
    private static async Task KB02(List<string> notes)
    {
        using var c = await Session("e2e KB02");
        var a = await Open(c, Fixture("kb02-a.md", "# KB02 A\n"));
        var windowId = await WindowIdOf(c, a);
        var window = await WindowOf(windowId, c);
        // The other window, open before the key is changed.
        var opened = await c.Call("test.window.open", new { path = Fixture("kb02-b.md", "# KB02 B\n") });
        var otherId = (string)opened["windowId"]!;
        var other = await WindowOf(otherId, c);
        await Task.Delay(1500);
        async Task<JArray> Docs(string w) => (JArray)(await c.Call("document.list", new { windowId = w }))["documents"]!;
        async Task<string> Section() => (string?)(await c.Call("test.settings.layout", new { windowId }))["section"] ?? "";
        var before = (await c.Call("test.settings.get", new { windowId, name = "ShortcutNewFile" }))["value"];
        // A key pressed in the other window: how many tabs it has after.
        async Task<int> PressIn(string chord, int count)
        {
            await Activate(other);
            await c.Call("test.editor.focus", new { windowId = otherId });
            await Task.Delay(400);
            Chord(chord);
            var now = count;
            await Eventually(async () => (now = (await Docs(otherId)).Count) != count, 3000);
            return now;
        }
        async Task CloseNew()
        {
            foreach (var d in await Docs(otherId))
                if (string.IsNullOrEmpty((string?)d["path"])) await Discard(c, notes, (string)d["documentId"]!);
            await Task.Delay(500);
        }
        try
        {
            var tabs = (await Docs(otherId)).Count;
            // File > New's key changed with its picker in the first window, as a reader does it.
            await Activate(window);
            await c.Call("test.window.navigate", new { windowId, route = "Settings/Shortcut" });
            Check(await Eventually(async () => await Section() == "Shortcut", 4000), "the shortcuts page shown");
            var box = await WaitFor(window, "ShortcutSearchBox");
            var edit = box.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Edit)) ?? box;
            AutomationElement? row = null;
            foreach (var search in new[] { "新建", "New" })
            {
                ((ValuePattern)edit.GetCurrentPattern(ValuePattern.Pattern)).SetValue(search);
                await Task.Delay(600);
                try { row = await WaitFor(window, "Shortcut.ShortcutNewFile", 2500); break; } catch (CaseFailed) { }
            }
            Invoke(row ?? throw new CaseFailed("no row Shortcut.ShortcutNewFile"));
            // The picker on screen before the key is pressed (it came up 2.8 s after the click once, job 1279, and the key
            // went to nothing; a picker closed before is still found by UI Automation, so its dialog is asked for).
            await WaitForDialog(c, windowId);
            Chord("Ctrl+Alt+F11");
            await Task.Delay(400);
            await PressDialogButton(c, windowId, DialogButton.Primary);
            var set = (await c.Call("test.settings.get", new { windowId, name = "ShortcutNewFile" }))["value"]!;
            Check((int?)set["Key"] == 122 && (int?)set["Modifiers"] == 3, $"Ctrl+Alt+F11 saved for File > New ({set.ToString(Newtonsoft.Json.Formatting.None)})");
            await Task.Delay(1000);

            // The other window, open all along: the new key opens a new tab there, the old one does nothing.
            var afterNew = await PressIn("Ctrl+Alt+F11", tabs);
            notes.Add($"the other window: {tabs} tab(s), after Ctrl+Alt+F11 {afterNew}; the log: {string.Join(" | ", LogLines("menu shortcuts:").TakeLast(3))}");
            Check(afterNew == tabs + 1, $"in the window open before, Ctrl+Alt+F11 (File > New's new key) opens a new tab ({tabs} -> {afterNew})");
            await CloseNew();
            tabs = (await Docs(otherId)).Count;
            var afterOld = await PressIn("Ctrl+N", tabs);
            Check(afterOld == tabs, $"in the window open before, Ctrl+N (the old key) does nothing ({tabs} -> {afterOld})");
            // Its menu says the new key (the text the menu shows beside File > New).
            try
            {
                var entry = await MenuEntry(other, "MenuBarFileItem", "NewFileItem");
                notes.Add($"the other window's File > New: '{entry.Current.Name}', key '{entry.Current.AcceleratorKey}'");
                Send(Key(0x1B, false), Key(0x1B, true));
                await Task.Delay(300);
                Send(Key(0x1B, false), Key(0x1B, true));
            }
            catch (CaseFailed e) { notes.Add("the menu not read: " + e.Message); }

            // Back to the default: Ctrl+N again in the other window, the new key no longer.
            await c.Call("test.settings.set", new { windowId, name = "ShortcutNewFile", value = before });
            await Task.Delay(1000);
            await CloseNew();
            tabs = (await Docs(otherId)).Count;
            var backN = await PressIn("Ctrl+N", tabs);
            Check(backN == tabs + 1, $"the key put back: Ctrl+N opens a new tab in the other window again ({tabs} -> {backN})");
            await CloseNew();
            tabs = (await Docs(otherId)).Count;
            var backF11 = await PressIn("Ctrl+Alt+F11", tabs);
            Check(backF11 == tabs, $"and Ctrl+Alt+F11 no longer ({tabs} -> {backF11})");
        }
        finally
        {
            try { await c.Call("test.settings.set", new { windowId, name = "ShortcutNewFile", value = before }); } catch { }
            try { await CloseNew(); } catch { }
            PostMessage(other, 0x0010, IntPtr.Zero, IntPtr.Zero); // WM_CLOSE: the other window
            await Task.Delay(1500);
            try { if (await Section() != "") await c.Call("test.window.navigate", new { windowId, route = "Settings/General" }); } catch { }
            await Discard(c, notes, a);
        }
    }

    /// <summary>A dialog open in the window (test.dialog.press "none": the app's own open dialog, nothing pressed), waited
    /// for up to ten seconds; then a moment for it to take the keyboard.</summary>
    private static async Task WaitForDialog(Client c, string windowId, int ms = 10000)
    {
        string? error = null;
        if (!await Eventually(async () =>
        {
            try { await c.Call("test.dialog.press", new { windowId, button = "none" }); return true; }
            catch (Exception e) { error = e.Message.Split('\n')[0]; return false; }
        }, ms, 100))
            throw new CaseFailed($"no dialog opened: {error}");
        await Task.Delay(400);
    }
}
