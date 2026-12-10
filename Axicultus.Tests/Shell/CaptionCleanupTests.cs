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

    // a077: "다음" steps a song whatever the scope: with "자막만 넘김" (sync off) the output panel turns as a step card does.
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

    // a077: Space on the caption tab is "다음" (as on the live tab); it never shows or hides the caption (F6 and the switch do).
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

    // a077: "앞 스크린" with the ATEM destination on shows the orange warning beside the destinations; it never blocks and goes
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

    private sealed class NoWindow : System.IDisposable
    {
        public void Dispose() { }
    }
}
