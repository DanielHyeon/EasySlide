using System.Linq;
using System.Threading.Tasks;
using Axicultus.Wpf.Controls;
using Axicultus.Wpf.Data;
using Axicultus.Wpf.Rendering;
using Axicultus.Wpf.Settings;
using Axicultus.Wpf.Shell;
using FluentAssertions;
using Xunit;

namespace Axicultus.Wpf.Tests.Shell;

// The chords the database keeps apart from the lyrics (MSC), from a library song to the preview and the output.
public partial class MainViewModelTests
{
    private const string StoredChordMark = "\u2060";
    private const string StoredChordLyrics = "[1]\n주의 친절한 팔에 안기세\n우리 맘이 평안하리니\n[chorus]\n주의 팔에";
    private const string StoredChordRecords = "(1;G;0;Am;6;)(2;G;0;D;9;)(4;G;0;C;3;)";

    [Fact]
    public async Task LibrarySongWithStoredChords_ShowsThemInPreviewAndOutput_AndFollowsTheSwitchAndTranspose()
    {
        using var folder = TempSettingsFolder.Create();
        var settings = folder.CreateSettings();
        settings.Set(AxicultusSettingKeys.AdvanceNextItem, false);
        settings.Set(AxicultusSettingKeys.LyricsMonitorShowNotations, true);
        settings.Set(AxicultusSettingKeys.PreviewAreaShowNotations, true);
        var sut = CreateSut(settings: settings, seedSampleQueue: false);
        string verse = $"{StoredChordMark}G     Am\n주의 친절한 팔에 안기세\n{StoredChordMark}G        D\n우리 맘이 평안하리니";

        var item = sut.AddSong(new SongSummary(3327, "주의 친절한 팔에 안기세", "", 1, 0, "", "", StoredChordLyrics, Notations: StoredChordRecords))!;

        item.Lyrics.Should().Be(StoredChordLyrics, "the lyrics of the item stay as stored");
        sut.PreviewLyricsPages.Select(card => card.BodyText).Should().Equal(verse, $"{StoredChordMark}G  C\n주의 팔에");
        sut.OpenOutputCommand.Execute(null);
        await sut.GoLiveCommand.ExecuteAsync(null);
        sut.Session.Current.CurrentItemBodyText.Should().Be(verse);
        sut.Session.Current.NotationLines.Should().Equal(0, 2);

        sut.TransposeLiveUpCommand.Execute(null);
        sut.Session.Current.CurrentItemBodyText.Should().StartWith($"{StoredChordMark}G#    A#m\n");

        settings.Set(AxicultusSettingKeys.LyricsMonitorShowNotations, false);
        sut.Session.Current.CurrentItemBodyText.Should().Be("주의 친절한 팔에 안기세\n우리 맘이 평안하리니");
        sut.Session.Current.StageRegion1!.WithChords.Should().StartWith($"{StoredChordMark}G#    A#m\n", "the stage monitor has its own switch");
    }

