using System.Xml.Linq;
using Xunit;

namespace Axicultus.Mcp.Tests;

/// <summary>score_transcribe without homr and the OCR program: what is made of their answers (a099). The accuracy on real
/// hymns is measured by <see cref="ScoreTranscribeTrial"/>.</summary>
public sealed class ScoreTranscriberTests
{
    // A bar as homr writes it: "C4:quarter@100" is a note and where it stands.
    private static string Bar(string notes, string before = "", string after = "") => "<measure>" + before + string.Concat(notes.Split(' ').Select(n =>
    {
        var (pitch, rest) = (n[..2], n[3..].Split('@'));
        string type = rest[0].TrimEnd('.', '3');
        return $"<note><!-- imgpos: {rest[1]}, 220 --><pitch><step>{pitch[0]}</step><octave>{pitch[1]}</octave></pitch><type>{type}</type>{(rest[0].EndsWith('.') ? "<dot/>" : "")}" +
               (rest[0].EndsWith('3') ? "<time-modification><actual-notes>3</actual-notes><normal-notes>2</normal-notes></time-modification>" : "") + "</note>";
    })) + after + "</measure>";

    private static string Time(int beats, int type) => $"<attributes><key><fifths>0</fifths></key><time><beats>{beats}</beats><beat-type>{type}</beat-type></time></attributes>";

    private static List<ReadBar> Read(params string[] bars) => MelodyReading.Read(XDocument.Parse($"<score-partwise><part>{string.Concat(bars)}</part></score-partwise>"), 0);

    private static string Written(ReadBar bar) => string.Join(' ', bar.Notes.Select(n => $"{n.Step}{n.Octave}:{n.Type}{(n.Dots > 0 ? "." : "")}"));

    [Fact]
    public void ABarComesFromTheReadingThatFitsTheTimeSignature()
    {
        string time = Time(4, 4), good = "C4:quarter@100 D4:quarter@200 E4:half@300", second = "F4:half@500 G4:half@600", last = "C4:whole@800";
        var chosen = MelodyReading.Choose([
            Read(Bar(good, time), Bar("F4:half@500 G4:quarter@600", "", ""), Bar(last)),
            Read(Bar("C4:quarter@100 D4:quarter@200 E4:quarter@300", time), Bar(second), Bar(last)),
            Read(Bar(good, time), Bar(second), Bar(last))]);
        Assert.Equal(["C4:quarter D4:quarter E4:half", "F4:half G4:half", "C4:whole"], chosen.Select(Written));
        Assert.All(chosen, b => Assert.Null(b.Doubt));
    }

    [Fact]
    public void ABarNoReadingFitsIsMadeToFitOrLeftAndEitherWayIsADoubt()
    {
        string last = "C4:whole@900";
        var one = MelodyReading.Choose([Read(Bar("C4:whole@50", Time(4, 4)), Bar("C4:half@100 D4:half.@200"), Bar(last))]);
        Assert.Equal("C4:half D4:half", Written(one[1]));
        Assert.Contains("a note value was changed", one[1].Doubt);

        var other = MelodyReading.Choose([Read(Bar("C4:whole@50", Time(4, 4)), Bar("C4:eighth@100"), Bar(last))]);
        Assert.Equal("C4:eighth", Written(other[1]));
        Assert.Contains("do not add up", other[1].Doubt);
    }

    [Fact]
    public void TripletsReadInPlainSixEightAreEighths()
    {
        var bar = Assert.Single(MelodyReading.Choose([Read(Bar("C4:eighth3@100 D4:eighth3@200 E4:eighth3@300 F4:quarter.@400", Time(6, 8)))]));
        Assert.True(bar.Fits);
        Assert.All(bar.Notes, n => Assert.Equal((1, 1), n.Tuplet));
        Assert.Null(bar.Doubt);
    }

    [Fact]
    public void ABarPrintedInTwoAtALineEndIsOneBar()
    {
        var bars = MelodyReading.Choose([Read(Bar("C4:whole@100", Time(4, 4)), Bar("C4:whole@300"), Bar("D4:half@500"), Bar("E4:half@100", "<print new-system=\"yes\"/>"), Bar("C4:whole@300"))]);
        Assert.Equal(4, bars.Count);
        Assert.Equal("D4:half E4:half", Written(bars[2]));
    }

    [Fact]
    public void ANoteHomrPutFarOffIsPutBetweenItsNeighbours()
    {
        var bar = Assert.Single(Read(Bar("C4:quarter@100 D4:quarter@900 E4:quarter@300 F4:quarter@400", Time(4, 4))));
        Assert.Equal([100, 200, 300, 400], bar.Notes.Select(n => n.X!.Value));
    }

