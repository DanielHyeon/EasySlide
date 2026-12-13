using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Axicultus.Wpf.Captions;
using Xunit;

namespace Axicultus.Wpf.Tests.Shell;

// A score row on air and the item after it (a text, another score, a deck that cannot be read): what goes out to OBS.
public sealed partial class CaptionConsoleTests
{
    private static string ScoreDeck(DirectoryInfo directory, string name) =>
        CaptionScorePictureTests.WriteDeck(directory.CreateSubdirectory(name).FullName, [CaptionScorePictureTests.ScorePng()],
            CaptionScorePictureTests.Image(0, CaptionScorePictureTests.Full, CaptionScorePictureTests.Wide));

    private static string Sent(PublishedCaption caption) => $"{caption.Text.Replace("\n", "/")}|{(caption.Image == null ? "-" : caption.Image.Length)}";

    [Fact]
    public Task AScoreRowOnAirGoesWithTheItemAfterIt() => FakeCaptionHost.WithConsole(async (console, session, host, directory) =>
    {
        var sent = new List<string>();
        session.PublishedChanged += caption => sent.Add(Sent(caption));
        console.ToggleOnAir();
        console.ScoreOnly.IsChecked = true;
        CaptionItem Deck(string name, string path) => new("ppt:" + name, name, CaptionItemKind.PowerPoint, path, 1);
        string a = ScoreDeck(directory, "a"), b = ScoreDeck(directory, "b");

        host.ShowDeck(Deck("a", a));
        Assert.True(await Until(console, () => session.Published.Image != null), "score a: " + string.Join(" > ", sent));
        string first = session.Published.Image!;

        sent.Clear();
        host.Show(new("text:t", "본문", CaptionItemKind.Text), ["말씀 한 쪽"], 0);
        await Pump(console, 400);
        Assert.True(("말씀 한 쪽", null) == (session.Published.Text, session.Published.Image), "text after score: " + string.Join(" > ", sent));

        sent.Clear();
        host.ShowDeck(Deck("b", b));
        Assert.True(await Until(console, () => session.Published.Image != null), "score b: " + string.Join(" > ", sent));
        Assert.DoesNotContain(sent, one => one.EndsWith("|" + first.Length) && one.StartsWith("말씀")); // (never the text with a score)

        // a text picked before the deck before it is read
        sent.Clear();
        host.ShowDeck(Deck("a", a));
        host.Show(new("text:u", "기도", CaptionItemKind.Text), ["기도 한 쪽"], 0);
        await Pump(console, 1500);
        Assert.True(("기도 한 쪽", null) == (session.Published.Text, session.Published.Image), "text before the deck is read: " + string.Join(" > ", sent));

        // a deck that cannot be read after a score
        host.ShowDeck(Deck("b", b));
        Assert.True(await Until(console, () => session.Published.Image != null));
        sent.Clear();
        host.ShowDeck(Deck("old", Path.Combine(directory.FullName, "옛.ppt")));
        await Pump(console, 800);
        Assert.True(session.Published.Image == null, "unreadable deck after a score: " + string.Join(" > ", sent));
    });
}
