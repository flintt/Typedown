using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace Typedown.Core.Utilities
{
    /// <summary>
    /// The user guide Help > User guide opens, in the interface's language where it has been translated
    /// (docs/user-guide.&lt;lang&gt;.md: Simplified Chinese, Traditional Chinese, English and the languages of the phone
    /// page; GuidePages picks it, English for the others). It ships beside the
    /// app (Resources\Guide, a read-only folder in the installed and Store builds), so a copy is opened from the app's own
    /// data folder: an edit to it cannot fail for want of rights, nor change what the next opening shows. The copy names
    /// the edition (Typeleaf) where the text says Typedown, as the installer's copy of the documents does. An edition
    /// with features of its own ships a supplement beside the guide (user-guide.edition.md, .en.md, .&lt;lang&gt;.md, picked
    /// as the guide is, the English one where its language has none), added at the end of the copy.
    /// </summary>
    public static class UserGuide
    {
        public static string Prepare(string language)
        {
            var shipped = Path.Combine(AppContext.BaseDirectory, "Resources", "Guide");
            bool exists(string name) => File.Exists(Path.Combine(shipped, name));
            var file = GuidePages.For("user-guide", language, exists);
            var source = Path.Combine(shipped, file);
            var text = File.ReadAllText(source);
            var supplement = Path.Combine(shipped, GuidePages.For("user-guide.edition", language, exists));
            if (File.Exists(supplement)) text = text.TrimEnd() + "\n\n" + File.ReadAllText(supplement).Trim() + "\n";
            text = Branded(text);
            var folder = Path.Combine(Config.LocalAppDataFolder, "guide");
            Directory.CreateDirectory(folder);
            var target = Path.Combine(folder, file);
            File.WriteAllText(target, text);
            // The pages the guide links to that ship beside it ([…](user-guide.edition.word-export.md)) go with the copy:
            // a link the reader followed opened nothing.
            foreach (Match link in Regex.Matches(text, @"\]\(([\w.-]+\.md)\)"))
            {
                var page = Path.Combine(Path.GetDirectoryName(source), link.Groups[1].Value);
                if (File.Exists(page)) File.WriteAllText(Path.Combine(folder, link.Groups[1].Value), Branded(File.ReadAllText(page)));
            }
            return target;
        }

        /// <summary>A guide page shipped beside the guide, copied as the guide is: the app's name where it says Typedown.</summary>
        public static void CopyBranded(string source, string target) => File.WriteAllText(target, Branded(File.ReadAllText(source)));

        // The edition's name where the text says Typedown, as the installer's copy of the documents does.
        private static string Branded(string text)
        {
            if (Typedown.Automation.Brand.Name == "Typedown") return text; // brand-ok: the name the guide is written with
            text = text.Replace("typedownctl", Typedown.Automation.Brand.CliName); // brand-ok
            text = text.Replace("TYPEDOWNCTL_", Typedown.Automation.Brand.CliName.ToUpperInvariant() + "_"); // brand-ok: its environment variables
            return Regex.Replace(text, @"(?<![\w/\\.-])Typedown(?![-_.]\w|\w)", Typedown.Automation.Brand.Name); // brand-ok
        }

        /// <summary>The interface's language now: the one chosen in the settings, else the system's first. Not the one the
        /// app started with (Locale.AppliedLanguage): switched to English in the settings on a Chinese system, Help >
        /// User guide and the phone guide opened in Chinese (the user, 2026-12-03).</summary>
        public static string InterfaceLanguage() =>
            !string.IsNullOrEmpty(Locale.ElementLanguage) ? Locale.ElementLanguage
            : !string.IsNullOrEmpty(Locale.AppliedLanguage) ? Locale.AppliedLanguage
            : Windows.Globalization.ApplicationLanguages.Languages.FirstOrDefault() ?? "en";
    }
}
