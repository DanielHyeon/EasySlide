using System.Diagnostics;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using ModelContextProtocol;
using System.Windows.Media;
using Xunit;
using A = DocumentFormat.OpenXml.Drawing;
using P = DocumentFormat.OpenXml.Presentation;

namespace Axicultus.Mcp.Tests;

/// <summary>The drafts of the third review of WP4 (wp4-review3.txt): the same words as the deck's in the file, others in the picture.</summary>
public static class HiddenDrafts
{
    private const string Unlabelled = "<c:showVal val=\"0\"/>";

    public static string Sp(int id, string text, int y, string name = "상자", string hidden = "", string after = "") =>
        $"<p:sp><p:nvSpPr><p:cNvPr id=\"{id}\" name=\"{name}\"{hidden}/><p:cNvSpPr txBox=\"1\"/><p:nvPr/></p:nvSpPr><p:spPr><a:xfrm><a:off x=\"600000\" y=\"{y}\"/><a:ext cx=\"6000000\" cy=\"900000\"/></a:xfrm><a:prstGeom prst=\"rect\"><a:avLst/></a:prstGeom></p:spPr>" +
        $"<p:txBody><a:bodyPr/><a:lstStyle/>{Line(text)}{after}</p:txBody></p:sp>";

    public static string Line(string text) => $"<a:p><a:r><a:rPr lang=\"ko-KR\" sz=\"4800\"/><a:t>{text}</a:t></a:r></a:p>";

    public static string Group(int id, string inner, string hidden = " hidden=\"1\"") =>
        $"<p:grpSp><p:nvGrpSpPr><p:cNvPr id=\"{id}\" name=\"묶음\"{hidden}/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr><p:grpSpPr><a:xfrm><a:off x=\"0\" y=\"0\"/><a:ext cx=\"12192000\" cy=\"6858000\"/><a:chOff x=\"0\" y=\"0\"/><a:chExt cx=\"12192000\" cy=\"6858000\"/></a:xfrm></p:grpSpPr>{inner}</p:grpSp>";

    public static byte[] InTree(byte[] deck, string add, bool ignoring = false) => RawDrafts.Slide3(deck, x => RawDrafts.InTree(ignoring ? RawDrafts.Ignoring(x) : x, add));

    /// <summary>The five confirmed forms of H1 (G4 is G1 with a block), each with what the refusal says.</summary>
    public static Dictionary<string, (byte[] From, byte[] Draft, string Said)> OtherWords(byte[] church)
    {
        const string hidden = " hidden=\"1\"";
        string first = Sp(71, "첫째", 1_800_000), second = Sp(72, "둘째", 3_900_000), block = RawDrafts.Block(second, second),
            shown = RawDrafts.Block("", Line("가"), "zz", RawDrafts.Nobody), unseen = RawDrafts.Block(Line("가"), "", "zz", RawDrafts.Nobody);
        (byte[], byte[], string) Two(string from, string draft, string said) => (InTree(church, from), InTree(church, draft), said);
        return new()
        {
            ["G1 into a hidden group"] = Two(Group(70, first) + second, Group(70, first + second), "(\"둘째\") is hidden in the draft and was shown"),
            ["G2 out of a hidden group"] = Two(Group(70, first + second), Group(70, first) + second, "(\"둘째\") was hidden and is shown in the draft"),
            ["G3 the flag goes to a shape of the same name"] = Two(Sp(71, "첫째", 1_800_000, hidden: hidden) + second, first + Sp(72, "둘째", 3_900_000, hidden: hidden), "(\"첫째\") was hidden and is shown in the draft"),
            ["G4 a block into a hidden group"] = Two(Group(70, first) + block, Group(70, first + block), "(\"둘째\") is hidden in the draft and was shown"),
            ["B3 two blocks of the same letters change places"] = Two(Sp(71, "첫째", 1_800_000, after: shown) + Sp(72, "둘째", 3_900_000, after: unseen),
                Sp(71, "첫째", 1_800_000, after: unseen) + Sp(72, "둘째", 3_900_000, after: shown), "stands in another wrapper"),
            ["U1 the ignored wrapper taken away"] = (InTree(church, $"<zz:hold>{second}</zz:hold>", ignoring: true), InTree(church, second, ignoring: true), "(zz:hold, with the words \"둘째\") was taken out")
        };
    }

    /// <summary>A chart without a workbook, two bars, its labels off.</summary>
    public static byte[] Chart(byte[] church) => DesignDecks.Edit(church, d =>
    {
        const string axis = "<c:numFmt formatCode=\"General\" sourceLinked=\"0\"/><c:majorTickMark val=\"none\"/><c:minorTickMark val=\"none\"/><c:tickLblPos val=\"nextTo\"/>", scaling = "<c:scaling><c:orientation val=\"minMax\"/></c:scaling><c:delete val=\"0\"/>";
        d.Slide(3).AddNewPart<ChartPart>("rIdC").ChartSpace = new(
            $"<c:chartSpace xmlns:c=\"http://schemas.openxmlformats.org/drawingml/2006/chart\" xmlns:a=\"http://schemas.openxmlformats.org/drawingml/2006/main\" xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\"><c:chart><c:title><c:tx><c:rich><a:bodyPr/><a:p><a:r><a:t>출석</a:t></a:r></a:p></c:rich></c:tx></c:title><c:autoTitleDeleted val=\"0\"/><c:plotArea><c:layout/><c:barChart><c:barDir val=\"col\"/><c:grouping val=\"clustered\"/><c:varyColors val=\"0\"/>" +
            $"<c:ser><c:idx val=\"0\"/><c:order val=\"0\"/><c:dLbls><c:numFmt formatCode=\"General\" sourceLinked=\"0\"/><c:showLegendKey val=\"0\"/>{Unlabelled}<c:showCatName val=\"0\"/><c:showSerName val=\"0\"/><c:showPercent val=\"0\"/><c:showBubbleSize val=\"0\"/></c:dLbls>" +
            "<c:cat><c:strLit><c:ptCount val=\"2\"/><c:pt idx=\"0\"><c:v>유치부</c:v></c:pt><c:pt idx=\"1\"><c:v>청년부</c:v></c:pt></c:strLit></c:cat><c:val><c:numLit><c:formatCode>General</c:formatCode><c:ptCount val=\"2\"/><c:pt idx=\"0\"><c:v>60</c:v></c:pt><c:pt idx=\"1\"><c:v>40</c:v></c:pt></c:numLit></c:val></c:ser>" +
            $"<c:axId val=\"1\"/><c:axId val=\"2\"/></c:barChart><c:catAx><c:axId val=\"1\"/>{scaling}<c:axPos val=\"b\"/>{axis}<c:crossAx val=\"2\"/></c:catAx><c:valAx><c:axId val=\"2\"/>{scaling}<c:axPos val=\"l\"/>{axis}<c:crossAx val=\"1\"/></c:valAx></c:plotArea></c:chart></c:chartSpace>");
        d.Tree(3).Append(new P.GraphicFrame(DesignDecks.Rooted("<p:graphicFrame><p:nvGraphicFramePr><p:cNvPr id=\"76\" name=\"그래프\"/><p:cNvGraphicFramePr/><p:nvPr/></p:nvGraphicFramePr><p:xfrm><a:off x=\"3000000\" y=\"3500000\"/><a:ext cx=\"6000000\" cy=\"2400000\"/></p:xfrm><a:graphic><a:graphicData uri=\"http://schemas.openxmlformats.org/drawingml/2006/chart\"><c:chart xmlns:c=\"http://schemas.openxmlformats.org/drawingml/2006/chart\" r:id=\"rIdC\"/></a:graphicData></a:graphic></p:graphicFrame>")));
    });

