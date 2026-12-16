using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Automation;
using Newtonsoft.Json.Linq;

/// <summary>
/// PR41, PR42 (2026-12-04, trial 1.4.5.8 on hp: Settings > Cloud storage > Add, Jianguoyun, Save - the dialog stayed,
/// nothing was saved and nothing said so, every time; "how does the user know whether adding succeeded or failed?").
/// The cause: Windows' credential locker on that PC never answered (WER "lsass.exe:Vault"), and Save waited on it for
/// good. The secrets are in the app's own file now (SecretStore), Save has a time limit and says every outcome. The
/// cases click with the real mouse (the earlier cases invoked Save through UI Automation) and check what was kept: the
/// connections' file, the secrets' file, the list, the confirmation.
/// </summary>
internal static partial class Program
{
    private static string ConnectionsFile => Path.Combine(testRoot, "storage-connections.json");
    private static string SecretsFile => Path.Combine(testRoot, "secrets-test.json");
    private static string ReadQuietly(string path) { try { return File.Exists(path) ? File.ReadAllText(path) : ""; } catch (IOException) { return ""; } }

    /// <summary>The id of the connection listed by that name, or null.</summary>
    private static string? ConnectionRow(IntPtr window, string name) =>
        Deep.All(AutomationElement.FromHandle(window), new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Text)).Cast<AutomationElement>()
            .FirstOrDefault(e => e.Current.AutomationId.StartsWith("CloudStorageRow-") && e.Current.Name == name)?.Current.AutomationId.Substring("CloudStorageRow-".Length);

    private static async Task FillConnection(Client c, string windowId, IntPtr window, string name, string url, string user, string secret)
    {
        await SetText(window, "CloudStorageName", name);
        var webdav = await WaitFor(window, "PhoneStorageWebDav", 10000);
        ((SelectionItemPattern)webdav.GetCurrentPattern(SelectionItemPattern.Pattern)).Select();
        await SetText(window, "PhoneStorageUrl", url);
        await SetText(window, "PhoneStorageUser", user);
        await c.Call("test.edition.set", new { windowId, name = "phone.storageSecret", value = "secret:" + secret });
    }

    /// <summary>
    /// PR41: Settings > Cloud storage with the credential locker hanging throughout (test hook), the real mouse on every
    /// button. Test connection, then Cancel: the result said it is not saved yet, and nothing was (no row, nothing in
    /// the files). Add again, Save: the dialog closes, the page says it was added and lists it, the connections' file
    /// names it, the secrets' file holds its password sealed (not in plain text), the log has Save's steps. Edit with
    /// keeping the secret made slower than Save's limit: Save says it did not finish and the dialog stays, Save enabled;
    /// the delay gone, Save works. The window answers within 2 s all along.
    /// </summary>
    private static async Task PR41(List<string> notes)
    {
        using var c = await Session("e2e PR41");
        var id = await Open(c, Fixture("pr41.md", "# PR41\n"));
        var windowId = await WindowIdOf(c, id);
        var window = await WindowOf(windowId, c);
        var run = Guid.NewGuid().ToString("N").Substring(0, 8);
        var name = "PR41 dav " + run;
        async Task Set(string hook, string value = "") => await c.Call("test.edition.set", new { windowId, name = hook, value });
        var said = "";
        async Task<bool> Said(params string[] kinds) { said = await EditionGet(c, windowId, "phone.storageResult"); return Array.IndexOf(kinds, said) >= 0; }
        var slowest = 0L;
        async Task Answering(string what)
        {
            var ms = await RoundTrip(c, windowId);
            slowest = Math.Max(slowest, ms);
            Check(ms < 2000, $"the window answers ({ms} ms) {what}");
        }
        try
        {
            await Set("locker.hang", "on");
            await c.Call("test.window.navigate", new { windowId, route = "Settings/CloudStorage" });
            // Clicked once the page has slid in (a click at its place while it slid opened Image, job 884).
            await Task.Delay(1500);

            // Test connection, then Cancel: said "not saved yet", and nothing saved.
            await Click(window, await WaitFor(window, "CloudStorageAdd", 10000));
            await FillConnection(c, windowId, window, name + " tested", DavUrl, DavUser, DavPass);
            await Click(window, await WaitFor(window, "PhoneStorageTest"));
            await Eventually(() => Said("connected"), 20000, 300);
            var hint = FindIn(window, "PhoneStorageResult")?.Current.Name ?? "";
            notes.Add($"after Test connection: {said} - {hint}");
            notes.Add("shot, tested: " + Screenshot("PR41-1-tested"));
            Check(said == "connected", "Test connection signs in: " + said);
            Check(hint.Contains("not saved", StringComparison.OrdinalIgnoreCase) || hint.Contains("还没有保存"), "the result says the connection is not saved yet: " + hint);
            await Answering("after Test connection");
            var cancel = FindIn(window, "CloseButton");
            if (cancel != null) await Click(window, cancel); else await Set("phone.closeDialog");
            await WaitGone(window, "CloudStorageName", 5000);
            await Task.Delay(500);
            Check(ConnectionRow(window, name + " tested") == null, "Cancel after a test: not listed");
            Check(!ReadQuietly(ConnectionsFile).Contains(name + " tested"), "Cancel after a test: not in the connections' file");

            // Add, Save with the mouse: closed, confirmed, listed, kept.
            await Click(window, await WaitFor(window, "CloudStorageAdd", 10000));
            await FillConnection(c, windowId, window, name, DavUrl, DavUser, DavPass);
            var clock = Stopwatch.StartNew();
            await Click(window, await WaitFor(window, "CloudStorageSave"));
            await Answering("while Save runs");
            await WaitGone(window, "CloudStorageName", 20000);
            notes.Add($"Save closed the dialog after {clock.ElapsedMilliseconds} ms");
            var info = await WaitFor(window, "CloudStorageSaved", 5000);
            var infoText = string.Join(" ", Deep.All(info, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Text)).Cast<AutomationElement>().Select(e => e.Current.Name)) + " " + info.Current.Name;
            notes.Add("the page says: " + infoText);
            notes.Add("shot, saved: " + Screenshot("PR41-2-saved"));
            Check(infoText.Contains(name), "the page confirms the connection by its name: " + infoText);
            var connection = ConnectionRow(window, name);
            Check(connection != null, "the connection is listed");
            var connections = ReadQuietly(ConnectionsFile);
            Check(connections.Contains(name) && connections.Contains(connection!), "the connections' file names it");
            var secrets = ReadQuietly(SecretsFile);
            Check(secrets.Contains(connection!) && !secrets.Contains(DavPass), "the secrets' file holds its password, sealed");
            await Task.Delay(1500);
            foreach (var step in new[] { "save: clicked", "save: testing", "save: secret kept", "save: file written", "save: dialog closed" })
                Check(LogLines(step).Count > 0, "the log has the step: " + step);
            Check(!LogLines(DavPass).Any(), "the log has no password");

            // Keeping the secret slower than Save's limit: said, the dialog stays; then it saves.
            await Set("cloud.secretDelay", "15000");
            await Click(window, await WaitFor(window, "CloudStorageEdit-" + connection, 5000));
            await WaitFor(window, "CloudStorageName", 10000);
            await Set("phone.storageSecret", "secret:" + DavPass);
            clock.Restart();
            await Click(window, await WaitFor(window, "CloudStorageSave"));
            for (var i = 0; i < 4; i++) { await Task.Delay(1500); await Answering("while the slow save waits"); }
            await Eventually(() => Said("SaveTimedOut", "SaveFailed"), 30000, 300);
            var message = FindIn(window, "PhoneStorageResult")?.Current.Name ?? "";
            notes.Add($"slow save: {said} after {clock.Elapsed.TotalSeconds:0.0} s - {message}");
            notes.Add("shot, the save did not finish: " + Screenshot("PR41-3-timed-out"));
            Check(said == "SaveTimedOut", "a save slower than its limit says so: " + said);
            Check(message.Contains("not saved") || message.Contains("还没有保存"), "the message says the connection is not saved: " + message);
            Check(clock.Elapsed < TimeSpan.FromSeconds(25), "within the limit (and the test before it): " + clock.Elapsed);
            Check(FindIn(window, "CloudStorageName") != null, "the dialog stays");
            var save = await WaitFor(window, "CloudStorageSave");
            Check(save.Current.IsEnabled, "Save can be pressed again");
            await Set("cloud.secretDelay", "0");
            await Click(window, save);
            await WaitGone(window, "CloudStorageName", 20000);
            var again = await WaitFor(window, "CloudStorageSaved", 5000);
            var againText = string.Join(" ", Deep.All(again, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Text)).Cast<AutomationElement>().Select(e => e.Current.Name)) + " " + again.Current.Name;
            notes.Add("then the page says: " + againText);
            Check(againText.Contains(name), "then it saves, and the page says so by its name: " + againText);
            Check(ConnectionRow(window, name) == connection, "still one connection by that name, the same");
            notes.Add($"the window's slowest answer: {slowest} ms");
        }
        finally
        {
            try { await Set("cloud.secretDelay", "0"); } catch { }
            try { await Set("locker.hang", "off"); } catch { }
            try { await Set("phone.closeDialog"); } catch { }
            try { await c.Call("test.window.navigate", new { windowId, route = "Main" }); } catch { }
            try { await c.Call("document.close", new { documentId = id }); } catch (Exception e) { notes.Add("cleanup: " + e.Message); }
        }
    }

    /// <summary>
    /// PR42: the credential locker hanging (test hook) as it did on hp. A connection an earlier version left with its
    /// password in the locker only: Settings > Cloud storage lists it as needing the password again, the window
    /// answering; Edit opens, the password typed, Save keeps it and the note goes. Send to phone through it: Change…,
    /// the connection and a folder, Save and use - Phone reading sends through it, a stand-in phone joins by the QR
    /// code and gets the document sent. The relay's inbox started over too. The window answers within 2 s throughout.
    /// </summary>
    private static async Task PR42(List<string> notes)
    {
        using var c = await Session("e2e PR42");
        var run = Guid.NewGuid().ToString("N").Substring(0, 8);
        var file = Fixture($"pr42-{run}.md", $"# PR42 {run}\n\nsent while the locker hangs\n");
        var id = await Open(c, file);
        var windowId = await WindowIdOf(c, id);
        var window = await WindowOf(windowId, c);
        var name = "PR42 old " + run;
        var folder = $"e2e/pr42-{run}/";
        var storage = new { t = "webdav", url = DavUrl, dir = folder, user = DavUser, pass = DavPass };
        async Task Set(string hook, string value = "") => await c.Call("test.edition.set", new { windowId, name = hook, value });
        async Task Answering(string what)
        {
            var ms = await RoundTrip(c, windowId);
            Check(ms < 2000, $"the window answers ({ms} ms) {what}");
        }
        try
        {
            await Set("locker.hang", "on");
            await Set("phone.consent", "given");
            // The relay: a new inbox while the locker hangs.
            await Set("phone.reset");
            var reset = "";
            await Eventually(async () => (reset = await EditionGet(c, windowId, "phone.testPhone")) != "", 30000, 300);
            Check(reset == "reset", "a new relay inbox while the locker hangs: " + reset);

            // A connection with its password in the locker only.
            await Set("cloud.addWithoutSecret", new JObject { ["name"] = name, ["url"] = DavUrl, ["user"] = DavUser }.ToString());
            var connection = "";
            await Eventually(async () => (connection = await EditionGet(c, windowId, "phone.testPhone")) is { Length: 32 }, 10000, 200);
            await c.Call("test.window.navigate", new { windowId, route = "Settings/CloudStorage" });
            await Task.Delay(1500);
            var needs = await WaitFor(window, "CloudStorageNeedsSecret-" + connection, 10000);
            notes.Add("the row says: " + needs.Current.Name);
            notes.Add("shot, needs the password: " + Screenshot("PR42-1-needs-secret"));
            await Answering("with the page open and the locker not answering");
            var clock = Stopwatch.StartNew();
            await Click(window, await WaitFor(window, "CloudStorageEdit-" + connection));
            await WaitFor(window, "CloudStorageName", 15000);
            notes.Add($"Edit opened after {clock.ElapsedMilliseconds} ms");
            await Answering("with the editor open");
            await Set("phone.storageSecret", "secret:" + DavPass);
            await Click(window, await WaitFor(window, "CloudStorageSave"));
            await WaitGone(window, "CloudStorageName", 20000);
            var savedInfo = await WaitFor(window, "CloudStorageSaved", 5000);
            var savedText = string.Join(" ", Deep.All(savedInfo, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Text)).Cast<AutomationElement>().Select(e => e.Current.Name)) + " " + savedInfo.Current.Name;
            notes.Add("the page says: " + savedText);
            Check(savedText.Contains(name), "the page confirms the connection saved by its name: " + savedText);
            await WaitGone(window, "CloudStorageNeedsSecret-" + connection, 5000);
            Check(ReadQuietly(SecretsFile).Contains(connection), "the password kept in the secrets' file");

            // Send to phone through it.
            await c.Call("test.window.navigate", new { windowId, route = "Main" });
            await Task.Delay(800);
            await Set("phone.pairing");
            await Click(window, await WaitFor(window, "PhoneStorageChange", 15000));
            await Click(window, await WaitFor(window, "PhoneWhereCloud-" + connection, 10000));
            await SetText(window, "PhoneStorageFolder", folder);
            await Click(window, await WaitFor(window, "PhoneStorageSave"));
            await Answering("while Save and use runs");
            var where = "";
            await Eventually(() => Task.FromResult((where = FindIn(window, "PhoneWhere")?.Current.Name ?? "").Contains(":8780")), 30000, 300);
            Check(where.Contains(name), "Phone reading sends through the connection: " + where);
            // The QR code shown now, not one an earlier case left (job 895: PR42's, read by PR30).
            var qrBefore = await EditionGet(c, windowId, "phone.qrText");
            await Set("phone.storageSecret", "qr:pr42 passphrase");
            await Click(window, await WaitFor(window, "PhoneQrShow", 15000));
            var qr = "";
            await Eventually(async () => (qr = await EditionGet(c, windowId, "phone.qrText")).Length > 0 && qr != qrBefore, 20000, 300);
            var phone = (string)(await Standin("join", new { qr, passphrase = "pr42 passphrase", name = "PR42 stand-in" }))["device"]!;
            await Eventually(() => Task.FromResult(FindIn(window, "PhoneRow-" + phone) != null), 20000, 300);
            await Set("phone.closeDialog");
            await WaitGone(window, "PhoneWhere", 5000);
            await SendShown(c, window, id, $"PR42 {run}");
            var got = (JArray)(await Standin("receive", new { device = phone }))["received"]!;
            Check(got.Count == 1 && (string?)got[0]["title"] == $"PR42 {run}", "the stand-in phone gets the document: " + got);
            Check((await StorageFiles(storage)).Any(f => f.StartsWith("objects/")), "the document is on the storage");
            await Answering("after sending");
        }
        finally
        {
            try { await CloseMenus(); } catch { }
            try { await Set("locker.hang", "off"); } catch { }
            try
            {
                await Set("phone.reset");
                await Eventually(async () => (await EditionGet(c, windowId, "phone.testPhone")) != "", 30000, 300);
            }
            catch (Exception ex) { notes.Add("not back to the relay: " + ex.Message); }
            try { await c.Call("document.close", new { documentId = id }); } catch { }
        }
    }
}
