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
    private DateTime now = new(2027, 12, 24, 9, 0, 0); // new files go into 2027 or 2028

    public ServiceFileAddTests()
    {
        service = Directory.CreateDirectory(Path.Combine(church.Path, "성탄예배")).FullName;
        source = church.File(@"지난해\성탄예배-1부.pptx", "last year's deck");
        church.File(@"성탄예배\있는 파일.txt", "the operator's own file");
        Recipe(new { editableFiles = Array.Empty<string>(), serviceFolder = service });
        root.Jobs.Now = () => now;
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
    [InlineData(@"2027\있는 파일.txt")]
    [InlineData(@"2027\있는 파일.TXT")]
    [InlineData(@"2027\A.TXT")]
    public void AnExistingNameInAnyCaseIsRefused(string target)
    {
        church.File(@"성탄예배\2027\있는 파일.txt", "the operator's own file");
        church.File(@"성탄예배\2027\a.txt", "a");
        string from = church.File("새 글.txt", "new");
        string message = Refused(() => Add(target, from));
        Assert.Contains("already exists", message);
        Assert.Contains("Ask the operator", message);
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
        foreach (string there in new[] { @"2028\받은 설교.pptx", @"2027\설교.pptx" })
            Assert.Contains("already exists", Assert.Throws<McpException>(() => Add(there)).Message);
        Assert.Throws<McpException>(() => Add("설교.pptx"));
        Assert.Equal(before, State(service));
        // The operator's own file under a new name beside it.
        Assert.Equal(Bytes.Sha(own), Add(@"2028\받은 설교 (편집).pptx", own).Sha256);
    }

    [Fact]
    public void AFolderOfThatNameIsRefused()
    {
        Directory.CreateDirectory(Path.Combine(service, "2027", "x.pptx"));
        Assert.Contains("already exists", Refused(() => Add(@"2027\x.pptx")));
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
    [InlineData(@"2027\NUL.pptx")]
    [InlineData(@"2027 \x.pptx")]
    [InlineData(@"2027.\x.pptx")]
    [InlineData(@"2027\\x.pptx")]
    [InlineData(@"2027\x.txt:stream.pptx")]
    [InlineData(@"2027\x?.pptx")]
    [InlineData(@"2027\.pptx")]
    [InlineData("")]
    public void ATargetThatIsNotAPlainPathInsideTheFolderIsRefused(string target) => Assert.DoesNotContain("folder of its year", Refused(() => Add(target))); // not for the year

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
        try { Assert.Contains("link", Refused(() => Add(@"2027\x.pptx", Path.Combine(link, "20261215-093000-1a2b3c", "download.pptx")))); }
        finally { Directory.Delete(link); }
    }

    [Fact]
    public void ASourceOnTheNetworkMissingOrAFolderIsRefused()
    {
        Assert.Contains("network", Refused(() => Add(@"2027\x.pptx", @"\\server\share\x.pptx")));
        Assert.Contains("device path", Refused(() => Add(@"2027\x.pptx", @"\\.\C:\x.pptx")));
        Assert.Contains("full path", Refused(() => Add(@"2027\x.pptx", "x.pptx")));
        Assert.Contains("no file", Refused(() => Add(@"2027\x.pptx", Path.Combine(church.Path, "없는 파일.pptx"))));
        string folder = Directory.CreateDirectory(Path.Combine(church.Path, "폴더.pptx")).FullName;
        Assert.Contains("no file", Refused(() => Add(@"2027\x.pptx", folder)));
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

        // A deck of that size: the answer says what the size costs; one over the limit of the edit names the tools that refuse it.
        string deck = Large("큰 PPT.pptx");
        Assert.Contains("every tool takes it", Add(@"2027\큰 PPT.pptx", deck).Note);
        root.Jobs.Limits = new() { Edited = DataRoot.InflateLimit };
        Assert.Contains("pptx_edit and pptx_render refuse it", Add(@"2027\더 큰 PPT.pptx", deck).Note);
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
        void Free(long bytes) => root.Jobs.Limits = new() { FreeSpace = path => { asked = path; return bytes; } };
        Free(503 * mb - 1);
        string message = Refused(() => Add(@"2027\영상.mp4", video));
        Assert.Contains("503 MB", message);
        Assert.Contains("502 MB", message);
        Assert.StartsWith(service, asked); // the drive it goes to
        Free(503 * mb);
        Assert.True(File.Exists(Add(@"2027\영상.mp4", video).Path));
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
            // Nobody can open the source for writing now; another file can still take its name (a program that saves by renaming).
            Assert.Throws<IOException>(() => new FileStream(video, FileMode.Open, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete).Dispose());
            string next = church.File("새 판.mp4");
            File.WriteAllBytes(next, new byte[3 * 1024 * 1024 + (what == "grows" ? 1 : what == "shrinks" ? -5 : 0)]);
            File.Move(video, church.Path + @"\지난 판.mp4");
            File.Move(next, video);
            File.SetLastWriteTimeUtc(video, what == "rewritten" ? time.AddMinutes(1) : time); // each is seen without the other
        } };
        string folders = string.Join("|", Directory.GetFileSystemEntries(service, "*", SearchOption.AllDirectories));
        string message = Assert.Throws<McpException>(() => Add(@"2027\영상.mp4", video, tools: tools)).Message;
        Assert.True(ran);
        Assert.Contains(what == "disk full" ? "disk full" : "changed while it was copied", message);
        Assert.Equal(folders, string.Join("|", Directory.GetFileSystemEntries(service, "*", SearchOption.AllDirectories)));
        Assert.Empty(root.Tools.Backups());
    }

    // A download or a recording that still runs: all its length may be there already, and not its bytes.
    [Fact]
    public void ASourceAnotherProgramIsWritingIsRefused()
    {
        string video = church.File("영상.mp4", "half of it");
        using (var writer = new FileStream(video, FileMode.Open, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete))
        {
            string message = Assert.Throws<McpException>(() => Add(@"2027\영상.mp4", video)).Message;
            Assert.Empty(Directory.GetDirectories(service));
            Assert.Contains("open in another program", message);
            Assert.Contains("has finished", message);
        }
        using (new FileStream(video, FileMode.Open, FileAccess.Read, FileShare.Read)) // one that only plays it is no matter
            Assert.True(File.Exists(Add(@"2027\영상.mp4", video).Path));
    }

    [Fact]
    public void AnEmptyFileIsRefused()
    {
        string cut = church.File("끊긴 파일.mp4", "");
        Assert.Contains("is empty", Refused(() => Add(@"2027\x.mp4", cut)));
    }

    // The user's rule: never overwritten, also when the name is taken while the copy runs.
    [Fact]
    public void AFileThatTakesTheNameDuringTheCopyIsKept()
    {
        string target = Path.Combine(service, "2027", "x.pptx");
        var tools = new WebTools(root.Root, root.Jobs) { DuringCopy = () => File.WriteAllText(target, "the operator's") };
        Assert.Throws<McpException>(() => Add(@"2027\x.pptx", tools: tools));
        Assert.Equal("the operator's", File.ReadAllText(target));
        Assert.Equal([target], Directory.GetFileSystemEntries(Path.GetDirectoryName(target)!));
        Assert.Empty(root.Tools.Backups());
    }

    // A server that ended in mid-copy left its temp file: named, never deleted. The file of a copy that runs now is none.
    [Fact]
    public void ALeftOverTempFileIsNamed()
    {
        string left = church.File($@"성탄예배\2027\큰 영상.mp4.{Guid.NewGuid():N}.tmp", "half"), running = church.File($@"성탄예배\2027\둘.mp4.{Guid.NewGuid():N}.tmp", "half");
        church.File(@"성탄예배\2027\운영자의 메모.tmp", "the operator's");
        root.Jobs.Started = DateTime.UtcNow.AddSeconds(5); // one that is younger than the server may be in work
        using (new FileStream(running, FileMode.Open, FileAccess.Write, FileShare.None))
        {
            string note = Add(@"2027\x.pptx").Note!;
            Assert.Contains(left, note);
            Assert.DoesNotContain(running, note);
            Assert.DoesNotContain("메모", note);
        }
        Assert.True(File.Exists(left));
        Assert.Null(Add(@"2028\x.pptx").Note); // another folder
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
        if (taken) Assert.True(File.Exists(Add(@"2027\새 자료" + extension, from).Path));
        else Assert.Contains("is not a .pptx", Refused(() => Add(@"2027\새 자료" + extension, from)));
    }

    [Theory]
    [InlineData(@"2027\x.txt")]
    [InlineData(@"2027\x.exe")]
    [InlineData(@"2027\x")]
    public void TheTargetKeepsTheSourcesExtension(string target) => Assert.Contains(".pptx", Refused(() => Add(target)));

    [Fact]
    public void TheOperatorsApprovalAndAJobTheServerKnowsAreNeeded()
    {
        Assert.Contains("operator", Refused(() => Add(@"2027\x.pptx", approved: false)));
        Assert.Contains("no job", Refused(() => Add(@"2027\x.pptx", job: "0badc0de")));
    }

    [Fact]
    public void WithoutAUsableServiceFolderTheOperatorIsAskedToSetIt()
    {
        void Asked() => Assert.Contains("operator", Refused(() => Add(@"2027\x.pptx")));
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
        Refused(() => Tools.ServiceFileAdd(@"..\recipes\04.송구영신", source, @"2027\x.pptx", true));
    }

    // Admin\Mcp and the library folders stay closed, also when a recipe names them.
    [Fact]
    public void TheServersFolderAndTheLibraryFoldersTakeNoFile()
    {
        foreach (string folder in new[] { root.Folder.File(@"Admin\Mcp\backgrounds\x"), church.File(@"새찬송가-wide\x"), church.File(@"복음성가-wide\x"), church.File(@"다른\Admin\Mcp\x") })
        {
            Recipe(new { serviceFolder = Path.GetDirectoryName(folder) });
            Refused(() => Add(@"2027\x.pptx"));
            Assert.Empty(Directory.GetFileSystemEntries(Path.GetDirectoryName(folder)!));
        }
        // Nor a folder that holds one of them, or another one of the app's Admin tree.
        string song = Directory.CreateDirectory(Path.Combine(service, "찬송가", "곡")).FullName;
        root.Folder.File(@"Admin\Mcp\service-prep.json", JsonSerializer.Serialize(new { songFolder = song }));
        foreach (string folder in new[] { service, song, Path.Combine(song, "안"), root.Path, Path.Combine(root.Path, "Admin"), Path.Combine(root.Path, @"Admin\WorshipLists") })
        {
            Directory.CreateDirectory(folder);
            Recipe(new { serviceFolder = folder });
            Assert.Contains("is, holds or lies in", Refused(() => Add(@"2027\x.pptx")));
        }
        // A library folder by its name, below a folder that is right.
        File.Delete(Path.Combine(root.Mcp, "service-prep.json"));
        Recipe(new { serviceFolder = service });
        Assert.Contains("library", Refused(() => Add(@"2027\복음성가-wide\x.pptx")));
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

        // A score only the other server has: refused for its place, not because this server does not know the id.
        string theirs = church.File(@"다른\Admin\Mcp\scores\20261215-093000-9a9b9c\곡.pptx", "another server's");
        foreach (string from in new[] { backup, elsewhere, theirs }) Assert.Contains("server's own folder", Refused(() => Add(@"2027\x.pptx", from)));
        Assert.Contains("server's own folder", Refused(() => Add(@"2027\x.png", beside)));
        Assert.Contains("changed", Refused(() => Add(@"2027\x.pptx", changed)));
        Assert.Equal("drawn from the score 20261215-093000-1a2b3c", Add(@"2027\악보.pptx", score).Source);
        Assert.Equal("https://example.org/a.pptx", Add(@"2027\받은 곡.pptx", download).Source);
        Assert.Equal(Bytes.Sha(deck), Bytes.Sha(Path.Combine(service, "2027", "받은 곡.pptx")));
    }

    // Changed after its check and before the copy opened it.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ADrawnDeckOrADownloadIsCopiedOnlyAsItWasChecked(bool download)
    {
        string deck = TestDecks.Sermon(church), from = root.Folder.File($@"Admin\Mcp\{(download ? @"downloads\20261215-093000-4d5e6f\download.pptx" : @"scores\20261215-093000-4d5e6f\곡.pptx")}");
        File.Copy(deck, from);
        if (download) root.Folder.File(@"Admin\Mcp\downloads\20261215-093000-4d5e6f\source.json", JsonSerializer.Serialize(new { url = "https://example.org/a.pptx", sha256 = Bytes.Sha(deck) }));
        else root.Folder.File(@"Admin\Mcp\scores\20261215-093000-4d5e6f\deck.json", JsonSerializer.Serialize(new { fileName = "곡.pptx" }));
        root.Jobs.Limits = new() { FreeSpace = _ => { File.WriteAllText(from, "another deck"); return long.MaxValue; } };
        Assert.Contains("changed while it was copied", Refused(() => Add(@"2027\x.pptx", from)));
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
        church.File(@"성탄예배\2027\글.txt", "a file");
        Refused(() => Add(@"2027\글.txt\새 폴더\x.pptx"));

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
        bool copied = false;
        Assert.Throws<McpException>(() => Add(@"2027\x.pptx", job: "0badc0de", tools: new(root.Root, root.Jobs) { DuringCopy = () => copied = true }));
        Assert.False(copied);
        Assert.Equal(before, State(church.Path));
    }

    // The user's rule (2026-12-25): this year's folder or next year's, by the PC's clock.
    [Theory]
    [InlineData("2026-12-31", "2026", "2027", "2025", "2028")]
    [InlineData("2027-01-01", "2027", "2028", "2026", "2029")]
    public void OnlyThisYearsAndNextYearsFolderTakeAFile(string today, string year, string next, string old, string far)
    {
        now = DateTime.Parse(today, System.Globalization.CultureInfo.InvariantCulture);
        foreach (string target in new[] { "x.pptx", old + @"\x.pptx", far + @"\x.pptx", @"1999\x.pptx", @"1부\x.pptx", $@"1부\{year}\x.pptx", $@"{year}년\x.pptx", $@"0{year}\x.pptx", year + ".pptx",
                     Path.Combine(service, "x.pptx"), "２０２７\\x.pptx" })
        {
            string message = Refused(() => Add(target));
            Assert.Contains($@"{service}\{year} ", message);
            Assert.Contains($@"{service}\{next} ", message);
        }
        Assert.True(File.Exists(Add(year + @"\x.pptx").Path));
        Assert.True(File.Exists(Add($@"{next}\1부\x.pptx").Path));
    }

    private static string Nfd(string text) => text.Normalize(System.Text.NormalizationForm.FormD);

    // Two files of one look in a folder: the operator could not tell which one was approved.
    [Theory]
    [InlineData("설\u200B교.pptx")] // zero-width space
    [InlineData("설교\u200D.pptx")] // zero-width joiner
    [InlineData("설교\uFEFF.pptx")]
    [InlineData("설교\u202Exslx.pptx")] // right to left
    [InlineData("설교\u2066.pptx")]
    [InlineData("설 교\u00AD.pptx")]
    [InlineData("설\u00A0교.pptx")] // no-break space
    [InlineData("설\u3000교.pptx")]
    [InlineData("설\u0085교.pptx")] // a control character Windows allows
    [InlineData("설\u2028교.pptx")]
    [InlineData("설교\uD800.pptx")] // half a character
    [InlineData("자\u200B료\\설교.pptx")]
    [InlineData("설교\u3164.pptx")] // letters and signs that show nothing: Hangul fillers, the empty braille cell, joiners
    [InlineData("설교\u115F.pptx")]
    [InlineData("설교\u1160.pptx")]
    [InlineData("설교\uFFA0.pptx")]
    [InlineData("설교\u2800.pptx")]
    [InlineData("설교\uFE0F.pptx")]
    [InlineData("설교\u034F.pptx")]
    public void ANameWithCharactersNobodySeesIsRefused(string name) => Assert.Contains("cannot be seen", Refused(() => Add(@"2027\" + name)));

    [Theory]
    [InlineData("■예배 찬송 (1부).pptx")]
    [InlineData("★★★사도신경★★★ [값없이] 닭읽기, 꽃·빛 100%.pptx")]
    [InlineData("1부 자료\\설교-송구영신 Ä é.pptx")]
    public void OrdinaryNamesAreTakenInBothForms(string name)
    {
        Assert.Equal(Path.Combine(service, "2027", name), Add(@"2027\" + name).Path);
        Assert.Equal(Path.Combine(service, "2028", name), Add(@"2028\" + Nfd(name)).Path);
    }

    [Fact]
    public void ANameThatLooksLikeAnExistingOneIsTheExistingOne()
    {
        church.File(@"성탄예배\2027\설교.pptx", "the operator's");
        church.File(@"성탄예배\2027\" + Nfd("찬양 Ä.pptx"), "from a Mac");
        church.File(@"성탄예배\2027\" + Nfd("자료") + @"\a.txt", "in a folder from a Mac");
        foreach (string target in new[] { @"2027\" + Nfd("설교.pptx"), @"2027\찬양 Ä.pptx", @"2027\찬양 ä.PPTX", @"2027\" + Nfd("찬양 Ä.pptx"), @"2027\자료\새 것.pptx" })
            Assert.Contains("already exists", Refused(() => Add(target)));
        // Written composed, however it was given; the folder of the recipe is taken as it is on the disk.
        string home = church.Path + @"\" + Nfd("송구영신");
        Directory.CreateDirectory(home);
        Recipe(new { serviceFolder = home });
        Assert.Equal(home + @"\2027\설교.pptx", Add(@"2027\" + Nfd("설교.pptx")).Path);
        Assert.Equal(home + @"\2027\둘.pptx", Add(home + @"\2027\" + Nfd("둘.pptx")).Path);
        Assert.Equal(home + @"\2027\셋.pptx", Add(home.Normalize() + @"\2027\셋.pptx").Path);
        Assert.Equal([home], Directory.GetDirectories(church.Path, "*").Where(d => d.Normalize() == home.Normalize()));
    }

    // Any app's Admin folder, by its path or through links; a folder that is only named Admin is none.
    [Fact]
    public void NoAppsAdminFolderTakesAFile()
    {
        string app = Path.Combine(church.Path, "Axicultus");
        foreach (string part in new[] { @"Admin\Mcp\recipes", @"Admin\WorshipLists\Json", @"Admin\Database" }) Directory.CreateDirectory(Path.Combine(app, part));
        Directory.CreateDirectory(Path.Combine(root.Path, @"Admin\WorshipLists"));
        string own = Path.Combine(church.Path, "링크"), other = Path.Combine(church.Path, "링크2"), chain = Path.Combine(church.Path, "링크3");
        Junction(own, Path.Combine(root.Path, "Admin"));
        Junction(other, app);
        Junction(chain, Path.Combine(other, "Admin"));
        try
        {
            foreach (string folder in new[] { Path.Combine(app, "Admin"), Path.Combine(app, @"Admin\WorshipLists"), Path.Combine(app, @"Admin\Mcp\recipes"), Path.Combine(own, "Mcp"),
                         Path.Combine(own, "WorshipLists"), Path.Combine(other, @"Admin\WorshipLists"), Path.Combine(other, @"Admin\Mcp"), Path.Combine(chain, "Database") })
            {
                Recipe(new { serviceFolder = folder });
                Assert.Contains("The serviceFolder in", Refused(() => Add(@"2027\x.pptx")));
            }
            // Known by its lists or its database too: an app this server never ran for has no Admin\Mcp.
            foreach (string part in new[] { "WorshipLists", "Database" })
            {
                string admin = Path.Combine(church.Path, "앱 " + part, "Admin");
                Directory.CreateDirectory(Path.Combine(admin, part));
                Recipe(new { serviceFolder = admin });
                Assert.Contains("The serviceFolder in", Refused(() => Add(@"2027\x.pptx")));
            }
            // A link to a folder that holds the song library.
            string songs = Directory.CreateDirectory(Path.Combine(church.Path, @"자료실\찬양\곡")).FullName, shelf = Path.Combine(church.Path, "링크5");
            string settings = root.Folder.File(@"Admin\Mcp\service-prep.json", JsonSerializer.Serialize(new { songFolder = songs }));
            Junction(shelf, Path.Combine(church.Path, "자료실"));
            try
            {
                Recipe(new { serviceFolder = Path.Combine(shelf, "찬양") });
                Assert.Contains("The serviceFolder in", Refused(() => Add(@"2027\x.pptx")));
            }
            finally { Directory.Delete(shelf); }
            File.Delete(settings);
            Directory.CreateDirectory(Path.Combine(service, @"2027\Admin\Mcp"));
            Recipe(new { serviceFolder = service });
            Assert.Contains("Admin folder", Refused(() => Add(@"2027\Admin\Mcp\x.pptx")));

            // The operator's own link to the folder's drive, and a user named Admin.
            string home = Directory.CreateDirectory(Path.Combine(church.Path, @"Users\Admin\예배")).FullName, link = Path.Combine(church.Path, "링크4");
            Recipe(new { serviceFolder = home });
            Assert.True(File.Exists(Add(@"2027\x.pptx").Path));
            Junction(link, Path.GetDirectoryName(home)!);
            try
            {
                Recipe(new { serviceFolder = Path.Combine(link, "예배") });
                Add(@"2028\x.pptx");
                Assert.True(File.Exists(Path.Combine(home, "2028", "x.pptx")));
            }
            finally { Directory.Delete(link); }
        }
        finally { foreach (string link in new[] { chain, other, own }) Directory.Delete(link); }
    }

    // One rule for a source and for a list's row: a link is the operator's own way to keep files, unless it leads into a server's folder.
    [Fact]
    public void ASourceThroughALinkIsTakenUnlessItLeadsIntoAServersFolder()
    {
        root.Folder.File(@"Admin\Mcp\backup\20261215-093000-1a2b3c4d\1-설교.pptx", "a backup");
        string old = Path.Combine(church.Path, "바로가기"), mcp = Path.Combine(church.Path, "서버"), chain = Path.Combine(church.Path, "서버2");
        Junction(old, Path.GetDirectoryName(source)!);
        Junction(mcp, Path.Combine(root.Path, "Admin"));
        Junction(chain, Path.Combine(mcp, "Mcp")); // the target of this link is itself reached through a link
        try
        {
            Assert.Equal(Bytes.Sha(source), Add(@"2027\x.pptx", Path.Combine(old, Path.GetFileName(source))).Sha256);
            foreach (string from in new[] { Path.Combine(mcp, "Mcp"), chain })
                Assert.Contains("link", Assert.Throws<McpException>(() => Add(@"2027\y.pptx", Path.Combine(from, @"backup\20261215-093000-1a2b3c4d\1-설교.pptx"))).Message);
            Assert.False(File.Exists(Path.Combine(service, "2027", "y.pptx")));
        }
        finally { foreach (string link in new[] { chain, mcp, old }) Directory.Delete(link); }
    }

    [Fact]
    public void ABrokenRecipeIsNamed()
    {
        string recipe = root.Folder.File($@"Admin\Mcp\recipes\{List}.json", "{ not json");
        string message = Refused(() => Add(@"2027\x.pptx"));
        Assert.Contains(recipe, message);
        Assert.Contains("not valid JSON", message);
    }

    [Fact]
    public void ALargeFileWaitsUntilTheShowHasEnded()
    {
        string big = Large("큰 영상.mp4");
        using (root.OnAir())
        {
            string message = Refused(() => Add(@"2027\큰 영상.mp4", big));
            Assert.Contains("on air", message);
            Assert.Contains("after the service", message);
            using (var stream = File.OpenWrite(big)) stream.SetLength(DataRoot.InflateLimit);
            Add(@"2027\영상.mp4", big);
        }
    }

    // The disk gives back other bytes than were written.
    [Fact]
    public void ACopyThatReadsBackDifferentlyIsRefused()
    {
        bool changed = false;
        var tools = new WebTools(root.Root, root.Jobs) { DuringCopy = () =>
        {
            try { File.WriteAllText(Directory.GetFiles(Path.Combine(service, "2027"), "*.tmp").Single(), "xxxx year's deck"); }
            catch (IOException) { return; } // still being written
            changed = true;
        } };
        Assert.Contains("differs from the source", Refused(() => Add(@"2027\x.pptx", tools: tools)));
        Assert.True(changed);
    }

    [Fact]
    public async Task ANameAnotherServerIsWritingIsRefused()
    {
        using var elsewhere = new WriteRoot();
        elsewhere.Folder.File($@"Admin\Mcp\recipes\{List}.json", JsonSerializer.Serialize(new { serviceFolder = service }));
        var jobs = new JobStore(elsewhere.Root, () => false, TimeSpan.FromMilliseconds(200)) { Now = () => now };
        string file = Path.Combine(service, "2027", "x.pptx");
        await root.WhileHeld(file, () =>
            Assert.Contains($"is changing '{file}' now", Assert.Throws<McpException>(() => new WebTools(elsewhere.Root, jobs).ServiceFileAdd(List, source, @"2027\x.pptx", true)).Message));
        Assert.False(File.Exists(file));
    }

    // It does not become editable, a new file may go in while a show is on air, and a restore leaves it (as library_add's).
    [Fact]
    public void TheFileIsNotEditableByItselfAndARestoreLeavesIt()
    {
        string text = church.File("안내.txt", "1. 곡");
        ServiceFileAddResult added;
        using (root.OnAir()) added = Add(@"2027\안내.txt", text);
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
