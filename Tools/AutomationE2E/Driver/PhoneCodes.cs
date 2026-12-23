using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;

/// <summary>
/// PR57 (the code audit of 2026-12-23, M1): a relay registration code lived its 10 minutes whatever the PC did - the QR
/// code put away, the dialog closed, a new one shown - so whoever saw one could still redeem it; and a device that joined
/// as a PC was not listed in Phone reading (the dialog took the phones only), so it could not be removed. Now, on the
/// staging relay: the dialog closed, the code it showed is void; a new code shown (the pairing code, then the QR code
/// again), the one before is void; a device that joined as a PC is listed as an unknown computer, a notice says it
/// joined, and Remove (real click) takes it off the list and cuts it off on the relay (401). Audit L1 (option c): a pairing
/// code whose slot someone else wrote first is replaced by a new one at once, said so, and a phone pairs with the new one;
/// three replaced in a dialog, the fourth is said as a failure.
/// Every part is checked and said even when one before failed (the unknown computer first), so a run of the build before shows all three.
/// </summary>
internal static partial class Program
{
    private static Task PR57(List<string> notes) => OnStaging("PR57", notes, new string?[] { "PR57 Pixel" }, async (c, windowId, window, heading, phones, set) =>
    {
        var failed = new List<string>();
        void Soft(bool ok, string what)
        {
            notes.Add((ok ? "ok: " : "FAILED: ") + what);
            if (!ok) failed.Add(what);
        }
        async Task<string> Result()
        {
            var said = "";
            await Eventually(async () => (said = await EditionGet(c, windowId, "phone.testPhone")) != "", 30000, 300);
            return said;
        }
        // A code redeemed by a new device as a phone: the relay's status (a device that got in is removed at the end).
        async Task<int> Redeem(string code)
        {
            await set("phone.redeemCode", new JObject { ["code"] = code }.ToString());
            var said = await Result();
            Check(said.StartsWith("{"), "redeemed: " + said);
            var answer = JObject.Parse(said);
            if ((int)answer["status"]! == 200) phones.Add((string)answer["device"]!);
            return (int)answer["status"]!;
        }
        async Task<string> ShowQr(string before)
        {
            if (await EditionGet(c, windowId, "phone.mode") != "qr")
                await Click(window, await WaitFor(window, "PhoneAdd", 10000));
            Check(await Eventually(async () => await EditionGet(c, windowId, "phone.mode") == "qr" && FindIn(window, "PhoneQrImage") != null, 20000, 300), "a QR code");
            await NewRelayCode(c, windowId, before);
            return await EditionGet(c, windowId, "phone.relayCode");
        }

        // A part that cannot go on (a control that does not come) is one failure; the next part still runs.
        async Task Part(string name, Func<Task> body)
        {
            try { await body(); }
            catch (Exception ex) { Soft(false, name + ": " + ex.Message); try { await CloseDialogs(window, set); } catch { } }
        }

        // The code the dialog showed before it was closed (part 2), replaced in part 3.
        var first = "";
        await Part("an unknown computer", async () =>
        {
            // 1. A device that joined as a PC: listed as an unknown computer, said in a notice, removed like a phone.
            await set("phone.joinAsPc", "");
            var pc = await Result();
            Check(pc.Length == 26, "a device joined as a PC: " + pc);
            phones.Add(pc);
            await OpenPhoneDialog(window);
            var row = await PhoneRowText(window, pc, t => t.Length > 0, 15000);
            notes.Add("the other PC's row: " + row);
            notes.Add("shot, the dialog with an unknown computer: " + Screenshot("PR57-1-unknown-pc"));
            Soft(row.Contains("Unknown computer") && row.Contains(pc[..4].ToUpperInvariant()), "the other PC is listed as an unknown computer: \"" + row + "\"");
            Soft((await PhoneRowText(window, phones[0], t => t.Contains("PR57 Pixel"))).Contains("PR57 Pixel"), "the phone is still listed");
            var notice = "";
            Soft(await Eventually(() => Task.FromResult((notice = (FindIn(window, "OtherPcNoticeText") ?? FindAnywhereInHost(window, "OtherPcNoticeText"))?.Current.Name ?? "").Contains(pc[..4].ToUpperInvariant())), 10000, 300),
                "a notice says an unknown computer joined: \"" + notice + "\"");
            if (FindIn(window, "PhoneRemove-" + pc) is { } remove)
            {
                await Click(window, remove);
                Soft(await Eventually(() => Task.FromResult(FindIn(window, "PhoneRow-" + pc) == null), 15000, 300), "Remove takes the other PC off the list");
                Soft(await Eventually(() => Task.FromResult(LogLines("key changed after removing " + pc).Count > 0), 15000, 500), "its removal changed the key");
                var url = (string)JObject.Parse(await EditionGet(c, windowId, "phone.inbox"))["where"]!;
                await set("phone.statusIn", new JObject { ["url"] = url, ["inbox"] = (string)JObject.Parse(await EditionGet(c, windowId, "phone.inbox"))["inbox"]!, ["device"] = pc }.ToString());
                var cut = await Result();
                Soft(cut == "401", "the relay no longer lets it in (401): " + cut);
                if (cut == "401") phones.Remove(pc);
            }
            else Soft(false, "the other PC has a Remove button");
            await CloseDialogs(window, set);
        });

        await Part("the dialog closed", async () =>
        {
            // 2. The dialog closed: the code it showed is void.
            await OpenPhoneDialog(window);
            await PhoneRowText(window, phones[0], t => t.Contains("PR57 Pixel"));
            first = await ShowQr(await EditionGet(c, windowId, "phone.relayCode"));
            var voided = LogLines("registration code(s) voided").Count;
            await CloseDialogs(window, set);
            Soft(await Eventually(() => Task.FromResult(LogLines("registration code(s) voided").Count > voided), 10000, 300),
                "the dialog closed: the log says its codes were voided");
            var status = await Redeem(first);
            Soft(status != 200, "the code of the QR code closed is refused: " + status);
        });

        await Part("a new code", async () =>
        {
            // 3. A new code shown: the one before is void (the pairing code, then the QR code again).
            await OpenPhoneDialog(window);
            var second = await ShowQr(first);
            await Click(window, await WaitFor(window, "PhoneUseCode", 10000));
            Check(await Eventually(async () => await EditionGet(c, windowId, "phone.mode") == "code", 10000, 300), "the pairing code instead");
            await Click(window, await WaitFor(window, "PhoneUseQr", 15000));
            // The click taken first: asked before it, the mode was still "code" and ShowQr looked for Add phone, hidden
            // while a code is up (jobs 1447, 1449).
            await Eventually(async () => await EditionGet(c, windowId, "phone.mode") == "qr", 10000, 300);
            var third = await ShowQr(second);
            var status = await Redeem(second);
            Soft(status != 200, "a new QR code shown: the one before is refused: " + status);
            // The code shown now still works for the phone that reads it (no device joins by it here: put away below).
            Soft(third != second && third.Length > 0, "a new code on the screen: " + third);
            await CloseDialogs(window, set);
        });

        await Part("a spoiled pairing code", async () =>
        {
            // 4. Audit L1 (the user, 2026-12-23: option c): someone without the code writes into its slot first. The PC
            // shows a new code at once, says why, and a phone pairs with the new one; after three such codes in one
            // dialog, the failure is said as before (New code offered), not a fourth.
            async Task<string> CodeShown(string not)
            {
                var code = "";
                await Eventually(() => Task.FromResult((code = FindIn(window, "PhonePairingCode")?.Current.Name ?? "").Length == 9 && code != not), 20000, 300);
                return code;
            }
            async Task Spoil(string code)
            {
                await set("phone.spoilCode", new JObject { ["code"] = code }.ToString());
                Check(await Result() == "written", "something written into the slot of " + code);
            }
            await OpenPhoneDialog(window);
            await PhoneRowText(window, phones[0], t => t.Contains("PR57 Pixel"));
            await Click(window, await WaitFor(window, "PhoneAdd", 10000));
            await Click(window, await WaitFor(window, "PhoneUseCode", 15000));
            var code = await CodeShown("");
            Check(code.Length == 9, "a pairing code: " + code);
            await Spoil(code);
            var replaced = await CodeShown(code);
            var said = "";
            await Eventually(() => Task.FromResult((said = PhoneStatusText(window)).Contains("Type this new code") || said.Contains("输入这个新码")), 5000, 300);
            notes.Add($"spoiled {code}, shown {replaced}: \"{said}\"");
            notes.Add("shot, the code replaced: " + Screenshot("PR57-4-replaced"));
            Soft(replaced.Length == 9 && replaced != code, "a new code in place of the spoiled one: " + replaced);
            Soft(said.Contains("Type this new code") || said.Contains("输入这个新码"), "it says the code before no longer works and to type the new one: \"" + said + "\"");
            Soft(LogLines("pairing code spoiled").Count > 0, "the log says the code was spoiled");
            await set("phone.joinByCode", new JObject { ["code"] = replaced, ["name"] = "PR57 Code" }.ToString());
            var joined = await Result();
            Check(joined.Length == 26, "a phone pairs with the new code: " + joined);
            phones.Add(joined);
            Soft((await PhoneRowText(window, joined, t => t.Contains("PR57 Code"), 30000)).Contains("PR57 Code"), "the phone paired with the new code is listed");

            // Two more replaced in this dialog, then the fourth spoiled code is said, not replaced.
            await Click(window, await WaitFor(window, "PhoneAdd", 10000));
            await Click(window, await WaitFor(window, "PhoneUseCode", 15000));
            var shown = await CodeShown("");
            for (var i = 2; i <= 3; i++)
            {
                await Spoil(shown);
                var next = await CodeShown(shown);
                Soft(next.Length == 9 && next != shown, $"replaced again ({i} of 3): {next}");
                shown = next;
            }
            await Spoil(shown);
            Soft(await Eventually(() => Task.FromResult(FindIn(window, "PhoneNewCode") != null), 20000, 300), "the fourth: New code offered");
            await Eventually(() => Task.FromResult((said = PhoneStatusText(window)).Contains("Get a new code") || said.Contains("请换一个新码")), 5000, 300);
            notes.Add("the fourth: \"" + said + "\"");
            Soft((FindIn(window, "PhonePairingCode")?.Current.Name ?? "") == shown, "the fourth spoiled code is not replaced");
            Soft(said.Contains("Get a new code") || said.Contains("请换一个新码"), "the failure said as before: \"" + said + "\"");
            await CloseDialogs(window, set);
        });

        Check(failed.Count == 0, "failed: " + string.Join("; ", failed));
    });
}
