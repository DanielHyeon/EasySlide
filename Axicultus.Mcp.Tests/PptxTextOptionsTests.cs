using System.Text.Json;
using DocumentFormat.OpenXml.Packaging;
using ModelContextProtocol;
using Xunit;
using A = DocumentFormat.OpenXml.Drawing;
using P = DocumentFormat.OpenXml.Presentation;

namespace Axicultus.Mcp.Tests;

// The set_text options bodyUnderFirst and keepWords (a089, the news slides lined up like the hand-made ones, words kept
// whole on news, point and verse slides).
public class PptxTextOptionsTests
{
    private static string J(object? value) => JsonSerializer.Serialize(value);

    private static JsonElement[] Paragraphs(params object[] paragraphs) => [.. paragraphs.Select(p => JsonSerializer.SerializeToElement(p))];

    internal static PptxOperation SetText(int slide, uint shape, bool? bodyUnderFirst, bool? keepWords, params object[] paragraphs) =>
        new("set_text", slide, shape, Paragraphs(paragraphs), BodyUnderFirst: bodyUnderFirst, KeepWords: keepWords);

    internal const string Title = "교회 소식 제목";
    internal const string When = "일시: 12/18(금) 오전 10:30";
    // Longer than one line of the news box at 44 pt; the long word 교회사무실에 is where the first line ends (measured: with
    // latinLnBrk="1" PowerPoint breaks inside it).
    internal const string Long = "※ 새해 사역 신청서는 다음 주일까지 교회사무실에 꼭 제출하여 주시기를 바랍니다.";

    private static (WriteRoot Root, string Deck) News(IShrinkRefit? refit = null)
    {
        var root = new WriteRoot(refit ?? new FakeRefit(null, null));
        string deck = TestDecks.Build(root.Folder.File(@"주일예배\설교-주일오전.pptx"), [TestDecks.News]);
        root.Recipe(deck);
        return (root, deck);
    }

    private static (WriteRoot Root, string Deck) Sermon()
    {
        var root = new WriteRoot(new FakeRefit(null, null));
        string deck = TestDecks.Sermon(root.Folder);
        root.Recipe(deck);
        return (root, deck);
    }

    internal static List<A.Paragraph> ParagraphsOf(string deck, int slide, uint id)
    {
        using var document = PresentationDocument.Open(deck, false);
        var presentation = document.PresentationPart!;
        var part = (SlidePart)presentation.GetPartById(presentation.Presentation!.SlideIdList!.Elements<P.SlideId>().ElementAt(slide - 1).RelationshipId!.Value!);
        var shape = part.Slide!.Descendants<P.Shape>().Single(s => s.NonVisualShapeProperties!.NonVisualDrawingProperties!.Id!.Value == id);
        return [.. shape.TextBody!.Elements<A.Paragraph>().Select(p => (A.Paragraph)p.CloneNode(true))];
    }

    // The template's pPr with only the named attributes set.
    private static string Expected(A.Paragraph template, int? marL, bool keepWords)
    {
        var pPr = (A.ParagraphProperties?)template.ParagraphProperties?.CloneNode(true) ?? new A.ParagraphProperties();
        if (marL is int m) { pPr.LeftMargin = m; pPr.Indent = 0; }
        if (keepWords) pPr.LatinLineBreak = false;
        return pPr.OuterXml;
    }

    private static void RunsAsTemplate(A.Paragraph template, A.Paragraph paragraph)
    {
        string rPr = template.Elements<A.Run>().First().RunProperties!.OuterXml;
        Assert.All(paragraph.Elements<A.Run>(), r => Assert.Equal(rPr, r.RunProperties!.OuterXml));
        Assert.Equal(template.GetFirstChild<A.EndParagraphRunProperties>()?.OuterXml, paragraph.GetFirstChild<A.EndParagraphRunProperties>()?.OuterXml);
    }

