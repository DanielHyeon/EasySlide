using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Axicultus.Wpf.Input;
using Axicultus.Wpf.Localization;
using Axicultus.Wpf.Media;
using Axicultus.Wpf.Settings;
using Axicultus.Wpf.Shell;
using FluentAssertions;
using Xunit;

namespace Axicultus.Wpf.Tests.Shell;

// a126: a sound file started by its row's double click or Play Media is the operator's: rows without a medium of their own, the show's
// start and its end leave it alone. (a141: started by any other button too: MediaSame.)
public partial class MainViewModelTests
{
    private sealed record HandRig(MediaRowRig Rows, SoundRecorder Window, SoundRecorder Listener, ShortcutRegistry Keys, string Sound, string Linked)
    {
        public MainViewModel Vm => Rows.Vm;
        public bool Plays => Listener.Sounding && !Window.Sounding
            && (Rows.Playback.Current.State, Rows.Playback.Current.Source) == (MediaPlaybackState.Playing, Sound);

        public async Task SendAsync(string row)
        {
            Vm.SelectedItem = Vm.Queue.Single(item => item.Id == row);
            await Vm.GoLiveCommand.ExecuteAsync(null);
            Vm.Session.Current.CurrentItemId.Should().Be(row);
        }
    }

    private static async Task<HandRig> OpenHandRigAsync(TempSettingsFolder folder)
    {
        SoundRecorder window = new(), listener = new();
        var bridge = new AttachableMediaPlaybackBackend(() => new SoundRecorder(), () => listener);
        var rows = await OpenMediaListAsync(folder, bridge, "", "");
        bool open = false;
        rows.Output.OutputChanged += (_, e) =>
        {
            if (e.State.IsOpen == open) return;
            open = e.State.IsOpen;
            if (open) bridge.Attach(window); else bridge.Detach();
        };
        SongRow(rows, folder, "own", ".mp3", out string linked);
        string sound = Path.Combine(folder.Root, "Media", "prelude.mp3"), deck = Path.Combine(folder.Root, "deck.pptx");
        File.WriteAllText(sound, "test media placeholder");
        File.WriteAllText(deck, "test deck placeholder");
        LiveQueueItem Words(string id, string kind, string format = "") => new(id, id, kind) { Lyrics = "one\n\ntwo", FormatData = format, UseIndividualFormatting = format.Length > 0 };
        rows.Vm.LoadQueue([new("sound", "prelude.mp3", LiveItemKinds.Media) { ContentPath = sound }, new("video", "clip.mp4", LiveItemKinds.Media) { ContentPath = rows.Clip },
            new("other sound", "linked.mp3", LiveItemKinds.Media) { ContentPath = linked }, Words("song", LiveItemKinds.Song), Words("song 2", LiveItemKinds.Song),
            Words("bible", LiveItemKinds.Bible), Words("text", LiveItemKinds.Notice), new("deck", "prelude", LiveItemKinds.PowerPoint) { ContentPath = deck },
            Words("prelude", LiveItemKinds.Song), Words("song with a sound", LiveItemKinds.Song, $"50=2>51={linked}>"), Words("song with a camera", LiveItemKinds.Song, "50=3>55=1>"),
            Words("song with this sound", LiveItemKinds.Song, $"50=2>51={sound}>")]);
        var keys = new ShortcutRegistry();
        rows.Vm.BindShortcuts(keys);
        return new(rows, window, listener, keys, sound, linked);
    }

    private static async Task StartByHandAsync(HandRig rig, string how = "double click")
    {
        await PlayRowAsync(rig.Rows, rig.Vm.Queue[0], how);
        rig.Rows.Launched.Should().BeEmpty();
        (rig.Rows.Playback.Current.State, rig.Rows.Playback.Current.Source).Should().Be((MediaPlaybackState.Playing, rig.Sound));
        rig.Rows.Playback.ReportFilePosition(rig.Sound, System.TimeSpan.FromSeconds(7), System.TimeSpan.FromSeconds(60));
    }

