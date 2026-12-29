using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Axicultus.Module;
using Axicultus.Wpf.Localization;
using Axicultus.Wpf.Media;
using Axicultus.Wpf.Platform;
using Axicultus.Wpf.Settings;
using Axicultus.Wpf.Shell;
using FluentAssertions;
using Xunit;

namespace Axicultus.Wpf.Tests.Shell;

// a123: a media row of a list ("M1") plays its own file with its own options; a field it does not carry is the list's.
public partial class MainViewModelTests
{
    private const string ThirdScreen = @"\\.\DISPLAY3";
    private static readonly OutputDisplay OperatorDisplay = new("operator", "Operator", -1920, 0, 1920, 1080, 1.0, IsPrimary: true);
    private static readonly OutputDisplay UsualDisplay = new("main", "Main", 0, 0, 1920, 1080, 1.0);
    private static readonly OutputDisplay MediaDisplay = new(ThirdScreen, "Side", 1920, 0, 1920, 1080, 1.0);

    private sealed record MediaRowRig(MainViewModel Vm, MediaPlaybackService Playback, OutputWindowService Output,
        ISettingsService Settings, string Clip, List<string> Launched) : IDisposable
    {
        public void Dispose() { Vm.Dispose(); Playback.Dispose(); }
        public (int Volume, int Balance, bool Muted, bool Repeat, bool Wide, string? Display) Options
            => Playback.Current is var c ? (c.Volume, c.Balance, c.IsMuted, c.IsRepeatEnabled, c.IsWidescreen, c.OutputDisplayId) : default;
    }

    // A list file with this header and a row of the same clip for each format, opened as the operator opens it.
    private static Task<MediaRowRig> OpenMediaListAsync(TempSettingsFolder folder, string header, params string[] rows)
        => OpenMediaListAsync(folder, new NoOpMediaPlaybackBackend(), header, rows);

    private static async Task<MediaRowRig> OpenMediaListAsync(TempSettingsFolder folder, IMediaPlaybackBackend backend, string header, params string[] rows)
    {
        var (settings, lists) = SharedListFolder(folder);
        Directory.CreateDirectory(lists);
        string clip = Path.Combine(folder.Root, "clip.mp4");
        File.WriteAllText(clip, "test media placeholder");
        new ServiceListDocument(2, "x", header, "", [.. Array.ConvertAll(rows, row => new ServiceListEntry("M1", clip, "", row))])
            .SaveNew(Path.Combine(lists, "media.json"));
        var playback = new MediaPlaybackService(backend, settings);
        var output = new OutputWindowService();
        var launched = new List<string>();
        var vm = CreateSut(seedSampleQueue: false, settings: settings, playback: playback, output: output,
            display: new FixedDisplayService(OperatorDisplay, UsualDisplay, MediaDisplay), worshipMediaLauncher: path => { launched.Add(path); return true; },
            worshipLists: new WorshipListStore(Path.Combine(folder.Root, "Own"), settings));
        await vm.LoadWorshipListAsync("media");
        vm.Queue.Should().HaveCount(rows.Length);
        return new(vm, playback, output, settings, clip, launched);
    }

    [Theory]
    // the row carries nothing: the list's, and where the list has none the app's (volume 80 %, sound on, wide)
    [InlineData("", "", 80, 0, false, false, true, null)]
    [InlineData("52=70>53=20>54=3>56=" + ThirdScreen + ">", "", 70, 20, true, true, false, ThirdScreen)]
    // one field of the row
    [InlineData("52=70>54=5>", "52=60>", 60, 0, true, false, true, null)]
    [InlineData("52=70>54=6>", "52=60>", 60, 0, false, true, true, null)]
    [InlineData("52=70>54=0>", "52=60>", 60, 0, false, false, false, null)]
    [InlineData("52=70>54=4>", "54=5>", 70, 0, true, false, true, null)]
    [InlineData("52=70>53=20>54=4>56=" + ThirdScreen + ">", "52=60>", 60, 20, false, false, true, ThirdScreen)]
    [InlineData("52=70>53=20>54=4>", "53=0>", 70, 0, false, false, true, null)]
    [InlineData("52=70>54=4>", "56=" + ThirdScreen + ">", 70, 0, false, false, true, ThirdScreen)]
    // field 54 is one field: a row that carries it gives all three flags
    [InlineData("52=70>54=5>", "54=2>", 70, 0, false, true, false, null)]
    [InlineData("52=70>54=7>", "54=0>", 70, 0, false, false, false, null)]
    // a value out of range is not carried
    [InlineData("52=70>54=5>", "52=150>54=-1>", 70, 0, true, false, true, null)]
    // the list has no media fields: the app's own values
    [InlineData("21=1>", "52=60>", 60, 0, false, false, true, null)]
    [InlineData("21=1>", "54=2>", 80, 0, false, true, false, null)]
    // the row carries everything
    [InlineData("52=70>53=20>54=5>56=main>", "52=10>53=-20>54=2>56=" + ThirdScreen + ">", 10, -20, false, true, false, ThirdScreen)]
    public async Task MediaRow_AFieldItDoesNotCarry_IsTheLists(string header, string row, int volume, int balance, bool muted, bool repeat, bool wide, string? display)
    {
        using var folder = TempSettingsFolder.Create();
        using var rig = await OpenMediaListAsync(folder, header, row);
        rig.Vm.OutputItem = rig.Vm.Queue[0];

        rig.Vm.PlayOutputMediaCommand.Execute(null);

        rig.Playback.Current.State.Should().Be(MediaPlaybackState.Playing);
        rig.Options.Should().Be((volume, balance, muted, repeat, wide, display));
        rig.Output.Current.Display!.Id.Should().Be(display ?? UsualDisplay.Id);
    }

    // The WinForms order (MonitorLayout.ResolveMedia): the row's monitor when it is there, else the list's, else the output's.
    [Fact]
    public async Task MediaRow_WhoseMonitorIsNotThere_OpensOnTheLists()
    {
        using var folder = TempSettingsFolder.Create();
        using var rig = await OpenMediaListAsync(folder, $"56={ThirdScreen}>", @"56=\\.\DISPLAY9>");
        rig.Vm.OutputItem = rig.Vm.Queue[0];

        rig.Vm.PlayOutputMediaCommand.Execute(null);

        rig.Output.Current.Display!.Id.Should().Be(ThirdScreen);
    }

    private static readonly (int, int, bool, bool, bool, string?) SecondRow = (90, -20, false, true, false, null);

    private static Task<MediaRowRig> OpenTwoRowsOfAClipAsync(TempSettingsFolder folder)
        => OpenMediaListAsync(folder, "", "52=10>53=20>54=5>", "52=90>53=-20>54=2>");

    [Theory]
    [InlineData("playing")]
    [InlineData("paused")]
    [InlineData("stopped")]
    public async Task OutputPlayButton_TheSameClipInTheNextRow_PlaysWithThatRowsOptions(string first)
    {
        using var folder = TempSettingsFolder.Create();
        using var rig = await OpenTwoRowsOfAClipAsync(folder);
        rig.Vm.OutputItem = rig.Vm.Queue[0];
        rig.Vm.PlayOutputMediaCommand.Execute(null);
        rig.Options.Should().Be((10, 20, true, false, true, (string?)null));
        if (first == "paused") rig.Vm.PlayOutputMediaCommand.Execute(null);
        if (first == "stopped") rig.Vm.Media.StopCommand.Execute(null);

        rig.Vm.OutputItem = rig.Vm.Queue[1];
        rig.Vm.PlayOutputMediaCommand.Execute(null);

        rig.Options.Should().Be(SecondRow);
        rig.Playback.Current.State.Should().Be(first == "playing" ? MediaPlaybackState.Paused : MediaPlaybackState.Playing, "it is the play/pause button");
    }

    [Fact]
    public async Task OutputPlayButton_TheSameRow_KeepsWhatTheOperatorChangedMeanwhile()
    {
        using var folder = TempSettingsFolder.Create();
        using var rig = await OpenTwoRowsOfAClipAsync(folder);
        rig.Vm.OutputItem = rig.Vm.Queue[0];
        rig.Vm.PlayOutputMediaCommand.Execute(null);
        rig.Vm.Media.ToggleMuteCommand.Execute(null);

        rig.Vm.PlayOutputMediaCommand.Execute(null);
        rig.Vm.PlayOutputMediaCommand.Execute(null);

        rig.Playback.Current.State.Should().Be(MediaPlaybackState.Playing);
        rig.Playback.Current.IsMuted.Should().BeFalse("the row's mute must not come back with each press");
    }

    [Theory]
    [InlineData("", "56=" + ThirdScreen + ">", ThirdScreen)]
    [InlineData("56=" + ThirdScreen + ">", "", "main")]
    public async Task OutputPlayButton_TheSameClipWithAnotherMonitor_MovesTheOutput(string first, string second, string display)
    {
        using var folder = TempSettingsFolder.Create();
        using var rig = await OpenMediaListAsync(folder, "", first, second);
        rig.Vm.OutputItem = rig.Vm.Queue[0];
        rig.Vm.PlayOutputMediaCommand.Execute(null);
        rig.Output.Current.Display!.Id.Should().NotBe(display);

        rig.Vm.OutputItem = rig.Vm.Queue[1];
        rig.Vm.PlayOutputMediaCommand.Execute(null);

        rig.Output.Current.Display!.Id.Should().Be(display);
    }

