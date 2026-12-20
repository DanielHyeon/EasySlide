using System.IO.Compression;
using System.Text.Json;
using System.Xml.Linq;
using ModelContextProtocol.Protocol;
using Xunit;

namespace Axicultus.Mcp.Tests;

/// <summary>The lyrics in Malgun Gothic Bold at the size of setting scoreLyricSize, and the plan that makes room for them.</summary>
public class ScoreLyricsTests
{
    [Theory]
    [InlineData("6", 6)]
    [InlineData("30", 30)]
    [InlineData("20", 20)]
    [InlineData("\"13\"", 13)]
    public void TheLyricSizeComesFromTheSettingsFile(string value, int expected)
    {
        using var folder = new TempFolder();
        folder.File(@"Admin\Mcp\service-prep.json", $$"""{ "scoreLyricSize": {{value}} }""");
        Assert.Equal(expected, ScoreLyrics.SizeSetting(new DataRoot(folder.Path)));
    }

    [Theory]
    [InlineData("5")]
    [InlineData("31")]
    [InlineData("-15")]
    [InlineData("15.5")]
    [InlineData("\"large\"")]
    [InlineData("true")]
    [InlineData("null")]
    [InlineData("[17]")]
    public void ALyricSizeOutOfRangeOrUnreadableGivesTheDefault(string value)
    {
        using var folder = new TempFolder();
        folder.File(@"Admin\Mcp\service-prep.json", $$"""{ "scoreLyricSize": {{value}} }""");
        Assert.Equal(ScoreLyrics.DefaultSize, ScoreLyrics.SizeSetting(new DataRoot(folder.Path)));
    }

    [Fact]
    public void WithoutTheSettingTheLyricSizeIs17()
    {
        Assert.Equal(17, ScoreLyrics.DefaultSize);
        using var folder = new TempFolder();
        Assert.Equal(ScoreLyrics.DefaultSize, ScoreLyrics.SizeSetting(new DataRoot(folder.Path)));
        folder.File(@"Admin\Mcp\service-prep.json", """{ "scoreBackgroundWash": 40 }""");
        Assert.Equal(ScoreLyrics.DefaultSize, ScoreLyrics.SizeSetting(new DataRoot(folder.Path)));
    }

    [Fact]
    public void TheBoldFaceIsMalgunGothicsOwnBoldFile()
    {
        // Not the regular face thickened by WPF: the bold font file, without simulation.
        Assert.Equal("malgunbd.ttf", Path.GetFileName(ScoreLyrics.BoldFace())?.ToLowerInvariant());
        Assert.True(ScoreLyrics.Width("가") > 0.8 && ScoreLyrics.Width("가") < 1);
    }

    [Fact]
    public void TheMusicXmlHandedToMuseScoreAsksForBoldLyricsAtTheSizeWithRoomBetweenTheLines()
    {
        var unfolded = Scores.Parse(Scores.Xml("4/4", "C4:w", "C4:w")).Document;
        var plan = ScoreLayout.Plan(MusicXmlScore.Parse(unfolded).Measures, [0], 17);
        var defaults = ScoreDeck.ProjectionCopy(unfolded, plan, 17).Root!.Element("defaults")!;
        var lyric = defaults.Element("lyric-font")!;
        Assert.Equal(("Malgun Gothic", "17", "bold"), ((string?)lyric.Attribute("font-family"), (string?)lyric.Attribute("font-size"), (string?)lyric.Attribute("font-weight")));
        // The word font (tempo words, chord symbols) is as before.
        Assert.Equal("9", (string?)defaults.Element("word-font")!.Attribute("font-size"));
        Assert.Equal("102", defaults.Element("system-layout")!.Element("system-distance")!.Value);
        Assert.Equal(90, ScoreDeck.SystemDistance(11));
        Assert.Equal(128, ScoreDeck.SystemDistance(30));
    }

