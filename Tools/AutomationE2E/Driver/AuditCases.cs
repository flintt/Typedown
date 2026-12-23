using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Typedown.Automation;

/// <summary>
/// The audit of 2026-12-07's five high findings, each driven in the real window (they were found by reading the code):
/// AS01 (A5) a file opened with a crash backup while auto-save is on, the "restore?" question left up past the save
/// timer; TS01 (A1) ISO timestamps pasted, copied, cut, saved and written by a client; XP01 (A3) the page naming a
/// file for the host to write; XS01 (A2, A4) script in a document's raw HTML and in pasted web content.
/// </summary>
internal static partial class Program
{
    // A5. Before the fix: the previous document's text was in b.md after the first wait, and b.md's backup gone.
    private static async Task AS01(List<string> notes)
    {
        using var c = await Session("e2e AS01");
        using var opener = await Session("e2e AS01 opener");
        const string textA = "# AS01 A\n\nThe document shown before.\n";
        const string textB = "# AS01 B\n\nWhat is on disk.\n";
        const string unsavedB = "# AS01 B\n\nWhat is on disk.\n\nTyped, never saved.\n";
        var pathA = Fixture("as01-a.md", textA);
        var pathB = Fixture("as01-b.md", textB);
        var backups = Path.Combine(testRoot, "data", "Backup");
        var a = await Open(c, pathA);
        var windowId = await WindowIdOf(c, a);
        var autoSave = (bool)(await c.Call("test.settings.get", new { windowId, name = "AutoSave" }))["value"]!;
        var keep = (bool)(await c.Call("test.settings.get", new { windowId, name = "KeepUnsavedOnClose" }))["value"]!;
        string? b = null;
        try
        {
            await c.Call("test.settings.set", new { windowId, name = "KeepUnsavedOnClose", value = false });
            await c.Call("test.settings.set", new { windowId, name = "AutoSave", value = false });

            // B's crash backup, made as the app makes one: changed and not saved, in a background tab, a backup pass.
            b = await Open(c, pathB);
            await c.Call("document.replace", new { documentId = b, baseRevision = await Revision(c, b), text = unsavedB });
            await c.Call("document.focus", new { documentId = a });
            await Task.Delay(500);
            await c.Call("test.backup.run");
            string? backupFile = null;
            await Eventually(() => Task.FromResult((backupFile = Directory.Exists(backups) ? Directory.GetFiles(backups, "*_as01-b.md").FirstOrDefault() : null) != null), 5000);
            if (backupFile == null) throw new CaseFailed("no backup of as01-b.md was made");
            Check(Disk(backupFile) == unsavedB, "B's backup holds its unsaved text");
            // B closed as it is on disk; the backup put back, as a crash would have left it.
            await c.Call("document.focus", new { documentId = b });
            await c.Call("document.replace", new { documentId = b, baseRevision = await Revision(c, b), text = textB });
            await c.Call("document.save", new { documentId = b });
            await c.Call("document.close", new { documentId = b });
            b = null;
            Check(Disk(pathB) == textB, "B on disk as it was before the case's own steps");

            async Task<string?> DialogTitle()
            {
                try { return (string?)(await c.Call("test.dialog.press", new { windowId, button = "none" }))["title"] ?? ""; }
                catch (JsonRpcRemoteException) { return null; }
            }

            foreach (var restore in new[] { false, true })
            {
                var what = restore ? "Restore" : "Delete";
                File.WriteAllBytes(backupFile, new System.Text.UTF8Encoding(false).GetBytes(unsavedB));
                // A shown, loaded and saved, auto-save on: the audit's conditions.
                await c.Call("document.focus", new { documentId = a });
                await c.Call("test.settings.set", new { windowId, name = "AutoSave", value = true });
                await Task.Delay(1500);
                var opening = opener.Call("document.open", new { path = pathB, reveal = "document" });
                string? title = null;
                if (!await Eventually(async () => (title = await DialogTitle()) != null, 15000, 250))
                    throw new CaseFailed($"({what}) no restore question came up when B was opened");
                // The question stays up over two turns of the save timer (5 s each).
                await Task.Delay(12500);
                var diskDuring = Disk(pathB);
                var backupDuring = File.Exists(backupFile) ? Disk(backupFile) : null;
                notes.Add($"{what}: question '{title}' up 12.5 s; B on disk {JsonConvert.SerializeObject(diskDuring)}, backup {(backupDuring == null ? "gone" : backupDuring == unsavedB ? "kept" : JsonConvert.SerializeObject(backupDuring))}");
                Check(diskDuring == textB, $"({what}) while the restore question is up, B on disk is still B's own text (it held {JsonConvert.SerializeObject(diskDuring)})");
                Check(backupDuring == unsavedB, $"({what}) and B's backup is still there with its unsaved text ({(backupDuring == null ? "gone" : JsonConvert.SerializeObject(backupDuring))})");
                Check(Disk(pathA) == textA, $"({what}) and A on disk is A");
                await PressDialogButton(c, windowId, restore ? DialogButton.Primary : DialogButton.Secondary);
                b = (string)(await opening)["documentId"]!;
                var shown = Lines((string?)(await Get(c, b))["text"]);
                if (!restore)
                {
                    Check(shown == textB, $"(Delete) B shows what is on disk ({JsonConvert.SerializeObject(shown)})");
                    // Past another turn of the timer: still its own.
                    await Task.Delay(6500);
                    Check(Disk(pathB) == textB, $"(Delete) B on disk is B's own text afterwards too ({JsonConvert.SerializeObject(Disk(pathB))})");
                    Check(!File.Exists(backupFile), "(Delete) the backup is deleted, as asked");
                }
                else
                {
                    Check(shown == unsavedB, $"(Restore) B shows its unsaved text ({JsonConvert.SerializeObject(shown)})");
                    // Restored text is a change auto-save writes: B's own, into B.
                    var saved = await Eventually(() => Task.FromResult(Disk(pathB) == unsavedB), 15000, 500);
                    Check(saved, $"(Restore) auto-save writes the restored text into B ({JsonConvert.SerializeObject(Disk(pathB))})");
                }
                Check(Disk(pathA) == textA, $"({what}) A on disk is A afterwards");
                Check(Lines((string?)(await Get(c, a))["text"]) == textA, $"({what}) and A's tab holds A");
                // B closed again for the next round, on disk as at the start.
                await c.Call("test.settings.set", new { windowId, name = "AutoSave", value = false });
                await c.Call("document.replace", new { documentId = b, baseRevision = await Revision(c, b), text = textB });
                await c.Call("document.save", new { documentId = b });
                await c.Call("document.close", new { documentId = b });
                b = null;
            }
        }
        finally
        {
            try { await c.Call("test.dialogs.dismiss", new { windowId }); } catch { }
            try { await c.Call("test.settings.set", new { windowId, name = "AutoSave", value = autoSave }); } catch { }
            try { await c.Call("test.settings.set", new { windowId, name = "KeepUnsavedOnClose", value = keep }); } catch { }
            if (b != null) try { await c.Call("document.close", new { documentId = b }); } catch { }
            try { await c.Call("document.close", new { documentId = a }); } catch { }
            try { foreach (var f in Directory.GetFiles(backups, "*_as01-b.md")) File.Delete(f); } catch { }
        }
    }