    [Fact]
    public async Task NextRowGoesLiveWithTheSameClip_ThePlayingClipTakesThatRowsOptions()
    {
        using var folder = TempSettingsFolder.Create();
        using var rig = await OpenTwoRowsOfAClipAsync(folder);
        rig.Vm.SelectedItem = rig.Vm.Queue[0];
        await rig.Vm.GoLiveCommand.ExecuteAsync(null);
        rig.Vm.PlayOutputMediaCommand.Execute(null);
        rig.Options.Should().Be((10, 20, true, false, true, (string?)null));

        await rig.Vm.NextOutputItemCommand.ExecuteAsync(null);

        rig.Vm.LiveRow.Should().BeSameAs(rig.Vm.Queue[1]);
        rig.Playback.Current.State.Should().Be(MediaPlaybackState.Playing, "the same clip goes on, as in Axicultuss");
        rig.Options.Should().Be(SecondRow);
    }

    [Fact]
    public async Task ItsOwnRowGoesLive_ThePlayingClipKeepsThePagesVolume()
    {
        using var folder = TempSettingsFolder.Create();
        using var rig = await OpenTwoRowsOfAClipAsync(folder);
        rig.Vm.SelectedItem = rig.Vm.Queue[0];
        rig.Vm.Media.PagePlayCommand.Execute(null);
        rig.Playback.Current.State.Should().Be(MediaPlaybackState.Playing);
        rig.Options.Volume.Should().Be(10);
        rig.Vm.Media.PageVolume = 30;

        await rig.Vm.GoLiveCommand.ExecuteAsync(null);

        rig.Vm.LiveRow.Should().BeSameAs(rig.Vm.Queue[0]);
        rig.Playback.Current.State.Should().Be(MediaPlaybackState.Playing);
        rig.Options.Volume.Should().Be(30, "the same options again change nothing");
    }

    [Fact]
    public async Task RestartOfTheNextRowWithTheSameClip_PlaysWithThatRowsOptions()
    {
        using var folder = TempSettingsFolder.Create();
        using var rig = await OpenTwoRowsOfAClipAsync(folder);
        rig.Vm.SelectedItem = rig.Vm.Queue[0];
        await rig.Vm.GoLiveCommand.ExecuteAsync(null);
        rig.Vm.PlayOutputMediaCommand.Execute(null);
        rig.Vm.Media.StopCommand.Execute(null);
        await rig.Vm.NextOutputItemCommand.ExecuteAsync(null);

        await rig.Vm.RestartCurrentItemCommand.ExecuteAsync(null);

        rig.Playback.Current.State.Should().Be(MediaPlaybackState.Playing);
        rig.Options.Should().Be(SecondRow);
    }

    [Fact]
    public async Task TheSameClipSelectedInAnotherRowWhileItPlayed_IsThatRowsAfterTheStop()
    {
        using var folder = TempSettingsFolder.Create();
        using var rig = await OpenTwoRowsOfAClipAsync(folder);
        rig.Vm.SelectedItem = rig.Vm.Queue[0];
        rig.Vm.Media.PlayPauseCommand.Execute(null);
        rig.Vm.SelectedItem = rig.Vm.Queue[1];

        rig.Vm.Media.StopCommand.Execute(null);
        rig.Vm.Media.PlayPauseCommand.Execute(null);

        rig.Options.Should().Be(SecondRow);
    }

    // substitute: what else could be played: the default media of the list's header, of the settings, or a file of the
    // row's name in the media folder.
    private static async Task<(MediaRowRig Rig, string Other)> OpenListWithAMissingClipAsync(TempSettingsFolder folder, string substitute)
    {
        string media = Directory.CreateDirectory(Path.Combine(folder.Root, "Media")).FullName;
        string other = Path.Combine(media, substitute == "same name" ? "clip.mp4" : "other.mp4");
        File.WriteAllText(other, "test media placeholder");
        var rig = await OpenMediaListAsync(folder, substitute == "list" ? $"50=2>51={other}>" : "", "");
        rig.Settings.Set(AxicultusSettingKeys.MediaDirectory, media).Succeeded.Should().BeTrue();
        if (substitute == "settings") rig.Settings.Set(AxicultusSettingKeys.DefaultMediaPath, other).Succeeded.Should().BeTrue();
        File.Delete(rig.Clip);
        return (rig, other);
    }

    [Theory]
    [InlineData("list", "output")]
    [InlineData("list", "panel")]
    [InlineData("list", "player")]
    [InlineData("settings", "output")]
    [InlineData("settings", "panel")]
    [InlineData("settings", "player")]
    [InlineData("same name", "output")]
    [InlineData("same name", "panel")]
    [InlineData("same name", "player")]
    [InlineData("none", "output")]
    [InlineData("none", "panel")]
    [InlineData("none", "player")]
    public async Task MediaRow_WhoseFileIsMissing_PlaysNothing_AndNamesTheFile(string substitute, string how)
    {
        using var folder = TempSettingsFolder.Create();
        var (rig, _) = await OpenListWithAMissingClipAsync(folder, substitute);
        using var _1 = rig;
        rig.Vm.SelectedItem = rig.Vm.OutputItem = rig.Vm.Queue[0];
        var command = how switch
        {
            "output" => rig.Vm.PlaySelectedWorshipMediaOnOutputCommand,
            "panel" => rig.Vm.PlayOutputMediaCommand,
            _ => rig.Vm.PlaySelectedWorshipMediaCommand,
        };

        command.CanExecute(null).Should().BeTrue("a dead button would not say what is wrong");
        command.Execute(null);

        rig.Playback.Current.State.Should().NotBe(MediaPlaybackState.Playing);
        rig.Playback.Current.Source.Should().BeOneOf(rig.Clip, "");
        rig.Launched.Should().BeEmpty();
        rig.Output.Current.IsOpen.Should().BeFalse();
        rig.Vm.StatusText.Should().Be(UiText.Format("MainViewModel", how == "player" ? "MediaFileNotFound" : "OutputMediaNotFound", rig.Clip));
    }

    // a126: the row's double click and its menu's Play Media: a sound file plays here, a video in Windows' player.
    private static (string Song, string Second, LiveQueueItem[] Rows) OpenSoundRows(TempSettingsFolder folder, MediaRowRig rig)
    {
        string song = Path.Combine(folder.Root, "song.mp3"), second = Path.Combine(folder.Root, "second.mp3");
        File.WriteAllText(song, "test media placeholder");
        File.WriteAllText(second, "test media placeholder");
        LiveQueueItem Row(string file, string format) => new($"media:{file}", Path.GetFileName(file), LiveItemKinds.Media)
            { ContentPath = file, FormatData = format, UseIndividualFormatting = true };
        rig.Vm.LoadQueue([rig.Vm.Queue[0], Row(song, "52=10>53=20>54=7>"), Row(second, "52=90>53=-20>54=4>")]);
        return (song, second, [.. rig.Vm.Queue]);
    }

    private static async Task PlayRowAsync(MediaRowRig rig, LiveQueueItem row, string how)
    {
        rig.Vm.SelectedItem = row;
        if (how == "menu") rig.Vm.PlaySelectedWorshipMediaCommand.Execute(null);
        else await rig.Vm.WorshipListDoubleClickCommand.ExecuteAsync(null);
    }

    [Theory]
    [InlineData("double click", "nothing")]
    [InlineData("menu", "nothing")]
    [InlineData("double click", "itself")]
    [InlineData("double click", "itself paused")]
    [InlineData("menu", "another sound")]
    public async Task SoundFileRow_PlaysInTheApp_WithTheRowsOptions(string how, string playing)
    {
        using var folder = TempSettingsFolder.Create();
        using var rig = await OpenMediaListAsync(folder, "", "");
        var (song, second, rows) = OpenSoundRows(folder, rig);
        if (playing != "nothing")
        {
            rig.Vm.SelectedItem = playing == "another sound" ? rows[2] : rows[1];
            rig.Vm.Media.PlayPauseCommand.Execute(null);
            rig.Playback.Current.Source.Should().Be(playing == "another sound" ? second : song);
            rig.Playback.Current.State.Should().Be(MediaPlaybackState.Playing);
            rig.Playback.ReportFilePosition(rig.Playback.Current.Source, TimeSpan.FromSeconds(7), TimeSpan.FromSeconds(60));
            if (playing == "itself paused") rig.Vm.Media.PlayPauseCommand.Execute(null);
        }

        await PlayRowAsync(rig, rows[1], how);

        rig.Launched.Should().BeEmpty("no other program is started");
        rig.Playback.Current.State.Should().Be(MediaPlaybackState.Playing);
        rig.Playback.Current.Source.Should().Be(song);
        rig.Playback.Current.Position.Should().Be(TimeSpan.Zero);
        rig.Options.Should().Be((10, 20, true, true, true, (string?)null));
        rig.Output.Current.IsOpen.Should().BeFalse();
        rig.Vm.OutputItem.Should().BeNull();
        rig.Vm.StatusText.Should().Be(UiText.Format("MainViewModel", "MediaPlaying", "song.mp3"));
    }

    [Theory]
    [InlineData("double click")]
    [InlineData("menu")]
    public async Task SoundFileRow_WhoseFileIsMissing_PlaysNothing_AndNamesTheFile(string how)
    {
        using var folder = TempSettingsFolder.Create();
        using var rig = await OpenMediaListAsync(folder, "", "");
        var (song, _, rows) = OpenSoundRows(folder, rig);
        File.Delete(song);

        await PlayRowAsync(rig, rows[1], how);

        rig.Launched.Should().BeEmpty();
        rig.Playback.Current.State.Should().NotBe(MediaPlaybackState.Playing);
        rig.Vm.StatusText.Should().Be(UiText.Format("MainViewModel", "MediaFileNotFound", song));
    }

