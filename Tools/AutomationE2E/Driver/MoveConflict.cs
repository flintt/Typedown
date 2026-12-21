using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Automation;
using Newtonsoft.Json.Linq;

/// <summary>
/// FT08: B11, a store review - "moving a file in the side bar hangs, only killing it helps". The move called
/// SHFileOperation on the window's thread with no window to own its question: with a file of the same name in the folder,
/// Windows' "Replace or Skip" question could open behind the window, and the window waited on it. A file of the tree
/// dragged with the real mouse onto a folder holding one of its name: Windows' question comes, in front (the foreground
/// window, the app's, not the main window), and the window answers the automation while it is open (its thread not held);
/// closed (Esc, else WM_CLOSE), nothing is moved or replaced, the window is usable again.
/// </summary>
internal static partial class Program
{
    [DllImport("user32.dll", EntryPoint = "GetWindow")] private static extern IntPtr Ft08GetWindow(IntPtr window, uint command);
    [DllImport("user32.dll", EntryPoint = "GetAncestor")] private static extern IntPtr Ft08GetAncestor(IntPtr window, uint flags);
    [DllImport("user32.dll", EntryPoint = "IsWindowEnabled")] private static extern bool Ft08IsWindowEnabled(IntPtr window);

    /// <summary>The app's visible top-level windows.</summary>
    private static List<IntPtr> Ft08AppWindows()
    {
        var found = new List<IntPtr>();
        EnumWindows((w, _) =>
        {
            GetWindowThreadProcessId(w, out var pid);
            if (pid == hostPid && IsWindowVisible(w)) found.Add(w);
            return true;
        }, IntPtr.Zero);
        return found;
    }

    private static string Ft08Describe(IntPtr w)
    {
        if (w == IntPtr.Zero) return "none";
        var cls = new StringBuilder(256); GetClassName(w, cls, cls.Capacity);
        var title = new StringBuilder(256); GetWindowText(w, title, title.Capacity);
        GetWindowThreadProcessId(w, out var pid);
        return $"0x{w.ToInt64():X} '{title}' ({cls}, process {pid}, owner 0x{Ft08GetWindow(w, 4).ToInt64():X}, root owner 0x{Ft08GetAncestor(w, 3).ToInt64():X})";
    }

