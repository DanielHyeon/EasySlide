using System.Text.Json;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using ModelContextProtocol;
using ModelContextProtocol.Protocol;
using Xunit;
using A = DocumentFormat.OpenXml.Drawing;
using P = DocumentFormat.OpenXml.Presentation;

namespace Axicultus.Mcp.Tests;

/// <summary>A deck with everything a new design may lose, and drafts made from its bytes as an agent makes them outside the server.</summary>
public static class DesignDecks
{
    private const string Ns = """xmlns:a="http://schemas.openxmlformats.org/drawingml/2006/main" xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships" xmlns:p="http://schemas.openxmlformats.org/presentationml/2006/main" """;

    public const string Grouped = """
        <p:grpSp><p:nvGrpSpPr><p:cNvPr id="20" name="묶음"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr><p:grpSpPr><a:xfrm><a:off x="0" y="5000000"/><a:ext cx="2000000" cy="500000"/><a:chOff x="0" y="5000000"/><a:chExt cx="2000000" cy="500000"/></a:xfrm></p:grpSpPr>
          <p:sp><p:nvSpPr><p:cNvPr id="21" name="묶음 글"/><p:cNvSpPr txBox="1"/><p:nvPr/></p:nvSpPr><p:spPr><a:xfrm><a:off x="0" y="5000000"/><a:ext cx="2000000" cy="500000"/></a:xfrm><a:prstGeom prst="rect"><a:avLst/></a:prstGeom></p:spPr>
            <p:txBody><a:bodyPr/><a:lstStyle/><a:p><a:pPr><a:buChar char="▶"/></a:pPr><a:r><a:t>묶음 안의 글</a:t></a:r><a:br/><a:r><a:t>둘째 줄</a:t></a:r></a:p></p:txBody></p:sp></p:grpSp>
        """;

    public const string Table = """
        <p:graphicFrame><p:nvGraphicFramePr><p:cNvPr id="30" name="표"/><p:cNvGraphicFramePr/><p:nvPr/></p:nvGraphicFramePr><p:xfrm><a:off x="6000000" y="5000000"/><a:ext cx="4000000" cy="400000"/></p:xfrm>
          <a:graphic><a:graphicData uri="http://schemas.openxmlformats.org/drawingml/2006/table"><a:tbl><a:tblPr/><a:tblGrid><a:gridCol w="2000000"/><a:gridCol w="2000000"/></a:tblGrid>
            <a:tr h="400000"><a:tc><a:txBody><a:bodyPr/><a:lstStyle/><a:p><a:r><a:t>유치부</a:t></a:r></a:p></a:txBody><a:tcPr/></a:tc><a:tc><a:txBody><a:bodyPr/><a:lstStyle/><a:p><a:r><a:t>기쁘다 구주</a:t></a:r></a:p></a:txBody><a:tcPr/></a:tc></a:tr></a:tbl></a:graphicData></a:graphic></p:graphicFrame>
        """;

    public const string Transition = $"""<p:transition {Ns} spd="slow" advTm="5000"><p:fade/></p:transition>""";
    public const string Timing = $"""
        <p:timing {Ns}><p:tnLst><p:par><p:cTn id="1" dur="indefinite" restart="never" nodeType="tmRoot"><p:childTnLst><p:set><p:cBhvr><p:cTn id="2" dur="1" fill="hold"/><p:tgtEl><p:spTgt spid="2"/></p:tgtEl>
          <p:attrNameLst><p:attrName>style.visibility</p:attrName></p:attrNameLst></p:cBhvr><p:to><p:strVal val="visible"/></p:to></p:set></p:childTnLst></p:cTn></p:par></p:tnLst></p:timing>
        """;

    /// <summary>Three slides. 1: verse, title, category, a group, a table, a web link, a transition, an animation, notes. 2: a picture and
    /// a verse. 3: the ending line. The master shows a logo, the layout a text.</summary>
    public static byte[] Church(string path)
    {
        TestDecks.Build(path, [TestDecks.Verse + TestDecks.Title + TestDecks.Category + Grouped + Table, TestDecks.Picture + TestDecks.Verse,
            TestDecks.Box(2, "TextBox 2", "<a:bodyPr/>", "<a:p><a:r><a:rPr lang=\"ko-KR\" sz=\"4800\"/><a:t>맺음</a:t></a:r></a:p>")]);
        byte[] logo = File.ReadAllBytes(TestPictures.Write(path + ".logo.png", 40, 20, jpeg: false));
        File.Delete(path + ".logo.png");
        byte[] made = Edit(File.ReadAllBytes(path), deck =>
        {
            var first = deck.Slide(1);
            first.AddHyperlinkRelationship(new Uri("https://example.org/"), true, "rIdLink");
            Run(first, 5).RunProperties!.Append(new A.HyperlinkOnClick { Id = "rIdLink" });
            first.Slide!.Append(new P.Transition(Transition), new P.Timing(Timing));
            first.NotesSlidePart!.NotesSlide!.CommonSlideData!.ShapeTree!.Append(new P.Shape(Rooted(TestDecks.Box(2, "노트", "<a:bodyPr/>", "<a:p><a:r><a:t>사회자 준비</a:t></a:r></a:p>"))));
            var layout = first.SlideLayoutPart!;
            layout.SlideLayout!.CommonSlideData!.ShapeTree!.Append(new P.Shape(Rooted(TestDecks.Box(9, "교회 이름", "<a:bodyPr/>", "<a:p><a:r><a:t>산소망 예배</a:t></a:r></a:p>").Replace("y=\"457200\"", "y=\"6000000\"").Replace("cy=\"3000000\"", "cy=\"500000\""))));
            var master = layout.SlideMasterPart!;
            using (var stream = master.AddNewPart<ImagePart>("image/png", "rIdImg").GetStream(FileMode.Create)) stream.Write(logo);
            master.SlideMaster!.CommonSlideData!.ShapeTree!.Append(new P.Picture(Rooted(TestDecks.Picture.Replace("그림 6", "로고").Replace("x=\"0\" y=\"0\"", "x=\"10000000\" y=\"6000000\""))));
        });
        File.WriteAllBytes(path, made);
        return made;
    }

    // An element of a slide's XML on its own: with the namespaces the slide declares.
    public static string Rooted(string xml) => new System.Text.RegularExpressions.Regex(@"<(p:\w+)").Replace(xml.Trim(), $"<$1 {Ns}", 1);

    public static SlidePart Slide(this PresentationDocument deck, int number)
    {
        var part = deck.PresentationPart!;
        return (SlidePart)part.GetPartById(part.Presentation!.SlideIdList!.Elements<P.SlideId>().ElementAt(number - 1).RelationshipId!.Value!);
    }

    public static P.Shape Shape(SlidePart slide, uint id) => slide.Slide!.Descendants<P.Shape>().Single(s => s.NonVisualShapeProperties!.NonVisualDrawingProperties!.Id!.Value == id);

    public static A.Run Run(SlidePart slide, uint shape) => Shape(slide, shape).Descendants<A.Run>().First();

    public static byte[] Edit(byte[] deck, Action<PresentationDocument> change)
    {
        using var stream = new MemoryStream();
        stream.Write(deck);
        using (var document = PresentationDocument.Open(stream, true)) change(document);
        return stream.ToArray();
    }

    /// <summary>A panel over the place of a box, right behind the first thing the slide draws (or in front of everything).</summary>
    public static P.Shape Panel(string box = """<a:off x="300000" y="300000"/><a:ext cx="8300000" cy="3300000"/>""", string alpha = "") => new(Rooted(
        $"""<p:sp><p:nvSpPr><p:cNvPr id="90" name="판"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr><p:spPr><a:xfrm>{box}</a:xfrm><a:prstGeom prst="roundRect"><a:avLst/></a:prstGeom><a:solidFill><a:srgbClr val="102040">{alpha}</a:srgbClr></a:solidFill></p:spPr></p:sp>"""));

