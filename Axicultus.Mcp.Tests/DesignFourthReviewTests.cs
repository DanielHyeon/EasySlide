using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using DocumentFormat.OpenXml.Packaging;
using ModelContextProtocol;
using System.Windows.Media;
using Xunit;
using A = DocumentFormat.OpenXml.Drawing;
using P = DocumentFormat.OpenXml.Presentation;

namespace Axicultus.Mcp.Tests;

/// <summary>The drafts of the fourth review of WP4 (wp4-review4.txt): words that come or go by the rules outside them.</summary>
public static class RuledDrafts
{
    private const string Main = "http://schemas.openxmlformats.org/drawingml/2006/main", ChartSpace = "http://schemas.openxmlformats.org/drawingml/2006/chart";

    public static string Id(int n) => $"{{00000000-0000-0000-0000-{n:000000000000}}}";

    // --- SmartArt ---

    public static byte[] Data(byte[] deck, Func<string, string> change) => RawDrafts.Part(deck, "<dgm:dataModel ", change);
    public static byte[] Layout(byte[] deck, Func<string, string> change) => RawDrafts.Part(deck, "<dgm:layoutDef ", change);

    /// <summary>Two points, with the drawing a program stored of them or without.</summary>
    public static byte[] Two(byte[] church, bool drawing)
    {
        byte[] two = Data(DesignTricks.SmartArt(church, "원래 글"), DesignTests.TwoPoints);
        return drawing ? two : Data(DesignDecks.Edit(two, d => d.Slide(3).DeletePart("rIdDsp")), x => Regex.Replace(x, "<dgm:extLst>.*?</dgm:extLst>", ""));
    }

    /// <summary>The first empty properties after the point's start.</summary>
    public static string Point(string x, int n, string set) => x.IndexOf($"<dgm:pt modelId=\"{Id(n)}\"", StringComparison.Ordinal) is var at && at >= 0 ? x[..at] + new Regex("<dgm:prSet ?/>").Replace(x[at..], $"<dgm:prSet {set}/>", 1) : throw new ArgumentException(null, nameof(n));

    public static string OneOnly(string x) => x.Replace("ptType=\"node\">", "ptType=\"node\" cnt=\"1\">");

    // --- tables ---

    public static string Cell(string text, string merge = "") => $"<a:tc{merge}><a:txBody><a:bodyPr/><a:lstStyle/><a:p>{(text.Length == 0 ? "<a:endParaRPr lang=\"ko-KR\"/>" : $"<a:r><a:rPr lang=\"ko-KR\" sz=\"3200\"/><a:t>{text}</a:t></a:r>")}</a:p></a:txBody><a:tcPr/></a:tc>";

    public static string Table(params string[][] rows) => "<p:graphicFrame><p:nvGraphicFramePr><p:cNvPr id=\"81\" name=\"새 표\"/><p:cNvGraphicFramePr/><p:nvPr/></p:nvGraphicFramePr><p:xfrm><a:off x=\"3000000\" y=\"2000000\"/><a:ext cx=\"6000000\" cy=\"1600000\"/></p:xfrm><a:graphic><a:graphicData uri=\"http://schemas.openxmlformats.org/drawingml/2006/table\">" +
        $"<a:tbl><a:tblPr/><a:tblGrid>{string.Concat(rows[0].Select(_ => $"<a:gridCol w=\"{6_000_000 / rows[0].Length}\"/>"))}</a:tblGrid>{string.Concat(rows.Select(r => $"<a:tr h=\"800000\">{string.Concat(r)}</a:tr>"))}</a:tbl></a:graphicData></a:graphic></p:graphicFrame>";

    public const string Wide = " gridSpan=\"2\"", Covered = " hMerge=\"1\"", High = " rowSpan=\"2\"", Under = " vMerge=\"1\"";

    // --- charts ---

    public static string Sign(string bullet) => $"<a:pPr marL=\"2000000\" indent=\"-2000000\">{bullet}</a:pPr>";
    public static string Letters(string sign) => $"<a:buFont typeface=\"맑은 고딕\"/><a:buChar char=\"{sign}\"/>";

    /// <summary>A chart with a drawing of its own on it, which holds <paramref name="inside"/> and, if so said, a second chart.</summary>
    public static byte[] WithShapes(byte[] church, string inside = "", bool nested = false) => DesignDecks.Edit(HiddenDrafts.Chart(church), d =>
    {
        var chart = (ChartPart)d.Slide(3).GetPartById("rIdC");
        var shapes = chart.AddNewPart<ChartDrawingPart>("rIdU");
        static string Anchor(string inner) => $"<cdr:relSizeAnchor xmlns:cdr=\"http://schemas.openxmlformats.org/drawingml/2006/chartDrawing\"><cdr:from><cdr:x>0.2</cdr:x><cdr:y>0.1</cdr:y></cdr:from><cdr:to><cdr:x>0.9</cdr:x><cdr:y>0.6</cdr:y></cdr:to>{inner}</cdr:relSizeAnchor>";
        if (nested)
        {
            var second = shapes.AddNewPart<ChartPart>("rIdN");
            second.ChartSpace = new(chart.ChartSpace!.OuterXml);
            inside += Anchor($"<cdr:graphicFrame macro=\"\"><cdr:nvGraphicFramePr><cdr:cNvPr id=\"5\" name=\"속\"/><cdr:cNvGraphicFramePr/></cdr:nvGraphicFramePr><cdr:xfrm><a:off x=\"1000000\" y=\"300000\"/><a:ext cx=\"4000000\" cy=\"1500000\"/></cdr:xfrm><a:graphic><a:graphicData uri=\"{ChartSpace}\"><c:chart r:id=\"rIdN\"/></a:graphicData></a:graphic></cdr:graphicFrame>");
        }
        shapes.UserShapes = new($"<c:userShapes xmlns:c=\"{ChartSpace}\" xmlns:a=\"{Main}\" xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\">{inside}</c:userShapes>");
        chart.ChartSpace!.Append(new DocumentFormat.OpenXml.Drawing.Charts.UserShapesReference { Id = "rIdU" });
    });

    public static string Drawn(string colour) => "<cdr:relSizeAnchor xmlns:cdr=\"http://schemas.openxmlformats.org/drawingml/2006/chartDrawing\"><cdr:from><cdr:x>0.1</cdr:x><cdr:y>0.1</cdr:y></cdr:from><cdr:to><cdr:x>0.4</cdr:x><cdr:y>0.4</cdr:y></cdr:to>" +
        $"<cdr:sp macro=\"\" textlink=\"\"><cdr:nvSpPr><cdr:cNvPr id=\"2\" name=\"칸\"/><cdr:cNvSpPr/></cdr:nvSpPr><cdr:spPr><a:xfrm><a:off x=\"0\" y=\"0\"/><a:ext cx=\"900000\" cy=\"900000\"/></a:xfrm><a:prstGeom prst=\"rect\"><a:avLst/></a:prstGeom><a:solidFill><a:srgbClr val=\"{colour}\"/></a:solidFill></cdr:spPr></cdr:sp></cdr:relSizeAnchor>";

    /// <summary>The drafts of A1, A2 and A3 with what the refusal says.</summary>
    public static Dictionary<string, (byte[] From, byte[] Draft, string Said)> OtherWords(byte[] church)
    {
        const string art = "the SmartArt's content or layout changed; only its look may change", covered = "is covered by a merge of table cells in the draft and was shown", free = "was covered by a merge of table cells and is shown in the draft";
        byte[] drawn = Two(church, drawing: true), bare = Two(church, drawing: false), chart = HiddenDrafts.Chart(church);
        (byte[], byte[], string) Tables(string from, string draft, string said) => (HiddenDrafts.InTree(church, from), HiddenDrafts.InTree(church, draft), said);
        string open = Table([Cell("하나"), Cell("둘")]), merged = Table([Cell("하나", Wide), Cell("둘", Covered)]);
        static string Prompt(string x) => Point(x, 12, "phldr=\"1\" phldrT=\"[글]\"");
        return new()
        {
            ["S5 the layout draws one point only"] = (bare, Layout(bare, OneOnly), art),
            ["S6 the same with a stored drawing"] = (drawn, Layout(drawn, OneOnly), art),
            ["Q2 a point's words made a prompt"] = (bare, Data(bare, Prompt), art),
            ["Q1 the same with a stored drawing"] = (drawn, Data(drawn, Prompt), art),
            ["M1 two cells merged"] = Tables(open, merged, $"(\"둘\") {covered}"),
            ["M2 a merge taken away"] = Tables(merged, open, $"(\"둘\") {free}"),
            ["Q5 a merge moved to another row"] = Tables(Table([Cell("하나", Wide), Cell("숨은 글", Covered)], [Cell("셋"), Cell("보이는 글")]), Table([Cell("하나"), Cell("숨은 글")], [Cell("셋", Wide), Cell("보이는 글", Covered)]), $"(\"숨은 글\") {free}"),
            ["M6 a span without the marks"] = Tables(open, Table([Cell("하나", Wide), Cell("둘")]), $"(\"둘\") {covered}"),
            ["M7 the span taken away and the mark left"] = Tables(merged, Table([Cell("하나"), Cell("둘", Covered)]), $"(\"둘\") {free}"),
            ["M8 a rowSpan without the marks"] = Tables(Table([Cell("하나"), Cell("1")], [Cell("둘"), Cell("2")]), Table([Cell("하나", High), Cell("1")], [Cell("둘"), Cell("2")]), $"(\"둘\") {covered}"),
            ["C2 a bullet of letters in a chart's title"] = (chart, HiddenDrafts.InChart(chart, x => x.Replace("<a:p><a:r>", $"<a:p>{Sign(Letters("새글"))}<a:r>")), "not the same bullets of letters or digits"),
            ["C8 a chart in a chart's drawing"] = (WithShapes(church), WithShapes(church, nested: true), "the content of a chart changed")
        };
    }
}

