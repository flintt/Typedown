using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Automation;

/// <summary>
/// ML01 (the user, 2026-12-04: with the app not in front, a click on its menu answers a beat late): the time from a real
/// click on the File menu to its menu on screen, measured with the app in front and with Notepad in front (the click then
/// also brings the app forward). The time is the first frame the menu's popup window is visible (a window of the app's
/// own, polled every few milliseconds), and when the app came to the front. A measurement: the numbers go in the notes.
/// </summary>
internal static partial class Program
{
    [DllImport("user32.dll", EntryPoint = "EnumWindows")] private static extern bool MlEnumWindows(EnumWindowsProc callback, IntPtr data);
    [DllImport("user32.dll", EntryPoint = "MoveWindow")] private static extern bool MlMoveWindow(IntPtr window, int x, int y, int width, int height, bool repaint);

    /// <summary>The app's popup windows on screen now (a menu is one).</summary>
    private static HashSet<IntPtr> VisiblePopups()
    {
        var found = new HashSet<IntPtr>();
        MlEnumWindows((h, _) =>
        {
            GetWindowThreadProcessId(h, out var pid);
            if (pid != (uint)hostPid || !IsWindowVisible(h)) return true;
            var kind = new System.Text.StringBuilder(256);
            GetClassName(h, kind, 256);
            if (kind.ToString() is "Xaml_WindowedPopupClass" or "Microsoft.UI.Content.PopupWindowSiteBridge") found.Add(h);
            return true;
        }, IntPtr.Zero);
        return found;
    }

    private static async Task ML01(List<string> notes)
    {
        using var c = await Session("e2e ML01");
        var id = await Open(c, Fixture("ml01.md", "# ML01\n\nSome text.\n"));
        var windowId = await WindowIdOf(c, id);
        var window = await WindowOf(windowId, c);
        Process? other = null;
        try
        {
            await c.Call("window.setView", new { windowId, mode = "visual", bounds = new { x = 40, y = 40, width = 1200, height = 800 } });
            await Task.Delay(1000);
            other = Process.Start(new ProcessStartInfo("notepad.exe") { UseShellExecute = true })!;
            var otherWindow = IntPtr.Zero;
            await Eventually(() => { other.Refresh(); otherWindow = other.MainWindowHandle; return Task.FromResult(otherWindow != IntPtr.Zero); }, 10000, 200);
            Check(otherWindow != IntPtr.Zero, "Notepad is open");
            // Notepad beside the app, not over its menu bar.
            MlMoveWindow(otherWindow, 700, 300, 500, 400, true);
            var file = await WaitFor(window, "MenuBarFileItem");
            var (x, y) = CenterOf(file);

            // One click on the File menu; how long until its menu is on screen (and the app in front).
            async Task<(double Menu, double Front)> Measure(bool behind)
            {
                await Activate(window);
                await c.Call("test.editor.focus", new { windowId });
                await Task.Delay(600);
                if (behind)
                {
                    SetForegroundWindow(otherWindow);
                    await Eventually(() => Task.FromResult(GetForegroundWindow() == otherWindow), 3000, 20);
                    if (GetForegroundWindow() != otherWindow)
                    {
                        // Refused: a real click on Notepad's title.
                        GetWindowRect(otherWindow, out var r);
                        SetCursorPos(r.Left + 100, r.Top + 10);
                        Send(new INPUT { type = 0, u = new InputUnion { mi = new MOUSEINPUT { dwFlags = 0x0002 } } }, new INPUT { type = 0, u = new InputUnion { mi = new MOUSEINPUT { dwFlags = 0x0004 } } });
                        await Eventually(() => Task.FromResult(GetForegroundWindow() == otherWindow), 3000, 20);
                    }
                    Check(GetForegroundWindow() == otherWindow, "Notepad in front before the click");
                    await Task.Delay(1500);
                }
                var before = VisiblePopups();
                SetCursorPos(x, y);
                await Task.Delay(150);
                var clock = Stopwatch.StartNew();
                Send(new INPUT { type = 0, u = new InputUnion { mi = new MOUSEINPUT { dwFlags = 0x0002 } } }, new INPUT { type = 0, u = new InputUnion { mi = new MOUSEINPUT { dwFlags = 0x0004 } } });
                double menu = -1, front = -1;
                while (clock.ElapsedMilliseconds < 3000 && menu < 0)
                {
                    if (front < 0 && GetForegroundWindow() == window) front = clock.Elapsed.TotalMilliseconds;
                    if (VisiblePopups().Except(before).Any()) menu = clock.Elapsed.TotalMilliseconds;
                    else await Task.Delay(2);
                }
                if (front < 0 && GetForegroundWindow() == window) front = clock.Elapsed.TotalMilliseconds;
                await Task.Delay(300);
                Send(Key(0x1B, false), Key(0x1B, true));
                await Task.Delay(400);
                if (VisiblePopups().Except(before).Any()) { Send(Key(0x1B, false), Key(0x1B, true)); await Task.Delay(300); }
                return (menu, front);
            }

            var rounds = new List<string>();
            var inFront = new List<double>();
            var behindIt = new List<double>();
            // Alternated, so whatever the machine does meanwhile falls on both.
            for (var i = 0; i < 8; i++)
            {
                var a = await Measure(false);
                var b = await Measure(true);
                inFront.Add(a.Menu);
                behindIt.Add(b.Menu);
                rounds.Add($"{i + 1}: in front {a.Menu:0} ms; behind {b.Menu:0} ms (in front after {b.Front:0} ms)");
            }
            notes.Add("rounds: " + string.Join(" | ", rounds));
            static double Median(List<double> v) { var s = v.Where(x => x >= 0).OrderBy(x => x).ToList(); return s.Count == 0 ? -1 : s[s.Count / 2]; }
            notes.Add($"median: in front {Median(inFront):0} ms, behind {Median(behindIt):0} ms; menus not seen: in front {inFront.Count(x => x < 0)}, behind {behindIt.Count(x => x < 0)}");
            notes.Add("the log around the last: " + string.Join(" | ", LogLines("window").TakeLast(6)));
            Check(inFront.All(x => x >= 0) && behindIt.All(x => x >= 0), "every click opened the menu");
        }
        finally
        {
            try { other?.Kill(); } catch { }
            try { await c.Call("document.close", new { documentId = id, discard = true }); } catch { }
        }
    }
}
