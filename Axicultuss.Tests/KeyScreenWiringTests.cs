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

    // The congregation output and the lyrics monitor, each only while it is in use.
    [Fact]
    public void TheOutputAreasAreTheShowAndTheLyricsMonitor()
    {
        var output = new MonitorPlacement(@"\\.\DISPLAY2", new Rectangle(1920, 0, 1920, 1080), Enabled: true);
        var lyrics = new MonitorPlacement(@"\\.\DISPLAY3", new Rectangle(3840, 0, 1280, 1024), Enabled: true);
        Assert.Equal([new CaptionOutputArea(new Sw.Rect(1920, 0, 1920, 1080)), new CaptionOutputArea(new Sw.Rect(3840, 0, 1280, 1024), Congregation: false)],
            FrmMain.OutputAreas(output, lyrics, default, null));
        Assert.Equal([new CaptionOutputArea(new Sw.Rect(3840, 0, 1280, 1024), Congregation: false)],
            FrmMain.OutputAreas(output with { Enabled = false }, lyrics, default, null));
        Assert.Empty(FrmMain.OutputAreas(output with { Enabled = false }, lyrics with { Bounds = Rectangle.Empty }, default, null));
    }

    // a064: a saved lyrics monitor is no output until a show opens its window (the key screen refused that monitor with no
    // show running); while the window is open it is one, where the window is.
    [Fact]
    public void TheLyricsMonitorCountsOnlyWhileItsWindowIsOpen() => MonitorPresentationTests.RunOnSta(() =>
    {
        using var show = new FrmLaunchShow();
        Assert.Null(show.LiveLyricsArea);
        var bounds = new Rectangle(-28720, -30000, 480, 270);
        var window = new FrmLyricsScreen(new MonitorPlacement(@"\\.\DISPLAY3", bounds, true), new RegistrySettings(new RegistrySettingsTests.MemoryStore(), _ => { }));
        // (as OpenLyricsMonitor puts it during a show; opening it for real reads the app's settings)
        typeof(FrmLaunchShow).GetField("lyricsWindow", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.SetValue(show, window);
        Assert.Equal(new MonitorPlacement(@"\\.\DISPLAY3", bounds, true), show.LiveLyricsArea);
        show.CloseLyricsMonitor();
        Assert.True(window.IsDisposed);
        Assert.Null(show.LiveLyricsArea);
    });

    // Code review 3: the media monitor (the options' media output monitor, and the live media window's monitor, which an
    // item can set) is another output screen.
    [Fact]
    public void TheMediaMonitorsAreOtherOutputs()
    {
        var output = new MonitorPlacement(@"\\.\DISPLAY2", new Rectangle(1920, 0, 1920, 1080), Enabled: true);
        var lyrics = new MonitorPlacement(null!, Rectangle.Empty, Enabled: false);
        var media = new MonitorPlacement(@"\\.\DISPLAY3", new Rectangle(3840, 0, 1280, 720), Enabled: true);
        var live = new MonitorPlacement(@"\\.\DISPLAY4", new Rectangle(5120, 0, 1280, 720), Enabled: true);
        Assert.Equal([new CaptionOutputArea(new Sw.Rect(1920, 0, 1920, 1080)), new CaptionOutputArea(new Sw.Rect(3840, 0, 1280, 720), Congregation: false),
                new CaptionOutputArea(new Sw.Rect(5120, 0, 1280, 720), Congregation: false)],
            FrmMain.OutputAreas(output, lyrics, media, live));
        Assert.Equal([new CaptionOutputArea(new Sw.Rect(1920, 0, 1920, 1080))], FrmMain.OutputAreas(output, lyrics, media with { Enabled = false }, null));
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
    }
}
