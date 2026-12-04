using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Automation;
using Newtonsoft.Json.Linq;

/// <summary>
/// PR30, PR31 (the user, 2026-12-04): Send to phone through one's own storage, against real servers - the test WebDAV
/// (WsgiDAV) and S3 (MinIO) on the test machine, and a stand-in phone there built on the protocol's reference implementation
/// (Tools/MobileProtocol: storage-test/start.sh, phone_standin.py). What is checked is what happened: the files on the
/// server, the document as the reference reads it, the acknowledged one deleted, a newer version replacing the older.
/// TL_STORAGE_HOST overrides the test machine's address (Tools/MobileProtocol/storage-test/servers.json).
/// </summary>
internal static partial class Program
{
    private static string StorageHost => Environment.GetEnvironmentVariable("TL_STORAGE_HOST") ?? "127.0.0.1";
    private static readonly HttpClient standinHttp = new() { Timeout = TimeSpan.FromSeconds(150) };

    /// <summary>A call to the stand-in phone: its JSON answer, or a failure with what it said.</summary>
    private static async Task<JObject> Standin(string route, object body)
    {
        using var content = new StringContent(JObject.FromObject(body).ToString(), Encoding.UTF8, "application/json");
        using var response = await standinHttp.PostAsync($"http://{StorageHost}:8783/{route}", content);
        var text = await response.Content.ReadAsStringAsync();
        if (!response.IsSuccessStatusCode) throw new CaseFailed($"stand-in phone /{route}: {(int)response.StatusCode} {text}");
        return JObject.Parse(text);
    }

    private static async Task<List<string>> StorageFiles(object storage) =>
        ((JArray)(await Standin("list", new { storage }))["files"]!).Select(f => (string)f!).ToList();

    private static async Task SetText(IntPtr window, string automationId, string text)
    {
        var box = await WaitFor(window, automationId, 10000);
        ((ValuePattern)box.GetCurrentPattern(ValuePattern.Pattern)).SetValue(text);
    }

