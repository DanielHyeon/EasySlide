using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Windows.Forms;
using Axicultus.Module;
using Xunit;

namespace Axicultus.Tests;

/// <summary>a144: a PowerPoint slide on the preview and the output pane keeps small pictures; songs keep the output's size.</summary>
[Collection("Image rendering globals")]
public class SmallSlidePictureTests
{
    private const BindingFlags Part = BindingFlags.Instance | BindingFlags.NonPublic;

    // A screen, a slide's picture (red) at the preview's prefix and a song's background (blue), on an output of this size.
    private static void WithSlide(Size output, Action<ImageTransitionControl, SongSettings, SongSettings> check) => MonitorPresentationTests.RunOnSta(() =>
    {
        var folder = Directory.CreateTempSubdirectory("axicultuss-small-slide-");
        var kept = (Gf.OutputScreen.BufferWidth, Gf.OutputScreen.BufferHeight, Gf.PreviewSlideImages.FullPath);
        var screen = new ImageTransitionControl { Size = new Size(480, 480 * output.Height / output.Width) };
        try
        {
            (Gf.OutputScreen.BufferWidth, Gf.OutputScreen.BufferHeight) = (output.Width, output.Height);
            Gf.PreviewSlideImages.FullPath = Path.Combine(folder.FullName, "~PREV");
            SongSettings Item(string type, string file, Color colour)
            {
                using var picture = new Bitmap(640, 360);
                using (var g = Graphics.FromImage(picture)) g.Clear(colour);
                picture.Save(file, ImageFormat.Png);
                var item = new SongSettings();
                item.Initialise();
                (item.Type, item.ItemID, item.UseDefaultFormat) = (type, type, false);
                (item.Format.BackgroundPicture, item.Format.BackgroundMode) = (file, ImageMode.BestFit);
                return item;
            }
            Gf.SetDefaultBackScreen(ref screen);
            check(screen, Item("P", Gf.PreviewSlideImages.FullPath + "1.jpg", Color.Red), Item("D", Path.Combine(folder.FullName, "song.png"), Color.Blue));
        }
        finally
        {
            (Gf.OutputScreen.BufferWidth, Gf.OutputScreen.BufferHeight, Gf.PreviewSlideImages.FullPath) = kept;
            screen.Dispose();
            folder.Delete(recursive: true);
        }
    }, 60);

    private static void Show(ImageTransitionControl screen, SongSettings item, ImageTransitionControl.TransitionAction action = ImageTransitionControl.TransitionAction.None)
    {
        Gf.SetShowBackground(item, ref screen);
        Gf.DrawText(item, ref screen, item.LyricsAndNotationsList, 0, 0, 0, 0, 0, 1, action, DoActiveIndicator: false, ClearAll: false);
    }

    // Every picture the screen holds, but its default background (it stays).
    private static List<Image> Held(ImageTransitionControl screen)
    {
        object Of(string name) => typeof(ImageTransitionControl).GetField(name, Part)!.GetValue(screen)!;
        return [.. ((IEnumerable<Image>)Of("_ownImages"))
            .Concat((Image[])Of("_compositeBuffers")).Concat((Image[])Of("_textDrawBuffers")).Concat((Image[])Of("_panelDrawBuffers"))
            .Concat([screen.CurrentCombinedImage, screen.CurrentBackgroundPicture, screen.CurrentTextImage, screen.CurrentPanelImage])
            .Where(image => image != null && image != screen.BackgroundImage).Distinct()];
    }

