using System;
using System.Runtime.ExceptionServices;
using System.Threading;
using OfficeLib;
using Xunit;

namespace Axicultus.Tests;

/// <summary>a136: the gate's rule for the short read of the live slide. No PowerPoint call: the clock and the probe are the test's.</summary>
public sealed class PowerPointGateBusyTests : IDisposable
{
    private readonly Func<long> clock = PowerPointGate.Now;
    private readonly Func<int, (PowerPoint.PowerPointAnswer Answer, string Detail)> probe = PowerPointGate.Ask;

    public void Dispose()
    {
        PowerPointGate.Now = clock;
        PowerPointGate.Ask = probe;
    }

    [Fact]
    public void ASlowButServedRead_RestsTheReadsForTwoSeconds_AndCommandsRun() => OnUiThread((later, _) =>
    {
        using (PowerPointGate read = Read(capMs: 100))
        {
            Thread.Sleep(40);
            Assert.False(read.Served(calls: 2, callsLeft: 9));
        }
        Assert.True(PowerPointGate.Busy);
        Assert.False(PowerPointGate.NotResponding);
        Assert.Null(Read(100));
        Command(taken: true);
        later(PowerPointGate.ReprobeIntervalMs - 1);
        Assert.True(PowerPointGate.Busy);
        later(1);
        Assert.False(PowerPointGate.Busy);
        using PowerPointGate next = Read(100);
        Assert.NotNull(next);
    });

    [Fact]
    public void AFastRead_GoesOn() => OnUiThread((_, _) =>
    {
        using (PowerPointGate read = Read(capMs: 60_000)) Assert.True(read.Served(calls: 2, callsLeft: 9));
        Assert.False(PowerPointGate.Busy);
        Assert.False(PowerPointGate.NotResponding);
    });

    // A window can answer while no call is served.
    [Fact]
    public void NoCallServed_IsNotResponding_AlsoWhenTheWindowAnswers() => OnUiThread((_, _) =>
    {
        GivenUpRead(served: false);
        Assert.True(PowerPointGate.NotResponding);
        Assert.False(PowerPointGate.Busy);
        Command(taken: false);
    });

    [Theory]
    [InlineData(PowerPoint.PowerPointAnswer.Answers, true)]
    [InlineData(PowerPoint.PowerPointAnswer.NotResponding, false)]
    public void ServedAndThenGivenUp_TheWindowDecides(PowerPoint.PowerPointAnswer window, bool busy) => OnUiThread((_, answer) =>
    {
        answer(window);
        GivenUpRead(served: true);
        Assert.Equal(busy, PowerPointGate.Busy);
        Assert.Equal(!busy, PowerPointGate.NotResponding);
    });

    private static PowerPointGate Read(int capMs) => PowerPointGate.Enter(PowerPointCallWeight.Light, "read", capMs);

    private static void Command(bool taken)
    {
        using PowerPointGate command = PowerPointGate.Enter(PowerPointCallWeight.Light, "command");
        Assert.Equal(taken, command != null);
    }

    private static void GivenUpRead(bool served)
    {
        using PowerPointGate read = Read(capMs: 50);
        if (served) read.Served(calls: 2, callsLeft: 0);
        Thread.Sleep(80);
        Assert.True(PowerPointCallLimit.Current.Expired());
    }

    // The gate works on an STA thread only. Its state is static: each test starts later than the last one and ends in "answers".
    private static long start = 1_000_000;

    private static void OnUiThread(Action<Action<int>, Action<PowerPoint.PowerPointAnswer>> test)
    {
        Exception failure = null;
        var thread = new Thread(() => failure = Record.Exception(() =>
        {
            long now = start += 1_000_000;
            var window = PowerPoint.PowerPointAnswer.Answers;
            PowerPointGate.Now = () => now;
            PowerPointGate.Ask = _ => (window, "test");
            try { test(ms => now += ms, answer => window = answer); }
            finally
            {
                window = PowerPoint.PowerPointAnswer.Answers;
                now += 10 * PowerPointGate.ReprobeIntervalMs;
                PowerPointGate.Enter(PowerPointCallWeight.Light, "end")?.Dispose();
            }
        })) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(30)));
        if (failure != null) ExceptionDispatchInfo.Throw(failure);
    }
}
