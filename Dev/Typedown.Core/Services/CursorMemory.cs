using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Typedown.Core.Models;

namespace Typedown.Core.Services
{
    /// <summary>
    /// Remembers the caret position per document so reopening a file continues where you left off (upstream #50).
    /// Stored as JSON under the app's local folder; capped to the most recently used entries.
    /// </summary>
    public static class CursorMemory
    {
        private class Entry
        {
            public CursorState Cursor { get; set; }
            /// <summary>Vertical scroll offset (px); the only position reading mode has, since it never moves a caret.</summary>
            public double? ScrollY { get; set; }
            /// <summary>
            /// The block at the top of the window with the offset (the page's own JSON: its text, its height, how far
            /// through): what the next load puts back where it was, the page's preview first (services/loadPreview).
            /// </summary>
            public string ScrollAnchor { get; set; }
            public DateTime Time { get; set; }
        }

        private const int MaxEntries = 500;
        private static readonly object sync = new();
        private static Dictionary<string, Entry> entries;
        private static bool dirty;

        private static string storeFolder;

        /// <summary>For the tests: where cursors.json is (null: the app's local folder); set, what was loaded is forgotten.</summary>
        internal static string StoreFolder
        {
            get => storeFolder;
            set { lock (sync) { storeFolder = value; entries = null; dirty = false; } }
        }

        private static string StorePath => Path.Combine(storeFolder ?? Config.GetLocalFolderPath(), "cursors.json");

        private static void EnsureLoaded()
        {
            if (entries != null) return;
            try
            {
                entries = File.Exists(StorePath)
                    ? JsonConvert.DeserializeObject<Dictionary<string, Entry>>(File.ReadAllText(StorePath)) ?? new()
                    : new();
            }
            catch
            {
                entries = new();
            }
        }

        public static CursorState Get(string path)
        {
            if (string.IsNullOrEmpty(path)) return null;
            lock (sync)
            {
                EnsureLoaded();
                return entries.TryGetValue(Normalize(path), out var entry) ? entry.Cursor : null;
            }
        }

        public static void Set(string path, CursorState cursor)
        {
            if (string.IsNullOrEmpty(path) || cursor == null) return;
            lock (sync)
            {
                EnsureLoaded();
                var key = Normalize(path);
                entries.TryGetValue(key, out var existing);
                entries[key] = new Entry { Cursor = cursor, ScrollY = existing?.ScrollY, ScrollAnchor = existing?.ScrollAnchor, Time = DateTime.UtcNow };
                dirty = true;
            }
        }

        public static double? GetScroll(string path)
        {
            if (string.IsNullOrEmpty(path)) return null;
            lock (sync)
            {
                EnsureLoaded();
                return entries.TryGetValue(Normalize(path), out var entry) ? entry.ScrollY : null;
            }
        }

        /// <summary>The block at the top of the window kept with the offset (see <see cref="Entry.ScrollAnchor"/>), or null.</summary>
        public static string GetScrollAnchor(string path)
        {
            if (string.IsNullOrEmpty(path)) return null;
            lock (sync)
            {
                EnsureLoaded();
                return entries.TryGetValue(Normalize(path), out var entry) ? entry.ScrollAnchor : null;
            }
        }

        public static void SetScroll(string path, double scrollY, string anchor = null)
        {
            if (string.IsNullOrEmpty(path)) return;
            lock (sync)
            {
                EnsureLoaded();
                var key = Normalize(path);
                var cursor = entries.TryGetValue(key, out var existing) ? existing.Cursor : null;
                entries[key] = new Entry { Cursor = cursor, ScrollY = scrollY, ScrollAnchor = anchor, Time = DateTime.UtcNow };
                dirty = true;
            }
        }

        // One write at a time, in the order the snapshots were taken: the save timer's (on the thread pool) and the
        // window's close could write together, the older snapshot last.
        private static readonly object writing = new();

        /// <summary>
        /// Writes pending changes to disk; cheap no-op when nothing changed. A write that fails leaves them pending for
        /// the next flush and says so in the log: they were marked written before the write and the failure swallowed,
        /// lost until the next caret move (the audit of 2026-12-23, P24; R09).
        /// </summary>
        public static void Flush()
        {
            lock (writing)
            {
                Dictionary<string, Entry> snapshot;
                lock (sync)
                {
                    if (!dirty || entries == null) return;
                    if (entries.Count > MaxEntries)
                        foreach (var key in entries.OrderBy(x => x.Value.Time).Take(entries.Count - MaxEntries).Select(x => x.Key).ToList())
                            entries.Remove(key);
                    snapshot = new(entries);
                    // Cleared now, set again by a change made while this is written (and by a failure below).
                    dirty = false;
                }
                try
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(StorePath));
                    Typedown.Core.Utilities.SafeFile.WriteAllTextAtomic(StorePath, JsonConvert.SerializeObject(snapshot));
                }
                catch (Exception ex)
                {
                    lock (sync) dirty = true;
                    Typedown.Core.Utilities.Log.Debug($"cursor places: not written, tried again with the next flush: {ex.GetType().Name}: {ex.Message}");
                }
            }
        }

        // The path as RecentPaths keys it (the modularity audit's M10: each store had its own rule).
        private static string Normalize(string path) => Typedown.Core.Utilities.RecentPaths.Key(path);
    }
}
