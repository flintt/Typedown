using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace Typedown.Core.Utilities
{
    public static class SafeFile
    {
        /// <summary>
        /// Writes <paramref name="text"/> to <paramref name="path"/> without ever leaving a truncated file behind:
        /// the content goes to a temporary file in the same directory, is flushed to disk, and then takes the
        /// target's place. A crash or power loss mid-write leaves the previous version intact (upstream #56).
        /// Falls back to a direct write where the replace step is not supported (some network/virtual file systems).
        /// </summary>
        public static Task WriteAllTextAtomicAsync(string path, string text, Encoding encoding = null) =>
            WriteAllBytesAtomicAsync(path, (encoding ?? new UTF8Encoding(encoderShouldEmitUTF8Identifier: false)).GetBytes(text));

        /// <summary>
        /// The same, waited for: for a store that saves as the window closes (cursor places, the session, shared notes),
        /// which wrote over its file directly and could leave half of it after a crash (the modularity audit's M09). Safe
        /// on the window's thread: the write never comes back to the caller's thread (ConfigureAwait(false) throughout).
        /// </summary>
        public static void WriteAllTextAtomic(string path, string text) =>
            WriteAllTextAtomicAsync(path, text).GetAwaiter().GetResult();

        /// <summary>
        /// The same atomic write for content whose bytes the caller has already produced — a document keeps the
        /// encoding, byte order mark and line ending it was opened with (see <see cref="TextFileFormat"/>).
        /// </summary>
        // MOVEFILE_REPLACE_EXISTING | MOVEFILE_WRITE_THROUGH: an atomic same-volume rename that overwrites the
        // target and leaves no backup file beside it. Returns false when it is not applicable (not Windows, or
        // a cross-volume move the OS refuses), so the caller falls back to the managed path.
        [System.Runtime.InteropServices.DllImport("kernel32.dll", SetLastError = true, CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
        private static extern bool MoveFileEx(string existing, string newName, uint flags);

        private static bool MoveReplace(string source, string destination)
        {
            try { return MoveFileEx(source, destination, 0x1 | 0x8); }
            catch { return false; }
        }

        // The system's replace of a file that is there (what Word's save does on Windows): the file is renamed aside (to
        // "<name>~RF<hex>.TMP"), the new content renamed into its name, and the one aside deleted - with
        // REPLACEFILE_IGNORE_MERGE_ERRORS | REPLACEFILE_IGNORE_ACL_ERRORS and no backup kept.
        [System.Runtime.InteropServices.DllImport("kernel32.dll", EntryPoint = "ReplaceFileW", SetLastError = true, CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
        private static extern bool ReplaceFile(string replaced, string replacement, string backup, uint flags, IntPtr exclude, IntPtr reserved);

        // ERROR_UNABLE_TO_MOVE_REPLACEMENT_2: the file was renamed aside, and the new content could not take its name.
        private const int ReplacedMovedAside = 1177;

        /// <summary>
        /// The finished temp file put in the target's place. A file that is there is replaced by the system's replace
        /// first: a file on the desktop that the temp was renamed over kept its content but not its place - Explorer saw
        /// it deleted and a new file take its name, and gave that one the first free place on the desktop, with Auto
        /// arrange off (the user, 2026-12-05; on Windows 10 from 546,410 to 166,206, a second or two after the save).
        /// Renamed aside instead, the file is never deleted under its own name, and its icon stays where it was. It also
        /// keeps what is its own rather than its content's: its permissions, alternate streams (where a download came
        /// from), creation time and attributes. The name it has aside shows for an instant (the watchers here take it for
        /// the save's own, as they take the temp's) and is gone when the replace ends.
        /// Where that replace fails (not Windows, a file system without it, the file locked) the temp is renamed over
        /// the target as before: the system's replace leaves the temp under its own name whatever went wrong and, when it
        /// had moved the file aside already, the target's name free for it.
        /// </summary>
        private static void Replace(string tempPath, string path)
        {
            var error = 0;
            // The "~RF" files beside the file before the replace: other programs leave such files too (a word processor's
            // save names its own the same way), and only the one this replace makes is its to take away.
            HashSet<string> asideBefore = null;
            try
            {
                if (File.Exists(path))
                {
                    asideBefore = new HashSet<string>(Leftovers(path).Asides.Select(f => f.Name), StringComparer.OrdinalIgnoreCase);
                    if (ReplaceFile(path, tempPath, null, 0x2 | 0x4, IntPtr.Zero, IntPtr.Zero)) return;
                    error = System.Runtime.InteropServices.Marshal.GetLastWin32Error();
                }
            }
            catch { }
            if (!MoveReplace(tempPath, path))
            {
                if (File.Exists(path))
                    File.Replace(tempPath, path, null, ignoreMetadataErrors: true);
                else
                    File.Move(tempPath, path);
            }
            // The file the replace had moved aside, left under its "~RF" name when the new content could not follow it:
            // the new content is in place now, so it goes rather than stay beside the file for a sync drive to upload. Only
            // the one this replace made - not there before it; with more than one new, which is its own is not known, and
            // none goes.
            if (error == ReplacedMovedAside)
                try
                {
                    var made = Leftovers(path).Asides.Where(f => asideBefore == null || !asideBefore.Contains(f.Name)).ToList();
                    if (made.Count == 1)
                        try { made[0].Delete(); } catch { }
                }
                catch { }
        }

        /// <summary>What a save that did not finish put back under the file's name (<see cref="RecoverUnfinishedSave"/>).</summary>
        public sealed class SaveRecovery
        {
            /// <summary>The file, there again.</summary>
            public string Path { get; init; }

            /// <summary>The name it was under: the save's temp, or the file renamed aside ("~RF").</summary>
            public string From { get; init; }

            /// <summary>True: the save's new content (its temp); false: the content before the save (the file aside).</summary>
            public bool FromTemp { get; init; }

            /// <summary>
            /// The content before the save, left aside for the caller to keep as a copy when it is not plainly the older
            /// one (the temp empty and it not); null when there was none or it went as the replace would have taken it.
            /// </summary>
            public string KeptAside { get; init; }
        }

        // The save's temp (".<name>.<hex>.tmp", not a copy fallback's ".before.tmp") and the system's replace's file aside
        // ("<name>~RF<hex>.TMP"), newest first. The file system's wildcards are loose (a three-letter extension matches
        // longer ones): the names are checked exactly.
        private static (List<FileInfo> Temps, List<FileInfo> Asides) Leftovers(string path)
        {
            var temps = new List<FileInfo>();
            var asides = new List<FileInfo>();
            try
            {
                var full = System.IO.Path.GetFullPath(path);
                var folder = new DirectoryInfo(System.IO.Path.GetDirectoryName(full) ?? ".");
                var name = System.IO.Path.GetFileName(full);
                if (string.IsNullOrEmpty(name) || !folder.Exists) return (temps, asides);
                const RegexOptions options = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;
                var tempName = new Regex("^" + Regex.Escape("." + name + ".") + "[0-9a-f]+\\.tmp$", options);
                var asideName = new Regex("^" + Regex.Escape(name) + "~RF[0-9a-f]+\\.TMP$", options);
                temps.AddRange(folder.EnumerateFiles("." + name + ".*.tmp").Where(f => tempName.IsMatch(f.Name)).OrderByDescending(f => f.LastWriteTimeUtc));
                asides.AddRange(folder.EnumerateFiles(name + "~RF*.TMP").Where(f => asideName.IsMatch(f.Name)).OrderByDescending(f => f.LastWriteTimeUtc));
            }
            catch { }
            return (temps, asides);
        }

        /// <summary>The file is not there and a save of it left its content beside it (<see cref="RecoverUnfinishedSave"/>).</summary>
        public static bool HasUnfinishedSave(string path)
        {
            try
            {
                if (string.IsNullOrEmpty(path) || File.Exists(path) || Directory.Exists(path)) return false;
                var (temps, asides) = Leftovers(path);
                return temps.Count > 0 || asides.Count > 0;
            }
            catch { return false; }
        }

        /// <summary>
        /// A file whose save was cut off between the system's replace's two renames (the power gone, the app ended) is not
        /// there at all: the content before the save renamed aside ("&lt;name&gt;~RF&lt;hex&gt;.TMP"), the new content in
        /// the save's hidden temp beside it. Put back under its name, the newest content whole: the temp, flushed to disk
        /// before the replace began, whenever it is there and newer than the file aside (the file aside then goes, as the
        /// replace would have taken it - unless the temp is empty and it is not: then it is left for the caller to keep);
        /// the file aside when no temp is (the save's temp lost, or another program's save of the same name). Nothing is
        /// done while the name is there: a leftover never replaces a file. Null when nothing was put back. What was done
        /// goes to <paramref name="log"/> (the app's log; this file is also built where there is none).
        /// </summary>
        public static SaveRecovery RecoverUnfinishedSave(string path, Action<string> log = null)
        {
            try
            {
                if (string.IsNullOrEmpty(path) || File.Exists(path) || Directory.Exists(path)) return null;
                var (temps, asides) = Leftovers(path);
                var temp = temps.FirstOrDefault();
                var aside = asides.FirstOrDefault();
                if (temp == null && aside == null) return null;
                // The temp is written just before the replace: newer than the file it replaces. A file aside newer than
                // every temp was not replaced by them (they are older saves' kept copies); it is the newest content.
                var fromTemp = temp != null && (aside == null || temp.LastWriteTimeUtc >= aside.LastWriteTimeUtc);
                var from = fromTemp ? temp : aside;
                var older = fromTemp ? aside : null;
                var inDoubt = older != null && from.Length == 0 && older.Length > 0;
                File.Move(from.FullName, path);
                var name = System.IO.Path.GetFileName(path);
                if (fromTemp)
                {
                    // The file's own attributes and creation time, as the replace would have kept them (the temp's hidden and
                    // temporary marks go).
                    try
                    {
                        var attributes = older?.Attributes ?? File.GetAttributes(path);
                        attributes &= ~(FileAttributes.Hidden | FileAttributes.Temporary);
                        File.SetAttributes(path, attributes == 0 ? FileAttributes.Normal : attributes);
                        if (older != null) File.SetCreationTimeUtc(path, older.CreationTimeUtc);
                    }
                    catch { }
                }
                string kept = null;
                if (older != null)
                {
                    if (inDoubt) kept = older.FullName;
                    else try { older.Delete(); } catch (Exception ex) { kept = older.FullName; log?.Invoke($"save recovery: {older.Name} not deleted: {ex.Message}"); }
                }
                log?.Invoke($"save recovery: {name} was not there; put back from {from.Name} ({(fromTemp ? "the save's new content" : "the content before the save")}, {from.Length} bytes)"
                    + (older == null ? "" : kept == null ? $"; {older.Name} (the content before the save) deleted" : $"; {older.Name} (the content before the save, {older.Length} bytes) left for a copy")
                    + (temps.Count + asides.Count > (older == null ? 1 : 2) ? $"; {temps.Count + asides.Count - (older == null ? 1 : 2)} other leftover(s) beside it left alone" : ""));
                return new SaveRecovery { Path = path, From = from.FullName, FromTemp = fromTemp, KeptAside = kept };
            }
            catch (Exception ex)
            {
                log?.Invoke($"save recovery: {System.IO.Path.GetFileName(path ?? "")}: nothing put back: {ex.Message}");
                return null;
            }
        }

        public static async Task WriteAllBytesAtomicAsync(string path, byte[] bytes)
        {
            var directory = Path.GetDirectoryName(path);
            // The temp file has to sit in the same directory as the target, so the replace below is a rename
            // on the same volume and therefore atomic. It exists only for the moment between being written and
            // becoming the target. It is a dot-file and marked hidden and temporary so a sync client (Synology
            // Drive, OneDrive) skips it rather than uploading a file that is about to vanish.
            var tempPath = Path.Combine(string.IsNullOrEmpty(directory) ? "." : directory, $".{Path.GetFileName(path)}.{Guid.NewGuid():N}.tmp");
            RemoveStaleTemps(directory, path);
            var keepTemp = false;
            var started = DateTime.UtcNow;
            // The rename below makes the temp file the target, attributes and all: remember the target's own.
            FileAttributes? previous = null;
            try { if (File.Exists(path)) previous = File.GetAttributes(path); } catch { }
            try
            {
                using (var stream = new FileStream(tempPath, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, FileOptions.Asynchronous))
                {
                    // Not back on the caller's thread: the typography designer, version history and writing statistics
                    // wait for this on the window's thread (GetResult), and a write that completed later needed that
                    // thread to go on - the window hung for good (the user's x280, typing a preset's name).
                    await stream.WriteAsync(bytes, 0, bytes.Length).ConfigureAwait(false);
                    stream.Flush(flushToDisk: true);
                }
                try { File.SetAttributes(tempPath, FileAttributes.Hidden | FileAttributes.Temporary); } catch { }
                try
                {
                    // In the target's place (Replace): the system's replace for a file that is there, so that it keeps
                    // its place on the desktop and what is its own; MoveFileEx with REPLACE_EXISTING, the same-volume
                    // atomic rename, for a new file and where that replace fails; the managed fallbacks for other file
                    // systems. No backup is kept beside the file: File.Replace with one left "~RF….TMP" files a sync
                    // drive uploaded (the system's replace without one deletes it as it ends).
                    Replace(tempPath, path);
                }
                catch (PlatformNotSupportedException)
                {
                    // The file system has no atomic rename at all (some network/virtual file systems); the copy
                    // is the only way to place the content. This is the one path where a non-atomic overwrite is
                    // unavoidable - so the file as it was is copied aside first, and kept with the new content's temp
                    // file when the copy over it fails part way (R05: a cut copy left neither version whole).
                    string before = null;
                    if (File.Exists(path))
                    {
                        before = Path.Combine(string.IsNullOrEmpty(directory) ? "." : directory, $".{Path.GetFileName(path)}.{Guid.NewGuid():N}.before.tmp");
                        File.Copy(path, before);
                    }
                    try
                    {
                        File.Copy(tempPath, path, overwrite: true);
                    }
                    catch
                    {
                        keepTemp = true;
                        throw;
                    }
                    if (before != null) try { File.Delete(before); } catch { }
                }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
                {
                    // A transient lock (an antivirus scan, a sync client briefly holding the file) is the common
                    // recoverable cause; retry the atomic replace a few times.
                    for (var attempt = 0; attempt < 4; attempt++)
                    {
                        await Task.Delay(75).ConfigureAwait(false);
                        try
                        {
                            Replace(tempPath, path);
                            RestoreAttributes(path, previous);
                            return;
                        }
                        catch (IOException) { }
                        catch (UnauthorizedAccessException) { }
                    }
                    // Still locked after the retries. Do NOT overwrite in place with a non-atomic copy that could
                    // leave a partial file — keep the original intact and the finished temp file as a recovery
                    // copy, and report the failure to the caller so it can prompt or retry.
                    keepTemp = true;
                    RemoveOlderRecoveryCopies(path, tempPath, started);
                    throw;
                }
                RestoreAttributes(path, previous);
            }
            finally
            {
                // Delete the temp file unless it is being kept as the recovery copy for a failed atomic replace.
                if (!keepTemp)
                {
                    try { if (File.Exists(tempPath)) File.Delete(tempPath); } catch { }
                }
            }
        }

        /// <summary>
        /// A failed replace's recovery copy kept (<paramref name="kept"/>): the ones earlier failed saves of the file kept
        /// go. The automatic save tries every few seconds, and a file it could not replace (read-only, held by another
        /// program, a sync client's lock) with its folder writable left a new full-size hidden copy each time - about 12 a
        /// minute, 1.4 GB in an hour for a 2 MB document (the audit of 2026-12-23, P1). Each held the document as it was
        /// saved, the newer all the older had and more: the newest alone is the copy to be found. Only while something has
        /// the file's name (a temp beside a name that is free may be the only copy of a save cut off part way: see
        /// RemoveStaleTemps), and not one written since a moment before this save began (another save of the same file,
        /// from another window, under way).
        /// </summary>
        private static void RemoveOlderRecoveryCopies(string path, string kept, DateTime started)
        {
            try
            {
                if (!File.Exists(path) && !Directory.Exists(path)) return;
                foreach (var older in Leftovers(path).Temps)
                    if (!string.Equals(older.FullName, System.IO.Path.GetFullPath(kept), StringComparison.OrdinalIgnoreCase)
                        && older.LastWriteTimeUtc < started - TimeSpan.FromSeconds(2))
                        try { older.Delete(); } catch { }
            }
            catch { }
        }

        /// <summary>
        /// This file's own temp files left by a write that never finished (the app ended, the power went) or kept as the
        /// recovery copy of a failed replace, once they are a week old: they were never cleaned up (R05). Newer ones stay
        /// - a failed save's copy is there to be found. None while the file is not there: its temp may then be the only copy
        /// of its last save (one cut off between the replace's two renames), whatever its age.
        /// </summary>
        private static void RemoveStaleTemps(string directory, string path)
        {
            try
            {
                if (!File.Exists(path)) return;
                var folder = string.IsNullOrEmpty(directory) ? "." : directory;
                foreach (var stale in Directory.EnumerateFiles(folder, $".{Path.GetFileName(path)}.*.tmp"))
                    if (DateTime.UtcNow - File.GetLastWriteTimeUtc(stale) > TimeSpan.FromDays(7))
                        try { File.Delete(stale); } catch { }
            }
            catch { }
        }

        /// <summary>
        /// The saved file gets back the attributes it had, not the temp file's hidden and temporary marks - which the
        /// rename carried over in 1.2.27 to 1.2.30, leaving every file Typedown saved hidden (sync clients skip such
        /// files). A file that carries both marks was left so by those versions and is put right on its next save.
        /// </summary>
        private static void RestoreAttributes(string path, FileAttributes? previous)
        {
            try
            {
                var attributes = previous ?? File.GetAttributes(path);
                if ((attributes & FileAttributes.Temporary) != 0) attributes &= ~(FileAttributes.Hidden | FileAttributes.Temporary);
                File.SetAttributes(path, attributes == 0 ? FileAttributes.Normal : attributes);
            }
            catch { }
        }
    }
}
