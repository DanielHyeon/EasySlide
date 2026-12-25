using System;
using System.Collections.Generic;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using Xunit;
using Xunit.Abstractions;
using Xunit.Sdk;

namespace Axicultus.Tests;

// The skip of a [DesktopFact]: only when the failure is the desktop's refusal and nothing else. Each probe is run as xunit runs a test.
public class DesktopFactTests
{
#pragma warning disable xUnit1000 // (not public: xunit must not find the probes themselves)
    private sealed class Probes : IDisposable
    {
        private bool _failsAfter;

        [DesktopFact] public void Passes() { }
        [DesktopFact] public void Refused() => throw new DesktopRefusesException("why");
        [DesktopFact] public void TooSmall() => throw new DesktopTooSmallException(9000);
        [DesktopFact] public void RefusedInACall() => throw new TargetInvocationException(new TargetInvocationException(new DesktopRefusesException("why")));
        [DesktopFact] public void RefusedAlone() => throw new AggregateException(new DesktopRefusesException("why"));
        [DesktopFact] public void Fails() => Assert.Fail("real");
        [DesktopFact] public void FailsBesideARefusal() => throw new AggregateException(new DesktopRefusesException("why"), FailException.ForFailure("real"));
        [DesktopFact] public void RefusedBesideAFailure() => throw new AggregateException(FailException.ForFailure("real"), new DesktopRefusesException("why"));
        [DesktopFact] public void FailsBecauseOfARefusal() => throw new InvalidOperationException("real", new DesktopRefusesException("why"));
        [DesktopFact] public void RefusedAndFailsAfter()
        {
            _failsAfter = true;
            throw new DesktopRefusesException("why");
        }

        public void Dispose()
        {
            if (_failsAfter) Assert.Fail("real");
        }
    }
#pragma warning restore xUnit1000

    private sealed class Bus : IMessageBus
    {
        internal readonly List<string> Results = [];

        public bool QueueMessage(IMessageSinkMessage message)
        {
            if (message is ITestResultMessage) Results.Add(message is ITestSkipped skipped ? "skipped: " + skipped.Reason : message is ITestFailed ? "failed" : "passed");
            return true;
        }

        public void Dispose() { }
    }

    [Theory]
    [InlineData(nameof(Probes.Passes), "passed")]
    [InlineData(nameof(Probes.Refused), "skipped: why")]
    [InlineData(nameof(Probes.TooSmall), "skipped: the desktop is ")]
    [InlineData(nameof(Probes.RefusedInACall), "skipped: why")]
    [InlineData(nameof(Probes.RefusedAlone), "skipped: why")]
    [InlineData(nameof(Probes.Fails), "failed")]
    [InlineData(nameof(Probes.FailsBesideARefusal), "failed")]
    [InlineData(nameof(Probes.RefusedBesideAFailure), "failed")]
    [InlineData(nameof(Probes.FailsBecauseOfARefusal), "failed")]
    [InlineData(nameof(Probes.RefusedAndFailsAfter), "failed")]
    public async Task OnlyADesktopThatRefusesIsASkip(string probe, string expected)
    {
        var type = typeof(Probes);
        var assembly = new TestAssembly(Reflector.Wrap(type.Assembly));
        var method = new TestMethod(new TestClass(new TestCollection(assembly, null, "probes"), Reflector.Wrap(type)), Reflector.Wrap(type.GetMethod(probe)!));
        using var bus = new Bus();
        using var stop = new CancellationTokenSource();
        var sum = await new DesktopTestCase(new NullMessageSink(), TestMethodDisplay.Method, TestMethodDisplayOptions.None, method).RunAsync(new NullMessageSink(), bus, [], new ExceptionAggregator(), stop);
        Assert.StartsWith(expected, Assert.Single(bus.Results));
        Assert.Equal((1, expected == "failed" ? 1 : 0, expected.StartsWith("skipped") ? 1 : 0), (sum.Total, sum.Failed, sum.Skipped));
    }
}
