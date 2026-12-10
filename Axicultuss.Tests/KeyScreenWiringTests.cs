#nullable enable
using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
using Axicultus.Captions;
using Axicultus.Util;
using Axicultus.Wpf.Captions;
using Xunit;
using Sw = System.Windows;

namespace Axicultus.Tests;

/// <summary>a053 review: what the main form gives the captions' key screen, and when it makes it look again.</summary>
public sealed class KeyScreenWiringTests
{
    private static readonly CaptionScreen Spare = new(new(-28720, -30000, 480, 270), new(-28720, -30000, 480, 270), 1, false, @"\\.\DISPLAY3");

    // The congregation output, only while it is in use.
    [Fact]
    public void TheOutputAreaIsTheShow()
    {
        var output = new MonitorPlacement(@"\\.\DISPLAY2", new Rectangle(1920, 0, 1920, 1080), Enabled: true);
        Assert.Equal([new CaptionOutputArea(new Sw.Rect(1920, 0, 1920, 1080))], FrmMain.OutputAreas(output, default, null));
        Assert.Empty(FrmMain.OutputAreas(output with { Enabled = false }, default, null));
    }

    // a060: the lyrics monitor is gone. A spare monitor that an old lyrics-monitor setting still names (with the old
    // "use another monitor" flag on) is no output of the app: the key screen may go on it, while the show's monitor and
    // the main window's stay refused.
    [Fact]
    public void ASpareMonitorIsFreeForTheKeyScreen()
    {
        CaptionScreen main = new(new(0, 0, 1920, 1080), new(0, 0, 1920, 1040), 1, true, @"\\.\DISPLAY1");
        CaptionScreen show = new(new(1920, 0, 1920, 1080), new(1920, 0, 1920, 1080), 1, false, @"\\.\DISPLAY2");
        CaptionScreen spare = new(new(3840, 0, 1280, 1024), new(3840, 0, 1280, 1024), 1, false, @"\\.\DISPLAY3");
        CaptionScreen[] screens = [main, show, spare];
        MonitorDevice[] displays = [new(main.Name, new Rectangle(0, 0, 1920, 1080), true), new(show.Name, new Rectangle(1920, 0, 1920, 1080), false),
            new(spare.Name, new Rectangle(3840, 0, 1280, 1024), false)];
        var output = MonitorLayout.ResolveOutput(displays, show.Name, true, false);
        var outputs = FrmMain.OutputAreas(output, FrmMain.MediaMonitor(displays, "", output, wide: false), null);
        var mainWindow = new Sw.Rect(100, 100, 1200, 800);

        Assert.Null(CaptionKeyScreen.Refusal(spare, screens, mainWindow, outputs));
        Assert.Equal("KeyOnOutput", CaptionKeyScreen.Refusal(show, screens, mainWindow, outputs));
        Assert.Equal("KeyOnMainWindow", CaptionKeyScreen.Refusal(main, screens, mainWindow, outputs));
    }

