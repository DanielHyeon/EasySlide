using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows.Media;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using ModelContextProtocol;
using ModelContextProtocol.Protocol;
using Xunit;
using A = DocumentFormat.OpenXml.Drawing;
using P = DocumentFormat.OpenXml.Presentation;

namespace Axicultus.Mcp.Tests;

/// <summary>Drafts of the review of WP4 (2026-12-25) that a server took without a word, for the tests here and the one with PowerPoint.</summary>
public static class DesignTricks
{
    public const string Missing = "이 PC에 없는 글꼴";

    public static P.ShapeTree Tree(this PresentationDocument d, int slide) => d.Slide(slide).Slide!.CommonSlideData!.ShapeTree!;
    public static P.SlideLayout Layout(this PresentationDocument d) => d.Slide(3).SlideLayoutPart!.SlideLayout!;
    public static P.SlideMaster Master(this PresentationDocument d) => d.Slide(3).SlideLayoutPart!.SlideMasterPart!.SlideMaster!;
    public static A.RunProperties Letters(this PresentationDocument d, int slide = 3, uint shape = 2)
    {
        var run = DesignDecks.Run(d.Slide(slide), shape);
        return run.RunProperties ??= new();
    }

    public static P.Shape Box(uint id, string name, string text, string y = "5000000", string rpr = "") => new(DesignDecks.Rooted(
        TestDecks.Box(id, name, "<a:bodyPr/>", $"<a:p><a:r><a:rPr lang=\"ko-KR\" sz=\"3200\">{rpr}</a:rPr><a:t>{text}</a:t></a:r></a:p>").Replace("y=\"457200\"", $"y=\"{y}\"").Replace("cy=\"3000000\"", "cy=\"500000\"")));

    /// <summary>The ending line of slide 3 as a field PowerPoint fills in, the old words as its cached text.</summary>
    public static void Field(PresentationDocument d, string type = "slidenum")
    {
        var run = DesignDecks.Run(d.Slide(3), 2);
        var field = new A.Field { Id = "{B6F15528-21DE-4FAA-801E-634DDDAF4B2B}", Type = type };
        if (run.RunProperties?.CloneNode(true) is { } format) field.Append(format);
        field.Append(new A.Text(run.Text!.Text));
        run.InsertAfterSelf(field);
        run.Remove();
    }

    /// <summary>A shape in two forms: the first for programs that know a namespace nobody knows, the second for all others.</summary>
    public static void TwoForms(P.Shape shape, string other)
    {
        const string mc = "http://schemas.openxmlformats.org/markup-compatibility/2006";
        string xml = shape.OuterXml;
        shape.InsertAfterSelf(new AlternateContent($"""<mc:AlternateContent xmlns:mc="{mc}" xmlns:zz="http://schemas.microsoft.com/office/nothing/2099/main"><mc:Choice Requires="zz">{xml}</mc:Choice><mc:Fallback>{Regex.Replace(xml, "<a:t>[^<]*</a:t>", $"<a:t>{other}</a:t>")}</mc:Fallback></mc:AlternateContent>"""));
        shape.Remove();
    }

    public static void Frame(PresentationDocument d, Func<string, string> change)
    {
        var frame = d.Tree(1).Descendants<P.GraphicFrame>().Single();
        frame.InsertAfterSelf(new P.GraphicFrame(change(frame.OuterXml)));
        frame.Remove();
    }

    /// <summary>A SmartArt on slide 3 with everything PowerPoint keeps of one: the words are in the data part and in the drawing part.</summary>
    public static byte[] SmartArt(byte[] deck, string text) => DesignDecks.Edit(deck, d =>
    {
        const string dgm = "http://schemas.openxmlformats.org/drawingml/2006/diagram", a = "http://schemas.openxmlformats.org/drawingml/2006/main", dsp = "http://schemas.microsoft.com/office/drawing/2008/diagram", r = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
        string ns = $"xmlns:dgm=\"{dgm}\" xmlns:a=\"{a}\" xmlns:r=\"{r}\"";
        var slide = d.Slide(3);
        slide.AddNewPart<DiagramDataPart>("rIdDm").DataModelRoot = new(
            $$"""<dgm:dataModel {{ns}}><dgm:ptLst><dgm:pt modelId="{00000000-0000-0000-0000-000000000001}" type="doc"><dgm:prSet loTypeId="urn:microsoft.com/office/officeart/2005/8/layout/default" loCatId="list" qsTypeId="urn:microsoft.com/office/officeart/2005/8/quickstyle/simple1" qsCatId="simple" csTypeId="urn:microsoft.com/office/officeart/2005/8/colors/accent1_2" csCatId="accent1"/><dgm:spPr/><dgm:t><a:bodyPr/><a:lstStyle/><a:p><a:endParaRPr lang="ko-KR"/></a:p></dgm:t></dgm:pt><dgm:pt modelId="{00000000-0000-0000-0000-000000000002}"><dgm:prSet/><dgm:spPr/><dgm:t><a:bodyPr/><a:lstStyle/><a:p><a:r><a:rPr lang="ko-KR"/><a:t>{{text}}</a:t></a:r></a:p></dgm:t></dgm:pt><dgm:pt modelId="{00000000-0000-0000-0000-000000000004}" type="pres"><dgm:prSet presAssocID="{00000000-0000-0000-0000-000000000001}" presName="diagram" presStyleCnt="0"/><dgm:spPr/></dgm:pt><dgm:pt modelId="{00000000-0000-0000-0000-000000000005}" type="pres"><dgm:prSet presAssocID="{00000000-0000-0000-0000-000000000002}" presName="node" presStyleLbl="node1" presStyleIdx="0" presStyleCnt="1"/><dgm:spPr/></dgm:pt></dgm:ptLst><dgm:cxnLst><dgm:cxn modelId="{00000000-0000-0000-0000-000000000003}" srcId="{00000000-0000-0000-0000-000000000001}" destId="{00000000-0000-0000-0000-000000000002}" srcOrd="0" destOrd="0"/><dgm:cxn modelId="{00000000-0000-0000-0000-000000000006}" type="presOf" srcId="{00000000-0000-0000-0000-000000000001}" destId="{00000000-0000-0000-0000-000000000004}" srcOrd="0" destOrd="0" presId="urn:microsoft.com/office/officeart/2005/8/layout/default"/><dgm:cxn modelId="{00000000-0000-0000-0000-000000000007}" type="presOf" srcId="{00000000-0000-0000-0000-000000000002}" destId="{00000000-0000-0000-0000-000000000005}" srcOrd="0" destOrd="0" presId="urn:microsoft.com/office/officeart/2005/8/layout/default"/><dgm:cxn modelId="{00000000-0000-0000-0000-000000000008}" type="presParOf" srcId="{00000000-0000-0000-0000-000000000004}" destId="{00000000-0000-0000-0000-000000000005}" srcOrd="0" destOrd="0" presId="urn:microsoft.com/office/officeart/2005/8/layout/default"/></dgm:cxnLst><dgm:bg/><dgm:whole/><dgm:extLst><a:ext uri="http://schemas.microsoft.com/office/drawing/2008/diagram"><dsp:dataModelExt xmlns:dsp="{{dsp}}" relId="rIdDsp" minVer="http://schemas.openxmlformats.org/drawingml/2006/diagram"/></a:ext></dgm:extLst></dgm:dataModel>""");
        slide.AddNewPart<DiagramLayoutDefinitionPart>("rIdLo").LayoutDefinition = new(
            $"""<dgm:layoutDef {ns} uniqueId="urn:microsoft.com/office/officeart/2005/8/layout/default"><dgm:title val=""/><dgm:desc val=""/><dgm:catLst><dgm:cat type="list" pri="400"/></dgm:catLst><dgm:layoutNode name="diagram"><dgm:alg type="snake"/><dgm:shape r:blip=""><dgm:adjLst/></dgm:shape><dgm:presOf/><dgm:forEach name="n" axis="ch" ptType="node"><dgm:layoutNode name="node"><dgm:alg type="tx"/><dgm:shape type="rect" r:blip=""><dgm:adjLst/></dgm:shape><dgm:presOf axis="desOrSelf" ptType="node"/></dgm:layoutNode></dgm:forEach></dgm:layoutNode></dgm:layoutDef>""");
        slide.AddNewPart<DiagramStylePart>("rIdQs").StyleDefinition = new($"""<dgm:styleDef {ns} uniqueId="urn:microsoft.com/office/officeart/2005/8/quickstyle/simple1"><dgm:title val=""/><dgm:desc val=""/><dgm:catLst><dgm:cat type="simple" pri="10100"/></dgm:catLst><dgm:styleLbl name="node1"><dgm:style><a:lnRef idx="2"><a:scrgbClr r="0" g="0" b="0"/></a:lnRef><a:fillRef idx="1"><a:scrgbClr r="0" g="0" b="0"/></a:fillRef><a:effectRef idx="0"><a:scrgbClr r="0" g="0" b="0"/></a:effectRef><a:fontRef idx="minor"/></dgm:style></dgm:styleLbl></dgm:styleDef>""");
        slide.AddNewPart<DiagramColorsPart>("rIdCs").ColorsDefinition = new($"""<dgm:colorsDef {ns} uniqueId="urn:microsoft.com/office/officeart/2005/8/colors/accent1_2"><dgm:title val=""/><dgm:desc val=""/><dgm:catLst><dgm:cat type="accent1" pri="11200"/></dgm:catLst><dgm:styleLbl name="node1"><dgm:fillClrLst><a:schemeClr val="accent1"/></dgm:fillClrLst></dgm:styleLbl></dgm:colorsDef>""");
        var drawing = slide.AddNewPart<DiagramPersistLayoutPart>("rIdDsp");
        drawing.Drawing = new($$"""<dsp:drawing xmlns:dsp="{{dsp}}" xmlns:a="{{a}}"><dsp:spTree><dsp:nvGrpSpPr><dsp:cNvPr id="0" name=""/><dsp:cNvGrpSpPr/></dsp:nvGrpSpPr><dsp:grpSpPr/><dsp:sp modelId="{00000000-0000-0000-0000-000000000005}"><dsp:nvSpPr><dsp:cNvPr id="0" name=""/><dsp:cNvSpPr/></dsp:nvSpPr><dsp:spPr><a:xfrm><a:off x="0" y="0"/><a:ext cx="6000000" cy="2000000"/></a:xfrm><a:prstGeom prst="rect"><a:avLst/></a:prstGeom><a:solidFill><a:srgbClr val="FFFF00"/></a:solidFill></dsp:spPr><dsp:style><a:lnRef idx="2"><a:scrgbClr r="0" g="0" b="0"/></a:lnRef><a:fillRef idx="1"><a:scrgbClr r="0" g="0" b="0"/></a:fillRef><a:effectRef idx="0"><a:scrgbClr r="0" g="0" b="0"/></a:effectRef><a:fontRef idx="minor"/></dsp:style><dsp:txBody><a:bodyPr/><a:lstStyle/><a:p><a:r><a:rPr lang="ko-KR" sz="4400"><a:solidFill><a:srgbClr val="000000"/></a:solidFill></a:rPr><a:t>{{text}}</a:t></a:r></a:p></dsp:txBody><dsp:txXfrm><a:off x="0" y="0"/><a:ext cx="6000000" cy="2000000"/></dsp:txXfrm></dsp:sp></dsp:spTree></dsp:drawing>""");
        slide.Slide!.CommonSlideData!.ShapeTree!.Append(new P.GraphicFrame(DesignDecks.Rooted(
            $"""<p:graphicFrame><p:nvGraphicFramePr><p:cNvPr id="40" name="조직도"/><p:cNvGraphicFramePr/><p:nvPr/></p:nvGraphicFramePr><p:xfrm><a:off x="600000" y="4000000"/><a:ext cx="6000000" cy="2000000"/></p:xfrm><a:graphic><a:graphicData uri="{dgm}"><dgm:relIds xmlns:dgm="{dgm}" r:dm="rIdDm" r:lo="rIdLo" r:qs="rIdQs" r:cs="rIdCs"/></a:graphicData></a:graphic></p:graphicFrame>""")));
    });

