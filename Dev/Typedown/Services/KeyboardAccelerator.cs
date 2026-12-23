using System;
using System.Collections.Generic;
using System.Linq;
using System.Reactive.Disposables;
using System.Reactive.Linq;
using System.Runtime.InteropServices;
using Typedown.Core.Interfaces;
using Typedown.Core.Models;
using Typedown.Core.Utilities;
using Windows.System;
using Microsoft.UI.Xaml;

namespace Typedown.Services
{
    public class KeyboardAccelerator : DependencyObject, IDisposable, IKeyboardAccelerator
    {
        public static DependencyProperty IsEnableProperty { get; } = DependencyProperty.Register(nameof(IsEnable), typeof(bool), typeof(KeyboardAccelerator), new(false, OnPropertyChanged));
        public bool IsEnable { get => (bool)GetValue(IsEnableProperty); set => SetValue(IsEnableProperty, value); }

        // The keyboard hook lives on a thread of its own, which does nothing else: on the window's thread, Windows waited
        // for it at every key typed anywhere on the PC while that thread was busy (a large paste, a layout, a dialog being
        // built), and took the hook away when it did not answer within its timeout (LowLevelHooksTimeout), after which no
        // shortcut worked until the window was activated again (the audit of 2026-12-23, P7). A key nothing is registered
        // for passes at once, on that thread; one that something is registered for is asked of the window's thread, which
        // runs the handlers as before, and answered within AnswerWithin whatever that thread is doing.
        private HookThread hook;

        private Microsoft.UI.Dispatching.DispatcherQueue ui;

        // Kept and called on the window's thread only.
        private readonly Dictionary<ShortcutKey, HashSet<EventHandler<KeyEventArgs>>> registeredDictionary = new();

        private readonly HashSet<EventHandler<KeyEventArgs>> globalRegistered = new();

        // What the hook's thread reads to know whether to ask: the keys with a handler, and whether any handler wants all.
        private readonly System.Collections.Concurrent.ConcurrentDictionary<ShortcutKey, int> registeredCounts = new();
        private volatile int globalCount;

        /// <summary>How long a key waits for the window's thread to say whether it is a shortcut.</summary>
        internal static readonly TimeSpan AnswerWithin = TimeSpan.FromMilliseconds(200);

        private static void OnPropertyChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            var target = d as KeyboardAccelerator;
            if (e.Property == IsEnableProperty)
            {
                if ((bool)e.NewValue) target.Start();
                else target.Stop();
            }
        }

        private void Start()
        {
            ui ??= DispatcherQueue;
            hook ??= new HookThread(this);
        }

        private void Stop()
        {
            // Keys let go while unhooked are never seen going up: a new hook (its own count) takes none for held.
            hook?.Stop();
            hook = null;
        }

        /// <summary>The hook's thread: its own message loop, the hook set and taken away on it.</summary>
        private sealed class HookThread
        {
            private readonly KeyboardAccelerator owner;
            private readonly PInvoke.HookProc proc;
            private readonly System.Threading.ManualResetEventSlim started = new();
            private nint hHook;
            private uint threadId;
            private volatile bool stopping;

            // The keys pressed and not let go yet, by the hook's own count (key down, key up).
            private readonly HashSet<uint> keysDown = new();

            public HookThread(KeyboardAccelerator owner)
            {
                this.owner = owner;
                proc = Proc;
                var thread = new System.Threading.Thread(Run) { IsBackground = true, Name = "keyboard hook", Priority = System.Threading.ThreadPriority.AboveNormal };
                thread.Start();
                started.Wait(2000);
            }

            private void Run()
            {
                threadId = PInvoke.GetCurrentThreadId();
                // The thread's message queue made before anyone posts to it (the quit below).
                PInvoke.PeekMessage(out _, IntPtr.Zero, 0, 0, 0);
                hHook = PInvoke.SetWindowsHookEx(PInvoke.HookType.WH_KEYBOARD_LL, proc, PInvoke.LoadLibrary("User32"), 0);
                if (hHook == 0) Core.Utilities.Log.Debug("keys: the keyboard hook was not set");
                started.Set();
                // The hook is called from inside GetMessage; WM_QUIT (Stop) ends the loop.
                while (!stopping && PInvoke.GetMessage(out _, IntPtr.Zero, 0, 0)) { }
                if (hHook != 0) PInvoke.UnhookWindowsHookEx(hHook);
                hHook = 0;
            }

