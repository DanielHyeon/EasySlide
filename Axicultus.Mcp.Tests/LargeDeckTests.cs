using System.Text.Json;
using ModelContextProtocol;
using Xunit;

namespace Axicultus.Mcp.Tests;

/// <summary>A deck is worked on as a file (the user's decision of 2026-12-25: 64 MB is no limit for a deck). Here with small decks and
/// small limits; <see cref="LargeDeckSlowTests"/> does it with real sizes.</summary>
public sealed class LargeDeckTests : IDisposable
{
    private const long Kb = 1024, Mb = 1024 * Kb, Margin = 500 * Mb;
    private static readonly PptxOperation[] Words = [new("set_text", 3, 2, JsonSerializer.Deserialize<JsonElement[]>("[\"새 글\"]"))];
    private static readonly PptxOperation[] Shrinks = [new("set_text", 1, 2, JsonSerializer.Deserialize<JsonElement[]>("[\"새 글\"]"))]; // a box PowerPoint fits again

    private readonly WriteRoot root = new(new FakeRefit(80000, 10000));
    private readonly string deck;
    private readonly long size;
    private readonly string sha;

    public LargeDeckTests()
    {
        deck = TestDecks.WithVideo(root.Folder.File(@"주일예배\큰 PPT.pptx"), 3 * Mb);
        (size, sha) = (new FileInfo(deck).Length, Bytes.Sha(deck));
        root.Recipe(deck);
        root.Jobs.Limits = new() { Large = Mb };
    }

    public void Dispose() => root.Dispose();

    private string BackupFolder => Path.Combine(root.Mcp, "backup");
    private string[] Kept => Directory.Exists(BackupFolder) ? Directory.GetFiles(BackupFolder, "*", SearchOption.AllDirectories) : [];

    // The refusal's words; the deck is as it was, nothing lies beside it and the backup has no file.
    private string Refused(PptxOperation[] operations, string? job = null)
    {
        string[] kept = Kept;
        string before = Bytes.Sha(deck), message = Assert.Throws<McpException>(() => root.Tools.PptxEdit(deck, operations, job)).Message;
        Assert.Equal(before, Bytes.Sha(deck));
        Assert.Equal([deck], Directory.GetFiles(Path.GetDirectoryName(deck)!));
        Assert.Equal(kept, Kept);
        return message;
    }

    [Fact]
    public void TheFirstEditOfALargeDeckSaysWhereItsFullCopyIs()
    {
        string video = TestDecks.VideoSha(deck);
        var edited = root.Tools.PptxEdit(deck, Words);
        Assert.Contains(BackupFolder, edited.Note);
        Assert.Contains("90 days", edited.Note);
        Assert.Contains($"job {edited.Job}", edited.Note);
        Assert.Equal("새 글", edited.Slides[2].Shapes[0].Paragraphs[0]);
        Assert.Equal(video, TestDecks.VideoSha(deck));
        Assert.Equal([deck], Directory.GetFiles(Path.GetDirectoryName(deck)!));
        Assert.Equal(sha, Bytes.Sha(Kept.Single(f => f.EndsWith(".pptx", StringComparison.Ordinal))));

        Assert.Null(root.Tools.PptxEdit(deck, Shrinks, edited.Job).Note); // no second copy
        Assert.Equal(2, Kept.Length); // the copy and the manifest
        string last = Bytes.Sha(deck);
        string undo = root.Tools.BackupRestore(edited.Job).BackupOfCurrent!;
        Assert.Equal(sha, Bytes.Sha(deck));
        root.Tools.BackupRestore(undo);
        Assert.Equal(last, Bytes.Sha(deck));

        root.Jobs.Limits = new();
        Assert.Null(root.Tools.PptxEdit(deck, Words).Note);
    }

    // Reading, listing and restoring take blocks of the deck, never the deck.
    [Fact]
    public void NoToolReadsAWholeDeckIntoMemory()
    {
        string large = TestDecks.WithVideo(root.Folder.File(@"주일예배\더 큰 PPT.pptx"), 40 * Mb);
        root.Recipe(large);
        long Taken(Action act)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            act();
            return GC.GetAllocatedBytesForCurrentThread() - before;
        }
        Assert.InRange(Taken(() => root.Reader.PptxRead(large)), 1, 20 * Mb);
        Assert.InRange(Taken(() => new WebTools(root.Root, root.Jobs).PptxPictures(large)), 1, 20 * Mb);
        string job = root.Tools.PptxEdit(large, [new("move_slide", 1, To: 2)]).Job;
        Assert.InRange(Taken(() => root.Tools.Backups()), 1, 20 * Mb);
        Assert.InRange(Taken(() => root.Tools.BackupRestore(job)), 1, 20 * Mb);

