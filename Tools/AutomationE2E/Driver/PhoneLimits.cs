using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using Typedown.Automation;

/// <summary>
/// PR45 (1.4.6, the relay's limits on the PC, protocol §9 "limits"): the Phone reading dialog says the relay's allowance
/// as the relay told it ("Relay: up to N MB per document, kept D days"); a document over the limit per document has its
/// pictures packed smaller and is sent - the stand-in phone downloads it from the relay and opens it with the inbox's key:
/// under the limit, its three pictures there as JPEGs, its text and formula as they were; a document that cannot be made
/// to fit is not sent, and the message says its size and the limit. The relay's own limits are far larger than any test
/// document, so the small ones are the test host's (phone.limits), as if the relay had said them.
/// </summary>
internal static partial class Program
{
    /// <summary>A photo-like PNG (a gradient with grain: it does not compress much, as a photo does not).</summary>
    private static void GrainyPicture(string path, int width, int height, int seed)
    {
        using var bitmap = new Bitmap(width, height, PixelFormat.Format24bppRgb);
        var data = bitmap.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.WriteOnly, PixelFormat.Format24bppRgb);
        var row = new byte[data.Stride];
        var random = new Random(seed);
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                row[x * 3] = (byte)Math.Clamp(x * 255 / width + random.Next(-14, 15), 0, 255);
                row[x * 3 + 1] = (byte)Math.Clamp(y * 255 / height + random.Next(-14, 15), 0, 255);
                row[x * 3 + 2] = (byte)Math.Clamp((x + y + seed * 40) % 255 + random.Next(-14, 15), 0, 255);
            }
            Marshal.Copy(row, 0, data.Scan0 + y * data.Stride, row.Length);
        }
        bitmap.UnlockBits(data);
        bitmap.Save(path, ImageFormat.Png);
    }

    private static async Task PR45(List<string> notes)
    {
        using var c = await Session("e2e PR45");
        var run = Guid.NewGuid().ToString("N").Substring(0, 8);
        var folder = Path.Combine(fixtures, $"pr45-{run}");
        Directory.CreateDirectory(Path.Combine(folder, "images"));
        long originals = 0;
        for (var i = 1; i <= 3; i++)
        {
            var picture = Path.Combine(folder, "images", $"p{i}.png");
            GrainyPicture(picture, 1400, 1000, i);
            originals += new FileInfo(picture).Length;
        }
        notes.Add($"three pictures, {originals / 1024} KB as PNG");
        var heading = $"PR45 fits {run}";
        var sentence = $"The words stay as they are {run}.";
        var formula = "E = mc^2 + \\int_0^1 x\\,dx";
        var file = Path.Combine(folder, $"pr45-{run}.md");
        File.WriteAllText(file, $"# {heading}\n\n{sentence}\n\n$${formula}$$\n\n![one](images/p1.png)\n\n![two](images/p2.png)\n\n![three](images/p3.png)\n");
        var id = await Open(c, file);
        var windowId = await WindowIdOf(c, id);
        var window = await WindowOf(windowId, c);
        async Task Set(string hook, string value = "") => await c.Call("test.edition.set", new { windowId, name = hook, value });
        async Task<string> TestPhone() => await EditionGet(c, windowId, "phone.testPhone");
        string? phone = null;
        var limitsSet = false;
        string? secondId = null;
        try
        {
            await Set("phone.consent", "given");
            await Set("phone.reset");
            await Eventually(async () => (await TestPhone()) != "", 30000, 300);
            Check(await TestPhone() == "reset", "a new test inbox: " + await TestPhone());
            await Set("phone.addTestPhone");
            await Eventually(async () => (await TestPhone()) is var t && (t.Length == 26 || t.StartsWith("error")), 30000, 300);
            phone = await TestPhone();
            Check(phone.Length == 26, "a test phone in the inbox: " + phone);

            // The dialog says the relay's own allowance, as the relay told it (opening the inbox, listing its devices).
            async Task<string> Allowance()
            {
                await ClickInPopup(window, await MenuEntry(window, "MenuBarFileItem", "ExportSubMenu", "PhoneReading"));
                await WaitFor(window, "PhoneListHeading", 15000);
                var said = "";
                await Eventually(() => Task.FromResult((said = FindIn(window, "PhoneRelayLimits")?.Current.Name ?? "").Length > 0), 10000, 200);
                return said;
            }
            var relays = await Allowance();
            notes.Add("the relay's own allowance, as shown: " + relays);
            notes.Add("shot, the dialog with the relay's allowance: " + Screenshot("PR45-1-allowance"));
            Check(relays.StartsWith("Relay: up to ") && relays.Contains(" MB per document, kept ") && relays.Contains(" days"),
                "the dialog says the relay's allowance: " + relays);
            await Set("phone.closeDialog");
            await WaitGone(window, "PhoneWhere", 5000);

            // Small limits, as if the relay had said them: the pictures (about 6 MB as PNG) must lose most of their bytes.
            var limit = Math.Max(400 * 1024, originals * 35 / 100);
            await Set("phone.limits", new JObject
            {
                ["tier"] = "test", ["document_bytes"] = limit, ["stored_bytes"] = 50L * 1024 * 1024, ["days"] = 2, ["per_day"] = 30,
                ["until"] = "2030-06-01T00:00:00Z",
            }.ToString());
            limitsSet = true;
            var small = await Allowance();
            notes.Add("the allowance with the test limits: " + small);
            var mb = Math.Round(limit / (1024.0 * 1024.0), 1).ToString("0.#", System.Globalization.CultureInfo.InvariantCulture);
            // The allowance's end only in an edition: Typedown's relay allowance is the free one, with no end to say
            // (PhoneReading.Limits.cs, AllowanceText).
            var untilSaid = Brand.Name == "Typedown" ? !small.Contains("until ") : small.Contains("until ");
            Check(small.Contains($"up to {mb} MB per document, kept 2 days") && untilSaid,
                $"the dialog says the limits it has ({mb} MB, 2 days{(Brand.Name == "Typedown" ? ", no end" : ", until a date")}): {small}");
            await Set("phone.closeDialog");
            await WaitGone(window, "PhoneWhere", 5000);

            // The dates in the interface language's way, not the Windows region's (1.4.5.10 on a test PC, 2026-12-05: "到 1/1/2027
            // 为止" and "最近一次连接：12/5/2026 12:21 PM" in a Chinese window): the allowance's end and the phone's last look.
            var language = (string?)(await c.Call("test.settings.get", new { windowId, name = "Language" }))["value"];
            try
            {
                // The driver runs without culture data (invariant globalization): each language's short date as a pattern.
                foreach (var (tag, until, pattern) in new[] { ("de", "01.06.2030", "dd.MM.yyyy"), ("zh-Hans", "2030/6/1", "yyyy/M/d"), ("ja", "2030/06/01", "yyyy/MM/dd") })
                {
                    await c.Call("test.window.navigate", new { windowId, route = "Settings" });
                    await Task.Delay(1500);
                    await c.Call("test.settings.set", new { windowId, name = "Language", value = tag });
                    await Task.Delay(1500);
                    await c.Call("test.window.navigate", new { windowId, route = "Main" });
                    await Task.Delay(2000);
                    var said = await Allowance();
                    var today = DateTime.Now.ToString(pattern, System.Globalization.CultureInfo.InvariantCulture);
                    var row = "";
                    await Eventually(() => Task.FromResult((row = FindIn(window, "PhoneRow-" + phone)?.Current.Name ?? "").Length > 0), 10000, 200);
                    notes.Add($"{tag}: the allowance \"{said}\", the phone's row \"{row}\"");
                    if (tag == "zh-Hans") notes.Add("shot, the dialog in Chinese: " + Screenshot("PR45-1b-zh-Hans"));
                    if (Brand.Name == "Typedown") Check(!said.Contains(until), $"{tag}: no allowance's end in Typedown: {said}");
                    else Check(said.Contains(until), $"{tag}: the allowance's end written as {until}: {said}");
                    Check(row.Contains(today), $"{tag}: the phone's last look written as {today}: {row}");
                    await Set("phone.closeDialog");
                    await WaitGone(window, "PhoneWhere", 5000);
                }
            }
            finally
            {
                try { await Set("phone.closeDialog"); } catch { }
                await c.Call("test.window.navigate", new { windowId, route = "Settings" });
                await Task.Delay(1000);
                await c.Call("test.settings.set", new { windowId, name = "Language", value = language ?? "" });
                await Task.Delay(1500);
                await c.Call("test.window.navigate", new { windowId, route = "Main" });
                await Task.Delay(2000);
            }

            // Over the limit: the pictures packed smaller, the document sent, the notice says so.
            var clock = Stopwatch.StartNew();
            await Click(window, await WaitFor(window, "SendToPhoneStatus", 10000));
            var sentText = "";
            var sent = await Eventually(() => Task.FromResult((sentText = FindIn(window, "PhoneSentNoticeText")?.Current.Name ?? "").Contains(heading)), 90000, 300);
            notes.Add($"sent after {clock.ElapsedMilliseconds} ms: {sentText}");
            Check(sent, "the document over the limit is sent: " + sentText);
            Check(sentText.Contains("3 pictures were made smaller"), "the notice says the pictures were made smaller: " + sentText);
            var log = LogLines("pictures packed smaller");
            notes.Add("log: " + string.Join(" | ", log.TakeLast(3)));

            // The stand-in phone: the object downloaded from the relay with its own token and opened with the inbox's key.
            await Set("phone.fetchSent");
            var got = "";
            await Eventually(async () => (got = await TestPhone()) != "", 60000, 300);
            Check(!got.StartsWith("error"), "the phone downloads and opens the document: " + got);
            var package = JObject.Parse(got);
            var bytes = (long)package["bytes"]!;
            var resources = (JArray)package["resources"]!;
            var html = (string?)package["html"] ?? "";
            var source = (string?)package["source"] ?? "";
            notes.Add($"received: {bytes} bytes (limit {limit}), resources: " + string.Join(", ", resources.Select(r => $"{r["path"]} {r["type"]} {(long?)r["size"] / 1024} KB")));
            Check(bytes <= limit, $"what the phone received is within the limit ({bytes} <= {limit})");
            Check(resources.Count == 3 && resources.All(r => (string?)r["type"] == "image/jpeg" && ((string?)r["path"] ?? "").EndsWith(".jpg")),
                "its three pictures are there, as JPEGs");
            Check(resources.All(r => html.Contains($"src=\"{r["path"]}\"")), "the page shows each picture under its new name");
            Check((string?)package["title"] == heading, "the title as it was: " + package["title"]);
            Check(html.Contains(sentence), "the text as it was");
            Check(source.Contains(formula), "the source with the formula as it was");
            Check(html.Contains("<math") || html.Contains("katex"), "the formula rendered in the page");

            // One that cannot fit even with its pictures at the smallest: not sent, the size and the limit said.
            await Set("phone.limits", new JObject
            {
                ["tier"] = "test", ["document_bytes"] = 40 * 1024, ["stored_bytes"] = 50L * 1024 * 1024, ["days"] = 2, ["per_day"] = 30,
            }.ToString());
            var tooLarge = Path.Combine(folder, $"pr45b-{run}.md");
            File.WriteAllText(tooLarge, $"# PR45 too large {run}\n\n{sentence}\n\n![one](images/p1.png)\n\n![two](images/p2.png)\n\n![three](images/p3.png)\n");
            secondId = await Open(c, tooLarge);
            await Task.Delay(1500);
            await Click(window, await WaitFor(window, "SendToPhoneStatus", 10000));
            string? message = null;
            await Eventually(async () =>
            {
                try { message = (string?)(await c.Call("test.dialog.press", new { windowId, button = "none" }))["content"]; }
                catch (Exception) { }
                return !string.IsNullOrEmpty(message);
            }, 90000, 500);
            notes.Add("too large, the message: " + message);
            notes.Add("shot, too large: " + Screenshot("PR45-2-too-large"));
            // The tier's name after the limit only in an edition: Typedown has the one allowance and names none (TierPart).
            var limitSaid = " MB with its pictures; the relay takes up to 0.1 MB per document" + (Brand.Name == "Typedown" ? "." : " (Test).");
            Check(message != null && message.StartsWith("This document is ") && message.Contains(limitSaid)
                && message.Contains("fewer or smaller pictures"), "the message says the document's size and the relay's limit: " + message);
            Check(FindIn(window, "PhoneSentNoticeText")?.Current.Name.Contains("too large") != true, "nothing was sent");
            await c.Call("test.dialog.press", new { windowId, button = "close" });

            // The same limits past their end (a degraded inbox's or a trial's, review 2026-12-23): not known any more, so
            // nothing fitted to them or refused by them - the relay's own allowance takes the document as it is.
            await Set("phone.limits", new JObject
            {
                ["tier"] = "test", ["document_bytes"] = 40 * 1024, ["stored_bytes"] = 50L * 1024 * 1024, ["days"] = 2, ["per_day"] = 30,
                ["until"] = DateTimeOffset.UtcNow.AddMinutes(-1).ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", System.Globalization.CultureInfo.InvariantCulture),
            }.ToString());
            await Task.Delay(500);
            await Click(window, await WaitFor(window, "SendToPhoneStatus", 10000));
            var lateText = "";
            var lateSent = await Eventually(() => Task.FromResult((lateText = FindIn(window, "PhoneSentNoticeText")?.Current.Name ?? "").Contains("PR45 too large")), 90000, 300);
            string? lateMessage = null;
            try { lateMessage = (string?)(await c.Call("test.dialog.press", new { windowId, button = "none" }))["content"]; } catch (Exception) { }
            notes.Add($"limits past their end: the notice \"{lateText}\", a message \"{lateMessage}\"");
            Check(lateSent && string.IsNullOrEmpty(lateMessage), "limits past their end: the document sent, not refused by them");
        }
        finally
        {
            try { await Set("phone.closeDialog"); } catch { }
            try { await c.Call("test.dialog.press", new { windowId, button = "close" }); } catch { }
            try { await CloseMenus(); } catch { }
            try { if (limitsSet) await Set("phone.limits", ""); } catch { }
            try
            {
                if (phone is { Length: 26 })
                {
                    await Set("phone.removeTestPhone", phone);
                    await Eventually(async () => (await TestPhone()) != "", 30000, 300);
                }
            }
            catch (Exception ex) { notes.Add("test phone not removed: " + ex.Message); }
            try { await c.Call("document.close", new { documentId = id }); } catch { }
            try { if (secondId != null) await c.Call("document.close", new { documentId = secondId }); } catch { }
        }
    }
}
