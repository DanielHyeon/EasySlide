#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Windows.Forms;
using Axicultus.Captions;
using Axicultus.Wpf.Captions;
using Xunit;

namespace Axicultus.Tests;

// a089 task 2.9: what counts as audience output for the on-air mark, and the show's start and end being told.
public class OnAirTests
{
    [Fact]
    public void AudienceOutputIsTheShowTheCameraOrMediaWindowUpOrTheKeyScreen()
    {
        using var hidden = new Form();
        var closed = new Form();
        closed.Dispose();
        Assert.False(FrmMain.AudienceOutputOn(false, null, null, false));
        Assert.False(FrmMain.AudienceOutputOn(false, hidden, closed, false)); // (made but not shown, or closed: not on air)
        Assert.True(FrmMain.AudienceOutputOn(true, null, null, false));
        Assert.True(FrmMain.AudienceOutputOn(false, null, null, true));
        using var shown = new Form { ShowInTaskbar = false, StartPosition = FormStartPosition.Manual, Location = new(-32000, -32000), Size = new(10, 10) };
        shown.Show();
        Assert.True(FrmMain.AudienceOutputOn(false, shown, null, false));
        Assert.True(FrmMain.AudienceOutputOn(false, null, shown, false));
        shown.Hide();
        Assert.False(FrmMain.AudienceOutputOn(false, shown, shown, false));
    }

    [Fact]
    public void TheShowsStartAndEndAreToldOnce()
    {
        var show = new LiveShowState();
        var told = new List<bool>();
        show.RunningChanged += (_, _) => told.Add(show.Running);
        show.Running = true;
        show.Running = true;
        show.Running = false;
        show.Running = false;
        Assert.Equal([true, false], told);
    }

    [Fact]
    public void TheTestRunNeverUsesTheRealMarkName() =>
        Assert.NotEqual(Axicultus.Module.OnAirMark.Name, FrmMain.OnAirMarkName);

    // ---- the watch the main form holds (OnAirWatch), each change it is told of ----

    private sealed class Outputs
    {
        public Form? Camera, Media;
        public CaptionKeyScreen? Key;
    }

    // A watch over a show and output windows of the test's own, under a mark name of its own, on an STA thread with a
    // window standing in for the main form.
    private static void WithWatch(Action<OnAirWatch, LiveShowState, Outputs> exercise) => MonitorPresentationTests.RunOnSta(() =>
    {
        using var main = new Form();
        _ = main.Handle;
        var show = new LiveShowState();
        var outputs = new Outputs();
        var watch = new OnAirWatch(main, show, () => outputs.Camera, () => outputs.Media, () => outputs.Key?.Shown == true,
            $@"Local\Axicultus.ShowOnAir.Test.{Guid.NewGuid():N}", _ => { });
        try { exercise(watch, show, outputs); }
        finally { watch.End(); }
    });

    private static Form OutputWindow() =>
        new() { ShowInTaskbar = false, StartPosition = FormStartPosition.Manual, Location = new(-32000, -32000), Size = new(10, 10) };

    [Fact]
    public void TheMarkFollowsTheShowsStart() => WithWatch((watch, show, _) =>
    {
        Assert.False(watch.Held);
        show.Running = true;
        Assert.True(watch.Held);
    });

    // a089 review 1: the show's end lets the mark go only once the PowerPoint clean-up has reported that no slide show of
    // the app is left (a failed or abandoned clean-up keeps it: PowerPointShowMayBeUp stays set).
    [Fact]
    public void AfterTheShowTheMarkWaitsForThePowerPointCleanUp() => WithWatch((watch, show, _) =>
    {
        show.Running = true;
        show.Running = false;
        Assert.True(watch.Held, "the show stopped, its PowerPoint clean-up has not finished");
        Assert.True(show.PowerPointShowMayBeUp, "set by the show's start");
        show.PowerPointShowMayBeUp = false;
        Assert.False(watch.Held, "the clean-up reported that no slide show of the app is left");
    });

