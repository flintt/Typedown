using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading;

namespace Typedown.Core.Utilities
{
    /// <summary>
    /// How many times a piece of work was done, by name, for the tests that measure the window's thread (the test host's
    /// test.work.counts): a status bar laid out, a theme file read, a folder listed, a file looked for on disk on the
    /// window's thread. One interlocked add each; nothing is written or sent.
    /// </summary>
    public static class WorkCount
    {
        private static readonly ConcurrentDictionary<string, long[]> counts = new();

        public static void Add(string name, long by = 1) => Interlocked.Add(ref counts.GetOrAdd(name, _ => new long[1])[0], by);

        /// <summary>A value as it is now (a number of listeners, say), not a count.</summary>
        public static void Set(string name, long value) => Interlocked.Exchange(ref counts.GetOrAdd(name, _ => new long[1])[0], value);

        public static long Get(string name) => counts.TryGetValue(name, out var c) ? Interlocked.Read(ref c[0]) : 0;

        public static Dictionary<string, long> All()
        {
            var all = new Dictionary<string, long>();
            foreach (var pair in counts) all[pair.Key] = Interlocked.Read(ref pair.Value[0]);
            return all;
        }
    }
}
