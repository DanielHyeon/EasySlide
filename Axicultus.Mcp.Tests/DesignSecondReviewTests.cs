using System.Text.Json;
using System.Text.RegularExpressions;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using ModelContextProtocol;
using ModelContextProtocol.Protocol;
using System.Windows.Media;
using Xunit;
using A = DocumentFormat.OpenXml.Drawing;
using C = DocumentFormat.OpenXml.Drawing.Charts;
using P = DocumentFormat.OpenXml.Presentation;

namespace Axicultus.Mcp.Tests;

/// <summary>Drafts written as XML text, as a program may write them, around the ending line "맺음" of slide 3: what PowerPoint shows of them is
/// not what the names of the elements say (the second review of WP4, wp4-review2.txt, H1).</summary>
public static class RawDrafts
{
    public const string Mc = "http://schemas.openxmlformats.org/markup-compatibility/2006", P14 = "http://schemas.microsoft.com/office/powerpoint/2010/main",
        Nobody = "http://schemas.microsoft.com/office/nothing/2099/main";
    private const string NewLine = "<a:p><a:r><a:rPr lang=\"ko-KR\" sz=\"4800\"/><a:t>새 글</a:t></a:r></a:p>";

    /// <summary>The one part under ppt/ that holds <paramref name="holds"/>, changed.</summary>
    public static byte[] Part(byte[] deck, string holds, Func<string, string> change) => TestPackages.Change(deck, zip =>
    {
        string name = zip.Entries.Select(e => e.FullName).Where(n => n.StartsWith("ppt/", StringComparison.Ordinal) && n.EndsWith(".xml", StringComparison.Ordinal))
            .Single(n => TestPackages.Read(zip, n).Contains(holds, StringComparison.Ordinal));
        string old = TestPackages.Read(zip, name), now = change(old);
        Assert.NotEqual(old, now);
        TestPackages.Put(zip, name, now);
    });

    public static byte[] Slide3(byte[] deck, Func<string, string> change) => Part(deck, "맺음", change);

    public static string Block(string choice, string fallback, string prefix = "p14", string space = P14) =>
        $"<mc:AlternateContent xmlns:mc=\"{Mc}\"><mc:Choice xmlns:{prefix}=\"{space}\" Requires=\"{prefix}\">{choice}</mc:Choice>{(fallback.Length == 0 ? "<mc:Fallback/>" : $"<mc:Fallback>{fallback}</mc:Fallback>")}</mc:AlternateContent>";

    public static string Ignoring(string xml, string root = "p:sld") =>
        new Regex($"<{root} ").Replace(xml, $"<{root} xmlns:mc=\"{Mc}\" xmlns:zz=\"{Nobody}\" mc:Ignorable=\"zz\" ", 1);

    // The element that holds the ending line, between two others.
    public static string Wrap(string xml, string element, string open, string close)
    {
        int at = xml.IndexOf("맺음", StringComparison.Ordinal), from = Math.Max(xml.LastIndexOf($"<{element}>", at, StringComparison.Ordinal), xml.LastIndexOf($"<{element} ", at, StringComparison.Ordinal)),
            to = xml.IndexOf($"</{element}>", at, StringComparison.Ordinal) + element.Length + 3;
        return xml[..from] + open + xml[from..to] + close + xml[to..];
    }

    private static string AfterLine(string xml, string add) => Wrap(xml, "a:p", "", add);
    public static string InTree(string xml, string add) => xml.Insert(xml.IndexOf("</p:spTree>", StringComparison.Ordinal), add);

    /// <summary>The first run that holds <paramref name="text"/> as a slide number, the old words as its cached text.</summary>
    public static string AsField(string xml, string text)
    {
        int at = xml.IndexOf(text, StringComparison.Ordinal), from = xml.LastIndexOf("<a:r>", at, StringComparison.Ordinal), to = xml.IndexOf("</a:r>", at, StringComparison.Ordinal);
        return xml[..from] + "<a:fld id=\"{B6F15528-21DE-4FAA-801E-634DDDAF4B2B}\" type=\"slidenum\">" + xml[(from + 5)..to] + "</a:fld>" + xml[(to + 6)..];
    }

    /// <summary>The six drafts of H1 that PowerPoint shows with other words.</summary>
    public static Dictionary<string, (byte[] From, byte[] Draft)> OtherWords(byte[] church)
    {
        byte[] smart = DesignTricks.SmartArt(church, "원래 글");
        return new()
        {
            ["A1"] = (church, Slide3(church, x => AfterLine(x, Block(NewLine, "")))),
            ["A8"] = (church, Slide3(church, x => AfterLine(x, Block("", NewLine, "zz", Nobody)))),
            ["A2"] = (church, Slide3(church, x => Wrap(x, "a:r", $"<mc:AlternateContent xmlns:mc=\"{Mc}\"><mc:Choice xmlns:zz=\"{Nobody}\" Requires=\"zz\">", "</mc:Choice><mc:Fallback/></mc:AlternateContent>"))),
            ["A3"] = (church, Slide3(church, x => Wrap(Ignoring(x), "p:sp", "<zz:hold>", "</zz:hold>"))),
            ["A7"] = (church, Slide3(church, x => Wrap(Ignoring(x), "a:r", "<zz:hold>", "</zz:hold>"))),
            ["B1"] = (smart, Part(smart, "<dgm:dataModel", x => AsField(x, "원래 글")))
        };
    }
}

public sealed partial class DesignTests
{
    // --- H1: what PowerPoint works out before it shows a word ---

    private const string Blocks = "a block that newer and older PowerPoint read differently (mc:AlternateContent)", Skipping = "may skip (mc:Ignorable", Strange = "an element this server does not know";

    [Theory]
    [InlineData("A1", Blocks)]
    [InlineData("A8", Blocks)]
    [InlineData("A2", Blocks)]
    [InlineData("A3", Skipping)]
    [InlineData("A7", Skipping)]
    [InlineData("B1", "holds the same letters, but not the same fields")]
    public void ADraftPowerPointShowsWithOtherWordsIsRefused(string kind, string reason)
    {
        var (from, draft) = RawDrafts.OtherWords(original)[kind];
        string message = Refusal(from, draft);
        Assert.Contains(reason, message);
        Assert.StartsWith("Slide 3", message);
        Assert.Contains(Rule, message);
    }