    [Theory]
    [InlineData("double click", "song 2")]
    [InlineData("menu", "song 2")]
    [InlineData("double click", "bible")]
    [InlineData("double click", "text")]
    [InlineData("double click", "deck")] // (of the sound's title: a deck still has no medium)
    [InlineData("double click", "prelude")] // (the same for a song that no medium is given to)
    public async Task ASoundStartedByHand_PlaysOn_WhenTheShowStartsAndRowsWithoutAMediumAreSent(string how, string row)
    {
        using var folder = TempSettingsFolder.Create();
        var rig = await OpenHandRigAsync(folder);
        using var rows = rig.Rows;
        await StartByHandAsync(rig, how);
        int loads = rig.Listener.Loads;

        await rig.SendAsync("song");
        rig.Plays.Should().BeTrue("the show starts");
        rig.Vm.SelectedItem = rig.Vm.Queue[0];
        foreach (string next in new[] { row, "song" })
        {
            await rig.SendAsync(next);
            rig.Plays.Should().BeTrue($"'{next}' has no medium");
        }
        await rig.Vm.ToggleOutputBlackCommand.ExecuteAsync(null);
        await rig.Vm.NextOutputItemCommand.ExecuteAsync(null);
        rig.Vm.Session.Current.CurrentItemId.Should().Be("song 2");
        rig.Plays.Should().BeTrue("sent under Black");
        rig.Listener.Loads.Should().Be(loads, "it is not started again");
        rows.Playback.Current.Position.Should().Be(System.TimeSpan.FromSeconds(7));
    }

    [Theory]
    [InlineData("stop", false)]
    [InlineData("stop", true)]
    [InlineData("esc", true)]
    [InlineData("close", true)]
    [InlineData("x", true)]
    public async Task ASoundStartedByHand_PlaysOn_WhenTheShowEnds(string end, bool startedInTheShow)
    {
        using var folder = TempSettingsFolder.Create();
        var rig = await OpenHandRigAsync(folder);
        using var rows = rig.Rows;
        if (!startedInTheShow) await StartByHandAsync(rig);
        await rig.SendAsync("song");
        if (startedInTheShow) await StartByHandAsync(rig, "menu");

        if (end == "esc") rig.Keys.TryInvoke(MainCommandIds.EndShow).Should().BeTrue();
        else if (end == "stop") await rig.Vm.StopLiveCommand.ExecuteAsync(null);
        else if (end == "close") await rig.Vm.CloseOutputCommand.ExecuteAsync(null);
        else rows.Output.Close();
        await Task.Delay(100);

        rig.Vm.IsShowRunning.Should().BeFalse();
        rig.Plays.Should().BeTrue();
        rows.Output.Close();
        rig.Plays.Should().BeTrue("no window has it");
        rig.Keys.TryInvoke(MainCommandIds.EndShow).Should().BeTrue("Esc stops a sound alone (a116)");
        rig.Listener.Sounding.Should().BeFalse();
    }

    [Theory]
    [InlineData("video")]
    [InlineData("other sound")]
    [InlineData("song with a sound")]
    [InlineData("song with a camera")]
    public async Task ASoundStartedByHand_Stops_WhenARowWithItsOwnMediumIsSent(string row)
    {
        using var folder = TempSettingsFolder.Create();
        var rig = await OpenHandRigAsync(folder);
        using var rows = rig.Rows;
        await rig.SendAsync("song");
        await StartByHandAsync(rig);

        await rig.SendAsync(row);

        rows.Playback.Current.Source.Should().NotBe(rig.Sound);
        bool plays = row is "video" or "other sound"; // (a141: a media row plays at the send; a song's medium waits for the play button)
        (rig.Listener.Sounding || rig.Window.Sounding, rig.Vm.Media.IsPlayingOrPaused).Should().Be((plays, plays));
        if (row == "song with a camera") return;
        if (!plays) rig.Vm.PlayOutputMediaCommand.Execute(null);
        rows.Playback.Current.Source.Should().Be(row == "video" ? rows.Clip : rig.Linked);
        (row == "video" ? rig.Window : rig.Listener).Sounding.Should().BeTrue("the player is the sent row's");
    }