            public void Stop()
            {
                stopping = true;
                if (threadId != 0) PInvoke.PostThreadMessage(threadId, 0x0012 /* WM_QUIT */, IntPtr.Zero, IntPtr.Zero);
            }

            private nint Proc(int code, nint wParam, nint lParam)
            {
                if (code >= 0)
                {
                    var msg = (PInvoke.WindowMessage)wParam;
                    var mine = ((PInvoke.KBDLLHOOKSTRUCT)Marshal.PtrToStructure(lParam, typeof(PInvoke.KBDLLHOOKSTRUCT))).dwExtraInfo == (nuint)Core.Utilities.KeyResend.Mark;
                    // A key this app sent again (KeyResend): on, untouched and uncounted.
                    if (mine) return PInvoke.CallNextHookEx(hHook, code, wParam, lParam);
                    if (msg == PInvoke.WindowMessage.WM_KEYDOWN || msg == PInvoke.WindowMessage.WM_SYSKEYDOWN)
                    {
                        var args = (PInvoke.KBDLLHOOKSTRUCT)Marshal.PtrToStructure(lParam, typeof(PInvoke.KBDLLHOOKSTRUCT));
                        // A key already down is the system repeating it while it is held: said so, for the shortcuts that
                        // must run once per press (the settings' toggle, which held went in and out until the app fell over).
                        // Its own count is checked with the system's: a key up can pass unseen (the hook taken away a moment)
                        // and the key then stayed "down" here and the next press was taken for a repeat - Ctrl+, did not
                        // close the settings (2026-10-28, NT01). The system's state does not have this key down yet when the
                        // hook sees it: down there, it was down before, held; up there, its key up was missed and this is a
                        // new press.
                        var repeat = !keysDown.Add(args.vkCode) && (PInvoke.GetAsyncKeyState((int)args.vkCode) & 0x8000) != 0;
                        if (owner.OnKeyBoardEvent(args, repeat)) return 1;
                    }
                    else if (msg == PInvoke.WindowMessage.WM_KEYUP || msg == PInvoke.WindowMessage.WM_SYSKEYUP)
                    {
                        var args = (PInvoke.KBDLLHOOKSTRUCT)Marshal.PtrToStructure(lParam, typeof(PInvoke.KBDLLHOOKSTRUCT));
                        keysDown.Remove(args.vkCode);
                    }
                }
                return PInvoke.CallNextHookEx(hHook, code, wParam, lParam);
            }
        }

        /// <summary>A key asked of the window's thread: its handlers run there, the hook's thread waits for the answer.</summary>
        private sealed class Ask
        {
            public const int Waiting = 0, Running = 1, Late = 2, Dropped = 3;
            public int State;
            public readonly KeyEventArgs Args;
            public readonly PInvoke.KBDLLHOOKSTRUCT Raw;
            public readonly System.Threading.ManualResetEventSlim Done = new();
            public Ask(KeyEventArgs args, PInvoke.KBDLLHOOKSTRUCT raw) { Args = args; Raw = raw; }
        }

