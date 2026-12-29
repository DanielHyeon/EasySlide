using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using ModelContextProtocol;
using Xunit;
using A = DocumentFormat.OpenXml.Drawing;
using P = DocumentFormat.OpenXml.Presentation;

namespace Axicultus.Mcp.Tests;

public class PptxReaderTests
{
    private static A.Run Run(string text, int size, string? lang = null, bool bold = false) =>
        new(new A.RunProperties(new A.SolidFill(new A.RgbColorModelHex { Val = "FFFF00" }), new A.LatinFont { Typeface = "다음_SemiBold" },
                new A.EastAsianFont { Typeface = "다음_SemiBold" }) { FontSize = size, Language = lang, Bold = bold },
            new A.Text(text));

    // One slide, one text box: a uniform paragraph whose runs differ only in lang and a line break inside, a mixed one,
    // an empty one; shrink-on-overflow with PowerPoint's stored values.
    internal static string Deck(TempFolder folder)
    {
        string path = folder.File("deck.pptx");
        using var document = PresentationDocument.Create(path, PresentationDocumentType.Presentation);
        var presentation = document.AddPresentationPart();
        var slide = presentation.AddNewPart<SlidePart>("rId2");
        var body = new P.TextBody(new A.BodyProperties(new A.NormalAutoFit { FontScale = 85000, LineSpaceReduction = 20000 }), new A.ListStyle(),
            new A.Paragraph(Run("■ 16-", 5000, "ko-KR", true), new A.Break(), Run("18절", 5000, "en-US", true)),
            new A.Paragraph(Run("□ ", 5600), Run("제목", 5400)),
            new A.Paragraph(new A.EndParagraphRunProperties { FontSize = 3000 }));
        slide.Slide = new P.Slide(new P.CommonSlideData(new P.ShapeTree(
            new P.NonVisualGroupShapeProperties(new P.NonVisualDrawingProperties { Id = 1, Name = "" }, new P.NonVisualGroupShapeDrawingProperties(), new P.ApplicationNonVisualDrawingProperties()),
            new P.GroupShapeProperties(),
            new P.Shape(new P.NonVisualShapeProperties(new P.NonVisualDrawingProperties { Id = 34819, Name = "TextBox 2" }, new P.NonVisualShapeDrawingProperties(), new P.ApplicationNonVisualDrawingProperties()),
                new P.ShapeProperties(), body))));
        presentation.Presentation = new P.Presentation(new P.SlideIdList(new P.SlideId { Id = 256, RelationshipId = "rId2" }));
        return path;
    }

    [Fact]
    public void ShapesParagraphsRunsFormatsAndAutofitAreRead()
    {
        using var folder = new TempFolder();
        var shape = Assert.Single(Assert.Single(PptxReader.Read(Deck(folder)).Slides).Shapes);
        Assert.Equal((34819u, "TextBox 2", "normAutofit", 85000, 20000), (shape.Id, shape.Name, shape.Autofit, shape.FontScale, shape.LineSpaceReduction));

        var uniform = shape.Paragraphs[0];
        Assert.Equal("■ 16-\n18절", uniform.Text);
        Assert.Null(uniform.Runs);
        Assert.Equal(new PptxColor("srgbClr", "FFFF00", null), uniform.Format!.Color);
        Assert.Equal(("다음_SemiBold", "다음_SemiBold", 5000, true), (uniform.Format.Latin, uniform.Format.EastAsian, uniform.Format.Size, uniform.Format.Bold));

        var mixed = shape.Paragraphs[1];
        Assert.Null(mixed.Format);
        Assert.Equal([(0, "□ ", 5600), (1, "제목", 5400)], mixed.Runs!.Select(r => (r.Index, r.Text, r.Format.Size ?? 0)));

        Assert.Equal(("", 3000), (shape.Paragraphs[2].Text, shape.Paragraphs[2].Format!.Size ?? 0));
    }

