using System;
using System.IO;
using System.Linq;
using System.Windows.Threading;
using Axicultus.Wpf.Captions;
using Axicultus.Wpf.Controls;
using Axicultus.Wpf.Rendering;
using Axicultus.Wpf.Settings;
using Axicultus.Wpf.Shell;
using Xunit;
using Screen = Axicultus.Wpf.Tests.Shell.OutputTransitionTests.Screen;

namespace Axicultus.Wpf.Tests.Shell;

/// <summary>Where a120/a125 (a row shows its file, a row without words shows none), a121 (the item settings panel) and a124/a127
/// (the old picture, an item's own transitions) meet: the audience's picture is compared with that of a new output.</summary>
[Collection("WPF Application")]
public sealed class JoinedOutputTests : IDisposable
{
    private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory("Axicultus_join_");
    private readonly SettingsService _settings;

    public JoinedOutputTests()
    {
        _settings = new(new SettingsServiceOptions(Path.Combine(_folder.FullName, "settings.json"), Path.Combine(_folder.FullName, "Backups")));
        _settings.Set(AxicultusSettingKeys.LyricsMonitorTransitionDurationMs, 400);
    }

    public void Dispose() => _folder.Delete(recursive: true);

    private OutputWindowViewModel CreateOutput() => new(new OutputRenderer(new ImageAssetService(), new TransitionEffectService()), _settings);

    private LiveQueueItem TextFile(string name, string text, string? format = null)
    {
        string path = Path.Combine(_folder.FullName, name);
        File.WriteAllText(path, text);
        return new(name.EndsWith(".esi") ? "esw:I:" + path : "esw:T:" + path, name, LiveItemKinds.Notice) { ContentPath = path, Lyrics = text, FormatData = format, UseIndividualFormatting = format != null };
    }

    private void InAShow(LiveQueueItem[] rows, Action<MainViewModel, Screen> test) => StaHelper.RunOnSta(() =>
    {
        System.Threading.SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
        var session = new LiveSessionService();
        using var output = CreateOutput();
        using var screen = new Screen(output, 320, 180);
        session.SessionChanged += (_, e) => output.ApplySession(e.Snapshot);
        using var shell = MainViewModelTests.CreateSut(liveSession: session, settings: _settings, seedSampleQueue: false);
        shell.LoadQueue(rows);
        shell.SelectedItem = shell.Queue[0];
        shell.GoLiveCommand.Execute(null);
        for (int i = 0; i < 200 && session.Current.State != LiveState.Active; i++) Screen.Wait(10);
        screen.WaitForTheEnd();
        test(shell, screen);
    });

    private static void Edit(MainViewModel shell, string text)
    {
        shell.SelectedItem = shell.Queue[0];
        Assert.True(shell.UpdateSelectedTextQueueItem(null, text), shell.StatusText);
    }

    private void SameAsANewOutput(MainViewModel shell, Screen screen)
    {
        screen.WaitForTheEnd();
        using var output = CreateOutput();
        using var fresh = new Screen(output, 320, 180);
        output.ApplySession(shell.Session.Current);
        fresh.WaitForTheEnd();
        Assert.Equal(fresh.Pixels(), screen.Pixels());
    }

    [Theory]
    [InlineData(null)] // the list's Fade
    [InlineData("72=Cross>73=None")]
    [InlineData("72=None>73=Fade")]
    public void NewWordsOfTheLiveRowAreDrawnAtOnce_AndComeRightFromBlackAndClear(string? format) => InAShow([TextFile("a.txt", "first", format)], (shell, screen) =>
    {
        var before = screen.Pixels();
        Edit(shell, "second words");
        Assert.Equal("second words", screen.Output.BodyText);
        Assert.Equal(format == "72=Cross>73=None", screen.OldFrameIsEmpty);
        SameAsANewOutput(shell, screen);
        Assert.NotEqual(before, screen.Pixels());

        foreach (bool black in new[] { true, false })
        {
            if (black) shell.Session.SetBlackout(true);
            else shell.Session.SetCleared(true);
            Edit(shell, "words under " + (black ? "black" : "clear"));
            Assert.Equal(LiveState.Hidden, shell.Session.Current.State);
            Assert.True(screen.OldFrameIsEmpty); // (nothing of the words before is kept)
            shell.Session.Restore();
            Assert.Equal("words under " + (black ? "black" : "clear"), screen.Output.BodyText);
            SameAsANewOutput(shell, screen);
        }
    });

