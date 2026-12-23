using System.Threading.Tasks;
using Axicultus.Wpf.Data;
using Axicultus.Wpf.Settings;
using Axicultus.Wpf.Shell;
using FluentAssertions;
using Xunit;

namespace Axicultus.Wpf.Tests.Shell;

// The rotation's timer sends the rows of the order, whatever the preview shows.
public partial class MainViewModelTests
{
    private static LiveQueueItem OneVerse(string id, string text) => new(id, id, LiveItemKinds.Song) { Lyrics = text };

    private static MainViewModel RotatingShow(AutoRotateMode mode, params LiveQueueItem[] rows)
    {
        var settings = TempSettingsFolder.CreateDetachedSettings();
        settings.Set(AxicultusSettingKeys.AdvanceNextItem, true).Succeeded.Should().BeTrue();
        settings.Set(AxicultusSettingKeys.AutoRotateMode, mode).Succeeded.Should().BeTrue();
        var sut = CreateSut(settings: settings, seedSampleQueue: false);
        sut.LoadQueue(rows);
        sut.OpenOutputCommand.Execute(null);
        return sut;
    }

    [Theory]
    [InlineData(AutoRotateMode.Group)]
    [InlineData(AutoRotateMode.GroupRepeat)]
    public async Task AutoRotation_SendsTheNextRow_NotTheLibrarySongInThePreview(AutoRotateMode mode)
    {
        using var sut = RotatingShow(mode, OneVerse("a", "row a"), OneVerse("b", "row b"));
        sut.SelectedItem = sut.Queue[0];
        await sut.GoLiveCommand.ExecuteAsync(null);
        sut.SelectedItem.Should().BeSameAs(sut.Queue[1], "the selection moves on after a send");
        sut.PreviewLibrarySong(new SongSummary(9, "library song", "", 1, 0, "", "", "library words"));

        sut.AdvanceAutoRotation();

        sut.Session.Current.CurrentItemId.Should().Be("b");
        sut.Session.Current.CurrentItemBodyText.Should().Be("row b");
    }

    [Fact]
    public async Task AutoRotation_StartsAgainAtTheFirstRow_NotAtTheLibrarySongInThePreview()
    {
        using var sut = RotatingShow(AutoRotateMode.GroupRepeat, OneVerse("a", "row a"));
        sut.SelectedItem = sut.Queue[0];
        await sut.GoLiveCommand.ExecuteAsync(null);
        sut.PreviewLibrarySong(new SongSummary(9, "library song", "", 1, 0, "", "", "library words"));

        sut.AdvanceAutoRotation();

        sut.Session.Current.CurrentItemId.Should().Be("a");
    }
}