    /// <summary>The new design: on every slide a background colour, a panel behind the text, the font and its colour; nothing lost.</summary>
    public static byte[] Redesigned(byte[] deck, string font = "맑은 고딕") => Edit(deck, document =>
    {
        for (int n = 1; n <= 3; n++)
        {
            var data = document.Slide(n).Slide!.CommonSlideData!;
            data.Background = new P.Background(new P.BackgroundProperties(new A.SolidFill(new A.RgbColorModelHex { Val = "203864" }), new A.EffectList()));
            data.ShapeTree!.InsertAfter(Panel(), data.ShapeTree.GetFirstChild<P.GroupShapeProperties>());
            foreach (var face in data.Descendants<A.LatinFont>().Cast<A.TextFontType>().Concat(data.Descendants<A.EastAsianFont>())) (face.Typeface, face.Panose) = (font, null);
        }
    });

    public static byte[] Png(Color colour)
    {
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(BitmapSource.Create(1, 1, 96, 96, PixelFormats.Bgr24, null, new[] { colour.B, colour.G, colour.R }, 3)));
        using var stream = new MemoryStream();
        encoder.Save(stream);
        return stream.ToArray();
    }
}

/// <summary>design_draft and design_apply (a122 WP4) with the pictures replaced: no PowerPoint. The scenarios of the requirement
/// "특별예배 파일의 새 디자인" and every refusal; a refusal leaves the church's folder and the jobs as they were.</summary>
public sealed partial class DesignTests : IDisposable
{
    private const string List = "04.성탄예배";
    private readonly WriteRoot root = new();
    private readonly TempFolder church = new(), own = new();
    private readonly string service, deck, kept;
    private readonly byte[] original;

    public DesignTests()
    {
        service = Directory.CreateDirectory(Path.Combine(church.Path, "성탄예배")).FullName;
        deck = church.File(@"성탄예배\2026\성탄예배-1부.pptx");
        kept = church.File(@"성탄예배\2026\성탄예배-1부-기존디자인.pptx");
        original = DesignDecks.Church(deck);
        Recipe(new { redesignFiles = new[] { deck }, serviceFolder = service });
        root.Jobs.Now = Then;
    }

    // The clock of the year folder: a day of the service's year, whatever this PC says.
    private static DateTime Then() => new(2026, 12, 20, 9, 0, 0);

    public void Dispose()
    {
        own.Dispose();
        church.Dispose();
        root.Dispose();
    }

    private void Recipe(object settings) => root.Folder.File($@"Admin\Mcp\recipes\{List}.json", JsonSerializer.Serialize(settings));

    // The pictures say which deck was drawn: the deck's own slides white, a draft's black; one for each slide.
    private DesignTools Tools => new(root.Root, root.Jobs, new PowerPointHost(() => false, installed: () => throw new InvalidOperationException("PowerPoint must not be asked")))
    {
        Draw = path => [.. Enumerable.Range(0, PptxReader.Read(path).Slides.Count).Select(_ => DesignDecks.Png(Bytes.Sha(path) == JobStore.Sha(original) ? Colors.White : Colors.Black))],
        Installed = font => font != "이 PC에 없는 글꼴"
    };

    private string Draft(byte[]? bytes = null)
    {
        string path = own.File("새 디자인.pptx");
        File.WriteAllBytes(path, bytes ?? DesignDecks.Redesigned(original));
        return path;
    }

    private static (DesignDraftResult Result, List<byte[]> Pictures) Answer(CallToolResult answer) =>
        (JsonSerializer.Deserialize<DesignDraftResult>(((TextContentBlock)answer.Content[0]).Text, ReadTools.Json)!,
            answer.Content.Skip(1).Cast<ImageContentBlock>().Select(i => i.DecodedData.ToArray()).ToList());

    private DesignDraftResult Drafted(byte[]? bytes = null, string? job = null) => Answer(Tools.DesignDraftTool(List, deck, Draft(bytes), job)).Result;

    // Every file in the church's folder and in the jobs.
    private string State() => string.Join("\n", new[] { church.Path, root.Jobs.BackupFolder }.Where(Directory.Exists)
        .SelectMany(f => Directory.GetFileSystemEntries(f, "*", SearchOption.AllDirectories)).Order(StringComparer.Ordinal).Select(p => p + (File.Exists(p) ? " " + Bytes.Sha(p) : "")));

    private string Refused(Action call)
    {
        string before = State();
        string message = Assert.Throws<McpException>(call).Message;
        Assert.Equal(before, State());
        return message;
    }

    // --- design_draft ---

    // Scenario "초안".
    [Fact]
    public void ADraftLeavesTheDeckAndGivesBeforeAndAfterOfEverySlide()
    {
        string before = string.Join("|", Directory.GetFileSystemEntries(church.Path, "*", SearchOption.AllDirectories));
        string source = Draft();
        var (result, pictures) = Answer(Tools.DesignDraftTool(List, deck, source));
        Assert.Equal(original, File.ReadAllBytes(deck));
        Assert.Equal(before, string.Join("|", Directory.GetFileSystemEntries(church.Path, "*", SearchOption.AllDirectories)));
        Assert.Equal((deck, Bytes.Sha(deck), Bytes.Sha(source)), (result.Path, result.OriginalSha256, result.DraftSha256));
        Assert.Equal(result.DraftSha256, Bytes.Sha(result.Draft));
        Assert.True(JobStore.IsUnder(result.Draft, root.Jobs.BackupFolder));

        Assert.Equal([1, 2, 3], result.Slides.Select(s => s.Slide));
        byte[] white = DesignDecks.Png(Colors.White), black = DesignDecks.Png(Colors.Black);
        Assert.All(result.Slides, s => Assert.Equal((white, black), (File.ReadAllBytes(s.Before), File.ReadAllBytes(s.After)), (a, b) => a.Item1.SequenceEqual(b.Item1) && a.Item2.SequenceEqual(b.Item2)));
        Assert.Equal([white, black, white, black, white, black], pictures);
        Assert.Equal([], result.Slides.SelectMany(s => s.MayBeLost));
        Assert.Equal([], result.DeckMayBeLost);
        Assert.Null(result.PicturesNote);
        Assert.Empty(result.NewFonts); // 맑은 고딕 was in the deck
        Assert.Equal(["design-1"], Directory.GetDirectories(Path.GetDirectoryName(Path.GetDirectoryName(result.Draft))!).Select(Path.GetFileName)); // of the job
        Assert.Contains($"design_draft\t{result.Job}\t{deck}\tok", File.ReadAllText(Directory.GetFiles(root.Jobs.LogFolder).Single()));
        Assert.Empty(root.Tools.Backups()); // nothing changed: nothing to restore
    }

    [Fact]
    public void ANewFontIsNamedForTheBroadcastPc()
    {
        var result = Drafted(DesignDecks.Redesigned(original, "한컴 말랑말랑 Bold"));
        Assert.Equal(["한컴 말랑말랑 Bold"], result.NewFonts);
        Assert.Contains("한컴 말랑말랑 Bold", result.Note);
    }

    [Fact]
    public void WindowsOwnFontListAnswersByTheNamePowerPointShows()
    {
        Assert.True(DesignDraft.Installed("맑은 고딕"));
        Assert.True(DesignDraft.Installed("Malgun Gothic"));
        Assert.False(DesignDraft.Installed("이 PC에 없는 글꼴"));
    }