    public static byte[] SmartArtDrawing(byte[] deck, string from, string to) => TestPackages.Change(deck, zip =>
    {
        string name = zip.Entries.Single(e => e.FullName.Contains("drawing", StringComparison.Ordinal) && e.FullName.EndsWith(".xml", StringComparison.Ordinal)).FullName;
        TestPackages.Put(zip, name, TestPackages.Read(zip, name).Replace(from, to));
    });

    /// <summary>A sound with its icon, as PowerPoint writes one.</summary>
    public static void Sound(PresentationDocument d)
    {
        var sound = d.CreateMediaDataPart("audio/wav", "wav");
        using (var data = new MemoryStream([1, 2, 3])) sound.FeedData(data);
        d.Slide(2).AddMediaReferenceRelationship(sound);
        var audio = d.Slide(2).AddAudioReferenceRelationship(sound);
        var icon = (P.Picture)d.Tree(2).Descendants<P.Picture>().Single().CloneNode(true);
        (icon.NonVisualPictureProperties!.NonVisualDrawingProperties!.Id, icon.NonVisualPictureProperties.NonVisualDrawingProperties.Name) = (66, "소리");
        icon.NonVisualPictureProperties.ApplicationNonVisualDrawingProperties = new(new A.AudioFromFile { Link = audio.Id });
        d.Tree(2).Append(icon);
    }

    public static byte[] Oversized(byte[] deck)
    {
        var random = new Random(1);
        var text = new StringBuilder(66 * 1024 * 1024);
        for (var bytes = new byte[1024 * 1024]; text.Length < 65 * 1024 * 1024; text.Append(Convert.ToHexString(bytes))) random.NextBytes(bytes);
        return TestPackages.Change(deck, zip =>
        {
            string part = SlidePart(zip), old = TestPackages.Read(zip, part);
            TestPackages.Put(zip, part, old.Insert(old.LastIndexOf("</", StringComparison.Ordinal), $"<!--{text}-->"));
        });
    }

    public static string SlidePart(System.IO.Compression.ZipArchive zip) => zip.Entries.Select(e => e.FullName).Where(n => n.StartsWith("ppt/slides/slide", StringComparison.Ordinal)).Order(StringComparer.Ordinal).First();
}

// What the review of WP4 found (wp4-review.txt; its numbers in brackets), and the guards its mutations took out without a red test.
public sealed partial class DesignTests
{
    private const string Rule = "keeps every word as it is";

    // Everything the answer tells of a draft made from a deck, "[slide] line"; [0] is the whole deck.
    private List<string> Told(byte[] from, byte[] draft)
    {
        File.WriteAllBytes(deck, from);
        var result = Drafted(draft);
        return [.. result.Slides.SelectMany(s => s.MayBeLost.Select(l => $"[{s.Slide}] {l}")), .. result.DeckMayBeLost.Select(l => "[0] " + l)];
    }

    private List<string> Told(Action<PresentationDocument> change, Action<PresentationDocument>? before = null)
    {
        byte[] from = before is null ? original : DesignDecks.Edit(original, before);
        return Told(from, DesignDecks.Edit(from, change));
    }

    private string Refusal(byte[] from, byte[] draft)
    {
        File.WriteAllBytes(deck, from);
        return Refused(() => Tools.DesignDraftTool(List, deck, Draft(draft)));
    }

    // --- H1: words the audience reads ---

    private static void Numbered(PresentationDocument d)
    {
        var paragraph = DesignDecks.Shape(d.Slide(3), 2).Descendants<A.Paragraph>().First();
        (paragraph.ParagraphProperties ??= new()).Append(new A.AutoNumberedBullet { Type = A.TextAutoNumberSchemeValues.ArabicPeriod });
    }

    private static void Known(PresentationDocument d, string shown, string old) => d.Tree(3).Append(Forms(shown, old));

    private static AlternateContent Forms(string shown, string old) => new(
        $"""<mc:AlternateContent xmlns:mc="http://schemas.openxmlformats.org/markup-compatibility/2006" xmlns:p14="http://schemas.microsoft.com/office/powerpoint/2010/main"><mc:Choice Requires="p14">{DesignTricks.Box(70, "두 모양", shown).OuterXml}</mc:Choice><mc:Fallback>{DesignTricks.Box(70, "두 모양", old).OuterXml}</mc:Fallback></mc:AlternateContent>""");

