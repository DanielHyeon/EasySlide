using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Validation;
using A = DocumentFormat.OpenXml.Drawing;
using P = DocumentFormat.OpenXml.Presentation;

namespace Axicultus.Mcp.Tests;

/// <summary>A small sermon deck as PowerPoint writes one: theme, master, layout, notes master, three slides with notes, a
/// picture, a verse box that shrinks on overflow, a title whose runs differ in size, a category shape with fill and line.</summary>
public static class TestDecks
{
    private const string Ns = """xmlns:a="http://schemas.openxmlformats.org/drawingml/2006/main" xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships" xmlns:p="http://schemas.openxmlformats.org/presentationml/2006/main" """;
    private const string Daum = """<a:latin typeface="다음_SemiBold" panose="020B0600000101010101"/><a:ea typeface="다음_SemiBold"/>""";
    private const string Group = """<p:nvGrpSpPr><p:cNvPr id="1" name=""/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr><p:grpSpPr><a:xfrm><a:off x="0" y="0"/><a:ext cx="0" cy="0"/><a:chOff x="0" y="0"/><a:chExt cx="0" cy="0"/></a:xfrm></p:grpSpPr>""";

    public static string Box(uint id, string name, string bodyPr, string paragraphs, string fill = "") => $"""
        <p:sp><p:nvSpPr><p:cNvPr id="{id}" name="{name}"/><p:cNvSpPr txBox="1"/><p:nvPr/></p:nvSpPr>
          <p:spPr><a:xfrm><a:off x="457200" y="457200"/><a:ext cx="8000000" cy="3000000"/></a:xfrm><a:prstGeom prst="rect"><a:avLst/></a:prstGeom>{fill}</p:spPr>
          <p:txBody>{bodyPr}<a:lstStyle/>{paragraphs}</p:txBody></p:sp>
        """;

    // Verse: a bold white reference over a yellow body (a theme colour with a modifier), outline and shadow on the runs.
    public static readonly string Verse = Box(2, "TextBox 2", """<a:bodyPr wrap="square" rtlCol="0"><a:normAutofit fontScale="85000" lnSpcReduction="20000"/></a:bodyPr>""",
        $"""
        <a:p><a:pPr algn="ctr"><a:lnSpc><a:spcPct val="150000"/></a:lnSpc></a:pPr><a:r><a:rPr lang="ko-KR" altLang="en-US" sz="5000" b="1" dirty="0"><a:ln w="12700"><a:solidFill><a:srgbClr val="000000"/></a:solidFill></a:ln><a:solidFill><a:srgbClr val="FFFFFF"/></a:solidFill><a:effectLst><a:outerShdw blurRad="38100" dist="38100" dir="2700000" algn="tl"><a:prstClr val="black"><a:alpha val="43137"/></a:prstClr></a:outerShdw></a:effectLst>{Daum}</a:rPr><a:t>■ 16-18절</a:t></a:r></a:p>
        <a:p><a:pPr algn="just"/><a:r><a:rPr lang="ko-KR" altLang="en-US" sz="6000" dirty="0"><a:solidFill><a:schemeClr val="accent4"><a:lumMod val="75000"/></a:schemeClr></a:solidFill>{Daum}</a:rPr><a:t>항상 기뻐하라</a:t></a:r><a:endParaRPr lang="ko-KR" altLang="en-US" sz="6000" dirty="0"><a:solidFill><a:schemeClr val="accent4"><a:lumMod val="75000"/></a:schemeClr></a:solidFill>{Daum}</a:endParaRPr></a:p>
        """);

    // Title line: "□ " at 56 pt and the title at 54 pt in one paragraph; the box does not shrink.
    public static readonly string Title = Box(4, "TextBox 4", """<a:bodyPr wrap="square"><a:spAutoFit/></a:bodyPr>""",
        $"""<a:p><a:r><a:rPr lang="ko-KR" altLang="en-US" sz="5600" b="1"><a:solidFill><a:srgbClr val="FFFFFF"/></a:solidFill>{Daum}</a:rPr><a:t>□ </a:t></a:r><a:r><a:rPr lang="ko-KR" altLang="en-US" sz="5400" b="1"><a:solidFill><a:srgbClr val="FFFFFF"/></a:solidFill>{Daum}</a:rPr><a:t>설교 제목</a:t></a:r></a:p>""");

