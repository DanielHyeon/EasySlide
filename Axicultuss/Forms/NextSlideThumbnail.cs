using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using Axicultus.Core;

namespace Axicultus;

/// <summary>a074: the work the next slides' thumbnails may skip, each switchable alone so its effect can be measured
/// (the harness sets <see cref="NextSlideThumbnail.Ways"/>).</summary>
[Flags]
internal enum NextSlideWays
{
    None = 0,
    /// <summary>The background shrunk once per item, each slide's layers shrunk onto it (no full-size combining).</summary>
    BackgroundOnce = 1,
    /// <summary>Only where a layer has ink: combined, or shrunk, there alone.</summary>
    InkOnly = 2,
    /// <summary>The small pictures premultiplied, as the layers are.</summary>
    Premultiplied = 4,
    /// <summary>With InkOnly: a layer buffer cleared, when drawn into again, only where it had ink
    /// (ImageTransitionControl.KnownInk).</summary>
    ClearInkOnly = 8,
    All = BackgroundOnce | InkOnly | Premultiplied | ClearInkOnly,
    /// <summary>What the thumbnails use (a074's measurements: Premultiplied made them slower to show).</summary>
    Kept = BackgroundOnce | InkOnly | ClearInkOnly,
}

/// <summary>An item's slide thumbnails from its drawing screen's layers (a074): the background, text and panel layers that
/// ImageTransitionControl.Go combines for the output, shrunk as a070 shrank the combined picture (HighQualityBilinear), with
/// the work <see cref="Ways"/> allows skipped. The output never comes here (its screens combine on Go). One per drawing job:
/// it keeps the shrunk background and a combining buffer.</summary>
internal sealed class NextSlideThumbnail : IDisposable
{
    /// <summary>What is skipped (the harness switches it to measure each way alone).</summary>
    internal static NextSlideWays Ways { get; set; } = NextSlideWays.Kept;

    private Bitmap _composite; // full size, for the ways that combine before shrinking
    private Bitmap _background; // the background shrunk
    private (Image Of, Size Size, PixelFormat Format) _backgroundKey;
    private Image _lastBackground; // only compared (how many backgrounds an item had)

    /// <summary>The slide's thumbnail of <paramref name="size"/>; the caller owns it. <paramref name="knownInk"/>: the
    /// screen's (ClearInkOnly), told where the layers have ink.</summary>
    internal Bitmap Make(Image background, Bitmap text, Bitmap panel, Size size, NextSlideWays ways, NextSlidesTimes times, Dictionary<Image, Rectangle> knownInk = null)
    {
        if (!ReferenceEquals(background, _lastBackground))
        {
            _lastBackground = background;
            times.Backgrounds++;
        }
        var format = ways.HasFlag(NextSlideWays.Premultiplied) ? PixelFormat.Format32bppPArgb : PixelFormat.Format24bppRgb;
        var full = new Rectangle(Point.Empty, background.Size);
        Rectangle textInk = full, panelInk = full;
        long started = Stopwatch.GetTimestamp();
        if (ways.HasFlag(NextSlideWays.InkOnly))
        {
            textInk = InkBounds(text);
            panelInk = InkBounds(panel);
            times.Ink += Stopwatch.GetElapsedTime(started);
            times.InkPixels += (long)textInk.Width * textInk.Height + (long)panelInk.Width * panelInk.Height;
            times.Pixels += (long)full.Width * full.Height;
            if (knownInk != null && ways.HasFlag(NextSlideWays.ClearInkOnly))
            {
                knownInk[text] = textInk;
                knownInk[panel] = panelInk;
            }
        }
        Bitmap small;
        if (ways.HasFlag(NextSlideWays.BackgroundOnce))
        {
            started = Stopwatch.GetTimestamp();
            small = ShrunkBackground(background, size, format).Clone(new Rectangle(Point.Empty, size), format);
            times.Background += Stopwatch.GetElapsedTime(started);
            started = Stopwatch.GetTimestamp();
            try
            {
                using var g = ShrinkGraphics(small);
                DrawShrunk(g, text, textInk, full.Size, size);
                DrawShrunk(g, panel, panelInk, full.Size, size);
            }
            catch
            {
                small.Dispose();
                throw;
            }
            times.Shrink += Stopwatch.GetElapsedTime(started);
            return small;
        }
        // Combined as Go combines them (where the layers have ink), then shrunk whole as a070 did.
        started = Stopwatch.GetTimestamp();
        if (_composite?.Size != full.Size)
        {
            _composite?.Dispose();
            _composite = null;
            _composite = new Bitmap(full.Width, full.Height, PixelFormat.Format32bppPArgb);
        }
        using (var g = Graphics.FromImage(_composite))
        {
            g.CompositingMode = CompositingMode.SourceCopy;
            g.DrawImageUnscaled(background, 0, 0);
            g.CompositingMode = CompositingMode.SourceOver;
            Combine(g, text, textInk, full);
            Combine(g, panel, panelInk, full);
        }
        times.Compose += Stopwatch.GetElapsedTime(started);
        started = Stopwatch.GetTimestamp();
        small = new Bitmap(size.Width, size.Height, format);
        try
        {
            using var g = ShrinkGraphics(small);
            g.Clear(Color.Black); // (as a new 24-bit picture: a see-through background stays black)
            g.DrawImage(_composite, new Rectangle(Point.Empty, size));
        }
        catch
        {
            small.Dispose();
            throw;
        }
        times.Shrink += Stopwatch.GetElapsedTime(started);
        return small;
    }

