using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Automation;
using Microsoft.Win32;
using Newtonsoft.Json.Linq;

// Settings > General > Markdown file icon (todo 78, Services.FileTypeIcon): what the setting writes for Explorer, under a
// classes root of the case's own (test.fileIcon.setup) - never the user's HKCU\Software\Classes.
internal static partial class Program
{
    private static async Task MF01(List<string> notes)
    {
        using var c = await Session("e2e MF01");
        var windowId = (string)((JArray)(await c.Call("window.list"))["windows"]!)[0]["windowId"]!;
        var window = await WindowOf(windowId, c);
        var testKey = @"Software\AutomationE2E-MF01-" + Guid.NewGuid().ToString("N")[..8];
        var root = testKey + @"\Classes";
        var folder = Path.Combine(fixtures, "mf01");
        Directory.CreateDirectory(folder);
        // A picture that is not square, for the icon of every size made from it.
        var png = Path.Combine(folder, "mf01.png");
        using (var picture = new System.Drawing.Bitmap(120, 80))
        {
            using (var g = System.Drawing.Graphics.FromImage(picture))
            {
                g.Clear(System.Drawing.Color.Transparent);
                g.FillEllipse(System.Drawing.Brushes.OrangeRed, 10, 5, 100, 70);
            }
            picture.Save(png, System.Drawing.Imaging.ImageFormat.Png);
        }
        var notIcon = Fixture("mf01-not-an-icon.txt", "not a picture\n");

        async Task<JObject> Setup(object args) => (JObject)(await c.Call("test.fileIcon.setup", args))!;
        async Task<int> Choice() => (int)(await c.Call("test.settings.get", new { windowId, name = "MarkdownFileIcon" }))["value"]!;
        async Task<string> Setting(string name) => (string)(await c.Call("test.settings.get", new { windowId, name }))["value"]!;
        async Task<bool> Registered() => (bool)(await c.Call("test.settings.get", new { windowId, name = "MarkdownFileTypeRegistered" }))["value"]!;
        string? Value(string key, string name = "")
        {
            using var k = Registry.CurrentUser.OpenSubKey(root + "\\" + key);
            return k?.GetValue(name) as string;
        }
        bool KeyThere(string key)
        {
            using var k = Registry.CurrentUser.OpenSubKey(root + (key == "" ? "" : "\\" + key));
            return k != null;
        }
        // The page made afresh: its rows are loaded for the mode the case set (x:Load at the page's making). From the
        // document: Settings/General asked for on the settings leaves them (Ctrl+,).
        async Task OpenGeneral()
        {
            await c.Call("test.window.navigate", new { windowId, route = "Main" });
            await Task.Delay(800);
            await c.Call("test.window.navigate", new { windowId, route = "Settings/General" });
            await Activate(window);
            await WaitFor(window, "LanguageComboBox", 8000);
            await Task.Delay(500);
        }
        // A choice made in the box as a person does: opened, the item selected.
        async Task Choose(int index)
        {
            var combo = await WaitFor(window, "MarkdownFileIcon", 5000);
            // Focused, the page scrolls it into view: its list opens where it is.
            try { combo.SetFocus(); } catch { }
            await Task.Delay(300);
            ((ExpandCollapsePattern)combo.GetCurrentPattern(ExpandCollapsePattern.Pattern)).Expand();
            await Task.Delay(500);
            var items = Deep.All(combo, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.ListItem)).Cast<AutomationElement>().ToList();
            Check(items.Count == 3, $"three icons offered ({string.Join(", ", items.Select(i => i.Current.Name))})");
            ((SelectionItemPattern)items[index].GetCurrentPattern(SelectionItemPattern.Pattern)).Select();
            await Task.Delay(300);
            try { ((ExpandCollapsePattern)combo.GetCurrentPattern(ExpandCollapsePattern.Pattern)).Collapse(); } catch { }
        }
        async Task<bool> Until(Func<Task<bool>> condition, int timeoutMs = 5000)
        {
            for (var waited = 0; waited < timeoutMs; waited += 200)
            {
                if (await condition()) return true;
                await Task.Delay(200);
            }
            return await condition();
        }
        int[]? IconSizes(string path)
        {
            var data = File.ReadAllBytes(path);
            if (data.Length < 22 || BitConverter.ToUInt16(data, 2) != 1) return null;
            return Enumerable.Range(0, BitConverter.ToUInt16(data, 4)).Select(i => data[6 + 16 * i] == 0 ? 256 : (int)data[6 + 16 * i]).ToArray();
        }