    // The spec scenario: title plus two body paragraphs, one longer than a line, with both options. The body is stored at
    // the title's marL with indent 0 and latinLnBrk 0; the title keeps its template (bullet, marL, hanging indent) and only
    // takes latinLnBrk 0; fonts, sizes, colours and line spacing are the template's; the text reads back.
    [Fact]
    public void NewsBodyStartsUnderTheTitleAndKeepsWordsWhole()
    {
        var (root, deck) = News();
        using (root)
        {
            var before = ParagraphsOf(deck, 1, 3);
            var problems = TestDecks.Problems(deck);
            var result = root.Tools.PptxEdit(deck, [SetText(1, 3, true, true, Title, When, Long)]);

            Assert.Equal([Title, When, Long], result.Slides[0].Shapes.Single(s => s.Id == 3).Paragraphs);
            Assert.Equal(J(new[] { new TextOptions(1, 3, ["bodyUnderFirst: paragraphs 2-3 marL 685800, indent 0", "keepWords: paragraphs 1-3 latinLnBrk 0"]) }), J(result.Options));

            var after = ParagraphsOf(deck, 1, 3);
            Assert.Equal(3, after.Count);
            Assert.Equal(Expected(before[0], null, true), after[0].ParagraphProperties!.OuterXml);
            Assert.Equal(("685800", "-685800", "ü"), (after[0].ParagraphProperties!.LeftMargin!.Value.ToString(), after[0].ParagraphProperties!.Indent!.Value.ToString(),
                after[0].ParagraphProperties!.GetFirstChild<A.CharacterBullet>()!.Char!.Value));
            RunsAsTemplate(before[0], after[0]);
            foreach (var body in after.Skip(1))
            {
                var pPr = body.ParagraphProperties!;
                Assert.Equal((685800, 0, false), (pPr.LeftMargin!.Value, pPr.Indent!.Value, pPr.LatinLineBreak!.Value));
                Assert.Equal(Expected(before[1], 685800, true), pPr.OuterXml);
                Assert.Null(pPr.GetFirstChild<A.CharacterBullet>());
                RunsAsTemplate(before[1], body);
            }
            Assert.Contains("marL=\"685800\" indent=\"0\"", after[2].ParagraphProperties!.OuterXml);
            Assert.Contains("latinLnBrk=\"0\"", after[2].ParagraphProperties!.OuterXml);
            Assert.Subset(problems, TestDecks.Problems(deck));
        }
    }

    // Without the options (left out, or false) the paragraphs are built exactly as before: each pPr is its template's,
    // and the answer has no Options.
    [Theory]
    [InlineData(null)]
    [InlineData(false)]
    public void WithoutTheOptionsThePropertiesAreTheTemplates(bool? given)
    {
        var (root, deck) = News();
        using (root)
        {
            var before = ParagraphsOf(deck, 1, 3);
            var result = root.Tools.PptxEdit(deck, [SetText(1, 3, given, given, Title, When, Long)]);
            Assert.Null(result.Options);
            var after = ParagraphsOf(deck, 1, 3);
            Assert.Equal(before[0].ParagraphProperties!.OuterXml, after[0].ParagraphProperties!.OuterXml);
            Assert.All(after.Skip(1), p => Assert.Equal(before[1].ParagraphProperties!.OuterXml, p.ParagraphProperties!.OuterXml));
        }
    }

    // A first paragraph without a marL of its own (an inherited one is not guessed) refuses bodyUnderFirst; nothing is saved.
    [Fact]
    public void BodyUnderFirstIsRefusedWhenTheFirstParagraphHasNoMarL()
    {
        var (root, deck) = Sermon();
        using (root)
        {
            string sha = Bytes.Sha(deck);
            var refused = Assert.Throws<McpException>(() => root.Tools.PptxEdit(deck, [SetText(1, 2, true, null, "■ 1절", "본문")]));
            Assert.Contains("bodyUnderFirst needs a marL written on the first paragraph", refused.Message);
            Assert.Contains("Slide 1, shape 2", refused.Message);
            Assert.Equal(sha, Bytes.Sha(deck));
        }
    }

    // A verse box (reference and body, two formats): keepWords writes latinLnBrk 0 on both paragraphs and nothing else.
    [Fact]
    public void KeepWordsOnAVerseBoxWritesLatinLnBrkZeroOnBothParagraphsAndNothingElse()
    {
        var (root, deck) = Sermon();
        using (root)
        {
            var before = ParagraphsOf(deck, 1, 2);
            var result = root.Tools.PptxEdit(deck, [SetText(1, 2, null, true, "■ 16-18절", "항상 기뻐하라 쉬지 말고 기도하라 범사에 감사하라")]);
            Assert.Equal(J(new[] { new TextOptions(1, 2, ["keepWords: paragraphs 1-2 latinLnBrk 0"]) }), J(result.Options));
            var after = ParagraphsOf(deck, 1, 2);
            Assert.Equal(2, after.Count);
            for (int i = 0; i < 2; i++)
            {
                Assert.False(after[i].ParagraphProperties!.LatinLineBreak!.Value);
                Assert.Equal(Expected(before[i], null, true), after[i].ParagraphProperties!.OuterXml);
                RunsAsTemplate(before[i], after[i]);
            }
        }
    }

