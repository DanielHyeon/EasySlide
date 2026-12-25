using System.Text.Json;
using DocumentFormat.OpenXml.Packaging;
using ModelContextProtocol;
using Xunit;
using A = DocumentFormat.OpenXml.Drawing;
using P = DocumentFormat.OpenXml.Presentation;

namespace Axicultus.Mcp.Tests;

public class PptxEditTests
{
    // Formats hold lists, which records compare by reference: compared as JSON.
    private static string J(object? value) => JsonSerializer.Serialize(value);

    private static JsonElement[] Paragraphs(params object[] paragraphs) => paragraphs.Select(p => JsonSerializer.SerializeToElement(p)).ToArray();

    private static PptxOperation SetText(int slide, uint shape, params object[] paragraphs) => new("set_text", slide, shape, Paragraphs(paragraphs));

    private static (WriteRoot Root, string Deck) Deck(IShrinkRefit? refit = null)
    {
        var root = new WriteRoot(refit);
        string deck = TestDecks.Sermon(root.Folder);
        root.Recipe(deck);
        return (root, deck);
    }

    private static P.Shape Shape(PresentationDocument document, int slide, uint id)
    {
        var part = (SlidePart)document.PresentationPart!.GetPartById(document.PresentationPart.Presentation!.SlideIdList!.Elements<P.SlideId>().ElementAt(slide - 1).RelationshipId!.Value!);
        return part.Slide!.Descendants<P.Shape>().Single(s => s.NonVisualShapeProperties!.NonVisualDrawingProperties!.Id!.Value == id);
    }

    // The new text takes the paragraph and run properties of the paragraph at its place, copied as written (colour as a
    // theme colour with its modifier, outline, shadow, fonts); extra paragraphs take the last one's. The box does not shrink.
    [Fact]
    public void NewTextTakesTheParagraphAndRunPropertiesAsWritten()
    {
        var (root, deck) = Deck();
        using (root)
        {
            string category, title;
            using (var before = PresentationDocument.Open(deck, false))
            {
                category = Shape(before, 1, 5).OuterXml;
                title = Shape(before, 1, 4).TextBody!.Elements<A.Paragraph>().Single().OuterXml;
            }
            var result = root.Tools.PptxEdit(deck, [SetText(1, 5, "모 임")]);
            Assert.Equal(["모 임"], result.Slides[0].Shapes.Single(s => s.Id == 5).Paragraphs);
            using var document = PresentationDocument.Open(deck, false);
            Assert.Equal(category.Replace("예 배", "모 임"), Shape(document, 1, 5).OuterXml);
            Assert.Equal(title, Shape(document, 1, 4).TextBody!.Elements<A.Paragraph>().Single().OuterXml);
        }
    }

    // Copied raw: the verse box gets three paragraphs; the second and third are in the second's format; the second line
    // break is an a:br in the run's format.
    [Fact]
    public void ExtraParagraphsTakeTheLastParagraphsFormatWhenTheShrinkIsRecomputed()
    {
        var refit = new FakeRefit(null, null);
        var (root, deck) = Deck(refit);
        using (root)
        {
            A.Paragraph[] before;
            using (var original = PresentationDocument.Open(deck, false))
                before = Shape(original, 1, 2).TextBody!.Elements<A.Paragraph>().Select(p => (A.Paragraph)p.CloneNode(true)).ToArray();
            root.Tools.PptxEdit(deck, [SetText(1, 2, "■ 1-2절", "첫째 줄\n둘째 줄", "셋째 문단")]);
            using var document = PresentationDocument.Open(deck, false);
            var after = Shape(document, 1, 2).TextBody!.Elements<A.Paragraph>().ToList();
            Assert.Equal(3, after.Count);
            Assert.Equal(before[0].ParagraphProperties!.OuterXml, after[0].ParagraphProperties!.OuterXml);
            Assert.Equal(before[0].Elements<A.Run>().Single().RunProperties!.OuterXml, after[0].Elements<A.Run>().Single().RunProperties!.OuterXml);
            foreach (var paragraph in after.Skip(1))
            {
                Assert.Equal(before[1].ParagraphProperties!.OuterXml, paragraph.ParagraphProperties!.OuterXml);
                Assert.All(paragraph.Elements<A.Run>(), r => Assert.Equal(before[1].Elements<A.Run>().Single().RunProperties!.OuterXml, r.RunProperties!.OuterXml));
                Assert.Equal(before[1].GetFirstChild<A.EndParagraphRunProperties>()!.OuterXml, paragraph.GetFirstChild<A.EndParagraphRunProperties>()!.OuterXml);
            }
            Assert.Equal(before[1].Elements<A.Run>().Single().RunProperties!.OuterXml, after[1].Elements<A.Break>().Single().RunProperties!.OuterXml);
            Assert.Equal(["첫째 줄", "둘째 줄"], after[1].Elements<A.Run>().Select(r => r.Text!.Text));
        }
    }

