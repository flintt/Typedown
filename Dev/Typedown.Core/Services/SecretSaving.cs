using System;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;

namespace Typedown.Core.Services
{
    /// <summary>
    /// A save in two steps - the secret first, then the file that names it - off the caller's thread and waited for a
    /// limited time, each step logged (never the secret). A save that runs out of time, or fails, leaves nothing half
    /// done: the secret is put back as it was (or taken away) when the file was not written, also when a step that ran
    /// past the limit finishes later. Settings > Cloud storage's Save never came back on a PC whose credential locker hung
    /// (2026-12-04, hp): whatever the cause, the reader is told now. Free of WinRT: the reliability tests run it.
    /// </summary>
    public static class SecretSaving
    {
        public enum Step { Secret, File }

        /// <summary>The step that failed, or was still running when the time was up (<see cref="TimedOut"/>).</summary>
        public sealed class FailedException(Step step, bool timedOut, Exception inner)
            : Exception(timedOut ? $"saving: the {(step == Step.Secret ? "secret" : "file")} step did not finish in time" : $"saving: the {(step == Step.Secret ? "secret" : "file")} step failed: {inner?.Message}", inner)
        {
            public Step Step { get; } = step;
            public bool TimedOut { get; } = timedOut;
        }

        /// <param name="putSecret">Keeps the new secret (null: nothing to keep).</param>
        /// <param name="undoSecret">Puts the secret back as it was before (or removes it): after the file step failed, or
        /// the save was given up.</param>
        /// <param name="writeFile">Writes the rest.</param>
        public static async Task RunAsync(Action putSecret, Action undoSecret, Action writeFile, TimeSpan limit, Action<string> log)
        {
            var step = Step.Secret;
            var givenUp = 0;
            var work = Task.Run(() =>
            {
                var clock = Stopwatch.StartNew();
                if (putSecret != null)
                {
                    putSecret();
                    log($"save: secret kept ({clock.ElapsedMilliseconds} ms)");
                }
                // Given up while the secret was being kept: it goes back as it was, and the file is not written.
                if (Volatile.Read(ref givenUp) == 1)
                {
                    if (putSecret != null) Undo(undoSecret, log, "the save was given up");
                    return;
                }
                step = Step.File;
                clock.Restart();
                try { writeFile(); }
                catch (Exception)
                {
                    if (putSecret != null) Undo(undoSecret, log, "the file was not written");
                    throw;
                }
                log($"save: file written ({clock.ElapsedMilliseconds} ms)");
            });
            if (await Task.WhenAny(work, Task.Delay(limit)).ConfigureAwait(false) != work)
            {
                Interlocked.Exchange(ref givenUp, 1);
                var at = step;
                log($"save: the {(at == Step.Secret ? "secret" : "file")} step did not finish in {limit.TotalSeconds:0} s; given up");
                _ = work.ContinueWith(t => { if (t.Exception != null) log("save: the step given up failed later: " + t.Exception.InnerException?.Message); }, TaskScheduler.Default);
                throw new FailedException(at, true, null);
            }
            try { await work.ConfigureAwait(false); }
            catch (Exception ex)
            {
                log($"save: the {(step == Step.Secret ? "secret" : "file")} step failed: {ex.GetType().Name}: {ex.Message}");
                throw new FailedException(step, false, ex);
            }
        }

        private static void Undo(Action undoSecret, Action<string> log, string why)
        {
            try
            {
                undoSecret?.Invoke();
                log($"save: the secret put back as it was ({why})");
            }
            catch (Exception ex) { log($"save: the secret could not be put back ({why}): {ex.GetType().Name}: {ex.Message}"); }
        }
    }
}
