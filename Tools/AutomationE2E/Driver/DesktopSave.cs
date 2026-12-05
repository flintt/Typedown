using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;

internal static partial class Program
{
    /// <summary>
    /// DESK01 (the user, 2026-12-05): a file on the desktop, saved and the app closed, had its icon somewhere else on the
    /// desktop - with Auto arrange off. The save wrote a temp file beside it and renamed that over it: Explorer saw the
    /// file deleted and another one take its name, and gave that one the first free place (546,410 to 166,206 on a test PC,
    /// a second or two after the save). Here: a file on this session's desktop put at a free place away from where a new
    /// icon goes, opened, edited and saved with real keys (Ctrl+S), the app closed; its icon is where it was put after
    /// the save, after the app has gone and after the desktop is read again (F5), and nothing else is left in the folder.
    /// </summary>
    private static async Task DESK01(List<string> notes)
    {
        var desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        var path = Path.Combine(desktop, "e2e-desk01.md");
        string[] Others() => Directory.GetFiles(desktop).Select(Path.GetFileName).Where(n => !string.Equals(n, Path.GetFileName(path), StringComparison.OrdinalIgnoreCase)).Select(n => n!).OrderBy(n => n).ToArray();
        // A run that ended part way left its file: gone first, with anything a save of it left.
        foreach (var left in Directory.GetFiles(desktop, "*e2e-desk01.md*")) File.Delete(left);
        if (DesktopIcons.AutoArrange)
        {
            notes.Add("the desktop arranges its icons itself (Auto arrange icons on): no icon stays where it is put, nothing to check");
            return;
        }
        var before = Others();
        static double Distance(DesktopIcons.Point a, DesktopIcons.Point b) => Math.Sqrt(Math.Pow(a.X - b.X, 2) + Math.Pow(a.Y - b.Y, 2));
        try
        {
            File.WriteAllText(path, "# DESK01\n\nfirst words\n");
            DesktopIcons.Point? shown = null;
            for (var i = 0; i < 50 && (shown = DesktopIcons.PositionOf(path)) == null; i++) await Task.Delay(200);
            Check(shown != null, "the new file is on the desktop");
            // Explorer goes on placing a new icon for a moment: put somewhere before that, it went back.
            await Task.Delay(2000);
            var first = DesktopIcons.PositionOf(path)!.Value;
            // A free place on the grid, three or more columns from where a new icon goes (the first free place, where the
            // file appeared): an icon that is given that place again has moved.
            var spacing = DesktopIcons.Spacing;
            var icons = DesktopIcons.All().Where(i => !string.Equals(i.Name, path, StringComparison.OrdinalIgnoreCase)).ToList();
            int screenW = GetSystemMetrics(0), screenH = GetSystemMetrics(1);
            var place = (from column in Enumerable.Range(3, 8)
                         from row in Enumerable.Range(0, 4)
                         let p = new DesktopIcons.Point { X = first.X + column * spacing.X, Y = first.Y + row * spacing.Y }
                         where p.X + spacing.X < screenW - 100 && p.Y + spacing.Y < screenH - 100
                         where !icons.Any(i => Math.Abs(i.At.X - p.X) < spacing.X && Math.Abs(i.At.Y - p.Y) < spacing.Y)
                         select (DesktopIcons.Point?)p).FirstOrDefault();
            Check(place != null, $"a free place on the desktop (spacing {spacing}, screen {screenW}x{screenH}, {icons.Count} icons)");
            for (var i = 0; i < 5 && Distance(DesktopIcons.PositionOf(path) ?? default, place!.Value) > 4; i++)
            {
                DesktopIcons.Place(path, place!.Value);
                await Task.Delay(1500);
            }
            var placed = DesktopIcons.PositionOf(path) ?? default;
            notes.Add($"appeared at {first}, put at {placed} (asked {place}; spacing {spacing})");
            Check(Distance(placed, place!.Value) <= 4, $"the icon stays where it is put before the save ({placed}, asked {place})");

            using var host = Process.GetProcessById(hostPid);
            _ = host.Handle;
            using (var c = await Session("e2e DESK01"))
            {
                var id = await Open(c, path);
                var windowId = await WindowIdOf(c, id);
                var window = await WindowOf(windowId, c);
                // Closed without a question about anything an earlier case left unsaved in another window (as KU01).
                await c.Call("test.settings.set", new { windowId, name = "KeepUnsavedOnClose", value = true });
                await ClickEditorText(c, windowId, window, "first words");
                // To the line's end first: the click lands inside the words (job 907 typed "first w editedords").
                Chord("End");
                await Task.Delay(200);
                TypeText(" edited");
                await Task.Delay(500);
                Chord("Ctrl+S");
                Check(await Eventually(() => Task.FromResult(File.Exists(path) && Disk(path).Contains("edited")), 8000), "Ctrl+S writes the edit to the file on the desktop");
                // Explorer takes in the folder's changes a second or two late: the old save's move came after about 2 s.
                await Task.Delay(4000);
                var afterSave = DesktopIcons.PositionOf(path);
                notes.Add($"4 s after the save: {afterSave?.ToString() ?? "not shown"}");
                Check(afterSave != null && Distance(afterSave.Value, placed) <= 4, $"after the save the icon is where it was ({afterSave?.ToString() ?? "not shown"}, was {placed})");

                var windows = ((JArray)(await c.Call("window.list"))["windows"]!).Select(w => (string)w["windowId"]!).ToList();
                foreach (var w in windows)
                {
                    var handle = await WindowOf(w, c);
                    PostMessage(handle, 0x0010, IntPtr.Zero, IntPtr.Zero);
                    for (var i = 0; i < 40 && IsWindow(handle); i++) await Task.Delay(250);
                }
            }
            Check(host.WaitForExit(20000), "the app exits once its windows are closed");
            await Task.Delay(3000);
            var afterExit = DesktopIcons.PositionOf(path);
            DesktopIcons.Refresh(desktop);
            await Task.Delay(3000);
            DesktopIcons.Point? afterRefresh = null;
            for (var i = 0; i < 20 && (afterRefresh = DesktopIcons.PositionOf(path)) == null; i++) await Task.Delay(250);
            notes.Add($"after the app exited: {afterExit?.ToString() ?? "not shown"}; after the desktop was read again: {afterRefresh?.ToString() ?? "not shown"}");
            var stray = Others().Except(before).ToArray();
            notes.Add("left in the desktop folder besides the file: " + (stray.Length == 0 ? "nothing" : string.Join(", ", stray)));
            Check(afterExit != null && Distance(afterExit.Value, placed) <= 4, $"after the app exited the icon is where it was ({afterExit?.ToString() ?? "not shown"}, was {placed})");
            Check(afterRefresh != null && Distance(afterRefresh.Value, placed) <= 4, $"after the desktop is read again (F5) the icon is where it was ({afterRefresh?.ToString() ?? "not shown"}, was {placed})");
            Check(stray.Length == 0, "the save leaves no other file in the desktop folder: " + string.Join(", ", stray));
            Check(Disk(path).Replace("\r\n", "\n") == "# DESK01\n\nfirst words edited\n", "the file holds the edit: " + Disk(path).Replace("\n", "\\n"));
        }
        finally
        {
            // The app back for the cases after this one (it was closed here, or a check failed before), the setting as it
            // was, the document's tab closed; the file off the desktop.
            try
            {
                Client? again = null;
                if (Process.GetProcesses().All(p => p.Id != hostPid)) again = await StartHostAgain(notes, "e2e DESK01 after");
                using var c = again ?? await Session("e2e DESK01 cleanup");
                var docs = (JArray)(await c.Call("document.list"))["documents"]!;
                foreach (var d in docs.Where(d => string.Equals((string?)d["path"], path, StringComparison.OrdinalIgnoreCase)))
                    try { await c.Call("document.close", new { documentId = (string)d["documentId"]! }); } catch { }
                var windowId = (string)((JArray)(await c.Call("window.list"))["windows"]!).First()["windowId"]!;
                await c.Call("test.settings.set", new { windowId, name = "KeepUnsavedOnClose", value = false });
            }
            catch (Exception ex) { notes.Add("cleanup: " + ex.Message.Split('\n')[0]); }
            foreach (var left in Directory.GetFiles(desktop, "*e2e-desk01.md*"))
                try { File.Delete(left); } catch (Exception ex) { notes.Add("could not delete " + left + ": " + ex.Message); }
        }
    }
}