    [Theory]
    [InlineData(true, 0, 0, true)]
    [InlineData(false, 0, 0, false)] // PowerPoint did not answer, or stopped answering: given up
    [InlineData(true, 1, 0, false)] // a copy still listed (not every presentation could be read)
    [InlineData(true, 0, 1, false)] // a copy kept for a later clean-up (its Close failed)
    public void OnlyACleanUpThatEndedWithNoCopyLeftSaysNoSlideShowIsLeft(bool ended, int listed, int kept, bool none) =>
        Assert.Equal(none, Gf.NoSlideShowLeft(ended, listed, kept));

    // A show of lyrics only: the show end's clean-up has nothing to close and asks PowerPoint nothing.
    [Fact]
    public void AShowEndThatLeavesNoCopyClearsTheState()
    {
        bool before = Gf.Show.PowerPointShowMayBeUp;
        try
        {
            Assert.Equal(0, Gf.PowerpointList.Count);
            Gf.Show.PowerPointShowMayBeUp = true;
            Gf.ClearUpPowerpointWindows();
            Assert.False(Gf.Show.PowerPointShowMayBeUp);
        }
        finally { Gf.Show.PowerPointShowMayBeUp = before; }
    }

    // a089 part 3, item 2: a modal show whose window failed to open (ShowDialog threw) does not keep the mark: its PowerPoint
    // is cleaned up as at a show's end (copies pre-loaded for it may be open), and the clean-up decides whether a slide show
    // can be left. The app's own show state and clean-up, with no show copy listed (nothing is asked of PowerPoint).
    [Fact]
    public void AShowWhoseWindowDidNotOpenLetsTheMarkGoAfterItsCleanUp() => MonitorPresentationTests.RunOnSta(() =>
    {
        bool running = Gf.Show.Running, mayBeUp = Gf.Show.PowerPointShowMayBeUp;
        using var main = new Form();
        _ = main.Handle;
        var watch = new OnAirWatch(main, Gf.Show, () => null, () => null, () => false, $@"Local\Axicultus.ShowOnAir.Test.{Guid.NewGuid():N}", _ => { });
        try
        {
            Assert.Equal(0, Gf.PowerpointList.Count);
            Gf.Show.Running = true;
            Assert.True(watch.Held);
            FrmMain.EndShowThatDidNotOpen(Gf.Show, Gf.ClearUpPowerpointWindows);
            Assert.False(Gf.Show.Running);
            Assert.False(watch.Held, "the show did not open and its clean-up left no slide show");
        }
        finally
        {
            watch.End();
            Gf.Show.Running = running;
            Gf.Show.PowerPointShowMayBeUp = mayBeUp;
        }
    });

    // A clean-up that cannot say no slide show is left (PowerPoint did not answer, a copy stays open) keeps the mark.
    [Fact]
    public void AShowWhoseWindowDidNotOpenKeepsTheMarkWhenItsCleanUpLeavesASlideShow() => WithWatch((watch, show, _) =>
    {
        show.Running = true;
        bool cleanedUp = false;
        FrmMain.EndShowThatDidNotOpen(show, () => cleanedUp = true); // (reports nothing: the state stays set)
        Assert.True(cleanedUp);
        Assert.True(watch.Held);
        FrmMain.EndShowThatDidNotOpen(show, () => throw new InvalidOperationException("PowerPoint did not answer"));
        Assert.True(watch.Held);
    });

    [Fact]
    public void TheMarkFollowsTheCameraWindow() => WithWatch((watch, _, outputs) =>
    {
        using var camera = OutputWindow();
        outputs.Camera = camera;
        watch.Watch(camera);
        camera.Show();
        Assert.True(watch.Held, "the camera window is shown");
        camera.Hide();
        Assert.False(watch.Held, "the camera window is hidden");
        camera.Show();
        camera.Close();
        Application.DoEvents(); // (a window being closed still counts as visible: looked at again once it has gone)
        Assert.False(watch.Held, "the camera window is closed");
    });

    [Fact]
    public void TheMarkFollowsTheMediaWindow() => WithWatch((watch, _, outputs) =>
    {
        using var media = OutputWindow();
        outputs.Media = media;
        watch.Watch(media);
        media.Show();
        Assert.True(watch.Held);
        media.Close();
        Application.DoEvents();
        Assert.False(watch.Held);
    });