    [Theory]
    [InlineData(2560, 1440, 640, 360)] // (wide)
    [InlineData(1920, 1440, 640, 480)] // (standard)
    public void ASlideIsSmallInTheOutputsShape_AndASongIsNot(int width, int height, int small, int smallHeight) => WithSlide(new Size(width, height), (screen, slide, song) =>
    {
        Show(screen, song);
        Assert.All(Held(screen), image => Assert.Equal(new Size(width, height), image.Size));

        Show(screen, slide);
        Assert.Equal(new Size(small, smallHeight), screen.NewCombinedImage.Size);
        Assert.All(Held(screen), image => Assert.Equal(new Size(small, smallHeight), image.Size)); // (nothing large is left)
        Assert.Equal(Color.Red.ToArgb(), ((Bitmap)screen.NewCombinedImage).GetPixel(small - 4, smallHeight - 4).ToArgb());

        Show(screen, song);
        Assert.Equal(new Size(width, height), screen.NewCombinedImage.Size);
        Assert.Equal(Color.Blue.ToArgb(), ((Bitmap)screen.NewCombinedImage).GetPixel(width - 16, height - 16).ToArgb());
        Assert.All(Held(screen), image => Assert.Equal(new Size(width, height), image.Size));
    });

    // The window minimized or the live picture folded away: the pane has no room, and its item changes all the same.
    [Fact]
    public void APaneWithNoRoomTakesTheSlideAndDropsTheSong() => WithSlide(new Size(2560, 1440), (screen, slide, song) =>
    {
        Size room = screen.Size;
        Show(screen, song);
        screen.Size = Size.Empty;
        Show(screen, slide);
        Assert.Equal(new Size(640, 360), screen.NewCombinedImage.Size);
        Assert.Equal(Color.Red.ToArgb(), ((Bitmap)screen.NewCombinedImage).GetPixel(320, 180).ToArgb());
        Assert.All(Held(screen), image => Assert.Equal(new Size(640, 360), image.Size));
        screen.Size = room;
        using var frame = new Bitmap(screen.Width, screen.Height);
        screen.DrawToBitmap(frame, screen.ClientRectangle);
        Assert.Equal(Color.Red.ToArgb(), frame.GetPixel(10, 10).ToArgb());
    });

    // The song after a slide can come with a transition, which draws both pictures with one size.
    [Fact]
    public void EveryTransitionFromASlideToASongDrawsTheWholeSlide() => WithSlide(new Size(2560, 1440), (screen, slide, song) =>
    {
        using var frame = new Bitmap(screen.Width, screen.Height);
        using var graphics = Graphics.FromImage(frame);
        foreach (var type in Enum.GetValues<ImageTransitionControl.TransitionTypes>().Where(type => type != 0))
        {
            Show(screen, slide);
            (song.Format.ShowItemTransition, song.Format.ShowSlideTransition) = ((int)type, (int)type);
            Show(screen, song, ImageTransitionControl.TransitionAction.AsStoredSlide);
            Assert.Equal(type, screen.TransitionType);
            void Paint(float percent)
            {
                typeof(ImageTransitionControl).GetField("_currentPercentage", Part)!.SetValue(screen, percent);
                typeof(ImageTransitionControl).GetMethod("PaintScreen", Part)!.Invoke(screen, [new PaintEventArgs(graphics, screen.ClientRectangle)]);
            }
            Paint(0.5f);
            foreach (var at in new[] { new Point(screen.Width / 4, screen.Height / 4), new Point(screen.Width * 3 / 4, screen.Height * 3 / 4) })
            {
                var seen = frame.GetPixel(at.X, at.Y);
                Assert.True(seen.R > 200 || seen.B > 200, $"{type} at {at}: {seen}"); // (the slide or the song, nothing missing)
            }
            if (type == ImageTransitionControl.TransitionTypes.Fade)
            {
                var corner = frame.GetPixel(screen.Width - 3, screen.Height - 3);
                Assert.True(corner.R > 200, $"the slide's corner: {corner}");
            }
            Paint(100f);
            Assert.Equal(Color.Blue.ToArgb(), frame.GetPixel(screen.Width - 3, screen.Height - 3).ToArgb());
        }
    });

    // As the next item of a show loads the song: a transition is asked for, its type is none. Only the song is painted, so the
    // slide's pictures are dropped, not made as large as the output (140 ms before the song is seen).
    [Fact]
    public void WithoutATransitionTheSlidesPicturesAreDropped() => WithSlide(new Size(2560, 1440), (screen, slide, song) =>
    {
        Show(screen, slide);
        Show(screen, song, ImageTransitionControl.TransitionAction.AsStoredSlide);
        Assert.Equal(ImageTransitionControl.TransitionTypes.None, screen.TransitionType);
        Assert.Same(screen.NewCombinedImage, screen.CurrentCombinedImage);
        Assert.All(Held(screen), image => Assert.Equal(new Size(2560, 1440), image.Size));
    });

