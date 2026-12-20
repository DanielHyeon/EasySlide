using ModelContextProtocol;
using Xunit;

namespace Axicultus.Mcp.Tests;

/// <summary>Setting scoreEngine: score_deck_create with Axicultus's own engine, without MuseScore, and when MuseScore takes over.</summary>
public class OwnScoreDeckTests
{
    private static string Compact(string xml) => System.Xml.Linq.XDocument.Parse(xml).ToString(System.Xml.Linq.SaveOptions.DisableFormatting);

    private static string Song => Compact(Scores.Words(Scores.Xml("4/4", "C4:q E4:q G4:q B4:q", "C4:q E4:q G4:h", "C4:q E4:q G4:q B4:q", "C4:w"), "주를찬양 합니다/ 주를찬양 해"));

    private static async Task<ScoreDeckResult> Create(TempFolder folder, string xml, string? setting, Func<Axicultus.ScoreEditor.MuseScoreEngine?>? find = null, string look = "plain")
    {
        if (setting is not null) folder.File(@"Admin\Mcp\service-prep.json", $$"""{ "scoreEngine": "{{setting}}" }""");
        return (await ScoreDeck.CreateAsync(new DataRoot(folder.Path), folder.File("song.musicxml", xml), "시험 곡 (C) 콘티.pptx", null, null, null, _ => 0,
            find ?? (() => null), default, folder.Path, look)).Result;
    }

    [Theory]
    [InlineData(null, false, false)]
    [InlineData("musescore", false, false)]
    [InlineData(" Axicultus ", true, false)]
    [InlineData("lilypond", false, true)]
    public void TheSettingChoosesTheEngineAndMuseScoreIsTheDefault(string? setting, bool own, bool warned)
    {
        using var folder = new TempFolder();
        if (setting is not null) folder.File(@"Admin\Mcp\service-prep.json", $$"""{ "scoreEngine": "{{setting}}" }""");
        var warnings = new List<string>();
        Assert.Equal(own, ScoreDeck.OwnEngine(new DataRoot(folder.Path), warnings));
        Assert.Equal(warned, warnings.Count == 1);
    }

    [Theory]
    [InlineData("plain")]
    [InlineData("hymn")]
    [InlineData("modern")]
    public async Task TheOwnEngineMakesADeckOnAPcWithoutMuseScore(string look)
    {
        using var folder = new TempFolder();
        var deck = await Create(folder, Song, "axicultus", look: look);
        Assert.Equal("Axicultus", deck.DrawnBy);
        Assert.Equal(look, deck.Look!.Name);
        Assert.Equal(12, deck.LyricDrawing.Syllables);
        Assert.Equal(deck.Lines.Count, deck.Slides.Count);
        Assert.Equal(["주를찬양 합니다", "주를찬양 해"], deck.Lines.SelectMany(s => s.Lines).Select(l => l.Text));
        Assert.True(File.Exists(deck.Pptx));
        Assert.Contains("\"drawnBy\":\"Axicultus\"", File.ReadAllText(Path.Combine(deck.Folder, "deck.json")));
        Assert.DoesNotContain(deck.Warnings, w => w.Contains("MuseScore"));
    }

    [Fact]
    public async Task WithoutMuseScoreAScoreTheOwnEngineCannotDrawIsRefusedByName()
    {
        using var folder = new TempFolder();
        string accent = Song.Replace("<type>whole</type>", "<type>whole</type><notations><articulations><accent/></articulations></notations>");
        var error = await Assert.ThrowsAsync<McpException>(() => Create(folder, accent, "axicultus"));
        Assert.Contains("<articulations>", error.Message);
        Assert.Contains("MuseScore Studio 4", error.Message);
        Assert.False(Directory.Exists(ScoreDeck.ScoresFolder(new DataRoot(folder.Path))));
        // Without the setting nothing changed: MuseScore is needed.
        using var other = new TempFolder();
        Assert.Contains("MuseScore Studio 4 is needed", (await Assert.ThrowsAsync<McpException>(() => Create(other, Song, null))).Message);
    }

