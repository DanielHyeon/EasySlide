using System.Diagnostics;
using System.Text.Json;
using ModelContextProtocol;
using Xunit;

namespace Axicultus.Mcp.Tests;

/// <summary>service_file_add (a122 WP2): one new file into the folder a list's recipe names as serviceFolder. Every
/// refusal leaves that folder, the source and the jobs as they were.</summary>
public sealed class ServiceFileAddTests : IDisposable
{
    private const string List = "04.성탄예배";
    private readonly WriteRoot root = new();
    private readonly TempFolder church = new();
    private readonly string service, source;

    public ServiceFileAddTests()
    {
        service = Directory.CreateDirectory(Path.Combine(church.Path, "성탄예배")).FullName;
        source = church.File(@"지난해\성탄예배-1부.pptx", "last year's deck");
        church.File(@"성탄예배\있는 파일.txt", "the operator's own file");
        Recipe(new { editableFiles = Array.Empty<string>(), serviceFolder = service });
    }

    public void Dispose()
    {
        church.Dispose();
        root.Dispose();
    }

    private WebTools Tools => new(root.Root, root.Jobs);
    private void Recipe(object settings) => root.Folder.File($@"Admin\Mcp\recipes\{List}.json", JsonSerializer.Serialize(settings));
    private ServiceFileAddResult Add(string target, string? from = null, bool approved = true, string? job = null, WebTools? tools = null) =>
        (tools ?? Tools).ServiceFileAdd(List, from ?? source, target, approved, job);

    // Every file and folder with its bytes: what a refusal must leave alone.
    private static string State(string folder) => string.Join("\n", Directory.GetFileSystemEntries(folder, "*", SearchOption.AllDirectories)
        .Order(StringComparer.Ordinal).Select(p => p + (File.Exists(p) ? " " + Bytes.Sha(p) : "")));