    // The recipes rely on both: fewer paragraphs than the shape had drop the rest (a news item shorter than its model
    // slide), and "" empties a shape but keeps it and its paragraph format (the choir card's original title, "비움").
    [Fact]
    public void FewerParagraphsDropTheRestAndAnEmptyTextKeepsOneEmptyParagraphInItsFormat()
    {
        var (root, deck) = Deck(new FakeRefit(null, null));
        using (root)
        {
            string paragraphProperties, endProperties;
            using (var before = PresentationDocument.Open(deck, false))
            {
                Assert.True(Shape(before, 1, 2).TextBody!.Elements<A.Paragraph>().Count() > 1);
                var category = Shape(before, 1, 5).TextBody!.Elements<A.Paragraph>().Single();
                paragraphProperties = category.ParagraphProperties?.OuterXml ?? "";
                endProperties = category.GetFirstChild<A.EndParagraphRunProperties>()?.OuterXml ?? "";
            }
            var result = root.Tools.PptxEdit(deck, [SetText(1, 2, "■ 1절"), SetText(1, 5, "")]);
            Assert.Equal(["■ 1절"], result.Slides[0].Shapes.Single(s => s.Id == 2).Paragraphs);
            Assert.Equal([""], result.Slides[0].Shapes.Single(s => s.Id == 5).Paragraphs);
            using var document = PresentationDocument.Open(deck, false);
            Assert.Single(Shape(document, 1, 2).TextBody!.Elements<A.Paragraph>());
            var emptied = Shape(document, 1, 5).TextBody!.Elements<A.Paragraph>().Single();
            Assert.Empty(emptied.Elements<A.Run>());
            Assert.Equal(paragraphProperties, emptied.ParagraphProperties?.OuterXml ?? "");
            Assert.Equal(endProperties, emptied.GetFirstChild<A.EndParagraphRunProperties>()?.OuterXml ?? "");
        }
    }

    [Fact]
    public void AMixedParagraphIsRefusedAsOneStringAndTakenAsSegments()
    {
        var (root, deck) = Deck(new FakeRefit(null, null));
        using (root)
        {
            string sha = Bytes.Sha(deck);
            var refused = Assert.Throws<McpException>(() => root.Tools.PptxEdit(deck, [SetText(1, 4, "□ 새 제목")]));
            Assert.Contains("differ in format", refused.Message);
            Assert.Contains("sz=\"5600\"", refused.Message);
            Assert.Contains("sz=\"5400\"", refused.Message);
            Assert.Equal(sha, Bytes.Sha(deck));

            root.Tools.PptxEdit(deck, [SetText(1, 4, (object)new object[] { new { text = "□ ", likeRun = 0 }, new { text = "그의 아들에게 입맞추라", likeRun = 1 } })]);
            var runs = PptxReader.Read(deck).Slides[0].Shapes.Single(s => s.Id == 4).Paragraphs.Single().Runs!;
            Assert.Equal([("□ ", 5600), ("그의 아들에게 입맞추라", 5400)], runs.Select(r => (r.Text, r.Format.Size ?? 0)));
            Assert.All(runs, r => Assert.Equal(("다음_SemiBold", "다음_SemiBold", true, "FFFFFF"), (r.Format.Latin, r.Format.EastAsian, r.Format.Bold, r.Format.Color!.Value)));

            Assert.Contains("likeRun 2", Assert.Throws<McpException>(() =>
                root.Tools.PptxEdit(deck, [SetText(1, 4, (object)new object[] { new { text = "x", likeRun = 2 } })])).Message);
        }
    }

    // Operation three of three fails: the file is as it was and no backup or log is made.
    [Fact]
    public void AFailedOperationLeavesTheFileByteForByte()
    {
        var (root, deck) = Deck();
        using (root)
        {
            string sha = Bytes.Sha(deck);
            var refused = Assert.Throws<McpException>(() => root.Tools.PptxEdit(deck,
                [new("duplicate_slide", 1, After: 1), SetText(2, 5, "모 임"), SetText(2, 99, "없는 도형")]));
            Assert.Contains("Operation 3", refused.Message);
            Assert.Equal(sha, Bytes.Sha(deck));
            Assert.False(Directory.Exists(root.Mcp + @"\backup"));
            Assert.False(Directory.Exists(root.Mcp + @"\log"));
            Assert.Throws<McpException>(() => root.Tools.PptxEdit(deck, [new("delete_slide", 9)]));
            Assert.Throws<McpException>(() => root.Tools.PptxEdit(deck, [new("explode")]));
            Assert.Equal(sha, Bytes.Sha(deck));
        }
    }

