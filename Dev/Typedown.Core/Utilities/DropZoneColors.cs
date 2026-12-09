using System;

namespace Typedown.Core.Utilities
{
    /// <summary>A colour without its alpha, for the drop areas' sums (no WinUI here: tested on its own).</summary>
    public readonly record struct Rgb(byte R, byte G, byte B)
    {
        public static Rgb Parse(string hex)
        {
            var h = hex.TrimStart('#');
            if (h.Length == 8) h = h[2..];
            return new Rgb(Convert.ToByte(h[..2], 16), Convert.ToByte(h[2..4], 16), Convert.ToByte(h[4..6], 16));
        }

        public override string ToString() => $"#{R:X2}{G:X2}{B:X2}";
    }

    /// <summary>
    /// The colours of the drop areas shown while files are dragged over the editing area (Mobile.SendDropZones), from the
    /// theme's accent and page: the fills a tint of the accent over the page, the borders the accent, the words what reads.
    /// </summary>
    public static class DropZoneColors
    {
        /// <summary>How much of the accent is in an area's fill: the one under the pointer a light tint, the other barely one.</summary>
        public const double LitShare = 0.14, IdleShare = 0.04;

        public sealed record Set(Rgb Border, Rgb IdleBorder, Rgb LitFill, Rgb IdleFill);

        /// <summary>The page with this share of the colour in it.</summary>
        public static Rgb Tint(Rgb page, Rgb color, double share)
        {
            byte Mix(byte p, byte a) => (byte)Math.Round(p + (a - p) * share);
            return new Rgb(Mix(page.R, color.R), Mix(page.G, color.G), Mix(page.B, color.B));
        }

        public static double Luminance(Rgb c)
        {
            static double Channel(byte v) { var x = v / 255.0; return x <= 0.03928 ? x / 12.92 : Math.Pow((x + 0.055) / 1.055, 2.4); }
            return 0.2126 * Channel(c.R) + 0.7152 * Channel(c.G) + 0.0722 * Channel(c.B);
        }

        public static double Contrast(Rgb a, Rgb b)
        {
            var (x, y) = (Luminance(a), Luminance(b));
            return (Math.Max(x, y) + 0.05) / (Math.Min(x, y) + 0.05);
        }

        /// <summary>The lit area's border against the page at least (WCAG's minimum for what is not text), the other's.</summary>
        public const double BorderContrast = 3, IdleBorderContrast = 1.5;

        /// <summary>
        /// The areas' colours for a theme's accent on its page. The accent is the lit border as it is when it is seen there;
        /// one too close to the page (a theme whose accent all but is its page) is made darker on a light page, lighter on a
        /// dark one, step by step until it is - and the fills are tints of that, so the lit area stays told from the other.
        /// The other's border is the accent half faded into the page, made seen the same way to a lower mark.
        /// </summary>
        public static Set For(Rgb accent, Rgb page)
        {
            var border = Seen(accent, page, BorderContrast);
            return new(border, Seen(Tint(page, border, 0.5), page, IdleBorderContrast), Tint(page, border, LitShare), Tint(page, border, IdleShare));
        }

        /// <summary>The colour, or the nearest one darker (a light page) or lighter (a dark page) that reads at
        /// <paramref name="target"/> to 1 against the page.</summary>
        public static Rgb Seen(Rgb color, Rgb page, double target)
        {
            if (Contrast(color, page) >= target) return color;
            // Towards whichever of black and white stands further from the page.
            var darker = Contrast(new Rgb(0, 0, 0), page) >= Contrast(new Rgb(255, 255, 255), page);
            var end = darker ? new Rgb(0, 0, 0) : new Rgb(255, 255, 255);
            for (var step = 1; step <= 20; step++)
            {
                var moved = Tint(color, end, step * 0.05);
                if (Contrast(moved, page) >= target) return moved;
            }
            return end;
        }
    }
}