    // The list's default medium is every row's that has none of its own, but not a deck's (FrmLaunchShow.LoadItem).
    [Fact]
    public async Task ASoundStartedByHand_WithADefaultMedium_StopsForASong_NotForADeck()
    {
        using var folder = TempSettingsFolder.Create();
        var rig = await OpenHandRigAsync(folder);
        using var rows = rig.Rows;
        rows.Settings.Set(AxicultusSettingKeys.DefaultMediaPath, rig.Linked);
        await StartByHandAsync(rig);

        await rig.SendAsync("deck");
        rig.Plays.Should().BeTrue();
        await rig.SendAsync("song");
        (rig.Listener.Sounding || rig.Window.Sounding).Should().BeFalse();
    }

    // The live song only has the sound's title: the sound stays the operator's, so another one replaces it here.
    [Fact]
    public async Task ASoundStartedByHand_OfTheLiveSongsTitle_IsReplacedByAnotherRowsSound()
    {
        using var folder = TempSettingsFolder.Create();
        var rig = await OpenHandRigAsync(folder);
        using var rows = rig.Rows;
        await StartByHandAsync(rig);
        await rig.SendAsync("prelude");

        await PlayRowAsync(rows, rig.Vm.Queue.Single(item => item.Id == "other sound"), "double click");

        rows.Launched.Should().BeEmpty();
        (rows.Playback.Current.State, rows.Playback.Current.Source).Should().Be((MediaPlaybackState.Playing, rig.Linked));
    }

    // Its own row is sent while it plays: from then on it is the live row's sound, with a live row's rules.
    [Theory]
    [InlineData("sound", false)]
    [InlineData("sound", true)]
    [InlineData("song with this sound", false)]
    [InlineData("song with this sound", true)]
    public async Task ASoundStartedByHand_WhoseRowIsSent_IsTheLiveRowsFromThenOn(string row, bool end)
    {
        using var folder = TempSettingsFolder.Create();
        var rig = await OpenHandRigAsync(folder);
        using var rows = rig.Rows;
        await StartByHandAsync(rig);

        await rig.SendAsync(row);
        rig.Plays.Should().BeTrue("the same sound goes on");
        if (end) await rig.Vm.StopLiveCommand.ExecuteAsync(null); else await rig.SendAsync("text");

        (rig.Listener.Sounding || rig.Window.Sounding).Should().BeFalse();
        rig.Vm.Media.IsPlayingOrPaused.Should().BeFalse();
    }

    // The live sound row, not playing, double clicked: it is the live row's sound, not one beside the show.
    [Fact]
    public async Task TheLiveSoundRowStartedByItsDoubleClick_StopsWithItsRow()
    {
        using var folder = TempSettingsFolder.Create();
        var rig = await OpenHandRigAsync(folder);
        using var rows = rig.Rows;
        await rig.SendAsync("sound");
        await PlayRowAsync(rows, rig.Vm.Queue[0], "double click");
        rows.Playback.Current.State.Should().Be(MediaPlaybackState.Playing);

        await rig.SendAsync("text");

        (rig.Listener.Sounding || rig.Window.Sounding).Should().BeFalse();
    }