    // The menu's Play Media on a row that is no media row: the medium linked to it, with the options the output's play button uses.
    private static LiveQueueItem SongRow(MediaRowRig rig, TempSettingsFolder folder, string linked, string extension, out string file)
    {
        string media = Path.Combine(folder.Root, "Media");
        Directory.CreateDirectory(media);
        rig.Settings.Set(AxicultusSettingKeys.MediaDirectory, media);
        file = Path.Combine(media, (linked == "title" ? "Grace" : "linked") + extension);
        File.WriteAllText(file, "test media placeholder");
        if (linked == "default") rig.Settings.Set(AxicultusSettingKeys.DefaultMediaPath, file);
        string format = (linked == "own" ? $"50=2>51={file}>" : "") + "52=10>53=20>54=7>";
        rig.Vm.LoadQueue([.. rig.Vm.Queue, new LiveQueueItem("song:grace", "Grace", LiveItemKinds.Song)
            { Lyrics = "Grace lyrics", FormatData = format, UseIndividualFormatting = true }]);
        return rig.Vm.Queue[^1];
    }

    [Theory]
    [InlineData("own")]
    [InlineData("default")]
    [InlineData("title")]
    public async Task SongRowMenu_ALinkedSoundFile_PlaysInTheApp_WithTheOptionsOfTheOutputPlay(string linked)
    {
        using var folder = TempSettingsFolder.Create();
        using var rig = await OpenMediaListAsync(folder, "", "");
        var song = SongRow(rig, folder, linked, ".mp3", out string file);

        await PlayRowAsync(rig, song, "menu");

        rig.Launched.Should().BeEmpty("no other program is started");
        rig.Playback.Current.State.Should().Be(MediaPlaybackState.Playing);
        rig.Playback.Current.Source.Should().Be(file);
        var options = rig.Options;
        options.Should().Be((10, 20, true, true, true, (string?)null));
        rig.Output.Current.IsOpen.Should().BeFalse();
        rig.Vm.OutputItem.Should().BeNull();
        rig.Vm.StatusText.Should().Be(UiText.Format("MainViewModel", "MediaPlaying", Path.GetFileName(file)));

        rig.Vm.Media.Unload();
        rig.Vm.OutputItem = song;
        rig.Vm.PlayOutputMediaCommand.Execute(null);
        rig.Playback.Current.Source.Should().Be(file);
        rig.Options.Should().Be(options, "one rule for the options");
    }

    [Fact]
    public async Task SongRowMenu_ALinkedVideo_GoesToWindowsPlayer()
    {
        using var folder = TempSettingsFolder.Create();
        using var rig = await OpenMediaListAsync(folder, "", "");
        var song = SongRow(rig, folder, "own", ".mp4", out string file);

        await PlayRowAsync(rig, song, "menu");

        rig.Launched.Should().Equal(file);
        rig.Playback.Current.State.Should().NotBe(MediaPlaybackState.Playing);
    }

    // The song's double click is no Play Media: it sends the song, and its linked sound waits for the play button.
    [Fact]
    public async Task SongRowDoubleClick_SendsTheSong_AndPlaysNoLinkedSound()
    {
        using var folder = TempSettingsFolder.Create();
        using var rig = await OpenMediaListAsync(folder, "", "");
        var song = SongRow(rig, folder, "own", ".mp3", out _);

        await PlayRowAsync(rig, song, "double click");

        rig.Vm.IsShowRunning.Should().BeTrue();
        rig.Vm.Session.Current.CurrentItemId.Should().Be(song.Id);
        rig.Launched.Should().BeEmpty();
        rig.Playback.Current.State.Should().NotBe(MediaPlaybackState.Playing);
    }

    // What the show sounds is not taken away, nor started again: the file goes to Windows' player.
    [Theory]
    [InlineData("song", "itself", false)]
    [InlineData("song", "a sound row", false)]
    [InlineData("song", "a sound row", true)]
    [InlineData("sound row", "itself", false)]
    [InlineData("sound row", "a sound row", false)]
    [InlineData("sound row", "a song row", false)]
    public async Task PlayMedia_WhileTheLiveRowsOwnSoundPlays_GoesToWindowsPlayer(string live, string pressed, bool paused)
    {
        using var folder = TempSettingsFolder.Create();
        using var rig = await OpenMediaListAsync(folder, "", "");
        var (sound, second, _) = OpenSoundRows(folder, rig);
        SongRow(rig, folder, "own", ".mp3", out string linked);
        var (firstRow, secondRow, song) = (rig.Vm.Queue[1], rig.Vm.Queue[2], rig.Vm.Queue[3]);
        var (liveRow, liveFile) = live == "song" ? (song, linked) : (firstRow, sound);
        rig.Vm.SelectedItem = liveRow;
        await rig.Vm.GoLiveCommand.ExecuteAsync(null);
        rig.Vm.PlayOutputMediaCommand.Execute(null);
        rig.Playback.ReportFilePosition(liveFile, TimeSpan.FromSeconds(7), TimeSpan.FromSeconds(60));
        if (paused) rig.Vm.PlayOutputMediaCommand.Execute(null);
        var before = rig.Playback.Current;
        (before.Source, before.State).Should().Be((liveFile, paused ? MediaPlaybackState.Paused : MediaPlaybackState.Playing));
        var session = rig.Vm.Session.Current;

        var (row, file) = pressed switch { "itself" => (liveRow, liveFile), "a song row" => (song, linked), _ => (secondRow, second) };
        await PlayRowAsync(rig, row, ReferenceEquals(row, song) ? "menu" : "double click");

        rig.Launched.Should().Equal(file);
        rig.Playback.Current.Should().Be(before);
        rig.Vm.Session.Current.Should().Be(session);
        rig.Vm.LiveRow.Should().BeSameAs(liveRow);
    }

    // The live row was taken off the list: what is live still has the player.
    [Fact]
    public async Task PlayMedia_WhileTheSoundOfALiveRowThatLeftTheListPlays_GoesToWindowsPlayer()
    {
        using var folder = TempSettingsFolder.Create();
        using var rig = await OpenMediaListAsync(folder, "", "");
        var (song, second, rows) = OpenSoundRows(folder, rig);
        rig.Vm.SelectedItem = rows[1];
        await rig.Vm.GoLiveCommand.ExecuteAsync(null);
        rig.Vm.PlayOutputMediaCommand.Execute(null);
        rig.Vm.LoadQueue([rows[0], rows[2]]);
        rig.Vm.LiveRow.Should().BeNull();
        var before = rig.Playback.Current;
        (before.Source, before.State).Should().Be((song, MediaPlaybackState.Playing));

        await PlayRowAsync(rig, rig.Vm.Queue[1], "double click");

        rig.Launched.Should().Equal(second);
        rig.Playback.Current.Should().Be(before);
    }

    // No show runs, and the video of the output pane is stopped: nobody sees it.
    [Fact]
    public async Task SongRowMenu_WithoutAShow_WhileTheOutputPanesVideoIsStopped_PlaysInTheApp()
    {
        using var folder = TempSettingsFolder.Create();
        using var rig = await OpenMediaListAsync(folder, "", "");
        var song = SongRow(rig, folder, "own", ".mp3", out string file);
        rig.Vm.SelectedItem = song;
        rig.Vm.OutputItem = rig.Vm.Queue[0];
        rig.Vm.PlayOutputMediaCommand.Execute(null);
        rig.Vm.Media.StopCommand.Execute(null);
        rig.Vm.IsShowRunning.Should().BeFalse();
        rig.Vm.Media.HasSentVideo.Should().BeTrue();

        rig.Vm.PlaySelectedWorshipMediaCommand.Execute(null);

        rig.Launched.Should().BeEmpty();
        (rig.Playback.Current.Source, rig.Playback.Current.State).Should().Be((file, MediaPlaybackState.Playing));
    }

    [Fact]
    public async Task SoundRow_InAShow_WhileASoundPlaysThatIsNotTheLiveRows_ReplacesIt()
    {
        using var folder = TempSettingsFolder.Create();
        using var rig = await OpenMediaListAsync(folder, "", "");
        var (song, second, rows) = OpenSoundRows(folder, rig);
        rig.Vm.LoadQueue([.. rows, new LiveQueueItem("text", "Text", LiveItemKinds.Song) { Lyrics = "one" }]);
        rig.Vm.SelectedItem = rig.Vm.Queue[3];
        await rig.Vm.GoLiveCommand.ExecuteAsync(null);
        foreach (var (row, file) in new[] { (1, song), (2, second), (2, second) })
        {
            await PlayRowAsync(rig, rig.Vm.Queue[row], "double click");
            (rig.Playback.Current.Source, rig.Playback.Current.State, rig.Playback.Current.Position).Should().Be((file, MediaPlaybackState.Playing, TimeSpan.Zero));
            rig.Playback.ReportFilePosition(file, TimeSpan.FromSeconds(7), TimeSpan.FromSeconds(60));
        }

        rig.Launched.Should().BeEmpty();
        rig.Vm.LiveRow.Should().BeSameAs(rig.Vm.Queue[3]);
    }

    // a128: a sent video that waits for its row while another is live is seen by nobody: it gives the player up, as for a selected clip.
    [Fact]
    public async Task SongRowMenu_WhileTheSentVideoWaitsForItsRow_PlaysInTheApp()
    {
        using var folder = TempSettingsFolder.Create();
        using var rig = await OpenMediaListAsync(folder, "", "");
        var song = SongRow(rig, folder, "own", ".mp3", out string file);
        rig.Vm.LoadQueue([.. rig.Vm.Queue, new LiveQueueItem("text", "Text", LiveItemKinds.Song) { Lyrics = "one" }]);
        rig.Vm.SelectedItem = rig.Vm.Queue[0];
        await rig.Vm.GoLiveCommand.ExecuteAsync(null);
        rig.Vm.PlayOutputMediaCommand.Execute(null);
        rig.Vm.PlayOutputMediaCommand.Execute(null);
        rig.Vm.SelectedItem = rig.Vm.Queue[2];
        await rig.Vm.GoLiveCommand.ExecuteAsync(null);
        rig.Playback.Current.Source.Should().Be(rig.Clip, "it waits, paused");

        await PlayRowAsync(rig, rig.Vm.Queue[1], "menu");

        rig.Launched.Should().BeEmpty();
        (rig.Playback.Current.Source, rig.Playback.Current.State).Should().Be((file, MediaPlaybackState.Playing));
    }

