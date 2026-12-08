using System.Drawing;
using System.Windows.Forms;
using Xunit;

namespace Axicultus.Tests;

public class LyricsMonitorStyleTests
{
    [Fact]
    public void TheOptionsGiveTheFontStyleAndTheChordSize()
    {
        var style = new LyricsMonitorStyle { Bold = true, Underline = true, FontSize = 24, NotationsFontSize = 18 };
        Assert.Equal(FontStyle.Bold | FontStyle.Underline, style.Style);
        Assert.Equal(0.75f, style.NotationScale);
        Assert.Equal(FontStyle.Regular, new LyricsMonitorStyle().Style);
        Assert.Equal(1f, new LyricsMonitorStyle().NotationScale);
    }

    [Fact]
    public void OnlyTheChordLinesTakeTheNotationFont()
    {
        MonitorPresentationTests.RunOnSta(() =>
        {
            using var box = new RichTextBox();
            using var lyricsFont = new Font("Microsoft Sans Serif", 20f);
            using var chordFont = new Font("Microsoft Sans Serif", 12f);
            box.Font = lyricsFont;
            box.Text = "C      G »\nAmazing grace\nhow sweet\nF  C »\nthe sound";
            Gf.FormatNotationLines(box, chordFont);

            float SizeAt(int index)
            {
                box.Select(index, 1);
                return box.SelectionFont!.Size;
            }
            // (the box keeps sizes in its own units: 20 reads back as 19.8)
            void Chord(int index) => Assert.InRange(SizeAt(index), 11.5f, 12.5f);
            void Lyrics(int index) => Assert.InRange(SizeAt(index), 19.5f, 20.5f);
            string text = box.Text;
            Chord(0);
            Lyrics(text.IndexOf("Amazing"));
            Lyrics(text.IndexOf("how"));
            Chord(text.IndexOf("F  C"));
            Lyrics(text.IndexOf("the sound"));
        });
    }
}