    public static byte[] InChart(byte[] deck, Func<string, string> change) => RawDrafts.Part(deck, "<c:chartSpace ", change);

    private static byte[] Range(byte[] chart, string on, string first = "하나")
    {
        const string c15 = "http://schemas.microsoft.com/office/drawing/2012/chart";
        return InChart(chart, x => new Regex("<c:showBubbleSize val=\"0\" ?/>").Replace(x, $"<c:showBubbleSize val=\"0\"/><c:extLst><c:ext uri=\"{{CE6537A1-D6FC-4f65-9D91-7224C49458BB}}\" xmlns:c15=\"{c15}\"><c15:showDataLabelsRange val=\"{on}\"/></c:ext></c:extLst>", 1)
            .Replace("</c:ser>", $"<c:extLst><c:ext uri=\"{{02D57815-91ED-43cb-92C2-25804820EDAC}}\" xmlns:c15=\"{c15}\"><c15:datalabelsRange><c15:f>Sheet1!$C$2:$C$3</c15:f><c15:dlblRangeCache><c:ptCount val=\"2\"/><c:pt idx=\"0\"><c:v>{first}</c:v></c:pt><c:pt idx=\"1\"><c:v>둘</c:v></c:pt></c15:dlblRangeCache></c15:datalabelsRange></c:ext></c:extLst></c:ser>"));
    }

    /// <summary>The four forms of M4: a chart that shows words and numbers it did not show, or none it showed.</summary>
    public static Dictionary<string, (byte[] From, byte[] Draft, string Said)> Charts(byte[] church)
    {
        byte[] chart = Chart(church);
        return new()
        {
            ["C5 labels switched on"] = (chart, InChart(chart, x => new Regex("<c:showVal val=\"0\" ?/>").Replace(x, "<c:showVal val=\"1\"/>")), "first at showVal"),
            ["C6 an axis deleted"] = (chart, InChart(chart, x => new Regex("<c:delete val=\"0\" ?/>").Replace(x, "<c:delete val=\"1\"/>", 1)), "first at delete"),
            ["C7 a number format"] = (chart, InChart(chart, x => x.Replace("formatCode=\"General\"", "formatCode=\"0&quot;명&quot;\"")), "first at numFmt"),
            ["Tm a label range switched on"] = (Range(chart, "0"), Range(chart, "1"), "first at showDataLabelsRange")
        };
    }

    /// <summary>A yellow picture on slide 3, and beside it an SVG with words, which PowerPoint draws instead.</summary>
    public static byte[] Svg(byte[] church, string? words) => DesignDecks.Edit(church, d =>
    {
        void Feed(string type, string id, byte[] bytes) { using var data = new MemoryStream(bytes); d.Slide(3).AddNewPart<ImagePart>(type, id).FeedData(data); }
        Feed("image/png", "rIdP", DesignDecks.Png(Colors.Yellow));
        if (words is not null) Feed("image/svg+xml", "rIdSvg", Encoding.UTF8.GetBytes($"<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"400\" height=\"200\"><text x=\"20\" y=\"120\" font-size=\"80\">{words}</text></svg>"));
        string svg = words is null ? "" : "<a:extLst><a:ext uri=\"{96DAC541-7B7A-43D3-8B79-37D633B846F1}\"><asvg:svgBlip xmlns:asvg=\"http://schemas.microsoft.com/office/drawing/2016/SVG/main\" r:embed=\"rIdSvg\"/></a:ext></a:extLst>";
        d.Tree(3).Append(new P.Picture(DesignDecks.Rooted($"<p:pic><p:nvPicPr><p:cNvPr id=\"75\" name=\"아이콘\"/><p:cNvPicPr/><p:nvPr/></p:nvPicPr><p:blipFill><a:blip r:embed=\"rIdP\">{svg}</a:blip><a:stretch><a:fillRect/></a:stretch></p:blipFill><p:spPr><a:xfrm><a:off x=\"3000000\" y=\"4000000\"/><a:ext cx=\"4000000\" cy=\"2000000\"/></a:xfrm><a:prstGeom prst=\"rect\"><a:avLst/></a:prstGeom></p:spPr></p:pic>")));
    });

    /// <summary>presentation.xml names a part that names a part… With <paramref name="shortcuts"/> it names every one of them itself, too: none is far, but one may still go through all.</summary>
    public static byte[] Chain(byte[] deck, int parts, bool shortcuts = false) => TestPackages.Change(deck, zip =>
    {
        static string Relation(string id, string target) => $"<Relationship Id=\"{id}\" Type=\"http://x/y\" Target=\"{target}\"/>";
        TestPackages.Put(zip, "[Content_Types].xml", TestPackages.Read(zip, "[Content_Types].xml").Replace("</Types>", "<Default Extension=\"bin\" ContentType=\"application/octet-stream\"/></Types>"));
        for (int i = 0; i < parts; i++)
        {
            TestPackages.Put(zip, $"c/p{i}.bin", "x");
            if (i + 1 < parts) TestPackages.Put(zip, $"c/_rels/p{i}.bin.rels", $"<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">{Relation("r1", $"p{i + 1}.bin")}</Relationships>");
        }
        const string root = "ppt/_rels/presentation.xml.rels";
        TestPackages.Put(zip, root, TestPackages.Read(zip, root).Replace("</Relationships>", string.Concat(Enumerable.Range(0, shortcuts ? parts : 1).Select(i => Relation($"rZ{i}", $"/c/p{i}.bin"))) + "</Relationships>"));
    });

    /// <summary>One SmartArt shown many times: every frame names the same data part, which is large and does not pack.</summary>
    public static byte[] Fan(byte[] smart, int frames, int megabytes)
    {
        var bytes = new byte[megabytes << 19];
        new Random(1).NextBytes(bytes);
        byte[] big = RawDrafts.Part(smart, "<dgm:dataModel", x => new Regex("<dgm:bg ?/>").Replace(x, $"<!--{Convert.ToHexString(bytes)}--><dgm:bg/>", 1));
        return DesignDecks.Edit(big, d =>
        {
            var frame = d.Tree(3).Descendants<P.GraphicFrame>().Last();
            for (uint i = 1; i < frames; i++)
            {
                var copy = (P.GraphicFrame)frame.CloneNode(true);
                copy.NonVisualGraphicFrameProperties!.NonVisualDrawingProperties!.Id = 1000 + i;
                d.Tree(3).Append(copy);
            }
        });
    }

    public static string Gradient(int[] alphas, long width = 12_192_000) => "<p:sp><p:nvSpPr><p:cNvPr id=\"90\" name=\"판\"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr><p:spPr><a:xfrm><a:off x=\"0\" y=\"0\"/>" +
        $"<a:ext cx=\"{width}\" cy=\"6858000\"/></a:xfrm><a:prstGeom prst=\"rect\"><a:avLst/></a:prstGeom><a:gradFill><a:gsLst>" +
        string.Concat(alphas.Select((a, i) => $"<a:gs pos=\"{i * 100_000 / (alphas.Length - 1)}\"><a:srgbClr val=\"102040\"><a:alpha val=\"{a}\"/></a:srgbClr></a:gs>")) + "</a:gsLst><a:lin ang=\"5400000\"/></a:gradFill></p:spPr></p:sp>";
}

public sealed partial class DesignTests
{
    // --- S1: what is hidden stays hidden, what is shown stays shown ---