        // An edit holds what lies behind a changed part once while it writes the package, and no copy of the deck besides.
        string photo = TestPictures.Write(root.Folder.File("사진.png"), 40, 20, jpeg: false);
        var pictures = root.Tools.PptxEdit(large, [new("insert_picture", 1, Picture: photo)]);
        uint shape = pictures.Slides[0].Pictures![^1].ShapeId;
        foreach (var operation in new PptxOperation[]
                 {
                     new("insert_picture", 1, Picture: photo), new("picture_slide", After: 1, Picture: photo, Caption: "설명"),
                     new("replace_picture", 1, shape, Picture: photo), new("move_picture", 1, shape, Box: new(0, 0, 360000, 360000)), new("remove_picture", 1, shape)
                 })
            Assert.InRange(Taken(() => root.Tools.PptxEdit(large, [operation], pictures.Job)), 40 * Mb, 60 * Mb);
    }

    [Fact]
    public void ADeckOverTheLimitIsReadButNotEditedOrDrawn()
    {
        root.Jobs.Limits = new() { Edited = 3 * Mb };
        string message = Refused(Words);
        Assert.Contains("a deck over 3 MB is not edited or drawn here, because that takes about the deck's size in memory", message);
        Assert.Contains("is 4 MB", message);
        Assert.Equal(3, root.Reader.PptxRead(deck).Slides.Count);
        Assert.Contains("a deck over 3 MB", Assert.Throws<McpException>(() => RenderTools.Render(new PowerPointHost(() => false), deck, null, root.Jobs.Limits)).Message);

        // The pictures count: together they pass the limit, the deck alone does not. A picture that is not there is refused as before.
        string photo = TestPictures.Write(root.Folder.File("noise.png"), 700, 700, jpeg: false, noise: true);
        root.Jobs.Limits = new() { Edited = 4 * Mb };
        Assert.Contains("With the pictures the deck would be", Refused([new("insert_picture", 1, Picture: photo)]));
        Assert.Contains("With the pictures the deck would be", Refused([new("picture_slide", After: 1, Picture: photo)]));
        root.Tools.PptxEdit(deck, Words);
        Assert.Contains("There is no file", Refused([new("insert_picture", 1, Picture: photo + "x")]));
        Assert.Contains("network", Refused([new("insert_picture", 1, Picture: @"\\server\share\x.png")]));
    }

    // One picture has its own limit, however large the deck may be.
    [Fact]
    public void APictureOver64MbIsRefusedByEveryToolThatTakesOne()
    {
        string photo = TestPictures.Write(root.Folder.File("사진.jpg"), 40, 20);
        using (var file = new FileStream(photo, FileMode.Open)) file.SetLength(DataRoot.InflateLimit + 1);
        const string reason = "is larger than 64 MB; it is not put into a deck";
        Assert.Contains(reason, Refused([new("insert_picture", 1, Picture: photo)]));
        Assert.Contains(reason, Refused([new("picture_slide", After: 1, Picture: photo)]));
        Assert.Contains(reason, Assert.Throws<McpException>(() => PictureDeck.Make(root.Folder.File("새.pptx"), [new(photo)], root.Folder.Path)).Message);
    }

    // The temp file beside the deck and, for the first edit in a job, the backup: added up, as both are on one drive here.
    [Fact]
    public void AnEditNeedsRoomForItsFilesAndTheMargin()
    {
        void Free(long bytes) => root.Jobs.Limits = new() { Large = Mb, FreeSpace = _ => bytes };
        Free(2 * size + Margin - 1);
        string message = Refused(Words);
        Assert.Contains("this edit needs 507 MB", message);
        Assert.Contains(BackupFolder, message);
        Assert.Contains("make room first. Nothing was changed.", message);
        Assert.False(Directory.Exists(BackupFolder));
        Free(2 * size + Margin);
        string job = root.Tools.PptxEdit(deck, Words).Job;

        Free(new FileInfo(deck).Length + Margin);
        root.Tools.PptxEdit(deck, Words, job); // no copy more in this job
        Assert.Contains("free", Refused(Words)); // another job makes one
        Free(new FileInfo(deck).Length + Margin - 1);
        Assert.Contains("free", Refused(Words, job));
    }

    [Fact]
    public void ARefitNeedsRoomInTheTempFolderTwice()
    {
        root.Jobs.Limits = new() { Large = Mb, FreeSpace = path => path == PptxEditor.RefitRoot ? 2 * size + Margin - 2 * Mb : long.MaxValue };
        Assert.Contains("the refit by PowerPoint needs", Refused(Shrinks));
        root.Tools.PptxEdit(deck, Words); // no refit
    }

    [Fact]
    public void ADrawingAndTheTakenOutPicturesNeedRoomInTheTempFolder()
    {
        root.Jobs.Limits = new() { Large = Mb, FreeSpace = _ => size + Margin - 1 };
        Assert.Contains("the copy PowerPoint draws needs", Assert.Throws<McpException>(() => RenderTools.Render(new PowerPointHost(() => false), deck, null, root.Jobs.Limits)).Message);
        root.Jobs.Limits = new() { Large = Mb, FreeSpace = _ => Margin };
        Assert.Contains("the next picture needs", Assert.Throws<McpException>(() => new WebTools(root.Root, root.Jobs).PptxPictures(deck)).Message);
    }

    // The operator's own state between two edits of the job is copied too; that copy is not known before the edit.
    [Fact]
    public void ACopyOfAStateBetweenTwoEditsNeedsRoomToo()
    {
        string job = root.Tools.PptxEdit(deck, Words).Job;
        TestDecks.WithVideo(deck, 2 * Mb);
        root.Jobs.Limits = new() { Large = Mb, FreeSpace = path => path.StartsWith(root.Mcp, StringComparison.Ordinal) ? 0 : long.MaxValue };
        Assert.Contains("the backup needs", Refused(Words, job));
    }

    [Fact]
    public void ARestoreOfLargeFilesNeedsRoomAndOneOfSmallFilesDoesNotAsk()
    {
        string job = root.Tools.PptxEdit(deck, Words).Job, edited = Bytes.Sha(deck);
        root.Jobs.Limits = new() { Large = Mb, FreeSpace = _ => 2 * size + Margin - Mb };
        Assert.Contains("this restore needs", Assert.Throws<McpException>(() => root.Tools.BackupRestore(job)).Message);
        Assert.Equal(edited, Bytes.Sha(deck));
        Assert.Single(root.Tools.Backups());
        root.Jobs.Limits = new() { FreeSpace = _ => 0 };
        root.Tools.BackupRestore(job);
        Assert.Equal(sha, Bytes.Sha(deck));
    }

    // Half a copy of a large deck would keep a full drive full for 90 days.
    [Fact]
    public void ABackupThatFailsHalfWayLeavesNoCopyAndTheDeckAsItWas()
    {
        int blocks = 0;
        root.Jobs.DuringBackup = () =>
        {
            if (++blocks < 2) return;
            Assert.Equal(2 * Mb, new FileInfo(Assert.Single(Kept)).Length);
            throw new IOException("disk full (test)");
        };
        Assert.Contains("disk full", Refused(Words));
        Assert.Equal(2, blocks);
        Assert.Empty(root.Tools.Backups());
    }

    [Fact]
    public void ADeckChangedWhileItIsBackedUpIsKeptAndNoCopyStays()
    {
        root.Jobs.DuringBackup = () =>
        {
            root.Jobs.DuringBackup = null;
            using var other = new FileStream(deck, FileMode.Open, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);
            other.Position = size - 1;
            other.WriteByte(0xEE);
        };
        Assert.Contains("changed by another program during the edit", Assert.Throws<McpException>(() => root.Tools.PptxEdit(deck, Words)).Message);
        Assert.Equal(0xEE, File.ReadAllBytes(deck)[^1]);
        Assert.Empty(Kept);
        Assert.Equal([deck], Directory.GetFiles(Path.GetDirectoryName(deck)!));
    }

    private sealed class NoMemory : IShrinkRefit
    {
        public IReadOnlyList<ShrinkFit> Refit(string deckCopy, IReadOnlyList<ShrinkTarget> shapes) => throw new OutOfMemoryException();
    }

    [Fact]
    public void WhenTheMemoryRunsOutTheAnswerSaysSo()
    {
        root.Refit = new NoMemory();
        string message = Refused(Shrinks);
        Assert.Contains("was not changed", message);
        Assert.Contains("too large for the memory of this PC", message);
        Assert.Contains("too large for the memory of this PC", Assert.Throws<McpException>(() => ReadTools.Answer<int>("'x'", () => throw new OutOfMemoryException())).Message);
    }

    [Fact]
    public void OnAirALargeDeckIsNotTouched()
    {
        using (root.OnAir()) Assert.Contains("on air", Refused(Words));
        Assert.Contains("on air", Assert.Throws<McpException>(() => RenderTools.Render(new PowerPointHost(() => true), deck, null, root.Jobs.Limits)).Message);
    }
}

