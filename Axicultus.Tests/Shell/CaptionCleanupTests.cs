using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using Axicultus.Wpf.Captions;
using Xunit;

namespace Axicultus.Wpf.Tests.Shell;

/// <summary>
/// a077: the caption tab cleanup. The first three are the risky behaviours (task 1.2), written to compile on the code before
/// a077 too (new parts are found by name), so they can be seen to fail there.
/// </summary>
public sealed partial class CaptionConsoleTests
{
    private static T? Named<T>(CaptionConsole console, string name) where T : class => console.FindName(name) as T;

    // a077: "Next" steps a song whatever the scope: with "caption only" (sync off) the output panel turns as a step card does.
    [Fact]
    public Task NextWithSyncOffTurnsTheSongsOutputPage() => FakeCaptionHost.WithConsole(async (console, session, host, _) =>
    {
        session.SyncShow = false;
        host.Show(Verses, ThreeVerses, 0);
        await Pump(console, 300);
        console.NextButton.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        await Pump(console, 300);
        Assert.Equal([1], host.PagesAsked);
        Assert.Equal("둘째 절", session.ReadyText);
        Assert.False(session.SyncShow); // the saved choice is not changed by it
    });

    // a077: Space on the caption tab is "Next" (as on the live tab); it never shows or hides the caption (F6 and the switch do).
    [Fact]
    public Task SpaceOnTheCaptionTabStepsAndKeepsTheCaptionOnAir() => FakeCaptionHost.WithConsole(async (console, session, host, _) =>
    {
        host.Show(Verses, ThreeVerses, 0);
        await Pump(console, 300);
        console.ToggleOnAir();
        await Pump(console, 100);
        Assert.True(session.Visible);
        Assert.True(Press(console.Surface, Key.Space));
        await Pump(console, 300);
        Assert.True(session.Visible);
        Assert.Equal([1], host.PagesAsked);
        Assert.Equal("둘째 절", session.PublicText);
    });

    // a077: "front screen" with the ATEM destination on shows the orange warning beside the destinations; it never blocks and goes
    // as soon as one of them is off.
    [Fact]
    public Task TheFrontScreenWithTheAtemDestinationShowsTheOverlapWarning() => FakeCaptionHost.WithConsole(async (console, session, _, _) =>
        {
            session.SetStyle(session.Style with { Camera = true, Key = true, KeyMethod = CaptionStyle.PoolMethod });
            await Pump(console, 200);
            var warning = Named<FrameworkElement>(console, "OverlapWarning");
            Assert.NotNull(warning);
            Assert.True(warning!.IsVisible, "no overlap warning with the front screen and the media pool both on");
            Assert.Equal((true, true), (session.AudienceEnabled, session.KeyEnabled)); // not blocked
            session.AudienceEnabled = false;
            await Pump(console, 200);
            Assert.False(warning.IsVisible);
        },
        keyScreen: session => new CaptionKeyScreen(session, () => null, () => [], null, () => [CaptionKeyScreenTests.Operator], _ => new NoWindow()),
        atemPool: session => new CaptionAtemPool(session));