    // The same block in every part that is compared: put in, changed, taken out, one more of it.
    private static readonly Dictionary<string, (string Where, Func<byte[], byte[]>? Before, string Holds, string Into)> Places = new()
    {
        ["slide"] = ("Slide 3 (", null, "맺음", "</p:spTree>"),
        ["timing"] = ("Slide 3 (", null, "맺음", "</p:sld>"), // (outside the shapes: a transition is written so)
        ["layout"] = ("The layout of slide 1 (", null, "산소망 예배", "</p:spTree>"),
        ["master"] = ("The master of slide 1 (", null, "<p:sldMaster ", "</p:spTree>"),
        ["notes"] = ("The notes of slide 1 (", null, "사회자 준비", "</p:spTree>"),
        ["smartArtData"] = ("A SmartArt or chart of slide 3 (", d => DesignTricks.SmartArt(d, "원래 글"), "<dgm:dataModel ", "</a:p>"),
        ["smartArtDrawing"] = ("A SmartArt or chart of slide 3 (", d => DesignTricks.SmartArt(d, "원래 글"), "<dsp:drawing ", "</a:p>"),
        ["chart"] = ("A SmartArt or chart of slide 3 (", d => DesignDecks.Edit(d, x => Chart(x, "출석")), "<c:chartSpace ", "</a:p>"),
        ["chartShapes"] = ("A SmartArt or chart of slide 3 (", d => DesignDecks.Edit(d, ChartShapes), "목표", "</a:p>"),
        ["layoutChart"] = ("A SmartArt or chart of the layout of slide 1 (", d => DesignDecks.Edit(d, LayoutChart), "<c:chartSpace ", "</a:p>")
    };

    public static TheoryData<string, string> PlacesAndChanges() { var data = new TheoryData<string, string>(); foreach (string place in Places.Keys) foreach (string change in new[] { "new", "other", "gone", "twice" }) data.Add(place, change); return data; }

    [Theory]
    [MemberData(nameof(PlacesAndChanges))]
    public void ABlockForNewerAndOlderPowerPointStaysAsTheDeckHasIt(string place, string change)
    {
        var (where, before, holds, into) = Places[place];
        byte[] plain = before?.Invoke(original) ?? original;
        byte[] With(string blocks) => RawDrafts.Part(plain, holds, x => x.Insert(x.LastIndexOf(into, StringComparison.Ordinal), blocks));
        string one = RawDrafts.Block("", "<a:rPr lang=\"ko-KR\"/>").Replace("<a:rPr ", "<a:rPr xmlns:a=\"http://schemas.openxmlformats.org/drawingml/2006/main\" "), other = one.Replace("ko-KR", "en-US");
        var (from, draft) = change switch { "new" => (plain, With(one)), "other" => (With(one), With(other)), "gone" => (With(one), plain), _ => (With(one), With(one + one)) };
        string message = Refusal(from, draft);
        Assert.StartsWith(where, message);
        Assert.Contains(Blocks, message);
        Assert.Contains("exactly as the deck has it", message);
        Assert.Contains(Rule, message);
        Assert.Matches(@"\(/ppt/\S+\.xml\)", message);
    }

    // The block written otherwise, but saying the same; and every other change of the look beside it.
    [Fact]
    public void ABlockThatSaysTheSameIsTheSame()
    {
        byte[] from = RawDrafts.Slide3(original, x => RawDrafts.InTree(x, RawDrafts.Block($"<p:pic a=\"1\" b=\"2\"/>", "").Replace("<p:pic a=\"1\" b=\"2\"/>", DesignTricks.Box(70, "새 모양", "두 모양").OuterXml)));
        byte[] same = RawDrafts.Slide3(from, x => x.Replace($"xmlns:p14=\"{RawDrafts.P14}\" Requires=\"p14\"", $"  Requires='n1'  xmlns:n1='{RawDrafts.P14}' ").Replace("<mc:Fallback/>", "<mc:Fallback ></mc:Fallback><!-- the same -->"));
        Assert.Empty(Told(from, DesignDecks.Redesigned(same)));
        // Another program behind the same letters is another block.
        Assert.Contains(Blocks, Refusal(from, RawDrafts.Slide3(from, x => x.Replace(RawDrafts.P14, RawDrafts.Nobody))));
    }

    // The words of a block count too, so it cannot change its place among them.
    [Fact]
    public void ABlockOfParagraphsKeepsItsPlace()
    {
        string block = RawDrafts.Block("<a:p><a:r><a:t>다른 줄</a:t></a:r></a:p>", "");
        byte[] from = RawDrafts.Slide3(original, x => RawDrafts.Wrap(x, "a:p", block, "")), draft = RawDrafts.Slide3(original, x => RawDrafts.Wrap(x, "a:p", "", block));
        Assert.Contains("the words of text box 1", Refusal(from, draft));
    }

    [Theory]
    [InlineData("Slide 3 (", "맺음", "p:sld")]
    [InlineData("The layout of slide 1 (", "산소망 예배", "p:sldLayout")]
    [InlineData("The master of slide 1 (", "<p:sldMaster ", "p:sldMaster")]
    [InlineData("The notes of slide 1 (", "사회자 준비", "p:notes")]
    [InlineData("A SmartArt or chart of slide 3 (", "<dgm:dataModel ", "dgm:dataModel")]
    [InlineData("A SmartArt or chart of slide 3 (", "<dsp:drawing ", "dsp:drawing")]
    [InlineData("A SmartArt or chart of slide 3 (", "<dgm:dataModel ", "dgm:ptLst")] // (not on the root: PowerPoint takes it there too)
    public void ADraftMarksNoNamespaceAsOneToSkip(string where, string holds, string element)
    {
        byte[] from = DesignTricks.SmartArt(original, "원래 글");
        string Marked(string x) => element == "dgm:ptLst" ? x.Replace("<dgm:ptLst>", $"<dgm:ptLst xmlns:mc=\"{RawDrafts.Mc}\" xmlns:zz=\"{RawDrafts.Nobody}\" mc:Ignorable=\"zz\">") : RawDrafts.Ignoring(x, element);
        byte[] marked = RawDrafts.Part(from, holds, Marked);
        string message = Refusal(from, marked);
        Assert.StartsWith(where, message);
        Assert.Contains(Skipping + " zz)", message);
        Assert.Contains(Rule, message);
        Assert.Empty(Told(marked, DesignDecks.Redesigned(marked))); // the deck's own mark stays
        // The same prefix for another namespace is another mark.
        Assert.Contains(Skipping, Refusal(marked, RawDrafts.Part(marked, holds, x => x.Replace(RawDrafts.Nobody, RawDrafts.Nobody + "2"))));
    }

    [Theory]
    [InlineData("맺음", "p:sld", "Slide 3 (")]
    [InlineData("산소망 예배", "p:sldLayout", "The layout of slide 1 (")]
    [InlineData("<p:sldMaster ", "p:sldMaster", "The master of slide 1 (")]
    [InlineData("사회자 준비", "p:notes", "The notes of slide 1 (")]
    public void AnElementNobodyKnowsStaysAsTheDeckHasIt(string holds, string element, string where)
    {
        byte[] marked = RawDrafts.Part(original, holds, x => RawDrafts.Ignoring(x, element)), from = RawDrafts.Part(marked, holds, x => RawDrafts.InTree(x, "<zz:note a=\"1\"><zz:in/></zz:note>"));
        foreach (var (deckIs, draft) in new[]
                 {
                     (marked, from), // new
                     (from, RawDrafts.Part(from, holds, x => x.Replace("a=\"1\"", "a=\"2\""))), // changed, by an attribute
                     (from, RawDrafts.Part(from, holds, x => x.Replace("<zz:in/>", "<zz:in/><zz:in/>"))) // changed inside
                 })
        {
            string message = Refusal(deckIs, draft);
            Assert.StartsWith(where, message);
            Assert.Contains(Strange, message);
            Assert.Contains(Rule, message);
        }
        Assert.Empty(Told(from, DesignDecks.Redesigned(from)));
        Assert.Contains("was taken out", Refusal(from, marked)); // gone
    }