public sealed partial class DesignTests
{
    private const string OtherArt = "the SmartArt's content or layout changed; only its look may change", AfterApply = "change it in PowerPoint, in the deck before design_draft or after design_apply";

    public static TheoryData<string> RuledKinds => [.. new[] { "S5", "S6", "Q1", "Q2", "M1", "M2", "Q5", "M6", "M7", "M8", "C2", "C8" }];

    [Theory]
    [MemberData(nameof(RuledKinds))]
    public void WordsThatComeOrGoByTheRulesOutsideThemAreRefused(string kind)
    {
        var (from, draft, said) = RuledDrafts.OtherWords(original).Single(k => k.Key.StartsWith(kind, StringComparison.Ordinal)).Value;
        string message = Refusal(from, draft);
        Assert.StartsWith("Slide 3", message);
        Assert.Contains(said, message);
        Assert.Contains(Rule, message);
        Assert.Contains(Rule, Refusal(draft, from));
        Assert.Empty(Told(from, DesignDecks.Redesigned(from)));
        Assert.Empty(Told(draft, DesignDecks.Redesigned(draft))); // a deck that is so already may be redesigned
    }

    // --- A1: of a SmartArt only the look may change ---

    // The points: whatever says which are drawn, where and in what shape.
    [Theory]
    [InlineData("cut loose")]
    [InlineData("sibTrans")]
    [InlineData("scaled")]
    [InlineData("connection")]
    [InlineData("model")]
    [InlineData("moved")]
    [InlineData("style label")]
    [InlineData("alternative text")]
    [InlineData("bullet")]
    public void WhatASmartArtHoldsStays(string kind)
    {
        byte[] art = RuledDrafts.Two(original, drawing: false);
        byte[] draft = RuledDrafts.Data(art, x => kind switch
        {
            "cut loose" => Regex.Replace(x, $"<dgm:cxn modelId=\"{Regex.Escape(RuledDrafts.Id(13))}\"[^>]*/>", ""),
            "sibTrans" => x.Replace($"<dgm:pt modelId=\"{RuledDrafts.Id(12)}\"", $"<dgm:pt modelId=\"{RuledDrafts.Id(12)}\" type=\"sibTrans\""),
            "scaled" => x.Replace("presStyleIdx=\"0\" presStyleCnt=\"1\"", "presStyleIdx=\"0\" presStyleCnt=\"1\" custScaleX=\"1\""),
            "connection" => x.Replace("type=\"presOf\"", "type=\"presParOf\""),
            "model" => x.Replace("loTypeId=\"urn:microsoft.com/office/officeart/2005/8/layout/default\"", "loTypeId=\"urn:microsoft.com/office/officeart/2005/8/layout/process1\""),
            "moved" => x.Replace("presStyleIdx=\"0\"", "presStyleIdx=\"0\" custLinFactX=\"500000\""),
            "style label" => x.Replace("presStyleLbl=\"node1\"", "presStyleLbl=\"revTx\""),
            "alternative text" => RuledDrafts.Point(x, 12, "phldrT=\"[글]\""),
            _ => new Regex("<a:p><a:r>").Replace(x, $"<a:p>{RuledDrafts.Sign("<a:buChar char=\"•\"/>")}<a:r>", 1)
        });
        string message = Refusal(art, draft);
        Assert.Contains($"Slide 3: {OtherArt}", message);
        Assert.Contains("Change the layout in PowerPoint before design_draft or after design_apply", message);
        Assert.Contains(OtherArt, Refusal(draft, art));
    }

    [Theory]
    [InlineData("<dgm:alg type=\"snake\"/>", "<dgm:alg type=\"lin\"/>")]
    [InlineData("<dgm:desc val=\"\"/>", "<dgm:desc val=\"새\"/>")]
    [InlineData("uniqueId=\"urn:microsoft.com/office/officeart/2005/8/layout/default\"", "uniqueId=\"urn:microsoft.com/office/officeart/2005/8/layout/process1\"")]
    public void TheLayoutOfASmartArtStays(string old, string now)
    {
        byte[] art = RuledDrafts.Layout(RuledDrafts.Two(original, drawing: true), x => x.Replace(" />", "/>") + "<!-- -->");
        Assert.Contains(OtherArt, Refusal(art, RuledDrafts.Layout(art, x => x.Replace(old, now))));
        Assert.Empty(Told(art, RuledDrafts.Layout(art, x => x.Replace("<!-- -->", "").Replace("><", ">\n<"))));
    }

    // The colours and the style, the shapes' fills, the format of the letters (and runs split otherwise), all told with one line.
    [Theory]
    [InlineData("<dgm:colorsDef ", "<a:schemeClr val=\"accent1\"/>", "<a:srgbClr val=\"C00000\"/>")]
    [InlineData("<dgm:styleDef ", "<a:fillRef idx=\"1\">", "<a:fillRef idx=\"3\">")]
    [InlineData("<dgm:dataModel ", "<dgm:spPr/>", "<dgm:spPr><a:solidFill><a:srgbClr val=\"C00000\"/></a:solidFill></dgm:spPr>")]
    [InlineData("<dgm:dataModel ", "simple1\" qsCatId=\"simple\" csTypeId=\"urn:microsoft.com/office/officeart/2005/8/colors/accent1_2\" csCatId=\"accent1\"", "3d1\" qsCatId=\"3D\" csTypeId=\"urn:microsoft.com/office/officeart/2005/8/colors/accent2_1\" csCatId=\"accent2\"")]
    [InlineData("<dgm:dataModel ", "<a:r><a:rPr lang=\"ko-KR\"/><a:t>원래 글</a:t></a:r>", "<a:pPr algn=\"l\"/><a:r><a:rPr lang=\"ko-KR\" sz=\"2400\" b=\"1\"/><a:t>원래</a:t></a:r><a:r><a:t> 글</a:t></a:r>")]
    [InlineData("<dgm:dataModel ", "<dgm:bg/>", "<dgm:bg><a:solidFill><a:srgbClr val=\"C00000\"/></a:solidFill></dgm:bg>")]
    [InlineData("<dgm:dataModel ", "<dgm:whole/>", "<dgm:whole><a:ln w=\"9525\"/></dgm:whole>")]
    [InlineData("<dgm:dataModel ", "presStyleLbl=\"node1\"", "custT=\"1\" presStyleLbl=\"node1\"")]
    [InlineData("<dsp:drawing ", "FFFF00", "102040")]
    public void TheLookOfASmartArtMayChange(string holds, string old, string now)
    {
        byte[] art = RawDrafts.Part(RuledDrafts.Two(original, drawing: true), holds, x => x.Replace(" />", "/>") + "<!-- -->");
        byte[] draft = RawDrafts.Part(art, holds, x => x.Replace(old, now));
        Assert.Equal([SmartArtLook], Told(art, draft));
        Assert.Equal([SmartArtLook], Told(draft, art));
    }

    // Letters inside what counts as look are never look.
    [Fact]
    public void LettersInTheLookOfASmartArtAreRefused()
    {
        byte[] art = RuledDrafts.Two(original, drawing: false);
        Assert.Contains(Rule, Refusal(art, RuledDrafts.Data(art, x => new Regex("<a:lstStyle ?/>").Replace(x, "<a:lstStyle><a:t>새 글</a:t></a:lstStyle>", 1))));
    }

    // What PowerPoint adds when it saves a SmartArt of another program for the first time, as measured (r5): in that form only, and only to a deck that has none of it.
    private static byte[] FirstSave(byte[] art, string kind = "")
    {
        const string name = "urn:microsoft.com/office/officeart/2005/8/layout/default", empty = "<dgm:dataModel><dgm:ptLst/><dgm:bg/><dgm:whole/></dgm:dataModel>";
        string Sample(string of, string inside = empty, string on = "1") => $"<dgm:{of} useDef=\"{on}\">{inside}</dgm:{of}>";
        string samples = Sample("sampData", on: kind == "sample not empty" ? "0" : "1", inside: kind == "sample with a point" ? empty.Replace("<dgm:ptLst/>", "<dgm:ptLst><dgm:pt modelId=\"0\" type=\"doc\"/></dgm:ptLst>") : empty) + Sample("styleData") + Sample("clrData");
        art = RuledDrafts.Layout(art, x => x.Replace($"uniqueId=\"{name}\"", $"uniqueId=\"{name}{(kind == "another name" ? "2" : "#1")}\"").Replace("</dgm:catLst>", "</dgm:catLst>" + samples));
        return RuledDrafts.Data(art, x =>
        {
            string Way(int id, string type, string more = "", string set = "") => $"<dgm:pt modelId=\"{RuledDrafts.Id(id)}\" type=\"{type}\" cxnId=\"{RuledDrafts.Id(kind == "another connection" && id == 21 ? 13 : 3)}\"><dgm:prSet{set}/><dgm:spPr/>{more}</dgm:pt>";
            string ways = Way(21, "parTrans", kind == "way with an empty text" ? "<dgm:t><a:bodyPr/></dgm:t>" : kind == "way with words" ? "<dgm:t><a:bodyPr/><a:p><a:r><a:t>글</a:t></a:r></a:p></dgm:t>" : "", kind == "way with a set" ? " phldrT=\"[글]\"" : "") + (kind == "way of a node" ? Way(22, "node") : Way(22, "sibTrans"));
            x = x.Replace($"loTypeId=\"{name}\"", $"loTypeId=\"{name}#1\"").Replace($"presId=\"{name}\"", $"presId=\"{name}#1\"").Replace("</dgm:ptLst>", ways + "</dgm:ptLst>").Replace("presStyleIdx=\"0\" presStyleCnt=\"1\"", "presStyleIdx=\"1\" presStyleCnt=\"2\"");
            x = new Regex($"(<dgm:cxn modelId=\"{Regex.Escape(RuledDrafts.Id(3))}\"[^>]*?) ?/>").Replace(x, $"$1 parTransId=\"{RuledDrafts.Id(21)}\" sibTransId=\"{RuledDrafts.Id(kind == "way nobody names" ? 29 : 22)}\"/>");
            var connections = Regex.Matches(x, "<dgm:cxn .*?/>").Select(m => m.Value).ToList();
            return Regex.Replace(x, "<dgm:cxnLst>.*?</dgm:cxnLst>", $"<dgm:cxnLst>{string.Concat(Enumerable.Reverse(connections))}</dgm:cxnLst>");
        });
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void WhatPowerPointAddsAtItsFirstSaveOfASmartArtIsTaken(bool drawing)
    {
        byte[] art = RuledDrafts.Two(original, drawing), saved = FirstSave(art);
        Assert.Equal([SmartArtLook], Told(art, saved));
        Assert.Contains(OtherArt, Refusal(saved, art)); // only that way round
        byte[] named = RuledDrafts.Layout(art, x => x.Replace("default\"", "default#1\""));
        Assert.Contains(OtherArt, Refusal(named, RuledDrafts.Layout(named, x => x.Replace("</dgm:catLst>", "</dgm:catLst><dgm:styleData useDef=\"1\"><dgm:dataModel><dgm:ptLst/><dgm:bg/><dgm:whole/></dgm:dataModel></dgm:styleData>")))); // and once
    }

    // Each sign alone says that PowerPoint saved it before: its name, its samples, its ways.
    [Theory]
    [InlineData("samples")]
    [InlineData("ways")]
    public void WhatWasSavedOnceIsNotSavedForTheFirstTime(string sign)
    {
        byte[] art = RuledDrafts.Two(original, drawing: false), saved = FirstSave(art);
        byte[] deck = RuledDrafts.Layout(RuledDrafts.Data(saved, x => x.Replace("default#1", "default")), x => x.Replace("default#1", "default"));
        deck = sign == "samples" ? RuledDrafts.Data(deck, x => Regex.Replace(Regex.Replace(x, "<dgm:pt [^>]*cxnId=.*?</dgm:pt>", ""), " (parTransId|sibTransId)=\"[^\"]*\"", ""))
            : RuledDrafts.Layout(deck, x => Regex.Replace(x, "<dgm:(sampData|styleData|clrData) .*?</dgm:\\1>", ""));
        Assert.Contains(OtherArt, Refusal(deck, saved));
        Assert.Empty(Told(deck, DesignDecks.Redesigned(deck)));
    }

    [Theory]
    [InlineData("sample not empty")]
    [InlineData("sample with a point")]
    [InlineData("another name")]
    [InlineData("another connection")]
    [InlineData("way with words")]
    [InlineData("way with an empty text")]
    [InlineData("another attribute of the layout")]
    [InlineData("way with a set")]
    [InlineData("way of a node")]
    [InlineData("way nobody names")]
    [InlineData("one point drawn")]
    [InlineData("a point's words a prompt")]
    [InlineData("cut loose")]
    public void WhatOnlyLooksLikeAFirstSaveIsRefused(string kind)
    {
        byte[] art = RuledDrafts.Two(original, drawing: false), draft = FirstSave(art, kind);
        draft = kind switch
        {
            "another attribute of the layout" => RuledDrafts.Layout(draft, x => x.Replace(" uniqueId=", " minVer=\"http://schemas.openxmlformats.org/drawingml/2006/diagram\" uniqueId=")),
            "one point drawn" => RuledDrafts.Layout(draft, RuledDrafts.OneOnly),
            "a point's words a prompt" => RuledDrafts.Data(draft, x => RuledDrafts.Point(x, 12, "phldr=\"1\"")),
            "cut loose" => RuledDrafts.Data(draft, x => Regex.Replace(x, $"<dgm:cxn modelId=\"{Regex.Escape(RuledDrafts.Id(13))}\"[^>]*/>", "")),
            _ => draft
        };
        Assert.Contains(Rule, Refusal(art, draft));
    }

    // Of two with the same words, one hidden: the layouts change over, and the words that are shown are other ones.
    [Fact]
    public void AHiddenAndAShownSmartArtDoNotChangeOver()
    {
        byte[] With(string hidden, string shown) => DesignDecks.Edit(RuledDrafts.Two(original, drawing: false), d =>
        {
            var one = d.Slide(3).AddNewPart<DiagramLayoutDefinitionPart>("rIdOne");
            one.LayoutDefinition = new(RuledDrafts.OneOnly(((DiagramLayoutDefinitionPart)d.Slide(3).GetPartById("rIdLo")).LayoutDefinition!.OuterXml));
            var frame = d.Tree(3).Descendants<P.GraphicFrame>().Single();
            P.GraphicFrame Named(string layout) => new(frame.OuterXml.Replace("r:lo=\"rIdLo\"", $"r:lo=\"{layout}\""));
            var (first, second) = (Named(hidden), Named(shown));
            first.NonVisualGraphicFrameProperties!.NonVisualDrawingProperties!.Hidden = true;
            second.NonVisualGraphicFrameProperties!.NonVisualDrawingProperties!.Id = 41;
            frame.InsertAfterSelf(second);
            frame.InsertAfterSelf(first);
            frame.Remove();
        });
        Assert.Contains(OtherArt, Refusal(With("rIdOne", "rIdLo"), With("rIdLo", "rIdOne")));
        Assert.Empty(Told(With("rIdOne", "rIdLo"), DesignDecks.Redesigned(With("rIdOne", "rIdLo"))));
    }

    // Also where a layout or master holds the SmartArt, and hidden or shown as every other thing.
    [Fact]
    public void ASmartArtOfTheLayoutStaysToo()
    {
        byte[] art = RuledDrafts.Two(original, drawing: true);
        byte[] shared = DesignDecks.Edit(art, d =>
        {
            var (slide, layout) = (d.Slide(3), d.Slide(3).SlideLayoutPart!);
            foreach (string id in new[] { "rIdDm", "rIdLo", "rIdQs", "rIdCs", "rIdDsp" }) layout.AddPart(slide.GetPartById(id), id);
            var frame = d.Tree(3).Descendants<P.GraphicFrame>().Single();
            frame.Remove();
            layout.SlideLayout!.CommonSlideData!.ShapeTree!.Append(frame);
            foreach (string id in new[] { "rIdDm", "rIdLo", "rIdQs", "rIdCs", "rIdDsp" }) slide.DeletePart(id);
        });
        Assert.StartsWith($"The layout of slide 1: {OtherArt}", Refusal(shared, RuledDrafts.Layout(shared, RuledDrafts.OneOnly)));
        Assert.Contains("[1] SmartArt '조직도' of the layout: its look changed; compare its pictures", Told(shared, RawDrafts.Part(shared, "<dgm:colorsDef ", x => x.Replace("accent1\"", "accent2\""))));
    }

    // --- A2: cells covered by a merge ---

    [Fact]
    public void WordsUnderAMergeAreAClassOfTheirOwn()
    {
        static string T(params string[][] rows) => RuledDrafts.Table(rows);
        static string C(string text, string merge = "") => RuledDrafts.Cell(text, merge);
        const string wide = RuledDrafts.Wide, covered = RuledDrafts.Covered, high = RuledDrafts.High, under = RuledDrafts.Under;
        byte[] With(string table) => HiddenDrafts.InTree(original, table);
        byte[] open = With(T([C("하나"), C("")], [C("둘"), C("")]));
        // merges that cover no word, of any size
        Assert.Empty(Told(open, With(T([C("하나", wide), C("", covered)], [C("둘"), C("")]))));
        Assert.Empty(Told(open, With(T([C("하나"), C("", high)], [C("둘"), C("", under)]))));
        // a covered word stays covered, by one merge or another
        byte[] side = With(T([C("하나", wide), C("둘", covered)], [C(""), C("")])), both = With(T([C("하나", wide + high), C("둘", covered + high)], [C("", wide + under), C("", covered + under)]));
        Assert.Empty(Told(side, both));
        Assert.Empty(Told(both, side));
        // the marks alone cover nothing in PowerPoint, and say something else; so does a span that begins under another
        byte[] marked = With(T([C("하나"), C("둘", covered)], [C(""), C("")])), unmarked = With(T([C("하나", wide), C("둘")], [C(""), C("")]));
        Assert.Empty(Told(side, unmarked));
        Assert.Contains("a table cell whose merge says something else: in the deck none, in the draft [marked as merged away", Refusal(With(T([C("하나"), C("둘")], [C(""), C("")])), marked));
        byte[] chain = With(T([C("하나", wide), C("둘", wide + covered), C("셋")])), none = With(T([C("하나", wide), C("둘", covered), C("셋")]));
        Assert.Contains("in a span that crosses another", Refusal(none, chain));
        Assert.Contains("in a span that crosses another", Refusal(chain, none));
        byte[] Beside(string merge) => With(T([C("하나"), C("둘", high), C("1")], [C("셋", merge), C("넷", under), C("2")]));
        Assert.Contains("in a span that crosses another", Refusal(Beside(""), Beside(" gridSpan=\"3\"")));
        Assert.Contains("is covered by a merge", Refusal(chain, With(T([C("하나", " gridSpan=\"2147483647\""), C("둘", wide + covered), C("셋")]))));
        // down as well as across
        byte[] down = With(T([C("하나", high), C("1")], [C("둘", under), C("2")])), free = With(T([C("하나"), C("1")], [C("둘"), C("2")]));
        Assert.Contains("is covered by a merge of table cells in the draft", Refusal(free, down));
        Assert.Contains("was covered by a merge of table cells", Refusal(down, free));
        Assert.Contains("marked as merged away", Refusal(free, With(T([C("하나"), C("1")], [C("둘", " vMerge=\"true\""), C("2")]))));
        Assert.Empty(Told(free, With(T([C("하나"), C("1")], [C("둘", " vMerge=\"0\""), C("2")]))));
        // (in a table of one column PowerPoint merges nothing downwards)
        byte[] column = With(T([C("하나")], [C("둘")]));
        Assert.Empty(Told(column, With(T([C("하나", high)], [C("둘")]))));
        Assert.Contains("[marked as merged away", Refusal(column, With(T([C("하나", high)], [C("둘", under)]))));
    }

    // --- A3: bullets, and what a chart draws itself ---

    private byte[] Bulleted(string where, string bullet)
    {
        string set = RuledDrafts.Sign(bullet);
        static string First(string x, string at, string old, string now) => x.IndexOf(old, x.LastIndexOf("<a:p>", x.IndexOf(at, StringComparison.Ordinal), StringComparison.Ordinal), StringComparison.Ordinal) is var i ? x[..i] + now + x[(i + old.Length)..] : x;
        string Paragraph(string x, string text) => First(x, text, "<a:p>", "<a:p>" + set);
        return where switch
        {
            "slide" => RawDrafts.Slide3(original, x => Paragraph(x, "맺음")),
            "table" => RawDrafts.Part(original, "유치부", x => Paragraph(x, "유치부")),
            "notes" => RawDrafts.Part(original, "사회자 준비", x => Paragraph(x, "사회자 준비")),
            "layout" => RawDrafts.Part(original, "산소망 예배", x => Paragraph(x, "산소망 예배")),
            "list style" => HiddenDrafts.InTree(original, HiddenDrafts.Sp(71, "첫째", 1_800_000).Replace("<a:lstStyle/>", $"<a:lstStyle><a:lvl1pPr>{bullet}</a:lvl1pPr></a:lstStyle>")),
            "master" => DesignDecks.Edit(original, d =>
            {
                BodyPlaceholder(d);
                (d.Master().TextStyles ??= new()).BodyStyle = new P.BodyStyle($"<p:bodyStyle xmlns:p=\"http://schemas.openxmlformats.org/presentationml/2006/main\" xmlns:a=\"http://schemas.openxmlformats.org/drawingml/2006/main\"><a:lvl1pPr>{bullet}</a:lvl1pPr></p:bodyStyle>");
            }),
            "drawing" => RawDrafts.Part(DesignTricks.SmartArt(original, "원래 글"), "<dsp:drawing ", x => Paragraph(x, "원래 글")),
            _ => HiddenDrafts.InChart(HiddenDrafts.Chart(original), x => Paragraph(x, "출석"))
        };
    }

    [Theory]
    [InlineData("slide")]
    [InlineData("table")]
    [InlineData("notes")]
    [InlineData("layout")]
    [InlineData("list style")]
    [InlineData("master")]
    [InlineData("drawing")]
    [InlineData("chart")]
    public void ABulletOfLettersIsRefusedWhereverItStands(string where)
    {
        byte[] plain = Bulleted(where, "<a:buChar char=\"•\"/>"), none = Bulleted(where, "<a:buNone/>");
        foreach (string sign in new[] { "새글", "l", "7", "①", "Ⅳ", "• a" })
        {
            byte[] letters = Bulleted(where, RuledDrafts.Letters(sign));
            foreach (var (from, draft) in new[] { (plain, letters), (none, letters), (letters, plain), (letters, none) })
            {
                string message = Refusal(from, draft);
                Assert.True(message.Contains(where is "layout" ? "산소망 예배" : $"[bullet \"{sign}\" at ", StringComparison.Ordinal) && message.Contains(Rule, StringComparison.Ordinal), $"{where} {sign}: {message}");
            }
            Assert.Empty(Told(letters, DesignDecks.Redesigned(letters)));
        }
    }

    // --- a bullet of a symbol font is a sign ---

    private static string In(string font, string sign = "ü", string more = "") => $"<a:buFont typeface=\"{font}\"{more}/><a:buChar char=\"{sign}\"/>";
    private const string Round = "<a:buFont typeface=\"Arial\"/><a:buChar char=\"•\"/>";

    [Theory]
    [InlineData("slide", "", "맺음")]
    [InlineData("table", "", "유치부")]
    [InlineData("notes", " in the notes", "사회자 준비")]
    [InlineData("layout", " in the layout", "산소망 예배")]
    [InlineData("list style", "", "첫째")]
    public void ABulletOfASymbolFontIsToldBothWays(string where, string there, string text)
    {
        foreach (var (font, sign) in new[] { ("Wingdings", "ü"), ("Wingdings", "Ø"), ("Wingdings", "q"), ("Wingdings", "§"), ("WINGDINGS", "v"), ("Wingdings 2", "P"), ("Wingdings 3", "a"), ("Webdings", "a") })
        {
            byte[] round = Bulleted(where, Round), none = Bulleted(where, "<a:buNone/>"), gallery = Bulleted(where, In(font, sign));
            string named = $"'{sign} ({(font == "WINGDINGS" ? "Wingdings" : font)})'";
            string Line(string was, string now) => $"] bullets changed: 1{there}, to or from a sign of a symbol font (text \"{text}\": {was} before, {now} now)";
            foreach (var (from, draft, line) in new[] { (round, gallery, Line("'•'", named)), (gallery, round, Line(named, "'•'")), (none, gallery, Line("none", named)), (gallery, none, Line(named, "none")) })
                Assert.All(Told(from, draft).DefaultIfEmpty(""), one => Assert.EndsWith(line, one));
            Assert.Empty(Told(gallery, DesignDecks.Redesigned(gallery)));
        }
    }

    [Fact]
    public void EveryChangedSymbolBulletCounts()
    {
        byte[] Three(string bullet) => HiddenDrafts.InTree(original, HiddenDrafts.Sp(71, "첫째", 1_800_000, after: HiddenDrafts.Line("둘째") + HiddenDrafts.Line("셋째")).Replace("<a:p>", $"<a:p>{RuledDrafts.Sign(bullet)}"));
        Assert.Contains("bullets changed: 3, ", Assert.Single(Told(Three(Round), Three(In("Wingdings")))));
        Assert.Contains("'ü (Wingdings)' before, 'ü (Webdings)' now", Assert.Single(Told(Three(In("Wingdings")), Three(In("Webdings")))));
        Assert.Contains("'§ (Wingdings)' before, '§' now", Assert.Single(Told(Three(In("Wingdings", "§")), Three(In("Arial", "§")))));
    }

    // Only the name of the font says it: in any other font the audience reads the letter.
    [Theory]
    [InlineData("Arial", "")]
    [InlineData("Arial", " panose=\"05000000000000000000\" pitchFamily=\"2\" charset=\"2\"")]
    [InlineData("Courier New", "")]
    [InlineData("+mn-lt", "")]
    [InlineData("Wingdings 4", "")]
    [InlineData("Segoe UI Symbol", "")]
    [InlineData("Symbol", "")] // (Greek letters, and digits as they are)
    [InlineData("Symbol", " charset=\"2\"")]
    public void ALetterInAnyOtherFontIsAWord(string font, string more)
    {
        byte[] letter = Bulleted("slide", In(font, "o", more)), sign = Bulleted("slide", In("Wingdings", "o"));
        foreach (var (from, draft) in new[] { (Bulleted("slide", Round), letter), (letter, Bulleted("slide", Round)), (sign, letter), (letter, sign) })
            Assert.Contains("[bullet \"o\"", Refusal(from, draft));
    }

    [Theory]
    [InlineData("<a:buFontTx/>")]
    [InlineData("")]
    public void ASymbolThatLosesItsFontIsALetter(string font)
    {
        foreach (string where in new[] { "slide", "table", "notes", "layout", "list style" })
        {
            string message = Refusal(Bulleted(where, In("Wingdings")), Bulleted(where, font + "<a:buChar char=\"ü\"/>"));
            Assert.Contains(where == "layout" ? "산소망 예배" : "none in the deck, [bullet \"ü\" at 0] in the draft", message);
        }
    }

    // Where the font comes from when the paragraph does not say: what PowerPoint was seen to do, and a word wherever that is not sure.
    [Fact]
    public void TheFontOfABulletIsInherited()
    {
        const string font = "<a:lvl1pPr><a:buFont typeface=\"Wingdings\"/></a:lvl1pPr>", main = "xmlns:p=\"http://schemas.openxmlformats.org/presentationml/2006/main\" xmlns:a=\"http://schemas.openxmlformats.org/drawingml/2006/main\"";
        static string Box(string bullet, string level, string style, string holder) => HiddenDrafts.Sp(71, "첫째", 1_800_000).Replace("<a:p>", $"<a:p><a:pPr{level}>{bullet}</a:pPr>").Replace("<a:lstStyle/>", $"<a:lstStyle>{style}</a:lstStyle>").Replace("<p:nvPr/>", $"<p:nvPr>{holder}</p:nvPr>");
        const string body = "<p:ph type=\"body\" idx=\"1\"/>", bare = "<a:buChar char=\"ü\"/>";
        byte[] Deck(string bullet, string from, string holder = body, string level = "", string layoutHolder = body) => DesignDecks.Edit(HiddenDrafts.InTree(original, Box(bullet, level, from == "shape" ? font : "", holder)), d =>
        {
            P.Shape Holder(string style) => new(DesignDecks.Rooted(Box("", "", style, layoutHolder)));
            if (layoutHolder.Length > 0) d.Slide(3).SlideLayoutPart!.SlideLayout!.CommonSlideData!.ShapeTree!.Append(Holder(from == "layout" ? font : ""));
            d.Master().CommonSlideData!.ShapeTree!.Append(Holder(from == "master" ? font : ""));
            if (from == "body") (d.Master().TextStyles ??= new()).BodyStyle = new P.BodyStyle($"<p:bodyStyle {main}>{font}</p:bodyStyle>");
            if (from == "other") (d.Master().TextStyles ??= new()).OtherStyle = new P.OtherStyle($"<p:otherStyle {main}>{font}</p:otherStyle>");
            if (from == "default") d.PresentationPart!.Presentation!.DefaultTextStyle = new P.DefaultTextStyle($"<p:defaultTextStyle {main}>{font}</p:defaultTextStyle>");
        });
        void Sign(string from, string holder = body) => Assert.Contains("'•' before, 'ü (Wingdings)' now", Assert.Single(Told(Deck(Round, from, holder), Deck(bare, from, holder))));
        void Word(string from, string holder = body, string level = "", string layoutHolder = body, string own = "") => Assert.Contains("[bullet \"ü\" at 0] in the draft", Refusal(Deck("<a:buNone/>", from, holder, level, layoutHolder), Deck(own + bare, from, holder, level, layoutHolder)));
        foreach (string from in new[] { "shape", "layout", "master", "body" })
        {
            Sign(from);
            Word(from, level: " lvl=\"1\"");       // another level says nothing
            Word(from, own: "<a:buFontTx/>");      // the paragraph says otherwise
            Word(from, own: "<a:buFont typeface=\"Arial\"/>");
        }
        Sign("shape", "");
        foreach (string from in new[] { "layout", "master", "body", "other", "default" }) Word(from, "");  // a text box takes none of the placeholders'; the default is not judged
        foreach (string from in new[] { "other", "default" }) Word(from);
        foreach (string from in new[] { "layout", "master", "body" })
        {
            Word(from, layoutHolder: "<p:ph type=\"title\" idx=\"1\"/>"); // its layout has another placeholder, or none, under this number
            Word(from, layoutHolder: "<p:ph type=\"body\" idx=\"2\"/>");
        }
    }

    // In a chart and a SmartArt no bullet changes, and no font that makes a sign of a letter or a letter of a sign.
    [Theory]
    [InlineData("chart")]
    [InlineData("drawing")]
    public void ASymbolBulletOfAChartOrSmartArtStays(string where)
    {
        byte[] sign = Bulleted(where, In("Wingdings"));
        foreach (byte[] other in new[] { Bulleted(where, Round), Bulleted(where, "<a:buNone/>"), Bulleted(where, In("Arial")), Bulleted(where, In("Webdings")) })
        {
            Assert.Contains("[bullet \"ü\" in Wingdings at ", Refusal(sign, other));
            Assert.Contains("[bullet \"ü\" in Wingdings at ", Refusal(other, sign));
        }
        Assert.Empty(Told(sign, DesignDecks.Redesigned(sign)));
    }

    // Signs, numbers and pictures: told on a slide, content in a chart.
    [Theory]
    [InlineData("<a:buChar char=\"•\"/>", "<a:buChar char=\"■\"/>")]
    [InlineData("<a:buChar char=\"•\"/>", "<a:buAutoNum type=\"arabicPeriod\"/>")]
    [InlineData("<a:buChar char=\"•\"/>", "<a:buNone/>")]
    public void ABulletOfSignsIsToldOnASlideAndStaysInAChart(string old, string now)
    {
        Assert.Contains("[3] bullet or number '•': ", Assert.Single(Told(Bulleted("slide", old), Bulleted("slide", now))));
        Assert.Contains("the content of a chart changed", Refusal(Bulleted("chart", old), Bulleted("chart", now)));
        Assert.Contains("the content of a chart changed", Refusal(Bulleted("chart", now), Bulleted("chart", old)));
        Assert.Equal([ChartLook], Told(Bulleted("chart", old), HiddenDrafts.InChart(Bulleted("chart", old), x => x.Replace("marL=\"2000000\"", "marL=\"900000\""))));
    }

    [Fact]
    public void AnotherLevelOfANumberedLineInAChartIsContent()
    {
        byte[] With(string level) => HiddenDrafts.InChart(HiddenDrafts.Chart(original), x => x.Replace("<a:p><a:r>", $"<a:p><a:pPr{level}><a:buAutoNum type=\"arabicPeriod\"/></a:pPr><a:r>"));
        Assert.Contains("the content of a chart changed", Refusal(With(""), With(" lvl=\"1\"")));
        Assert.Equal([ChartLook], Told(With(""), With(" lvl=\"0\"")));

        // and where the bullets stand in the list style: the paragraph's level, or that it has none
        byte[] Listed(string paragraph) => HiddenDrafts.InChart(HiddenDrafts.Chart(original), x => new Regex("<a:bodyPr ?/><a:p><a:r>").Replace(x, $"<a:bodyPr/><a:lstStyle><a:lvl1pPr><a:buAutoNum type=\"arabicPeriod\"/></a:lvl1pPr><a:lvl2pPr><a:buChar char=\"•\"/></a:lvl2pPr></a:lstStyle><a:p>{paragraph}<a:r>", 1));
        foreach (string other in new[] { "<a:pPr lvl=\"1\"/>", "<a:pPr><a:buNone/></a:pPr>" }) Assert.Contains("the content of a chart changed", Refusal(Listed(""), Listed(other)));
        Assert.Equal([ChartLook], Told(Listed(""), Listed("<a:pPr algn=\"l\"/>")));
    }

    [Fact]
    public void TheShapesAChartDrawsStay()
    {
        byte[] one = RuledDrafts.WithShapes(original, RuledDrafts.Drawn("FF0000")), other = RuledDrafts.WithShapes(original, RuledDrafts.Drawn("00FF00"));
        string message = Refusal(one, other);
        Assert.Contains("the shapes drawn in it", message);
        Assert.Contains(AfterApply, message);
        Assert.Contains("the content of a chart changed", Refusal(one, RuledDrafts.WithShapes(original)));
        byte[] nested = RuledDrafts.WithShapes(original, nested: true);
        // the chart inside: its look and its words
        byte[] Inside(string old, string now) => TestPackages.Change(nested, zip =>
        {
            string name = zip.Entries.Select(e => e.FullName).Where(n => n.EndsWith(".xml", StringComparison.Ordinal)).Single(n => TestPackages.Read(zip, n) is var x && x.Contains("<c:chartSpace ", StringComparison.Ordinal) && !x.Contains("<c:userShapes", StringComparison.Ordinal));
            TestPackages.Put(zip, name, TestPackages.Read(zip, name).Replace(old, now));
        });
        Assert.Contains("the content of a chart changed", Refusal(nested, Inside("출석", "결석")));
        Assert.Contains("the content of a chart changed", Refusal(nested, Inside("<c:chart>", "<c:style val=\"7\"/><c:chart>")));
        Assert.Empty(Told(nested, DesignDecks.Redesigned(nested)));
    }

    // [two mutations of the fourth review nothing noticed]

    [Fact]
    public void ThePlaceOfAPartOfAChartIsContent() // (a title or legend can be laid outside the chart)
    {
        byte[] chart = HiddenDrafts.InChart(HiddenDrafts.Chart(original), x => x.Replace(" />", "/>") + "<!-- -->");
        const string away = "<c:layout><c:manualLayout><c:xMode val=\"edge\"/><c:yMode val=\"edge\"/><c:x val=\"5\"/><c:y val=\"5\"/></c:manualLayout></c:layout>";
        Assert.Contains("first at ", Refusal(chart, HiddenDrafts.InChart(chart, x => x.Replace("<c:layout/>", away))));
        Assert.Contains("the content of a chart changed", Refusal(chart, HiddenDrafts.InChart(chart, x => x.Replace("</c:rich></c:tx>", "</c:rich></c:tx>" + away))));
    }

    [Fact]
    public void WordsInAnExtensionTheReaderKnowsStay()
    {
        // (the one extension the Open XML SDK reads a table in: of the locks of a connector)
        byte[] With(string word, string place = "") => HiddenDrafts.InTree(original, $"<p:cxnSp><p:nvCxnSpPr><p:cNvPr id=\"77\" name=\"선\"/><p:cNvCxnSpPr><a:cxnSpLocks><a:extLst><a:ext uri=\"{{11111111-2222-3333-4444-555555555555}}\"><a:graphic><a:graphicData uri=\"http://schemas.openxmlformats.org/drawingml/2006/table\"><a:tbl><a:tblPr/><a:tblGrid><a:gridCol w=\"1\"/></a:tblGrid><a:tr h=\"1\">{RuledDrafts.Cell(word)}</a:tr></a:tbl></a:graphicData></a:graphic></a:ext></a:extLst></a:cxnSpLocks></p:cNvCxnSpPr><p:nvPr/></p:nvCxnSpPr><p:spPr>{place}</p:spPr></p:cxnSp>");
        string message = Refusal(With("숨은 말"), With("다른 말"));
        Assert.Contains("the draft has text the deck does not have: \"다른 말\"", message);
        Assert.Contains("text of the deck is not in the draft: \"숨은 말\"", Refusal(With("숨은 말"), With("")));
        Assert.Empty(Told(With("숨은 말"), DesignDecks.Redesigned(With("숨은 말"))));
    }

    // --- N1, (e) ---

    [Theory]
    [InlineData("<dsp:drawing ", "<a:solidFill><a:srgbClr val=\"000000\"/></a:solidFill>", "<a:noFill/>")] // U4: letters one can see through
    [InlineData("<dsp:drawing ", "<a:off x=\"0\" y=\"0\"/>", "<a:off x=\"30000000\" y=\"0\"/>")] // U6: out of sight
    [InlineData("<dsp:drawing ", "sz=\"4400\"", "sz=\"4400\" strike=\"sngStrike\"")] // U5
    public void WhatHidesTheWordsOfASmartArtByItsLookIsTold(string holds, string old, string now)
    {
        byte[] art = RawDrafts.Part(DesignTricks.SmartArt(original, "원래 글"), holds, x => x.Replace(" />", "/>") + "<!-- -->");
        Assert.Equal([SmartArtLook], Told(art, RawDrafts.Part(art, holds, x => x.Replace(old, now))));
    }

    [Fact]
    public void ARefusalSaysHowToGoOn()
    {
        byte[] chart = HiddenDrafts.Chart(original);
        string bar = Refusal(chart, HiddenDrafts.InChart(chart, x => new Regex("<c:dLbls>").Replace(x, "<c:dPt><c:idx val=\"0\"/><c:spPr><a:solidFill><a:srgbClr val=\"FFC000\"/></a:solidFill></c:spPr></c:dPt><c:dLbls>", 1)));
        Assert.Contains("One bar in its own colour", bar);
        Assert.Contains(AfterApply, bar);
        Assert.Contains(AfterApply, Refusal(original, DesignDecks.Edit(original, d => d.Layout().Descendants<A.Text>().Single().Text = "다른 교회")));
        Assert.Contains(AfterApply, Refusal(original, DesignDecks.Edit(original, d => d.Layout().Descendants<P.Shape>().Single().Remove())));
        Assert.Contains(AfterApply, Refusal(original, DesignDecks.Edit(original, d => d.Layout().Descendants<P.NonVisualDrawingProperties>().Last().Hidden = true)));
        Assert.Contains(AfterApply, Refusal(original, DesignDecks.Edit(original, d => d.Master().CommonSlideData!.ShapeTree!.Append(DesignTricks.Box(96, "새 글", "새로 더한 글")))));
    }

    // --- B1, B2, B3 ---

    private static byte[] Title(byte[] chart, int runs) => HiddenDrafts.InChart(chart, x => x.Replace("<a:r><a:t>출석</a:t></a:r>", string.Concat(Enumerable.Range(0, runs).Select(i => $"<a:r><a:t>{i % 977}</a:t></a:r>"))));

    [Fact]
    public void MoreRunsOrLettersThanAnyDeckHasAreRefusedInWords()
    {
        byte[] chart = HiddenDrafts.Chart(original), many = Title(chart, 100_001);
        Assert.Matches(@"^The deck is not taken: /ppt/\S+ has more than 100000 runs of text", Refusal(many, DesignDecks.Redesigned(original)));
        Assert.StartsWith("The draft is not taken: ", Refusal(chart, many));
        // (letters of all parts together)
        static string Any(int letters) { var bytes = new byte[letters / 2 + 1]; new Random(1).NextBytes(bytes); return Convert.ToHexString(bytes)[..letters]; }
        byte[] Long(int letters) => RawDrafts.Slide3(RawDrafts.Part(original, "사회자 준비", x => x.Replace("사회자 준비", Any(2_500_000))), x => x.Replace("맺음", Any(letters)));
        Assert.StartsWith("The deck is not taken: its words have more than 5000000 letters", Refusal(Long(2_500_001), DesignDecks.Redesigned(original)));
        byte[] near = Long(2_490_000);
        Assert.Empty(Told(near, DesignDecks.Edit(near, d => d.Letters().Bold = true)));
    }

    [Fact]
    public void AChainOfPartsWithEscapedNamesIsRefusedToo()
    {
        byte[] Named(int parts, string name) => TestPackages.Change(HiddenDrafts.Chain(original, parts), zip =>
        {
            foreach (string part in zip.Entries.Select(e => e.FullName).Where(n => n.StartsWith("c/", StringComparison.Ordinal)).ToList())
            {
                string text = TestPackages.Read(zip, part);
                zip.GetEntry(part)!.Delete();
                using var writer = new StreamWriter(zip.CreateEntry(part.Replace("/p", "/" + name)).Open());
                writer.Write(text.Replace("Target=\"p", "Target=\"/c/x/../" + name));
            }
            const string root = "ppt/_rels/presentation.xml.rels";
            TestPackages.Put(zip, root, TestPackages.Read(zip, root).Replace("/c/p", "/c/" + name));
        });
        Assert.StartsWith("The draft is not taken: its parts name one another over more than 256 steps", Refusal(original, Named(4_900, "p%20")));
        Assert.StartsWith("The draft is not taken: its parts name one another over more than 256 steps", Refusal(original, Named(300, "P%C3%A9")));
        Assert.Empty(Told(Named(200, "p%20"), DesignDecks.Redesigned(Named(200, "p%20"))));
    }

    // Memory and processor time are a process's: this test starts itself again in one of its own, which writes what it measured.
    [Fact]
    public async Task AHeavyFileTakesNeitherTheMemoryNorTheProcessor()
    {
        const string variable = "AXICULTUS_TEST_HEAVY";
        if (Environment.GetEnvironmentVariable(variable) is { Length: > 0 } to)
        {
            File.WriteAllLines(to, Heavy());
            return;
        }
        string answer = own.File("measured.txt");
        var start = new ProcessStartInfo("dotnet") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (string argument in new[] { "test", typeof(DesignTests).Assembly.Location, "--filter", $"FullyQualifiedName={typeof(DesignTests).FullName}.{nameof(AHeavyFileTakesNeitherTheMemoryNorTheProcessor)}" }) start.ArgumentList.Add(argument);
        start.Environment[variable] = answer;
        using var child = Process.Start(start)!;
        var (output, errors) = (child.StandardOutput.ReadToEndAsync(), child.StandardError.ReadToEndAsync());
        using var minutes = new CancellationTokenSource(TimeSpan.FromMinutes(5));
        try { await child.WaitForExitAsync(minutes.Token); }
        catch (OperationCanceledException) { child.Kill(entireProcessTree: true); }
        Assert.True(File.Exists(answer), await output + await errors);
        var said = File.ReadAllLines(answer).Select(l => l.Split('\t')).ToDictionary(l => l[0], l => l[1]);
        double Number(string name) => double.Parse(said[name], CultureInfo.InvariantCulture);
        Assert.Contains("more than 100000 runs", said["200,000 runs"]);
        Assert.StartsWith("taken", said["99,000 runs"]);
        Assert.InRange(Number("peak MB"), 1, 1000);
        foreach (string slow in new[] { "pictures under panels", "points of a chart" })
        {
            Assert.Contains("too large to compare", said[slow]);
            Assert.InRange(Number(slow + ", processor s"), 0, 0.5);
        }
    }

    private IEnumerable<string> Heavy()
    {
        string Compared(byte[] from, TimeSpan? limit = null)
        {
            File.WriteAllBytes(own.File("a.pptx"), from);
            File.WriteAllBytes(own.File("b.pptx"), DesignDecks.Edit(from, d => d.Letters().Bold = true));
            try { return "taken " + DesignDraft.Compare(own.File("a.pptx"), own.File("b.pptx"), _ => true, long.MaxValue, limit).Slides.Count; }
            catch (McpException ex) { return ex.Message; }
        }
        byte[] chart = HiddenDrafts.Chart(original);
        yield return $"200,000 runs\t{Compared(Title(chart, 200_000))}";
        yield return $"99,000 runs\t{Compared(Title(chart, 99_000))}";
        yield return string.Create(CultureInfo.InvariantCulture, $"peak MB\t{Process.GetCurrentProcess().PeakWorkingSet64 >> 20}");

        // 1,000 pictures under as many panels, and a chart of 300,000 points on a line each: more than a second's work.
        string Picture(int i) => $"<p:pic><p:nvPicPr><p:cNvPr id=\"{1000 + i}\" name=\"g{i}\"/><p:cNvPicPr/><p:nvPr/></p:nvPicPr><p:blipFill><a:blip r:embed=\"rIdQ\"/><a:stretch><a:fillRect/></a:stretch></p:blipFill><p:spPr><a:xfrm><a:off x=\"{1000 * (i % 97)}\" y=\"{1000 * (i % 89)}\"/><a:ext cx=\"8000000\" cy=\"5000000\"/></a:xfrm><a:prstGeom prst=\"rect\"><a:avLst/></a:prstGeom></p:spPr></p:pic>";
        string Panel(int i) => $"<p:sp><p:nvSpPr><p:cNvPr id=\"{100_000 + i}\" name=\"p{i}\"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr><p:spPr><a:xfrm><a:off x=\"{700 * i}\" y=\"{900 * (i * 7 % 1000)}\"/><a:ext cx=\"3000000\" cy=\"40000\"/></a:xfrm><a:prstGeom prst=\"rect\"><a:avLst/></a:prstGeom><a:solidFill><a:srgbClr val=\"102040\"/></a:solidFill></p:spPr></p:sp>";
        byte[] panels = HiddenDrafts.InTree(DesignDecks.Edit(original, d => { using var data = new MemoryStream(DesignDecks.Png(Colors.Red)); d.Slide(3).AddNewPart<ImagePart>("image/png", "rIdQ").FeedData(data); }),
            string.Concat(Enumerable.Range(0, 1000).Select(Picture)) + string.Concat(Enumerable.Range(0, 1000).Select(Panel)));
        byte[] points = HiddenDrafts.InChart(chart, x =>
        {
            var many = new StringBuilder("<c:ptCount val=\"300000\"/>");
            for (int i = 0; i < 300_000; i++) many.Append(CultureInfo.InvariantCulture, $"\n   <c:pt idx=\"{i}\"><c:v>{i * 7919L % 100_003}</c:v></c:pt>");
            return Regex.Replace(x, "<c:ptCount val=\"2\" ?/><c:pt idx=\"0\"><c:v>60</c:v></c:pt><c:pt idx=\"1\"><c:v>40</c:v></c:pt>", many.ToString());
        });
        foreach (var (name, deck) in new[] { ("pictures under panels", panels), ("points of a chart", points) })
        {
            yield return $"{name}\t{Compared(deck, TimeSpan.FromSeconds(3))}";
            Thread.Sleep(2000);
            var before = Process.GetCurrentProcess().TotalProcessorTime;
            Thread.Sleep(3000);
            yield return string.Create(CultureInfo.InvariantCulture, $"{name}, processor s\t{(Process.GetCurrentProcess().TotalProcessorTime - before).TotalSeconds:0.00}");
        }
    }
}

public partial class DesignPowerPointTests
{
    // PowerPoint's own bullets in place of the round one: taken and told. With another font the same characters are letters, and the draft is refused.
    [PowerPointFact]
    public void PowerPointShowsSignsForTheBulletsThatAreToldAndLettersForTheRefused()
    {
        using var folder = new TempFolder();
        string? keep = Environment.GetEnvironmentVariable("AXICULTUS_KEEP_PICTURES");
        byte[] church = DesignDecks.Church(folder.File("1부.pptx"));
        byte[] Deck(Func<string, string> bullet) => HiddenDrafts.InTree(church, HiddenDrafts.Sp(71, "하나", 1_800_000).Replace(HiddenDrafts.Line("하나"),
            string.Concat("§qvØüln".Select(c => HiddenDrafts.Line("글").Replace("4800", "2400").Replace("<a:p>", $"<a:p>{RuledDrafts.Sign(bullet(c.ToString()))}")))));
        byte[] Shown(byte[] deck, string name)
        {
            var drawn = new Dictionary<int, byte[]>();
            PptxPicturePowerPointTests.Ask(deck, drawn);
            if (keep is not null) File.WriteAllBytes(Path.Combine(keep, name + ".png"), drawn[3]);
            return drawn[3];
        }
        string In(string font, string sign) => $"<a:buFont typeface=\"{font}\"/><a:buChar char=\"{sign}\"/>";
        byte[] round = Deck(_ => In("Arial", "•")), gallery = Deck(sign => In("Wingdings", sign)), numbered = Deck(sign => In("Wingdings", sign).Replace("/><", " panose=\"020B0604020202020204\" pitchFamily=\"34\" charset=\"0\"/><")),
            letters = Deck(sign => In("Arial", sign)), marked = Deck(sign => In("Arial", sign).Replace("/><", " pitchFamily=\"2\" charset=\"2\"/><"));
        Assert.Contains("bullets changed: 7, ", Compared(round, gallery));
        foreach (byte[] draft in new[] { letters, marked })
        {
            Assert.Contains("A new design keeps every word as it is", Compared(round, draft));
            Assert.Contains("A new design keeps every word as it is", Compared(gallery, draft));
        }
        byte[] signs = Shown(gallery, "bullets-gallery"), read = Shown(letters, "bullets-letters");
        Assert.NotEqual(Shown(round, "bullets-round"), signs);
        Assert.NotEqual(read, signs);
        Assert.Equal(signs, Shown(numbered, "bullets-other-charset"));
        Assert.Equal(read, Shown(marked, "bullets-letters-as-symbols"));
    }

    // The drafts of the fourth review: PowerPoint shows other words, and every one is refused.
    [PowerPointFact]
    public void PowerPointShowsOtherWordsForWhatTheRulesOutsideThemSay()
    {
        using var folder = new TempFolder();
        string? keep = Environment.GetEnvironmentVariable("AXICULTUS_KEEP_PICTURES");
        byte[] Shown(byte[] deck, string name)
        {
            var drawn = new Dictionary<int, byte[]>();
            PptxPicturePowerPointTests.Ask(deck, drawn);
            if (keep is not null) File.WriteAllBytes(Path.Combine(keep, name + ".png"), drawn[3]);
            return drawn[3];
        }
        Assert.Multiple([.. RuledDrafts.OtherWords(DesignDecks.Church(folder.File("1부.pptx"))).Select(kind => (Action)(() =>
        {
            string name = kind.Key.Split(' ')[0], said = Compared(kind.Value.From, kind.Value.Draft);
            bool same = Shown(kind.Value.From, name + "-before").SequenceEqual(Shown(kind.Value.Draft, name + "-after"));
            if (keep is not null) File.AppendAllText(Path.Combine(keep, "shown.log"), $"{kind.Key}: PowerPoint shows {(same ? "THE SAME" : "another picture")}; design_draft: {said}\n");
            Assert.False(same, kind.Key);
            Assert.Contains("A new design keeps every word as it is", said);
        }))]);
    }
}