    // "To Capo 0" is a rule of the list: a song with an own format, whatever that holds, has its own transpose or none
    // (gfSlides.cs, Format.TransposeOffset). The chord is G, the capo 3.
    [Theory]
    [InlineData(null, true, "A#")] // no own format yet
    [InlineData("71=2", false, "A#")] // the default format, old values left in the row
    [InlineData("29=-1", true, "G")] // text colour
    [InlineData("43=Arial", true, "G")] // font
    [InlineData("47=40", true, "G")] // size
    [InlineData("26=-16776961", true, "G")] // background colour
    [InlineData("61=C:\\none.png", true, "G")] // background picture
    [InlineData("72=Fade>73=None", true, "G")] // transitions
    [InlineData("71=0", true, "G")] // "Transpose 0"
    [InlineData("71=2", true, "A")]
    [InlineData("22=4", true, "G")] // a look
    public async Task ToCapo0_IsForSongsWithoutAnOwnFormat(string? format, bool ownFormat, string chord)
    {
        using var folder = TempSettingsFolder.Create();
        foreach (bool overflow in new[] { true, false })
        {
            var settings = folder.CreateSettings();
            settings.Set(AxicultusSettingKeys.AutoTextOverflow, overflow);
            settings.Set(AxicultusSettingKeys.LyricsMonitorShowNotations, true);
            settings.Set(AxicultusSettingKeys.PreviewAreaShowNotations, true);
            settings.Set(AxicultusSettingKeys.LyricsMonitorCapoZero, true);
            using var sut = CreateSut(settings: settings, seedSampleQueue: false);
            sut.LoadQueue([new LiveQueueItem("song:1", "song", LiveItemKinds.Song)
                { Lyrics = "[1]\none line", Notations = "(1;G;0;)", Capo = 3, FormatData = format, UseIndividualFormatting = ownFormat }]);
            sut.SelectedItem = sut.Queue[0];
            string text = $"{StoredChordMark}{chord}\none line";

            sut.PreviewLyricsPages.Single().BodyText.Should().Be(text, "overflow {0}", overflow);
            sut.ProjectPreviewLyricsPage(sut.Queue[0], 0).TransposeSemitones.Should().Be(chord switch { "A#" => 3, "A" => 2, _ => 0 });
            await sut.GoLiveCommand.ExecuteAsync(null);
            sut.Session.Current.CurrentItemBodyText.Should().Be(text, "overflow {0}", overflow);
        }
    }

    [Fact]
    public async Task ToCapo0_StopsForTheLiveSongAtItsFirstOwnValue_AndTranspose0KeepsItsKey()
    {
        using var folder = TempSettingsFolder.Create();
        var settings = folder.CreateSettings();
        settings.Set(AxicultusSettingKeys.AdvanceNextItem, false);
        settings.Set(AxicultusSettingKeys.LyricsMonitorShowNotations, true);
        settings.Set(AxicultusSettingKeys.LyricsMonitorCapoZero, true);
        using var sut = CreateSut(settings: settings, seedSampleQueue: false);
        var song = new LiveQueueItem("song:1", "song", LiveItemKinds.Song) { Lyrics = "[1]\none line", Notations = "(1;G;0;)", Capo = 3 };
        foreach (var choose in new System.Action[] { () => sut.SelectedItemTransitionKindInput = TransitionEffectKind.Heart, () => sut.ApplySelectedItemFormatDataTemplate("71=0") })
        {
            sut.LoadQueue([song]);
            sut.SelectedItem = sut.Queue[0];
            await sut.GoLiveCommand.ExecuteAsync(null);
            sut.Session.Current.CurrentItemBodyText.Should().Be($"{StoredChordMark}A#\none line");
            choose();
            sut.Session.Current.CurrentItemBodyText.Should().Be($"{StoredChordMark}G\none line");
            sut.StopLiveCommand.Execute(null);
        }
    }

    [Fact]
    public void ChordsShown_LeaveRoomForAChordLineOnEveryLine_AndThePagesAreCutAgainWhenSwitched()
    {
        // gfSlides.GetOneScreen adds NotationFontFactor to the line spacing while the chords are shown, chords or not.
        using var folder = TempSettingsFolder.Create();
        var settings = folder.CreateSettings();
        settings.Set(AxicultusSettingKeys.AutoTextOverflow, true);
        var sut = CreateSut(settings: settings, seedSampleQueue: false);
        sut.Library.Folders.Add(new SongFolderSummary(1, "Folder 1", false, 0, SlideLayout: new SongPageLayout(40, "Malgun Gothic", 5, 4, 4, 0, 1, 100, 0)));
        string lyrics = "[1]\n" + string.Join("\n", Enumerable.Range(1, 24).Select(i => $"{i} 주의 친절한 팔에"));
        sut.AddSong(new SongSummary(1, "긴 노래", "", 1, 0, "", "", lyrics));
        int plain = sut.PreviewLyricsPages.Count;

        settings.Set(AxicultusSettingKeys.LyricsMonitorShowNotations, true);

        sut.PreviewLyricsPages.Count.Should().BeGreaterThan(plain, "each line keeps 0.75 of a line for its chords");
        settings.Set(AxicultusSettingKeys.LyricsMonitorShowNotations, false);
        sut.PreviewLyricsPages.Count.Should().Be(plain);
    }

