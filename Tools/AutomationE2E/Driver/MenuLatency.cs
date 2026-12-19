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

            // One click on the File menu; how long until its menu is on screen (and the app in front); then a click on Open
            // Recent, how long until its submenu is (the app in front by then either way).
            async Task<(double Menu, double Front, double Sub)> Measure(bool behind)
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
                double menu = -1, front = -1, sub = -1;
                while (clock.ElapsedMilliseconds < 3000 && menu < 0)
                {
                    if (front < 0 && GetForegroundWindow() == window) front = clock.Elapsed.TotalMilliseconds;
                    if (VisiblePopups().Except(before).Any()) menu = clock.Elapsed.TotalMilliseconds;
                    else await Task.Delay(2);
                }
                if (front < 0 && GetForegroundWindow() == window) front = clock.Elapsed.TotalMilliseconds;
                await Task.Delay(400);
                var recent = FindAnywhereInHost(window, "OpenRecentSubMenu");
                if (recent != null)
                {
                    var (rx, ry) = CenterOf(recent);
                    var open = VisiblePopups();
                    SetCursorPos(rx, ry);
                    var subClock = Stopwatch.StartNew();
                    Send(new INPUT { type = 0, u = new InputUnion { mi = new MOUSEINPUT { dwFlags = 0x0002 } } }, new INPUT { type = 0, u = new InputUnion { mi = new MOUSEINPUT { dwFlags = 0x0004 } } });
                    while (subClock.ElapsedMilliseconds < 3000 && sub < 0)
                    {
                        if (VisiblePopups().Except(open).Any()) sub = subClock.Elapsed.TotalMilliseconds;
                        else await Task.Delay(2);
                    }
                }
                await Task.Delay(300);
                for (var k = 0; k < 3 && VisiblePopups().Except(before).Any(); k++) { Send(Key(0x1B, false), Key(0x1B, true)); await Task.Delay(300); }
                return (menu, front, sub);
            }

            static double Median(List<double> v) { var s = v.Where(x => x >= 0).OrderBy(x => x).ToList(); return s.Count == 0 ? -1 : s[s.Count / 2]; }
            var missed = 0;
            // Alternated, so whatever the machine does meanwhile falls on both.
            async Task Rounds(string what, int n)
            {
                var rounds = new List<string>();
                var inFront = new List<double>(); var behindIt = new List<double>(); var subFront = new List<double>(); var subBehind = new List<double>(); var fronts = new List<double>();
                for (var i = 0; i < n; i++)
                {
                    var a = await Measure(false);
                    var b = await Measure(true);
                    inFront.Add(a.Menu); behindIt.Add(b.Menu); subFront.Add(a.Sub); subBehind.Add(b.Sub); fronts.Add(b.Front);
                    missed += new[] { a.Menu, b.Menu }.Count(x => x < 0);
                    rounds.Add($"{a.Menu:0}/{b.Menu:0} ({b.Front:0}), sub {a.Sub:0}/{b.Sub:0}");
                }
                notes.Add($"{what}: menu in front / behind (app in front after), Open Recent's submenu: " + string.Join(" | ", rounds));
                notes.Add($"{what}, medians: menu in front {Median(inFront):0} ms, behind {Median(behindIt):0} ms (in front after {Median(fronts):0} ms); submenu in front {Median(subFront):0} ms, behind {Median(subBehind):0} ms");
            }
            await Rounds("a short document", 6);
            // A long document shown (activation gives its page the keyboard back).
            var longText = string.Join("\n\n", Enumerable.Range(1, 3000).Select(i => i % 50 == 0 ? $"## Part {i}" : $"Paragraph {i} with some **bold** text and a [link](https://example.com/{i})."));
            var big = await Open(c, Fixture("ml01-long.md", "# ML01 long\n\n" + longText + "\n"));
            await Task.Delay(4000);
            try { await Rounds("a long document", 6); }
            finally { try { await c.Call("document.close", new { documentId = big, discard = true }); } catch { } }
            // The scratchpad on (its watch on the foreground window, 19aa2bea8).
            await c.Call("test.settings.set", new { windowId, name = "ScratchpadEnabled", value = true });
            await Task.Delay(800);
            try { await Rounds("the scratchpad on", 6); }
            finally { try { await c.Call("test.settings.set", new { windowId, name = "ScratchpadEnabled", value = false }); } catch { } }
            Check(missed == 0, $"every click opened the menu ({missed} not)");
        }
        finally
        {
            try { other?.Kill(); } catch { }
            try { await c.Call("document.close", new { documentId = id, discard = true }); } catch { }
        }
    }
}