    // Category shape: its fill and line are the shape's, the text is in 맑은 고딕 with a preset colour.
    public static readonly string Category = Box(5, "순서도: 수행의 시작/종료 3", "<a:bodyPr rtlCol=\"0\" anchor=\"ctr\"/>",
        """<a:p><a:pPr algn="ctr"/><a:r><a:rPr lang="ko-KR" altLang="en-US" sz="2800"><a:solidFill><a:prstClr val="white"/></a:solidFill><a:latin typeface="맑은 고딕"/><a:ea typeface="맑은 고딕"/></a:rPr><a:t>예 배</a:t></a:r></a:p>""",
        """<a:solidFill><a:srgbClr val="C00000"/></a:solidFill><a:ln w="28575"><a:solidFill><a:schemeClr val="bg1"/></a:solidFill></a:ln>""");

    // News: shaped like the hand-made news box (full width, 360000 side insets, shrink on overflow, 150% line spacing): a
    // 48 pt title behind a Wingdings bullet hung at marL 685800 / indent -685800, then a 44 pt body paragraph with no marL.
    // Dark text on the white slide, the title blue behind a red bullet, so a picture of the slide shows where the letters start.
    public static readonly string News = $"""
        <p:sp><p:nvSpPr><p:cNvPr id="3" name="TextBox 2"/><p:cNvSpPr txBox="1"/><p:nvPr/></p:nvSpPr>
          <p:spPr><a:xfrm><a:off x="0" y="1260000"/><a:ext cx="12192000" cy="5598000"/></a:xfrm><a:prstGeom prst="rect"><a:avLst/></a:prstGeom><a:noFill/></p:spPr>
          <p:txBody><a:bodyPr wrap="square" lIns="360000" tIns="0" rIns="360000" bIns="0" rtlCol="0"><a:normAutofit/></a:bodyPr><a:lstStyle/>
            <a:p><a:pPr marL="685800" indent="-685800" eaLnBrk="1" latinLnBrk="1" hangingPunct="1"><a:lnSpc><a:spcPct val="150000"/></a:lnSpc><a:buClr><a:srgbClr val="FF0000"/></a:buClr><a:buFont typeface="Wingdings" pitchFamily="2" charset="2"/><a:buChar char="ü"/></a:pPr><a:r><a:rPr lang="ko-KR" altLang="en-US" sz="4800" dirty="0"><a:solidFill><a:srgbClr val="0000C0"/></a:solidFill>{Daum}</a:rPr><a:t>소식 제목</a:t></a:r></a:p>
            <a:p><a:pPr eaLnBrk="1" latinLnBrk="1" hangingPunct="1"><a:lnSpc><a:spcPct val="150000"/></a:lnSpc></a:pPr><a:r><a:rPr lang="ko-KR" altLang="en-US" sz="4400" dirty="0"><a:solidFill><a:srgbClr val="000000"/></a:solidFill>{Daum}</a:rPr><a:t>    소식 본문</a:t></a:r><a:endParaRPr lang="ko-KR" altLang="en-US" sz="4400" dirty="0"><a:solidFill><a:srgbClr val="000000"/></a:solidFill>{Daum}</a:endParaRPr></a:p>
          </p:txBody></p:sp>
        """;

    public static readonly string Picture = """
        <p:pic><p:nvPicPr><p:cNvPr id="7" name="그림 6"/><p:cNvPicPr><a:picLocks noChangeAspect="1"/></p:cNvPicPr><p:nvPr/></p:nvPicPr>
          <p:blipFill><a:blip r:embed="rIdImg"/><a:stretch><a:fillRect/></a:stretch></p:blipFill>
          <p:spPr><a:xfrm><a:off x="0" y="0"/><a:ext cx="100000" cy="100000"/></a:xfrm><a:prstGeom prst="rect"><a:avLst/></a:prstGeom></p:spPr></p:pic>
        """;

