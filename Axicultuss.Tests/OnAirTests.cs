using System;
using System.Collections.Generic;
using System.Windows.Forms;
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
}