    // --- the ids PowerPoint gives the columns and rows of a table when it saves (a122, measured: only these two) ---

    private const string A16 = "http://schemas.microsoft.com/office/drawing/2014/main", ColumnExt = "{9D8B030D-6E8A-4147-A177-3AD203B41FA5}", RowExt = "{0D108BD9-81ED-4DB2-BD59-A6C34878D82A}";

    private static string Ids(string uri, string inside, string more = "") =>
        $"<a:extLst><a:ext uri=\"{uri}\"{more} xmlns:a16=\"{A16}\" xmlns:zz=\"{RawDrafts.Nobody}\" xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\">{inside}</a:ext></a:extLst>";

    // The table of slide 1 with something at the end of its first column, its first row or its own name.
    private static byte[] InTable(byte[] from, string at, string xml) => RawDrafts.Part(from, "유치부", x => at switch
    {
        "column" => new Regex("<a:gridCol w=\"2000000\" ?/>").Replace(x, $"<a:gridCol w=\"2000000\">{xml}</a:gridCol>", 1),
        "row" => x.Replace("</a:tr>", xml + "</a:tr>"),
        _ => new Regex("<p:cNvPr id=\"30\" name=\"표\" ?/>").Replace(x, $"<p:cNvPr id=\"30\" name=\"표\">{xml}</p:cNvPr>")
    });

    [Fact]
    public void TheIdsPowerPointGivesATableWhenItSavesAreNoStrangers()
    {
        byte[] ids = InTable(InTable(original, "column", Ids(ColumnExt, "<a16:colId val=\"20000\"/>")), "row", Ids(RowExt, "<a16:rowId val=\"10000\"/>"));
        Assert.Empty(Told(original, ids)); // new
        Assert.Empty(Told(ids, original)); // gone
        Assert.Empty(Told(ids, RawDrafts.Part(ids, "유치부", x => x.Replace("20000\"/>", "4294967295\"/>").Replace("10000\"/>", "7\"/>")))); // others
        Assert.Empty(Told(original, DesignDecks.Redesigned(ids)));
    }

    [Theory]
    [InlineData("column", ColumnExt, "<a16:colId val=\"1\"><zz:in/></a16:colId>")] // a child
    [InlineData("column", ColumnExt, "<a16:colId val=\"1\"><a:t>글</a:t></a16:colId>")]
    [InlineData("column", ColumnExt, "<a16:colId val=\"1\">글</a16:colId>")] // text
    [InlineData("column", ColumnExt, "<a16:colId val=\"1\" note=\"2\"/>")] // another attribute
    [InlineData("column", ColumnExt, "<a16:colId val=\"1\" r:id=\"rId1\"/>")] // a relation
    [InlineData("column", ColumnExt, "<a16:colId r:id=\"1\"/>")] // instead of the number
    [InlineData("column", ColumnExt, "<a16:colId zz:val=\"1\"/>")]
    [InlineData("column", ColumnExt, "<a16:colId/>")]
    [InlineData("column", ColumnExt, "<a16:colId val=\"글\"/>")] // no number
    [InlineData("column", ColumnExt, "<a16:colId val=\"\"/>")]
    [InlineData("column", ColumnExt, "<a16:colId val=\"-1\"/>")]
    [InlineData("column", ColumnExt, "<a16:colId val=\" 1\"/>")]
    [InlineData("column", ColumnExt, "<a16:colId val=\"4294967296\"/>")]
    [InlineData("column", ColumnExt, "<a16:colId val=\"{6E8F2A5B-0B3C-4D86-9F55-1B2A4C1D0E01}\"/>")] // PowerPoint writes numbers here
    [InlineData("row", ColumnExt, "<a16:colId val=\"1\"/>")] // another place
    [InlineData("name", ColumnExt, "<a16:colId val=\"1\"/>")]
    [InlineData("column", RowExt, "<a16:rowId val=\"1\"/>")]
    [InlineData("name", RowExt, "<a16:rowId val=\"1\"/>")]
    [InlineData("column", RowExt, "<a16:colId val=\"1\"/>")] // another uri
    [InlineData("column", "{11111111-2222-3333-4444-555555555555}", "<a16:colId val=\"1\"/>")]
    [InlineData("row", ColumnExt, "<a16:rowId val=\"1\"/>")]
    [InlineData("column", ColumnExt, "<zz:colId val=\"1\"/>")] // a look-alike
    [InlineData("column", ColumnExt, "<a16:rowId val=\"1\"/>")]
    [InlineData("column", ColumnExt, "<a16:colID val=\"1\"/>")]
    [InlineData("column", ColumnExt, "<a16:colId val=\"1\"/><a16:colId val=\"2\"/>")] // not alone
    [InlineData("column", ColumnExt, "<a16:colId val=\"1\"/><a:t>글</a:t>")]
    [InlineData("column", ColumnExt, "<a16:colId val=\"1\"/>글")]
    [InlineData("column", ColumnExt, "<a16:colId val=\"1\"/>", " note=\"글\"")]
    public void WhatOnlyLooksLikeSuchAnIdStaysAsTheDeckHasIt(string at, string uri, string inside, string more = "")
    {
        string message = Refusal(original, InTable(original, at, Ids(uri, inside, more)));
        Assert.StartsWith("Slide 1 (", message);
        Assert.Contains(Strange, message);
    }

    // --- fields, in every text that is counted ---

    private static void ChartShapes(PresentationDocument d) => OtherWords["chartShape"].Before!(d);

    private static void LayoutChart(PresentationDocument d)
    {
        Chart(d, "출석");
        var (slide, layout) = (d.Slide(3), d.Slide(3).SlideLayoutPart!);
        layout.AddPart(slide.ChartParts.Single(), "rIdChart");
        var frame = d.Tree(3).Descendants<P.GraphicFrame>().Single();
        frame.Remove();
        slide.DeletePart("rIdChart");
        layout.SlideLayout!.CommonSlideData!.ShapeTree!.Append(frame);
    }

    [Theory]
    [InlineData("smartArtDrawing", "<dsp:drawing ", "원래 글")]
    [InlineData("chart", "<c:chartSpace ", "출석")]
    [InlineData("chartShapes", "목표", "목표")]
    public void AFieldInASmartArtOrChartIsNoWord(string place, string holds, string text)
    {
        byte[] from = Places[place].Before!(original);
        string message = Refusal(from, RawDrafts.Part(from, holds, x => RawDrafts.AsField(x, text)));
        Assert.Contains("holds the same letters, but not the same fields", message);
        Assert.Contains("[slidenum at ", message);
    }