    [Fact]
    public void WordsAfterATransitionWasChosenAreDrawn_AndTheChoiceIsKept() => InAShow([TextFile("a.txt", "first")], (shell, screen) =>
    {
        int changes = 0;
        screen.Output.SceneChanged += (_, _) => changes++;
        shell.SelectedItem = shell.Queue[0];
        shell.SelectedSlideTransitionKindInput = TransitionEffectKind.None;
        Assert.Equal(0, changes);
        Edit(shell, "second");
        Assert.Equal((1, "second", LyricsTransitionKind.None), (Math.Min(changes, 1), screen.Output.BodyText, screen.Output.ContentTransitionKind));
        SameAsANewOutput(shell, screen);
    });

    // The panel and the output ask the same rule, also for a row whose file lost its words or got them back; the panel's fold is no part of it.
    [Fact]
    public void ThePanelAndTheOutputAgreeOnWhoseTransitionsCount() => InAShow([TextFile("a.txt", "words", "72=Cross>73=Heart")], (shell, screen) =>
    {
        void Agree(bool set)
        {
            shell.SelectedItem = shell.Queue[0];
            foreach (bool shown in new[] { false, true })
            {
                shell.IsItemSettingsPanelShown = shown;
                Assert.Equal(set, shell.SetSelectedItemTransitionCommand.CanExecute(TransitionEffectKind.Fade));
            }
            Assert.Equal(set ? ("Cross", "Heart") : (null, null), (shell.Session.Current.ItemTransitionName, shell.Session.Current.SlideTransitionName));
            Assert.Contains("73=Heart", shell.Queue[0].FormatData);
        }
        Agree(true);
        Edit(shell, "");
        Agree(false);
        Assert.Equal("", screen.Output.BodyText);
        Assert.NotEqual(System.Windows.Visibility.Visible, screen.Output.DisplayTitleVisibility); // (not the file's name)
        SameAsANewOutput(shell, screen);
        Edit(shell, "words again");
        Agree(true);
    });

    [Fact]
    public void ACrashDraftKeepsTheItemsTransitions() => StaHelper.RunOnSta(() =>
    {
        var row = MainViewModelCaptionHost.FromRecovery(MainViewModelCaptionHost.ToRecovery(TextFile("a.txt", "words", "72=Cross>73=Heart")));
        var session = LiveSessionService.CreateSnapshot(LiveSessionSnapshot.Off, row, "", LiveState.Active, false, false);
        Assert.Equal(("Cross", "Heart"), (session.ItemTransitionName, session.SlideTransitionName));
    });

    // An own format that holds transitions only is no look of its own, before and after the row takes its file's new words.
    [Fact]
    public void ARowWithTransitionsOnlyHasTheListsLook() => InAShow([TextFile("a.txt", "first", "72=Cross>73=None")], (shell, screen) =>
    {
        Assert.Null(shell.Session.Current.ItemDisplay);
        _settings.Set(AxicultusSettingKeys.LyricsMonitorFontSize, 90);
        Edit(shell, "second");
        Assert.Null(shell.Session.Current.ItemDisplay);
        SameAsANewOutput(shell, screen);
    });

    // The reset of the output's look (one change of all keys, a120) also resets the transitions' names, which win over the kinds (a124).
    [Fact]
    public void TheResetOfTheOutputsLookPutsTheTransitionsBackInOneChange() => StaHelper.RunOnSta(() =>
    {
        using var output = CreateOutput();
        using var shell = MainViewModelTests.CreateSut(settings: _settings, seedSampleQueue: false);
        shell.DefaultItemTransitionKindInput = TransitionEffectKind.None;
        shell.DefaultSlideTransitionKindInput = TransitionEffectKind.Heart;
        Assert.Equal(TimeSpan.Zero, output.ContentFadeDuration);
        int changes = 0;
        _settings.SettingsChanged += (_, _) => changes++;

        shell.ResetOutputAppearanceCommand.Execute(null);

        Assert.Equal(1, changes);
        Assert.Equal((LyricsTransitionKind.Fade, LyricsTransitionKind.Fade), (shell.ActiveTransitionKind, shell.ActiveSlideTransitionKind));
        output.ApplySession(new(LiveState.Active, "a", "Display 2", false, LiveItemKinds.Song, null, CurrentItemId: "a"));
        Assert.Equal(LyricsTransitionKind.Fade, output.ContentTransitionKind);
        Assert.True(output.ContentFadeDuration > TimeSpan.Zero);
    });
}
