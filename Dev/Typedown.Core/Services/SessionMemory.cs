using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Typedown.Core.Utilities;

namespace Typedown.Core.Services
{
    /// <summary>
    /// The set of documents open when the last window closed, so the next start can bring them all back as tabs
    /// (startup action "restore last session"). Cursor positions come from <see cref="CursorMemory"/>, the window
    /// placement from the window itself, so only the file list and the active index live here.
    /// </summary>
    public static class SessionMemory
    {
        public class Session
        {
            public List<string> Files { get; set; } = new();
            public int ActiveIndex { get; set; }

            /// <summary>
            /// The active document when it had no file (an untitled one, kept by "Keep unsaved changes when closing"): its
            /// document id, which its backup and the tab it comes back in keep. Null when the active one is a file.
            /// </summary>
            public string ActiveDocumentId { get; set; }

            /// <summary>
            /// The tabs in their order, files by path and untitled documents as "untitled:" and their document id: the
            /// untitled ones come back from their backups after the files, and are put back where they were.
            /// </summary>
            public List<string> Order { get; set; }

            public DateTime Time { get; set; }
        }

        /// <summary>For the tests: where session.json is (null: the app's local folder), and how a file is looked for.</summary>
        internal static string StoreFolder
        {
            get => storeFolder;
            set { lock (writing) { storeFolder = value; lastWritten = null; } }
        }

        private static string storeFolder;
        internal static Func<string, bool> FileExists { get; set; } = File.Exists;

        private static string StorePath => Path.Combine(StoreFolder ?? Config.GetLocalFolderPath(), "session.json");

        public static Session Load()
        {
            try
            {
                if (!File.Exists(StorePath)) return null;
                var session = JsonConvert.DeserializeObject<Session>(File.ReadAllText(StorePath));
                if (session?.Files == null) return null;
                // Files that vanished meanwhile are dropped; the active index follows the surviving list.
                var active = session.ActiveIndex >= 0 && session.ActiveIndex < session.Files.Count ? session.Files[session.ActiveIndex] : null;
                // A vanished file's unsaved text (its backup) comes back as an untitled document: dropped with the file, it
                // stayed on disk with no restore offering it (the audit's A06).
                var backups = new AutoBackup();
                var found = Look(session.Files);
                foreach (var gone in session.Files.Where(f => found[f] == false))
                    if (backups.AdoptAsUntitled(gone)) Log.Debug($"session: {Path.GetFileName(gone)} is gone; its unsaved text kept as an untitled document");
                session.Files = session.Files.Where(f => found[f] != false).ToList();
                session.ActiveIndex = Math.Max(0, session.Files.IndexOf(active));
                // Only untitled documents open: still a session, for the one to show among them.
                return session.Files.Count > 0 || session.ActiveDocumentId != null ? session : null;
            }
            catch
            {
                return null;
            }
        }

        /// <summary>How long the start waits for the files to be looked for, all together.</summary>
        internal static TimeSpan LookBudget { get; set; } = TimeSpan.FromSeconds(1.5);

        // Each file looked for once, all at once, off the start's thread, for LookBudget at most: true there, false gone,
        // null not answered in time (a network place offline) - kept, its open to tell. Each was looked for twice, one
        // after the other, and an offline share held the start for about 53 s (the audit of 2026-11-24, P10a).
        private static Dictionary<string, bool?> Look(IEnumerable<string> files)
        {
            // A file not there whose save was cut off part way (SafeFile.RecoverUnfinishedSave) is put back while it is
            // looked for, and is there: not dropped from the session (nor its unsaved text made an untitled document).
            var looks = files.Distinct(StringComparer.OrdinalIgnoreCase).ToDictionary(f => f, f => System.Threading.Tasks.Task.Run(() => FileExists(f) || PutBack(f)), StringComparer.OrdinalIgnoreCase);
            // Polled, not waited on: a wait on the window's thread (an STA) pumps its messages, and what the start had
            // queued ran inside it - the test host ended in Microsoft.UI.Xaml right after "session restore starts" (w10,
            // E2E jobs 754 and 758). SpinWait ends in Thread.Sleep, which does not pump; the start is held as it was.
            var all = System.Threading.Tasks.Task.WhenAll(looks.Values);
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var spin = new System.Threading.SpinWait();
            while (!all.IsCompleted && clock.Elapsed < LookBudget) spin.SpinOnce();
            if (all.IsFaulted) _ = all.Exception;
            var found = new Dictionary<string, bool?>(StringComparer.OrdinalIgnoreCase);
            foreach (var (file, look) in looks)
            {
                found[file] = look.IsCompletedSuccessfully ? look.Result : look.IsCompleted ? false : null;
                if (found[file] == null) Log.Debug($"session: {Path.GetFileName(file)} did not answer in {LookBudget.TotalSeconds:0.#} s (a network place?); kept, its open will tell");
            }
            return found;
        }