    // Until PowerPoint can recompute the shrink, text in a shrink-on-overflow box is refused as a whole.
    [Fact]
    public void TextInAShrinkBoxIsRefusedWhilePowerPointCannotRefit()
    {
        var (root, deck) = Deck();
        using (root)
        {
            string sha = Bytes.Sha(deck);
            var refused = Assert.Throws<McpException>(() => root.Tools.PptxEdit(deck, [SetText(1, 5, "모 임"), SetText(1, 2, "■ 1절", "짧은 구절")]));
            Assert.Contains("PowerPoint refit is not available yet", refused.Message);
            Assert.Contains("slide 1 shape 2", refused.Message);
            Assert.Equal(sha, Bytes.Sha(deck));
        }
    }

    // The stale shrink is cleared before PowerPoint is asked, and what it computes is written into the box.
    [Theory]
    [InlineData(null, null)]
    [InlineData(77500, 10000)]
    public void TheStaleShrinkIsClearedBeforeTheRefitAndItsResultIsSaved(int? fontScale, int? lineSpaceReduction)
    {
        var refit = new FakeRefit(fontScale, lineSpaceReduction);
        var (root, deck) = Deck(refit);
        using (root)
        {
            var result = root.Tools.PptxEdit(deck, [new("move_slide", 1, To: 2), SetText(2, 2, "■ 1절", "짧은 구절")]);
            var call = Assert.Single(refit.Calls);
            Assert.Equal([new ShrinkTarget(2, 2, "normAutofit")], call.Shapes);
            using (var given = PresentationDocument.Open(new MemoryStream(call.Deck), false))
            {
                var autofit = Shape(given, 2, 2).TextBody!.BodyProperties!.GetFirstChild<A.NormalAutoFit>()!;
                Assert.Null(autofit.FontScale);
                Assert.Null(autofit.LineSpaceReduction);
            }
            Assert.Equal([new ShrinkFit(2, 2, fontScale, lineSpaceReduction)], result.Refitted!);
            var shape = PptxReader.Read(deck).Slides[1].Shapes.Single(s => s.Id == 2);
            Assert.Equal(("normAutofit", fontScale, lineSpaceReduction), (shape.Autofit, shape.FontScale, shape.LineSpaceReduction));
            // The other verse box (slide 1 now, untouched) keeps PowerPoint's stored shrink.
            Assert.Equal(85000, PptxReader.Read(deck).Slides[0].Shapes.Single(s => s.Id == 2).FontScale);
        }
    }

    // A box that resizes to its text (spAutoFit) is refused while PowerPoint cannot refit; with a refit, the position and
    // size it gives are written into the shape and nothing else of the shape changes.
    [Fact]
    public void ABoxThatResizesToItsTextIsRefusedWithoutRefitAndTakesTheGivenSize()
    {
        var (root, deck) = Deck();
        using (root)
        {
            string sha = Bytes.Sha(deck);
            var refused = Assert.Throws<McpException>(() => root.Tools.PptxEdit(deck, [SetText(1, 4, (object)new object[] { new { text = "새 제목", likeRun = 1 } })]));
            Assert.Contains("PowerPoint refit is not available yet", refused.Message);
            Assert.Contains("slide 1 shape 4 spAutoFit", refused.Message);
            Assert.Equal(sha, Bytes.Sha(deck));

            var refit = new FakeRefit(null, null) { Box = new ShapeBox(400000, 300000, 7000000, 950000) };
            root.Refit = refit;
            string bodyPr;
            using (var before = PresentationDocument.Open(deck, false)) bodyPr = Shape(before, 1, 4).TextBody!.BodyProperties!.OuterXml;
            var result = root.Tools.PptxEdit(deck, [SetText(1, 4, (object)new object[] { new { text = "새 제목", likeRun = 1 } })]);
            Assert.Equal([new ShrinkTarget(1, 4, "spAutoFit")], Assert.Single(refit.Calls).Shapes);
            Assert.Equal(refit.Box, Assert.Single(result.Refitted!).Box);
            using var document = PresentationDocument.Open(deck, false);
            var shape = Shape(document, 1, 4);
            var transform = shape.ShapeProperties!.Transform2D!;
            Assert.Equal((400000L, 300000L, 7000000L, 950000L), (transform.Offset!.X!.Value, transform.Offset.Y!.Value, transform.Extents!.Cx!.Value, transform.Extents.Cy!.Value));
            Assert.Equal(bodyPr, shape.TextBody!.BodyProperties!.OuterXml);
        }
    }