    // A title line given as segments, in a paragraph without pPr: keepWords gives it a pPr as its first child holding only
    // latinLnBrk 0; the runs keep their own formats; the deck still validates.
    [Fact]
    public void KeepWordsWorksWithSegmentsAndGivesAParagraphWithoutPPrOne()
    {
        var (root, deck) = Sermon();
        using (root)
        {
            var problems = TestDecks.Problems(deck);
            Assert.Null(ParagraphsOf(deck, 1, 4).Single().ParagraphProperties);
            var result = root.Tools.PptxEdit(deck, [SetText(1, 4, null, true, (object)new object[] { new { text = "□ ", likeRun = 0 }, new { text = "그의 아들에게 입맞추라", likeRun = 1 } })]);
            Assert.Equal(J(new[] { new TextOptions(1, 4, ["keepWords: paragraph 1 latinLnBrk 0"]) }), J(result.Options));
            var paragraph = ParagraphsOf(deck, 1, 4).Single();
            Assert.IsType<A.ParagraphProperties>(paragraph.FirstChild);
            Assert.Equal("<a:pPr latinLnBrk=\"0\" xmlns:a=\"http://schemas.openxmlformats.org/drawingml/2006/main\" />", paragraph.ParagraphProperties!.OuterXml);
            var runs = PptxReader.Read(deck).Slides[0].Shapes.Single(s => s.Id == 4).Paragraphs.Single().Runs!;
            Assert.Equal([("□ ", 5600), ("그의 아들에게 입맞추라", 5400)], runs.Select(r => (r.Text, r.Format.Size ?? 0)));
            Assert.Subset(problems, TestDecks.Problems(deck));
        }
    }

    private static string BodyPr(string deck, int slide, uint id)
    {
        using var document = PresentationDocument.Open(deck, false);
        var presentation = document.PresentationPart!;
        var part = (SlidePart)presentation.GetPartById(presentation.Presentation!.SlideIdList!.Elements<P.SlideId>().ElementAt(slide - 1).RelationshipId!.Value!);
        return part.Slide!.Descendants<P.Shape>().Single(s => s.NonVisualShapeProperties!.NonVisualDrawingProperties!.Id!.Value == id).TextBody!.BodyProperties!.OuterXml;
    }

    private const string ANs = " xmlns:a=\"http://schemas.openxmlformats.org/drawingml/2006/main\"";

    // The closing slide (a089, operator 2026-12-16: "주보에 있는 문장만 옮겨줘"): a box without autofit (none written, or its
    // own noAutofit) gets "shrink text on overflow" and is refitted by PowerPoint like any such box; the runs, the written
    // size and the rest of bodyPr stay.
    [Fact]
    public void ShrinkOnOverflowGivesABoxWithoutAutofitTheShrinkPowerPointComputes()
    {
        var refit = new FakeRefit(62500, 20000);
        var root = new WriteRoot(refit);
        using (root)
        {
            string deck = TestDecks.Build(root.Folder.File(@"주일예배\설교-주일오전.pptx"), [
                TestDecks.Box(2, "TextBox 2", "<a:bodyPr/>", "<a:p><a:r><a:rPr lang=\"ko-KR\" sz=\"8000\" b=\"1\"/><a:t>맺음</a:t></a:r></a:p>"),
                TestDecks.Box(2, "TextBox 2", "<a:bodyPr wrap=\"square\" rtlCol=\"0\"><a:noAutofit/><a:scene3d><a:camera prst=\"orthographicFront\"/><a:lightRig rig=\"threePt\" dir=\"t\"/></a:scene3d></a:bodyPr>",
                    "<a:p><a:r><a:rPr lang=\"ko-KR\" sz=\"8000\"/><a:t>맺음</a:t></a:r></a:p>")]);
            root.Recipe(deck);
            var problems = TestDecks.Problems(deck);
            var before = ParagraphsOf(deck, 1, 2);
            const string Words = "그리하여 온 유대와 갈릴리와 사마리아 교회가 평안하여 든든히 서 가고 주를 경외함과 성령의 위로로 진행하여 수가 더 많아지니라";
            var result = root.Tools.PptxEdit(deck, [
                SetText(1, 2, null, true, Words) with { ShrinkOnOverflow = true },
                SetText(2, 2, null, null, Words) with { ShrinkOnOverflow = true }]);

            Assert.Equal(J(new[]
            {
                new TextOptions(1, 2, ["keepWords: paragraph 1 latinLnBrk 0", "shrinkOnOverflow: autofit none -> normAutofit (shrink text on overflow)"]),
                new TextOptions(2, 2, ["shrinkOnOverflow: autofit noAutofit -> normAutofit (shrink text on overflow)"]),
            }), J(result.Options));
            Assert.Equal([(1, 2u, "normAutofit"), (2, 2u, "normAutofit")], refit.Calls.Single().Shapes.Select(s => (s.Slide, s.ShapeId, s.Autofit)));
            Assert.Equal([(62500, 20000), (62500, 20000)], result.Refitted!.Select(f => (f.FontScale ?? 0, f.LineSpaceReduction ?? 0)));
            Assert.Equal($"<a:bodyPr{ANs}><a:normAutofit fontScale=\"62500\" lnSpcReduction=\"20000\" /></a:bodyPr>", BodyPr(deck, 1, 2));
            Assert.Equal($"<a:bodyPr wrap=\"square\" rtlCol=\"0\"{ANs}><a:normAutofit fontScale=\"62500\" lnSpcReduction=\"20000\" /><a:scene3d><a:camera prst=\"orthographicFront\" /><a:lightRig rig=\"threePt\" dir=\"t\" /></a:scene3d></a:bodyPr>",
                BodyPr(deck, 2, 2));
            // The written size, weight and face stay; the shrink is PowerPoint's.
            RunsAsTemplate(before[0], ParagraphsOf(deck, 1, 2)[0]);
            var read = PptxReader.Read(deck).Slides[0].Shapes.Single(s => s.Id == 2);
            Assert.Equal(("normAutofit", 62500), (read.Autofit, read.FontScale ?? 0));
            Assert.Subset(problems, TestDecks.Problems(deck));
        }
    }