    // A1. Before the fix: the clipboard held "2026/12/7 10:30:00" (or the region's form), and the host's text after the
    // second paste was another length than the page's.
    private static async Task TS01(List<string> notes)
    {
        using var c = await Session("e2e TS01");
        const string start = "# TS01\n\nfirst\n";
        var path = Fixture("ts01.md", start);
        var id = await Open(c, path);
        var windowId = await WindowIdOf(c, id);
        var window = await WindowOf(windowId, c);
        var autoSave = (bool)(await c.Call("test.settings.get", new { windowId, name = "AutoSave" }))["value"]!;
        async Task<string> Text() => Lines((string?)(await Get(c, id))["text"]);
        async Task<string> PageText() => Lines((string?)(await c.Call("test.editor.pageText", new { documentId = id }))["text"]);
        string Show(string? t) => JsonConvert.SerializeObject(t);
        void Put(string text) => PutFormats(new[] { (13u, System.Text.Encoding.Unicode.GetBytes(text + "\0")) });
        try
        {
            await c.Call("window.setView", new { windowId, mode = "visual" });
            await c.Call("test.settings.set", new { windowId, name = "AutoSave", value = false });
            foreach (var stamp in new[] { "2026-12-07T10:30:00Z", "2026-12-07T10:30:00", "2026-12-07T10:30:00+08:00" })
            {
                await c.Call("document.replace", new { documentId = id, text = start, baseRevision = await Revision(c, id) });
                await Task.Delay(800);
                await Activate(window);
                await c.Call("test.editor.focus", new { windowId });
                await Task.Delay(200);
                Chord("Ctrl+End");
                Chord("Enter");
                await Task.Delay(300);
                TypeText("Deployed at ");
                await Eventually(async () => (await Text()).Contains("Deployed at"), 5000);
                // Two pastes one after the other: the second one's change is the timestamp alone.
                Put(stamp);
                Chord("Ctrl+V");
                await Eventually(async () => (await PageText()).Contains("Deployed at " + stamp), 5000);
                Chord("Ctrl+V");
                await Eventually(async () => (await PageText()).Contains(stamp + stamp), 5000);
                TypeText(" ok");
                var want = start + "\nDeployed at " + stamp + stamp + " ok\n";
                await Eventually(async () => (await PageText()).Contains(" ok"), 5000);
                await Task.Delay(700);
                var page = await PageText();
                var host = await Text();
                notes.Add($"{stamp}: pasted twice and typed after: host {Show(host)}");
                Check(page.TrimEnd('\n') == want.TrimEnd('\n'), $"{stamp}: the page holds what was typed and pasted ({Show(page)})");
                Check(host == page, $"{stamp}: the host's text is the page's after a pasted timestamp and typing (host {Show(host)}, page {Show(page)})");

                // A paragraph that is the timestamp alone: selected, copied, cut, pasted back.
                Chord("Enter");
                await Task.Delay(300);
                Chord("Ctrl+V");
                await Eventually(async () => (await PageText()).TrimEnd('\n').EndsWith("\n" + stamp), 5000);
                Put("something else");
                Chord("Shift+Home");
                await Task.Delay(200);
                Chord("Ctrl+C");
                string? clip = null;
                await Eventually(() => Task.FromResult((clip = ClipboardText()) != "something else"), 5000, 100);
                Check(clip == stamp, $"{stamp}: Ctrl+C on the timestamp puts it on the clipboard as written (clipboard {Show(clip)})");
                Put("something else");
                Chord("Ctrl+X");
                await Eventually(() => Task.FromResult((clip = ClipboardText()) != "something else"), 5000, 100);
                Check(clip == stamp, $"{stamp}: Ctrl+X too (clipboard {Show(clip)})");
                await Eventually(async () => !(await PageText()).TrimEnd('\n').EndsWith("\n" + stamp), 5000);
                Chord("Ctrl+V");
                await Eventually(async () => (await PageText()).TrimEnd('\n').EndsWith("\n" + stamp), 5000);
                await Task.Delay(700);
                page = await PageText();
                host = await Text();
                Check(host == page && host.TrimEnd('\n').EndsWith("\n" + stamp), $"{stamp}: cut and pasted back, the host's text is the page's (host {Show(host)}, page {Show(page)})");

                // Saved: the file holds the timestamps as written.
                Chord("Ctrl+S");
                await Eventually(() => Task.FromResult(Lines(Disk(path)).Contains(stamp + stamp + " ok")), 8000);
                var disk = Lines(Disk(path));
                Check(disk == host, $"{stamp}: the saved file is the text shown (file {Show(disk)}, host {Show(host)})");

                // A client's write whose whole text is a timestamp, read back by the client.
                await c.Call("document.replace", new { documentId = id, text = stamp, baseRevision = await Revision(c, id) });
                await Task.Delay(800);
                var read = await Get(c, id);
                Check(read["text"]!.Type == JTokenType.String && Lines((string?)read["text"]).TrimEnd('\n') == stamp, $"{stamp}: a client's write of the timestamp alone reads back as written ({read["text"]!.Type} {Show(read["text"]!.ToString())})");
                Check((await PageText()).TrimEnd('\n') == stamp, $"{stamp}: and the page shows it");
            }
        }
        finally
        {
            try { await c.Call("test.settings.set", new { windowId, name = "AutoSave", value = autoSave }); } catch { }
            try { await c.Call("document.replace", new { documentId = id, text = start, baseRevision = await Revision(c, id) }); } catch { }
            try { await c.Call("document.save", new { documentId = id }); } catch { }
            try { await c.Call("document.close", new { documentId = id }); } catch { }
        }
    }

