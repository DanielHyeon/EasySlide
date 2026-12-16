using System.Globalization;
using System.Text.Json;
using System.Windows;
using System.Windows.Media;
using System.Xml.Linq;
using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol.Protocol;
using Xunit;

namespace Axicultus.Mcp.Tests;

/// <summary>The named looks of a drawn score (plain, hymn, modern): how one is chosen (by name, or at random without
/// repeating the previous random pick), faces this PC lacks, the lyric faces measured, and on the test songs the same
/// layout as plain with no syllables touching.</summary>
public class ScoreLookTests(Xunit.Abstractions.ITestOutputHelper output)
{
    /// <summary>A seam for a look named outright: it must not be asked.</summary>
    private static int NotAsked(int count) => throw new InvalidOperationException("a named look asked the random source");

    private static (ScoreLook Look, string From, List<string> Warnings) Choose(string? setting, string? argument, Func<int, int>? random = null, LookMemory? memory = null)
    {
        using var folder = new TempFolder();
        if (setting is not null) folder.File(@"Admin\Mcp\service-prep.json", $$"""{ "scoreLook": {{setting}} }""");
        var warnings = new List<string>();
        var (look, from) = ScoreLook.Choose(new DataRoot(folder.Path), argument, warnings, random ?? NotAsked, memory ?? new LookMemory());
        return (look, from, warnings);
    }

    [Fact]
    public void ANamedLookComesFromTheSettingOrTheArgumentAndIsAlwaysThatLook()
    {
        Assert.Equal(("plain", "setting scoreLook"), (Choose("\"plain\"", null).Look.Name, Choose("\"plain\"", null).From));
        Assert.Equal(("plain", "argument look"), (Choose(null, "plain").Look.Name, Choose(null, "plain").From));
        Assert.True(ScoreLook.Plain.IsPlain);
        Assert.Equal(("hymn", "setting scoreLook"), (Choose("\"hymn\"", null).Look.Name, Choose("\"hymn\"", null).From));
        Assert.Equal("modern", Choose("\" Modern \"", null).Look.Name); // case and spaces ignored
        // The argument is for one song and wins over the setting.
        Assert.Equal(("modern", "argument look"), (Choose("\"hymn\"", "modern").Look.Name, Choose("\"hymn\"", "modern").From));
        Assert.Equal("hymn", Choose(null, "HYMN").Look.Name);
        Assert.Empty(Choose("\"hymn\"", "modern").Warnings);
    }

    [Theory]
    [InlineData("\"fancy\"", null, "fancy", "setting scoreLook")]
    [InlineData(null, "gold", "gold", "argument look")]
    [InlineData("\"hymn\"", "gold", "gold", "argument look")]
    public void AnUnknownLookIsDrawnPlainAndTheAnswerSaysSo(string? setting, string? argument, string name, string from)
    {
        var (look, source, warnings) = Choose(setting, argument);
        Assert.Equal("plain", look.Name);
        Assert.StartsWith(from, source);
        var warning = Assert.Single(warnings);
        Assert.Contains($"\"{name}\"", warning);
        Assert.Contains("plain, hymn, modern, random", warning);
        Assert.Contains("drawn plain", warning);
    }

    [Theory]
    [InlineData(0, "plain")]
    [InlineData(1, "hymn")]
    [InlineData(2, "modern")]
    public void WithoutSettingOrArgumentTheLookIsPickedAtRandomAmongTheThree(int number, string name)
    {
        var asked = new List<int>();
        var (look, from, warnings) = Choose(null, null, n => { asked.Add(n); return number; });
        Assert.Equal((name, "picked at random (default)"), (look.Name, from));
        Assert.Equal([3], asked); // the first random pick of a server: any of the three
        Assert.Empty(warnings);
    }

    [Fact]
    public void RandomInTheSettingOrTheArgumentPicksAtRandomAndTheArgumentWinsBothWays()
    {
        Assert.Equal(("hymn", "picked at random (setting scoreLook)"), (Choose("\"random\"", null, _ => 1).Look.Name, Choose("\"random\"", null, _ => 1).From));
        Assert.Equal(("modern", "picked at random (argument look)"), (Choose(null, " Random ", _ => 2).Look.Name, Choose(null, " Random ", _ => 2).From));
        // A named argument over random in the setting, and random in the argument over a named setting.
        Assert.Equal(("hymn", "argument look"), (Choose("\"random\"", "hymn").Look.Name, Choose("\"random\"", "hymn").From));
        Assert.Equal(("plain", "picked at random (argument look)"), (Choose("\"hymn\"", "RANDOM", _ => 0).Look.Name, Choose("\"hymn\"", "RANDOM", _ => 0).From));
        Assert.Equal(("modern", "picked at random (argument look)"), (Choose("\"hymn\"", "random", _ => 2).Look.Name, Choose("\"hymn\"", "random", _ => 2).From));
        Assert.Empty(Choose("\"random\"", "random", _ => 0).Warnings);
    }