        try
        {
            // ---- an installed copy: only the icon, over the machine's file type ----
            var info = await Setup(new { windowId, classesRoot = root, mode = "installed", pick = png });
            var progId = (string)info["progId"]!;
            var exe = (string)info["exe"]!;
            var appFolder = (string)info["appFolder"]!;
            notes.Add($"mode {info["mode"]}, file type {progId}, root HKCU\\{root}");
            await OpenGeneral();
            Check(FindIn(window, "MarkdownFileIcon") != null, "the setting is on the General page");
            Check(FindIn(window, "MarkdownFileTypeRegister") == null, "an installed copy has no Register row");
            Check(await Choice() == 0, "the Markdown icon is the default");

            await Choose(1);
            Check(await Until(async () => Value(progId + @"\DefaultIcon") == exe + ",0"), $"App icon: DefaultIcon is the exe's ({Value(progId + @"\DefaultIcon") ?? "none"})");
            Check(Value(progId) == progId.Replace(".Markdown", " Markdown"), $"with the file type's name ({Value(progId)})");
            Check(!KeyThere(progId + @"\shell"), "and no open command: the installer's stays");
            Check(await Choice() == 1, "the setting is App icon");

            await Choose(2);
            Check(await Until(async () => await Choice() == 2), "Custom with a .png: the setting is Custom");
            var custom = await Setting("MarkdownFileIconPath");
            var sizes = File.Exists(custom) ? IconSizes(custom) : null;
            notes.Add($"custom icon {Path.GetFileName(custom)}: sizes {(sizes == null ? "none" : string.Join(",", sizes))}");
            Check(Path.GetDirectoryName(custom)!.Equals(Path.Combine(testRoot, "data"), StringComparison.OrdinalIgnoreCase), "made in the app's data folder");
            Check(sizes != null && sizes.SequenceEqual(new[] { 16, 24, 32, 48, 64, 256 }), "an icon file of six sizes");
            Check(await Until(async () => Value(progId + @"\DefaultIcon") == custom), $"DefaultIcon is it ({Value(progId + @"\DefaultIcon")})");

            await Choose(0);
            Check(await Until(async () => !KeyThere(progId)), "Markdown document: the user's override is gone (the installer's icon shows)");
            Check(await Choice() == 0, "the setting is Markdown document");

            // A file that is no picture: said so, nothing changes.
            await Setup(new { windowId, pick = notIcon });
            await Choose(2);
            var closed = new JArray();
            for (var i = 0; i < 25 && closed.Count == 0; i++)
            {
                await Task.Delay(200);
                closed = (JArray)(await c.Call("test.dialogs.dismiss", new { windowId }))["closed"]!;
            }
            notes.Add("a text file picked: dialogs closed " + string.Join(", ", closed));
            Check(closed.Count == 1, "a text file picked: the app says it cannot be used");
            Check(await Until(async () => await Choice() == 0), "and the setting stays Markdown document");
            Check(!KeyThere(progId), "nothing written");

            // The custom file gone: the start's check goes back to the default.
            await Setup(new { windowId, pick = png });
            await Choose(2);
            Check(await Until(async () => await Choice() == 2 && Value(progId + @"\DefaultIcon") == custom), "Custom again: the same icon file");
            File.Delete(custom);
            await Setup(new { windowId, check = true });
            Check(await Until(async () => await Choice() == 0), "the file deleted, the start's check sets the Markdown icon back");
            Check(await Setting("MarkdownFileIconPath") == "", "and forgets the file");
            Check(await Until(async () => !KeyThere(progId)), "and the override is gone");

            // ---- a portable copy: the whole file type, registered and taken away ----
            await Setup(new { windowId, mode = "portable" });
            await OpenGeneral();
            Check(!KeyThere(progId) && !KeyThere(".md"), "nothing registered before it is asked for");
            Invoke(await WaitFor(window, "MarkdownFileTypeRegister", 5000));
            var shipped = appFolder + @"\Assets\MarkdownFile.ico";
            Check(await Until(async () => Value(progId + @"\DefaultIcon") == shipped), $"Register: DefaultIcon is the shipped Markdown icon ({Value(progId + @"\DefaultIcon") ?? "none"})");
            Check(File.Exists(shipped) && IconSizes(shipped) is { Length: > 1 }, "which is beside the app, an icon file of several sizes");
            Check(Value(progId + @"\shell\open\command") == $"\"{exe}\" \"%1\"", $"the open command is this exe ({Value(progId + @"\shell\open\command")})");
            var extensions = new[] { ".md", ".markdown", ".mdown", ".mkdn", ".mkd", ".mdwn", ".mdtxt", ".mdtext", ".rmd" };
            var listed = extensions.Where(e => { using var k = Registry.CurrentUser.OpenSubKey(root + "\\" + e + @"\OpenWithProgids"); return k?.GetValueNames().Contains(progId) == true; }).ToList();
            notes.Add("Open with: " + string.Join(" ", listed));
            Check(listed.Count == extensions.Length, "offered in Open with for every Markdown extension");
            Check(!KeyThere(".txt"), "not for .txt");
            Check(await Registered(), "the setting says registered");

            await Choose(1);
            Check(await Until(async () => Value(progId + @"\DefaultIcon") == exe + ",0"), "App icon: DefaultIcon is the exe's");
            Check(Value(progId + @"\shell\open\command") != null, "the file type stays registered");

            Invoke(await WaitFor(window, "MarkdownFileTypeUnregister", 5000));
            Check(await Until(async () => !KeyThere(progId)), "Remove from Windows: the file type is gone");
            var left = new List<string>();
            using (var classes = Registry.CurrentUser.OpenSubKey(root)) if (classes != null) left.AddRange(classes.GetSubKeyNames());
            notes.Add("left under the root: " + (left.Count == 0 ? "nothing" : string.Join(" ", left)));
            Check(left.Count == 0, "and every extension key it made");
            Check(!await Registered(), "the setting says not registered");
            await WaitFor(window, "MarkdownFileTypeRegister", 5000);

            // ---- the Store's package: not offered ----
            await Setup(new { windowId, mode = "store" });
            await OpenGeneral();
            Check(FindIn(window, "MarkdownFileIcon") == null && FindIn(window, "MarkdownFileTypeRegister") == null, "the Store's package does not offer it");
        }
        finally
        {
            try { await c.Call("test.window.navigate", new { windowId, route = "Main" }); } catch { }
            try { await c.Call("test.dialogs.dismiss", new { windowId }); } catch { }
            try { await c.Call("test.settings.set", new { windowId, name = "MarkdownFileIcon", value = 0 }); } catch { }
            try { await c.Call("test.settings.set", new { windowId, name = "MarkdownFileIconPath", value = "" }); } catch { }
            try { await c.Call("test.settings.set", new { windowId, name = "MarkdownFileTypeRegistered", value = false }); } catch { }
            try { await Setup(new { windowId, classesRoot = "", mode = "", pick = "" }); } catch { }
            try { Registry.CurrentUser.DeleteSubKeyTree(testKey, throwOnMissingSubKey: false); } catch { }
        }
    }
}