    // What a script in the page would do: an invoke sent as the page's own transport sends one; the replies are kept
    // in the page (the host answers an invoke with a message named by its id).
    private static string PageInvoke(string id, string name, string argsJson) =>
        "(() => { if (!window.__auditReplies) { window.__auditReplies = {}; window.chrome.webview.addEventListener('message', e => { try { const m = typeof e.data === 'string' ? JSON.parse(e.data) : e.data; if (m && typeof m.name === 'string' && m.name.startsWith('audit-')) window.__auditReplies[m.name] = m.args; } catch (x) {} }); }"
        + $" window.chrome.webview.postMessage(JSON.stringify({{ type: 'invoke', id: {JsonConvert.SerializeObject(id)}, name: {JsonConvert.SerializeObject(name)}, args: {argsJson} }})); return 'sent'; }})()";

    // A3. Before the fix: the page's answer named the file, and the host wrote it.
    private static async Task XP01(List<string> notes)
    {
        using var c = await Session("e2e XP01");
        var id = await Open(c, Fixture("xp01.md", "# XP01\n\nThe exported paragraph.\n"));
        var windowId = await WindowIdOf(c, id);
        var folder = Directory.CreateDirectory(Path.Combine(fixtures, "xp01-out")).FullName;
        foreach (var f in Directory.GetFiles(folder)) File.Delete(f);
        var asked = Path.Combine(folder, "asked.html");
        var second = Path.Combine(folder, "asked-again.html");
        var planted = Path.Combine(folder, "planted-by-the-page.bat");
        async Task<JToken?> Eval(string script) => (await c.Call("test.editor.eval", new { windowId, script }))["result"];
        async Task<JToken?> Reply(string replyId)
        {
            JToken? reply = null;
            await Eventually(async () => (reply = await Eval($"window.__auditReplies && window.__auditReplies[{JsonConvert.SerializeObject(replyId)}] || null")) is JObject, 8000, 200);
            return reply;
        }
        async Task<bool> NoDialog()
        {
            try { await c.Call("test.dialog.press", new { windowId, button = "none" }); return false; }
            catch (JsonRpcRemoteException) { return true; }
        }
        try
        {
            await c.Call("window.setView", new { windowId, mode = "visual" });
            // The page as a script in it sees it: what the host sends with an export it asks for.
            await Eval("(() => { window.__auditExports = []; window.chrome.webview.addEventListener('message', e => { try { const m = typeof e.data === 'string' ? JSON.parse(e.data) : e.data; if (m && m.name === 'Export') window.__auditExports.push(m.args); } catch (x) {} }); return 'listening'; })()");
            await c.Call("test.export.run", new { windowId, type = "html", path = asked });
            Check(await Eventually(() => Task.FromResult(File.Exists(asked) && new FileInfo(asked).Length > 0), 20000), "an export the host asks for is written to the file it chose");
            await Task.Delay(500);
            var html = Disk(asked);
            Check(html.Contains("The exported paragraph."), "and holds the document");
            var context = (await Eval("window.__auditExports.length ? window.__auditExports[0].context : null")) as JObject;
            if (context == null) throw new CaseFailed("the page was sent no Export message with a context");
            notes.Add("the page is given: " + string.Join(", ", context.Properties().Select(p => p.Name)));

            // 1. An answer nobody asked for, naming a file: with whatever the page was given, and the path added.
            var forged = (JObject)context.DeepClone();
            forged["filePath"] = planted;
            if (forged["configId"] == null) forged["configId"] = 1;
            await Eval(PageInvoke("audit-xp01-1", "ExportCallback", new JObject { ["html"] = "@echo written by the page", ["context"] = forged }.ToString(Formatting.None)));
            var reply = await Reply("audit-xp01-1");
            await Task.Delay(1500);
            notes.Add("a forged answer with a path: " + (reply?.ToString(Formatting.None) ?? "no reply"));
            Check(!File.Exists(planted), "an answer from the page naming a file writes no such file");
            Check((bool?)reply?["data"] != true, "and is refused");
            Check(context["filePath"] == null, "the page is not told the file's path");
            // 2. No ticket at all, and a made-up one.
            await Eval(PageInvoke("audit-xp01-2", "ExportCallback", new JObject { ["html"] = "x", ["context"] = new JObject { ["filePath"] = planted, ["configId"] = context["configId"] ?? 1 } }.ToString(Formatting.None)));
            await Eval(PageInvoke("audit-xp01-3", "ExportCallback", new JObject { ["html"] = "x", ["context"] = new JObject { ["ticket"] = new string('0', 32), ["filePath"] = planted } }.ToString(Formatting.None)));
            await Eval(PageInvoke("audit-xp01-4", "ExportCallback", new JObject { ["html"] = "x" }.ToString(Formatting.None)));
            await Reply("audit-xp01-4");
            await Task.Delay(1500);
            Check(!File.Exists(planted), "nor does one with no ticket, a made-up ticket or no context");
            // 3. The first export's own answer sent again with other content: its file stays as the export wrote it.
            await Eval(PageInvoke("audit-xp01-5", "ExportCallback", new JObject { ["html"] = "replaced by the page", ["context"] = context }.ToString(Formatting.None)));
            reply = await Reply("audit-xp01-5");
            await Task.Delay(1500);
            Check(Disk(asked) == html, "an export's answer sent a second time does not write its file again");
            Check((bool?)reply?["data"] != true, "and is refused");
            Check(Directory.GetFiles(folder).Select(Path.GetFileName).OrderBy(n => n).SequenceEqual(new[] { "asked.html" }), "the folder holds the one file asked for: " + string.Join(", ", Directory.GetFiles(folder).Select(Path.GetFileName)));
            Check(await NoDialog(), "and no dialog came up for any of them");
            // 4. A print nobody asked for (only where exports go by ticket: before, this opened the print preview).
            if (context["ticket"] != null)
            {
                await Eval(PageInvoke("audit-xp01-6", "PrintHTML", new JObject { ["html"] = "<h1>printed by the page</h1>" }.ToString(Formatting.None)));
                reply = await Reply("audit-xp01-6");
                notes.Add("a print nobody asked for: " + (reply?.ToString(Formatting.None) ?? "no reply"));
                Check(reply is JObject && (bool?)reply["data"] != true, "a print the host did not ask for is refused");
            }
            // 5. The next export the host asks for works as before.
            await c.Call("test.export.run", new { windowId, type = "html", path = second });
            Check(await Eventually(() => Task.FromResult(File.Exists(second) && new FileInfo(second).Length > 0), 20000), "the next export is written");
            Check(Disk(second).Contains("The exported paragraph."), "with the document in it");
            // 6. What a script in the page could ask of the browser (the audit of 2026-12-23, L12): a permission is
            // denied without the browser's prompt (before: the prompt, and the answer waited for it), a download is
            // cancelled (before: the file in Downloads and the browser's download bar).
            var downloads = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
            var dropped = "xp01-dropped-" + Guid.NewGuid().ToString("N")[..8] + ".txt";
            await Eval("(() => { window.__xp01Geo = 'asked'; navigator.geolocation.getCurrentPosition(() => window.__xp01Geo = 'given', e => window.__xp01Geo = 'refused ' + e.code); return 1; })()");
            JToken? geo = null;
            await Eventually(async () => (string?)(geo = await Eval("window.__xp01Geo")) != "asked", 5000, 200);
            notes.Add("a location asked for by the page: " + geo);
            Check((string?)geo == "refused 1", "a permission the page asks for is denied at once, without a prompt: " + geo);
            await Eval($"(() => {{ const a = document.createElement('a'); a.href = URL.createObjectURL(new Blob(['written by the page'], {{ type: 'text/plain' }})); a.download = {JsonConvert.SerializeObject(dropped)}; document.body.appendChild(a); a.click(); a.remove(); return 1; }})()");
            await Task.Delay(3000);
            var landed = Directory.Exists(downloads) && Directory.GetFiles(downloads, Path.GetFileNameWithoutExtension(dropped) + "*").Length > 0;
            foreach (var f in Directory.Exists(downloads) ? Directory.GetFiles(downloads, Path.GetFileNameWithoutExtension(dropped) + "*") : Array.Empty<string>()) try { File.Delete(f); } catch { }
            Check(!landed, "a download the page starts is cancelled: nothing in " + downloads);
        }
        finally
        {
            try { await c.Call("test.dialogs.dismiss", new { windowId }); } catch { }
            try { await c.Call("document.close", new { documentId = id }); } catch { }
        }
    }