    // a141: the play button has no rule of its own.
    [Fact]
    public async Task ASoundStartedByHand_StoppedAndStartedByThePlayButton_IsStillTheOperators()
    {
        using var folder = TempSettingsFolder.Create();
        var rig = await OpenHandRigAsync(folder);
        using var rows = rig.Rows;
        await rig.SendAsync("song");
        await StartByHandAsync(rig);
        rig.Vm.Media.PlayPauseCommand.Execute(null);
        await rig.SendAsync("song 2");
        rows.Playback.Current.State.Should().Be(MediaPlaybackState.Paused, "paused, it waits too");
        rig.Vm.Media.StopCommand.Execute(null);
        rig.Vm.Media.PlayPauseCommand.Execute(null);
        rows.Playback.Current.State.Should().Be(MediaPlaybackState.Playing);

        await rig.Vm.StopLiveCommand.ExecuteAsync(null);

        rig.Plays.Should().BeTrue();
    }

    // A failure after it has played (its sound device is gone) is told; Windows' player would start the music over, in a window.
    [Theory]
    [InlineData("song", 7, 0)]
    [InlineData("sound", 7, 0)] // (its own row is live)
    [InlineData("song", 0, 1)]
    public async Task ASoundStartedByHand_ThatFails_GoesToWindowsPlayerOnlyAtItsStart(string live, int second, int launched)
    {
        using var folder = TempSettingsFolder.Create();
        var rig = await OpenHandRigAsync(folder);
        using var rows = rig.Rows;
        await rig.SendAsync(live);
        if (live == "song") await PlayRowAsync(rows, rig.Vm.Queue[0], "double click"); // (sent, its own row plays it)
        rows.Playback.Current.State.Should().Be(MediaPlaybackState.Playing);
        if (second > 0) rows.Playback.ReportFilePosition(rig.Sound, System.TimeSpan.FromSeconds(second), System.TimeSpan.FromSeconds(60));

        for (int i = 0; i < 2; i++) rows.Playback.ReportFileFailure(rig.Sound, new MediaPlaybackException("device gone"));

        rows.Launched.Should().Equal(System.Linq.Enumerable.Repeat(rig.Sound, launched));
        rig.Vm.Media.State.Should().Be(MediaPlaybackState.Failed);
        if (launched == 0) rig.Vm.StatusText.Should().Be(rig.Vm.Media.StatusText).And.Contain("device gone");
        else rig.Vm.StatusText.Should().Be(UiText.Format("MainViewModel", "MediaPlaying", "prelude.mp3"));
    }

    [Theory]
    [InlineData("song with a sound", false)] // (its own sound, that nobody started)
    [InlineData("song with a sound", true)]
    [InlineData("prelude", false)] // (only the sound's title)
    [InlineData("prelude", true)]
    public async Task RefreshOutput_LeavesASoundStartedByHand(string live, bool paused)
    {
        using var folder = TempSettingsFolder.Create();
        var rig = await OpenHandRigAsync(folder);
        using var rows = rig.Rows;
        await rig.SendAsync(live);
        await StartByHandAsync(rig);
        if (paused) rig.Vm.Media.PlayPauseCommand.Execute(null);
        int loads = rig.Listener.Loads;

        rig.Vm.RefreshOutputCommand.Execute(null);

        (rows.Playback.Current.Source, rows.Playback.Current.State).Should().Be((rig.Sound, paused ? MediaPlaybackState.Paused : MediaPlaybackState.Playing));
        if (paused) rig.Vm.Media.PlayPauseCommand.Execute(null);
        rig.Plays.Should().BeTrue();
        (rig.Listener.Loads, rows.Playback.Current.Position).Should().Be((loads, System.TimeSpan.FromSeconds(7)));
        await rig.SendAsync("song 2");
        rig.Plays.Should().BeTrue("it is still the operator's");
    }

