using DocumentFormat.OpenXml.Packaging;
using P = DocumentFormat.OpenXml.Presentation;

namespace Axicultus.Mcp;

/// <summary>
/// The empty 16:9 deck picture_deck_create (a122) puts its pictures into: a black master with one empty layout and one empty
/// slide, which goes again when the picture slides are in. Made without PowerPoint.
/// </summary>
internal static class PictureDeck
{
    private const string Ns = """xmlns:a="http://schemas.openxmlformats.org/drawingml/2006/main" xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships" xmlns:p="http://schemas.openxmlformats.org/presentationml/2006/main" """;
    private const string Tree = """<p:spTree><p:nvGrpSpPr><p:cNvPr id="1" name=""/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr><p:grpSpPr><a:xfrm><a:off x="0" y="0"/><a:ext cx="0" cy="0"/><a:chOff x="0" y="0"/><a:chExt cx="0" cy="0"/></a:xfrm></p:grpSpPr></p:spTree>""";
    private const string OwnMap = "<p:clrMapOvr><a:masterClrMapping/></p:clrMapOvr>";
    private const string Fill = """<a:solidFill><a:schemeClr val="phClr"/></a:solidFill>""";
    private const string Line = $"""<a:ln w="9525">{Fill}</a:ln>""";
    private const string Effect = "<a:effectStyle><a:effectLst/></a:effectStyle>";
    private const string Font = """<a:latin typeface="맑은 고딕"/><a:ea typeface="맑은 고딕"/><a:cs typeface=""/>""";

    /// <summary>One slide a picture, in their order, as picture_slide makes it. <paramref name="made"/> is the new file, in a folder
    /// of its own that the caller deletes.</summary>
    public static (PptxDocument ReadBack, List<string> Changes) Make(string made, IReadOnlyList<DeckPicture> pictures, string scoresFolder, DeckLimits? limits = null)
    {
        var changes = new List<string>();
        string empty = made + ".empty.pptx";
        Empty(empty);
        var (_, readBack, _, _) = PptxEditor.Edit(empty, made,
            [.. pictures.Select((p, i) => new PptxOperation("picture_slide", After: i + 1, Picture: p.Picture, Caption: p.Caption, AltText: p.AltText)), new("delete_slide", Slide: 1)],
            new ShrinkRefitUnavailable(), scoresFolder, changes, limits);
        return (readBack, changes);
    }

    private static void Empty(string path)
    {
        using (var document = PresentationDocument.Create(path, DocumentFormat.OpenXml.PresentationDocumentType.Presentation))
        {
            var presentation = document.AddPresentationPart();
            var master = presentation.AddNewPart<SlideMasterPart>("rId1");
            var layout = master.AddNewPart<SlideLayoutPart>("rId1");
            layout.SlideLayout = new P.SlideLayout($"""<p:sldLayout {Ns} type="blank" preserve="1"><p:cSld name="Blank">{Tree}</p:cSld>{OwnMap}</p:sldLayout>""");
            layout.AddPart(master, "rId1");
            master.AddNewPart<ThemePart>("rId2").Theme = new($"""
                <a:theme {Ns} name="Pictures"><a:themeElements>
                  <a:clrScheme name="Pictures"><a:dk1><a:srgbClr val="000000"/></a:dk1><a:lt1><a:srgbClr val="FFFFFF"/></a:lt1><a:dk2><a:srgbClr val="44546A"/></a:dk2><a:lt2><a:srgbClr val="E7E6E6"/></a:lt2><a:accent1><a:srgbClr val="4472C4"/></a:accent1><a:accent2><a:srgbClr val="ED7D31"/></a:accent2><a:accent3><a:srgbClr val="A5A5A5"/></a:accent3><a:accent4><a:srgbClr val="FFC000"/></a:accent4><a:accent5><a:srgbClr val="5B9BD5"/></a:accent5><a:accent6><a:srgbClr val="70AD47"/></a:accent6><a:hlink><a:srgbClr val="0563C1"/></a:hlink><a:folHlink><a:srgbClr val="954F72"/></a:folHlink></a:clrScheme>
                  <a:fontScheme name="Pictures"><a:majorFont>{Font}</a:majorFont><a:minorFont>{Font}</a:minorFont></a:fontScheme>
                  <a:fmtScheme name="Pictures"><a:fillStyleLst>{Fill}{Fill}{Fill}</a:fillStyleLst><a:lnStyleLst>{Line}{Line}{Line}</a:lnStyleLst><a:effectStyleLst>{Effect}{Effect}{Effect}</a:effectStyleLst><a:bgFillStyleLst>{Fill}{Fill}{Fill}</a:bgFillStyleLst></a:fmtScheme>
                </a:themeElements></a:theme>
                """);
            // (light text on the black background)
            master.SlideMaster = new P.SlideMaster($"""
                <p:sldMaster {Ns}><p:cSld><p:bg><p:bgPr><a:solidFill><a:srgbClr val="000000"/></a:solidFill><a:effectLst/></p:bgPr></p:bg>{Tree}</p:cSld>
                  <p:clrMap bg1="dk1" tx1="lt1" bg2="dk2" tx2="lt2" accent1="accent1" accent2="accent2" accent3="accent3" accent4="accent4" accent5="accent5" accent6="accent6" hlink="hlink" folHlink="folHlink"/>
                  <p:sldLayoutIdLst><p:sldLayoutId id="2147483649" r:id="rId1"/></p:sldLayoutIdLst></p:sldMaster>
                """);
            var slide = presentation.AddNewPart<SlidePart>("rId2");
            slide.Slide = new P.Slide($"<p:sld {Ns}><p:cSld>{Tree}</p:cSld>{OwnMap}</p:sld>");
            slide.AddPart(layout, "rId1");
            presentation.Presentation = new P.Presentation($"""
                <p:presentation {Ns}><p:sldMasterIdLst><p:sldMasterId id="2147483648" r:id="rId1"/></p:sldMasterIdLst><p:sldIdLst><p:sldId id="256" r:id="rId2"/></p:sldIdLst>
                  <p:sldSz cx="12192000" cy="6858000"/><p:notesSz cx="6858000" cy="9144000"/></p:presentation>
                """);
        }
    }
}