    // One slide written as XML: what the test needs in its shape tree, and a default text style for the presentation.
    // With minorFont, the slide has a layout and a master whose theme's minor fonts are those (a:latin, a:ea, a:font...).
    private static string SlideDeck(TempFolder folder, string shapes, string? defaultTextStyle = null, string? extraPart = null,
        string? minorFont = null, Action<SlidePart>? addParts = null)
    {
        string path = folder.File("xml.pptx");
        using (var document = PresentationDocument.Create(path, PresentationDocumentType.Presentation))
        {
            var presentation = document.AddPresentationPart();
            var slide = presentation.AddNewPart<SlidePart>("rId2");
            if (minorFont is not null)
            {
                const string ns = """xmlns:a="http://schemas.openxmlformats.org/drawingml/2006/main" xmlns:p="http://schemas.openxmlformats.org/presentationml/2006/main" xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships" """;
                const string tree = """<p:cSld><p:spTree><p:nvGrpSpPr><p:cNvPr id="1" name=""/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr><p:grpSpPr/></p:spTree></p:cSld>""";
                var layout = slide.AddNewPart<SlideLayoutPart>("rId1");
                layout.SlideLayout = new P.SlideLayout($"<p:sldLayout {ns}>{tree}</p:sldLayout>");
                var master = layout.AddNewPart<SlideMasterPart>("rId1");
                master.SlideMaster = new P.SlideMaster($"<p:sldMaster {ns}>{tree}</p:sldMaster>");
                master.AddNewPart<ThemePart>("rId2").Theme = new A.Theme($"""
                    <a:theme {ns} name="Office"><a:themeElements><a:fontScheme name="Office">
                      <a:majorFont><a:latin typeface="Calibri"/><a:ea typeface=""/><a:cs typeface=""/></a:majorFont>
                      <a:minorFont>{minorFont}</a:minorFont></a:fontScheme></a:themeElements></a:theme>
                    """);
            }
            slide.Slide = new P.Slide($"""
                <p:sld xmlns:a="http://schemas.openxmlformats.org/drawingml/2006/main" xmlns:p="http://schemas.openxmlformats.org/presentationml/2006/main"
                       xmlns:mc="http://schemas.openxmlformats.org/markup-compatibility/2006" xmlns:p14="http://schemas.microsoft.com/office/powerpoint/2010/main">
                  <p:cSld><p:spTree><p:nvGrpSpPr><p:cNvPr id="1" name=""/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr><p:grpSpPr/>{shapes}</p:spTree></p:cSld>
                </p:sld>
                """);
            addParts?.Invoke(slide);
            presentation.Presentation = new P.Presentation(new P.SlideIdList(new P.SlideId { Id = 256, RelationshipId = "rId2" }));
            if (defaultTextStyle is not null)
                presentation.Presentation.DefaultTextStyle = new P.DefaultTextStyle($"""<p:defaultTextStyle xmlns:a="http://schemas.openxmlformats.org/drawingml/2006/main" xmlns:p="http://schemas.openxmlformats.org/presentationml/2006/main">{defaultTextStyle}</p:defaultTextStyle>""");
        }
        if (extraPart is not null)
            using (var zip = System.IO.Compression.ZipFile.Open(path, System.IO.Compression.ZipArchiveMode.Update))
            using (var stream = zip.CreateEntry(extraPart).Open())
                for (int i = 0; i <= DataRoot.InflateLimit / (1024 * 1024); i++) stream.Write(new byte[1024 * 1024]);
        return path;
    }

    private static string TextShape(int id, string name, string style, string runs) => $"""
        <p:sp><p:nvSpPr><p:cNvPr id="{id}" name="{name}"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr><p:spPr/>{style}
          <p:txBody><a:bodyPr/><a:lstStyle/><a:p>{runs}</a:p></p:txBody></p:sp>
        """;

