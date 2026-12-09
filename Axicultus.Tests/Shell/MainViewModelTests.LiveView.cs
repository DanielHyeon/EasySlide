using System.Threading.Tasks;
using Axicultus.Wpf.Controls;
using Axicultus.Wpf.Shell;
using FluentAssertions;
using Xunit;

namespace Axicultus.Wpf.Tests.Shell;

// a065 (a062 in the WinForms app): the live view's rules in the main window's view model.
public partial class MainViewModelTests
{
    private const string ThreePages = "[1]\n하나\n[2]\n둘\n[3]\n셋";

    [Fact]
    public async Task LiveView_AFormatChangeOfTheOutputRowReachesTheShowOnItsPage()
    {
        var session = new LiveSessionService();
        var sut = CreateSut(seedSampleQueue: false, liveSession: session);
        var row = new LiveQueueItem("song:1", "곡 A", LiveItemKinds.Song) { Lyrics = ThreePages };
        sut.LoadQueue([row, new LiveQueueItem("song:2", "곡 B", LiveItemKinds.Song) { Lyrics = ThreePages }]);
        sut.SelectedItem = row;
        sut.GoLiveCommand.Execute(null);
        await sut.NextOutputSlideCommand.ExecuteAsync(null);
        await sut.NextOutputSlideCommand.ExecuteAsync(null);
        session.Current.CurrentLyricsPageIndex.Should().Be(2);

        sut.SelectedItem = sut.Queue[0];
        sut.SetSelectedItemFontSize("72"); // 72 pt = 96 px

        session.Current.OverrideFontSizePx.Should().Be(96, "the output row's own format reaches the show at once");
        session.Current.CurrentLyricsPageIndex.Should().Be(2, "on the page it was on");
        sut.OutputItem!.Title.Should().Be("곡 A");
    }

    [Fact]
    public void LiveView_TheSameSongOnAnotherRowHasAFormatOfItsOwn()
    {
        var session = new LiveSessionService();
        var sut = CreateSut(seedSampleQueue: false, liveSession: session);
        var live = new LiveQueueItem("song:1", "곡 A", LiveItemKinds.Song) { Lyrics = ThreePages };
        var again = new LiveQueueItem("song:1", "곡 A", LiveItemKinds.Song) { Lyrics = ThreePages };
        sut.LoadQueue([live, again]);
        sut.SelectedItem = live;
        sut.GoLiveCommand.Execute(null);
        var before = session.Current.OverrideFontSizePx;

        sut.SelectedItem = sut.Queue[1];
        sut.SetSelectedItemFontSize("72");

        session.Current.OverrideFontSizePx.Should().Be(before, "another row of the same song is not the output's row");
    }
}
