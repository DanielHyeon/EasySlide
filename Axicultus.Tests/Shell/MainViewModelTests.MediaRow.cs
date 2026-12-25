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
}
