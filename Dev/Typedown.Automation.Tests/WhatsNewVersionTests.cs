using System;
using System.IO;
using System.Linq;
using Typedown.Core.Services;
using Typedown.Core.Utilities;
using Xunit;

namespace Typedown.Automation.Tests
{
    /// <summary>Typedown.Core WhatsNewVersion: when the first start after an update offers "What's new" - a release
    /// newer in its first three numbers than the version last seen; never on a first start, a trial's fourth number,
    /// a version gone back to, or with the card turned off.</summary>
    public class WhatsNewVersionTests
    {
        private static readonly Version V147 = new(1, 4, 7, 0);

        [Fact]
        public void A_first_start_records_the_version_and_shows_nothing()
        {
            Assert.Equal(WhatsNewAction.Record, WhatsNewVersion.Decide("", V147, usedBefore: false, enabled: true));
            Assert.Equal(WhatsNewAction.Record, WhatsNewVersion.Decide(null!, V147, usedBefore: false, enabled: true));
        }

        [Fact]
        public void An_update_from_a_build_that_kept_no_version_shows_the_card()
        {
            // 1.4.6 had no "What's new": nothing stored, but its settings file had values.
            Assert.Equal(WhatsNewAction.Show, WhatsNewVersion.Decide("", V147, usedBefore: true, enabled: true));
            Assert.Equal(WhatsNewAction.Record, WhatsNewVersion.Decide("", V147, usedBefore: true, enabled: false));
        }

        [Theory]
        [InlineData("1.4.6.2")]
        [InlineData("1.4.6")]
        [InlineData("1.3.9.40")]
        [InlineData("0.9")]
        public void An_update_to_a_newer_release_shows_the_card(string seen)
        {
            Assert.Equal(WhatsNewAction.Show, WhatsNewVersion.Decide(seen, V147, usedBefore: true, enabled: true));
            // Whether the settings had values matters only when nothing is stored.
            Assert.Equal(WhatsNewAction.Show, WhatsNewVersion.Decide(seen, V147, usedBefore: false, enabled: true));
        }

        [Fact]
        public void The_same_version_does_nothing()
        {
            Assert.Equal(WhatsNewAction.None, WhatsNewVersion.Decide("1.4.7.0", V147, true, true));
            Assert.Equal(WhatsNewAction.None, WhatsNewVersion.Decide("1.4.7", V147, true, true));
            Assert.Equal(WhatsNewAction.None, WhatsNewVersion.Decide(" 1.4.7.0 ", V147, true, true));
        }

        [Theory]
        [InlineData("1.4.6.2", 3)]
        [InlineData("1.4.6.3", 2)]
        [InlineData("1.4.6.0", 3)]
        public void A_trial_revision_only_is_recorded_quietly(string seen, int revision)
        {
            Assert.Equal(WhatsNewAction.Record, WhatsNewVersion.Decide(seen, new Version(1, 4, 6, revision), true, true));
        }

        [Fact]
        public void A_version_gone_back_to_is_recorded_without_a_card()
        {
            Assert.Equal(WhatsNewAction.Record, WhatsNewVersion.Decide("1.4.8.0", V147, true, true));
        }

        [Fact]
        public void Turned_off_an_update_is_recorded_without_a_card()
        {
            Assert.Equal(WhatsNewAction.Record, WhatsNewVersion.Decide("1.4.6.2", V147, true, enabled: false));
            // Turned on again later, the release already passed is not offered.
            Assert.Equal(WhatsNewAction.None, WhatsNewVersion.Decide(WhatsNewVersion.Stored(V147), V147, true, enabled: true));
        }

        [Fact]
        public void Something_not_a_version_counts_as_none_stored()
        {
            Assert.Equal(WhatsNewAction.Show, WhatsNewVersion.Decide("garbage", V147, usedBefore: true, enabled: true));
            Assert.Equal(WhatsNewAction.Record, WhatsNewVersion.Decide("garbage", V147, usedBefore: false, enabled: true));
        }

        [Fact]
        public void A_build_with_no_version_of_its_own_does_nothing()
        {
            Assert.Equal(WhatsNewAction.None, WhatsNewVersion.Decide("1.4.6", new Version(0, 0), true, true));
        }

        [Fact]
        public void Stored_with_four_numbers_shown_with_three()
        {
            Assert.Equal("1.4.7.0", WhatsNewVersion.Stored(new Version(1, 4, 7)));
            Assert.Equal("1.4.6.3", WhatsNewVersion.Stored(new Version(1, 4, 6, 3)));
            Assert.Equal("1.4.7", WhatsNewVersion.Release(new Version(1, 4, 7, 5)).ToString(3));
        }

        /// <summary>The documents ship in Simplified Chinese and English: Chinese for every Chinese interface (no Traditional
        /// one), English for the rest; an edition's own, where it has them, picked alike.</summary>
        [Theory]
        [InlineData("zh-CN", "whats-new.md")]
        [InlineData("zh-TW", "whats-new.md")]
        [InlineData("en-US", "whats-new.en.md")]
        [InlineData("de-DE", "whats-new.en.md")]
        [InlineData("ja", "whats-new.en.md")]
        public void The_document_is_chinese_or_english(string language, string expected)
        {
            bool exists(string n) => n is "whats-new.md" or "whats-new.en.md";
            Assert.Equal(expected, GuidePages.For("whats-new", language, exists));
        }

        [Fact]
        public void Both_documents_are_in_docs_and_say_this_release()
        {
            var docs = Path.Combine(RepoRoot(), "docs");
            foreach (var name in new[] { "whats-new.md", "whats-new.en.md" })
            {
                var path = Path.Combine(docs, name);
                Assert.True(File.Exists(path), name + " ships");
                var title = File.ReadLines(path).First().TrimStart('﻿');
                Assert.StartsWith("# ", title);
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