    [Theory]
    [InlineData(true, "255")]
    [InlineData(false, "0")]
    public void TheStyleInsideTheMsczAsksForBoldLyricsAtTheSize(bool white, string color)
    {
        using var folder = new TempFolder();
        string mscz = folder.File("score.mscz");
        using (var zip = ZipFile.Open(mscz, ZipArchiveMode.Create))
        using (var writer = new StreamWriter(zip.CreateEntry("score_style.mss").Open()))
            writer.Write("""<museScore version="4.60"><Style><lyricsOddFontSize>11</lyricsOddFontSize><lyricsOddFontStyle>0</lyricsOddFontStyle><showHeader>1</showHeader></Style></museScore>""");
        ScoreDeck.SetStyle(mscz, 17, white);

        XElement style;
        using (var zip = ZipFile.OpenRead(mscz))
        using (var stream = zip.GetEntry("score_style.mss")!.Open())
            style = XDocument.Load(stream).Root!.Element("Style")!;
        foreach (string side in new[] { "Odd", "Even" })
        {
            Assert.Equal("17", Assert.Single(style.Elements($"lyrics{side}FontSize")).Value);
            Assert.Equal("1", Assert.Single(style.Elements($"lyrics{side}FontStyle")).Value);
            var c = Assert.Single(style.Elements($"lyrics{side}Color"));
            Assert.Equal((color, color, color, "255"), ((string?)c.Attribute("r"), (string?)c.Attribute("g"), (string?)c.Attribute("b"), (string?)c.Attribute("a")));
        }
        Assert.Equal("1.02", style.Element("lyricsMinDistance")!.Value);
        Assert.Equal("0", Assert.Single(style.Elements("enableIndentationOnFirstSystem")).Value); // the first line is not indented
        Assert.Equal(("1.2", "0.8", "1"), (Assert.Single(style.Elements("measureSpacing")).Value, Assert.Single(style.Elements("barNoteDistance")).Value,
            Assert.Single(style.Elements("noteBarDistance")).Value));
        Assert.Equal("0", Assert.Single(style.Elements("showHeader")).Value);
    }

    private static int WordPull(string? value)
    {
        using var folder = new TempFolder();
        if (value is not null) folder.File(@"Admin\Mcp\service-prep.json", $$"""{ "scoreWordPull": {{value}} }""");
        return ScoreLyrics.WordPullSetting(new DataRoot(folder.Path));
    }

    [Theory]
    [InlineData("0", 0)]
    [InlineData("40", 40)]
    [InlineData("55", 55)]
    [InlineData("\"25\"", 25)]
    [InlineData("56", 15)]
    [InlineData("-1", 15)]
    [InlineData("40.5", 15)]
    [InlineData("\"far\"", 15)]
    [InlineData("true", 15)]
    [InlineData("null", 15)]
    [InlineData(null, 15)]
    public void TheWordPullComesFromTheSettingsFileAndIs15ByDefault(string? value, int expected)
    {
        Assert.Equal(expected, WordPull(value));
        Assert.Equal(15, ScoreLyrics.DefaultWordPull);
    }

    [Fact]
    public void WithoutAPullNothingMovesAndNoLineIsDroppedForShortness()
    {
        (double, double)[] boxes = [(0, 10), (60, 70), (120, 130), (160, 170), (173, 183)];
        Assert.All(ScoreLyrics.Pull(boxes, [true, false, false, true, false], 10, WordPull("0") / 100.0), m => Assert.Equal(0.0, m));
        // As before the pull existed: a line piece is drawn when longer than twice its thickness, also a short one.
        Assert.Equal(1.0, ScoreLyrics.ShortestLine(0, 0.5, 40));
        Assert.Single(ScoreLyrics.Extender(12, 14, 0, [], ScoreLyrics.ShortestLine(0, 0.5, 40)));
        Assert.Equal(10.0, ScoreLyrics.ShortestLine(0.4, 0.5, 40)); // with a pull: at least 0.25 em
        Assert.Equal(ScoreLyrics.UnderTheirNotes, ScoreLyrics.DescribePull(0));
        Assert.Equal("syllables of a word pulled toward its centre by at most 0.40 em (scoreWordPull 40)", ScoreLyrics.DescribePull(40));
    }

