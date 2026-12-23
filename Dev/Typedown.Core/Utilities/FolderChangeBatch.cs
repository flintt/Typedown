using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace Typedown.Core.Utilities
{
    /// <summary>What a folder's row list is to do about one name: add its row (a file or a folder), or take it out.</summary>
    public readonly record struct FolderChange(string Name, bool Add, bool IsFolder);

    /// <summary>
    /// The names a folder's watcher reported, gathered for a moment and then looked at on disk together, off the window's
    /// thread: each event was handled alone on that thread, each with its own look at the disk and its own walk of the
    /// rows, so a thousand files made at once were a thousand looks at a (perhaps slow, synced) disk there (the audit of
    /// 2026-12-23, P8). What a name is now decides, not the event that named it: a file made and deleted in the moment is
    /// no row, one renamed is out under its old name and in under its new one.
    /// </summary>
    public sealed class FolderChangeBatch
    {
        private readonly TimeSpan delay;
        private readonly Action<IReadOnlyCollection<string>> flush;
        private readonly object gate = new();
        private HashSet<string> names = new(StringComparer.Ordinal);
        private bool scheduled;
        private volatile bool stopped;

        /// <param name="flush">Given the names gathered, on the thread pool, after <paramref name="delay"/> from the first.</param>
        public FolderChangeBatch(TimeSpan delay, Action<IReadOnlyCollection<string>> flush)
        {
            this.delay = delay;
            this.flush = flush;
        }

        /// <summary>A name reported; null and empty ones are left out.</summary>
        public void Add(string name)
        {
            if (string.IsNullOrEmpty(name) || stopped) return;
            lock (gate)
            {
                names.Add(name);
                if (scheduled) return;
                scheduled = true;
            }
            _ = Task.Run(async () =>
            {
                await Task.Delay(delay).ConfigureAwait(false);
                HashSet<string> taken;
                lock (gate)
                {
                    taken = names;
                    names = new HashSet<string>(StringComparer.Ordinal);
                    scheduled = false;
                }
                if (!stopped && taken.Count > 0) flush(taken);
            });
        }

        /// <summary>Nothing more is handed on (the watcher let go).</summary>
        public void Stop() => stopped = true;

        /// <summary>
        /// A name's attributes as they are now in <paramref name="folder"/>, or null when it is not there (or cannot be
        /// read: a row is not kept for what cannot be seen).
        /// </summary>
        public static FileAttributes? AttributesOf(string folder, string name)
        {
            try { return File.GetAttributes(Path.Combine(folder, name)); }
            catch (Exception) { return null; }
        }

        /// <summary>
        /// What to do to the rows: a name not there, or not wanted, comes out if it has a row; one there and wanted gets a
        /// row if it has none. In the order given.
        /// </summary>
        public static List<FolderChange> Decide(IEnumerable<(string Name, FileAttributes? Attributes)> now, Func<string, bool> hasRow, Func<FileAttributes, string, bool> wanted)
        {
            var changes = new List<FolderChange>();
            foreach (var (name, attributes) in now)
            {
                var keep = attributes is { } a && wanted(a, name);
                var shown = hasRow(name);
                if (keep && !shown) changes.Add(new FolderChange(name, true, attributes.Value.HasFlag(FileAttributes.Directory)));
                else if (!keep && shown) changes.Add(new FolderChange(name, false, false));
            }
            return changes;
        }
    }
}
