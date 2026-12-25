using System.Text.Json;
using DocumentFormat.OpenXml.Packaging;
using ModelContextProtocol;
using Xunit;

namespace Axicultus.Mcp.Tests;

/// <summary>picture_deck_create (a122 task 3.3): the operator's pictures as a new deck in the list's service folder, by the
/// rules of service_file_add. Every refusal leaves that folder and the jobs as they were.</summary>
public sealed class PictureDeckTests : IDisposable
{
    private const string List = "04.성탄예배", Target = @"2027\성탄 사진.pptx";
    private readonly WriteRoot root = new();
    private readonly TempFolder church = new();
    private readonly string service, wide, tall;

    public PictureDeckTests()
    {
        service = Directory.CreateDirectory(Path.Combine(church.Path, "성탄예배")).FullName;
        wide = TestPictures.Write(church.File(@"사진\넓은.jpg"), 1600, 900);
        tall = TestPictures.Write(church.File(@"사진\높은.png"), 300, 600, jpeg: false);
        Recipe(service);
        root.Jobs.Now = () => new(2027, 12, 24, 9, 0, 0);
    }

    public void Dispose()
    {
        church.Dispose();
        root.Dispose();
    }

    private void Recipe(string? folder) => root.Folder.File($@"Admin\Mcp\recipes\{List}.json", JsonSerializer.Serialize(new { editableFiles = Array.Empty<string>(), serviceFolder = folder }));

    private WebTools Tools => new(root.Root, root.Jobs);

    private PictureDeckResult Make(string target = Target, string? job = null, params DeckPicture[] pictures) =>
        Tools.PictureDeckCreate(List, pictures.Length == 0 ? [new(wide, "성탄의 밤"), new(tall, AltText: "나무")] : pictures, target, true, job);

    [Fact]
    public void EachPictureIsASlideOfANew16By9Deck()
    {
        var made = Make();
        Assert.Equal((Path.Combine(service, Target), Bytes.Sha(made.Path), new FileInfo(made.Path).Length, 2), (made.Path, made.Sha256, made.Size, made.SlideCount));
        Assert.Equal([made.Path], Directory.GetFileSystemEntries(Path.GetDirectoryName(made.Path)!)); // no temp file
        Assert.Contains("넓은.jpg", made.PictureChanges[0]);
        Assert.StartsWith("slide 2, ", made.PictureChanges[1]);

        var deck = PptxReader.Read(made.Path);
        Assert.Equal((12_192_000L, 6_858_000L), (deck.SlideSize!.Width, deck.SlideSize.Height));
        Assert.Equal(["성탄의 밤"], deck.Slides[0].Shapes.Single().Paragraphs.Select(p => p.Text));
        Assert.Empty(deck.Slides[1].Shapes);
        var first = deck.Slides[0].Pictures!.Single().Box!;
        Assert.InRange((double)first.Width / first.Height, 1.777, 1.779);
        Assert.True(first.Y + first.Height < deck.Slides[0].Shapes.Single().Box!.Y);
        // The second picture as high as the slide less the margin, in the middle, with its own proportions.
        Assert.Equal(new ShapeBox((12_192_000 - 3_086_100) / 2, 342_900, 3_086_100, 6_172_200), deck.Slides[1].Pictures!.Single().Box);
        Assert.Equal("나무", deck.Slides[1].Pictures!.Single().AltText);

        Assert.Empty(PptxEditor.LooseEnds(made.Path));
        Assert.Empty(TestDecks.Problems(made.Path));
        using var document = PresentationDocument.Open(made.Path, false);
        Assert.Equal(2, document.PresentationPart!.SlideParts.Count()); // the empty slide it began with is gone
        Assert.Contains("000000", document.PresentationPart.SlideMasterParts.Single().SlideMaster!.CommonSlideData!.Background!.OuterXml);
    }

    [Fact]
    public void TheDeckBelongsToItsJobAsAnAddedFileDoes()
    {
        var made = Make();
        Assert.Equal([made.Path], Assert.Single(root.Tools.Backups()).Added);
        string log = File.ReadAllText(Directory.GetFiles(Path.Combine(root.Mcp, "log")).Single());
        Assert.Contains("picture_deck_create", log);
        Assert.DoesNotContain("성탄의 밤", log); // never text content

        PptxOperation[] more = [new("picture_slide", After: 2, Picture: wide)];
        Assert.Contains($"put it there in job {made.Job}", Assert.Throws<McpException>(() => root.Tools.PptxEdit(made.Path, more)).Message);
        Assert.Equal(3, root.Tools.PptxEdit(made.Path, more, made.Job).SlideCount);
        Assert.Equal([made.Path], root.Tools.BackupRestore(made.Job).StillThere);
        Assert.Equal(made.Sha256, Bytes.Sha(made.Path));

        // A second deck in the same preparation; and small as it is, it is made while a show is on air, like a copied file.
        using (root.OnAir()) Assert.Equal(made.Job, Make(@"2028\둘째.pptx", made.Job, new DeckPicture(tall)).Job);
        Assert.Equal(2, root.Tools.Backups().Single(j => j.Id == made.Job).Added!.Count);
    }