    // A show going on air while PowerPoint refits (it takes seconds): the mark is looked at again just before the backup
    // and the replace, and the deck is left as it was.
    [Fact]
    public void AShowGoingOnAirDuringTheRefitRefusesTheEdit()
    {
        var (root, deck) = Deck();
        using (root)
        {
            IDisposable? mark = null;
            root.Refit = new MarkingRefit(() => mark = root.OnAir());
            try
            {
                string sha = Bytes.Sha(deck);
                var refused = Assert.Throws<McpException>(() => root.Tools.PptxEdit(deck, [SetText(1, 2, "■ 1절", "짧은 구절")]));
                Assert.Contains("on air", refused.Message);
                Assert.Equal(sha, Bytes.Sha(deck));
                Assert.False(Directory.Exists(root.Mcp + @"\backup"));
            }
            finally { mark?.Dispose(); }
        }
    }

    private sealed class MarkingRefit(Action during) : IShrinkRefit
    {
        public IReadOnlyList<ShrinkFit> Refit(string deckCopy, IReadOnlyList<ShrinkTarget> shapes)
        {
            during();
            return new FakeRefit(null, null).Refit(deckCopy, shapes);
        }
    }

    // A refit folder older than a day (left by a server stopped during a refit) is removed at the next refit; a newer one stays.
    [Fact]
    public void OldRefitFoldersAreRemoved()
    {
        string old = Directory.CreateDirectory(Path.Combine(PptxEditor.RefitRoot, "test-old-" + Guid.NewGuid().ToString("N"))).FullName;
        string recent = Directory.CreateDirectory(Path.Combine(PptxEditor.RefitRoot, "test-new-" + Guid.NewGuid().ToString("N"))).FullName;
        try
        {
            File.WriteAllText(Path.Combine(old, "deck.pptx"), "x");
            Directory.SetCreationTimeUtc(old, DateTime.UtcNow.AddDays(-2));
            var (root, deck) = Deck(new FakeRefit(null, null));
            using (root) root.Tools.PptxEdit(deck, [SetText(1, 2, "■ 1절", "짧은 구절")]);
            Assert.False(Directory.Exists(old));
            Assert.True(Directory.Exists(recent));
        }
        finally
        {
            foreach (string folder in new[] { old, recent }) if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
        }
    }

    // A .pptx with an open password is an encrypted compound file: refused before PowerPoint or the editor sees it.
    [Fact]
    public void AnEncryptedDeckIsRefusedBeforePowerPointSeesIt()
    {
        var refit = new FakeRefit(null, null);
        var (root, deck) = Deck(refit);
        using (root)
        {
            File.WriteAllBytes(deck, [0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1, .. new byte[4096]]);
            Assert.Contains("password", Assert.Throws<McpException>(() => root.Tools.PptxEdit(deck, [SetText(1, 2, "■ 1절", "짧은 구절")])).Message);
            Assert.Empty(refit.Calls);
            int asked = 0; // the render asks once before reading the file, and again when it starts its call
            var host = new PowerPointHost(() => false, installed: () => true, slideShowOpen: () => asked++ > 0);
            Assert.Contains("password", Assert.Throws<McpException>(() => new RenderTools(host).PptxRender(deck)).Message);
            Assert.Equal(1, asked);
        }
    }

    // A placeholder that says nothing of its own but whose layout placeholder shrinks on overflow is a shrink box too:
    // refused without refit; with one, the shrink is written on the slide and the layout stays byte for byte.
    [Fact]
    public void APlaceholderInheritingShrinkFromItsLayoutIsRefitted()
    {
        using var root = new WriteRoot();
        string deck = TestDecks.Build(root.Folder.File(@"주일예배\광고.pptx"), [TestDecks.SlideBody], TestDecks.LayoutBody);
        root.Recipe(deck);
        Assert.Equal("normAutofit", PptxReader.Read(deck).Slides[0].Shapes.Single(s => s.Id == 3).Autofit);
        string sha = Bytes.Sha(deck);
        Assert.Contains("slide 1 shape 3 normAutofit", Assert.Throws<McpException>(() => root.Tools.PptxEdit(deck, [SetText(1, 3, "새 광고", "둘째 줄")])).Message);
        Assert.Equal(sha, Bytes.Sha(deck));

        var refit = new FakeRefit(62500, 20000);
        root.Refit = refit;
        var layoutBefore = TestDecks.Entries(deck).Where(e => e.Key.StartsWith("ppt/slideLayouts/", StringComparison.Ordinal)).ToList();
        root.Tools.PptxEdit(deck, [SetText(1, 3, "새 광고", "둘째 줄")]);
        Assert.Equal([new ShrinkTarget(1, 3, "normAutofit")], Assert.Single(refit.Calls).Shapes);
        var shape = PptxReader.Read(deck).Slides[0].Shapes.Single(s => s.Id == 3);
        Assert.Equal(("normAutofit", 62500, 20000, "새 광고|둘째 줄"), (shape.Autofit, shape.FontScale, shape.LineSpaceReduction, string.Join("|", shape.Paragraphs.Select(p => p.Text))));
        var entries = TestDecks.Entries(deck);
        Assert.All(layoutBefore, e => Assert.True(entries[e.Key].AsSpan().SequenceEqual(e.Value), e.Key));
    }