    private static readonly Dictionary<string, (string Reason, Action<PresentationDocument>? Before, Action<PresentationDocument> Change)> OtherWords = new()
    {
        ["field"] = ("Slide 3: the words of text box 1", null, d => DesignTricks.Field(d)), // [W01]
        ["fieldOther"] = ("Slide 3: the words of text box 1", d => DesignTricks.Field(d), d => d.Tree(3).Descendants<A.Field>().Single().Type = "datetime1"),
        ["fieldGone"] = ("Slide 3: the words of text box 1", d => DesignTricks.Field(d), d =>
        {
            var field = d.Tree(3).Descendants<A.Field>().Single();
            field.InsertAfterSelf(new A.Run(new A.Text(field.Text!.Text)));
            field.Remove();
        }),
        ["fieldEmpty"] = ("Slide 3: the draft has a text box the deck does not have", null, d => // PowerPoint shows the number, whatever the file holds
        {
            var box = DesignTricks.Box(50, "번호", "x");
            var run = box.Descendants<A.Run>().Single();
            run.InsertAfterSelf(new A.Field(new A.Text("")) { Id = "{B6F15528-21DE-4FAA-801E-634DDDAF4B2B}", Type = "slidenum" });
            run.Remove();
            d.Tree(3).Append(box);
        }),
        ["layoutNew"] = ("Slide 1: the layout or master shows text the deck does not show there: \"새로 더한 글\"", null, d => d.Layout().CommonSlideData!.ShapeTree!.Append(DesignTricks.Box(95, "새 글", "새로 더한 글"))), // [W02]
        ["masterNew"] = ("the layout or master shows text the deck does not show there: \"새로 더한 글\"", null, d => d.Master().CommonSlideData!.ShapeTree!.Append(DesignTricks.Box(96, "새 글", "새로 더한 글"))), // [W03]
        ["layoutOther"] = ("the layout or master shows text the deck does not show there: \"다른 교회\"", null, d => d.Layout().Descendants<P.Shape>().Single().Descendants<A.Text>().Single().Text = "다른 교회"), // [W25]
        ["layoutField"] = ("the layout or master shows text the deck does not show there", null, d => { var t = d.Layout().Descendants<A.Text>().Single(); var run = t.Parent!; run.InsertAfterSelf(new A.Field(new A.Text(t.Text)) { Id = "{B6F15528-21DE-4FAA-801E-634DDDAF4B2B}", Type = "slidenum" }); run.Remove(); }),
        ["layoutShown"] = ("the layout or master shows text the deck does not show there: \"산소망 예배\"", d => d.Slide(3).Slide!.ShowMasterShapes = false, d => d.Slide(3).Slide!.ShowMasterShapes = null),
        ["layoutUnhidden"] = ("the layout or master shows text the deck does not show there: \"산소망 예배\"", d => d.Layout().Descendants<P.Shape>().Single().NonVisualShapeProperties!.NonVisualDrawingProperties!.Hidden = true, d => d.Layout().Descendants<P.Shape>().Single().NonVisualShapeProperties!.NonVisualDrawingProperties!.Hidden = null),
        ["layoutTable"] = ("the layout or master shows text the deck does not show there: \"유치부\"", null, d => d.Layout().CommonSlideData!.ShapeTree!.Append(new P.GraphicFrame(DesignDecks.Rooted(DesignDecks.Table)))),
        ["layoutTwoForms"] = (Blocks, null, d => DesignTricks.TwoForms(d.Layout().Descendants<P.Shape>().Single(), "다른 말")),
        ["twoForms"] = (Blocks, null, d => DesignTricks.TwoForms(DesignDecks.Shape(d.Slide(3), 2), "다른 말")), // [W04]
        ["twoFormsSameWords"] = (Blocks, null, d => DesignTricks.TwoForms(DesignDecks.Shape(d.Slide(3), 2), "맺음")),
        ["formOfAPanel"] = (Blocks, null, d => d.Tree(3).Append(new AlternateContent(
            $"""<mc:AlternateContent xmlns:mc="http://schemas.openxmlformats.org/markup-compatibility/2006" xmlns:zz="http://schemas.microsoft.com/office/nothing/2099/main"><mc:Choice Requires="zz"/><mc:Fallback>{DesignDecks.Panel().OuterXml}</mc:Fallback></mc:AlternateContent>"""))),
        ["oldForm"] = (Blocks, d => Known(d, "새 모양", "옛 모양"), d => d.Tree(3).Descendants<AlternateContentFallback>().Single().Descendants<A.Text>().Single().Text = "다른 모양"),
        ["newForm"] = (Blocks, d => Known(d, "새 모양", "옛 모양"), d => d.Tree(3).Descendants<AlternateContentChoice>().Single().Descendants<A.Text>().Single().Text = "다른 모양"),
        ["layoutOldForm"] = (Blocks, d => d.Layout().CommonSlideData!.ShapeTree!.Append(Forms("새 모양", "옛 모양")), d => d.Layout().Descendants<AlternateContentFallback>().Single().Descendants<A.Text>().Single().Text = "다른 모양"),
        ["layoutMadeVisible"] = ("the layout or master shows text the deck does not show there: \"산소망 예배\"", d => (d.Layout().Descendants<A.Run>().Single().RunProperties ??= new()).PrependChild(new A.NoFill()), d => d.Layout().Descendants<A.NoFill>().Single().Remove()),
        ["foreignBody"] = (Skipping, null, d => // (what a program may leave out unread)
        {
            var slide = d.Slide(3).Slide!;
            slide.AddNamespaceDeclaration("zz", "http://schemas.microsoft.com/office/nothing/2099/main");
            slide.MCAttributes = new() { Ignorable = "zz" };
            DesignDecks.Shape(d.Slide(3), 2).Remove();
            d.Tree(3).Append(d.Slide(3).CreateUnknownElement("""<zz:txBody xmlns:zz="http://schemas.microsoft.com/office/nothing/2099/main" xmlns:a="http://schemas.openxmlformats.org/drawingml/2006/main"><a:p><a:r><a:t>맺음</a:t></a:r></a:p></zz:txBody>"""));
        }),
        ["chartShape"] = ("Slide 3: the words", d =>
        {
            Chart(d, "출석");
            var chart = d.Slide(3).ChartParts.Single();
            chart.AddNewPart<ChartDrawingPart>("rIdShapes").UserShapes = new("""<c:userShapes xmlns:c="http://schemas.openxmlformats.org/drawingml/2006/chart" xmlns:a="http://schemas.openxmlformats.org/drawingml/2006/main" xmlns:cdr="http://schemas.openxmlformats.org/drawingml/2006/chartDrawing"><cdr:relSizeAnchor><cdr:from><cdr:x>0</cdr:x><cdr:y>0</cdr:y></cdr:from><cdr:to><cdr:x>1</cdr:x><cdr:y>1</cdr:y></cdr:to><cdr:sp><cdr:nvSpPr><cdr:cNvPr id="2" name="글"/><cdr:cNvSpPr txBox="1"/></cdr:nvSpPr><cdr:spPr/><cdr:txBody><a:bodyPr/><a:lstStyle/><a:p><a:r><a:t>목표</a:t></a:r></a:p></cdr:txBody></cdr:sp></cdr:relSizeAnchor></c:userShapes>""");
            chart.ChartSpace!.Append(new DocumentFormat.OpenXml.Drawing.Charts.UserShapesReference { Id = "rIdShapes" });
        }, d => d.Slide(3).ChartParts.Single().ChartDrawingPart!.UserShapes!.Descendants<A.Text>().Single().Text = "다른 목표"),
        ["startAt"] = ("[line 1: 1. (arabicPeriod), level 1] in the deck, [line 1: 5. (arabicPeriod), level 1] in the draft", Numbered, d => d.Tree(3).Descendants<A.AutoNumberedBullet>().Single().StartAt = 5), // [W18]
        ["numberGone"] = ("[line 1: 1. (arabicPeriod), level 1] in the deck, none in the draft", Numbered, d => d.Tree(3).Descendants<A.AutoNumberedBullet>().Single().Remove()), // [mutation 33]
        ["numberNew"] = ("none in the deck, [line 1: 1. (arabicPeriod), level 1] in the draft", null, Numbered),
        ["numberLevel"] = ("[line 1: 1. (arabicPeriod), level 2] in the draft", Numbered, d => d.Tree(3).Descendants<A.ParagraphProperties>().Single().Level = 1),
        ["firstSlideNumber"] = ("The first slide number is 10 in the draft and 1 in the deck", null, d => d.PresentationPart!.Presentation!.FirstSlideNum = 10), // [W19]
        ["extension"] = (Strange, null, d => // [W17]
        {
            DesignDecks.Shape(d.Slide(3), 2).Remove();
            d.Tree(3).Append(new P.ExtensionListWithModification(DesignDecks.Rooted("<p:extLst><p:ext uri=\"{11111111-2222-3333-4444-555555555555}\"><p:txBody><a:bodyPr/><a:p><a:r><a:t>맺음</a:t></a:r></a:p></p:txBody></p:ext></p:extLst>")));
        }),
        ["breakAsParagraph"] = ("Slide 1: the words of text box 4", null, d => // [mutation 8]
        {
            var paragraph = DesignDecks.Shape(d.Slide(1), 21).Descendants<A.Paragraph>().Single();
            var second = new A.Paragraph(paragraph.ParagraphProperties!.CloneNode(true), paragraph.Elements<A.Run>().Last().CloneNode(true));
            paragraph.Elements<A.Run>().Last().Remove();
            paragraph.Elements<A.Break>().Single().Remove();
            paragraph.InsertAfterSelf(second);
        }),
        ["mergedAway"] = ("(\"기쁘다 구주\") is covered by a merge of table cells in the draft and was shown", null, d => { var cells = d.Tree(1).Descendants<A.TableCell>().ToList(); (cells[0].GridSpan, cells[1].HorizontalMerge) = (2, true); }), // [W11]
        ["mergedDown"] = ("(\"기쁘다 구주\") is covered by a merge of table cells in the draft and was shown", null, d =>
        {
            var row = d.Tree(1).Descendants<A.TableRow>().Single();
            row.InsertBeforeSelf(row.CloneNode(true));
            foreach (var text in row.PreviousSibling()!.Descendants<A.Text>()) text.Text = "";
            row.PreviousSibling()!.Elements<A.TableCell>().Last().RowSpan = 2;
            row.Elements<A.TableCell>().Last().VerticalMerge = true;
        }),
        // (told or passed over before the second review; a block that PowerPoint works out stays as it is now)
        ["transitionInTwoForms"] = (Blocks, null, d => d.Slide(3).Slide!.Append(Two("slow", "slow"))),
        ["oldTransition"] = (Blocks, d => d.Slide(3).Slide!.Append(Two("slow", "slow")), d => { d.Slide(3).Slide!.Descendants<AlternateContent>().Single().Remove(); d.Slide(3).Slide!.Append(Two("slow", "fast")); }),
        ["lettersForOldProgramsOnly"] = (Blocks, Formula, d => d.Tree(3).Descendants<AlternateContentFallback>().Single().Descendants<A.RunProperties>().Single().FontSize = 100),
        ["chartValue"] = ("Slide 3: the words", ChartValue, d => d.Slide(3).ChartParts.Single().ChartSpace!.Descendants().Single(e => e.LocalName == "v").InsertAfterSelf(new DocumentFormat.OpenXml.Drawing.Charts.NumericValue("61"))), // [mutation 9]
    };

    private static void ChartValue(PresentationDocument d)
    {
        Chart(d, "출석");
        d.Slide(3).ChartParts.Single().ChartSpace!.Descendants().Single(e => e.LocalName == "plotArea").Append(new DocumentFormat.OpenXml.Drawing.Charts.BarChart(
            """<c:barChart xmlns:c="http://schemas.openxmlformats.org/drawingml/2006/chart"><c:barDir val="col"/><c:ser><c:idx val="0"/><c:order val="0"/><c:val><c:numLit><c:ptCount val="1"/><c:pt idx="0"><c:v>60</c:v></c:pt></c:numLit></c:val></c:ser><c:axId val="1"/><c:axId val="2"/></c:barChart>"""));
    }

    public static TheoryData<string> OtherWordsKinds => [.. OtherWords.Keys];

    [Theory]
    [MemberData(nameof(OtherWordsKinds))]
    public void WordsTheAudienceWouldReadOtherwiseAreRefused(string kind)
    {
        var (reason, before, change) = OtherWords[kind];
        byte[] from = before is null ? original : DesignDecks.Edit(original, before);
        if (kind == "chartValue") change = d => d.Slide(3).ChartParts.Single().ChartSpace!.Descendants<DocumentFormat.OpenXml.Drawing.Charts.NumericValue>().Single().Text = "61";
        string message = Refusal(from, DesignDecks.Edit(from, change));
        Assert.Contains(reason, message);
        Assert.Contains(Rule, message);
    }

    [Fact] // [W30]
    public void TheWordsOfASmartArtsDrawingAreComparedToo()
    {
        byte[] from = DesignTricks.SmartArt(original, "원래 글");
        string message = Refusal(from, DesignTricks.SmartArtDrawing(from, "원래 글", "바뀐 글"));
        Assert.Contains("Slide 3: the words of text box", message);
        Assert.Contains("바뀐 글", message);
        Assert.Contains(Rule, message);
        Assert.Empty(Told(from, DesignDecks.Redesigned(from)));
    }

    // --- M1, M2, L1: what is there but not seen, and what is new ---

    private static void Alpha(PresentationDocument d)
    {
        var letters = d.Letters();
        letters.RemoveAllChildren<A.SolidFill>();
        letters.PrependChild(new A.SolidFill(new A.RgbColorModelHex(new A.Alpha { Val = 0 }) { Val = "000000" }));
    }

    private static void Turned(PresentationDocument d, long y)
    {
        var group = d.Tree(1).Descendants<P.GroupShape>().Single().GroupShapeProperties!.TransformGroup!;
        (group.Offset!.Y, group.Rotation) = (y, 60_000);
    }

    // Three panels of which none alone covers half of slide 3's words.
    private static void ThreePanels(PresentationDocument d, int count)
    {
        for (int i = 0; i < count; i++) d.Tree(3).Append(DesignDecks.Panel($"""<a:off x="400000" y="{457200 + i * 1_000_000}"/><a:ext cx="8300000" cy="1000000"/>"""));
    }

    private static void BodyPlaceholder(PresentationDocument d)
    {
        d.Slide(3).Slide!.Descendants<P.Shape>().Single().NonVisualShapeProperties!.ApplicationNonVisualDrawingProperties = new(new P.PlaceholderShape { Type = P.PlaceholderValues.Body, Index = 1 });
        MasterBullets(d);
    }

    private static void MasterBullets(PresentationDocument d) => (d.Master().TextStyles ??= new()).BodyStyle = new P.BodyStyle(new A.Level1ParagraphProperties(new A.CharacterBullet { Char = "•" }));

    private static void NoMasterBullets(PresentationDocument d) => d.Master().TextStyles!.Descendants<A.CharacterBullet>().Single().Remove();

    private static void Comments(PresentationDocument d) => d.Slide(1).AddNewPart<SlideCommentsPart>().CommentList = new P.CommentList(DesignDecks.Rooted(
        "<p:cmLst><p:cm authorId=\"0\" dt=\"2026-12-25T00:00:00.000\" idx=\"1\"><p:pos x=\"0\" y=\"0\"/><p:text>하나</p:text></p:cm><p:cm authorId=\"0\" dt=\"2026-12-25T00:00:00.000\" idx=\"2\"><p:pos x=\"0\" y=\"0\"/><p:text>둘</p:text></p:cm></p:cmLst>"));

    // The words of slide 3 in a placeholder without a size of their own, and the shape it inherits from.
    private static void Placeholder(PresentationDocument d, P.CommonSlideData from)
    {
        DesignDecks.Shape(d.Slide(3), 2).NonVisualShapeProperties!.ApplicationNonVisualDrawingProperties = new(new P.PlaceholderShape { Type = P.PlaceholderValues.Body, Index = 1 });
        d.Letters().FontSize = null;
        var box = DesignTricks.Box(97, "자리", "예");
        box.NonVisualShapeProperties!.ApplicationNonVisualDrawingProperties = new(new P.PlaceholderShape { Type = P.PlaceholderValues.Body, Index = 1 });
        from.ShapeTree!.Append(box);
    }