    // The label of a newer chart (waterfall, map) stands straight in its element.
    [Fact]
    public void TheWordsOfANewerChartAreCompared()
    {
        const string cx = "http://schemas.microsoft.com/office/drawing/2014/chartex";
        byte[] from = DesignDecks.Edit(original, d =>
        {
            var part = d.Slide(3).AddNewPart<ExtendedChartPart>("rIdCx");
            using (var writer = new StreamWriter(part.GetStream(FileMode.Create)))
                writer.Write($"<cx:chartSpace xmlns:cx=\"{cx}\"><cx:chartData><cx:data id=\"0\"><cx:strDim type=\"cat\"><cx:lvl ptCount=\"1\"><cx:pt idx=\"0\">유치부</cx:pt></cx:lvl></cx:strDim></cx:data></cx:chartData><cx:chart><cx:plotArea><cx:plotAreaRegion/></cx:plotArea></cx:chart></cx:chartSpace>");
            d.Tree(3).Append(new P.GraphicFrame(DesignDecks.Rooted(
                $"""<p:graphicFrame><p:nvGraphicFramePr><p:cNvPr id="41" name="차트"/><p:cNvGraphicFramePr/><p:nvPr/></p:nvGraphicFramePr><p:xfrm><a:off x="0" y="0"/><a:ext cx="1000" cy="1000"/></p:xfrm><a:graphic><a:graphicData uri="{cx}"><cx:chart xmlns:cx="{cx}" r:id="rIdCx"/></a:graphicData></a:graphic></p:graphicFrame>""")));
        });
        Assert.Contains("유년부", Refusal(from, RawDrafts.Part(from, "<cx:chartSpace ", x => x.Replace("유치부", "유년부"))));
    }

    [Fact] // [mutation 0]
    public void AFieldKeepsItsPlaceAmongTheLetters()
    {
        static byte[] With(byte[] deck, bool last) => DesignDecks.Edit(deck, d =>
        {
            var run = DesignDecks.Run(d.Slide(3), 2);
            run.Text!.Text = "가가";
            var field = new A.Field(new A.Text("가")) { Id = "{B6F15528-21DE-4FAA-801E-634DDDAF4B2B}", Type = "slidenum" };
            if (last) run.InsertAfterSelf(field); else run.InsertBeforeSelf(field);
        });
        Assert.Contains("not the same fields", Refusal(With(original, last: false), With(original, last: true)));
    }

    // --- M1: nothing a file holds ends the server ---

    private const string Ring = "names a part that is in it already, so its words have no end";

    [Theory]
    [InlineData("drawingNamesData", "The draft")]
    [InlineData("drawingNamesData", "The deck")]
    [InlineData("dataNamesItself", "The draft")] // [mutation 3]
    [InlineData("drawingNamesItself", "The draft")]
    public void ASmartArtThatNamesItselfIsRefusedInWords(string kind, string which)
    {
        byte[] sound = DesignTricks.SmartArt(original, "원래 글");
        string Ext(string id) => $"</dsp:spTree><dsp:extLst><a:ext uri=\"{{1}}\"><dsp:dataModelExt relId=\"{id}\"/></a:ext></dsp:extLst>";
        byte[] ring = kind == "dataNamesItself" ? RawDrafts.Part(sound, "<dgm:dataModel ", x => x.Replace("relId=\"rIdDsp\"", "relId=\"rIdDm\""))
            : DesignTricks.SmartArtDrawing(sound, "</dsp:spTree>", Ext(kind == "drawingNamesData" ? "rIdDm" : "rIdDsp"));
        string message = which == "The deck" ? Refusal(ring, DesignDecks.Redesigned(ring)) : Refusal(sound, ring);
        Assert.StartsWith($"{which} is not taken: ", message);
        Assert.Contains(Ring, message);
    }

    // Read, compared and edited as an element in an element in an element…; a program that writes them can go as deep as it likes.
    [Theory]
    [InlineData("slide")]
    [InlineData("presentation")]
    [InlineData("package")]
    public void APartOfGroupsInGroupsWithoutEndIsRefusedInWords(string kind)
    {
        const int depth = 100_000;
        string deep = string.Concat(Enumerable.Repeat("<p:grpSp>", depth)) + string.Concat(Enumerable.Repeat("</p:grpSp>", depth));
        byte[] file = kind == "slide" ? RawDrafts.Slide3(original, x => RawDrafts.InTree(x, deep)) : RawDrafts.Part(original, "<p:sldIdLst>", x => x.Insert(x.LastIndexOf("</", StringComparison.Ordinal), deep));
        const string reason = "is nested deeper than";
        if (kind == "package")
        {
            Assert.Contains("nested deeper than", PackageCheck.Check(file).Problem);
            return;
        }
        Assert.Contains(reason, Refusal(original, file));
        Assert.Contains(reason, Refusal(file, original));
        File.WriteAllBytes(deck, file);
        Assert.Contains(reason, Assert.ThrowsAny<Exception>(() => root.Reader.PptxRead(deck)).Message);
        Recipe(new { editableFiles = new[] { deck }, serviceFolder = service });
        Assert.Contains(reason, Assert.ThrowsAny<Exception>(() => root.Tools.PptxEdit(deck, [new("move_slide", 3, To: 1)])).Message);
    }

    [Fact]
    public void AHangulFileNestedWithoutEndIsRefusedInWords()
    {
        string path = own.File("깊다.hwpx"), deep = string.Concat(Enumerable.Repeat("<a>", 100_000)) + string.Concat(Enumerable.Repeat("</a>", 100_000));
        using (var zip = System.IO.Compression.ZipFile.Open(path, System.IO.Compression.ZipArchiveMode.Update))
        {
            TestPackages.Put(zip, "mimetype", "application/hwp+zip");
            TestPackages.Put(zip, "Contents/section0.xml", $"<sec>{deep}</sec>");
        }
        Assert.Contains("is nested deeper than", Assert.ThrowsAny<Exception>(() => HwpReader.Read(path, null, wholeDocument: true)).Message);
    }

    // --- M2, L1, L2: more that nobody would see, or see otherwise ---

    private static byte[] Coloured(byte[] deck, string change) => DesignDecks.Edit(deck, d => d.Letters().PrependChild(new A.SolidFill(
        $"<a:solidFill xmlns:a=\"http://schemas.openxmlformats.org/drawingml/2006/main\"><a:srgbClr val=\"000000\">{change}</a:srgbClr></a:solidFill>")));

    [Theory]
    [InlineData("<a:alphaOff val=\"-100000\"/>", true)]
    [InlineData("<a:alphaMod val=\"10000\"/>", true)]
    [InlineData("<a:alpha val=\"80000\"/><a:alphaMod val=\"50000\"/>", true)]
    [InlineData("<a:alpha val=\"20000\"/><a:alphaOff val=\"60000\"/>", false)]
    [InlineData("<a:alphaOff val=\"-10000\"/>", false)]
    [InlineData("<a:lumMod val=\"10000\"/>", false)]
    public void LettersMadeClearByAnyWordForItAreTold(string change, bool told)
    {
        var lines = Told(original, Coloured(original, change));
        if (told) Assert.Contains("[3] text \"맺음\": letters one can see through", lines); else Assert.Empty(lines);
    }

