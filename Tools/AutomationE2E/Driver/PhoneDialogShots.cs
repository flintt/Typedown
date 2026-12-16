using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Automation;
using Newtonsoft.Json.Linq;

/// <summary>
/// PR32 (the user, 2026-12-04: "这个流程界面里面混了太多元素 … 你截图看下不合理的地方"): the Phone reading dialog's
/// states in screenshots, for a person to look at - in English and Chinese, at a laptop's window (1280×800) and a small
/// one (960×640): the relay's first use, its QR code, its pairing code, a phone added and listed, removed; own storage's
/// storage dialog (Test connection failed, connected), its passphrase step, its QR code, its pairing code, its phones, Start
/// over asked. Each shot is the window alone (PR32-&lt;lang&gt;-&lt;size&gt;-&lt;state&gt;.png). A step that fails is noted
/// and the next one taken: what is wanted is the pictures.
/// </summary>
internal static partial class Program
{
    /// <summary>The window alone, as a PNG in the run's output (its frame's bounds on the screen).</summary>
    private static string ShotWindow(IntPtr window, string name)
    {
        try
        {
            GetWindowRect(window, out var r);
            var width = Math.Max(1, r.Right - r.Left);
            var height = Math.Max(1, r.Bottom - r.Top);
            using var bitmap = new System.Drawing.Bitmap(width, height);
            using (var g = System.Drawing.Graphics.FromImage(bitmap)) g.CopyFromScreen(r.Left, r.Top, 0, 0, new System.Drawing.Size(width, height));
            var path = System.IO.Path.Combine(outputDir, name + ".png");
            bitmap.Save(path, System.Drawing.Imaging.ImageFormat.Png);
            return path;
        }
        catch (Exception e) { return "no screenshot: " + e.Message; }
    }

    /// <summary>Whether the Phone reading dialog's QR code is whole inside the dialog's view (and says where both are).</summary>
    private static bool QrWhole(IntPtr window, out string says)
    {
        var qr = FindIn(window, "PhoneQrImage");
        var view = FindIn(window, "PhoneDialogContent");
        if (qr == null || view == null) { says = $"QR {(qr == null ? "not found" : "found")}, view {(view == null ? "not found" : "found")}"; return false; }
        var q = qr.Current.BoundingRectangle;
        var v = view.Current.BoundingRectangle;
        var inside = q.Width > 50 && q.Left >= v.Left - 1 && q.Top >= v.Top - 1 && q.Right <= v.Right + 1 && q.Bottom <= v.Bottom + 1;
        says = $"QR {q.Width:0}x{q.Height:0} at {q.Left:0},{q.Top:0}; view {v.Left:0},{v.Top:0}-{v.Right:0},{v.Bottom:0}: {(inside ? "whole" : "CUT")}";
        return inside;
    }

