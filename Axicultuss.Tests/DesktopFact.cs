using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Xunit;
using Xunit.Abstractions;
using Xunit.Sdk;

namespace Axicultus.Tests;

/// <summary>The desktop is not wide enough for the window a test needs. In a [DesktopFact] or [DesktopTheory] the test is then
/// skipped, with this message as the reason: it says nothing about the program.</summary>
public sealed class DesktopTooSmallException(int needed)
    : Exception($"the desktop is {SystemInformation.MaxWindowTrackSize.Width} wide; the test needs {needed}");

/// <summary>The desktop does not let the test do what it checks (another program's drag runs, or its window lies over the test's).
/// Skipped in the same way, with the reason given.</summary>
public sealed class DesktopRefusesException(string reason) : Exception(reason);

[XunitTestCaseDiscoverer("Axicultus.Tests.DesktopFactDiscoverer", "Axicultuss.Tests")]
public sealed class DesktopFactAttribute : FactAttribute;

[XunitTestCaseDiscoverer("Axicultus.Tests.DesktopTheoryDiscoverer", "Axicultuss.Tests")]
public sealed class DesktopTheoryAttribute : TheoryAttribute;

public sealed class DesktopFactDiscoverer(IMessageSink sink) : FactDiscoverer(sink)
{
    protected override IXunitTestCase CreateTestCase(ITestFrameworkDiscoveryOptions options, ITestMethod method, IAttributeInfo fact) =>
        new DesktopTestCase(DiagnosticMessageSink, options.MethodDisplayOrDefault(), options.MethodDisplayOptionsOrDefault(), method);
}

public sealed class DesktopTheoryDiscoverer(IMessageSink sink) : TheoryDiscoverer(sink)
{
    protected override IEnumerable<IXunitTestCase> CreateTestCasesForDataRow(ITestFrameworkDiscoveryOptions options, ITestMethod method, IAttributeInfo theory, object[] row) =>
        [new DesktopTestCase(DiagnosticMessageSink, options.MethodDisplayOrDefault(), options.MethodDisplayOptionsOrDefault(), method, row)];
}

/// <summary>xunit 2 decides on a skip before the run only; this one turns the failure into a skip.</summary>
public sealed class DesktopTestCase : XunitTestCase
{
    [EditorBrowsable(EditorBrowsableState.Never), Obsolete("Called by the de-serializer")]
    public DesktopTestCase() { }

    public DesktopTestCase(IMessageSink sink, TestMethodDisplay display, TestMethodDisplayOptions options, ITestMethod method, object[]? arguments = null)
        : base(sink, display, options, method, arguments) { }

    public override async Task<RunSummary> RunAsync(IMessageSink sink, IMessageBus bus, object[] arguments, ExceptionAggregator aggregator, CancellationTokenSource stop)
    {
        var skips = new SkipBus(bus);
        var summary = await base.RunAsync(sink, skips, arguments, aggregator, stop);
        summary.Failed -= skips.Skipped;
        summary.Skipped += skips.Skipped;
        return summary;
    }

    internal sealed class SkipBus(IMessageBus bus) : IMessageBus
    {
        internal int Skipped;
        private static readonly string?[] Reasons = [typeof(DesktopTooSmallException).FullName, typeof(DesktopRefusesException).FullName];
        private static readonly string?[] Wrappers = [typeof(TargetInvocationException).FullName, typeof(AggregateException).FullName];

        // The failure itself is the desktop's refusal, or a wrapper around that one exception. A refusal beside another failure, or
        // as the cause of one, stays a failure.
        private static int Refusal(IFailureInformation failed)
        {
            int at = 0;
            while (Array.IndexOf(Wrappers, failed.ExceptionTypes[at]) >= 0)
            {
                int[] inner = [.. Enumerable.Range(0, failed.ExceptionTypes.Length).Where(i => i != at && failed.ExceptionParentIndices[i] == at)];
                if (inner.Length != 1) return -1;
                at = inner[0];
            }
            return Array.IndexOf(Reasons, failed.ExceptionTypes[at]) >= 0 ? at : -1;
        }

        public bool QueueMessage(IMessageSinkMessage message)
        {
            if (message is ITestFailed failed && Refusal(failed) is >= 0 and var at)
            {
                Skipped++;
                message = new TestSkipped(failed.Test, failed.Messages[at]);
            }
            return bus.QueueMessage(message);
        }

        public void Dispose() { } // (the runner's)
    }
}
