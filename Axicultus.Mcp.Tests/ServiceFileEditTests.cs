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
    private DateTime now = new(2027, 12, 24, 9, 0, 0);

    public ServiceFileEditTests()
    {
        service = Directory.CreateDirectory(Path.Combine(church.Path, "성탄예배")).FullName;
        source = church.File(@"지난해\안내.txt", "지난해");
        Recipe(List, service);
        root.Jobs.Now = () => now;
    }

    public void Dispose()
    {
        church.Dispose();
        root.Dispose();
    }

    private void Recipe(string list, string? folder, params string[] editable) =>
        root.Folder.File($@"Admin\Mcp\recipes\{list}.json", JsonSerializer.Serialize(new { editableFiles = editable, serviceFolder = folder }));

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
        var added = Add(@"2027\설교.pptx", from: TestDecks.Sermon(church));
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
        string otherJob = Add(@"2027\안내.txt", list: Other).Job;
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

    // The operator's own file at the place of the added one: a restore must not put the copy over it and so open it again.
    [Theory]
    [InlineData("replaced")]
    [InlineData("gone")]
    [InlineData("30 days")]
    public void ARestoreSkipsAndNamesAnAddedFileTheJobMayNotChange(string what)
    {
        var added = Add();
        var second = Add(@"2027\둘.txt", added.Job);
        root.Tools.TextWrite(added.Path, "서버", added.Job);
        root.Tools.TextWrite(second.Path, "서버", added.Job);
        if (what == "30 days") now = now.AddDays(30);
        else File.Delete(added.Path);
        if (what == "replaced") File.WriteAllText(added.Path, "운영자의 마지막 글");
        string? before = File.Exists(added.Path) ? File.ReadAllText(added.Path) : null;
        if (what == "30 days") Recipe(List, service, second.Path);

        var restored = root.Tools.BackupRestore(added.Job);
        Assert.Equal([second.Path], restored.Restored);
        Assert.Equal("지난해", File.ReadAllText(second.Path));
        string skipped = Assert.Single(restored.Skipped!);
        Assert.Contains(added.Path, skipped);
        Assert.Equal(what == "gone" ? [second.Path] : new[] { added.Path, second.Path }, restored.StillThere);
        Assert.Contains(what switch { "replaced" => "outside this server", "gone" => "is not there", _ => "30 days are over" }, skipped);
        Assert.Equal(before, File.Exists(added.Path) ? File.ReadAllText(added.Path) : null);
        Assert.DoesNotContain(root.Tools.Backups().Single(b => b.Id == restored.BackupOfCurrent).Files, f => f.Path == added.Path);
        if (before is not null) Refused(added.Path, added.Job);
        // Only that file in the job: nothing is restored and no job is made.
        if (what == "replaced")
        {
            File.WriteAllText(second.Path, "이것도 운영자의 글");
            Recipe(List, service);
            int jobs = root.Tools.Backups().Count;
            var none = root.Tools.BackupRestore(added.Job);
            Assert.Equal((0, (string?)null, 2, jobs), (none.Restored.Count, none.BackupOfCurrent, none.Skipped!.Count, root.Tools.Backups().Count));
        }
    }

    // The job a restore makes holds the added file too: undoing the restore is no way around the rule.
    [Fact]
    public void TheUndoOfARestoreFollowsTheSameRule()
    {
        var added = Add();
        root.Tools.TextWrite(added.Path, "서버", added.Job);
        string undo = root.Tools.BackupRestore(added.Job).BackupOfCurrent!;
        string redo = root.Tools.BackupRestore(undo).BackupOfCurrent!; // unchanged since: put back, both ways
        Assert.Equal("서버", File.ReadAllText(added.Path));
        File.WriteAllText(added.Path, "운영자의 마지막 글");
        foreach (string job in new[] { undo, redo, added.Job })
        {
            var restored = root.Tools.BackupRestore(job);
            Assert.Empty(restored.Restored);
            Assert.Contains("outside this server", Assert.Single(restored.Skipped!));
        }
        Assert.Equal("운영자의 마지막 글", File.ReadAllText(added.Path));
    }

    // Another job edited the added file while the operator's entry was there: its restore asks the job that added the file.
    [Fact]
    public void TheRestoreOfAnotherJobThatEditedTheFileFollowsTheSameRule()
    {
        var added = Add();
        Recipe(List, service, added.Path);
        string other = root.Tools.TextWrite(added.Path, "다른 준비").Job!;
        Assert.Equal([added.Path], root.Tools.BackupRestore(other).Restored); // the entry is there
        Recipe(List, service);
        File.WriteAllText(added.Path, "운영자의 마지막 글");
        var restored = root.Tools.BackupRestore(other);
        Assert.Empty(restored.Restored);
        Assert.Contains($"Job {added.Job} put it there, but it was changed or replaced outside this server", Assert.Single(restored.Skipped!));
        Assert.Equal("운영자의 마지막 글", File.ReadAllText(added.Path));
        Refused(added.Path, added.Job);
    }

    // The entry opens the added file for the restore, but not another folder's file at the end of a junction.
    [Fact]
    public void AnAddedAndListedFileIsNotRestoredThroughALaterJunction()
    {
        var added = Add();
        Recipe(List, service, added.Path);
        string job = root.Tools.TextWrite(added.Path, "다른 준비").Job!, year = Path.Combine(service, "2027");
        string other = church.File(@"다른 예배\안내.txt", "다른 예배의 글");
        Directory.Move(year, Path.Combine(church.Path, "옮김"));
        Junction(year, Path.GetDirectoryName(other)!);
        try
        {
            Assert.Contains("link", Assert.Single(root.Tools.BackupRestore(job).Skipped!));
            Assert.Equal("다른 예배의 글", File.ReadAllText(other));
        }
        finally { Directory.Delete(year); }
    }

    // The year folder became a junction to another folder with a file of that name (for a file the recipe lists too); a link the
    // operator had from the start stays a way to the same file.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ARestoreNeverWritesIntoAnotherFolderThroughAJunction(bool listed)
    {
        string year = Path.Combine(service, "2027"), moved = Path.Combine(church.Path, "옮김");
        string path, job;
        if (listed)
        {
            path = church.File(@"성탄예배\2027\안내.txt", "지난해");
            Recipe(List, service, path);
            job = root.Tools.TextWrite(path, "서버").Job!;
        }
        else
        {
            var added = Add();
            (path, job) = (added.Path, added.Job);
            root.Tools.TextWrite(path, "서버", job);
        }
        string other = church.File(@"다른 예배\안내.txt", "서버"); // the very bytes the server wrote
        Directory.Move(year, moved);
        Junction(year, Path.GetDirectoryName(other)!);
        try
        {
            var restored = root.Tools.BackupRestore(job);
            Assert.Empty(restored.Restored);
            Assert.Contains("link", Assert.Single(restored.Skipped!));
            Assert.Equal("서버", File.ReadAllText(other));
        }
        finally { Directory.Delete(year); }
        Directory.Move(moved, year);
        Assert.Equal([path], root.Tools.BackupRestore(job).Restored);
    }

    [Fact]
    public void AListedFileBehindTheOperatorsOwnLinkIsRestored()
    {
        string file = church.File(@"다른 드라이브\안내.txt", "지난해"), link = Path.Combine(church.Path, "바로가기");
        Junction(link, Path.GetDirectoryName(file)!);
        try
        {
            string path = Path.Combine(link, "안내.txt");
            Recipe(List, service, path);
            string job = root.Tools.TextWrite(path, "서버").Job!;
            Assert.Equal([path], root.Tools.BackupRestore(job).Restored);
            Assert.Equal("지난해", File.ReadAllText(file));
        }
        finally { Directory.Delete(link); }
    }

    internal static void Junction(string link, string to)
    {
        var made = Process.RunAndCaptureText(new ProcessStartInfo("cmd.exe", ["/c", "mklink", "/J", link, to]) { RedirectStandardOutput = true, RedirectStandardError = true });
        Assert.True(made.ExitStatus.ExitCode == 0, made.StandardError);
    }

    // The user's decision (2026-12-25): the permission ends 30 days after the file was added, not after its last edit.
    [Fact]
    public void ThePermissionEndsAfter30Days()
    {
        var added = Add();
        now = now.AddDays(30).AddSeconds(-1);
        root.Tools.TextWrite(added.Path, "마지막 날", added.Job);
        now = now.AddSeconds(1);
        foreach (string? job in new[] { added.Job, null })
        {
            string message = Refused(added.Path, job);
            Assert.Contains($"added on 2027-12-24 in job {added.Job}", message);
            Assert.Contains("30 days are over", message);
            Assert.DoesNotContain("call again with that job id", message);
        }
        Recipe(List, service, added.Path);
        Assert.True(root.Tools.TextWrite(added.Path, "적은 뒤", added.Job).Changed);
    }

    // The clock was set back: the 30 days would never end. A day of difference is no matter (a summer time, a small correction).
    [Fact]
    public void AClockBeforeTheDayOfTheAddGivesNoPermission()
    {
        var added = Add();
        root.Tools.TextWrite(added.Path, "올해", added.Job);
        now = now.AddDays(-1);
        root.Tools.TextWrite(added.Path, "하루 전", added.Job);
        now = now.AddSeconds(-1);
        foreach (string? job in new[] { added.Job, null }) Assert.Contains("clock of this PC", Refused(added.Path, job));
        Assert.Contains("clock of this PC", Assert.Single(root.Tools.BackupRestore(added.Job).Skipped!));
    }

    // The year is the one of the day it was added: a file of 31 December is still edited in January.
    [Fact]
    public void ThePermissionHoldsOnlyInAYearFolder()
    {
        now = new(2027, 12, 31, 23, 0, 0);
        var added = Add();
        now = new(2028, 1, 5, 9, 0, 0);
        Assert.True(root.Tools.TextWrite(added.Path, "올해", added.Job).Changed);
        Recipe(List, Path.Combine(service, "2027")); // now it lies directly in the base folder
        Assert.Contains("year", Refused(added.Path, added.Job));
    }

    // Edited while the operator's entry was there, after the operator had changed it: without the entry it is the operator's again.
    [Fact]
    public void AnEditUnderAnEntryDoesNotMakeAChangedFileTheJobsOwn()
    {
        var added = Add();
        File.WriteAllText(added.Path, "운영자가 고침");
        Recipe(List, service, added.Path);
        root.Tools.TextWrite(added.Path, "운영자가 고침, 더함", added.Job);
        Recipe(List, service);
        Assert.Contains("outside", Refused(added.Path, added.Job));

        // A file the job only edited under an entry was never the job's own.
        string there = church.File(@"성탄예배\2027\전부터.txt", "전부터");
        Recipe(List, service, there);
        root.Tools.TextWrite(there, "고침", added.Job);
        Recipe(List, service);
        Refused(there, added.Job);
    }

    private sealed class Meanwhile(Action act) : IShrinkRefit
    {
        public IReadOnlyList<ShrinkFit> Refit(string deckCopy, IReadOnlyList<ShrinkTarget> shapes)
        {
            act();
            return new FakeRefit(80000, 10000).Refit(deckCopy, shapes);
        }
    }

    // Another program saves the deck while PowerPoint computes the shrink, or in the last moment before the replacement.
    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public void AChangeByAnotherProgramDuringTheEditIsKept(bool listed, bool last)
    {
        string path, deck = TestDecks.Sermon(church);
        string? job = null;
        if (listed)
        {
            path = church.File(@"성탄예배\2027\설교.pptx");
            File.Copy(deck, path, true);
            Recipe(List, service, path);
        }
        else
        {
            var added = Add(@"2027\설교.pptx", from: deck);
            (path, job) = (added.Path, added.Job);
        }
        int jobs = root.Tools.Backups().Count;
        void Save() => File.WriteAllText(path, "운영자의 마지막 PPT");
        bool written = false; // the new deck lies complete beside the old one: writing it is no part of the window
        if (last) root.Jobs.BeforeReplace = _ => { written = Directory.GetFiles(Path.GetDirectoryName(path)!, "*.tmp").Length == 1; Save(); };
        else root.Refit = new Meanwhile(Save);
        var box = PptxReader.Read(path).Slides.SelectMany(s => s.Shapes.Select(shape => (s.Number, Shape: shape))).First(s => s.Shape.Name == "TextBox 2");
        PptxOperation[] edit = last ? [new("move_slide", Slide: 1, To: 2)]
            : [new("set_text", Slide: box.Number, ShapeId: box.Shape.Id, Paragraphs: JsonSerializer.Deserialize<JsonElement[]>("[\"x\"]"))];
        string message = Assert.Throws<McpException>(() => root.Tools.PptxEdit(path, edit, job)).Message;
        Assert.Contains("changed by another program during the edit", message);
        Assert.Equal("운영자의 마지막 PPT", File.ReadAllText(path));
        Assert.Equal(last, written);
        Assert.Equal([path], Directory.GetFiles(Path.GetDirectoryName(path)!)); // no temp file
        if (!last) Assert.Equal(jobs, root.Tools.Backups().Count); // not even a backup
    }

    [Fact]
    public void AChangeByAnotherProgramDuringARestoreIsKept()
    {
        var added = Add();
        root.Tools.TextWrite(added.Path, "서버", added.Job);
        bool written = false;
        root.Jobs.BeforeReplace = path =>
        {
            written = Directory.GetFiles(Path.GetDirectoryName(path)!, "*.tmp").Length == 1;
            File.WriteAllText(path, "운영자의 마지막 글");
        };
        Assert.Contains("changed by another program", Assert.Throws<McpException>(() => root.Tools.BackupRestore(added.Job)).Message);
        Assert.True(written);
        Assert.Equal("운영자의 마지막 글", File.ReadAllText(added.Path));
        Assert.Equal([added.Path], Directory.GetFiles(Path.GetDirectoryName(added.Path)!));
    }

    // The picture operations (WP3) write by the same rules as every other edit: a deck the job added is changed again and
    // again in that job only, and the restore gives the copied bytes back.
    [Fact]
    public void PicturesGoIntoAnAddedDeckInItsJobOnly()
    {
        var added = Add(@"2027\설교.pptx", from: TestDecks.Sermon(church));
        string photo = TestPictures.Write(church.File(@"사진\풍경.jpg"), 400, 200);
        PptxOperation[] insert = [new("insert_picture", 1, Picture: photo)];
        foreach (string? other in new[] { null, Add(@"2027\다른.txt").Job })
            Assert.Contains("editableFiles", Assert.Throws<McpException>(() => root.Tools.PptxEdit(added.Path, insert, other)).Message);
        Assert.Equal(added.Sha256, Bytes.Sha(added.Path));

        root.Tools.PptxEdit(added.Path, insert, added.Job);
        uint id = PptxReader.Read(added.Path).Slides[0].Pictures!.Single().ShapeId;
        root.Tools.PptxEdit(added.Path, [new("replace_picture", 1, id, Picture: photo), new("picture_slide", After: 1, Picture: photo)], added.Job);
        root.Tools.PptxEdit(added.Path, [new("move_picture", 1, id, Box: new(0, 0, 400_000, 400_000)), new("remove_picture", 2, 2)], added.Job);
        Assert.Equal(4, PptxReader.Read(added.Path).Slides.Count);

        root.Tools.BackupRestore(added.Job);
        Assert.Equal(added.Sha256, Bytes.Sha(added.Path));
    }

    [Fact]
    public void ADeckAnotherProgramChangedDuringAPictureEditIsKept()
    {
        var added = Add(@"2027\설교.pptx", from: TestDecks.Sermon(church));
        string photo = TestPictures.Write(church.File(@"사진\풍경.jpg"), 400, 200);
        root.Jobs.BeforeReplace = path => File.WriteAllText(path, "운영자의 마지막 PPT");
        string message = Assert.Throws<McpException>(() => root.Tools.PptxEdit(added.Path, [new("picture_slide", After: 1, Picture: photo)], added.Job)).Message;
        Assert.Contains("changed by another program during the edit", message);
        Assert.Equal("운영자의 마지막 PPT", File.ReadAllText(added.Path));
        Assert.Equal([added.Path], Directory.GetFiles(Path.GetDirectoryName(added.Path)!));
    }

    // Recorded first: a server that ends right after the replacement leaves a file its job still knows.
    [Fact]
    public void TheNewBytesAreRecordedBeforeTheyReplaceTheFile()
    {
        var added = Add();
        bool seen = false;
        root.Jobs.BeforeReplace = path =>
        {
            using var manifest = JsonDocument.Parse(File.ReadAllBytes(Directory.GetFiles(Path.Combine(root.Mcp, "backup"), "manifest.json", SearchOption.AllDirectories).Single()));
            string sha = JobStore.Sha("올해"u8.ToArray());
            Assert.Equal([sha], manifest.RootElement.GetProperty("added")[0].GetProperty("edits").EnumerateArray().Select(e => e.GetString()!));
            Assert.Equal("지난해", File.ReadAllText(path));
            seen = true;
        };
        root.Tools.TextWrite(added.Path, "올해", added.Job);
        Assert.True(seen);
    }

    [Fact]
    public async Task AnAddedFileAnotherServerIsChangingIsRefused()
    {
        var added = Add();
        var second = new WriteTools(root.Root, new JobStore(root.Root, () => false, TimeSpan.FromMilliseconds(200)) { Now = () => now }, new ShrinkRefitUnavailable());
        using var elsewhere = new WriteRoot(); // its own write lock; only the file is the same
        await elsewhere.WhileHeld(added.Path, () =>
        {
            Assert.Contains($"is changing '{added.Path}' now", Assert.Throws<McpException>(() => second.TextWrite(added.Path, "x", added.Job)).Message);
            Assert.Equal("지난해", File.ReadAllText(added.Path));
        });
        Assert.True(second.TextWrite(added.Path, "올해", added.Job).Changed);
    }

    [Fact]
    public void ABrokenRecipeIsNamedInTheRefusal()
    {
        var added = Add();
        string recipe = root.Folder.File($@"Admin\Mcp\recipes\{List}.json", "{ not json");
        Assert.Contains(recipe, Refused(added.Path, added.Job));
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