    [Fact]
    public void TheSongDatabasesLyricsAreVersesAndARefrainWithWordAndPhraseEnds()
    {
        var song = SongLyrics.Parse("찬송", "[1]\n주 예수\n내 맘\n[2]\n또 한 절\n[chorus]\n할렐루야 아멘")!;
        Assert.Equal(2, song.Verses.Count);
        Assert.Equal([new("주", true, true), new("예", true, false), new("수", false, true, true), new("내", true, true), new("맘", true, true, true)], song.Verses[0]);
        Assert.Equal("할렐루야", string.Concat(song.Refrain.Select(s => s.Text)));   // the picture says whether Amen is sung
        Assert.Equal(new("야", false, true, true), song.Refrain[^1]);
        Assert.Null(SongLyrics.Parse("찬송", "[1]\n가\n[bridge]\n나"));
    }

    [Theory]
    [InlineData("C C C", "C")]
    [InlineData("G7 GZ G7", "G7")]
    [InlineData("Bl7 Bl7 B7", "Bb7", true)]
    [InlineData("F#m F#m F#m", "F#m")]
    [InlineData("D/F# D/F# D/F", "D/F#")]
    [InlineData("가사 가사 가사", "")]
    [InlineData("7 7 7", "")]
    [InlineData("E' E' E'", "E7")]
    [InlineData("DD D D", "D")]
    [InlineData("A/C A/C A/C", "A/C#")]
    [InlineData("Am/C Am/C Am/C", "Am/C")]
    [InlineData("B7F# B7F# B7F#", "B7/F#")]
    [InlineData("Cm#7 Cm#7 Cm#7", "C#m7")]   // a sharp printed over the m
    [InlineData("F*m7 F*m7 F*m7", "F#m7")]
    [InlineData("Dma7j Dma7j Dma7j", "Dmaj7")]
    [InlineData("Dm7a) Dm7a) Dm7a)", "Dmaj7")]
    [InlineData("Amajg Amajg Amajg", "Amaj9")]
    [InlineData("Am7 Am7 Am7", "Am7")]
    public void AChordSymbolIsWhatMostOfItsThreeCopiesSay(string read, string expected, bool flats = false) =>
        Assert.Equal(expected, string.Join(", ", ScoreTranscriber.Chords(read, letter: false, flats, 0, 100, 20).Select(c => c.Root + c.Kind + (c.Bass is null ? "" : "/" + c.Bass))));

    [Fact]
    public void ThePageAsPrintedIsTakenWhenBlackAndWhiteLosesNotes()
    {
        static (byte[], List<(double, double)>)? Reading(string notes) =>
            (System.Text.Encoding.UTF8.GetBytes($"<score-partwise><part>{Bar(notes, Time(4, 4))}{Bar(notes)}</part></score-partwise>"), [(0.3, 0.4)]);
        string lost = "C4:half@100 D4:quarter@200", whole = "C4:half@100 D4:half@200";
        var (readings, staffs) = ScoreTranscriber.Melody(ScorePage.White(1000, 500), [.. ScoreTranscriber.Looks.Select(l => Reading(l.Level is null ? whole : lost))]);
        Assert.Equal(2, readings.Count);
        Assert.All(readings, r => Assert.All(r, b => Assert.True(b.Fits)));
        Assert.Equal((150, 200), Assert.Single(staffs));
    }

    [Fact]
    public void TheSharpsOfAKeyHomrMissedAreNoAccidentals()
    {
        var bars = Read(Bar("F4:half@100 F5:quarter@200 F4:quarter@300", Time(4, 4)).Replace("<step>F</step><octave>4</octave></pitch><type>half", "<step>F</step><alter>1</alter><octave>4</octave></pitch><type>half"));
        Assert.Equal([1, 0, 0], bars[0].Notes.Select(n => n.Alter));
        MelodyReading.SetKey(bars, 2);
        Assert.Equal("2", bars[0].Key);
        Assert.Equal([1, 1, 1], bars[0].Notes.Select(n => n.Alter));   // (the natural after the sharp was none either)
    }

    [Fact]
    public async Task RepeatsAndEndingsAreWrittenAndAreADoubt()
    {
        static string Line(string side, string inside) => $"<barline location=\"{side}\">{inside}</barline>";
        string note = "C4:whole@";
        var bars = Read(Bar(note + 100, Time(4, 4) + Line("left", "<repeat direction=\"forward\"/>")),
            Bar(note + 200, Line("left", "<ending number=\"1\" type=\"start\"/>"), Line("right", "<ending number=\"1\" type=\"stop\"/><repeat direction=\"backward\"/>")),
            Bar(note + 300, Line("left", "<ending number=\"2\" type=\"start\"/>"), Line("right", "<ending number=\"2\" type=\"discontinue\"/>")));
        var result = await ScoreTranscriber.WriteAsync(ScorePage.White(1000, 700), bars, [(200, 266)], "제목", (_, _) => Task.FromResult<IReadOnlyList<TextBox>[]>([[], [], []]), [], default);
        Assert.Equal(["forward", "backward"], result.Score.Descendants("repeat").Select(r => (string)r.Attribute("direction")!));
        Assert.Equal(["1 start", "1 stop", "2 start", "2 discontinue"], result.Score.Descendants("ending").Select(e => $"{(string)e.Attribute("number")!} {(string)e.Attribute("type")!}"));
        Assert.Contains(result.Doubts, d => d.Contains("repeats or endings"));
        MusicXmlScore.Parse(MusicXmlScore.Load(System.Text.Encoding.UTF8.GetBytes(result.Score.ToString()))).CheckWritten("not drawn");
    }

