#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Typedown.Core.Utilities
{
    /// <summary>
    /// The files of a folder matching a pattern, each read and parsed once and again only when it changed (its time or its
    /// size on disk): a look-up lists the folder (no file opened) and reuses what it read before. The custom themes were
    /// all read and parsed again on every look-up, a few dozen times as a window opened with a custom theme chosen (the
    /// audit of 2026-12-23, P24).
    /// </summary>
    public sealed class FileParseCache<T> where T : class
    {
        private readonly Func<string, string, T> parse;
        private readonly Dictionary<string, (DateTime Written, long Length, T Value, string Text)> files = new(StringComparer.OrdinalIgnoreCase);

        private readonly string? countAs;

        /// <param name="parse">The file's path and its text to what is kept; it may throw (the file is left out, and tried again next time).</param>
        /// <param name="countAs">The name each read is counted by in <see cref="WorkCount"/>, if any.</param>
        public FileParseCache(Func<string, string, T> parse, string? countAs = null)
        {
            this.parse = parse;
            this.countAs = countAs;
        }

        /// <summary>Files read since made (the tests, test.work.counts).</summary>
        public int Reads { get; private set; }

        /// <summary>What went wrong with a file, for the log.</summary>
        public Action<string, Exception>? Failed { get; set; }

        /// <summary>The folder's files matching <paramref name="pattern"/>, by path, each with its text: read only when new or changed.</summary>
        public List<(T Value, string Text)> Collect(string folder, string pattern)
        {
            var found = new List<(T, string)>();
            if (!Directory.Exists(folder)) return found;
            lock (files)
            {
                var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var info in new DirectoryInfo(folder).EnumerateFiles(pattern).OrderBy(x => x.FullName, StringComparer.Ordinal))
                {
                    var path = info.FullName;
                    seen.Add(path);
                    if (files.TryGetValue(path, out var kept) && kept.Written == info.LastWriteTimeUtc && kept.Length == info.Length)
                    {
                        found.Add((kept.Value, kept.Text));
                        continue;
                    }
                    try
                    {
                        Reads++;
                        if (countAs != null) WorkCount.Add(countAs);
                        var text = File.ReadAllText(path);
                        var value = parse(path, text);
                        files[path] = (info.LastWriteTimeUtc, info.Length, value, text);
                        found.Add((value, text));
                    }
                    catch (Exception ex)
                    {
                        files.Remove(path);
                        Failed?.Invoke(path, ex);
                    }
                }
                // The files of this folder that are gone are forgotten.
                var prefix = Path.GetFullPath(folder).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
                foreach (var gone in files.Keys.Where(k => k.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) && !seen.Contains(k)
                             && k.IndexOf(Path.DirectorySeparatorChar, prefix.Length) < 0).ToList())
                    files.Remove(gone);
            }
            return found;
        }

        /// <summary>Everything forgotten: the next look-up reads every file again (View > Theme's Reload).</summary>
        public void Clear()
        {
            lock (files) files.Clear();
        }
    }
}