    private static void Tiny(OpenXmlElement root) => root.Descendants<P.Shape>().Single(s => s.NonVisualShapeProperties!.NonVisualDrawingProperties!.Id!.Value == 97)
        .TextBody!.ListStyle = new(new A.Level1ParagraphProperties(new A.DefaultRunProperties { FontSize = 100 }));

    // A panel in a group as large as the slide.
    private static P.GroupShape Group(string box, string turn = "", string fill = "", string? panelFill = null) => new(DesignDecks.Rooted(
        $"""<p:grpSp><p:nvGrpSpPr><p:cNvPr id="91" name="묶음"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr><p:grpSpPr><a:xfrm {turn}><a:off x="0" y="0"/><a:ext cx="12192000" cy="6858000"/><a:chOff x="0" y="0"/><a:chExt cx="12192000" cy="6858000"/></a:xfrm>{fill}</p:grpSpPr>{(panelFill is null ? DesignDecks.Panel(box).OuterXml : Regex.Replace(DesignDecks.Panel(box).OuterXml, "<a:solidFill>.*?</a:solidFill>", panelFill))}</p:grpSp>"""));

    // An empty table over all of slide 3.
    private static void TableOver(PresentationDocument d, string style = "")
    {
        var frame = new P.GraphicFrame(DesignDecks.Rooted(DesignDecks.Table.Replace("<a:tblPr/>", $"<a:tblPr>{style}</a:tblPr>")));
        foreach (var text in frame.Descendants<A.Text>()) text.Text = "";
        (frame.Transform!.Offset!.X, frame.Transform.Offset.Y, frame.Transform.Extents!.Cx, frame.Transform.Extents.Cy) = (0, 0, 12_192_000, 6_858_000);
        d.Tree(3).Append(frame);
    }

    private static P.Picture Logo(PresentationDocument d) => d.Master().Descendants<P.Picture>().Single();
    private static P.Picture Photo(PresentationDocument d) => d.Tree(2).Descendants<P.Picture>().First();

    private static void LinkTo(PresentationDocument d, string element, string id) =>
        d.Letters().Append(element == "hlinkMouseOver" ? new A.HyperlinkOnMouseOver { Id = id } : new A.HyperlinkOnClick { Id = id });

    private static void SlideLink(PresentationDocument d, int to)
    {
        d.Slide(3).AddPart(d.Slide(to), "rIdTo" + to);
        d.Letters().RemoveAllChildren<A.HyperlinkOnClick>();
        d.Letters().Append(new A.HyperlinkOnClick { Id = "rIdTo" + to, Action = "ppaction://hlinksldjump" });
    }

    private static void SlideTiming(PresentationDocument d) => d.Slide(3).Slide!.Append(new P.Timing(DesignDecks.Timing.Replace("<p:spTgt spid=\"2\"/>", "<p:sldTgt/>")));

    private const string LogoGone = "picture '로고' of the layout or master (a logo?): not shown any more";

