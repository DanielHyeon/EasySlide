using System;
using System.Linq;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Axicultus.Wpf.Captions;

/// <summary>A score row without its paper (a097): its ink alone, in one colour, clear everywhere else.</summary>
internal static class ScoreInk
{
    /// <summary>outline: a thin dark line around light ink (light around dark), for a row with nothing behind it.</summary>
    internal static BitmapSource Draw(BitmapSource row, Color color, bool outline)
    {
        int width = row.PixelWidth, height = row.PixelHeight;
        var ink = new byte[width * height];
        new FormatConvertedBitmap(row, PixelFormats.Gray8, null, 0).CopyPixels(ink, width, 0);
        // The paper is the most common grey; what is clearly darker is ink (lighter, on a dark slide).
        // shortcut: one paper shade for the row, so a photo behind the score leaves its dark parts; compare with the nearby
        // paper (as ScoreLayout does to find the staves) if such slides are used without their paper.
        var count = new int[256];
        foreach (byte grey in ink) count[grey]++;
        int paper = Array.IndexOf(count, count.Max());
        double full = paper >= 128 ? -paper : 255 - paper;
        var alpha = Enumerable.Range(0, 256).Select(grey => (byte)(255 * Math.Clamp(((grey - paper) / full - .12) / .48, 0, 1))).ToArray();
        for (int at = 0; at < ink.Length; at++) ink[at] = alpha[ink[at]];
        var edge = outline ? Widened(ink, width, height, Math.Max(1, width / 700)) : null;
        byte around = .299 * color.R + .587 * color.G + .114 * color.B >= 128 ? (byte)0 : (byte)255;
        var pixels = new byte[ink.Length * 4]; // premultiplied
        for (int at = 0; at < ink.Length; at++)
        {
            int a = ink[at], rest = edge == null ? 0 : edge[at] * (255 - a) / 255;
            if (a + rest == 0) continue;
            pixels[at * 4] = (byte)((color.B * a + around * rest) / 255);
            pixels[at * 4 + 1] = (byte)((color.G * a + around * rest) / 255);
            pixels[at * 4 + 2] = (byte)((color.R * a + around * rest) / 255);
            pixels[at * 4 + 3] = (byte)(a + rest);
        }
        var drawn = BitmapSource.Create(width, height, row.DpiX, row.DpiY, PixelFormats.Pbgra32, null, pixels, width * 4);
        drawn.Freeze();
        return drawn;
    }

    // Each pixel the strongest within reach of it, along the rows and then the columns.
    private static byte[] Widened(byte[] ink, int width, int height, int reach)
    {
        byte[] Along(byte[] from, int step, Func<int, int> place, int length)
        {
            var to = new byte[from.Length];
            for (int at = 0; at < from.Length; at++)
            {
                if (from[at] == 0) continue;
                int here = place(at);
                for (int off = -Math.Min(reach, here); off <= Math.Min(reach, length - 1 - here); off++)
                    if (to[at + off * step] < from[at]) to[at + off * step] = from[at];
            }
            return to;
        }
        return Along(Along(ink, 1, at => at % width, width), width, at => at / width, height);
    }
}
