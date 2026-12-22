using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Axicultus.Mcp;

/// <summary>A score picture in greys (0 ink, 255 paper), one byte a pixel, and what the reading does with it.</summary>
internal sealed class ScorePage(byte[] pixels, int width, int height)
{
    /// <summary>The width homr reads a page at; every position here is in a page this wide.</summary>
    public const int PageWidth = 1920;
    /// <summary>The white margin left and right of <see cref="ForHomr"/> with margins (staffs a little smaller read better).</summary>
    public const int Margin = 240;

    public byte[] Pixels { get; } = pixels;
    public int Width { get; } = width;
    public int Height { get; } = height;

    public static ScorePage Load(byte[] picture)
    {
        BitmapSource source;
        try
        {
            using var stream = new MemoryStream(picture);
            source = BitmapDecoder.Create(stream, BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.OnLoad).Frames[0];
            if (source.Format != PixelFormats.Bgra32) source = new FormatConvertedBitmap(source, PixelFormats.Bgra32, null, 0);
        }
        catch (Exception ex) when (ex is NotSupportedException or FileFormatException or System.Runtime.InteropServices.COMException or OverflowException)
        {
            throw new ModelContextProtocol.McpException($"The score picture cannot be opened: {ex.Message}", ex);
        }
        var bgra = new byte[source.PixelWidth * source.PixelHeight * 4];
        source.CopyPixels(bgra, source.PixelWidth * 4, 0);
        var grey = new byte[source.PixelWidth * source.PixelHeight];
        for (int i = 0, o = 0; o < grey.Length; i += 4, o++)
        {
            double value = 0.114 * bgra[i] + 0.587 * bgra[i + 1] + 0.299 * bgra[i + 2];
            grey[o] = (byte)Math.Round(value * bgra[i + 3] / 255 + 255 - bgra[i + 3]);   // a see-through pixel over white
        }
        return new(grey, source.PixelWidth, source.PixelHeight);
    }