    [Fact]
    public void ARandomPickIsNeverThePreviousRandomPick()
    {
        // A source that always gives the same number still alternates: after the first, two looks are left to pick from.
        var memory = new LookMemory();
        var asked = new List<int>();
        var same = Enumerable.Range(0, 6).Select(_ => Choose(null, null, n => { asked.Add(n); return 0; }, memory).Look.Name).ToList();
        Assert.Equal(["plain", "hymn", "plain", "hymn", "plain", "hymn"], same);
        Assert.Equal([3, 2, 2, 2, 2, 2], asked);

        var seeded = new Random(20261216);
        var picks = Enumerable.Range(0, 300).Select(_ => Choose(null, "random", seeded.Next, memory).Look.Name).ToList();
        Assert.All(picks.Zip(picks.Skip(1)), pair => Assert.NotEqual(pair.First, pair.Second));
        Assert.NotEqual("hymn", picks[0]); // the memory goes on from the six above
        Assert.Equal(["hymn", "modern", "plain"], picks.Distinct().Order());
    }

    [Fact]
    public void ALookNamedBetweenTwoRandomPicksDoesNotChangeWhatTheNextMayNotRepeat()
    {
        var memory = new LookMemory();
        Assert.Equal("plain", Choose(null, null, _ => 0, memory).Look.Name);
        // Named modern (argument), then named hymn (setting), and an unknown name drawn plain: none counts as a random pick.
        Assert.Equal("modern", Choose(null, "modern", memory: memory).Look.Name);
        Assert.Equal("hymn", Choose("\"hymn\"", null, memory: memory).Look.Name);
        Assert.Equal("plain", Choose(null, "gold", memory: memory).Look.Name);
        // Still plain is the one left out: index 1 of hymn, modern is modern (had modern been remembered, it would be hymn).
        Assert.Equal("modern", Choose(null, null, _ => 1, memory).Look.Name);
        Assert.Equal("plain", Choose(null, null, _ => 0, memory).Look.Name); // now modern is left out: index 0 of plain, hymn
    }

    [Fact]
    public void EachScoreToolsWithoutAMemoryHasItsOwnAndTheServerGivesOneToAll()
    {
        // The MCP SDK makes a ScoreTools for each call with ActivatorUtilities: the server's singleton is given to each.
        using var folder = new TempFolder();
        var services = new ServiceCollection();
        services.AddSingleton(new DataRoot(folder.Path)).AddSingleton<JobStore>().AddSingleton<LookMemory>();
        using var provider = services.BuildServiceProvider();
        var first = ActivatorUtilities.CreateInstance<ScoreTools>(provider);
        var second = ActivatorUtilities.CreateInstance<ScoreTools>(provider);
        Assert.Same(provider.GetRequiredService<LookMemory>(), first.Looks);
        Assert.Same(first.Looks, second.Looks);

        var root = new DataRoot(folder.Path);
        Assert.NotSame(new ScoreTools(root, new JobStore(root)).Looks, new ScoreTools(root, new JobStore(root)).Looks);
    }

    [Fact]
    public void AFaceThisPcLacksFallsBackToPlainsFaceForItsRoleAndIsNamed()
    {
        // A real face only: Malgun Gothic Bold has its own file; HYGothic-Extra has no bold of its own (WPF would thicken it).
        Assert.Equal("malgunbd.ttf", Path.GetFileName(ScoreLook.PlainLyrics.File())?.ToLowerInvariant());
        Assert.Null(new LookFace("HYGothic-Extra", 700).File());
        Assert.Null(new LookFace("No Such Face Axicultus", 400).File());

        var missing = new LookFace("No Such Face Axicultus", 400);
        var paint = (ScoreLook.Hymn with { Lyrics = missing, Title = missing, Number = missing }).Resolve();
        Assert.Equal(ScoreLook.PlainLyrics, paint.Lyrics);
        Assert.Equal(ScoreLook.PlainTitle, paint.Title);
        Assert.Equal(ScoreLook.PlainLyrics, paint.Number); // the number falls back to the lyrics' face
        Assert.Equal(["No Such Face Axicultus Regular (lyrics): not on this PC", "No Such Face Axicultus Regular (title): not on this PC",
            "No Such Face Axicultus Regular (verse number): not on this PC"], paint.Missing);
        // The colours stay the look's; the answer names each role's face as drawn.
        var faces = ScoreLook.Describe(ScoreLook.Hymn, paint.Lyrics, paint.Title, paint.Number);
        Assert.StartsWith("lyrics: Malgun Gothic Bold", faces[0]);
        Assert.Contains(ScoreLook.Hymn.LyricColor, faces[0]);

        // A face this PC has but that was not measured for lyrics is not used for them, and is named.
        var unmeasured = (ScoreLook.Modern with { Lyrics = new LookFace(ScoreLyrics.Family, 400) }).Resolve();
        Assert.Equal(ScoreLook.PlainLyrics, unmeasured.Lyrics);
        Assert.Contains("Malgun Gothic Regular (lyrics): not measured for lyrics", unmeasured.Missing);
    }

