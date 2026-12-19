using System;
using System.IO;
using System.Linq;
using Axicultus.Module;
using OfficeLib;
using Xunit;

namespace Axicultus.Tests;

/// <summary>a092: the slide pictures are kept across restarts, with their verse markers.</summary>
public sealed class SlideImageCacheTests : IDisposable
{
    private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory();
    private string Name(string file) => Path.Combine(_directory.FullName, file);
    public void Dispose() => _directory.Delete(recursive: true);

    private string Deck(string name)
    {
        File.WriteAllText(Name(name), name);
        return Name(name);
    }

    private static void Export(string prefix, string deck, params int[] markers)
    {
        for (int slide = 1; slide <= markers.Length; slide++) File.WriteAllText(SlideImageManifest.ImagePath(prefix, slide), "picture " + slide);
        SlideImageManifest.Commit(prefix, SlideImageManifest.ReadSource(deck), markers.Length, markers);
    }

    [Fact]
    public void PicturesOfAnEarlierSessionGiveTheirVerseMarkersWithoutPowerPoint()
    {
        string deck = Deck("song.pptx"), prefix = Name("~PREPPPreview$song$0a$");
        Export(prefix, deck, -1, 1, 0, 100, 12);
        var wrapper = new PowerPoint(); // (not attached)
        var song = new SongSettingsBase();

        Assert.True(wrapper.IsBuildedFileCheck(deck, prefix, ref song.TotalSlides, ref song.Slide));
        Assert.True(wrapper.LoadVerses(deck, 9, 1000, ref song.SongVerses, ref song.Slide, [], allowOpen: false));
        Assert.Equal([-1, 1, 0, 100, 12], Enumerable.Range(1, 5).Select(slide => song.Slide[slide, 0]));
        Assert.Equal((3, 2), (song.SongVerses[0], song.SongVerses[1]));

        File.AppendAllText(deck, "edited");
        Assert.False(wrapper.IsBuildedFileCheck(deck, prefix, ref song.TotalSlides, ref song.Slide));
    }

    [Fact]
    public void TheOutputPicturesAreCopiedFromACompletePreview()
    {
        string deck = Deck("sermon.pptx"), preview = Name("~PREPPPreview$sermon$0b$"), output = Name("~OUTPPPreview$sermon$0b$");
        Export(preview, deck, -1, 2);

        PowerPoint.CopyPreviewImages(deck, preview, output);
        Assert.True(SlideImageManifest.TryMatch(output, deck, out int slides));
        Assert.Equal(2, slides);
        Assert.Equal("picture 2", File.ReadAllText(SlideImageManifest.ImagePath(output, 2)));
        Assert.True(SlideImageManifest.TryReadMarkers(output, slides, out _, out int[] markers));
        Assert.Equal([-1, 2], markers);

        File.AppendAllText(deck, "edited");
        SlideImageManifest.Invalidate(output);
        PowerPoint.CopyPreviewImages(deck, preview, output);
        Assert.False(SlideImageManifest.TryMatch(output, deck, out _));
    }

    [Fact]
    public void PruneRemovesOnlyTheSetsNotUsedForThirtyDays()
    {
        string deck = Deck("hymn.pptx"), old = Name("~PREPPPreview$a $ b$0c$"), used = Name("~OUTPPPreview$hymn$0d$");
        Export(old, deck, 1, 2);
        Export(used, deck, 1, 2);
        string other = Name("~PREPPPreview-notes.jpg");
        File.WriteAllText(other, "not ours");
        var now = DateTime.UtcNow;
        foreach (var file in _directory.GetFiles()) file.LastWriteTimeUtc = now.AddDays(-40);
        SlideImageManifest.MarkUsed(used, now);

        Assert.Equal(3, SlideImageManifest.Prune(_directory.FullName, now));
        Assert.False(File.Exists(SlideImageManifest.ImagePath(old, 1)));
        Assert.True(File.Exists(SlideImageManifest.ImagePath(used, 1)));
        Assert.True(File.Exists(other));
        Assert.Equal(0, SlideImageManifest.Prune(Name("missing"), now));
    }

    [Fact]
    public void OnlyAZipPresentationIsExportedAhead()
    {
        File.WriteAllBytes(Name("plain.pptx"), [(byte)'P', (byte)'K', 3, 4]);
        File.WriteAllBytes(Name("password.pptx"), [0xD0, 0xCF, 0x11, 0xE0]);
        Assert.True(SlideImageManifest.IsZipFile(Name("plain.pptx")));
        Assert.False(SlideImageManifest.IsZipFile(Name("password.pptx")));
        Assert.False(SlideImageManifest.IsZipFile(Name("missing.pptx")));
    }
}