    private static readonly byte[] Png = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8BQDwAEhQGAhKmMIQAAAABJRU5ErkJggg==");

    /// <summary>Three slides: 1 verse, title and category; 2 a picture and a verse; 3 an ending line. Slides 1 and 2 have notes.</summary>
    public static string Sermon(TempFolder folder, string relative = @"주일예배\설교-주일오전.pptx") =>
        Build(folder.File(relative), [Verse + Title + Category, Picture + Verse, Box(2, "TextBox 2", "<a:bodyPr/>", "<a:p><a:r><a:rPr lang=\"ko-KR\" sz=\"4800\"/><a:t>맺음</a:t></a:r></a:p>")]);

    /// <summary>The sermon deck with a video of that size on slide 3, its bytes stored after the slides as PowerPoint does. Over an
    /// existing file.</summary>
    public static string WithVideo(string path, long size)
    {
        string small = path + ".small";
        Build(small, [Verse + Title + Category, Picture + Verse, Box(2, "TextBox 2", "<a:bodyPr/>", "<a:p><a:r><a:rPr lang=\"ko-KR\" sz=\"4800\"/><a:t>맺음</a:t></a:r></a:p>")]);
        using (var document = PresentationDocument.Open(small, true))
        {
            var video = document.CreateMediaDataPart("video/mp4", ".mp4");
            video.FeedData(new MemoryStream([1]));
            var slide = (SlidePart)document.PresentationPart!.GetPartById("rId22");
            slide.AddVideoReferenceRelationship(video);
            slide.AddMediaReferenceRelationship(video);
        }
        using (var source = System.IO.Compression.ZipFile.OpenRead(small))
        using (var target = new System.IO.Compression.ZipArchive(File.Create(path), System.IO.Compression.ZipArchiveMode.Create))
        {
            var block = new byte[1024 * 1024];
            new Random(7).NextBytes(block);
            foreach (var entry in source.Entries.OrderBy(IsVideo))
            {
                using var to = target.CreateEntry(entry.FullName, IsVideo(entry) ? System.IO.Compression.CompressionLevel.NoCompression : System.IO.Compression.CompressionLevel.Optimal).Open();
                using var from = entry.Open();
                if (!IsVideo(entry)) from.CopyTo(to);
                else
                    for (long left = size, n = 0; left > 0; left -= block.Length, n++)
                    {
                        BitConverter.TryWriteBytes(block, n);
                        to.Write(block, 0, (int)Math.Min(left, block.Length));
                    }
            }
        }
        File.Delete(small);
        return path;
    }

    private static bool IsVideo(System.IO.Compression.ZipArchiveEntry entry) => entry.FullName.EndsWith(".mp4", StringComparison.Ordinal);

