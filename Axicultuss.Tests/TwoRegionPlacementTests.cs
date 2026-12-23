using System;
using System.Drawing;
using System.Linq;
using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Windows.Forms;
using Axicultus.Module;
using Xunit;

namespace Axicultus.Tests;

// a034: where gfDisplay draws the two regions of a two-language song. The WPF app's OutputWindowViewModel follows these
// numbers (Axicultus.Tests LyricRowHeightTests): region 1's text is aligned in the room above region 2's top, and
// region 2 starts a 30th of the screen height below the end of region 1's text, not at its own top.
public class TwoRegionPlacementTests
{
    private const int Height = 1080, Top1 = 108, Top2 = 540, Area = 950, Border = 23;

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void Region2FollowsTheTextOfRegion1_WhichIsAlignedAboveRegion2sTop(int verticalAlign)
    {
        OnSta(() =>
        {
            var (first, second, row, _) = Draw("[1]\r\nAmazing grace\r\n[region 2]\r\n[1]\r\n놀라운 은혜", slide: 1, verticalAlign);

            // GetOneRegionHeight: region 1 is as high as its display lines; region 2, never measured, as its whole room.
            int free = Top2 - Top1 - row;
            int offset = verticalAlign switch { 0 => 0, 1 => (Area - Top1 - (row + RoomOfRegion2())) / 2, _ => Area - Top1 - (row + RoomOfRegion2()) };
            Assert.InRange(offset, verticalAlign == 0 ? 0 : free * verticalAlign / 2 - 2, free * verticalAlign / 2 + 2);
            Assert.Equal(Top1 + Border + offset, first);
            Assert.Equal(first + row + Height / 30, second);
        });
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void AScreenWhereRegion2HasEnded_HasRegion1InTheWholeRoom(int verticalAlign)
    {
        OnSta(() =>
        {
            // Region 2 has one screen, region 1 two (a blank line ends a screen).
            var (first, _, row, _) = Draw("[1]\r\nAmazing grace\r\n\r\nhow sweet\r\n[region 2]\r\n[1]\r\n놀라운 은혜", slide: 2, verticalAlign);

            Assert.Equal(Top1 + Border + (verticalAlign == 0 ? 0 : (Area - Top1 - row) / 2), first);
        });
    }

    [Theory]
    [InlineData(2, 2)] // a verse that only region 2 has
    [InlineData(1, 1)] // "region 2 only" chosen for the display
    public void Region2AloneIsDrawnAtTheTopOfRegion1(int showLyrics, int slide)
    {
        OnSta(() =>
        {
            var (_, second, _, _) = Draw("[1]\r\nAmazing grace\r\n[region 2]\r\n[1]\r\n놀라운 은혜\r\n[2]\r\n둘째 절", slide, verticalAlign: 0, showLyrics);

            Assert.Equal(Top1 + Border, second);
        });
    }

    // A long verse of region 2 is shrunk into its whole room (gfSlides: FS_Height), wherever region 1's text ends:
    // the letters are as large with bottom alignment as with top alignment. With bottom alignment region 2 starts a
    // 30th of the height below its own top, so it ends below its room. The WPF app keeps the same room for the same
    // reason (OutputWindowViewModel.UpdateBodyViewportBounds). Measured: rows of 48 px at both alignments.
    [Fact]
    public void Region2KeepsItsWholeRoom_WhereverRegion1Ends()
    {
        OnSta(() =>
        {
            const int lines = 9;
            string lyrics = "[1]\r\nAmazing grace\r\n[region 2]\r\n[1]\r\n" + string.Join("\r\n", Enumerable.Range(1, lines).Select(i => $"줄 {i}"));
            var top = Draw(lyrics, slide: 1, verticalAlign: 0);
            var bottom = Draw(lyrics, slide: 1, verticalAlign: 2);

            int row2 = top.Song.Lyrics[1].FS_OneLyricAndNotationHeight;
            Assert.Equal(1, top.Song.TotalSlides);
            Assert.InRange(row2, 1, top.Row - 1);
            Assert.Equal(row2, bottom.Song.Lyrics[1].FS_OneLyricAndNotationHeight);
            Assert.Equal(Top2 + Border + Height / 30, bottom.Second);
            Assert.True(bottom.Second + lines * row2 > Top2 + Border + RoomOfRegion2(), $"rows of {row2}");
        });
    }

    // GetOneRegionHeight(1): (int)((int)(room / spacing) * spacing) with spacing 1.
    private static int RoomOfRegion2() => Area - Top2;

    private static (int First, int Second, int Row, SongSettings Song) Draw(string lyrics, int slide, int verticalAlign, int showLyrics = 2)
    {
        Gf.InitializeVerseHeadings();
        const int folder = Gf.MAXSONGSFOLDERS - 1;
        var song = new SongSettings { Type = "D", FolderNo = folder, CompleteLyrics = lyrics };
        using var rows = song.LyricsAndNotationsList;
        using var font = new Font("Malgun Gothic", 36);
        song.Lyrics[0] = new SongLyrics { Font = font, FS_Font = font, ChorusFont = font, FS_Width = 1920, FS_Top = Top1, FS_Height = Area - Top1, FS_Height_R2Bound = Top2 - Top1 };
        song.Lyrics[1] = new SongLyrics { Font = font, FS_Font = font, ChorusFont = font, FS_Width = 1920, FS_Top = Top2, FS_Height = Area - Top2, FS_Height_R2Bound = Area - Top2 };
        song.Lyrics[2] = new SongLyrics { Font = font, FS_Font = font, ChorusFont = font, FS_Width = 1920, FS_Top = Top1, Text = "" };
        song.Format.ShowLyrics = showLyrics;
        song.Format.ShowSongHeadings = 0;
        double spacing0 = Gf.Folders[folder].FontSpacingFactor[0], spacing1 = Gf.Folders[folder].FontSpacingFactor[1];
        bool overflow = Gf.TextLayout.AutoTextOverflow, line = Gf.TextLayout.LineBetweenRegions, largest = Gf.TextLayout.UseLargestFontSize;
        int bufferHeight = Gf.OutputScreen.BufferHeight, border = Gf.OutputScreen.TopBorderSize;
        try
        {
            Gf.Folders[folder].FontSpacingFactor[0] = Gf.Folders[folder].FontSpacingFactor[1] = 1.0;
            Gf.TextLayout.AutoTextOverflow = true;
            Gf.TextLayout.LineBetweenRegions = false;
            Gf.TextLayout.UseLargestFontSize = false; // as the saved options are read (TextLayoutOptions.Load)
            Gf.OutputScreen.BufferHeight = Height;
            Gf.OutputScreen.TopBorderSize = Border;
            Gf.FormatDisplayLyrics(song, PrepareSlides: true, UseStoredSequence: false);
            Assert.True(song.TotalSlides >= slide, $"{song.TotalSlides} slides");
            song.CurSlide = slide;

            using var bitmap = new Bitmap(1920, Height);
            using var g = Graphics.FromImage(bitmap);
            using var picture = new ImageTransitionControl();
            var render = typeof(Gf).GetMethod("RenderSongRegions", BindingFlags.NonPublic | BindingFlags.Static);
            Assert.NotNull(render);
            // useShadowFont, useOutlineFont, showNotations, showInterlace, showVerticalAlign, interlaceEnabled, fitAllIntoOneScreen
            render.Invoke(null, [song, picture, rows, g, 0, 0, 0, 0, verticalAlign, false, false]);
            return (song.Lyrics[0].FS_TopOffset, song.Lyrics[1].FS_TopOffset, song.Lyrics[0].FS_OneLyricAndNotationHeight, song);
        }
        finally
        {
            Gf.Folders[folder].FontSpacingFactor[0] = spacing0;
            Gf.Folders[folder].FontSpacingFactor[1] = spacing1;
            Gf.TextLayout.AutoTextOverflow = overflow;
            Gf.TextLayout.LineBetweenRegions = line;
            Gf.TextLayout.UseLargestFontSize = largest;
            Gf.OutputScreen.BufferHeight = bufferHeight;
            Gf.OutputScreen.TopBorderSize = border;
        }
    }

    private static void OnSta(Action check)
    {
        Exception failure = null;
        var thread = new Thread(() => failure = Record.Exception(check)) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(30)));
        if (failure != null)
            ExceptionDispatchInfo.Throw(failure);
    }
}