    private sealed class NothingOpens : IMediaPlaybackBackend
    {
        public void Load(MediaPlaybackSnapshot snapshot) => throw new MediaPlaybackException("no decoder");
        public void Play() { }
        public void Pause() { }
        public void Stop() { }
        public void Seek(TimeSpan position) { }
        public void ApplySettings(MediaPlaybackSnapshot snapshot) { }
        public void Unload() { }
    }

    // A sound file the app cannot open goes to Windows' player, whether that is known at once or a moment after the press.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SoundFileRow_TheAppCannotOpen_GoesToWindowsPlayer(bool later)
    {
        using var folder = TempSettingsFolder.Create();
        using var rig = await OpenMediaListAsync(folder, later ? new NoOpMediaPlaybackBackend() : new NothingOpens(), "", "");
        var (song, _, rows) = OpenSoundRows(folder, rig);

        await PlayRowAsync(rig, rows[1], "double click");
        if (later) rig.Playback.ReportFileFailure(song, new MediaPlaybackException("no decoder"));

        rig.Launched.Should().Equal(song);
        rig.Playback.Current.State.Should().Be(MediaPlaybackState.Failed);
        rig.Vm.StatusText.Should().Be(UiText.Format("MainViewModel", "MediaPlaying", "song.mp3"));
    }

    // Only that press: the same file started by the play button shows its failure, as before.
    [Fact]
    public async Task SoundFileRow_StoppedAndStartedByThePlayButton_ItsFailureStartsNoOtherProgram()
    {
        using var folder = TempSettingsFolder.Create();
        using var rig = await OpenMediaListAsync(folder, "", "");
        var (song, _, rows) = OpenSoundRows(folder, rig);
        await PlayRowAsync(rig, rows[1], "double click");
        rig.Vm.Media.StopCommand.Execute(null);
        rig.Vm.Media.PlayPauseCommand.Execute(null);

        rig.Playback.ReportFileFailure(song, new MediaPlaybackException("no decoder"));

        rig.Launched.Should().BeEmpty();
    }

    // There is one player: the camera or the video the audience sees is not taken off the output for a sound.
    [Theory]
    [InlineData("video", "double click")]
    [InlineData("paused video", "menu")]
    [InlineData("camera", "double click")]
    [InlineData("video", "song row menu")]
    [InlineData("ready video, sent live", "double click")]
    [InlineData("stopped video, sent live", "double click")]
    [InlineData("ready video, sent live", "song row menu")]
    public async Task SoundFileRow_WhileThePlayerShowsAPicture_GoesToWindowsPlayer(string shown, string how)
    {
        using var folder = TempSettingsFolder.Create();
        using var rig = await OpenMediaListAsync(folder, "", "");
        var (song, _, rows) = OpenSoundRows(folder, rig);
        var row = how == "song row menu" ? SongRow(rig, folder, "own", ".mp3", out song) : rows[1];
        if (shown == "camera") rig.Vm.ToggleOutputCameraCommand.Execute(null);
        else if (shown.EndsWith("sent live"))
        {
            rig.Vm.SelectedItem = rig.Vm.Queue[0];
            await rig.Vm.GoLiveCommand.ExecuteAsync(null);
            if (shown.StartsWith("stopped")) { rig.Vm.PlayOutputMediaCommand.Execute(null); rig.Vm.Media.StopCommand.Execute(null); }
        }
        else
        {
            rig.Vm.OutputItem = rows[0];
            rig.Vm.PlayOutputMediaCommand.Execute(null);
            if (shown == "paused video") rig.Vm.PlayOutputMediaCommand.Execute(null);
        }
        string source = rig.Playback.Current.Source;
        var state = rig.Playback.Current.State;
        string? sentFor = rig.Playback.Current.SentFor;
        state.Should().Be(shown.Split(' ')[0] switch { "paused" => MediaPlaybackState.Paused, "ready" => MediaPlaybackState.Ready, "stopped" => MediaPlaybackState.Stopped, _ => MediaPlaybackState.Playing });

        await PlayRowAsync(rig, row, how == "song row menu" ? "menu" : how);

        rig.Launched.Should().Equal(song);
        rig.Playback.Current.Source.Should().Be(source);
        rig.Playback.Current.State.Should().Be(state);
        rig.Playback.Current.SentFor.Should().Be(sentFor);
    }

    [Fact]
    public async Task MediaRow_WhoseFileIsMissing_GoesLive_AndTheDefaultMediaDoesNotPlayOnInItsPlace()
    {
        using var folder = TempSettingsFolder.Create();
        var (rig, other) = await OpenListWithAMissingClipAsync(folder, "list");
        using var _1 = rig;
        rig.Vm.LoadQueue([new LiveQueueItem("song", "Song", LiveItemKinds.Song) { Lyrics = "one" }, rig.Vm.Queue[0]]);
        rig.Vm.SelectedItem = rig.Vm.Queue[0];
        await rig.Vm.GoLiveCommand.ExecuteAsync(null);
        rig.Vm.PlayOutputMediaCommand.Execute(null);
        rig.Playback.Current.Source.Should().Be(other, "the default media is for an item that has none of its own");
        rig.Playback.Current.State.Should().Be(MediaPlaybackState.Playing);

        await rig.Vm.NextOutputItemCommand.ExecuteAsync(null);
        rig.Playback.Current.Source.Should().NotBe(other);
        await rig.Vm.RestartCurrentItemCommand.ExecuteAsync(null);

        rig.Playback.Current.State.Should().NotBe(MediaPlaybackState.Playing);
        rig.Vm.StatusText.Should().Be(UiText.Format("MainViewModel", "OutputMediaNotFound", rig.Clip));
    }

    [Theory]
    [InlineData("go live")]
    [InlineData("next")]
    public async Task MediaRow_WhoseFileIsMissing_SentLive_NamesTheFile(string how)
    {
        using var folder = TempSettingsFolder.Create();
        var (rig, _) = await OpenListWithAMissingClipAsync(folder, "list");
        using var _1 = rig;
        rig.Vm.LoadQueue([new LiveQueueItem("song", "Song", LiveItemKinds.Song) { Lyrics = "one" }, rig.Vm.Queue[0]]);
        rig.Vm.SelectedItem = rig.Vm.Queue[how == "next" ? 0 : 1];
        await rig.Vm.GoLiveCommand.ExecuteAsync(null);
        if (how == "next")
        {
            rig.Vm.StatusText.Should().StartWith(UiText.Format("MainViewModel", "LiveStatus", "Song", ""));
            await rig.Vm.NextOutputItemCommand.ExecuteAsync(null);
        }

        rig.Vm.LiveRow.Should().BeSameAs(rig.Vm.Queue[1]);
        rig.Vm.StatusText.Should().Be(UiText.Format("MainViewModel", "OutputMediaNotFound", rig.Clip));
    }

    // Space, Enter and the player's own button play the loaded clip and ask no row: the options must be there when the row goes live.
    [Theory]
    [InlineData("ended", "space", true)]
    [InlineData("ended", "space", false)]
    [InlineData("ended", "player", true)]
    [InlineData("ended", "player", false)]
    [InlineData("stopped", "space", true)]
    [InlineData("stopped", "space", false)]
    [InlineData("stopped", "player", true)]
    [InlineData("stopped", "player", false)]
    [InlineData("paused", "space", true)]
    [InlineData("paused", "space", false)]
    [InlineData("paused", "player", true)]
    [InlineData("paused", "player", false)]
    public async Task NextRowGoesLiveWithTheSameClip_NotPlaying_ThePlayersOwnKeysPlayItWithThatRowsOptions(string first, string how, bool firstMuted)
    {
        using var folder = TempSettingsFolder.Create();
        string muted = "52=10>53=20>54=5>", loud = "52=90>53=-20>54=4>";
        using var rig = await OpenMediaListAsync(folder, "", firstMuted ? muted : loud, firstMuted ? loud : muted);
        rig.Vm.SelectedItem = rig.Vm.Queue[0];
        await rig.Vm.GoLiveCommand.ExecuteAsync(null);
        rig.Vm.PlayOutputMediaCommand.Execute(null);
        rig.Playback.Current.IsMuted.Should().Be(firstMuted);
        if (first == "ended") rig.Playback.ReportFileEnded(rig.Clip);
        else if (first == "stopped") rig.Vm.Media.StopCommand.Execute(null);
        else rig.Vm.Media.PlayPauseCommand.Execute(null);

        await rig.Vm.NextOutputItemCommand.ExecuteAsync(null);
        rig.Vm.LiveRow.Should().BeSameAs(rig.Vm.Queue[1]);
        PressPlay(rig, how);

        rig.Playback.Current.State.Should().Be(MediaPlaybackState.Playing);
        rig.Options.Should().Be(firstMuted ? (90, -20, false, false, true, (string?)null) : (10, 20, true, false, true, null));
    }

    private static void PressPlay(MediaRowRig rig, string how)
    {
        if (how == "space") rig.Vm.TryHandleMediaKey(System.Windows.Input.Key.Space, false, false, false).Should().BeTrue();
        else rig.Vm.Media.PlayPauseCommand.Execute(null);
    }

    [Theory]
    [InlineData("space")]
    [InlineData("player")]
    public async Task TheSameRowGoesLiveAgain_Stopped_KeepsTheMuteTheOperatorSet(string how)
    {
        using var folder = TempSettingsFolder.Create();
        using var rig = await OpenTwoRowsOfAClipAsync(folder);
        rig.Vm.SelectedItem = rig.Vm.Queue[0];
        await rig.Vm.GoLiveCommand.ExecuteAsync(null);
        rig.Vm.PlayOutputMediaCommand.Execute(null);
        rig.Vm.Media.ToggleMuteCommand.Execute(null);
        rig.Vm.Media.StopCommand.Execute(null);

        rig.Vm.SelectedItem = rig.Vm.Queue[0];
        await rig.Vm.GoLiveCommand.ExecuteAsync(null);
        rig.Vm.LiveRow.Should().BeSameAs(rig.Vm.Queue[0]);
        PressPlay(rig, how);

        rig.Playback.Current.State.Should().Be(MediaPlaybackState.Playing);
        rig.Playback.Current.IsMuted.Should().BeFalse("the row's own mute is on; the operator took it off");
    }