    [Fact]
    public void EveryLooksHaloAndMeasuredFaceLeaveTheSmallestGapInsideWhatMuseScoreKeepsBetweenSyllables()
    {
        // MuseScore keeps the regular face's syllables GapEm + BoldExtraEm apart; a look's syllable is centred where the
        // regular one was, so two neighbours close by at most the measured extra, and each halo takes its width on each side.
        foreach (var look in ScoreLook.All)
        {
            double extra = ScoreLook.MeasuredExtraEm[look.Lyrics];
            Assert.True(extra + 2 * look.HaloEm + ScoreLook.MinVisibleGapEm <= ScoreLyrics.GapEm + ScoreLyrics.BoldExtraEm,
                $"{look.Name}: {extra} + 2 x {look.HaloEm} + {ScoreLook.MinVisibleGapEm}");
        }
        Assert.Equal(ScoreLook.PlainLyrics, ScoreLook.Plain.Lyrics);
    }

    [Fact]
    public void TheMeasuredLyricFacesAreNoWiderThanMeasuredOverAllHangulSyllables()
    {
        // Every one of the 11172 Hangul syllables: the face's ink width less Malgun Gothic regular's (which MuseScore lays
        // out), in em. The constant is the largest, rounded up by at most 0.005 em.
        var regular = new Typeface(new FontFamily(ScoreLyrics.Family), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
        static double Ink(string text, Typeface face) =>
            new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, face, 100, Brushes.Black, 1.0).BuildGeometry(new Point(0, 0)).Bounds.Width / 100;
        var found = ScoreLyrics.OnSta(() => ScoreLook.MeasuredExtraEm.Keys.Where(f => f.File() is not null).ToDictionary(f => f, f =>
        {
            var face = f.Typeface;
            double most = double.MinValue;
            for (char c = '가'; c <= '힣'; c++) most = Math.Max(most, Ink(c.ToString(), face) - Ink(c.ToString(), regular));
            return most;
        }));
        Assert.Contains(ScoreLook.PlainLyrics, found.Keys);
        string measured = string.Join("; ", found.Select(f => $"{f.Key} {f.Value:0.0000}"));
        foreach (var (face, most) in found)
            Assert.True(ScoreLook.MeasuredExtraEm[face] - most is >= 0 and <= 0.005, measured);
    }

    // The widest syllables of HYGothic-Extra over Malgun Gothic regular (0.177 to 0.192 em), one per sixteenth note, each bar a phrase:
    // MuseScore keeps them only lyricsMinDistance apart, the closest a look's syllables come; the first with a verse number.
    private static string Wide()
    {
        // Twelve sixteenths and a quarter, then a whole note: the long notes take the line's stretch.
        const string bar = "C4:s D4:s E4:s F4:s G4:s F4:s E4:s D4:s C4:s D4:s E4:s F4:s G4:q";
        const string words = "넘 넙 넓 넒 뎴 덼 닗 녏 넘 넙 넓 넒 뎴 덼";
        var document = XDocument.Parse(Scores.Words(Scores.Xml("4/4", bar, "C4:w", bar, "C4:w"), $"{words}/ {words}//"));
        var first = document.Descendants("lyric").First().Element("text")!;
        first.Value = "1. " + first.Value;
        return document.ToString();
    }

    public static TheoryData<string, string> Songs() => new()
    {
        { "melody", Scores.Words(Scores.Xml("4/4", ScoreToolsTests.Melody), "주님의 크신 은혜/ 우리 모두 구원받아/ 영원토록 찬양") },
        { "hymn", ScoreLyricsTests.Hymn() },
        { "wide", Wide() },
    };

    private static async Task<ScoreDeckResult> DeckAsync(TempFolder folder, string name, string xml, string? setting, string? look)
    {
        var root = new DataRoot(Directory.CreateDirectory(Path.Combine(folder.Path, name)).FullName);
        if (setting is not null) folder.File($@"{name}\Admin\Mcp\service-prep.json", $$"""{ "scoreLook": "{{setting}}" }""");
        string path = folder.File($"{name}.musicxml", xml);
        var answer = await new ScoreTools(root, Scores.Jobs(root)).ScoreDeckCreate(path, "시험 곡 (C) 콘티.pptx", look: look);
        return JsonSerializer.Deserialize<ScoreDeckResult>(((TextContentBlock)answer.Content[0]).Text, ReadTools.Json)!;
    }

