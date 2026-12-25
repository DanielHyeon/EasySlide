using System.Diagnostics;
using System.Text.Json;
using ModelContextProtocol;
using Xunit;

namespace Axicultus.Mcp.Tests;

/// <summary>The user's decision of 2026-12-25 (a122 task 2.2): a file service_file_add has just put into the service folder
/// may be edited in the same job without an editableFiles entry; nothing else may.</summary>
public sealed class ServiceFileEditTests : IDisposable
{
    private const string List = "04.성탄예배", Other = "04.송구영신";
    private readonly WriteRoot root = new();
    private readonly TempFolder church = new();
    private readonly string service, source;

    public ServiceFileEditTests()
    {
        service = Directory.CreateDirectory(Path.Combine(church.Path, "성탄예배")).FullName;
        source = church.File(@"지난해\안내.txt", "지난해");
        Recipe(List, service);
    }

    public void Dispose()
    {
        church.Dispose();
        root.Dispose();
    }

    private void Recipe(string list, string? folder) =>
        root.Folder.File($@"Admin\Mcp\recipes\{list}.json", JsonSerializer.Serialize(new { editableFiles = Array.Empty<string>(), serviceFolder = folder }));

    private ServiceFileAddResult Add(string target = @"2027\안내.txt", string? job = null, string list = List, string? from = null) =>
        new WebTools(root.Root, root.Jobs).ServiceFileAdd(list, from ?? source, target, true, job);

    private string Refused(string path, string? job)
    {
        string? before = File.Exists(path) ? Bytes.Sha(path) : null;
        string message = Assert.Throws<McpException>(() => root.Tools.TextWrite(path, "바꾼 글", job)).Message;
        Assert.Equal(before, File.Exists(path) ? Bytes.Sha(path) : null);
        Assert.Contains("editableFiles", message);
        return message;
    }

    [Fact]
    public void TheAddedFileIsEditedAgainAndAgainInItsJob()
    {
        var added = Add();
        Assert.True(root.Tools.TextWrite(added.Path, "올해", added.Job).Changed);
        Assert.True(root.Tools.TextWrite(added.Path, "올해 고침", added.Job).Changed);
        Assert.Equal("올해 고침", File.ReadAllText(added.Path));
        Assert.Equal("지난해", File.ReadAllText(source));

        // Put back by the server: again the bytes that were copied, so the job goes on.
        root.Tools.BackupRestore(added.Job);
        Assert.Equal("지난해", File.ReadAllText(added.Path));
        Assert.True(root.Tools.TextWrite(added.Path, "올해", added.Job).Changed);
    }

    [Fact]
    public void AnAddedDeckIsEditedByPptxEditInItsJobOnly()
    {
        var added = Add("설교.pptx", from: TestDecks.Sermon(church));
        PptxOperation[] move = [new("move_slide", Slide: 1, To: 2)];
        Assert.Contains("editableFiles", Assert.Throws<McpException>(() => root.Tools.PptxEdit(added.Path, move)).Message);
        root.Tools.PptxEdit(added.Path, move, added.Job);
        root.Tools.PptxEdit(added.Path, move, added.Job);
        Assert.NotEqual(added.Sha256, Bytes.Sha(added.Path));
    }

    [Fact]
    public void AnotherJobOrNoneMayNotEditIt()
    {
        var added = Add();
        Refused(added.Path, null);
        Refused(added.Path, Add(@"2027\다른.txt").Job);
        Refused(added.Path, "0badc0de");
        Refused(added.Path, "..");
    }

    [Fact]
    public void AFileThatWasThereAndTheSourceStayClosed()
    {
        string there = church.File(@"성탄예배\2027\전부터.txt", "전부터");
        string job = Add().Job;
        Assert.Throws<McpException>(() => Add(@"2027\전부터.txt", job));
        Refused(there, job);
        Refused(source, job);
        Refused(church.File(@"성탄예배\안내.txt", "the base folder's"), job);
        Refused(church.File(@"성탄예배\2026\안내.txt", "an older year's"), job);
        // A file the operator put there: its copy under a new name is the job's own, the file itself is not.
        string copy = Add(@"2027\전부터 (편집).txt", job, from: there).Path;
        Assert.True(root.Tools.TextWrite(copy, "올해", job).Changed);
        Refused(there, job);
    }

    [Fact]
    public void AFileChangedOrReplacedOutsideTheServerIsClosed()
    {
        var added = Add();
        File.WriteAllText(added.Path, "운영자가 고침");
        Assert.Contains("outside", Refused(added.Path, added.Job));
        File.Delete(added.Path);
        File.WriteAllText(added.Path, "다른 파일");
        Assert.Contains("outside", Refused(added.Path, added.Job));

        // Also after an edit of the server.
        var second = Add(@"2027\둘.txt");
        root.Tools.TextWrite(second.Path, "올해", second.Job);
        File.AppendAllText(second.Path, "운영자가 더함");
        Assert.Contains("outside", Refused(second.Path, second.Job));

        // The operator's entry decides as for every file.
        root.Folder.File($@"Admin\Mcp\recipes\{List}.json", JsonSerializer.Serialize(new { editableFiles = new[] { second.Path }, serviceFolder = service }));
        Assert.True(root.Tools.TextWrite(second.Path, "바꾼 글", second.Job).Changed);
    }

