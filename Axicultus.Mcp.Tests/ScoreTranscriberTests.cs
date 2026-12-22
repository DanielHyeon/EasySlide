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

    // As hymn 178 bar 6: homr gave the upper note of the second beat to voice 2.
    [Theory]
    [InlineData("half", "B4:half D5:half")]
    [InlineData("whole", "B4:half G4:half")]   // a note of another length is another voice's own
    public void TheUpperOfTwoNotesThatStartTogetherIsTheMelodysAlsoInAnotherVoice(string second, string melody)
    {
        static string Note(string step, int octave, string type, int voice) =>
            $"<note><pitch><step>{step}</step><octave>{octave}</octave></pitch><type>{type}</type><voice>{voice}</voice></note>";
        var bar = Assert.Single(Read($"<measure>{Time(4, 4)}{Note("B", 4, "half", 1)}{Note("G", 4, "half", 1)}<backup><duration>8</duration></backup>" +
            (second == "half" ? Note("G", 4, "half", 2) + Note("D", 5, "half", 2) : Note("D", 5, "whole", 2)) + "</measure>"));
        Assert.Equal(melody, Written(bar));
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
    [InlineData("EH7 EH7 Eb7", "Eb7", true)]   // (letters the OCR takes for others, a101)
    [InlineData("Frm Frn Frn", "Fm")]
    [InlineData("CT CT CT", "C7")]
    [InlineData("87,87, 87", "B7")]
    [InlineData("888", "B")]
    [InlineData("1876 1876 1876", "")]   // a year beside the title
    [InlineData("P#m P‡m P*m", "F#m")]
    [InlineData("F3F3F3", "F")]   // the 3 of a triplet
    [InlineData("B7 B57 B17", "Bb7", true)]
    [InlineData("AVE AVE AVE", "A/E")]
    [InlineData("BE#BE#BE#", "B")]
    public void AChordSymbolIsWhatMostOfItsThreeCopiesSay(string read, string expected, bool flats = false) =>
        Assert.Equal(expected, string.Join(", ", ScoreTranscriber.Chords(read, letter: false, flats ? -1 : 0, 0, 100, 20).Select(c => c.Root + c.Kind + (c.Bass is null ? "" : "/" + c.Bass))));

    // A root the key signature alters, read without its sign: from a copy that has it, or in a key with flats from the key
    // alone (and said so); not for a diminished chord, nor in a key with sharps without a copy that has the sharp.
    [Theory]
    [InlineData("F#7 F7 F7", 2, "F#7", false)]
    [InlineData("F7 F7 F7", 2, "F7", false)]
    [InlineData("EEE", -3, "Eb", true)]
    [InlineData("B7 B7 B7", -3, "Bb7", true)]
    [InlineData("Bdim Bdim Bdim", -3, "Bdim", false)]
    [InlineData("E7 E7 E7", -1, "E7", false)]   // (in F only the B is flat)
    [InlineData("Cm CHm CHm", 4, "C#m", false)]   // (an H is a sharp in a key with sharps, a flat in one with flats)
    [InlineData("EH7 EH7 EH7", -4, "Eb7", false)]
    [InlineData("Dfm Dfm Dfm", -4, "Dbm", true)]   // (a sign read as another letter is a flat among flats: a guess, no sheet measured has one)
    [InlineData("D47 D47 D47", -1, "Db7", true)]
    [InlineData("Gan Gan Gan", -2, "", false)]     // (only before an m or 7 as read)
    public void TheKeySignatureGivesARootItsSign(string read, int key, string expected, bool doubt)
    {
        var guessed = new List<ReadChord>();
        Assert.Equal(expected, string.Join(", ", ScoreTranscriber.Chords(read, letter: true, key, 0, 100, 20, guessed).Select(c => c.Root + c.Kind)));
        Assert.Equal(doubt, guessed.Count > 0);
    }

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
        var result = await ScoreTranscriber.WriteAsync(ScorePage.White(1000, 700), bars, [(200, 266)], "제목", (p, _, _) => Task.FromResult<IReadOnlyList<TextBox>[]>([.. p.Select(_ => (IReadOnlyList<TextBox>)[])]), [], default);
        Assert.Equal(["forward", "backward"], result.Score.Descendants("repeat").Select(r => (string)r.Attribute("direction")!));
        Assert.Equal(["1 start", "1 stop", "2 start", "2 discontinue"], result.Score.Descendants("ending").Select(e => $"{(string)e.Attribute("number")!} {(string)e.Attribute("type")!}"));
        Assert.Contains(result.Doubts, d => d.Contains("repeats or endings"));
        Assert.DoesNotContain(result.Doubts, d => d.Contains("picture is small"));
        // (the same from a picture a quarter as wide: its lines stand 4.1 pixels apart)
        var small = await ScoreTranscriber.WriteAsync(ScorePage.White(1000, 700), bars, [(200, 266)], "제목", (p, _, _) => Task.FromResult<IReadOnlyList<TextBox>[]>([.. p.Select(_ => (IReadOnlyList<TextBox>)[])]), [], default, 0.25);
        Assert.StartsWith("the picture is small: its staff lines stand 4.1 pixels apart", small.Doubts[0]);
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

    [Theory]
    [InlineData("D.C.", "D.C.")]
    [InlineData("C, D.C.", "D.C.")]
    [InlineData("D.5.", "D.S.")]
    [InlineData("D.S. Gm7", "D.S.")]
    [InlineData("D.C. al Fine", "D.C. al Fine")]
    [InlineData("DS aI Coda", "D.S. al Coda")]
    [InlineData("Dal Segno al Fine", "D.S. al Fine")]
    [InlineData("Da Capo", "D.C.")]
    [InlineData("To Coda", "To Coda")]
    [InlineData("F7 Fine", "Fine")]
    [InlineData("cresc.", "cresc.")]
    [InlineData("decresc.", "dim.")]
    [InlineData("dim.", "dim.")]
    [InlineData("I. D.Sankey, 1876", "")]   // names beside the title
    [InlineData("D.S. Bortniansky(1752-1825)", "")]
    [InlineData("Bdim D C F", "")]   // chord symbols
    public void TheWordsOfTheSingingOrderAreKnownAmongChordsAndNames(string read, string expected) =>
        Assert.Equal(expected, string.Join(", ", ScoreTranscriber.Words([new(read, 100, 10, 200, 20)], 0, 16).Select(m => m.Name)));

    // The sign drawn from the music font, as big as it is printed (or half as big).
    [Fact]
    public void TheClefsTopIsNoSymbolNorJoinedToOneWrittenCloseToIt()
    {
        // As in hymn 281 (2026-12-21): the Gm7 at a line start stands half a space right of the clef's top.
        var page = ScorePage.White(400, 200);
        for (int line = 0; line < 5; line++) Box(page, 20, 150 + 10 * line, 370, 1);   // the staff, 10 apart
        Box(page, 36, 124, 11, 24);   // the clef's top, down to the staff
        Box(page, 52, 126, 10, 14);   // a letter close to it
        Box(page, 10, 100, 8, 15);    // a bar number left of the clef
        Assert.Equal([52], page.Symbols(95, 150, 10, clef: 130).Select(s => s.Left));
        Assert.Equal([10, 36], page.Symbols(95, 150, 10).Select(s => s.Left));
    }

    private static void Stamp(ScorePage page, int code, double left, double baseline, double scale)
    {
        var outline = OwnScore.Outline(code);
        for (int y = 0; y < page.Height; y++) for (int x = 0; x < page.Width; x++)
            if (outline.Bounds.Contains(new System.Windows.Point((x - left) / scale, (y - baseline) / scale)) && outline.FillContains(new System.Windows.Point((x - left) / scale, (y - baseline) / scale)))
                page.Pixels[y * page.Width + x] = 0;
    }

    private static void Box(ScorePage page, int x, int y, int wide, int high)
    {
        for (int row = y; row < y + high; row++) for (int column = x; column < x + wide; column++) page.Pixels[row * page.Width + column] = 0;
    }

    [Fact]
    public void SignsAndHairpinsAreKnownByTheirShape()
    {
        var page = ScorePage.White(1200, 200);
        Stamp(page, 0xe047, 50, 120, 1.6);    // segno, a chord symbol close to it
        Box(page, 50 + (int)(1.6 * OwnScore.Outline(0xe047).Bounds.Right) + 3, 90, 20, 26);
        Stamp(page, 0xe048, 200, 120, 0.8);   // coda, half as big
        Stamp(page, 0xe52d, 350, 120, 1.6);   // mf
        Stamp(page, 0xe520, 500, 120, 1.6);   // p
        for (int x = 0; x < 200; x++) { Box(page, 600 + x, 100 - x / 20, 1, 2); Box(page, 600 + x, 100 + x / 20, 1, 2); }
        Box(page, 900, 90, 20, 26);   // a letter of a chord symbol
        Box(page, 1000, 100, 120, 2); // a bracket
        Assert.Equal(["segno", "coda", "mf", "p", "<"], ScoreTranscriber.Signs(page, 0, 10, 190, 16).OrderBy(m => m.Left).Select(m => m.Name));
    }

    [Fact]
    public void ADynamicWhoseFootStandsOnTheStaffIsKnown()
    {
        // As on a sheet of the church (2026-12-21): the staff's top line cuts the foot off, a stem stands beside it.
        var page = ScorePage.White(900, 200);
        double baseline = 154 - 1.6 * OwnScore.Outline(0xe520).Bounds.Bottom;   // (the strip ends at 150)
        Stamp(page, 0xe520, 100, baseline, 1.6);
        Stamp(page, 0xe52d, 400, baseline, 1.6);
        Box(page, 600, 100, 2, 60);
        Box(page, 410, (int)(baseline + 1.6 * OwnScore.Outline(0xe52d).Bounds.Top) - 41, 30, 40);   // a syllable of the line above
        Assert.Equal(["p", "mf"], ScoreTranscriber.Signs(page, 0, 10, 150, 16, onStaff: true).OrderBy(m => m.Left).Select(m => m.Name));
        Assert.Empty(ScoreTranscriber.Signs(page, 0, 10, 150, 16));
    }

    [Fact]
    public void ACodaSignBesideToOrCodaIsPartOfItAndTheFirstOfTwoIsTheToCoda()
    {
        static ScoreMark Mark(string name, int line, double left) => new(name, line, left, left + 40, 400 * line, 400 * line + 20);
        static string Names(params ScoreMark[] marks) => string.Join(", ", ScoreTranscriber.Settled(marks, _ => 0, 16).Select(m => m.Name));
        Assert.Equal("To Coda, coda", Names(Mark("To", 0, 100), Mark("coda", 0, 145), Mark("coda", 1, 100), Mark("Coda", 1, 145)));
        Assert.Equal("To Coda, coda", Names(Mark("coda", 0, 500), Mark("coda", 1, 100)));
        Assert.Equal("segno, D.S.", Names(Mark("segno", 0, 100), Mark("segno", 1, 500)));
        Assert.Equal("", Names(Mark("To", 0, 100)));
    }

    // Two lines: a refrain up to the Fine, whose last bar goes on in the next line with the verses' first note, and a D.C. at the end.
    [Fact]
    public async Task FineInsideABarPrintedInTwoCutsItAndTheRefrainIsWrittenOnce()
    {
        var page = ScorePage.White(1920, 900);
        foreach (int top in new[] { 200, 600 })
        {
            for (int line = 0; line < 5; line++) Box(page, 60, top + 16 * line, 1800, 2);
            foreach (int x in new[] { 1000, 1858 }) Box(page, x, top, 2, 66);
        }
        Stamp(page, 0xe52d, 280, 180, 1.6);
        // The chords D and C, which the OCR reads as D.C
        Box(page, 500, 160, 20, 26);
        Box(page, 560, 160, 20, 26);
        static string Y(string bar, int y) => bar.Replace(", 220", $", {y}");
        var bars = Read(Y(Bar("C5:whole@300", Time(4, 4)), 220), Y(Bar("C5:half.@1200"), 220), Y(Bar("D5:quarter@300", "<print new-system=\"yes\"/>"), 620), Y(Bar("D5:whole@1200"), 620));
        bars = MelodyReading.Choose([bars]);
        Assert.Equal(3, bars.Count);
        var result = await ScoreTranscriber.WriteAsync(page, bars, [(200, 266), (600, 666)], "제목",
            (p, whole, _) => Task.FromResult<IReadOnlyList<TextBox>[]>(whole ? [.. p.Select(_ => (IReadOnlyList<TextBox>)[])]
                : [[], [], [], [new("D.C", 504, 88, 80, 26), new("Fine", 1780, 60, 70, 25), new("D.C.", 1790, 160 + 60, 70, 25)], []]), [], default);
        Assert.Equal("1:mf 2:Fine 2a: 3:D.C.", string.Join(' ', result.Score.Descendants("measure").Select(m => $"{(string)m.Attribute("number")!}:" +
            string.Concat(m.Elements("direction").Elements("direction-type").Elements().Select(e => e.Name == "words" ? e.Value : e.Elements().Single().Name.LocalName)))));
        Assert.Contains(result.Doubts, d => d.Contains("Fine at the end of bar 2, D.C. at the end of bar 3"));
        Assert.Contains(result.Doubts, d => d.Contains("mf in bar 1"));
        MusicXmlScore.Parse(MusicXmlScore.Load(System.Text.Encoding.UTF8.GetBytes(result.Score.ToString()))).CheckWritten("not drawn");
    }
    // In a key with sharps a symbol wider than its one letter read lost its raised sharp; not when more was read, as a bass
    // note, a kind or a parenthesis that makes it wide.
    [Theory]
    [InlineData("F F F", 2, "F#")]
    [InlineData("CCC", 3, "C#")]
    [InlineData("F/G F/G F/G", 1, "F/G")]
    [InlineData("Fmaj7 Fmaj7 Fmaj7", 1, "Fmaj7")]
    [InlineData("(F (F (F", 1, "F")]
    [InlineData("D D D", 1, "D")]   // (in G only the F is sharp)
    public void AWideSymbolReadAsOneLetterGetsTheSharpOfTheKey(string read, int key, string expected) =>
        Assert.Equal(expected, string.Join(", ", ScoreTranscriber.Chords(read, letter: false, key, 0, 100, 20).Select(c => c.Root + c.Kind + (c.Bass is null ? "" : "/" + c.Bass))));

    // A C or F takes no flat: the stroke the OCR reads after it, in a small picture, is a 7. After another letter it stays a flat.
    [Theory]
    [InlineData("cI c ci", -1, "C7")]
    [InlineData("ci ci cl", -1, "C7")]
    [InlineData("Fl Fl F1", 0, "F7")]
    [InlineData("C/E C/E C/E", -1, "C/E")]
    [InlineData("Gl Gl Gl", -2, "Gb")]
    [InlineData("FlFlFl", 0, "F7")]     // (the copies read without a space between them: no bass note of its own letter)
    [InlineData("FIFIFI", -1, "F7")]
    [InlineData("ClClCl", 1, "C7")]
    public void AStrokeAfterACOrFIsASeven(string read, int key, string expected) =>
        Assert.Equal(expected, string.Join(", ", ScoreTranscriber.Chords(read, letter: false, key, 0, 100, 20).Select(c => c.Root + c.Kind + (c.Bass is null ? "" : "/" + c.Bass))));

    // What the OCR makes of the symbols of praise song sheets, in plain faces and with the signs close together (a110).
    [Theory]
    [InlineData("C47/F C47/F C47/F", 3, "C#7/F")]
    [InlineData("Cfm7 Cfm7 Cfm7", 3, "C#m7")]
    [InlineData("CFm7 Cfm7 CFm7", 3, "C#m7")]
    [InlineData("FAm FAm FAm", 3, "F#m")]
    [InlineData("Fa Fan Fan", 4, "F#m")]
    [InlineData("Fm Fm Fm", 3, "F#m")]   // (no Fm is in A: the sharp was lost)
    [InlineData("Dm Dm Dm", 3, "Dm")]
    [InlineData("Gm Gm Gm", 2, "Gm")]
    [InlineData("AIC: AICF AICH", 3, "A/C#")]
    [InlineData("FIC FIC FIC", -1, "F/C")]
    [InlineData("AIC# AIC# AIC#", -1, "A/C#")]
    [InlineData("G/B G/B G/B", -1, "G/B")]
    [InlineData("A7sus4 A7sus4 A7sus4", 2, "A7sus4")]
    [InlineData("F(add2) F(add2) Fiadd2)", -1, "Fadd2")]
    [InlineData("Cladd2) Cladd2) Cladd2)", -1, "Cadd2")]
    [InlineData("C#dm Dm7 C#dm Dm7 C#dm Dm7", -1, "C#dim, Dm7")]
    [InlineData("Dm,Dm, Dm7", 1, "Dm7")]
    [InlineData("Am,Am,Am", 1, "Am")]
    [InlineData("B1 B1 B1", 4, "B7")]
    [InlineData("TAbTAbTAb", -4, "Ab")]
    [InlineData("Bm7A/C#B/D#Em7 Bm7A/C#B/D#Em7 Bm7A/C#B/D#Em7", 2, "Bm7, A/C#, B/D#, Em7")]
    [InlineData("C Cn Cm", 4, "C#m")]            // an m read n in one copy
    [InlineData("Cm G Gm", 4, "G#m")]            // each copy read otherwise: the letter of two, the kind of two
    [InlineData("F F Fm", 4, "F#m")]             // a small m read in one copy of a wide symbol
    [InlineData("lC (c Ic", -4, "C")]            // (not a 7 so: the strokes of a C in brackets)
    [InlineData("Fm? Fm? Fm?", 4, "F#m7")]       // a small 7 read as a question mark
    [InlineData("Fm1 Fm] Fm?", 4, "F#m7")]
    [InlineData("8___", -1, "")]                 // a tempo word: of three copies only one letter was read
    [InlineData("1.A1.A1.A", 3, "A")]            // the number of an ending before the symbol
    [InlineData("2.Gm7 2.Gm72.Gm7", -1, "Gm7")]
    [InlineData("FAm FAm FAm", -1, "F, Am")]     // (no sharp was lost in a key without sharps: two symbols in one picture)
    [InlineData("FAm FAm FAm", 0, "F, Am")]
    [InlineData("Cfm7 Cfm7 Cfm7", 0, "C#m7")]    // (a small letter or a digit is no symbol of its own: a sharp, without sharps in the key too)
    [InlineData("C47 C47 C47", 0, "C#7")]
    [InlineData("Aam Aam Aam", -4, "Abm")]       // (among flats it is a flat)
    [InlineData("Dfm Dfm Dfm", -4, "Dbm")]
    public void TheSymbolsOfAPraiseSongSheetAreRead(string read, int key, string expected) =>
        Assert.Equal(expected, string.Join(", ", ScoreTranscriber.Chords(read, letter: false, key, 0, 100, 20).Select(c => c.Root + c.Kind + (c.Bass is null ? "" : "/" + c.Bass))));

    // Two symbols cut as one picture: each stands where it is in a copy, also when the OCR read two of the three copies,
    // or two copies were drawn.
    [Theory]
    [InlineData("CmGm CmGm CmGm", 3, 110)]
    [InlineData("CmGm CmGm", 3, 110)]
    [InlineData("CmGm CmGm", 2, 110)]
    [InlineData("CmGm CmGm xy", 3, 110)]
    [InlineData("CmGm DmOm CmGm", 3, 110)]   // (the middle copy misread: the two alike are the first and the third)
    [InlineData("CmGmx CmGm", 3, 108)]       // (a letter too many in the first of two copies: no third copy is in it)
    [InlineData("CmGmAm CmGm", 2, 107)]      // (the second of two copies read shorter: a third along, not two thirds)
    public void ChordsOfOnePictureStandWhereTheyAreInACopy(string read, int copies, int second) =>
        Assert.Equal([100, second], ScoreTranscriber.Chords(read, letter: false, 0, 0, 100, 20, copies: copies).Select(c => Math.Round(c.X)));

    // Words given with a part the song database's form has not, as a bridge, are not held behind other songs: there are none.
    [Fact]
    public void WordsGivenWithOtherPartsAreTakenWhenMoreThanHalfOfWhatWasReadIsInThem() =>
        Assert.NotNull(ScoreTranscriber.FindSong([new(0, 0, [], [], "가나다라마바사아자차카타하하하하하하하하하")], [("", "[Bridge] 가나다라마바사아자차카타")]));

    // One verse and one row a line: the words are as printed when they are about as many as the letters read, or more and
    // the lines have room for them (it is said then); to be followed through the rows when they are more than that, or
    // fewer than the letters read.
    [Theory]
    [InlineData(60, 58, 60, true, false)]
    [InlineData(60, 45, 60, true, true)]      // (a row was not read)
    [InlineData(60, 44, 60, true, true)]      // (letters of every row were not read)
    [InlineData(90, 45, 60, false, false)]    // (repeats written out)
    [InlineData(40, 58, 60, false, false)]    // (a phrase printed twice and kept once)
    [InlineData(80, 60, 80, true, true)]      // (the limit: repeats written out, and as much room where no syllable is)
    public void WordsOfOneVerseAreAsPrintedWhenTheLinesHaveRoomForThem(int song, int read, int room, bool printed, bool said)
    {
        var doubts = new List<string>();
        Assert.Equal(printed, ScoreTranscriber.AsPrinted(new("", [[.. Enumerable.Repeat(new Syllable("가", true, true), song)]], []), [new(0, 0, [], [], new string('가', read))], room, doubts));
        Assert.Equal(said ? [$"{read} of the song's {song} syllables were read under the staffs: the others are written from the song's words; look at them"] : Array.Empty<string>(), doubts);
    }

    // Two staffs, of eight and of four notes, and a row of eight syllables read under the first. The words of the song
    // that the lines have room for go under the second staff too, where something is printed under it of which the OCR
    // read no letter, or one, and it is said. Words that are more are the song as it is sung: those read are written.
    [Theory]
    [InlineData(710, "", 0, "[1]\n주 예수여 내 맘에 와\n찬양하세", "주 예 수 여 내 맘 에 와 찬 양 하 세", 8)]     // (the second line's row was not read)
    [InlineData(710, "찬", 0, "[1]\n주 예수여 내 맘에 와\n찬양하세", "주 예 수 여 내 맘 에 와 찬 양 하 세", 9)]   // (one of its four letters was read)
    [InlineData(710, "", 2, "[1]\n주 예수여 내 맘에 와\n찬양하세", "주 예 수 여 내 맘 에 와 찬 양 하 세", 8)]     // (and two notes of the first line read as tied on: it has room for its eight letters)
    [InlineData(0, "", 0, "[1]\n주 예수여 내 맘에 와\n내 맘에 와", "주 예 수 여 내 맘 에 와", 0)]                 // (an interlude with nothing under it, and the words as sung: a phrase twice)
    [InlineData(710, "", 0, "[1]\n주 예수여 내 맘에 와\n주 예수여 내 맘에 와", "주 예 수 여 내 맘 에 와", 0)]     // (the words as sung, all of them twice: more than both lines hold)
    [InlineData(710, "", 0, "[1]\n주 예수여 내 맘에 와\n내 맘에 와", "주 예 수 여 내 맘 에 와 내 맘 에 와", 8)]  // (the limit: what is printed under the second staff is not known to be words)
    public async Task WordsOfOneVerseGoUnderALineWhoseRowWasNotRead(int unread, string lower, int tied, string song, string under, int read)
    {
        var page = ScorePage.White(1920, 900);
        foreach (int top in new[] { 200, 600 }) for (int line = 0; line < 5; line++) Box(page, 60, top + 16 * line, 1800, 2);
        int[] first = [300, 450, 600, 750, 950, 1100, 1250, 1400], second = [300, 700, 1100, 1500];
        foreach (var (y, notes) in new[] { (310, first), (unread, unread == 710 ? second : first) }.Where(r => r.Item1 > 0)) foreach (int x in notes) { Box(page, x - 20, y, 18, 44); Box(page, x + 2, y, 18, 44); }
        static string Y(string bar) => bar.Replace(", 220", ", 620");
        var bars = MelodyReading.Choose([Read([Bar(string.Join(' ', first.Take(4).Select(x => $"C5:quarter@{x}")), Time(4, 4)), Bar(string.Join(' ', first.Skip(4).Select(x => $"C5:quarter@{x}"))),
            Y(Bar("D5:whole@300", "<print new-system=\"yes\"/>")), .. second.Skip(1).Select(x => Y(Bar($"D5:whole@{x}")))])]);
        for (int n = 0; n < tied; n++) bars[1].Notes[2 * n] = bars[1].Notes[2 * n] with { Tie = true };
        var result = await ScoreTranscriber.WriteAsync(page, bars, [(200, 266), (600, 666)], null, (p, whole, _) => Task.FromResult<IReadOnlyList<TextBox>[]>(whole
            ? [.. p.Select(_ => (IReadOnlyList<TextBox>)[])] : [[new("주예수여내맘에와", 40, 10, 376, 40), .. lower == "" ? Array.Empty<TextBox>() : [new(lower, 44, 106, 40, 40)]], [], [], [], []]), [("주 예수여", song)], default);
        Assert.Equal("주 예수여", result.Song);
        Assert.Equal(under, string.Join(' ', result.Score.Descendants("lyric").Select(l => l.Element("text")!.Value)));
        Assert.Equal(read == 0 ? Array.Empty<string>() : [$"{read} of the song's 12 syllables were read under the staffs: the others are written from the song's words; look at them"], result.Doubts);
    }

    // The song database has many praise songs as they are sung, with the repeats written out; the picture has the words once.
    [Fact]
    public void WordsKeptAsSungAreFollowedToTheRowsAsPrinted()
    {
        var sung = SongLyrics.Sung("모든 상황 속에서\n주를 찬양할지라\n내 영혼이 확정되고 (x2)\n주의 얼굴 구할 때\n주의 영을 부으사\n내 영혼이 확정되고\n주를 찬양할 때");
        Assert.DoesNotContain(sung, s => s.Text is "x" or "2");
        LyricRow Row(int line, int number, string read) => new(line, number, [.. read.Select((_, i) => 100.0 * i)], [.. read], read);
        var doubts = new List<string>();
        // (황 read 항, 영 not read)
        var lyrics = ScoreTranscriber.FromRows([Row(0, 0, "모든상항속에서주를찬양할지라"), Row(0, 1, "주의얼굴구할때주의을부으사"), Row(1, 0, "내영혼이확정되고주를찬양할때")], sung, doubts);
        static string Text(IEnumerable<Syllable> words) => string.Concat(words.Select(s => (s.Begins ? " " : "") + s.Text + (s.Line ? "/" : ""))).Trim();
        Assert.Equal(["모든 상황 속에서/ 주를 찬양할지라/", "주의 얼굴 구할 때/ 주의 영을 부으사/"], lyrics.Verses.Select(Text));
        Assert.Equal("내 영혼이 확정되고/ 주를 찬양할 때/", Text(lyrics.Refrain));
        Assert.Empty(doubts);

        // Words the song has not are written as read, and said.
        Assert.Equal("주의얼굴구할때할렐루야", string.Concat(ScoreTranscriber.Followed("주의얼굴구할때할렐루야", sung, doubts).Select(s => s.Text)));
        Assert.Contains("not in the song's words", Assert.Single(doubts));
    }

    // As in an old lead sheet (축복의 사람, 566 pixels wide, 2026-12-22): the 7 of a B7 is printed small and raised.
    [Fact]
    public void ASmallRaisedSignJoinsItsLetterAndIsMadeLargerOnTheLine()
    {
        var page = ScorePage.White(600, 200);
        for (int line = 0; line < 5; line++) Box(page, 20, 150 + 10 * line, 560, 1);   // the staff, 10 apart
        Box(page, 100, 110, 12, 20);   // a letter, two spaces high
        Box(page, 114, 112, 6, 9);     // a small sign raised beside it
        Box(page, 300, 110, 12, 20);
        Box(page, 314, 122, 8, 8);     // a small letter on the line
        Box(page, 440, 110, 12, 20);
        Box(page, 456, 110, 4, 10);    // the hook of a bracket,
        Box(page, 460, 110, 40, 2);    // whose stroke is taken away
        Box(page, 520, 110, 12, 20);
        Box(page, 532, 110, 40, 2);    // a bracket's stroke that touches a letter
        var symbols = page.Symbols(95, 150, 10);
        Assert.Equal([100, 300, 440, 520], symbols.Select(s => s.Left));
        Assert.Equal([true, false, false, false], symbols.Select(s => s.Sign));
        Assert.Equal([false, false, false, true], symbols.Select(s => s.Bracket));
        // The sign is 6 wide as printed and 11 wide in the picture, and stands on the line there.
        Assert.Equal([12 + 2 + 11, 12 + 2 + 8, 12, 12], symbols.Select(s => s.Picture.Width));
        var sign = symbols[0].Picture;
        Assert.True(sign.Pixels[(sign.Height - 2) * sign.Width + sign.Width - 4] < 128);
    }

    // A small raised sign the OCR did not read, put down beside its letter or touching it, is written as a 7 and said.
    [Theory]
    [InlineData("E E E", 0, "E7 E E7 E", 2)]
    [InlineData("Bb Bb Bb", 0, "Bb Bb Bb Bb", 0)]   // (the sign was read: it is the flat)
    [InlineData("Ab Ab Ab", -1, "Ab Ab Ab Ab", 0)]
    [InlineData("A A A", -1, "A7 A A7 A", 2)]       // (among flats a wide letter is given a flat: not where the sign makes it wide)
    [InlineData("Ab A A", -2, "Ab A A A", 0)]       // (one copy was read with the flat: it is the sign)
    [InlineData("A A. A", -1, "A7 A A A", 1)]       // (a dot is no flat; and no letter alone, for a sign that touches)
    public async Task ARaisedSignThatWasNotReadIsWrittenAsASevenAndIsADoubt(string read, int key, string chords, int said)
    {
        var page = ScorePage.White(1920, 700);
        void Box(int x, int y, int wide, int high)
        {
            for (int row = y; row < y + high; row++) for (int column = x; column < x + wide; column++) page.Pixels[row * page.Width + column] = 0;
        }
        for (int line = 0; line < 5; line++) Box(60, 200 + 16 * line, 1800, 2);
        int[] notes = [300, 700, 1100, 1500];
        foreach (int x in notes) Box(x - 45, 150, 20, 26);
        Box(277, 152, 9, 13);     // a small sign raised beside the first letter
        Box(1075, 150, 8, 12);    // one that touches the third
        var bars = Read(Bar("C5:quarter@300 C5:quarter@700 C5:quarter@1100 C5:quarter@1500", Time(4, 4)));
        MelodyReading.SetKey(bars, key);
        Task<IReadOnlyList<TextBox>[]> Ocr(IReadOnlyList<ScorePage> pages, bool whole, CancellationToken token) =>
            Task.FromResult<IReadOnlyList<TextBox>[]>([.. pages.Select(_ => (IReadOnlyList<TextBox>)(whole ? [new(read, 0, 0, 60, 26)] : []))]);

        var result = await ScoreTranscriber.WriteAsync(page, bars, [(200, 266)], null, Ocr, [], default);

        Assert.Equal(chords.Split(' '), result.Score.Descendants("harmony").Select(h => h.Descendants("root-step").Single().Value
            + (h.Descendants("root-alter").SingleOrDefault()?.Value == "-1" ? "b" : "") + (h.Element("kind")!.Value == "dominant" ? "7" : "")));
        Assert.Equal(said, result.Doubts.Count(d => d.Contains("a small raised sign of the chord symbol read as") && d.Contains("7 is written")));
    }

    [Fact]
    public void ATitleReadWordByWordIsWrittenWhole()
    {
        Assert.Equal("광야를 지나며", ScoreTranscriber.Heading([new("지나며", 973, 38, 171, 53), new("광야를", 768, 30, 189, 94), new("장진숙 작사", 39, 64, 147, 42), new("G7", 1525, 145, 89, 38)]));
        Assert.Equal("길을 만드시는 분", ScoreTranscriber.Heading([new("Way Maker", 761, 122, 395, 103), new("길을 만드시는 분", 762, 220, 395, 59), new("Leeland", 1667, 268, 120, 37)]));
    }

    // homr misses most endings; the OCR reads their numbers. A 1. and 2. over the same bar number verses.
    [Fact]
    public async Task EndingsAreWrittenByTheNumbersOverTheStaff()
    {
        var bars = MelodyReading.Choose([Read(Bar("C5:whole@300", Time(4, 4)), Bar("C5:whole@700"), Bar("D5:whole@1100"), Bar("D5:whole@1500"))]);
        async Task<ScoreTranscriber.Result> With(params TextBox[] numbers) => await ScoreTranscriber.WriteAsync(ScorePage.White(1900, 500), bars, [(200, 266)], "제목",
            (p, whole, _) => Task.FromResult<IReadOnlyList<TextBox>[]>(whole ? [.. p.Select(_ => (IReadOnlyList<TextBox>)[])] : [[], [], [], numbers, []]), [], default);
        static string Barlines(ScoreTranscriber.Result r) => string.Join(' ', r.Score.Descendants("barline").Where(b => b.Element("ending") is not null)
            .Select(b => $"{(string)b.Parent!.Attribute("number")!}{((string)b.Attribute("location")!)[0]}{(string)b.Element("ending")!.Attribute("number")!}{(b.Element("repeat") is null ? "" : ":")}"));
        Assert.Equal("", Barlines(await With(new("1.", 660, 60, 20, 20), new("2.", 660, 90, 20, 20))));
        Assert.Equal("", Barlines(await With(new("1.주님의", 660, 60, 80, 20), new("2.", 1060, 60, 20, 20))));   // (a verse's number with its words)
        var result = await With(new("1.", 660, 60, 20, 20), new("2.", 1060, 60, 20, 20));
        Assert.Equal("2l1 2r1: 3l2 3r2", Barlines(result));
        Assert.Contains(result.Doubts, d => d.Contains("a 1. ending from bar 2") && d.Contains("a 2. ending from bar 3"));
    }

    // The strip read over a staff holds the rows of syllables of the staff before: a 1. before the first syllable of one,
    // or close before a syllable inside it, numbers a verse.
    [Theory]
    [InlineData(260, 502, "")]                    // at the start of the row of syllables
    [InlineData(260, 582, "2l1 3r1: 4l2 4r2")]    // close over the staff, where an ending's number stands
    [InlineData(460, 502, "3l1 3r1: 4l2 4r2")]    // as high as the row, where it has no syllable: the staffs stand close
    [InlineData(660, 502, "")]                    // as high as the row and close before a syllable inside it: after the end of a refrain
    public async Task ANumberInARowOfSyllablesIsNoEndings(int left, int y, string endings)
    {
        var page = ScorePage.White(1920, 900);
        foreach (int top in new[] { 200, 600 }) for (int line = 0; line < 5; line++) Box(page, 60, top + 16 * line, 1800, 2);
        int[] notes = [300, 700, 1100, 1500];
        foreach (int x in notes) { Box(page, x - 20, 480, 18, 44); Box(page, x + 2, 480, 18, 44); }   // a row of syllables over the second staff
        static string Y(string bar) => bar.Replace(", 220", ", 620");
        var bars = MelodyReading.Choose([Read([Bar("C5:quarter@300 C5:quarter@700 C5:quarter@1100 C5:quarter@1500", Time(4, 4)),
            Y(Bar("D5:whole@300", "<print new-system=\"yes\"/>")), .. notes.Skip(1).Select(x => Y(Bar($"D5:whole@{x}")))])]);
        // (the strip over the second staff begins 128 above it, at 472, and is the second on its page: 160 down)
        var result = await ScoreTranscriber.WriteAsync(page, bars, [(200, 266), (600, 666)], "제목", (p, whole, _) => Task.FromResult<IReadOnlyList<TextBox>[]>(whole
            ? [.. p.Select(_ => (IReadOnlyList<TextBox>)[])] : [[new("주예수여", 40, 10, 200, 40)], [], [], [new("1.", left, y - 472 + 150, 20, 20), new("2.", 1060, 582 - 472 + 150, 20, 20)], []]), [], default);
        Assert.Equal(endings, string.Join(' ', result.Score.Descendants("barline").Where(b => b.Element("ending") is not null)
            .Select(b => $"{(string)b.Parent!.Attribute("number")!}{((string)b.Attribute("location")!)[0]}{(string)b.Element("ending")!.Attribute("number")!}{(b.Element("repeat") is null ? "" : ":")}")));
    }

    // A picture of several symbols is too wide for three copies of it in a third of the page all symbols share: the two
    // that end inside its third are put there, not over the next symbol's place. Too wide for two, it is read alone only.
    [Theory]
    [InlineData(10, "CmGm CmGm CmGm", "", 2, "minor minor")]
    [InlineData(10, "", "CmGm CmGm", 2, "minor minor")]   // (read in the shared page only)
    [InlineData(13, "", "CmGm CmGm", 0, "")]              // (what the OCR says of a place the picture is not in is not taken)
    public async Task AWidePictureOfSeveralSymbolsIsNotLaidOverTheNextOnesPlace(int letters, string alone, string together, int copies, string kinds)
    {
        var page = ScorePage.White(1920, 700);
        for (int line = 0; line < 5; line++) Box(page, 60, 200 + 16 * line, 1800, 2);
        for (int letter = 0; letter < letters; letter++) Box(page, 400 + 26 * letter, 150, 20, 26);   // letters close together
        var bars = Read(Bar("C5:quarter@300 C5:quarter@700 C5:quarter@1100 C5:quarter@1500", Time(4, 4)));
        ScorePage? shared = null;
        var result = await ScoreTranscriber.WriteAsync(page, bars, [(200, 266)], null, (p, whole, _) =>
        {
            if (!whole) shared = p[1];
            return Task.FromResult<IReadOnlyList<TextBox>[]>([.. p.Select((_, k) => (IReadOnlyList<TextBox>)(
                whole ? alone == "" ? [] : [new(alone, 0, 0, 800, 26)] : k == 1 ? [new(together, 20, 10, 500, 26)] : []))]);
        }, [], default);
        Assert.Equal(kinds.Split(' ', StringSplitOptions.RemoveEmptyEntries), result.Score.Descendants("harmony").Select(h => h.Element("kind")!.Value));
        var ink = Enumerable.Range(0, shared!.Width).Select(x => Enumerable.Range(0, shared.Height).Any(row => shared.Pixels[row * shared.Width + x] < 128)).ToList();
        Assert.Equal(letters * copies, Enumerable.Range(0, ink.Count).Count(x => ink[x] && !ink[x - 1]));   // (a letter is a run of columns with ink)
        Assert.DoesNotContain(true, ink.Skip(640));
    }

    // A symbol wider than a letter and read as one letter is said, also where the key gives the letter its sharp. Not one
    // that is read whole with the key: among sharps the F of a CFm is the sign of a C#m, which without the key is a C
    // and an Fm, here with one C more.
    [Theory]
    [InlineData("G G G", 0, "major", 1)]
    [InlineData("F F F", 1, "major", 1)]
    [InlineData("CFm CFm C", 3, "minor", 0)]
    public async Task ASymbolWiderThanTheLetterReadIsADoubt(string read, int key, string kind, int said)
    {
        var page = ScorePage.White(1920, 700);
        for (int line = 0; line < 5; line++) Box(page, 60, 200 + 16 * line, 1800, 2);
        for (int letter = 0; letter < 3; letter++) Box(page, 280 + 26 * letter, 150, 20, 26);   // three letters close together
        var bars = Read(Bar("C5:quarter@300 C5:quarter@700 C5:quarter@1100 C5:quarter@1500", Time(4, 4)));
        MelodyReading.SetKey(bars, key);
        var result = await ScoreTranscriber.WriteAsync(page, bars, [(200, 266)], null, (p, whole, _) =>
            Task.FromResult<IReadOnlyList<TextBox>[]>([.. p.Select(_ => (IReadOnlyList<TextBox>)(whole ? [new(read, 0, 0, 200, 26)] : []))]), [], default);
        Assert.Equal([kind], result.Score.Descendants("harmony").Select(h => h.Element("kind")!.Value));
        Assert.Equal(said, result.Doubts.Count(d => d.Contains("is wider than one letter")));
    }

    [Fact]
    public async Task WordsGivenThatAreNotThePicturesAreRefused()
    {
        var bars = MelodyReading.Choose([Read(Bar("C5:whole@300", Time(4, 4)))]);
        var refused = await Assert.ThrowsAsync<ModelContextProtocol.McpException>(() => ScoreTranscriber.WriteAsync(ScorePage.White(1900, 500), bars, [(200, 266)], "제목",
            (p, whole, _) => Task.FromResult<IReadOnlyList<TextBox>[]>([.. p.Select(_ => (IReadOnlyList<TextBox>)[])]), [], default, given: "다른 노래의 가사"));
        Assert.Contains("Nothing was written", refused.Message);
        // (an empty text is no words given)
        var blank = await ScoreTranscriber.WriteAsync(ScorePage.White(1900, 500), bars, [(200, 266)], "제목",
            (p, whole, _) => Task.FromResult<IReadOnlyList<TextBox>[]>([.. p.Select(_ => (IReadOnlyList<TextBox>)[])]), [], default, given: " \n");
        Assert.Contains(blank.Doubts, d => d.Contains("the song is not in the song database"));
    }

    // Four symbols over four notes, the OCR's stand-in reads each as G; the third is lower than the others, as the corner of a
    // bracket, and is no chord.
    [Fact]
    public async Task ALoneLetterLowerThanTheChordSymbolsIsNoChord()
    {
        var page = ScorePage.White(1920, 700);
        void Box(int x, int y, int wide, int high)
        {
            for (int row = y; row < y + high; row++) for (int column = x; column < x + wide; column++) page.Pixels[row * page.Width + column] = 0;
        }
        for (int line = 0; line < 5; line++) Box(60, 200 + 16 * line, 1800, 2);
        int[] notes = [300, 700, 1100, 1500];
        foreach (int x in notes) Box(x - 45, x == 1100 ? 156 : 150, 20, x == 1100 ? 20 : 26);
        var bars = Read(Bar("C5:quarter@300 C5:quarter@700 C5:quarter@1100 C5:quarter@1500", Time(4, 4)));
        static Task<IReadOnlyList<TextBox>[]> Ocr(IReadOnlyList<ScorePage> pages, bool whole, CancellationToken token) =>
            Task.FromResult<IReadOnlyList<TextBox>[]>([.. pages.Select(_ => (IReadOnlyList<TextBox>)(whole ? [new("G G G", 0, 0, 60, 26)] : []))]);

        var result = await ScoreTranscriber.WriteAsync(page, bars, [(200, 266)], null, Ocr, [], default);

        Assert.Equal(["300", "700", "1500"], result.Score.Descendants("harmony").Select(h => notes[h.ElementsBeforeSelf("note").Count()].ToString()));
    }

    // As hymn 395 bar 1 and 077 bar 10 (2026-12-22): a symbol just left of the first of two close notes (2.5 spaces apart) is
    // the first's, not the one 3.5 spaces from its start; a wide one 4 spaces left of its note is that note's, not the one before.
    [Fact]
    public async Task AChordSymbolIsTheNoteItStandsOverAlsoOverCloseNotesAndWhenItIsWide()
    {
        var page = ScorePage.White(1920, 700);
        void Box(int x, int y, int wide, int high)
        {
            for (int row = y; row < y + high; row++) for (int column = x; column < x + wide; column++) page.Pixels[row * page.Width + column] = 0;
        }
        for (int line = 0; line < 5; line++) Box(60, 200 + 16 * line, 1800, 2);
        int[] notes = [300, 340, 600, 700];
        Box(286, 150, 20, 26);
        Box(636, 150, 28, 26);   // (two letters)
        Box(670, 150, 28, 26);
        var bars = Read(Bar("C5:eighth@300 C5:eighth@340 C5:quarter@600", Time(2, 4)), Bar("C5:half@700"));
        static Task<IReadOnlyList<TextBox>[]> Ocr(IReadOnlyList<ScorePage> pages, bool whole, CancellationToken token) =>
            Task.FromResult<IReadOnlyList<TextBox>[]>([.. pages.Select(_ => (IReadOnlyList<TextBox>)(whole ? [new("G G G", 0, 0, 60, 26)] : []))]);

        var result = await ScoreTranscriber.WriteAsync(page, bars, [(200, 266)], null, Ocr, [], default);

        Assert.Equal(["300", "700"], result.Score.Descendants("harmony").Select(h => notes[h.ElementsBeforeSelf("note").Count() + 3 * h.Parent!.ElementsBeforeSelf("measure").Count()].ToString()));
    }

    // A staff with lines 16 pixels apart, its bottom line at 264, and filled heads at the height of G4 (the second line).
    private static ScorePage StaffWithHeads(params int[] heads)
    {
        var page = ScorePage.White(1200, 400);
        for (int line = 0; line < 5; line++) Box(page, 60, 200 + 16 * line, 1100, 2);
        foreach (int x in heads) Box(page, x - 9, 242, 19, 14);
        return page;
    }

    [Fact]
    public void NotesHomrPutCloseTogetherGoToTheHeadsBetweenTheNotesAroundThem()
    {
        // As in hymn 207 bar 11 (2026-12-22): three quarters read within 30 pixels, their heads 120 apart.
        var page = StaffWithHeads(300, 420, 540, 700);
        var bars = Read(Bar("G4:quarter@300 G4:quarter@315 G4:quarter@330 G4:quarter@700", Time(4, 4)));

        ScoreTranscriber.PutOnHeads(page, bars, 0, (200, 266), 80);

        Assert.All(bars[0].Notes.Zip([300, 420, 540, 700]), n => Assert.InRange(n.First.X!.Value, n.Second - 3, n.Second + 3));
    }

    [Theory]
    [InlineData(true)]    // homr read the note in another voice
    [InlineData(false)]   // only its head is there
    public void ARestWithSyllablesUnderItIsTheNotePrintedThere(bool voice)
    {
        // As in hymns 207 and 244 bar 7 (2026-12-22): the first note of a bar read as a rest.
        var page = StaffWithHeads(300, 500, 700, 900);
        string other = voice ? "<note><!-- imgpos: 505, 248 --><pitch><step>G</step><octave>4</octave></pitch><voice>2</voice><type>quarter</type></note>" : "";
        var bars = Read("<measure>" + Time(4, 4) + "<note><!-- imgpos: 300, 248 --><pitch><step>G</step><octave>4</octave></pitch><type>quarter</type></note>"
            + "<note><!-- imgpos: 520, 230 --><rest/><type>quarter</type></note>" + other
            + string.Concat(new[] { 700, 900 }.Select(x => $"<note><!-- imgpos: {x}, 248 --><pitch><step>G</step><octave>4</octave></pitch><type>quarter</type></note>")) + "</measure>");
        LyricRow Row(int number, string letters) => new(0, number, [300, 502, 700, 900], [.. letters], letters);
        var doubts = new List<string>();

        ScoreTranscriber.SungRests(page, bars, [Row(0, "주예수여"), Row(1, "내맘에와")], 0, (200, 266), doubts);

        Assert.Equal("G4:quarter G4:quarter G4:quarter G4:quarter", Written(bars[0]));
        Assert.Equal(["bar 1: a rest with words under it was taken for the note G4 printed there: look whether it is so"], doubts);
    }

    [Fact]
    public void ARestWithASyllableUnderItInOneRowOnlyStaysARest()
    {
        var page = StaffWithHeads(300, 500, 700, 900);
        var bars = Read("<measure>" + Time(4, 4) + "<note><!-- imgpos: 300, 248 --><pitch><step>G</step><octave>4</octave></pitch><type>quarter</type></note>"
            + "<note><!-- imgpos: 520, 230 --><rest/><type>quarter</type></note>"
            + string.Concat(new[] { 700, 900 }.Select(x => $"<note><!-- imgpos: {x}, 248 --><pitch><step>G</step><octave>4</octave></pitch><type>quarter</type></note>")) + "</measure>");
        var doubts = new List<string>();

        ScoreTranscriber.SungRests(page, bars, [new(0, 0, [300, 502, 700, 900], [.. "주예수여"], "주예수여"), new(0, 1, [300, 700, 900], [.. "내에와"], "내에와")], 0, (200, 266), doubts);

        Assert.True(bars[0].Notes[1].Rest);
        Assert.Empty(doubts);
    }

    // As in hymns 178 and 244 (2026-12-22): the song database has another edition's words.
    [Theory]
    [InlineData("불러 곧 나와 맞으라", "불러주님나와맞으라", "불러 주님 나와 맞으라", "주님 for 곧")]
    [InlineData("죽음 없는 곳이라", "죽음도없는곳이라", "죽음도 없는 곳이라", "도 added after 죽음")]
    [InlineData("주 예수 믿는 자여", "추예수믿는자여", "주 예수 믿는 자여", null)]          // a letter misread
    [InlineData("향기로운 봄철에 감사", "향기론봄철에감사", "향기론 봄철에 감사", "론 for 로운")]   // contracted as printed
    [InlineData("주 내 마음 속에 계셔", "주내맘속에계셔", "주 내 맘 속에 계셔", "맘 for 마음")]
    [InlineData("곤하고 겨워 서 쉬려", "곤하고위서쉬려", "곤하고 겨워 서 쉬려", null)]   // fewer otherwise: two syllables read as one
    [InlineData("내 손을 높이 들어", "내손을.이들어", "내 손을 높이 들어", null)]           // a letter not read
    public void TheWordsPrintedAreWrittenWhereTheOcrReadOneLetterMoreThanTheSongDatabaseHas(string song, string read, string written, string? change)
    {
        var lyrics = SongLyrics.Parse("", "[1]\n" + song)!;
        var row = new LyricRow(0, 0, [.. read.Select((_, k) => 100.0 * k)], [.. read.Select(c => c == '.' ? '\0' : c)], read.Replace(".", ""));
        var doubts = new List<string>();

        var verse = ScoreTranscriber.Printed(lyrics, [row], doubts).Verses[0];

        Assert.Equal(written, string.Concat(verse.Select(s => s.Text + (s.Ends ? " " : ""))).Trim());
        Assert.Equal(change is null ? [] : [$"verse 1: the words printed differ from the song database's and are written: {change}"], doubts);
    }

    // A drawn page: a staff and two rows of four syllables (two strokes each) under it. The
    // OCR's stand-in reads the first row right and one letter of the second wrong; the words come from the song database.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]   // with a row of dynamics between the staff and the syllables: no row of syllables
    public async Task TheSongsWordsAreWrittenUnderTheNotesTheirSyllablesStandUnder(bool loud)
    {
        var page = ScorePage.White(1920, 700);
        void Box(int x, int y, int wide, int high)
        {
            for (int row = y; row < y + high; row++) for (int column = x; column < x + wide; column++) page.Pixels[row * page.Width + column] = 0;
        }
        for (int line = 0; line < 5; line++) Box(60, 200 + 16 * line, 1800, 2);
        int[] notes = [300, 700, 1100, 1500];
        var (wide, high) = loud ? (12, 30) : (18, 44);   // (as small as the dynamics)
        foreach (int x in notes) foreach (int y in new[] { 310, 380 }) { Box(x - 2 - wide, y, wide, high); Box(x + 2, y, wide, high); }
        foreach (int x in loud ? notes : []) Stamp(page, 0xe52f, x - 20, 271 - 1.5 * OwnScore.Outline(0xe52f).Bounds.Top, 1.5);
        Box(655, 150, 20, 26);   // a chord symbol, left of the second note's head as it is printed
        var bars = Read(Bar("C5:quarter@300 C5:quarter@700 C5:quarter@1100 C5:quarter@1500", Time(4, 4)));
        static Task<IReadOnlyList<TextBox>[]> Ocr(IReadOnlyList<ScorePage> pages, bool whole, CancellationToken token)
        {
            // (the chord symbols, each alone, three copies of it side by side)
            if (whole) return Task.FromResult<IReadOnlyList<TextBox>[]>([.. pages.Select(_ => (IReadOnlyList<TextBox>)[new("G G G", 4, 4, 60, 26)])]);
            // Where the ink of each row of syllables is.
            var words = pages[0];
            var rows = new List<TextBox>();
            bool Ink(int y) => Enumerable.Range(0, words.Width).Any(x => words.Pixels[y * words.Width + x] < 128);
            string[] read = ["주예수여", "내맘에오"];
            for (int y = 0; y < words.Height; y++)
            {
                if (!Ink(y)) continue;
                int from = y;
                while (y < words.Height && Ink(y)) y++;
                Assert.True(rows.Count < 2, "more than the two rows of syllables");
                var dark = Enumerable.Range(0, words.Width).Where(x => words.Pixels[(from + 5) * words.Width + x] < 128).ToList();
                rows.Add(new(read[rows.Count], dark[0], from, dark[^1] - dark[0], y - from));
            }
            return Task.FromResult<IReadOnlyList<TextBox>[]>([rows, [], [], [], []]);
        }

        var result = await ScoreTranscriber.WriteAsync(page, bars, [(200, 266)], null, Ocr,
            [("다른 찬송", "[1]\n아주 다른 말"), ("주 예수여", "[1]\n주 예수여\n[2]\n내 맘에 와")], default);

        Assert.Equal("주 예수여", result.Song);
        Assert.Equal((1, 2, false), (result.Bars, result.Verses, result.Refrain));
        Assert.Equal(loud ? ["dynamics were read: ff in bar 1, ff in bar 1, ff in bar 1, ff in bar 1: look whether they are printed so"] : [], result.Doubts);
        Assert.Equal("700", Assert.Single(result.Score.Descendants("harmony")).ElementsAfterSelf("note").Select(n => new[] { 300, 700, 1100, 1500 }[n.ElementsBeforeSelf("note").Count()].ToString()).First());
        var under = result.Score.Descendants("note").Select(n => string.Join('/', n.Elements("lyric").Select(l => l.Element("syllabic")!.Value + ":" + l.Element("text")!.Value))).ToList();
        Assert.Equal(["single:주/single:내", "begin:예/begin:맘", "middle:수/end:에", "end:여/single:와"], under.Select(u => u.Replace("1. ", "").Replace("2. ", "")));
        MusicXmlScore.Parse(MusicXmlScore.Load(System.Text.Encoding.UTF8.GetBytes(result.Score.ToString()))).CheckWritten("not drawn");   // score_deck_create takes it
    }
}
