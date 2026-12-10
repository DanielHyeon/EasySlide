using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using Axicultus.Core;
using Xunit;

namespace Axicultus.Tests;

// a074: the next slides' thumbnails from the drawing screen's layers, with less work than combining and shrinking them whole.
public class NextSlideThumbnailTests
{
    private const int Width = 1280, Height = 720;
    private static readonly Size Small = new(240, 135);

    private static Bitmap Layer() => new(Width, Height, PixelFormat.Format32bppPArgb);

    private static Bitmap Background()
    {
        var background = new Bitmap(Width, Height);
        using var g = Graphics.FromImage(background);
        using var brush = new LinearGradientBrush(new Rectangle(0, 0, Width, Height), Color.DarkBlue, Color.DarkRed, 30f);
        g.FillRectangle(brush, 0, 0, Width, Height);
        return background;
    }

    // Text as the screen draws it (ClearType on a cleared premultiplied layer), with an outline; a band as the data panel.
    private static (Bitmap Text, Bitmap Panel) Layers()
    {
        var text = Layer();
        var panel = Layer();
        using (var g = Graphics.FromImage(text))
        {
            g.Clear(Color.Transparent);
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            using var font = new Font(FontFamily.GenericSansSerif, 40f);
            using var path = new GraphicsPath();
            path.AddString("The word is a lamp", FontFamily.GenericSansSerif, 0, 50f, new Point(150, 260), StringFormat.GenericDefault);
            using var pen = new Pen(Color.Black, 6f);
            g.DrawPath(pen, path);
            g.DrawString("unto my feet", font, Brushes.White, 300, 360);
        }
        using (var g = Graphics.FromImage(panel))
        {
            g.Clear(Color.Transparent);
            using var band = new SolidBrush(Color.FromArgb(160, 0, 0, 0));
            g.FillRectangle(band, 0, Height - 60, Width, 60);
        }
        return (text, panel);
    }

    private static double MeanDifference(Bitmap a, Bitmap b)
    {
        long sum = 0;
        for (int y = 0; y < a.Height; y++)
            for (int x = 0; x < a.Width; x++)
            {
                Color p = a.GetPixel(x, y), q = b.GetPixel(x, y);
                sum += Math.Abs(p.R - q.R) + Math.Abs(p.G - q.G) + Math.Abs(p.B - q.B);
            }
        return (double)sum / (3L * a.Width * a.Height);
    }

    [Fact]
    public void TheInkBoundsHoldEveryPixelOfTheTextAndThePanel()
    {
        using var empty = Layer();
        using (var g = Graphics.FromImage(empty)) g.Clear(Color.Transparent);
        Assert.Equal(Rectangle.Empty, NextSlideThumbnail.InkBounds(empty));

        var (text, panel) = Layers();
        using (text)
        using (panel)
        {
            foreach (var layer in new[] { text, panel })
            {
                var ink = NextSlideThumbnail.InkBounds(layer);
                Assert.False(ink.IsEmpty);
                bool top = false, bottom = false, left = false, right = false;
                for (int y = 0; y < Height; y++)
                    for (int x = 0; x < Width; x++)
                    {
                        if (layer.GetPixel(x, y).ToArgb() == 0) continue;
                        Assert.True(ink.Contains(x, y), $"ink at {x},{y} outside {ink}");
                        top |= y == ink.Top;
                        bottom |= y == ink.Bottom - 1;
                        left |= x == ink.Left;
                        right |= x == ink.Right - 1;
                    }
                Assert.True(top && bottom && left && right, $"{ink} is not the smallest"); // (each edge has ink)
            }
            Assert.Equal(new Rectangle(0, Height - 60, Width, 60), NextSlideThumbnail.InkBounds(panel));
        }
    }

    [Fact]
    public void TheShrunkBackgroundIsMadeAgainWhenTheBackgroundOrTheSizeChanges()
    {
        using var thumbnail = new NextSlideThumbnail();
        using var background = Background();
        using var other = Background();
        var first = thumbnail.ShrunkBackground(background, Small, PixelFormat.Format24bppRgb);
        Assert.Same(first, thumbnail.ShrunkBackground(background, Small, PixelFormat.Format24bppRgb));

        var otherPicture = thumbnail.ShrunkBackground(other, Small, PixelFormat.Format24bppRgb);
        Assert.NotSame(first, otherPicture);
        Assert.Throws<ArgumentException>(() => first.Width); // the one it replaced released

        var resized = thumbnail.ShrunkBackground(other, new Size(320, 180), PixelFormat.Format24bppRgb);
        Assert.NotSame(otherPicture, resized);
        Assert.Equal(new Size(320, 180), resized.Size);
        Assert.NotSame(resized, thumbnail.ShrunkBackground(other, new Size(320, 180), PixelFormat.Format32bppPArgb));
    }