    // "No medium" in the row or the list (Axicultuss writes it into every list without one): the menu goes on to the file of the title.
    [Theory]
    [InlineData("row", true)]
    [InlineData("list", true)]
    [InlineData("nowhere", true)]
    [InlineData("row", false)] // (no such file: told, as before)
    public async Task PlayMedia_OnASongWithNoMedium_PlaysTheFileOfItsTitle(string said, bool there)
    {
        using var folder = TempSettingsFolder.Create();
        var rig = await OpenHandRigAsync(folder);
        using var rows = rig.Rows;
        if (said == "list") rows.Settings.Set(AxicultusSettingKeys.DefaultMediaFormat, "50=0>");
        if (!there) File.Delete(rig.Sound);
        var song = rig.Vm.Queue.Single(item => item.Id == "prelude") with { FormatData = said == "row" ? "50=0>" : "", UseIndividualFormatting = said == "row" };
        rig.Vm.LoadQueue([song]);

        await PlayRowAsync(rows, song, "menu");

        rows.Launched.Should().BeEmpty();
        rig.Plays.Should().Be(there);
        if (!there) rig.Vm.StatusText.Should().Be(UiText.Format("MainViewModel", "MediaFileNotFound", "prelude"));
    }

    // Only the menu looks for the title: sent, such a row has no medium of its own.
    [Theory]
    [InlineData("row", false)]
    [InlineData("row", true)]
    [InlineData("list", false)]
    [InlineData("list", true)]
    public async Task ASongWithNoMedium_Sent_StartsNothing_AndStopsNoSoundStartedByHand(string said, bool music)
    {
        using var folder = TempSettingsFolder.Create();
        var rig = await OpenHandRigAsync(folder);
        using var rows = rig.Rows;
        if (said == "list") rows.Settings.Set(AxicultusSettingKeys.DefaultMediaFormat, "50=0>");
        else rig.Vm.LoadQueue([.. rig.Vm.Queue.Select(item => item.Id == "prelude" ? item with { FormatData = "50=0>", UseIndividualFormatting = true } : item)]);
        if (music) await PlayRowAsync(rows, rig.Vm.Queue.Single(item => item.Id == "other sound"), "double click");

        await rig.SendAsync("prelude");

        (rig.Listener.Sounding, rig.Window.Sounding).Should().Be((music, false));
        if (music) (rows.Playback.Current.Source, rows.Playback.Current.State).Should().Be((rig.Linked, MediaPlaybackState.Playing));
        rows.Launched.Should().BeEmpty();
    }

    // As before: the live row's own medium is loaded again and plays on; a sound that failed holds nothing.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RefreshOutput_LoadsTheLiveRowsOwnMediumAgain(bool afterAFailedSound)
    {
        using var folder = TempSettingsFolder.Create();
        var rig = await OpenHandRigAsync(folder);
        using var rows = rig.Rows;
        await rig.SendAsync("song with a sound");
        if (afterAFailedSound)
        {
            await StartByHandAsync(rig);
            rows.Playback.ReportFileFailure(rig.Sound, new MediaPlaybackException("device gone"));
        }
        else rig.Vm.PlayOutputMediaCommand.Execute(null);
        int loads = rig.Listener.Loads;

        rig.Vm.RefreshOutputCommand.Execute(null);

        (rows.Playback.Current.Source, rows.Playback.Current.State).Should().Be((rig.Linked, afterAFailedSound ? MediaPlaybackState.Ready : MediaPlaybackState.Playing));
        rig.Listener.Loads.Should().Be(loads + 1);
        rig.Listener.Sounding.Should().Be(!afterAFailedSound);
    }

    [Theory]
    [InlineData("prelude")]
    [InlineData("deck")]
    public async Task ASoundStartedByHand_KeepsItsOptions_WhenARowOfItsTitleIsSent(string row)
    {
        using var folder = TempSettingsFolder.Create();
        var rig = await OpenHandRigAsync(folder);
        using var rows = rig.Rows;
        rig.Vm.LoadQueue([rig.Vm.Queue[0] with { FormatData = "52=10>53=20>54=3>", UseIndividualFormatting = true }, .. rig.Vm.Queue.Skip(1)]);
        await StartByHandAsync(rig);
        var options = rows.Options;
        (options.Volume, options.Balance, options.Muted, options.Repeat).Should().Be((10, 20, true, true));

        await rig.SendAsync("song");
        await rig.SendAsync(row);

        rig.Plays.Should().BeTrue();
        rows.Options.Should().Be(options);
    }