    // a060: nothing reads the old lyrics-monitor settings any more (they may stay in the registry: harmless), and there is no
    // lyrics monitor window to open.
    [Fact]
    public void TheOldLyricsMonitorSettingsAreNotRead()
    {
        Assert.Null(typeof(FrmMain).Assembly.GetType("Axicultus.FrmLyricsScreen"));
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(dir.FullName, "Axicultus.sln")))
            dir = dir.Parent ?? throw new InvalidOperationException($"Axicultus.sln is not above {AppContext.BaseDirectory}: run the tests from the repo's own bin.");
        foreach (string file in Directory.EnumerateFiles(Path.Combine(dir.FullName, "Axicultuss"), "*.cs", SearchOption.AllDirectories))
        {
            if (file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") || file.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}"))
                continue;
            string source = File.ReadAllText(file);
            foreach (string key in new[] { "\"LyricsMonitorName\"", "\"AlwaysTrySecondaryLyricsMonitor\"", "\"LyricsMonitorOption", "\"ShowLyricsMonitorAlertBox\"" })
                Assert.False(source.Contains(key, StringComparison.Ordinal), $"{file} reads the old setting {key}");
        }
    }

    // Code review 3: the media monitor (the options' media output monitor, and the live media window's monitor, which an
    // item can set) is another output screen.
    [Fact]
    public void TheMediaMonitorsAreOtherOutputs()
    {
        var output = new MonitorPlacement(@"\\.\DISPLAY2", new Rectangle(1920, 0, 1920, 1080), Enabled: true);
        var media = new MonitorPlacement(@"\\.\DISPLAY3", new Rectangle(3840, 0, 1280, 720), Enabled: true);
        var live = new MonitorPlacement(@"\\.\DISPLAY4", new Rectangle(5120, 0, 1280, 720), Enabled: true);
        Assert.Equal([new CaptionOutputArea(new Sw.Rect(1920, 0, 1920, 1080)), new CaptionOutputArea(new Sw.Rect(3840, 0, 1280, 720), Congregation: false),
                new CaptionOutputArea(new Sw.Rect(5120, 0, 1280, 720), Congregation: false)],
            FrmMain.OutputAreas(output, media, live));
        Assert.Equal([new CaptionOutputArea(new Sw.Rect(1920, 0, 1920, 1080))], FrmMain.OutputAreas(output, media with { Enabled = false }, null));
        // The options' media monitor as the show places media without an item's own (MonitorLayout.ResolveMedia).
        MonitorDevice[] displays = [new(@"\\.\DISPLAY2", new Rectangle(1920, 0, 1920, 1080), false), new(@"\\.\DISPLAY3", new Rectangle(3840, 0, 1280, 720), false)];
        Assert.Equal(@"\\.\DISPLAY3", FrmMain.MediaMonitor(displays, @"\\.\DISPLAY3", output, wide: true).DeviceName);
        Assert.Equal(output, FrmMain.MediaMonitor(displays, "", output, wide: true)); // none set: the output's
    }

    // The main form's place as the library reads it (minimized: where it comes back); none before it has a window.
    [Fact]
    public void TheMainFormsAreaIsReadFromItsWindow() => MonitorPresentationTests.RunOnSta(() =>
    {
        using var form = new Form { StartPosition = FormStartPosition.Manual, Location = new Point(-29900, -29900), Size = new Size(400, 200) };
        Assert.Null(FrmMain.MainFormArea(form));
        _ = form.Handle;
        Assert.Equal(CaptionWindowPlacement.Main(form.Handle), FrmMain.MainFormArea(form));
        Assert.NotNull(FrmMain.MainFormArea(form));
        form.Dispose();
        Assert.Null(FrmMain.MainFormArea(form));
    });

    // Each poll of the host makes the key screen look again (the main form moved, the options changed the outputs).
    [Fact]
    public void EachPollMakesTheKeyScreenLookAgain() => MonitorPresentationTests.RunOnSta(() =>
    {
        using var host = new WinFormsCaptionHost(new NoCommands(), () => new(new(), new(), false, false, false, 0, false));
        using var session = new CaptionSession(new Live());
        session.SetStyle(session.Style with { KeyMonitor = Spare.Name, Key = true });
        int reads = 0;
        using var key = new CaptionKeyScreen(session, () => { reads++; return null; }, () => [], null, () => [Spare], _ => new Nothing());
        FrmMain.FollowPolls(host, key);
        Assert.Same(key, host.KeyScreen);
        int before = reads;
        host.Poll();
        Assert.True(reads > before);
    });

    // The display settings changed: the form reads its monitors again, then tells the key screen.
    [Fact]
    public void AfterReadingTheMonitorsTheFormTellsTheKeyScreen()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(dir!.FullName, "Axicultus.sln"))) dir = dir.Parent;
        string source = File.ReadAllText(Path.Combine(dir.FullName, "Axicultuss", "Forms", "FrmMain.Events.cs"));
        string handler = source[source.IndexOf("private void OnMonitorSettingsChanged", StringComparison.Ordinal)..];
        handler = handler[..handler.IndexOf("private void RefreshMonitorLayout", StringComparison.Ordinal)];
        int read = handler.IndexOf("RefreshMonitorLayout()", StringComparison.Ordinal);
        Assert.InRange(read, 0, handler.IndexOf("DisplaysRead()", StringComparison.Ordinal));
    }

    private sealed class Nothing : IDisposable
    {
        public void Dispose() { }
    }

    private sealed class Live : ICaptionLiveSource
    {
        public CaptionLiveSnapshot Current { get; } = CaptionLiveSnapshot.Off;
        public event EventHandler<CaptionLiveSnapshot>? Changed { add { } remove { } }
    }

    private sealed class NoCommands : ICaptionCommands
    {
        public bool IsLoadingAnItem => false;
        public bool PickedInPreview => false;
        public string PlanName => "";
        public CaptionRow? PickedRow => null;
        public bool HasItemBeside(int direction) => false;
        public void StepOutput(int direction) { }
        public void ShowOutputSlide(int slide) { }
        public void SendPickedToOutput() { }
        public void WriteError(string action, Exception error) { }
        public void ToggleLiveCamera() { }
        public void StopLiveCamera() { }
    }
}