    // A duplicated slide has the same layout, picture, notes, shape fills and text formats as its source; the slide list
    // and relationships stay consistent (validator); theme, master, layouts and the other slides are byte for byte.
    [Fact]
    public void ADuplicatedSlideKeepsItsLayoutPicturesNotesAndFormats()
    {
        var (root, deck) = Deck(new FakeRefit(null, null));
        using (root)
        {
            var problemsBefore = TestDecks.Problems(deck);
            var entriesBefore = TestDecks.Entries(deck);
            var result = root.Tools.PptxEdit(deck, [new("duplicate_slide", 2, After: 3), SetText(4, 2, "■ 3-4절", "새 본문")]);
            Assert.Equal(4, result.SlideCount);
            Assert.Equal(["■ 3-4절", "새 본문"], result.Slides[3].Shapes.Single(s => s.Id == 2).Paragraphs);

            Assert.Subset(problemsBefore, TestDecks.Problems(deck));
            var entriesAfter = TestDecks.Entries(deck);
            foreach (var (name, bytes) in entriesBefore.Where(e => !e.Key.StartsWith("ppt/presentation.xml", StringComparison.Ordinal)
                && !e.Key.StartsWith("ppt/_rels/presentation.xml.rels", StringComparison.Ordinal) && e.Key != "[Content_Types].xml"))
                Assert.True(entriesAfter[name].AsSpan().SequenceEqual(bytes), name);

            using var document = PresentationDocument.Open(deck, false);
            var presentation = document.PresentationPart!;
            var ids = presentation.Presentation!.SlideIdList!.Elements<P.SlideId>().ToList();
            Assert.Equal(ids.Count, ids.Select(i => i.Id!.Value).Distinct().Count());
            var source = (SlidePart)presentation.GetPartById(ids[1].RelationshipId!);
            var copy = (SlidePart)presentation.GetPartById(ids[3].RelationshipId!);
            Assert.NotSame(source, copy);
            Assert.Same(source.SlideLayoutPart, copy.SlideLayoutPart);
            Assert.Same(source.GetPartById("rIdImg"), copy.GetPartById("rIdImg"));
            Assert.NotSame(source.NotesSlidePart, copy.NotesSlidePart);
            Assert.Same(copy, copy.NotesSlidePart!.GetPartsOfType<SlidePart>().Single());
            Assert.Same(source.NotesSlidePart!.NotesMasterPart, copy.NotesSlidePart.NotesMasterPart);
            Assert.Equal(Shape(document, 2, 2).ShapeProperties!.OuterXml, Shape(document, 4, 2).ShapeProperties!.OuterXml);
            Assert.Equal(source.Slide!.Descendants<P.Picture>().Single().OuterXml, copy.Slide!.Descendants<P.Picture>().Single().OuterXml);

            var read = PptxReader.Read(deck).Slides;
            var template = read[1].Shapes.Single(s => s.Id == 2).Paragraphs;
            var made = read[3].Shapes.Single(s => s.Id == 2).Paragraphs;
            Assert.Equal(template.Select(p => J(p.Format)), made.Select(p => J(p.Format)));
        }
    }

    [Fact]
    public void DeleteAndMoveKeepTheDeckConsistent()
    {
        var (root, deck) = Deck();
        using (root)
        {
            var problemsBefore = TestDecks.Problems(deck);
            root.Tools.PptxEdit(deck, [new("move_slide", 3, To: 1), new("delete_slide", 2)]);
            var slides = PptxReader.Read(deck).Slides;
            Assert.Equal(["맺음", "항상 기뻐하라"], slides.Select(s => s.Shapes.First(x => x.Id == 2).Paragraphs.Last().Text));
            Assert.Subset(problemsBefore, TestDecks.Problems(deck));
            var entries = TestDecks.Entries(deck);
            Assert.Single(entries.Keys, k => k.StartsWith("ppt/notesSlides/notesSlide", StringComparison.Ordinal) && k.EndsWith(".xml", StringComparison.Ordinal));
            Assert.Single(entries.Keys, k => k.StartsWith("ppt/media/", StringComparison.Ordinal));
            Assert.Contains("only slide", Assert.Throws<McpException>(() =>
                root.Tools.PptxEdit(deck, [new("delete_slide", 1), new("delete_slide", 1)])).Message);
        }
    }

