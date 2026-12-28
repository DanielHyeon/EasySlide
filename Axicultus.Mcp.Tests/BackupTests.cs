using System.Text;
using System.Text.Json;
using Axicultus.Module;
using ModelContextProtocol;
using Xunit;

namespace Axicultus.Mcp.Tests;

public class BackupTests
{
    // The list, three heading files and the sermon deck of one isolated working folder, all in the recipe.
    private static (WriteRoot Root, string List, string[] Texts, string Deck, string Hymn) Service()
    {
        var root = new WriteRoot(new FakeRefit(null, null));
        var texts = new[] { "■영광송.txt", "■예배찬송.txt", "■성경봉독.txt" }.Select(name =>
        {
            string path = root.Folder.File(@"주일예배\" + name);
            File.WriteAllBytes(path, [0xEF, 0xBB, 0xBF, .. Encoding.UTF8.GetBytes("『" + name + "』\r\n옛 줄")]);
            return path;
        }).ToArray();
        string deck = TestDecks.Sermon(root.Folder);
        string hymn = root.Folder.File(@"lib\새찬송가-wide\309장_목마른 내 영혼.pptx", "x");
        string list = root.List(new("T1", texts[0], "", ""), new("P1", deck, "", ""));
        root.Recipe([.. texts, deck]);
        return (root, list, texts, deck, hymn);
    }

    // One job changes the list, three text files (one twice) and the deck; restoring it brings all five back byte for byte,
    // and the restore itself can be undone through the job it made.
    [Fact]
    public void RestoreBringsBackEveryFileOfTheJob()
    {
        var (root, list, texts, deck, hymn) = Service();
        using (root)
        {
            string[] files = [list, .. texts, deck];
            var before = files.ToDictionary(f => f, Bytes.Sha);
            string job = root.Tools.ServiceListSave("01.주일예배", root.Reader.ServiceListGet("01.주일예배").Stamp, [new(Keep: 0), new(Kind: "powerpoint", Path: hymn)]).Job!;
            Assert.Equal(job, root.Tools.TextWrite(texts[0], "『영광송』\n621장", job).Job);
            root.Tools.TextWrite(texts[0], "『영광송』\n622장", job);
            root.Tools.TextWrite(texts[1], "『찬송』\n309장", job);
            root.Tools.TextWrite(texts[2], "[오늘의 말씀]\n시편 2:1-12", job);
            Assert.Equal(job, root.Tools.PptxEdit(deck, [new("delete_slide", 3)], job).Job);
            var edited = files.ToDictionary(f => f, Bytes.Sha);
            Assert.All(files, f => Assert.NotEqual(before[f], edited[f]));

            var listed = Assert.Single(root.Tools.Backups());
            Assert.Equal(job, listed.Id);
            Assert.Equal(5, listed.Files.Count); // the file changed twice is backed up once, as it was before the job
            Assert.All(listed.Files, f => Assert.Equal((before[f.Path], false), (f.Sha256, f.CurrentMatchesBackup)));

            var restored = root.Tools.BackupRestore(job);
            Assert.Equal(5, restored.Restored.Count);
            Assert.All(files, f => Assert.Equal(before[f], Bytes.Sha(f)));

            root.Tools.BackupRestore(restored.BackupOfCurrent!);
            Assert.All(files, f => Assert.Equal(edited[f], Bytes.Sha(f)));
        }
    }

    // A file somebody changed after the job is put back too: the answer names it and where those bytes are kept.
    [Fact]
    public void RestoreSaysWhichFilesWereChangedAfterTheJob()
    {
        var (root, list, texts, _, hymn) = Service();
        using (root)
        {
            string job = root.Tools.TextWrite(texts[0], "하나").Job!;
            root.Tools.TextWrite(texts[0], "둘", job);
            root.Tools.TextWrite(texts[1], "하나", job);
            root.Tools.ServiceListSave("01.주일예배", root.Reader.ServiceListGet("01.주일예배").Stamp, [new(Keep: 0), new(Kind: "powerpoint", Path: hymn)], job);
            var untouched = root.Tools.BackupRestore(job);
            Assert.Null(untouched.Note);
            Assert.Null(root.Tools.BackupRestore(untouched.BackupOfCurrent!).Note); // the undo of a restore: nothing changed between

            File.WriteAllText(texts[1], "손으로 고침");
            File.AppendAllText(list, " ");
            var restored = root.Tools.BackupRestore(job);
            Assert.Contains(texts[1], restored.Note);
            Assert.Contains(list, restored.Note);
            Assert.DoesNotContain(texts[0], restored.Note);
            Assert.Contains($"backupOfCurrent (job {restored.BackupOfCurrent})", restored.Note);
            root.Tools.BackupRestore(restored.BackupOfCurrent!);
            Assert.Equal("손으로 고침", File.ReadAllText(texts[1]));

            // Also what is changed after a restore, when the restore is undone.
            var again = root.Tools.BackupRestore(job);
            File.WriteAllText(texts[0], "다시 손으로");
            Assert.Contains(texts[0], root.Tools.BackupRestore(again.BackupOfCurrent!).Note);
        }
    }

    // The operator's version between two writes of the job: kept in the job's folder, and the restore says where.
    [Fact]
    public void AVersionBetweenTwoWritesOfTheJobIsKeptAndNamed()
    {
        var (root, list, texts, _, hymn) = Service();
        using (root)
        {
            string job = root.Tools.TextWrite(texts[0], "하나").Job!;
            root.Tools.TextWrite(texts[1], "하나", job);
            void Save(params ListRowInput[] rows) => root.Tools.ServiceListSave("01.주일예배", root.Reader.ServiceListGet("01.주일예배").Stamp, rows, job);
            Save(new(Keep: 0), new(Kind: "powerpoint", Path: hymn));
            File.WriteAllText(texts[0], "운영자의 글");
            File.AppendAllText(list, " ");
            string edited = Bytes.Sha(list);
            root.Tools.TextWrite(texts[0], "둘", job);
            root.Tools.TextWrite(texts[1], "둘", job);
            Save(new ListRowInput(Keep: 0));

            string note = root.Tools.BackupRestore(job).Note!;
            Assert.Contains("between two of its writes", note);
            Assert.DoesNotContain("last wrote them", note); // nothing was changed since
            Assert.DoesNotContain(texts[1], note);
            string folder = Directory.GetDirectories(root.Mcp + @"\backup", "*-" + job).Single();
            var kept = System.Text.RegularExpressions.Regex.Matches(note, @"kept in ([^)]+)\)").Select(m => m.Groups[1].Value).ToList();
            Assert.Equal(2, kept.Count);
            Assert.All(kept, k => Assert.Equal(folder, Path.GetDirectoryName(k)));
            Assert.Contains(kept, k => File.ReadAllText(k) == "운영자의 글");
            Assert.Contains(kept, k => Bytes.Sha(k) == edited);

            // Restored and written again: the original is no foreign version, nor is the job's own.
            string next = root.Tools.TextWrite(texts[2], "하나").Job!;
            root.Tools.BackupRestore(root.Tools.BackupRestore(next).BackupOfCurrent!);
            root.Tools.TextWrite(texts[2], "둘", next);
            root.Tools.BackupRestore(next);
            root.Tools.TextWrite(texts[2], "셋", next);
            Assert.Null(root.Tools.BackupRestore(next).Note);
        }
    }

    // The job of a server that recorded nothing of this: it says so. A file that is as before the job already has no note.
    [Fact]
    public void ForAJobOfAnOlderServerTheRestoreSaysItIsNotKnown()
    {
        var (root, _, texts, _, _) = Service();
        using (root)
        {
            byte[] before = File.ReadAllBytes(texts[1]);
            string job = root.Tools.TextWrite(texts[0], "하나").Job!;
            root.Tools.TextWrite(texts[1], "하나", job);
            string path = Directory.GetFiles(root.Mcp + @"\backup", "manifest.json", SearchOption.AllDirectories).Single();
            var manifest = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(path))!;
            foreach (var file in manifest["files"]!.AsArray()) { file!.AsObject().Remove("written"); file.AsObject().Remove("real"); }
            File.WriteAllText(path, manifest.ToJsonString());
            root.Tools.TextWrite(texts[0], "둘", job); // the new server goes on with it, and records from here on
            File.WriteAllText(texts[0], "운영자의 글");
            root.Tools.TextWrite(texts[0], "셋", job);
            File.WriteAllBytes(texts[1], before);

            string note = root.Tools.BackupRestore(job).Note!;
            Assert.Contains("not known", note);
            Assert.Contains($"{texts[0]} (kept in ", note);
            Assert.Contains(texts[0], note);
            Assert.DoesNotContain(texts[1], note);
        }
    }