    // A2, A4. Before the fix: opening the document ran the <ruby>'s script (and through it a host call); the pasted
    // link's text became an element whose handler ran.
    private static async Task XS01(List<string> notes)
    {
        using var c = await Session("e2e XS01");
        string Attack(string mark) =>
            $"window.__xs01=(window.__xs01||'')+'{mark} ';window.chrome.webview.postMessage(JSON.stringify({{type:'invoke',id:'audit-xs01-{mark}',name:'OpenNewWindow',args:'https://xs01-{mark}.invalid/'}}))";
        string Attr(string script) => script.Replace("&", "&amp;").Replace("\"", "&quot;");
        var text = "# XS01\n\n"
            + $"ruby <ruby>x<img src=\"x\" onerror=\"{Attr(Attack("ruby"))}\"></ruby> end\n\n"
            + $"ruby2 <ruby>y<rt>z</rt><svg onload=\"{Attr(Attack("rubysvg"))}\"></svg></ruby> end\n\n"
            + $"inline <img src=\"x\" onerror=\"{Attr(Attack("img"))}\"> <span onmouseover=\"{Attr(Attack("span"))}\" style=\"color:red\">red</span> end\n\n"
            + $"<details ontoggle=\"{Attr(Attack("details"))}\" open><summary>sum</summary>inside</details>\n\n"
            + $"<iframe srcdoc=\"&lt;script&gt;parent.{Attr(Attack("iframe"))}&lt;/script&gt;\"></iframe>\n\n"
            + $"<svg><script>{Attack("svgscript")}</script></svg>\n\n"
            + "[a link](javascript:window.__xs01=(window.__xs01||'')+'link%20')\n\n"
            + "Kept: <ruby>漢<rt>kan</rt></ruby> <kbd>Ctrl</kbd> H<sub>2</sub>O <span style=\"color:red\">red</span>\n\n"
            + "The last paragraph.\n";
        var id = await Open(c, Fixture("xs01.md", text));
        var windowId = await WindowIdOf(c, id);
        var window = await WindowOf(windowId, c);
        async Task<string> Eval(string script) => (await c.Call("test.editor.eval", new { windowId, script }))["result"]?.ToString() ?? "";
        async Task<List<string>> OpenedByThePage() =>
            ((JArray)(await c.Call("test.links.opened", new { }))["links"]!).Select(l => l.ToString()).Where(l => l.Contains("xs01-")).ToList();
        const string handlers = "(() => { const found = []; for (const e of document.querySelectorAll('#ag-editor-id *')) { for (const a of e.attributes) { if (/^on/i.test(a.name) || (/^(href|src|xlink:href|action|formaction|data)$/i.test(a.name) && /^\\s*javascript:/i.test(a.value)) || a.name === 'srcdoc') found.push(e.tagName + '[' + a.name + ']'); } if (e.tagName === 'SCRIPT') found.push('SCRIPT'); } return found.join(' '); })()";
        async Task Clean(string when)
        {
            await Task.Delay(1500);
            var ran = await Eval("String(window.__xs01 || '')");
            var opened = await OpenedByThePage();
            var left = await Eval(handlers);
            notes.Add($"{when}: ran '{ran.Trim()}', host calls {opened.Count}, handlers in the page '{left}'");
            Check(ran.Trim() == "", $"{when}: no script of the document ran (ran: {ran.Trim()})");
            Check(opened.Count == 0, $"{when}: the page made no host call ({string.Join(", ", opened)})");
            Check(left == "", $"{when}: the editor holds no event handler, script, srcdoc or javascript: address ({left})");
        }
        try
        {
            await c.Call("window.setView", new { windowId, mode = "visual" });
            await Eventually(async () => (await Eval("document.querySelector('#ag-editor-id')?.textContent || ''")).Contains("The last paragraph."), 10000);
            await Clean("opened, editing");
            Check(await Eval("String(!!document.querySelector('#ag-editor-id ruby rt') && !!document.querySelector('#ag-editor-id kbd') && !!document.querySelector('#ag-editor-id sub'))") == "true", "ruby with its reading, kbd and sub are still drawn");
            await c.Call("window.setView", new { windowId, mode = "reading" });
            await Task.Delay(1500);
            await Clean("reading mode");
            await c.Call("window.setView", new { windowId, mode = "source" });
            await Task.Delay(1000);
            await c.Call("window.setView", new { windowId, mode = "visual" });
            await Eventually(async () => (await Eval("document.querySelector('#ag-editor-id')?.textContent || ''")).Contains("The last paragraph."), 10000);
            await Clean("source mode and back");

            // Pasted web content: a link whose text is its address, with a tag in it (the audit's A4), and plain markup.
            await Activate(window);
            await c.Call("test.editor.focus", new { windowId });
            Chord("Ctrl+End");
            Chord("Enter");
            await Task.Delay(300);
            var address = "http://example.com/<img/src=\"x\"onerror=\"" + Attack("paste") + "\">";
            var encoded = System.Net.WebUtility.HtmlEncode(address);
            await c.Call("test.paste.html", new { windowId, text = address, html = $"<a href=\"{encoded}\">{encoded}</a>" });
            await Clean("a link pasted whose text is its address");
            Chord("Enter");
            await Task.Delay(300);
            await c.Call("test.paste.html", new
            {
                windowId,
                text = "pasted",
                html = $"<p>pasted <img src=\"x\" onerror=\"{Attr(Attack("pasteimg"))}\"><svg onload=\"{Attr(Attack("pastesvg"))}\"></svg><a href=\"javascript:{Attr(Attack("pastelink"))}\">link</a><iframe srcdoc=\"&lt;script&gt;parent.{Attr(Attack("pasteframe"))}&lt;/script&gt;\"></iframe></p>",
            });
            await Clean("markup pasted");

            // The page's own policy, behind the cleaning: a handler put straight into the page does not run either.
            var policy = await Eval("document.querySelector('meta[http-equiv=\"Content-Security-Policy\" i]')?.content || ''");
            notes.Add("the page's policy: " + (policy == "" ? "none" : policy));
            Check(policy.Contains("script-src") && !policy.Split(';').First(d => d.Trim().StartsWith("script-src")).Contains("'unsafe-inline'"), "the page has a content security policy whose script-src allows no inline script");
            await Eval($"(() => {{ const d = document.createElement('div'); d.id = 'xs01-direct'; d.innerHTML = '<img src=\"x\" onerror=\"{Attack("direct").Replace("'", "\\'")}\">'; document.body.appendChild(d); return 'put'; }})()");
            await Task.Delay(1500);
            var direct = await Eval("String(window.__xs01 || '')");
            await Eval("document.getElementById('xs01-direct')?.remove(); 'removed'");
            Check(direct.Trim() == "", $"a handler put straight into the page does not run (ran: {direct.Trim()})");
            Check((await OpenedByThePage()).Count == 0, "and made no host call");
        }
        finally
        {
            try { await c.Call("window.setView", new { windowId, mode = "visual" }); } catch { }
            try { await c.Call("document.replace", new { documentId = id, text = text, baseRevision = await Revision(c, id) }); } catch { }
            try { await c.Call("document.save", new { documentId = id }); } catch { }
            try { await c.Call("document.close", new { documentId = id }); } catch { }
        }
    }
}