    // Deleting the slide with the picture leaves neither its notes nor its picture behind.
    [Fact]
    public void ADeletedSlideLeavesNoPartsBehind()
    {
        var (root, deck) = Deck();
        using (root)
        {
            var problemsBefore = TestDecks.Problems(deck);
            root.Tools.PptxEdit(deck, [new("delete_slide", 2)]);
            var names = TestDecks.Entries(deck).Keys;
            Assert.DoesNotContain(names, k => k.StartsWith("ppt/media/", StringComparison.Ordinal));
            Assert.Single(names, k => k.StartsWith("ppt/notesSlides/notesSlide", StringComparison.Ordinal) && k.EndsWith(".xml", StringComparison.Ordinal));
            Assert.Subset(problemsBefore, TestDecks.Problems(deck));
            Assert.Equal(2, PptxReader.Read(deck).Slides.Count);
        }
    }

    [Fact]
    public void LibraryFilesOldPptAndDecksOutsideTheRecipeAreRefused()
    {
        using var root = new WriteRoot();
        string hymn = TestDecks.Sermon(root.Folder, @"lib\새찬송가-wide\201~300\268장_죄에서 자유를 얻게 함은.pptx");
        string other = TestDecks.Sermon(root.Folder, @"주일예배\찬양대-2부.pptx");
        string old = root.Folder.File(@"주일예배\설교.ppt", "x");
        root.Recipe(hymn, old);
        string sha = Bytes.Sha(hymn);
        Assert.Contains("library", Assert.Throws<McpException>(() => root.Tools.PptxEdit(hymn, [SetText(1, 5, "x")])).Message);
        Assert.Contains("editableFiles", Assert.Throws<McpException>(() => root.Tools.PptxEdit(other, [SetText(1, 5, "x")])).Message);
        Assert.Contains(".ppt", Assert.Throws<McpException>(() => root.Tools.PptxEdit(old, [SetText(1, 5, "x")])).Message);
        Assert.Equal(sha, Bytes.Sha(hymn));
    }

    // PowerPoint keeps an open deck locked for writing: the edit is refused and the deck is not touched or closed.
    [Fact]
    public void ADeckOpenInPowerPointIsRefused()
    {
        var (root, deck) = Deck();
        using (root)
        {
            string sha = Bytes.Sha(deck);
            using (new FileStream(deck, FileMode.Open, FileAccess.Read, FileShare.Read))
                Assert.Contains("open in another program", Assert.Throws<McpException>(() => root.Tools.PptxEdit(deck, [SetText(1, 5, "x")])).Message);
            Assert.Equal(sha, Bytes.Sha(deck));
        }
    }

    // A duplicate is the slide as it is at that point of the call: with a set_text before it in the same call, and when
    // the slide duplicated is itself a copy that was edited.
    [Fact]
    public void ADuplicateIsTheSlideAsItIsAtThatPointOfTheCall()
    {
        var (root, deck) = Deck(new FakeRefit(null, null));
        using (root)
        {
            var result = root.Tools.PptxEdit(deck, [SetText(1, 5, "모 임"), new("duplicate_slide", 1, After: 1)]);
            Assert.Equal(["모 임"], result.Slides[1].Shapes.Single(s => s.Id == 5).Paragraphs);

            result = root.Tools.PptxEdit(deck, [new("duplicate_slide", 1, After: 1), SetText(2, 5, "기 도"), new("duplicate_slide", 2, After: 2)]);
            Assert.Equal(["모 임", "기 도", "기 도"], result.Slides.Take(3).Select(s => s.Shapes.Single(x => x.Id == 5).Paragraphs.Single()));
            var read = PptxReader.Read(deck).Slides;
            Assert.Equal(["모 임", "기 도", "기 도"], read.Take(3).Select(s => s.Shapes.Single(x => x.Id == 5).Paragraphs.Single().Text));
        }
    }

    [Fact]
    public void NothingIsEditedOnAir()
    {
        var (root, deck) = Deck();
        using (root)
        {
            string sha = Bytes.Sha(deck);
            using (root.OnAir())
                Assert.Contains("on air", Assert.Throws<McpException>(() => root.Tools.PptxEdit(deck, [SetText(1, 5, "x")])).Message);
            Assert.Equal(sha, Bytes.Sha(deck));
            Assert.False(Directory.Exists(root.Mcp + @"\backup"));
        }
    }