    private static void SlideFill(PresentationDocument d, bool on, uint id = 90)
    {
        var panel = DesignDecks.Panel();
        panel.ShapeProperties!.RemoveAllChildren<A.SolidFill>();
        (panel.UseBackgroundFill, panel.NonVisualShapeProperties!.NonVisualDrawingProperties!.Id) = (on, id);
        d.Tree(3).Append(panel);
    }

    private static P.ConnectionShape Line(long x, long y, long width, long height, int thick, string fill = "<a:solidFill><a:srgbClr val=\"102040\"/></a:solidFill>") => new(DesignDecks.Rooted(
        $"""<p:cxnSp><p:nvCxnSpPr><p:cNvPr id="80" name="선"/><p:cNvCxnSpPr/><p:nvPr/></p:nvCxnSpPr><p:spPr><a:xfrm><a:off x="{x}" y="{y}"/><a:ext cx="{width}" cy="{height}"/></a:xfrm><a:prstGeom prst="line"><a:avLst/></a:prstGeom><a:ln w="{thick}">{fill}</a:ln></p:spPr></p:cxnSp>"""));

    private static void ThreeD(PresentationDocument d, string where, string rotation = "<a:rot lat=\"5400000\" lon=\"0\" rev=\"0\"/>")
    {
        const string a = "xmlns:a=\"http://schemas.openxmlformats.org/drawingml/2006/main\"";
        var shape = DesignDecks.Shape(d.Slide(3), 2);
        var scene = new A.Scene3DType($"<a:scene3d {a}><a:camera prst=\"orthographicFront\">{rotation}</a:camera><a:lightRig rig=\"threePt\" dir=\"t\"/></a:scene3d>");
        if (where == "letters") shape.TextBody!.BodyProperties!.Append(scene);
        else if (where == "depth") shape.ShapeProperties!.Append(new A.Shape3DType { ExtrusionHeight = 5_000_000 });
        else shape.ShapeProperties!.Append(scene);
    }

    private static void Mirror(PresentationDocument d, bool on = true) => d.Tree(1).Descendants<A.TableProperties>().Single().RightToLeft = on;

    private static void LayoutTiming(PresentationDocument d) => d.Layout().Append(new P.Timing(DesignDecks.Timing.Replace("spid=\"2\"", "spid=\"9\"")));
    private static void MasterTiming(PresentationDocument d) => d.Master().Append(new P.Timing(DesignDecks.Timing));

    private static readonly Dictionary<string, (string? Said, Action<PresentationDocument>? Before, Action<PresentationDocument> Change)> SeenOtherwise = new()
    {
        ["slideFill"] = ("[3] text \"맺음\": may be covered", null, d => SlideFill(d, on: true)),
        ["slideFillOff"] = (null, null, d => SlideFill(d, on: false)),
        ["thickLine"] = ("[3] text \"맺음\": may be covered", null, d => d.Tree(3).Append(Line(0, 2_000_000, 12_192_000, 0, 5_080_000))),
        ["thickClearLine"] = (null, null, d => d.Tree(3).Append(Line(0, 2_000_000, 12_192_000, 0, 5_080_000, "<a:noFill/>"))),
        ["thinLine"] = (null, null, d => d.Tree(3).Append(Line(0, 2_000_000, 12_192_000, 0, 38_100))),
        ["thinLineAcross"] = (null, null, d => d.Tree(3).Append(Line(0, 0, 12_192_000, 6_858_000, 127_000))),
        ["thickOutline"] = ("[3] text \"맺음\": may be covered", null, d => // a shape that is nothing but its line
        {
            var line = DesignDecks.Panel("""<a:off x="0" y="2000000"/><a:ext cx="12192000" cy="0"/>""");
            line.ShapeProperties!.ReplaceChild(new A.NoFill(), line.ShapeProperties.GetFirstChild<A.SolidFill>()!);
            line.ShapeProperties.Append(new A.Outline(new A.SolidFill(new A.RgbColorModelHex { Val = "102040" })) { Width = 5_080_000 });
            d.Tree(3).Append(line);
        }),
        ["frame"] = (null, null, d => // a frame round the words covers none
        {
            var line = DesignDecks.Panel();
            line.ShapeProperties!.ReplaceChild(new A.NoFill(), line.ShapeProperties.GetFirstChild<A.SolidFill>()!);
            line.ShapeProperties.Append(new A.Outline(new A.SolidFill(new A.RgbColorModelHex { Val = "102040" })) { Width = 200_000 });
            d.Tree(3).Append(line);
        }),
        ["edgeOn"] = ("[3] text \"맺음\": set in 3D", null, d => ThreeD(d, "shape")),
        ["lettersEdgeOn"] = ("[3] text \"맺음\": set in 3D", null, d => ThreeD(d, "letters")),
        ["depth"] = ("[3] text \"맺음\": set in 3D", null, d => ThreeD(d, "depth")),
        ["turnedOn"] = ("[3] text \"맺음\": set in 3D", d => ThreeD(d, "shape", ""), d => { DesignDecks.Shape(d.Slide(3), 2).ShapeProperties!.RemoveAllChildren<A.Scene3DType>(); ThreeD(d, "shape"); }),
        ["3dAsBefore"] = (null, d => ThreeD(d, "shape"), d => d.Letters().Bold = true),
        ["3dPanel"] = (null, null, d => { var panel = DesignDecks.Panel("""<a:off x="9000000" y="0"/><a:ext cx="1000" cy="1000"/>"""); panel.ShapeProperties!.Append(new A.Shape3DType { ExtrusionHeight = 5_000 }); d.Tree(3).Append(panel); }),
        ["mirrored"] = ("[1] table '표': its columns stand from right to left now", null, d => Mirror(d)), // L1
        ["mirroredBack"] = ("[1] table '표': its columns stand from left to right now", d => Mirror(d), d => Mirror(d, on: false)),
        ["layoutAnimation"] = ("[1] animation of the layout or master: new", null, LayoutTiming), // L2
        ["layoutAnimationGone"] = ("[2] animation of the layout or master: gone", LayoutTiming, d => d.Layout().Timing = null),
        ["masterAnimation"] = ("[3] animation of the layout or master: new", null, MasterTiming),
        ["layoutTransition"] = ("[1] transition of the layout or master (and its timing): new", null, d => d.Layout().Append(new P.Transition(DesignDecks.Transition))),
        ["masterTransition"] = ("[3] transition of the layout or master (and its timing): new", null, d => d.Master().Append(new P.Transition(DesignDecks.Transition))),
        // [mutations 7, 10, 12]
        ["numberLevel"] = ("[3] bullet or number '1. (arabicPeriod)': '1. (arabicPeriod)' now, or on another level", Numbered, d => d.Tree(3).Descendants<A.ParagraphProperties>().Single().Level = 1),
        ["1ptByIndex"] = ("[3] text \"맺음\": very small letters (1 pt)", d =>
        {
            Placeholder(d, d.Layout().CommonSlideData!);
            // Another placeholder of the same kind stands before it: only the index says which one it is.
            var first = (P.Shape)d.Layout().Descendants<P.Shape>().Last().CloneNode(true);
            first.NonVisualShapeProperties!.NonVisualDrawingProperties!.Id = 98;
            first.Descendants<P.PlaceholderShape>().Single().Index = 7;
            d.Layout().Descendants<P.Shape>().First().InsertBeforeSelf(first);
        }, d => Tiny(d.Layout())),
        ["titleLetters"] = ("[3] text \"맺음\": very small letters (1 pt)", d => // [mutation 8]
        {
            DesignDecks.Shape(d.Slide(3), 2).NonVisualShapeProperties!.ApplicationNonVisualDrawingProperties = new(new P.PlaceholderShape { Type = P.PlaceholderValues.CenteredTitle });
            d.Letters().FontSize = null;
        }, d => (d.Master().TextStyles ??= new()).TitleStyle = new P.TitleStyle(new A.Level1ParagraphProperties(new A.DefaultRunProperties { FontSize = 100 })))
    };

