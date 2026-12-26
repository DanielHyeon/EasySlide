using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using Axicultus.Wpf.Controls;
using Axicultus.Wpf.Media;
using Axicultus.Wpf.Rendering;
using Axicultus.Wpf.Settings;
using Axicultus.Wpf.Shell;
using FluentAssertions;
using Xunit;

namespace Axicultus.Wpf.Tests.Shell;

// a131: a live song without words has no title in the middle of an output; the titles the settings ask for stay.
public partial class MainViewModelTests
{
    // What an output with its panel on writes: "middle", "corner", "heading", "next" and the words.
    private static string Written(LiveSessionSnapshot session, ISettingsService settings)
    {
        using var window = new OutputWindowViewModel(new OutputRenderer(new ImageAssetService(), new TransitionEffectService()), settings);
        window.ApplySession(session);
        window.PanelOverlayVisibility.Should().Be(Visibility.Visible, "the panel is on");
        return string.Join(", ", new[]
        {
            window.DisplayTitleVisibility == Visibility.Visible ? "middle " + window.DisplayTitle : "",
            window.TitleOnPanelVisibility == Visibility.Visible ? "corner " + window.DisplayTitle : "",
            window.TitleHeadingVisibility == Visibility.Visible ? "heading " + window.DisplayTitle : "",
            window.BodyTextVisibility == Visibility.Visible ? "words " + window.BodyText : "",
            window.BodyText2Visibility == Visibility.Visible ? "words2 " + window.BodyText2 : "",
            window.NextItemVisibility == Visibility.Visible ? "next" : "",
        }.Where(text => text.Length > 0));
    }

    [Theory]
    [InlineData("Song", "", "corner a name")]
    [InlineData("song", null, "corner a name")]
    [InlineData("D", "", "corner a name")]
    [InlineData("S", " \r\n ", "corner a name")]
    [InlineData("Lyrics", "", "corner a name")]
    // As before a131:
    [InlineData("Song", "sing", "corner a name, heading a name, words sing")]
    [InlineData("Bible", "", "corner a name, heading a name, words a name")]
    [InlineData("Notice", "", "corner a name, heading a name, words a name")]
    [InlineData("Item", "", "middle a name, corner a name")]
    public void LiveRow_ItsTitleStandsInTheMiddle_NotForASong(string kind, string? words, string written)
    {
        using var folder = TempSettingsFolder.Create();
        var settings = PanelWithTitles(folder);
        var session = new LiveSessionService();
        var row = new LiveQueueItem("text:1", "a name", kind) { Lyrics = words, NextTitle = "after it" };

        session.GoLive(row, "");

        Written(session.Current, settings).Should().Be(written);
        settings.Set(AxicultusSettingKeys.LyricsMonitorShowNextItem, true);
        Written(session.Current, settings).Should().Be(written + ", next");
        settings.Set(AxicultusSettingKeys.LyricsMonitorShowNextItem, false);
        settings.Set(AxicultusSettingKeys.LyricsMonitorShowTitleOnPanel, false);
        settings.Set(AxicultusSettingKeys.LyricsMonitorShowTitleHeading, false);
        Written(session.Current, settings).Should().Be(string.Join(", ", written.Split(", ").Where(t => t[0] is 'm' or 'w')));
    }

    // Only the second language is shown: the title stood over its words.
    [Fact]
    public void LiveSongInItsSecondLanguageAlone_HasNoTitleInTheMiddle()
    {
        using var folder = TempSettingsFolder.Create();
        var settings = PanelWithTitles(folder);
        settings.Set(AxicultusSettingKeys.LyricsMonitorRegionDisplay, LyricsRegionDisplay.Region2Only);
        var session = new LiveSessionService();

        session.GoLive(new LiveQueueItem("song:1", "a name", LiveItemKinds.Song) { Lyrics = "sing\r\n[region 2]\r\nchante" }, "");

        Written(session.Current, settings).Should().Be("corner a name, words2 chante");
    }

    // The show is over, the output is still open: its own text stands in the middle, whatever was live.
    [Fact]
    public void LiveSongWithoutWords_IsStopped_TheOutputsOwnTextIsBack()
    {
        using var folder = TempSettingsFolder.Create();
        using var window = new OutputWindowViewModel(new OutputRenderer(new ImageAssetService(), new TransitionEffectService()), PanelWithTitles(folder));
        var session = new LiveSessionService();
        window.ApplySession(session.Current);
        string own = window.DisplayTitle;
        session.GoLive(new LiveQueueItem("song:1", "a name", LiveItemKinds.Song) { Lyrics = "" }, "");
        window.ApplySession(session.Current with { State = LiveState.Off });

        window.DisplayTitle.Should().Be(own).And.NotBeEmpty();
        window.DisplayTitleVisibility.Should().Be(Visibility.Visible);
    }

    [Fact]
    public async Task LiveSongWithoutWords_TheOperatorStillReadsItsTitle_AndTheReferenceAlertShowsIt()
    {
        using var folder = TempSettingsFolder.Create();
        var settings = PanelWithTitles(folder);
        settings.Set(AxicultusSettingKeys.ReferenceAlertSource, 1); // (the title)
        using var sut = CreateSut(settings: settings, seedSampleQueue: false);
        var row = new LiveQueueItem("song:1", "a name", LiveItemKinds.Song) { Lyrics = "" };
        sut.LoadQueue([row]);
        sut.OpenOutputCommand.Execute(null);

        await sut.GoLiveCommand.ExecuteAsync(null);

        Written(sut.Session.Current, settings).Should().Be("corner a name");
        sut.Queue.Should().ContainSingle().Which.Title.Should().Be("a name");
        sut.LiveBar.CurrentItemTitle.Should().Be("a name");
        sut.Session.Current.CurrentItemTitle.Should().Be("a name");
        sut.ToggleOutputReferenceAlertCommand.Execute(null);
        sut.Session.Current.ReferenceAlertText.Should().Be("a name");
    }
}
