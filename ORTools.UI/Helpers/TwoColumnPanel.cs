using System;
using System.Windows;
using System.Windows.Controls;

namespace ORTools.UI.Helpers;

/// <summary>
/// Arranges children into two equal-width columns where each item keeps its own natural
/// DesiredSize.Height rather than stretching every row/card to match the tallest item.
/// </summary>
public class TwoColumnPanel : Panel
{
    protected override Size MeasureOverride(Size availableSize)
    {
        int count = InternalChildren.Count;
        if (count == 0)
            return new Size(0, 0);

        bool hasFiniteWidth = !double.IsInfinity(availableSize.Width) && availableSize.Width > 0;
        double colWidth = hasFiniteWidth ? availableSize.Width / 2.0 : double.PositiveInfinity;

        double col0Height = 0;
        double col1Height = 0;
        double maxChildWidth = 0;

        for (int i = 0; i < count; i++)
        {
            UIElement child = InternalChildren[i];
            child.Measure(new Size(colWidth, double.PositiveInfinity));
            Size desired = child.DesiredSize;
            if (desired.Width > maxChildWidth)
                maxChildWidth = desired.Width;

            if (col0Height <= col1Height)
                col0Height += desired.Height;
            else
                col1Height += desired.Height;
        }

        double totalWidth = hasFiniteWidth ? availableSize.Width : maxChildWidth * 2.0;
        double totalHeight = Math.Max(col0Height, col1Height);
        return new Size(totalWidth, totalHeight);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        int count = InternalChildren.Count;
        if (count == 0)
            return finalSize;

        double colWidth = finalSize.Width / 2.0;
        double col0Y = 0;
        double col1Y = 0;

        for (int i = 0; i < count; i++)
        {
            UIElement child = InternalChildren[i];
            double h = child.DesiredSize.Height;

            if (col0Y <= col1Y)
            {
                child.Arrange(new Rect(0, col0Y, colWidth, h));
                col0Y += h;
            }
            else
            {
                child.Arrange(new Rect(colWidth, col1Y, colWidth, h));
                col1Y += h;
            }
        }

        return new Size(finalSize.Width, Math.Max(finalSize.Height, Math.Max(col0Y, col1Y)));
    }
}
