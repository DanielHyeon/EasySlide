using System.Linq;
using System.Threading.Tasks;
using Axicultus.Wpf.Settings;
using Axicultus.Wpf.Shell;
using FluentAssertions;
using Xunit;

namespace Axicultus.Wpf.Tests.Shell;

// a065: long text flows over more slides as it does in FrmMain (gfSlides.BuildSlides, GetOneScreen), never squeezed
// onto one: info-screen and Word rows, and songs that came without a layout.
public partial class MainViewModelTests
{
    private static readonly string LongParagraph = string.Join("\n", Enumerable.Range(1, 60).Select(i => $"줄 {i}"));

    [Fact]
    public async Task Paging_ALongInfoScreenRowFlowsOverSlides_ABlankLineEndsAScreen_AndTheOutputHasTheSamePages()
    {
        using var temp = TempSettingsFolder.Create();
        var settings = temp.CreateSettings();
        using var sut = CreateSut(settings: settings, seedSampleQueue: false);

        sut.AddTextItem(LongParagraph + "\n\n아멘").Should().NotBeNull();

        sut.PreviewLyricsPages.Count.Should().BeGreaterThan(2, "60 lines do not fit one slide");
        sut.PreviewLyricsPages[^1].BodyText.Should().Be("아멘", "a blank line ends a screen");
        await sut.PreviewToLiveCommand.ExecuteAsync(null);
        sut.OutputLyricsPages.Count.Should().Be(sut.PreviewLyricsPages.Count);
        sut.Session.Current.CurrentItemBodyText.Should().Be(sut.PreviewLyricsPages[0].BodyText);
        await sut.NextOutputSlideCommand.ExecuteAsync(null);
        sut.Session.Current.CurrentItemBodyText.Should().Be(sut.PreviewLyricsPages[1].BodyText);
    }

    [Fact]
    public void Paging_AShortInfoScreenRowIsSplitOnlyAtItsBlankLine()
    {
        using var sut = CreateSut(seedSampleQueue: false);

        sut.AddTextItem("광고 1\n\n광고 2").Should().NotBeNull();

        sut.PreviewLyricsPages.Select(page => page.BodyText).Should().Equal("광고 1", "광고 2");
    }

    [Fact]
    public void Paging_AWordRowOfAWorshipListFlowsOverSlides()
    {
        using var sut = CreateSut(seedSampleQueue: false);
        var word = new LiveQueueItem(@"esw:W:C:\docs\sermon.docx", "sermon", LiveItemKinds.Notice) { Lyrics = LongParagraph };
        sut.LoadQueue([word]);
        sut.SelectedItem = word;

        sut.PreviewLyricsPages.Count.Should().BeGreaterThan(1);
        string.Join("\n", sut.PreviewLyricsPages.Select(page => page.BodyText)).Should().Be(LongParagraph, "no line is lost");
    }

    [Fact]
    public void Paging_FitTextFileParagraphsKeepsOnlyATextFileParagraphWhole()
    {
        // gfSlides.FitWholeLyricPage: the switch is for type T; an info screen flows over as lyrics do.
        using var sut = CreateSut(seedSampleQueue: false);

        sut.AddTextFileItem("creed.txt", LongParagraph);
        sut.PreviewLyricsPages.Should().HaveCount(1);
        sut.AddTextItem(LongParagraph);
        sut.PreviewLyricsPages.Count.Should().BeGreaterThan(1);
    }

    [Fact]
    public void Paging_WithAutoTextOverflowOffAnInfoScreenRowKeepsOneScreenPerBlock()
    {
        using var temp = TempSettingsFolder.Create();
        var settings = temp.CreateSettings();
        settings.Set(AxicultusSettingKeys.AutoTextOverflow, false).Succeeded.Should().BeTrue();
        using var sut = CreateSut(settings: settings, seedSampleQueue: false);

        sut.AddTextItem(LongParagraph + "\n\n아멘");

        sut.PreviewLyricsPages.Select(page => page.BodyText).Should().Equal(LongParagraph, "아멘");
    }

    [Fact]
    public async Task Paging_ASongWithoutALayoutFlowsOverSlides_AndIsDrawnByTheLayoutItWasPagedBy()
    {
        // A list saved before rows kept their layout reloads its songs without one (WorshipListStore).
        using var sut = CreateSut(seedSampleQueue: false);
        var song = new LiveQueueItem("song:old", "옛 곡", LiveItemKinds.Song) { Lyrics = "[1]\n" + LongParagraph };
        sut.LoadQueue([song]);
        sut.SelectedItem = song;

        sut.PreviewLyricsPages.Count.Should().BeGreaterThan(1);
        await sut.PreviewToLiveCommand.ExecuteAsync(null);
        sut.OutputLyricsPages.Count.Should().Be(sut.PreviewLyricsPages.Count);
        sut.Session.Current.CurrentItemBodyText.Should().Be(sut.PreviewLyricsPages[0].BodyText);
        sut.ProjectLyricsPage(song, 0).SongLayout.Should().NotBeNull("the page is drawn by the layout it was cut by");
    }

    [Fact]
    public void Paging_WithAutoTextOverflowOffASongWithoutALayoutKeepsOneScreenPerVerse()
    {
        using var temp = TempSettingsFolder.Create();
        var settings = temp.CreateSettings();
        settings.Set(AxicultusSettingKeys.AutoTextOverflow, false).Succeeded.Should().BeTrue();
        using var sut = CreateSut(settings: settings, seedSampleQueue: false);
        var song = new LiveQueueItem("song:old", "옛 곡", LiveItemKinds.Song) { Lyrics = "[1]\n" + LongParagraph };
        sut.LoadQueue([song]);
        sut.SelectedItem = song;

        sut.PreviewLyricsPages.Should().HaveCount(1);
    }

    [Fact]
    public void Paging_TheLeftPreviewAndTheOrderRowGiveTheSameSlides()
    {
        using var sut = CreateSut(seedSampleQueue: false);
        string text = LongParagraph + "\n\n아멘";

        sut.PreviewInfoScreenSource(new InfoScreenSelection("Notice", text, new NoticeOptions()));
        var previewed = sut.PreviewLyricsPages.Select(page => page.BodyText).ToList();
        sut.AddTextItem(text, new NoticeOptions());
        sut.ShowWorshipSelectionPreview();

        previewed.Count.Should().BeGreaterThan(2);
        sut.PreviewLyricsPages.Select(page => page.BodyText).Should().Equal(previewed);
    }
}