    // What would be left out or drawn wrong is refused, so MuseScore draws it.
    [Theory]
    [InlineData("<type>whole</type>", "<type>whole</type><notations><articulations><accent/></articulations></notations>", "<articulations>")]
    [InlineData("<syllabic>begin</syllabic><text>주</text>", "<syllabic>begin</syllabic><text>glo</text>", "hyphens")]
    [InlineData("<note>", "<harmony><root><root-step>C</root-step></root><kind>half-diminished</kind></harmony><note>", "half-diminished")]
    [InlineData("<note>", "<harmony><root><root-step>C</root-step></root><kind>major</kind><degree/></harmony><note>", "<degree>")]
    [InlineData("<note>", "<direction><direction-type><words>rit.</words></direction-type></direction><note>", "<words>")]
    [InlineData("<note><rest />", "<note print-object=\"no\"><rest />", "hidden")]
    [InlineData("<fifths>0</fifths>", "<fifths>2</fifths>", "naturals")]
    [InlineData("<sign>G</sign><line>2</line>", "<sign>F</sign><line>4</line>", "clef")]
    public void WhatTheOwnEngineWouldLeaveOutIsRefused(string from, string to, string named)
    {
        using var folder = new TempFolder();
        string xml = Scores.Words(Scores.Xml("4/4", "r:q E4:q G4:q B4:q", "C4:w"), "주를찬 양");
        if (named == "naturals") xml = Scores.Mark(xml, 2, "<attributes><key><fifths>0</fifths></key></attributes>");
        string plain = Compact(xml);
        int at = plain.IndexOf(from, StringComparison.Ordinal);
        Assert.True(at >= 0, plain);
        plain = plain[..at] + to + plain[(at + from.Length)..];
        var unfolded = ScoreUnfold.Unfold(Scores.Parse(plain));
        var error = Assert.Throws<NotSupportedException>(() => OwnScore.Fit(unfolded, MusicXmlScore.Parse(unfolded.Document), 17, 13, false, 40, false, folder.Path));
        Assert.Contains(named, error.Message);
    }

    [Fact]
    public void ATitleTooLongIsMadeSmallerAndRefusedWhenItStillTouchesTheCredits()
    {
        (int? Size, string? Refused) Title(int letters)
        {
            using var folder = new TempFolder();
            string xml = Song.Replace("시험 곡", new string('가', letters)).Replace("<part-list>", "<identification><creator type=\"composer\">Words and Music by Somebody</creator></identification><part-list>");
            var unfolded = ScoreUnfold.Unfold(Scores.Parse(xml));
            try { return (OwnScore.Fit(unfolded, MusicXmlScore.Parse(unfolded.Document), 17, 13, false, 40, false, folder.Path).Pages.TitleSize, null); }
            catch (NotSupportedException ex) { return (null, ex.Message); }
        }
        Assert.Equal(ScoreDeck.TitlePoints, Title(6).Size);
        Assert.InRange(Title(26).Size!.Value, ScoreDeck.MuseScoreTitlePoints, ScoreDeck.TitlePoints - 1);
        Assert.Contains("credits", Title(45).Refused);
    }

    [MuseScoreFact]
    public async Task MuseScoreDrawsWhatTheOwnEngineCannotAndTheAnswerSaysSo()
    {
        using var folder = new TempFolder();
        string accent = Song.Replace("<type>whole</type>", "<type>whole</type><notations><articulations><accent/></articulations></notations>");
        var deck = await Create(folder, accent, "axicultus", Axicultus.ScoreEditor.MuseScoreEngine.Find);
        Assert.Equal("MuseScore", deck.DrawnBy);
        Assert.Contains(deck.Warnings, w => w.StartsWith("Drawn with MuseScore, not with Axicultus's own score engine") && w.Contains("<articulations>"));
        Assert.True(deck.WordGap!.LinesChanged is not null);
    }
}