    [Fact]
    public void AFileAlreadyAsBeforeTheJobHasNoNote()
    {
        var (root, _, texts, _, _) = Service();
        using (root)
        {
            byte[] before = File.ReadAllBytes(texts[0]);
            string job = root.Tools.TextWrite(texts[0], "하나").Job!;
            File.WriteAllBytes(texts[0], before);
            Assert.Null(root.Tools.BackupRestore(job).Note);
        }
    }

    [Fact]
    public void RestoreChangesNothingWhenOneFileIsOpen()
    {
        var (root, _, texts, deck, _) = Service();
        using (root)
        {
            string job = root.Tools.TextWrite(texts[0], "새 글").Job!;
            root.Tools.PptxEdit(deck, [new("delete_slide", 3)], job);
            string[] files = [texts[0], deck];
            var edited = files.ToDictionary(f => f, Bytes.Sha);
            using (new FileStream(deck, FileMode.Open, FileAccess.Read, FileShare.Read))
                Assert.Contains("open in another program", Assert.Throws<McpException>(() => root.Tools.BackupRestore(job)).Message);
            Assert.All(files, f => Assert.Equal(edited[f], Bytes.Sha(f)));
            Assert.Single(root.Tools.Backups()); // no backup of the current state was made either
        }
    }

    [Fact]
    public void RestoreRefusesADamagedBackupAndOnAir()
    {
        var (root, _, texts, _, _) = Service();
        using (root)
        {
            string job = root.Tools.TextWrite(texts[0], "새 글").Job!;
            using (root.OnAir()) Assert.Contains("on air", Assert.Throws<McpException>(() => root.Tools.BackupRestore(job)).Message);
            string copy = Directory.GetFiles(Directory.GetDirectories(root.Mcp + @"\backup").Single(), "1-*").Single();
            File.AppendAllText(copy, "x");
            Assert.Contains("hash", Assert.Throws<McpException>(() => root.Tools.BackupRestore(job)).Message);
            Assert.Equal("새 글", File.ReadAllText(texts[0]).TrimStart('﻿'));
            Assert.Throws<McpException>(() => root.Tools.BackupRestore("ffffffff"));
            Assert.Throws<McpException>(() => root.Tools.BackupRestore(@"..\x"));
        }
    }

