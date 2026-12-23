using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Automation;
using Newtonsoft.Json.Linq;

/// <summary>
/// The host's window thread, its start and what it keeps (the audit of 2026-12-23, section 3: P6, P7, P8, P10, P11, P14,
/// P19, P20, P24), each measured in the real window: how long the thread is held (a WM_NULL sent and timed, as Windows
/// tells a window that does not answer) and how many times a piece of work was done there (test.work.counts).
/// </summary>
internal static partial class Program
{
    [DllImport("user32.dll", EntryPoint = "SendMessageTimeoutW")]
    private static extern IntPtr HuSendMessageTimeout(IntPtr window, uint message, IntPtr wParam, IntPtr lParam, uint flags, uint timeout, out IntPtr result);

    /// <summary>The window's thread asked every 20 ms whether it answers (WM_NULL); the longest wait, and the waits of 250 ms or more.</summary>
    private sealed class UiPing : IDisposable
    {
        private readonly IntPtr window;
        private readonly Thread thread;
        private volatile bool stop;
        public long MaxMs;
        public int Slow;
        public int Count;

        public UiPing(IntPtr window)
        {
            this.window = window;
            thread = new Thread(Run) { IsBackground = true, Name = "ui ping" };
            thread.Start();
        }

        private void Run()
        {
            while (!stop)
            {
                var clock = Stopwatch.StartNew();
                HuSendMessageTimeout(window, 0 /* WM_NULL */, IntPtr.Zero, IntPtr.Zero, 0, 60000, out _);
                var ms = clock.ElapsedMilliseconds;
                Count++;
                if (ms > MaxMs) MaxMs = ms;
                if (ms >= 250) Slow++;
                Thread.Sleep(20);
            }
        }

        public override string ToString() => $"longest wait {MaxMs} ms, {Slow} of {Count} waits 250 ms or more";

        public void Dispose()
        {
            stop = true;
            thread.Join(65000);
        }
    }

    private static async Task<Dictionary<string, long>> WorkCounts(Client c) =>
        ((JObject)(await c.Call("test.work.counts"))["counts"]!).Properties().ToDictionary(p => p.Name, p => (long)p.Value);

    private static long Delta(Dictionary<string, long> before, Dictionary<string, long> after, string name) =>
        (after.TryGetValue(name, out var a) ? a : 0) - (before.TryGetValue(name, out var b) ? b : 0);

    /// <summary>The processes of the test host's program other than the test host itself.</summary>
    private static List<Process> OtherHostProcesses()
    {
        var name = Path.GetFileNameWithoutExtension(hostExe);
        var others = new List<Process>();
        foreach (var p in Process.GetProcessesByName(name))
        {
            if (p.Id == hostPid) { p.Dispose(); continue; }
            try
            {
                if (string.Equals(p.MainModule?.FileName, hostExe, StringComparison.OrdinalIgnoreCase)) { others.Add(p); continue; }
            }
            catch (Exception) { }
            p.Dispose();
        }
        return others;
    }

    private static async Task<List<string>> OpenPaths(Client c) =>
        ((JArray)(await c.Call("document.list"))["documents"]!).Select(d => (string?)d["path"] ?? "").ToList();

    /// <summary>
    /// HU01 (P6): the program started with a file while the running one's window thread is held (13 s, longer than the 10 s
    /// the launch waited before starting a whole second instance of its own): no second instance; the launch ends by
    /// itself and the file opens in the running one. Then three started at once while it is held: the three files there.
    /// </summary>
    private static async Task HU01(List<string> notes)
    {
        using var c = await Session("e2e HU01");
        using var blocker = await Session("e2e HU01 block");
        var id = await Open(c, Fixture("hu01.md", "# HU01\n"));
        var windowId = await WindowIdOf(c, id);
        var opened = new List<string>();
        var failures = new List<string>();
        try
        {
            foreach (var (round, count, blockMs) in new[] { ("one", 1, 13000), ("three at once", 3, 8000) })
            {
                var files = Enumerable.Range(0, count).Select(i => Fixture($"hu01-{round.Replace(' ', '-')}-{i}.md", $"# HU01 {round} {i}\n")).ToList();
                var block = blocker.Call("test.ui.block", new { windowId, ms = blockMs });
                await Task.Delay(500);
                var clock = Stopwatch.StartNew();
                var launches = files.Select(f => Process.Start(new ProcessStartInfo(hostExe, $"--automation-test-root \"{testRoot}\" \"{f}\"") { UseShellExecute = false })!).ToList();
                // The launches wait for the running one; past the old 10 s, one that gave up would have started an instance.
                await block.WaitAsync(TimeSpan.FromSeconds(40));
                var blockEnded = clock.ElapsedMilliseconds;
                var ends = new List<string>();
                foreach (var p in launches)
                {
                    var ended = p.WaitForExit(20000);
                    ends.Add(ended ? $"ended at {clock.ElapsedMilliseconds} ms (exit {p.ExitCode})" : "still running 20 s after the block");
                }
                var shown = await Eventually(async () => { var paths = await OpenPaths(c); return files.All(f => paths.Any(p => SamePath(p, f))); }, 15000, 250);
                var paths = await OpenPaths(c);
                var others = OtherHostProcesses();
                notes.Add($"{round}: the block ended at {blockEnded} ms; launches {string.Join("; ", ends)}; files open in the running instance: {files.Count(f => paths.Any(p => SamePath(p, f)))} of {files.Count}; other instances: {others.Count}");
                if (others.Count > 0) failures.Add($"{round}: {others.Count} other instance(s) of the program running");
                if (!shown) failures.Add($"{round}: not every file opened in the running instance");
                if (launches.Any(p => !p.HasExited)) failures.Add($"{round}: a launch did not end");
                opened.AddRange(files);
                foreach (var p in others) { try { p.Kill(); } catch (Exception) { } p.Dispose(); }
                foreach (var p in launches) { try { if (!p.HasExited) p.Kill(); } catch (Exception) { } p.Dispose(); }
                await Task.Delay(1000);
            }
            Check(failures.Count == 0, "a launch while the running instance is busy hands its file over and starts no instance of its own: " + string.Join("; ", failures));
        }
        finally
        {
            foreach (var p in OtherHostProcesses()) { try { p.Kill(); } catch (Exception) { } p.Dispose(); }
            foreach (var doc in ((JArray)(await c.Call("document.list"))["documents"]!).Where(d => opened.Any(f => SamePath((string?)d["path"] ?? "", f))))
                try { await c.Call("document.close", new { documentId = (string)doc["documentId"]! }); } catch { }
            try { await c.Call("document.close", new { documentId = id }); } catch { }
        }
    }