    private static void Click(ButtonBase button) => button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));

    // a077: a step that cannot be taken says why in red under the buttons and asks the host nothing; one taken clears it.
    [Fact]
    public Task AStepPastTheLastPageSaysWhyAndAsksNothing() => FakeCaptionHost.WithConsole(async (console, session, host, _) =>
    {
        host.Show(Verses, ThreeVerses, 2);
        await Pump(console, 300);
        Assert.Equal(CaptionText.Format("CaptionConsole", "CaptionPosition", 3, 3), console.ScoreRowLabel.Text);
        Click(console.NextButton);
        await Pump(console, 200);
        Assert.Empty(host.PagesAsked);
        Assert.Equal(CaptionText.Get("CaptionConsole", "StepLastPage"), console.StepProblemText);
        Assert.True(console.StepProblem.IsVisible);
        Click(console.PreviousButton);
        await Pump(console, 300);
        Assert.Equal([1], host.PagesAsked);
        Assert.Equal("", console.StepProblemText);
        Assert.False(console.StepProblem.IsVisible);
    });

    // a077: a deck with "caption only": Next moves the caption only (the host is not asked to turn the show); at the end, why.
    [Fact]
    public Task ADeckWithCaptionOnlyStepsTheCaptionAndSaysTheEnd() => FakeCaptionHost.WithConsole(async (console, session, host, directory) =>
    {
        var path = CaptionAllTextTests.WriteDeck(directory.FullName, [], CaptionAllTextTests.TextSlide("일장"), CaptionAllTextTests.TextSlide("이장"));
        Assert.True(await console.PrepareDeckAsync(path, 1));
        console.ScreenMode.IsChecked = true;
        session.Follow(1, CaptionDeck.AllTextKey);
        session.SyncShow = false;
        int turned = 0;
        host.Step = _ => { turned++; return Task.CompletedTask; };
        await Pump(console, 200);
        Click(console.NextButton);
        await Pump(console, 200);
        Assert.Equal((2, 0, ""), (session.CurrentSlide, turned, console.StepProblemText));
        Click(console.NextButton);
        await Pump(console, 200);
        Assert.Equal((2, 0), (session.CurrentSlide, turned));
        Assert.Equal(CaptionText.Get("CaptionConsole", "StepLastSlide"), console.StepProblemText);
        session.SyncShow = true; // "screen too": the show turns, the caption follows it
        Click(console.PreviousButton);
        await Pump(console, 200);
        Assert.Equal(1, turned);
    });

    // a077: the scope selector is the old sync check box (the same saved choice); greyed with the reason for a song, and
    // Next's text says what it turns.
    [Fact]
    public Task TheScopeSelectorIsTheSyncChoiceAndIsGreyedForASong() => FakeCaptionHost.WithConsole(async (console, session, host, directory) =>
    {
        session.SyncShow = false;
        host.Show(Verses, ThreeVerses, 0);
        await Pump(console, 300);
        Assert.False(console.ScopeTrack.IsEnabled);
        Assert.Equal(CaptionText.Get("CaptionConsole", "ScopeAlwaysScreen"), console.ScopeTrack.ToolTip);
        Assert.Equal(CaptionText.Get("CaptionConsole", "NextScreen"), console.NextText.Text); // a song's page always turns
        Assert.True(console.ScreenStep.IsChecked); // greyed, what Next does there
        Assert.False(session.SyncShow); // the kept choice, for the next deck

        var path = CaptionAllTextTests.WriteDeck(directory.FullName, [], CaptionAllTextTests.TextSlide("일장"), CaptionAllTextTests.TextSlide("이장"));
        Assert.True(await console.PrepareDeckAsync(path, 1));
        session.Follow(1, CaptionDeck.AllTextKey);
        await Pump(console, 200);
        Assert.True(console.ScopeTrack.IsEnabled);
        Assert.True(console.CaptionOnlyStep.IsChecked); // the operator's own choice again
        Assert.False(session.SyncShow);
        Assert.Null(console.ScopeTrack.ToolTip);
        Assert.Equal(CaptionText.Get("CaptionConsole", "NextCaption"), console.NextText.Text);
        console.ScreenStep.IsChecked = true;
        Assert.True(session.SyncShow);
        Assert.True(session.Style.Sync); // the same saved value as the check box's
        Assert.Equal(CaptionText.Get("CaptionConsole", "NextScreen"), console.NextText.Text);
        session.SyncShow = false; // changed elsewhere: the selector follows
        await Pump(console, 100);
        Assert.True(console.CaptionOnlyStep.IsChecked);

        // And back to a song: greyed on "screen too", the kept choice untouched, in the session and in its file.
        var told = new System.Collections.Generic.List<bool>();
        session.PropertyChanged += (_, _) => told.Add(session.SyncShow);
        host.Show(Verses, ThreeVerses, 1);
        await Pump(console, 300);
        Assert.False(console.ScopeTrack.IsEnabled);
        Assert.Equal((true, false), (console.ScreenStep.IsChecked, console.CaptionOnlyStep.IsChecked));
        Assert.False(session.SyncShow);
        Assert.DoesNotContain(true, told);
    });

    // a077: the "look" fold is closed at first; opened, it is saved with the look, and its header sums the look up.
    [Fact]
    public Task TheLookFoldIsClosedAtFirstSavedAndSummed() => FakeCaptionHost.WithConsole(async (console, session, _, _) =>
    {
        Assert.False(session.Style.LookOpen);
        Assert.Equal(Visibility.Collapsed, console.LookRow.Visibility);
        // a087: the fold holds the source and the destinations too: the line starts with the source, then the look
        Assert.StartsWith($"{(console.ScreenMode.IsChecked == true ? console.ScreenMode : console.DirectMode).Content} · ", console.LookSummary.Text);
        Assert.Contains(" · " + string.Join(" · ", CaptionText.Get("CaptionConsole", $"Lines{session.CaptionLines}"),
            CaptionText.Get("CaptionConsole", session.ScoreSize switch { 0 => "Small", 2 => "Large", _ => "Medium" })) + " · ", console.LookSummary.Text);
        Assert.False(console.SettingsButton.IsVisible || console.ToObs.IsVisible); // (closed: not in the way during the service)
        ((System.Windows.Automation.Provider.IToggleProvider)new System.Windows.Automation.Peers.ToggleButtonAutomationPeer(console.LookToggle)).Toggle();
        await Pump(console, 100);
        Assert.True(session.Style.LookOpen);
        Assert.Equal(Visibility.Visible, console.LookRow.Visibility);
        session.CaptionLines = 2;
        await Pump(console, 100);
        Assert.Contains(" · " + CaptionText.Get("CaptionConsole", "Lines2") + " · ", console.LookSummary.Text);
        Assert.True(console.SettingsButton.IsVisible && console.ToObs.IsVisible);
        console.DirectMode.IsChecked = true; // the source is on the line
        Assert.StartsWith($"{console.DirectMode.Content} · ", console.LookSummary.Text);
    });

    // a077: the chips: OBS grey before it is set up, with its fix; a chip's click shows its details and fixes.
    [Fact]
    public Task AChipClickShowsItsDetailsAndFixes() => FakeCaptionHost.WithConsole(async (console, _, _, _) =>
    {
        await Pump(console, 100);
        Assert.Equal(ChipState.Unused, console.ObsChip.State); // OBS never set up here: not a problem
        Assert.Equal(ChipState.Unused, console.RecordChip.State);
        Assert.Equal(Visibility.Collapsed, console.AtemChip.Visibility); // no ATEM switch in this host
        Assert.Equal(Visibility.Collapsed, console.KeyChip.Visibility); // nor a key screen
        console.OpenChip(console.ObsChip);
        Assert.Equal(console.ObsChip.Text, console.ChipDetailTitle.Text);
        Assert.Equal(console.ObsChip.Fixes.Select(fix => fix.Name), console.ChipFixes.Children.OfType<Button>().Select(button => (string)button.Content));
        Assert.Contains(CaptionText.Get("CaptionConsole", "ChipCaptionSettings"), console.ObsChip.Fixes.Select(fix => fix.Name));
    });

    // a077 review: a page the host does not turn to, or cannot (its exception), is told; never silent, never the app's end.
    [Fact]
    public Task APageTheOutputDoesNotTurnToIsTold() => FakeCaptionHost.WithConsole(async (console, session, host, _) =>
    {
        host.Show(Verses, ThreeVerses, 0);
        await Pump(console, 300);
        host.PageStays = true;
        Click(console.NextButton);
        await Pump(console, 200);
        Assert.Equal([1], host.PagesAsked);
        Assert.Equal(CaptionText.Get("CaptionConsole", "StepNotTurned"), console.StepProblemText);
        host.PageThrows = new System.InvalidOperationException("no page");
        Click(console.NextButton);
        await Pump(console, 200);
        Assert.Equal(CaptionText.Format("CaptionConsole", "StepFailed", "no page"), console.StepProblemText);
        (host.PageStays, host.PageThrows) = (false, null);
        Click(console.NextButton);
        await Pump(console, 200);
        Assert.Equal("", console.StepProblemText);
    });

    // a077 review: the reason is of the place it was told at: the next item sent, or a page turned elsewhere, clears it.
    [Fact]
    public Task TheReasonGoesWithThePlaceItWasOf() => FakeCaptionHost.WithConsole(async (console, session, host, _) =>
    {
        host.Show(Verses, ThreeVerses, 2);
        await Pump(console, 300);
        Click(console.NextButton);
        await Pump(console, 200);
        Assert.NotEqual("", console.StepProblemText);
        host.Show(Verses with { Id = "song:next" }, ThreeVerses, 0); // F11
        await Pump(console, 300);
        Assert.Equal("", console.StepProblemText);
        Click(console.PreviousButton);
        await Pump(console, 200);
        Assert.Equal(CaptionText.Get("CaptionConsole", "StepFirstPage"), console.StepProblemText);
        host.Show(Verses with { Id = "song:next" }, ThreeVerses, 1); // turned from the main window
        await Pump(console, 300);
        Assert.Equal("", console.StepProblemText);
    });

    // a077 review: Esc closes an open chip's details first; the caption stays on air.
    [Fact]
    public Task EscClosesTheChipDetailsBeforeItHides() => FakeCaptionHost.WithConsole(async (console, session, host, _) =>
    {
        host.Show(Verses, ThreeVerses, 0);
        console.ToggleOnAir();
        await Pump(console, 200);
        console.OpenChip(console.ObsChip);
        Assert.True(console.ChipDetail.IsOpen);
        Assert.True(Press(console, Key.Escape));
        Assert.Equal((false, true), (console.ChipDetail.IsOpen, session.Visible));
        Assert.True(Press(console, Key.Escape));
        Assert.False(session.Visible);
    });

    // a077 review: the listener's step past a deck's last slide is the song's normal end, not a problem; the button's is told.
    [Fact]
    public Task TheSingingsEndOfTheDeckIsNoProblem() => FakeCaptionHost.WithConsole(async (console, session, host, directory) =>
    {
        var path = CaptionAllTextTests.WriteDeck(directory.FullName, [], CaptionAllTextTests.TextSlide("일장"), CaptionAllTextTests.TextSlide("이장"));
        Assert.True(await console.PrepareDeckAsync(path, 1));
        console.ScreenMode.IsChecked = true;
        session.Follow(1, CaptionDeck.AllTextKey);
        session.SyncShow = false;
        var singing = new FakeSinging();
        console.StartSinging = (_, _) => Task.FromResult<ISingingListener>(singing);
        await Pump(console, 200);
        console.AutoNext.IsChecked = true;
        await Pump(console, 200);
        singing.Sing(1, singing.Told.Count);
        await Pump(console, 300);
        Assert.Equal(2, session.CurrentSlide);
        singing.Sing(1, singing.Told.Count);
        await Pump(console, 300);
        Assert.Equal((2, ""), (session.CurrentSlide, console.StepProblemText));
        Click(console.NextButton);
        await Pump(console, 200);
        Assert.Equal(CaptionText.Get("CaptionConsole", "StepLastSlide"), console.StepProblemText);
    });

    // a077 review: "recover" on the tab asks over the window in use, never over the hidden settings window (it would leave the
    // main window free behind the question); from the open settings window, over that one.
    [Fact]
    public Task TheRecoverQuestionIsNotOwnedByTheHiddenSettingsWindow() => FakeCaptionHost.WithConsole(async (console, _, host, _) =>
    {
        await Pump(console, 200);
        typeof(CaptionConsole).GetField("_recoverable", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
            .SetValue(console, new CaptionRecovery(1, 1, host.PlanName, "draft", null, 1, "", [], [], [], -1));
        var owners = new System.Collections.Generic.List<Window?>();
        console.AskRecover = owner => { owners.Add(owner); return false; };
        console.Settings.ShowActivated = false;
        console.Settings.Show();
        Click(console.RecoverNowButton);
        console.Settings.Close(); // (hidden: it goes with the tab)
        Assert.False(console.Settings.IsVisible);
        Click(console.RecoverNowButton);
        Assert.Equal([console.Settings, null], owners);
    });

    // a077 review: another worship list makes a new tab: an ATEM settings window left open holds the new tab's card.
    [Fact]
    public Task AnOpenAtemWindowGetsTheNewTabsCard() => FakeCaptionHost.WithConsole(async (console, session, host, directory) =>
        {
            using var atem = new Axicultus.Atem.AtemCameraSwitch(directory.FullName, (_, _) => { }, null, _ => null)
                { ShowSettings = window => { window.ShowActivated = false; window.Show(); } };
            host.Atem = atem;
            host.Raise(CaptionHostChange.Atem);
            atem.OpenSettings();
            var window = Assert.IsType<Axicultus.Atem.AtemSettingsWindow>(atem.SettingsWindow);
            Assert.Same(console.AtemCard, window.Section);
            console.EndSession(planChanged: true);
            using var server = new CaptionBroadcastServer(session, 0);
            using var store = new CaptionRecoveryStore(System.IO.Path.Combine(directory.FullName, "second"));
            using var obs = new ObsOperator(directory.FullName, console.Dispatcher);
            var next = new CaptionConsole(host, session, server, store, obs, () => []);
            try
            {
                await Pump(next, 100);
                Assert.Same(next.AtemCard, window.Section);
            }
            finally
            {
                next.EndSession();
                window.Close();
            }
        },
        keyScreen: session => new CaptionKeyScreen(session, () => null, () => [], null, () => [CaptionKeyScreenTests.Operator], _ => new NoWindow()));

    // a077 review: the label before the four displays takes their room at the output column's least width (339 DIP in
    // Axicultuss): each choice still shows its whole text, in both languages.
    [Theory]
    [InlineData("ko-KR", 339)]
    [InlineData("en-US", 339)]
    [InlineData("ko-KR", 300)] // the tab's own least width, in the WPF app
    [InlineData("en-US", 300)]
    public Task TheDisplaysShowTheirWholeTextAtTheLeastWidth(string language, double width) => FakeCaptionHost.WithConsole(async (console, session, _, _) =>
    {
        session.SetStyle(session.Style with { LookOpen = true }); // (a087: they are in the settings fold)
        SizeAsWindow(console, width + 16, 600);
        await Pump(console, 300);
        foreach (var choice in new[] { console.AutoShow, console.TextOnly, console.ScoreOnly, console.ScoreAndText, console.ScreenMode, console.DirectMode })
        {
            var text = new TextBlock { Text = (string)choice.Content, FontFamily = choice.FontFamily, FontSize = choice.FontSize, FontWeight = choice.FontWeight };
            text.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            var presenter = VisualChild<ContentPresenter>(choice)!;
            double room = choice.ActualWidth - 2 * (((Border)System.Windows.Media.VisualTreeHelper.GetParent(presenter)).Padding.Left + 2);
            Assert.True(room >= text.DesiredSize.Width - 0.5, $"'{text.Text}' needs {text.DesiredSize.Width:0.#} of {room:0.#} DIP");
        }
        double settings = console.SettingsButton.TranslatePoint(new Point(0, 0), console).X;
        double source = console.DirectMode.TranslatePoint(new Point(console.DirectMode.ActualWidth, 0), console).X;
        Assert.True(source <= settings - 8, $"the source's choices end at {source:0.#}, the settings button starts at {settings:0.#}");
    }, language: language);

    private static T? VisualChild<T>(DependencyObject parent) where T : DependencyObject
    {
        for (int i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = System.Windows.Media.VisualTreeHelper.GetChild(parent, i);
            if ((child as T ?? VisualChild<T>(child)) is { } found) return found;
        }
        return null;
    }

    private sealed class NoWindow : System.IDisposable
    {
        public void Dispose() { }
    }
}