    // A flowchart shape whose runs set no colour or font: its style's fontRef (minor font, lt1) comes before the
    // presentation's default text style (tx1, Arial), as PowerPoint shows it.
    [Fact]
    public void TheShapeStylesFontReferenceComesBeforeThePresentationsDefaultTextStyle()
    {
        using var folder = new TempFolder();
        string style = """<p:style><a:lnRef idx="2"><a:schemeClr val="accent1"/></a:lnRef><a:fillRef idx="1"><a:schemeClr val="accent1"/></a:fillRef><a:effectRef idx="0"><a:schemeClr val="accent1"/></a:effectRef><a:fontRef idx="minor"><a:schemeClr val="lt1"/></a:fontRef></p:style>""";
        string defaults = """<a:lvl1pPr><a:defRPr sz="1800"><a:solidFill><a:schemeClr val="tx1"/></a:solidFill><a:latin typeface="Arial"/><a:ea typeface="굴림"/></a:defRPr></a:lvl1pPr>""";
        string path = SlideDeck(folder, TextShape(4, "Flowchart: Process 3", style, """<a:r><a:rPr lang="ko-KR" altLang="en-US"/><a:t>순서</a:t></a:r>"""), defaults);
        var format = PptxReader.Read(path).Slides.Single().Shapes.Single().Paragraphs.Single().Format!;
        Assert.Equal(new PptxColor("schemeClr", "lt1", null), format.Color);
        Assert.Equal(("+mn-lt", "+mn-ea", 1800), (format.Latin, format.EastAsian, format.Size)); // no theme here to name the fonts
    }

    [Fact]
    public void AShapeInAlternateContentIsReadOnceAndTablesChartsAndDiagramsAreNamed()
    {
        using var folder = new TempFolder();
        string shapes = $"""
            <mc:AlternateContent><mc:Choice Requires="p14">{TextShape(5, "Choice", "", "<a:r><a:t>새 글</a:t></a:r>")}</mc:Choice>
              <mc:Fallback>{TextShape(6, "Fallback", "", "<a:r><a:t>옛 글</a:t></a:r>")}</mc:Fallback></mc:AlternateContent>
            <p:graphicFrame><p:nvGraphicFramePr><p:cNvPr id="7" name="Table 6"/><p:cNvGraphicFramePr/><p:nvPr/></p:nvGraphicFramePr><p:xfrm/>
              <a:graphic><a:graphicData uri="http://schemas.openxmlformats.org/drawingml/2006/table"><a:tbl><a:tblGrid/></a:tbl></a:graphicData></a:graphic></p:graphicFrame>
            <p:graphicFrame><p:nvGraphicFramePr><p:cNvPr id="8" name="Diagram 7"/><p:cNvGraphicFramePr/><p:nvPr/></p:nvGraphicFramePr><p:xfrm/>
              <a:graphic><a:graphicData uri="http://schemas.openxmlformats.org/drawingml/2006/diagram"/></a:graphic></p:graphicFrame>
            """;
        var slide = PptxReader.Read(SlideDeck(folder, shapes)).Slides.Single();
        Assert.Equal("Choice", Assert.Single(slide.Shapes).Name);
        Assert.Equal([new PptxUnread("table", 7, "Table 6"), new PptxUnread("diagram", 8, "Diagram 7")], slide.Unread!);
    }

    [Fact]
    public void AnXmlPartThatInflatesBeyond64MbIsRefused()
    {
        using var folder = new TempFolder();
        string path = SlideDeck(folder, "", extraPart: "ppt/big.xml");
        Assert.Contains("64 MB", Assert.Throws<InvalidDataException>(() => PptxReader.Read(path)).Message);
    }

