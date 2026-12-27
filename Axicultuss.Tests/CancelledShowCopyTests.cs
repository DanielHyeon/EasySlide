using System;
using System.Collections;
using System.Diagnostics;
using System.Reflection;
using OfficeLib;
using Xunit;

namespace Axicultus.Tests;

/// <summary>a135: a show copy whose opening was given up is closed later, and only when it is the app's own. No PowerPoint call.</summary>
public sealed class CancelledShowCopyTests : IDisposable
{
    public CancelledShowCopyTests() => Forget();

    public void Dispose() => Forget();

    private static void Forget() =>
        ((IList)typeof(PowerPoint).GetField("cancelledOpens", BindingFlags.Static | BindingFlags.NonPublic)!.GetValue(null)!).Clear();

    [Theory]
    [InlineData(null)]
    [InlineData(@"C:\decks\a.pptx")]
    public void TheWrapperWasDropped_WhileAnOpeningWasLeft_ItStillWaits(string path)
    {
        var wrapper = new PowerPoint();
        wrapper.RememberCancelledOpen(path);
        wrapper.DropPowerPointApp();
        PowerPoint.CloseLeftOpenPresentations();
        Assert.Equal(1, PowerPoint.LeftOpenCount);
    }

    [Theory]
    [InlineData(1, 0, true)]
    [InlineData(1, 1, true)]
    [InlineData(2, 1, true)]
    [InlineData(1, 2, false)]
    public void MoreUntitledCopiesThanOpeningsGivenUp_NoneIsClosed(int waiting, int found, bool own) =>
        Assert.Equal(own, PowerPoint.AreOwnCopies(waiting, found));

    [Fact]
    public void TheWpfAppIsFoundByItsProcessName()
    {
        using var own = Process.GetCurrentProcess();
        Assert.True(PowerPoint.ProcessRuns(own.ProcessName));
        Assert.False(PowerPoint.ProcessRuns("no such a135 process"));
    }
}