    // ── After the review ──────────────────────────────────────────────────────────────────────────

    // Another list, opened after the first one of the rig.
    private static async Task OpenNextListAsync(TempSettingsFolder folder, MediaRowRig rig, string header, params string[] rows)
    {
        var (_, lists) = SharedListFolder(folder);
        new ServiceListDocument(2, "x", header, "", [.. Array.ConvertAll(rows, row => new ServiceListEntry("M1", rig.Clip, "", row))])
            .SaveNew(Path.Combine(lists, "next.json"));
        await rig.Vm.LoadWorshipListAsync("next");
        rig.Vm.Queue.Should().HaveCount(rows.Length);
    }

    private const string MutedList = "50=0>52=70>54=1>";

    // The setting that holds the list's default stays when the next list has none: it must not reach that list's rows field by field.
    [Theory]
    [InlineData("")]
    [InlineData("21=1>")]
    public async Task MediaRow_OfAListWithoutMediaFields_TakesNothingFromTheListBefore(string header)
    {
        using var folder = TempSettingsFolder.Create();
        using var rig = await OpenMediaListAsync(folder, MutedList, "52=50>");
        rig.Vm.OutputItem = rig.Vm.Queue[0];
        rig.Vm.PlayOutputMediaCommand.Execute(null);
        rig.Options.Should().Be((50, 0, true, false, false, (string?)null));
        rig.Vm.Media.Unload();
        await OpenNextListAsync(folder, rig, header, "52=60>");
        rig.Vm.OutputItem = rig.Vm.Queue[0];

        rig.Vm.PlayOutputMediaCommand.Execute(null);

        rig.Options.Should().Be((60, 0, false, false, true, (string?)null));
    }

    [Theory]
    [InlineData("by hand")]
    [InlineData("template")]
    [InlineData("recovered")]
    public async Task MediaRow_TheListsDefaultSetWhileItIsOpen_ReachesTheRowsFields(string how)
    {
        using var folder = TempSettingsFolder.Create();
        using var rig = await OpenMediaListAsync(folder, how == "recovered" ? MutedList : "", "52=60>");
        if (how == "by hand") rig.Vm.SetDefaultMedia(null, new ItemMediaOptions(Volume: 70, Flags: 1));
        else if (how == "template") rig.Vm.ApplySessionFormat(MutedList);
        else rig.Vm.LoadRecoveredQueue([rig.Vm.Queue[0]], "media").Should().BeTrue();
        rig.Vm.OutputItem = rig.Vm.Queue[0];

        rig.Vm.PlayOutputMediaCommand.Execute(null);

        rig.Options.Should().Be((60, 0, true, false, false, (string?)null));
    }

    // Open question for the user: a row that carries no media field still gets the default of the list before. Pinned so that it
    // does not change unnoticed, not because it is wanted.
    [Fact]
    public async Task MediaRow_WithoutAnyField_StillGetsTheDefaultOfTheListBefore()
    {
        using var folder = TempSettingsFolder.Create();
        using var rig = await OpenMediaListAsync(folder, MutedList, "");
        await OpenNextListAsync(folder, rig, "", "");
        rig.Vm.OutputItem = rig.Vm.Queue[0];

        rig.Vm.PlayOutputMediaCommand.Execute(null);

        rig.Options.Should().Be((70, 0, true, false, false, (string?)null));
    }

    [Fact]
    public async Task RowsRecoveredFromAnotherList_TakeNothingFromTheOpenOne()
    {
        using var folder = TempSettingsFolder.Create();
        using var rig = await OpenMediaListAsync(folder, MutedList, "52=60>");
        rig.Vm.LoadRecoveredQueue([rig.Vm.Queue[0]], "another").Should().BeTrue();
        rig.Vm.OutputItem = rig.Vm.Queue[0];

        rig.Vm.PlayOutputMediaCommand.Execute(null);

        rig.Options.Should().Be((60, 0, false, false, true, (string?)null));
    }

