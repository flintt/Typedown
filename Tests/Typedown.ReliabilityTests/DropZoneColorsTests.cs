using Microsoft.VisualStudio.TestTools.UnitTesting;
using Typedown.Core.Utilities;

namespace Typedown.ReliabilityTests
{
    /// <summary>
    /// The drop areas' colours (DropZoneColors): a tint of the theme's accent over its page, and borders that are seen - the
    /// lit one at 3 to 1 against the page at least (WCAG's minimum for what is not text), the other at 1.5 to 1 - even when
    /// a theme's accent is close to its page (the user, 2026-12-09: guard against a theme whose accent all but vanishes).
    /// </summary>
    [TestClass]
    public class DropZoneColorsTests
    {
        static (Rgb Accent, Rgb Page)[] Themes =>
        [
            (Rgb.Parse("#0078D7"), Rgb.Parse("#F9F9F9")), (Rgb.Parse("#0078D7"), Rgb.Parse("#282828")),
            (Rgb.Parse("#A1683A"), Rgb.Parse("#F4ECD8")), (Rgb.Parse("#BD93F9"), Rgb.Parse("#282A36")),
            // An accent all but the page's own: light, dark, and black on black.
            (Rgb.Parse("#EDEDED"), Rgb.Parse("#F4F4F4")), (Rgb.Parse("#303030"), Rgb.Parse("#282828")),
            (Rgb.Parse("#000000"), Rgb.Parse("#000000")), (Rgb.Parse("#FFFFFF"), Rgb.Parse("#FFFFFF")),
        ];

        [TestMethod]
        public void TheLitBorderIsSeenOnThePageWhateverTheAccent()
        {
            foreach (var (accent, page) in Themes)
            {
                var set = DropZoneColors.For(accent, page);
                Assert.IsTrue(DropZoneColors.Contrast(set.Border, page) >= 3, $"{accent} on {page}: the lit border {set.Border} at {DropZoneColors.Contrast(set.Border, page):0.00}");
                Assert.IsTrue(DropZoneColors.Contrast(set.IdleBorder, page) >= 1.5, $"{accent} on {page}: the other border {set.IdleBorder} at {DropZoneColors.Contrast(set.IdleBorder, page):0.00}");
            }
        }

        [TestMethod]
        public void TheFillsAreTintsOfTheBorderColourTheLitOneSeen()
        {
            foreach (var (accent, page) in Themes)
            {
                var set = DropZoneColors.For(accent, page);
                Assert.AreEqual(DropZoneColors.Tint(page, set.Border, DropZoneColors.LitShare), set.LitFill, $"{accent} on {page}: the lit fill comes from the border's colour");
                Assert.AreEqual(DropZoneColors.Tint(page, set.Border, DropZoneColors.IdleShare), set.IdleFill);
                // A light tint: never the accent itself, and not far from the page.
                Assert.IsTrue(DropZoneColors.Contrast(set.LitFill, page) < 1.6, $"{accent} on {page}: the lit fill {set.LitFill} stays a tint");
                Assert.AreNotEqual(set.LitFill, set.IdleFill, $"{accent} on {page}: the lit area is told from the other");
            }
        }

        [TestMethod]
        public void AnAccentThatIsSeenIsKeptAsItIs()
        {
            // Dracula's purple on its page, Sepia's brown: nothing to change.
            Assert.AreEqual(Rgb.Parse("#BD93F9"), DropZoneColors.For(Rgb.Parse("#BD93F9"), Rgb.Parse("#282A36")).Border);
            Assert.AreEqual(Rgb.Parse("#A1683A"), DropZoneColors.For(Rgb.Parse("#A1683A"), Rgb.Parse("#F4ECD8")).Border);
        }

        [TestMethod]
        public void ADarkerBorderOnALightPageALighterOneOnADarkPage()
        {
            var light = DropZoneColors.For(Rgb.Parse("#EDEDED"), Rgb.Parse("#F4F4F4")).Border;
            Assert.IsTrue(DropZoneColors.Luminance(light) < DropZoneColors.Luminance(Rgb.Parse("#EDEDED")), "darkened on a light page: " + light);
            var dark = DropZoneColors.For(Rgb.Parse("#303030"), Rgb.Parse("#282828")).Border;
            Assert.IsTrue(DropZoneColors.Luminance(dark) > DropZoneColors.Luminance(Rgb.Parse("#303030")), "lightened on a dark page: " + dark);
        }
    }
}