    private static readonly Dictionary<string, (string Said, Action<PresentationDocument>? Before, Action<PresentationDocument> Change)> Unseen = new()
    {
        ["1pt"] = ("[3] text \"맺음\": very small letters (1 pt)", null, d => d.Letters().FontSize = 100), // [W05]
        ["1ptInherited"] = ("[3] text \"맺음\": very small letters (1 pt)", null, d => { d.Letters().FontSize = null; DesignDecks.Shape(d.Slide(3), 2).TextBody!.ListStyle = new(new A.Level1ParagraphProperties(new A.DefaultRunProperties { FontSize = 100 })); }),
        ["1ptLayout"] = ("[3] text \"맺음\": very small letters (1 pt)", d => Placeholder(d, d.Layout().CommonSlideData!), d => Tiny(d.Layout())),
        ["1ptMaster"] = ("[3] text \"맺음\": very small letters (1 pt)", d => Placeholder(d, d.Master().CommonSlideData!), d => Tiny(d.Master())),
        ["1ptInTable"] = ("[1] text \"유치부\": very small letters (1 pt)", null, d => (d.Tree(1).Descendants<A.TableCell>().First().Descendants<A.Run>().Single().RunProperties ??= new()).FontSize = 100),
        ["shrunkTo2pt"] = ("[3] text \"맺음\": very small letters (4.8 pt)", null, d => DesignDecks.Shape(d.Slide(3), 2).TextBody!.BodyProperties!.Append(new A.NormalAutoFit { FontScale = 10_000 })),
        ["alpha"] = ("[3] text \"맺음\": letters one can see through", null, Alpha), // [W06]
        ["noFill"] = ("[3] text \"맺음\": letters one can see through", null, d => { d.Letters().RemoveAllChildren<A.SolidFill>(); d.Letters().PrependChild(new A.NoFill()); }), // [W07]
        ["noSize"] = ("[3] text \"맺음\": it has (nearly) no size", null, d => { var e = DesignDecks.Shape(d.Slide(3), 2).ShapeProperties!.Transform2D!.Extents!; (e.Cx, e.Cy) = (0, 0); }), // [W13]
        ["flat"] = ("[3] text \"맺음\": it has (nearly) no size", null, d => DesignDecks.Shape(d.Slide(3), 2).ShapeProperties!.Transform2D!.Extents!.Cy = 1), // [W28]
        ["mirroredGroup"] = ("[3] text \"맺음\": may be covered", null, d => d.Tree(3).Append(Group("""<a:off x="6000000" y="0"/><a:ext cx="6192000" cy="6858000"/>""", "flipH=\"1\""))),
        ["groupUpsideDown"] = ("[3] text \"맺음\": may be covered", null, d => d.Tree(3).Append(Group("""<a:off x="0" y="2500000"/><a:ext cx="12192000" cy="4358000"/>""", "flipV=\"1\""))),
        ["turnedPanel"] = ("[3] text \"맺음\": may be covered", null, d =>
        {
            var panel = DesignDecks.Panel("""<a:off x="3607200" y="-2042800"/><a:ext cx="1700000" cy="8000000"/>""");
            panel.ShapeProperties!.Transform2D!.Rotation = 5_400_000;
            d.Tree(3).Append(panel);
        }),
        ["logoGroupHidden"] = ("[2] " + LogoGone, d =>
        {
            var (logo, group) = (Logo(d), Group("""<a:off x="0" y="0"/><a:ext cx="1" cy="1"/>"""));
            logo.InsertAfterSelf(group);
            logo.Remove();
            group.ReplaceChild(logo, group.GetFirstChild<P.Shape>()!);
        }, d => d.Master().Descendants<P.GroupShape>().Single().NonVisualGroupShapeProperties!.NonVisualDrawingProperties!.Hidden = true),
        ["logoNew"] = ("[2] picture '새 로고' of the layout or master (a logo?): new; words in it are not read", null, d =>
        {
            var part = d.Slide(3).SlideLayoutPart!.AddNewPart<ImagePart>("image/png", "rIdNew");
            using (var data = new MemoryStream(DesignDecks.Png(Colors.Red))) part.FeedData(data);
            var copy = (P.Picture)Logo(d).CloneNode(true);
            (copy.BlipFill!.Blip!.Embed, copy.NonVisualPictureProperties!.NonVisualDrawingProperties!.Name) = ("rIdNew", "새 로고");
            d.Layout().CommonSlideData!.ShapeTree!.Append(copy);
        }),
        ["turnedGroup"] = ("[1] text \"묶음 안의 글↵둘째 줄\": reaches outside the slide", null, d => Turned(d, 90_000_000)), // [W15]
        ["threePanels"] = ("[3] text \"맺음\": may be covered", null, d => ThreePanels(d, 2)), // [W16]
        ["tableOutside"] = ("[1] table '표': reaches outside the slide", null, d => DesignTricks.Frame(d, x => x.Replace("x=\"6000000\"", "x=\"60000000\""))), // [W09]
        ["tableCovered"] = ("[1] table '표': may be covered", null, d => d.Tree(1).Append(DesignDecks.Panel("""<a:off x="5900000" y="4900000"/><a:ext cx="4200000" cy="700000"/>"""))), // [W10]
        ["tableOver"] = ("[3] text \"맺음\": may be covered", null, d => // [L15]
        {
            var frame = (P.GraphicFrame)d.Tree(1).Descendants<P.GraphicFrame>().Single().CloneNode(true);
            foreach (var text in frame.Descendants<A.Text>()) text.Text = "";
            foreach (var cell in frame.Descendants<A.TableCellProperties>()) cell.Append(new A.SolidFill(new A.RgbColorModelHex { Val = "000000" }));
            (frame.Transform!.Offset!.X, frame.Transform.Offset.Y, frame.Transform.Extents!.Cx, frame.Transform.Extents.Cy) = (0, 0, 12_192_000, 6_858_000);
            d.Tree(3).Append(frame);
        }),
        ["strike"] = ("[3] text \"맺음\": struck through", null, d => d.Letters().Strike = A.TextStrikeValues.SingleStrike), // [W08]
        ["strikeGone"] = ("[3] text \"맺음\": not struck through any more", d => d.Letters().Strike = A.TextStrikeValues.SingleStrike, d => d.Letters().Strike = null),
        ["capitals"] = ("[3] text \"Amen\": shown in capitals", d => DesignDecks.Run(d.Slide(3), 2).Text!.Text = "Amen", d => d.Letters().Capital = A.TextCapsValues.All), // [W20]
        ["smallCapitals"] = ("[3] text \"Amen\": shown in capitals", d => DesignDecks.Run(d.Slide(3), 2).Text!.Text = "Amen", d => d.Letters().Capital = A.TextCapsValues.Small),
        ["overPart"] = ("[3] text \"맺음\": may be covered by '판'", null, d => d.Tree(3).Append(DesignDecks.Panel("""<a:off x="457200" y="457200"/><a:ext cx="1000" cy="1000"/>"""))),
        ["clearPictureOver"] = ("[2] text \"■ 16-18절", null, d =>
        {
            var panel = DesignDecks.Panel();
            panel.ShapeProperties!.ReplaceChild(new A.BlipFill(new A.Blip(new A.AlphaModulationFixed { Amount = 20_000 }) { Embed = "rIdImg" }, new A.Stretch(new A.FillRectangle())), panel.ShapeProperties.GetFirstChild<A.SolidFill>()!);
            d.Tree(2).Append(panel);
        }),
        ["madeVisible"] = ("[3] text \"맺음\": could not be seen in the deck and can be now", d => d.Letters().FontSize = 100, d => d.Letters().FontSize = 4800),
        ["photoCropped"] = ("[2] picture '그림 6': cropped away", null, d => Photo(d).BlipFill!.Blip!.InsertAfterSelf(new A.SourceRectangle { Left = 50_000, Right = 49_999, Top = 0, Bottom = 0 })), // [L03]
        ["photoCroppedDown"] = ("[2] picture '그림 6': cropped away", null, d => Photo(d).BlipFill!.Blip!.InsertAfterSelf(new A.SourceRectangle { Top = 99_000 })),
        ["photoClear"] = ("[2] picture '그림 6': one can see through it", null, d => Photo(d).BlipFill!.Blip!.Append(new A.AlphaModulationFixed { Amount = 0 })), // [L04]
        ["photoTiny"] = ("[2] picture '그림 6': it has (nearly) no size", null, d => { var e = Photo(d).ShapeProperties!.Transform2D!.Extents!; (e.Cx, e.Cy) = (1, 1); }), // [L05]
        ["photoNew"] = ("[3] picture '그림 6': new; words in it are not read", null, d => // [W26]
        {
            var part = d.Slide(3).AddNewPart<ImagePart>("image/png", "rIdNew");
            using (var data = new MemoryStream(DesignDecks.Png(Colors.Red))) part.FeedData(data);
            var copy = (P.Picture)Photo(d).CloneNode(true);
            copy.BlipFill!.Blip!.Embed = "rIdNew";
            d.Tree(3).Append(copy);
        }),
        ["backgroundNew"] = ("[3] background picture: new; words in it are not read", null, d =>
        {
            var part = d.Slide(3).AddNewPart<ImagePart>("image/png", "rIdNew");
            using (var data = new MemoryStream(DesignDecks.Png(Colors.Red))) part.FeedData(data);
            d.Slide(3).Slide!.CommonSlideData!.Background = new P.Background(new P.BackgroundProperties(new A.BlipFill(new A.Blip { Embed = "rIdNew" }, new A.Stretch(new A.FillRectangle())), new A.EffectList()));
        }),
        ["logoOff"] = ("[2] " + LogoGone, null, d => Logo(d).ShapeProperties!.Transform2D!.Offset!.X = 90_000_000), // [L12]
        ["logoHidden"] = ("[2] " + LogoGone, null, d => Logo(d).NonVisualPictureProperties!.NonVisualDrawingProperties!.Hidden = true), // [L13]
        ["logoClear"] = ("[2] " + LogoGone, null, d => Logo(d).BlipFill!.Blip!.Append(new A.AlphaModulationFixed { Amount = 0 })), // [L14]
        ["logoCropped"] = ("[2] " + LogoGone, null, d => Logo(d).BlipFill!.Blip!.InsertAfterSelf(new A.SourceRectangle { Left = 60_000, Right = 39_999 })),
        ["logoTiny"] = ("[2] " + LogoGone, null, d => { var e = Logo(d).ShapeProperties!.Transform2D!.Extents!; (e.Cx, e.Cy) = (1, 1); }),
        ["layoutTextClear"] = ("[2] text \"산소망 예배\" of the layout or master: not shown any more", null, d =>
        {
            var run = d.Layout().Descendants<A.Run>().Single();
            (run.RunProperties ??= new()).PrependChild(new A.NoFill());
        }),
        ["animationOther"] = ("[1] animation: different", null, d => // [L06]
        {
            var (one, other) = (DesignDecks.Shape(d.Slide(1), 2), DesignDecks.Shape(d.Slide(1), 4));
            (one.NonVisualShapeProperties!.NonVisualDrawingProperties!.Id, other.NonVisualShapeProperties!.NonVisualDrawingProperties!.Id) = (4, 2);
        }),
        ["animationOfTheSlide"] = ("[3] animation: gone", SlideTiming, d => d.Slide(3).Slide!.Timing = null), // [mutation 19]
        ["soundIconGone"] = ("[2] sound or video: gone", DesignTricks.Sound, d => d.Tree(2).Descendants<P.Picture>().Last().Remove()), // [L01]
        ["soundNew"] = ("[2] sound or video: new", null, DesignTricks.Sound), // [L02]
        ["linkNew"] = ("[3] link to https://example.org/x: new", null, d => { d.Slide(3).AddHyperlinkRelationship(new Uri("https://example.org/x"), true, "rIdL"); LinkTo(d, "hlinkClick", "rIdL"); }), // [L07]
        ["linkHover"] = ("[3] link to https://example.org/x: gone", d => { d.Slide(3).AddHyperlinkRelationship(new Uri("https://example.org/x"), true, "rIdL"); LinkTo(d, "hlinkMouseOver", "rIdL"); }, d => d.Letters().RemoveAllChildren<A.HyperlinkOnMouseOver>()), // [mutation 31]
        ["linkSlide"] = ("[3] link to slide 1 ppaction://hlinksldjump: gone", d => SlideLink(d, 1), d => SlideLink(d, 2)), // [mutation 32]
        ["commentGone"] = ("[1] review comments: gone", Comments, d => d.Slide(1).SlideCommentsPart!.CommentList!.LastChild!.Remove()),
        ["commentsEmptied"] = ("[1] review comments: gone", Comments, d => d.Slide(1).SlideCommentsPart!.CommentList!.RemoveAllChildren()), // [L08]
        ["bulletInherited"] = ("[3] bullet or number '• (U+2022)': gone", BodyPlaceholder, NoMasterBullets), // [L09]
        ["slideHiddenInWords"] = ("[3] the slide is hidden now", null, d => d.Slide(3).Slide!.SetAttribute(new OpenXmlAttribute("show", "", "false"))), // [mutation 22]
        // The limits of "covered" and "outside" [mutations 25, 28-30]
        ["styledPanel"] = ("[3] text \"맺음\": may be covered", null, d =>
        {
            var panel = DesignDecks.Panel();
            panel.ShapeProperties!.RemoveAllChildren<A.SolidFill>();
            panel.Append(new P.ShapeStyle(DesignDecks.Rooted("<p:style><a:lnRef idx=\"0\"><a:srgbClr val=\"000000\"/></a:lnRef><a:fillRef idx=\"1\"><a:srgbClr val=\"000000\"/></a:fillRef><a:effectRef idx=\"0\"><a:srgbClr val=\"000000\"/></a:effectRef><a:fontRef idx=\"minor\"/></p:style>")));
            d.Tree(3).Append(panel);
        }),
        ["halfClearPanel"] = ("[3] text \"맺음\": may be covered", null, d => d.Tree(3).Append(DesignDecks.Panel(alpha: "<a:alpha val=\"60000\"/>"))), // [mutation 24]
        ["halfPanel"] = ("[3] text \"맺음\": may be covered", null, d => d.Tree(3).Append(DesignDecks.Panel("""<a:off x="457200" y="457200"/><a:ext cx="8000000" cy="1510000"/>"""))),
        ["groupPanel"] = ("[3] text \"맺음\": may be covered", null, d => d.Tree(3).Append(new P.GroupShape(DesignDecks.Rooted(
            $"""<p:grpSp><p:nvGrpSpPr><p:cNvPr id="91" name="묶음"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr><p:grpSpPr><a:xfrm><a:off x="0" y="0"/><a:ext cx="12192000" cy="6858000"/><a:chOff x="0" y="0"/><a:chExt cx="12192000" cy="6858000"/></a:xfrm><a:solidFill><a:srgbClr val="102040"/></a:solidFill></p:grpSpPr>{Regex.Replace(DesignDecks.Panel().OuterXml, "<a:solidFill>.*?</a:solidFill>", "<a:grpFill/>")}</p:grpSp>""")))),
        ["left"] = ("[3] text \"맺음\": reaches outside the slide", null, d => DesignDecks.Shape(d.Slide(3), 2).ShapeProperties!.Transform2D!.Offset!.X = -40_000),
        ["top"] = ("[3] text \"맺음\": reaches outside the slide", null, d => DesignDecks.Shape(d.Slide(3), 2).ShapeProperties!.Transform2D!.Offset!.Y = -40_000),
        ["right"] = ("[3] text \"맺음\": reaches outside the slide", null, d => DesignDecks.Shape(d.Slide(3), 2).ShapeProperties!.Transform2D!.Offset!.X = 4_232_000),
        ["bottom"] = ("[3] text \"맺음\": reaches outside the slide", null, d => DesignDecks.Shape(d.Slide(3), 2).ShapeProperties!.Transform2D!.Offset!.Y = 3_898_000),
        ["logoReachesOut"] = ("[2] picture '로고' of the layout or master (a logo?): reaches outside the slide", null, d => Logo(d).ShapeProperties!.Transform2D!.Offset!.X = 12_140_000),
    };

    public static TheoryData<string> UnseenKinds => [.. Unseen.Keys];

    [Theory]
    [MemberData(nameof(UnseenKinds))]
    public void WhatTheAudienceWouldNotSeeOrSeeNewIsTold(string kind)
    {
        var (said, before, change) = Unseen[kind];
        var told = Told(change, before);
        Assert.Contains(told, line => line.StartsWith(said, StringComparison.Ordinal));
    }

    // The other side of each limit: these change nothing the audience reads or sees.
    private static readonly Dictionary<string, (Action<PresentationDocument>? Before, Action<PresentationDocument> Change)> Harmless = new()
    {
        ["lessThanHalf"] = (null, d => d.Tree(2).Append(DesignDecks.Panel("""<a:off x="0" y="0"/><a:ext cx="100000" cy="29000"/>"""))), // [mutation 27]
        ["twoOverOnePlace"] = (null, d => { for (int i = 0; i < 2; i++) d.Tree(2).Append(DesignDecks.Panel("""<a:off x="0" y="0"/><a:ext cx="100000" cy="20000"/>""")); }),
        ["unfilledGroup"] = (null, d => d.Tree(3).Append(Group("""<a:off x="0" y="0"/><a:ext cx="12192000" cy="6858000"/>""", "", "<a:noFill/>", "<a:grpFill/>"))),
        ["unfilledTable"] = (null, d => TableOver(d)),
        ["unfilledTableStyle"] = (null, d => TableOver(d, "<a:tableStyleId>{2D5ABB26-0587-4C30-8999-92F81FD0307C}</a:tableStyleId>")),
        ["unfilledChart"] = (d =>
        {
            Chart(d, "출석");
            d.Slide(3).ChartParts.Single().ChartSpace!.GetFirstChild<DocumentFormat.OpenXml.Drawing.Charts.Chart>()!.InsertAfterSelf(new DocumentFormat.OpenXml.Drawing.Charts.ShapeProperties(new A.NoFill()));
            Over(d, 4_000_000);
        }, d => Over(d, 0)),
        ["emptyFrontBox"] = (null, d => { var panel = DesignDecks.Panel(); panel.ShapeProperties!.RemoveAllChildren<A.SolidFill>(); panel.ShapeProperties.Append(new A.NoFill()); d.Tree(3).Append(panel); }), // [mutation 26]
        ["clearPicture"] = (null, d =>
        {
            var panel = DesignDecks.Panel("""<a:off x="0" y="0"/><a:ext cx="100000" cy="60000"/>"""); // (over the picture, beside the words)
            panel.ShapeProperties!.ReplaceChild(new A.BlipFill(new A.Blip(new A.AlphaModulationFixed { Amount = 20_000 }) { Embed = "rIdImg" }, new A.Stretch(new A.FillRectangle())), panel.ShapeProperties.GetFirstChild<A.SolidFill>()!);
            d.Tree(2).Append(panel);
        }), // [mutation 23]
        ["hiddenPanel"] = (null, d => { var panel = DesignDecks.Panel(); panel.NonVisualShapeProperties!.NonVisualDrawingProperties!.Hidden = true; panel.NonVisualShapeProperties.NonVisualDrawingProperties.Name = ""; d.Tree(3).Append(panel); }),
        ["atTheEdge"] = (null, d => { var t = DesignDecks.Shape(d.Slide(3), 2).ShapeProperties!.Transform2D!.Offset!; (t.X, t.Y) = (-30_000, -30_000); }),
        ["atTheOtherEdge"] = (null, d => { var t = DesignDecks.Shape(d.Slide(3), 2).ShapeProperties!.Transform2D!.Offset!; (t.X, t.Y) = (4_222_000, 3_888_000); }),
        ["8pt"] = (null, d => d.Letters().FontSize = 800),
        ["newNumbers"] = (null, d => // every shape numbered anew, the animation with it: another program's file
        {
            DesignDecks.Shape(d.Slide(1), 2).NonVisualShapeProperties!.NonVisualDrawingProperties!.Id = 102;
            d.Slide(1).Slide!.Timing!.Descendants<P.ShapeTarget>().Single().ShapeId = "102";
        }),
        ["koreanCapitals"] = (null, d => d.Letters().Capital = A.TextCapsValues.All),
        ["masterBulletsOfAPlainBox"] = (MasterBullets, NoMasterBullets), // [L09 as the probe had it: a text box takes no body style, so nobody sees a change]
        ["newSlideIds"] = (null, d => { uint id = 700; foreach (var slide in d.PresentationPart!.Presentation!.SlideIdList!.Elements<P.SlideId>()) slide.Id = id++; }), // [mutation 5]
        ["language"] = (null, d => (d.Letters().Language, d.Letters().SpellingError) = ("en-US", true)), // [W24]
    };