    [Fact]
    public void AnUnknownJobIsRefused()
    {
        var (root, _, texts, _, _) = Service();
        using (root)
        {
            Assert.Contains("no job", Assert.Throws<McpException>(() => root.Tools.TextWrite(texts[0], "x", "0badc0de")).Message);
            Assert.Contains("no job", Assert.Throws<McpException>(() => root.Tools.TextWrite(texts[0], "x", "sunday")).Message);
        }
    }

    // The log has a line per change (time, tool, job, file, result) and none of the text; refusals before the first
    // change create nothing in the working folder.
    [Fact]
    public void TheLogNamesWhatChangedWithoutItsText()
    {
        var (root, _, texts, _, _) = Service();
        using (root)
        {
            using (root.OnAir()) Assert.Throws<McpException>(() => root.Tools.TextWrite(texts[0], "비밀 글"));
            Assert.False(Directory.Exists(root.Mcp + @"\log"));
            Assert.False(Directory.Exists(root.Mcp + @"\backup"));
            string job = root.Tools.TextWrite(texts[0], "비밀 글 하나").Job!;
            Assert.Throws<McpException>(() => root.Tools.TextWrite(texts[1], "✿ 둘", "0badc0de"));
            string log = File.ReadAllText(Directory.GetFiles(root.Mcp + @"\log", "*.log").Single());
            var lines = log.Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries);
            Assert.Equal(2, lines.Length);
            Assert.Equal(["text_write", job, texts[0], "ok"], lines[0].Split('\t')[1..]);
            Assert.Contains("refused", lines[1]);
            Assert.DoesNotContain("비밀", log);
            Assert.DoesNotContain("둘", log);
        }
    }

    // At the first change of a server run, job folders older than backupDays go; other folders and new jobs stay.
    [Fact]
    public void OldBackupsArePurgedAtTheFirstChange()
    {
        var (root, _, texts, _, _) = Service();
        using (root)
        {
            root.Folder.File(@"Admin\Mcp\service-prep.json", """{ "backupDays": 30 }""");
            string old = root.Folder.File(@"Admin\Mcp\backup\20200101-090000-deadbeef\manifest.json", "{}");
            string recent = root.Folder.File($@"Admin\Mcp\backup\{DateTime.Now.AddDays(-29):yyyyMMdd-HHmmss}-0000beef\manifest.json", "{}");
            string other = root.Folder.File(@"Admin\Mcp\backup\손대지 말 것\a.txt", "x");
            File.SetLastWriteTime(old, new DateTime(2020, 1, 1, 9, 0, 0)); // its last change, as the purge reads it
            File.SetLastWriteTime(recent, DateTime.Now.AddDays(-29));
            root.Tools.TextWrite(texts[0], "새 글");
            Assert.False(File.Exists(old));
            Assert.True(File.Exists(recent));
            Assert.True(File.Exists(other));
        }
    }

    // Makes a job look as if its last change was long ago: folder name and every file's write time.
    private static string Age(string jobFolder, int days)
    {
        foreach (string file in Directory.GetFiles(jobFolder)) File.SetLastWriteTime(file, DateTime.Now.AddDays(-days));
        string id = Path.GetFileName(jobFolder)[^8..];
        string old = Path.Combine(Path.GetDirectoryName(jobFolder)!, $"{DateTime.Now.AddDays(-days):yyyyMMdd-HHmmss}-{id}");
        Directory.Move(jobFolder, old);
        return old;
    }

    // A later run restores a job older than backupDays: the restore works and the job is not purged by it.
    [Fact]
    public void ARestoreOfAnOldJobDoesNotPurgeThatJob()
    {
        var (root, _, texts, _, _) = Service();
        using (root)
        {
            string before = File.ReadAllText(texts[0]);
            string job = root.Tools.TextWrite(texts[0], "새 글").Job!;
            string folder = Age(Directory.GetDirectories(root.Mcp + @"\backup").Single(), 91);
            var later = new WriteTools(root.Root, new JobStore(root.Root, () => false), new ShrinkRefitUnavailable());
            var restored = later.BackupRestore(job);
            Assert.Equal([texts[0]], restored.Restored);
            Assert.Equal(before, File.ReadAllText(texts[0]));
            Assert.True(Directory.Exists(folder));
            Assert.Contains(later.Backups(), b => b.Id == job);
        }
    }

    // The purge goes by a job's last change, not by when it began: a preparation that spans days keeps its originals.
    [Fact]
    public void AJobIsPurgedByItsLastChange()
    {
        var (root, _, texts, _, _) = Service();
        using (root)
        {
            string job = root.Tools.TextWrite(texts[0], "새 글").Job!;
            string folder = Directory.GetDirectories(root.Mcp + @"\backup").Single();
            string begun = Path.Combine(root.Mcp, "backup", $"{DateTime.Now.AddDays(-100):yyyyMMdd-HHmmss}-{job}");
            Directory.Move(folder, begun); // begun 100 days ago, changed now
            string stale = Age(Directory.CreateDirectory(Path.Combine(root.Mcp, "backup", $"{DateTime.Now:yyyyMMdd-HHmmss}-0000beef")).FullName, 100);
            File.WriteAllText(Path.Combine(stale, "manifest.json"), "{}");
            File.SetLastWriteTime(Path.Combine(stale, "manifest.json"), DateTime.Now.AddDays(-100));

            new WriteTools(root.Root, new JobStore(root.Root, () => false), new ShrinkRefitUnavailable()).TextWrite(texts[1], "다른 글");
            Assert.True(Directory.Exists(begun));
            Assert.False(Directory.Exists(stale));
        }
    }

    // A file of a job that cannot be read now (held open with no sharing) does not hide the jobs: it is listed as not readable.
    [Fact]
    public void BackupsListsEveryJobWhenAFileCannotBeRead()
    {
        var (root, _, texts, _, _) = Service();
        using (root)
        {
            string job = root.Tools.TextWrite(texts[0], "새 글").Job!;
            root.Tools.TextWrite(texts[1], "새 글", job);
            using (new FileStream(texts[0], FileMode.Open, FileAccess.Read, FileShare.None))
            {
                var listed = Assert.Single(root.Tools.Backups());
                Assert.Equal(2, listed.Files.Count);
                var locked = listed.Files.Single(f => f.Path == texts[0]);
                Assert.Null(locked.CurrentMatchesBackup);
                Assert.Contains("not readable", locked.Problem);
                Assert.Equal(false, listed.Files.Single(f => f.Path == texts[1]).CurrentMatchesBackup);
            }
        }
    }

    // A restore that stops part-way (the second file cannot be replaced): the answer names what was restored and what not,
    // and the job holding the state before the restore; the files are exactly that, and the restore works once the cause is gone.
    [Fact]
    public void ARestoreThatStopsPartWaySaysWhatWasRestoredAndWhatNot()
    {
        var (root, _, texts, _, _) = Service();
        using (root)
        {
            var before = texts.Take(2).Select(File.ReadAllBytes).ToList();
            string job = root.Tools.TextWrite(texts[0], "새 글 하나").Job!;
            root.Tools.TextWrite(texts[1], "새 글 둘", job);
            var edited = texts.Take(2).Select(File.ReadAllBytes).ToList();
            FileStream? held = null;
            root.Jobs.BeforeReplace = path => { if (path == texts[1]) held = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None); };
            string message;
            try { message = Assert.Throws<McpException>(() => root.Tools.BackupRestore(job)).Message; }
            finally { held?.Dispose(); }
            root.Jobs.BeforeReplace = null;

            string undo = Assert.Single(root.Tools.Backups(), b => b.Id != job).Id;
            Assert.Contains($"Restored: {texts[0]}.", message);
            Assert.Contains($"Not restored, still as they were before this restore: {texts[1]}.", message);
            Assert.Contains($"Job {undo} holds every file", message);
            Assert.Equal(before[0], File.ReadAllBytes(texts[0]));
            Assert.Equal(edited[1], File.ReadAllBytes(texts[1]));

            root.Tools.BackupRestore(job);
            Assert.Equal(before[1], File.ReadAllBytes(texts[1]));
            root.Tools.BackupRestore(undo); // the job made before the failed restore puts both back as edited
            Assert.Equal(edited, texts.Take(2).Select(File.ReadAllBytes));
        }
    }

    // backupDays as "keep forever" (far past the dates a DateTime holds), with an old job there: the write works and the
    // old job stays.
    [Theory]
    [InlineData(999999)]
    [InlineData(int.MaxValue)]
    public void AHugeBackupDaysKeepsEverythingAndNeverFailsAWrite(int days)
    {
        var (root, _, texts, _, _) = Service();
        using (root)
        {
            root.Folder.File(@"Admin\Mcp\service-prep.json", $$"""{ "backupDays": {{days}} }""");
            string old = root.Folder.File(@"Admin\Mcp\backup\20200101-090000-deadbeef\manifest.json", "{}");
            File.SetLastWriteTime(old, new DateTime(2020, 1, 1, 9, 0, 0));
            Assert.NotNull(root.Tools.TextWrite(texts[0], "새 글").Job);
            Assert.True(File.Exists(old));
        }
    }

    // Zero and negative backupDays are not "delete everything": they count as the default (90 days).
    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    public void ZeroOrNegativeBackupDaysCountAsTheDefault(int days)
    {
        var (root, _, texts, _, _) = Service();
        using (root)
        {
            root.Folder.File(@"Admin\Mcp\service-prep.json", $$"""{ "backupDays": {{days}} }""");
            string recent = root.Folder.File($@"Admin\Mcp\backup\{DateTime.Now.AddDays(-89):yyyyMMdd-HHmmss}-0000beef\manifest.json", "{}");
            File.SetLastWriteTime(recent, DateTime.Now.AddDays(-89));
            string old = root.Folder.File(@"Admin\Mcp\backup\20200101-090000-deadbeef\manifest.json", "{}");
            File.SetLastWriteTime(old, new DateTime(2020, 1, 1, 9, 0, 0));
            root.Tools.TextWrite(texts[0], "새 글");
            Assert.True(File.Exists(recent));
            Assert.False(File.Exists(old));
        }
    }

    // A purge that fails (here: the settings cannot be read) never refuses the write that started it; it is logged.
    [Fact]
    public void AFailedPurgeNeverRefusesAWrite()
    {
        var (root, list, _, _, _) = Service();
        using (root)
        {
            root.Folder.File(@"Admin\Mcp\service-prep.json", "{ not json");
            string sha = Bytes.Sha(list);
            var result = root.Tools.ServiceListSave("01.주일예배", root.Reader.ServiceListGet("01.주일예배").Stamp, [new(Keep: 1), new(Keep: 0)]);
            Assert.NotNull(result.Job);
            Assert.NotEqual(sha, Bytes.Sha(list));
            Assert.Contains("purge", File.ReadAllText(Directory.GetFiles(root.Mcp + @"\log", "*.log").Single()));
        }
    }

    // A backup interrupted between its copy and the manifest leaves a copy no manifest lists: the next write in the job
    // works (the copy gets a name not in use, the orphan is never overwritten) and restore gives back the original.
    [Fact]
    public void AnInterruptedBackupDoesNotBlockTheFileInItsJob()
    {
        var (root, _, texts, _, _) = Service();
        using (root)
        {
            byte[] original = File.ReadAllBytes(texts[1]);
            string job = root.Tools.TextWrite(texts[0], "새 글").Job!;
            string folder = Directory.GetDirectories(root.Mcp + @"\backup").Single();
            string orphan = Path.Combine(folder, "2-" + Path.GetFileName(texts[1]));
            File.WriteAllText(orphan, "half a copy");

            root.Tools.TextWrite(texts[1], "새 글 둘", job);
            Assert.Equal("half a copy", File.ReadAllText(orphan));
            root.Tools.BackupRestore(job);
            Assert.Equal(original, File.ReadAllBytes(texts[1]));
        }
    }

    [Fact]
    public void TheManifestNamesEachOriginalWithItsHash()
    {
        var (root, _, texts, _, _) = Service();
        using (root)
        {
            string sha = Bytes.Sha(texts[2]);
            root.Tools.TextWrite(texts[2], "새 글");
            string folder = Directory.GetDirectories(root.Mcp + @"\backup").Single();
            using var manifest = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(folder, "manifest.json")));
            var file = manifest.RootElement.GetProperty("files").EnumerateArray().Single();
            Assert.Equal((texts[2], sha), (file.GetProperty("path").GetString(), file.GetProperty("sha256").GetString()));
            Assert.Equal(sha, Bytes.Sha(Path.Combine(folder, file.GetProperty("backup").GetString()!)));
        }
    }

    // Claude Code and Claude Desktop may each run a server on the same working folder: while one writes, the other waits
    // a moment and then refuses; a server on another folder is not held up.
    [Fact]
    public async Task TwoServersOnOneFolderDoNotWriteAtOnce()
    {
        using var root = new WriteRoot();
        using var elsewhere = new WriteRoot();
        string heading = root.Folder.File(@"주일예배\■예배찬송.txt", "『찬송』");
        string otherHeading = elsewhere.Folder.File(@"주일예배\■예배찬송.txt", "『찬송』");
        root.Recipe(heading);
        elsewhere.Recipe(otherHeading);
        var second = new WriteTools(new DataRoot(root.Path), new JobStore(new DataRoot(root.Path), () => false, TimeSpan.FromMilliseconds(200)), new ShrinkRefitUnavailable());
        string sha = Bytes.Sha(heading);

        using var held = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        var first = Task.Factory.StartNew(() => { using (root.Jobs.EnterWrite()) { held.Set(); release.Wait(); } }, TaskCreationOptions.LongRunning);
        try
        {
            held.Wait();
            Assert.Contains("Another Axicultus.Mcp server", Assert.Throws<McpException>(() => second.TextWrite(heading, "새 글")).Message);
            Assert.Equal(sha, Bytes.Sha(heading));
            Assert.False(Directory.Exists(root.Mcp + @"\backup"));
            elsewhere.Tools.TextWrite(otherHeading, "새 글");
        }
        finally
        {
            release.Set();
            await first;
        }
        Assert.Matches("^[0-9a-f]{8}$", second.TextWrite(heading, "새 글").Job);
        Assert.Equal("새 글", File.ReadAllText(heading));
    }

    // One server for each app (a112): two working folders, so two write locks, and both recipes may list the same
    // file. While one server's tool has the file, the other waits a moment and then refuses.
    [Fact]
    public async Task TwoServersOnDifferentFoldersDoNotChangeOneFileAtOnce()
    {
        using var root = new WriteRoot();
        using var elsewhere = new WriteRoot();
        string heading = root.Folder.File(@"주일예배\■예배찬송.txt", "『찬송』");
        root.Recipe(heading);
        elsewhere.Recipe(heading);
        var second = new WriteTools(elsewhere.Root, new JobStore(elsewhere.Root, () => false, TimeSpan.FromMilliseconds(200)), new ShrinkRefitUnavailable());

        using var held = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        var first = Task.Factory.StartNew(() => root.Jobs.Run("text_write", null, heading, () =>
        {
            root.Jobs.Editable(heading);
            held.Set();
            release.Wait();
            return 0;
        }), TaskCreationOptions.LongRunning);
        try
        {
            Assert.True(held.Wait(TimeSpan.FromSeconds(30)));
            Assert.Contains($"is changing '{heading}' now", Assert.Throws<McpException>(() => second.TextWrite(heading, "새 글")).Message);
            Assert.Equal("『찬송』", File.ReadAllText(heading));
            Assert.False(Directory.Exists(elsewhere.Mcp + @"\backup"));
        }
        finally
        {
            release.Set();
            await first;
        }
        // The first tool has ended: the file is free again.
        Assert.Matches("^[0-9a-f]{8}$", second.TextWrite(heading, "새 글").Job);
        Assert.Equal("새 글", File.ReadAllText(heading));
    }
}

public class OnAirMarkTests
{
    [Fact]
    public void TheMarkExistsWhileHeldAndIsGoneAfterwards()
    {
        string name = @"Local\Axicultus.ShowOnAir.test-" + Guid.NewGuid().ToString("N");
        Assert.False(OnAirMark.Exists(name));
        using (OnAirMark.Hold(name))
        {
            Assert.True(OnAirMark.Exists(name));
            Assert.True(OnAirMark.Exists(name)); // asking does not keep a handle of its own
        }
        Assert.False(OnAirMark.Exists(name));
    }

    // A second holder (the other app) keeps the mark until both have let go.
    [Fact]
    public void TwoHoldersKeepTheMarkUntilBothLetGo()
    {
        string name = @"Local\Axicultus.ShowOnAir.test-" + Guid.NewGuid().ToString("N");
        var first = OnAirMark.Hold(name);
        var second = OnAirMark.Hold(name);
        first.Dispose();
        Assert.True(OnAirMark.Exists(name));
        second.Dispose();
        Assert.False(OnAirMark.Exists(name));
    }

    [Fact]
    public void TheRealNameIsTheOneTheDesignGives() => Assert.Equal(@"Local\Axicultus.ShowOnAir", OnAirMark.Name);
}