    // A video or picture bigger than the cap is a normal deck: media are not inflated or counted, only the XML parts.
    [Fact]
    public void APictureBeyond64MbIsNotCountedAndTheDeckReads()
    {
        using var folder = new TempFolder();
        string path = SlideDeck(folder, TextShape(2, "TextBox 1", "", "<a:r><a:t>본문</a:t></a:r>"), addParts: slide =>
        {
            var picture = slide.AddImagePart(ImagePartType.Png);
            using var stream = picture.GetStream(FileMode.Create);
            for (int i = 0; i <= DataRoot.InflateLimit / (1024 * 1024); i++) stream.Write(new byte[1024 * 1024]);
        });
        Assert.Equal("본문", PptxReader.Read(path).Slides.Single().Shapes.Single().Paragraphs.Single().Text);
    }

    [Fact]
    public void AnOldPptOrAFileThatIsNotPptxIsRefused()
    {
        using var folder = new TempFolder();
        var tools = new ReadTools(new DataRoot(folder.Path));
        Assert.Contains(".ppt", Assert.Throws<McpException>(() => tools.PptxRead(folder.File("old.ppt", "x"))).Message);
        Assert.Throws<McpException>(() => tools.PptxRead(folder.File("broken.pptx", "not a zip")));
    }

    private static string Body(int id, string name, string bodyPr, string paragraphs) => $"""
        <p:sp><p:nvSpPr><p:cNvPr id="{id}" name="{name}"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr><p:spPr/>
          <p:txBody>{bodyPr}<a:lstStyle/>{paragraphs}</p:txBody></p:sp>
        """;

    private static string R(string text, string attributes, string fill, string fonts = "") =>
        $"""<a:r><a:rPr lang="ko-KR" {attributes}><a:solidFill><a:srgbClr val="{fill}"/></a:solidFill>{fonts}</a:rPr><a:t>{text}</a:t></a:r>""";