    [Fact]
    public void ALongDeckShowsItsFirstFourPairsAndSaysHowToSeeTheRest()
    {
        TestDecks.Build(deck, [.. Enumerable.Repeat(TestDecks.Verse, 6)]);
        var (result, pictures) = Answer(Tools.DesignDraftTool(List, deck, Draft(DesignDecks.Edit(File.ReadAllBytes(deck), d => d.Slide(1).Slide!.CommonSlideData!.ShapeTree!.Append(DesignDecks.Panel("""<a:off x="0" y="6000000"/><a:ext cx="100000" cy="100000"/>"""))))));
        Assert.Equal((6, 8), (result.Slides.Count, pictures.Count));
        Assert.Contains("\"5-6\"", result.PicturesNote);
    }

    // Scenarios "키가 없는 레시피" and "설교 파일", and where the deck may be.
    [Theory]
    [InlineData("noKey", "has no redesignFiles")]
    [InlineData("empty", "is not in the redesignFiles")]
    [InlineData("other", "is not in the redesignFiles")]
    [InlineData("text", "has no redesignFiles")]
    [InlineData("noRecipe", "has no recipe settings file of its own")]
    [InlineData("damaged", "is not valid JSON")]
    [InlineData("noServiceFolder", "has no serviceFolder")]
    [InlineData("outside", "is not inside the service folder")]
    [InlineData("editable", "has no redesignFiles")]
    [InlineData("library", "library")]
    [InlineData("gone", "There is no file")]
    [InlineData("ppt", "is not a .pptx file")]
    public void OnlyADeckTheRecipeNamesInItsServiceFolderIsTaken(string kind, string reason)
    {
        string path = deck;
        if (kind == "outside") File.Copy(deck, path = church.File("성탄예배-1부.pptx"));
        if (kind == "library") File.Copy(deck, path = church.File($@"성탄예배\{Library.SongFolderName}\곡.pptx"));
        if (kind == "gone") path = church.File(@"성탄예배\2026\없음.pptx");
        if (kind == "ppt") File.Copy(deck, path = church.File(@"성탄예배\2026\옛것.ppt"));
        Recipe(kind switch
        {
            "noKey" => new { serviceFolder = service },
            "empty" => new { serviceFolder = service, redesignFiles = Array.Empty<string>() },
            "other" => new { serviceFolder = service, redesignFiles = new[] { kept, "성탄예배-1부.pptx" } }, // a full path only, as editableFiles
            "text" => new { serviceFolder = service, redesignFiles = path },
            "noServiceFolder" => new { redesignFiles = new[] { path } },
            "editable" => new { serviceFolder = service, editableFiles = new[] { path } },
            _ => new { serviceFolder = service, redesignFiles = new[] { path } }
        });
        string recipe = Path.Combine(root.Root.RecipesFolder, List + ".json");
        if (kind == "noRecipe") File.Delete(recipe);
        if (kind == "damaged") File.WriteAllText(recipe, "{");
        string draft = Draft();
        Assert.Contains(reason, Refused(() => Tools.DesignDraftTool(List, path, draft)));
        Assert.False(Directory.Exists(root.Jobs.BackupFolder));
    }