    // The slide shown again after the setting went from 16:9 to 4:3: the reference is laid out for the new output.
    [Fact]
    public void AfterAChangeOfTheShapeTheReferenceIsLaidOutForTheNewOutput() => WithSlide(new Size(2560, 1440), (screen, slide, _) =>
    {
        var kept = Gf.ReferencePick.Source;
        var form = (FrmMain)RuntimeHelpers.GetUninitializedObject(typeof(FrmMain)); // (the main form cannot be made in a test)
        GC.SuppressFinalize(form);
        typeof(FrmMain).GetField("PreviewScreen", Part)!.SetValue(form, screen);
        try
        {
            Gf.ReferencePick.Source = 1;
            (slide.Title, slide.TotalSlides, slide.CurSlide) = ("Hymn 21", 1, 1);
            void Load()
            {
                slide.FirstShowing = true;
                typeof(FrmMain).GetMethod("ShowDualMonitorPP_Preview", Part)!.Invoke(form, [slide]);
            }
            Size Layout()
            {
                object reference = typeof(ImageTransitionControl).GetField("_reference", Part)!.GetValue(screen)!;
                return (Size)reference.GetType().GetField("_layout", Part)!.GetValue(reference)!;
            }
            Load();
            Assert.Equal(new Size(640, 360), screen.NewCombinedImage.Size);
            Assert.Equal(new Size(2560, 1440), Layout());
            (Gf.OutputScreen.BufferWidth, Gf.OutputScreen.BufferHeight) = (1920, 1440);
            Load();
            Assert.Equal(new Size(640, 480), screen.NewCombinedImage.Size);
            Assert.Equal(new Size(1920, 1440), Layout());
        }
        finally { Gf.ReferencePick.Source = kept; }
    });

    // On a pane larger than its picture the slide goes to the right and the lower edge.
    [Fact]
    public void ASlideFillsAPaneLargerThanItsPicture() => WithSlide(new Size(2560, 1440), (screen, slide, _) =>
    {
        screen.Size = new Size(1612, 907);
        Show(screen, slide);
        using var frame = new Bitmap(screen.Width, screen.Height);
        screen.DrawToBitmap(frame, screen.ClientRectangle);
        foreach (var at in new[] { new Point(0, 0), new Point(1611, 400), new Point(800, 906), new Point(1611, 906) })
            Assert.Equal(Color.Red.ToArgb(), frame.GetPixel(at.X, at.Y).ToArgb());
    });

    // An opaque panel covers the slide up to the left and right edges.
    [Fact]
    public void AnOpaquePanelLeavesNoGapAtTheEdges() => WithSlide(new Size(2560, 1440), (screen, slide, _) =>
    {
        var kept = (Gf.ListFormat.ShowDataDisplayMode, Gf.ListFormat.ShowDataDisplayTitle, Gf.ListFormat.PanelBackColourTransparent, Gf.ListFormat.PanelBackColour);
        using var font = new Font("Malgun Gothic", 40);
        try
        {
            (Gf.ListFormat.ShowDataDisplayMode, Gf.ListFormat.ShowDataDisplayTitle, Gf.ListFormat.PanelBackColourTransparent, Gf.ListFormat.PanelBackColour) = (1, 1, 0, Color.Navy);
            (slide.Title, slide.TotalSlides, slide.CurSlide) = ("Title", 1, 1);
            slide.Lyrics[0].Font = font;
            (slide.Lyrics[3].FS_Font, slide.Lyrics[3].FS_Left, slide.Lyrics[3].FS_Top, slide.Lyrics[3].FS_Width, slide.Lyrics[3].FS_Height) = (font, 0, 1300, 2500, 130);
            Gf.SetShowBackground(slide, ref screen);
            Gf.DrawText(slide, ref screen, slide.LyricsAndNotationsList, 0, 0, 0, 0, 0, 0, ImageTransitionControl.TransitionAction.None, DoActiveIndicator: false, ClearAll: false);
            var panel = (Bitmap)screen.NewPanelImage;
            Assert.Equal((255, 255, 255), (panel.GetPixel(0, 345).A, panel.GetPixel(320, 345).A, panel.GetPixel(639, 345).A));
        }
        finally
        {
            (Gf.ListFormat.ShowDataDisplayMode, Gf.ListFormat.ShowDataDisplayTitle, Gf.ListFormat.PanelBackColourTransparent, Gf.ListFormat.PanelBackColour) = kept;
        }
    });

