using System.Drawing;
using System.Windows.Forms;
using Axicultus.Module;
using Xunit;

namespace Axicultus.Tests;

// A font of the display font caches is shared by every caller. Gf.GetOneRegionHeight replaced (and disposed) the font
// it was given, which can be one of those: every later measure with it then threw "Parameter is not valid" (caught,
// measured as empty), as the harness logs showed in most runs.
public class SharedFontTests
{
    [Fact]
    public void ARegionMeasureDoesNotDisposeAFontOfTheFontCache()
    {
        MonitorPresentationTests.RunOnSta(() =>
        {
            using var bitmap = new Bitmap(10, 10);
            var g = Graphics.FromImage(bitmap);
            try
            {
                using var start = new Font("Arial", 40);
                Font font = start;
                // ReduceFontToFit hands back a font of the cache once it has made the font smaller.
                Gf.ReduceFontToFit(g, "a line far too wide for the width given", ref font, 60, 20);
                Assert.NotSame(start, font);
                Assert.True(Gf.IsSharedFont(font));
                Font cached = font;

                var song = new SongSettings { FolderNo = 1 };
                using var rows = song.LyricsAndNotationsList;
                rows.Items.Add(new ListViewItem(["", "", "line", "", ""]));
                for (int region = 0; region < song.Lyrics.Length; region++)
                    song.Lyrics[region] = new SongLyrics { Text = "Heading", Font = start, FS_Font = start, ChorusFont = start, FS_Width = 500, FS_Height = 100 };
                ImageTransitionControl box = null!;
                Font notations = null!;
                Gf.GetOneRegionHeight(song, ref box, 2, rows, ref g, 0, 0, 0, true, ref font, ref notations, 0, false, false);

                var size = g.MeasureString("A", cached); // threw ArgumentException when the cached font was disposed
                Assert.True(size.Height > 0);
                if (!Gf.IsSharedFont(font)) font.Dispose();
                notations?.Dispose();
            }
            finally { g.Dispose(); }
        });
    }
}