    [Fact]
    public void TheSyllablesOfAWordArePulledTowardItsCentreByAtMostTheLimit()
    {
        // em 10: a three-syllable word with gaps of 5 em, a one-syllable word, a two-syllable word with gaps of 0.3 em.
        (double, double)[] boxes = [(0, 10), (60, 70), (120, 130), (140, 150), (160, 170), (173, 183)];
        bool[] starts = [true, false, false, true, true, false];
        double pull = WordPull("40") / 100.0;
        var moves = ScoreLyrics.Pull(boxes, starts, 10, pull);
        Assert.All(moves, m => Assert.True(Math.Abs(m) <= pull * 10 + 1e-9));
        Assert.Equal(pull * 10, moves[0], 9); // toward the centre (65), as far as allowed
        Assert.Equal(0, moves[1], 9);         // the middle syllable is at the centre
        Assert.Equal(-pull * 10, moves[2], 9);
        Assert.Equal(0.0, moves[3]);                          // a one-syllable word does not move
        // Gap 0.3 em closes to 0.1 em: each moves 1 toward the other (centre 171.5).
        Assert.Equal((1.0, -1.0), (Math.Round(moves[4], 9), Math.Round(moves[5], 9)));
        // Gaps between words only grow; gaps inside a word stay at least 0.1 em.
        var after = boxes.Select((b, i) => (Left: b.Item1 + moves[i], Right: b.Item2 + moves[i])).ToArray();
        for (int i = 1; i < boxes.Length; i++)
        {
            double before = boxes[i].Item1 - boxes[i - 1].Item2, now = after[i].Left - after[i - 1].Right;
            if (starts[i]) Assert.True(now >= before - 1e-9, $"gap {i} between words shrank");
            else Assert.True(now >= Math.Min(before, ScoreLyrics.WordSpacingEm * 10) - 1e-9, $"gap {i} inside a word below 0.1 em");
        }
    }

    [Fact]
    public void APullNeverClosesAGapInsideAWordBelowWhatItWasOrPushesSyllablesOutward()
    {
        // Syllables already closer than 0.1 em do not move apart or together; a smaller limit moves less.
        double pull = WordPull("40") / 100.0;
        Assert.Equal(new double[] { 0, 0 }, ScoreLyrics.Pull([(0, 10), (10.5, 20.5)], [true, false], 10, pull));
        var small = ScoreLyrics.Pull([(0, 10), (60, 70)], [true, false], 10, WordPull("25") / 100.0);
        Assert.Equal((2.5, -2.5), (small[0], small[1]));
        // An uneven word: the far syllable moves the most, never past its neighbour.
        var moves = ScoreLyrics.Pull([(0, 10), (11, 21), (60, 70)], [true, false, false], 10, pull);
        Assert.True(moves[0] >= 0 && moves[1] >= 0 && moves[2] <= 0);
        Assert.True(11 + moves[1] - (10 + moves[0]) >= 1 - 1e-9);
    }

    [Fact]
    public void AnExtenderFollowsItsSyllableAndIsShortenedOrDropped()
    {
        // The syllable moved 3 to the right: the line starts 3 later and is kept clear of the next syllable.
        var line = Assert.Single(ScoreLyrics.Extender(12, 40, 3, [(36, 50)], 2.5));
        Assert.Equal((15.0, 36.0), line);
        // Too short after the move: not drawn.
        Assert.Empty(ScoreLyrics.Extender(12, 20, 4, [(18, 30)], 2.5));
        Assert.All(ScoreLyrics.Extender(12, 40, -2, [], 2.5), piece => Assert.True(piece.To > piece.From));
    }

    [Fact]
    public void AHeldNoteGetsADashThatFitsBetweenTheSyllables()
    {
        // em 10: a dash is 4 wide, centred under its note.
        Assert.Equal([(18.0, 22.0), (38.0, 42.0)], ScoreLyrics.Dashes([(10, 50)], [20, 40], 10, 1.25));
        // Kept off the next syllable, in the middle when there is little room, and half a dash after the one before.
        Assert.Equal([(21.5, 25.5)], ScoreLyrics.Dashes([(10, 28)], [26], 10, 1.25));
        Assert.Equal([(11.0, 15.0)], ScoreLyrics.Dashes([(10, 16)], [15], 10, 1.25));
        Assert.Equal([(18.0, 22.0), (24.0, 28.0)], ScoreLyrics.Dashes([(10, 28)], [20, 25], 10, 1.25));
        // Shortened where there is no room for a whole one, left out where next to nothing is left.
        Assert.Equal([(10.0, 13.0)], ScoreLyrics.Dashes([(10, 13)], [14], 10, 1.25));
        Assert.Empty(ScoreLyrics.Dashes([(10, 11)], [10], 10, 1.25));
        // Pieces of every width, also where the two ends meet but for rounding.
        for (int i = 1; i < 2000; i++)
            Assert.Single(ScoreLyrics.Dashes([(1000.1 + i / 7.0, 1000.1 + i / 7.0 + 40.3 + i / 90.0)], [1010 + i / 7.0], 105.8, 1));
    }

