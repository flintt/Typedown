using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;

/// <summary>
/// HM01: Help > User guide opens the user guide in the interface's language (English or Chinese; German once the
/// interface is switched to German) as a tab, from a copy in
/// the app's data folder (the shipped one is in a read-only folder), and Help > About opens the About page of the
/// settings. The Store package had no user guide at all, and the app no way to open one.
/// </summary>
internal static partial class Program
{
    private static async Task HM01(List<string> notes)
    {
        using var c = await Session("e2e HM01");
        var windowId = (string)((JArray)(await c.Call("window.list"))["windows"]!)[0]["windowId"]!;
        var window = await WindowOf(windowId, c);
        try
        {
            await Activate(window);
            await InvokeMenuBarItem(window, "UserGuideItem");
            JToken? guide = null;
            for (var i = 0; i < 40 && guide == null; i++)
            {
                await Task.Delay(150);
                guide = ((JArray)(await c.Call("document.list", new { windowId }))["documents"]!)
                    .FirstOrDefault(d => ((string?)d["path"] ?? "").Contains("user-guide", StringComparison.OrdinalIgnoreCase));
            }
            Check(guide != null, "Help > User guide opened the user guide as a tab");
            var path = (string)guide!["path"]!;
            notes.Add("opened: " + path);
            Check(path.Contains(@"\guide\", StringComparison.OrdinalIgnoreCase), "from the copy in the app's data folder, not the read-only one beside the app");
            var text = (string?)(await Get(c, (string)guide["documentId"]!))["text"] ?? "";
            var english = path.EndsWith("user-guide.en.md", StringComparison.OrdinalIgnoreCase);
            notes.Add($"{(english ? "English" : "Chinese")} guide, {text.Length} characters, starts {Newtonsoft.Json.JsonConvert.SerializeObject(text.Split('\n')[0])}");
            // Under the edition's own name in an edition (the copy has the brand replaced).
            Check(text.Length > 5000 && System.Text.RegularExpressions.Regex.IsMatch(text, english ? @"^# \w+ User Guide" : @"^# \w+ 使用说明"), "the whole guide, in the language of its file");
            // An edition's supplement beside the guide is at the end of the copy opened.
            var supplement = Path.Combine(Path.GetDirectoryName(hostExe)!, "Resources", "Guide", english ? "user-guide.edition.en.md" : "user-guide.edition.md");
            if (File.Exists(supplement))
            {
                var first = File.ReadAllLines(supplement).First(l => l.StartsWith("#"));
                notes.Add("supplement: " + first);
                Check(text.Contains(first) && text.IndexOf(first, StringComparison.Ordinal) > text.Length / 2, "the edition's supplement is at the end of the guide");
            }

            // In German (a translation of the English guide, docs/user-guide.de.md, the edition's German supplement after
            // it): the language set in the settings, not the system's, picks the guide.
            var language = (string?)(await c.Call("test.settings.get", new { windowId, name = "Language" }))["value"] ?? "";
            try
            {
                await c.Call("test.settings.set", new { windowId, name = "Language", value = "de" });
                await Task.Delay(800);
                await Activate(window);
                await InvokeMenuBarItem(window, "UserGuideItem");
                JToken? german = null;
                for (var i = 0; i < 40 && german == null; i++)
                {
                    await Task.Delay(150);
                    german = ((JArray)(await c.Call("document.list", new { windowId }))["documents"]!)
                        .FirstOrDefault(d => ((string?)d["path"] ?? "").EndsWith("user-guide.de.md", StringComparison.OrdinalIgnoreCase));
                }
                Check(german != null, "with the interface in German, Help > User guide opened the German guide (user-guide.de.md)");
                var germanText = (string?)(await Get(c, (string)german!["documentId"]!))["text"] ?? "";
                var shipped = Path.Combine(Path.GetDirectoryName(hostExe)!, "Resources", "Guide");
                var title = File.ReadAllLines(Path.Combine(shipped, "user-guide.de.md"))[0].TrimStart('\uFEFF');
                notes.Add($"German guide, {germanText.Length} characters, starts {Newtonsoft.Json.JsonConvert.SerializeObject(germanText.Split('\n')[0])}");
                Check(germanText.Length > 5000 && System.Text.RegularExpressions.Regex.IsMatch(germanText.TrimStart('\uFEFF'), "^" + System.Text.RegularExpressions.Regex.Escape(title).Replace("Typedown", @"\w+")), // brand-ok
                    "the whole German guide, its title under the app's name");
                var germanSupplement = Path.Combine(shipped, "user-guide.edition.de.md");
                if (File.Exists(germanSupplement))
                {
                    var first = File.ReadAllLines(germanSupplement).First(l => l.StartsWith("#"));
                    Check(germanText.IndexOf(first, StringComparison.Ordinal) > germanText.Length / 2, "the edition's German supplement is at the end of the German guide");
                }
                try { await c.Call("document.close", new { documentId = (string)german["documentId"]! }); } catch { }
            }
            finally
            {
                try { await c.Call("test.settings.set", new { windowId, name = "Language", value = language }); } catch { }
                await Task.Delay(800);
            }

            await Activate(window);
            await InvokeMenuBarItem(window, "AboutItem");
            var about = await WaitFor(window, "FeedBackButton", 8000);
            Check(about != null, "Help > About opened the About page");
        }
        finally
        {
            try { await c.Call("test.window.navigate", new { windowId, route = "Main" }); } catch { }
        }
    }
}