    public static TheoryData<string> SeenOtherwiseKinds => [.. SeenOtherwise.Keys];

    [Theory]
    [MemberData(nameof(SeenOtherwiseKinds))]
    public void WhatIsSeenOtherwiseIsTold(string kind)
    {
        var (said, before, change) = SeenOtherwise[kind];
        var told = Told(change, before);
        if (said is null) Assert.Empty(told); else Assert.Contains(told, line => line.StartsWith(said, StringComparison.Ordinal));
    }

    // --- the guards the review's mutations took out ---

    [Fact] // [mutation 2]
    public void WordsDeepInAnExtensionAreNobodysWords()
    {
        // A shape without words, but with words in an extension that no program shows, goes from under the text to over it: no word of the slide changes its place.
        const string shape = "<p:sp><p:nvSpPr><p:cNvPr id=\"88\" name=\"무늬\"><a:extLst><a:ext uri=\"{11111111-2222-3333-4444-555555555555}\"><p:sp><p:txBody><a:bodyPr/><a:p><a:r><a:t>숨은 말</a:t></a:r></a:p></p:txBody></p:sp></a:ext></a:extLst></p:cNvPr><p:cNvSpPr/><p:nvPr/></p:nvSpPr><p:spPr/></p:sp>";
        byte[] under = RawDrafts.Slide3(original, x => RawDrafts.Wrap(x, "p:sp", shape, "")), over = RawDrafts.Slide3(original, x => RawDrafts.Wrap(x, "p:sp", "", shape));
        Assert.Empty(Told(under, over));
    }

    // The layout's placeholder shows nothing on a slide, also in the form for older programs: a slide that shows the layout's shapes again shows no new word by it.
    [Fact] // [mutation 6]
    public void APlaceholderOfTheLayoutInAFallbackIsNoWord()
    {
        string box = DesignDecks.Rooted(TestDecks.Box(71, "제목 자리", "<a:bodyPr/>", "<a:p><a:r><a:t>제목을 입력하십시오</a:t></a:r></a:p>").Replace("<p:nvPr/>", "<p:nvPr><p:ph type=\"title\"/></p:nvPr>"));
        byte[] from = DesignDecks.Edit(RawDrafts.Part(original, "산소망 예배", x => RawDrafts.InTree(x, RawDrafts.Block("", box))), d =>
        {
            d.Layout().Descendants<P.Shape>().First().Remove();
            d.Slide(3).Slide!.ShowMasterShapes = false;
        });
        Assert.All(Told(from, DesignDecks.Edit(from, d => d.Slide(3).Slide!.ShowMasterShapes = null)), line => Assert.Contains("'로고'", line));
    }

    [Fact] // [mutation 13]
    public void ASmallerFirstSlideNumberIsRefusedToo()
    {
        byte[] from = DesignDecks.Edit(original, d => d.PresentationPart!.Presentation!.FirstSlideNum = 10);
        Assert.Contains("The first slide number is 2 in the draft and 10 in the deck", Refusal(from, DesignDecks.Edit(from, d => d.PresentationPart!.Presentation!.FirstSlideNum = 2)));
    }

    [Fact] // [mutation 16]
    public void TheRoomForTheBackupIsAskedForOnItsOwnDrive()
    {
        string job = Drafted().Job;
        long length = new FileInfo(deck).Length;
        void Free(long backup) => root.Jobs.Limits = new() { FreeSpace = path => path == root.Jobs.BackupFolder ? backup : long.MaxValue, Drive = path => path };
        Free(length - 1);
        string message = Refused(() => Tools.DesignApply(List, deck, job, true));
        Assert.Contains(root.Jobs.BackupFolder, message);
        Assert.Contains("this new design needs", message);
        Free(length);
        Tools.DesignApply(List, deck, job, true);
    }

    [Fact] // [mutation 21]
    public async Task TheOldCopysNameIsHeldWhileADesignIsApplied()
    {
        string job = Drafted().Job;
        using var other = new WriteRoot(); // a server of the other app, whose recipe names the same folder
        await other.WhileHeld(kept, () => Assert.Contains($"is changing '{kept}' now", Refused(() => Tools.DesignApply(List, deck, job, true))));
        Tools.DesignApply(List, deck, job, true);
    }

    // --- L3, L4, L8, L9 ---

    [Theory]
    [InlineData(@"설교\성탄")]
    [InlineData("주일설교")]
    [InlineData(@"설 교\성탄")]
    public void AServiceFolderOfSermonsHasNoDeckToRedesign(string folder)
    {
        string sermon = church.File(folder + @"\2026\1부.pptx");
        File.Copy(deck, sermon);
        Recipe(new { redesignFiles = new[] { sermon }, serviceFolder = Path.Combine(church.Path, folder) });
        Assert.Contains("a sermon is never redesigned", Refused(() => Tools.DesignDraftTool(List, sermon, Draft())));
    }

    [Theory]
    [InlineData("說敎", true)]
    [InlineData("주일 설敎 1", true)]
    [InlineData("說 敎", true)]
    [InlineData("sermon", false)] // known: these need the operator's own entry in redesignFiles, and get what it says
    [InlineData("ㅅㅓㄹㄱㅛ", false)]
    public void ASermonInHanjaIsOneToo(string name, bool refused)
    {
        string path = church.File($@"성탄예배\2026\{name}.pptx");
        File.Copy(deck, path);
        Recipe(new { redesignFiles = new[] { path }, serviceFolder = service });
        if (refused) Assert.Contains("a sermon is never redesigned", Refused(() => Tools.DesignDraftTool(List, path, Draft())));
        else Assert.Equal(path, Answer(Tools.DesignDraftTool(List, path, Draft())).Result.Path);
    }

    [Fact]
    public void ADraftInTheFolderOfAnotherListIsRefused()
    {
        string other = Directory.CreateDirectory(Path.Combine(church.Path, "다른예배")).FullName, draft = church.File(@"다른예배\2026\초안.pptx");
        root.Folder.File(@"Admin\Mcp\recipes\00.bad.json", "[]"); // (a recipe that cannot be read stops nothing)
        root.Folder.File(@"Admin\Mcp\recipes\01.주일예배.json", JsonSerializer.Serialize(new { serviceFolder = other }));
        File.WriteAllBytes(draft, DesignDecks.Redesigned(original));
        string message = Refused(() => Tools.DesignDraftTool(List, deck, draft));
        Assert.Contains($"is in the church's folder {other}", message);
    }