    // The checks on the edited copy, each handed a copy that fails it (no operation makes one): each refuses with its reason.
    [Theory]
    [InlineData("themeChanged", "theme1.xml changed")]
    [InlineData("layoutGone", "slideLayout1.xml is gone")]
    [InlineData("untouchedSlideChanged", "ppt/slides/slide2.xml changed")]
    [InlineData("newTypeface", "typefaces that were not in the file: 새 글꼴")]
    [InlineData("slideCount", "slides read back")]
    [InlineData("textNotReadBack", "slide 1 shape 5 does not read back as written")]
    public void EachCheckOfTheEditedCopyRefusesABadCopy(string kind, string reason)
    {
        using var folder = new TempFolder();
        string deck = TestDecks.Sermon(folder);
        byte[] original = File.ReadAllBytes(deck);
        var untouched = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "ppt/slides/slide2.xml" };
        List<(int Slide, uint Shape, List<string> Texts)> expected = [(1, 5, ["예 배"])];
        int slides = 3;
        byte[] edited = kind switch
        {
            "themeChanged" => TestPackages.Change(original, zip =>
            {
                string theme = zip.Entries.Select(e => e.FullName).First(n => n.EndsWith("/theme1.xml", StringComparison.Ordinal));
                TestPackages.Put(zip, theme, TestPackages.Read(zip, theme) + "<!-- -->");
            }),
            "layoutGone" => TestPackages.Change(original, zip => zip.GetEntry("ppt/slideLayouts/slideLayout1.xml")!.Delete()),
            "untouchedSlideChanged" => TestPackages.Change(original, zip => TestPackages.Put(zip, "ppt/slides/slide2.xml", TestPackages.Read(zip, "ppt/slides/slide2.xml") + "<!-- -->")),
            "newTypeface" => TestPackages.Change(original, zip => TestPackages.Put(zip, "ppt/extra.xml", "<x typeface=\"새 글꼴\"/>")),
            _ => original
        };
        if (kind == "slideCount") slides = 4;
        if (kind == "textNotReadBack") expected = [(1, 5, ["다른 글"])];

