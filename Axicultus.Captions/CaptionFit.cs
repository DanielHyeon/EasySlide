using System;
using System.Windows;
using System.Windows.Controls;

namespace Axicultus.Wpf.Captions;

/// <summary>Keeps the caption area a fixed size: long text shrinks its font instead of growing the box.</summary>
internal static class CaptionFit
{
    public const double Spacing = 1.28;

    /// <summary>
    /// Sizes <paramref name="area"/> for <paramref name="lines"/> lines and shrinks <paramref name="text"/> until it fits.
    /// Text that still does not fit at the smallest readable size grows the area rather than being cut.
    /// </summary>
    public static void Apply(TextBlock text, FrameworkElement area, double width, double baseSize, int lines = 3)
    {
        if (!(width > 0) || !(baseSize > 0)) return; // also rejects NaN before the first layout
        double height = baseSize * Spacing * Math.Clamp(lines, 1, 3);
        // The sizes, each 6% below the last, down to the first under 35% of the base (taken whether it fits or not). The
        // first that fits is found by halving the list, not by trying each: a measure lays the whole text out, and a long
        // passage took up to 18 of them on every turn (a047 review). The text's height falls with its size, so the size
        // found is the one trying every size finds.
        var sizes = new System.Collections.Generic.List<double>();
        for (double size = baseSize; ; size *= .94)
        {
            sizes.Add(size);
            if (size < baseSize * .35) break;
        }
        int measured = -1;
        bool Fits(int index)
        {
            measured = index;
            text.FontSize = sizes[index];
            text.LineHeight = sizes[index] * Spacing;
            text.Measure(new Size(width, double.PositiveInfinity));
            return text.DesiredSize.Height <= height + .5;
        }
        int first = 0, last = sizes.Count - 1;
        if (!Fits(0))
            for (first = 1; first < last;)
            {
                int middle = (first + last) / 2;
                if (Fits(middle)) last = middle;
                else first = middle + 1;
            }
        if (measured != first) Fits(first);
        var padding = area is Border border ? border.Padding.Top + border.Padding.Bottom : 0;
        area.Height = Math.Max(height, text.DesiredSize.Height) + padding;
    }
}