    [Fact]
    public void ADeckThroughALinkIsRefused()
    {
        string elsewhere = Directory.CreateDirectory(Path.Combine(church.Path, "다른 곳")).FullName, link = Path.Combine(service, "2027");
        File.Copy(deck, Path.Combine(elsewhere, "1부.pptx"));
        using (var made = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("cmd.exe", $"/c mklink /J \"{link}\" \"{elsewhere}\"") { CreateNoWindow = true })!) made.WaitForExit();
        string path = Path.Combine(link, "1부.pptx");
        Recipe(new { redesignFiles = new[] { path }, serviceFolder = service });
        try { Assert.Contains("is a link to another place", Refused(() => Tools.DesignDraftTool(List, path, Draft()))); }
        finally { Directory.Delete(link); }
    }

    [Fact]
    public void ADraftThroughALinkIntoTheServersFolderIsRefused()
    {
        string downloads = Path.GetDirectoryName(root.Folder.File(@"Admin\Mcp\downloads\x\download.pptx"))!, link = Path.Combine(own.Path, "링크");
        File.Copy(Draft(), Path.Combine(downloads, "download.pptx"));
        using (var made = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("cmd.exe", $"/c mklink /J \"{link}\" \"{downloads}\"") { CreateNoWindow = true })!) made.WaitForExit();
        try { Assert.Contains("goes through a link into a server's own folder", Refused(() => Tools.DesignDraftTool(List, deck, Path.Combine(link, "download.pptx")))); }
        finally { Directory.Delete(link); }
    }

    [Theory]
    [InlineData(@"\\server\share\1부.pptx", "network or device path")]
    [InlineData("1부.pptx", "not a full path")]
    public void ADeckThatIsNoFullPathOfThisPcIsRefused(string path, string reason) =>
        Assert.Contains(reason, Refused(() => Tools.DesignDraftTool(List, path, Draft())));

    [Theory]
    [InlineData("설교-성탄예배.pptx")]
    [InlineData("성탄 설교 (최종).PPTX")]
    [InlineData("decomposed")] // the name as a Mac writes it
    [InlineData("설\u200B교.pptx")] // a character nobody sees in between
    public void ASermonIsRefusedEvenWhenTheRecipeNamesIt(string name)
    {
        if (name == "decomposed") name = "설교.pptx".Normalize(System.Text.NormalizationForm.FormD);
        string sermon = church.File(@"성탄예배\2026\" + name);
        File.Copy(deck, sermon);
        Recipe(new { redesignFiles = new[] { sermon }, serviceFolder = service });
        Assert.Contains("a sermon is never redesigned", Refused(() => Tools.DesignDraftTool(List, sermon, Draft())));
        string job = Drafted0();
        Assert.Contains("a sermon is never redesigned", Refused(() => Tools.DesignApply(List, sermon, job, true)));
    }

    // A job that exists, for a refusal that comes before the draft is looked for.
    private string Drafted0()
    {
        string id = root.Jobs.UseJob(null);
        root.Jobs.FolderOf(id);
        return id;
    }

    // Scenario "글이 달라진 초안": a character anywhere, and every other way words or slides may differ.
    public static TheoryData<string, string> WordChanges => new()
    {
        { "character", "Slide 1: the words of text box 1 differ from character 14 on" }, { "space", "Slide 3: the words" }, { "decomposed", "Slide 3: the words" },
        { "group", "Slide 1: the words" }, { "table", "Slide 1: the words" }, { "lineBreak", "Slide 1: the words" }, { "paragraph", "Slide 1: the words" }, { "field", "Slide 3: the words" },
        { "case", "Slide 3: the words of text box 1 differ from character 1 on" }, { "smartArt", "Slide 3: the words" }, { "chart", "Slide 3: the words" }, { "notes", "The notes of slide 1: the words" }, { "notesGone", "The notes of slide 1: a text box of the deck is not in the draft" },
        { "boxGone", "Slide 1: " }, { "boxNew", "Slide 3: the draft has a text box the deck does not have" }, { "boxOrder", "in another order" },
        { "slideGone", "2 slides and the deck has 3" }, { "slideNew", "4 slides and the deck has 3" }, { "slideOrder", "slides in another order" }
    };

    [Theory]
    [MemberData(nameof(WordChanges))]
    public void ADraftWithOtherWordsOrSlidesIsRefused(string kind, string reason)
    {
        byte[] from = original;
        if (kind == "smartArt") File.WriteAllBytes(deck, from = DesignDecks.Edit(original, d => SmartArt(d, "조직도의 글")));
        if (kind == "chart") File.WriteAllBytes(deck, from = DesignDecks.Edit(original, d => Chart(d, "출석")));
        if (kind == "case") File.WriteAllBytes(deck, from = DesignDecks.Edit(original, d => DesignDecks.Run(d.Slide(3), 2).Text!.Text = "Amen"));
        if (kind == "slideOrder") // two slides nobody can tell apart by their words
            File.WriteAllBytes(deck, from = DesignDecks.Edit(original, d => DesignDecks.Run(d.Slide(3), 2).Text!.Text = ""));
        byte[] draft = DesignDecks.Edit(from, d =>
        {
            var (first, last) = (d.Slide(1), d.Slide(3));
            var ending = DesignDecks.Run(last, 2);
            var tree = first.Slide!.CommonSlideData!.ShapeTree!;
            var ids = d.PresentationPart!.Presentation!.SlideIdList!;
            switch (kind)
            {
                case "character": DesignDecks.Shape(first, 2).Descendants<A.Text>().Last().Text = "항상 기빠하라"; break;
                case "case": ending.Text!.Text = "amen"; break;
                case "chart": last.ChartParts.Single().ChartSpace!.Descendants<A.Text>().Single().Text = "결석"; break;
                case "space": ending.Text!.Text = "맺음 "; break;
                case "decomposed": ending.Text!.Text = "맺음".Normalize(System.Text.NormalizationForm.FormD); break;
                case "group": DesignDecks.Run(first, 21).Text!.Text = "묶음 안의 말"; break;
                case "table": first.Slide.Descendants<A.TableCell>().Last().Descendants<A.Text>().Single().Text = "기쁘다 구주 오셨네"; break;
                case "lineBreak": DesignDecks.Shape(first, 21).Descendants<A.Break>().Single().Remove(); break;
                case "paragraph":
                    var paragraphs = DesignDecks.Shape(first, 2).Descendants<A.Paragraph>().ToList();
                    foreach (var run in paragraphs[1].Elements<A.Run>().ToList()) { run.Remove(); paragraphs[0].Append(run); }
                    paragraphs[1].Remove();
                    break;
                case "field": ending.InsertAfterSelf(new A.Field(new A.Text("3")) { Id = "{B6F15528-21DE-4FAA-801E-634DDDAF4B2B}", Type = "slidenum" }); break;
                case "smartArt":
                    var data = last.DiagramDataParts.Single();
                    data.DataModelRoot!.Descendants<A.Text>().Single().Text = "조직도의 말";
                    break;
                case "notes": first.NotesSlidePart!.NotesSlide!.Descendants<A.Text>().Single().Text = "사회자 대기"; break;
                case "notesGone": first.DeletePart(first.NotesSlidePart!); break;
                case "boxGone": DesignDecks.Shape(first, 4).Remove(); break;
                case "boxNew": last.Slide!.CommonSlideData!.ShapeTree!.Append(new P.Shape(DesignDecks.Rooted(TestDecks.Box(50, "새 글", "<a:bodyPr/>", "<a:p><a:r><a:t>메리 크리스마스</a:t></a:r></a:p>")))); break;
                case "boxOrder": var title = DesignDecks.Shape(first, 4); title.Remove(); tree.Append(title); break;
                case "slideGone": ids.LastChild!.Remove(); d.PresentationPart.DeletePart(last); break;
                case "slideNew":
                    var added = d.PresentationPart.AddNewPart<SlidePart>("rIdNew");
                    added.Slide = (P.Slide)last.Slide!.CloneNode(true);
                    added.AddPart(last.SlideLayoutPart!);
                    ids.Append(new P.SlideId { Id = 900, RelationshipId = "rIdNew" });
                    break;
                case "slideOrder": var moved = ids.LastChild!; moved.Remove(); ids.PrependChild(moved); break;
            }
        });
        if (kind == "slideOrder") // the words are the same at every place, so only the slides' ids tell
        {
            TestDecks.Build(deck, [TestDecks.Verse, TestDecks.Verse + TestDecks.Picture]);
            from = File.ReadAllBytes(deck);
            draft = DesignDecks.Edit(from, d => { var ids = d.PresentationPart!.Presentation!.SlideIdList!; var moved = ids.LastChild!; moved.Remove(); ids.PrependChild(moved); });
        }
        string message = Refused(() => Tools.DesignDraftTool(List, deck, Draft(draft)));
        Assert.Contains(reason, message);
        Assert.False(Directory.Exists(root.Jobs.BackupFolder)); // no job begins with a refusal
    }

    private static void Chart(PresentationDocument d, string title)
    {
        const string c = "http://schemas.openxmlformats.org/drawingml/2006/chart", a = "http://schemas.openxmlformats.org/drawingml/2006/main";
        var slide = d.Slide(3);
        slide.AddNewPart<ChartPart>("rIdChart").ChartSpace = new DocumentFormat.OpenXml.Drawing.Charts.ChartSpace(
            $"""<c:chartSpace xmlns:c="{c}" xmlns:a="{a}"><c:chart><c:title><c:tx><c:rich><a:bodyPr/><a:p><a:r><a:t>{title}</a:t></a:r></a:p></c:rich></c:tx></c:title><c:plotArea><c:layout/></c:plotArea></c:chart></c:chartSpace>""");
        slide.Slide!.CommonSlideData!.ShapeTree!.Append(new P.GraphicFrame(DesignDecks.Rooted(
            $"""<p:graphicFrame><p:nvGraphicFramePr><p:cNvPr id="41" name="차트"/><p:cNvGraphicFramePr/><p:nvPr/></p:nvGraphicFramePr><p:xfrm><a:off x="0" y="0"/><a:ext cx="1000" cy="1000"/></p:xfrm><a:graphic><a:graphicData uri="{c}"><c:chart xmlns:c="{c}" r:id="rIdChart"/></a:graphicData></a:graphic></p:graphicFrame>""")));
    }

    private static void SmartArt(PresentationDocument d, string text)
    {
        const string dgm = "http://schemas.openxmlformats.org/drawingml/2006/diagram", a = "http://schemas.openxmlformats.org/drawingml/2006/main";
        var slide = d.Slide(3);
        var data = slide.AddNewPart<DiagramDataPart>("rIdDm");
        data.DataModelRoot = new DocumentFormat.OpenXml.Drawing.Diagrams.DataModelRoot(
            $"""<dgm:dataModel xmlns:dgm="{dgm}" xmlns:a="{a}"><dgm:ptLst><dgm:pt modelId="1"><dgm:prSet/><dgm:spPr/><dgm:t><a:bodyPr/><a:lstStyle/><a:p><a:r><a:t>{text}</a:t></a:r></a:p></dgm:t></dgm:pt></dgm:ptLst><dgm:cxnLst/><dgm:bg/><dgm:whole/></dgm:dataModel>""");
        slide.Slide!.CommonSlideData!.ShapeTree!.Append(new P.GraphicFrame(DesignDecks.Rooted(
            $"""<p:graphicFrame><p:nvGraphicFramePr><p:cNvPr id="40" name="조직도"/><p:cNvGraphicFramePr/><p:nvPr/></p:nvGraphicFramePr><p:xfrm><a:off x="0" y="0"/><a:ext cx="1000" cy="1000"/></p:xfrm><a:graphic><a:graphicData uri="{dgm}"><dgm:relIds xmlns:dgm="{dgm}" r:dm="rIdDm" r:lo="rIdDm" r:qs="rIdDm" r:cs="rIdDm"/></a:graphicData></a:graphic></p:graphicFrame>""")));
    }

    // The same words with their runs split otherwise, an empty panel and an empty box more, one empty box less: no other words.
    [Fact]
    public void RunsAndEmptyBoxesAreNoWords()
    {
        File.WriteAllBytes(deck, DesignDecks.Edit(original, d => d.Slide(3).Slide!.CommonSlideData!.ShapeTree!.Append(new P.Shape(DesignDecks.Rooted(TestDecks.Box(60, "빈 상자", "<a:bodyPr/>", "<a:p/><a:p/>"))))));
        var result = Drafted(DesignDecks.Edit(File.ReadAllBytes(deck), d =>
        {
            DesignDecks.Shape(d.Slide(3), 60).Remove();
            var run = DesignDecks.Run(d.Slide(3), 2);
            var rest = (A.Run)run.CloneNode(true);
            (run.Text!.Text, rest.Text!.Text) = ("맺", "음");
            run.InsertAfterSelf(rest);
        }));
        Assert.Empty(result.Slides.SelectMany(s => s.MayBeLost));
    }

    // What PowerPoint does not draw is no word and no loss: a layout's placeholder, an empty timing tree; and a theme's fonts for other scripts are not the design's.
    [Fact]
    public void WhatNobodySeesIsNoDifference()
    {
        const string mc = "http://schemas.openxmlformats.org/markup-compatibility/2006", p14 = "http://schemas.microsoft.com/office/powerpoint/2010/main";
        string Form(string text) => TestDecks.Box(70, "두 모양", "<a:bodyPr/>", $"<a:p><a:r><a:t>{text}</a:t></a:r></a:p>");
        File.WriteAllBytes(deck, DesignDecks.Edit(original, d =>
        {
            d.Slide(3).Slide!.CommonSlideData!.ShapeTree!.Append(new AlternateContent(
                $"""<mc:AlternateContent xmlns:mc="{mc}" xmlns:p14="{p14}"><mc:Choice Requires="p14">{DesignDecks.Rooted(Form("새 모양"))}</mc:Choice><mc:Fallback>{DesignDecks.Rooted(Form("옛 모양"))}</mc:Fallback></mc:AlternateContent>"""));
            d.Slide(1).SlideLayoutPart!.SlideLayout!.CommonSlideData!.ShapeTree!.Append(new P.Shape(DesignDecks.Rooted(
                TestDecks.Box(71, "제목 자리", "<a:bodyPr/>", "<a:p><a:r><a:t>제목을 입력하십시오</a:t></a:r></a:p>").Replace("<p:nvPr/>", "<p:nvPr><p:ph type=\"title\"/></p:nvPr>"))));
        }));
        var result = Drafted(DesignDecks.Edit(File.ReadAllBytes(deck), d =>
        {
            d.Slide(1).SlideLayoutPart!.SlideLayout!.Descendants<P.Shape>().Single(s => s.NonVisualShapeProperties!.NonVisualDrawingProperties!.Id! == 71).Remove();
            d.Slide(2).Slide!.Append(new P.Timing(new P.TimeNodeList(new P.ParallelTimeNode(new P.CommonTimeNode { Id = 1, Duration = "indefinite", Restart = P.TimeNodeRestartValues.Never, NodeType = P.TimeNodeValues.TmingRoot }))));
            var theme = d.Slide(1).SlideLayoutPart!.SlideMasterPart!.ThemePart!.Theme!;
            theme.Descendants<A.MajorFont>().Single().Append(new A.SupplementalFont { Script = "Jpan", Typeface = "이 PC에 없는 글꼴" });
        }));
        Assert.Empty(result.Slides.SelectMany(s => s.MayBeLost));
        Assert.Empty(result.NewFonts);
    }

    // What a draft may lose is told, each on its slide; the redesign above loses nothing.
    public static TheoryData<string, int, string> Losses => new()
    {
        { "transition", 1, "transition (and its timing): gone" }, { "transitionOther", 1, "transition (and its timing): different" }, { "transitionNew", 2, "transition (and its timing): new" },
        { "animation", 1, "animation: gone" }, { "animationTarget", 1, "animation: it moves a shape that is not on the slide any more" }, { "media", 2, "sound or video: gone" },
        { "picture", 2, "picture '그림 6': gone" }, { "logoHidden", 2, "picture '로고' of the layout or master (a logo?): not shown any more" }, { "logoHiddenByLayout", 2, "picture '로고' of the layout or master (a logo?): not shown any more" }, { "layoutTextOff", 2, "text \"산소망 예배\" of the layout or master: not shown any more" },
        { "logoGone", 3, "picture '로고' of the layout or master (a logo?): not shown any more" }, { "logoCovered", 2, "picture '로고' of the layout or master (a logo?): may be covered" },
        { "pictureCovered", 2, "picture '그림 6': may be covered" }, { "textCovered", 3, "text \"맺음\": may be covered" }, { "outside", 3, "text \"맺음\": reaches outside the slide" },
        { "pictureHidden", 2, "picture '그림 6': hidden" }, { "link", 1, "link to https://example.org/: gone" }, { "linkOther", 1, "link to https://example.org/: gone" }, { "bullet", 1, "bullet or number '▶ (U+25B6)': gone" },
        { "comments", 1, "review comments: gone" }, { "slideHidden", 3, "the slide is hidden now" }, { "slideShown", 3, "the slide was hidden and is shown now" },
        { "size", 0, "slide size: 12192000 x 6858000 before, 9144000 x 6858000 now" }, { "embeddedFont", 0, "embedded font '다음_SemiBold': gone" }, { "sections", 0, "sections: gone" }, { "customShows", 0, "custom shows: gone" }, { "showSettings", 0, "slide show settings" }
    };

    [Theory]
    [MemberData(nameof(Losses))]
    public void WhatADraftLosesIsTold(string kind, int slide, string said)
    {
        const string P14 = "http://schemas.microsoft.com/office/powerpoint/2010/main";
        byte[] from = DesignDecks.Edit(original, d =>
        {
            var presentation = d.PresentationPart!.Presentation!;
            switch (kind)
            {
                case "media":
                    DesignTricks.Sound(d);
                    break;
                case "slideShown": d.Slide(3).Slide!.Show = false; break;
                case "comments":
                    Comments(d);
                    break;
                case "embeddedFont":
                    using (var data = new MemoryStream([1, 2, 3])) d.PresentationPart.AddNewPart<FontPart>("application/x-fontdata", "rIdFont").FeedData(data);
                    presentation.EmbeddedFontList = new P.EmbeddedFontList(new P.EmbeddedFont(new P.Font { Typeface = "다음_SemiBold" }, new P.RegularFont { Id = "rIdFont" }));
                    break;
                case "sections":
                    presentation.Append(new P.PresentationExtensionList(new P.PresentationExtension(new OpenXmlUnknownElement("p14", "sectionLst", P14)) { Uri = "{521415D9-36F7-43E2-AB2F-B90AF26B5E84}" }));
                    break;
                case "customShows":
                    presentation.InsertAfter(new P.CustomShowList(new P.CustomShow(new P.SlideList(new P.SlideListEntry { Id = presentation.SlideIdList!.Elements<P.SlideId>().First().RelationshipId!.Value! })) { Name = "짧은 순서", Id = 0 }), presentation.NotesSize);
                    break;
                case "showSettings":
                    d.PresentationPart.AddNewPart<PresentationPropertiesPart>().PresentationProperties = new P.PresentationProperties(new P.ShowProperties(new P.PresenterSlideMode()) { Loop = true });
                    break;
            }
        });
        File.WriteAllBytes(deck, from);
        var result = Drafted(DesignDecks.Edit(DesignDecks.Redesigned(from), d =>
        {
            var (first, second, last) = (d.Slide(1), d.Slide(2), d.Slide(3));
            var presentation = d.PresentationPart!.Presentation!;
            var layout = first.SlideLayoutPart!;
            switch (kind)
            {
                case "transition": first.Slide!.Transition = null; break;
                case "transitionOther": first.Slide!.Transition!.AdvanceAfterTime = "9000"; break;
                case "transitionNew": second.Slide!.Append(new P.Transition(DesignDecks.Transition)); break;
                case "animation": first.Slide!.Timing = null; break;
                case "animationTarget": DesignDecks.Shape(first, 2).NonVisualShapeProperties!.NonVisualDrawingProperties!.Id = 77; break;
                case "media": second.Slide!.Descendants<P.Picture>().Last().Remove(); foreach (var r in second.DataPartReferenceRelationships.ToList()) second.DeleteReferenceRelationship(r); break;
                case "picture": second.Slide!.Descendants<P.Picture>().Single().Remove(); break;
                case "logoHidden": second.Slide!.ShowMasterShapes = false; break;
                case "logoHiddenByLayout": layout.SlideLayout!.ShowMasterShapes = false; break;
                case "layoutTextOff": second.Slide!.ShowMasterShapes = false; break;
                case "logoGone": layout.SlideMasterPart!.SlideMaster!.Descendants<P.Picture>().Single().Remove(); break;
                case "logoCovered": second.Slide!.CommonSlideData!.ShapeTree!.Append(DesignDecks.Panel("""<a:off x="9000000" y="5000000"/><a:ext cx="3192000" cy="1858000"/>""")); break;
                case "pictureCovered": second.Slide!.CommonSlideData!.ShapeTree!.Append(DesignDecks.Panel("""<a:off x="0" y="0"/><a:ext cx="100000" cy="60000"/>""")); break;
                case "textCovered": last.Slide!.CommonSlideData!.ShapeTree!.Append(DesignDecks.Panel()); break;
                case "outside": DesignDecks.Shape(last, 2).ShapeProperties!.Transform2D!.Offset!.X = 9_000_000; break;
                case "pictureHidden": second.Slide!.Descendants<P.Picture>().Single().NonVisualPictureProperties!.NonVisualDrawingProperties!.Hidden = true; break;
                case "link": first.Slide!.Descendants<A.HyperlinkOnClick>().Single().Remove(); break;
                case "linkOther":
                    first.AddHyperlinkRelationship(new Uri("https://example.com/"), true, "rIdOther");
                    first.Slide!.Descendants<A.HyperlinkOnClick>().Single().Id = "rIdOther";
                    break;
                case "bullet": DesignDecks.Shape(first, 21).Descendants<A.CharacterBullet>().Single().Remove(); break;
                case "comments": first.DeletePart(first.SlideCommentsPart!); break;
                case "slideHidden": last.Slide!.Show = false; break;
                case "slideShown": last.Slide!.Show = null; break;
                case "size": presentation.SlideSize!.Cx = 9_144_000; break;
                case "embeddedFont": presentation.EmbeddedFontList = null; break;
                case "customShows": presentation.CustomShowList!.Remove(); break;
                case "sections": presentation.PresentationExtensionList = null; break;
                case "showSettings": d.PresentationPart.PresentationPropertiesPart!.PresentationProperties!.ShowProperties!.Loop = false; break;
            }
        }));
        var told = slide == 0 ? result.DeckMayBeLost : result.Slides[slide - 1].MayBeLost;
        Assert.Contains(told, line => line.StartsWith(said, StringComparison.Ordinal));
    }

    // What the deck covered or hid already is not the draft's doing; a panel one sees through covers nothing.
    [Fact]
    public void WhatWasSoBeforeIsNotTold()
    {
        File.WriteAllBytes(deck, DesignDecks.Edit(original, d =>
        {
            d.Slide(2).Slide!.CommonSlideData!.ShapeTree!.Append(DesignDecks.Panel("""<a:off x="0" y="0"/><a:ext cx="100000" cy="60000"/>"""));
            DesignDecks.Shape(d.Slide(1), 4).NonVisualShapeProperties!.NonVisualDrawingProperties!.Hidden = true;
            DesignDecks.Shape(d.Slide(3), 2).ShapeProperties!.Transform2D!.Offset!.X = 9_000_000;
        }));
        var result = Drafted(DesignDecks.Edit(File.ReadAllBytes(deck), d => d.Slide(3).Slide!.CommonSlideData!.ShapeTree!.Append(DesignDecks.Panel(alpha: "<a:alpha val=\"30000\"/>"))));
        Assert.Empty(result.Slides.SelectMany(s => s.MayBeLost));
    }

    // The files a draft may not be.
    [Theory]
    [InlineData("same", "byte for byte")]
    [InlineData("macro", "macros")]
    [InlineData("cut", "not a readable zip package")]
    [InlineData("html", "not a PowerPoint file")]
    [InlineData("linked", "outside the file")]
    [InlineData("mediaGone", "not a presentation the Open XML reader can open")]
    [InlineData("noType", "The draft is damaged")]
    [InlineData("badXml", "faults the deck does not have")]
    [InlineData("noRelation", "faults the deck does not have")]
    [InlineData("font", "이 PC에 없는 글꼴")]
    [InlineData("bulletFont", "이 PC에 없는 글꼴")]
    [InlineData("none", "There is no file")]
    [InlineData("server", "a server's own folder")]
    [InlineData("large", "a deck over 1 MB is not edited or drawn here")]
    [InlineData("job", "There is no job")]
    [InlineData("onAir", "on air")]
    [InlineData("lostSlide", "PowerPoint shows 2 slides")]
    public void ADraftThatCannotBeTakenIsRefused(string kind, string reason)
    {
        byte[] good = DesignDecks.Redesigned(original);
        const string picture = "r:embed=\"rIdImg\"";
        byte[] bytes = kind switch
        {
            "same" => original,
            "macro" => TestPackages.Change(good, zip => TestPackages.Put(zip, "ppt/vbaProject.bin", "x")),
            "cut" => good[..(good.Length / 2)],
            "html" => "<html/>"u8.ToArray(),
            "linked" => TestPackages.Change(good, zip => TestPackages.AddRelationship(zip, TestPackages.SlideRels(zip), TestPackages.Relationships + "image", "https://example.org/a.png", external: true)),
            "mediaGone" => TestPackages.Change(good, zip => zip.Entries.First(e => e.FullName.EndsWith(".png", StringComparison.Ordinal)).Delete()),
            "noType" => TestPackages.Change(good, zip => TestPackages.Put(zip, "ppt/media/other.xyz", "x")),
            "badXml" => DesignDecks.Edit(good, d => DesignDecks.Shape(d.Slide(1), 2).ShapeProperties!.Append(new A.Transform2D())),
            "noRelation" => TestPackages.Change(good, zip =>
            {
                string slide = zip.Entries.First(e => e.FullName.StartsWith("ppt/slides/slide", StringComparison.Ordinal) && TestPackages.Read(zip, e.FullName).Contains(picture)).FullName;
                TestPackages.Put(zip, slide, TestPackages.Read(zip, slide).Replace(picture, "r:embed=\"none\""));
            }),
            "bulletFont" => DesignDecks.Edit(good, d => DesignDecks.Shape(d.Slide(1), 21).Descendants<A.CharacterBullet>().Single().InsertBeforeSelf(new A.BulletFont { Typeface = "이 PC에 없는 글꼴" })),
            "font" => DesignDecks.Redesigned(original, "이 PC에 없는 글꼴"),
            _ => good
        };
        string draft = Draft(bytes);
        if (kind == "none") File.Delete(draft);
        if (kind == "server") File.Copy(draft, draft = root.Folder.File(@"Admin\Mcp\downloads\x\download.pptx"));
        if (kind == "large")
        {
            root.Jobs.Limits = new() { Edited = 1024 * 1024 };
            using var stream = File.OpenWrite(draft);
            stream.SetLength(root.Jobs.Limits.Edited + 1);
        }
        var tools = kind == "lostSlide" ? new DesignTools(root.Root, root.Jobs, new PowerPointHost(() => false)) { Installed = _ => true, Draw = path => [.. Enumerable.Repeat(DesignDecks.Png(Colors.Red), Bytes.Sha(path) == JobStore.Sha(original) ? 3 : 2)] } : Tools;
        using var onAir = kind == "onAir" ? root.OnAir() : null;
        Assert.Contains(reason, Refused(() => tools.DesignDraftTool(List, deck, draft, kind == "job" ? "0badc0de" : null)));
        Assert.False(Directory.Exists(root.Jobs.BackupFolder));
    }

    // Without PowerPoint there are no pictures, so there is no draft.
    [Fact]
    public void ADraftThatCannotBeDrawnIsNone()
    {
        var tools = new DesignTools(root.Root, root.Jobs, new PowerPointHost(() => false, installed: () => false)) { Installed = _ => true };
        Assert.Contains("PowerPoint is not installed", Refused(() => tools.DesignDraftTool(List, deck, Draft())));
        Assert.False(Directory.Exists(root.Jobs.BackupFolder));
    }

    // --- design_apply ---

    // Scenario "적용", and the way back.
    [Fact]
    public void AnApprovedDraftTakesTheDecksPlaceAndTheOldOneStaysBesideIt()
    {
        var draft = Drafted();
        var done = Tools.DesignApply(List, deck, draft.Job, true);
        Assert.Equal((deck, draft.Job, draft.DraftSha256, kept), (done.Path, done.Job, done.Sha256, done.KeptAs));
        Assert.Equal(draft.DraftSha256, Bytes.Sha(deck));
        Assert.Equal(original, File.ReadAllBytes(kept));
        Assert.Equal(new[] { deck, kept }.Order(StringComparer.Ordinal), Directory.GetFileSystemEntries(Path.GetDirectoryName(deck)!).Order(StringComparer.Ordinal)); // no temp file

        var backup = Assert.Single(root.Tools.Backups());
        Assert.Equal((draft.Job, deck, JobStore.Sha(original)), (backup.Id, Assert.Single(backup.Files).Path, backup.Files[0].Sha256));
        Assert.Equal([kept], backup.Added);

        var restored = root.Tools.BackupRestore(draft.Job);
        Assert.Equal([deck], restored.Restored);
        Assert.Equal([kept], restored.StillThere); // named: it is the operator's
        Assert.Null(restored.Note);
        Assert.Equal(original, File.ReadAllBytes(deck));
        Assert.Equal(original, File.ReadAllBytes(kept));
        root.Tools.BackupRestore(restored.BackupOfCurrent!);
        Assert.Equal(draft.DraftSha256, Bytes.Sha(deck));
    }

    // The preparation's own copy (service_file_add) with its other changes: one job, and the deck stays the job's to edit.
    [Fact]
    public void ADeckOfTheSamePreparationIsRedesignedInItsJob()
    {
        root.Jobs.Now = () => new(2026, 12, 20, 9, 0, 0);
        string added = Path.Combine(service, @"2026\2부.pptx");
        Recipe(new { redesignFiles = new[] { added }, serviceFolder = service });
        string job = new WebTools(root.Root, root.Jobs).ServiceFileAdd(List, deck, @"2026\2부.pptx", true).Job;
        var draft = Answer(Tools.DesignDraftTool(List, added, Draft(), job)).Result;
        Assert.Equal(job, draft.Job);
        Tools.DesignApply(List, added, job, true);
        Assert.Equal(job, root.Tools.PptxEdit(added, [new("move_slide", 3, To: 1)], job).Job);
        Assert.Equal([added], root.Tools.BackupRestore(job).Restored);
        Assert.Equal(original, File.ReadAllBytes(added));
    }

    [Fact]
    public void TheLastDraftOfTheDeckIsTheOneApplied()
    {
        var first = Drafted();
        var second = Drafted(DesignDecks.Redesigned(original, "한컴 말랑말랑 Bold"), first.Job);
        Assert.Equal((first.Job, "design-2"), (second.Job, Path.GetFileName(Path.GetDirectoryName(second.Draft))));
        // Another deck's draft in between is not taken for this one.
        string other = church.File(@"성탄예배\2026\다른.pptx");
        File.Copy(deck, other);
        Recipe(new { redesignFiles = new[] { deck, other }, serviceFolder = service });
        Tools.DesignDraftTool(List, other, Draft(), first.Job);
        Assert.Equal(second.DraftSha256, Tools.DesignApply(List, deck, first.Job, true).Sha256);
    }

    // Scenario "초안 뒤에 바뀐 파일" and every other refusal: nothing changes.
    [Theory]
    [InlineData("notApproved", "operatorApproved")]
    [InlineData("noDraft", "has no draft of")]
    [InlineData("otherJob", "has no draft of")]
    [InlineData("noJob", "There is no job")]
    [InlineData("blankJob", "Give the job id")]
    [InlineData("deckChanged", "was changed after the draft was made")]
    [InlineData("draftChanged", "is not the one that was checked")]
    [InlineData("draftGone", "is not the one that was checked")]
    [InlineData("keptThere", "an old copy is never overwritten")]
    [InlineData("lockFile", "open in PowerPoint")]
    [InlineData("held", "is open in another program")]
    [InlineData("onAir", "on air")]
    [InlineData("notNamedAnyMore", "is not in the redesignFiles")]
    [InlineData("duringWrite", "was changed by another program")]
    public void AnApplyThatIsRefusedChangesNothing(string kind, string reason)
    {
        var draft = Drafted();
        string job = kind switch { "otherJob" => Drafted0(), "noJob" => "0badc0de", "blankJob" => " ", _ => draft.Job }, path = deck;
        if (kind == "noDraft")
        {
            File.Copy(deck, path = church.File(@"성탄예배\2026\다른.pptx"));
            Recipe(new { redesignFiles = new[] { deck, path }, serviceFolder = service });
        }
        if (kind == "deckChanged") File.WriteAllBytes(deck, DesignDecks.Edit(original, d => DesignDecks.Run(d.Slide(3), 2).Text!.Text = "운영자의 글"));
        if (kind == "draftChanged") File.WriteAllBytes(draft.Draft, original);
        if (kind == "draftGone") File.Delete(draft.Draft);
        if (kind == "keptThere") File.WriteAllText(kept, "the operator's own");
        if (kind == "lockFile") church.File(@"성탄예배\2026\~$성탄예배-1부.pptx", "x");
        if (kind == "notNamedAnyMore") Recipe(new { serviceFolder = service, redesignFiles = Array.Empty<string>() });
        if (kind == "duringWrite")
        {
            byte[] theirs = [.. original, 0];
            root.Jobs.BeforeReplace = p => File.WriteAllBytes(p, theirs);
            Assert.Contains(reason, Assert.Throws<McpException>(() => Tools.DesignApply(List, path, job, true)).Message);
            Assert.Equal(theirs, File.ReadAllBytes(deck)); // theirs stays, and no copy is left beside it
            Assert.False(File.Exists(kept));
            return;
        }
        using var onAir = kind == "onAir" ? root.OnAir() : null;
        using var held = kind == "held" ? new FileStream(deck, FileMode.Open, FileAccess.Read, FileShare.Read) : null;
        Assert.Contains(reason, Refused(() => Tools.DesignApply(List, path, job, kind != "notApproved")));
    }

    [Fact]
    public async Task ADeckAnotherToolCallHoldsIsRefused()
    {
        var draft = Drafted();
        var jobs = new JobStore(root.Root, () => false, TimeSpan.FromMilliseconds(100));
        var tools = new DesignTools(root.Root, jobs, new PowerPointHost(() => false));
        await root.WhileHeld(deck, () => Assert.Contains("is changing", Assert.Throws<McpException>(() => tools.DesignApply(List, deck, draft.Job, true)).Message));
        Assert.Equal(original, File.ReadAllBytes(deck));
    }
}

