using System;

namespace Typedown.Core.Utilities
{
    /// <summary>
    /// Which page of the user guide a reader gets for the interface language. Every page comes as
    /// <c>&lt;prefix&gt;.md</c> (Simplified Chinese, the guide's own language), <c>&lt;prefix&gt;.en.md</c> and, where it has
    /// been translated, <c>&lt;prefix&gt;.&lt;lang&gt;.md</c>: two letters (de, ja, pt), or zh-Hant for Traditional Chinese
    /// (zh-TW, zh-HK, zh-MO, zh-Hant-*). A language with no page of its own gets the English one; Traditional Chinese
    /// without its own gets the Simplified. The guide (user-guide), the edition's supplement (user-guide.edition) and the
    /// phone page (user-guide.phone) are all found so. Kept apart from UserGuide (which needs the app) for the unit tests.
    /// </summary>
    public static class GuidePages
    {
        public static string For(string prefix, string language, Func<string, bool> exists)
        {
            var tag = (language ?? "").Trim().Replace('_', '-').ToLowerInvariant();
            if (tag == "zh" || tag.StartsWith("zh-"))
            {
                var hant = tag.Contains("-hant") || tag.EndsWith("-tw") || tag.EndsWith("-hk") || tag.EndsWith("-mo");
                return hant && exists($"{prefix}.zh-Hant.md") ? $"{prefix}.zh-Hant.md" : $"{prefix}.md";
            }
            var two = tag.Split('-')[0];
            var own = $"{prefix}.{two}.md";
            return two.Length == 2 && two != "en" && exists(own) ? own : $"{prefix}.en.md";
        }
    }
}