    // Bilinear, prefiltered: as sharp as bicubic at a tenth of the size, in about two thirds of the time (a070).
    private static Graphics ShrinkGraphics(Image small)
    {
        var g = Graphics.FromImage(small);
        g.InterpolationMode = InterpolationMode.HighQualityBilinear;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        return g;
    }

    private static void Combine(Graphics g, Bitmap layer, Rectangle ink, Rectangle full)
    {
        if (ink == full) g.DrawImageUnscaled(layer, 0, 0);
        else if (!ink.IsEmpty) g.DrawImage(layer, ink, ink, GraphicsUnit.Pixel); // (no ink elsewhere: the same picture)
    }

    // The whole layer shrunk as the combined picture was (the same mapping), written only around its ink: 2 small pixels
    // more on each side than the ink's, so the filter's reach is inside. A clip, not a part of the layer: drawing a part
    // moves the filter's sampling (measured: up to 217 per pixel off).
    private static void DrawShrunk(Graphics g, Bitmap layer, Rectangle ink, Size full, Size size)
    {
        if (ink.IsEmpty) return;
        var all = new Rectangle(Point.Empty, size);
        if (ink.Size != full)
        {
            double x = (double)size.Width / full.Width, y = (double)size.Height / full.Height;
            var clip = Rectangle.FromLTRB((int)(ink.Left * x) - 2, (int)(ink.Top * y) - 2, (int)Math.Ceiling(ink.Right * x) + 2, (int)Math.Ceiling(ink.Bottom * y) + 2);
            clip.Intersect(all);
            g.SetClip(clip);
        }
        g.DrawImage(layer, all);
        g.ResetClip();
    }

    /// <summary>The background shrunk to <paramref name="size"/>, made again when the screen's background (another picture)
    /// or the size or format changed.</summary>
    internal Bitmap ShrunkBackground(Image background, Size size, PixelFormat format)
    {
        if (_background != null && ReferenceEquals(_backgroundKey.Of, background) && _backgroundKey.Size == size && _backgroundKey.Format == format)
            return _background;
        _background?.Dispose();
        _background = null;
        var small = new Bitmap(size.Width, size.Height, format);
        try
        {
            using var g = ShrinkGraphics(small);
            g.Clear(Color.Black);
            g.DrawImage(background, new Rectangle(Point.Empty, size));
        }
        catch
        {
            small.Dispose();
            throw;
        }
        _backgroundKey = (background, size, format);
        return _background = small;
    }

    /// <summary>The smallest rectangle holding every pixel of <paramref name="layer"/> (premultiplied) that is not fully
    /// transparent (not 0); empty when there is none.</summary>
    internal static unsafe Rectangle InkBounds(Bitmap layer)
    {
        var data = layer.LockBits(new Rectangle(Point.Empty, layer.Size), ImageLockMode.ReadOnly, PixelFormat.Format32bppPArgb);
        try
        {
            int top = -1, bottom = -1, left = int.MaxValue, right = -1;
            for (int y = 0; y < data.Height; y++)
            {
                var row = new ReadOnlySpan<uint>((byte*)data.Scan0 + (long)y * data.Stride, data.Width);
                int first = row.IndexOfAnyExcept(0u);
                if (first < 0) continue;
                if (top < 0) top = y;
                bottom = y;
                left = Math.Min(left, first);
                right = Math.Max(right, row.LastIndexOfAnyExcept(0u));
            }
            return top < 0 ? Rectangle.Empty : Rectangle.FromLTRB(left, top, right + 1, bottom + 1);
        }
        finally { layer.UnlockBits(data); }
    }

    public void Dispose()
    {
        _composite?.Dispose();
        _composite = null;
        _background?.Dispose();
        _background = null;
        _lastBackground = null;
    }
}
