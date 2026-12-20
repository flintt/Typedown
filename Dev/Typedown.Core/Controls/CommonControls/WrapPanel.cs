using System;
using Windows.Foundation;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Typedown.Core.Controls
{
    /// <summary>
    /// Its children side by side, each at its own width, going on in a new row where the row is full: a line of links that
    /// wraps in a narrow window (WinUI has no wrap panel; VariableSizedWrapGrid gives every child the same cell).
    /// </summary>
    public sealed class WrapPanel : Panel
    {
        public double HorizontalSpacing { get; set; }

        public double VerticalSpacing { get; set; }

        protected override Size MeasureOverride(Size availableSize)
        {
            double x = 0, rowHeight = 0, width = 0, height = 0;
            foreach (var child in Children)
            {
                child.Measure(new Size(availableSize.Width, double.PositiveInfinity));
                var size = child.DesiredSize;
                if (size.Width == 0 && size.Height == 0) continue;
                if (x > 0 && x + size.Width > availableSize.Width)
                {
                    height += rowHeight + VerticalSpacing;
                    x = 0;
                    rowHeight = 0;
                }
                x += size.Width + HorizontalSpacing;
                rowHeight = Math.Max(rowHeight, size.Height);
                width = Math.Max(width, x - HorizontalSpacing);
            }
            return new Size(width, height + rowHeight);
        }

        protected override Size ArrangeOverride(Size finalSize)
        {
            double x = 0, y = 0, rowHeight = 0;
            foreach (var child in Children)
            {
                var size = child.DesiredSize;
                if (size.Width == 0 && size.Height == 0)
                {
                    child.Arrange(new Rect(0, 0, 0, 0));
                    continue;
                }
                if (x > 0 && x + size.Width > finalSize.Width)
                {
                    y += rowHeight + VerticalSpacing;
                    x = 0;
                    rowHeight = 0;
                }
                child.Arrange(new Rect(x, y, size.Width, size.Height));
                x += size.Width + HorizontalSpacing;
                rowHeight = Math.Max(rowHeight, size.Height);
            }
            return finalSize;
        }
    }
}
