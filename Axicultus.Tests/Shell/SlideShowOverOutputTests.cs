using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using Axicultus.Wpf.Controls;
using Axicultus.Wpf.Interop;
using Axicultus.Wpf.Media;
using Axicultus.Wpf.Platform;
using Axicultus.Wpf.Rendering;
using Axicultus.Wpf.Shell;
using FluentAssertions;
using Xunit;

namespace Axicultus.Wpf.Tests.Shell;

// a133: PowerPoint's show window lies over the output window while a deck is to be seen, and under it otherwise.
[Collection("WPF Application")]
public sealed class SlideShowOverOutputTests
{
    private const string Deck = @"C:\decks\service.pptx";

    private sealed class Slides : IPowerPointSlideShowControl
    {
        public List<PowerPointAudience?> Orders { get; } = [];
        public void OrderOutput(PowerPointAudience? audience) => Orders.Add(audience);
        public Task StartAsync(PowerPointSlideShowRequest request, string name, CancellationToken token = default) => Task.CompletedTask;
        public Task TriggerNextAsync(PowerPointSlideShowRequest request, CancellationToken token = default) => Task.CompletedTask;
        public Task StopAsync(CancellationToken token = default) => Task.CompletedTask;
    }

    private static void Pump(Func<bool>? until = null)
    {
        var frame = new DispatcherFrame();
        long end = Environment.TickCount64 + 5000;
        var timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(10) };
        timer.Tick += (_, _) => { if (until?.Invoke() != false || Environment.TickCount64 > end) { timer.Stop(); frame.Continue = false; } };
        timer.Start();
        Dispatcher.PushFrame(frame);
    }

    private static readonly LiveSessionSnapshot DeckLive = LiveSessionSnapshot.Off with
        { State = LiveState.Active, CurrentItemId = "deck", CurrentItemKind = LiveItemKinds.PowerPoint, PptPath = Deck, PptSlideNumber = 1 };

    // The output window tells what is to be seen in its place, after every change of it.
    [Fact]
    public void TheOutputWindow_AsksForTheShowOnlyWhileADeckIsSeen() => StaHelper.RunOnSta(() =>
    {
        var slides = new Slides();
        using var bridge = new AttachableMediaPlaybackBackend();
        using var playback = new MediaPlaybackService(bridge);
        using var scene = new OutputWindowViewModel();
        var window = new OutputWindow { Topmost = true };
        window.AttachMedia(bridge, playback, slides: slides);
        window.Bind(scene);
        typeof(OutputWindow).GetField("_shown", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(window, true); // (no window on the desktop)

        string? After(LiveSessionSnapshot session)
        {
            scene.ApplySession(session);
            Pump();
            return slides.Orders[^1]?.Deck;
        }

        After(DeckLive).Should().Be(Deck);
        After(DeckLive with { State = LiveState.Hidden, IsBlackout = true }).Should().BeNull("black is this window's");
        After(DeckLive with { State = LiveState.Hidden }).Should().BeNull("hide is this window's");
        After(DeckLive with { State = LiveState.Hidden, IsCleared = true }).Should().Be(Deck, "clear leaves the deck");
        After(DeckLive with { CurrentItemId = "song", CurrentItemKind = LiveItemKinds.Song, PptPath = null }).Should().BeNull();
        After(DeckLive).Should().Be(Deck);
        int orders = slides.Orders.Count;
        After(DeckLive with { PptSlideNumber = 2 }).Should().Be(Deck);
        slides.Orders.Should().HaveCount(orders, "a slide step changes nothing in the order");

        // A message or an alert is drawn by this window.
        After(DeckLive with { LyricsAlertMessage = "car 1234" }).Should().BeNull("a live message is up");
        After(DeckLive with { LyricsAlertMessage = "car 1234", PptSlideNumber = 2 }).Should().BeNull("it stays up over the next slide");
        After(DeckLive).Should().Be(Deck, "the message is gone");
        After(DeckLive with { IsReferenceAlertVisible = true, ReferenceAlertText = "Psalm 23" }).Should().BeNull("a reference alert is up");
        After(DeckLive).Should().Be(Deck);
        var alert = new OutputAlert("child 7", false, false, false);
        After(DeckLive with { MessageAlert = alert }).Should().BeNull("a message alert is up");
        After(DeckLive with { ParentalAlert = alert with { ExpiresAt = DateTimeOffset.UtcNow.AddMinutes(1) } }).Should().BeNull("a parental alert is up");
        After(DeckLive with { MessageAlert = alert with { ExpiresAt = DateTimeOffset.UtcNow.AddSeconds(-1) } }).Should().Be(Deck, "its time is over");
        After(DeckLive with { State = LiveState.Hidden, IsBlackout = true, LyricsAlertMessage = "car 1234" }).Should().BeNull("black hides both");
        After(DeckLive with { State = LiveState.Hidden, IsCleared = true, LyricsAlertMessage = "car 1234" }).Should().Be(Deck, "clear shows no message");

        After(DeckLive with { State = LiveState.Hidden, IsCleared = true, MessageAlert = alert }).Should().Be(Deck, "clear shows no alert");

        window.Topmost = false; // the output area is on the operator's monitor
        After(DeckLive with { CurrentItemTitle = "x", State = LiveState.Hidden }).Should().BeNull();
        slides.Orders[^1].Should().BeNull();

        window.Topmost = true;
        After(DeckLive).Should().Be(Deck);
        window.Close();
        slides.Orders[^1].Should().BeNull("the window is gone");
    });

    // A banner goes by its own clock; the session and the scene do not change then.
    [Fact]
    public void AnAlertThatRunsOut_BringsTheShowBack() => StaHelper.RunOnSta(() =>
    {
        var slides = new Slides();
        using var bridge = new AttachableMediaPlaybackBackend();
        using var playback = new MediaPlaybackService(bridge);
        using var scene = new OutputWindowViewModel();
        var window = new OutputWindow { Topmost = true };
        window.AttachMedia(bridge, playback, slides: slides);
        window.Bind(scene);
        var host = At("host"); // (the banner's clock runs in a window that is shown)
        try
        {
            typeof(OutputWindow).GetField("_shown", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(window, true);
            var picture = window.Content;
            (window.Content, host.Content, host.DataContext) = (null, picture, scene);
            Show(host);
            scene.ApplySession(DeckLive with { ParentalAlert = new OutputAlert("child 7", false, false, false, DateTimeOffset.UtcNow.AddSeconds(1)) });
            Pump();
            slides.Orders[^1]!.Deck.Should().BeNull("the alert is up");
            Pump(() => slides.Orders[^1]?.Deck == Deck);
            slides.Orders[^1]!.Deck.Should().Be(Deck);
        }
        finally { host.Close(); }
    });

    private sealed class Camera : IMediaPlaybackBackend
    {
        public void Load(MediaPlaybackSnapshot snapshot) { }
        public void Play() { }
        public void Pause() { }
        public void Stop() { }
        public void Seek(TimeSpan position) { }
        public void ApplySettings(MediaPlaybackSnapshot snapshot) { }
        public void Unload() { }
    }

    // a141: a camera is no clip that waits for its row: playing or paused, it stays in the output window, and that window stays over
    // the deck's show until the camera is switched off. Then the slides are seen at once, without a new send.
    [Theory]
    [InlineData("row", false)]
    [InlineData("row", true)]
    [InlineData("switch", false)]
    [InlineData("switch", true)]
    public void ADeckSentWhileACameraIsOn_IsUnderIt_UntilTheCameraIsSwitchedOff(string by, bool paused) => StaHelper.RunOnSta(() =>
    {
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
        var folder = Directory.CreateTempSubdirectory("a141");
        string path = Path.Combine(folder.FullName, "service.pptx");
        File.WriteAllText(path, "slides");
        var slides = new Slides();
        var bridge = new AttachableMediaPlaybackBackend();
        using var playback = new MediaPlaybackService(bridge);
        var session = new LiveSessionService();
        using var scene = new OutputWindowViewModel();
        session.SessionChanged += (_, e) => scene.ApplySession(e.Snapshot);
        var window = new OutputWindow { Topmost = true };
        using var none = new AttachableMediaPlaybackBackend(); // (the window's own player opens no camera here)
        window.AttachMedia(none, playback, slides: slides);
        window.Bind(scene);
        typeof(OutputWindow).GetField("_shown", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(window, true); // (no window on the desktop)
        bridge.Attach(new Camera());
        using var vm = MainViewModelTests.CreateSut(liveSession: session, playback: playback, seedSampleQueue: false, powerPointSlideShow: slides);
        vm.LoadQueue(
        [
            new("camera", "Camera", LiveItemKinds.Song) { Lyrics = "one", UseIndividualFormatting = true, FormatData = "50=3>55=1>" },
            new("deck", "Service", LiveItemKinds.PowerPoint) { ContentPath = path },
            new("song", "Closing", LiveItemKinds.Song) { Lyrics = "two" },
        ]);
        void Send(int row)
        {
            vm.SelectedItem = vm.Queue[row];
            vm.GoLiveCommand.Execute(null);
            Pump(() => session.Current.CurrentItemId == vm.Queue[row].Id && !vm.GoLiveCommand.IsRunning);
            Pump();
            session.Current.CurrentItemId.Should().Be(vm.Queue[row].Id);
        }
        (bool CameraOn, bool CameraSeen, string? DeckOver) Now()
        {
            Pump();
            return (vm.IsOutputCameraOn, window.Scene.OutputCameraImage.Visibility == Visibility.Visible, slides.Orders[^1]?.Deck);
        }

        Send(0);
        if (by == "row") vm.PlayOutputMediaCommand.Execute(null); else vm.ToggleOutputCameraCommand.Execute(null);
        playback.Current.State.Should().Be(MediaPlaybackState.Playing);
        if (paused) vm.Media.PlayPauseCommand.Execute(null);
        var state = paused ? MediaPlaybackState.Paused : MediaPlaybackState.Playing;
        playback.Current.State.Should().Be(state);

        Send(1);
        Now().Should().Be((true, true, null), "the output window stays over the show");
        playback.Current.State.Should().Be(state);

        vm.ToggleOutputCameraCommand.Execute(null);
        Now().Should().Be((false, false, path), "the slides are seen at once");
        session.Current.CurrentItemId.Should().Be("deck");

        vm.ToggleOutputCameraCommand.Execute(null);
        Now().Should().Be((true, true, null), "switched on over the deck");
        if (paused) vm.Media.PlayPauseCommand.Execute(null);

        Send(2);
        Now().Should().Be((true, true, null), "the next song leaves the camera on");
        vm.ToggleOutputCameraCommand.Execute(null);
        Now().Should().Be((false, false, null), "the song is in the output window");
        window.Close();
        folder.Delete(recursive: true);
    });

    // Time for the worker, which moves this thread's windows.
    private static void Settle()
    {
        long end = Environment.TickCount64 + 300;
        Pump(() => Environment.TickCount64 > end);
    }

    private static Window At(string title) => new()
    {
        Title = title, Left = -4000, Top = -4000, Width = 80, Height = 60, WindowStyle = WindowStyle.None, ShowInTaskbar = false,
        WindowStartupLocation = WindowStartupLocation.Manual, ShowActivated = false, Topmost = true, Opacity = 0
    };

    private static nint Show(Window window)
    {
        window.Show();
        return new WindowInteropHelper(window).Handle;
    }

    // Three real windows stand for the output window, the show and the media player.
    [Fact]
    public void TheShow_FollowsWhatIsLive_AndNeverCoversThePlayer() => StaHelper.RunOnSta(() =>
    {
        Window output = At("output"), show = At("show"), player = At("player"), shell = At("operator"), gone = At("gone");
        shell.Topmost = false;
        var session = new OfficePptSession(() => throw new InvalidOperationException());
        using var slides = new OfficePowerPointSlideShowControl(() => session);
        try
        {
            nint operator_ = Show(shell), show_ = Show(show), output_ = Show(output), player_ = Show(player);
            // (the control makes its session at the first call)
            slides.StartAsync(new(Deck, 1, PowerPointSlideShowTarget.Output), "").ContinueWith(done => _ = done.Exception);
            Pump(() => session.Audience != null);
            typeof(OfficePptSession).GetField("_outputShow", BindingFlags.NonPublic | BindingFlags.Instance)!
                .SetValue(session, new OfficePptSession.OutputShow(Deck, show_, null, true));
            DesktopWindowPlacement.IsOver(output_, show_).Should().BeTrue("PowerPoint's window came up behind");
            nint before = GetForegroundWindow();

            slides.OrderOutput(new(output_, Deck, PlayerOver: true));
            Pump();
            Thread.Sleep(100);
            Pump();
            DesktopWindowPlacement.IsOver(output_, show_).Should().BeTrue("the player covers both, the show waits");

            slides.OrderOutput(new(output_, Deck, PlayerOver: false));
            Pump(() => DesktopWindowPlacement.IsOver(show_, output_));
            DesktopWindowPlacement.IsOver(show_, output_).Should().BeTrue();
            slides.OutputShowError.Should().BeNull();

            DesktopWindowPlacement.PutOver(player_, show_);
            slides.OrderOutput(new(output_, null, PlayerOver: true));
            DesktopWindowPlacement.IsOver(output_, show_).Should().BeTrue("at once, without PowerPoint");
            DesktopWindowPlacement.IsOver(player_, output_).Should().BeTrue("the video stays over all");

            slides.OrderOutput(new(output_, @"C:\decks\other.pptx", PlayerOver: false));
            Pump();
            DesktopWindowPlacement.IsOver(output_, show_).Should().BeTrue("another deck is live, this one is old");

            slides.OrderOutput(new(output_, Deck, PlayerOver: false));
            Pump(() => DesktopWindowPlacement.IsOver(show_, output_));
            DesktopWindowPlacement.IsOver(show_, output_).Should().BeTrue();
            if (before != 0) new[] { show_, output_, player_ }.Should().NotContain(GetForegroundWindow(), "no window takes the keyboard");

            // The output window leaves its own monitor (it is not topmost there): the show must not stay over the operator's windows.
            output.Topmost = false;
            slides.OrderOutput(null);
            Pump(() => !OfficeLib.PowerPoint.IsTopMostWindow(show_));
            OfficeLib.PowerPoint.IsTopMostWindow(show_).Should().BeFalse("null: not topmost");
            DesktopWindowPlacement.IsOver(output_, show_).Should().BeTrue("on the same monitor the output window is seen");
            Pump(() => DesktopWindowPlacement.IsOver(operator_, show_));
            DesktopWindowPlacement.IsOver(operator_, show_).Should().BeTrue("the show does not cover the operator window when the output goes back alone");
            session.OrderOutputShowAsync().ContinueWith(done => _ = done.Exception);
            Settle();
            OfficeLib.PowerPoint.IsTopMostWindow(show_).Should().BeFalse("a poll does not raise it again");
            slides.OutputShowError.Should().BeNull();
            output.Topmost = true;
            slides.OrderOutput(new(output_, Deck, PlayerOver: false));
            Pump(() => DesktopWindowPlacement.IsOver(show_, output_));
            DesktopWindowPlacement.IsOver(show_, output_).Should().BeTrue("the output window is back on its own monitor");

            // The operator sends something else while PowerPoint's window is moved.
            var tell = session.Audience;
            DesktopWindowPlacement.PutOver(output_, show_);
            int asked = 0;
            session.Audience = () => new(output_, Interlocked.Increment(ref asked) == 1 ? Deck : null, false);
            session.OrderOutputShowAsync().ContinueWith(done => _ = done.Exception);
            Settle();
            asked.Should().BeGreaterThan(2);
            DesktopWindowPlacement.IsOver(output_, show_).Should().BeTrue("the last word counts");
            session.Audience = tell;

            // A show whose window is not found: what the poll says about it stays until the window is found.
            var shown = typeof(OfficePptSession).GetField("_outputShow", BindingFlags.NonPublic | BindingFlags.Instance)!;
            shown.SetValue(session, new OfficePptSession.OutputShow(Deck, 0, null, true));
            typeof(OfficePptSession).GetProperty("OutputShowError", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(session, "not found");
            session.OrderOutputShowAsync().ContinueWith(done => _ = done.Exception);
            Settle();
            slides.OutputShowError.Should().Be("not found");
            // A show that was ended in PowerPoint: its window is gone, and that is no fault of the order.
            nint gone_ = Show(gone);
            gone.Close();
            shown.SetValue(session, new OfficePptSession.OutputShow(Deck, gone_, null, true));
            session.OrderOutputShowAsync().ContinueWith(done => _ = done.Exception);
            Settle();
            slides.OutputShowError.Should().BeNull("the window is gone");

            shown.SetValue(session, new OfficePptSession.OutputShow(Deck, show_, null, true));
            slides.OrderOutput(new(output_, Deck, PlayerOver: false));
            Pump(() => slides.OutputShowError == null && DesktopWindowPlacement.IsOver(show_, output_));
            slides.OutputShowError.Should().BeNull();

            slides.StopAsync().ContinueWith(done => _ = done.Exception);
            Pump(() => !OfficeLib.PowerPoint.IsTopMostWindow(show_));
            OfficeLib.PowerPoint.IsTopMostWindow(show_).Should().BeFalse("nothing topmost is left after the show");
        }
        finally
        {
            foreach (var window in new[] { player, output, show, shell, gone }) window.Close();
        }
    });

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern nint GetForegroundWindow();
}