    // On air nothing large is even written to the temp folder: the pictures are not opened (one is damaged).
    [Fact]
    public void OnAirALargePictureDeckIsRefusedBeforeItIsMade()
    {
        string cut = church.File(@"사진\끊긴.jpg");
        File.WriteAllBytes(cut, File.ReadAllBytes(wide)[..2000]);
        root.Jobs.Limits = new() { Large = 1000 };
        using (root.OnAir()) Assert.Contains("on air", Assert.Throws<McpException>(() => Make(Target, null, new DeckPicture(cut))).Message);
    }

    // The deck is made in the temp folder, whose folder goes with the call, also when a step after the copy runs out of memory.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheWorkFolderGoesAndAFileOfAFailedCallToo(bool fails)
    {
        string? work = null, added = null;
        var tools = new WebTools(root.Root, root.Jobs)
        {
            AfterAddedFileWritten = file =>
            {
                added = file;
                work = Directory.GetDirectories(RenderTools.RenderRoot, "made-*").Single(d => File.Exists(Path.Combine(d, "deck.pptx")) && Same(Path.Combine(d, "deck.pptx"), file));
                if (fails) throw new OutOfMemoryException();
            }
        };
        static bool Same(string one, string two)
        {
            try { return Bytes.Sha(one) == Bytes.Sha(two); }
            catch (IOException) { return false; } // another test's
        }
        void Create() => tools.PictureDeckCreate(List, [new(wide)], Target, true);
        if (fails) Assert.Contains("too large for the memory of this PC", Assert.Throws<McpException>(Create).Message);
        else Create();
        Assert.False(Directory.Exists(work));
        Assert.Equal(!fails, File.Exists(added));
    }

    // What the deck holds is what a slide row of the list shows: the saved list takes it as a powerpoint row.
    [Fact]
    public void TheDeckGoesIntoAListAsAPowerPointRow()
    {
        root.Recipe();
        root.List();
        var made = Make();
        root.Tools.ServiceListSave("01.주일예배", root.Reader.ServiceListGet("01.주일예배").Stamp, [new() { Kind = "powerpoint", Path = made.Path }], made.Job);
        Assert.Equal(("powerpoint", made.Path), root.Reader.ServiceListGet("01.주일예배").Rows.Select(r => (r.Kind, r.Path)).Single());
    }

    public static TheoryData<string, string> Refusals => new()
    {
        { "notApproved", "operatorApproved" }, { "none", "No pictures" }, { "damaged", "cannot be read as a picture" }, { "heic", "HEIC" },
        { "gone", "There is no file" }, { "caption", "too long" }, { "jpg", "must end in .pptx" }, { "noYear", "folder of its year" }, { "outside", "is not inside the service folder" },
        { "there", "already exists" }, { "noFolder", "serviceFolder" }, { "full", "free" }, { "fullTemp", "free" }, { "large", "With the pictures the deck would be" }, { "job", "There is no job" }, { "record", "test" }
    };

    [Theory]
    [MemberData(nameof(Refusals))]
    public void ARefusalLeavesNothingBehind(string kind, string reason)
    {
        string cut = church.File(@"사진\끊긴.jpg"), heic = church.File(@"사진\폰.jpg");
        File.WriteAllBytes(cut, File.ReadAllBytes(wide)[..2000]);
        File.WriteAllBytes(heic, [0, 0, 0, 24, .. "ftypheic"u8, 0, 0, 0, 0]);
        if (kind == "there") church.File(@"성탄예배\2027\성탄 사진.pptx", "the operator's own file");
        if (kind == "noFolder") Recipe(null);
        string State() => string.Join("\n", Directory.GetFileSystemEntries(church.Path, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal)
            .Select(p => p + (File.Exists(p) ? " " + Bytes.Sha(p) : "")));
        string before = State();
        DeckPicture[] pictures = kind switch
        {
            "none" => [], "damaged" => [new(wide), new(cut)], "heic" => [new(wide), new(heic)], "gone" => [new(wide), new(wide + "x")],
            "large" => [new(wide), new(wide), new(cut)], // (the sizes are looked at before the pictures)
            "caption" => [new(wide), new(tall, new string('가', 90))], _ => [new(wide)]
        };
        string target = kind switch { "jpg" => @"2027\사진.jpg", "noYear" => "사진.pptx", "outside" => @"..\사진.pptx", _ => Target };
        root.Jobs.Limits = kind switch
        {
            "full" => new() { FreeSpace = path => path.StartsWith(church.Path, StringComparison.Ordinal) ? 1000 : long.MaxValue },
            "fullTemp" => new() { FreeSpace = path => path.StartsWith(church.Path, StringComparison.Ordinal) ? long.MaxValue : 1000 },
            "large" => new() { Edited = 2 * new FileInfo(wide).Length },
            _ => root.Jobs.Limits
        };
        var tools = new WebTools(root.Root, root.Jobs)
        {
            AfterAddedFileWritten = kind == "record" ? _ => throw new IOException("test") : null
        };
        string message = Assert.Throws<McpException>(() => tools.PictureDeckCreate(List, pictures, target, kind != "notApproved", kind == "job" ? "0badc0de" : null)).Message;
        Assert.Contains(reason, message);
        Assert.Equal(before, State());
        Assert.Empty(root.Tools.Backups());
    }
}