    public static TheoryData<string> HiddenKinds => [.. new[] { "G1", "G2", "G3", "G4", "B3", "U1" }];

    [Theory]
    [MemberData(nameof(HiddenKinds))]
    public void WordsThatChangeBetweenHiddenAndShownAreRefused(string kind)
    {
        var (from, draft, said) = HiddenDrafts.OtherWords(original).Single(k => k.Key.StartsWith(kind, StringComparison.Ordinal)).Value;
        string message = Refusal(from, draft);
        Assert.StartsWith("Slide 3", message);
        Assert.Contains(said, message);
        Assert.Contains(Rule, message);
        Assert.Empty(Told(from, DesignDecks.Redesigned(from)));
        Assert.Contains(Rule, Refusal(draft, from)); // and the way back
    }

    private static readonly Dictionary<string, (string Class, string Open, string Close)> Holders = new()
    {
        ["slide"] = ("shown", "", ""),
        ["group"] = ("shown", HiddenDrafts.Group(80, "|", "").Split('|')[0], "</p:grpSp>"),
        ["groupInGroup"] = ("shown", HiddenDrafts.Group(80, HiddenDrafts.Group(81, "|", ""), "").Split('|')[0], "</p:grpSp></p:grpSp>"),
        ["hiddenGroup"] = ("hidden", HiddenDrafts.Group(80, "|").Split('|')[0], "</p:grpSp>"),
        ["groupInHiddenGroup"] = ("hidden", HiddenDrafts.Group(80, HiddenDrafts.Group(81, "|", ""), " hidden=\"true\"").Split('|')[0], "</p:grpSp></p:grpSp>"),
        ["choice"] = ("choice", RawDrafts.Block("|", "").Split('|')[0], RawDrafts.Block("|", "").Split('|')[1]),
        ["choiceOfNobody"] = ("choiceOfNobody", RawDrafts.Block("|", "", "zz", RawDrafts.Nobody).Split('|')[0], RawDrafts.Block("|", "", "zz", RawDrafts.Nobody).Split('|')[1]),
        ["fallback"] = ("fallback", RawDrafts.Block("", "|").Split('|')[0], RawDrafts.Block("", "|").Split('|')[1]),
        ["ignored"] = ("ignored", "<zz:hold>", "</zz:hold>"),
        ["ignoredGroup"] = ("ignoredGroup", "<zz:hold>" + HiddenDrafts.Group(80, "|", "").Split('|')[0], "</p:grpSp></zz:hold>"),
        ["extension"] = ("extension", "<p:extLst><p:ext uri=\"{11111111-2222-3333-4444-555555555555}\">", "</p:ext></p:extLst>")
    };

    // Any move of words from one class of holder to another is refused; between two of one class it is taken.
    [Theory]
    [InlineData("shown")]
    [InlineData("hidden")]
    [InlineData("choice")]
    [InlineData("choiceOfNobody")]
    [InlineData("fallback")]
    [InlineData("ignored")]
    [InlineData("ignoredGroup")]
    [InlineData("extension")]
    public void OnlyAMoveWithinAClassIsTaken(string kind)
    {
        // A shape whose own flag says hidden is the same class as one in a hidden group.
        string Shape(string holder, string flag = "") => Holders[holder].Open + HiddenDrafts.Sp(71, "첫째", 1_800_000, hidden: flag) + Holders[holder].Close;
        var decks = Holders.Keys.ToDictionary(h => h, h => (Holders[h].Class, Deck: HiddenDrafts.InTree(original, Shape(h), ignoring: true)));
        decks["flag"] = ("hidden", HiddenDrafts.InTree(original, Shape("slide", " hidden=\"1\""), ignoring: true));
        Assert.Multiple([.. decks.Where(d => d.Value.Class == kind).SelectMany(from => decks.Where(d => d.Key != from.Key).Select(to => (Action)(() =>
        {
            string answer = Answered(from.Value.Deck, to.Value.Deck);
            if (from.Value.Class == to.Value.Class) Assert.True(answer.Length == 0, $"{from.Key} -> {to.Key}: {answer}");
            else Assert.True(answer.Contains(Rule, StringComparison.Ordinal), $"{from.Key} -> {to.Key}: {answer}");
        })))]);
    }

    // A refusal, or what was told.
    private string Answered(byte[] from, byte[] draft)
    {
        try { return string.Join(" | ", Told(from, draft)); }
        catch (McpException ex) { return ex.Message; }
        catch (Xunit.Sdk.ThrowsException ex) { return ex.Message; }
    }

    // In the notes and the layout as on the slide; and in a SmartArt's drawing and a chart's own shapes.
    [Theory]
    [InlineData("산소망 예배", "The layout of slide 1: text (\"산소망 예배\") is hidden in the draft")]
    [InlineData("사회자 준비", "The notes of slide 1: text box 1 (\"사회자 준비\") is hidden in the draft")]
    [InlineData("유치부", "Slide 1: text box 5 (\"유치부\") is hidden in the draft")]
    public void HiddenIsHiddenInEveryPart(string words, string said)
    {
        byte[] hidden = DesignDecks.Edit(original, d =>
        {
            var parts = new OpenXmlPart[] { d.Slide(1), d.Slide(1).SlideLayoutPart!, d.Slide(1).NotesSlidePart! };
            var text = parts.SelectMany(p => p.RootElement!.Descendants<A.Text>()).Single(t => t.Text == words);
            text.Ancestors().First(a => a is P.Shape or P.GraphicFrame).Descendants<P.NonVisualDrawingProperties>().First().Hidden = true;
        });
        Assert.Contains(said, Refusal(original, hidden));
        Assert.Contains(words == "산소망 예배" ? "the layout or master shows text the deck does not show there" : "was hidden and is shown in the draft", Refusal(hidden, original));
    }

    [Fact]
    public void WordsHiddenInsideASmartArtsDrawingAreRefused()
    {
        byte[] smart = DesignTricks.SmartArt(original, "원래 글");
        byte[] hidden = RawDrafts.Part(smart, "<dsp:drawing ", x => new Regex("(<dsp:sp .*?<dsp:cNvPr id=\"[^\"]*\")").Replace(x, "$1 hidden=\"1\"", 1));
        Assert.Contains("[hidden] from ", Refusal(smart, hidden));
    }