    public byte[] Png()
    {
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(BitmapSource.Create(Width, Height, 96, 96, PixelFormats.Gray8, null, Pixels, Width)));
        using var stream = new MemoryStream();
        encoder.Save(stream);
        return stream.ToArray();
    }

    /// <summary>The page <see cref="PageWidth"/> wide (cubic; averaged where it gets smaller), its paper made white.</summary>
    public ScorePage AsPage()
    {
        int high = Math.Max(1, (int)Math.Round(Height * (double)PageWidth / Width));
        var page = Width == PageWidth ? this : new(Turned(Turned(Pixels, Width, Height, PageWidth), Height, PageWidth, high), PageWidth, high);
        // The paper is the commonest light grey: a scan's is not quite white.
        var counts = new int[256];
        foreach (byte p in page.Pixels) counts[p]++;
        int paper = Enumerable.Range(128, 128).MaxBy(v => counts[v]);
        return paper >= 250 ? page : new([.. page.Pixels.Select(p => (byte)Math.Min(255, p * 255 / paper))], page.Width, page.Height);
    }

    /// <summary>The picture <paramref name="wide"/> pixels wide, its height in proportion (cubic; averaged where it gets smaller).</summary>
    public ScorePage Resized(int wide)
    {
        int high = Math.Max(1, (int)Math.Round(Height * (double)wide / Width));
        return wide == Width ? this : new(Turned(Turned(Pixels, Width, Height, wide), Height, wide, high), wide, high);
    }

    // The rows of a picture resampled to another width, and turned on its side: done twice, both ways.
    private static byte[] Turned(byte[] source, int width, int height, int wide)
    {
        double step = (double)width / wide, reach = Math.Max(1, step);
        var result = new byte[wide * height];
        Parallel.For(0, wide, x =>
        {
            double centre = (x + 0.5) * step - 0.5;
            int from = (int)Math.Ceiling(centre - 2 * reach), to = (int)Math.Floor(centre + 2 * reach);
            var weights = new double[to - from + 1];
            for (int i = from; i <= to; i++) weights[i - from] = Cubic(Math.Abs(i - centre) / reach);
            double all = weights.Sum();
            for (int y = 0; y < height; y++)
            {
                double sum = 0;
                for (int i = from; i <= to; i++) sum += weights[i - from] * source[y * width + Math.Clamp(i, 0, width - 1)];
                result[x * height + y] = (byte)Math.Clamp(Math.Round(sum / all), 0, 255);
            }
        });
        return result;
    }

    private static double Cubic(double d) => d < 1 ? (1.25 * d - 2.25) * d * d + 1 : d < 2 ? ((-0.75 * d + 3.75) * d - 6) * d + 3 : 0;

    /// <summary>
    /// The page for homr: everything darker than <paramref name="level"/> black, the rest white, the edges soft; without a
    /// level as it is printed. The church's hymnal prints filled note heads grey, and homr takes a grey head for a hollow
    /// one: measured on 25 hymns (2026-12-20), 48.8 % of the melody's notes had the right pitch and length as printed, 94 %
    /// in black and white. The small sheets of the praise team are the other way round: in black and white their thin staff
    /// lines go, and of 79 notes of one 19 were right, as printed 76.
    /// </summary>
    public ScorePage ForHomr(int? level, bool margins)
    {
        int wide = margins ? Width + 2 * Margin : Width;
        var page = new byte[wide * Height];
        Array.Fill(page, (byte)255);
        for (int y = 0; y < Height; y++) Array.Copy(Pixels, y * Width, page, y * wide + (margins ? Margin : 0), Width);
        if (level is null) return new(page, wide, Height);
        page = Blur(page, wide, Height, 1.2);
        for (int i = 0; i < page.Length; i++) page[i] = page[i] > level ? (byte)255 : (byte)0;
        return new(Blur(page, wide, Height, 0.8), wide, Height);
    }

    private static byte[] Blur(byte[] source, int width, int height, double sigma)
    {
        int reach = (int)Math.Ceiling(3 * sigma);
        var weights = Enumerable.Range(-reach, 2 * reach + 1).Select(i => (float)Math.Exp(-i * i / (2 * sigma * sigma))).ToArray();
        float all = weights.Sum();
        var across = new float[source.Length];
        var result = new byte[source.Length];
        Parallel.For(0, height, y =>
        {
            for (int x = 0; x < width; x++)
            {
                float sum = 0;
                for (int i = -reach; i <= reach; i++) sum += weights[i + reach] * source[y * width + Math.Clamp(x + i, 0, width - 1)];
                across[y * width + x] = sum / all;
            }
        });
        Parallel.For(0, height, y =>
        {
            for (int x = 0; x < width; x++)
            {
                float sum = 0;
                for (int i = -reach; i <= reach; i++) sum += weights[i + reach] * across[Math.Clamp(y + i, 0, height - 1) * width + x];
                result[y * width + x] = (byte)MathF.Round(sum / all);
            }
        });
        return result;
    }

    private const int Ink = 140;
    private bool IsInk(int x, int y) => Pixels[y * Width + x] < Ink;

    /// <summary>The lyric rows between two heights, top to bottom: bands where many strokes are crossed. The rows of a
    /// song are equally high, so one too high (stems reach into it, or two rows touch) is cut to <paramref name="rowHeight"/>.</summary>
    public List<(int Top, int Bottom)> Bands(int top, int bottom, double space, double? rowHeight = null)
    {
        (top, bottom) = (Math.Clamp(top, 0, Height), Math.Clamp(bottom, 0, Height));
        if (bottom - top < space) return [];
        var crossed = new double[bottom - top];
        for (int y = top; y < bottom; y++)
            for (int x = 1; x < Width; x++)
                if (IsInk(x, y) && !IsInk(x - 1, y)) crossed[y - top]++;
        int reach = Math.Max(1, (int)(space * 0.25));
        var smooth = crossed.Select((_, i) => Enumerable.Range(i - reach / 2, reach).Average(j => j >= 0 && j < crossed.Length ? crossed[j] : 0)).ToArray();
        double least = Math.Max(6, smooth.Max() * 0.3);
        var bands = new List<(int Top, int Bottom)>();
        for (int i = 0; i < smooth.Length; i++)
        {
            if (smooth[i] <= least) continue;
            int from = i;
            while (i < smooth.Length && smooth[i] > least) i++;
            bands.Add((top + from, top + i));
        }
        if (rowHeight is not { } row) return bands;
        // (small print under the last row, as a copyright line, has so many strokes that the row does not count beside it)
        int most = top + Array.IndexOf(smooth, smooth.Max());
        if (bands.Find(b => b.Top <= most && most < b.Bottom && b.Bottom - b.Top < 0.75 * row && b.Top - top > row) is { Bottom: > 0 } small) return Bands(top, small.Top - reach, space, rowHeight);
        var rows = new List<(int Top, int Bottom)>();
        foreach (var band in bands)
        {
            int high = band.Bottom - band.Top, count = (int)Math.Round(high / row);
            if (high < 0.75 * row) continue;
            if (high < 1.3 * row) { rows.Add(band); continue; }
            if (count >= 2 && Math.Abs(high / row - count) < 0.25)
            {
                for (int k = 0; k < count; k++) rows.Add((band.Top + high * k / count, band.Top + high * (k + 1) / count));
                continue;
            }
            int h = (int)Math.Round(row);
            int best = Enumerable.Range(band.Top, high - h + 1).MaxBy(y => Enumerable.Range(y, h).Sum(v => smooth[v - top]));
            rows.Add((best, best + h));
        }
        return rows;
    }

    /// <summary>The syllables of a row, left to right: its strokes, put together so that each is about as wide as a letter
    /// of this height. Thin leftovers (a bar line, a stem, a digit) are no syllable.</summary>
    public List<(int Left, int Right)> Cells((int Top, int Bottom) row)
    {
        int high = row.Bottom - row.Top;
        var strokes = new List<(int Left, int Right)>();
        for (int x = 0; x < Width; x++)
        {
            bool Any(int at) { for (int y = row.Top; y < row.Bottom; y++) if (IsInk(at, y)) return true; return false; }
            if (!Any(x)) continue;
            int from = x;
            while (x < Width && Any(x)) x++;
            // Letters that touch: cut where the least ink is, near where a letter ends.
            for (int letters = (int)Math.Round((x - from) / (0.95 * high)); letters > 1 && x - from > 1.35 * high; letters--)
            {
                int wide = (x - from) / letters, near = wide / 5;
                int cut = Enumerable.Range(from + wide - near, 2 * near + 1).MinBy(c => Enumerable.Range(row.Top, high).Count(y => IsInk(c, y)));
                strokes.Add((from, cut));
                from = cut;
            }
            strokes.Add((from, x));
        }
        // The cheapest way to put neighbouring strokes together: a letter is about 0.95 of the row high wide.
        var cost = new double[strokes.Count + 1];
        var back = new int[strokes.Count + 1];
        for (int to = 1; to <= strokes.Count; to++)
        {
            cost[to] = double.MaxValue;
            for (int from = to - 1; from >= 0; from--)
            {
                double wide = (strokes[to - 1].Right - strokes[from].Left) / (double)high;
                if (from < to - 1 && wide > 1.15) break;
                double here = cost[from] + (wide < 0.3 ? 0.3 : (wide - 0.95) * (wide - 0.95));
                if (here < cost[to]) (cost[to], back[to]) = (here, from);
            }
        }
        var cells = new List<(int Left, int Right)>();
        for (int to = strokes.Count; to > 0; to = back[to]) cells.Insert(0, (strokes[back[to]].Left, strokes[to - 1].Right));
        return [.. cells.Where(c => c.Right - c.Left >= 0.5 * high && c.Right - c.Left <= 1.6 * high)];
    }

    /// <summary>The symbols between a height and the top line of a staff, left to right, each as a small picture: letters that stand close
    /// together. Stems, beams, flags, brackets and slurs are taken away first, also where a letter touches them. The leftmost
    /// part down at the staff, when it ends left of <paramref name="clef"/>, is the top of the clef. Sign: the symbol ends with
    /// a small raised sign (put down on the line and made larger in the picture). Bracket: a bracket's stroke was taken off it.</summary>
    public List<(int Left, int Bottom, ScorePage Picture, bool Sign, bool Bracket)> Symbols(int top, int bottom, double space, int clef = 0, double stroke = 1.4)
    {
        top = Math.Max(0, top);
        int high = bottom - (int)(0.15 * space) - top, within = Math.Min(Height, bottom + (int)(0.8 * space)) - top;
        if (high < space) return [];
        bool Dark(int x, int y) => Pixels[(top + y) * Width + x] < 190;
        var dark = new bool[Width, high];
        var stems = new int[Width];   // where the stem of a column begins
        for (int x = 0; x < Width; x++)
        {
            // (a column dark from within the staff up is a stem)
            int up = within;
            while (up > 0 && Dark(x, up - 1)) up--;
            stems[x] = up;
            for (int y = 0; y < Math.Min(high, up); y++) dark[x, y] = Dark(x, y);
        }
        // (the soft edges of a stem too)
        for (int x = 0; x < Width; x++)
            foreach (int beside in new[] { x - 1, x + 1 })
                if (beside >= 0 && beside < Width && stems[beside] < high && stems[x] >= high) for (int y = stems[beside]; y < high; y++) dark[x, y] = false;
        // Brackets: thin level strokes longer than a letter is wide (stroke, in staff spaces).
        var thin = new bool[Width, high];
        for (int x = 0; x < Width; x++)
            for (int y = 0; y < high; y++)
            {
                int from = y;
                while (y < high && dark[x, y]) y++;
                if (y - from <= 0.3 * space) for (int k = from; k < y; k++) thin[x, k] = true;
            }
        var bracket = new bool[Width, high];   // the level strokes taken away
        foreach (var level in Parts(thin).Where(p => p.Right - p.Left > stroke * space && p.Bottom - p.Top < 0.5 * space))
            foreach (var (x, y) in level.Points) (dark[x, y], bracket[x, y]) = (false, true);
        // (what is left at a bracket's end, its hook, is no letter or sign of a symbol)
        bool Hook(List<(int X, int Y)> points) => points.Any(p => Enumerable.Range(-1, 3).Any(dx => Enumerable.Range(-1, 3).Any(dy =>
            p.X + dx >= 0 && p.X + dx < Width && p.Y + dy >= 0 && p.Y + dy < high && bracket[p.X + dx, p.Y + dy])));

        var groups = new List<List<(int Left, int Right, int Top, int Bottom, List<(int X, int Y)> Points)>>();
        var raised = new HashSet<List<(int X, int Y)>>();   // the small raised signs, by their points
        var parts = Parts(dark).Where(part =>
        {
            double wide = part.Right - part.Left, tall = part.Bottom - part.Top;
            return !(part.Top <= 0 || wide > (tall > 1.3 * space && part.Points.Count < 0.6 * wide * tall ? 4.5 : 2.5) * space || tall > (wide < 3.5 * space ? 3.2 : 2.6) * space || tall < 0.4 * space || wide < 0.2 * space || part.Points.Count < (tall > wide ? 0.1 : 0.2) * wide * tall);
        }).OrderBy(p => p.Left).ToList();
        // (the clef's top is the leftmost part that reaches down to the staff; it, its other pieces and what stands left of it, as a
        // bar number, are no symbol, nor to be joined to one written close to it)
        if (parts.FindIndex(p => p.Bottom > high - 0.5 * space) is >= 0 and var clefTop && parts[clefTop].Right < clef)
        {
            int end = parts[clefTop].Right + (int)(0.3 * space);
            parts.RemoveAll(p => p.Left <= end);
        }
        foreach (var part in parts)
        {
            double wide = part.Right - part.Left, tall = part.Bottom - part.Top;
            // (what hangs at the top of a stem, on its right, is its flag)
            if (part.Left > 1 && stems[part.Left - 2] < part.Bottom && part.Points.Count(p => p.X < part.Left + 3 && p.Y > (part.Top + part.Bottom) / 2) < 0.25 * tall) continue;
            double Overlap(List<(int Left, int Right, int Top, int Bottom, List<(int X, int Y)> Points)> group) => Math.Min(part.Bottom, group.Max(p => p.Bottom)) - Math.Max(part.Top, group.Min(p => p.Top));
            // (the small letters of an Fsus4 or a dim stand a little farther off than the capitals of two symbols; what is
            // twice as wide as high is no small letter: a piece of a beam)
            var near = groups.Where(g => part.Left - g.Max(p => p.Right) < (tall > 1.3 * space || wide > 2 * tall ? 0.6 : 0.9) * space && Overlap(g) > 0.5 * tall).MaxBy(Overlap);
            if (tall > 1.05 * space)
            {
                if (near is null) groups.Add([part]); else near.Add(part);
            }
            // (not what stands at the top of a stem that reaches up beside it)
            else if (near is not null && wide > 0.3 * space && wide < 1.8 * space && (part.Left < 2 || stems[part.Left - 2] >= Math.Min(high, part.Bottom)) && !Hook(part.Points))
            {
                int line = near.Last(p => !raised.Contains(p.Points)).Bottom, right = near.Max(p => p.Right);
                double rise = line - part.Bottom;
                // (a small letter on the same line, as the m of Em; the j of maj hangs under it)
                if (rise > -0.35 * space && rise < 0.2 * space) near.Add(part);
                // (or a small sign raised after the letters, as the 7 of a B7 or of an F#m7 printed small)
                else if (rise >= 0.2 * space && rise < 1.2 * space && tall > 0.4 * space && part.Top < line - 0.6 * space && part.Left > right - 0.25 * space && part.Left - right < 0.5 * space)
                {
                    near.Add(part);
                    raised.Add(part.Points);
                }
            }
        }
        var symbols = new List<(int Left, int Bottom, ScorePage Picture, bool Sign, bool Bracket)>();
        foreach (var group in groups)
        {
            // Raised signs (the 7 of B7, the sharp over the m of C#m) are put down on the line, one after another: the OCR
            // reads no signs that stand over each other. A small one is made nearly as high as the letters too: the OCR
            // takes a small raised 7 for an apostrophe, or does not read it.
            var (left, up, down) = (group[0].Left, group.Min(p => p.Top), group.Max(p => p.Bottom));
            int Down(int bottom) => bottom < group[0].Bottom - 0.5 * space ? group[0].Bottom - bottom : 0;
            var ordered = group.OrderBy(p => p.Left - (Down(p.Bottom) > 0 || raised.Contains(p.Points) ? 0.35 * space : 0)).ToList();
            var placed = new List<(int X, int Y, ScorePage Sign)>();
            int end = 0, before = left;
            foreach (var part in ordered)
            {
                var sign = White(part.Right - part.Left, part.Bottom - part.Top);
                foreach (var (x, y) in part.Points) sign.Pixels[(y - part.Top) * sign.Width + x - part.Left] = Pixels[(top + y) * Width + x];
                int y0 = part.Top + Down(part.Bottom) - up;
                if (raised.Contains(part.Points))
                {
                    double larger = Math.Clamp(0.85 * (group[0].Bottom - group[0].Top) / sign.Height, 1, 2);
                    sign = sign.Resized(Math.Max(1, (int)Math.Round(sign.Width * larger)));
                    y0 = Math.Max(0, group[0].Bottom - up - sign.Height);
                }
                int x0 = placed.Count == 0 ? 0 : Math.Max(end + Math.Clamp(part.Left - before, 2, (int)(0.6 * space)), 0);
                placed.Add((x0, y0, sign));
                (end, before) = (x0 + sign.Width, part.Right);
            }
            var picture = White(end, down - up);
            foreach (var (x0, y0, sign) in placed)
                for (int y = 0; y < Math.Min(sign.Height, picture.Height - y0); y++)
                    for (int x = 0; x < sign.Width; x++)
                        picture.Pixels[(y0 + y) * picture.Width + x0 + x] = Math.Min(picture.Pixels[(y0 + y) * picture.Width + x0 + x], sign.Pixels[y * sign.Width + x]);
            symbols.Add((left, top + down, picture, raised.Contains(group.MaxBy(p => p.Left).Points), group.Any(p => Hook(p.Points))));
        }
        return symbols;
    }

    // The connected parts of a black and white picture.
    internal static List<(int Left, int Right, int Top, int Bottom, List<(int X, int Y)> Points)> Parts(bool[,] dark)
    {
        var (width, height) = (dark.GetLength(0), dark.GetLength(1));
        var seen = new bool[width, height];
        var parts = new List<(int Left, int Right, int Top, int Bottom, List<(int X, int Y)> Points)>();
        for (int startX = 0; startX < width; startX++)
            for (int startY = 0; startY < height; startY++)
            {
                if (seen[startX, startY] || !dark[startX, startY]) continue;
                var points = new List<(int X, int Y)> { (startX, startY) };
                seen[startX, startY] = true;
                for (int i = 0; i < points.Count; i++)
                    for (int x = Math.Max(0, points[i].X - 1); x <= Math.Min(width - 1, points[i].X + 1); x++)
                        for (int y = Math.Max(0, points[i].Y - 1); y <= Math.Min(height - 1, points[i].Y + 1); y++)
                            if (dark[x, y] && !seen[x, y]) { seen[x, y] = true; points.Add((x, y)); }
                parts.Add((points.Min(p => p.X), points.Max(p => p.X) + 1, points.Min(p => p.Y), points.Max(p => p.Y) + 1, points));
            }
        return parts;
    }

    /// <summary>A part of the page put on another page.</summary>
    public static void Copy(ScorePage from, int left, int top, int right, int bottom, ScorePage to, int x, int y)
    {
        for (int row = Math.Max(0, top); row < Math.Min(from.Height, bottom); row++)
            for (int column = Math.Max(0, left); column < Math.Min(from.Width, right); column++)
            {
                int toX = x + column - left, toY = y + row - top;
                if (toX >= 0 && toX < to.Width && toY >= 0 && toY < to.Height) to.Pixels[toY * to.Width + toX] = from.Pixels[row * from.Width + column];
            }
    }

    public static ScorePage White(int width, int height)
    {
        var pixels = new byte[width * height];
        Array.Fill(pixels, (byte)255);
        return new(pixels, width, height);
    }
}
