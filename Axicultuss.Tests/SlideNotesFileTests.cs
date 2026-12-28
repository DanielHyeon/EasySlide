using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using Axicultus.Module;
using OfficeLib;
using Xunit;

namespace Axicultus.Tests;

/// <summary>a138: the slide count and the verse markers of a deck, read from the .pptx without PowerPoint.</summary>
public sealed class SlideNotesFileTests : IDisposable
{
    private const string Names = "xmlns:p=\"http://schemas.openxmlformats.org/presentationml/2006/main\" xmlns:a=\"http://schemas.openxmlformats.org/drawingml/2006/main\" xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\"";
    private const string Picture = "<p:sp><p:nvSpPr><p:cNvPr id=\"2\" name=\"\"/><p:nvPr><p:ph type=\"sldImg\"/></p:nvPr></p:nvSpPr></p:sp>";
    private const string Number = "<p:sp><p:nvSpPr><p:nvPr><p:ph type=\"sldNum\" idx=\"5\"/></p:nvPr></p:nvSpPr><p:txBody><a:p><a:fld type=\"slidenum\"><a:t>7</a:t></a:fld></a:p></p:txBody></p:sp>";

    private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory();
    private string Name(string file) => Path.Combine(_directory.FullName, file);
    public void Dispose() => _directory.Delete(recursive: true);

    private static string Body(string paragraphs) => $"<p:sp><p:nvSpPr><p:nvPr><p:ph type=\"body\" idx=\"1\"/></p:nvPr></p:nvSpPr><p:txBody><a:bodyPr/>{paragraphs}</p:txBody></p:sp>";
    private static string Note(string text) => Picture + Body($"<a:p><a:r><a:t>{text}</a:t></a:r><a:endParaRPr/></a:p>") + Number;