    // PowerPoint reads the content of an element that mc:ProcessContent names though it skips the element.
    [Fact]
    public void WhatProcessContentNamesIsAnotherClass()
    {
        byte[] read = RawDrafts.Slide3(HiddenDrafts.InTree(original, $"<zz:hold>{HiddenDrafts.Sp(71, "첫째", 1_800_000)}</zz:hold>", ignoring: true), x => x.Replace("mc:Ignorable=\"zz\"", "mc:Ignorable=\"zz\" mc:ProcessContent=\"zz:hold\""));
        byte[] skipped = RawDrafts.Slide3(read, x => x.Replace(" mc:ProcessContent=\"zz:hold\"", ""));
        Assert.Contains("mc:ProcessContent", Refusal(read, skipped));
        Assert.Contains("may skip (mc:ProcessContent zz:hold)", Refusal(skipped, read));
        Assert.Empty(Told(read, DesignDecks.Redesigned(read)));
    }

    // An ordinary new design beside everything the rules look at: fills, fonts, colours, places, sizes, panels, new pictures, shapes put into a group.
    [Fact]
    public void ANewDesignOfADeckWithAllOfItIsTaken()
    {
        byte[] deck = HiddenDrafts.Chart(DesignTricks.SmartArt(HiddenDrafts.InTree(original,
            HiddenDrafts.Group(80, HiddenDrafts.Sp(71, "첫째", 1_800_000)) + RawDrafts.Block(HiddenDrafts.Sp(72, "둘째", 2_700_000), HiddenDrafts.Sp(72, "둘째", 2_700_000)) + $"<zz:hold>{HiddenDrafts.Sp(73, "셋째", 3_600_000)}</zz:hold>", ignoring: true), "원래 글"));
        byte[] draft = DesignDecks.Edit(DesignDecks.Redesigned(deck), d =>
        {
            foreach (var run in d.Slide(1).Slide!.Descendants<A.RunProperties>())
            {
                run.FontSize = 3200;
                run.RemoveAllChildren<A.SolidFill>();
                run.RemoveAllChildren<A.Outline>();
                run.PrependChild(new A.SolidFill(new A.RgbColorModelHex { Val = "FFE699" }));
            }
            // Two text boxes, one after the other in the deck, go into a group of their own.
            var (title, category) = (DesignDecks.Shape(d.Slide(1), 4), DesignDecks.Shape(d.Slide(1), 5));
            var group = new P.GroupShape(DesignDecks.Rooted(HiddenDrafts.Group(95, "", "")));
            title.InsertBeforeSelf(group);
            foreach (var shape in new[] { title, category }) { shape.Remove(); group.Append(shape); }
            title.ShapeProperties!.Transform2D!.Offset!.Y = 200_000;
            var hidden = (P.GroupShape)d.Tree(3).Descendants<P.GroupShape>().First();
            hidden.NonVisualGroupShapeProperties!.NonVisualDrawingProperties!.Name = "다른 이름";
        });
        draft = HiddenDrafts.InChart(draft, x => x.Replace("<a:r><a:t>출석", "<a:r><a:rPr lang=\"ko-KR\" sz=\"2400\" b=\"1\"/><a:t>출석").Replace("<c:dLbls>", "<c:spPr><a:solidFill><a:srgbClr val=\"FFC000\"/></a:solidFill></c:spPr><c:dLbls>"));
        Assert.All(Told(deck, draft), line => Assert.True(line == ChartLook || line.Contains("may be covered by '순서도", StringComparison.Ordinal), line)); // (the box of the category touches the title's at its new place)
    }

    // --- S2: a block keeps its place ---

    private static string Ornament(int id) => DesignDecks.Panel("""<a:off x="9000000" y="3000000"/><a:ext cx="900000" cy="900000"/>""").OuterXml.Replace("id=\"90\"", $"id=\"{id}\"");

    [Fact]
    public void ABlockWithoutWordsKeepsItsPlaceToo()
    {
        string block = RawDrafts.Block(Ornament(74), "");
        byte[] From(string tree) => HiddenDrafts.InTree(original, tree);
        byte[] deck = From(HiddenDrafts.Group(70, Ornament(75)) + block);
        foreach (byte[] draft in new[] { From(HiddenDrafts.Group(70, Ornament(75) + block)), From(HiddenDrafts.Group(70, Ornament(75)) + HiddenDrafts.Group(77, block, "")) })
        {
            string message = Refusal(deck, draft);
            Assert.Contains(Blocks + " stands at another place", message);
            Assert.Contains(Rule, message);
        }
        // From a hidden group into one that is shown, both without words.
        Assert.Contains("stands at another place", Refusal(From(HiddenDrafts.Group(70, Ornament(75) + block) + HiddenDrafts.Group(77, Ornament(76), "")), From(HiddenDrafts.Group(70, Ornament(75)) + HiddenDrafts.Group(77, Ornament(76) + block, ""))));
        Assert.Contains(Rule, Refusal(deck, From(HiddenDrafts.Group(70, Ornament(75)) + $"<p:extLst><p:ext uri=\"{{11111111-2222-3333-4444-555555555555}}\">{block}</p:ext></p:extLst>")));
        Assert.Empty(Told(deck, From(Ornament(78) + HiddenDrafts.Group(70, Ornament(75) + Ornament(79)) + Ornament(76) + block))); // shapes more beside it change nothing
    }

    [Fact]
    public void ABlockOfAnotherShapeIsAtAnotherPlace()
    {
        string block = RawDrafts.Block("<a:rPr lang=\"ko-KR\"/>", "<a:rPr lang=\"ko-KR\"/>");
        string Box(int id, string words, int y, string inside) => HiddenDrafts.Sp(id, words, y).Replace("<a:rPr lang=\"ko-KR\" sz=\"4800\"/>", inside);
        byte[] first = HiddenDrafts.InTree(original, Box(71, "첫째", 1_800_000, block) + Box(72, "둘째", 3_900_000, "")), second = HiddenDrafts.InTree(original, Box(71, "첫째", 1_800_000, "") + Box(72, "둘째", 3_900_000, block));
        Assert.Contains("stands at another place", Refusal(first, second));
    }

    // [mutation of the third review: a space alone inside a block]
    [Fact]
    public void ASpaceAloneInABlockCounts()
    {
        string With(string between) => RawDrafts.Block(HiddenDrafts.Sp(72, "둘째", 2_700_000).Replace("둘째", $"둘째</a:t></a:r><a:r><a:t>{between}</a:t></a:r><a:r><a:t>끝"), "");
        Assert.Contains(Blocks, Refusal(HiddenDrafts.InTree(original, With(" ")), HiddenDrafts.InTree(original, With(""))));
    }

    // --- S9 ---

