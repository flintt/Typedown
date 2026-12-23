using System;
using System.IO;
using System.Text.RegularExpressions;

namespace Typedown.Core.Utilities
{
    /// <summary>
    /// The temporary files that hold a document's or a script's content: the print preview's and the PDF export's page
    /// (our data folder's "temp"), an upload script (it may hold an API token) and a picture on its way up (%TEMP%). Each
    /// is deleted after use; one left by a crash or a kill part way stayed for good (the audit of 2026-12-23, L13), so what
    /// is older than <see cref="MaxAge"/> is deleted at start.
    /// </summary>
    public static class TempFiles
    {
        public static readonly TimeSpan MaxAge = TimeSpan.FromDays(1);

        // Ours by name only: "upload-script-<32 hex>.ps1", "image-upload-<32 hex>" (PowerShellService, ImageAction.Upload).
        private static readonly Regex ScriptName = new("^upload-script-[0-9a-f]{32}\\.ps1$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        private static readonly Regex PictureFolder = new("^image-upload-[0-9a-f]{32}$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        /// <summary>
        /// Deletes what is older than <paramref name="maxAge"/> (by last write): every file in <paramref name="ownFolder"/>
        /// (ours alone), and in <paramref name="systemTemp"/> only the upload scripts and picture folders named as ours.
        /// Nothing else there is touched, nor anything newer (a print preview open now). Returns how many went.
        /// </summary>
        public static int Sweep(string ownFolder, string systemTemp, DateTime nowUtc, TimeSpan maxAge)
        {
            var removed = 0;
            bool Old(FileSystemInfo item) => nowUtc - item.LastWriteTimeUtc > maxAge;
            if (!string.IsNullOrEmpty(ownFolder) && Directory.Exists(ownFolder))
            {
                foreach (var file in Safe(() => new DirectoryInfo(ownFolder).GetFiles()))
                    if (Old(file) && Delete(() => file.Delete())) removed++;
            }
            if (!string.IsNullOrEmpty(systemTemp) && Directory.Exists(systemTemp))
            {
                var temp = new DirectoryInfo(systemTemp);
                foreach (var file in Safe(() => temp.GetFiles("upload-script-*.ps1")))
                    if (ScriptName.IsMatch(file.Name) && Old(file) && Delete(() => file.Delete())) removed++;
                foreach (var folder in Safe(() => temp.GetDirectories("image-upload-*")))
                    if (PictureFolder.IsMatch(folder.Name) && Old(folder) && Delete(() => folder.Delete(true))) removed++;
            }
            return removed;
        }

        private static T[] Safe<T>(Func<T[]> list)
        {
            try { return list(); } catch (Exception) { return Array.Empty<T>(); }
        }

        private static bool Delete(Action delete)
        {
            try { delete(); return true; } catch (Exception) { return false; }
        }
    }
}