    private static async Task FT08(List<string> notes)
    {
        using var c = await Session("e2e FT08");
        var run = Guid.NewGuid().ToString("N").Substring(0, 8);
        var top = Path.Combine(fixtures, $"ft08-{run}");
        var inside = Path.Combine(top, $"inside-{run}");
        Directory.CreateDirectory(inside);
        var name = $"ft08-{run}-same.md";
        var file = Path.Combine(top, name);
        var there = Path.Combine(inside, name);
        const string moving = "# FT08 the one dragged\n";
        const string existing = "# FT08 the one already in the folder\n";
        File.WriteAllText(file, moving);
        File.WriteAllText(there, existing);
        var id = await Open(c, Fixture($"ft08-{run}.md", "# FT08\n\nthe document shown\n"));
        var windowId = await WindowIdOf(c, id);
        var window = await WindowOf(windowId, c);
        var before = new HashSet<IntPtr>();
        List<IntPtr> Questions() => Ft08AppWindows().Where(w => !before.Contains(w) && w != window).ToList();
        async Task<JArray> Docs() => (JArray)(await c.Call("document.list", new { windowId }))["documents"]!;
        try
        {
            Check((bool)(await c.Call("test.folder.open", new { windowId, path = top }))["opened"]!, "the folder opens in the tree");
            await CloseFolderSearch(window);
            await c.Call("window.setView", new { windowId, sidePane = new { open = true, page = "files" } });
            AutomationElement? RowOf(string part) => Deep.All(AutomationElement.FromHandle(window), new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.TreeItem))
                .Cast<AutomationElement>().FirstOrDefault(e => (e.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Text))?.Current.Name ?? e.Current.Name).Contains(part));
            AutomationElement? from = null, to = null;
            Check(await Eventually(() => Task.FromResult((from = RowOf(name)) != null && (to = RowOf($"inside-{run}")) != null), 10000), "the file's and the folder's rows are in the tree");
            foreach (var w in Ft08AppWindows()) before.Add(w);
            notes.Add($"the app's windows before: {string.Join("; ", before.Select(Ft08Describe))}");

            await Drag(window, CenterOf(from!), CenterOf(to!), 40, async () => await Task.Delay(1200));

            // Windows' question: a new window of the app's.
            List<IntPtr> asked = new();
            var came = await Eventually(() => Task.FromResult((asked = Questions()).Count > 0), 10000);
            notes.Add($"after the drop: new windows {string.Join("; ", asked.Select(Ft08Describe))}; the log: {string.Join(" | ", LogLines("side bar:").TakeLast(3))} | {string.Join(" | ", LogLines("file operation:").TakeLast(2))}");
            Check(came, "a file of the same name in the folder: Windows' question comes");
            // In front: the foreground window is the question (or a window of it), not the main window nor another program's.
            IntPtr fg = IntPtr.Zero;
            var inFront = await Eventually(() =>
            {
                fg = GetForegroundWindow();
                var root = Ft08GetAncestor(fg, 3);
                return Task.FromResult(asked.Contains(fg) || asked.Contains(root) || Questions().Contains(fg));
            }, 5000);
            notes.Add($"the foreground window: {Ft08Describe(fg)}; the main window enabled: {Ft08IsWindowEnabled(window)}");
            notes.Add("shot, the question open: " + Screenshot("FT08-1-question"));
            Check(inFront, $"the question is in front (the foreground window is {Ft08Describe(fg)})");
            // The window's thread is not held while the question is open: the automation is answered at once.
            var watch = System.Diagnostics.Stopwatch.StartNew();
            var listed = await Task.WhenAny(Docs(), Task.Delay(5000)) is Task<JArray> { IsCompletedSuccessfully: true };
            notes.Add($"the window answered in {watch.ElapsedMilliseconds} ms with the question open");
            Check(listed && watch.ElapsedMilliseconds < 3000, $"the window's thread is free while the question is open ({watch.ElapsedMilliseconds} ms)");

            // Closed: Esc on the question (it is in front), else WM_CLOSE.
            Chord("Esc");
            var closed = await Eventually(() => Task.FromResult(Questions().Count == 0), 4000);
            if (!closed)
            {
                notes.Add($"Esc left {string.Join("; ", Questions().Select(Ft08Describe))}: WM_CLOSE");
                foreach (var w in Questions()) PostMessage(w, 0x0010, IntPtr.Zero, IntPtr.Zero);
                closed = await Eventually(() => Task.FromResult(Questions().Count == 0), 6000);
            }
            Check(closed, "the question closes");
            await Task.Delay(800);
            notes.Add($"after: where it was {File.Exists(file)}, in the folder {(File.Exists(there) ? File.ReadAllText(there).Trim() : "none")}; the log: {string.Join(" | ", LogLines("side bar:").TakeLast(2))} | {string.Join(" | ", LogLines("file operation:").TakeLast(1))}");
            Check(File.Exists(file) && File.ReadAllText(file) == moving, "the file dragged is still where it was");
            Check(File.Exists(there) && File.ReadAllText(there) == existing, "the file in the folder is not replaced");
            Check(await Eventually(() => Task.FromResult(Ft08IsWindowEnabled(window)), 3000), "the window is enabled again");
            // Usable: a click on the file's row opens it.
            await Activate(window);
            await Task.Delay(500);
            await Click(window, RowOf(name)!);
            Check(await Eventually(async () => (await Docs()).Any(d => ((string?)d["path"] ?? "").EndsWith(name)), 5000), "after the question, a click on the file's row opens it");
        }
        finally
        {
            // Never a question left open for the next case.
            foreach (var w in Questions()) PostMessage(w, 0x0010, IntPtr.Zero, IntPtr.Zero);
            try
            {
                foreach (var d in await Docs())
                    if (((string?)d["path"] ?? "").Contains($"ft08-{run}") && (string)d["documentId"]! != id) try { await c.Call("document.close", new { documentId = (string)d["documentId"]! }); } catch { }
            }
            catch { }
            try { await c.Call("document.close", new { documentId = id }); } catch { }
        }
    }
}
