using System.Linq;
using Axicultus.Wpf.Shell;
using FluentAssertions;
using Xunit;

namespace Axicultus.Wpf.Tests.Shell;

public sealed class CommandTelemetryTests
{
    [Fact]
    public void KeepsOnlyTheLatestEntries()
    {
        var telemetry = new InMemoryCommandTelemetry();

        for (int i = 0; i <= InMemoryCommandTelemetry.Capacity; i++)
        {
            telemetry.Record("live.next", succeeded: true, i.ToString());
        }

        telemetry.Entries.Should().HaveCount(InMemoryCommandTelemetry.Capacity);
        telemetry.Entries.First().Detail.Should().Be("1");
        telemetry.Entries.Last().Detail.Should().Be(InMemoryCommandTelemetry.Capacity.ToString());
    }
}
