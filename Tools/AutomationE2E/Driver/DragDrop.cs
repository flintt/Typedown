using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;

/// <summary>
/// DR01: files dragged from Explorer onto the editor, as Explorer does it - an OLE drag of a file list (CF_HDROP) from
/// another process, with the mouse: a Markdown file opens, a picture goes into the document. The XAML Islands host
/// needed a drop target of its own for this (its XAML saw such drops empty); IN01 inserts pictures without a drop.
/// </summary>
internal static partial class Program
{
    private static async Task DR01(List<string> notes)
    {
        using var c = await Session("e2e DR01");
        var id = await Open(c, Fixture("dr01.md", "# DR01\n\nText.\n"));
        var windowId = await WindowIdOf(c, id);
        SetProcessDpiAwarenessContext(new IntPtr(-4));
        var at = await c.Call("test.editor.screenPoint", new { windowId, x = 300, y = 200 });
        var target = ((int)at["x"]!, (int)at["y"]!);

        var markdown = Fixture("dr01-dropped.md", "# Dropped\n\nfrom Explorer\n");
        await DragFiles(new[] { markdown }, target);
        string? opened = null;
        for (var i = 0; i < 50 && opened == null; i++)
        {
            await Task.Delay(100);
            opened = ((JArray)(await c.Call("document.list", new { windowId }))["documents"]!)
                .FirstOrDefault(d => string.Equals((string?)d["path"], markdown, StringComparison.OrdinalIgnoreCase))?["documentId"]?.ToString();
        }
        Check(opened != null, "a Markdown file dropped on the editor opens");

        // The picture into the document the window shows (the one just opened).
        var png = Path.Combine(Path.GetDirectoryName(markdown)!, "dr01-picture.png");
        File.WriteAllBytes(png, Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAABAAAAAICAIAAAB/FOjAAAAAE0lEQVR4nGPQqDhBEmIY1UALDQCJj7QBup2ubwAAAABJRU5ErkJggg=="));
        await Activate(await WindowOf(windowId, c));
        await DragFiles(new[] { png }, target);
        string text = "";
        for (var i = 0; i < 50 && !text.Contains("dr01-picture"); i++)
        {
            await Task.Delay(100);
            text = (string?)(await Get(c, opened!))["text"] ?? "";
        }
        notes.Add("after the picture: " + text.Replace("\n", "\\n"));
        Check(text.Contains("dr01-picture"), "a picture dropped on the editor goes into the document");
    }

    /// <summary>
    /// An OLE drag of files from this process to a point on screen: started with the left button down over a small
    /// window of the driver's, moved to the point in steps (the target sees DragEnter and DragOver), released there.
    /// </summary>
    private static Task DragFiles(string[] files, (int x, int y) to) => DragFiles(files, new[] { to }, null);

    /// <summary>
    /// The same drag along several points, the button held all the way and released at the last: <paramref name="at"/>
    /// runs at each point reached (its index), while the target shows what it shows during a drag (the drop areas).
    /// </summary>
    private static async Task DragFiles(string[] files, (int x, int y)[] path, Func<int, Task>? at)
    {
        var shown = new TaskCompletionSource<IntPtr>(TaskCreationOptions.RunContinuationsAsynchronously);
        var started = new TaskCompletionSource<bool>();
        var done = new TaskCompletionSource<bool>();
        System.Windows.Forms.Form? source = null;
        // In the background: a thread left with its window (pressed elsewhere, the drag never started) kept the driver's
        // process from ending after the last case - the results written, the run waited on until stopped as gone quiet.
        var thread = new Thread(() =>
        {
            using var form = new System.Windows.Forms.Form
            {
                FormBorderStyle = System.Windows.Forms.FormBorderStyle.None, TopMost = true, ShowInTaskbar = false,
                StartPosition = System.Windows.Forms.FormStartPosition.Manual, Location = new System.Drawing.Point(20, 20), Size = new System.Drawing.Size(60, 60),
            };
            source = form;
            form.MouseDown += (_, _) =>
            {
                started.TrySetResult(true);
                var data = new System.Windows.Forms.DataObject(System.Windows.Forms.DataFormats.FileDrop, files);
                form.DoDragDrop(data, System.Windows.Forms.DragDropEffects.Copy | System.Windows.Forms.DragDropEffects.Link | System.Windows.Forms.DragDropEffects.Move);
                done.TrySetResult(true);
                form.Close();
            };
            form.Shown += (_, _) => { form.Activate(); shown.TrySetResult(form.Handle); };
            System.Windows.Forms.Application.Run(form);
        }) { IsBackground = true, Name = "drag source" };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        var pressed = false;
        var dragging = false;
        try
        {
            // The window on screen first (it was given a fixed 600 ms), and pressed where nothing is over it: another window
            // there is named (the driver's log, and the failure), the source window put on top again, and when that window
            // stays over the point, a point of the source window it leaves free is pressed. At DS15's failure (job 1583) the
            // source window had come up not on top and under the test window, which a side bar drag had just brought to the
            // front - Windows keeps a window of a process without the foreground from going over the foreground window - and
            // the test window covers the corner of it pressed; put on top again it stayed under there on one PC (job 1582).
            if (await Task.WhenAny(shown.Task, Task.Delay(10000)) != shown.Task) throw new CaseFailed("the drag did not start: its source window did not show within 10 s");
            var handle = await shown.Task;
            await Task.Delay(300);
            var press = (x: 50, y: 50);
            var under = WindowOverDragSource(press.x, press.y, handle);
            if (under != null)
            {
                Console.Error.WriteLine($"{currentCase}: the drag's source window was under {under} at {press.x},{press.y}; put on top again (the windows there from the top: {WindowsAt(press.x, press.y, handle)})");
                DdSetWindowPos(handle, new IntPtr(-1) /* HWND_TOPMOST */, 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0010 | 0x0040 /* no size, no move, no activate, show */);
                await Task.Delay(200);
                if (WindowOverDragSource(press.x, press.y, handle) is { } still)
                {
                    under = still;
                    if (FreePointOf(handle) is { } free)
                    {
                        Console.Error.WriteLine($"{currentCase}: still under it; pressed at {free.x},{free.y} instead, nothing over the source window there");
                        press = free;
                        under = null;
                    }
                }
                else under = null;
            }
            SetCursorPos(press.x, press.y);
            await Task.Delay(100);
            Send(new INPUT { type = 0, u = new InputUnion { mi = new MOUSEINPUT { dwFlags = 0x0002 } } });
            pressed = true;
            if (await Task.WhenAny(started.Task, Task.Delay(3000)) != started.Task)
                throw new CaseFailed($"the drag did not start (pressed at {press.x},{press.y}" + (under != null ? $", under {under}; the windows there from the top: {WindowsAt(press.x, press.y, handle)})" : ")"));
            dragging = true;
            await Task.Delay(200);
            // To the point in steps, a real move each (OLE follows the mouse, not the cursor's position).
            var from = press;
            for (var p = 0; p < path.Length; p++)
            {
                var to = path[p];
                for (var i = 1; i <= 20; i++)
                {
                    SetCursorPos(from.x + (to.x - from.x) * i / 20, from.y + (to.y - from.y) * i / 20);
                    Send(new INPUT { type = 0, u = new InputUnion { mi = new MOUSEINPUT { dx = 0, dy = 0, dwFlags = 0x0001 } } });
                    await Task.Delay(40);
                }
                from = to;
                await Task.Delay(400);
                if (at != null) await at(p);
            }
        }
        finally
        {
            // Released whatever a check during the drag said, and when the drag did not start: a button left down would
            // hold the next case's mouse.
            if (pressed) Send(new INPUT { type = 0, u = new InputUnion { mi = new MOUSEINPUT { dwFlags = 0x0004 } } });
            // Not started: the source window closed, not left on top of the screen where the next drag's is pressed (it took
            // that press, and the next drag did not start either).
            if (!dragging)
            {
                try { source?.BeginInvoke(new Action(() => source.Close())); } catch (Exception) { }
                thread.Join(2000);
            }
        }
        if (await Task.WhenAny(done.Task, Task.Delay(5000)) != done.Task) throw new CaseFailed("the drag did not end");
        thread.Join(2000);
    }

    [DllImport("user32.dll", EntryPoint = "SetWindowPos")] private static extern bool DdSetWindowPos(IntPtr window, IntPtr after, int x, int y, int width, int height, uint flags);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongW")] private static extern int DdGetWindowLong(IntPtr window, int index);

    /// <summary>A point of the drag's source window no other window is over (a grid 8 px apart), or null.</summary>
    private static (int x, int y)? FreePointOf(IntPtr source)
    {
        if (!GetWindowRect(source, out var r)) return null;
        for (var y = r.Top + 4; y < r.Bottom - 3; y += 8)
            for (var x = r.Left + 4; x < r.Right - 3; x += 8)
                if (WindowOverDragSource(x, y, source) == null) return (x, y);
        return null;
    }

    /// <summary>
    /// The windows of the desktop over a point, from the top down to the drag's source window (at most eight): class,
    /// process, always on top or not, cloaked, disabled, and where - which one is over the source window, and why.
    /// </summary>
    private static string WindowsAt(int x, int y, IntPtr source)
    {
        var found = new List<string>();
        EnumWindows((w, _) =>
        {
            if (!IsWindowVisible(w) || !GetWindowRect(w, out var r) || x < r.Left || x >= r.Right || y < r.Top || y >= r.Bottom) return true;
            var name = new System.Text.StringBuilder(256);
            GetClassName(w, name, 256);
            GetWindowThreadProcessId(w, out var pid);
            var who = w == source ? "the source window" : pid == hostPid ? "the test host" : pid == Environment.ProcessId ? "the driver" : "process " + pid;
            var exStyle = DdGetWindowLong(w, -20 /* GWL_EXSTYLE */);
            DwmGetWindowAttributeInt(w, 14 /* DWMWA_CLOAKED */, out var cloaked, 4);
            found.Add($"{name} of {who}{((exStyle & 0x8) != 0 ? ", on top" : "")}{(cloaked != 0 ? ", cloaked" : "")}{(Ft08IsWindowEnabled(w) ? "" : ", disabled")} [{r.Left},{r.Top},{r.Right},{r.Bottom}]");
            return w != source && found.Count < 8;
        }, IntPtr.Zero);
        return string.Join(" | ", found);
    }

    /// <summary>
    /// The window at a point of the screen when it is not the drag's source window: its class and process, and whether it
    /// is always on top as the source window is, or null.
    /// </summary>
    private static string? WindowOverDragSource(int x, int y, IntPtr source)
    {
        var at = WindowFromPoint(new POINT { X = x, Y = y });
        var top = GetAncestor(at, 2 /* GA_ROOT */);
        if (at == source || top == source) return null;
        if (top == IntPtr.Zero) top = at;
        var name = new System.Text.StringBuilder(256);
        GetClassName(top, name, 256);
        GetWindowThreadProcessId(top, out var pid);
        string process;
        try { using var p = Process.GetProcessById((int)pid); process = p.ProcessName; } catch (Exception) { process = "process " + pid; }
        var onTop = (DdGetWindowLong(top, -20 /* GWL_EXSTYLE */) & 0x8 /* WS_EX_TOPMOST */) != 0;
        return $"{(name.Length > 0 ? name.ToString() : "no window")} of {process}{(pid == hostPid ? " (the test host)" : "")}, {(onTop ? "always on top" : "not on top")}";
    }
}