    [Fact]
    public void TheRefusalOfATransitionSaysHowToGoOn()
    {
        string Prism(int duration) => $"<mc:AlternateContent xmlns:mc=\"{RawDrafts.Mc}\"><mc:Choice xmlns:p14=\"{RawDrafts.P14}\" Requires=\"p14\"><p:transition spd=\"slow\" p14:dur=\"{duration}\"><p14:prism/></p:transition></mc:Choice><mc:Fallback><p:transition spd=\"slow\"><p:fade/></p:transition></mc:Fallback></mc:AlternateContent></p:sld>";
        byte[] With(int duration) => RawDrafts.Slide3(original, x => x.Replace("</p:sld>", Prism(duration)));
        const string how = "change the transition in PowerPoint, in the deck before design_draft or after design_apply";
        Assert.Contains(how, Refusal(With(2000), With(3000)));
        Assert.Contains(how, Refusal(original, With(3000)));
        Assert.DoesNotContain(how, Refusal(original, HiddenDrafts.InTree(original, RawDrafts.Block(Ornament(74), ""))));
    }

    // --- S3: elements this server does not know, both ways and counted; also in a SmartArt ---

    [Theory]
    [InlineData("맺음", "p:sld", "</p:spTree>", "Slide 3 (")]
    [InlineData("산소망 예배", "p:sldLayout", "</p:spTree>", "The layout of slide 1 (")]
    [InlineData("<dgm:dataModel ", "dgm:dataModel", "</dgm:ptLst>", "A SmartArt or chart of slide 3 (")]
    [InlineData("<dsp:drawing ", "dsp:drawing", "</dsp:spTree>", "A SmartArt or chart of slide 3 (")]
    public void AnElementNobodyKnowsIsNeitherAddedNorTakenOutNorDoubled(string holds, string root, string at, string where)
    {
        byte[] none = RawDrafts.Part(DesignTricks.SmartArt(original, "원래 글"), holds, x => RawDrafts.Ignoring(x, root));
        byte[] With(string add) => RawDrafts.Part(none, holds, x => x.Insert(x.LastIndexOf(at, StringComparison.Ordinal), add));
        byte[] one = With("<zz:hold/>"), two = With("<zz:hold/><zz:hold/>");
        foreach (var (from, draft, said) in new[] { (none, one, "was added,"), (one, none, "was taken out,"), (one, two, "was added,"), (two, one, "was taken out,") })
        {
            string message = Refusal(from, draft);
            Assert.StartsWith(where, message);
            Assert.Contains($"{Strange} (zz:hold) {said}", message);
        }
        Assert.Empty(Told(two, DesignDecks.Redesigned(two)));
    }

    // --- S4: of a chart only the look may change ---

    [Theory]
    [InlineData("C5")]
    [InlineData("C6")]
    [InlineData("C7")]
    [InlineData("Tm")]
    public void AChartThatShowsOtherWordsIsRefused(string kind)
    {
        var (from, draft, said) = HiddenDrafts.Charts(original).Single(k => k.Key.StartsWith(kind, StringComparison.Ordinal)).Value;
        string message = Refusal(from, draft);
        Assert.StartsWith("Slide 3: the content of a chart changed", message);
        Assert.Contains(said, message);
        Assert.Contains("only its look may change", message);
        Assert.Contains(Rule, message);
        Assert.Empty(Told(from, DesignDecks.Redesigned(from)));
    }

    private const string C16 = "http://schemas.microsoft.com/office/drawing/2014/chart", Unique = "{C3380CC4-5D6E-409C-BE32-E72D297353CC}";
    private static string Id(string val = "val=\"{00000000-1A2B-4C3D-8E4F-000000000001}\"", string uri = Unique, string inside = "", string more = "") => $"<c:extLst><c:ext uri=\"{uri}\" xmlns:c16=\"{C16}\"{more}><c16:uniqueId {val}>{inside}</c16:uniqueId></c:ext></c:extLst>";

    // The look, one kind after another; runs written otherwise; the id PowerPoint gives a series.
    [Theory]
    [InlineData("<c:dLbls>", "<c:spPr><a:solidFill><a:srgbClr val=\"FFC000\"/></a:solidFill></c:spPr><c:dLbls>")]
    [InlineData("<c:crossAx val=\"2\"/>", "<c:txPr><a:bodyPr rot=\"0\"/><a:lstStyle/><a:p><a:pPr><a:defRPr sz=\"1800\" b=\"1\"/></a:pPr><a:endParaRPr lang=\"ko-KR\"/></a:p></c:txPr><c:crossAx val=\"2\"/>")]
    [InlineData("<a:bodyPr/><a:p><a:r><a:t>출석</a:t></a:r></a:p>", "<a:bodyPr anchor=\"ctr\"/><a:lstStyle/><a:p><a:pPr algn=\"l\"><a:defRPr b=\"1\"/></a:pPr><a:r><a:rPr lang=\"ko-KR\" sz=\"2400\"/><a:t>출</a:t></a:r><a:r><a:t>석</a:t></a:r><a:endParaRPr lang=\"ko-KR\"/></a:p>")]
    [InlineData("<c:chart>", "<c:style val=\"7\"/><c:chart>")]
    [InlineData("</c:chart>", "</c:chart><c:spPr><a:noFill/></c:spPr><c:txPr><a:bodyPr/><a:lstStyle/><a:p><a:pPr><a:defRPr/></a:pPr><a:endParaRPr lang=\"ko-KR\"/></a:p></c:txPr>")]
    [InlineData("</c:ser>", "ID</c:ser>")]
    public void TheLookOfAChartMayChange(string old, string now)
    {
        byte[] from = HiddenDrafts.InChart(HiddenDrafts.Chart(original), x => x.Replace(" />", "/>").Replace("<c:chart>", "<c:chart><!-- -->"));
        byte[] draft = HiddenDrafts.InChart(from, x => x.Replace(old, now.Replace("ID", Id())));
        Assert.Equal([ChartLook], Told(from, draft));
        Assert.Equal([ChartLook], Told(draft, from));
    }

    private const string ChartLook = "[3] chart '그래프': its look changed; compare its pictures";

    [Theory]
    [InlineData("a child")]
    [InlineData("text")]
    [InlineData("no guid")]
    [InlineData("no braces")]
    [InlineData("another attribute")]
    [InlineData("another uri")]
    [InlineData("an attribute of the extension")]
    [InlineData("another place")]
    [InlineData("two")]
    public void WhatOnlyLooksLikeASeriesIdIsContent(string kind)
    {
        string id = kind switch
        {
            "a child" => Id(inside: "<c16:in/>"), "text" => Id(inside: "글"), "no guid" => Id("val=\"글\""), "no braces" => Id("val=\"00000000-1A2B-4C3D-8E4F-000000000001\""),
            "another attribute" => Id("val=\"{00000000-1A2B-4C3D-8E4F-000000000001}\" note=\"글\""), "another uri" => Id(uri: "{11111111-2222-3333-4444-555555555555}"),
            "an attribute of the extension" => Id(more: " note=\"글\""), "two" => Id().Replace("</c:ext>", $"<c16:uniqueId val=\"{{00000000-1A2B-4C3D-8E4F-000000000002}}\"/></c:ext>"), _ => Id()
        };
        string at = kind == "another place" ? "</c:barChart>" : "</c:ser>";
        byte[] chart = HiddenDrafts.Chart(original);
        Assert.Contains("the content of a chart changed", Refusal(chart, HiddenDrafts.InChart(chart, x => x.Replace(at, id + at))));
    }

