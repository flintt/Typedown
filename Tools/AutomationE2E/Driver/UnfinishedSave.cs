using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;

internal static partial class Program
{
    /// <summary>
    /// DESK02 (the user, 2026-12-06): a save cut off between the two renames of the system's replace (d9e29566) - the
    /// power gone, the app ended - leaves no file under the name: the content before the save renamed aside to
    /// "&lt;name&gt;~RF&lt;hex&gt;.TMP", the new content in the save's hidden temp ".&lt;name&gt;.&lt;guid&gt;.tmp" beside it. That state
    /// made by hand in a folder of its own, the file opened as a reader opens it again (File > Open Recent, clicked): the
    /// text shown is the new content, the file is back on disk under its name (not hidden), a notice names it, and nothing
    /// else is left in the folder.
    /// </summary>
    private static async Task DESK02(List<string> notes)
    {
        var folder = Path.Combine(fixtures, "desk02");
        if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
        Directory.CreateDirectory(folder);
        var keepPath = Path.Combine(folder, "desk02-keep.md");
        var path = Path.Combine(folder, "desk02 notes.md");
        File.WriteAllText(keepPath, "# DESK02 keep\n");
        File.WriteAllText(path, "# DESK02\n\nbefore the save\n");
        using var c = await Session("e2e DESK02");
        var keep = await Open(c, keepPath);
        var windowId = await WindowIdOf(c, keep);
        var window = await WindowOf(windowId, c);
        string? opened = null;
        try
        {
            await c.Call("test.notices.clear", new { windowId });
            // In the recent list, the first: opened and closed.
            var first = await Open(c, path);
            await Task.Delay(300);
            await c.Call("document.close", new { documentId = first });
            await Task.Delay(500);

            // The save cut off between its renames: the file aside under the system's "~RF" name (its content the one
            // before the save), the new content in the save's own temp, hidden and temporary, written whole.
            var aside = path + "~RF2c4e1.TMP";
            File.Move(path, aside);
            var temp = Path.Combine(folder, $".{Path.GetFileName(path)}.{Guid.NewGuid():N}.tmp");
            File.WriteAllText(temp, "# DESK02\n\nthe new content\n");
            File.SetAttributes(temp, FileAttributes.Hidden | FileAttributes.Temporary);
            File.SetLastWriteTimeUtc(aside, DateTime.UtcNow.AddMinutes(-5));
            notes.Add("before: " + string.Join(", ", Directory.GetFiles(folder).Select(Path.GetFileName).OrderBy(n => n)));

            await FileMenuByClick(window);
            var entry = await MenuEntry(window, "OpenRecentSubMenu", "RecentFile-0");
            Check(SamePath(entry.Current.HelpText, path), $"Open Recent's first entry is the file ({entry.Current.HelpText})");
            await Click(window, entry, Mouse.Left);

            string? Find(JArray docs) => docs.FirstOrDefault(d => SamePath((string?)d["path"], path))?["documentId"]?.ToString();
            await Eventually(async () => (opened = Find((JArray)(await c.Call("document.list"))["documents"]!)) != null, 8000, 200);
            string? dialog = null;
            if (opened == null)
                try { dialog = (await c.Call("test.dialogs.dismiss")).ToString(Newtonsoft.Json.Formatting.None); } catch { }
            Check(opened != null, "the file opens from Open Recent" + (dialog != null ? "; a dialog instead: " + dialog : ""));
            var shown = ((string?)(await Get(c, opened!))["text"] ?? "").Replace("\r\n", "\n");
            notes.Add("shown: " + shown.Replace("\n", "\\n"));
            Check(shown.Contains("the new content") && !shown.Contains("before the save"), "the text shown is the save's new content: " + shown.Replace("\n", "\\n"));
            Check(File.Exists(path) && Disk(path).Replace("\r\n", "\n") == "# DESK02\n\nthe new content\n", "the file is back on disk under its name with the new content");
            var attributes = File.GetAttributes(path);
            Check((attributes & (FileAttributes.Hidden | FileAttributes.Temporary)) == 0, "the file is not hidden or temporary: " + attributes);

            JObject state = new();
            await Eventually(async () => ((JArray)(state = (JObject)await c.Call("test.notices.state", new { windowId }))["entries"]!)
                .Any(e => ((string?)e["key"])?.StartsWith("saveRecovered") == true), 5000, 200);
            var line = ((JArray)state["entries"]!).FirstOrDefault(e => ((string?)e["key"])?.StartsWith("saveRecovered") == true);
            notes.Add("notices: " + state.ToString(Newtonsoft.Json.Formatting.None));
            Check(line != null && ((string?)line["text"])?.Contains(Path.GetFileName(path)) == true, "a notice says the file was put back, naming it");
            Check(((JArray)state["cards"]!).Any(k => ((string?)k)?.StartsWith("saveRecovered") == true), "its card shows");
            var card = FindIn(window, "SaveRecoveredNoticeText");
            Check(card != null && card.Current.Name.Contains(Path.GetFileName(path)), "the card's text is on the window: " + card?.Current.Name);
            notes.Add("shot: " + Screenshot("DESK02-notice"));

            var left = Directory.GetFiles(folder).Select(Path.GetFileName).Where(n => n != Path.GetFileName(keepPath) && n != Path.GetFileName(path)).ToArray();
            Check(left.Length == 0, "nothing else left in the folder: " + string.Join(", ", left));
        }
        finally
        {
            try { await c.Call("test.dialogs.dismiss"); } catch { }
            await CloseMenus();
            if (FindIn(window, "SaveRecoveredNoticeClose") is { } close) try { Invoke(close); } catch { }
            foreach (var id in new[] { opened, keep })
                if (id != null) try { await c.Call("document.close", new { documentId = id }); } catch { }
            try { Directory.Delete(folder, recursive: true); } catch (Exception ex) { notes.Add("could not delete " + folder + ": " + ex.Message); }
        }
    }
}