    // a140: an old fault of the WinForms app saved a missing balance as -1 in every list: it is the centre, and stays in the file.
    [Theory]
    [InlineData("53=30>", "53=-1>", 0)]
    [InlineData("53=-1>", "52=50>", 0)]
    [InlineData("53=-1>", "53=-1>", 0)]
    [InlineData("53=30>", "53=-2>", -2)]
    public async Task ASavedBalanceOfMinusOne_IsTheCentre_AndIsNotRewritten(string header, string row, int balance)
    {
        using var folder = TempSettingsFolder.Create();
        using var rig = await OpenMediaListAsync(folder, header, row);
        rig.Vm.SelectedItem = rig.Vm.Queue[0];
        rig.Playback.Current.Balance.Should().Be(balance);
        (rig.Vm.Media.PageBalance, rig.Vm.Media.PageBalanceText).Should().Be(((double)balance, balance.ToString(System.Globalization.CultureInfo.InvariantCulture)));

        await rig.Vm.SaveWorshipListAsync("again");
        var (_, lists) = SharedListFolder(folder);
        var saved = ServiceListDocument.Read(File.ReadAllText(Path.Combine(lists, "again.json")));
        ItemMediaOptions.Read(saved.FormatData).Should().Be(ItemMediaOptions.Read(header));
        saved.Items[0].FormatData.Should().Be(row);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AnAppBalanceOfMinusOne_IsTheCentreToo(bool camera)
    {
        using var folder = TempSettingsFolder.Create();
        var settings = folder.CreateSettings();
        var player = new RowRecorder();
        using var playback = new MediaPlaybackService(player, settings);
        if (camera) playback.LoadLiveCamera(TimeSpan.Zero); else playback.Load(new MediaPlaybackRequest("clip.mp4", MediaSourceKind.File, TimeSpan.Zero, "Video"));
        settings.SetValues(new Dictionary<string, object> { ["operator.CameraBalance"] = -1, [AxicultusSettingKeys.MediaBalance.Id] = -0.01 }).Succeeded.Should().BeTrue();
        player.Applied!.Balance.Should().Be(0);
        settings.Current.Operator.CameraBalance.Should().Be(-1);
    }

    private sealed class RowRecorder : IMediaPlaybackBackend
    {
        public List<string> Calls { get; } = [];
        public MediaPlaybackSnapshot? Applied { get; private set; }
        public void Load(MediaPlaybackSnapshot snapshot) => Calls.Add("Load");
        public void Play() => Calls.Add("Play");
        public void Pause() => Calls.Add("Pause");
        public void Stop() => Calls.Add("Stop");
        public void Seek(TimeSpan position) => Calls.Add("Seek");
        public void ApplySettings(MediaPlaybackSnapshot snapshot) { Calls.Add("ApplySettings"); Applied = snapshot; }
        public void Unload() => Calls.Add("Unload");
    }

    [Fact]
    public async Task OutputPlayButton_TheSameClipInTheNextRow_TellsThePlayerOnce_AndGoesOnWhereItWas()
    {
        using var folder = TempSettingsFolder.Create();
        var player = new RowRecorder();
        using var rig = await OpenMediaListAsync(folder, player, "", "52=10>53=20>54=5>", "52=90>53=-20>54=2>");
        rig.Vm.OutputItem = rig.Vm.Queue[0];
        rig.Vm.PlayOutputMediaCommand.Execute(null);
        rig.Playback.ReportFilePosition(rig.Clip, TimeSpan.FromSeconds(7), TimeSpan.FromSeconds(60));
        rig.Vm.PlayOutputMediaCommand.Execute(null);
        player.Calls.Clear();

        rig.Vm.OutputItem = rig.Vm.Queue[1];
        rig.Vm.PlayOutputMediaCommand.Execute(null);

        player.Calls.Should().Equal("ApplySettings", "Play");
        var applied = player.Applied!;
        (applied.Volume, applied.Balance, applied.IsMuted, applied.IsRepeatEnabled, applied.IsWidescreen).Should().Be((90, -20, false, true, false));
        rig.Playback.Current.Position.Should().Be(TimeSpan.FromSeconds(7));

        rig.Vm.OutputItem = rig.Vm.Queue[0];
        rig.Vm.PlayOutputMediaCommand.Execute(null);
        rig.Options.Should().Be((10, 20, true, false, true, (string?)null), "the first row has its own options again");
    }

    // a140: the page's volume is the loaded clip's, like its mute: neither is written into the row, the list or the settings.
    [Fact]
    public async Task ThePagesVolume_IsTheLoadedRows_ReachesThePlayer_AndIsStoredNowhere_AsTheMute()
    {
        using var folder = TempSettingsFolder.Create();
        var player = new RowRecorder();
        using var rig = await OpenMediaListAsync(folder, player, "", "52=80>", "52=60>");
        string other = Path.Combine(folder.Root, "other.mp3");
        File.WriteAllText(other, "test media placeholder");
        rig.Vm.LoadQueue([rig.Vm.Queue[0], rig.Vm.Queue[1] with { ContentPath = other }]);
        var media = rig.Vm.Media;
        var told = new List<string?>();
        media.PropertyChanged += (_, e) => told.Add(e.PropertyName);

        rig.Vm.SelectedItem = rig.Vm.Queue[0];
        (media.PageVolume, media.PageVolumeText, media.CanSetPageVolume).Should().Be((80d, "80", true));
        media.PageToggleMuteCommand.Execute(null);
        player.Calls.Clear();
        told.Clear();
        var settings = rig.Settings.Current;
        media.PageVolume = 30;

        player.Calls.Should().Equal("ApplySettings");
        (player.Applied!.Volume, player.Applied.IsMuted).Should().Be((30, true), "moving it does not turn the sound on");
        (media.PageVolume, media.PageVolumeText).Should().Be((30d, "30"));
        told.Should().Contain([nameof(media.PageVolume), nameof(media.PageVolumeText)]);
        rig.Settings.Current.Should().BeSameAs(settings);
        media.PageVolume = 30.2;
        player.Calls.Should().ContainSingle("the same whole number is no work for the player");

        rig.Vm.SelectedItem = rig.Vm.Queue[1];
        (media.PageVolume, rig.Playback.Current.IsMuted).Should().Be((60d, false), "the other row has its own");
        rig.Vm.SelectedItem = rig.Vm.Queue[0];
        (media.PageVolume, rig.Playback.Current.IsMuted).Should().Be((80d, false), "neither was stored");
        rig.Vm.Queue[0].FormatData.Should().Be("52=80>");
        rig.Settings.Get(AxicultusSettingKeys.MediaVolume).Should().Be(0.8);
    }

    [Fact]
    public async Task ThePagesBalance_IsTheLoadedRows_ReachesThePlayer_AndIsStoredNowhere_AsTheVolume()
    {
        using var folder = TempSettingsFolder.Create();
        var player = new RowRecorder();
        using var rig = await OpenMediaListAsync(folder, player, "", "53=-20>", "53=60>");
        string other = Path.Combine(folder.Root, "other.mp3");
        File.WriteAllText(other, "test media placeholder");
        rig.Vm.LoadQueue([rig.Vm.Queue[0], rig.Vm.Queue[1] with { ContentPath = other }]);
        var media = rig.Vm.Media;
        var told = new List<string?>();
        media.PropertyChanged += (_, e) => told.Add(e.PropertyName);

        rig.Vm.SelectedItem = rig.Vm.Queue[0];
        (media.PageBalance, media.PageBalanceText, media.CanSetPageVolume).Should().Be((-20d, "-20", true));
        player.Calls.Clear();
        told.Clear();
        var settings = rig.Settings.Current;
        media.PageBalance = -100;

        player.Calls.Should().Equal("ApplySettings");
        player.Applied!.Balance.Should().Be(-100);
        (media.PageBalance, media.PageBalanceText).Should().Be((-100d, "-100"));
        told.Should().Contain([nameof(media.PageBalance), nameof(media.PageBalanceText)]);
        rig.Settings.Current.Should().BeSameAs(settings);
        media.PageBalance = 0;
        media.PageBalanceText.Should().Be("0");
        media.PageBalance = 0.2;
        player.Calls.Should().HaveCount(2, "the same whole number is no work for the player");

        rig.Vm.SelectedItem = rig.Vm.Queue[1];
        media.PageBalance.Should().Be(60, "the other row has its own");
        rig.Vm.SelectedItem = rig.Vm.Queue[0];
        media.PageBalance.Should().Be(-20, "it was not stored");
        rig.Vm.Queue[0].FormatData.Should().Be("53=-20>");
        rig.Settings.Get(AxicultusSettingKeys.MediaBalance).Should().Be(0);
    }

    // The media fields 50, 51 and 55 go together: an item with only its own volume has the list's media in every mode.
    [Theory]
    [InlineData("50=0>51=other.mp4>", "52=60>", null)]
    [InlineData("50=1>51=other.mp4>", "52=60>", "Song.mp4")]
    [InlineData("50=2>51=other.mp4>", "52=60>", "other.mp4")]
    [InlineData("50=3>51=other.mp4>55=2>", "52=60>", "<<Capture>>2")]
    [InlineData("50=0>", "51=own.mp4>", "own.mp4")]
    public async Task Song_WithOnlyItsOwnVolume_PlaysTheListsMedia(string header, string format, string? plays)
    {
        using var folder = TempSettingsFolder.Create();
        using var rig = await OpenMediaListAsync(folder, header, "");
        UseMediaFolder(rig, folder, "other.mp4", "Song.mp4", "own.mp4");

        rig.Vm.OutputItem = new LiveQueueItem("song", "Song", LiveItemKinds.Song) { Lyrics = "one", FormatData = format, UseIndividualFormatting = true };
        rig.Vm.PlayOutputMediaCommand.CanExecute(null).Should().Be(plays != null);
        rig.Vm.PlayOutputMediaCommand.Execute(null);

        rig.Playback.Current.State.Should().Be(plays == null ? MediaPlaybackState.Ready : MediaPlaybackState.Playing);
        Path.GetFileName(rig.Playback.Current.Source).Should().Be(plays ?? "clip.mp4", "the selected row's clip stays loaded when nothing plays");
    }

    private static string UseMediaFolder(MediaRowRig rig, TempSettingsFolder folder, params string[] files)
    {
        string media = Directory.CreateDirectory(Path.Combine(folder.Root, "Media")).FullName;
        foreach (string file in files) File.WriteAllText(Path.Combine(media, file), "test media placeholder");
        rig.Settings.Set(AxicultusSettingKeys.MediaDirectory, media).Succeeded.Should().BeTrue();
        return media;
    }

    // Only a media row that names a file has a file of its own; a document's path is no media.
    [Theory]
    [InlineData(LiveItemKinds.PowerPoint, @"C:\a123\gone.pptx")]
    [InlineData(LiveItemKinds.Notice, @"C:\a123\gone.txt")]
    [InlineData(LiveItemKinds.Media, "<<Capture>>1")]
    [InlineData(LiveItemKinds.Media, "")]
    public async Task AnItemWithoutAMediaFileOfItsOwn_StillPlaysTheDefaultMedia(string kind, string path)
    {
        using var folder = TempSettingsFolder.Create();
        using var rig = await OpenMediaListAsync(folder, "50=2>51=other.mp4>", "");
        string media = UseMediaFolder(rig, folder, "other.mp4");

        rig.Vm.OutputItem = new LiveQueueItem("item", "Item", kind) { ContentPath = path };
        rig.Vm.PlayOutputMediaCommand.Execute(null);

        rig.Playback.Current.Source.Should().Be(Path.Combine(media, "other.mp4"));
        rig.Playback.Current.State.Should().Be(MediaPlaybackState.Playing);
    }

    [Fact]
    public async Task TheSameClipSelectedInAnotherRow_StoppedInAShow_StaysTheLiveRows()
    {
        using var folder = TempSettingsFolder.Create();
        using var rig = await OpenTwoRowsOfAClipAsync(folder);
        rig.Vm.SelectedItem = rig.Vm.Queue[0];
        await rig.Vm.GoLiveCommand.ExecuteAsync(null);
        rig.Vm.PlayOutputMediaCommand.Execute(null);
        rig.Vm.SelectedItem = rig.Vm.Queue[1];

        rig.Vm.Media.StopCommand.Execute(null);

        rig.Options.Should().Be((10, 20, true, false, true, (string?)null));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task OutputMovedToARowsMonitorAndBack_IsAsItWas(bool windowed)
    {
        using var folder = TempSettingsFolder.Create();
        using var rig = await OpenMediaListAsync(folder, "", $"56={ThirdScreen}>", "");
        rig.Vm.OpenOutputCommand.Execute(null);
        rig.Output.MoveTo(rig.Output.Current.Display!, windowed);
        rig.Vm.OutputItem = rig.Vm.Queue[0];
        rig.Vm.PlayOutputMediaCommand.Execute(null);
        rig.Vm.PlayOutputMediaCommand.Execute(null); // (paused; the window is on the row's monitor already)
        rig.Output.Current.Placement.IsWindowed.Should().BeFalse();

        rig.Vm.OutputItem = rig.Vm.Queue[1];
        rig.Vm.PlayOutputMediaCommand.Execute(null);

        rig.Output.Current.Display!.Id.Should().Be(UsualDisplay.Id);
        rig.Output.Current.Placement.IsWindowed.Should().Be(windowed);
    }

    // Going live and Restart leave the window on the usual monitor (whether they should is open): the state says so.
    [Theory]
    [InlineData("selected")]
    [InlineData("playing")]
    [InlineData("stopped")]
    [InlineData("restart")]
    public async Task RowWithItsOwnMonitor_LiveOnTheUsualOne_TheStateNamesTheMonitorTheWindowIsOn(string how)
    {
        using var folder = TempSettingsFolder.Create();
        using var rig = await OpenMediaListAsync(folder, "", $"56={ThirdScreen}>", $"56={ThirdScreen}>");
        rig.Vm.SelectedItem = rig.Vm.Queue[0];
        rig.Playback.Current.OutputDisplayId.Should().Be(ThirdScreen, "loaded for that monitor, no window yet");
        await rig.Vm.GoLiveCommand.ExecuteAsync(null);
        if (how != "selected")
        {
            rig.Vm.PlayOutputMediaCommand.Execute(null);
            rig.Output.Current.Display!.Id.Should().Be(ThirdScreen);
            rig.Playback.Current.OutputDisplayId.Should().Be(ThirdScreen);
            if (how != "playing") rig.Vm.Media.StopCommand.Execute(null);
            await rig.Vm.NextOutputItemCommand.ExecuteAsync(null);
            if (how == "restart") await rig.Vm.RestartCurrentItemCommand.ExecuteAsync(null);
        }

        rig.Output.Current.Display!.Id.Should().Be(UsualDisplay.Id);
        rig.Playback.Current.OutputDisplayId.Should().Be(UsualDisplay.Id);

        rig.Vm.PlayOutputMediaCommand.Execute(null);
        rig.Output.Current.Display!.Id.Should().Be(ThirdScreen, "the play button moves it");
        rig.Playback.Current.OutputDisplayId.Should().Be(ThirdScreen);
    }

    // The window does not move here, so nothing but the send itself can name its monitor.
    [Theory]
    [InlineData("live")]
    [InlineData("hidden")]
    [InlineData("restart")]
    public async Task RowWithItsOwnMonitor_SentToAWindowThatStays_TheStateNamesThatMonitor(string how)
    {
        using var folder = TempSettingsFolder.Create();
        using var rig = await OpenMediaListAsync(folder, "", "", $"56={ThirdScreen}>");
        rig.Vm.SelectedItem = rig.Vm.Queue[0];
        await rig.Vm.GoLiveCommand.ExecuteAsync(null);
        rig.Vm.PlayOutputMediaCommand.Execute(null);
        if (how == "hidden") await rig.Vm.HideOutputCommand.ExecuteAsync(null);

        await rig.Vm.NextOutputItemCommand.ExecuteAsync(null);
        if (how == "restart")
        {
            rig.Vm.Media.Unload();
            await rig.Vm.RestartCurrentItemCommand.ExecuteAsync(null);
        }

        rig.Playback.Current.State.Should().Be(MediaPlaybackState.Playing);
        rig.Output.Current.Display!.Id.Should().Be(UsualDisplay.Id);
        rig.Playback.Current.OutputDisplayId.Should().Be(UsualDisplay.Id);
    }

    [Fact]
    public async Task RowsMonitorGivenByItsName_AndTheWindowMovedByTheOperator_AreNamedById()
    {
        using var folder = TempSettingsFolder.Create();
        using var rig = await OpenMediaListAsync(folder, "", "56=Side>");
        rig.Vm.OpenOutputCommand.Execute(null);
        rig.Vm.Media.Unload(); // (with the window open the selected row is not loaded again: the play button does it)
        rig.Vm.OutputItem = rig.Vm.Queue[0];
        rig.Vm.PlayOutputMediaCommand.Execute(null);
        rig.Output.Current.Display!.Id.Should().Be(ThirdScreen);
        rig.Playback.Current.OutputDisplayId.Should().Be(ThirdScreen);

        rig.Vm.SelectedOutputDisplay = OperatorDisplay;

        rig.Output.Current.Display!.Id.Should().Be(OperatorDisplay.Id);
        rig.Playback.Current.OutputDisplayId.Should().Be(OperatorDisplay.Id);
    }

    private static (int, int, bool, bool, bool, string?) PlayFirstRow(MediaRowRig rig)
    {
        rig.Vm.Media.Unload();
        rig.Vm.OutputItem = rig.Vm.Queue[0];
        rig.Vm.PlayOutputMediaCommand.Execute(null);
        return rig.Options;
    }

    // A save writes no media default that nobody set: read again it would count as the list's own and reach the row's other fields.
    [Theory]
    [InlineData("", "21=1>", "52=60>", 60, false, true)]
    [InlineData("", "21=1>", "54=4>", 80, false, true)]
    [InlineData("", "21=1>", "54=2>", 80, false, false)]
    [InlineData("", "21=1>", "", 80, false, true)]
    [InlineData("", "", "52=60>", 60, false, true)]
    [InlineData("", "", "54=4>", 80, false, true)]
    [InlineData("", "", "", 80, false, true)]
    [InlineData(MutedList, "21=1>", "52=60>", 60, false, true)]
    [InlineData(MutedList, "21=1>", "54=4>", 80, false, true)]
    [InlineData(MutedList, "", "52=60>", 60, false, true)]
    [InlineData(MutedList, "", "54=4>", 80, false, true)]
    [InlineData("", MutedList, "52=60>", 60, true, false)]
    [InlineData("", "52=70>", "", 70, false, true)]
    [InlineData("", "54=1>", "", 80, true, false)]
    [InlineData("", "50=0>", "52=60>", 60, false, true)]
    public async Task MediaRow_SavedAndOpenedAgain_PlaysAsBefore(string before, string header, string row, int volume, bool muted, bool wide)
    {
        foreach (string name in new[] { "next", "copy" })
        {
            using var folder = TempSettingsFolder.Create();
            using var rig = await OpenMediaListAsync(folder, before, "");
            await OpenNextListAsync(folder, rig, header, row);
            PlayFirstRow(rig).Should().Be((volume, 0, muted, row == "54=2>", wide, null));

            await SaveOpenAnotherAndReopenAsync(rig, name);

            PlayFirstRow(rig).Should().Be((volume, 0, muted, row == "54=2>", wide, null), "after a save as " + name);
        }
    }

    // The saved list says itself that it has no default media: the list opened before it does not matter, whatever that one holds.
    [Theory]
    [InlineData("next", "50=0>52=70>54=3>", false)]
    [InlineData("next", "50=2>51=bg.mp4>52=70>54=1>", false)]
    [InlineData("next", "50=2>51=bg.mp4>52=70>54=1>", true)]
    [InlineData("copy", "50=0>52=70>54=3>", false)]
    [InlineData("copy", "50=2>51=bg.mp4>52=70>54=1>", true)]
    public async Task ListWithoutADefault_SavedAndOpenedAfterAListWithOne_TakesNothingFromIt(string name, string between, bool restart)
    {
        using var folder = TempSettingsFolder.Create();
        using var rig = await OpenMediaListAsync(folder, "", "");
        UseMediaFolder(rig, folder, "bg.mp4", "Song.mp4");
        await OpenNextListAsync(folder, rig, "21=1>", "", "52=60>");
        rig.Vm.WorshipListHasUnsavedChanges = true;
        await rig.Vm.SaveWorshipListAsync(name);
        var (_, lists) = SharedListFolder(folder);
        new ServiceListDocument(2, "x", between, "", [new ServiceListEntry("M1", rig.Clip, "", "")]).SaveNew(Path.Combine(lists, "between.json"));
        await rig.Vm.LoadWorshipListAsync("between");
        rig.Settings.Get(AxicultusSettingKeys.DefaultMediaFormat).Should().Contain("52=70");
        using var again = restart ? StartAgain(folder, rig) : null;
        var opened = again ?? rig;

        await opened.Vm.LoadWorshipListAsync(name);

        opened.Vm.Queue.Should().HaveCount(2);
        PlayFirstRow(opened).Should().Be((80, 0, false, false, true, (string?)null));
        opened.Vm.Queue.RemoveAt(0);
        PlayFirstRow(opened).Should().Be((60, 0, false, false, true, (string?)null));
        opened.Playback.Stop(); // (a141: the button is the playing clip's)
        opened.Vm.OutputItem = new LiveQueueItem("song", "Song", LiveItemKinds.Song) { Lyrics = "one" };
        opened.Vm.PlayOutputMediaCommand.Execute(null);
        Path.GetFileName(opened.Playback.Current.Source).Should().Be("Song.mp4");
    }

    private static MediaRowRig StartAgain(TempSettingsFolder folder, MediaRowRig rig)
    {
        var playback = new MediaPlaybackService(new NoOpMediaPlaybackBackend(), rig.Settings);
        var output = new OutputWindowService();
        var vm = CreateSut(seedSampleQueue: false, settings: rig.Settings, playback: playback, output: output,
            display: new FixedDisplayService(OperatorDisplay, UsualDisplay, MediaDisplay),
            worshipLists: new WorshipListStore(Path.Combine(folder.Root, "Own"), rig.Settings));
        return rig with { Vm = vm, Playback = playback, Output = output };
    }

    // A row without any field plays the default of the list before until its list is saved and opened again (the open question).
    [Theory]
    [InlineData("21=1>")]
    [InlineData("")]
    public async Task DefaultOfTheListBefore_IsNotSavedIntoAListWithoutOne(string header)
    {
        using var folder = TempSettingsFolder.Create();
        using var rig = await OpenMediaListAsync(folder, MutedList, "");
        await OpenNextListAsync(folder, rig, header, "");
        PlayFirstRow(rig).Should().Be((70, 0, true, false, false, (string?)null));

        await SaveOpenAnotherAndReopenAsync(rig, "copy");

        PlayFirstRow(rig).Should().Be((80, 0, false, false, true, (string?)null));
    }

    [Fact]
    public async Task SessionTemplateOfAListWithoutADefault_TakesTheDefaultOfTheListAway()
    {
        using var folder = TempSettingsFolder.Create();
        using var rig = await OpenMediaListAsync(folder, "50=2>51=bg.mp4>52=70>54=1>", "");
        await OpenNextListAsync(folder, rig, "21=1>", "");
        string template = rig.Vm.GetSessionFormat();
        await rig.Vm.LoadWorshipListAsync("media");
        PlayFirstRow(rig).Should().Be((70, 0, true, false, false, (string?)null));

        (await rig.Vm.ApplySessionTemplateAsync(template)).Should().BeTrue();

        rig.Vm.DefaultMediaPath.Should().BeEmpty();
        PlayFirstRow(rig).Should().Be((80, 0, false, false, true, (string?)null));
        await rig.Vm.LoadWorshipListAsync("next");
        await rig.Vm.LoadWorshipListAsync("media");
        PlayFirstRow(rig).Should().Be((80, 0, false, false, true, (string?)null));
    }

    // What the operator or Axicultuss set is saved exactly as it was, whatever was opened between.
    [Theory]
    [InlineData("50=2>51=bg.mp4>52=33>53=-20>54=6>55=1>56=main>")]
    [InlineData("50=3>51=>52=50>53=0>54=0>55=2>56=>")]
    [InlineData("50=0>51=>52=50>53=0>54=0>55=1>56=>")]
    public async Task ListDefault_SavedAndOpenedAgain_IsExactlyTheSame(string header)
    {
        using var folder = TempSettingsFolder.Create();
        using var rig = await OpenMediaListAsync(folder, MutedList, "");
        await OpenNextListAsync(folder, rig, header, "");

        await SaveOpenAnotherAndReopenAsync(rig, "next");

        var (_, lists) = SharedListFolder(folder);
        var saved = ServiceListDocument.Read(File.ReadAllText(Path.Combine(lists, "next.json"))).FormatData!.Split('>');
        Array.FindAll(saved, field => field.Length > 2 && field[0] == '5' && field[2] == '=').Should().BeEquivalentTo(header.TrimEnd('>').Split('>'));
        ItemMediaOptions.Read(rig.Vm.DefaultMediaFormat).Should().Be(ItemMediaOptions.Read(header));
    }

    private static async Task SaveOpenAnotherAndReopenAsync(MediaRowRig rig, string name)
    {
        rig.Vm.WorshipListHasUnsavedChanges = true;
        await rig.Vm.SaveWorshipListAsync(name);
        rig.Vm.WorshipListHasUnsavedChanges.Should().BeFalse();
        await rig.Vm.LoadWorshipListAsync("media");
        await rig.Vm.LoadWorshipListAsync(name);
        rig.Vm.CurrentWorshipListName.Should().Be(name);
    }

    // What the operator sets with the list open is saved with it, and what he left empty stays empty.
    [Fact]
    public async Task ListDefaultSetByHand_SavedAndOpenedAgain_IsTheListsStill()
    {
        using var folder = TempSettingsFolder.Create();
        using var rig = await OpenMediaListAsync(folder, MutedList, "");
        await OpenNextListAsync(folder, rig, "21=1>", "54=4>");
        rig.Vm.SetDefaultMedia(null, new ItemMediaOptions(Volume: 30));
        PlayFirstRow(rig).Should().Be((30, 0, false, false, true, (string?)null));

        await SaveOpenAnotherAndReopenAsync(rig, "next");

        PlayFirstRow(rig).Should().Be((30, 0, false, false, true, (string?)null));
        ItemMediaOptions.Read(rig.Vm.DefaultMediaFormat).Should().Be(new ItemMediaOptions(Volume: 30));
    }

    // The list is saved at each change of a default (as FrmMain): also a list that carried no media default, and also when the
    // value the operator confirms is the one the settings held already from the list before.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ListDefaultSetByHand_OnAListWithoutOne_IsToBeSaved(bool theValueOfTheListBefore)
    {
        using var folder = TempSettingsFolder.Create();
        using var rig = await OpenMediaListAsync(folder, MutedList, "");
        await OpenNextListAsync(folder, rig, "21=1>", "");
        rig.Vm.HasPendingWorshipListSave.Should().BeFalse("opening a list is no edit");
        var options = theValueOfTheListBefore ? ItemMediaOptions.Read(rig.Vm.DefaultMediaFormat) : new ItemMediaOptions(Volume: 30);

        rig.Vm.SetDefaultMedia(rig.Vm.DefaultMediaPath, options);

        rig.Vm.HasPendingWorshipListSave.Should().BeTrue();
    }

    // A default the settings file did not take holds for this run all the same: it is the list's, and the list is to be saved with it.
    [Fact]
    public async Task ListDefaultSetByHand_WhenTheSettingsFileIsNotWritten_IsTheListsAllTheSame()
    {
        using var folder = TempSettingsFolder.Create();
        using var rig = await OpenMediaListAsync(folder, MutedList, "");
        await OpenNextListAsync(folder, rig, "21=1>", "");
        using (new FileStream(Path.Combine(folder.Root, "settings.json"), FileMode.Open, FileAccess.Read, FileShare.None))
        {
            rig.Settings.Set(AxicultusSettingKeys.MediaMuted, true).Should().Match<SettingsResult>(r => !r.Succeeded && r.HoldsForThisRun, "the rig");
            rig.Vm.SetDefaultMedia(null, new ItemMediaOptions(Volume: 30));
        }

        rig.Vm.HasPendingWorshipListSave.Should().BeTrue();
        rig.Vm.GetSessionFormat().Should().Contain("52=30>");
    }

    // A list with an empty header gets a header at the first change of a default format (SaveListWithChangedFormat). From its next
    // opening it is no longer the list before that decides: the list says that it has no default media, or holds the one set by hand.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ListWithAnEmptyHeader_SavedAfterAChangedDefaultFormat_TakesNothingFromTheListBefore(bool mediaSetByHand)
    {
        using var folder = TempSettingsFolder.Create();
        using var rig = await OpenMediaListAsync(folder, MutedList, "");
        await OpenNextListAsync(folder, rig, "", "");
        PlayFirstRow(rig).Should().Be((70, 0, true, false, false, (string?)null), "pinned: the default of the list before");

        if (mediaSetByHand) rig.Vm.SetDefaultMedia(null, new ItemMediaOptions(Volume: 30));
        else rig.Vm.DefaultPanelHeight = rig.Vm.DefaultPanelHeight == 13 ? 17 : 13;
        rig.Vm.HasPendingWorshipListSave.Should().BeTrue();
        if (!mediaSetByHand) PlayFirstRow(rig).Should().Be((70, 0, true, false, false, (string?)null), "until the list is opened again");
        await SaveOpenAnotherAndReopenAsync(rig, "next");

        PlayFirstRow(rig).Should().Be((mediaSetByHand ? 30 : 80, 0, false, false, true, (string?)null));
    }

    [Theory]
    [InlineData("21=1>")]
    [InlineData("50=2>51=own.mp4>52=30>53=20>54=1>56=main>")]
    public async Task ListDefaultClearedByHand_SavedAndOpenedAgain_IsNotTheOneOfTheListBetween(string header)
    {
        using var folder = TempSettingsFolder.Create();
        using var rig = await OpenMediaListAsync(folder, "50=2>51=other.mp4>52=70>", "");
        await OpenNextListAsync(folder, rig, header, "");
        rig.Vm.DefaultMediaPath.Should().NotBeEmpty();
        rig.Vm.SetDefaultMedia(null);

        await SaveOpenAnotherAndReopenAsync(rig, "next");

        rig.Vm.DefaultMediaPath.Should().BeEmpty();
        PlayFirstRow(rig).Should().Be((80, 0, false, false, true, (string?)null));
        // An item without a medium has the file of its name, as before the save: the list does not say "no media" (50=0).
        UseMediaFolder(rig, folder, "Song.mp4");
        rig.Playback.Stop(); // (a141: the button is the playing clip's)
        rig.Vm.OutputItem = new LiveQueueItem("song", "Song", LiveItemKinds.Song) { Lyrics = "one" };
        rig.Vm.PlayOutputMediaCommand.Execute(null);
        Path.GetFileName(rig.Playback.Current.Source).Should().Be("Song.mp4");
    }

    // FrmMain writes its list format into every list: a list made before any was opened takes the default media there is.
    [Fact]
    public async Task ListMadeBeforeAnyWasOpened_KeepsTheDefaultMediaOfTheSettings()
    {
        using var folder = TempSettingsFolder.Create();
        using var rig = await OpenMediaListAsync(folder, "50=2>51=between.mp4>", "");
        var (_, lists) = SharedListFolder(folder);
        rig.Settings.Set(AxicultusSettingKeys.DefaultMediaPath, "mine.mp4").Succeeded.Should().BeTrue();
        rig.Settings.Set(AxicultusSettingKeys.DefaultMediaFormat, "").Succeeded.Should().BeTrue();
        using var vm = CreateSut(seedSampleQueue: false, settings: rig.Settings, worshipLists: new WorshipListStore(Path.Combine(folder.Root, "Own"), rig.Settings));

        await vm.SaveWorshipListAsync("fresh");

        var saved = ItemMediaOptions.Read(ServiceListDocument.Read(File.ReadAllText(Path.Combine(lists, "fresh.json"))).FormatData);
        saved.Should().Be(new ItemMediaOptions(Mode: 2, FileName: "mine.mp4"));
    }

    // What the app writes when the operator chooses only a medium for an item: the two fields of the medium, nothing else.
    [Fact]
    public void ItemMediaChosenInTheApp_WritesOnlyTheFieldsOfTheMedium()
    {
        using var sut = CreateSut(seedSampleQueue: false);
        sut.AddSong(new Axicultus.Wpf.Data.SongSummary(1, "Song", "", 1, 1, "", "", "[1]\nwords"));

        sut.SetSelectedItemMedia("clip.mp4");

        ItemMediaOptions.Read(sut.SelectedItem!.FormatData).Should().Be(new ItemMediaOptions(Mode: 2, FileName: "clip.mp4"));
        new ItemMediaOptions(Volume: 60).ApplyTo("").Should().Be("52=60>", "a song's or a notice's own: only what was filled in");
    }

    [Theory]
    [InlineData("selected")]
    [InlineData("stopped")]
    [InlineData("refresh")]
    public async Task RowWithItsOwnMonitor_LoadedWithoutThePlayButton_TheStateNamesTheWindowsMonitor(string how)
    {
        using var folder = TempSettingsFolder.Create();
        using var rig = await OpenMediaListAsync(folder, "", "", $"56={ThirdScreen}>");
        rig.Vm.OpenOutputCommand.Execute(null);
        rig.Vm.SelectedItem = rig.Vm.Queue[1];
        if (how == "stopped")
        {
            rig.Vm.SelectedItem = rig.Vm.Queue[0];
            rig.Vm.Media.PlayPauseCommand.Execute(null);
            rig.Vm.SelectedItem = rig.Vm.Queue[1];
            rig.Vm.Media.StopCommand.Execute(null);
        }
        else if (how == "refresh")
        {
            await rig.Vm.GoLiveCommand.ExecuteAsync(null);
            rig.Vm.RefreshOutputCommand.Execute(null);
        }
        rig.Vm.Media.PlayPauseCommand.Execute(null);

        rig.Playback.Current.Source.Should().Be(rig.Clip);
        rig.Output.Current.Display!.Id.Should().Be(UsualDisplay.Id);
        rig.Playback.Current.OutputDisplayId.Should().Be(UsualDisplay.Id);
    }
}
