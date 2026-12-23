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
        // runs the handlers as before, and answered within KeyAsk.HookBudget whatever that thread is doing: if it has not
        // come to the key within KeyAsk.AnswerWithin, the key goes on as if no shortcut were on it, and its handlers never
        // run for it (KeyAsk: none kept for later, so none run out of order, in another program or in the background).
        private HookThread hook;

        private Microsoft.UI.Dispatching.DispatcherQueue ui;

        // Kept and called on the window's thread only.
        private readonly Dictionary<ShortcutKey, HashSet<EventHandler<KeyEventArgs>>> registeredDictionary = new();

        private readonly HashSet<EventHandler<KeyEventArgs>> globalRegistered = new();

        // What the hook's thread reads to know whether to ask: the keys with a handler, and whether any handler wants all.
        private readonly System.Collections.Concurrent.ConcurrentDictionary<ShortcutKey, int> registeredCounts = new();
        private volatile int globalCount;

        /// <summary>Whether this app has the foreground: a key pressed in another program is not asked about.</summary>
        private static bool AppInFront() => PInvoke.ForegroundIsThisProcess();

        /// <summary>How often the hook is set again: one Windows took away (a hook that once did not answer in time) comes
        /// back without the window having to be activated again.</summary>
        private const uint SetAgainEveryMs = 30000;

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
                Set();
                if (hHook == 0) Core.Utilities.Log.Debug("keys: the keyboard hook was not set");
                started.Set();
                var timer = SetTimer(IntPtr.Zero, IntPtr.Zero, SetAgainEveryMs, IntPtr.Zero);
                // The hook is called from inside GetMessage; WM_QUIT (Stop) ends the loop. Windows takes a low-level hook
                // away without a word when it once does not answer in time (it is never held that long here, KeyAsk, but
                // this thread may not be run for a while on a PC under load): set again now and then, it comes back.
                while (!stopping && PInvoke.GetMessage(out var msg, IntPtr.Zero, 0, 0))
                    if (msg.message == 0x0113 /* WM_TIMER */ && !stopping) Set();
                if (timer != IntPtr.Zero) KillTimer(IntPtr.Zero, timer);
                if (hHook != 0) PInvoke.UnhookWindowsHookEx(hHook);
                hHook = 0;
            }

            // The old hook taken away before the new one is set: both in at once, each key would come here twice.
            private void Set()
            {
                if (hHook != 0) PInvoke.UnhookWindowsHookEx(hHook);
                hHook = PInvoke.SetWindowsHookEx(PInvoke.HookType.WH_KEYBOARD_LL, proc, PInvoke.LoadLibrary("User32"), 0);
            }

            [DllImport("user32.dll")] private static extern IntPtr SetTimer(IntPtr hWnd, IntPtr id, uint elapse, IntPtr timerProc);
            [DllImport("user32.dll")] private static extern bool KillTimer(IntPtr hWnd, IntPtr id);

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

        // On the hook's thread.
        private bool OnKeyBoardEvent(PInvoke.KBDLLHOOKSTRUCT args, bool repeat)
        {
            var key = (VirtualKey)args.vkCode;
            // A key event of no key (the system sends one as a drag begins) is no shortcut: it matched one stored as no
            // key at all, and an outline drag opened File > Open Folder's picker (the user's 32, 2026-11-21).
            if (key == VirtualKey.None) return false;
            var modifiers = GetVirtualKeyModifiers();
            var registered = registeredCounts.TryGetValue(new(modifiers, key), out var count) && count > 0;
            // Nothing asks for this key (most typing), or another program is in front (gone to while the window's thread
            // was too busy to take this hook away): on at once, the window's thread not asked.
            if (!KeyAsk.ShouldAsk(registered, globalCount > 0, AppInFront)) return false;
            var ask = new KeyAsk();
            var eventArgs = new KeyEventArgs(key, modifiers) { IsRepeat = repeat };
            if (ui == null || !ui.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.High, () => Answer(ask, eventArgs, args.flags))) return false;
            var taken = ask.Decide(ask.Wait, () => eventArgs.Handled);
            if (ask.Result == KeyAsk.Outcome.LetGo)
                Core.Utilities.Log.Debug($"keys: {modifiers}+{key}: the window's thread did not come to it within {KeyAsk.AnswerWithin.TotalMilliseconds} ms; let through as it is, no shortcut run for it");
            else if (ask.Result == KeyAsk.Outcome.Overran)
                Core.Utilities.Log.Debug($"keys: {modifiers}+{key}: its handlers still running at {KeyAsk.HookBudget.TotalMilliseconds} ms; {(taken ? "kept from the page, as one had taken it" : "let through, none had taken it yet")}");
            return taken;
        }

        // On the window's thread.
        private void Answer(KeyAsk ask, KeyEventArgs eventArgs, object flags)
        {
            // The hook has let the key go on (this thread was busy): not run now, maybe seconds later, the user maybe in
            // another program or typing on.
            if (!ask.Begin()) return;
            var overran = false;
            try
            {
                // Gone to another program since (a click): not this window's key.
                if (AppInFront())
                {
                    foreach (var action in globalRegistered.ToArray())
                        action(this, eventArgs);
                    if (registeredDictionary.TryGetValue(new(eventArgs.Modifiers, eventArgs.Key), out var actions))
                        foreach (var action in actions.ToArray())
                            action(this, eventArgs);
                }
            }
            finally { overran = ask.End(eventArgs.Handled); }
            // A key taken as a shortcut never reaches the page: said in the log, so one taken by mistake can be found.
            if (eventArgs.Handled) Core.Utilities.Log.Debug($"keys: {eventArgs.Modifiers}+{eventArgs.Key} taken as a shortcut ({flags}){(overran ? ", after the hook had already let it through (its handlers ran past the hook's time)" : "")}");
        }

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