    // The panel (title, slide numbers) on the small picture looks as the one on the output's size made small.
    [Fact]
    public void ThePanelOnASlideIsTheOutputsPanelMadeSmall() => WithSlide(new Size(2560, 1440), (screen, slide, _) =>
    {
        var kept = (Gf.ListFormat.ShowDataDisplayMode, Gf.ListFormat.ShowDataDisplayTitle, Gf.ListFormat.PanelBackColourTransparent, Gf.ListFormat.PanelTextColour);
        using var font = new Font("Malgun Gothic", 40);
        try
        {
            (Gf.ListFormat.ShowDataDisplayMode, Gf.ListFormat.ShowDataDisplayTitle, Gf.ListFormat.PanelBackColourTransparent, Gf.ListFormat.PanelTextColour) = (1, 1, 1, Color.White);
            (slide.Title, slide.TotalSlides, slide.CurSlide) = ("The Lord is my shepherd", 3, 2);
            slide.Lyrics[0].Font = font;
            (slide.Lyrics[3].FS_Font, slide.Lyrics[3].FS_Left, slide.Lyrics[3].FS_Top, slide.Lyrics[3].FS_Width, slide.Lyrics[3].FS_Height) = (font, 0, 1300, 2500, 130);
            using var large = new Bitmap(2560, 1440, PixelFormat.Format32bppPArgb);
            using (var g = Graphics.FromImage(large))
            {
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
                Gf.DrawDisplayPanel(slide, 0, ref screen, g);
            }
            Gf.SetShowBackground(slide, ref screen);
            Gf.DrawText(slide, ref screen, slide.LyricsAndNotationsList, 0, 0, 0, 0, 0, 0, ImageTransitionControl.TransitionAction.None, DoActiveIndicator: false, ClearAll: false);
            var small = (Bitmap)screen.NewPanelImage;
            Assert.Equal(new Size(640, 360), small.Size);
            Rectangle Ink(Bitmap picture)
            {
                int left = picture.Width, top = picture.Height, right = -1, bottom = -1;
                for (int y = 0; y < picture.Height; y++)
                    for (int x = 0; x < picture.Width; x++)
                        if (picture.GetPixel(x, y).A > 60) (left, top, right, bottom) = (Math.Min(left, x), Math.Min(top, y), Math.Max(right, x), Math.Max(bottom, y));
                return Rectangle.FromLTRB(left, top, right, bottom);
            }
            Rectangle whole = Ink(large), seen = Ink(small);
            Assert.True(whole.Width > 200 && whole.Height > 20, $"panel {whole}");
            Assert.InRange(seen.Left, whole.Left / 4 - 2, whole.Left / 4 + 2);
            Assert.InRange(seen.Top, whole.Top / 4 - 2, whole.Top / 4 + 2);
            Assert.InRange(seen.Right, whole.Right / 4 - 2, whole.Right / 4 + 2);
            Assert.InRange(seen.Bottom, whole.Bottom / 4 - 2, whole.Bottom / 4 + 2);
        }
        finally
        {
            (Gf.ListFormat.ShowDataDisplayMode, Gf.ListFormat.ShowDataDisplayTitle, Gf.ListFormat.PanelBackColourTransparent, Gf.ListFormat.PanelTextColour) = kept;
        }
    });
}