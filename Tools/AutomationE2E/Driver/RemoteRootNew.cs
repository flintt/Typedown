using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Automation;

/// <summary>
/// RT29 (the user, a reader's PC 2026-12-22, Jianguoyun): New folder in a remote folder that has a "New Folder" made nothing new
/// (the server answered 201 to MKCOL on the folder there, and the app took it as made), and a new file went in among 60
/// others out of sight. Now: a free name ("New Folder (2)"), and the new row brought into view with its name to type.
/// </summary>
internal static partial class Program
{
    private static async Task RT29(List<string> notes)
    {
        using var c = await Session("e2e RT29");
        var run = Guid.NewGuid().ToString("N").Substring(0, 8);
        var local = await Open(c, Fixture($"rt29-{run}.md", "# RT29\n"));
        var windowId = await WindowIdOf(c, local);
        var window = await WindowOf(windowId, c);
        var top = $"e2e/rt29-{run}/";
        // The new row's name being edited: a text box with the keyboard, on screen; Enter keeps the name.
        async Task NameBeingTyped(string what)
        {
            AutomationElement? box = null;
            var editing = await Eventually(() =>
            {
                box = AutomationElement.FocusedElement;
                return Task.FromResult(box != null && box.Current.ControlType == ControlType.Edit);
            }, 8000);
            Check(editing, $"{what}: its name box has the keyboard");
            var r = box!.Current.BoundingRectangle;
            var w = AutomationElement.FromHandle(window).Current.BoundingRectangle;
            notes.Add($"{what}: name box '{(box.TryGetCurrentPattern(ValuePattern.Pattern, out var v) ? ((ValuePattern)v).Current.Value : "?")}' at {r}");
            Check(!box.Current.IsOffscreen && r.Top >= w.Top && r.Bottom <= w.Bottom, $"{what}: its row is in view (box at {r.Top:0}-{r.Bottom:0}, window {w.Top:0}-{w.Bottom:0})");
            Chord("Enter");
            await Task.Delay(600);
        }
        try
        {
            await DavFile(top + "New Folder/n.md", "n");
            for (var i = 0; i < 60; i++) await DavFile(top + $"file-{i:00}.md", $"# {i}\n");
            await c.Call("test.window.navigate", new { windowId, route = "Main" });
            await RemoteSetup(c, windowId, "RT29 " + run, top);
            await TreeWhen(c, windowId, t => RowNames(t).Contains("file-59.md") && RowNames(t).Contains("New Folder"), "listed");
            await Activate(window);

            await Click(window, await WaitFor(window, "FolderRootNewFolder"));
            Check(await Eventually(async () => await DavExists(top + "New Folder (2)/"), 15000, 300), "New folder where \"New Folder\" is: \"New Folder (2)\" made on the server");
            Check(await DavText(top + "New Folder/n.md") == "n", "the folder there is as it was");
            await NameBeingTyped("New Folder (2)");

            await Click(window, await WaitFor(window, "FolderRootNewFile"));
            Check(await Eventually(async () => await DavExists(top + "Untitled.md"), 15000, 300), "New file: \"Untitled.md\" made on the server");
            await NameBeingTyped("Untitled.md (after 60 files)");
            await TreeWhen(c, windowId, t => RowNames(t).Contains("Untitled.md") && RowNames(t).Contains("New Folder (2)"), "both new rows in the tree", 15000);
        }
        finally
        {
            try { Chord("Esc"); } catch { }
            await RemoteCleanup(c, windowId, top, notes);
            try { await c.Call("document.close", new { documentId = local }); } catch { }
        }
    }
}
