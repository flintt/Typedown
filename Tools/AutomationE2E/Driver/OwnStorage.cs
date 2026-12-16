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

    private static async Task<List<string>> StorageFiles(object storage)
    {
        // WsgiDAV answers 500 to a listing when a file goes while it lists (the PC deleting a pairing slot, job 870):
        // asked again.
        for (var attempt = 1; ; attempt++)
        {
            try { return ((JArray)(await Standin("list", new { storage }))["files"]!).Select(f => (string)f!).ToList(); }
            catch (CaseFailed ex) when (attempt < 4 && ex.Message.Contains("500")) { await Task.Delay(1000); }
        }
    }

    private static async Task SetText(IntPtr window, string automationId, string text)
    {
        var box = await WaitFor(window, automationId, 10000);
        ((ValuePattern)box.GetCurrentPattern(ValuePattern.Pattern)).SetValue(text);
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
        try
        {
            await Set("phone.consent", "given");
            // The QR code in its JSON form, the default (a case before may have left the smaller one on).
            await Set("phone.qrCompact", "off");
            // Where documents go: Change… in Phone reading. With no cloud storage saved it says so, and its "Add cloud
            // storage…" opens Settings > Cloud storage (the user, 2026-12-04: storage is set up there, on its own).
            await Set("phone.pairing");
            await Click(window, await WaitFor(window, "PhoneStorageChange", 15000));
            await WaitFor(window, "PhoneWhereRelay", 10000);
            notes.Add("shot, where documents go: " + Screenshot("PR30-0-where"));
            if (FindIn(window, "PhoneWhereNoCloud") != null)
            {
                await Click(window, await WaitFor(window, "PhoneWhereAddCloud"));
                await WaitFor(window, "CloudStorageBack", 10000);
                notes.Add("no cloud storage yet: Add cloud storage… opened Settings > Cloud storage, with a way back");
            }
            else
            {
                notes.Add("cloud storage saved before (another case): to Settings > Cloud storage directly");
                await Set("phone.closeDialog");
                await WaitGone(window, "PhoneWhereRelay", 5000);
                // Phone reading's dialog comes back after the where dialog: closed too, or the cloud storage editor waits
                // behind it (job 894: Add did nothing, a QR code was drawn in the dialog meanwhile).
                if (await Eventually(() => Task.FromResult(FindIn(window, "PhoneWhere") != null), 5000, 200))
                {
                    await Set("phone.closeDialog");
                    await WaitGone(window, "PhoneWhere", 5000);
                }
                await c.Call("test.window.navigate", new { windowId, route = "Settings/CloudStorage" });
            }
            // Clicked once the page has slid in: a click at Add's place while it slid went nowhere (job 893, after PR41
            // and PR42 had saved connections).
            await Task.Delay(1500);
            // Settings > Cloud storage: a WebDAV connection added, a wrong password told by Test connection.
            await Click(window, await WaitFor(window, "CloudStorageAdd", 10000));
            var name = $"PR30 dav {run}";
            await SetText(window, "CloudStorageName", name);
            var webdav = await WaitFor(window, "PhoneStorageWebDav", 10000);
            ((SelectionItemPattern)webdav.GetCurrentPattern(SelectionItemPattern.Pattern)).Select();
            await SetText(window, "PhoneStorageUrl", $"http://{StorageHost}:8780/dav/");
            await SetText(window, "PhoneStorageUser", "tl-pc");
            await Set("phone.storageSecret", "secret:wrong-password");
            await Click(window, await WaitFor(window, "PhoneStorageTest"));
            var said = "";
            async Task<bool> Said(string kind) => (said = await EditionGet(c, windowId, "phone.storageResult")) == kind;
            await Eventually(() => Said("Unauthorized"), 20000, 300);
            Check(said == "Unauthorized", $"Test connection with a wrong password says so: {said} - {FindIn(window, "PhoneStorageResult")?.Current.Name}");
            await Set("phone.storageSecret", "secret:tl-pc-test-pass");
            await Click(window, await WaitFor(window, "PhoneStorageTest"));
            await Eventually(() => Said("connected"), 20000, 300);
            Check(said == "connected", $"Test connection with the right one: {said} - {FindIn(window, "PhoneStorageResult")?.Current.Name}");
            notes.Add("shot, the connection: " + Screenshot("PR30-1-connection"));
            Invoke(await WaitFor(window, "CloudStorageSave"));
            await WaitGone(window, "CloudStorageName", 15000);
            var listed = await Eventually(() => Task.FromResult(Deep.All(AutomationElement.FromHandle(window), new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Text))
                .Cast<AutomationElement>().Any(e => e.Current.AutomationId.StartsWith("CloudStorageRow-") && e.Current.Name == name)), 10000, 300);
            Check(listed, "Settings > Cloud storage lists the connection by its name");
            notes.Add("shot, Settings > Cloud storage: " + Screenshot("PR30-1b-cloud-storage"));

            // Back to Phone reading: where documents go, the connection chosen, its folder, the phones' own credentials.
            if (FindIn(window, "CloudStorageBack") is { } back) await Click(window, back);
            else { await c.Call("test.window.navigate", new { windowId, route = "Main" }); await Set("phone.pairing"); await Click(window, await WaitFor(window, "PhoneStorageChange", 15000)); }
            AutomationElement? option = null;
            await Eventually(() => Task.FromResult((option = Deep.All(AutomationElement.FromHandle(window), new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.RadioButton))
                .Cast<AutomationElement>().FirstOrDefault(e => e.Current.AutomationId.StartsWith("PhoneWhereCloud-") && e.Current.Name.Contains(name))) != null), 15000, 300);
            Check(option != null, "where documents go offers the saved connection");
            await Click(window, option!);
            await SetText(window, "PhoneStorageFolder", folder);
            var creds = await WaitFor(window, "PhoneStoragePhoneCreds");
            ((TogglePattern)creds.GetCurrentPattern(TogglePattern.Pattern)).Toggle();
            await SetText(window, "PhoneStoragePhoneUser", "tl-phone");
            await Set("phone.storageSecret", "phone:tl-phone-test-pass");
            notes.Add("shot, the connection chosen: " + Screenshot("PR30-1c-where-chosen"));
            Invoke(await WaitFor(window, "PhoneStorageSave"));
            // Phone reading again, now on the WebDAV folder.
            var where = "";
            await Eventually(() => Task.FromResult((where = FindIn(window, "PhoneWhere")?.Current.Name ?? "").Contains(":8780")), 20000, 300);
            Check(where.Contains(folder) && where.Contains(name), "Phone reading sends through the folder now, the connection named: " + where);
            var inbox = JObject.Parse(await EditionGet(c, windowId, "phone.inbox"));
            Check((string?)inbox["t"] == "webdav", "the inbox is on WebDAV: " + inbox);
            var files = await StorageFiles(storage);
            Check(files.Contains("tlm-inbox.json") && files.Count(f => f.StartsWith("devices/")) == 2, "the folder has tlm-inbox.json and the PC's record: " + string.Join(", ", files));

            // No phone yet: the QR code's passphrase first, as a step of its own; the QR code, locked, whole in the
            // dialog; the stand-in phone scans it and types the passphrase.
            Check(await EditionGet(c, windowId, "phone.mode") == "passphrase", "own storage, no phone: the passphrase step first: " + await EditionGet(c, windowId, "phone.mode"));
            // The QR code shown now, not one an earlier case left (job 895: PR42's, read by PR30).
            var qrBefore = await EditionGet(c, windowId, "phone.qrText");
            await Set("phone.storageSecret", "qr:pr30 passphrase");
            await Click(window, await WaitFor(window, "PhoneQrShow"));
            var qr = "";
            await Eventually(async () => (qr = await EditionGet(c, windowId, "phone.qrText")).Length > 0 && qr != qrBefore, 20000, 300);
            Check(qr.StartsWith("typeleaf-pair:1:"), "a QR code is shown: " + qr.Substring(0, Math.Min(20, qr.Length)));
            await Eventually(() => Task.FromResult(QrWhole(window, out _)), 10000, 300);
            Check(QrWhole(window, out var qrSays), "the own-storage QR code is whole inside the dialog: " + qrSays);
            Check(FindIn(window, "PhonePairingCode") == null && FindIn(window, "PhoneQrPassphrase") == null, "with the QR code up: no pairing code, no passphrase box");
            notes.Add("shot, the own-storage QR code: " + Screenshot("PR30-2a-qr"));
            // Larger, over the window (the user, 1.4.5.7: too small and dense): a click on it; Esc closes it.
            await Click(window, await WaitFor(window, "PhoneQrLarger"));
            var large = await WaitFor(window, "PhoneQrLargeImage", 10000);
            await Task.Delay(800);
            var lr = large.Current.BoundingRectangle;
            notes.Add($"the enlarged QR code: {lr.Width:0}x{lr.Height:0}");
            Check(lr.Width > 450, "the enlarged QR code fills most of the window: " + lr.Width);
            notes.Add("shot, the QR code enlarged: " + Screenshot("PR30-2b-qr-large"));
            Chord("Esc");
            await WaitGone(window, "PhoneQrLargeImage", 5000);
            Check(FindIn(window, "PhoneQrImage") != null, "Esc closes the enlarged view, the dialog's QR code still up");
            var joined = await Standin("join", new { qr, passphrase = "pr30 passphrase", name = "PR30 stand-in" });
            var phone = (string)joined["device"]!;
            Check((string?)joined["t"] == "webdav", "the stand-in phone reads the locked QR code with the passphrase");
            var row = await Eventually(() => Task.FromResult((FindIn(window, "PhoneRow-" + phone)?.Current.Name ?? "").Contains("PR30 stand-in")), 20000, 300);
            Check(row, "the dialog lists the new phone by its name");
            Check(FindIn(window, "PhoneQrImage") == null, "the phone added: the QR code goes");
            notes.Add("shot, a phone added: " + Screenshot("PR30-2-phone"));
            // Renamed here: the list shows the name given.
            await Click(window, await WaitFor(window, "PhoneRename-" + phone));
            await SetText(window, "PhoneNameBox-" + phone, "Kitchen tablet");
            await Click(window, await WaitFor(window, "PhoneRename-" + phone));
            var renamed = await Eventually(() => Task.FromResult((FindIn(window, "PhoneRow-" + phone)?.Current.Name ?? "").Contains("Kitchen tablet")), 5000, 200);
            Check(renamed, "a phone renamed shows by the name given: " + FindIn(window, "PhoneRow-" + phone)?.Current.Name);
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
            await Click(window, await WaitFor(window, "PhoneAdd", 15000));
            await Click(window, await WaitFor(window, "PhoneUseCode", 10000));
            var code = "";
            await Eventually(() => Task.FromResult((code = FindIn(window, "PhonePairingCode")?.Current.Name ?? "").Length == 9), 20000, 300);
            Check(code.Length == 9, "a pairing code is shown: " + code);
            Check(FindIn(window, "PhoneQrImage") == null && FindIn(window, "PhoneQrShow") == null, "with the pairing code up, no QR code and no way to show one but the link back");
            var paired = (string)(await Standin("pair", new { storage, code, name = "PR30 code phone" }))["device"]!;
            var listedByCode = await Eventually(() => Task.FromResult(FindIn(window, "PhoneRow-" + paired) != null), 20000, 300);
            Check(listedByCode, "the phone added by the code is listed");
            notes.Add("shot, two phones: " + Screenshot("PR30-3-two-phones"));
            await Click(window, await WaitFor(window, "PhoneRemove-" + paired));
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
            await Click(window, await WaitFor(window, "PhoneStartOver", 15000));
            // Asked first, at the top, with the button that does it.
            await Click(window, await WaitFor(window, "PhoneStartOverConfirm", 5000));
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
            try { await c.Call("document.close", new { documentId = idA }); } catch { }
            try { await c.Call("document.close", new { documentId = idB }); } catch { }
        }
    }

    /// <summary>
    /// PR33 (2026-12-04: the user's WebDAV answered 503 after a minute of the dialog - Jianguoyun's request limit): own
    /// storage asked gently. Through a proxy on the test machine that counts the requests and can answer 503 (busy_proxy.py): while
    /// the QR code is up a phone is looked for every 5 seconds (not every one or two); told 503 with a Retry-After, the
    /// dialog says what happened (503, too many requests, try again in a few minutes) in its one place for problems,
    /// takes the code down, and no request reaches the server before that time - not even when the QR code is asked for
    /// again.
    /// </summary>
    private static async Task PR33(List<string> notes)
    {
        using var c = await Session("e2e PR33");
        var run = Guid.NewGuid().ToString("N").Substring(0, 8);
        var id = await Open(c, Fixture($"pr33-{run}.md", "# PR33\n\nbusy storage\n"));
        var windowId = await WindowIdOf(c, id);
        var window = await WindowOf(windowId, c);
        async Task Set(string name, string value = "") => await c.Call("test.edition.set", new { windowId, name, value });
        async Task<JObject> Ctl(string query) => JObject.Parse(await standinHttp.GetStringAsync($"http://{StorageHost}:8784/_ctl{query}"));
        async Task<int> Count() => (int)(await Ctl(""))["count"]!;
        try
        {
            await Ctl("?busy=0");
            await Set("phone.consent", "given");
            await Set("phone.storage", new JObject
            {
                ["kind"] = "webdav", ["url"] = $"http://{StorageHost}:8784/dav/", ["folder"] = $"e2e/pr33-{run}/", ["user"] = "tl-pc",
                ["secret"] = "tl-pc-test-pass", ["name"] = $"PR33 busy {run}",
            }.ToString());
            await Eventually(async () => (await EditionGet(c, windowId, "phone.testPhone")) != "", 30000, 300);
            Check(await EditionGet(c, windowId, "phone.testPhone") == "reset", "own storage through the proxy: " + await EditionGet(c, windowId, "phone.testPhone"));
            await Set("phone.pairing");
            await WaitFor(window, "PhoneQrPassphrase", 15000);
            await Set("phone.storageSecret", "qr:pr33 passphrase");
            await Click(window, await WaitFor(window, "PhoneQrShow"));
            await Eventually(async () => await EditionGet(c, windowId, "phone.mode") == "qr", 20000, 300);

            // Every 5 seconds while the QR code is up: a listing of devices/ each time, nothing else.
            await Ctl("?reset=1");
            await Task.Delay(21000);
            var looks = await Count();
            notes.Add($"requests in 21 s with the QR code up: {looks}");
            Check(looks >= 2 && looks <= 6, $"a phone looked for every 5 s while the QR code is up ({looks} requests in 21 s)");

            // 503 with Retry-After: said in the dialog's one place for problems, the code taken down, nothing asked again.
            await Ctl("?busy=1&retry=120");
            // In the dialog's place for problems (the window's title has the case's label, which says 503 too: job 870), in plain
            // words naming the storage, no status number (2026-12-04).
            string? busyText = null;
            bool Says503() => FindIn(window, "PhoneStatus") is { } status
                && (busyText = new[] { status.Current.Name }.Concat(Deep.All(status, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Text))
                    .Cast<AutomationElement>().Select(e => e.Current.Name)).FirstOrDefault(t => t.Contains(StorageHost))) != null;
            var said = await Eventually(() => Task.FromResult(Says503()), 20000, 300);
            notes.Add("said: " + busyText);
            Check(said, "the dialog says the storage refused requests, naming it");
            Check(busyText?.Contains("503") != true, "without the status number: " + busyText);
            Check(await EditionGet(c, windowId, "phone.mode") == "idle", "the QR code is taken down: " + await EditionGet(c, windowId, "phone.mode"));
            notes.Add("shot, 503: " + Screenshot("PR33-1-busy"));
            var atRefusal = await Count();
            await Task.Delay(20000);
            var later = await Count();
            Check(later == atRefusal, $"no request for the Retry-After's time after a 503 ({atRefusal} then {later})");
            // The QR code asked for again within that time: refused at once, still nothing sent.
            await Click(window, await WaitFor(window, "PhoneAdd", 5000));
            await Click(window, await WaitFor(window, "PhoneQrShow", 5000));
            await Eventually(() => Task.FromResult(Says503() && FindIn(window, "PhoneQrImage") == null), 20000, 300);
            await Task.Delay(6000);
            Check(await Count() == later, $"asked again within the Retry-After: no request goes out ({await Count()} after {later})");
            notes.Add("shot, asked again: " + Screenshot("PR33-2-busy-again"));
            await Set("phone.closeDialog");
            await WaitGone(window, "PhoneWhere", 5000);
            Check(await Eventually(async () => await EditionGet(c, windowId, "phone.watchers") == "0", 8000), "nothing left watching");
        }
        finally
        {
            try { await Ctl("?busy=0"); } catch { }
            try { await Set("phone.closeDialog"); } catch { }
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