    /// <summary>Bars of eight eighth notes, each note with a one-syllable word.</summary>
    private static IReadOnlyList<ScoreMeasure> SungEighths(int bars)
    {
        var document = Scores.Parse(Scores.Xml("4/4", Enumerable.Repeat("C4:e D4:e E4:e F4:e G4:e F4:e E4:e D4:e", bars).ToArray())).Document;
        foreach (var note in document.Descendants("note"))
            note.Add(new XElement("lyric", new XAttribute("number", 1), new XElement("syllabic", "single"), new XElement("text", "가")));
        return MusicXmlScore.Parse(document).Measures;
    }

    [Fact]
    public void LargerLyricsPutFewerBarsOnALine()
    {
        var measures = SungEighths(6);
        var lines = Enumerable.Range(ScoreLyrics.MinSize, ScoreLyrics.MaxSize - ScoreLyrics.MinSize + 1)
            .Select(size => ScoreLayout.Plan(measures, [0], size).LineStarts.Count).ToList();
        Assert.True(lines[0] < lines[^1], $"{lines[0]} lines at 6 points, {lines[^1]} at 30");
        for (int i = 1; i < lines.Count; i++) Assert.True(lines[i] >= lines[i - 1], $"size {i + ScoreLyrics.MinSize}: {lines[i]} lines, fewer than {lines[i - 1]}");
        // Bars without lyrics do not depend on the size.
        var bare = Scores.Parse(Scores.Xml("4/4", Enumerable.Repeat("C4:e D4:e E4:e F4:e G4:e F4:e E4:e D4:e", 6).ToArray())).Measures;
        Assert.Equal(ScoreLayout.Plan(bare, [0], 6).LineStarts, ScoreLayout.Plan(bare, [0], 30).LineStarts);
        Assert.Equal(3, ScoreLayout.Plan(bare, [0], 30).LineStarts.Count);
    }

    [Fact]
    public void AVerseStillStartsOnANewSlide()
    {
        var plan = ScoreLayout.Plan(SungEighths(9), [0, 5], 11);
        var verse2 = new Spot(5, Rational.Zero);
        Assert.Contains(verse2, plan.SlideStarts);
        Assert.Equal([new VerseSlide(1, 1), new VerseSlide(2, plan.SlideStarts.ToList().IndexOf(verse2) + 1)], plan.VerseSlides);
    }

    /// <summary>Four phrases of two bars, from the A below the staff to the C above it (ledger lines both ways): tall lines.</summary>
    internal static string Hymn() => Scores.Words(Scores.Xml("4/4", Enumerable.Range(0, 4)
            .SelectMany(_ => new[] { "C4:q A3:q C6:q A5:q", "G3:h C6:h" }).ToArray()),
        "주님의 은혜로/ 우리를 살리신/ 주님께 영광을/ 영원히 드리세//");

