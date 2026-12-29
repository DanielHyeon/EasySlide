using System;
using System.IO;
using System.Linq;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Axicultus.Wpf.Controls;
using Axicultus.Wpf.Rendering;
using Axicultus.Wpf.Settings;
using Axicultus.Wpf.Shell;
using Axicultus.Wpf.Tests.Rendering;
using Xunit;
using Screen = Axicultus.Wpf.Tests.Shell.OutputTransitionTests.Screen;

namespace Axicultus.Wpf.Tests.Shell;

/// <summary>a127: the output follows the transitions of an item with its own format (72 and 73), else the list's.</summary>
[Collection("WPF Application")]
public sealed class ItemTransitionTests : IDisposable
{
    private const string Own = "72=Cross>73=None";
    private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory("Axicultus_a127_");
    private readonly SettingsService _settings;

    public ItemTransitionTests()
    {
        _settings = new(new SettingsServiceOptions(Path.Combine(_folder.FullName, "settings.json"), Path.Combine(_folder.FullName, "Backups")));
        List("Doors Open", "Zoom Out");
    }

    public void Dispose() => _folder.Delete(recursive: true);

    private void List(string item, string slide)
    {
        _settings.Set(AxicultusSettingKeys.LyricsMonitorItemTransitionName, item);
        _settings.Set(AxicultusSettingKeys.LyricsMonitorSlideTransitionName, slide);
    }

    private OutputWindowViewModel CreateOutput() => new(new OutputRenderer(new ImageAssetService(), new TransitionEffectService()), _settings);

    private static LiveQueueItem Song(string id, string? format = null, bool ownFormat = true)
        => new(id, id, LiveItemKinds.Song) { Lyrics = "[1]\none\n\n[2]\ntwo\n\n[3]\nthree", FormatData = format, UseIndividualFormatting = ownFormat };

    // ---- the app's own way: the list, the operator's commands, the session, the output ----

    private void InAShow(LiveQueueItem[] rows, Action<MainViewModel, OutputWindowViewModel> test) => StaHelper.RunOnSta(() =>
    {
        System.Threading.SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
        var session = new LiveSessionService();
        using var output = CreateOutput();
        session.SessionChanged += (_, e) => output.ApplySession(e.Snapshot);
        using var shell = MainViewModelTests.CreateSut(liveSession: session, settings: _settings, seedSampleQueue: false);
        shell.LoadQueue(rows);
        shell.SelectedItem = shell.Queue[0];
        Run(shell.GoLiveCommand, () => session.Current.CurrentItemId == rows[0].Id);
        test(shell, output);
    });

    private static void Run(System.Windows.Input.ICommand command, Func<bool> done, object? parameter = null)
    {
        Assert.True(command.CanExecute(parameter));
        command.Execute(parameter);
        for (int i = 0; i < 200 && !done(); i++) Screen.Wait(10);
        Assert.True(done());
    }

    private static void NextItem(MainViewModel shell)
    {
        string next = shell.Queue[shell.Queue.ToList().FindIndex(row => row.Id == shell.Session.Current.CurrentItemId) + 1].Id;
        Run(shell.NextOutputItemCommand, () => shell.Session.Current.CurrentItemId == next);
    }

    private static void Page(MainViewModel shell, int page) => Run(shell.GoToOutputLyricsPageCommand, () => shell.Session.Current.CurrentLyricsPageIndex == page, page);

    private static void Black(MainViewModel shell, bool on) => Run(shell.ToggleOutputBlackCommand, () => shell.Session.Current.IsBlackout == on);

    private static LyricsTransitionKind Played(OutputWindowViewModel output)
    {
        Assert.Equal(output.ContentTransitionKind != LyricsTransitionKind.None, output.ContentFadeDuration > TimeSpan.Zero);
        return output.ContentTransitionKind;
    }

    [Theory]
    [InlineData(Own, true, LyricsTransitionKind.Cross, LyricsTransitionKind.None)]
    [InlineData(Own, false, LyricsTransitionKind.DoorsOpen, LyricsTransitionKind.ZoomOut)] // the default format, old values left in the row
    [InlineData(null, true, LyricsTransitionKind.DoorsOpen, LyricsTransitionKind.ZoomOut)]
    [InlineData("29=-1", true, LyricsTransitionKind.DoorsOpen, LyricsTransitionKind.ZoomOut)] // an own format without transitions
    [InlineData("73=Fade", true, LyricsTransitionKind.DoorsOpen, LyricsTransitionKind.Fade)] // each value alone
    [InlineData("72=Fade", true, LyricsTransitionKind.Fade, LyricsTransitionKind.ZoomOut)]
    [InlineData("72=Cube>73=Cube", true, LyricsTransitionKind.DoorsOpen, LyricsTransitionKind.ZoomOut)] // a name this app does not know
    public void AnItemComesWithItsItemTransition_AndTurnsWithItsSlideTransition(string? format, bool ownFormat, LyricsTransitionKind item, LyricsTransitionKind slide)
        => InAShow([Song("song:1"), Song("song:2", format, ownFormat), Song("song:3")], (shell, output) =>
        {
            Page(shell, 1);
            Assert.Equal(LyricsTransitionKind.ZoomOut, Played(output));
            NextItem(shell);
            Assert.Equal(item, Played(output));
            Page(shell, 1);
            Assert.Equal(slide, Played(output));
            Page(shell, 2);
            Assert.Equal(slide, Played(output));
            NextItem(shell);
            Assert.Equal(LyricsTransitionKind.DoorsOpen, Played(output)); // the item after it has the list's again
            Page(shell, 1);
            Assert.Equal(LyricsTransitionKind.ZoomOut, Played(output));
        });