    private static async Task PR32(List<string> notes)
    {
        using var c = await Session("e2e PR32");
        var run = Guid.NewGuid().ToString("N").Substring(0, 8);
        var file = Fixture($"pr32-{run}.md", "# PR32\n\nthe phone dialog's states\n");
        var id = await Open(c, file);
        var windowId = await WindowIdOf(c, id);
        var window = await WindowOf(windowId, c);
        var language = (string?)(await c.Call("test.settings.get", new { windowId, name = "Language" }))["value"];
        async Task Set(string name, string value = "") => await c.Call("test.edition.set", new { windowId, name, value });
        async Task<string> Get(string name) => await EditionGet(c, windowId, name);
        async Task Step(string what, Func<Task> action)
        {
            try { await action(); }
            catch (Exception ex) { notes.Add($"step '{what}' failed: {ex.Message}"); }
        }
        async Task CloseDialog()
        {
            try { await Set("phone.closeDialog"); } catch { }
            await Task.Delay(800);
            await Eventually(async () => await Get("phone.watchers") == "0", 8000);
        }
        // A real click where it can be made; one out of reach (below the fold) is noted - a finding - and invoked instead.
        async Task Press(AutomationElement element)
        {
            try { await Click(window, element); }
            catch (CaseFailed ex) { notes.Add($"not clickable, invoked: {element.Current.AutomationId} ({ex.Message})"); Invoke(element); }
        }
        void QrInside(string tag) { QrWhole(window, out var says); notes.Add(tag + ": " + says); }
        async Task<bool> TestPhoneDone() => await Eventually(async () => (await Get("phone.testPhone")) != "", 30000, 300);
        try
        {
            foreach (var (lang, width, height) in new[] { ("en", 1280, 800), ("zh", 1280, 800), ("en", 960, 640), ("zh", 960, 640) })
            {
                var tag = $"{lang}-{width}";
                string Shot(string state)
                {
                    var path = ShotWindow(window, $"PR32-{tag}-{state}");
                    notes.Add($"shot {tag} {state}: {path}");
                    return path;
                }
                await c.Call("test.window.navigate", new { windowId, route = "Settings" });
                await Task.Delay(800);
                await c.Call("test.settings.set", new { windowId, name = "Language", value = lang == "zh" ? "zh-Hans" : "en-US" });
                await Task.Delay(1200);
                await c.Call("test.window.navigate", new { windowId, route = "Main" });
                await Task.Delay(1500);
                window = await WindowOf(windowId, c);
                ShowWindow(window, 9); // SW_RESTORE
                HwSetWindowPos(window, IntPtr.Zero, 40, 20, width, height, 0x0004);
                await Task.Delay(800);

                // The relay: the first use's question.
                await Step("consent", async () =>
                {
                    await Set("phone.consent", "ask");
                    await Set("phone.pairing");
                    await WaitFor(window, "PhoneConsentNoWarranty", 15000);
                    await Task.Delay(600);
                    Shot("r1-consent");
                    var notNow = lang == "zh" ? "暂不" : "Not now";
                    var button = FindNamed(window, notNow, ControlType.Button);
                    if (button != null) Invoke(button);
                    await WaitGone(window, "PhoneConsentNoWarranty", 5000);
                });
                await Set("phone.consent", "given");
                await Step("relay inbox", async () => { await Set("phone.reset"); await TestPhoneDone(); });

                // The relay's QR code, then its pairing code.
                await Step("relay QR", async () =>
                {
                    await Set("phone.pairing");
                    await WaitFor(window, "PhoneWhere", 15000);
                    await Task.Delay(3500);
                    Shot("r2-qr");
                    QrInside(tag + " relay");
                });
                await Step("relay code", async () =>
                {
                    await Press(await WaitFor(window, "PhoneUseCode", 5000));
                    await Eventually(() => Task.FromResult((FindIn(window, "PhonePairingCode")?.Current.Name ?? "").Length == 9), 20000, 300);
                    await Task.Delay(500);
                    Shot("r3-code");
                    notes.Add($"{tag}: while the code is up, a QR code shown: {FindIn(window, "PhoneQrImage") != null}");
                    // What else is there to click while the code is up (the user: the QR code could be asked for again).
                    var qrAgain = FindIn(window, "PhoneUseQr");
                    notes.Add($"{tag}: while the code is up, a way back to the QR code: {(qrAgain != null ? "PhoneUseQr" : "none by id")}");
                });
                await CloseDialog();

                // A phone added (a test phone joins on the relay), listed; removed.
                string? phone = null;
                await Step("relay phone", async () =>
                {
                    await Set("phone.addTestPhone");
                    await TestPhoneDone();
                    phone = await Get("phone.testPhone");
                    await Set("phone.pairing");
                    await WaitFor(window, "PhoneRemove-" + phone, 20000);
                    await Task.Delay(1500);
                    Shot("r4-phones");
                    await Press(await WaitFor(window, "PhoneRemove-" + phone));
                    await Task.Delay(3000);
                    Shot("r5-removed");
                });
                await CloseDialog();

                // Own storage: the storage dialog, Test connection failing and passing.
                var folder = $"e2e/pr32-{run}-{tag}/";
                await Step("cloud storage", async () =>
                {
                    // Settings > Cloud storage: the list, a connection added (Test connection failing, then passing).
                    await c.Call("test.window.navigate", new { windowId, route = "Settings/CloudStorage" });
                    await WaitFor(window, "CloudStorageAdd", 10000);
                    await Task.Delay(800);
                    Shot("s0-cloud-storage");
                    await Press(await WaitFor(window, "CloudStorageAdd"));
                    var webdav = await WaitFor(window, "PhoneStorageWebDav", 10000);
                    ((SelectionItemPattern)webdav.GetCurrentPattern(SelectionItemPattern.Pattern)).Select();
                    await Task.Delay(500);
                    Shot("s1-editor");
                    await SetText(window, "CloudStorageName", $"PR32 {tag}");
                    await SetText(window, "PhoneStorageUrl", $"http://{StorageHost}:8780/dav/");
                    await SetText(window, "PhoneStorageUser", "tl-pc");
                    await Set("phone.storageSecret", "secret:wrong-password");
                    await Press(await WaitFor(window, "PhoneStorageTest"));
                    await Eventually(async () => await Get("phone.storageResult") == "Unauthorized", 20000, 300);
                    await Task.Delay(400);
                    Shot("s2-test-failed");
                    await Set("phone.storageSecret", "secret:tl-pc-test-pass");
                    await Press(await WaitFor(window, "PhoneStorageTest"));
                    await Eventually(async () => await Get("phone.storageResult") == "connected", 20000, 300);
                    await Task.Delay(400);
                    Shot("s3-test-ok");
                    Invoke(await WaitFor(window, "CloudStorageSave"));
                    await WaitGone(window, "CloudStorageName", 15000);
                    await Task.Delay(800);
                    Shot("s4-cloud-list");
                });
                await Step("where documents go", async () =>
                {
                    await c.Call("test.window.navigate", new { windowId, route = "Main" });
                    await Task.Delay(1000);
                    await Set("phone.pairing");
                    await Press(await WaitFor(window, "PhoneStorageChange", 15000));
                    await WaitFor(window, "PhoneWhereRelay", 10000);
                    await Task.Delay(600);
                    Shot("w1-where");
                    var option = Deep.All(AutomationElement.FromHandle(window), new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.RadioButton))
                        .Cast<AutomationElement>().FirstOrDefault(e => e.Current.AutomationId.StartsWith("PhoneWhereCloud-") && e.Current.Name.Contains($"PR32 {tag}"));
                    if (option == null) throw new CaseFailed("the connection is not offered");
                    await Press(option);
                    await SetText(window, "PhoneStorageFolder", folder);
                    await Task.Delay(400);
                    Shot("w2-where-chosen");
                    Invoke(await WaitFor(window, "PhoneStorageSave"));
                    await Eventually(() => Task.FromResult((FindIn(window, "PhoneWhere")?.Current.Name ?? "").Contains(":8780")), 20000, 300);
                    await Task.Delay(1500);
                    Shot("o1-own");
                });

                // The passphrase, the QR code it locks.
                await Step("own QR", async () =>
                {
                    var box = FindIn(window, "PhoneQrPassphrase");
                    if (box == null)
                    {
                        // The new flow: "Add a phone" first.
                        var add = FindIn(window, "PhoneAdd");
                        if (add != null) await Press(add);
                        await WaitFor(window, "PhoneQrPassphrase", 5000);
                    }
                    await Set("phone.storageSecret", "qr:pr32 passphrase");
                    await Task.Delay(300);
                    Shot("o2-passphrase");
                    await Press(await WaitFor(window, "PhoneQrShow"));
                    await Eventually(async () => (await Get("phone.qrText")).Length > 0, 20000, 300);
                    await Task.Delay(1500);
                    Shot("o3-qr");
                    QrInside(tag + " own");
                    await Press(await WaitFor(window, "PhoneQrLarger"));
                    await WaitFor(window, "PhoneQrLargeImage", 10000);
                    await Task.Delay(800);
                    Shot("o3b-qr-large");
                    Chord("Esc");
                    await WaitGone(window, "PhoneQrLargeImage", 5000);
                });
                await Step("own code", async () =>
                {
                    await Press(await WaitFor(window, "PhoneUseCode", 5000));
                    await Eventually(() => Task.FromResult((FindIn(window, "PhonePairingCode")?.Current.Name ?? "").Length == 9), 20000, 300);
                    await Task.Delay(500);
                    Shot("o4-code");
                    var code = FindIn(window, "PhonePairingCode")!.Current.Name;
                    var storage = new { t = "webdav", url = $"http://{StorageHost}:8780/dav/", dir = folder, user = "tl-pc", pass = "tl-pc-test-pass" };
                    var paired = (string)(await Standin("pair", new { storage, code, name = "PR32 phone" }))["device"]!;
                    await WaitFor(window, "PhoneRow-" + paired, 20000);
                    await Task.Delay(1500);
                    Shot("o5-phone");
                });
                await Step("own start over", async () =>
                {
                    var startOver = FindIn(window, "PhoneStartOver");
                    if (startOver == null)
                    {
                        var more = FindIn(window, "PhoneMore");
                        if (more != null) await Press(more);
                        await Task.Delay(500);
                        startOver = await WaitFor(window, "PhoneStartOver", 3000);
                    }
                    await Press(startOver);
                    await Task.Delay(800);
                    Shot("o6-start-over-asked");
                });
                await CloseDialog();
                await Step("back to the relay", async () => { await Set("phone.reset"); await TestPhoneDone(); });
            }
        }
        finally
        {
            try { await CloseDialog(); } catch { }
            try { await Set("phone.reset"); await TestPhoneDone(); } catch { }
            try
            {
                await c.Call("test.window.navigate", new { windowId, route = "Settings" });
                await Task.Delay(800);
                await c.Call("test.settings.set", new { windowId, name = "Language", value = language ?? "" });
                await Task.Delay(1200);
                await c.Call("test.window.navigate", new { windowId, route = "Main" });
            }
            catch { }
            try { await c.Call("document.close", new { documentId = id }); } catch { }
        }
    }
}
