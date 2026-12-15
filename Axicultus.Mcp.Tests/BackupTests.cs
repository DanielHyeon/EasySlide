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
            root.Tools.TextWrite(texts[0], "새 글");
            Assert.False(File.Exists(old));
            Assert.True(File.Exists(recent));
            Assert.True(File.Exists(other));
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
