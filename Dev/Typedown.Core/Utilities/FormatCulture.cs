#nullable enable
using System.Collections.Generic;
using System.Globalization;

namespace Typedown.Core.Utilities
{
    /// <summary>
    /// The culture dates and numbers are written in for an interface language. A language without a region ("zh-Hant",
    /// "pt") is a neutral culture, whose formats are some region's default - Hong Kong's day/month/year for zh-Hant -
    /// so it is given the region its translation is written for. Plain .NET, so it is tested on Linux
    /// (Dev/Typedown.Automation.Tests/FormatCultureTests.cs).
    /// </summary>
    public static class FormatCulture
    {
        // The regions the translations are written for, where the neutral culture's default is another one's.
        private static readonly Dictionary<string, string> Regions = new(System.StringComparer.OrdinalIgnoreCase)
        {
            ["zh-Hant"] = "zh-TW",
            ["zh-Hans"] = "zh-CN",
            ["pt"] = "pt-PT",
        };

        public static CultureInfo For(string language)
        {
            var name = Regions.TryGetValue(language, out var region) ? region : language;
            var culture = CultureInfo.GetCultureInfo(name);
            if (!culture.IsNeutralCulture) return culture;
            try { return CultureInfo.CreateSpecificCulture(name); }
            catch (CultureNotFoundException) { return culture; }
        }

        /// <summary>A moment as the interface writes it, in this computer's time: the short date and short time
        /// (2026/12/5 12:21; 12/5/2026 12:21 PM; 05.12.2026 12:21). Pass Locale.Culture: the interface language's way,
        /// not the Windows region's, when a language is chosen ("最近一次连接：12/5/2026 12:21 PM" on a test PC, 2026-12-05).</summary>
        public static string ShortDateTime(System.DateTimeOffset at, CultureInfo culture) => at.ToLocalTime().ToString("g", culture);

        /// <summary>A day as the interface writes it, in this computer's time (2026/1/1; 1/1/2027; 01.01.2027).</summary>
        public static string ShortDate(System.DateTimeOffset at, CultureInfo culture) => at.ToLocalTime().ToString("d", culture);
    }
}
