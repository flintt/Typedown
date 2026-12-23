using System;
using System.Threading;

namespace Typedown.Core.Utilities
{
    /// <summary>
    /// A key the keyboard hook asks the window's thread about (a shortcut is registered for it), as the hook's thread and
    /// the window's thread both see it.
    /// <para>
    /// The hook waits for the answer a bounded time (<see cref="HookBudget"/>), well inside the time Windows gives a
    /// low-level hook (LowLevelHooksTimeout: past it the hook is skipped and, on Windows 7 and later, taken away without
    /// a word). If the window's thread has not started on the key within <see cref="AnswerWithin"/>, the key goes on at
    /// once to where it was going, in its place among the keys around it, and its handlers never run for it. No key is
    /// kept for later: one kept and handled or sent again when the thread was free went after the keys typed since (out
    /// of order), into another program the user had gone to meanwhile, or ran in a window no longer in front (the
    /// review of 2026-12-23, 5.2). A shortcut pressed while the window's thread is busy is then the key it would be with
    /// no shortcut on it.
    /// </para>
    /// </summary>
    public sealed class KeyAsk
    {
        /// <summary>How long the window's thread has to start on the key.</summary>
        public static readonly TimeSpan AnswerWithin = TimeSpan.FromMilliseconds(150);

        /// <summary>The longest the hook holds a key: handlers started within <see cref="AnswerWithin"/> have till then to end.</summary>
        public static readonly TimeSpan HookBudget = TimeSpan.FromMilliseconds(200);

        public enum Outcome
        {
            /// <summary>Not decided yet.</summary>
            Pending,
            /// <summary>The handlers ran and answered in time: the key is kept from the page if one took it.</summary>
            Answered,
            /// <summary>The window's thread did not start on it in time: the key went on, its handlers never run for it.</summary>
            LetGo,
            /// <summary>The handlers started in time and were still running at the budget: decided by what they had said.</summary>
            Overran,
        }

        private const int Waiting = 0, Running = 1, Done = 2, LetGoState = 3, OverranState = 4;
        private int state;
        private volatile bool handled;
        private readonly ManualResetEventSlim done = new();

        /// <summary>What the handlers said (set when they end).</summary>
        public bool Handled => handled;

        public Outcome Result { get; private set; }

        /// <summary>Whether a key is asked of the window's thread at all: one a shortcut (or a handler of every key) is
        /// registered for, while this app has the foreground. A key pressed in another program (its window brought to the
        /// front while this one's thread was too busy to take its hook away) goes on at once and is never run here.</summary>
        public static bool ShouldAsk(bool registered, bool anyForEveryKey, Func<bool> appInFront) =>
            (registered || anyForEveryKey) && appInFront();

        /// <summary>On the window's thread, before the handlers: false if the hook has let the key go (they must not run).</summary>
        public bool Begin() => Interlocked.CompareExchange(ref state, Running, Waiting) == Waiting;

        /// <summary>On the window's thread, after the handlers. True if the hook had already let the key go on (it overran).</summary>
        public bool End(bool handledByThem)
        {
            handled = handledByThem;
            var was = Interlocked.CompareExchange(ref state, Done, Running);
            done.Set();
            return was == OverranState;
        }

        /// <summary>The wait the hook's thread uses: true once the handlers have ended.</summary>
        public bool Wait(TimeSpan time) => done.Wait(time);

        /// <summary>
        /// On the hook's thread: whether the key is kept from where it was going. <paramref name="wait"/> waits up to the
        /// time given for the handlers to end (true: they have); <paramref name="claimedSoFar"/> says whether a handler
        /// has taken the key by now (read only if the handlers overrun the budget).
        /// </summary>
        public bool Decide(Func<TimeSpan, bool> wait, Func<bool> claimedSoFar)
        {
            if (wait(AnswerWithin) || Volatile.Read(ref state) == Done) return Answer();
            var was = Interlocked.CompareExchange(ref state, LetGoState, Waiting);
            if (was == Waiting)
            {
                Result = Outcome.LetGo;
                return false;
            }
            // Started in time: the rest of the budget for them to end.
            if (was == Done || wait(HookBudget - AnswerWithin) || Volatile.Read(ref state) == Done) return Answer();
            var claimed = claimedSoFar();
            if (Interlocked.CompareExchange(ref state, OverranState, Running) != Running) return Answer();
            Result = Outcome.Overran;
            return claimed;
        }

        private bool Answer()
        {
            Result = Outcome.Answered;
            return handled;
        }
    }
}
