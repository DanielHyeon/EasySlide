using System.Xml.Linq;
using ModelContextProtocol;
using Xunit;

namespace Axicultus.Mcp.Tests;

// A pass of the order drawn higher or lower (a089, operator 2026-12-16, the last refrain a half step up as in the earlier
// deck: "첨부처럼 올려"). Only the drawn copy moves; the folded score stays as given.
public class ScoreTransposeTests
{
    // A major (three sharps). Bar 1: C#5 G#4 A4 under E7/G#; bar 2: B4, D#5 written with its sharp sign, E5.
    private static string InA()
    {
        string xml = Scores.Xml("4/4", "C#5:q G#4:q A4:h", "B4:q D#5:q E5:h").Replace("<fifths>0</fifths>", "<fifths>3</fifths>");
        var document = XDocument.Parse(xml.Replace(Scores.DocType, ""));
        var bar2 = document.Descendants("measure").ElementAt(1).Elements("note").ElementAt(1);
        bar2.Element("type")!.AddAfterSelf(new XElement("accidental", "sharp"));
        return Scores.Mark(document.ToString(), 1,
            "<harmony><root><root-step>E</root-step></root><kind>dominant</kind><bass><bass-step>G</bass-step><bass-alter>1</bass-alter></bass></harmony>");
    }

    private static List<XElement> Measures(UnfoldedScore unfolded) => [.. unfolded.Document.Descendants("measure")];

    private static List<string> Pitches(XElement measure) => [.. measure.Elements("note").Select(n => n.Element("pitch")!).Select(p =>
        p.Element("step")!.Value + ((int?)p.Element("alter") switch { 1 => "#", -1 => "b", 2 => "##", -2 => "bb", _ => "" }) + p.Element("octave")!.Value)];

    private static int? Key(XElement measure) => measure.Elements("attributes").Elements("key").Select(k => (int?)k.Element("fifths")).SingleOrDefault();

    // A major up a half step is B flat major (two flats, not five sharps): every pitch moves five places down the line of
    // fifths (C# -> D, G# -> A, A -> B flat), the octave follows the semitones (B4 -> C5), a displayed sharp becomes the sign
    // the new pitch needs (D# -> E natural), the chord symbol's root and bass move too (E7/G# -> F7/A). The key is written
    // where the moved pass starts and again where the next pass returns to A; the order answers the key of each pass.
    [Fact]
    public void APassMovedUpAHalfStepIsSpelledInBFlatAndTheKeyIsWrittenAgainWhenTheNextPassReturns()
    {
        var score = Scores.Parse(InA());
        string folded = score.Document.ToString();
        var unfolded = ScoreUnfold.Unfold(score, [new OrderPass("1-2", 1), new OrderPass("1-2", 1, 1), new OrderPass("1", 1, 0)]);
        var measures = Measures(unfolded);
        Assert.Equal(5, measures.Count);

        Assert.Equal(["C#5", "G#4", "A4"], Pitches(measures[0]));
        Assert.Equal(["D5", "A4", "Bb4"], Pitches(measures[2]));
        Assert.Equal(["C5", "E5", "F5"], Pitches(measures[3]));
        Assert.Equal(["C#5", "G#4", "A4"], Pitches(measures[4]));
        Assert.Equal("natural", measures[3].Elements("note").ElementAt(1).Element("accidental")!.Value);
        Assert.Equal("sharp", measures[1].Elements("note").ElementAt(1).Element("accidental")!.Value);
        var chord = measures[2].Element("harmony")!;
        Assert.Equal(("F", null, "A", null), (chord.Element("root")!.Element("root-step")!.Value, (string?)chord.Element("root")!.Element("root-alter"),
            chord.Element("bass")!.Element("bass-step")!.Value, (string?)chord.Element("bass")!.Element("bass-alter")));
        Assert.Equal(("E", "G", "1"), (measures[4].Element("harmony")!.Element("root")!.Element("root-step")!.Value,
            measures[4].Element("harmony")!.Element("bass")!.Element("bass-step")!.Value, measures[4].Element("harmony")!.Element("bass")!.Element("bass-alter")!.Value));

        Assert.Equal([3, null, -2, null, 3], measures.Select(Key));
        Assert.Equal([new OrderPass("1-2", 1) { Key = "A major" }, new OrderPass("1-2", 1, 1) { Key = "B♭ major" }, new OrderPass("1", 1, 0) { Key = "A major" }],
            unfolded.Order);
        // The folded score is as given.
        Assert.Equal(folded, score.Document.ToString());
    }

