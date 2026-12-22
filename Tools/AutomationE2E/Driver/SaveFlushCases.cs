using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Automation;
using Newtonsoft.Json.Linq;

internal static partial class Program
{
    /// <summary>
    /// SA01 (R03, a reader's PC 2026-12-22): a save in place whose page does not hand over its text in time writes the text the page
    /// last reported and leaves the document unsaved - the screen may be ahead of it (R03: written and marked saved, the
    /// last words typed were missing), and refusing kept a busy page's minutes of typing off the disk (a key held down in a
    /// long paragraph, the page behind the keys: every save refused). With the page's flush answers dropped
    /// (test.editor.dropFlush): Ctrl+S writes what was typed, the document still unsaved, the status bar saying why;
    /// auto-save the same; answered again, Ctrl+S saves it.
    /// </summary>
    private static async Task SA01(List<string> notes)
    {
        using var c = await Session("e2e SA01");
        var path = Fixture("sa01.md", "# SA01\n\nSome text here.\n");
        var id = await Open(c, path);
        var windowId = await WindowIdOf(c, id);
        var window = await WindowOf(windowId, c);
        var autoSave = (bool)(await c.Call("test.settings.get", new { windowId, name = "AutoSave" }))["value"]!;
        string SaveState()
        {
            var e = Deep.First(AutomationElement.FromHandle(window), new PropertyCondition(AutomationElement.AutomationIdProperty, "StatusBarSaveState"));
            return e?.Current.HelpText ?? "";
        }
        // The host's state without a flush (the page is not answering one): "latest" would wait for the page.
        Task<JToken> Snapshot() => c.Call("document.get", new { documentId = id, consistency = "snapshot" });
        try
        {
            await c.Call("window.setView", new { windowId, statusBar = true, mode = "visual" });
            await c.Call("test.settings.set", new { windowId, name = "AutoSave", value = false });
            await ClickEditorText(c, windowId, window, "Some text");
            TypeText(" typed");
            await Task.Delay(800);
            await c.Call("test.editor.dropFlush", new { drop = true });

            // Saved by hand: what the page last reported written, the document still unsaved, said why.
            Chord("Ctrl+S");
            var written = await Eventually(() => Task.FromResult(File.ReadAllText(path).Contains(" typed")), 20000, 250);
            Check(written, "Ctrl+S, the page not answering: the text it last reported is written");
            await Task.Delay(500);
            var doc = await Snapshot();
            notes.Add($"Ctrl+S with no answer: saved {doc["saved"]}, status '{SaveState().Replace("\n", " | ")}'");
            Check(!(bool)doc["saved"]!, "and the document is still unsaved");
            Check(SaveState().Contains("not responding"), "and the status bar says why");

            // Auto-save: the same.
            await c.Call("test.settings.set", new { windowId, name = "AutoSave", value = true });
            // "here": the first click was in "Some text", and what was typed there split it.
            await ClickEditorText(c, windowId, window, "here");
            TypeText("!");
            var autoWritten = await Eventually(() => Task.FromResult(File.ReadAllText(path).Contains("here!")), 20000, 250);
            await Task.Delay(500);
            doc = await Snapshot();
            notes.Add($"auto-save with no answer: written {autoWritten}, saved {doc["saved"]}, status '{SaveState().Replace("\n", " | ")}'");
            Check(autoWritten, "auto-save, the page not answering: the text it last reported is written");
            Check(!(bool)doc["saved"]!, "and the document is still unsaved");
            Check(SaveState().Contains("not responding"), "and the status bar says why");

            // Answered again: Ctrl+S writes what is on screen.
            await c.Call("test.editor.dropFlush", new { drop = false });
            await c.Call("test.settings.set", new { windowId, name = "AutoSave", value = false });
            await c.Call("test.editor.focus", new { windowId });
            Chord("Ctrl+S");
            await Eventually(() => Task.FromResult(File.ReadAllText(path).Contains("typed")), 5000);
            var after = File.ReadAllText(path);
            notes.Add("saved: " + after.Replace("\n", "\\n"));
            Check(after.Contains(" typed") && after.Contains('!'), "answered again, Ctrl+S writes what was typed");
            await Eventually(async () => (bool)(await Get(c, id))["saved"]!, 5000, 200);
            Check((bool)(await Get(c, id))["saved"]!, "and the document is saved");
        }
        finally
        {
            try { await c.Call("test.editor.dropFlush", new { drop = false }); } catch { }
            try { await c.Call("test.settings.set", new { windowId, name = "AutoSave", value = autoSave }); } catch { }
            try { await c.Call("document.close", new { documentId = id }); } catch { }
        }
    }
}