    // The forms the sermon deck and the choir cards use, written as PowerPoint writes them: a title whose two runs differ
    // in size, a verse box (bold white reference over a yellow body) shrunk with fontScale and lnSpcReduction, a run on
    // the theme's minor latin font whose east Asian font comes from the theme's Hang entry, and a card run in its own font
    // next to an empty paragraph that takes everything from the defaults.
    [Fact]
    public void TheSermonDeckAndChoirCardFormsAreRead()
    {
        using var folder = new TempFolder();
        string daum = """<a:latin typeface="다음_SemiBold"/><a:ea typeface="다음_SemiBold"/>""";
        string noto = """<a:latin typeface="Noto Sans KR"/><a:ea typeface="Noto Sans KR"/>""";
        string shapes = string.Concat(
            Body(2, "Title", """<a:bodyPr><a:normAutofit fontScale="92500" lnSpcReduction="10000"/></a:bodyPr>""",
                $"<a:p>{R("□ ", "sz=\"5600\" b=\"1\"", "FFFFFF", daum)}{R("제목", "sz=\"5400\" b=\"1\"", "FFFFFF", daum)}</a:p>"),
            Body(3, "Verse", """<a:bodyPr><a:normAutofit fontScale="85000" lnSpcReduction="20000"/></a:bodyPr>""",
                $"<a:p>{R("■ 16절", "sz=\"5000\" b=\"1\"", "FFFFFF", daum)}</a:p><a:p>{R("본문", "sz=\"6000\"", "FFFF00", daum)}</a:p>"),
            Body(4, "Theme", "<a:bodyPr/>", $"<a:p>{R("아멘", "sz=\"6000\" b=\"1\"", "0070C0", """<a:latin typeface="+mn-lt"/>""")}</a:p>"),
            Body(5, "Card", "<a:bodyPr/>", $"<a:p>{R("찬양", "sz=\"3975\"", "F9D99A", noto)}</a:p><a:p><a:endParaRPr lang=\"ko-KR\" sz=\"4000\"/></a:p>"));
        string defaults = """<a:lvl1pPr><a:defRPr sz="1800"><a:solidFill><a:schemeClr val="tx1"/></a:solidFill><a:latin typeface="+mn-lt"/><a:ea typeface="+mn-ea"/></a:defRPr></a:lvl1pPr>""";
        string minor = """<a:latin typeface="Calibri Light"/><a:ea typeface=""/><a:cs typeface=""/><a:font script="Hang" typeface="맑은 고딕"/>""";
        var shapesRead = PptxReader.Read(SlideDeck(folder, shapes, defaults, minorFont: minor)).Slides.Single().Shapes;
        PptxShape Shape(string name) => shapesRead.Single(s => s.Name == name);

        var title = Shape("Title");
        Assert.Equal(("normAutofit", 92500, 10000), (title.Autofit, title.FontScale ?? 0, title.LineSpaceReduction ?? 0));
        Assert.Equal([5600, 5400], title.Paragraphs.Single().Runs!.Select(r => r.Format.Size ?? 0));
        Assert.All(title.Paragraphs.Single().Runs!, r => Assert.Equal(("다음_SemiBold", true, "FFFFFF"), (r.Format.Latin, r.Format.Bold, r.Format.Color?.Value)));

        var verse = Shape("Verse");
        Assert.Equal((85000, 20000), (verse.FontScale ?? 0, verse.LineSpaceReduction ?? 0));
        Assert.Equal((5000, true, "FFFFFF"), (verse.Paragraphs[0].Format!.Size ?? 0, verse.Paragraphs[0].Format!.Bold, verse.Paragraphs[0].Format!.Color!.Value));
        Assert.Equal((6000, false, "FFFF00", "srgbClr"), (verse.Paragraphs[1].Format!.Size ?? 0, verse.Paragraphs[1].Format!.Bold, verse.Paragraphs[1].Format!.Color!.Value, verse.Paragraphs[1].Format!.Color!.Form));

        var theme = Shape("Theme").Paragraphs.Single().Format!;
        Assert.Equal(("Calibri Light (+mn-lt)", "맑은 고딕 (+mn-ea, Hang)", 6000, true, "0070C0"), (theme.Latin, theme.EastAsian, theme.Size ?? 0, theme.Bold, theme.Color!.Value));

        var card = Shape("Card").Paragraphs;
        Assert.Equal(("Noto Sans KR", 3975, false, "F9D99A"), Tuple(card[0].Format!));
        Assert.Equal(("Calibri Light (+mn-lt)", "맑은 고딕 (+mn-ea, Hang)", 4000, new PptxColor("schemeClr", "tx1", null)),
            (card[1].Format!.Latin, card[1].Format!.EastAsian, card[1].Format!.Size ?? 0, card[1].Format!.Color));
    }

    // The live decks change every week, so only what holds for any of them is checked: each reads, every run with text
    // has a typeface and a size, and no shape id repeats on a slide.
    [RealFilesFact(nameof(Real.SundayDecks))]
    [Trait("Category", "RealChurchFiles")]
    public void TheRealDecksRead()
    {
        var decks = Directory.GetFiles(Real.SundayDecks, "*.pptx").Where(Axicultus.Module.PowerPointSourceFiles.IsSourceFile).ToList();
        Assert.NotEmpty(decks);
        foreach (var path in decks)
            foreach (var slide in PptxReader.Read(path).Slides)
            {
                Assert.Equal(slide.Shapes.Count, slide.Shapes.Select(s => s.Id).Distinct().Count());
                var formats = slide.Shapes.SelectMany(s => s.Paragraphs).Where(p => p.Text.Trim().Length > 0)
                    .SelectMany(p => p.Runs is { } runs ? runs.Where(r => r.Text.Trim().Length > 0).Select(r => r.Format) : [p.Format!]);
                Assert.All(formats, f =>
                {
                    Assert.True(f.Latin is not null || f.EastAsian is not null, $"{path} slide {slide.Number}: a run has no typeface");
                    Assert.True(f.Size is not null, $"{path} slide {slide.Number}: a run has no size");
                });
            }
    }

    private static (string?, int, bool, string?) Tuple(PptxFormat format) => (format.Latin, format.Size ?? 0, format.Bold, format.Color?.Value);
}
