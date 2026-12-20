using System;
using System.Windows;
using System.Windows.Controls;

namespace Axicultus.Wpf.Captions;

/// <summary>Keeps the caption area a fixed size: long text shrinks its font instead of growing the box (until a larger size is chosen: Grow).</summary>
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
        Shrink(text, width, baseSize, baseSize * .35, height);
        area.Height = Math.Max(height, text.DesiredSize.Height) + Padding(area);
    }

    /// <summary>
    /// The text, fitted at the usual size (Apply), <paramref name="scale"/> times as large: it wraps to more lines and the area
    /// grows with them, up to <paramref name="most"/> high with its padding; only then is it made smaller. So each larger size
    /// chosen is seen (a097: fitted to the chosen lines alone, a text as wide as the area stayed as it was).
    /// </summary>
    public static void Grow(TextBlock text, FrameworkElement area, double width, double baseSize, double scale, int lines, double most)
    {
        if (!(width > 0) || !(baseSize > 0)) return;
        double usual = text.FontSize, padding = Padding(area);
        Shrink(text, width, usual * scale, usual, most - padding);
        area.Height = Math.Max(baseSize * scale * Spacing * Math.Clamp(lines, 1, 3), text.DesiredSize.Height) + padding;
    }

    private static double Padding(FrameworkElement area) => area is Border border ? border.Padding.Top + border.Padding.Bottom : 0;

    // The largest size, from the first down, at which the text is at most so high.
    private static void Shrink(TextBlock text, double width, double from, double least, double height)
    {
        // The sizes, each 6% below the last, down to the first under the least (taken whether it fits or not). The
        // first that fits is found by halving the list, not by trying each: a measure lays the whole text out, and a long
        // passage took up to 18 of them on every turn (a047 review). The text's height falls with its size, so the size
        // found is the one trying every size finds.
        var sizes = new System.Collections.Generic.List<double>();
        for (double size = from; ; size *= .94)
        {
            sizes.Add(size);
            if (size < least) break;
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
    }
}
