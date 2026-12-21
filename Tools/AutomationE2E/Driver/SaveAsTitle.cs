using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Automation;

/// <summary>
/// SA03: a document not saved yet is offered under its first level-one heading (the user's wish of 2026-12-21): Ctrl+S on
/// one beginning "# SA03 周报：12/21" brings up the save picker with "SA03 周报：12 21" in its file name box; one with no
/// such heading is offered "untitled". The picker is cancelled each time; nothing is written.
/// </summary>
internal static partial class Program
{
    private static async Task SA03(List<string> notes)
    {
        using var c = await Session("e2e SA03");
        var made = new List<string>();
        try
        {
            async Task<string?> Offered(string text)
            {
                var id = (string)(await c.Call("document.create", new { text, reveal = "document" }))["documentId"]!;
                made.Add(id);
                var windowId = await WindowIdOf(c, id);
                var window = await WindowOf(windowId, c);
                await c.Call("document.focus", new { documentId = id });
                await Task.Delay(1200);
                var seen = new HashSet<string>();
                // The picker: the window in front, a common dialog (#32770) of the app's - owned by the main window, UI
                // Automation shows it under that window, not among the desktop's (job 1332 looked there and missed it).
                AutomationElement? Picker()
                {
                    var front = GetForegroundWindow();
                    if (front == IntPtr.Zero || front == window) return null;
                    var kind = new System.Text.StringBuilder(64);
                    GetClassName(front, kind, 64);
                    GetWindowThreadProcessId(front, out var pid);
                    seen.Add($"{kind} pid {pid}{(pid == (uint)hostPid ? " (the app)" : "")}");
                    // Any process: the picker of a packaged app may be shown by another (job 1333 found none in the app's).
                    return kind.ToString() == "#32770" ? AutomationElement.FromHandle(front) : null;
                }
                seen.Clear();
                Chord("Ctrl+S");
                AutomationElement? picker = null;
                await Eventually(() => Task.FromResult((picker = Picker()) != null), 8000);
                notes.Add("windows in front after Ctrl+S: " + string.Join(", ", seen));
                if (picker == null) throw new CaseFailed("no save picker came up for Ctrl+S");
                await Task.Delay(600);
                // The file name box: the common dialog's edit 1001 (inside its combo box).
                var box = Deep.All(picker, new PropertyCondition(AutomationElement.AutomationIdProperty, "1001")).Cast<AutomationElement>()
                    .FirstOrDefault(e => e.Current.ControlType == ControlType.Edit);
                // Read here, not through the template cases' ValueOf: that one is Typeleaf's own (Edition.*), and Typedown's
                // driver did not build without it.
                var name = box == null ? null
                    : box.TryGetCurrentPattern(ValuePattern.Pattern, out var value) ? ((ValuePattern)value).Current.Value : box.Current.Name;
                notes.Add($"offered for '{text.Split('\n')[0]}': '{name}'");
                Chord("Esc");
                await Eventually(() => Task.FromResult(Picker() == null), 5000);
                await Task.Delay(400);
                return name;
            }

            var titled = await Offered("# SA03 周报：12/21\n\nSome words.\n");
            Check(titled == "SA03 周报：12 21", $"offered under its heading ({titled})");
            var plain = await Offered("Just words, no heading.\n\n## a second-level one\n");
            Check(plain != null && plain.StartsWith("untitled", StringComparison.OrdinalIgnoreCase), $"no level-one heading: untitled ({plain})");
        }
        finally
        {
            // A picker left open would hold every case after this one (MU01 in job 1332).
            for (var i = 0; i < 3; i++)
            {
                var front = GetForegroundWindow();
                var kind = new System.Text.StringBuilder(64);
                GetClassName(front, kind, 64);
                if (kind.ToString() != "#32770") break;
                Chord("Esc");
                await Task.Delay(500);
            }
            foreach (var d in made) try { await c.Call("document.close", new { documentId = d, discard = true }); } catch { }
        }
    }
}
