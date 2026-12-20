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

        // Row by row: each child as high as its row, so one shorter than the rest (a dot between links) sits where its
        // VerticalAlignment puts it, not at the row's top.
        protected override Size ArrangeOverride(Size finalSize)
        {
            double y = 0;
            var row = new System.Collections.Generic.List<UIElement>();
            double x = 0, rowHeight = 0;
            void Place()
            {
                double left = 0;
                foreach (var child in row)
                {
                    child.Arrange(new Rect(left, y, child.DesiredSize.Width, rowHeight));
                    left += child.DesiredSize.Width + HorizontalSpacing;
                }
                if (row.Count > 0) y += rowHeight + VerticalSpacing;
                row.Clear();
                x = 0;
                rowHeight = 0;
            }
            foreach (var child in Children)
            {
                var size = child.DesiredSize;
                if (size.Width == 0 && size.Height == 0)
                {
                    child.Arrange(new Rect(0, 0, 0, 0));
                    continue;
                }
                if (x > 0 && x + size.Width > finalSize.Width) Place();
                row.Add(child);
                x += size.Width + HorizontalSpacing;
                rowHeight = Math.Max(rowHeight, size.Height);
            }
            Place();
            return finalSize;
        }
    }
}
