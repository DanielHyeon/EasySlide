using System.IO.MemoryMappedFiles;
using System.Text.Json;
using ModelContextProtocol;
using Xunit;

namespace Axicultus.Mcp.Tests;

/// <summary>What the review of the large files found (a122, 2026-12-25): a restore of several decks, a show that starts and a program that
/// writes while a deck is copied and hashed, working folders without a drive letter, temp files a killed server left.</summary>
public sealed class LargeDeckReviewTests : IDisposable
{
    private const long Mb = 1024 * 1024, Margin = 500 * Mb;
    private static readonly PptxOperation[] Words = [new("set_text", 3, 2, Text("새 글"))];

    private readonly WriteRoot root = new(new FakeRefit(80000, 10000));
    private readonly string deck, sha;

    public LargeDeckReviewTests()
    {
        deck = TestDecks.WithVideo(root.Folder.File(@"예배\큰 PPT.pptx"), 3 * Mb);
        sha = Bytes.Sha(deck);
        root.Recipe(deck);
        root.Jobs.Limits = new() { Large = Mb };
    }

    public void Dispose() => root.Dispose();

    private static JsonElement[] Text(string text) => JsonSerializer.Deserialize<JsonElement[]>($"[\"{text}\"]")!;
    private static string Refusal(Action act) => Assert.Throws<McpException>(act).Message;
    private string Beside(string folder) => string.Join("|", Directory.GetFileSystemEntries(folder).Order(StringComparer.Ordinal));

    // M1: each deck grows back when it is restored, and all of that stays on the drive.
    [Fact]
    public void ARestoreCountsWhatEveryFileGrows()
    {
        string[] decks = [deck, TestDecks.WithVideo(root.Folder.File(@"예배\둘.pptx"), 3 * Mb), TestDecks.WithVideo(root.Folder.File(@"예배\셋.pptx"), 2 * Mb)];
        root.Recipe(decks);
        long[] full = [.. decks.Select(d => new FileInfo(d).Length)];
        string? job = null;
        foreach (string d in decks) job = root.Tools.PptxEdit(d, [new("delete_slide", 3)], job).Job; // the slide with the video goes
        long[] small = [.. decks.Select(d => new FileInfo(d).Length)];
        Assert.All(small, length => Assert.InRange(length, 1, Mb));

        long needed = small.Sum() + full.Sum() - small.Sum() + full.Max() + Margin;
        root.Jobs.Limits = new() { Large = Mb, FreeSpace = _ => needed - 1 };
        string message = Refusal(() => root.Tools.BackupRestore(job!));
        Assert.Contains("this restore needs", message);
        Assert.All(decks, d => Assert.Contains(d, message));
        Assert.Equal(small, decks.Select(d => new FileInfo(d).Length));
        root.Jobs.Limits = new() { Large = Mb, FreeSpace = _ => needed };
        Assert.Equal(3, root.Tools.BackupRestore(job!).Restored.Count);
        Assert.Equal(full, decks.Select(d => new FileInfo(d).Length));
    }

    [Fact]
    public void EachDriveIsAskedForItsOwnFiles()
    {
        long size = new FileInfo(deck).Length;
        void Free(long forDeck, long forBackup) => root.Jobs.Limits = new()
        {
            Large = Mb,
            Drive = path => path.StartsWith(root.Mcp, StringComparison.Ordinal) ? "backup" : "deck",
            FreeSpace = path => path.StartsWith(root.Mcp, StringComparison.Ordinal) ? forBackup : forDeck
        };
        Free(size + Margin, size + Margin - 1);
        string message = Refusal(() => root.Tools.PptxEdit(deck, Words));
        Assert.Contains($"The drive of {root.Jobs.BackupFolder} has", message);
        Assert.DoesNotContain(deck + " and", message);
        Free(size + Margin - 1, size + Margin);
        Assert.Contains($"The drive of {deck} has", Refusal(() => root.Tools.PptxEdit(deck, Words)));
        Free(size + Margin, size + Margin); // each has room for its own, not for both
        string job = root.Tools.PptxEdit(deck, Words).Job;
        Free(size + size + Margin, new FileInfo(deck).Length + Margin);
        root.Tools.BackupRestore(job);
    }

