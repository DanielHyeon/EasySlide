using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using Axicultus.Core;
using Axicultus.Wpf.Captions;
using Xunit;

namespace Axicultus.Wpf.Tests.Shell;

// a054: a step's card shows the step's whole text (its words, every run of white space one space), wrapped in the card
// between words and ending in an ellipsis when it does not fit; its tip shows the same text wrapped.
public sealed partial class CaptionConsoleTests
{
    private const string CreedPage = "  나는 \t 그의 \r\n\r\n유일하신   아들,\v우리 주\u2028예수\n그리스도를 믿습니다.  \n";
    private const string CreedPageText = "나는 그의 유일하신 아들, 우리 주 예수 그리스도를 믿습니다.";
    private const string LongPage = "태초에 하나님이 천지를 창조하시니라 땅이 혼돈하고 공허하며 흑암이 깊음 위에 있고 하나님의 영은 수면 위에 운행하시니라 "
        + "하나님이 이르시되 빛이 있으라 하시니 빛이 있었고 빛이 하나님이 보시기에 좋았더라 하나님이 빛과 어둠을 나누사";

    [Fact]
    public Task APageStepsCardShowsAllTheLinesOfThePage() => FakeCaptionHost.WithConsole(async (console, session, host, _) =>
    {
        var editor = Assert.IsType<CaptionConsoleViewModel>(console.DataContext);
        console.ToggleOnAir();
        host.Show(new("text:a054-creed", "사도신경", CaptionItemKind.Text), [CreedPage, "둘째 쪽"], 0);
        await Pump(console, 200);
        Assert.Equal([CreedPageText, "둘째 쪽"], editor.Steps.Select(step => step.Text));
        Assert.Equal($"1/2 · {CreedPageText}", editor.Steps[0].Spoken); // read as it is (no word joiners)

        var (card, _, texts) = Card(console, 0);
        Assert.Equal((140, 62), (card.ActualWidth, card.ActualHeight)); // the card's size is kept
        var text = Assert.Single(texts);
        Assert.Equal(LyricWordBreaks.ForDisplay(CreedPageText), text.Text); // drawn with the captions' word breaks
        double line = text.FontSize * text.FontFamily.LineSpacing;
        // (the block is stretched to the card's room, so its desired height, clipped to that room, tells the lines it draws)
        double seen = text.DesiredSize.Height - text.Margin.Top - text.Margin.Bottom;
        Assert.True(seen > 1.5 * line, $"the text shows more than one line ({seen} high, a line {line})");
    });

    [Fact]
    public Task ACardsTextBreaksItsLinesBetweenWords() => FakeCaptionHost.WithConsole(async (console, session, host, _) =>
    {
        console.ToggleOnAir();
        host.Show(new("text:a054-long", "긴 글", CaptionItemKind.Text), [LongPage], 0);
        await Pump(console, 200);
        var text = Assert.Single(Card(console, 0).Texts);
        var (shown, starts) = LineStarts(text);
        Assert.True(starts.Count >= 2, $"the text wraps ({starts.Count} breaks)");
        Assert.All(starts, start => Assert.True(char.IsWhiteSpace(shown[start - 1]),
            $"a line starts inside a word: '{shown[..start].Replace("\u2060", "")}|{shown[start..].Replace("\u2060", "")}'"));
    });

    [Fact]
    public Task ALongPagesCardEndsInAnEllipsisAndItsTipWraps() => FakeCaptionHost.WithConsole(async (console, session, host, _) =>
    {
        console.ToggleOnAir();
        host.Show(new("text:a054-long", "긴 글", CaptionItemKind.Text), [LongPage, ""], 0);
        await Pump(console, 200);
        var (card, _, texts) = Card(console, 0);
        Assert.Equal((140, 62), (card.ActualWidth, card.ActualHeight));
        var text = Assert.Single(texts);
        Assert.Equal((TextWrapping.Wrap, TextTrimming.CharacterEllipsis), (text.TextWrapping, text.TextTrimming));
        Assert.True(text.ActualHeight <= card.ActualHeight - text.Margin.Top - text.Margin.Bottom + 0.5, $"the text {text.ActualHeight} high in the card");
        string drawn = Drawn(text);
        Assert.True(drawn.TrimEnd('|').EndsWith('\u2026') && !drawn.Contains("나누사"), $"the last line the card shows ends in an ellipsis: {drawn}");

        var tip = Assert.IsType<ToolTip>(card.ToolTip);
        tip.PlacementTarget = card;
        tip.IsOpen = true; // (as a hover opens it)
        try
        {
            await Pump(console, 100);
            var words = Assert.IsType<TextBlock>(tip.Content); // wrapped, not one line as wide as the page
            Assert.Equal((LyricWordBreaks.ForDisplay(LongPage), TextWrapping.Wrap, 400.0), (words.Text, words.TextWrapping, words.MaxWidth));
            Assert.True(words.ActualWidth <= 400 && words.ActualHeight > 2 * words.FontSize, $"the tip {words.ActualWidth}x{words.ActualHeight}");
        }
        finally { tip.IsOpen = false; }
        Assert.Null(Card(console, 1).Card.ToolTip); // an empty page has no tip
    });

    // The block's text as laid out and the index of each line's first character, from the characters' places.
    private static (string Text, List<int> Starts) LineStarts(TextBlock block)
    {
        var run = Assert.IsType<Run>(block.Inlines.FirstInline); // (the bound text, as one run)
        block.UpdateLayout();
        var starts = new List<int>();
        double top = run.ContentStart.GetCharacterRect(LogicalDirection.Forward).Top;
        for (int i = 1; i < run.Text.Length; i++)
        {
            double at = run.ContentStart.GetPositionAtOffset(i)!.GetCharacterRect(LogicalDirection.Forward).Top;
            if (at <= top + 1) continue;
            starts.Add(i);
            top = at;
        }
        return (run.Text, starts);
    }

    // The characters the block drew (its glyph runs, line by line), joiners left out.
    private static string Drawn(TextBlock block)
    {
        var drawn = new StringBuilder();
        void Walk(Drawing? drawing)
        {
            if (drawing is DrawingGroup group) foreach (var child in group.Children) Walk(child);
            else if (drawing is GlyphRunDrawing { GlyphRun.Characters: { } characters }) drawn.Append([.. characters]).Append('|');
        }
        Walk(VisualTreeHelper.GetDrawing(block));
        return drawn.Replace("\u2060", "").ToString();
    }
}