    /// <summary>Bar 1: voice 1 two half notes 가 다; voice 2, after a backup, a G3 quarter 나 at <paramref name="onset"/>
    /// (quarter notes, 0 or 1) in rests. Bar 2: 라. Read left to right the bar sings 가 나 다 (onset 1), document order is 가 다 나.</summary>
    internal static string SecondVoice(int onset)
    {
        var document = XDocument.Parse(Scores.Xml("4/4", "C4:h C4:h", "E4:w").Replace(Scores.DocType, ""));
        var bar = document.Descendants("measure").First();
        var notes = bar.Elements("note").ToList();
        static XElement Lyric(string text) => new("lyric", new XAttribute("number", 1), new XElement("syllabic", "single"), new XElement("text", text));
        notes[0].Add(Lyric("가"));
        notes[1].Add(Lyric("다"));
        bar.Add(new XElement("backup", new XElement("duration", 16)));
        if (onset == 1) bar.Add(XElement.Parse("<note><rest/><duration>4</duration><voice>2</voice><type>quarter</type></note>"));
        bar.Add(XElement.Parse("<note><pitch><step>G</step><octave>3</octave></pitch><duration>4</duration><voice>2</voice><type>quarter</type><stem>down</stem></note>"));
        bar.Elements("note").Last().Add(Lyric("나"));
        bar.Add(XElement.Parse(onset == 1 ? "<note><rest/><duration>8</duration><voice>2</voice><type>half</type></note>"
            : "<note><rest/><duration>12</duration><voice>2</voice><type>half</type><dot/></note>"));
        document.Descendants("measure").ElementAt(1).Element("note")!.Add(Lyric("라"));
        return document.ToString();
    }

    [Fact]
    public void SyllablesArePairedInTheOrderMuseScoreLaysThemOutNotInDocumentOrder()
    {
        var unfolded = ScoreUnfold.Unfold(Scores.Parse(SecondVoice(1)));
        var drawn = MusicXmlScore.Parse(unfolded.Document);
        Assert.Equal("가 나 다 라", string.Join(" ", ScoreLyrics.Texts(drawn).Select(t => t.Text)));
        Assert.Null(ScoreLyrics.Unpaired(drawn));
        Assert.Equal("가 나 다 라", Assert.Single(ScoreDeck.Lyrics(drawn, unfolded.VerseStarts, unfolded.FoldedBars)).Text);
        Assert.Equal("가 나 다 라", Assert.Single(ScoreLayout.Plan(drawn.Measures, unfolded.VerseStarts).Lines).Text);
        // Two syllables at the same onset in different voices: which box is whose is not certain.
        Assert.Equal("bar 1 (measure number 1): '가' and '나' start together in voices 1 and 2",
            ScoreLyrics.Unpaired(MusicXmlScore.Parse(ScoreUnfold.Unfold(Scores.Parse(SecondVoice(0))).Document)));
    }

    /// <summary>The noteheads of a drawn page, left to right, in the pixels of its picture.</summary>
    private static List<double> NoteCentres(string svg, string png)
    {
        var root = XDocument.Load(svg).Root!;
        double width = double.Parse(((string)root.Attribute("viewBox")!).Split(' ')[2], System.Globalization.CultureInfo.InvariantCulture);
        double scale = System.Windows.Media.Imaging.BitmapFrame.Create(new MemoryStream(File.ReadAllBytes(png))).PixelWidth / width;
        static double N(string s) => double.Parse(s, System.Globalization.CultureInfo.InvariantCulture);
        var centres = new List<double>();
        foreach (var note in root.Descendants().Where(e => (string?)e.Attribute("class") == "Note"))
        {
            var xs = System.Text.RegularExpressions.Regex.Matches((string?)note.Attribute("d") ?? "", @"(-?\d+(?:\.\d+)?),(-?\d+(?:\.\d+)?)")
                .Select(m => (X: N(m.Groups[1].Value), Y: N(m.Groups[2].Value))).ToList();
            var matrix = System.Text.RegularExpressions.Regex.Match((string?)note.Attribute("transform") ?? "", @"matrix\(([^)]*)\)");
            var m6 = matrix.Success ? matrix.Groups[1].Value.Split(',').Select(N).ToArray() : [1, 0, 0, 1, 0, 0];
            var x = xs.Select(p => m6[0] * p.X + m6[2] * p.Y + m6[4]).ToList();
            centres.Add((x.Min() + x.Max()) / 2 * scale);
        }
        return [.. centres.Order()];
    }

