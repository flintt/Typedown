using System;
using System.Collections.Generic;
using System.Threading.Tasks;

/// <summary>
/// MV02 (the user, 2026-12-22: Alt+Up/Down in the visual editor too, as source mode moves lines): real keys in the visual
/// editor. The caret at the start of the last paragraph (a click, Home); Alt+Up puts it above the list, and "Z" typed goes
/// in where the caret was (the caret kept, Alt let go took no keys for the menu); one Ctrl+Z takes the Z back, one more the
/// move. A list item ("banana", with its nested "berry") Alt+Down past "cherry", then Alt+Down again does nothing (the last
/// item stays in its list); one Ctrl+Z puts it back. Shift+Alt+Down copies the first paragraph below it; one Ctrl+Z takes
/// the copy back. The text read from the host (its copy) each time.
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
    }
}