        private static readonly System.Collections.Concurrent.ConcurrentQueue<SafeFile.SaveRecovery> recovered = new();

        private static bool PutBack(string file)
        {
            var done = SafeFile.RecoverUnfinishedSave(file, Log.Debug);
            if (done == null) return false;
            recovered.Enqueue(done);
            return true;
        }

        /// <summary>The session's files put back from a save that did not finish since this was last asked, for the window to say so.</summary>
        public static List<SafeFile.SaveRecovery> TakeRecovered()
        {
            var list = new List<SafeFile.SaveRecovery>();
            while (recovered.TryDequeue(out var one)) list.Add(one);
            return list;
        }

        /// <summary>The key a tab has in <see cref="Session.Order"/>: its path, or "untitled:" and its document id.</summary>
        public static string OrderKey(string path, string documentId) => string.IsNullOrEmpty(path) ? "untitled:" + documentId : path;

        /// <summary>
        /// The tabs' order when the last session comes back behind a document opened at the start (a file on the command
        /// line, a double-click in Explorer): the session's tabs in their old order (<paramref name="order"/>, keys as
        /// <see cref="OrderKey"/>), tabs it did not have after them as they are, and the opened one - when the session did
        /// not have it - at the right end; when it did, in its old place. Returns the tabs' present indices in the order wanted.
        /// </summary>
        public static List<int> ArrangeBehindOpened(IReadOnlyList<string> tabs, IReadOnlyList<string> order, string opened)
        {
            var place = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            if (order != null)
                for (var i = 0; i < order.Count; i++)
                    if (order[i] != null) place.TryAdd(order[i], i);
            var openedNew = opened != null && !place.ContainsKey(opened);
            return tabs.Select((key, i) => (
                    Index: i,
                    Last: openedNew && string.Equals(key, opened, StringComparison.OrdinalIgnoreCase) ? 1 : 0,
                    Place: key != null && place.TryGetValue(key, out var p) ? p : int.MaxValue))
                .OrderBy(x => x.Last).ThenBy(x => x.Place).ThenBy(x => x.Index)
                .Select(x => x.Index).ToList();
        }

        public static void Save(IEnumerable<string> files, int activeIndex, string activeDocumentId = null, List<string> order = null) =>
            Write(files, activeIndex, activeDocumentId, order, onlyIfChanged: false);

        /// <summary>
        /// The session written while the window is open (the save timer's), when it is not what was last written: it was
        /// written only as the window closed, and a shutdown, a crash or the app ended from outside brought back the tabs of
        /// the close before (the audit of 2026-12-23, P13). True when it was written.
        /// </summary>
        public static bool SaveIfChanged(IEnumerable<string> files, int activeIndex, string activeDocumentId = null, List<string> order = null) =>
            Write(files, activeIndex, activeDocumentId, order, onlyIfChanged: true);

        /// <summary>
        /// Whether the session may be written while the window is open (<see cref="SaveIfChanged"/>): the host says - with
        /// one window open. It is the tabs of the last window closed; with two, each writing its own every few seconds, the
        /// one written last would be whichever changed last.
        /// </summary>
        public static Func<bool> MayWriteWhileOpen { get; set; } = () => true;

        // The session last written (its time left out), and one write at a time.
        private static string lastWritten;
        private static readonly object writing = new();

        private static bool Write(IEnumerable<string> files, int activeIndex, string activeDocumentId, List<string> order, bool onlyIfChanged)
        {
            try
            {
                var session = new Session { Files = files.Where(f => !string.IsNullOrEmpty(f)).ToList(), ActiveIndex = Math.Max(0, activeIndex), ActiveDocumentId = activeDocumentId, Order = order };
                var key = JsonConvert.SerializeObject(session);
                lock (writing)
                {
                    if (onlyIfChanged && key == lastWritten) return false;
                    session.Time = DateTime.UtcNow;
                    Directory.CreateDirectory(Path.GetDirectoryName(StorePath));
                    Typedown.Core.Utilities.SafeFile.WriteAllTextAtomic(StorePath, JsonConvert.SerializeObject(session));
                    lastWritten = key;
                    return true;
                }
            }
            catch (Exception ex)
            {
                Log.Debug($"session: not written: {ex.GetType().Name}: {ex.Message}");
                return false;
            }
        }
    }
}