    // Each slide's notes page (null: none). The slides' parts are named against their order in the deck.
    private string Deck(params string[] notes)
    {
        string path = Name("deck.pptx");
        using var zip = new ZipArchive(File.Create(path), ZipArchiveMode.Create);
        void Part(string name, string content) { using var writer = new StreamWriter(zip.CreateEntry(name).Open()); writer.Write(content); }
        string Relations(IEnumerable<string> links) => $"<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">{string.Concat(links)}</Relationships>";
        string Link(string id, string type, string target, string more = "") => $"<Relationship Id=\"{id}\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/{type}\" Target=\"{target}\"{more}/>";
        int File_(int slide) => notes.Length - slide;
        Part("_rels/.rels", Relations([Link("rId1", "officeDocument", "ppt/presentation.xml")]));
        Part("ppt/presentation.xml", $"<p:presentation {Names}><p:sldMasterIdLst><p:sldMasterId id=\"1\" r:id=\"rId900\"/></p:sldMasterIdLst><p:sldIdLst>{string.Concat(notes.Select((_, i) => $"<p:sldId id=\"{256 + i}\" r:id=\"rId{i + 1}\"/>"))}</p:sldIdLst><p:sldSz cx=\"12192000\" cy=\"6858000\"/></p:presentation>");
        Part("ppt/_rels/presentation.xml.rels", Relations(notes.Select((_, i) => Link($"rId{i + 1}", "slide", $"slides/slide{File_(i)}.xml"))));
        for (int i = 0; i < notes.Length; i++)
        {
            Part($"ppt/slides/slide{File_(i)}.xml", $"<p:sld {Names}{(i == 1 ? " show=\"0\"" : "")}/>"); // (the second slide is hidden)
            var links = new List<string> { Link("rId1", "hyperlink", "https://example.org/notesSlide", " TargetMode=\"External\"") };
            // (one of them from the package's root)
            if (notes[i] != null) links.Add(Link("rId2", "notesSlide", i == 0 ? "/ppt/notesSlides/note0.xml" : $"../notesSlides/note{i}.xml"));
            Part($"ppt/slides/_rels/slide{File_(i)}.xml.rels", Relations(links));
            if (notes[i] != null) Part($"ppt/notesSlides/note{i}.xml", $"<p:notes {Names}><p:cSld><p:spTree>{notes[i]}</p:spTree></p:cSld></p:notes>");
        }
        return path;
    }

    // The notes in the ways a deck has them, and the text PowerPoint gives for each (compared with PowerPoint itself: a138 round 1).
    private static readonly (string Notes, string Text)[] Cases =
    [
        (Note("1"), "1"),
        (Note("c"), "c"),
        (null, null),
        (Picture + Number, null), // no body
        (Body("<a:p><a:r><a:t>3</a:t></a:r></a:p>") + Number, null), // the body is not the second placeholder
        (Note("C"), "C"), // the chorus again: the first one counts
        (Picture + Body("<a:p><a:r><a:t>2</a:t></a:r></a:p><a:p/>"), "2\r"),
        (Picture + Body("<a:p><a:r><a:t>2</a:t></a:r><a:br/></a:p>"), "2\v"),
        (Picture + Body("<a:p/>"), ""),
        (Picture + Body("<a:p><a:r><a:t>1</a:t></a:r><a:r><a:t>2</a:t></a:r></a:p>"), "12"),
        (Picture + Body("<a:p><a:r><a:rPr/><a:t>9</a:t></a:r></a:p>"), "9"),
        (Note("b"), "b"),
        (Note(" "), " "),
    ];

    private static (int[] Verses, int[] Markers) Parse(Func<int, string> noteOf, int count)
    {
        var song = new SongSettingsBase();
        PowerPoint.ResetVerses(9, 1000, ref song.SongVerses, ref song.Slide);
        Assert.True(new PowerPoint().ParseVerses(noteOf, count, ref song.SongVerses, ref song.Slide));
        return (song.SongVerses, [.. Enumerable.Range(1, count).Select(slide => song.Slide[slide, 0])]);
    }

    [Fact]
    public void TheNotesOfTheFileGiveTheMarkersThatPowerPointsTextsGive()
    {
        var deck = SlideNotesFile.Read(Deck([.. Cases.Select(c => c.Notes)]));

        Assert.NotNull(deck);
        Assert.Equal(Cases.Select(c => c.Text), deck.Notes);
        Assert.Equal(16.0 / 9, deck.Width / deck.Height, 6);
        var file = Parse(slide => deck.Notes[slide - 1], Cases.Length);
        var powerPoint = Parse(slide => Cases[slide - 1].Text, Cases.Length);
        Assert.Equal(powerPoint.Verses, file.Verses);
        Assert.Equal(powerPoint.Markers, file.Markers);
        Assert.Equal([1, 0, -1, -1, -1, -1, -1, -1, -1, -1, 9, 100, -1], file.Markers);
        Assert.Equal((2, 1, 11), (file.Verses[0], file.Verses[1], file.Verses[9]));
    }

    [Fact]
    public void AFileThatIsNoReadableDeckIsLeftToPowerPoint()
    {
        File.WriteAllText(Name("text.pptx"), "no zip");
        File.WriteAllBytes(Name("old.ppt"), [0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1, .. new byte[600]]);
        string cut = Name("cut.pptx");
        File.WriteAllBytes(cut, File.ReadAllBytes(Deck(Note("1")))[..^40]);
        using (var zip = new ZipArchive(File.Create(Name("other.zip")), ZipArchiveMode.Create)) zip.CreateEntry("a.txt");

        foreach (string file in new[] { "text.pptx", "old.ppt", "cut.pptx", "other.zip", "missing.pptx" }) Assert.Null(SlideNotesFile.Read(Name(file)));
        Assert.Null(SlideNotesFile.Read(Deck()));
    }

    [Fact]
    public void TheWorkGivesTheCountAndTheMarkersBeforePowerPointIsAskedAndDropsAnotherVersionsPictures()
    {
        string deck = Deck(Note("1"), Note("c"), null), prefix = Name("~PREPPPreview$deck$0a$");
        for (int slide = 1; slide <= 3; slide++) File.WriteAllText(SlideImageManifest.ImagePath(prefix, slide), "of the version before");
        SlideImageManifest.Commit(prefix, SlideImageManifest.ReadSource(deck), 3);
        File.SetLastWriteTimeUtc(deck, DateTime.UtcNow.AddMinutes(-5));
        var wrapper = new PowerPoint(); // (not attached)

        var work = wrapper.BeginSlideImages(deck, prefix);

        Assert.Equal((3, 0), (work.Count, work.Made));
        Assert.Empty(_directory.GetFiles("~PRE*"));
        var song = new SongSettingsBase();
        Assert.True(wrapper.LoadVerses(deck, 9, 1000, ref song.SongVerses, ref song.Slide, [], allowOpen: false));
        Assert.Equal([1, 0, -1], Enumerable.Range(1, 3).Select(slide => song.Slide[slide, 0]));
        Assert.Equal((2, 1), (song.SongVerses[0], song.SongVerses[1]));

        Assert.True(work.IsCurrent);
        File.SetLastWriteTimeUtc(deck, DateTime.UtcNow);
        Assert.False(work.IsCurrent); // (saved again: this work's pictures are not recorded)
    }
}