        // On the hook's thread.
        private bool OnKeyBoardEvent(PInvoke.KBDLLHOOKSTRUCT args, bool repeat)
        {
            var key = (VirtualKey)args.vkCode;
            // A key event of no key (the system sends one as a drag begins) is no shortcut: it matched one stored as no
            // key at all, and an outline drag opened File > Open Folder's picker (the user's 32, 2026-11-21).
            if (key == VirtualKey.None) return false;
            var modifiers = GetVirtualKeyModifiers();
            var registered = registeredCounts.TryGetValue(new(modifiers, key), out var count) && count > 0;
            // Nothing asks for this key (most typing): on at once, the window's thread not asked.
            if (!registered && globalCount == 0) return false;
            var ask = new Ask(new KeyEventArgs(key, modifiers) { IsRepeat = repeat }, args);
            if (ui == null || !ui.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.High, () => Answer(ask))) return false;
            if (ask.Done.Wait(AnswerWithin)) return ask.Args.Handled;
            // The window's thread did not answer in time. A key registered as a shortcut is kept from the page and its
            // handlers run when the thread is free (a shortcut pressed during a long paste still works, and never reaches
            // the page as well), and sent again if nothing takes it then (Answer, SendAgain): no key is lost. A key only
            // the handlers for every key look at goes on, and they do not see it.
            var to = registered ? Ask.Late : Ask.Dropped;
            var was = System.Threading.Interlocked.CompareExchange(ref ask.State, to, Ask.Waiting);
            if (was == Ask.Waiting)
            {
                Core.Utilities.Log.Debug($"keys: {modifiers}+{key}: the window's thread did not answer within {AnswerWithin.TotalMilliseconds} ms; {(registered ? "kept from the page, its shortcut run when the thread is free" : "let through")}");
                return registered;
            }
            // Its handlers are running now: their answer waited for a moment more, as far as the hook can wait.
            if (ask.Done.Wait(AnswerWithin)) return ask.Args.Handled;
            return registered;
        }

        // On the window's thread.
        private void Answer(Ask ask)
        {
            var was = System.Threading.Interlocked.CompareExchange(ref ask.State, Ask.Running, Ask.Waiting);
            if (was == Ask.Dropped) return;
            var eventArgs = ask.Args;
            try
            {
                foreach (var action in globalRegistered.ToArray())
                    action(this, eventArgs);
                if (registeredDictionary.TryGetValue(new(eventArgs.Modifiers, eventArgs.Key), out var actions))
                    foreach (var action in actions.ToArray())
                        action(this, eventArgs);
            }
            finally { ask.Done.Set(); }
            // A key taken as a shortcut never reaches the page: said in the log, so one taken by mistake can be found.
            if (eventArgs.Handled) Core.Utilities.Log.Debug($"keys: {eventArgs.Modifiers}+{eventArgs.Key} taken as a shortcut ({ask.Raw.flags}){(was == Ask.Late ? ", late" : "")}");
            else if (was == Ask.Late)
            {
                // Kept from the page while the thread was busy and then taken by nothing (Ctrl+C with the focus outside
                // the editor): sent again, as it was pressed, so it is not lost.
                var sent = SendAgain(ask.Raw, eventArgs.Modifiers);
                Core.Utilities.Log.Debug($"keys: {eventArgs.Modifiers}+{eventArgs.Key} kept from the page while the window's thread was busy and taken by nothing: sent again ({sent} events)");
            }
        }

        /// <summary>
        /// The key sent again with the modifiers it was pressed with (KeyResend.Plan: those let go since pressed around it,
        /// those pressed since let go around it, each as it was after), marked so the hook lets it through.
        /// </summary>
        private static uint SendAgain(PInvoke.KBDLLHOOKSTRUCT raw, VirtualKeyModifiers modifiers)
        {
            var now = VirtualKeyModifiers.None;
            if (PInvoke.GetIsKeyDownNow(VirtualKey.Control)) now |= VirtualKeyModifiers.Control;
            if (PInvoke.GetIsKeyDownNow(VirtualKey.Menu)) now |= VirtualKeyModifiers.Menu;
            if (PInvoke.GetIsKeyDownNow(VirtualKey.Shift)) now |= VirtualKeyModifiers.Shift;
            if (PInvoke.GetIsKeyDownNow(VirtualKey.LeftWindows) || PInvoke.GetIsKeyDownNow(VirtualKey.RightWindows)) now |= VirtualKeyModifiers.Windows;
            var plan = Core.Utilities.KeyResend.Plan((int)modifiers, (int)now, (ushort)raw.vkCode);
            var inputs = new INPUT[plan.Count];
            for (var i = 0; i < plan.Count; i++)
            {
                var (vk, up) = plan[i];
                var isKey = vk == raw.vkCode;
                uint flags = up ? KEYEVENTF_KEYUP : 0;
                // The key's own scan code and extended flag (Delete, the arrows, the right Ctrl); the modifiers by key alone.
                if (isKey && (((uint)raw.flags) & 0x01) != 0) flags |= KEYEVENTF_EXTENDEDKEY;
                if (vk == 0x5B) flags |= KEYEVENTF_EXTENDEDKEY;
                inputs[i] = new INPUT { type = INPUT_KEYBOARD, u = new InputUnion { ki = new KEYBDINPUT { wVk = vk, wScan = isKey ? (ushort)raw.scanCode : (ushort)0, dwFlags = flags, dwExtraInfo = (nuint)Core.Utilities.KeyResend.Mark } } };
            }
            return SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<INPUT>());
        }

        private const uint INPUT_KEYBOARD = 1, KEYEVENTF_EXTENDEDKEY = 0x1, KEYEVENTF_KEYUP = 0x2;

        [StructLayout(LayoutKind.Sequential)]
        private struct KEYBDINPUT { public ushort wVk; public ushort wScan; public uint dwFlags; public uint time; public nuint dwExtraInfo; }

        [StructLayout(LayoutKind.Sequential)]
        private struct MOUSEINPUT { public int dx; public int dy; public uint mouseData; public uint dwFlags; public uint time; public nuint dwExtraInfo; }

        [StructLayout(LayoutKind.Explicit)]
        private struct InputUnion { [FieldOffset(0)] public MOUSEINPUT mi; [FieldOffset(0)] public KEYBDINPUT ki; }

        [StructLayout(LayoutKind.Sequential)]
        private struct INPUT { public uint type; public InputUnion u; }

        [DllImport("user32.dll", SetLastError = true)]
        private static extern uint SendInput(uint count, INPUT[] inputs, int size);

        // The modifiers as the system has them when this key arrives (GetIsKeyDownNow). Read as this thread had them
        // (GetKeyState), Ctrl was not down yet whenever the web view's thread had not read its press before Z came: Ctrl
        // and Z close together (a fast chord, a busy page, a tool sending the whole chord at once) were taken for a plain Z,
        // which went on to the page - the browser's own undo, apart from the host's history (and so Ctrl+B, Ctrl+1...).
        // The system's state is also right after a key let go elsewhere (another window, the lock screen).
        private VirtualKeyModifiers GetVirtualKeyModifiers()
        {
            var modifiers = VirtualKeyModifiers.None;
            if (PInvoke.GetIsKeyDownNow(VirtualKey.Menu))
                modifiers |= VirtualKeyModifiers.Menu;
            if (PInvoke.GetIsKeyDownNow(VirtualKey.Control))
                modifiers |= VirtualKeyModifiers.Control;
            if (PInvoke.GetIsKeyDownNow(VirtualKey.Shift))
                modifiers |= VirtualKeyModifiers.Shift;
            if (PInvoke.GetIsKeyDownNow(VirtualKey.LeftWindows) || PInvoke.GetIsKeyDownNow(VirtualKey.RightWindows))
                modifiers |= VirtualKeyModifiers.Windows;
            return modifiers;
        }

        public IDisposable Register(ShortcutKey key, EventHandler<KeyEventArgs> handler)
        {
            // A shortcut stored as no key (Modifiers 0, Key 0 - one cleared in the settings, as the user's on hp) is none.
            if (key == null || key.Key == VirtualKey.None || handler == null)
                return Disposable.Empty;
            if (!registeredDictionary.TryGetValue(key, out var handlers))
                registeredDictionary.Add(key, handlers = new());
            handlers.Add(handler);
            registeredCounts[key] = handlers.Count;
            return Disposable.Create(() =>
            {
                handlers.Remove(handler);
                registeredCounts[key] = handlers.Count;
            });
        }

        public IDisposable RegisterGlobal(EventHandler<KeyEventArgs> handler)
        {
            if (handler == null)
                return Disposable.Empty;
            globalRegistered.Add(handler);
            globalCount = globalRegistered.Count;
            return Disposable.Create(() =>
            {
                globalRegistered.Remove(handler);
                globalCount = globalRegistered.Count;
            });
        }

        public IObservable<KeyEventArgs> GetObservable()
        {
            return Observable.Create<KeyEventArgs>(o => RegisterGlobal((_, e) => o.OnNext(e)));
        }

        public string GetShortcutKeyText(ShortcutKey key)
        {
            return Common.GetShortcutKeyText(key);
        }

        public string GetVirtualKeyNameText(VirtualKey key)
        {
            return Common.GetVirtualKeyNameText(key);
        }

        public void Dispose()
        {
            Stop();
        }

        ~KeyboardAccelerator()
        {
            Dispose();
        }
    }
}