    private static async Task<AutomationElement> ButtonNamed(IntPtr window, string text)
    {
        AutomationElement? button = null;
        await Eventually(() => Task.FromResult((button = Deep.All(AutomationElement.FromHandle(window),
            new AndCondition(new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button),
                new PropertyCondition(AutomationElement.NameProperty, text))).Cast<AutomationElement>().LastOrDefault()) != null), 8000);
        if (button == null) throw new CaseFailed($"no '{text}' button");
        return button;
    }

    /// <summary>The interface in English for the texts the case reads (hp's test host follows its Chinese system,
    /// job 856); the language it had, to put back.</summary>
    private static async Task<string?> UseEnglish(Client c, string windowId)
    {
        var language = (string?)(await c.Call("test.settings.get", new { windowId, name = "Language" }))["value"];
        if (language?.StartsWith("en") == true) return language;
        await c.Call("test.window.navigate", new { windowId, route = "Settings" });
        await Task.Delay(1000);
        await c.Call("test.settings.set", new { windowId, name = "Language", value = "en-US" });
        await Task.Delay(1500);
        await c.Call("test.window.navigate", new { windowId, route = "Main" });
        await Task.Delay(2000);
        return language;
    }

    private static async Task RestoreLanguage(Client c, string windowId, string? language)
    {
        if (language?.StartsWith("en") == true) return;
        await c.Call("test.window.navigate", new { windowId, route = "Settings" });
        await Task.Delay(1000);
        await c.Call("test.settings.set", new { windowId, name = "Language", value = language ?? "" });
        await Task.Delay(1500);
        await c.Call("test.window.navigate", new { windowId, route = "Main" });
        await Task.Delay(1500);
    }

    private static async Task<string> SendShown(Client c, IntPtr window, string documentId, string heading)
    {
        await c.Call("document.focus", new { documentId });
        await Task.Delay(500);
        Invoke(await WaitFor(window, "SendToPhoneStatus", 10000));
        var text = "";
        await Eventually(() =>
        {
            text = FindIn(window, "PhoneSentNoticeText")?.Current.Name ?? "";
            return Task.FromResult(text.Contains(heading));
        }, 60000, 300);
        if (!text.Contains(heading)) throw new CaseFailed($"'{heading}' was not sent: '{text}'");
        return text;
    }

    /// <summary>The ids of the objects (with their ready markers) in the folder's listing.</summary>
    private static List<string> ObjectIds(List<string> files) =>
        files.Where(f => f.StartsWith("objects/") && f.EndsWith(".json")).Select(f => f.Substring(8, 26)).ToList();

    /// <summary>
    /// PR30, WebDAV through the dialog as a person sets it up: Change… in Phone reading, WebDAV, a wrong password told as
    /// such by Test connection, the right one with separate credentials for the phones, Save and use. A locked QR code read
    /// by the stand-in phone, which shows in the dialog by its name; a document sent, read and checked by the reference
    /// implementation and acknowledged; the next send deletes it from the server; a newer version replaces an older one
    /// not yet read; a second phone added by the 8-letter code, then removed; back to the relay at the end.
    /// </summary>
    private static async Task PR30(List<string> notes)
    {
        using var c = await Session("e2e PR30");
        var run = Guid.NewGuid().ToString("N").Substring(0, 8);
        var textA = $"# PR30 first {run}\n\nhello from PR30, 中文段落\n\n- one\n- two\n";
        var fileA = Fixture($"pr30a-{run}.md", textA);
        var fileB = Fixture($"pr30b-{run}.md", $"# PR30 second {run}\n\nthe second document\n");
        var idA = await Open(c, fileA);
        var idB = await Open(c, fileB);
        var windowId = await WindowIdOf(c, idA);
        var window = await WindowOf(windowId, c);
        var folder = $"e2e/pr30-{run}/";
        var storage = new { t = "webdav", url = $"http://{StorageHost}:8780/dav/", dir = folder, user = "tl-phone", pass = "tl-phone-test-pass" };
        async Task Set(string name, string value = "") => await c.Call("test.edition.set", new { windowId, name, value });
        var language = await UseEnglish(c, windowId);
        window = await WindowOf(windowId, c);
        try
        {
            await Set("phone.consent", "given");
            await Set("phone.pairing");
            Invoke(await WaitFor(window, "PhoneStorageChange", 15000));
            // The storage dialog: WebDAV, its fields.
            var webdav = await WaitFor(window, "PhoneStorageWebDav", 10000);
            ((SelectionItemPattern)webdav.GetCurrentPattern(SelectionItemPattern.Pattern)).Select();
            await SetText(window, "PhoneStorageUrl", $"http://{StorageHost}:8780/dav/");
            await SetText(window, "PhoneStorageUser", "tl-pc");
            await SetText(window, "PhoneStorageFolder", folder);
            await Set("phone.storageSecret", "secret:wrong-password");
            Invoke(await WaitFor(window, "PhoneStorageTest"));
            var said = "";
            await Eventually(() => Task.FromResult((said = FindIn(window, "PhoneStorageResult")?.Current.Name ?? "").Contains("did not accept")), 20000, 300);
            Check(said.Contains("did not accept"), "Test connection with a wrong password says so: " + said);
            await Set("phone.storageSecret", "secret:tl-pc-test-pass");
            var creds = await WaitFor(window, "PhoneStoragePhoneCreds");
            ((TogglePattern)creds.GetCurrentPattern(TogglePattern.Pattern)).Toggle();
            await SetText(window, "PhoneStoragePhoneUser", "tl-phone");
            await Set("phone.storageSecret", "phone:tl-phone-test-pass");
            Invoke(await WaitFor(window, "PhoneStorageTest"));
            await Eventually(() => Task.FromResult((said = FindIn(window, "PhoneStorageResult")?.Current.Name ?? "").StartsWith("Connected")), 20000, 300);
            Check(said.StartsWith("Connected"), "Test connection with the right one: " + said);
            notes.Add("shot, the storage dialog: " + Screenshot("PR30-1-storage"));
            Invoke(await ButtonNamed(window, "Save and use"));
            // Phone reading again, now on the WebDAV folder.
            var where = "";
            await Eventually(() => Task.FromResult((where = FindIn(window, "PhoneWhere")?.Current.Name ?? "").Contains(":8780")), 20000, 300);
            Check(where.Contains(folder), "Phone reading sends through the folder now: " + where);
            var inbox = JObject.Parse(await EditionGet(c, windowId, "phone.inbox"));
            Check((string?)inbox["t"] == "webdav", "the inbox is on WebDAV: " + inbox);
            var files = await StorageFiles(storage);
            Check(files.Contains("tlm-inbox.json") && files.Count(f => f.StartsWith("devices/")) == 2, "the folder has tlm-inbox.json and the PC's record: " + string.Join(", ", files));

            // The QR code, locked: the stand-in phone scans it and types the passphrase.
            await Set("phone.storageSecret", "qr:pr30 passphrase");
            Invoke(await WaitFor(window, "PhoneQrShow"));
            var qr = "";
            await Eventually(async () => (qr = await EditionGet(c, windowId, "phone.qrText")).Length > 0, 20000, 300);
            Check(qr.StartsWith("typeleaf-pair:1:"), "a QR code is shown: " + qr.Substring(0, Math.Min(20, qr.Length)));
            var joined = await Standin("join", new { qr, passphrase = "pr30 passphrase", name = "PR30 stand-in" });
            var phone = (string)joined["device"]!;
            Check((string?)joined["t"] == "webdav", "the stand-in phone reads the locked QR code with the passphrase");
            var row = await Eventually(() => Task.FromResult((FindIn(window, "PhoneRow-" + phone)?.Current.Name ?? "").Contains("PR30 stand-in")), 20000, 300);
            Check(row, "the dialog lists the new phone by its name");
            notes.Add("shot, a phone added: " + Screenshot("PR30-2-phone"));
            await Set("phone.closeDialog");
            await WaitGone(window, "PhoneWhere", 5000);

            // A document sent: on the server, read by the reference implementation, acknowledged.
            await SendShown(c, window, idA, $"PR30 first {run}");
            files = await StorageFiles(storage);
            var first = ObjectIds(files).Single();
            Check(files.Contains($"objects/{first}.tlm"), "the sealed object and its marker are on the server");
            var got = (JArray)(await Standin("receive", new { device = phone }))["received"]!;
            Check(got.Count == 1 && (string?)got[0]["title"] == $"PR30 first {run}", "the stand-in phone receives it: " + got);
            Check(((string?)got[0]["html"] ?? "").Contains("中文段落") && (string?)got[0]["source"] == textA, "its page and its source are the document's");
            Check((await StorageFiles(storage)).Contains($"acks/{first}.{phone}.json"), "the phone's ack is on the server");

            // The next send: the one every phone has read goes.
            await SendShown(c, window, idB, $"PR30 second {run}");
            var gone = await Eventually(async () => !(await StorageFiles(storage)).Any(f => f.Contains(first)), 15000, 1000);
            files = await StorageFiles(storage);
            Check(gone, "after the next send the acknowledged document and its ack are deleted: " + string.Join(", ", files));
            var second = ObjectIds(files).Single();
            // Sent again, unread: the newer version replaces it.
            await SendShown(c, window, idB, $"PR30 second {run}");
            files = await StorageFiles(storage);
            Check(!files.Any(f => f.Contains(second)) && ObjectIds(files).Count == 1, "a newer version replaces the one not read yet: " + string.Join(", ", files));
            got = (JArray)(await Standin("receive", new { device = phone }))["received"]!;
            Check(got.Count == 1 && (int?)got[0]["version"] == 2, "the phone gets version 2 only: " + got);

            // A second phone by the 8-letter code (its storage typed by hand), then removed.
            await Set("phone.pairing");
            Invoke(await WaitFor(window, "PhoneUseCode", 15000));
            var code = "";
            await Eventually(() => Task.FromResult((code = FindIn(window, "PhonePairingCode")?.Current.Name ?? "").Length == 9), 20000, 300);
            Check(code.Length == 9, "a pairing code is shown: " + code);
            var paired = (string)(await Standin("pair", new { storage, code, name = "PR30 code phone" }))["device"]!;
            var listed = await Eventually(() => Task.FromResult(FindIn(window, "PhoneRow-" + paired) != null), 20000, 300);
            Check(listed, "the phone added by the code is listed");
            notes.Add("shot, two phones: " + Screenshot("PR30-3-two-phones"));
            Invoke(await WaitFor(window, "PhoneRemove-" + paired));
            var removed = await Eventually(async () => !(await StorageFiles(storage)).Any(f => f.Contains(paired)), 15000, 500);
            Check(removed, "Remove deletes the phone's record from the server");
            await Set("phone.closeDialog");
        }
        finally
        {
            try { await CloseMenus(); } catch { }
            // Back to the relay (PR28, PR29 start from it).
            try
            {
                await Set("phone.reset");
                await Eventually(async () => (await EditionGet(c, windowId, "phone.testPhone")) != "", 30000, 300);
                notes.Add("back to the relay: " + await EditionGet(c, windowId, "phone.testPhone"));
            }
            catch (Exception ex) { notes.Add("not back to the relay: " + ex.Message); }
            try { await RestoreLanguage(c, windowId, language); } catch { }
            try { await c.Call("document.close", new { documentId = idA }); } catch { }
            try { await c.Call("document.close", new { documentId = idB }); } catch { }
        }
    }

    /// <summary>
    /// PR31, S3 (MinIO, path style) set by the test hook: a phone added by the 8-letter code only (its storage typed by
    /// hand); a document sent, read by the reference implementation, acknowledged and deleted at the next send; Start
    /// over (asked twice) empties the folder and the old phone is told the inbox was started over.
    /// </summary>
    private static async Task PR31(List<string> notes)
    {
        using var c = await Session("e2e PR31");
        var run = Guid.NewGuid().ToString("N").Substring(0, 8);
        var fileA = Fixture($"pr31a-{run}.md", $"# PR31 first {run}\n\nthrough S3\n");
        var fileB = Fixture($"pr31b-{run}.md", $"# PR31 second {run}\n\nalso through S3\n");
        var idA = await Open(c, fileA);
        var idB = await Open(c, fileB);
        var windowId = await WindowIdOf(c, idA);
        var window = await WindowOf(windowId, c);
        var prefix = $"e2e/pr31-{run}/";
        var url = $"http://{StorageHost}:8781";
        var storage = new { t = "s3", url, region = "us-east-1", bucket = "tl-inbox", prefix, style = "path", akid = "tladmin", secret = "tladmin-test-secret" };
        async Task Set(string name, string value = "") => await c.Call("test.edition.set", new { windowId, name, value });
        var language = await UseEnglish(c, windowId);
        window = await WindowOf(windowId, c);
        try
        {
            await Set("phone.consent", "given");
            await Set("phone.storage", new JObject
            {
                ["kind"] = "s3", ["url"] = url, ["region"] = "us-east-1", ["bucket"] = "tl-inbox", ["folder"] = prefix, ["user"] = "tladmin",
                ["secret"] = "tladmin-test-secret", ["pathStyle"] = true,
            }.ToString());
            await Eventually(async () => (await EditionGet(c, windowId, "phone.testPhone")) != "", 30000, 300);
            Check(await EditionGet(c, windowId, "phone.testPhone") == "reset", "own storage on S3: " + await EditionGet(c, windowId, "phone.testPhone"));
            await Set("phone.pairing");
            var where = (await WaitFor(window, "PhoneWhere", 15000)).Current.Name;
            Check(where.Contains("s3://tl-inbox/" + prefix), "Phone reading sends through the bucket: " + where);
            Invoke(await WaitFor(window, "PhoneUseCode", 15000));
            var code = "";
            await Eventually(() => Task.FromResult((code = FindIn(window, "PhonePairingCode")?.Current.Name ?? "").Length == 9), 20000, 300);
            var phone = (string)(await Standin("pair", new { storage, code, name = "PR31 phone" }))["device"]!;
            Check(await Eventually(() => Task.FromResult(FindIn(window, "PhoneRow-" + phone) != null), 20000, 300), "the phone added by the code is listed");
            await Set("phone.closeDialog");
            await WaitGone(window, "PhoneWhere", 5000);

            await SendShown(c, window, idA, $"PR31 first {run}");
            var got = (JArray)(await Standin("receive", new { device = phone }))["received"]!;
            Check(got.Count == 1 && (string?)got[0]["title"] == $"PR31 first {run}", "the stand-in phone receives it from S3: " + got);
            var first = (string)got[0]["object"]!;
            await SendShown(c, window, idB, $"PR31 second {run}");
            Check(await Eventually(async () => !(await StorageFiles(storage)).Any(f => f.Contains(first)), 15000, 1000), "the read one is deleted at the next send");

            // Start over, asked twice: a new inbox in the same prefix, the old phone told.
            await Set("phone.pairing");
            Invoke(await WaitFor(window, "PhoneStartOver", 15000));
            await Task.Delay(500);
            Invoke(await WaitFor(window, "PhoneStartOver"));
            var emptied = await Eventually(async () => (await StorageFiles(storage)).Count(f => f.StartsWith("devices/")) == 2
                && !(await StorageFiles(storage)).Any(f => f.StartsWith("objects/")), 20000, 1000);
            var files = await StorageFiles(storage);
            Check(emptied, "Start over leaves only the new inbox and this PC's record: " + string.Join(", ", files));
            try { await Standin("receive", new { device = phone }); Check(false, "the old phone still receives after Start over"); }
            catch (CaseFailed ex) { Check(ex.Message.Contains("started over"), "the old phone is told the inbox was started over: " + ex.Message); }
            notes.Add("shot, after Start over: " + Screenshot("PR31-1-start-over"));
            await Set("phone.closeDialog");
        }
        finally
        {
            try { await CloseMenus(); } catch { }
            try
            {
                await Set("phone.reset");
                await Eventually(async () => (await EditionGet(c, windowId, "phone.testPhone")) != "", 30000, 300);
            }
            catch (Exception ex) { notes.Add("not back to the relay: " + ex.Message); }
            try { await RestoreLanguage(c, windowId, language); } catch { }
            try { await c.Call("document.close", new { documentId = idA }); } catch { }
            try { await c.Call("document.close", new { documentId = idB }); } catch { }
        }
    }
}
