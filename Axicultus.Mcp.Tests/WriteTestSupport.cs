using System.Text.Json;
using Axicultus.Module;

namespace Axicultus.Mcp.Tests;

/// <summary>
/// An isolated working folder for the writing tools: a recipe (01.주일예배) whose editableFiles the test sets, the tools,
/// and an on-air mark of the test's own name, so a test never meets a real app's mark on this PC.
/// </summary>
public sealed class WriteRoot : IDisposable
{
    public TempFolder Folder { get; } = new();
    public string MarkName { get; } = @"Local\Axicultus.ShowOnAir.test-" + Guid.NewGuid().ToString("N");
    public DataRoot Root { get; }
    public JobStore Jobs { get; }
    public WriteTools Tools { get; }
    public ReadTools Reader { get; }
    public IShrinkRefit Refit { get; set; } = new ShrinkRefitUnavailable();

    public WriteRoot(IShrinkRefit? refit = null)
    {
        if (refit is not null) Refit = refit;
        Root = new DataRoot(Folder.Path);
        Jobs = new JobStore(Root, () => OnAirMark.Exists(MarkName));
        Tools = new WriteTools(Root, Jobs, new RefitProxy(this));
        Reader = new ReadTools(Root);
    }

    public string Path => Folder.Path;
    public string Mcp => System.IO.Path.Combine(Folder.Path, @"Admin\Mcp");

    public IDisposable OnAir() => OnAirMark.Hold(MarkName);

    /// <summary>The recipe of 01.주일예배, listing these files as editable.</summary>
    public void Recipe(params string[] editable) => Folder.File(@"Admin\Mcp\recipes\01.주일예배.json",
        JsonSerializer.Serialize(new { tablesContaining = new[] { "성 경 봉 독" }, editableFiles = editable }));

    public string List(params ServiceListEntry[] rows)
    {
        string path = Folder.File(@"Admin\WorshipLists\Json\01.주일예배.json");
        File.Delete(path);
        new ServiceListDocument(2, "7bc46510be87", "21=0>22=0>", "notes", rows).SaveNew(path);
        return path;
    }

    /// <summary>Runs <paramref name="act"/> while a writing tool of this server holds <paramref name="file"/>.</summary>
    public async Task WhileHeld(string file, Action act)
    {
        using var held = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        var first = Task.Factory.StartNew(() => Jobs.Run("text_write", null, file, () =>
        {
            Jobs.HoldFile(file);
            held.Set();
            release.Wait();
            return 0;
        }), TaskCreationOptions.LongRunning);
        try
        {
            Xunit.Assert.True(held.Wait(TimeSpan.FromSeconds(30)));
            act();
        }
        finally
        {
            release.Set();
            await first;
        }
    }

    public void Dispose() => Folder.Dispose();

    // The tools keep the instance they were built with; a test may swap the refit afterwards.
    private sealed class RefitProxy(WriteRoot owner) : IShrinkRefit
    {
        public IReadOnlyList<ShrinkFit> Refit(string deckCopy, IReadOnlyList<ShrinkTarget> shapes) => owner.Refit.Refit(deckCopy, shapes);
    }
}

/// <summary>A refit that records what it was given and answers with fixed values: the shrink for a shrink-on-overflow box,
/// <see cref="Box"/> for a box that resizes to its text.</summary>
public sealed class FakeRefit(int? fontScale, int? lineSpaceReduction) : IShrinkRefit
{
    public List<(byte[] Deck, IReadOnlyList<ShrinkTarget> Shapes)> Calls { get; } = [];
    public ShapeBox Box { get; init; } = new(457200, 500000, 8000000, 1234567);

    public IReadOnlyList<ShrinkFit> Refit(string deckCopy, IReadOnlyList<ShrinkTarget> shapes)
    {
        Calls.Add((File.ReadAllBytes(deckCopy), shapes));
        return shapes.Select(s => s.Autofit == "spAutoFit"
            ? new ShrinkFit(s.Slide, s.ShapeId, null, null, Box)
            : new ShrinkFit(s.Slide, s.ShapeId, fontScale, lineSpaceReduction)).ToList();
    }
}

public static class Bytes
{
    public static string Sha(string path) => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(path)));
}
