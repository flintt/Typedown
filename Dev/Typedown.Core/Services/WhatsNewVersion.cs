using System;

namespace Typedown.Core.Services
{
    /// <summary>What to do about "What's new" at a start (<see cref="WhatsNewVersion.Decide"/>).</summary>
    public enum WhatsNewAction
    {
        /// <summary>Nothing: the version seen is this one (or only its fourth number differs, and it is kept as it was).</summary>
        None,
        /// <summary>This version written down as seen, no card: a first start ever, a version gone back to, the card turned off.</summary>
        Record,
        /// <summary>The card shown, and this version written down as seen.</summary>
        Show,
    }

    /// <summary>
    /// The first start after an update says what is new (Services.WhatsNew): the version last seen is kept in the settings
    /// (Settings.json, the Windows user's own), and a start whose first three numbers are newer than it offers the
    /// "What's new" document in a card. Only the first three: a trial build differs in the fourth (1.4.6.2 to 1.4.6.3)
    /// and has the same release's document. Kept apart from the app for the unit tests.
    /// </summary>
    public static class WhatsNewVersion
    {
        /// <param name="seen">The version last seen as stored ("" or null: none stored yet).</param>
        /// <param name="current">This build's version.</param>
        /// <param name="usedBefore">Nothing stored, but the app was used before (its settings file had values at the start):
        /// an update from a build without "What's new", not a first start.</param>
        /// <param name="enabled">Settings > About has the card on.</param>
        public static WhatsNewAction Decide(string seen, Version current, bool usedBefore, bool enabled)
        {
            if (current == null || current.Major == 0 && current.Minor == 0) return WhatsNewAction.None;
            var before = Parse(seen);
            if (before == null)
                return usedBefore && enabled ? WhatsNewAction.Show : WhatsNewAction.Record;
            var compared = Release(current).CompareTo(Release(before));
            if (compared == 0)
                // The same release: a trial's fourth number kept up with, quietly.
                return Pad(current) == Pad(before) ? WhatsNewAction.None : WhatsNewAction.Record;
            if (compared < 0 || !enabled) return WhatsNewAction.Record;
            return WhatsNewAction.Show;
        }

        /// <summary>A stored version read ("1.4.6", "1.4.6.2"); null when there is none or it is not one.</summary>
        public static Version Parse(string text) =>
            !string.IsNullOrWhiteSpace(text) && Version.TryParse(text.Trim(), out var v) ? v : null;

        /// <summary>The release a version belongs to: its first three numbers.</summary>
        public static Version Release(Version v) => new(v.Major, v.Minor, Math.Max(v.Build, 0));

        /// <summary>The version as stored: all four numbers.</summary>
        public static string Stored(Version v) => Pad(v).ToString(4);

        private static Version Pad(Version v) => new(v.Major, v.Minor, Math.Max(v.Build, 0), Math.Max(v.Revision, 0));
    }
}
