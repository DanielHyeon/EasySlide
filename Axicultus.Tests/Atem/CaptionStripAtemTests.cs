using System;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Axicultus.Atem;
using Axicultus.Wpf.Captions;
using Xunit;

namespace Axicultus.Wpf.Tests.Atem;

/// <summary>
/// a081: the ATEM camera row on the caption strip's line (the live and caption tabs'), under the tabs when the line is too
/// short. Laid out in a window of the widths given: the row and the strip settle (an earlier draft laid them out again and
/// again, and the UI thread's background work, the caption tab's pick among it, never ran).
/// </summary>
public sealed class CaptionStripAtemTests
{
    [Fact]
    public Task TheRowSitsOnTheTabsLine_ShowsTheNames_AndTheLayoutSettles() => StaHelper.RunOnStaAsync(async () =>
    {
        var strip = new CaptionTabStrip();
        var row = new AtemCameraRow();
        var holder = new Border { Width = 1000, Child = strip };
        var window = new Window
        {
            ShowActivated = false, ShowInTaskbar = false, SizeToContent = SizeToContent.WidthAndHeight, Content = holder,
        };
        CaptionTheme.Apply(window, dark: false);
        int sized = 0;
        // A layout loop never lets the test go on: past this many the row leaves the strip, which ends it, and the test fails.
        const int Loop = 200;
        row.SizeChanged += (_, _) => { if (++sized > Loop && strip.Atem != null) strip.Atem = null; };
        async Task Settled()
        {
            await Dispatcher.CurrentDispatcher.InvokeAsync(() => { }, DispatcherPriority.Background);
            await Dispatcher.CurrentDispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
            Assert.True(sized <= Loop, $"the row was laid out {sized} times: a layout loop");
        }
        try
        {
            window.Show();
            strip.Atem = row;
            await Settled();
            Assert.Equal(0, Grid.GetRow(strip.AtemSlot));
            Assert.Equal(0, row.BorderThickness.Bottom); // (the strip's own line is under it)
            Assert.Equal("ATEM 1", row.Camera(1).Content);
            Point at = row.TranslatePoint(new Point(0, 0), strip), tab = strip.CaptionTab.TranslatePoint(new Point(0, 0), strip);
            Assert.True(at.X >= tab.X + strip.CaptionTab.ActualWidth, $"the row at {at.X:0.#}, the tabs to {tab.X + strip.CaptionTab.ActualWidth:0.#}");

            int before = sized;
            await Settled();
            Assert.Equal(before, sized); // nothing lays the row out again on its own
            AtemStatus?[] statuses = [new(AtemState.Failed, AtemFailure.NoResponse), new(AtemState.Connecting), null];
            foreach (bool dot in new[] { false, true, false }) // (the caption tab shown: its ATEM chip says what the dot would)
                foreach (var status in statuses) // ("reconnect" shown with the first)
                {
                    row.StatusDotShown = dot;
                    row.Show(status);
                    await Settled();
                    Assert.Equal("ATEM 1", row.Camera(1).Content);
                }

            holder.Width = 300; // too short for the tabs and the row: the row under the tabs
            await Settled();
            Assert.Equal(1, Grid.GetRow(strip.AtemSlot));
            holder.Width = 1000;
            await Settled();
            Assert.Equal(0, Grid.GetRow(strip.AtemSlot));

            strip.Atem = null; // out of the strip: its own bottom line back
            Assert.Equal(1, row.BorderThickness.Bottom);
        }
        finally { window.Close(); }
    });
}
