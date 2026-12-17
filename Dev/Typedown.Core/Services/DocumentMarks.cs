using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Typedown.Core.Utilities;

namespace Typedown.Core.Services
{
    /// <summary>
    /// Marks in documents (the user's 54, 2026-12-03: "文档可以添加标记，快捷键在标记之间快速跳动"), kept out of the files:
    /// the Markdown is never changed. By the document's path in the app's local folder (marks.json), as the caret
    /// positions are (<see cref="CursorMemory"/>). Each mark is a block's first line with its text (the line without its
    /// block marks): the editor page puts them on the text again at each load, by their text where the file changed
    /// outside the app, and drops those whose text is gone (Typedown.Editor services/marks.ts). A document renamed, moved
    /// or saved under another name takes its marks along (<see cref="Follow"/>).
    /// </summary>
    public static class DocumentMarks
    {
        public class Mark
        {
            public int Line { get; set; }
            public string Text { get; set; }
        }

        private class Entry
        {
            public List<Mark> Marks { get; set; }
            public DateTime Time { get; set; }
        }

        private const int MaxEntries = 1000;
        private static readonly object sync = new();
        private static readonly object writeSync = new();
        private static Dictionary<string, Entry> entries;
        private static bool dirty;
        private static bool flushQueued;

        /// <summary>For tests: where they are kept (the app's local folder otherwise).</summary>
        public static string StorePathOverride { get; set; }

        private static string StorePath => StorePathOverride ?? Path.Combine(Config.GetLocalFolderPath(), "marks.json");

        private static void EnsureLoaded()
        {
            if (entries != null) return;
            try
            {
                entries = File.Exists(StorePath)
                    ? JsonConvert.DeserializeObject<Dictionary<string, Entry>>(File.ReadAllText(StorePath)) ?? new()
                    : new();
            }
            catch (Exception ex)
            {
                Log.Debug($"marks: {StorePath} not read ({ex.Message})");
                entries = new();
            }
        }

        /// <summary>The document's marks (none: an empty list); null for a document without a path.</summary>
        public static List<Mark> Get(string path)
        {
            if (string.IsNullOrEmpty(path)) return null;
            lock (sync)
            {
                EnsureLoaded();
                return entries.TryGetValue(Key(path), out var entry) ? entry.Marks.Select(m => new Mark { Line = m.Line, Text = m.Text }).ToList() : new();
            }
        }

        /// <summary>The document's marks as they are now (none: forgotten). Written soon after.</summary>
        public static void Set(string path, IEnumerable<Mark> marks)
        {
            if (string.IsNullOrEmpty(path)) return;
            var list = (marks ?? Enumerable.Empty<Mark>()).Where(m => m != null && m.Line >= 0 && m.Text != null).ToList();
            lock (sync)
            {
                EnsureLoaded();
                var key = Key(path);
                if (list.Count == 0)
                {
                    if (!entries.Remove(key)) return;
                }
                else
                {
                    if (entries.TryGetValue(key, out var old) && old.Marks.Count == list.Count && old.Marks.Zip(list).All(p => p.First.Line == p.Second.Line && p.First.Text == p.Second.Text)) return;
                    entries[key] = new Entry { Marks = list, Time = DateTime.UtcNow };
                }
                dirty = true;
            }
            QueueFlush();
        }

        // An untitled document's marks, by its tab's document id, for this run of the app only: the page reports them as
        // they change and is given them again when the tab is shown again (todo 54: "未保存的新文档切换标签页后标记丢失" -
        // with no path to keep them by, they were gone after a switch to another tab and back). Saved, they go by its path
        // (EditorViewModel.MarksFollow).
        private static readonly Dictionary<string, List<Mark>> untitled = new();

        /// <summary>An untitled document's marks (none: an empty list); null without a document id.</summary>
        public static List<Mark> GetUntitled(string documentId)
        {
            if (string.IsNullOrEmpty(documentId)) return null;
            lock (sync) return untitled.TryGetValue(documentId, out var list) ? list.Select(m => new Mark { Line = m.Line, Text = m.Text }).ToList() : new();
        }

        /// <summary>An untitled document's marks as they are now (none: forgotten).</summary>
        public static void SetUntitled(string documentId, IEnumerable<Mark> marks)
        {
            if (string.IsNullOrEmpty(documentId)) return;
            var list = (marks ?? Enumerable.Empty<Mark>()).Where(m => m != null && m.Line >= 0 && m.Text != null).Select(m => new Mark { Line = m.Line, Text = m.Text }).ToList();
            lock (sync)
            {
                if (list.Count == 0) untitled.Remove(documentId);
                else untitled[documentId] = list;
            }
        }

        /// <summary>
        /// A document or folder renamed or moved (<paramref name="keepOld"/> false), or a document saved under another name
        /// with the old file still there (true: both have the marks). A folder takes the marks of the documents in it.
        /// </summary>
        public static void Follow(string oldPath, string newPath, bool keepOld)
        {
            if (string.IsNullOrEmpty(oldPath) || string.IsNullOrEmpty(newPath)) return;
            lock (sync)
            {
                EnsureLoaded();
                var from = Key(oldPath).TrimEnd('\\', '/');
                var to = Key(newPath).TrimEnd('\\', '/');
                if (from == to) return;
                var moved = false;
                foreach (var key in entries.Keys.ToList())
                {
                    string now;
                    if (key == from) now = to;
                    else if (key.StartsWith(from + "\\") || key.StartsWith(from + "/")) now = to + key.Substring(from.Length);
                    else continue;
                    entries[now] = entries[key];
                    if (!keepOld) entries.Remove(key);
                    moved = true;
                }
                if (!moved) return;
                dirty = true;
            }
            QueueFlush();
        }

        // Marks change seldom (a toggle, or an edit moving them): written a second after, all changes of that second at once.
        private static void QueueFlush()
        {
            lock (sync)
            {
                if (flushQueued) return;
                flushQueued = true;
            }
            _ = Task.Delay(1000).ContinueWith(_ =>
            {
                lock (sync) flushQueued = false;
                Flush();
            });
        }

        /// <summary>Writes pending changes to disk; cheap no-op when nothing changed.</summary>
        public static void Flush()
        {
            lock (writeSync)
            {
                Dictionary<string, Entry> snapshot;
                lock (sync)
                {
                    if (!dirty || entries == null) return;
                    if (entries.Count > MaxEntries)
                        foreach (var key in entries.OrderBy(x => x.Value.Time).Take(entries.Count - MaxEntries).Select(x => x.Key).ToList())
                            entries.Remove(key);
                    snapshot = new(entries);
                    dirty = false;
                }
                try
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(StorePath));
                    SafeFile.WriteAllTextAtomic(StorePath, JsonConvert.SerializeObject(snapshot));
                }
                catch (Exception ex)
                {
                    Log.Debug($"marks: not written ({ex.Message})");
                }
            }
        }

        /// <summary>For tests: forget what was read (the store read again from its file).</summary>
        public static void Reset()
        {
            lock (sync) { entries = null; dirty = false; }
        }

        // The path as RecentPaths keys it, as the caret positions are kept.
        private static string Key(string path) => RecentPaths.Key(path);
    }
}