    [Fact]
    public void TheIncomingItemsTransitionDecides() => InAShow([Song("song:1", "72=Fade>73=Fade"), Song("song:2", "72=None>73=Fade"), Song("song:3", "72=Heart>73=None")], (shell, output) =>
    {
        Assert.Equal(LyricsTransitionKind.Fade, Played(output));
        NextItem(shell);
        Assert.Equal(LyricsTransitionKind.None, Played(output));
        NextItem(shell);
        Assert.Equal(LyricsTransitionKind.Heart, Played(output));
    });

    [Fact]
    public void BackFromBlackOrClearIsASlideTransition_AlsoForAnItemLoadedUnderBlack() => InAShow([Song("song:1", "72=Fade>73=Heart"), Song("song:2", Own)], (shell, output) =>
    {
        Black(shell, true);
        Assert.Equal(LyricsTransitionKind.Heart, Played(output));
        Black(shell, false);
        Assert.Equal(LyricsTransitionKind.Heart, Played(output));
        Run(shell.ClearOutputCommand, () => shell.Session.Current.IsCleared);
        Run(shell.RestoreOutputCommand, () => shell.Session.Current.State == LiveState.Active);
        Assert.Equal(LyricsTransitionKind.Heart, Played(output));

        Black(shell, true);
        NextItem(shell);
        Assert.Equal(LiveState.Hidden, shell.Session.Current.State);
        Black(shell, false);
        Assert.Equal(LyricsTransitionKind.None, Played(output));
    });

    // The kinds the item settings panel can set follow their own values; for the others the values are nobody's choice.
    [Fact]
    public void OnlyTheKindsThePanelCanSetFollowTheirOwnValues()
    {
        string At(string name) { var path = Path.Combine(_folder.FullName, name); File.WriteAllText(path, "text of the file"); return path; }
        string deck = At("a.pptx"), clip = At("a.avi"), text = At("a.txt"), word = At("a.docx");
        (LiveQueueItem Row, bool Follows)[] rows =
        [
            (Song("song:1", Own), true),
            (Song("song:2", Own) with { Lyrics = "" }, false), // (nothing to turn and nothing the panel can set)
            (new("bible:x", "passage", LiveItemKinds.Bible) { Lyrics = "a verse", FormatData = Own }, true),
            (new("esw:T:" + text, "text file", LiveItemKinds.Notice) { ContentPath = text, Lyrics = "text", FormatData = Own }, true),
            (new("powerpoint:" + deck, "deck", LiveItemKinds.PowerPoint) { ContentPath = deck, FormatData = Own }, false),
            (new("media:" + clip, "clip", LiveItemKinds.Media) { ContentPath = clip, FormatData = Own }, false),
            (new("infoscreen:a", "notice", LiveItemKinds.Notice) { Lyrics = "text", FormatData = Own }, false),
            (new("esw:W:" + word, "word", LiveItemKinds.Notice) { ContentPath = word, Lyrics = "text", FormatData = Own }, false),
            (new("camera:1", "camera", "LiveCamera") { FormatData = Own }, false),
        ];
        using var shell = MainViewModelTests.CreateSut(settings: _settings, seedSampleQueue: false);
        shell.LoadQueue(rows.Select(row => row.Row));
        foreach (var (row, follows) in rows)
        {
            shell.SelectedItem = shell.Queue.First(q => q.Id == row.Id);
            Assert.True(follows == shell.SetSelectedItemTransitionCommand.CanExecute(TransitionEffectKind.Fade), $"panel: {row.Id}");
            var session = new LiveSessionService();
            using var output = CreateOutput();
            session.SessionChanged += (_, e) => output.ApplySession(e.Snapshot);
            session.GoLive(row, "Display 2");
            Assert.Equal((row.Id, follows ? LyricsTransitionKind.Cross : LyricsTransitionKind.DoorsOpen), (row.Id, Played(output)));
            session.GoLive(row with { LyricsPageIndex = 1 }, "Display 2");
            Assert.Equal((row.Id, follows ? LyricsTransitionKind.None : LyricsTransitionKind.ZoomOut), (row.Id, Played(output)));
        }
    }