    [MuseScoreFact]
    public async Task ASyllableOfASecondVoiceIsDrawnUnderItsOwnNote()
    {
        using var folder = new TempFolder();
        var engine = Axicultus.ScoreEditor.MuseScoreEngine.Find()!;
        async Task<(string[] Pages, LyricDrawing Lyrics, string Folder)> Draw(int onset)
        {
            var unfolded = ScoreUnfold.Unfold(Scores.Parse(SecondVoice(onset)));
            var drawn = MusicXmlScore.Parse(unfolded.Document);
            var plan = ScoreLayout.Plan(drawn.Measures, unfolded.VerseStarts);
            string work = Path.Combine(folder.Path, "onset" + onset);
            var (pages, lyrics, _) = await ScoreDeck.DrawAsync(engine, unfolded.Document, plan, ScoreLyrics.DefaultSize, 0, drawn, work, default);
            return (pages, lyrics, work);
        }
        var (pages, lyrics, work) = await Draw(1);
        Assert.Empty(lyrics.Problems);
        Assert.StartsWith("Malgun Gothic Bold", lyrics.Face, StringComparison.OrdinalIgnoreCase);
        // Under each notehead, left to right (C4, G3 of voice 2, C4, E4): 가 나 다 라. Each syllable is drawn nearest its note.
        var notes = NoteCentres(Assert.Single(Directory.GetFiles(Path.Combine(work, "svg"), "*.svg")), Assert.Single(pages));
        string[] sung = ["가", "나", "다", "라"];
        Assert.Equal(4, notes.Count);
        Assert.Equal(4, lyrics.Placed.Count);
        foreach (var syllable in lyrics.Placed)
            Assert.Equal(syllable.Text, sung[notes.IndexOf(notes.MinBy(x => Math.Abs(x - syllable.Centre)))]);

        // Two syllables at the same onset in different voices: MuseScore's own lyrics, with a Problem saying why.
        var (_, together, _) = await Draw(0);
        Assert.Contains("regular", together.Face);
        Assert.Contains(together.Problems, p => p.Contains("'가' and '나' start together in voices 1 and 2"));
    }

    [MuseScoreFact]
    public async Task TheLyricsAreDrawnInTheBoldFaceWhereMuseScorePutThem()
    {
        using var folder = new TempFolder();
        // Words and phrases marked: no warning about either. 21 syllables (the tied note sings none).
        string xml = folder.File("melody.musicxml", Scores.Words(Scores.Xml("4/4", ScoreToolsTests.Melody), "주님의 크신 은혜/ 우리 모두 구원받아/ 영원토록 찬양"));
        int k = 21;
        // Only scoreWordPull 0 in the settings: the default size, 17.
        var root = new DataRoot(Directory.CreateDirectory(Path.Combine(folder.Path, "root")).FullName);
        folder.File(@"root\Admin\Mcp\service-prep.json", """{ "scoreWordPull": 0 }""");
        var answer = await new ScoreTools(root, Scores.Jobs(root)).ScoreDeckCreate(xml, "시험 곡 (C) 콘티.pptx", look: ScoreLook.PlainName);
        var deck = JsonSerializer.Deserialize<ScoreDeckResult>(((TextContentBlock)answer.Content[0]).Text, ReadTools.Json)!;

        Assert.Equal("Malgun Gothic Bold (MALGUNBD.TTF)", deck.LyricDrawing.Face, ignoreCase: true);
        Assert.Equal((17, k), (deck.LyricDrawing.Size, deck.LyricDrawing.Syllables));
        Assert.Empty(deck.LyricDrawing.Problems);
        Assert.True(deck.LyricDrawing.SmallestGapEm > 0);
        // No word pull: every syllable centred where MuseScore put it; both gaps still given.
        Assert.Equal((ScoreLyrics.UnderTheirNotes, 0.0), (deck.LyricDrawing.WordPull, deck.LyricDrawing.LargestMoveEm));
        Assert.NotNull(deck.LyricDrawing.SmallestGapInWordEm);
        Assert.NotNull(deck.LyricDrawing.SmallestGapBetweenWordsEm);
        Assert.Empty(deck.Warnings);
        var lyric = XDocument.Load(deck.UnfoldedMusicXml).Root!.Element("defaults")!.Element("lyric-font")!;
        Assert.Equal(("17", "bold"), ((string?)lyric.Attribute("font-size"), (string?)lyric.Attribute("font-weight")));
        var kept = JsonDocument.Parse(File.ReadAllText(Path.Combine(deck.Folder, "deck.json"))).RootElement.GetProperty("lyricDrawing");
        Assert.Equal((17, ScoreLyrics.UnderTheirNotes), (kept.GetProperty("size").GetInt32(), kept.GetProperty("wordPull").GetString()));

        // scoreWordPull 40 pulls the words together as far as 0.40 em, never a gap inside a word below 0.1 em.
        folder.File(@"root\Admin\Mcp\service-prep.json", """{ "scoreWordPull": 40 }""");
        var pulled = JsonSerializer.Deserialize<ScoreDeckResult>(((TextContentBlock)(await new ScoreTools(root, Scores.Jobs(root)).ScoreDeckCreate(xml, "시험 곡 (C) 콘티.pptx", look: ScoreLook.PlainName)).Content[0]).Text, ReadTools.Json)!.LyricDrawing;
        Assert.Equal(ScoreLyrics.DescribePull(40), pulled.WordPull);
        Assert.InRange(pulled.LargestMoveEm, 0.01, 0.41);
        Assert.True(pulled.SmallestGapInWordEm >= ScoreLyrics.WordSpacingEm - 0.01, $"{pulled.SmallestGapInWordEm}");
        Assert.True(pulled.SmallestGapBetweenWordsEm > pulled.SmallestGapInWordEm);
        Assert.True(pulled.SmallestGapInWordEm < deck.LyricDrawing.SmallestGapInWordEm);
    }