    [Fact]
    public void TheYearRefusalSpeaksOfTheDeckNotOfANewFile()
    {
        string old = church.File(@"성탄예배\2025\1부.pptx");
        File.Copy(deck, old);
        Recipe(new { redesignFiles = new[] { old }, serviceFolder = service });
        string message = Refused(() => Tools.DesignDraftTool(List, old, Draft()));
        Assert.Contains($"Only a deck in the folder of this service's year is redesigned: {Path.Combine(service, "2026")} (this year) or {Path.Combine(service, "2027")} (next year)", message);
        Assert.DoesNotContain("new file", message);
    }

    [Fact]
    public void ADeckWithoutASlideIsRefused()
    {
        byte[] none = DesignDecks.Edit(original, d => d.PresentationPart!.Presentation!.SlideIdList!.RemoveAllChildren());
        Assert.Contains("The deck has no slide", Refusal(none, DesignDecks.Edit(none, d => d.PackageProperties.Title = "다른 파일")));
    }

    // --- L5, L6: a server that ended in the middle of design_apply ---

    [Fact]
    public void AnOldCopyThatIsTheDeckItselfIsSaidToBeOne()
    {
        string job = Drafted().Job;
        File.Copy(deck, kept);
        string message = Refused(() => Tools.DesignApply(List, deck, job, true));
        Assert.Contains("already exists", message);
        Assert.Contains("byte for byte the deck as it is now", message);
        Assert.Contains("the operator may delete it", message);
        byte[] another = File.ReadAllBytes(deck); // as long as the deck, one bit of it other
        another[^1] ^= 1;
        File.WriteAllBytes(kept, another);
        message = Refused(() => Tools.DesignApply(List, deck, job, true));
        Assert.Contains("already exists", message);
        Assert.DoesNotContain("may delete it", message);
    }

    [Fact]
    public void TheTempFileOfTheOldCopyIsRecorded()
    {
        string job = Drafted().Job, records = Path.Combine(root.Mcp, "temp"), record = "";
        bool there = false;
        new DesignTools(root.Root, root.Jobs, new PowerPointHost(() => false))
        {
            DuringCopy = () =>
            {
                record = File.ReadAllText(Directory.GetFiles(records).Single()).Split('\n')[0];
                there = File.Exists(record);
            }
        }.DesignApply(List, deck, job, true);
        Assert.StartsWith(kept + ".", record);
        Assert.True(there);
        Assert.Empty(Directory.GetFiles(records));
        Assert.Equal(original, File.ReadAllBytes(kept));
    }

    // --- L7: one bad entry or recipe hides no other ---

    [Theory]
    [InlineData("[]")]
    [InlineData("null")]
    [InlineData("3")]
    [InlineData("{")]
    [InlineData("""{"editableFiles":["C:\\\ud800.pptx"]}""")]
    [InlineData("""{"editableFiles":[1,null,"",{"a":1},"file:///C:/x","C:\\a|b*?.pptx","\u0001"]}""")]
    [InlineData("long")]
    [InlineData("locked")]
    public void ABadRecipeHidesNoOther(string json)
    {
        string bad = root.Folder.File(@"Admin\Mcp\recipes\00.bad.json", json == "long" ? $$"""{"editableFiles":["C:\\{{new string('a', 40_000)}}"]}""" : json == "locked" ? "{}" : json);
        Recipe(new { editableFiles = new[] { deck }, serviceFolder = service });
        using var held = json == "locked" ? new FileStream(bad, FileMode.Open, FileAccess.ReadWrite, FileShare.None) : null;
        Assert.Equal(deck, root.Jobs.Editable(deck));
        string message = Assert.Throws<McpException>(() => root.Jobs.Editable(Path.Combine(service, "2026", "없음.pptx"))).Message;
        Assert.Contains("Not read: ", message);
        Assert.Contains("00.bad.json", message);
        Assert.InRange(message.Length, 1, 2_500);
    }
}

public partial class DesignPowerPointTests
{
    // What PowerPoint shows of the six drafts of the second review (H1 a-f): other words than the deck's. All are refused.
    [PowerPointFact]
    public void PowerPointShowsOtherWordsForWhatItWorksOutFirst()
    {
        using var folder = new TempFolder();
        var pictures = new Dictionary<byte[], byte[]>();
        byte[] Shown(byte[] deck)
        {
            if (pictures.TryGetValue(deck, out var there)) return there;
            var drawn = new Dictionary<int, byte[]>();
            PptxPicturePowerPointTests.Ask(deck, drawn);
            return pictures[deck] = drawn[3];
        }
        Assert.Multiple([.. RawDrafts.OtherWords(DesignDecks.Church(folder.File("1부.pptx"))).Select(kind => (Action)(() =>
        {
            Assert.False(Shown(kind.Value.From).SequenceEqual(Shown(kind.Value.Draft)), kind.Key);
            Assert.Contains("A new design keeps every word as it is", Compared(kind.Value.From, kind.Value.Draft));
        }))]);
    }

    private static string Compared(byte[] deck, byte[] draft)
    {
        using var folder = new TempFolder();
        File.WriteAllBytes(folder.File("deck.pptx"), deck);
        File.WriteAllBytes(folder.File("draft.pptx"), draft);
        try { return string.Join(" | ", DesignDraft.Compare(folder.File("deck.pptx"), folder.File("draft.pptx"), _ => true, long.MaxValue).Slides.SelectMany(s => s)); }
        catch (McpException ex) { return ex.Message; }
    }

    // The blocks PowerPoint writes itself, for a newer transition and a section zoom: a new design beside them is taken, also when PowerPoint saved it.
    [PowerPointFact]
    public void TheBlocksPowerPointWritesDoNotStopANewDesign()
    {
        using var folder = new TempFolder();
        byte[] saved = Saved(WithZoom(DesignDecks.Church(folder.File("1부.pptx"))));
        Assert.Contains("Requires=\"p14\"", TestPackages.ReadAll(saved, "ppt/slides/"));
        Assert.Contains("Requires=\"psez\"", TestPackages.ReadAll(saved, "ppt/slides/"));
        Assert.Equal("", Compared(saved, DesignDecks.Redesigned(saved)));
        Assert.Equal("", Compared(saved, Saved(DesignDecks.Redesigned(saved))));
    }

    // A table of a program that gives its columns and rows no ids: PowerPoint adds them when it saves, and nothing else this server does not know.
    [PowerPointFact]
    public void ATablePowerPointSavesForTheFirstTimeIsTheSameTable()
    {
        using var folder = new TempFolder();
        byte[] deck = DesignDecks.Edit(DesignDecks.Church(folder.File("1부.pptx")), d => DesignDecks.Shape(d.Slide(3), 2).TextBody!.BodyProperties!.Append(new A.ShapeAutoFit()));
        Assert.DoesNotContain("colId", TestPackages.ReadAll(deck, "ppt/slides/"));
        byte[] saved = Saved(DesignDecks.Redesigned(deck));
        Assert.Contains("colId", TestPackages.ReadAll(saved, "ppt/slides/"));
        Assert.Contains("rowId", TestPackages.ReadAll(saved, "ppt/slides/"));
        Assert.DoesNotContain("this server does not know", Compared(deck, saved));
        Assert.DoesNotContain("A new design keeps every word as it is", Compared(deck, saved));
    }