    // ---- the panel ----

    [Fact]
    public void ATransitionChosenInThePanelIsPlayedAndSaved() => InAShow([Song("song:1"), Song("song:2", "73=Cube", ownFormat: false)], (shell, output) =>
    {
        shell.SelectedItem = shell.Queue[1];
        shell.SelectedItemTransitionKindInput = TransitionEffectKind.Heart;
        var saved = WorshipListEntries.ToEntry(shell.Queue[1]).FormatData.Split('>');
        Assert.Contains("72=Heart", saved);
        Assert.Contains("73=Cube", saved); // the unknown name stays as it was
        NextItem(shell);
        Assert.Equal(LyricsTransitionKind.Heart, Played(output));
        Page(shell, 1);
        Assert.Equal(LyricsTransitionKind.ZoomOut, Played(output));
        Assert.Contains("73=Cube", WorshipListEntries.ToEntry(shell.Queue[1]).FormatData.Split('>'));
    });

    [Theory]
    [InlineData("plain")]
    [InlineData("own look")]
    [InlineData("chords")]
    [InlineData("chords in two languages")]
    public void ATransitionChosenForTheLiveItemMovesNothing_AndIsPlayedAtItsNextChange(string song) => InAShow([song switch
    {
        "own look" => Song("song:1", "22=4>45=30"),
        "chords" => Song("song:1", "22=4") with { Notations = "(1;G;0;)(4;D;0;)" },
        "chords in two languages" => Song("song:1", "22=4") with { Lyrics = "[1]\none\n[region 2]\neins\n[2]\ntwo\n[region 2]\nzwei", Notations = "(1;G;0;)(3;C;0;)(5;D;0;)(7;E;0;)" },
        _ => Song("song:1", ownFormat: false),
    }], (shell, output) =>
    {
        Assert.Equal(song.StartsWith("chords"), shell.Session.Current.NotationLines.Length > 0);
        Assert.Equal(song == "chords in two languages", shell.Session.Current.NotationLines2.Length > 0);
        int changes = 0;
        output.SceneChanging += (_, _) => changes++;
        output.SceneChanged += (_, _) => changes++;
        shell.SelectedSlideTransitionKindInput = TransitionEffectKind.Heart;
        shell.SelectedItemTransitionKindInput = TransitionEffectKind.Cross;
        Assert.Equal(0, changes);
        List("Fade", "Fade");
        Assert.Equal(LyricsTransitionKind.Cross, Played(output)); // the output knows the choice now, not only at the next step
        Page(shell, 1);
        Assert.Equal(LyricsTransitionKind.Heart, Played(output));
        changes = 0;
        ((LiveSessionService)shell.Session).Refresh();
        Assert.Equal(2, changes); // the operator's redraw still draws
    });

    // The chord lines of a text are kept from one publish to the next, so that a choice above is not a new screen.
    [Fact]
    public void OtherWordsOrOtherChordsHaveTheirOwnChordLines()
    {
        var session = new LiveSessionService();
        var song = Song("song:1") with { Notations = "(1;G;0;)(4;D;0;)" };
        session.GoLive(song, "Display 2");
        var first = session.Current.StageRegion1;
        session.GoLive(song with { Title = "other" }, "Display 2");
        Assert.Same(first, session.Current.StageRegion1);
        session.GoLive(song with { Notations = "(1;Am;0;)(4;D;0;)" }, "Display 2");
        Assert.Equal(first!.Lyrics, session.Current.StageRegion1!.Lyrics);
        Assert.Contains("Am", session.Current.StageRegion1!.WithChords);
        session.GoLive(song with { LyricsPageIndex = 1 }, "Display 2");
        Assert.Contains("two", session.Current.StageRegion1!.Lyrics);
    }

    // ---- the list's settings ----

    [Fact]
    public void AChangeOfTheListsTransitionLeavesTheLiveItemsOwn()
    {
        using var output = CreateOutput();
        output.ApplySession(OutputTransition("a", Screen.Red, "None", "Heart"));
        List("Fade", "Fade");
        Assert.Equal(LyricsTransitionKind.None, Played(output));
    }

    [Fact]
    public void WithTheFadeOfTheListOffAnItemsOwnTransitionCutsToo()
    {
        _settings.Set(AxicultusSettingKeys.LyricsMonitorUseFadeTransition, false);
        using var output = CreateOutput();
        output.ApplySession(OutputTransition("a", Screen.Red, "Fade", "Fade"));
        Assert.Equal(TimeSpan.Zero, output.ContentFadeDuration);
    }