    // Without the setting a word's syllables are pulled 0.15 em toward its centre; scoreWordPull 0 leaves every syllable
    // under its note, on the same lines and slides.
    [MuseScoreFact]
    public async Task TheWordPullIs15ByDefaultAndZeroLeavesEverySyllableUnderItsNote()
    {
        using var folder = new TempFolder();
        string xml = folder.File("melody.musicxml", Scores.Words(Scores.Xml("4/4", ScoreToolsTests.Melody), "주님의 크신 은혜/ 우리 모두 구원받아/ 영원토록 찬양"));
        async Task<ScoreDeckResult> Draw(string name, string? settings)
        {
            var root = new DataRoot(Directory.CreateDirectory(Path.Combine(folder.Path, name)).FullName);
            if (settings is not null) folder.File(Path.Combine(name, @"Admin\Mcp\service-prep.json"), settings);
            var answer = await new ScoreTools(root, Scores.Jobs(root)).ScoreDeckCreate(xml, "시험 곡 (C) 콘티.pptx", look: ScoreLook.PlainName);
            return JsonSerializer.Deserialize<ScoreDeckResult>(((TextContentBlock)answer.Content[0]).Text, ReadTools.Json)!;
        }
        var byDefault = await Draw("default", null);
        Assert.Equal(ScoreLyrics.DescribePull(15), byDefault.LyricDrawing.WordPull);
        Assert.InRange(byDefault.LyricDrawing.LargestMoveEm, 0.01, 0.15);
        var kept = JsonDocument.Parse(File.ReadAllText(Path.Combine(byDefault.Folder, "deck.json"))).RootElement.GetProperty("lyricDrawing");
        Assert.Equal(ScoreLyrics.DescribePull(15), kept.GetProperty("wordPull").GetString());

        var off = await Draw("off", """{ "scoreWordPull": 0 }""");
        Assert.Equal((ScoreLyrics.UnderTheirNotes, 0.0), (off.LyricDrawing.WordPull, off.LyricDrawing.LargestMoveEm));
        Assert.Equal(off.Lines.Select(s => (s.Slide, string.Join(" / ", s.Lines.Select(l => l.Text)))),
            byDefault.Lines.Select(s => (s.Slide, string.Join(" / ", s.Lines.Select(l => l.Text)))));
        // The pull closes the gaps inside words and only widens those between words.
        Assert.True(byDefault.LyricDrawing.SmallestGapInWordEm < off.LyricDrawing.SmallestGapInWordEm);
        Assert.True(byDefault.LyricDrawing.SmallestGapBetweenWordsEm >= off.LyricDrawing.SmallestGapBetweenWordsEm);
    }
}