        string copy = folder.File("edited.pptx");
        File.WriteAllBytes(copy, edited);
        var ex = Assert.Throws<McpException>(() => PptxEditor.Check(deck, deck, copy, untouched, expected, slides));
        Assert.Contains("failed a check", ex.Message);
        Assert.Contains(reason, ex.Message);
        Assert.Equal(3, PptxEditor.Check(deck, deck, deck, untouched, [(1, 5, ["예 배"])], 3).Slides.Count); // the good copy passes
    }

    private static readonly string RealSermon = Path.Combine(Real.SundayDecks, "설교-주일오전.pptx");

    /// <summary>A test on a copy of the real sermon deck: skipped, not passed, when the deck (or the paragraph the test
    /// needs) is not on this PC.</summary>
    public sealed class RealSermonFactAttribute : FactAttribute
    {
        public RealSermonFactAttribute(bool needsMixedTitle = false)
        {
            if (!File.Exists(RealSermon)) Skip = "The real sermon deck is not on this PC: " + RealSermon;
            else if (needsMixedTitle)
            {
                try { if (MixedTitle(RealSermon) is null) Skip = "This week's real sermon deck has no paragraph of two runs that differ in size."; }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Skip = "The real sermon deck cannot be read now: " + ex.Message; }
            }
        }
    }

    // The first one-paragraph shape whose two runs differ in size (the title line of the real deck).
    private static (int Slide, PptxShape Shape)? MixedTitle(string deck)
    {
        var found = PptxReader.Read(deck).Slides.SelectMany(s => s.Shapes.Select(x => (Slide: s.Number, Shape: x)))
            .FirstOrDefault(x => x.Shape.Paragraphs.Count == 1 && x.Shape.Paragraphs[0].Runs is { Count: 2 } runs && runs[0].Format.Size != runs[1].Format.Size);
        return found.Shape is null ? null : found;
    }

    /// <summary>A copy of the real sermon deck in the isolated folder, with a recipe listing it.</summary>
    private static (WriteRoot Root, string Deck) RealCopy(IShrinkRefit refit)
    {
        var root = new WriteRoot(refit);
        string deck = root.Folder.File(@"주일예배\설교-주일오전.pptx");
        File.Copy(RealSermon, deck);
        root.Recipe(deck);
        return (root, deck);
    }

    // The real sermon deck (a copy): a verse slide duplicated and its text replaced. Checked as invariants, not this
    // week's wording: formats equal the template's, typefaces a subset, theme/master/layouts and every other slide byte
    // for byte, no new validator complaint.
    [RealSermonFact]
    [Trait("Category", "RealChurchFiles")]
    public void TheRealSermonDeckTakesANewVerseSlide()
    {
        var (root, deck) = RealCopy(new FakeRefit(null, null));
        using (root)
        {
            var slides = PptxReader.Read(deck).Slides;
            var verse = slides.First(s => s.Shapes.Any(x => x.Paragraphs.Count >= 2 && x.Paragraphs[0].Text.StartsWith('■')));
            var box = verse.Shapes.First(x => x.Paragraphs.Count >= 2 && x.Paragraphs[0].Text.StartsWith('■'));
            var problemsBefore = TestDecks.Problems(deck);
            var entriesBefore = TestDecks.Entries(deck);
            var facesBefore = PptxEditor.Typefaces(entriesBefore.Where(e => e.Key.EndsWith(".xml")).ToDictionary());

            var result = root.Tools.PptxEdit(deck, [new("duplicate_slide", verse.Number, After: verse.Number),
                SetText(verse.Number + 1, box.Id, "■ 1-3절", "시험 본문 첫 문단", "시험 본문 둘째 문단")]);
            Assert.Equal(slides.Count + 1, result.SlideCount);

            var after = PptxReader.Read(deck).Slides;
            var made = after[verse.Number].Shapes.Single(s => s.Id == box.Id).Paragraphs;
            Assert.Equal(["■ 1-3절", "시험 본문 첫 문단", "시험 본문 둘째 문단"], made.Select(p => p.Text));
            Assert.Equal(J(box.Paragraphs[0].Format), J(made[0].Format));
            Assert.Equal(J(box.Paragraphs[^1].Format), J(made[1].Format));
            Assert.Equal(J(box.Paragraphs[^1].Format), J(made[2].Format));
            for (int i = 0; i < slides.Count; i++) // every original slide in its place, its text unchanged
                Assert.Equal(slides[i].Shapes.Select(s => string.Join("|", s.Paragraphs.Select(p => p.Text))),
                    after[i < verse.Number ? i : i + 1].Shapes.Select(s => string.Join("|", s.Paragraphs.Select(p => p.Text))));

            var entriesAfter = TestDecks.Entries(deck);
            Assert.Subset(facesBefore, PptxEditor.Typefaces(entriesAfter.Where(e => e.Key.EndsWith(".xml")).ToDictionary()));
            foreach (var (name, bytes) in entriesBefore.Where(e => e.Key.StartsWith("ppt/theme/") || e.Key.StartsWith("ppt/slideMasters/")
                || e.Key.StartsWith("ppt/slideLayouts/") || e.Key.StartsWith("ppt/slides/") || e.Key.StartsWith("ppt/notesSlides/") || e.Key.StartsWith("ppt/media/")))
                Assert.True(entriesAfter[name].AsSpan().SequenceEqual(bytes), name);
            Assert.Subset(problemsBefore, TestDecks.Problems(deck));
        }
    }

    // The title-line slide of the real deck (a paragraph whose runs differ in size): one string is refused, segments keep
    // each run's size. Skipped when this week's deck has no such paragraph.
    [RealSermonFact(needsMixedTitle: true)]
    [Trait("Category", "RealChurchFiles")]
    public void TheRealTitleLineIsRefusedAsOneStringAndTakenAsSegments()
    {
        var (root, deck) = RealCopy(new FakeRefit(null, null));
        using (root)
        {
            var found = MixedTitle(deck) ?? throw new InvalidOperationException("The copy has no mixed title line, though the real deck had one.");
            var runs = found.Shape.Paragraphs[0].Runs!;
            string sha = Bytes.Sha(deck);
            Assert.Contains("differ in format", Assert.Throws<McpException>(() => root.Tools.PptxEdit(deck, [SetText(found.Slide, found.Shape.Id, "□ 시험 제목")])).Message);
            Assert.Equal(sha, Bytes.Sha(deck));
            root.Tools.PptxEdit(deck, [SetText(found.Slide, found.Shape.Id, (object)new object[] { new { text = runs[0].Text, likeRun = 0 }, new { text = "시험 제목", likeRun = 1 } })]);
            var after = PptxReader.Read(deck).Slides[found.Slide - 1].Shapes.Single(s => s.Id == found.Shape.Id).Paragraphs[0].Runs!;
            Assert.Equal([J(runs[0].Format), J(runs[1].Format)], after.Select(r => J(r.Format)));
        }
    }
}
