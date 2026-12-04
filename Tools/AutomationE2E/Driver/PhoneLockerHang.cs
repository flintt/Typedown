using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Automation;

/// <summary>
/// PR40 (hp, 2026-12-04): Typeleaf 1.4.5 hung at File > Export > Send to phone and Windows closed it, three times - WER
/// AppHangXProcB1 "lsass.exe:Vault": lsass's credential locker had stopped answering, and the phone reading secrets were
/// read from it on the window's thread. The test host's locker.hang makes every call into the locker block, as
/// there; the entry is clicked with the real mouse and the window must keep answering Windows (SendMessageTimeout, as
/// Windows tells a hung window) all the while, and the send end in a message instead of a hang. 1.4.5 blocked the window until the locker answered.
/// </summary>
internal static partial class Program
{
    [DllImport("user32.dll", EntryPoint = "SendMessageTimeoutW")]
    private static extern IntPtr Pr40SendMessageTimeout(IntPtr window, uint message, IntPtr wParam, IntPtr lParam, uint flags, uint timeout, out IntPtr result);

    // WM_NULL with SMTO_ABORTIFHUNG: what Windows asks a window before it calls it hung.
    private static bool Answers(IntPtr window, uint timeoutMs) =>
        Pr40SendMessageTimeout(window, 0, IntPtr.Zero, IntPtr.Zero, 0x0002, timeoutMs, out _) != IntPtr.Zero;

    private static async Task PR40(List<string> notes)
    {
        using var c = await Session("e2e PR40");
        var run = Guid.NewGuid().ToString("N").Substring(0, 8);
        var file = Fixture($"pr40-{run}.md", "# PR40\n\nsent while the credential locker does not answer\n");
        var id = await Open(c, file);
        var windowId = await WindowIdOf(c, id);
        var window = await WindowOf(windowId, c);
        var hung = false;
        try
        {
            // A test inbox of its own, agreed to; its secrets then only in the credential locker (1.4.6 keeps them in its
            // secrets' file: forgotten, so the locker is read, as at the first send after the update).
            await c.Call("test.edition.set", new { windowId, name = "phone.consent", value = "given" });
            await c.Call("test.edition.set", new { windowId, name = "phone.reset" });
            await Eventually(async () => (await EditionGet(c, windowId, "phone.testPhone")) != "", 30000, 300);
            Check(await EditionGet(c, windowId, "phone.testPhone") == "reset", "a new test inbox: " + await EditionGet(c, windowId, "phone.testPhone"));
            await c.Call("test.edition.set", new { windowId, name = "phone.forgetStore" });

            // The locker stops answering; File > Export > Send to phone, clicked with the mouse.
            await c.Call("test.edition.set", new { windowId, name = "locker.hang", value = "on" });
            hung = true;
            var entry = await MenuEntry(window, "MenuBarFileItem", "ExportSubMenu", "SendToPhone");
            await ClickInPopup(window, entry);
            var clicked = Stopwatch.StartNew();

            // 20 s watched: the window answers Windows within a second each time, and a message comes - read through the
            // test host (test.dialog.press "none": the open dialog's title and text). Found through UI Automation by a
            // button's text or name, the window's own Close and a hidden close button were taken for it (jobs 891, 894).
            long longest = 0, since = -1;
            var unanswered = 0;
            string? message = null;
            while (clicked.ElapsedMilliseconds < 20000)
            {
                var asked = clicked.ElapsedMilliseconds;
                if (Answers(window, 1000)) { if (since >= 0) longest = Math.Max(longest, asked - since); since = -1; }
                else { unanswered++; if (since < 0) since = asked; }
                if (since < 0 && message == null)
                {
                    try
                    {
                        var open = await c.Call("test.dialog.press", new { windowId, button = "none" });
                        var text = (string?)open?["content"] ?? "";
                        // The Phone reading dialog itself (no phone here: opened at once) has no text content; its message is
                        // in its InfoBar.
                        if (text.Length == 0) text = PhoneStatusText(window);
                        if (text.Length > 0) message = text;
                    }
                    catch (Exception) { }
                }
                if (message != null && clicked.ElapsedMilliseconds > 8000) break;
                await Task.Delay(250);
            }
            if (since >= 0) longest = Math.Max(longest, clicked.ElapsedMilliseconds - since);
            notes.Add($"window not answering: {unanswered} time(s), longest {longest} ms");
            notes.Add("the message: " + (message ?? "none"));
            notes.Add("shot: " + Screenshot("PR40-1-locker-hung"));
            Check(unanswered == 0, $"the window answers Windows throughout while the credential locker does not answer (did not {unanswered} time(s), for up to {longest} ms)");
            Check(message != null && SaysLockerNotAnswering(message), "Send to phone ends in a message that says Windows Credential Manager does not answer: " + message);

            // Closed: the app goes on as before; the locker answering again, the inbox is started over for the next runs.
            await c.Call("test.edition.set", new { windowId, name = "locker.hang", value = "off" });
            hung = false;
            await c.Call("test.dialog.press", new { windowId, button = "close" });
            var gone = await Eventually(async () =>
            {
                try { await c.Call("test.dialog.press", new { windowId, button = "none" }); return false; }
                catch (Exception) { return true; }
            }, 5000, 250);
            Check(gone, "the message's dialog is closed");
            Check(Answers(window, 1000), "the window is still there and answers after the message is closed");
            Check(await c.Call("document.list", new { windowId }) != null, "the app answers the automation API after it");
        }
        finally
        {
            try { if (hung) await c.Call("test.edition.set", new { windowId, name = "locker.hang", value = "off" }); } catch { }
            try { await CloseMenus(); } catch { }
            // 1.4.5's window, blocked up to 30 s by the hook, answers again first.
            for (var i = 0; i < 40 && !Answers(window, 1000); i++) await Task.Delay(500);
            try { await c.Call("test.edition.set", new { windowId, name = "phone.reset" }); } catch { }
            try { await c.Call("document.close", new { documentId = id }); } catch { }
        }
    }
}