    [Fact]
    public void ACopyrightLineUnderTheLastRowDoesNotHideTheRow()
    {
        var page = ScorePage.White(1920, 300);
        void Strokes(int y, int high, int step) { for (int x = 100; x < 1800; x += step) for (int r = y; r < y + high; r++) for (int c = x; c < x + step / 2; c++) page.Pixels[r * page.Width + c] = 0; }
        Strokes(40, 44, 60);
        Strokes(150, 14, 8);
        var row = Assert.Single(page.Bands(20, 280, 16, 44));
        Assert.InRange(row.Top, 34, 46);
        Assert.InRange(row.Bottom, 78, 90);
    }

    // A drawn page: a staff and two rows of four syllables (two strokes each) under it. The
    // OCR's stand-in reads the first row right and one letter of the second wrong; the words come from the song database.
    [Fact]
    public async Task TheSongsWordsAreWrittenUnderTheNotesTheirSyllablesStandUnder()
    {
        var page = ScorePage.White(1920, 700);
        void Box(int x, int y, int wide, int high)
        {
            for (int row = y; row < y + high; row++) for (int column = x; column < x + wide; column++) page.Pixels[row * page.Width + column] = 0;
        }
        for (int line = 0; line < 5; line++) Box(60, 200 + 16 * line, 1800, 2);
        int[] notes = [300, 700, 1100, 1500];
        foreach (int x in notes) foreach (int y in new[] { 310, 380 }) { Box(x - 20, y, 18, 44); Box(x + 4, y, 18, 44); }
        Box(655, 150, 20, 26);   // a chord symbol, left of the second note's head as it is printed
        var bars = Read(Bar("C5:quarter@300 C5:quarter@700 C5:quarter@1100 C5:quarter@1500", Time(4, 4)));
        static Task<IReadOnlyList<TextBox>[]> Ocr(IReadOnlyList<ScorePage> pages, CancellationToken token)
        {
            // Where the ink of each row of syllables is.
            var words = pages[0];
            var rows = new List<TextBox>();
            bool Ink(int y) => Enumerable.Range(0, words.Width).Any(x => words.Pixels[y * words.Width + x] < 128);
            string[] read = ["주예수여", "내맘에오"];
            for (int y = 0; y < words.Height && rows.Count < 2; y++)
            {
                if (!Ink(y)) continue;
                int from = y;
                while (y < words.Height && Ink(y)) y++;
                var dark = Enumerable.Range(0, words.Width).Where(x => words.Pixels[(from + 5) * words.Width + x] < 128).ToList();
                rows.Add(new(read[rows.Count], dark[0], from, dark[^1] - dark[0], y - from));
            }
            return Task.FromResult<IReadOnlyList<TextBox>[]>([rows, [new("G G G", 16, 25, 80, 26)], []]);
        }

        var result = await ScoreTranscriber.WriteAsync(page, bars, [(200, 266)], null, Ocr,
            [("다른 찬송", "[1]\n아주 다른 말"), ("주 예수여", "[1]\n주 예수여\n[2]\n내 맘에 와")], default);

        Assert.Equal("주 예수여", result.Song);
        Assert.Equal((1, 2, false), (result.Bars, result.Verses, result.Refrain));
        Assert.Empty(result.Doubts);
        Assert.Equal("700", Assert.Single(result.Score.Descendants("harmony")).ElementsAfterSelf("note").Select(n => new[] { 300, 700, 1100, 1500 }[n.ElementsBeforeSelf("note").Count()].ToString()).First());
        var under = result.Score.Descendants("note").Select(n => string.Join('/', n.Elements("lyric").Select(l => l.Element("syllabic")!.Value + ":" + l.Element("text")!.Value))).ToList();
        Assert.Equal(["single:주/single:내", "begin:예/begin:맘", "middle:수/end:에", "end:여/single:와"], under.Select(u => u.Replace("1. ", "").Replace("2. ", "")));
        MusicXmlScore.Parse(MusicXmlScore.Load(System.Text.Encoding.UTF8.GetBytes(result.Score.ToString()))).CheckWritten("not drawn");   // score_deck_create takes it
    }
}