    [Fact]
    public void TheMarkFollowsTheKeyScreen() => WithWatch((watch, _, outputs) =>
    {
        using var session = new CaptionSession(new NoLive());
        session.SetStyle(session.Style with { KeyMonitor = Spare.Name, Key = true });
        using var key = new CaptionKeyScreen(session, () => null, () => [], null, () => [Spare], _ => new Nothing());
        outputs.Key = key;
        Assert.True(key.Shown);
        watch.Watch(key);
        Assert.True(watch.Held, "the key screen is up when it is watched");
        session.SetStyle(session.Style with { Key = false });
        Assert.False(key.Shown);
        Assert.False(watch.Held, "the key screen went");
        session.SetStyle(session.Style with { Key = true });
        Assert.True(watch.Held, "the key screen is up again");
    });

    [Fact]
    public void TheAppsCloseLetsTheMarkGoForGood() => WithWatch((watch, show, outputs) =>
    {
        using var camera = OutputWindow();
        outputs.Camera = camera;
        watch.Watch(camera);
        show.Running = true;
        watch.End();
        Assert.False(watch.Held);
        show.Running = false;
        show.Running = true;
        camera.Show(); // (a window it watched is still heard)
        Application.DoEvents();
        Assert.False(watch.Held, "nothing takes it again after the app has closed");
    });

    // The main form cannot be made in a test (its constructor reads the working folder): that it hands the watch its show,
    // its windows and its key screen, and ends it last when it closes, is read from its source.
    [Theory]
    [InlineData("FrmMain.cs", "public FrmMain()", "WatchOnAir();")]
    [InlineData("FrmMain.LiveCamera.cs", "_cameraWindow = window;", "WatchOnAir(window);")]
    [InlineData("FrmMain.MediaPlayer.cs", "_mediaPlayerWindow = new FrmLaunchMediaPlayer();", "WatchOnAir(_mediaPlayerWindow);")]
    [InlineData("FrmMain.Captions.cs", "private void StartKeyScreen(", "_onAir?.Watch(_keyScreen);")]
    [InlineData("FrmMain.Events.cs", "EndCaptions(); // the camera captions", "EndOnAirMark();")]
    [InlineData("FrmMain.Events.cs", "Closing(\"close the live camera window\", CloseCameraWindow);", "Closing(\"stop the media player\", CloseMediaPlayer);")] // (a116)
    [InlineData("FrmMain.Events.cs", "StopRunningShowSafely(\"Output monitor changed\");", "InUse: true")] // (a116: audio playing unseen stops too)
    [InlineData("FrmMain.Show.cs", "LogLiveShowFailure(\"Start_Presentation ShowDialog\", ex);", "EndShowThatDidNotOpen(Gf.Show, Gf.ClearUpPowerpointWindows);")]
    public void TheMainFormWiresTheWatch(string file, string after, string call) => AssertCallFollows(file, after, call);

    internal static void AssertCallFollows(string file, string after, string call)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(dir!.FullName, "Axicultus.sln"))) dir = dir.Parent;
        string source = File.ReadAllText(Path.Combine(dir.FullName, "Axicultuss", "Forms", file));
        int at = source.IndexOf(after, StringComparison.Ordinal);
        Assert.True(at >= 0, $"{file}: '{after}' not found");
        int next = source.IndexOf('}', at); // the call follows in the same block
        int found = source.IndexOf(call, at, StringComparison.Ordinal);
        Assert.True(found >= 0 && found < next, $"{file}: '{call}' does not follow '{after}' in its block");
    }

    private static readonly CaptionScreen Spare = new(new(-28720, -30000, 480, 270), new(-28720, -30000, 480, 270), 1, false, @"\\.\DISPLAY3");

    private sealed class Nothing : IDisposable
    {
        public void Dispose() { }
    }

    private sealed class NoLive : ICaptionLiveSource
    {
        public CaptionLiveSnapshot Current { get; } = CaptionLiveSnapshot.Off;
        public event EventHandler<CaptionLiveSnapshot>? Changed { add { } remove { } }
    }
}