    private delegate IntPtr HuHookProc(int code, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll", SetLastError = true)] private static extern IntPtr SetWindowsHookExW(int id, HuHookProc proc, IntPtr module, uint thread);
    [DllImport("user32.dll")] private static extern bool UnhookWindowsHookEx(IntPtr hook);
    [DllImport("user32.dll")] private static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll")] private static extern int GetMessageW(out HuMsg msg, IntPtr window, uint min, uint max);
    [DllImport("user32.dll")] private static extern bool PostThreadMessageW(uint thread, uint message, IntPtr wParam, IntPtr lParam);
    [DllImport("kernel32.dll")] private static extern uint GetCurrentThreadId();
    [DllImport("kernel32.dll")] private static extern IntPtr GetModuleHandleW(IntPtr name);
    [StructLayout(LayoutKind.Sequential)] private struct HuMsg { public IntPtr hwnd; public uint message; public IntPtr wParam; public IntPtr lParam; public uint time; public int x, y; }

    /// <summary>
    /// A low-level keyboard hook of the driver's own, on a thread of its own: when a key reaches it. Put in before the app's
    /// (which goes in when its window is activated), it is called after the app's: the time from the key sent to here is
    /// what the app's hook held it.
    /// </summary>
    private sealed class KeyArrivals : IDisposable
    {
        private readonly Thread thread;
        private uint threadId;
        private readonly ManualResetEventSlim ready = new();
        private HuHookProc? proc;
        public readonly List<(int Vk, long At)> Seen = new();

        public KeyArrivals()
        {
            thread = new Thread(Run) { IsBackground = true, Name = "driver key hook" };
            thread.Start();
            ready.Wait(5000);
        }

        private void Run()
        {
            threadId = GetCurrentThreadId();
            proc = (code, wParam, lParam) =>
            {
                if (code >= 0 && (wParam == (IntPtr)0x0100 || wParam == (IntPtr)0x0104))
                {
                    var vk = Marshal.ReadInt32(lParam);
                    lock (Seen) Seen.Add((vk, Stopwatch.GetTimestamp()));
                }
                return CallNextHookEx(IntPtr.Zero, code, wParam, lParam);
            };
            var hook = SetWindowsHookExW(13 /* WH_KEYBOARD_LL */, proc, GetModuleHandleW(IntPtr.Zero), 0);
            ready.Set();
            while (GetMessageW(out _, IntPtr.Zero, 0, 0) > 0) { }
            UnhookWindowsHookEx(hook);
        }

        public long? MsAfter(int vk, long sentAt)
        {
            lock (Seen)
                foreach (var (v, at) in Seen)
                    if (v == vk && at >= sentAt) return (at - sentAt) * 1000 / Stopwatch.Frequency;
            return null;
        }

        public void Dispose()
        {
            PostThreadMessageW(threadId, 0x0012 /* WM_QUIT */, IntPtr.Zero, IntPtr.Zero);
            thread.Join(3000);
        }
    }

    /// <summary>
    /// HU02 (P7): the app's keyboard hook while its window thread is held (3 s): a letter typed is not held back by it (the
    /// time it takes to reach a hook after the app's), and the side pane's key pressed after works without the window
    /// activated again (Windows takes away a hook that does not answer in time, and the app's keys stopped working).
    /// </summary>
    private static async Task HU02(List<string> notes)
    {
        using var c = await Session("e2e HU02");
        using var blocker = await Session("e2e HU02 block");
        var id = await Open(c, Fixture("hu02.md", "# HU02\n\nThe caret is here.\n"));
        var windowId = await WindowIdOf(c, id);
        var window = await WindowOf(windowId, c);
        async Task<string> Pane() =>
            !(bool)(await c.Call("test.settings.get", new { windowId, name = "SidePaneOpen" }))["value"]! ? "closed"
            : (int)(await c.Call("test.settings.get", new { windowId, name = "SidePaneIndex" }))["value"]! == 1 ? "outline" : "files";
        using var arrivals = new KeyArrivals();
        try
        {
            await c.Call("window.setView", new { windowId, mode = "visual", sidePane = new { open = false } });
            await WaitUntilDrawn(c, windowId, id, "The caret is here.");
            // Minimized and back: the app's hook goes in again, ahead of the driver's.
            ShowWindow(window, 6 /* SW_MINIMIZE */);
            await Task.Delay(1000);
            ShowWindow(window, 9 /* SW_RESTORE */);
            await Activate(window);
            await Task.Delay(500);
            await ClickEditorText(c, windowId, window, "The caret is here.");
            await Task.Delay(300);
            Chord("End");
            await Task.Delay(300);
            long Letter()
            {
                var sent = Stopwatch.GetTimestamp();
                Send(Key(0x58, false), Key(0x58, true));
                return sent;
            }
            var freeAt = Letter();
            await Task.Delay(500);
            var free = arrivals.MsAfter(0x58, freeAt);
            var block = blocker.Call("test.ui.block", new { windowId, ms = 3000 });
            await Task.Delay(400);
            var heldAt = Letter();
            await Task.Delay(1500);
            var held = arrivals.MsAfter(0x58, heldAt);
            await block.WaitAsync(TimeSpan.FromSeconds(20));
            await Task.Delay(1000);
            var afterAt = Letter();
            await Task.Delay(500);
            var after = arrivals.MsAfter(0x58, afterAt);
            notes.Add($"a letter reached the next hook after: {free} ms with the thread free, {(held?.ToString() ?? "not within 1.5 s")} ms while it was held, {after} ms after");
            Chord("Ctrl+Shift+O");
            var outline = await Eventually(async () => await Pane() == "outline", 3000, 100);
            notes.Add($"Ctrl+Shift+O after the hold: the side pane {await Pane()}");
            Check(held is { } h && h < 100, $"a letter typed while the window's thread is held is not held back by the app's hook ({held?.ToString() ?? "over 1500"} ms)");
            Check(outline, "the app's own key works after its thread was held, without the window activated again");
        }
        finally
        {
            try { await c.Call("window.setView", new { windowId, sidePane = new { open = false } }); } catch { }
            try { await c.Call("document.save", new { documentId = id }); await c.Call("document.close", new { documentId = id }); } catch { }
        }
    }

    /// <summary>
    /// HU12 (P7): a key the app registers but then does not take (Ctrl+A, taken only when the editor has the focus),
    /// pressed in the folder search's box while the window's thread is held: the hook keeps it from the page while the
    /// thread does not answer, and must send it again when nothing takes it - it was lost. The box's text all selected by
    /// it, a letter typed after replaces it.
    /// </summary>
    private static async Task HU12(List<string> notes)
    {
        using var c = await Session("e2e HU12");
        using var blocker = await Session("e2e HU12 block");
        var id = await Open(c, Fixture("hu12.md", "# HU12\n"));
        var windowId = await WindowIdOf(c, id);
        var window = await WindowOf(windowId, c);
        try
        {
            await c.Call("window.setView", new { windowId, sidePane = new { open = true, page = "files" } });
            await OpenFolderSearch(window);
            TypeText("abc");
            await Task.Delay(800);
            var block = blocker.Call("test.ui.block", new { windowId, ms = 3000 });
            await Task.Delay(500);
            Chord("Ctrl+A");
            await block.WaitAsync(TimeSpan.FromSeconds(20));
            await Task.Delay(1000);
            TypeText("z");
            await Task.Delay(1000);
            // The box as found when the search was opened; its text from it or from the edit field inside it.
            var box = await WaitFor(window, "SearchTextBox");
            string? text = null;
            foreach (var e in new[] { box }.Concat(box.FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Edit)).Cast<AutomationElement>()))
                if (e.TryGetCurrentPattern(ValuePattern.Pattern, out var v)) { text = ((ValuePattern)v).Current.Value; break; }
            text ??= box.Current.Name;
            notes.Add($"the box after Ctrl+A while the thread was held, then z: '{text}'");
            Check(text == "z", $"Ctrl+A pressed while the window's thread was held reaches the box when nothing in the app takes it ('{text}'; 'abcz' is the key lost)");
        }
        finally
        {
            try { Chord("Esc"); } catch { }
            try { await c.Call("document.close", new { documentId = id }); } catch { }
        }
    }

    /// <summary>
    /// HU13 (the review of 2026-12-23, 5.2: order): keys typed into the document while the window's thread is held reach
    /// it in the order typed, a shortcut among them too. Delete, Left and a letter: Delete takes out the letter after the
    /// caret first (the File menu opened and closed before: Delete was then registered for the recent list for good, kept
    /// back by the hook and sent again after the keys typed since, and took out another letter). Then a letter, Ctrl+A and
    /// a letter: the last letter replaces the whole text (Ctrl+A was kept back and run after it, and nothing was replaced).
    /// </summary>
    private static async Task HU13(List<string> notes)
    {
        using var c = await Session("e2e HU13");
        using var blocker = await Session("e2e HU13 block");
        var id = await Open(c, Fixture("hu13.md", "# HU13\n\nabcdef\n"));
        var windowId = await WindowIdOf(c, id);
        var window = await WindowOf(windowId, c);
        async Task<string> Text() => ((string)(await Get(c, id))["text"]!).Replace("\r\n", "\n");
        // The document as the page shows it (its own text, the keys as they reached it).
        async Task<string> Page() => (string?)(await c.Call("test.editor.eval", new { windowId, script = "document.querySelector('#ag-editor-id')?.innerText ?? ''" }))["result"] ?? "";
        // The host's copy once it has what is wanted, or as it is after 15 s.
        async Task<string> HostWhenItHas(string wanted)
        {
            var text = "";
            await Eventually(async () => (text = await Text()).Contains(wanted), 15000, 250);
            return text;
        }
        // Where the caret is and whether the page has the keyboard, for the notes.
        async Task<string?> Caret() => (string?)(await c.Call("test.editor.eval", new { windowId, script = "(() => { const s = getSelection(); const n = s.anchorNode; return JSON.stringify(n ? n.textContent : null) + ' at ' + s.anchorOffset + ', focus ' + document.hasFocus() })()" }))["result"];
        var failures = new List<string>();
        try
        {
            await c.Call("window.setView", new { windowId, mode = "visual", sidePane = new { open = false } });
            await WaitUntilDrawn(c, windowId, id, "abcdef");
            // The File menu with its recent list opened and closed, as a reader does now and then.
            await FileMenuByClick(window);
            await Task.Delay(600);
            await CloseMenus();
            await ClickEditorText(c, windowId, window, "abcdef");
            await Task.Delay(300);
            Chord("End");
            for (var i = 0; i < 3; i++) Chord("Left");
            await Task.Delay(500);
            // Another program's window come to the front meanwhile (job 1492: the keys went to it): the case says so.
            Check(GetForegroundWindow() == window, $"the app in front before its thread is held ({GetForegroundWindow()} is)");
            notes.Add($"before the hold: caret {await Caret()}, in front {(GetForegroundWindow() == window ? "the app" : GetForegroundWindow().ToString())}");
            var logFrom = DebugLogLength();

            var block = blocker.Call("test.ui.block", new { windowId, ms = 3000 });
            await Task.Delay(500);
            Chord("Delete");
            Chord("Left");
            TypeText("X");
            var typedWhileHeld = !block.IsCompleted;
            await block.WaitAsync(TimeSpan.FromSeconds(20));
            // The order is the page's: read off its own text. The host's copy is noted beside it - it took the page's
            // reports of keys typed during the hold seconds late (job 1495), or not within 15 s (jobs 1488, 1496), which
            // is a matter of its own (todo), not of the keys' order.
            var first = "";
            await Eventually(async () => (first = await Page()).Contains("abX"), 5000, 200);
            var hostFirst = await HostWhenItHas("abX");
            notes.Add($"Delete, Left, X with the caret after abc, the thread held: the page has {first.Replace("\n", "\\n")}; the host's copy {hostFirst.Replace("\n", "\\n")}; caret now {await Caret()}");
            if (!first.Contains("abXcef") || !hostFirst.Contains("abX"))
            {
                notes.Add("shot: " + Screenshot("HU13-first"));
                foreach (var line in DebugLogSince(logFrom).TakeLast(120)) notes.Add("log: " + (line.Length > 240 ? line[..240] : line));
            }
            if (!typedWhileHeld) failures.Add("the keys were typed after the window's thread was free");
            if (!first.Contains("abXcef")) failures.Add($"Delete, Left and X reach the document in that order: abXcef ('{first.Replace("\n", "\\n")}'; 'abXdef' is Delete run after the others)");
            await ClickEditorText(c, windowId, window, first.Contains("abXcef") ? "abXcef" : "ab");
            Chord("End");

            await Task.Delay(800);
            block = blocker.Call("test.ui.block", new { windowId, ms = 3000 });
            await Task.Delay(500);
            TypeText("Q");
            Chord("Ctrl+A");
            TypeText("Z");
            typedWhileHeld = !block.IsCompleted;
            await block.WaitAsync(TimeSpan.FromSeconds(20));
            var second = "";
            await Eventually(async () => (second = await Page()).Contains('Z'), 5000, 200);
            await Task.Delay(1000);
            second = await Page();
            var hostSecond = await HostWhenItHas("Z");
            notes.Add($"Q, Ctrl+A, Z, the thread held: the page has {second.Replace("\n", "\\n")}; the host's copy {hostSecond.Replace("\n", "\\n")}");
            if (!typedWhileHeld) failures.Add("the second keys were typed after the window's thread was free");
            if (!(second.Contains('Z') && !second.Contains('Q')))
                failures.Add($"Q, Ctrl+A, Z reach the document in that order: Z replaces the text Q was typed in ('{second.Replace("\n", "\\n")}'; Q and Z both there is Ctrl+A run after Z)");
            Check(failures.Count == 0, string.Join("; ", failures));
        }
        finally
        {
            try { await CloseMenus(); } catch { }
            try { await c.Call("document.close", new { documentId = id, discard = true }); } catch { }
        }
    }

    /// <summary>
    /// HU14 (the review of 2026-12-23, 5.2: another program): the window's thread held, the user goes to another program
    /// (Notepad) and types there, shortcuts of this app among the keys: they all reach that program, in order, and none is
    /// run in this app when its thread is free (its keyboard hook, which its thread takes away as the window is left, is
    /// still in while the thread is held). Ctrl+Z and Ctrl+A were kept from Notepad and run in the document behind it.
    /// </summary>
    private static async Task HU14(List<string> notes)
    {
        using var c = await Session("e2e HU14");
        using var blocker = await Session("e2e HU14 block");
        var id = await Open(c, Fixture("hu14.md", "# HU14\n\nkeep this\n"));
        var windowId = await WindowIdOf(c, id);
        var window = await WindowOf(windowId, c);
        async Task<string> Text() => ((string)(await Get(c, id))["text"]!).Replace("\r\n", "\n");
        // The page's own text too: the host's copy can trail the page's (HU13).
        async Task<string> Page() => (string?)(await c.Call("test.editor.eval", new { windowId, script = "document.querySelector('#ag-editor-id')?.innerText ?? ''" }))["result"] ?? "";
        Process? other = null;
        try
        {
            await c.Call("window.setView", new { windowId, mode = "visual", sidePane = new { open = false }, bounds = new { x = 40, y = 40, width = 1000, height = 700 } });
            await WaitUntilDrawn(c, windowId, id, "keep this");
            other = Process.Start(new ProcessStartInfo("notepad.exe") { UseShellExecute = true })!;
            var otherWindow = IntPtr.Zero;
            await Eventually(() => { other.Refresh(); otherWindow = other.MainWindowHandle; return Task.FromResult(otherWindow != IntPtr.Zero); }, 10000, 200);
            Check(otherWindow != IntPtr.Zero, "Notepad is open");
            MlMoveWindow(otherWindow, 700, 300, 500, 400, true);
            await Task.Delay(800);
            // Back to the app, a letter typed in the document: something its Ctrl+Z would take back.
            await ClickEditorText(c, windowId, window, "keep this");
            Chord("End");
            TypeText("Q");
            await Eventually(async () => (await Text()).Contains("keep thisQ"), 3000, 150);
            await Task.Delay(1200);
            var before = await Text();
            var pageBefore = await Page();
            Check(GetForegroundWindow() == window, "the app in front before its thread is held");

            var block = blocker.Call("test.ui.block", new { windowId, ms = 5000 });
            await Task.Delay(400);
            await Activate(otherWindow);
            var inFront = GetForegroundWindow() == otherWindow;
            await Task.Delay(300);
            TypeText("abc");
            Chord("Ctrl+Z");
            Chord("Ctrl+A");
            TypeText("z");
            var typedWhileHeld = !block.IsCompleted;
            await block.WaitAsync(TimeSpan.FromSeconds(20));
            await Task.Delay(1500);
            var after = await Text();
            var pageAfter = await Page();
            var notepad = WindowText(otherWindow);
            notes.Add($"typed in Notepad while the app's thread was held: Notepad has '{notepad}'; the document {(after == before ? "unchanged" : "now '" + after.Replace("\n", "\\n") + "'")}");
            Check(inFront, "Notepad in front while the app's thread is held");
            Check(typedWhileHeld, "the keys were typed while the window's thread was held");
            Check(after == before && pageAfter == pageBefore, $"no key typed in Notepad is run in the app's document ('{after.Replace("\n", "\\n")}' against '{before.Replace("\n", "\\n")}'; the page {(pageAfter == pageBefore ? "unchanged" : "'" + pageAfter.Replace("\n", "\\n") + "'")})");
            Check(notepad == "z", $"Notepad gets every key, in order: abc, Ctrl+Z, Ctrl+A, z leave 'z' ('{notepad}'; 'abcz' is Ctrl+Z and Ctrl+A kept from it)");
        }
        finally
        {
            try { other?.Kill(); other?.WaitForExit(3000); } catch { }
            try { await Activate(window); } catch { }
            try { await c.Call("document.close", new { documentId = id, discard = true }); } catch { }
        }
    }

    /// <summary>The text of another program's window (Notepad's, old or new): its edit field's value or its document's text.</summary>
    private static string? WindowText(IntPtr window)
    {
        var root = AutomationElement.FromHandle(window);
        foreach (var type in new[] { ControlType.Document, ControlType.Edit })
        {
            var e = root.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, type));
            if (e == null) continue;
            if (e.TryGetCurrentPattern(TextPattern.Pattern, out var t)) return ((TextPattern)t).DocumentRange.GetText(-1).TrimEnd('\r', '\n');
            if (e.TryGetCurrentPattern(ValuePattern.Pattern, out var v)) return ((ValuePattern)v).Current.Value.TrimEnd('\r', '\n');
        }
        return null;
    }

    private static async Task<int> RowCount(Client c, string windowId) => (int?)(await FolderState(c, windowId))["rowCount"] ?? -1;

    /// <summary>
    /// HU03 (P8, P20): 1500 files made in the folder the tree shows, then deleted: the rows follow, the window's thread is
    /// not held, and no file is looked for on disk on it (each event looked twice there before).
    /// </summary>
    private static async Task HU03(List<string> notes)
    {
        using var c = await Session("e2e HU03");
        var root = Path.Combine(fixtures, "hu03");
        if (Directory.Exists(root)) Directory.Delete(root, true);
        Directory.CreateDirectory(root);
        File.WriteAllText(Path.Combine(root, "first.md"), "# first\n");
        var id = await Open(c, Fixture("hu03.md", "# HU03\n"));
        var windowId = await WindowIdOf(c, id);
        var window = await WindowOf(windowId, c);
        try
        {
            Check((bool)(await c.Call("test.folder.open", new { windowId, path = root }))["opened"]!, "the fixture folder opens as the root");
            await c.Call("window.setView", new { windowId, sidePane = new { open = true, page = "files" } });
            Check(await Eventually(async () => await RowCount(c, windowId) == 1, 5000), "the tree shows the folder's one file");
            var failures = new List<string>();
            foreach (var (what, act, rows) in new (string, Action, int)[]
            {
                ("1500 made", () => { for (var i = 0; i < 1500; i++) File.WriteAllText(Path.Combine(root, $"n{i:0000}.md"), "x"); }, 1501),
                ("1500 deleted", () => { for (var i = 0; i < 1500; i++) File.Delete(Path.Combine(root, $"n{i:0000}.md")); }, 1),
            })
            {
                var before = await WorkCounts(c);
                var clock = Stopwatch.StartNew();
                using (var ping = new UiPing(window))
                {
                    act();
                    var made = clock.ElapsedMilliseconds;
                    var shown = await Eventually(async () => await RowCount(c, windowId) == rows, 60000, 100);
                    var at = clock.ElapsedMilliseconds;
                    await Task.Delay(500);
                    var after = await WorkCounts(c);
                    var checks = Delta(before, after, "explorer.uiDiskCheck");
                    var status = Delta(before, after, "ui.existsCheck");
                    notes.Add($"{what}: on disk in {made} ms, rows right at {at} ms ({await RowCount(c, windowId)}); files looked for on the window's thread: {checks}, folder looked for: {status}; the thread: {ping}");
                    if (!shown) failures.Add($"{what}: the rows never came to {rows}");
                    if (checks + status > 0) failures.Add($"{what}: {checks + status} looks at the disk on the window's thread");
                }
            }
            Check(failures.Count == 0, "the tree follows a storm of files without looking at the disk on the window's thread: " + string.Join("; ", failures));
        }
        finally
        {
            try { await c.Call("document.close", new { documentId = id }); } catch { }
        }
    }

    /// <summary>
    /// HU04 (P19): Files and Outline in the side pane switched three times: the tree is not made again (the folder is not
    /// listed again), and a file made while the outline was shown is in it when the files come back.
    /// </summary>
    private static async Task HU04(List<string> notes)
    {
        using var c = await Session("e2e HU04");
        var root = Path.Combine(fixtures, "hu04");
        if (Directory.Exists(root)) Directory.Delete(root, true);
        Directory.CreateDirectory(root);
        for (var i = 0; i < 300; i++) File.WriteAllText(Path.Combine(root, $"f{i:000}.md"), "x");
        var id = await Open(c, Fixture("hu04.md", "# HU04\n\n## A heading\n"));
        var windowId = await WindowIdOf(c, id);
        var stacked = (bool)(await c.Call("test.settings.get", new { windowId, name = "SidePaneStacked" }))["value"]!;
        try
        {
            await c.Call("test.settings.set", new { windowId, name = "SidePaneStacked", value = false });
            Check((bool)(await c.Call("test.folder.open", new { windowId, path = root }))["opened"]!, "the fixture folder opens as the root");
            await c.Call("window.setView", new { windowId, sidePane = new { open = true, page = "files" } });
            Check(await Eventually(async () => await RowCount(c, windowId) == 300, 8000), "the tree shows the 300 files");
            await Task.Delay(1000);
            var before = await WorkCounts(c);
            var times = new List<long>();
            for (var round = 0; round < 3; round++)
            {
                await c.Call("window.setView", new { windowId, sidePane = new { open = true, page = "outline" } });
                await Task.Delay(700);
                if (round == 2) File.WriteAllText(Path.Combine(root, "made-meanwhile.md"), "x");
                await Task.Delay(300);
                var clock = Stopwatch.StartNew();
                await c.Call("window.setView", new { windowId, sidePane = new { open = true, page = "files" } });
                var want = round == 2 ? 301 : 300;
                Check(await Eventually(async () => await RowCount(c, windowId) == want, 8000, 50), $"round {round}: the files back with {want} rows");
                times.Add(clock.ElapsedMilliseconds);
            }
            var listed = Delta(before, await WorkCounts(c), "explorer.listing");
            notes.Add($"back to the files: rows there in {string.Join(", ", times)} ms; the folder listed {listed} times over the three switches");
            Check(listed == 0, $"switching to the outline and back does not make the tree again (the folder listed {listed} times)");
        }
        finally
        {
            try { await c.Call("test.settings.set", new { windowId, name = "SidePaneStacked", value = stacked }); } catch { }
            try { await c.Call("document.close", new { documentId = id }); } catch { }
        }
    }

    /// <summary>HU05 (P24): the status bar laid out at most once for each report of the page while one types (it was laid out for each property that changed).</summary>
    private static async Task HU05(List<string> notes)
    {
        using var c = await Session("e2e HU05");
        var id = await Open(c, Fixture("hu05.md", "# HU05\n\nThe caret is here.\n"));
        var windowId = await WindowIdOf(c, id);
        var window = await WindowOf(windowId, c);
        try
        {
            await c.Call("window.setView", new { windowId, mode = "visual", statusBar = true });
            await WaitUntilDrawn(c, windowId, id, "The caret is here.");
            await ClickEditorText(c, windowId, window, "The caret is here.");
            await Task.Delay(300);
            Chord("End");
            await Task.Delay(500);
            var before = await WorkCounts(c);
            for (var i = 0; i < 40; i++) { TypeText("a"); await Task.Delay(60); }
            await Eventually(async () => ((string)(await Get(c, id))["text"]!).Contains(new string('a', 40)), 5000);
            await Task.Delay(800);
            var layouts = Delta(before, await WorkCounts(c), "statusBar.layout");
            notes.Add($"40 letters typed: the status bar laid out {layouts} times");
            // Before one layout was queued at a time, 40 letters laid it out 48 times on a test PC; 24 after.
            Check(layouts <= 36, $"the status bar is laid out less than once a key ({layouts} for 40)");
        }
        finally
        {
            try { await c.Call("document.save", new { documentId = id }); await c.Call("document.close", new { documentId = id }); } catch { }
        }
    }

    /// <summary>
    /// HU06 (P24): the theme files read once, not again for each look-up: a custom theme chosen and a second window opened
    /// and closed read none; a theme file added is listed at once (read then).
    /// </summary>
    private static async Task HU06(List<string> notes)
    {
        using var c = await Session("e2e HU06");
        var id = await Open(c, Fixture("hu06.md", "# HU06\n"));
        var windowId = await WindowIdOf(c, id);
        var theme = (string)(await c.Call("test.settings.get", new { windowId, name = "CustomTheme" }))["value"]!;
        var folder = (string)(await c.Call("test.theme.menu", new { windowId }))["folder"]!;
        var added = Path.Combine(folder, "hu06-added.css");
        string? other = null;
        try
        {
            await c.Call("test.settings.set", new { windowId, name = "CustomTheme", value = "nord" });
            await Task.Delay(1500);
            var before = await WorkCounts(c);
            await c.Call("test.settings.set", new { windowId, name = "CustomTheme", value = "sepia" });
            await Task.Delay(1000);
            other = (string)(await c.Call("test.window.open"))["windowId"]!;
            await Task.Delay(4000);
            PostMessage(await WindowOf(other, c), 0x0010, IntPtr.Zero, IntPtr.Zero); // WM_CLOSE
            other = null;
            await Task.Delay(2000);
            var reads = Delta(before, await WorkCounts(c), "themes.fileRead");
            notes.Add($"a theme chosen, a window opened and closed: {reads} theme files read");
            Directory.CreateDirectory(folder);
            File.WriteAllText(added, "/*\nname: HU06 added\nbase: light\naccent: #123456\n*/\n");
            // The menu is built again by its "Reload themes" (it does not watch the folder): the file added is read then.
            await c.Call("test.theme.menu", new { windowId, reload = true });
            var listed = await Eventually(async () => ((JArray)(await c.Call("test.theme.menu", new { windowId }))["entries"]!).Any(e => e.ToString().Contains("HU06 added")), 5000);
            Check(listed, "a theme file added is in the View menu's themes after Reload themes");
            Check(reads <= 2, $"choosing a theme and opening a window do not read every theme file again ({reads} read)");
        }
        finally
        {
            if (other != null) try { PostMessage(await WindowOf(other, c), 0x0010, IntPtr.Zero, IntPtr.Zero); } catch { }
            try { File.Delete(added); } catch { }
            try { await c.Call("test.settings.set", new { windowId, name = "CustomTheme", value = theme }); } catch { }
            try { await c.Call("document.close", new { documentId = id }); } catch { }
        }
    }

    /// <summary>
    /// HU07 (P24): six pictures from a web server that never answers, then a picture on disk: the one on disk is drawn at
    /// once (the reads of both kinds took turns in the same four places, and the local one waited 30 s, then failed).
    /// </summary>
    private static async Task HU07(List<string> notes)
    {
        using var c = await Session("e2e HU07");
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        var held = new List<TcpClient>();
        using var stop = new CancellationTokenSource();
        _ = Task.Run(async () =>
        {
            try { while (!stop.IsCancellationRequested) { var client = await listener.AcceptTcpClientAsync(stop.Token); lock (held) held.Add(client); } }
            catch (Exception) { }
        });
        var picture = Path.Combine(fixtures, "hu07-local.png");
        File.WriteAllBytes(picture, Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8DwHwAFBQIAX8jx0gAAAABJRU5ErkJggg=="));
        var text = "# HU07\n\n" + string.Concat(Enumerable.Range(0, 6).Select(i => $"![web {i}](http://127.0.0.1:{port}/p{i}.png)\n\n")) + "![local](hu07-local.png)\n";
        var id = await Open(c, Fixture("hu07.md", text));
        var windowId = await WindowIdOf(c, id);
        try
        {
            var clock = Stopwatch.StartNew();
            async Task<bool> LocalDrawn()
            {
                try
                {
                    return (bool?)(await c.Call("test.editor.eval", new { windowId, script = "(() => { const i = [...document.querySelectorAll('#ag-editor-id img')].find(x => (x.getAttribute('src') || '').includes('hu07-local')); return !!i && i.complete && i.naturalWidth > 0 })()" }))["result"] == true;
                }
                catch (Typedown.Automation.JsonRpcRemoteException) { return false; }
            }
            var drawn = await Eventually(LocalDrawn, 40000, 200);
            int connections;
            lock (held) connections = held.Count;
            notes.Add($"the picture on disk drawn: {drawn} at {clock.ElapsedMilliseconds} ms; the web server held {connections} connections");
            Check(drawn && clock.ElapsedMilliseconds < 8000, $"a picture on disk is drawn within 8 s while six web pictures wait for an answer ({(drawn ? clock.ElapsedMilliseconds + " ms" : "not within 40 s")})");
        }
        finally
        {
            stop.Cancel();
            listener.Stop();
            lock (held) foreach (var h in held) h.Dispose();
            try { await c.Call("document.close", new { documentId = id }); } catch { }
        }
    }

    /// <summary>
    /// HU08 (P20, P24): Quick Open with a favourite on a computer that does not answer (\\10.255.255.1): the box comes at
    /// once and the window's thread is not held; then 20,000 files in the folder, a name typed fast: the thread is not held
    /// either. And the side pane's folder search typed into: no folder looked for on the window's thread.
    /// </summary>
    private static async Task HU08(List<string> notes)
    {
        using var c = await Session("e2e HU08");
        var root = Path.Combine(fixtures, "hu08");
        if (!Directory.Exists(root) || Directory.GetFiles(root, "*.md", SearchOption.AllDirectories).Length != 20000)
        {
            if (Directory.Exists(root)) Directory.Delete(root, true);
            for (var d = 0; d < 40; d++)
            {
                var dir = Directory.CreateDirectory(Path.Combine(root, $"d{d:00}")).FullName;
                for (var i = 0; i < 500; i++) File.WriteAllText(Path.Combine(dir, $"note-{d:00}-{i:000}.md"), "x");
            }
        }
        const string gone = @"\\10.255.255.1\share\hu08-gone.md";
        var id = await Open(c, Path.Combine(root, "d00", "note-00-000.md"));
        var windowId = await WindowIdOf(c, id);
        var window = await WindowOf(windowId, c);
        var failures = new List<string>();
        async Task CtrlP()
        {
            await Activate(window);
            await c.Call("test.editor.focus", new { windowId });
            await Task.Delay(200);
            Chord("Ctrl+P");
        }
        async Task Escape()
        {
            Chord("Esc");
            await Eventually(() => Task.FromResult(FindAnywhereInHost(window, "QuickOpenBox") == null), 3000, 100);
        }
        try
        {
            Check((bool)(await c.Call("test.folder.open", new { windowId, path = root }))["opened"]!, "the fixture folder opens as the root");
            await c.Call("test.favorites.add", new { paths = new[] { gone } }).WaitAsync(TimeSpan.FromSeconds(90));
            await Task.Delay(500);
            using (var ping = new UiPing(window))
            {
                var clock = Stopwatch.StartNew();
                await CtrlP();
                var box = await Eventually(() => Task.FromResult(FindAnywhereInHost(window, "QuickOpenBox") != null), 60000, 100);
                var at = clock.ElapsedMilliseconds;
                await Task.Delay(2000);
                notes.Add($"Ctrl+P with a favourite on a computer that does not answer: the box at {at} ms; the thread: {ping}");
                if (!box || at > 3000) failures.Add($"the box came at {at} ms");
                if (ping.MaxMs >= 1000) failures.Add($"the window's thread held {ping.MaxMs} ms opening Quick Open");
            }
            await Escape();
            await c.Call("test.favorites.clear").WaitAsync(TimeSpan.FromSeconds(30));
            await CtrlP();
            Check(await Eventually(() => Task.FromResult(FindAnywhereInHost(window, "QuickOpenBox") != null), 5000, 100), "Quick Open opens");
            await Task.Delay(4000);
            using (var ping = new UiPing(window))
            {
                foreach (var ch in "note-39-499") { TypeText(ch.ToString()); await Task.Delay(40); }
                var found = await Eventually(() => Task.FromResult(FindAnywhereInHost(window, "QuickOpenList") is { } list &&
                    list.FindAll(TreeScope.Children, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.ListItem)).Cast<AutomationElement>().FirstOrDefault()?.Current.Name == "note-39-499.md"), 8000, 100);
                await Task.Delay(500);
                notes.Add($"\"note-39-499\" typed fast among 20,000 files: found first {found}; the thread: {ping}");
                if (!found) failures.Add("the file typed is not first");
                if (ping.MaxMs >= 150) failures.Add($"the window's thread held {ping.MaxMs} ms while a name was typed");
            }
            await Escape();
            // The side pane's search typed into: no folder looked for on the window's thread.
            await c.Call("window.setView", new { windowId, sidePane = new { open = true, page = "files" } });
            await OpenFolderSearch(window);
            var before = await WorkCounts(c);
            foreach (var ch in "note-39") { TypeText(ch.ToString()); await Task.Delay(60); }
            await Task.Delay(3000);
            var looks = Delta(before, await WorkCounts(c), "ui.existsCheck");
            notes.Add($"the folder search typed into: {looks} looks at the disk on the window's thread");
            if (looks > 0) failures.Add($"the folder search looked at the disk {looks} times on the window's thread");
            Check(failures.Count == 0, string.Join("; ", failures));
        }
        finally
        {
            try { await c.Call("test.favorites.clear").WaitAsync(TimeSpan.FromSeconds(30)); } catch { }
            try { Chord("Esc"); } catch { }
            try { await c.Call("document.close", new { documentId = id }); } catch { }
        }
    }

    /// <summary>
    /// The side pane's folder search, its box focused and emptied: the pane may still be open from a case before (its
    /// button is hidden then).
    /// </summary>
    private static async Task OpenFolderSearch(IntPtr window)
    {
        if (FindIn(window, "SearchTextBox") == null) await Click(window, await WaitFor(window, "SearchButton"));
        var box = await WaitFor(window, "SearchTextBox");
        await Eventually(async () => { await Task.CompletedTask; var r = box.Current.BoundingRectangle; return !r.IsEmpty && r.Width > 0; }, 5000);
        await Click(window, box);
        await Task.Delay(300);
        Keys(("ctrl", (ushort)0x41));
        Keys((ushort)0x2E); // Delete
        await Task.Delay(800);
    }

    /// <summary>HU09 (P14): three windows opened and closed: no watching thread more for each (one for the windows' shared thread).</summary>
    private static async Task HU09(List<string> notes)
    {
        using var c = await Session("e2e HU09");
        var id = await Open(c, Fixture("hu09.md", "# HU09\n"));
        var before = await WorkCounts(c);
        for (var i = 0; i < 3; i++)
        {
            var other = (string)(await c.Call("test.window.open"))["windowId"]!;
            await Task.Delay(2500);
            PostMessage(await WindowOf(other, c), 0x0010, IntPtr.Zero, IntPtr.Zero); // WM_CLOSE
            await Task.Delay(1500);
        }
        var threads = Delta(before, await WorkCounts(c), "uiWatchdog.threads");
        notes.Add($"three windows opened and closed: {threads} watchdog threads started");
        try { await c.Call("document.close", new { documentId = id }); } catch { }
        Check(threads == 0, $"a window opened starts no watchdog thread of its own ({threads} for three)");
    }

    /// <summary>
    /// HU10 (P10): the side pane's folder search with an online-only file (offline: its content is not on this PC) and a
    /// junction to the folder above: the file is not read (reading it would fetch it from the cloud), the folder is not
    /// walked again and again through the junction, and the other files are found.
    /// </summary>
    private static async Task HU10(List<string> notes)
    {
        using var c = await Session("e2e HU10");
        var root = Path.Combine(fixtures, "hu10");
        if (Directory.Exists(root))
        {
            foreach (var j in Directory.GetDirectories(root, "*", SearchOption.TopDirectoryOnly)) try { if (new DirectoryInfo(j).Attributes.HasFlag(FileAttributes.ReparsePoint)) Directory.Delete(j); } catch { }
            try { Directory.Delete(root, true); } catch { }
        }
        Directory.CreateDirectory(Path.Combine(root, "sub"));
        File.WriteAllText(Path.Combine(root, "here.md"), "kumquat here\n");
        File.WriteAllText(Path.Combine(root, "sub", "deeper.md"), "kumquat deeper\n");
        var cloud = Path.Combine(root, "cloud.md");
        File.WriteAllText(cloud, "kumquat in the cloud\n");
        File.SetAttributes(cloud, FileAttributes.Offline);
        using (var mk = Process.Start(new ProcessStartInfo("cmd.exe", $"/c mklink /J \"{Path.Combine(root, "sub", "up")}\" \"{root}\"") { UseShellExecute = false, CreateNoWindow = true })) mk!.WaitForExit(10000);
        var id = await Open(c, Path.Combine(root, "here.md"));
        var windowId = await WindowIdOf(c, id);
        var window = await WindowOf(windowId, c);
        try
        {
            Check((bool)(await c.Call("test.folder.open", new { windowId, path = root }))["opened"]!, "the fixture folder opens as the root");
            await c.Call("window.setView", new { windowId, sidePane = new { open = true, page = "files" } });
            await OpenFolderSearch(window);
            var lastRead = File.GetLastAccessTimeUtc(cloud);
            TypeText("kumquat");
            List<string> contents = new();
            await Eventually(() =>
            {
                contents = FindAllIn(window, "SearchContent:").Select(e => e.Current.AutomationId).ToList();
                return Task.FromResult(contents.Count >= 2);
            }, 15000, 250);
            await Task.Delay(2000);
            contents = FindAllIn(window, "SearchContent:").Select(e => e.Current.AutomationId).ToList();
            notes.Add("content hits: " + string.Join(", ", contents));
            Check(contents.Any(x => x.EndsWith("here.md")) && contents.Any(x => x.EndsWith("sub/deeper.md")), "the files on this PC are found");
            Check(!contents.Any(x => x.Contains("cloud.md")), "the online-only file is not read");
            Check(!contents.Any(x => x.Contains("/up/")), "nothing is found again through the junction to the folder above");
        }
        finally
        {
            try { File.SetAttributes(cloud, FileAttributes.Normal); } catch { }
            try { Directory.Delete(Path.Combine(root, "sub", "up")); } catch { }
            try { Chord("Esc"); } catch { }
            try { await c.Call("document.close", new { documentId = id }); } catch { }
        }
    }

    /// <summary>The elements of the host's window whose automation ids start so.</summary>
    private static List<AutomationElement> FindAllIn(IntPtr window, string idPrefix)
    {
        try
        {
            return AutomationElement.FromHandle(window).FindAll(TreeScope.Descendants, Condition.TrueCondition).Cast<AutomationElement>()
                .Where(e => { try { return e.Current.AutomationId.StartsWith(idPrefix, StringComparison.Ordinal); } catch { return false; } }).ToList();
        }
        catch (Exception) { return new List<AutomationElement>(); }
    }
}