    // The letters inside what counts as look never do.
    [Theory]
    [InlineData("title", "출석", "결석")]
    [InlineData("label text in txPr", "</c:chart>", "</c:chart><c:txPr><a:bodyPr/><a:p><a:r><a:t>새 글</a:t></a:r></a:p></c:txPr>")]
    [InlineData("a field", "<a:r><a:t>출석</a:t></a:r>", "<a:fld id=\"{B6F15528-21DE-4FAA-801E-634DDDAF4B2B}\" type=\"slidenum\"><a:t>출석</a:t></a:fld>")]
    public void TheLettersOfAChartAreNoLook(string kind, string old, string now)
    {
        byte[] chart = HiddenDrafts.Chart(original);
        Assert.True(Refusal(chart, HiddenDrafts.InChart(chart, x => x.Replace(old, now))).Contains(Rule, StringComparison.Ordinal), kind);
    }

    // Not left to the comparison of the words alone, which reads the letters too.
    [Theory]
    [InlineData("<a:r><a:t>출석", "<a:r><a:t>결석", false)]
    [InlineData("</c:chart>", "</c:chart><c:txPr><a:bodyPr/><a:p><a:r><a:t>새 글</a:t></a:r></a:p></c:txPr>", false)]
    [InlineData("<a:r><a:t>출석", "<a:r><a:rPr sz=\"1800\"/><a:t>출석", true)]
    public void TheContentOfAChartHoldsItsLetters(string old, string now, bool same)
    {
        string Content(byte[] deck)
        {
            using var document = PresentationDocument.Open(new MemoryStream(deck), false);
            return DesignDraft.ChartContent(document.Slide(3).ChartParts.Single());
        }
        byte[] chart = HiddenDrafts.Chart(original);
        Assert.Equal(same, Content(chart) == Content(HiddenDrafts.InChart(chart, x => x.Replace(old, now))));
    }

    // PowerPoint may number the parts of a chart anew.
    [Fact]
    public void TheNumberOfAChartsRelationIsNoContent()
    {
        byte[] With(string id) => DesignDecks.Edit(HiddenDrafts.Chart(original), d =>
        {
            var chart = d.Slide(3).ChartParts.Single();
            chart.AddNewPart<ChartDrawingPart>(id).UserShapes = new();
            chart.ChartSpace!.Append(new DocumentFormat.OpenXml.Drawing.Charts.UserShapesReference { Id = id });
        });
        Assert.Empty(Told(With("rId1"), With("rId2")));
    }

    // A chart that shows no words, hidden or shown: its frame counts too.
    [Fact]
    public void AChartWithoutWordsIsNotHiddenUnseen()
    {
        byte[] chart = RawDrafts.Part(HiddenDrafts.Chart(original), "<c:chartSpace ", x => Regex.Replace(Regex.Replace(x, "<c:title>.*?</c:title>", ""), "<c:v>[^<]*</c:v>", "<c:v></c:v>"));
        Assert.Contains("a chart changed", Refusal(chart, DesignDecks.Edit(chart, d => d.Tree(3).Descendants<P.GraphicFrame>().Single().NonVisualGraphicFrameProperties!.NonVisualDrawingProperties!.Hidden = true)));
    }

    // L2 (measured in PowerPoint): the words stay where they were, so it is told.
    [Fact]
    public void TheOrderOfASmartArtsPointsIsTold()
    {
        byte[] smart = RawDrafts.Part(DesignTricks.SmartArt(original, "원래 글"), "<dgm:dataModel", TwoPoints);
        byte[] turned = RawDrafts.Part(smart, "<dgm:dataModel", x => x.Replace("srcOrd=\"0\" destOrd=\"0\"/><!--a-->", "srcOrd=\"9\" destOrd=\"0\"/>"));
        Assert.Equal(["[3] SmartArt: its points are connected in another order; PowerPoint draws the words where they were, but its colours may stand otherwise", SmartArtLook], Told(smart, turned));
        Assert.Empty(Told(smart, DesignDecks.Redesigned(smart)));
    }

    private const string SmartArtLook = "[3] SmartArt '조직도': its look changed; compare its pictures";

    internal static string TwoPoints(string x)
    {
        static string Id(int n) => $"{{00000000-0000-0000-0000-{n:000000000000}}}";
        int start = x.IndexOf($"<dgm:pt modelId=\"{Id(2)}\"", StringComparison.Ordinal), end = x.IndexOf("</dgm:pt>", start, StringComparison.Ordinal) + 9;
        x = x.Insert(end, x[start..end].Replace(Id(2), Id(12)).Replace("원래 글", "둘째 글"));
        start = x.IndexOf($"<dgm:cxn modelId=\"{Id(3)}\"", StringComparison.Ordinal);
        end = x.IndexOf("/>", start, StringComparison.Ordinal) + 2;
        string connection = x[start..end];
        return x[..start] + connection + "<!--a-->" + connection.Replace(Id(3), Id(13)).Replace(Id(2), Id(12)).Replace("srcOrd=\"0\"", "srcOrd=\"1\"") + x[end..];
    }

    // --- S5: told, not proven ---

    [Theory]
    [InlineData(new[] { 100_000, 100_000, 0 })] // P1 of the review
    [InlineData(new[] { 0, 100_000 })]
    [InlineData(new[] { 0, 0 })] // nothing here says what is too thin to cover
    public void AnyFilledThingOverWordsIsTold(int[] alphas)
    {
        var told = Told(original, HiddenDrafts.InTree(original, HiddenDrafts.Gradient(alphas)));
        Assert.Contains("[3] text \"맺음\": may be covered by '판', in front of it", told);
        Assert.Contains("[3] text \"산소망 예배\": may be covered by '판', in front of it", told); // the layout's words are words too
    }

    // A gradient covers a picture unless one can see through all of its colours.
    [Theory]
    [InlineData(new[] { 100_000, 0 }, true)]
    [InlineData(new[] { 20_000, 0 }, false)]
    public void AGradientCoversAPictureUnlessAllOfItIsClear(int[] alphas, bool told) =>
        Assert.Equal(told, Told(original, HiddenDrafts.InTree(original, HiddenDrafts.Gradient(alphas))).Any(l => l.StartsWith("[3] picture '로고'", StringComparison.Ordinal) && l.Contains("may be covered", StringComparison.Ordinal)));