    // ---- a124's rules, on the output window's picture ----

    private static LiveSessionSnapshot OutputTransition(string id, ImageSource? picture, string? item, string? slide, LiveState state = LiveState.Active, bool black = false)
        => new(state, id, "Display 2", black, LiveItemKinds.PowerPoint, picture, CurrentItemPreviewPixelWidth: 320, CurrentItemPreviewPixelHeight: 180, CurrentItemId: id)
        { ItemTransitionName = item, SlideTransitionName = slide };

    private void OnScreen(string list, Action<Screen> test) => StaHelper.RunOnSta(() =>
    {
        List(list, list);
        _settings.Set(AxicultusSettingKeys.LyricsMonitorBackgroundColorArgb, unchecked((int)0xFF00FF00));
        _settings.Set(AxicultusSettingKeys.LyricsMonitorBackgroundIsGradient, false);
        _settings.Set(AxicultusSettingKeys.LyricsMonitorShowDisplayPanel, false);
        _settings.Set(AxicultusSettingKeys.LyricsMonitorTransitionDurationMs, 2000);
        using var output = CreateOutput();
        using var screen = new Screen(output, 320, 180);
        test(screen);
    });

    [Fact]
    public void AnItemsNoneCutsInAListThatFades() => OnScreen("Fade", screen =>
    {
        screen.Output.ApplySession(OutputTransition("a", Screen.Red, null, null));
        screen.WaitForTheEnd();
        screen.Output.ApplySession(OutputTransition("b", Screen.Blue, "None", "None"));
        Assert.True(screen.OldFrameIsEmpty);
        Assert.Equal(Colors.Blue, screen.Pixel());
        screen.Output.ApplySession(OutputTransition("b", Screen.White, "None", "None"));
        Assert.True(screen.OldFrameIsEmpty);
        Assert.Equal(Colors.White, screen.Pixel());
        screen.Output.ApplySession(OutputTransition("a", Screen.Red, null, null));
        Assert.NotNull(screen.FadeLayer.Child);
    });

    [Fact]
    public void AnItemsFadeInAListWithoutOneKeepsTheOldPictureOverTheNew_AndAStepOrBlackEndsIt() => OnScreen("None", screen =>
    {
        LiveSessionSnapshot Own(ImageSource picture, bool black = false) => OutputTransition("b", picture, "Fade", "Fade", black ? LiveState.Hidden : LiveState.Active, black);
        screen.Output.ApplySession(OutputTransition("a", Screen.Red, null, null));
        Assert.Equal(Colors.Red, screen.Pixel());
        screen.Output.ApplySession(Own(Screen.Blue));
        Assert.NotNull(screen.FadeLayer.Child);
        var c = screen.Pixel();
        Assert.True(c is { R: > 200, G: <= 2 }, $"{c}"); // from the slide of the item before, no background
        screen.Output.ApplySession(Own(Screen.White));
        Assert.True(screen.OldFrameIsEmpty);
        Assert.Equal(Colors.White, screen.Pixel());
        screen.Output.ApplySession(Own(Screen.Red));
        Assert.NotNull(screen.FadeLayer.Child);
        screen.Output.ApplySession(Own(Screen.Red, black: true));
        Assert.True(screen.OldFrameIsEmpty);
        Assert.Equal(Colors.Black, screen.Pixel());
        screen.Output.ApplySession(Own(Screen.Blue));
        screen.WaitForTheEnd();
        screen.Output.ApplySession(LiveSessionSnapshot.Off);
        Assert.True(screen.OldFrameIsEmpty);
    });

    [Fact]
    public void AnItemsCrossShowsTheOldPictureOutsideTheShape_AndNothingAfterACamera() => OnScreen("None", screen =>
    {
        screen.Output.ApplySession(OutputTransition("a", Screen.Red, null, null));
        Assert.Equal(Colors.Red, screen.Pixel());
        screen.Output.ApplySession(OutputTransition("b", Screen.Blue, "Cross", "None"));
        Assert.Equal(Colors.Red, screen.Pixel(3, 3));
        screen.Output.ApplySession(OutputTransition("b", Screen.White, "Cross", "None"));
        Assert.True(screen.OldFrameIsEmpty);
        Assert.Equal(Colors.White, screen.Pixel(3, 3));

        screen.Part<Image>("OutputCameraImage").Source = Screen.Red;
        screen.Output.ApplySession(OutputTransition("camera", null, null, null));
        screen.Pixel();
        screen.Part<Image>("OutputCameraImage").Source = null;
        screen.Output.ApplySession(OutputTransition("c", Screen.Blue, "Fade", "Fade"));
        Assert.True(screen.OldFrameIsEmpty);
    });
}