    private string Refused(Action call)
    {
        string before = State(church.Path);
        string message = Assert.Throws<McpException>(call).Message;
        Assert.Equal(before, State(church.Path));
        Assert.Empty(root.Tools.Backups()); // no job either
        Assert.DoesNotContain("unexpected error", message); // refused by a rule, not by a fault
        return message;
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ANewFileIsCopiedIntoANewSubFolderAndRecordedForTheJob(bool absolute)
    {
        string target = Path.Combine(service, "2027", "성탄예배-1부.pptx");
        var added = Add(absolute ? target : @"2027\성탄예배-1부.pptx");
        Assert.Equal((target, new FileInfo(source).Length, Bytes.Sha(source), source), (added.Path, added.Size, added.Sha256, added.Source));
        Assert.Equal(Bytes.Sha(source), Bytes.Sha(target));
        Assert.Equal([target], Directory.GetFileSystemEntries(Path.GetDirectoryName(target)!)); // no temp file
        var job = Assert.Single(root.Tools.Backups());
        Assert.Equal(added.Job, job.Id);
        Assert.Equal([target], job.Added);
        Assert.Contains("service_file_add", File.ReadAllText(Directory.GetFiles(Path.Combine(root.Mcp, "log")).Single()));

        // The next file of the same preparation, with "/" and into the folder that is there now.
        var second = Add("2027/성탄예배-2부.pptx", job: added.Job);
        Assert.Equal(added.Job, second.Job);
        Assert.Equal([target, second.Path], Assert.Single(root.Tools.Backups()).Added);
    }

    [Theory]
    [InlineData("있는 파일.txt")]
    [InlineData("있는 파일.TXT")]
    [InlineData("A.TXT")]
    public void AnExistingNameInAnyCaseIsRefused(string target)
    {
        church.File(@"성탄예배\a.txt", "a");
        string from = church.File("새 글.txt", "new");
        Assert.Contains("already exists", Refused(() => Add(target, from)));
    }

    // The folder is set once: each year is a sub-folder beside the older ones, whose files and the base folder's stay as they are.
    [Fact]
    public void ANewYearGoesBesideTheOlderOne()
    {
        string first = Add(@"2027\설교.pptx").Path, own = church.File(@"성탄예배\2028\받은 설교.pptx", "the operator's");
        church.File(@"성탄예배\설교.pptx", "the first year's");
        string before = State(service);
        string next = Add(@"2028\설교.pptx", first).Path;
        Assert.Equal(Path.Combine(service, "2028", "설교.pptx"), next);
        File.Delete(next);
        Assert.Equal(before, State(service));
        foreach (string there in new[] { @"2028\받은 설교.pptx", @"2027\설교.pptx", "설교.pptx" })
            Assert.Contains("already exists", Assert.Throws<McpException>(() => Add(there)).Message);
        Assert.Equal(before, State(service));
        // The operator's own file under a new name beside it.
        Assert.Equal(Bytes.Sha(own), Add(@"2028\받은 설교 (편집).pptx", own).Sha256);
    }

    [Fact]
    public void AFolderOfThatNameIsRefused()
    {
        Directory.CreateDirectory(Path.Combine(service, "x.pptx"));
        Assert.Contains("already exists", Refused(() => Add("x.pptx")));
    }

    [Theory]
    [InlineData(@"..\x.pptx")]
    [InlineData(@"2027\..\x.pptx")]
    [InlineData(@"2027\..\..\x.pptx")]
    [InlineData("../x.pptx")]
    [InlineData(@"\x.pptx")]
    [InlineData("C:x.pptx")]
    [InlineData(@"C:\x.pptx")]
    [InlineData(@"\\server\share\x.pptx")]
    [InlineData(@"\\?\C:\x.pptx")]
    [InlineData(@"2027\CON\x.pptx")]
    [InlineData("NUL.pptx")]
    [InlineData(@"2027 \x.pptx")]
    [InlineData(@"2027.\x.pptx")]
    [InlineData(@"2027\\x.pptx")]
    [InlineData("x.txt:stream.pptx")]
    [InlineData("x?.pptx")]
    [InlineData(".pptx")]
    [InlineData("")]
    public void ATargetThatIsNotAPlainPathInsideTheFolderIsRefused(string target) => Refused(() => Add(target));

    [Fact]
    public void AnAbsoluteTargetBesideTheFolderIsRefused()
    {
        Assert.Contains("inside", Refused(() => Add(service + @"2\x.pptx"))); // a name that only starts like the folder's
        Assert.Contains("inside", Refused(() => Add(Path.Combine(church.Path, "x.pptx"))));
        Assert.Contains("inside", Refused(() => Add(service + @"\..\x.pptx")));
    }

    private static void Junction(string link, string to)
    {
        var made = Process.RunAndCaptureText(new ProcessStartInfo("cmd.exe", ["/c", "mklink", "/J", link, to]) { RedirectStandardOutput = true, RedirectStandardError = true });
        Assert.True(made.ExitStatus.ExitCode == 0, made.StandardError);
    }

    [Fact]
    public void ATargetThroughAJunctionIsRefused()
    {
        using var outside = new TempFolder();
        string link = Path.Combine(service, "2027");
        Junction(link, outside.Path);
        try
        {
            Assert.Contains("link", Refused(() => Add(@"2027\x.pptx")));
            Assert.Contains("link", Refused(() => Add(@"2027\sub\x.pptx")));
            Assert.Empty(Directory.GetFileSystemEntries(outside.Path));
        }
        finally { Directory.Delete(link); }
    }

    // A junction must not hide where a source comes from (the quarantine).
    [Fact]
    public void ASourceThroughAJunctionIsRefused()
    {
        root.Folder.File(@"Admin\Mcp\downloads\20261215-093000-1a2b3c\download.pptx", "from the internet");
        string link = Path.Combine(church.Path, "링크");
        Junction(link, Path.Combine(root.Mcp, "downloads"));
        try { Assert.Contains("link", Refused(() => Add("x.pptx", Path.Combine(link, "20261215-093000-1a2b3c", "download.pptx")))); }
        finally { Directory.Delete(link); }
    }

    [Fact]
    public void ASourceOnTheNetworkMissingOrAFolderIsRefused()
    {
        Assert.Contains("network", Refused(() => Add("x.pptx", @"\\server\share\x.pptx")));
        Assert.Contains("device path", Refused(() => Add("x.pptx", @"\\.\C:\x.pptx")));
        Assert.Contains("full path", Refused(() => Add("x.pptx", "x.pptx")));
        Assert.Contains("no file", Refused(() => Add("x.pptx", Path.Combine(church.Path, "없는 파일.pptx"))));
        string folder = Directory.CreateDirectory(Path.Combine(church.Path, "폴더.pptx")).FullName;
        Assert.Contains("no file", Refused(() => Add("x.pptx", folder)));
    }

    // A video of any size (the operator, 2026-12-25): the 64 MB of the reading tools are no limit for a copy.
    [Fact]
    public void AFileOverTheReadingToolsLimitIsCopied()
    {
        string big = Large("큰 영상.mp4");
        long before = GC.GetAllocatedBytesForCurrentThread();
        var added = Add(@"2027\큰 영상.mp4", big);
        Assert.InRange(GC.GetAllocatedBytesForCurrentThread() - before, 0, DataRoot.InflateLimit / 4); // block by block, never whole
        Assert.Equal((DataRoot.InflateLimit + 1, Bytes.Sha(big)), (added.Size, added.Sha256));
        Assert.Equal(added.Sha256, Bytes.Sha(added.Path));
        Assert.Null(added.Note);
        Assert.Equal([added.Path], Directory.GetFileSystemEntries(Path.GetDirectoryName(added.Path)!)); // no temp file

        // A deck of that size: the answer names the tools that refuse it.
        Assert.Contains("pptx_render and pptx_pictures refuse it", Add("큰 PPT.pptx", Large("큰 PPT.pptx")).Note);
        string deck = Path.Combine(service, "큰 PPT.pptx");
        Assert.Contains("64 MB", Assert.Throws<McpException>(() => Tools.PptxPictures(deck)).Message);
    }

    private string Large(string name)
    {
        string path = church.File(name);
        using var stream = File.Create(path);
        stream.SetLength(DataRoot.InflateLimit + 1);
        stream.Position = DataRoot.InflateLimit; // the last byte is not as the others: the hash sees a copy that is cut off
        stream.WriteByte(7);
        return path;
    }

    [Fact]
    public void TooLittleFreeSpaceIsRefusedWithBothFigures()
    {
        const long mb = 1024 * 1024;
        string video = church.File("영상.mp4");
        using (var stream = File.Create(video)) stream.SetLength(3 * mb);
        string? asked = null;
        WebTools Free(long bytes) => new(root.Root, root.Jobs) { FreeSpace = path => { asked = path; return bytes; } };
        string message = Refused(() => Add(@"2027\영상.mp4", video, tools: Free(503 * mb - 1)));
        Assert.Contains("503 MB", message);
        Assert.Contains("502 MB", message);
        Assert.StartsWith(service, asked); // the drive it goes to
        Assert.True(File.Exists(Add(@"2027\영상.mp4", video, tools: Free(503 * mb)).Path));
    }

    [Theory]
    [InlineData("grows")]
    [InlineData("shrinks")]
    [InlineData("rewritten")]
    [InlineData("disk full")]
    public void ASourceThatChangesOrAFailureDuringTheCopyLeavesNothing(string what)
    {
        string video = church.File("영상.mp4");
        File.WriteAllBytes(video, new byte[3 * 1024 * 1024]);
        var time = File.GetLastWriteTimeUtc(video);
        bool ran = false;
        var tools = new WebTools(root.Root, root.Jobs) { DuringCopy = () =>
        {
            if (ran) return;
            ran = true;
            Assert.Single(Directory.GetFiles(Path.Combine(service, "2027"), "*.tmp"));
            if (what == "disk full") throw new IOException("disk full (test)");
            using var stream = new FileStream(video, FileMode.Open, FileAccess.Write, FileShare.ReadWrite);
            if (what == "grows") { stream.Seek(0, SeekOrigin.End); stream.WriteByte(1); }
            else if (what == "shrinks") stream.SetLength(2 * 1024 * 1024 + 5);
            else stream.WriteByte(1);
            stream.Dispose();
            File.SetLastWriteTimeUtc(video, what == "rewritten" ? time.AddMinutes(1) : time); // each is seen without the other
        } };
        string folders = string.Join("|", Directory.GetFileSystemEntries(service, "*", SearchOption.AllDirectories));
        string message = Assert.Throws<McpException>(() => Add(@"2027\영상.mp4", video, tools: tools)).Message;
        Assert.True(ran);
        Assert.Contains(what == "disk full" ? "disk full" : "changed while it was copied", message);
        Assert.Equal(folders, string.Join("|", Directory.GetFileSystemEntries(service, "*", SearchOption.AllDirectories)));
        Assert.Empty(root.Tools.Backups());
    }

    [Theory]
    [InlineData(".pptx", true)]
    [InlineData(".PPTX", true)]
    [InlineData(".txt", true)]
    [InlineData(".jpg", true)]
    [InlineData(".jpeg", true)]
    [InlineData(".png", true)]
    [InlineData(".hwp", true)]
    [InlineData(".hwpx", true)]
    [InlineData(".pdf", true)]
    [InlineData(".mp4", true)]
    [InlineData(".mp3", true)]
    [InlineData(".exe", false)]
    [InlineData(".bat", false)]
    [InlineData(".cmd", false)]
    [InlineData(".ps1", false)]
    [InlineData(".vbs", false)]
    [InlineData(".js", false)]
    [InlineData(".lnk", false)]
    [InlineData(".pptm", false)]
    [InlineData(".ppt", false)]
    [InlineData(".json", false)]
    [InlineData("", false)]
    public void OnlyTheKindsOfFileAServiceUsesAreTaken(string extension, bool taken)
    {
        string from = church.File("자료" + extension, "x");
        if (taken) Assert.True(File.Exists(Add("새 자료" + extension, from).Path));
        else Assert.Contains("is not a .pptx", Refused(() => Add("새 자료" + extension, from)));
    }

    [Theory]
    [InlineData("x.txt")]
    [InlineData("x.exe")]
    [InlineData("x")]
    public void TheTargetKeepsTheSourcesExtension(string target) => Assert.Contains(".pptx", Refused(() => Add(target)));

    [Fact]
    public void TheOperatorsApprovalAndAJobTheServerKnowsAreNeeded()
    {
        Assert.Contains("operator", Refused(() => Add("x.pptx", approved: false)));
        Assert.Contains("no job", Refused(() => Add("x.pptx", job: "0badc0de")));
    }

    [Fact]
    public void WithoutAUsableServiceFolderTheOperatorIsAskedToSetIt()
    {
        void Asked() => Assert.Contains("operator", Refused(() => Add("x.pptx")));
        Recipe(new { editableFiles = Array.Empty<string>() });
        Asked();
        foreach (object folder in new object[] { "", " ", 5, "성탄예배", @"\\server\share", Path.GetPathRoot(service)!, Path.Combine(church.Path, "없는 폴더"), source })
        {
            Recipe(new { serviceFolder = folder });
            Asked();
        }
        File.Delete(Path.Combine(root.Mcp, "recipes", List + ".json"));
        Asked();
        // Another list's folder is not this list's.
        root.Folder.File(@"Admin\Mcp\recipes\04.송구영신.json", JsonSerializer.Serialize(new { serviceFolder = service }));
        Asked();
        Refused(() => Tools.ServiceFileAdd(@"..\recipes\04.송구영신", source, "x.pptx", true));
    }

    // Admin\Mcp and the library folders stay closed, also when a recipe names them.
    [Fact]
    public void TheServersFolderAndTheLibraryFoldersTakeNoFile()
    {
        foreach (string folder in new[] { root.Folder.File(@"Admin\Mcp\backgrounds\x"), church.File(@"새찬송가-wide\x"), church.File(@"복음성가-wide\x"), church.File(@"다른\Admin\Mcp\x") })
        {
            Recipe(new { serviceFolder = Path.GetDirectoryName(folder) });
            Refused(() => Add("x.pptx"));
            Assert.Empty(Directory.GetFileSystemEntries(Path.GetDirectoryName(folder)!));
        }
        // Nor a folder that holds one of them, or another one of the app's Admin tree.
        string song = Directory.CreateDirectory(Path.Combine(service, "찬송가", "곡")).FullName;
        root.Folder.File(@"Admin\Mcp\service-prep.json", JsonSerializer.Serialize(new { songFolder = song }));
        foreach (string folder in new[] { service, song, Path.Combine(song, "안"), root.Path, Path.Combine(root.Path, "Admin"), Path.Combine(root.Path, @"Admin\WorshipLists") })
        {
            Directory.CreateDirectory(folder);
            Recipe(new { serviceFolder = folder });
            Assert.Contains("is, holds or lies in", Refused(() => Add("x.pptx")));
        }
        // A library folder by its name, below a folder that is right.
        File.Delete(Path.Combine(root.Mcp, "service-prep.json"));
        Recipe(new { serviceFolder = service });
        Assert.Contains("library", Refused(() => Add(@"복음성가-wide\x.pptx")));
    }

    // Of the server's own folder only what library_add takes: a drawn score's deck and a download as it was checked.
    [Fact]
    public void FromTheServersFolderOnlyADrawnDeckOrACheckedDownloadIsTaken()
    {
        string score = root.Folder.File(@"Admin\Mcp\scores\20261215-093000-1a2b3c\주님 (G) 콘티.pptx", "drawn");
        root.Folder.File(@"Admin\Mcp\scores\20261215-093000-1a2b3c\deck.json", JsonSerializer.Serialize(new { fileName = Path.GetFileName(score) }));
        string beside = root.Folder.File(@"Admin\Mcp\scores\20261215-093000-1a2b3c\slide.png", "a picture of it");
        string backup = root.Folder.File(@"Admin\Mcp\backup\20261215-093000-1a2b3c4d\1-설교.pptx", "a backup");
        string elsewhere = church.File(@"다른\Admin\Mcp\scores\20261215-093000-1a2b3c\주님 (G) 콘티.pptx", "another server's");

        string deck = TestDecks.Sermon(church);
        string download = root.Folder.File(@"Admin\Mcp\downloads\20261215-093000-4d5e6f\download.pptx");
        File.Copy(deck, download);
        root.Folder.File(@"Admin\Mcp\downloads\20261215-093000-4d5e6f\source.json", JsonSerializer.Serialize(new { url = "https://example.org/a.pptx", sha256 = Bytes.Sha(deck) }));
        string changed = root.Folder.File(@"Admin\Mcp\downloads\20261215-093000-7a8b9c\download.pptx", "changed since");
        root.Folder.File(@"Admin\Mcp\downloads\20261215-093000-7a8b9c\source.json", JsonSerializer.Serialize(new { url = "https://example.org/a.pptx", sha256 = Bytes.Sha(deck) }));

        foreach (string from in new[] { backup, elsewhere }) Assert.Contains("server's own folder", Refused(() => Add("x.pptx", from)));
        Assert.Contains("server's own folder", Refused(() => Add("x.png", beside)));
        Assert.Contains("changed", Refused(() => Add("x.pptx", changed)));
        Assert.Equal("drawn from the score 20261215-093000-1a2b3c", Add("악보.pptx", score).Source);
        Assert.Equal("https://example.org/a.pptx", Add("받은 곡.pptx", download).Source);
        Assert.Equal(Bytes.Sha(deck), Bytes.Sha(Path.Combine(service, "받은 곡.pptx")));
    }

    // A step after the file was written fails: the file and the folders made for it go again.
    [Fact]
    public void AFailureAfterTheCopyLeavesNothingBehind()
    {
        var failing = new WebTools(root.Root, root.Jobs) { AfterAddedFileWritten = target =>
        {
            Assert.True(File.Exists(target));
            throw new IOException("disk full (test)");
        } };
        string message = Refused(() => Add(@"2027\새 폴더\x.pptx", tools: failing));
        Assert.Contains("was not added", message);
        Assert.Contains("disk full", message);

        // A folder that was there stays, also when it is empty.
        Directory.CreateDirectory(Path.Combine(service, "2027"));
        Refused(() => Add(@"2027\새 폴더\x.pptx", tools: failing));

        // A file where a folder is needed: the folders are not made.
        Refused(() => Add(@"있는 파일.txt\새 폴더\x.pptx"));

        // Changed by someone meanwhile: it is not deleted, and the answer says it is there.
        var changed = new WebTools(root.Root, root.Jobs) { AfterAddedFileWritten = target =>
        {
            File.AppendAllText(target, "the operator's change");
            throw new IOException("disk full (test)");
        } };
        Assert.Contains("IS in the service folder", Assert.Throws<McpException>(() => Add(@"2027\x.pptx", tools: changed)).Message);
        Assert.True(File.Exists(Path.Combine(service, "2027", "x.pptx")));
    }

    [Fact]
    public void AnUnreadableJobIsFoundBeforeTheCopy()
    {
        root.Folder.File($@"Admin\Mcp\backup\{DateTime.Now:yyyyMMdd-HHmmss}-0badc0de\manifest.json", "not json");
        string before = State(church.Path);
        Assert.Throws<McpException>(() => Add(@"2027\x.pptx", job: "0badc0de"));
        Assert.Equal(before, State(church.Path));
    }

    // It does not become editable, a new file may go in while a show is on air, and a restore leaves it (as library_add's).
    [Fact]
    public void TheFileIsNotEditableByItselfAndARestoreLeavesIt()
    {
        string text = church.File("안내.txt", "1. 곡");
        ServiceFileAddResult added;
        using (root.OnAir()) added = Add("안내.txt", text);
        Assert.Contains("editableFiles", Assert.Throws<McpException>(() => root.Tools.TextWrite(added.Path, "2. 곡")).Message);
        Assert.Equal("1. 곡", File.ReadAllText(added.Path));

        // With the operator's entry it is, and the job's restore gives the bytes that were copied.
        Recipe(new { editableFiles = new[] { added.Path }, serviceFolder = service });
        root.Tools.TextWrite(added.Path, "2. 곡", added.Job);
        var restored = root.Tools.BackupRestore(added.Job);
        Assert.Equal("1. 곡", File.ReadAllText(added.Path));
        Assert.Equal([added.Path], restored.StillThere);
    }
}
