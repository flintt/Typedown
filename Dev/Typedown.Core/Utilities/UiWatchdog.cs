using System;
using System.Threading;
using Microsoft.UI.Dispatching;

namespace Typedown.Core.Utilities
{
    /// <summary>
    /// A window's thread watched from a thread of its own (2026-12-04, hp: Windows closed the app as hung three times and
    /// debug.log said only what came before): a small callback is put on the window's queue every second; when one has
    /// not run for 2 s, debug.log gets "UI thread blocked N s after: &lt;the last line logged&gt;" - and again every 10 s
    /// while it lasts - and, once it answers again, how long it was. Costs one thread and a callback a second; in every build (release too), into the local log only - nothing is sent.
    /// </summary>
    public static class UiWatchdog
    {
        // The queues watched already, with the thread each runs on when it was asked from there. The main windows share one
        // thread and its queue, which lives as long as the process: a watch for each window opened never ended (the loop
        // ends only when the queue refuses work), and each one woke every second and put a callback of its own on that
        // thread (the audit of 2026-12-23, P14).
        private static readonly System.Collections.Generic.List<(System.WeakReference<DispatcherQueue> Queue, int Thread)> watched = new();

        public static void Watch(DispatcherQueue queue, string name)
        {
            if (queue == null) return;
            var thread = queue.HasThreadAccess ? Environment.CurrentManagedThreadId : -1;
            lock (watched)
            {
                watched.RemoveAll(w => !w.Queue.TryGetTarget(out _));
                foreach (var w in watched)
                    if ((thread != -1 && w.Thread == thread) || (w.Queue.TryGetTarget(out var q) && ReferenceEquals(q, queue))) return;
                watched.Add((new System.WeakReference<DispatcherQueue>(queue), thread));
            }
            WorkCount.Add("uiWatchdog.threads");
            var watcher = new Thread(() => Run(queue, name)) { IsBackground = true, Name = "UI watchdog " + name, Priority = ThreadPriority.AboveNormal };
            watcher.Start();
        }

        /// <summary>
        /// Milliseconds the PC has been running, the time it slept left out (QueryUnbiasedInterruptTime): a laptop asleep
        /// for an hour was reported as the window's thread "blocked 4010 s" after whatever was logged last before it went
        /// to sleep (a reader's laptop, 2026-12-09: the drop areas' last line, which looked like a culprit). Environment.TickCount64
        /// counts the sleep.
        /// </summary>
        private static long Now() => QueryUnbiasedInterruptTime(out var units) ? units / 10_000 : Environment.TickCount64;

        [System.Runtime.InteropServices.DllImport("kernel32.dll")]
        [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
        private static extern bool QueryUnbiasedInterruptTime(out long unbiasedTime);

        private static void Run(DispatcherQueue queue, string name)
        {
            long answered = Now();
            long asked = 0;
            long reportedAt = 0;
            string lastBefore = "";
            while (true)
            {
                Thread.Sleep(1000);
                var now = Now();
                var since = now - Interlocked.Read(ref answered);
                if (since < 1500)
                {
                    if (reportedAt != 0)
                    {
                        Log.Debug($"UI watchdog: the {name} thread answers again (it was blocked about {(now - reportedAt + 2000) / 1000} s or more)");
                        reportedAt = 0;
                    }
                    lastBefore = Log.LastLine;
                }
                else if (since >= 2000 && (reportedAt == 0 || now - reportedAt >= 10000))
                {
                    // The last line logged while it still answered, and the latest one (written by the blocked thread just
                    // before it stopped, or by others since) when that is another.
                    var latest = Log.LastLine;
                    Log.Debug($"UI watchdog: the {name} thread blocked {since / 1000} s after: {lastBefore}" + (latest != lastBefore ? $"; latest: {latest}" : ""));
                    reportedAt = now;
                }
                if (now - asked >= 1000)
                {
                    asked = now;
                    try
                    {
                        // Gone with its window: the watch ends.
                        if (!queue.TryEnqueue(DispatcherQueuePriority.Low, () => Interlocked.Exchange(ref answered, Now()))) return;
                    }
                    catch (Exception) { return; }
                }
            }
        }
    }
}