    // A paragraph with a run for programs that know p14 and one for the others.
    private static void Formula(PresentationDocument d) => DesignDecks.Shape(d.Slide(3), 2).Descendants<A.Paragraph>().First().Append(new AlternateContent(
        """<mc:AlternateContent xmlns:mc="http://schemas.openxmlformats.org/markup-compatibility/2006" xmlns:a="http://schemas.openxmlformats.org/drawingml/2006/main" xmlns:p14="http://schemas.microsoft.com/office/powerpoint/2010/main"><mc:Choice Requires="p14"><a:r><a:rPr/><a:t>식</a:t></a:r></mc:Choice><mc:Fallback><a:r><a:rPr/><a:t>식</a:t></a:r></mc:Fallback></mc:AlternateContent>"""));

    private static void Over(PresentationDocument d, long y)
    {
        var place = d.Tree(3).Descendants<P.GraphicFrame>().Single().Transform!;
        (place.Offset!.X, place.Offset.Y, place.Extents!.Cx, place.Extents.Cy) = (0, y, 12_192_000, 6_858_000);
    }

    private static AlternateContent Two(string shown, string old) => new(
        $"""<mc:AlternateContent xmlns:mc="http://schemas.openxmlformats.org/markup-compatibility/2006" xmlns:p="http://schemas.openxmlformats.org/presentationml/2006/main" xmlns:p14="http://schemas.microsoft.com/office/powerpoint/2010/main"><mc:Choice Requires="p14"><p:transition spd="{shown}"/></mc:Choice><mc:Fallback><p:transition spd="{old}"/></mc:Fallback></mc:AlternateContent>""");

    public static TheoryData<string> HarmlessKinds => [.. Harmless.Keys];

    [Theory]
    [MemberData(nameof(HarmlessKinds))]
    public void WhatChangesNothingForTheAudienceIsNotTold(string kind)
    {
        var (before, change) = Harmless[kind];
        Assert.DoesNotContain(Told(change, before), line => !line.Contains(": new; words in it", StringComparison.Ordinal));
    }

    // What the church's own deck has already does not refuse the draft [mutations 3, 4, 20].
    [Fact]
    public void FaultsOfTheDeckItselfAreNotTheDrafts()
    {
        byte[] faulty = TestPackages.Change(DesignDecks.Edit(original, d => DesignDecks.Shape(d.Slide(1), 2).ShapeProperties!.Append(new A.Transform2D())), zip => TestPackages.Put(zip, "ppt/media/other.xyz", "x"));
        Assert.Empty(Told(faulty, TestPackages.Change(faulty, zip => TestPackages.Put(zip, "docProps/x.xml", "<x/>"))));
    }

    // --- M3: a font this PC does not have, wherever it is named ---

    [Theory]
    [InlineData("default")] // [L10]
    [InlineData("otherFolder")] // [P09]
    [InlineData("layout")]
    [InlineData("master")]
    [InlineData("theme")]
    [InlineData("chart")]
    [InlineData("smartArt")]
    [InlineData("complex")]
    [InlineData("symbol")]
    public void AFontThisPcDoesNotHaveIsFoundWhereverItIsNamed(string place)
    {
        static A.LatinFont Latin() => new() { Typeface = DesignTricks.Missing };
        byte[] from = place == "chart" ? DesignDecks.Edit(original, d => Chart(d, "출석")) : place == "smartArt" ? DesignTricks.SmartArt(original, "원래 글") : original;
        byte[] draft = DesignDecks.Edit(from, d =>
        {
            switch (place)
            {
                case "default": d.PresentationPart!.Presentation!.DefaultTextStyle = new P.DefaultTextStyle(new A.Level1ParagraphProperties(new A.DefaultRunProperties(Latin()))); break;
                case "layout": (d.Layout().Descendants<A.Run>().Single().RunProperties ??= new()).Append(Latin()); break;
                case "master": (d.Master().TextStyles ??= new()).OtherStyle = new P.OtherStyle(new A.Level1ParagraphProperties(new A.DefaultRunProperties(Latin()))); break;
                case "theme": d.Slide(1).SlideLayoutPart!.SlideMasterPart!.ThemePart!.Theme!.Descendants<A.MinorFont>().Single().LatinFont!.Typeface = DesignTricks.Missing; break;
                case "chart": d.Slide(3).ChartParts.Single().ChartSpace!.Descendants<A.Run>().Single().PrependChild(new A.RunProperties(Latin())); break;
                case "smartArt": d.Slide(3).DiagramDataParts.Single().DataModelRoot!.Descendants<A.RunProperties>().Single().Append(Latin()); break;
                case "complex": d.Letters().Append(new A.ComplexScriptFont { Typeface = DesignTricks.Missing }); break;
                case "symbol": d.Letters().Append(new A.SymbolFont { Typeface = DesignTricks.Missing }); break;
                case "otherFolder": d.Letters().Append(Latin()); break;
            }
        });
        if (place == "otherFolder") draft = TestPackages.Change(draft, zip =>
        {
            string part = zip.Entries.Single(e => e.FullName.StartsWith("ppt/slides/slide", StringComparison.Ordinal) && TestPackages.Read(zip, e.FullName).Contains(DesignTricks.Missing)).FullName, name = Path.GetFileName(part);
            foreach (string old in new[] { part, $"ppt/slides/_rels/{name}.rels" })
            {
                TestPackages.Put(zip, old.Replace("ppt/slides/", "ppt/pages/"), TestPackages.Read(zip, old));
                zip.GetEntry(old)!.Delete();
            }
            foreach (string n in zip.Entries.Select(e => e.FullName).Where(n => n.EndsWith(".rels", StringComparison.Ordinal) || n == "[Content_Types].xml").ToList()) TestPackages.Put(zip, n, TestPackages.Read(zip, n).Replace("slides/" + name, "pages/" + name));
        });
        Assert.Contains($"fonts this PC does not have ({DesignTricks.Missing})", Refusal(from, draft));
    }

    // The theme's own name for a font (+mn-lt), a font in other letters' case, and one only the notes use are nothing new.
    [Fact]
    public void AFontTheDeckHasAlreadyIsNotNew()
    {
        var asked = new List<string>();
        var tools = new DesignTools(root.Root, root.Jobs, new PowerPointHost(() => false)) { Installed = f => { asked.Add(f); return true; }, Draw = Tools.Draw };
        File.WriteAllBytes(deck, DesignDecks.Edit(original, d => d.Letters().Append(new A.LatinFont { Typeface = "Arial" })));
        var result = Answer(tools.DesignDraftTool(List, deck, Draft(DesignDecks.Edit(File.ReadAllBytes(deck), d =>
        {
            d.Letters().GetFirstChild<A.LatinFont>()!.Typeface = "ARIAL";
            d.Letters().Append(new A.EastAsianFont { Typeface = "+mn-ea" });
            (d.Slide(1).NotesSlidePart!.NotesSlide!.Descendants<A.Run>().Single().RunProperties ??= new()).Append(new A.LatinFont { Typeface = DesignTricks.Missing });
        })))).Result;
        Assert.Empty(result.NewFonts);
        Assert.Empty(asked);
    }

    // --- the file: sizes, a DTD, the draft's place, a failure on the way ---

    [Fact] // [P01, P02, mutations 0, 1]
    public void AnOversizedPartIsRefusedInTheDraftAndInTheDeck()
    {
        byte[] good = DesignDecks.Redesigned(original);
        // (not through the tool: its stand-in for PowerPoint reads both files too, and refuses the same)
        foreach (var (from, draft) in new[] { (original, DesignTricks.Oversized(good)), (DesignTricks.Oversized(original), good) })
        {
            string one = own.File("a.pptx"), other = own.File("b.pptx");
            File.WriteAllBytes(one, from);
            File.WriteAllBytes(other, draft);
            Assert.Contains("inflates to more than 64 MB", Assert.Throws<InvalidDataException>(() => DesignDraft.Compare(one, other, _ => true, long.MaxValue)).Message);
        }
    }

    [Theory] // [P03, L9]
    [InlineData(true)]
    [InlineData(false)]
    public void ADtdIsRefusedInTheServersOwnWords(bool inDraft)
    {
        static byte[] Dtd(byte[] deck) => TestPackages.Change(deck, zip =>
        {
            string part = DesignTricks.SlidePart(zip);
            TestPackages.Put(zip, part, "<!DOCTYPE a [<!ENTITY e \"x\">]>" + Regex.Replace(TestPackages.Read(zip, part), @"^\uFEFF?<\?xml.*?\?>", ""));
        });
        byte[] good = DesignDecks.Redesigned(original);
        string message = Refusal(inDraft ? original : Dtd(original), inDraft ? Dtd(good) : good);
        Assert.Contains((inDraft ? "The draft" : "The deck") + " is not taken: one of its XML parts is not well-formed or declares a DTD", message);
        Assert.DoesNotContain("DtdProcessing", message);
    }