    // M3: a share and a long path have free bytes too; the share of a drive is that drive.
    [Fact]
    public void FreeSpaceIsAskedOfTheFolder()
    {
        var limits = new DeckLimits();
        long? here = limits.FreeSpace(deck);
        Assert.InRange(here!.Value, 1, long.MaxValue);
        Assert.NotNull(limits.FreeSpace(Path.Combine(root.Path, "없는 폴더", "x.pptx")));
        Assert.NotNull(limits.FreeSpace(Directory.CreateDirectory(Path.Combine(root.Path, new string('가', 120), new string('나', 120))).FullName));
        Assert.Equal(limits.Drive(deck), limits.Drive(root.Path.ToUpperInvariant()));
        Assert.Null(limits.FreeSpace(@"\\localhost\no-such-share-a122\x"));
        string share = @"\\localhost\" + root.Path.Replace(":", "$");
        if (!Directory.Exists(share)) return; // (a PC without the drives' own shares)
        Assert.NotNull(limits.FreeSpace(share));
        Assert.Equal(limits.Drive(root.Path), limits.Drive(share));
        var net = new DataRoot(share);
        Assert.Equal(3, new WriteTools(net, new JobStore(net, () => false), new FakeRefit(1, 1)).PptxEdit(deck, Words).SlideCount);
    }

    [Fact]
    public void WhereTheFreeSpaceIsNotKnownOnlyLargeWorkIsRefused()
    {
        root.Jobs.Limits = new() { Large = Mb, FreeSpace = _ => null };
        string message = Refusal(() => root.Tools.PptxEdit(deck, Words));
        Assert.Contains("cannot be learned", message);
        Assert.Contains(deck, message);
        Assert.Equal(sha, Bytes.Sha(deck));
        root.Jobs.Limits = new() { FreeSpace = _ => null };
        root.Tools.PptxEdit(deck, Words);
    }

    // L3: 500 MB to spare are for large decks; a small one needs room for its own copies.
    [Fact]
    public void ASmallDeckNeedsRoomForItsCopiesOnly()
    {
        long size = new FileInfo(deck).Length;
        root.Jobs.Limits = new() { FreeSpace = _ => 2 * size - 1 };
        string message = Refusal(() => root.Tools.PptxEdit(deck, Words));
        Assert.Contains("free", message);
        Assert.DoesNotContain("to spare", message);
        root.Jobs.Limits = new() { FreeSpace = _ => 2 * size };
        root.Tools.PptxEdit(deck, Words);
    }

    // M2: the copy and the hashes of a large deck take seconds, in which a show can start.
    [Theory]
    [InlineData("backup")]
    [InlineData("last")]
    public void AShowThatStartsDuringAnEditOrARestoreKeepsTheDeck(string when)
    {
        IDisposable? air = null;
        void Start() => air ??= root.OnAir();
        void Arm()
        {
            if (when == "backup") root.Jobs.DuringBackup = Start;
            else root.Jobs.AfterLastHash = _ => Start();
        }
        void End()
        {
            (root.Jobs.DuringBackup, root.Jobs.AfterLastHash) = (null, null);
            air!.Dispose();
            air = null;
            Assert.Equal(deck, Beside(Path.GetDirectoryName(deck)!));
            Assert.Empty(Directory.GetFiles(Path.Combine(root.Mcp, "temp")));
            Assert.All(root.Tools.Backups(), j => Assert.Equal(j.Files.Count + 1, Directory.GetFiles(j.Folder).Length)); // every copy is named
        }
        Arm();
        Assert.Contains("on air", Refusal(() => root.Tools.PptxEdit(deck, Words)));
        End();
        Assert.Equal(sha, Bytes.Sha(deck));

        string job = root.Tools.PptxEdit(deck, Words).Job, edited = Bytes.Sha(deck);
        Arm();
        string message = Refusal(() => root.Tools.BackupRestore(job));
        End();
        Assert.Contains("on air", message);
        Assert.Contains("Restored: none", message);
        Assert.Equal(edited, Bytes.Sha(deck));
        root.Tools.BackupRestore(job);
        Assert.Equal(sha, Bytes.Sha(deck));
    }

    // M5: written in place, the same length, after the last hash has passed.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void WhatAnotherProgramWritesDuringTheLastHashIsKept(bool closed)
    {
        FileStream? other = null;
        void Write(string path)
        {
            root.Jobs.AfterLastHash = null;
            other = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite | FileShare.Delete);
            other.Position = 100;
            other.Write("OPERATOR"u8);
            other.Flush();
            if (closed) other.Dispose();
        }
        void Kept(string message)
        {
            other!.Dispose();
            Assert.Contains(closed ? "changed by another program" : "open in another program", message);
            Assert.Equal("OPERATOR"u8.ToArray(), File.ReadAllBytes(deck)[100..108]);
            Assert.Equal(deck, Beside(Path.GetDirectoryName(deck)!));
        }
        root.Jobs.AfterLastHash = Write;
        Kept(Refusal(() => root.Tools.PptxEdit(deck, Words)));