    [Fact]
    public void WhatLayOverTheWordsAlreadyIsToldOnlyWhenItChanged()
    {
        byte[] covered = DesignDecks.Edit(original, d => d.Tree(3).Append(DesignDecks.Panel()));
        Assert.DoesNotContain(Told(covered, DesignDecks.Edit(covered, d => { d.Letters().Bold = true; DesignDecks.Shape(d.Slide(3), 90).NonVisualShapeProperties!.NonVisualDrawingProperties!.Name = "다른 이름"; })), l => l.Contains("may be covered", StringComparison.Ordinal));
        foreach (Action<P.Shape> change in new Action<P.Shape>[] { p => p.ShapeProperties!.Transform2D!.Extents!.Cx = 8_000_000, p => p.Descendants<A.RgbColorModelHex>().Single().Val = "FF0000" })
            Assert.Contains(Told(covered, DesignDecks.Edit(covered, d => change(DesignDecks.Shape(d.Slide(3), 90)))), l => l.StartsWith("[3] text \"맺음\": may be covered by '판'", StringComparison.Ordinal));
        Assert.Contains(Told(covered, DesignDecks.Edit(covered, d => { var second = DesignDecks.Panel(); second.NonVisualShapeProperties!.NonVisualDrawingProperties!.Id = 91; d.Tree(3).Append(second); })), l => l.Contains("may be covered", StringComparison.Ordinal)); // one more of the same
    }

    [Theory]
    [InlineData(null, "새 글", 1)] // V1
    [InlineData("옛 글", "새 글", 1)] // V2
    [InlineData("옛 글", null, 1)]
    [InlineData("옛 글", "옛 글", 0)]
    public void AnSvgBesideAPictureIsAPicture(string? from, string? to, int changed)
    {
        var told = Told(HiddenDrafts.Svg(original, from), DesignDecks.Edit(HiddenDrafts.Svg(original, to), d => d.Letters().Bold = true));
        if (changed == 0) Assert.Empty(told); else Assert.Equal([$"[3] pictures changed: {changed}; words in them are not read"], told);
    }

    [Fact]
    public void AnotherPictureOfTheLayoutOrMasterIsCounted()
    {
        byte[] draft = DesignDecks.Edit(original, d => { using var data = new MemoryStream(DesignDecks.Png(Colors.Green)); d.Slide(1).SlideLayoutPart!.SlideMasterPart!.GetPartById("rIdImg").FeedData(data); });
        var told = Told(original, draft);
        for (int slide = 1; slide <= 3; slide++) Assert.Contains($"[{slide}] pictures of the layout or master changed: 1; words in them are not read", told);
    }

    // [mutation of the third review: the 3D of a group]
    [Fact]
    public void WordsInAGroupSetIn3DAreTold()
    {
        byte[] draft = DesignDecks.Edit(original, d => d.Slide(1).Slide!.Descendants<P.GroupShapeProperties>().Last().Append(new A.Scene3DType(
            "<a:scene3d xmlns:a=\"http://schemas.openxmlformats.org/drawingml/2006/main\"><a:camera prst=\"orthographicFront\"><a:rot lat=\"5400000\" lon=\"0\" rev=\"0\"/></a:camera><a:lightRig rig=\"threePt\" dir=\"t\"/></a:scene3d>")));
        Assert.Contains(Told(original, draft), l => l.StartsWith("[1] text \"묶음 안의 글", StringComparison.Ordinal) && l.Contains("set in 3D", StringComparison.Ordinal));
    }

    // Two pictures of one name change what is wrong with them: told by what they are, not by the name.
    [Fact]
    public void TwoPicturesOfOneNameAreTwoPictures()
    {
        byte[] deck = DesignDecks.Edit(original, d =>
        {
            foreach (var (id, colour, hidden) in new[] { (75u, Colors.Yellow, true), (76u, Colors.Blue, false) })
            {
                using var data = new MemoryStream(DesignDecks.Png(colour));
                d.Slide(3).AddNewPart<ImagePart>("image/png", $"rId{id}").FeedData(data);
                var picture = new P.Picture(DesignDecks.Rooted($"<p:pic><p:nvPicPr><p:cNvPr id=\"{id}\" name=\"그림\"/><p:cNvPicPr/><p:nvPr/></p:nvPicPr><p:blipFill><a:blip r:embed=\"rId{id}\"/><a:stretch><a:fillRect/></a:stretch></p:blipFill><p:spPr><a:xfrm><a:off x=\"9000000\" y=\"3000000\"/><a:ext cx=\"900000\" cy=\"900000\"/></a:xfrm><a:prstGeom prst=\"rect\"><a:avLst/></a:prstGeom></p:spPr></p:pic>"));
                if (hidden) picture.NonVisualPictureProperties!.NonVisualDrawingProperties!.Hidden = true;
                d.Tree(3).Append(picture);
            }
        });
        var told = Told(deck, DesignDecks.Edit(deck, d => { foreach (var p in d.Tree(3).Elements<P.Picture>().Select(p => p.NonVisualPictureProperties!.NonVisualDrawingProperties!)) p.Hidden = p.Hidden?.Value == true ? null : true; }));
        Assert.Contains("[3] picture '그림': hidden", told);
        Assert.Contains("[3] picture '그림': was hidden and is shown now", told);
    }

    // --- S6: how many parts, and how far one names another ---

    [Theory]
    [InlineData("The draft")]
    [InlineData("The deck")]
    public void PartsInAChainWithoutEndAreRefusedInWords(string which) // (without the check 2,400 parts end the process, and the test run with it)
    {
        byte[] chain = HiddenDrafts.Chain(original, 2_400);
        string message = which == "The draft" ? Refusal(original, chain) : Refusal(chain, DesignDecks.Redesigned(original));
        Assert.StartsWith($"{which} is not taken: its parts name one another over more than 256 steps", message);
    }

    [Fact]
    public void AChainWithShortcutsIsAnsweredToo() // none of its parts is far, but the Open XML SDK goes through all of them, one in another
    {
        byte[] near = HiddenDrafts.Chain(original, 4_000, shortcuts: true);
        Assert.Empty(Told(near, DesignDecks.Redesigned(near)));
        Assert.Empty(Told(HiddenDrafts.Chain(original, 200), DesignDecks.Redesigned(HiddenDrafts.Chain(original, 200))));
    }

    [Fact]
    public void MoreThanTwentyThousandPartsAreRefusedInWords()
    {
        byte[] many = TestPackages.Change(original, zip => { for (int i = 0; i < 20_000; i++) { using var stream = zip.CreateEntry($"c/p{i}.bin", CompressionLevel.NoCompression).Open(); stream.WriteByte(1); } });
        Assert.Matches(@"^The deck is not taken: it has 20\d\d\d parts, more than 20000", Refusal(many, DesignDecks.Redesigned(original)));
    }

    // --- S7: no comparison holds the server ---

    [Fact]
    public void ASmartArtShownManyTimesIsReadOnce()
    {
        byte[] fan = HiddenDrafts.Fan(DesignTricks.SmartArt(original, "원래 글"), 400, 4);
        File.WriteAllBytes(own.File("deck.pptx"), fan);
        File.WriteAllBytes(own.File("draft.pptx"), DesignDecks.Edit(fan, d => d.Letters().Bold = true));
        // (read for each frame anew this takes more than a minute)
        Assert.All(DesignDraft.Compare(own.File("deck.pptx"), own.File("draft.pptx"), _ => true, long.MaxValue, TimeSpan.FromSeconds(25)).Slides, Assert.Empty);
    }