// The one test with PowerPoint: the real pictures of a draft, and a drafted and an applied deck open with the alerts on without a question.
[Collection(PowerPointCollection.Name)]
public partial class DesignPowerPointTests
{
    [PowerPointFact]
    public void ADraftIsDrawnAndTheAppliedDeckOpensWithoutAQuestion()
    {
        using var root = new WriteRoot();
        root.Jobs.Now = () => new(2026, 12, 20, 9, 0, 0); // (the deck is in the folder of 2026)
        using var own = new TempFolder();
        string service = Directory.CreateDirectory(Path.Combine(root.Path, "예배", "성탄예배")).FullName, deck = root.Folder.File(@"예배\성탄예배\2026\1부.pptx");
        DesignDecks.Church(deck);
        byte[] original = DesignDecks.Edit(File.ReadAllBytes(deck), d => d.PackageProperties.Title = Guid.NewGuid().ToString()); // (this run's deck and no other's)
        File.WriteAllBytes(deck, original);
        root.Folder.File(@"Admin\Mcp\recipes\04.성탄예배.json", JsonSerializer.Serialize(new { redesignFiles = new[] { deck }, serviceFolder = service }));
        string source = own.File("새 디자인.pptx");
        File.WriteAllBytes(source, DesignDecks.Redesigned(original));
        var host = new PowerPointHost(() => false, privateDesktop: () => true, onAirMark: PowerPointHelperReviewTests.NewMark());
        var tools = new DesignTools(root.Root, root.Jobs, host);
        try
        {
            var answer = tools.DesignDraftTool("04.성탄예배", deck, source);
            var draft = JsonSerializer.Deserialize<DesignDraftResult>(((TextContentBlock)answer.Content[0]).Text, ReadTools.Json)!;
            Assert.Equal(7, answer.Content.Count);
            // The bottom of slide 3: white before, the new background after.
            static string Corner(string png)
            {
                var frame = new FormatConvertedBitmap(BitmapFrame.Create(new MemoryStream(File.ReadAllBytes(png)), BitmapCreateOptions.None, BitmapCacheOption.OnLoad), PixelFormats.Bgr24, null, 0);
                Assert.Equal((1920, 1080), (frame.PixelWidth, frame.PixelHeight));
                var pixel = new byte[3];
                frame.CopyPixels(new System.Windows.Int32Rect(960, 1070, 1, 1), pixel, 3, 0);
                return $"{pixel[2]:X2}{pixel[1]:X2}{pixel[0]:X2}";
            }
            Assert.Equal(("FFFFFF", "203864"), (Corner(draft.Slides[2].Before), Corner(draft.Slides[2].After)));
            // Of this call nothing is left; other test processes make their own folders there at the same time.
            Assert.DoesNotContain(Directory.GetDirectories(RenderTools.RenderRoot, "design-*"), folder =>
            {
                try { return File.ReadAllBytes(Path.Combine(folder, "before.pptx")).SequenceEqual(original); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
            });
            Assert.True(host.WaitIdle(TimeSpan.FromSeconds(120)));
            Assert.Equal(3, PptxPicturePowerPointTests.Ask(File.ReadAllBytes(draft.Draft)).SlideCount);
            tools.DesignApply("04.성탄예배", deck, draft.Job, true);
            Assert.Equal(3, PptxPicturePowerPointTests.Ask(File.ReadAllBytes(deck)).SlideCount);
        }
        finally { Assert.True(host.WaitIdle(TimeSpan.FromSeconds(120)), "PowerPoint did not end"); }
    }

    // What PowerPoint shows for drafts the server took before the review (H1 a, c) and refuses now: the letters of slide 3 are not the deck's,
    // though the file still holds these. Of a SmartArt (H1 d) it shows the data part's words and draws them itself; the server compares the drawing part too, for programs that show that. Set AXICULTUS_KEEP_PICTURES to a folder to look at them.
    [PowerPointFact]
    public void PowerPointShowsOtherWordsForTheDraftsThatAreRefused()
    {
        using var folder = new TempFolder();
        byte[] church = DesignDecks.Church(folder.File("1부.pptx"));
        // A SmartArt Office itself wrote (slide 3 of its preview template, as a deck).
        string office = Directory.EnumerateFiles(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), @"Microsoft Office\root\Office16"), "PREVIEWTEMPLATE.POTX", SearchOption.AllDirectories).First();
        byte[] smart = TestPackages.Change(File.ReadAllBytes(office), zip => TestPackages.Put(zip, "[Content_Types].xml", TestPackages.Read(zip, "[Content_Types].xml").Replace("presentationml.template.main", "presentationml.presentation.main")));
        static byte[] Shown(byte[] deck)
        {
            var drawn = new Dictionary<int, byte[]>();
            PptxPicturePowerPointTests.Ask(deck, drawn);
            return drawn[3];
        }
        var pictures = new Dictionary<string, byte[]>
        {
            ["deck"] = Shown(church),
            ["field"] = Shown(DesignDecks.Edit(church, d => DesignTricks.Field(d))),
            ["field-as-words"] = Shown(DesignDecks.Edit(church, d => DesignDecks.Run(d.Slide(3), 2).Text!.Text = "3")),
            ["forms"] = Shown(DesignDecks.Edit(church, d => DesignTricks.TwoForms(DesignDecks.Shape(d.Slide(3), 2), "다른 말"))),
            ["forms-as-words"] = Shown(DesignDecks.Edit(church, d => DesignDecks.Run(d.Slide(3), 2).Text!.Text = "다른 말")),
            ["smartart"] = Shown(smart),
            ["smartart-data"] = Shown(TestPackages.Change(smart, zip => TestPackages.Put(zip, "ppt/diagrams/data1.xml", TestPackages.Read(zip, "ppt/diagrams/data1.xml").Replace("<a:t>하나</a:t>", "<a:t>바뀜</a:t>")))),
            ["smartart-drawing"] = Shown(DesignTricks.SmartArtDrawing(smart, "<a:t>하나</a:t>", "<a:t>바뀜</a:t>"))
        };
        if (Environment.GetEnvironmentVariable("AXICULTUS_KEEP_PICTURES") is { Length: > 0 } keep)
            foreach (var (name, picture) in pictures) File.WriteAllBytes(Path.Combine(Directory.CreateDirectory(keep).FullName, name + ".png"), picture);
        Assert.Multiple(
            () => Assert.False(pictures["field"].SequenceEqual(pictures["deck"]), "field"),
            () => Assert.True(pictures["field"].SequenceEqual(pictures["field-as-words"]), "a field shows the slide's number"),
            () => Assert.False(pictures["forms"].SequenceEqual(pictures["deck"]), "forms"),
            () => Assert.True(pictures["forms"].SequenceEqual(pictures["forms-as-words"]), "the form for others is shown"),
            () => Assert.False(pictures["smartart-data"].SequenceEqual(pictures["smartart"]), "the data part is shown"),
            () => Assert.True(pictures["smartart-drawing"].SequenceEqual(pictures["smartart"]), "the drawing part is not shown"));
    }
}