    // Each way alone and together gives the picture that combining the layers whole and shrinking it gives (a070's).
    [Theory]
    [InlineData((int)NextSlideWays.InkOnly, 0.0)]
    [InlineData((int)NextSlideWays.Premultiplied, 0.05)]
    [InlineData((int)NextSlideWays.BackgroundOnce, 0.5)]
    [InlineData((int)(NextSlideWays.BackgroundOnce | NextSlideWays.InkOnly), 0.5)]
    [InlineData((int)NextSlideWays.All, 0.5)]
    [InlineData((int)NextSlideWays.Kept, 0.5)]
    public void EachWayGivesTheSameThumbnail(int way, double most)
    {
        var ways = (NextSlideWays)way; // (the enum is internal)
        using var background = Background();
        var (text, panel) = Layers();
        using (text)
        using (panel)
        using (var oldWay = new NextSlideThumbnail())
        using (var newWay = new NextSlideThumbnail())
        {
            var times = new NextSlidesTimes();
            using var expected = oldWay.Make(background, text, panel, Small, NextSlideWays.None, new NextSlidesTimes());
            using var actual = newWay.Make(background, text, panel, Small, ways, times);
            using var again = newWay.Make(background, text, panel, Small, ways, times); // (the shrunk background kept)
            Assert.Equal(Small, actual.Size);
            Assert.InRange(MeanDifference(expected, actual), 0.0, most);
            Assert.Equal(0.0, MeanDifference(actual, again));
            Assert.Equal(1, times.Backgrounds);
        }
    }

    // ClearInkOnly: a layer buffer drawn into again is cleared where it had ink (told by Make), and so is all clear again.
    [Fact]
    public void ABufferToldItsInkIsClearedThereAndWhole()
    {
        using var screen = new ImageTransitionControl { CombineOnGo = false, KnownInk = [] };
        using var background = Background();
        using var thumbnail = new NextSlideThumbnail();
        var g = screen.GetTextDrawGraphics(Width, Height, out Image drawn);
        g.FillRectangle(Brushes.White, 200, 300, 400, 80);
        screen.GetPanelDrawGraphics(Width, Height, out Image panel).FillRectangle(Brushes.Black, 0, 650, Width, 70);
        using (thumbnail.Make(background, (Bitmap)drawn, (Bitmap)panel, Small, NextSlideWays.Kept, new NextSlidesTimes(), screen.KnownInk)) { }
        Assert.Equal(new Rectangle(200, 300, 400, 80), screen.KnownInk[drawn]);

        screen.GetTextDrawGraphics(Width, Height, out Image again); // (none shown: the same buffer)
        screen.GetPanelDrawGraphics(Width, Height, out Image panelAgain);
        Assert.Same(drawn, again);
        Assert.Equal(Rectangle.Empty, NextSlideThumbnail.InkBounds((Bitmap)again));
        Assert.Equal(Rectangle.Empty, NextSlideThumbnail.InkBounds((Bitmap)panelAgain));
        Assert.Empty(screen.KnownInk); // (each used once)

        // Not told (another way, or a draw that failed): cleared whole.
        screen.GetTextDrawGraphics(Width, Height, out _).FillRectangle(Brushes.White, 10, 10, 50, 50);
        screen.GetTextDrawGraphics(Width, Height, out Image whole);
        Assert.Equal(Rectangle.Empty, NextSlideThumbnail.InkBounds((Bitmap)whole));
    }

    // Only the thumbnails in view are made when an item loads (the rest between the drawing): those up to the selected
    // one and the rows after it, each row's that fit and a part of one more at each side.
    [Theory]
    [InlineData(176, 1, 1000, 100, 1, 13)] // 10 fit, 2 parts
    [InlineData(176, 1, 1000, 100, 2, 25)]
    [InlineData(176, 150, 1000, 100, 1, 162)] // scrolled to the selected one
    [InlineData(176, 170, 1000, 100, 1, 176)] // (never more than the item's)
    [InlineData(6, 1, 1000, 100, 2, 6)]
    [InlineData(176, 0, 0, 0, 1, 3)] // not laid out yet: a few (the rest made before the slides out of view)
    public void MadeFirstCoversTheView(int count, int selected, int viewWidth, int thumbWidth, int rows, int made) =>
        Assert.Equal(made, FrmMain.NextSlidesMadeFirst(count, selected, viewWidth, thumbWidth, rows));

    // The strip's pictures are saved after its fill: a thumbnail shows the picture given before its file is there.
    [Fact]
    public void AThumbnailShowsItsPictureBeforeItsFileIsSaved()
    {
        string path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"axicultus-next-slide-{Guid.NewGuid():N}.jpg");
        MonitorPresentationTests.RunOnSta(() =>
        {
            using var canvas = new ImageCanvas { PowerPoint = true };
            using var tip = new System.Windows.Forms.ToolTip();
            using var picture = Background();
            canvas.BuildImageThumbnail(0, 120, 68, path, 1, Color.Black, tip, false);
            canvas.ShowPicture(picture);
            Assert.True(canvas.ImageDone);
            Assert.False(System.IO.File.Exists(path));
        });
    }

    // A screen that does not combine on Go still tells whether Go was for the live camera (its thumbnail the key colour).
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AScreenThatDoesNotCombineKeepsTheLiveCamera(bool liveCam)
    {
        using var screen = new ImageTransitionControl { CombineOnGo = false };
        screen.Go(ImageTransitionControl.TransitionAction.None, false, false, false, liveCam);
        Assert.Equal(liveCam, screen.LiveCamOnShowAtGo);
        Assert.Null(screen.NewCombinedImage);
    }
}