    [Theory] // [D07, L6]
    [InlineData("service", "is in the church's folder")]
    [InlineData("link", "is in the church's folder")]
    [InlineData("working", "is in the church's folder")]
    [InlineData("library", "is in the church's folder")]
    public void ADraftInsideTheChurchsFoldersIsRefused(string place, string reason)
    {
        string path = place switch
        {
            "service" => Path.Combine(service, "2026", "초안.pptx"),
            "link" => Path.Combine(own.Path, "링크", "초안.pptx"),
            "working" => root.Folder.File("초안.pptx"),
            _ => root.Folder.File(@"찬송가\초안.pptx")
        };
        string library = Directory.CreateDirectory(Path.Combine(church.Path, "곡")).FullName;
        if (place == "library")
        {
            root.Folder.File(@"Admin\Mcp\service-prep.json", JsonSerializer.Serialize(new { songFolder = library }));
            path = Path.Combine(library, "초안.pptx");
        }
        string link = Path.Combine(own.Path, "링크");
        if (place == "link")
            using (var made = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("cmd.exe", $"/c mklink /J \"{link}\" \"{Path.Combine(service, "2026")}\"") { CreateNoWindow = true })!) made.WaitForExit();
        try
        {
            File.WriteAllBytes(path, DesignDecks.Redesigned(original));
            Assert.Contains(reason, Refused(() => Tools.DesignDraftTool(List, deck, path)));
        }
        finally { if (Directory.Exists(link)) Directory.Delete(link); }
    }

    // PowerPoint's own count against the file's, for the deck and the draft alike [mutation 42].
    [Fact]
    public void ASlidePowerPointLeavesOutOfBothIsNoticed()
    {
        var tools = new DesignTools(root.Root, root.Jobs, new PowerPointHost(() => false)) { Installed = _ => true, Draw = _ => [DesignDecks.Png(Colors.Red), DesignDecks.Png(Colors.Red)] };
        Assert.Contains("PowerPoint shows 2 slides", Refused(() => tools.DesignDraftTool(List, deck, Draft())));
    }

    // Every slide's pictures can be had, four pairs an answer, without PowerPoint and without a change; the note says how.
    [Fact]
    public void ThePicturesOfTheOtherSlidesComeWithASecondCall()
    {
        TestDecks.Build(deck, [.. Enumerable.Range(1, 10).Select(_ => TestDecks.Verse)]);
        byte[] ten = File.ReadAllBytes(deck);
        static byte[] Shade(int n, bool after) => DesignDecks.Png(Color.FromRgb((byte)n, (byte)(after ? 255 : 0), 0));
        int asked = 0;
        var drawing = new DesignTools(root.Root, root.Jobs, new PowerPointHost(() => false)) { Installed = _ => true, Draw = _ => { bool after = asked++ % 2 == 1; return [.. Enumerable.Range(1, 10).Select(n => Shade(n, after))]; } };
        var none = new DesignTools(root.Root, root.Jobs, new PowerPointHost(() => false)) { Draw = _ => throw new InvalidOperationException("nothing is drawn anew") };
        static byte[][] Pairs(params int[] slides) => [.. slides.SelectMany(n => new[] { Shade(n, false), Shade(n, true) })];
        static JsonElement Asked(string slides) => JsonSerializer.SerializeToElement(slides);

        var (first, pictures) = Answer(drawing.DesignDraftTool(List, deck, Draft(DesignDecks.Edit(ten, d => d.Tree(1).Append(DesignDecks.Panel())))));
        Assert.Equal(Pairs(1, 2, 3, 4), pictures);
        Assert.Contains($"job {first.Job} and slides \"5-8\", without draft", first.PicturesNote);
        Assert.Contains("every slide", first.Note);
        string before = State();
        var (second, more) = Answer(none.DesignDraftTool(List, deck, null, first.Job, Asked("5-8")));
        Assert.Equal(Pairs(5, 6, 7, 8), more);
        Assert.Contains("slides \"9-10\", without draft", second.PicturesNote);
        Assert.Equal(JsonSerializer.Serialize(first with { PicturesNote = null }), JsonSerializer.Serialize(second with { PicturesNote = null }));
        var (last, rest) = Answer(none.DesignDraftTool(List, deck, null, first.Job, Asked("9,10")));
        Assert.Equal(Pairs(9, 10), rest);
        Assert.DoesNotContain("without draft", last.PicturesNote);
        Assert.Equal(before, State());
        // Which ones the first answer shows can be said as well; and what cannot be answered.
        Assert.Equal(Pairs(7), Answer(drawing.DesignDraftTool(List, deck, Draft(DesignDecks.Edit(ten, d => d.Tree(2).Append(DesignDecks.Panel()))), first.Job, Asked("7"))).Pictures);
        Assert.Contains("is not a range of slides of this deck (1 to 10)", Refused(() => none.DesignDraftTool(List, deck, null, first.Job, Asked("11"))));
        Assert.Contains("is not a range of slides of this deck (1 to 10)", Refused(() => none.DesignDraftTool(List, deck, Draft(DesignDecks.Edit(ten, d => d.Tree(3).Append(DesignDecks.Panel()))), first.Job, Asked("11"))));
        Assert.Contains("Give draft", Refused(() => none.DesignDraftTool(List, deck, null, first.Job)));
        Assert.Contains("Give draft", Refused(() => none.DesignDraftTool(List, deck, null, null, Asked("5"))));
        string empty = Drafted0();
        Assert.Contains("has no draft of", Refused(() => none.DesignDraftTool(List, deck, null, empty, Asked("5"))));
    }

    [Theory] // [L7]
    [InlineData(false)]
    [InlineData(true)]
    public void AFailureWhileTheDraftIsStoredLeavesNoHalfOfIt(bool jobIsThere)
    {
        string? job = jobIsThere ? Drafted().Job : null;
        byte[] one = DesignDecks.Png(Colors.Red);
        int asked = 0;
        var tools = new DesignTools(root.Root, root.Jobs, new PowerPointHost(() => false)) { Installed = _ => true, Draw = _ => asked++ == 0 ? [one, one, one] : [one, one, null!] };
        string before = State();
        Assert.Throws<McpException>(() => tools.DesignDraftTool(List, deck, Draft(), job));
        Assert.Equal(before, State());
    }

    // Nothing of a draft stays in the temp folder, and one a killed server left there a day ago goes [mutations 44, 45].
    [Fact]
    public void TheTempFolderIsLeftEmpty()
    {
        string old = Directory.CreateDirectory(Path.Combine(RenderTools.RenderRoot, "design-old" + Guid.NewGuid().ToString("N")[..8])).FullName;
        Directory.SetCreationTimeUtc(old, DateTime.UtcNow.AddDays(-2));
        var used = new List<string>();
        var draw = Tools.Draw!;
        var tools = new DesignTools(root.Root, root.Jobs, new PowerPointHost(() => false)) { Installed = _ => true, Draw = path => { used.Add(Path.GetDirectoryName(path)!); return draw(path); } };
        tools.DesignDraftTool(List, deck, Draft());
        Assert.False(Directory.Exists(old));
        Assert.NotEmpty(used);
        Assert.All(used, folder => Assert.False(Directory.Exists(folder)));
    }

    // --- which deck: the sermon and the year ---

    [Theory] // [D03, D04, L4]
    [InlineData(@"2026\설 교.pptx")]
    [InlineData(@"2026\설_교.pptx")]
    [InlineData(@"2026\성탄 설 - 교 (최종).pptx")]
    [InlineData("2026\\설\uFE0F교.pptx")]
    [InlineData("2026\\설\u3164교.pptx")]
    [InlineData("2026\\설\u115F\u1160교.pptx")]
    [InlineData("2026\\설\uFFA0교.pptx")]
    [InlineData("2026\\설\u0323교.pptx")]
    [InlineData(@"2026\설교\1부.pptx")]
    [InlineData(@"2026\성탄 설교 자료\둘\1부.pptx")]
    [InlineData(@"2026\설 교\1부.pptx")]
    public void ASermonIsRefusedHoweverItsNameIsWritten(string name)
    {
        string sermon = church.File(@"성탄예배\" + name);
        File.Copy(deck, sermon);
        Recipe(new { redesignFiles = new[] { sermon }, serviceFolder = service });
        Assert.Contains("a sermon is never redesigned", Refused(() => Tools.DesignDraftTool(List, sermon, Draft())));
    }

    [Theory]
    [InlineData(@"2026\해설 교독문.pptx")]
    [InlineData(@"2026\설 교독문.pptx")]
    [InlineData(@"2026\해설 교.pptx")]
    public void ANameThatOnlyLooksLikeASermonIsTaken(string name)
    {
        string other = church.File(@"성탄예배\" + name);
        File.Copy(deck, other);
        Recipe(new { redesignFiles = new[] { other }, serviceFolder = service });
        Assert.Equal(other, Answer(Tools.DesignDraftTool(List, other, Draft())).Result.Path);
    }

    // Before the recipe is looked at: "the operator names the decks there" would be the wrong advice.
    [Fact]
    public void ASermonTheRecipeDoesNotNameIsSaidToBeOne() =>
        Assert.Contains("a sermon is never redesigned", Refused(() => Tools.DesignDraftTool(List, Path.Combine(service, "2026", "설교.pptx"), Draft())));

    [Theory] // [D05, D06, L5]
    [InlineData(@"2025\1부.pptx", false)]
    [InlineData(@"1부.pptx", false)]
    [InlineData(@"2028\1부.pptx", false)]
    [InlineData(@"2027\1부.pptx", true)]
    public void OnlyTheFolderOfThisYearOrTheNextIsTaken(string name, bool taken)
    {
        string path = church.File(@"성탄예배\" + name);
        File.Copy(deck, path);
        Recipe(new { redesignFiles = new[] { path }, serviceFolder = service });
        if (taken)
        {
            Assert.Equal(path, Answer(Tools.DesignDraftTool(List, path, Draft())).Result.Path);
            return;
        }
        string message = Refused(() => Tools.DesignDraftTool(List, path, Draft()));
        Assert.Contains("Only a deck in the folder of this service's year is redesigned", message);
        Assert.Contains(JobStore.YearFolderProblem(path, service, Then(), "Only a deck in the folder of this service's year is redesigned")!, message); // the one rule of all tools
        string job = Drafted0();
        Assert.Contains("Only a deck in the folder", Refused(() => Tools.DesignApply(List, path, job, true)));
    }

    [Fact] // [mutation 41]
    public void AnEntryThatIsNoPathDoesNotHideTheOthers()
    {
        Recipe(new { redesignFiles = new[] { "C:\\a\0b.pptx", "", @"\\server\a.pptx", deck }, serviceFolder = service });
        Assert.Equal(deck, Drafted().Path);
        // "C:Users\…" is no full path, though Windows would find the deck from the drive's own folder.
        Assert.Equal(deck, Path.GetFullPath(deck[..2] + deck[3..]));
        Recipe(new { redesignFiles = new[] { deck[..2] + deck[3..] }, serviceFolder = service });
        Assert.Contains("is not in the redesignFiles", Refused(() => Tools.DesignDraftTool(List, deck, Draft())));
    }

    // --- design_apply ---

    [Fact] // [L2, U02]
    public void ARefusedApplyDeletesNoOldBackup()
    {
        var draft = Drafted();
        Directory.CreateDirectory(Path.Combine(root.Jobs.BackupFolder, DateTime.Now.AddDays(-100).ToString("yyyyMMdd-HHmmss") + "-aaaaaaaa"));
        File.WriteAllBytes(deck, DesignDecks.Redesigned(original));
        var fresh = new DesignTools(root.Root, new JobStore(root.Root, () => false) { Now = Then }, new PowerPointHost(() => false));
        Assert.Contains("was changed after the draft was made", Refused(() => fresh.DesignApply(List, deck, draft.Job, true)));
    }

    [Fact] // [L3, U01]
    public void AJobWithADraftOfTodayIsNotPurged()
    {
        var draft = Drafted();
        string folder = Path.GetDirectoryName(Path.GetDirectoryName(draft.Draft))!, aged = Path.Combine(root.Jobs.BackupFolder, DateTime.Now.AddDays(-91).ToString("yyyyMMdd-HHmmss") + "-" + draft.Job);
        Directory.Move(folder, aged);
        DesignTools Fresh() => new(root.Root, new JobStore(root.Root, () => false) { Now = Then }, new PowerPointHost(() => false)) { Installed = _ => true, Draw = Tools.Draw };
        Fresh().DesignDraftTool(List, deck, Draft()); // another job: its first change purges
        Assert.True(Directory.Exists(aged));
        foreach (string file in Directory.GetFiles(aged, "*", SearchOption.AllDirectories)) File.SetLastWriteTime(file, DateTime.Now.AddDays(-91));
        Fresh().DesignDraftTool(List, deck, Draft());
        Assert.False(Directory.Exists(aged)); // an old draft goes with its job
    }

    // Two servers on two working folders whose recipes name one deck: the write lock is not shared, the deck's own is [mutation 48].
    [Fact]
    public async Task ADeckAServerOfAnotherWorkingFolderChangesIsRefused()
    {
        var draft = Drafted();
        using var other = new WriteRoot();
        var jobs = new JobStore(root.Root, () => false, TimeSpan.FromMilliseconds(100)) { Now = Then };
        var tools = new DesignTools(root.Root, jobs, new PowerPointHost(() => false)) { Installed = _ => true, Draw = Tools.Draw };
        await other.WhileHeld(deck, () =>
        {
            Assert.Contains($"is changing '{deck}' now", Assert.Throws<McpException>(() => tools.DesignApply(List, deck, draft.Job, true)).Message);
            Assert.Contains($"is changing '{deck}' now", Assert.Throws<McpException>(() => tools.DesignDraftTool(List, deck, Draft())).Message);
        });
        Assert.Equal(original, File.ReadAllBytes(deck));
        Assert.False(File.Exists(kept));
    }

    [Fact] // [mutation 40]
    public void AFailedApplyDoesNotDeleteWhatSomebodyPutInTheOldCopysPlace()
    {
        var draft = Drafted();
        root.Jobs.BeforeReplace = _ => { File.WriteAllText(kept, "the operator's own"); throw new IOException("disk full"); };
        Assert.Contains("disk full", Assert.Throws<McpException>(() => Tools.DesignApply(List, deck, draft.Job, true)).Message);
        Assert.Equal("the operator's own", File.ReadAllText(kept));
        Assert.Equal(original, File.ReadAllBytes(deck));
    }

    [Fact] // [mutation 46]
    public void AnOldCopyTheJobCouldNotRecordIsSaid()
    {
        var draft = Drafted();
        string manifest = Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(draft.Draft))!, "manifest.json");
        root.Jobs.BeforeReplace = _ => File.SetAttributes(manifest, FileAttributes.ReadOnly);
        try
        {
            var done = Tools.DesignApply(List, deck, draft.Job, true);
            Assert.Contains("could not record that copy", done.Note);
            Assert.Equal(original, File.ReadAllBytes(kept));
            Assert.Equal(draft.DraftSha256, Bytes.Sha(deck));
        }
        finally { File.SetAttributes(manifest, FileAttributes.Normal); }
    }

    // The recipe's own order: this year's words first, then the design, in one job. The restore takes both off; only the old copy
    // has this year's words in the old design, and the answer says so [O10, M4].
    [Fact]
    public void AfterWordsAndDesignInOneJobOnlyTheOldCopyKeepsThisYearsWords()
    {
        Recipe(new { redesignFiles = new[] { deck }, editableFiles = new[] { deck }, serviceFolder = service });
        var edit = root.Tools.PptxEdit(deck, [new("move_slide", 3, To: 1)]);
        byte[] thisYear = File.ReadAllBytes(deck);
        Tools.DesignDraftTool(List, deck, Draft(DesignDecks.Redesigned(thisYear)), edit.Job);
        var done = Tools.DesignApply(List, deck, edit.Job, true);
        Assert.Contains($"{Path.GetFileName(kept)} is the deck as it was right before this design, with its words of now", done.Note);
        Assert.Contains($"copies {Path.GetFileName(kept)} over {Path.GetFileName(deck)}", done.Note);
        Assert.Contains("also takes back what this job changed before the design", done.Note);
        root.Tools.BackupRestore(edit.Job);
        Assert.Equal(original, File.ReadAllBytes(deck));
        Assert.Equal(thisYear, File.ReadAllBytes(kept));
        File.Copy(kept, deck, overwrite: true); // the way the note names
        Assert.Equal(thisYear, File.ReadAllBytes(deck));
    }

    // --- decks of any size, and the backup that keeps a version once (join with the large decks of a122) ---

    private const int Mb = 1024 * 1024;

    [Fact]
    public void ALargeDeckIsDraftedAndAppliedAndNeverWholeInMemory()
    {
        File.Delete(deck);
        TestDecks.WithVideo(deck, 80 * Mb);
        string draft = own.File("새 디자인.pptx"), was = Bytes.Sha(deck);
        File.Copy(deck, draft);
        using (var document = PresentationDocument.Open(draft, true))
            document.Slide(3).Slide!.CommonSlideData!.Background = new P.Background(new P.BackgroundProperties(new A.SolidFill(new A.RgbColorModelHex { Val = "203864" }), new A.EffectList()));
        long Taken(Action act)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            act();
            return GC.GetAllocatedBytesForCurrentThread() - before;
        }
        string job = "";
        var tools = new DesignTools(root.Root, root.Jobs, new PowerPointHost(() => false)) { Installed = _ => true, Draw = _ => [.. Enumerable.Repeat(DesignDecks.Png(Colors.Red), 3)] };
        Assert.InRange(Taken(() => job = Answer(tools.DesignDraftTool(List, deck, draft)).Result.Job), 1, 60 * Mb);
        Assert.InRange(Taken(() => Tools.DesignApply(List, deck, job, true)), 1, 20 * Mb);
        Assert.Equal((Bytes.Sha(draft), was), (Bytes.Sha(deck), Bytes.Sha(kept)));
        root.Tools.BackupRestore(job);
        Assert.Equal(was, Bytes.Sha(deck));
    }

    [Fact]
    public void TooLittleRoomIsRefusedBeforeAnythingIsWritten()
    {
        string draft = Draft();
        long both = new FileInfo(deck).Length + new FileInfo(draft).Length, larger = Math.Max(new FileInfo(deck).Length, new FileInfo(draft).Length);
        void Free(long temp, long rest) => root.Jobs.Limits = new() { FreeSpace = path => path == RenderTools.RenderRoot ? temp : rest, Drive = path => path };
        Free(both + larger - 1, long.MaxValue);
        Assert.Contains("Nothing was drafted", Refused(() => Tools.DesignDraftTool(List, deck, draft)));
        Free(long.MaxValue, new FileInfo(draft).Length - 1);
        Assert.Contains("Nothing was drafted", Refused(() => Tools.DesignDraftTool(List, deck, draft)));
        Free(both + larger, new FileInfo(draft).Length);
        string job = Answer(Tools.DesignDraftTool(List, deck, draft)).Result.Job;
        Free(0, both - 1);
        Assert.Contains("this new design needs", Refused(() => Tools.DesignApply(List, deck, job, true)));
        Free(0, both);
        Tools.DesignApply(List, deck, job, true);
    }

    // The job changed the deck, then somebody else did, then the design came: that version is kept once however often the apply is tried,
    // the old copy has it, and the restore goes to before the job.
    [Fact]
    public void AnotherProgramsVersionIsKeptOnceAndBothWaysBackHold()
    {
        Recipe(new { redesignFiles = new[] { deck }, editableFiles = new[] { deck }, serviceFolder = service });
        string job = root.Tools.PptxEdit(deck, [new("move_slide", 3, To: 1)]).Job;
        byte[] theirs = DesignDecks.Edit(File.ReadAllBytes(deck), d => DesignDecks.Run(d.Slide(1), 2).Text!.Text = "운영자의 글");
        File.WriteAllBytes(deck, theirs);
        Drafted(DesignDecks.Redesigned(theirs), job);
        string Copies() => string.Join(' ', Directory.GetFiles(root.Jobs.FolderFound(job)!, "*-성탄예배-1부.pptx").Select(Path.GetFileName).Order(StringComparer.Ordinal));
        root.Jobs.BeforeReplace = _ => throw new IOException("a full drive");
        Assert.ThrowsAny<Exception>(() => Tools.DesignApply(List, deck, job, true));
        Assert.Equal(theirs, File.ReadAllBytes(deck));
        Assert.Equal([deck], Directory.GetFiles(Path.GetDirectoryName(deck)!)); // no old copy, no temp file
        Assert.Empty(Directory.GetFiles(Path.Combine(root.Mcp, "temp")));
        string copies = Copies();
        Assert.Equal(2, copies.Split(' ').Length);

        root.Jobs.BeforeReplace = null;
        Tools.DesignApply(List, deck, job, true);
        Assert.Equal(copies, Copies());
        Assert.Equal(theirs, File.ReadAllBytes(kept));
        Assert.Empty(Directory.GetFiles(Path.Combine(root.Mcp, "temp")));
        Assert.Contains("that version is kept", root.Tools.BackupRestore(job).Note);
        Assert.Equal(original, File.ReadAllBytes(deck));
        Assert.Equal(theirs, File.ReadAllBytes(kept));
    }

    // A server that is ended in the middle of an apply leaves a record of its temp file, so the next edit there can remove it.
    [Fact]
    public void TheTempFileOfAnApplyIsRecordedWithWhatIsInIt()
    {
        var draft = Drafted();
        string? record = null;
        root.Jobs.BeforeReplace = _ => record = File.ReadAllText(Directory.GetFiles(Path.Combine(root.Mcp, "temp")).Single());
        Tools.DesignApply(List, deck, draft.Job, true);
        Assert.StartsWith(deck + ".", record);
        Assert.EndsWith(draft.DraftSha256, record);
    }
}