/// <summary>Real sizes: about a minute and 1.5 GB in the temp folder. Alone, because it measures the memory of the process.
/// Left out with --filter "Category!=Slow".</summary>
[Collection(Name)]
[Trait("Category", "Slow")]
public sealed class LargeDeckSlowTests
{
    public const string Name = "large decks";
    private const long Mb = 1024 * 1024;

    [CollectionDefinition(Name, DisableParallelization = true)]
    public sealed class Collection;

    // FakeRefit keeps the decks it was given.
    private sealed class KeepsNothing : IShrinkRefit
    {
        public IReadOnlyList<ShrinkFit> Refit(string deckCopy, IReadOnlyList<ShrinkTarget> shapes) => [.. shapes.Select(s => new ShrinkFit(s.Slide, s.ShapeId, 80000, 10000))];
    }

    [Theory]
    [InlineData(70)]
    [InlineData(310)]
    public void ALargeDeckIsReadEditedAndRestoredAsAFile(int megabytes)
    {
        using var root = new WriteRoot(new KeepsNothing());
        string deck = TestDecks.WithVideo(root.Folder.File("큰 PPT.pptx"), megabytes * Mb), video = TestDecks.VideoSha(deck);
        root.Recipe(deck);
        string Sha() => JobStore.ShaOf(deck);
        string first = Sha(), photo = TestPictures.Write(root.Folder.File("사진.jpg"), 800, 400);

        // The most the process held on its heap while a tool ran, garbage counted, less what it held before.
        long Peak(Action act)
        {
            long before = GC.GetTotalMemory(forceFullCollection: true), highest = before;
            bool done = false;
            var watch = new Thread(() => { while (!Volatile.Read(ref done)) { highest = Math.Max(highest, GC.GetTotalMemory(false)); Thread.Sleep(5); } });
            watch.Start();
            try { act(); }
            finally { Volatile.Write(ref done, true); watch.Join(); }
            return highest - before;
        }
        string job = "";
        long half = megabytes * Mb / 2, most = megabytes * Mb * 3 / 2;
        Assert.InRange(Peak(() => Assert.Equal(3, root.Reader.PptxRead(deck).Slides.Count)), 0, half);
        Assert.InRange(Peak(() => new WebTools(root.Root, root.Jobs).PptxPictures(deck)), 0, half);
        Assert.InRange(Peak(() => job = root.Tools.PptxEdit(deck, [new("set_text", 1, 2, JsonSerializer.Deserialize<JsonElement[]>("[\"새 글\"]"))]).Job), 0, most); // with a refit
        Assert.InRange(Peak(() => root.Tools.PptxEdit(deck, [new("insert_picture", 1, Picture: photo), new("duplicate_slide", 2, After: 2)], job)), 0, most);
        Assert.Equal(4, PptxReader.Read(deck).Slides.Count);
        Assert.Equal(video, TestDecks.VideoSha(deck));
        string last = Sha(), undo = "";
        Assert.InRange(Peak(() => Assert.False(root.Tools.Backups().Single().Files.Single().CurrentMatchesBackup)), 0, half);
        Assert.InRange(Peak(() => undo = root.Tools.BackupRestore(job).BackupOfCurrent!), 0, half);
        Assert.Equal(first, Sha());
        root.Tools.BackupRestore(undo);
        Assert.Equal(last, Sha());
        // PowerPoint is not asked: the room for its copy is looked at after the size, and there is none.
        Assert.Contains("the copy PowerPoint draws needs", Assert.Throws<McpException>(() => RenderTools.Render(new PowerPointHost(() => false), deck, null, new() { FreeSpace = _ => 0 })).Message);
    }
}