    // a143: the media page is the chosen row's, and the sound's again with its own row; what its controls change stays across a send, and its
    // stop ends the sound.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ASoundStartedByHand_IsThePages_ItsControlsActOnIt_AndItsStopEndsIt(bool show)
    {
        using var folder = TempSettingsFolder.Create();
        var rig = await OpenHandRigAsync(folder);
        using var rows = rig.Rows;
        var page = rig.Vm.Media;
        if (show) await rig.SendAsync("song");
        await StartByHandAsync(rig);
        rig.Vm.SelectedItem = rig.Vm.Queue.Single(item => item.Id == "other sound");
        (page.PageSource, page.CanSeekPage, page.CanSetPageVolume).Should().Be((rig.Linked, false, false));
        rig.Plays.Should().BeTrue();

        rig.Vm.SelectedItem = rig.Vm.Queue.Single(item => item.Id == "prelude");
        (page.PageSource, page.CanSeekPage, page.CanSetPageVolume).Should().Be((rig.Sound, true, true));
        page.PageVolume = 30;
        page.PageBalance = -50;
        page.PageToggleMuteCommand.Execute(null);
        page.PageToggleRepeatCommand.Execute(null);
        page.PagePositionSeconds = 40;
        page.PagePlayCommand.Execute(null);
        rows.Playback.Current.State.Should().Be(MediaPlaybackState.Paused);
        page.PagePlayCommand.Execute(null);
        await rig.SendAsync("song 2");
        rig.Plays.Should().BeTrue("paused and played on by the page, it is still the operator's");
        (page.PageVolume, page.PageBalance, page.PageIsMuted, page.PageIsRepeatEnabled, page.PagePositionSeconds).Should().Be((30.0, -50.0, true, true, 40.0));

        if (!show) await rig.Vm.StopLiveCommand.ExecuteAsync(null);
        rig.Plays.Should().BeTrue();
        page.PageStopCommand.CanExecute(null).Should().BeTrue();
        page.PageStopCommand.Execute(null);
        (rig.Listener.Sounding, page.IsByHand, page.PageStopCommand.CanExecute(null)).Should().Be((false, false, false));
    }

    // A double click or the menu is a new start: the row's options (else the list's, else the app's) from the beginning. What the page
    // changed was the loaded clip's.
    [Theory]
    [InlineData("double click", "playing", true)]
    [InlineData("menu", "playing", true)]
    [InlineData("double click", "playing", false)] // (a row without options)
    [InlineData("double click", "paused", true)]
    [InlineData("menu", "stopped", true)]
    [InlineData("double click", "in a show", true)]
    [InlineData("double click", "in a show, by the page", true)]
    [InlineData("double click", "by the page", true)]
    [InlineData("menu", "only loaded", true)]
    [InlineData("double click", "its own row live", true)]
    public async Task ASoundRowStartedAgain_TakesItsOptionsAgain_FromTheBeginning(string how, string loaded, bool options)
    {
        using var folder = TempSettingsFolder.Create();
        var rig = await OpenHandRigAsync(folder);
        using var rows = rig.Rows;
        if (options) rig.Vm.LoadQueue([rig.Vm.Queue[0] with { FormatData = "52=10>53=20>54=2>", UseIndividualFormatting = true }, .. rig.Vm.Queue.Skip(1)]);
        await PlayRowAsync(rows, rig.Vm.Queue[0], how);
        var first = rows.Options;
        if (options) (first.Volume, first.Balance, first.Muted, first.Repeat).Should().Be((10, 20, false, true));
        var page = rig.Vm.Media;
        page.StopCommand.Execute(null);
        if (loaded.StartsWith("in a show")) await rig.SendAsync("song");
        if (loaded == "its own row live") await rig.SendAsync("sound"); // (it plays: stopped below)
        rig.Vm.SelectedItem = rig.Vm.Queue[0];
        if (loaded.EndsWith("by the page")) page.PagePlayCommand.Execute(null);
        else if (loaded is not ("only loaded" or "its own row live")) await PlayRowAsync(rows, rig.Vm.Queue[0], how);
        page.PageVolume = 80;
        page.PageBalance = -50;
        page.PageToggleMuteCommand.Execute(null);
        page.PageToggleRepeatCommand.Execute(null);
        rows.Options.Should().NotBe(first);
        rows.Playback.ReportFilePosition(rig.Sound, System.TimeSpan.FromSeconds(7), System.TimeSpan.FromSeconds(60));
        if (loaded == "paused") page.PlayPauseCommand.Execute(null);
        if (loaded is "stopped" or "its own row live") page.StopCommand.Execute(null);

        await PlayRowAsync(rows, rig.Vm.Queue[0], how);

        rows.Launched.Should().BeEmpty();
        rows.Playback.Current.State.Should().Be(MediaPlaybackState.Playing);
        rows.Options.Should().Be(first);
        rows.Playback.Current.Position.Should().Be(System.TimeSpan.Zero);
    }

