using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Typedown.Core.Utilities;

namespace Typedown.ReliabilityTests
{
    /// <summary>
    /// The review of 2026-12-23, 5.2: a key the keyboard hook asks the window's thread about is answered within a bounded
    /// time; if that thread has not started on it, the key goes on at once and its handlers never run for it later (no key
    /// kept and run or sent again out of order, into another program, or in a window no longer in front); a key whose
    /// handlers started in time and did not take it goes on (none swallowed); a key pressed with another program in front
    /// is not asked about. The waits and the foreground are given, so each order of events is played out exactly.
    /// </summary>
    [TestClass]
    public class KeyAskTests
    {
        [TestMethod]
        public void AnsweredInTimeTheHandlersSay()
        {
            foreach (var handled in new[] { true, false })
            {
                // Begun and ended within the first wait.
                var ask = new KeyAsk();
                var waits = new List<TimeSpan>();
                var taken = ask.Decide(t => { waits.Add(t); Assert.IsTrue(ask.Begin()); ask.End(handled); return true; }, () => throw new AssertFailedException("not read"));
                Assert.AreEqual(handled, taken);
                Assert.AreEqual(KeyAsk.Outcome.Answered, ask.Result);
                Assert.AreEqual(1, waits.Count);
            }
        }

        [TestMethod]
        public void AThreadThatDoesNotStartInTimeLetsTheKeyGoAndNeverRunsItsHandlers()
        {
            var ask = new KeyAsk();
            var taken = ask.Decide(_ => false, () => throw new AssertFailedException("not read"));
            Assert.IsFalse(taken, "the key goes on to where it was going");
            Assert.AreEqual(KeyAsk.Outcome.LetGo, ask.Result);
            // The thread free later (seconds after, the user in another program by then): its handlers do not run.
            Assert.IsFalse(ask.Begin(), "the handlers are not run for a key already let go");
        }

        [TestMethod]
        public void HandlersStartedInTimeAndEndingWithinTheBudgetDecide()
        {
            foreach (var handled in new[] { true, false })
            {
                var ask = new KeyAsk();
                var calls = 0;
                var taken = ask.Decide(t =>
                {
                    calls++;
                    if (calls == 1) { Assert.IsTrue(ask.Begin()); return false; } // started, still running at the first wait's end
                    ask.End(handled);
                    return true;
                }, () => throw new AssertFailedException("not read"));
                // Not taken: on it goes - the key was swallowed here before (the review's 4: :174-176 against :196).
                Assert.AreEqual(handled, taken);
                Assert.AreEqual(KeyAsk.Outcome.Answered, ask.Result);
                Assert.AreEqual(2, calls);
            }
        }

        [TestMethod]
        public void HandlersOverrunningTheBudgetAreTakenAtWhatTheyHaveSaid()
        {
            foreach (var claimed in new[] { true, false })
            {
                var ask = new KeyAsk();
                var calls = 0;
                var taken = ask.Decide(t => { if (++calls == 1) Assert.IsTrue(ask.Begin()); return false; }, () => claimed);
                // Nothing claimed by then: the key goes on, not lost; claimed: kept from the page, as the handler said.
                Assert.AreEqual(claimed, taken);
                Assert.AreEqual(KeyAsk.Outcome.Overran, ask.Result);
                Assert.IsTrue(ask.End(true), "the handlers told the hook had decided without them (for the log)");
            }
        }

        [TestMethod]
        public void HandlersEndingAsTheBudgetEndsAreAnswered()
        {
            var ask = new KeyAsk();
            var calls = 0;
            // Ended between the second wait's end and the hook's look at what they said: their own answer counts.
            var taken = ask.Decide(t => { if (++calls == 1) Assert.IsTrue(ask.Begin()); return false; }, () => { ask.End(true); return false; });
            Assert.IsTrue(taken);
            Assert.AreEqual(KeyAsk.Outcome.Answered, ask.Result);
        }

        [TestMethod]
        public void TheHookHoldsAKeyWellInsideWindowsTimeForAHook()
        {
            var ask = new KeyAsk();
            var asked = new List<TimeSpan>();
            var calls = 0;
            ask.Decide(t => { asked.Add(t); if (++calls == 1) ask.Begin(); return false; }, () => false);
            var total = TimeSpan.Zero;
            foreach (var t in asked) total += t;
            Assert.AreEqual(KeyAsk.HookBudget, total);
            // Windows skips (and, from Windows 7, takes away) a low-level hook that does not answer within
            // LowLevelHooksTimeout; 200 ms leaves room under the shortest value seen set (300 ms).
            Assert.IsTrue(KeyAsk.HookBudget <= TimeSpan.FromMilliseconds(200), $"{KeyAsk.HookBudget.TotalMilliseconds} ms");
            Assert.IsTrue(KeyAsk.AnswerWithin < KeyAsk.HookBudget);
        }

        [TestMethod]
        public void AKeyPressedWithAnotherProgramInFrontIsNotAsked()
        {
            Assert.IsFalse(KeyAsk.ShouldAsk(true, false, () => false), "another program in front: not asked, on at once");
            Assert.IsTrue(KeyAsk.ShouldAsk(true, false, () => true));
            Assert.IsTrue(KeyAsk.ShouldAsk(false, true, () => true));
            // Typing, nothing registered: the foreground is not even looked at.
            Assert.IsFalse(KeyAsk.ShouldAsk(false, false, () => throw new AssertFailedException("not read")));
        }

        [TestMethod]
        public void WithRealThreadsABusyWindowThreadNeverRunsTheKeyLate()
        {
            var ask = new KeyAsk();
            var clock = Stopwatch.StartNew();
            // The window's thread busy for 600 ms, then free: it comes to the key.
            var window = Task.Run(() => { Thread.Sleep(600); return ask.Begin(); });
            var taken = ask.Decide(ask.Wait, () => false);
            var held = clock.ElapsedMilliseconds;
            Assert.IsFalse(taken);
            Assert.AreEqual(KeyAsk.Outcome.LetGo, ask.Result);
            Assert.IsTrue(held < 500, $"held {held} ms");
            Assert.IsFalse(window.Result, "its handlers not run when the thread is free");
        }

        [TestMethod]
        public void WithRealThreadsAFreeWindowThreadAnswers()
        {
            var ask = new KeyAsk();
            var window = Task.Run(() => { if (ask.Begin()) ask.End(true); });
            Assert.IsTrue(ask.Decide(ask.Wait, () => false));
            Assert.AreEqual(KeyAsk.Outcome.Answered, ask.Result);
            window.Wait();
        }
    }
}