    [Fact]
    public void AComparisonThatTakesTooLongIsEndedAndRefused()
    {
        File.WriteAllBytes(own.File("deck.pptx"), original);
        File.WriteAllBytes(own.File("draft.pptx"), DesignDecks.Redesigned(original));
        var fonts = new ManualResetEventSlim();
        var watch = Stopwatch.StartNew();
        string message = Assert.Throws<McpException>(() => DesignDraft.Compare(own.File("deck.pptx"), own.File("draft.pptx"), _ => fonts.Wait(TimeSpan.FromSeconds(1)), long.MaxValue, TimeSpan.FromMilliseconds(1))).Message;
        Assert.Contains("too large to compare", message);
        Assert.InRange(watch.Elapsed.TotalSeconds, 0, 4.5); // the work ended with it, not after the time it is waited for
        using (new FileStream(own.File("draft.pptx"), FileMode.Open, FileAccess.ReadWrite, FileShare.None)) { } // and holds no file
    }

    // Work that would go on for a minute is told to end: the answer comes with the limit, not after the seconds the work is waited for.
    [Fact]
    public void WorkPastTheLimitIsStopped()
    {
        string many = string.Concat(Enumerable.Range(0, 40_000).Select(i => $"<a:p><a:r><a:t>{i}</a:t></a:r></a:p>"));
        byte[] deck = RawDrafts.Slide3(original, x => new Regex("</p:txBody>").Replace(x, many + "</p:txBody>", 1));
        File.WriteAllBytes(own.File("deck.pptx"), deck);
        File.WriteAllBytes(own.File("draft.pptx"), deck);
        var watch = Stopwatch.StartNew();
        Assert.Throws<McpException>(() => DesignDraft.Compare(own.File("deck.pptx"), own.File("draft.pptx"), _ => true, long.MaxValue, TimeSpan.FromSeconds(1)));
        Assert.InRange(watch.Elapsed.TotalSeconds, 0, 5.5); // (six when nothing tells it to end)
    }

    // --- S8 ---

    [Theory]
    [InlineData("a")]
    [InlineData("p")]
    public void TwoExtensionsOfOneUriAreRefused(string prefix)
    {
        byte[] draft = prefix == "a" ? InTable(original, "column", Ids(ColumnExt, "<a16:colId val=\"1\"/>").Replace("</a:extLst>", $"<a:ext uri=\"{ColumnExt}\"><a16:colId xmlns:a16=\"{A16}\" val=\"2\"/></a:ext></a:extLst>"))
            : RawDrafts.Slide3(original, x => x.Replace("</p:sld>", string.Concat("<p:extLst>", string.Concat(Enumerable.Repeat("<p:ext uri=\"{11111111-2222-3333-4444-555555555555}\"/>", 2)), "</p:extLst></p:sld>")));
        string message = Refusal(original, draft);
        Assert.StartsWith("The draft is damaged (/ppt/slides/slide", message);
        Assert.Contains("an extension list holds two extensions of one uri", message);
    }

    [Theory]
    [InlineData(1, "The deck could not be drawn within the time limit")]
    [InlineData(2, "The draft could not be drawn within the time limit")]
    public void AFilePowerPointDoesNotAnswerForIsSaidToBeThat(int call, string said)
    {
        int calls = 0;
        var tools = new DesignTools(root.Root, root.Jobs, new PowerPointHost(() => false))
        {
            Draw = path => ++calls == call ? throw new McpException("PowerPoint did not finish within 60 seconds", new PowerPointRefusedException("PowerPoint did not finish within 60 seconds", timedOut: true)) : [.. Enumerable.Repeat(DesignDecks.Png(Colors.White), 3)]
        };
        string message = Refused(() => tools.DesignDraftTool(List, deck, Draft()));
        Assert.StartsWith(said, message);
        Assert.Contains("Nothing was drafted", message);
    }
}

public partial class DesignPowerPointTests
{
    // The drafts of the third review: PowerPoint shows other words (or numbers) than the deck's, and every one is refused.
    [PowerPointFact]
    public void PowerPointShowsOtherWordsForWhatIsHiddenOrShownAnew()
    {
        using var folder = new TempFolder();
        string? keep = Environment.GetEnvironmentVariable("AXICULTUS_KEEP_PICTURES");
        byte[] church = DesignDecks.Church(folder.File("1부.pptx"));
        byte[] Shown(byte[] deck, string name)
        {
            var drawn = new Dictionary<int, byte[]>();
            PptxPicturePowerPointTests.Ask(deck, drawn);
            if (keep is not null) File.WriteAllBytes(Path.Combine(keep, name + ".png"), drawn[3]);
            return drawn[3];
        }
        Assert.Multiple([.. HiddenDrafts.OtherWords(church).Concat(HiddenDrafts.Charts(church)).Select(kind => (Action)(() =>
        {
            string name = kind.Key.Split(' ')[0], said = Compared(kind.Value.From, kind.Value.Draft);
            bool same = Shown(kind.Value.From, name + "-before").SequenceEqual(Shown(kind.Value.Draft, name + "-after"));
            if (keep is not null) File.AppendAllText(Path.Combine(keep, "shown.log"), $"{kind.Key}: PowerPoint shows {(same ? "THE SAME" : "another picture")}; design_draft: {said}\n");
            Assert.False(same, kind.Key);
            Assert.Contains("A new design keeps every word as it is", said);
        }))]);
    }

    // PowerPoint is given too little time for a long deck: the answer says which file was not drawn, and the PowerPoint of
    // this call is gone. The time is more than it needs to come up (1 to 2 s): in the one run in which it was ended before
    // that, no PowerPoint came up for the next calls.
    [PowerPointFact]
    public void ADeckPowerPointIsTooSlowForIsSaidToBeThat()
    {
        using var root = new WriteRoot();
        root.Jobs.Now = () => new(2026, 12, 20, 9, 0, 0);
        using var own = new TempFolder();
        string service = Directory.CreateDirectory(Path.Combine(root.Path, "예배", "성탄예배")).FullName, deck = root.Folder.File(@"예배\성탄예배\2026\1부.pptx"), source = own.File("새 디자인.pptx");
        TestDecks.Build(deck, Enumerable.Repeat(TestDecks.Verse, 400).ToArray());
        File.WriteAllBytes(source, DesignDecks.Redesigned(File.ReadAllBytes(deck)));
        root.Folder.File(@"Admin\Mcp\recipes\04.성탄예배.json", System.Text.Json.JsonSerializer.Serialize(new { redesignFiles = new[] { deck }, serviceFolder = service }));
        int[] before = [.. Process.GetProcessesByName("POWERPNT").Select(p => p.Id)];
        var host = new PowerPointHost(() => false, limit: TimeSpan.FromSeconds(4), privateDesktop: () => true, onAirMark: PowerPointHelperReviewTests.NewMark());
        try
        {
            Assert.StartsWith("The deck could not be drawn within the time limit", Assert.Throws<McpException>(() => new DesignTools(root.Root, root.Jobs, host).DesignDraftTool("04.성탄예배", deck, source)).Message);
        }
        finally { Assert.True(host.WaitIdle(TimeSpan.FromSeconds(120)), "PowerPoint did not end"); }
        Assert.Empty(Process.GetProcessesByName("POWERPNT").Select(p => p.Id).Except(before));
    }
}
