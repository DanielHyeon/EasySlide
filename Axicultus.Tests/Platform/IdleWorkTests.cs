using System;
using System.Threading;
using Axicultus.Interop;
using FluentAssertions;
using Xunit;

namespace Axicultus.Wpf.Tests.Platform;

// a070: the next slides of both apps are drawn a piece at a time between the operator's input (IdleWork.Run).
public class IdleWorkTests
{
    private static readonly TimeSpan Long = TimeSpan.FromSeconds(10);

    [Fact]
    public void StepsGoOnUntilNothingIsLeft()
    {
        int left = 5, ran = 0;
        IdleWork.Run(() => true, () => { ran++; return --left > 0; }, Long, () => false).Should().Be(5);
        ran.Should().Be(5);
    }

    [Fact]
    public void StopsOnceTheBudgetIsSpent()
    {
        int ran = 0;
        IdleWork.Run(() => true, () => { ran++; Thread.Sleep(30); return true; }, TimeSpan.FromMilliseconds(15), () => false).Should().Be(1);
        ran.Should().Be(1);
    }

    [Fact]
    public void InputWaitingStartsNoFurtherStep()
    {
        int ran = 0;
        IdleWork.Run(() => true, () => { ran++; return true; }, Long, () => true).Should().Be(1);
        ran.Should().Be(1); // the first runs (one step at most is waited for), none after it
    }

    [Fact]
    public void NothingRunsWhileASendRuns()
    {
        int ran = 0;
        IdleWork.Run(() => false, () => { ran++; return true; }, Long, () => false).Should().Be(0);
        ran.Should().Be(0);
    }

    [Fact]
    public void ASendStartedDuringAStepStopsTheNext()
    {
        bool sending = false;
        int ran = 0;
        IdleWork.Run(() => !sending, () => { ran++; sending = true; return true; }, Long, () => false).Should().Be(1);
        ran.Should().Be(1);
    }

    [Fact]
    public void AnEmptyQueueHasNoInputWaiting()
    {
        IdleWork.InputWaiting().Should().BeFalse(); // a test thread with no window has nothing queued
    }
}