    // A box that already shrinks or resizes to fit is left as it is, and the answer says so; without the option no box's
    // autofit is touched (a box without one is not refitted at all).
    [Fact]
    public void ShrinkOnOverflowLeavesABoxThatFitsItselfAndIsNeverAppliedUnasked()
    {
        var refit = new FakeRefit(70000, null);
        var root = new WriteRoot(refit);
        using (root)
        {
            string deck = TestDecks.Sermon(root.Folder);
            root.Recipe(deck);
            string verse = BodyPr(deck, 1, 2), title = BodyPr(deck, 1, 4);
            var result = root.Tools.PptxEdit(deck, [
                SetText(1, 2, null, null, "■ 16-18절", "항상 기뻐하라") with { ShrinkOnOverflow = true },
                SetText(1, 4, null, null, (object)new object[] { new { text = "□ ", likeRun = 0 }, new { text = "제목", likeRun = 1 } }) with { ShrinkOnOverflow = true }]);
            Assert.Equal(J(new[]
            {
                new TextOptions(1, 2, ["shrinkOnOverflow: not applied, the box already has normAutofit (shrink text on overflow)"]),
                new TextOptions(1, 4, ["shrinkOnOverflow: not applied, the box already has spAutoFit (resize shape to fit text)"]),
            }), J(result.Options));
            Assert.Equal(verse.Replace("fontScale=\"85000\" lnSpcReduction=\"20000\"", "fontScale=\"70000\""), BodyPr(deck, 1, 2));
            Assert.Equal(title, BodyPr(deck, 1, 4));

            string closing = BodyPr(deck, 3, 2);
            int calls = refit.Calls.Count;
            var plain = root.Tools.PptxEdit(deck, [SetText(3, 2, null, null, "그리하여 온 유대와 갈릴리와 사마리아 교회가 평안하여")]);
            Assert.Null(plain.Options);
            Assert.Null(plain.Refitted);
            Assert.Equal(calls, refit.Calls.Count);
            Assert.Equal(closing, BodyPr(deck, 3, 2));
        }
    }

    // A set_text without options on a shape that had them earlier in the call clears the answer's entry; a duplicated slide
    // carries its source's entry.
    [Fact]
    public void TheAnswerFollowsTheLastSetTextOfEachShape()
    {
        var (root, deck) = News();
        using (root)
        {
            var result = root.Tools.PptxEdit(deck, [
                SetText(1, 3, null, true, Title, When),
                new("duplicate_slide", 1, After: 1),
                SetText(1, 3, null, null, Title, When)]);
            Assert.Equal(J(new[] { new TextOptions(2, 3, ["keepWords: paragraphs 1-2 latinLnBrk 0"]) }), J(result.Options));
            // The paragraphs are built from the shape as it is: a box written with the option keeps it as its template.
            Assert.False(ParagraphsOf(deck, 1, 3)[1].ParagraphProperties!.LatinLineBreak!.Value);
            Assert.False(ParagraphsOf(deck, 2, 3)[1].ParagraphProperties!.LatinLineBreak!.Value);
        }
    }
}