    private static string Harmony(string root, string bass)
    {
        static string Part(string name, string note) => $"<{name}><{name}-step>{note[0]}</{name}-step>" +
            (note.Length > 1 ? $"<{name}-alter>{(note[1..] == "#" ? 1 : -1)}</{name}-alter>" : "") + $"</{name}>";
        return $"<harmony>{Part("root", root)}<kind>major</kind>{Part("bass", bass)}</harmony>";
    }

    private static string Spelling(XElement harmony)
    {
        static string Note(XElement part, string name) => part.Element($"{name}-step")!.Value +
            ((int?)part.Element($"{name}-alter") switch { 1 => "#", -1 => "b", 2 => "##", -2 => "bb", _ => "" });
        return Note(harmony.Element("root")!, "root") + "/" + Note(harmony.Element("bass")!, "bass");
    }

    // A chord symbol in a moved pass: its bass keeps its place from the root on the line of fifths while that is one a
    // chord has (from G flat to G sharp under C), else it is spelled as the same pitch within it; neither root nor bass
    // gets a double sharp or flat. A pass not moved keeps the source's spelling, also a misspelled one (rehearsal 5, song
    // 4: C#/F, its last refrain a half step up).
    [Theory]
    [InlineData(3, "C#", "F", "D/F#")]   // the bass misspelled in the source (E# meant): not D/Gb
    [InlineData(3, "A", "C#", "Bb/D")]   // spelled well: moved as before
    [InlineData(3, "D", "A#", "Eb/B")]   // an augmented fifth in the bass stays one: not Eb/Cb
    [InlineData(3, "C", "Gb", "Db/G")]   // a diminished fifth that would need a double flat: not Db/Abb
    [InlineData(4, "Ab", "C", "A/C#")]   // the root would be B double flat
    public void AChordSymbolsBassInAMovedPassIsSpelledFromItsRoot(int fifths, string root, string bass, string moved)
    {
        string xml = Scores.Mark(Scores.Xml("4/4", "A4:w").Replace("<fifths>0</fifths>", $"<fifths>{fifths}</fifths>"), 1, Harmony(root, bass));
        var unfolded = ScoreUnfold.Unfold(Scores.Parse(xml), [new OrderPass("1", 1), new OrderPass("1", 1, 1)]);
        var measures = Measures(unfolded);
        Assert.Equal($"{root}/{bass}", Spelling(measures[0].Element("harmony")!));
        Assert.Equal(moved, Spelling(measures[1].Element("harmony")!));
    }

    // Down: A major down a half step is A flat major (four flats); a flat key up becomes a sharp one where that is shorter.
    [Theory]
    [InlineData(3, 1, -2)]
    [InlineData(3, -1, -4)]
    [InlineData(-2, 2, 0)]
    [InlineData(-3, 1, 4)]
    [InlineData(0, 6, 6)]
    [InlineData(0, -6, -6)]
    [InlineData(5, 2, -5)]
    public void TheMovedKeyHasAtMostSixSharpsOrFlats(int fifths, int semitones, int moved) =>
        Assert.Equal(moved, ScoreUnfold.MovedFifths(fifths, semitones));

    [Fact]
    public void ATransposeOutsideSixSemitonesIsRefused()
    {
        var refused = Assert.Throws<McpException>(() => ScoreUnfold.Unfold(Scores.Parse(InA()), [new OrderPass("1-2", 1, 7)]));
        Assert.Contains("transpose 7", refused.Message);
        Assert.Contains("-6 to 6", refused.Message);
        // An order without transpose, or with 0, draws as before and names no key.
        var plain = ScoreUnfold.Unfold(Scores.Parse(InA()), [new OrderPass("1-2", 1), new OrderPass("1-2", 1, 0)]);
        Assert.All(plain.Order, p => Assert.Null(p.Key));
        Assert.Equal([3, null, null, null], Measures(plain).Select(Key));
    }

    // A pass that jumps into a bar with no attributes of its own gets the key and time in force there in the folded score
    // (as before this change), and moved when the pass is: bar 3 turns to B flat and 4/4, bar 4 has nothing of its own.
    [Fact]
    public void APassJumpingIntoABarWithoutAttributesGetsTheKeyAndTimeInForceThere()
    {
        string xml = Scores.Xml("3/4", "C#5:h.", "A4:h.", "D5:w", "F5:w").Replace("<fifths>0</fifths>", "<fifths>3</fifths>");
        xml = Scores.Mark(xml, 3, "<attributes><key><fifths>-2</fifths></key><time><beats>4</beats><beat-type>4</beat-type></time></attributes>");
        var before = ScoreUnfold.Unfold(Scores.Parse(xml), [new OrderPass("1-2"), new OrderPass("4")]);
        var landed = Measures(before)[2];
        Assert.Equal(-2, Key(landed));
        Assert.Equal("4", landed.Element("attributes")!.Element("time")!.Element("beats")!.Value);

        var moved = ScoreUnfold.Unfold(Scores.Parse(xml), [new OrderPass("1-2"), new OrderPass("4", null, 1)]);
        Assert.Equal([3, null, 5], Measures(moved).Select(Key));
        Assert.Equal(["F#5"], Pitches(Measures(moved)[2]));
        Assert.Equal(["A major", "B major"], moved.Order.Select(p => p.Key));
    }
}