    // a141 (it ended with the next send)
    [Fact]
    public async Task ASoundStartedByThePage_IsStartedByHandToo()
    {
        using var folder = TempSettingsFolder.Create();
        var rig = await OpenHandRigAsync(folder);
        using var rows = rig.Rows;
        await rig.SendAsync("song");
        rig.Vm.SelectedItem = rig.Vm.Queue[0];
        rig.Vm.Media.PagePlayCommand.Execute(null);
        (rig.Plays, rig.Vm.Media.IsByHand).Should().Be((true, true));

        await rig.SendAsync("song 2");

        rig.Plays.Should().BeTrue();
    }

    // Its row waited while a sent video kept the player: the length that was read is kept, and it starts at its beginning as the operator's.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    [InlineData(false, true)]
    public async Task ASoundThatWaited_StartedByHand_KeepsItsLengthAndIsTheOperators(bool fails, bool byThePage = false)
    {
        using var folder = TempSettingsFolder.Create();
        var rig = await OpenHandRigAsync(folder);
        using var rows = rig.Rows;
        var page = rig.Vm.Media;
        page.ReadLength = _ => System.TimeSpan.FromSeconds(200);
        rig.Vm.LoadQueue([.. new[] { "sound", "video", "song", "song 2" }.Select(id => rig.Vm.Queue.Single(item => item.Id == id))]);
        await rig.SendAsync("video");
        rig.Vm.Media.StopCommand.Execute(null);
        rig.Vm.SelectedItem = rig.Vm.Queue[0];
        for (int i = 0; i < 100 && page.PageDurationText != "03:20"; i++) await Task.Delay(50);
        page.PageDurationText.Should().Be("03:20");
        await rig.Vm.NextOutputItemCommand.ExecuteAsync(null);
        rig.Vm.Session.Current.CurrentItemId.Should().Be("song");
        page.Waiting.Should().NotBeNull();

        if (byThePage) page.PagePlayCommand.Execute(null);
        else await PlayRowAsync(rows, rig.Vm.Queue[0], "double click");

        rows.Launched.Should().BeEmpty();
        rig.Plays.Should().BeTrue();
        (page.IsByHand, page.Waiting, page.PageDurationText, page.PagePositionText).Should().Be((true, null, "03:20", "00:00"));
        if (fails)
        {
            rows.Playback.ReportFileFailure(rig.Sound, new MediaPlaybackException("cannot be decoded"));
            rows.Launched.Should().Equal(rig.Sound);
            return;
        }
        await rig.SendAsync("song 2");
        rig.Plays.Should().BeTrue();
    }
}
