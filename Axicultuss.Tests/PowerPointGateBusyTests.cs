using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Threading;
using OfficeLib;
using Xunit;

namespace Axicultus.Tests;

// The gate's clock, probe and times are static: no other test may meet the ones of these tests.
[CollectionDefinition("PowerPoint gate", DisableParallelization = true)]
public sealed class PowerPointGateCollection;

/// <summary>a136, a139: the gate's rules for the short read of the live slide. No PowerPoint call: the clock and the probe are the test's.</summary>
[Collection("PowerPoint gate")]
public sealed class PowerPointGateBusyTests : IDisposable
{
    private readonly Func<long> clock = PowerPointGate.Now;
    private readonly Func<int, (PowerPoint.PowerPointAnswer Answer, string Detail)> probe = PowerPointGate.Ask;

    public void Dispose()
    {
        PowerPointGate.Now = clock;
        PowerPointGate.Ask = probe;
        PowerPointGate.ForgetTimes();
    }

    // The test clock is far ahead of the real one: its times left in the gate would keep it "busy" and "just answered" from here on.
    [Fact]
    public void AfterATest_NothingOfItsClockIsLeft()
    {
        ASlowButServedRead_RestsTheReadsForTwoSeconds_AndCommandsRun();
        Dispose();
        int asked = 0;
        PowerPointGate.Ask = _ => { asked++; return (PowerPoint.PowerPointAnswer.Answers, "test"); };
        OnStaThread(() =>
        {
            Assert.False(PowerPointGate.Busy);
            using (PowerPointGate heavy = Heavy()) Assert.NotNull(heavy);
            Assert.Equal(1, asked);
            using PowerPointGate read = Read(100);
            Assert.NotNull(read);
        });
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

    // Only a light group is a short read: the show's files are opened ahead by heavy groups with a cap, also while Busy.
    [Fact]
    public void AHeavyGroupWithACap_RunsWhileBusy() => OnUiThread((_, _) =>
    {
        GivenUpRead(served: true);
        Assert.True(PowerPointGate.Busy);
        using PowerPointGate heavy = Heavy(capMs: 1000);
        Assert.NotNull(heavy);
    });

    // Two of eleven calls: with a cap of 5500 ms the limit is 1000 ms.
    [Theory]
    [InlineData(600, true)]
    [InlineData(1100, false)]
    public void ARead_IsTooSlow_WhenTheOtherCallsCannotEndInTheCap(int twoCallsTook, bool goesOn) => OnUiThread((_, _) =>
    {
        using (PowerPointGate read = Read(capMs: 5500))
        {
            Thread.Sleep(twoCallsTook);
            Assert.Equal(goesOn, read.Served(calls: 2, callsLeft: 9));
        }
        Assert.Equal(!goesOn, PowerPointGate.Busy);
    });

    [Fact]
    public void AFastRead_GoesOn() => OnUiThread((_, _) =>
    {
        using (PowerPointGate read = Read(capMs: 60_000)) Assert.True(read.Served(calls: 2, callsLeft: 9));
        Assert.False(PowerPointGate.Busy);
        Assert.False(PowerPointGate.NotResponding);
    });

    // a139: a healthy PowerPoint can be late once.
    [Fact]
    public void TheFirstReadWithoutAnAnswer_IsBusy_AndCommandsRun() => OnUiThread((later, _) =>
    {
        int changes = CountChanges(() =>
        {
            GivenUpRead(served: false);
            Assert.True(PowerPointGate.Busy);
            Assert.False(PowerPointGate.NotResponding);
            Assert.Null(Read(100));
            Command(taken: true);
            using (PowerPointGate heavy = Heavy()) Assert.NotNull(heavy);
            later(PowerPointGate.ReprobeIntervalMs - 1);
            Assert.Null(Read(100));
            later(1);
            using PowerPointGate next = Read(100);
            Assert.NotNull(next);
        });
        Assert.Equal(0, changes);
    });

    // A window can answer while no call is served (OnUiThread's window answers).
    [Fact]
    public void TheSecondInARow_IsNotResponding_AlsoWhenTheWindowAnswers() => OnUiThread((later, _) =>
    {
        GivenUpRead(served: false);
        later(PowerPointGate.ReprobeIntervalMs);
        Assert.Equal(1, CountChanges(() => GivenUpRead(served: false)));
        Assert.True(PowerPointGate.NotResponding);
        Assert.False(PowerPointGate.Busy);
        Command(taken: false);
    });

    [Theory]
    [InlineData("read")]
    [InlineData("slow read")]
    [InlineData("read served, then given up")]
    [InlineData("command")]
    [InlineData("heavy")]
    public void AnAnswerInBetween_StartsTheRowAgain(string answered) => OnUiThread((later, _) =>
    {
        GivenUpRead(served: false);
        later(PowerPointGate.ReprobeIntervalMs);
        switch (answered)
        {
            case "read": Read(60_000).Dispose(); break;
            case "slow read":
                using (PowerPointGate read = Read(100))
                {
                    Thread.Sleep(40);
                    Assert.False(read.Served(calls: 2, callsLeft: 9));
                }
                break;
            case "read served, then given up": GivenUpRead(served: true); break;
            case "command": Command(taken: true); break;
            case "heavy": Heavy().Dispose(); break;
        }
        later(60_000);
        GivenUpRead(served: false);
        Assert.True(PowerPointGate.Busy);
        Assert.False(PowerPointGate.NotResponding);
    });

    // Its window can answer while it serves no call: only a group that completes ends the row.
    [Theory]
    [InlineData("two reads")]
    [InlineData("a heavy group")]
    [InlineData("the show end")]
    public void WhenOnlyTheWindowAnswersAgain_TheNextReadWithoutAnAnswerIsNotRespondingAtOnce(string noticed) => OnUiThread((later, _) =>
    {
        if (noticed == "two reads") NotRespondingAfterTwoReads(later);
        else if (noticed == "a heavy group") GivenUpHeavy();
        else PowerPointGate.NoteNotResponding("test");
        Assert.True(PowerPointGate.NotResponding);
        later(PowerPointGate.ReprobeIntervalMs);
        Assert.Equal(2, CountChanges(() => GivenUpRead(served: false))); // (asked again first: "answers again", and back)
        Assert.True(PowerPointGate.NotResponding);
        Assert.False(PowerPointGate.Busy);
        later(PowerPointGate.ReprobeIntervalMs);
        Command(taken: true);
        GivenUpRead(served: false);
        Assert.True(PowerPointGate.Busy);
        Assert.False(PowerPointGate.NotResponding);
    });

    [Fact]
    public void AfterAReadWithoutAnAnswer_EachHeavyGroupAsks_UntilAGroupCompletes() => OnUiThread((_, _) =>
    {
        int asked = 0;
        PowerPointGate.Ask = _ => { asked++; return (PowerPoint.PowerPointAnswer.Answers, "test"); };
        GivenUpRead(served: false);
        GivenUpHeavy(); // (the window answered, the calls did not)
        PowerPointGate.AskAtOnce();
        using (PowerPointGate heavy = Heavy()) Assert.NotNull(heavy);
        Assert.Equal(3, asked); // (once by the first, by the second for the state and for itself)
        using (PowerPointGate heavy = Heavy()) Assert.NotNull(heavy);
        Assert.Equal(3, asked);
    });

    // Not the 30 s of a heavy group that PowerPoint answered a moment ago.
    [Fact]
    public void AfterAReadWithoutAnAnswer_AHeavyGroupAsksFirst() => OnUiThread((later, answer) =>
    {
        Command(taken: true);
        later(300);
        GivenUpRead(served: false);
        answer(PowerPoint.PowerPointAnswer.NotResponding);
        Assert.Null(Heavy());
        Assert.True(PowerPointGate.NotResponding);
    });

    [Theory]
    [InlineData(PowerPointCallWeight.Light, 0, PowerPointGate.LightStallMs, true)]
    [InlineData(PowerPointCallWeight.Light, 0, PowerPointGate.LightStallMs, false)]
    [InlineData(PowerPointCallWeight.Heavy, 50, 50, true)]
    [InlineData(PowerPointCallWeight.Heavy, 50, 50, false)]
    public void AnotherGroupGivenUp_IsNotRespondingAtOnce(PowerPointCallWeight weight, int capMs, int limitMs, bool whileBusy) => OnUiThread((later, _) =>
    {
        if (whileBusy) GivenUpRead(served: false);
        later(100);
        using (PowerPointGate group = PowerPointGate.Enter(weight, "group", capMs))
        {
            Thread.Sleep(limitMs + 30);
            Assert.True(PowerPointCallLimit.Current.Expired());
        }
        Assert.True(PowerPointGate.NotResponding);
    });

    // Also: what earlier groups left unreleased stays until PowerPoint answers.
    [Fact]
    public void WhileNotResponding_CommandsAreSkipped_AndItIsAskedAgainEachTwoSeconds() => OnUiThread((later, _) =>
    {
        var window = PowerPoint.PowerPointAnswer.NotResponding;
        var asked = new List<int>();
        PowerPointGate.Ask = timeout => { asked.Add(timeout); return (window, "test"); };
        var held = new Proxy();
        ((List<IDisposable>)typeof(PowerPoint).GetField("heldProxies", BindingFlags.Static | BindingFlags.NonPublic)!.GetValue(null)!).Add(held);
        NotRespondingAfterTwoReads(later);
        Command(taken: false);
        later(PowerPointGate.ReprobeIntervalMs - 1);
        Command(taken: false);
        Assert.Empty(asked);
        later(1);
        Command(taken: false);
        Assert.Equal([PowerPointGate.ReprobeMs], asked);
        Assert.False(held.Released);
        window = PowerPoint.PowerPointAnswer.Answers;
        later(PowerPointGate.ReprobeIntervalMs);
        Command(taken: true);
        Assert.False(PowerPointGate.NotResponding);
        Assert.True(held.Released);
    });

    // Axicultus uses the first three too.
    [Fact]
    public void TheLimits() => Assert.Equal(
        (5000, 30_000, 60_000, 30_000, 2000, 1_800_000, 300, 2000, 1000),
        (PowerPointGate.LightStallMs, PowerPointGate.HeavyStallMs, PowerPointGate.StartStallMs, PowerPointGate.LightCapMs, PowerPointGate.HeavyProbeMs,
            PowerPointGate.HeavyCapMs, PowerPointGate.ReprobeMs, PowerPointGate.ReprobeIntervalMs, PowerPointGate.RecentAnswerMs));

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

    private sealed class Proxy : IDisposable
    {
        public bool Released;
        public void Dispose() => Released = true;
    }

    private static void NotRespondingAfterTwoReads(Action<int> later)
    {
        GivenUpRead(served: false);
        later(PowerPointGate.ReprobeIntervalMs);
        GivenUpRead(served: false);
        Assert.True(PowerPointGate.NotResponding);
    }

    private static int CountChanges(Action during)
    {
        int changes = 0;
        void Count(bool notResponding, string reason) => changes++;
        PowerPointGate.StateChanged += Count;
        try { during(); }
        finally { PowerPointGate.StateChanged -= Count; }
        return changes;
    }

    private static PowerPointGate Read(int capMs) => PowerPointGate.Enter(PowerPointCallWeight.Light, "read", capMs);

    private static PowerPointGate Heavy(int capMs = 0) => PowerPointGate.Enter(PowerPointCallWeight.Heavy, "heavy", capMs);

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

    private static void GivenUpHeavy()
    {
        using PowerPointGate heavy = Heavy(capMs: 50);
        Thread.Sleep(80);
        Assert.True(PowerPointCallLimit.Current.Expired());
    }

    // The gate works on an STA thread only. Its state is static: each test starts later than the last one, and begins and ends in "answers"
    // with a completed group (other classes leave "not responding").
    private static long start = 1_000_000;

    private static void OnUiThread(Action<Action<int>, Action<PowerPoint.PowerPointAnswer>> test) => OnStaThread(() =>
    {
        long now = start += 1_000_000;
        var window = PowerPoint.PowerPointAnswer.Answers;
        PowerPointGate.Now = () => now;
        PowerPointGate.Ask = _ => (window, "test");
        void Clean()
        {
            window = PowerPoint.PowerPointAnswer.Answers;
            PowerPointGate.AskAtOnce();
            PowerPointGate.Enter(PowerPointCallWeight.Light, "clean")?.Dispose();
            now += 10 * PowerPointGate.ReprobeIntervalMs;
        }
        Clean();
        try { test(ms => now += ms, answer => window = answer); }
        finally { Clean(); }
    });

    private static void OnStaThread(Action test)
    {
        Exception failure = null;
        var thread = new Thread(() => failure = Record.Exception(test)) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(30)));
        if (failure != null) ExceptionDispatchInfo.Throw(failure);
    }
}