    public static string VideoSha(string path)
    {
        using var zip = System.IO.Compression.ZipFile.OpenRead(path);
        using var video = zip.Entries.Single(IsVideo).Open();
        return Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(video));
    }

    // A body placeholder on the layout that shrinks on overflow, and a slide placeholder that says nothing of its own.
    public const string LayoutBody = """
        <p:sp><p:nvSpPr><p:cNvPr id="2" name="Text Placeholder 1"/><p:cNvSpPr><a:spLocks noGrp="1"/></p:cNvSpPr><p:nvPr><p:ph type="body" idx="1"/></p:nvPr></p:nvSpPr>
          <p:spPr><a:xfrm><a:off x="457200" y="1600200"/><a:ext cx="8229600" cy="4525963"/></a:xfrm></p:spPr>
          <p:txBody><a:bodyPr><a:normAutofit/></a:bodyPr><a:lstStyle/><a:p><a:endParaRPr lang="ko-KR"/></a:p></p:txBody></p:sp>
        """;

    public const string SlideBody = """
        <p:sp><p:nvSpPr><p:cNvPr id="3" name="내용 개체 틀 2"/><p:cNvSpPr><a:spLocks noGrp="1"/></p:cNvSpPr><p:nvPr><p:ph idx="1"/></p:nvPr></p:nvSpPr>
          <p:spPr/><p:txBody><a:bodyPr/><a:lstStyle/><a:p><a:r><a:rPr lang="ko-KR" altLang="en-US"/><a:t>광고 본문</a:t></a:r></a:p></p:txBody></p:sp>
        """;

    public static string Build(string path, string[] slides, string layoutShapes = "")
    {
        using var document = PresentationDocument.Create(path, DocumentFormat.OpenXml.PresentationDocumentType.Presentation);
        var presentation = document.AddPresentationPart();
        var master = presentation.AddNewPart<SlideMasterPart>("rId1");
        var layout = master.AddNewPart<SlideLayoutPart>("rId1");
        layout.SlideLayout = new P.SlideLayout($"""<p:sldLayout {Ns} preserve="1"><p:cSld name="Blank"><p:spTree>{Group}{layoutShapes}</p:spTree></p:cSld><p:clrMapOvr><a:masterClrMapping/></p:clrMapOvr></p:sldLayout>""");
        layout.AddPart(master, "rId1");
        var theme = master.AddNewPart<ThemePart>("rId2");
        theme.Theme = Theme();
        master.SlideMaster = new P.SlideMaster($"""
            <p:sldMaster {Ns}><p:cSld><p:bg><p:bgRef idx="1001"><a:schemeClr val="bg1"/></p:bgRef></p:bg><p:spTree>{Group}</p:spTree></p:cSld>
              <p:clrMap bg1="lt1" tx1="dk1" bg2="lt2" tx2="dk2" accent1="accent1" accent2="accent2" accent3="accent3" accent4="accent4" accent5="accent5" accent6="accent6" hlink="hlink" folHlink="folHlink"/>
              <p:sldLayoutIdLst><p:sldLayoutId id="2147483649" r:id="rId1"/></p:sldLayoutIdLst></p:sldMaster>
            """);
        var notesMaster = presentation.AddNewPart<NotesMasterPart>("rId10");
        notesMaster.AddNewPart<ThemePart>("rId1").Theme = Theme();
        notesMaster.NotesMaster = new P.NotesMaster($"""
            <p:notesMaster {Ns}><p:cSld><p:spTree>{Group}</p:spTree></p:cSld>
              <p:clrMap bg1="lt1" tx1="dk1" bg2="lt2" tx2="dk2" accent1="accent1" accent2="accent2" accent3="accent3" accent4="accent4" accent5="accent5" accent6="accent6" hlink="hlink" folHlink="folHlink"/></p:notesMaster>
            """);
        var ids = new List<string>();
        for (int i = 0; i < slides.Length; i++)
        {
            string id = $"rId{20 + i}";
            var slide = presentation.AddNewPart<SlidePart>(id);
            slide.Slide = new P.Slide($"""<p:sld {Ns}><p:cSld><p:spTree>{Group}{slides[i]}</p:spTree></p:cSld><p:clrMapOvr><a:masterClrMapping/></p:clrMapOvr></p:sld>""");
            slide.AddPart(layout, "rId1");
            if (slides[i].Contains("rIdImg", StringComparison.Ordinal))
                using (var stream = slide.AddNewPart<ImagePart>("image/png", "rIdImg").GetStream(FileMode.Create)) stream.Write(Png);
            if (i < 2)
            {
                var notes = slide.AddNewPart<NotesSlidePart>("rIdNotes");
                notes.NotesSlide = new P.NotesSlide($"""<p:notes {Ns}><p:cSld><p:spTree>{Group}</p:spTree></p:cSld><p:clrMapOvr><a:masterClrMapping/></p:clrMapOvr></p:notes>""");
                notes.AddPart(notesMaster, "rId1");
                notes.AddPart(slide, "rId2");
            }
            ids.Add($"""<p:sldId id="{256 + i}" r:id="{id}"/>""");
        }
        presentation.Presentation = new P.Presentation($"""
            <p:presentation {Ns} saveSubsetFonts="1"><p:sldMasterIdLst><p:sldMasterId id="2147483648" r:id="rId1"/></p:sldMasterIdLst>
              <p:notesMasterIdLst><p:notesMasterId r:id="rId10"/></p:notesMasterIdLst><p:sldIdLst>{string.Concat(ids)}</p:sldIdLst>
              <p:sldSz cx="12192000" cy="6858000"/><p:notesSz cx="6858000" cy="9144000"/></p:presentation>
            """);
        return path;
    }

    private static A.Theme Theme() => new($"""
        <a:theme {Ns} name="Office"><a:themeElements>
          <a:clrScheme name="Office"><a:dk1><a:sysClr val="windowText" lastClr="000000"/></a:dk1><a:lt1><a:sysClr val="window" lastClr="FFFFFF"/></a:lt1><a:dk2><a:srgbClr val="44546A"/></a:dk2><a:lt2><a:srgbClr val="E7E6E6"/></a:lt2><a:accent1><a:srgbClr val="4472C4"/></a:accent1><a:accent2><a:srgbClr val="ED7D31"/></a:accent2><a:accent3><a:srgbClr val="A5A5A5"/></a:accent3><a:accent4><a:srgbClr val="FFC000"/></a:accent4><a:accent5><a:srgbClr val="5B9BD5"/></a:accent5><a:accent6><a:srgbClr val="70AD47"/></a:accent6><a:hlink><a:srgbClr val="0563C1"/></a:hlink><a:folHlink><a:srgbClr val="954F72"/></a:folHlink></a:clrScheme>
          <a:fontScheme name="Office"><a:majorFont><a:latin typeface="Calibri Light"/><a:ea typeface=""/><a:cs typeface=""/></a:majorFont><a:minorFont><a:latin typeface="Calibri"/><a:ea typeface=""/><a:cs typeface=""/></a:minorFont></a:fontScheme>
          <a:fmtScheme name="Office"><a:fillStyleLst><a:solidFill><a:schemeClr val="phClr"/></a:solidFill><a:solidFill><a:schemeClr val="phClr"/></a:solidFill><a:solidFill><a:schemeClr val="phClr"/></a:solidFill></a:fillStyleLst>
            <a:lnStyleLst><a:ln w="6350"><a:solidFill><a:schemeClr val="phClr"/></a:solidFill></a:ln><a:ln w="12700"><a:solidFill><a:schemeClr val="phClr"/></a:solidFill></a:ln><a:ln w="19050"><a:solidFill><a:schemeClr val="phClr"/></a:solidFill></a:ln></a:lnStyleLst>
            <a:effectStyleLst><a:effectStyle><a:effectLst/></a:effectStyle><a:effectStyle><a:effectLst/></a:effectStyle><a:effectStyle><a:effectLst/></a:effectStyle></a:effectStyleLst>
            <a:bgFillStyleLst><a:solidFill><a:schemeClr val="phClr"/></a:solidFill><a:solidFill><a:schemeClr val="phClr"/></a:solidFill><a:solidFill><a:schemeClr val="phClr"/></a:solidFill></a:bgFillStyleLst></a:fmtScheme>
        </a:themeElements></a:theme>
        """);

    /// <summary>The validator's complaints about a deck, as descriptions (paths change when slides move).</summary>
    public static HashSet<string> Problems(string path)
    {
        using var document = PresentationDocument.Open(path, false);
        return new OpenXmlValidator(DocumentFormat.OpenXml.FileFormatVersions.Microsoft365).Validate(document).Select(e => $"{e.Part?.Uri.OriginalString.Split('/')[^2]}: {e.Description}").ToHashSet();
    }

    /// <summary>The package's entries (decompressed) by name.</summary>
    public static Dictionary<string, byte[]> Entries(string path)
    {
        using var zip = System.IO.Compression.ZipFile.OpenRead(path);
        return zip.Entries.ToDictionary(e => e.FullName, e =>
        {
            using var stream = e.Open();
            using var copy = new MemoryStream();
            stream.CopyTo(copy);
            return copy.ToArray();
        }, StringComparer.OrdinalIgnoreCase);
    }
}
