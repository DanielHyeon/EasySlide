using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using Axicultus.Wpf.Captions;
using Axicultus.Wpf.Settings;
using Axicultus.Wpf.Shell;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Axicultus.Wpf.Tests.Shell;

/// <summary>
/// a053 review: what the WPF app gives the key screen (where it shows outputs, when it looks again). The displays are made
/// up and far off every real screen.
/// </summary>
[Collection("WPF Application")] // loads caption XAML the caption tab tests load too (see WpfApplicationCollection)
public sealed class CaptionKeyScreenAppTests
{
    private static readonly OutputDisplay Audience = new(@"\\.\DISPLAY2", "audience", -29360, -30000, 640, 360, 1);
    private static readonly OutputDisplay Stage = new(@"\\.\DISPLAY3", "stage", -28720, -30000, 480, 270, 1);

    private static Rect Area(OutputDisplay display) => new(display.X, display.Y, display.Width, display.Height);

    private static Task Idle() => Dispatcher.CurrentDispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle).Task;

    private static readonly OutputDisplay Primary = new(@"\\.\DISPLAY1", "operator", -30000, -30000, 640, 360, 1, IsPrimary: true);

    // displays: the app's displays (made up; none given: this PC's own)
    private static Task WithApp(Func<IServiceProvider, MainViewModel, Task> exercise, IReadOnlyList<OutputDisplay>? displays = null) => StaHelper.RunOnStaAsync(async () =>
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var registrations = new ServiceCollection();
            App.ConfigureServices(registrations, new SettingsServiceOptions(Path.Combine(directory.FullName, "settings.json"), directory.FullName),
                Dispatcher.CurrentDispatcher);
            if (displays != null) registrations.AddSingleton<Axicultus.Wpf.Platform.IDisplayService>(new FakeDisplays(displays));
            using var services = registrations.BuildServiceProvider();
            await exercise(services, services.GetRequiredService<MainViewModel>());
        }
        finally { directory.Delete(true); }
    });

    // The audience output (its window, or where the chosen display puts it) and the stage monitor's window.
    [Fact]
    public Task TheOutputAreasAreTheAudienceAndTheStage() => WithApp(async (services, main) =>
    {
        main.SelectedOutputDisplay = Audience;
        Assert.Contains(main.OutputAreas, area => area.Congregation && area.Area.IntersectsWith(Area(Audience)));
        services.GetRequiredService<IPreviewWindowService>().Open(Stage, windowed: false);
        await Idle();
        Assert.Contains(main.OutputAreas, area => !area.Congregation && area.Area.IntersectsWith(Area(Stage)));
        services.GetRequiredService<IPreviewWindowService>().Close();
    });

    // Code review 2: on three monitors the app picks a stage display by itself (StagePreferSecondary), and a stage display
    // that is only chosen is no output; the stage window open on it is, and opening it makes the key screen look again at once.
    [Fact]
    public Task AChosenStageDisplayCountsOnlyWhileTheStageIsOpen() => WithApp(async (services, main) =>
    {
        main.RefreshDisplays();
        var stage = Assert.IsType<OutputDisplay>(main.SelectedPreviewDisplay); // chosen by the app, never opened
        Assert.DoesNotContain(main.OutputAreas, area => !area.Congregation);
        using var session = new CaptionSession(new FakeCaptionHost.FakeLive());
        session.SetStyle(session.Style with { KeyMonitor = stage.Id, Key = true });
        using var key = new CaptionKeyScreen(session, () => null, () => main.OutputAreas, null,
            () => [.. new[] { Primary, Audience, Stage }.Select(d => new CaptionScreen(Area(d), Area(d), 1, d.IsPrimary, d.Id))], _ => new Nothing());
        var window = new Window { ShowActivated = false, ShowInTaskbar = false, WindowStyle = WindowStyle.None, Left = -20000, Top = -20000, Width = 100, Height = 50 };
        using var follow = MainWindow.FollowKeyScreen(window, main, key);
        Assert.NotNull(key.Window);
        services.GetRequiredService<IPreviewWindowService>().Open(stage, windowed: false);
        Assert.Null(key.Window); // at that moment
        Assert.Equal(CaptionText.Format("CaptionConsole", "KeyOnOtherOutput", CaptionKeyScreen.Label(stage.Id)), key.Problem);
        services.GetRequiredService<IPreviewWindowService>().Close();
        Assert.NotNull(key.Window);
        await Idle();
        window.Close();
    }, displays: [Primary, Audience, Stage]);

    private sealed class FakeDisplays(IReadOnlyList<OutputDisplay> displays) : Axicultus.Wpf.Platform.IDisplayService
    {
        public IReadOnlyList<OutputDisplay> GetDisplays() => displays;
        public OutputDisplay GetPrimaryDisplay() => displays.First(display => display.IsPrimary);
        public OutputDisplay GetPreferredDisplay(string? preferredDisplayId = null) =>
            displays.FirstOrDefault(display => display.Id == preferredDisplayId) ?? displays.FirstOrDefault(display => !display.IsPrimary) ?? GetPrimaryDisplay();
    }
    // Review 5a: the output's monitor picked while the saved one is "None": what the first notice of the change reads already
    // holds the new monitor (the key screen judged with it closes before the output window is put there).
    [Fact]
    public Task TheFirstNoticeOfAnOutputChangeReadsTheNewMonitor() => WithApp((services, main) =>
    {
        services.GetRequiredService<ISettingsService>().Set(AxicultusSettingKeys.DefaultOutputMonitorId, "None");
        main.RefreshDisplays();
        IReadOnlyList<CaptionOutputArea>? first = null;
        void Heard(object? sender, PropertyChangedEventArgs e) => first ??= main.OutputAreas;
        main.PropertyChanged += Heard;
        main.SelectedOutputDisplay = Audience;
        main.PropertyChanged -= Heard;
        Assert.NotNull(first);
        Assert.Contains(first, area => area.Congregation && area.Area.IntersectsWith(Area(Audience)));
        return Task.CompletedTask;
    });

    // The key screen looks again when the main window moves or resizes and when the outputs change; not after the end.
    [Fact]
    public Task TheKeyScreenLooksAgainWhenTheMainWindowOrTheOutputsChange() => WithApp(async (_, main) =>
    {
        using var session = new CaptionSession(new FakeCaptionHost.FakeLive());
        session.SetStyle(session.Style with { KeyMonitor = CaptionKeyScreenTests.Spare.Name, Key = true });
        int reads = 0;
        using var key = new CaptionKeyScreen(session, () => { reads++; return null; }, () => [], null,
            () => [CaptionKeyScreenTests.Operator, CaptionKeyScreenTests.Audience, CaptionKeyScreenTests.Spare], _ => new Nothing());
        var window = new Window { ShowActivated = false, ShowInTaskbar = false, WindowStyle = WindowStyle.None, Left = -20000, Top = -20000, Width = 100, Height = 50 };
        var follow = MainWindow.FollowKeyScreen(window, main, key);
        try
        {
            window.Show();
            await Idle();
            int before = reads;
            window.Left = -19990;
            await Idle();
            Assert.True(reads > before, "moved");
            before = reads;
            window.Width = 120;
            await Idle();
            Assert.True(reads > before, "resized");
            before = reads;
            main.SelectedOutputDisplay = Audience;
            await Idle();
            Assert.True(reads > before, "the output display");
            follow.Dispose();
            before = reads;
            window.Left = -19980;
            await Idle();
            Assert.Equal(before, reads);
        }
        finally
        {
            follow.Dispose();
            window.Close();
        }
    });

    // a089: the key screen up is on air. The main window tells the view model when it is up at the start, when it shows and
    // goes, and that it is gone once the window stops following it (the main window closes).
    [Fact]
    public Task TheKeyScreenUpHoldsTheOnAirMark() => WithApp((_, main) =>
    {
        using var session = new CaptionSession(new FakeCaptionHost.FakeLive());
        session.SetStyle(session.Style with { KeyMonitor = CaptionKeyScreenTests.Spare.Name, Key = true });
        using var key = new CaptionKeyScreen(session, () => null, () => [], null,
            () => [CaptionKeyScreenTests.Operator, CaptionKeyScreenTests.Audience, CaptionKeyScreenTests.Spare], _ => new Nothing());
        var window = new Window { ShowActivated = false, ShowInTaskbar = false, WindowStyle = WindowStyle.None, Left = -20000, Top = -20000, Width = 100, Height = 50 };
        var follow = MainWindow.FollowKeyScreen(window, main, key);
        try
        {
            Assert.True(key.Shown);
            Assert.True(main.OnAirMarkHeld, "the key screen is up when the window starts following it");
            session.SetStyle(session.Style with { Key = false });
            Assert.False(key.Shown);
            Assert.False(main.OnAirMarkHeld, "the key screen went");
            session.SetStyle(session.Style with { Key = true });
            Assert.True(main.OnAirMarkHeld, "the key screen is up again");
            follow.Dispose();
            Assert.False(main.OnAirMarkHeld, "the window stopped following it");
        }
        finally
        {
            follow.Dispose();
            window.Close();
        }
        return Task.CompletedTask;
    });

    // The display settings changed: the app reads them again (after its 250 ms wait), then tells the key screen.
    [Fact]
    public void AfterReadingTheDisplaysTheAppTellsTheKeyScreen()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(dir!.FullName, "Axicultus.sln"))) dir = dir.Parent;
        string source = File.ReadAllText(Path.Combine(dir.FullName, "Axicultus", "MainWindow.xaml.cs"));
        string handler = source[source.IndexOf("private void RefreshAfterDisplayChange", StringComparison.Ordinal)..];
        handler = handler[..handler.IndexOf("private void OnDisplaySettingsChanged", StringComparison.Ordinal)];
        int read = handler.IndexOf("RefreshDisplays()", StringComparison.Ordinal);
        Assert.InRange(read, 0, handler.IndexOf("DisplaysRead()", StringComparison.Ordinal));
    }

    private sealed class Nothing : IDisposable
    {
        public void Dispose() { }
    }
}