        TestDecks.WithVideo(deck, 3 * Mb);
        string job = root.Tools.PptxEdit(deck, Words).Job;
        root.Jobs.AfterLastHash = Write;
        Kept(Refusal(() => root.Tools.BackupRestore(job)));
    }

    // The temp file of a server that was killed: its record and the file, both from before this server started.
    private string Killed(string beside)
    {
        string temp = root.Jobs.BeginTemp(beside);
        File.Copy(deck, temp);
        Mark(temp);
        return temp;
    }

    private void Mark(string temp) => root.Jobs.MarkTemp(temp, Bytes.Sha(temp));

    [Fact]
    public void ATempFileOfAKilledServerIsRemovedByTheNextEditInItsFolder()
    {
        string job = root.Tools.PptxEdit(deck, Words).Job;
        string other = root.Folder.File(@"다른 폴더\x.pptx", "x");
        string temp = Killed(deck), elsewhere = Killed(other), folder = Path.GetDirectoryName(deck)!;
        File.Delete(root.Jobs.BeginTemp(deck)); // killed before the file was there: the record goes
        // Not before a restart: another tool of this server may be the one that writes it, so it is not called left over either.
        Assert.Null(root.Tools.PptxEdit(deck, Words, job).Note);
        Assert.Null(root.Tools.Backups().Single().LeftOver);
        Assert.True(File.Exists(temp));

        root.Jobs.Started = DateTime.UtcNow.AddSeconds(5);
        Assert.Equal([temp], root.Tools.Backups().Single().LeftOver); // reads only
        Assert.True(File.Exists(temp));
        using (root.OnAir()) Refusal(() => root.Tools.PptxEdit(deck, Words, job));
        Assert.True(File.Exists(temp));
        string note = root.Tools.PptxEdit(deck, Words, job).Note!;
        Assert.Contains("Removed: ", note);
        Assert.Contains(temp, note);
        Assert.Equal(deck, Beside(folder));
        Assert.True(File.Exists(elsewhere));
        Assert.Single(Directory.GetFiles(Path.Combine(root.Mcp, "temp")));
        Assert.Contains(Directory.GetFiles(root.Jobs.LogFolder).Select(File.ReadAllText), log => log.Contains(temp, StringComparison.Ordinal));
        Assert.Null(root.Tools.PptxEdit(deck, Words, job).Note);
        Assert.Null(root.Tools.Backups().Single().LeftOver);
    }

    // The server can be killed at any of these: the file is recorded as soon as it is complete.
    [Fact]
    public void ATempFileIsRecordedAfterTheCopyAndBeforeTheRefit()
    {
        var states = new List<string>();
        string edited = root.Jobs.BeginTemp(deck);
        PptxEditor.Edit(deck, edited, [new("set_text", 1, 2, Text("a"))], new DuringRefit(() => states.Add("refit")), written: now =>
        {
            Assert.Equal(Bytes.Sha(edited), now);
            states.Add(now == sha ? "copy" : "edited");
        });
        Assert.Equal(["copy", "edited", "refit", "edited"], states);
        root.Jobs.EndTemp(edited);

        // And by the tools: during the refit, and right before the move of an edit and of a restore.
        int looked = 0;
        void Recorded()
        {
            var temp = new FileInfo(Directory.GetFiles(Path.GetDirectoryName(deck)!, "*.tmp").Single());
            Assert.Equal(JobStore.RecordText(temp.FullName, temp.CreationTimeUtc, temp.LastWriteTimeUtc, temp.Length) + Bytes.Sha(temp.FullName), File.ReadAllText(Directory.GetFiles(Path.Combine(root.Mcp, "temp")).Single()));
            looked++;
        }
        root.Refit = new DuringRefit(Recorded);
        root.Jobs.AfterLastHash = _ => Recorded();
        string job = root.Tools.PptxEdit(deck, [new("set_text", 1, 2, Text("a"))]).Job;
        root.Tools.BackupRestore(job);
        Assert.Equal(3, looked);
    }

    // It deletes in a church folder: whatever is not certainly this server's stays, and is named when it is a file.
    [Theory]
    [InlineData("no record")] // a real deck of the operator with such a name
    [InlineData("newer")]
    [InlineData("cut off while it was written")] // what is in it is not known
    [InlineData("the operator's work saved into it")]
    [InlineData("the operator's old deck renamed to it")]
    [InlineData("changed through a mapping")] // NTFS leaves the length and the time of the last write as they were
    [InlineData("still mapped by a program")] // it has closed the file and can write yet: Windows opens it for nobody alone
    [InlineData("other content, both times set back")]
    [InlineData("record without a hash")] // of a server before the hash was in it
    [InlineData("another ending")]
    [InlineData("read-only")]
    [InlineData("open")]
    [InlineData("record of another name")]
    [InlineData("record of no temp name")]
    [InlineData("folder")]
    [InlineData("junction")]
    public void ATempFileThatMayNotBeOursStays(string kind)
    {
        string folder = Path.GetDirectoryName(deck)!, temp = kind == "no record" ? JobStore.TempOf(deck) : root.Jobs.BeginTemp(deck);
        string own = root.Folder.File(@"운영자\내 PPT.pptx", "the operator's"), records = Directory.CreateDirectory(Path.Combine(root.Mcp, "temp")).FullName;
        FileStream? held = null;
        switch (kind)
        {
            case "folder": File.Copy(own, Path.Combine(Directory.CreateDirectory(temp).FullName, "a.pptx")); break;
            case "junction": ServiceFileEditTests.Junction(temp, Path.GetDirectoryName(own)!); break;
            case "the operator's old deck renamed to it":
                string old = root.Folder.File(@"운영자\old.pptx");
                File.Copy(deck, old);
                File.SetCreationTimeUtc(old, DateTime.UtcNow.AddYears(-1));
                File.SetLastWriteTimeUtc(old, DateTime.UtcNow.AddYears(-1));
                File.Move(old, temp);
                break;
            case "another ending":
                File.Delete(Directory.GetFiles(records).Single());
                File.Copy(deck, temp = temp[..^4] + ".pdf");
                Mark(temp);
                break;
            default:
                File.Copy(deck, temp);
                if (kind is not ("no record" or "cut off while it was written")) Mark(temp);
                break;
        }
        if (kind == "the operator's work saved into it") File.WriteAllText(temp, "the operator's own work"); // at once, under the same name
        MemoryMappedViewAccessor? view = null;
        if (kind is "changed through a mapping" or "still mapped by a program")
        {
            using (var map = MemoryMappedFile.CreateFromFile(temp)) view = map.CreateViewAccessor();
            if (kind == "changed through a mapping")
            {
                view.Write(4096, (byte)(view.ReadByte(4096) ^ 1));
                view.Dispose();
            }
        }
        if (kind == "other content, both times set back")
        {
            var (created, written) = (File.GetCreationTimeUtc(temp), File.GetLastWriteTimeUtc(temp));
            File.WriteAllBytes(temp, new byte[new FileInfo(temp).Length]);
            File.SetCreationTimeUtc(temp, created);
            File.SetLastWriteTimeUtc(temp, written);
        }
        if (kind == "record without a hash")
        {
            string record = Directory.GetFiles(records).Single();
            File.WriteAllText(record, string.Join('\n', File.ReadAllText(record).Split('\n').Take(4)));
        }
        if (kind == "record of another name") File.Move(Directory.GetFiles(records).Single(), Path.Combine(records, Guid.NewGuid().ToString("N") + ".txt"));
        if (kind == "record of no temp name")
        {
            string record = Directory.GetFiles(records).Single();
            File.WriteAllText(record, File.ReadAllText(record).Replace(temp, own));
            temp = own;
        }
        root.Jobs.Started = kind == "newer" ? DateTime.UtcNow.AddSeconds(-5) : DateTime.UtcNow.AddSeconds(5);
        if (kind == "read-only") File.SetAttributes(temp, FileAttributes.ReadOnly);
        if (kind == "open") held = new FileStream(temp, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        try
        {
            string note = root.Tools.PptxEdit(deck, Words).Note!;
            Assert.True(Path.Exists(temp));
            Assert.Equal("the operator's", File.ReadAllText(own));
            Assert.DoesNotContain("Removed", note);
            if (kind is not ("folder" or "junction" or "record of no temp name" or "another ending" or "newer" or "still mapped by a program")) Assert.Contains(temp, note);
            Assert.Equal(kind == "no record" ? 0 : 1, Directory.GetFiles(records).Length); // the record goes with its file, not before
        }
        finally
        {
            held?.Dispose();
            view?.Dispose();
            if (kind == "read-only") File.SetAttributes(temp, FileAttributes.Normal);
            if (kind == "junction") Directory.Delete(temp);
        }
    }

    // The hash of a large file takes seconds. Another program that moves the file away meanwhile and puts its own under the name: the file that is
    // deleted is the one that was hashed, and until then nobody can move, read or write it.
    [Fact]
    public void TheFileThatIsHashedIsTheFileThatGoes()
    {
        string temp = Killed(deck), away = temp + ".away";
        var refused = new List<bool>();
        void Try(Action act)
        {
            try
            {
                act();
                refused.Add(false);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { refused.Add(true); }
        }
        root.Jobs.Started = DateTime.UtcNow.AddSeconds(5);
        root.Jobs.AfterLeftOverHash = _ =>
        {
            Try(() => new FileStream(temp, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete).Dispose());
            Try(() => new FileStream(temp, FileMode.Open, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete).Dispose());
            Try(() =>
            {
                File.Move(temp, away);
                File.WriteAllText(temp, "the operator's own work");
            });
        };
        string note = root.Tools.PptxEdit(deck, Words).Note!;
        Assert.Equal(refused[2], !File.Exists(temp)); // a file put there stays
        Assert.Equal([true, true, true], refused);
        Assert.False(File.Exists(away));
        Assert.Contains("Removed: ", note);
        Assert.Empty(Directory.GetFiles(Path.Combine(root.Mcp, "temp")));
    }

    // The conditions one by one, also those Windows would hold too (it deletes no read-only file) or this PC cannot show (a symbolic link).
    [Theory]
    [InlineData("nothing", true)]
    [InlineData("link", false)]
    [InlineData("folder", false)]
    [InlineData("link to a folder", false)]
    [InlineData("read-only", false)]
    [InlineData("created", false)]
    [InlineData("written", false)]
    [InlineData("length", false)]
    [InlineData("path", false)]
    [InlineData("not complete", false)]
    [InlineData("no hash", false)]
    [InlineData("content", false)]
    [InlineData("younger", false)]
    public void OnlyAFileExactlyAsRecordedIsOurs(string other, bool ours)
    {
        DateTime created = DateTime.UtcNow.AddHours(-1), written = created.AddSeconds(3);
        string temp = JobStore.TempOf(deck), record = other == "not complete" ? temp : JobStore.RecordText(temp, created, written, 1000) + (other == "no hash" ? "" : "ABC");
        var attributes = FileAttributes.Archive | other switch
        {
            "link" => FileAttributes.ReparsePoint,
            "folder" => FileAttributes.Directory,
            "link to a folder" => FileAttributes.ReparsePoint | FileAttributes.Directory,
            "read-only" => FileAttributes.ReadOnly,
            _ => 0
        };
        Assert.Equal(ours, JobStore.CertainlyOurs(record, other == "path" ? temp + "x" : temp, attributes, other == "created" ? created.AddTicks(1) : created,
            other == "written" ? written.AddTicks(1) : written, other == "length" ? 1001 : 1000, other == "younger" ? written : written.AddSeconds(1), () => other == "content" ? "ABD" : "ABC"));
    }

    // Windows gives this right to administrators and in developer mode only.
    public sealed class SymbolicLinkFactAttribute : FactAttribute
    {
        public SymbolicLinkFactAttribute()
        {
            using var folder = new TempFolder();
            try { File.CreateSymbolicLink(Path.Combine(folder.Path, "link"), folder.File("file", "x")); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Skip = "This PC gives no right to make a symbolic link."; }
        }
    }

    [SymbolicLinkFact]
    public void ALinkWithTheNameOfATempFileStays()
    {
        string own = root.Folder.File(@"운영자\내 PPT.pptx", "the operator's"), temp = root.Jobs.BeginTemp(deck);
        File.CreateSymbolicLink(temp, own);
        Mark(temp);
        root.Jobs.Started = DateTime.UtcNow.AddSeconds(5);
        Assert.DoesNotContain("Removed", root.Tools.PptxEdit(deck, Words).Note);
        Assert.True(Path.Exists(temp));
        Assert.Equal("the operator's", File.ReadAllText(own));
    }

    [Fact]
    public void ARefusedEditStillSaysWhatWasRemoved()
    {
        string temp = Killed(deck);
        root.Jobs.Started = DateTime.UtcNow.AddSeconds(5);
        string message = Refusal(() => root.Tools.PptxEdit(deck, [new("delete_slide", 99)]));
        Assert.False(File.Exists(temp));
        Assert.Contains("Removed: ", message);
        Assert.Contains(temp, message);
        Assert.DoesNotContain("Removed", Refusal(() => root.Tools.PptxEdit(deck, [new("delete_slide", 99)])));
    }

    private sealed class DuringRefit(Action act) : IShrinkRefit
    {
        public IReadOnlyList<ShrinkFit> Refit(string deck, IReadOnlyList<ShrinkTarget> shapes)
        {
            act();
            return [.. shapes.Select(s => new ShrinkFit(s.Slide, s.ShapeId, 80000, 10000))];
        }
    }

    public sealed class ShareFactAttribute : FactAttribute
    {
        public ShareFactAttribute() { if (!Directory.Exists(Share(Path.GetTempPath()))) Skip = "The drive's own share is not open to this user."; }
    }

    private static string Share(string path) => @"\\localhost\" + path.Replace(":", "$");

    // Two servers on one folder, one of them by a link or a share: during the refit of the first the temp file is closed.
    [Fact]
    public void AServerThatCameThroughALinkIsTheSameFolders()
    {
        string link = Path.Combine(Path.GetTempPath(), "axicultus-link-" + Guid.NewGuid().ToString("N"));
        ServiceFileEditTests.Junction(link, root.Path);
        try { ASecondServerWaits(link); }
        finally { Directory.Delete(link); }
    }

    [ShareFact]
    public void AServerThatCameThroughAShareIsTheSameFolders() => ASecondServerWaits(Share(root.Path));

    private void ASecondServerWaits(string folder)
    {
        string small = TestDecks.Sermon(root.Folder), second = Path.Combine(Path.GetDirectoryName(small)!, "second.pptx"), other = "";
        File.Copy(small, second);
        root.Recipe(small, second);
        root.Tools.PptxEdit(second, Words);
        IReadOnlyList<string>? live = [], beside = [];
        root.Refit = new DuringRefit(() =>
        {
            live = root.Tools.Backups().Single().LeftOver;
            var data = new DataRoot(folder);
            var jobs = new JobStore(data, () => false, TimeSpan.FromMilliseconds(300)) { Started = DateTime.UtcNow.AddSeconds(5) };
            var thread = new Thread(() =>
            {
                try { other = "edited; " + new WriteTools(data, jobs, new FakeRefit(1, 1)).PptxEdit(second, Words).Note; }
                catch (McpException ex) { other = ex.Message; }
            });
            thread.Start();
            thread.Join();
            beside = Directory.GetFiles(Path.GetDirectoryName(small)!, "*.tmp");
        });
        root.Tools.PptxEdit(small, [new("set_text", 1, 2, Text("a"))]);
        Assert.Contains("Another Axicultus.Mcp server", other);
        Assert.Single(beside);
        Assert.Null(live); // a file that is being written is not left over
    }

    // The working folder put aside and made again while a server runs: that server and a new one still have one lock.
    [Fact]
    public void AFolderMadeAgainHasOneLock()
    {
        string folder = Directory.CreateDirectory(Path.Combine(root.Path, "working")).FullName;
        JobStore Server() => new(new DataRoot(folder), () => false, TimeSpan.FromMilliseconds(300));
        var old = Server();
        old.EnterWrite().Dispose(); // it has worked in the folder before
        Directory.Move(folder, folder + "-old");
        Directory.CreateDirectory(folder);
        string refused = "";
        using (old.EnterWrite())
        {
            var thread = new Thread(() =>
            {
                try { Server().EnterWrite().Dispose(); }
                catch (McpException ex) { refused = ex.Message; }
            });
            thread.Start();
            thread.Join();
        }
        Assert.Contains("Another Axicultus.Mcp server", refused);
    }

    [Fact]
    public void ATextWriteLeavesNoRecord()
    {
        string text = root.Folder.File(@"예배\글.txt", "one"), records = Path.Combine(root.Mcp, "temp");
        root.Recipe(deck, text);
        root.Tools.PptxEdit(deck, Words);
        string job = root.Tools.TextWrite(text, "two").Job!;
        root.Tools.TextWrite(text, "three", job);
        Assert.Empty(Directory.GetFiles(records));
    }

    // Each try with the operator's version in the deck, refused after the backup, kept another full copy of it.
    [Fact]
    public void OneVersionIsKeptOnce()
    {
        string job = root.Tools.PptxEdit(deck, Words).Job;
        TestDecks.WithVideo(deck, 2 * Mb);
        byte[] version = File.ReadAllBytes(deck);
        string own = Bytes.Sha(deck);
        for (int i = 0; i < 3; i++)
        {
            IDisposable? air = null;
            root.Jobs.AfterLastHash = _ => air = root.OnAir();
            Refusal(() => root.Tools.PptxEdit(deck, Words, job));
            air!.Dispose();
        }
        root.Jobs.AfterLastHash = null;
        string copy = Directory.GetFiles(root.Tools.Backups().Single().Folder, "*.pptx").Single(f => Bytes.Sha(f) == own);
        string note = root.Tools.BackupRestore(job).Note!;
        Assert.DoesNotContain("written over", note); // nothing was
        Assert.Contains(copy, note);

        // Gone by hand: kept again, and named once.
        File.WriteAllBytes(deck, version);
        File.Delete(copy);
        root.Tools.PptxEdit(deck, Words, job);
        Assert.Equal(own, Bytes.Sha(copy));
        Assert.Equal(2, root.Tools.BackupRestore(job).Note!.Split(copy).Length);

        // The edit that does write over it says where it is.
        File.WriteAllBytes(deck, version);
        Assert.Contains(copy, root.Tools.PptxEdit(deck, Words, job).Note);
        Assert.Equal(2, Directory.GetFiles(Path.GetDirectoryName(copy)!, "*.pptx").Length);
        version[10] ^= 1; // another version of the same length (the time of the first entry)
        File.WriteAllBytes(deck, version);
        root.Tools.PptxEdit(deck, Words, job);
        Assert.Equal(3, Directory.GetFiles(Path.GetDirectoryName(copy)!, "*.pptx").Length);
    }

    // L1: a picture written anew can be larger than its file.
    [Fact]
    public void TheFinishedDeckIsHeldAgainstTheLimit()
    {
        string png = root.Folder.File("palette.png");
        var pixels = new byte[1000 * 2000];
        new Random(1).NextBytes(pixels);
        var palette = new System.Windows.Media.Imaging.BitmapPalette([.. Enumerable.Range(0, 16).Select(i => System.Windows.Media.Color.FromRgb((byte)(i * 16), (byte)(i * 7), (byte)(255 - i * 9)))]);
        var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
        encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(System.Windows.Media.Imaging.BitmapSource.Create(4000, 1000, 96, 96, System.Windows.Media.PixelFormats.Indexed4, palette, pixels, 2000)));
        using (var file = File.Create(png)) encoder.Save(file);
        root.Jobs.Limits = new() { Edited = new FileInfo(deck).Length + new FileInfo(png).Length };
        Assert.Contains("With this edit", Refusal(() => root.Tools.PptxEdit(deck, [new("insert_picture", 1, Picture: png)])));
        Assert.Equal(sha, Bytes.Sha(deck));
        Assert.Equal(deck, Beside(Path.GetDirectoryName(deck)!));
        Assert.Contains("With this edit", Refusal(() => PictureDeck.Make(root.Folder.File(@"새\새.pptx"), [new(png)], root.Path, new() { Edited = new FileInfo(png).Length })));
        root.Jobs.Limits = new();
        root.Tools.PptxEdit(deck, [new("insert_picture", 1, Picture: png)]);
    }

    // L2: the deck is another one when it is copied for PowerPoint; what PowerPoint opens is what was checked.
    [Fact]
    public void ADrawingChecksTheCopyPowerPointOpens()
    {
        int asked = 0; // (a broken check would come to PowerPoint's second question, which says on air)
        var limits = new DeckLimits { FreeSpace = _ => { File.WriteAllBytes(deck, [0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1, 1]); return long.MaxValue; } };
        string message = "";
        try { RenderTools.Render(new PowerPointHost(() => ++asked > 1), deck, null, limits); }
        catch (Exception ex) { message = ex.Message; }
        Assert.Contains("protected with a password", message);
    }

    // L5
    [Fact]
    public void ASecondFullCopyIsSaidToo()
    {
        string job = root.Tools.PptxEdit(deck, Words).Job;
        TestDecks.WithVideo(deck, 2 * Mb);
        string own = Bytes.Sha(deck), note = root.Tools.PptxEdit(deck, Words, job).Note!;
        string copy = Directory.GetFiles(root.Tools.Backups().Single().Folder, "*.pptx").Single(f => Bytes.Sha(f) == own);
        Assert.Contains("Somebody changed the deck between two edits", note);
        Assert.Contains(copy, note);
    }

    // L6: a copy no manifest names would lie there for 90 days, as large as the deck.
    [Fact]
    public void ACopyTheManifestCannotNameIsRemoved()
    {
        root.Jobs.DuringBackup = () => Directory.CreateDirectory(Path.Combine(Directory.GetDirectories(root.Jobs.BackupFolder).Single(), "manifest.json"));
        Refusal(() => root.Tools.PptxEdit(deck, Words));
        Assert.Empty(Directory.GetFiles(root.Jobs.BackupFolder, "*", SearchOption.AllDirectories));
        Assert.Equal(sha, Bytes.Sha(deck));
    }

    // L7, and the limit itself.
    [Fact]
    public void TwoGigabytesAreTakenAndAByteMoreIsNot()
    {
        var limits = new DeckLimits();
        limits.RefuseTooLarge("a.pptx", 2048 * Mb);
        limits.RefuseGrown("a.pptx", 2048 * Mb);
        Assert.Contains("over 2048 MB", Refusal(() => limits.RefuseGrown("a.pptx", 2048 * Mb + 1)));
        Assert.Contains("pptx_read still reads it", Refusal(() => limits.RefuseTooLarge("a.pptx", 2048 * Mb + 1)));
        Assert.DoesNotContain("pptx_read", Refusal(() => limits.RefuseTooLarge("a.ppt", 2048 * Mb + 1)));
    }

    [Fact]
    public void ABackupCopyThatChangesDuringTheRestoreIsNotPutBack()
    {
        string job = root.Tools.PptxEdit(deck, Words).Job, edited = Bytes.Sha(deck);
        string copy = Directory.GetFiles(root.Tools.Backups().Single().Folder, "*.pptx").Single();
        root.Jobs.DuringBackup = () =>
        {
            root.Jobs.DuringBackup = null;
            using var file = new FileStream(copy, FileMode.Open, FileAccess.Write);
            file.Position = 100;
            file.WriteByte(0xEE);
        };
        Assert.Contains("backup copy changed", Refusal(() => root.Tools.BackupRestore(job)));
        Assert.Equal(edited, Bytes.Sha(deck));
    }

    [Fact]
    public void AnotherDeckOfTheSameLengthIsNotTheBackup()
    {
        root.Tools.PptxEdit(deck, Words);
        string copy = Directory.GetFiles(root.Tools.Backups().Single().Folder, "*.pptx").Single();
        File.Copy(copy, deck, overwrite: true);
        Assert.True(root.Tools.Backups().Single().Files.Single().CurrentMatchesBackup);
        using (var file = new FileStream(deck, FileMode.Open, FileAccess.Write)) file.WriteByte(0xEE);
        Assert.False(root.Tools.Backups().Single().Files.Single().CurrentMatchesBackup);
    }

    [Fact]
    public void ThePicturesFolderGoesWhenThereIsNoRoom()
    {
        string? folder = null;
        root.Jobs.Limits = new() { FreeSpace = path => { folder = Path.GetDirectoryName(path); return 0; } };
        Assert.Contains("the next picture needs", Refusal(() => new WebTools(root.Root, root.Jobs).PptxPictures(deck)));
        Assert.False(Directory.Exists(folder));
        Assert.Contains("pictures-", folder);
    }

    // Another program (a virus scanner, a cloud client) reads the new temp file for a moment.
    private sealed class HeldForAMoment(string folder, int milliseconds) : IShrinkRefit
    {
        public IReadOnlyList<ShrinkFit> Refit(string deckCopy, IReadOnlyList<ShrinkTarget> shapes)
        {
            var held = new FileStream(Directory.GetFiles(folder, "*.tmp").Single(), FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            _ = Task.Delay(milliseconds).ContinueWith(_ => held.Dispose(), TaskScheduler.Default);
            return [.. shapes.Select(s => new ShrinkFit(s.Slide, s.ShapeId, 80000, 10000))];
        }
    }

    [Fact]
    public void ATempFileHeldForAMomentIsWaitedFor()
    {
        root.Refit = new HeldForAMoment(Path.GetDirectoryName(deck)!, 300);
        Assert.Equal("새 글", root.Tools.PptxEdit(deck, [new("set_text", 1, 2, Text("새 글"))]).Slides[0].Shapes[0].Paragraphs[0]);
        string before = Bytes.Sha(deck);
        root.Refit = new HeldForAMoment(Path.GetDirectoryName(deck)!, 6000); // longer than it waits: refused, nothing changed
        Assert.Contains("used by another process", Refusal(() => root.Tools.PptxEdit(deck, [new("set_text", 1, 2, Text("둘"))])));
        Assert.Equal(before, Bytes.Sha(deck));
        Assert.Equal(deck, Beside(Path.GetDirectoryName(deck)!));
    }
}
