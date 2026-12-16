using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Typedown.Core.Utilities;
using Xunit;

namespace Typedown.Automation.Tests
{
    /// <summary>Typedown.Core GuidePages: the page of the user guide Help > User guide (and the phone guide) opens for the
    /// interface language - its own translation, Traditional and Simplified Chinese apart, English for the rest.</summary>
    public class GuidePagesTests
    {
        // A shipped Resources\Guide with the guide in English, Simplified and Traditional Chinese, German and Japanese,
        // and the edition's supplement in English, Simplified Chinese and German only.
        private static readonly string[] Shipped =
        {
            "user-guide.md", "user-guide.en.md", "user-guide.zh-Hant.md", "user-guide.de.md", "user-guide.ja.md",
            "user-guide.edition.md", "user-guide.edition.en.md", "user-guide.edition.de.md",
        };
        private static bool Exists(string name) => Shipped.Contains(name);

        [Theory]
        [InlineData("zh-Hans", "user-guide.md")]
        [InlineData("zh-CN", "user-guide.md")]
        [InlineData("zh", "user-guide.md")]
        [InlineData("zh-Hans-CN", "user-guide.md")]
        [InlineData("zh-Hant", "user-guide.zh-Hant.md")]
        [InlineData("zh-TW", "user-guide.zh-Hant.md")]
        [InlineData("zh-HK", "user-guide.zh-Hant.md")]
        [InlineData("zh-MO", "user-guide.zh-Hant.md")]
        [InlineData("zh-Hant-TW", "user-guide.zh-Hant.md")]
        [InlineData("de", "user-guide.de.md")]
        [InlineData("de-DE", "user-guide.de.md")]
        [InlineData("de-AT", "user-guide.de.md")]
        [InlineData("DE-ch", "user-guide.de.md")]
        [InlineData("de_DE", "user-guide.de.md")]
        [InlineData("ja-JP", "user-guide.ja.md")]
        [InlineData("en-US", "user-guide.en.md")]
        [InlineData("en-GB", "user-guide.en.md")]
        [InlineData("fr-FR", "user-guide.en.md")] // no French page in this folder
        [InlineData("fil-PH", "user-guide.en.md")] // three letters: no page is named so
        [InlineData("", "user-guide.en.md")]
        [InlineData(null, "user-guide.en.md")]
        public void The_guide_is_the_languages_own_else_english(string? language, string expected)
        {
            Assert.Equal(expected, GuidePages.For("user-guide", language!, Exists));
        }

        [Theory]
        [InlineData("zh-CN", "user-guide.edition.md")]
        [InlineData("zh-TW", "user-guide.edition.md")] // no Traditional Chinese supplement: the Simplified one
        [InlineData("de-DE", "user-guide.edition.de.md")]
        [InlineData("ja-JP", "user-guide.edition.en.md")] // a Japanese guide, the English supplement after it
        [InlineData("en-US", "user-guide.edition.en.md")]
        public void The_supplement_is_picked_alike_and_falls_back_on_its_own(string language, string expected)
        {
            Assert.Equal(expected, GuidePages.For("user-guide.edition", language, Exists));
        }

        [Fact]
        public void The_phone_page_is_picked_alike()
        {
            bool phone(string n) => n is "user-guide.phone.md" or "user-guide.phone.en.md" or "user-guide.phone.ko.md";
            Assert.Equal("user-guide.phone.ko.md", GuidePages.For("user-guide.phone", "ko-KR", phone));
            Assert.Equal("user-guide.phone.md", GuidePages.For("user-guide.phone", "zh-TW", phone));
            Assert.Equal("user-guide.phone.en.md", GuidePages.For("user-guide.phone", "pt-BR", phone));
        }

        /// <summary>Every translation in docs/ is reached by its own language: a page named so that no interface
        /// language picks it (user-guide.pt-BR.md, user-guide.zh-TW.md) would ship and never open.</summary>
        [Fact]
        public void Every_translation_in_docs_is_opened_by_its_language()
        {
            var docs = Path.Combine(RepoRoot(), "docs");
            bool exists(string n) => File.Exists(Path.Combine(docs, n));
            var pages = Directory.GetFiles(docs, "user-guide*.md").Select(Path.GetFileName).ToList();
            var translations = pages
                .Select(n => Regex.Match(n!, @"^(user-guide(?:\.edition|\.phone)?)\.([A-Za-z-]+)\.md$"))
                .Where(m => m.Success && m.Groups[2].Value is not ("word-export" or "phone" or "edition"))
                .ToList();
            Assert.Contains(translations, m => m.Groups[1].Value == "user-guide" && m.Groups[2].Value == "de");
            foreach (var m in translations)
            {
                var prefix = m.Groups[1].Value;
                var tag = m.Groups[2].Value;
                var language = tag == "zh-Hant" ? "zh-TW" : tag + "-XX";
                Assert.Equal(m.Value, GuidePages.For(prefix, language, exists));
            }
        }

        private static string RepoRoot()
        {
            var dir = AppContext.BaseDirectory;
            while (dir != null && !File.Exists(Path.Combine(dir, "docs", "automation-api-spec.md"))) dir = Path.GetDirectoryName(dir);
            return dir ?? throw new InvalidOperationException("the repository root was not found above " + AppContext.BaseDirectory);
        }
    }
}