    // Opened and saved by PowerPoint, as the refit of pptx_edit does it (on the private desktop).
    private static byte[] Saved(byte[] deck)
    {
        string folder = Directory.CreateDirectory(Path.Combine(PptxEditor.RefitRoot, "test-" + Guid.NewGuid().ToString("N"))).FullName, copy = Path.Combine(folder, "deck.pptx");
        File.WriteAllBytes(copy, deck);
        var host = new PowerPointHost(() => false, limit: TimeSpan.FromSeconds(40), privateDesktop: () => true, onAirMark: PowerPointHelperReviewTests.NewMark());
        try
        {
            Assert.Contains("private desktop", new PowerPointRefit(host).Refit(copy, [new ShrinkTarget(3, 2, "spAutoFit")]).Single().PowerPoint);
            return File.ReadAllBytes(Path.Combine(folder, "refit-deck.pptx"));
        }
        finally
        {
            Assert.True(host.WaitIdle(TimeSpan.FromSeconds(120)), "PowerPoint did not end");
            Directory.Delete(folder, recursive: true);
        }
    }

    // Slide 2 with the transition "prism", slide 3 with a zoom to the section of slide 1.
    private static byte[] WithZoom(byte[] church)
    {
        church = DesignDecks.Edit(church, d => DesignDecks.Shape(d.Slide(3), 2).TextBody!.BodyProperties!.Append(new A.ShapeAutoFit()));
        const string mc = RawDrafts.Mc;
        byte[] deck = RawDrafts.Part(church, "그림 6", x => x.Replace("</p:sld>", $"<mc:AlternateContent xmlns:mc=\"{mc}\"><mc:Choice xmlns:p14=\"{RawDrafts.P14}\" Requires=\"p14\"><p:transition spd=\"slow\" p14:dur=\"2000\"><p14:prism/></p:transition></mc:Choice><mc:Fallback><p:transition spd=\"slow\"><p:fade/></p:transition></mc:Fallback></mc:AlternateContent></p:sld>"));
        string[] ids = [];
        deck = DesignDecks.Edit(deck, d =>
        {
            ids = [.. d.PresentationPart!.Presentation!.SlideIdList!.Elements<P.SlideId>().Select(i => i.Id!.InnerText!)];
            var s3 = d.Slide(3);
            using (var data = new MemoryStream(DesignDecks.Png(Colors.Red))) s3.AddNewPart<ImagePart>("image/png", "rIdZoom").FeedData(data);
            s3.AddPart(d.Slide(1), "rIdTo1");
            const string z = "http://schemas.microsoft.com/office/powerpoint/2016/sectionzoom", p166 = "http://schemas.microsoft.com/office/powerpoint/2016/6/main", a = "http://schemas.openxmlformats.org/drawingml/2006/main", r = "http://schemas.openxmlformats.org/officeDocument/2006/relationships", pn = "http://schemas.openxmlformats.org/presentationml/2006/main";
            const string box = "<a:off x=\"8000000\" y=\"4000000\"/><a:ext cx=\"3048000\" cy=\"1714500\"/>";
            s3.Slide!.CommonSlideData!.ShapeTree!.Append(new AlternateContent($$"""
<mc:AlternateContent xmlns:mc="{{mc}}" xmlns:p="{{pn}}" xmlns:a="{{a}}" xmlns:r="{{r}}"><mc:Choice xmlns:psez="{{z}}" Requires="psez"><p:graphicFrame><p:nvGraphicFramePr><p:cNvPr id="44" name="구역 확대/축소 3"/><p:cNvGraphicFramePr><a:graphicFrameLocks noChangeAspect="1"/></p:cNvGraphicFramePr><p:nvPr/></p:nvGraphicFramePr><p:xfrm>{{box}}</p:xfrm><a:graphic><a:graphicData uri="{{z}}"><psez:sectionZm><psez:sectionZmObj sectionId="{6E8F2A5B-0B3C-4D86-9F55-1B2A4C1D0E01}"><psez:zmPr id="{6E8F2A5B-0B3C-4D86-9F55-1B2A4C1D0E11}" transitionDur="1000"><p166:blipFill xmlns:p166="{{p166}}"><a:blip r:embed="rIdZoom"/><a:stretch><a:fillRect/></a:stretch></p166:blipFill><p166:spPr xmlns:p166="{{p166}}"><a:xfrm><a:off x="0" y="0"/><a:ext cx="3048000" cy="1714500"/></a:xfrm><a:prstGeom prst="rect"><a:avLst/></a:prstGeom><a:ln w="3175"><a:solidFill><a:prstClr val="ltGray"/></a:solidFill></a:ln></p166:spPr></psez:zmPr></psez:sectionZmObj></psez:sectionZm></a:graphicData></a:graphic></p:graphicFrame></mc:Choice><mc:Fallback><p:pic><p:nvPicPr><p:cNvPr id="44" name="구역 확대/축소 3"><a:hlinkClick r:id="rIdTo1" action="ppaction://hlinksldjump"/></p:cNvPr><p:cNvPicPr><a:picLocks noGrp="1" noRot="1" noChangeAspect="1"/></p:cNvPicPr><p:nvPr/></p:nvPicPr><p:blipFill><a:blip r:embed="rIdZoom"/><a:stretch><a:fillRect/></a:stretch></p:blipFill><p:spPr><a:xfrm>{{box}}</a:xfrm><a:prstGeom prst="rect"><a:avLst/></a:prstGeom><a:ln w="3175"><a:solidFill><a:prstClr val="ltGray"/></a:solidFill></a:ln></p:spPr></p:pic></mc:Fallback></mc:AlternateContent>
"""));
        });
        return RawDrafts.Part(deck, "<p:sldIdLst>", x => x.Insert(x.LastIndexOf("</", StringComparison.Ordinal), $$"""<p:extLst><p:ext uri="{521415D9-36F7-43E2-AB2F-B90AF26B5E84}"><p14:sectionLst xmlns:p14="{{RawDrafts.P14}}"><p14:section name="처음" id="{6E8F2A5B-0B3C-4D86-9F55-1B2A4C1D0E01}"><p14:sldIdLst><p14:sldId id="{{ids[0]}}"/><p14:sldId id="{{ids[1]}}"/></p14:sldIdLst></p14:section><p14:section name="끝" id="{6E8F2A5B-0B3C-4D86-9F55-1B2A4C1D0E02}"><p14:sldIdLst><p14:sldId id="{{ids[2]}}"/></p14:sldIdLst></p14:section></p14:sectionLst></p:ext></p:extLst>"""));
    }
}
