using System;
using Typedown.Core.Utilities;
using Xunit;

namespace Typedown.Automation.Tests
{
    /// <summary>Typedown.Core FormatCulture: an interface language's dates in the region its translation is written for.</summary>
    public class FormatCultureTests
    {
        private static readonly DateTime Day = new(2026, 10, 24);

        [Fact]
        public void Traditional_Chinese_writes_dates_as_Taiwan_does_year_first()
        {
            // Not Hong Kong's "24/10/2026", the neutral zh-Hant's default.
            Assert.Equal("2026/10/24", Day.ToString("d", FormatCulture.For("zh-Hant")));
            Assert.Equal("2026/10/24", Day.ToString("d", FormatCulture.For("zh-Hans")));
        }

        [Fact]
        public void A_language_without_a_region_gets_the_one_its_translation_is_for()
        {
            // The neutral culture's formats are whichever region's its data has as the default, and they differ between
            // Windows and Linux: Windows wrote Hong Kong's 24/10/2026 for zh-Hant. The region is chosen, not left to it.
            Assert.Equal("zh-TW", FormatCulture.For("zh-Hant").Name);
            Assert.Equal("zh-CN", FormatCulture.For("zh-Hans").Name);
            Assert.Equal("pt-PT", FormatCulture.For("pt").Name);
            Assert.False(FormatCulture.For("de").IsNeutralCulture);
        }

        [Fact]
        public void A_language_with_its_region_or_a_plain_one_keeps_its_own()
        {
            Assert.Equal("10/24/2026", Day.ToString("d", FormatCulture.For("en-US")));
            Assert.Equal("24.10.2026", Day.ToString("d", FormatCulture.For("de")));
            Assert.Equal("24/10/2026", Day.ToString("d", FormatCulture.For("pt")));
            Assert.Equal("2026/10/24", Day.ToString("d", FormatCulture.For("ja")));
        }

        // Phone reading's "last connected" and the allowance's end (2026-12-05, a test PC: an interface in Chinese wrote
        // "12/5/2026 12:21 PM", the Windows region's way): in the interface language's way, short date and short time.
        private static readonly DateTimeOffset Moment = new(new DateTime(2026, 12, 5, 12, 21, 0, DateTimeKind.Unspecified),
            TimeZoneInfo.Local.GetUtcOffset(new DateTime(2026, 12, 5, 12, 21, 0)));

        [Theory]
        [InlineData("zh-Hans", "2026/12/5", "12:21")]
        [InlineData("en", "12/5/2026", "12:21")]
        [InlineData("de", "05.12.2026", "12:21")]
        [InlineData("ja", "2026/12/05", "12:21")]
        public void A_moment_is_written_in_the_interface_language_short_date_and_short_time(string language, string day, string time)
        {
            var text = FormatCulture.ShortDateTime(Moment, FormatCulture.For(language));
            Assert.StartsWith(day + " ", text);
            Assert.Contains(time, text);
            // English says which half of the day; the others count 24 hours.
            Assert.Equal(language == "en", text.Contains("PM"));
        }

        [Theory]
        [InlineData("zh-Hans", "2026/12/5")]
        [InlineData("en", "12/5/2026")]
        [InlineData("de", "05.12.2026")]
        [InlineData("ja", "2026/12/05")]
        public void A_day_is_written_in_the_interface_language(string language, string day)
        {
            Assert.Equal(day, FormatCulture.ShortDate(Moment, FormatCulture.For(language)));
        }

        [Fact]
        public void A_moment_is_written_in_this_computers_time()
        {
            // The relay's times are UTC: shown as the clock here says them.
            var utc = Moment.ToUniversalTime();
            Assert.Equal(FormatCulture.ShortDateTime(Moment, FormatCulture.For("de")), FormatCulture.ShortDateTime(utc, FormatCulture.For("de")));
        }
    }
}