    [Fact]
    public async Task SongWithStoredChords_OnOverflowPages_KeepsTheChordsOfEachLine()
    {
        using var folder = TempSettingsFolder.Create();
        var settings = folder.CreateSettings();
        settings.Set(AxicultusSettingKeys.AdvanceNextItem, false);
        settings.Set(AxicultusSettingKeys.AutoTextOverflow, true);
        settings.Set(AxicultusSettingKeys.LyricsMonitorShowNotations, true);
        var sut = CreateSut(settings: settings, seedSampleQueue: false);
        // A font this large leaves room for one line on a slide.
        sut.Library.Folders.Add(new SongFolderSummary(1, "Folder 1", false, 0, SlideLayout: new SongPageLayout(120, "Arial", 5, 4, 4, 0, 1, 100, 0)));
        var song = new SongSummary(3327, "주의 친절한 팔에 안기세", "", 1, 0, "", "", StoredChordLyrics, Notations: StoredChordRecords);
        int pagesWithoutChords = CountPages(song with { Notations = "" });

        sut.AddSong(song);
        sut.PreviewLyricsPages.Should().HaveCount(pagesWithoutChords).And.HaveCountGreaterThan(2, "the verse overflows");
        sut.GoToPreviewLyricsPageCommand.Execute(1);
        sut.OpenOutputCommand.Execute(null);
        await sut.GoLiveCommand.ExecuteAsync(null);

        sut.Session.Current.CurrentItemBodyText.Should().Be($"{StoredChordMark}G        D\n우리 맘이 평안하리니");

        int CountPages(SongSummary plain)
        {
            var other = CreateSut(settings: settings, seedSampleQueue: false);
            other.Library.Folders.Add(sut.Library.Folders[0]);
            other.AddSong(plain);
            return other.PreviewLyricsPages.Count;
        }
    }

    [Fact]
    public void EditedSong_BringsItsChordsToTheSelectedListItem()
    {
        var sut = CreateSut(seedSampleQueue: false);
        sut.AddSong(new SongSummary(3327, "주의 친절한 팔에 안기세", "", 1, 0, "", "", StoredChordLyrics));

        sut.UpdateSelectedSongQueueItem(
            new SongSummary(3327, "주의 친절한 팔에 안기세", "", 1, 0, "", "", StoredChordLyrics, Notations: StoredChordRecords), null, null)
            .Should().BeTrue();

        sut.SelectedItem!.Notations.Should().Be(StoredChordRecords);
    }

    [Fact]
    public void PreviewPane_DrawsTheStoredChords_WhenThePreviewSwitchIsOn()
    {
        // MainWindow.RefreshSample draws the preview pane from this projection.
        using var folder = TempSettingsFolder.Create();
        var settings = folder.CreateSettings();
        var sut = CreateSut(settings: settings, seedSampleQueue: false);
        sut.PreviewLibrarySong(new SongSummary(3327, "주의 친절한 팔에 안기세", "", 1, 0, "", "", StoredChordLyrics, Notations: StoredChordRecords));

        LiveSessionSnapshot Sample() => LiveSessionService.CreateSnapshot(LiveSessionSnapshot.Off,
            sut.ProjectPreviewLyricsPage(sut.PreviewPanelItem!, sut.LyricsPageIndex), string.Empty, LiveState.Active, false, false);

        Sample().NotationLines.Should().BeEmpty();
        Sample().CurrentItemBodyText.Should().Be(sut.PreviewLyricsText);

        settings.Set(AxicultusSettingKeys.PreviewAreaShowNotations, true);

        Sample().NotationLines.Should().Equal(0, 2);
        Sample().CurrentItemBodyText.Should().Be(sut.PreviewLyricsText).And.StartWith($"{StoredChordMark}G     Am\n");
    }
}