    [Fact]
    public void AnotherSpellingOfThePathIsTheSameFile()
    {
        var added = Add("2027/Notice.txt");
        root.Tools.TextWrite(Path.Combine(service, "2027", "NOTICE.TXT"), "하나", added.Job);
        root.Tools.TextWrite(Path.Combine(service, "x", "..", "2027", "Notice.txt"), "둘", added.Job);
        root.Tools.TextWrite(added.Path, "셋", added.Job);
        Assert.Equal("셋", File.ReadAllText(added.Path));
    }

    // The folder the file went into is swapped for a junction to the same bytes elsewhere.
    [Fact]
    public void AJunctionThatLeadsOutIsRefused()
    {
        var added = Add();
        string year = Path.Combine(service, "2027"), outside = Path.Combine(church.Path, "밖");
        Directory.Move(year, outside);
        var made = Process.RunAndCaptureText(new ProcessStartInfo("cmd.exe", ["/c", "mklink", "/J", year, outside]) { RedirectStandardOutput = true, RedirectStandardError = true });
        Assert.True(made.ExitStatus.ExitCode == 0, made.StandardError);
        try
        {
            Assert.Equal(added.Sha256, Bytes.Sha(added.Path));
            Refused(added.Path, added.Job);
        }
        finally { Directory.Delete(year); }
    }

    // A job id is one per working folder, not per list (one preparation may add for two lists): what counts is the list the
    // job record names for the file, and that list's folder now.
    [Fact]
    public void TheRecordNamesTheListWhoseFolderCounts()
    {
        string eve = Directory.CreateDirectory(Path.Combine(church.Path, "송구영신")).FullName;
        Recipe(Other, eve);
        var christmas = Add();
        string otherJob = Add("안내.txt", list: Other).Job;
        Refused(christmas.Path, otherJob); // the other list's job has no record of this file

        // The list's folder is another one now: the other list's folder that holds the file does not help.
        Recipe(List, eve);
        Recipe(Other, service);
        Refused(christmas.Path, christmas.Job);
        Recipe(List, null);
        Refused(christmas.Path, christmas.Job);

        // The same id in another working folder is another job: that server does not know it.
        using var second = new WriteRoot();
        Assert.Contains("editableFiles", Assert.Throws<McpException>(() => second.Tools.TextWrite(christmas.Path, "x", christmas.Job)).Message);
    }

    // The refusal says how to go on: the job that added the file, or the operator's entry, or a copy of its own.
    [Fact]
    public void TheRefusalSaysWhichJobAddedTheFileAndWhatToDoNext()
    {
        var added = Add();
        string other = Add(@"2027\다른.txt").Job;
        foreach (string? job in new[] { null, other })
        {
            string message = Refused(added.Path, job);
            Assert.Contains($"service_file_add put it there in job {added.Job}", message);
            Assert.Contains("with that job id", message);
            Assert.DoesNotContain(other, message);
        }
        string plain = Refused(source, added.Job);
        Assert.DoesNotContain(added.Job, plain);
        Assert.Contains("the operator approves the file in the list's recipe (editableFiles)", plain);
        Assert.Contains("service_file_add", plain);

        // A job that cannot be read does not hide the refusal.
        File.WriteAllText(Directory.GetFiles(root.Mcp + @"\backup", "manifest.json", SearchOption.AllDirectories).Single(f => f.Contains(other)), "{");
        Assert.Contains(added.Job, Refused(added.Path, null));
    }

    // A deck library_add put into the song folder never becomes editable, whatever the job.
    [Fact]
    public void ALibraryFileStaysClosedInItsJob()
    {
        string songs = Directory.CreateDirectory(Path.Combine(church.Path, "복음성가-wide")).FullName;
        root.Folder.File(@"Admin\Mcp\service-prep.json", JsonSerializer.Serialize(new { songFolder = songs }));
        root.Folder.File(@"Admin\Mcp\scores\20261215-093000-1a2b3c\deck.json", JsonSerializer.Serialize(new { fileName = "a.pptx" }));
        File.Copy(TestDecks.Sermon(church), root.Folder.File(@"Admin\Mcp\scores\20261215-093000-1a2b3c\a.pptx"));
        var added = new WebTools(root.Root, root.Jobs).LibraryAdd("20261215-093000-1a2b3c", "곡.pptx", true);
        Assert.Contains("library", Assert.Throws<McpException>(() => root.Tools.PptxEdit(added.Path, [new("delete_slide", Slide: 1)], added.Job)).Message);
    }
}
