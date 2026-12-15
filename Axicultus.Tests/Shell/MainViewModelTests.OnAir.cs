using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Axicultus.Wpf.Rendering;
using Axicultus.Wpf.Shell;
using FluentAssertions;
using Xunit;

namespace Axicultus.Wpf.Tests.Shell;

// a089 task 2.9: the on-air mark while any audience output is on (the test run's own mark name: TestOnAirMark). Each test
// turns one output on and off with nothing else on, so the hook that follows that output is the only one that can move the mark.
public partial class MainViewModelTests
{
    [Fact]
    public async Task OnAirMark_IsHeldWhileAnOutputIsOnAndGoesWithTheLastOneAndWithTheApp()
    {
        var sut = CreateSut(seedSampleQueue: false);
        sut.OnAirMarkHeld.Should().BeFalse("nothing is on air yet");

        sut.OpenOutputCommand.Execute(null);
        sut.OnAirMarkHeld.Should().BeTrue("the output window is open");
        Mutex.TryOpenExisting(TestOnAirMark.Name, out var seen).Should().BeTrue("the mark is a named mutex others can see");
        seen!.Dispose();

        sut.KeyScreenShown = true;
        await sut.CloseOutputCommand.ExecuteAsync(null);
        sut.OnAirMarkHeld.Should().BeTrue("the key screen is still on");
        sut.KeyScreenShown = false;
        sut.OnAirMarkHeld.Should().BeFalse("the last output went off");

        sut.KeyScreenShown = true;
        sut.OnAirMarkHeld.Should().BeTrue();
        sut.Dispose();
        sut.OnAirMarkHeld.Should().BeFalse("the app closes");
        sut.KeyScreenShown = true;
        sut.OnAirMarkHeld.Should().BeFalse("nothing takes it again after the app has closed");
    }

    // The session's own change (no output window is open): the show's start and end.
    [Fact]
    public void OnAirMark_FollowsTheShowsSession()
    {
        var session = new LiveSessionService();
        var output = new OutputWindowService();
        using var sut = CreateSut(seedSampleQueue: false, liveSession: session, output: output);
        session.GoLive(new LiveQueueItem("song:on-air", "Song", LiveItemKinds.Song) { Lyrics = "[1]\nla" }, "audience");
        sut.IsShowRunning.Should().BeTrue();
        output.Current.IsOpen.Should().BeFalse("no output window is open");
        sut.OnAirMarkHeld.Should().BeTrue("the show runs");

        session.Stop();
        sut.OnAirMarkHeld.Should().BeFalse("the show ended");
    }

    // File media on the output monitor's own player, with no show and no output window.
    [Fact]
    public void OnAirMark_FollowsMediaOnTheOutputMonitor()
    {
        using var folder = TempSettingsFolder.Create();
        var file = Path.Combine(folder.Root, "welcome.avi");
        File.WriteAllText(file, "media placeholder");
        var output = new OutputWindowService();
        using var sut = CreateSut(seedSampleQueue: false, output: output);
        sut.LoadQueue([new LiveQueueItem("media:welcome", "Welcome", LiveItemKinds.Media) { ContentPath = file }]);

        sut.PlaySelectedWorshipMediaOnOutputCommand.Execute(null);
        sut.Media.IsOutputPlayerVisible.Should().BeTrue();
        (sut.IsShowRunning || output.Current.IsOpen).Should().BeFalse("only the media is on");
        sut.OnAirMarkHeld.Should().BeTrue("media plays on the output monitor");

        sut.Media.Unload();
        sut.Media.IsOutputPlayerVisible.Should().BeFalse();
        sut.OnAirMarkHeld.Should().BeFalse("the media ended");
    }

    // A native slide show whose stop failed may still be on the audience monitor after the show and its output window have
    // gone: the mark stays until a stop succeeds.
    [Fact]
    public async Task OnAirMark_StaysWhileANativeSlideShowMayBeUpAndGoesWithTheStopThatSucceeds()
    {
        var show = new StopFailingShow();
        var (sut, _, _) = DeckSut(show);
        await sut.GoLiveCommand.ExecuteAsync(null);
        show.Starts.Should().Be(1);
        sut.OnAirMarkHeld.Should().BeTrue();

        show.StopFails = true;
        await sut.CloseOutputCommand.ExecuteAsync(null);
        sut.IsShowRunning.Should().BeFalse();
        sut.CloseOutputCommand.CanExecute(null).Should().BeFalse("the output window closed");
        sut.OnAirMarkHeld.Should().BeTrue("PowerPoint did not close its slide show: it may still be on the audience monitor");

        show.StopFails = false;
        await sut.StopLiveCommand.ExecuteAsync(null); // the operator asks again
        show.Stops.Should().Be(2);
        sut.OnAirMarkHeld.Should().BeFalse("the slide show is closed");
        sut.Dispose();
    }

    private sealed class StopFailingShow : IPowerPointSlideShowControl
    {
        public bool StopFails { get; set; }
        public int Starts { get; private set; }
        public int Stops { get; private set; }

        public Task StartAsync(PowerPointSlideShowRequest request, string outputMonitorName, CancellationToken cancellationToken = default)
        {
            Starts++;
            return Task.CompletedTask;
        }

        public Task TriggerNextAsync(PowerPointSlideShowRequest request, CancellationToken cancellationToken = default) => Task.CompletedTask;

        public Task StopAsync(CancellationToken cancellationToken = default)
        {
            Stops++;
            return StopFails ? Task.FromException(new InvalidOperationException("PowerPoint does not answer")) : Task.CompletedTask;
        }
    }
}
