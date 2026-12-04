using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Automation;

/// <summary>
/// PR43 (the user on 1.4.5.8, hp, the credential locker hung, 2026-12-04): the status bar's phone icon clicked with no
/// phone added - nothing for a long time, no window; File > Export > Phone reading… - "Add phone" grey for good. Now a
/// send on a PC that knows no phone opens Phone reading's dialog at once (nothing rendered or uploaded first), saying
/// the document goes once a phone is added; the dialog says it is loading, and a load that fails says why with a way
/// out. With a new inbox: the dialog within 2 s, Add phone usable within 2 s more. With the locker hanging (the
/// secrets still there only): the dialog at once, the message read within 6.5 s, the window answering; Start over then
/// shows a QR code. The same from File > Export > Phone reading….
/// </summary>
internal static partial class Program
{
    /// <summary>The Phone reading dialog's message (its InfoBar), as read.</summary>
    private static string PhoneStatusText(IntPtr window)
    {
        var bar = FindIn(window, "PhoneStatus");
        if (bar == null) return "";
        return (string.Join(" ", Deep.All(bar, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Text)).Cast<AutomationElement>()
            .Select(e => e.Current.Name).Where(t => t.Length > 0)) + " " + bar.Current.Name).Trim();
    }

    private static bool SaysLockerNotAnswering(string text) =>
        (text.Contains("Windows Credential Manager") && text.Contains("does not answer")) || (text.Contains("Windows 凭据管理器") && text.Contains("没有回应"));

    private static async Task PR43(List<string> notes)
    {
        using var c = await Session("e2e PR43");
        var run = Guid.NewGuid().ToString("N").Substring(0, 8);
        var id = await Open(c, Fixture($"pr43-{run}.md", $"# PR43 {run}\n\nno phone yet\n"));
        var windowId = await WindowIdOf(c, id);
        var window = await WindowOf(windowId, c);
        async Task Set(string hook, string value = "") => await c.Call("test.edition.set", new { windowId, name = hook, value });
        var hung = false;
        async Task CloseDialog()
        {
            await Set("phone.closeDialog");
            await WaitGone(window, "PhoneWhere", 5000);
            await Task.Delay(500);
        }
        try
        {
            await Set("phone.consent", "given");
            await Set("phone.reset");
            await Eventually(async () => (await EditionGet(c, windowId, "phone.testPhone")) != "", 30000, 300);
            Check(await EditionGet(c, windowId, "phone.testPhone") == "reset", "a new inbox, no phone");
            var sentBefore = LogLines("phone reading: sent ").Count;

            // 1. The status bar's icon with no phone: the dialog at once, saying the document goes once one is added.
            var clock = Stopwatch.StartNew();
            await Click(window, await WaitFor(window, "SendToPhoneStatus", 10000));
            var lead = await WaitFor(window, "PhoneSendAfter", 2000);
            notes.Add($"the dialog after {clock.ElapsedMilliseconds} ms: {lead.Current.Name}");
            Check(clock.ElapsedMilliseconds < 2500, "the dialog is up within 2 s of the click: " + clock.ElapsedMilliseconds);
            clock.Restart();
            var addEnabled = await Eventually(() => Task.FromResult(FindIn(window, "PhoneAdd")?.Current.IsEnabled == true), 2000, 100);
            notes.Add($"Add phone usable after {clock.ElapsedMilliseconds} ms");
            Check(addEnabled, "Add phone usable within 2 s");
            await Task.Delay(1000);
            Check(LogLines("phone reading: send: no phone known here").Count > 0, "the log says the dialog came first");
            Check(LogLines("phone reading: sent ").Count == sentBefore, "nothing was sent (nothing rendered or uploaded)");
            notes.Add("shot, no phone: " + Screenshot("PR43-1-no-phone"));
            await CloseDialog();

            // 2. The same with the credential locker hanging and the secrets only there.
            // The icon is usable again once the send after the dialog has looked for a phone (its ring meanwhile).
            Check(await Eventually(() => Task.FromResult(FindIn(window, "SendToPhoneStatus")?.Current.IsEnabled == true), 15000, 200), "the icon usable again after the dialog");
            await Set("phone.forgetStore");
            await Set("locker.hang", "on");
            hung = true;
            clock.Restart();
            await Click(window, await WaitFor(window, "SendToPhoneStatus", 10000));
            await WaitFor(window, "PhoneSendAfter", 2000);
            notes.Add($"locker hanging: the dialog after {clock.ElapsedMilliseconds} ms");
            var said = "";
            var answered = true;
            var told = await Eventually(() =>
            {
                answered &= Answers(window, 1000);
                return Task.FromResult(SaysLockerNotAnswering(said = PhoneStatusText(window)));
            }, 6500, 250);
            notes.Add($"locker hanging, said after {clock.ElapsedMilliseconds} ms: {said}");
            notes.Add("shot, locker hanging: " + Screenshot("PR43-2-locker"));
            Check(told, "within 6.5 s the dialog says Windows Credential Manager does not answer: " + said);
            Check(answered, "the window answered Windows throughout");
            Check(FindIn(window, "PhoneLoading") == null, "no loading line left");
            Check(FindIn(window, "PhoneAdd")?.Current.IsEnabled == true, "Add phone usable");
            await Click(window, await WaitFor(window, "PhoneStartOverConfirm", 3000));
            var qr = await Eventually(() => Task.FromResult(FindIn(window, "PhoneQrImage") != null), 20000, 300);
            notes.Add("after Start over: " + (qr ? "a QR code" : "no QR code") + "; " + PhoneStatusText(window));
            Check(qr, "Start over then shows a QR code to add a phone");
            await CloseDialog();
            await Set("locker.hang", "off");
            hung = false;

            // 3. File > Export > Phone reading…, the locker hanging again: loading said, then why, then Start over.
            await Set("phone.forgetStore");
            await Set("locker.hang", "on");
            hung = true;
            clock.Restart();
            await ClickInPopup(window, await MenuEntry(window, "MenuBarFileItem", "ExportSubMenu", "PhoneReading"));
            // Loading said - or already why: the locker's call from step 2 may still be waited for, and a new one then
            // fails at once (job 899: the message came at once, the loading line was never up long enough to be seen).
            var loadingSeen = await Eventually(() => Task.FromResult(FindIn(window, "PhoneLoading") != null || SaysLockerNotAnswering(PhoneStatusText(window))), 3000, 100);
            notes.Add($"Phone reading…: {(FindIn(window, "PhoneLoading") != null ? "loading said" : "the reason already said")} after {clock.ElapsedMilliseconds} ms");
            Check(loadingSeen, "the dialog says it is loading, or already why");
            told = await Eventually(() => Task.FromResult(SaysLockerNotAnswering(said = PhoneStatusText(window))), 6500, 250);
            notes.Add($"Phone reading…: said after {clock.ElapsedMilliseconds} ms: {said}");
            Check(told, "within 6.5 s the dialog says why: " + said);
            Check(FindIn(window, "PhoneAdd")?.Current.IsEnabled == true, "Add phone usable");
            await Click(window, await WaitFor(window, "PhoneStartOverConfirm", 3000));
            qr = await Eventually(() => Task.FromResult(FindIn(window, "PhoneQrImage") != null), 20000, 300);
            Check(qr, "Start over then shows a QR code");
            await CloseDialog();
            await Set("locker.hang", "off");
            hung = false;

            // 4. Healthy, from the menu: Add phone usable within 2 s.
            clock.Restart();
            await ClickInPopup(window, await MenuEntry(window, "MenuBarFileItem", "ExportSubMenu", "PhoneReading"));
            await WaitFor(window, "PhoneAdd", 3000);
            addEnabled = await Eventually(() => Task.FromResult(FindIn(window, "PhoneAdd")?.Current.IsEnabled == true), 2000, 100);
            notes.Add($"healthy: Add phone usable after {clock.ElapsedMilliseconds} ms");
            Check(addEnabled, "healthy: Add phone usable within 2 s");
            await CloseDialog();
        }
        finally
        {
            try { if (hung) await Set("locker.hang", "off"); } catch { }
            try { await Set("phone.closeDialog"); } catch { }
            try { await CloseMenus(); } catch { }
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
