using System;
using NetOffice.PowerPointApi.Enums;
using OfficeLib;
using Xunit;

namespace Axicultus.Tests;

public class PowerPointSlideStepTests
{
    // a136: going to the slide the show is on ends that slide's automatic video or its transition.
    [Theory]
    [InlineData(PpSlideShowState.ppSlideShowRunning, 2, 2, false)]
    [InlineData(PpSlideShowState.ppSlideShowRunning, 1, 2, true)]
    [InlineData(PpSlideShowState.ppSlideShowPaused, 2, 2, true)]
    [InlineData(PpSlideShowState.ppSlideShowBlackScreen, 2, 2, true)]
    [InlineData(PpSlideShowState.ppSlideShowWhiteScreen, 2, 2, true)]
    public void ARunningShowIsAskedToGoOnlyToAnotherSlide(PpSlideShowState state, int shown, int wanted, bool asked) =>
        Assert.Equal(asked, PowerPoint.GoToSlideNeeded(state, () => shown, wanted));

    [Fact]
    public void AnEndedShowHasNoSlideToReadAndIsAskedToGo() =>
        Assert.True(PowerPoint.GoToSlideNeeded(PpSlideShowState.ppSlideShowDone, () => throw new InvalidOperationException(), 2));
}