    [MuseScoreTheory]
    [MemberData(nameof(Songs))]
    public async Task EveryLookKeepsPlainsLayoutAndNoSyllablesTouch(string song, string xml)
    {
        using var folder = new TempFolder();
        var plain = await DeckAsync(folder, "plain", xml, null, "plain");
        Assert.Equal(("plain", "argument look"), (plain.Look!.Name, plain.Look.From));
        // hymn chosen by the setting, modern by the argument.
        foreach (var (look, setting, argument) in new[] { (ScoreLook.Hymn, "hymn", (string?)null), (ScoreLook.Modern, null, "modern") })
        {
            var deck = await DeckAsync(folder, look.Name, xml, setting, argument);
            output.WriteLine($"{song} {look.Name}: {deck.LyricDrawing.Face}, letters {deck.LyricDrawing.SmallestGapEm} em apart (plain {plain.LyricDrawing.SmallestGapEm}), halos {deck.LyricDrawing.SmallestGapBetweenHalosEm}; {deck.LyricDrawing.Note}");
            Assert.Equal(look.Name, deck.Look!.Name);
            Assert.Equal(setting is null ? "argument look" : "setting scoreLook", deck.Look.From);
            // Letters only: the same slides, lines, warnings and syllables, each where plain put it (no word pull).
            Assert.Equal(plain.Slides.Count, deck.Slides.Count);
            Assert.Equal(JsonSerializer.Serialize(plain.Lines), JsonSerializer.Serialize(deck.Lines));
            Assert.Equal(plain.Warnings, deck.Warnings);
            var lyrics = deck.LyricDrawing;
            Assert.Equal(plain.LyricDrawing.Syllables, lyrics.Syllables);
            Assert.Empty(lyrics.Problems);
            Assert.Equal(look.HaloEm, lyrics.HaloEm);
            output.WriteLine($"{song} {look.Name}: {lyrics.Face}, letters {lyrics.SmallestGapEm} em apart (plain {plain.LyricDrawing.SmallestGapEm}), halos {lyrics.SmallestGapBetweenHalosEm}");
            Assert.True(lyrics.SmallestGapBetweenHalosEm >= ScoreLook.MinVisibleGapEm, $"{song} {look.Name}: {lyrics.SmallestGapBetweenHalosEm} em between halos");
            if (look.Lyrics.File() is not null)
            {
                Assert.Null(lyrics.Note);
                Assert.StartsWith(look.Lyrics.ToString(), lyrics.Face);
                Assert.Null(deck.Look.MissingFaces);
            }
            Assert.Equal(plain.Slides.Count, Directory.GetFiles(deck.Folder, "slide-*.png").Length);
            Assert.Contains("\"look\"", File.ReadAllText(Path.Combine(deck.Folder, "deck.json")));
        }
    }

    [MuseScoreFact]
    public async Task ALooksSyllablesAreCentredWherePlainsAre()
    {
        using var folder = new TempFolder();
        var engine = Axicultus.ScoreEditor.MuseScoreEngine.Find()!;
        var unfolded = ScoreUnfold.Unfold(Scores.Parse(Wide()));
        var drawn = MusicXmlScore.Parse(unfolded.Document);
        var plan = ScoreLayout.Plan(drawn.Measures, unfolded.VerseStarts);
        var layout = await ScoreDeck.LayoutAsync(engine, unfolded.Document, plan, ScoreLyrics.DefaultSize, drawn, Path.Combine(folder.Path, "layout"), default);
        var (_, plain, plainClear) = await ScoreDeck.PicturesAsync(engine, layout, ScoreLyrics.DefaultSize, 0, drawn, default);
        var (pages, hymn, clear) = await ScoreDeck.PicturesAsync(engine, layout, ScoreLyrics.DefaultSize, 0, drawn, default, ScoreLook.Hymn.Resolve());
        Assert.False(plainClear);
        Assert.True(clear); // the look's pages are transparent already, coloured
        Assert.Equal(plain.Placed.Select(p => (p.Slide, p.Text)), hymn.Placed.Select(p => (p.Slide, p.Text)));
        foreach (var (a, b) in plain.Placed.Zip(hymn.Placed)) Assert.InRange(b.Centre - a.Centre, -1.0, 1.0);
        Assert.Equal("1. 넘", hymn.Placed[0].Text);
    }
}
