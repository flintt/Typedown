using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Typedown.Core.Utilities
{
    /// <summary>
    /// The Shell's file operations (move, copy, delete) off the window's thread. A move in the side bar called
    /// SHFileOperation on the window's thread with no window to own its questions: with a file of the same name in the
    /// folder, Windows' "Replace or Skip" question could open behind the window, and the window waited on it - it looked
    /// hung and was killed (B11, a store review). Now the operation runs on a thread of its own (STA, as the Shell's
    /// dialogs want) and its questions are owned by the window, so they come in front of it and the window is not held.
    /// </summary>
    public static class ShellFileJob
    {
        /// <summary>
        /// The paths as SHFileOperation takes them: each ended by a null; the marshaller adds the last null of the list.
        /// </summary>
        public static string PathList(IEnumerable<string> paths)
        {
            var list = "";
            foreach (var path in paths)
                if (!string.IsNullOrEmpty(path)) list += path + "\0";
            return list;
        }

        /// <summary>
        /// <paramref name="work"/> on a thread of its own (STA on Windows), its result or its exception handed back; what
        /// awaits it goes on where it was (the window's thread for a page's handler).
        /// </summary>
        public static Task<T> RunAsync<T>(Func<T> work, string name = "shell file operation")
        {
            var done = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
            var thread = new Thread(() =>
            {
                try { done.SetResult(work()); }
                catch (Exception ex) { done.SetException(ex); }
            })
            {
                IsBackground = true,
                Name = name,
            };
            if (OperatingSystem.IsWindows()) thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            return done.Task;
        }

        /// <summary>
        /// What a move into <paramref name="folder"/> did: each path gone from where it was and there under its name, as
        /// (from, to). One skipped at Windows' question (or not moved) is left out.
        /// </summary>
        public static IReadOnlyList<(string From, string To)> Moved(IEnumerable<string> sources, string folder, Func<string, bool> exists)
        {
            var moved = new List<(string, string)>();
            foreach (var from in sources.Where(s => !string.IsNullOrEmpty(s)))
            {
                var to = Path.Combine(folder, Path.GetFileName(from.TrimEnd('\\', '/')));
                if (!exists(from) && exists(to)) moved.Add((from, to));
            }
            return moved;
        }
    }
}
