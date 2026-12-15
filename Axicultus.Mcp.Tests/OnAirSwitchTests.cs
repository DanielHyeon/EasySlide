using Axicultus.Module;
using Xunit;

namespace Axicultus.Mcp.Tests;

// The apps' side of the on-air mark (a089 task 2.9): held while on, gone when off or disposed, a failure only reported.
public class OnAirSwitchTests
{
    private static string TestName() => $@"Local\Axicultus.ShowOnAir.Test.{Guid.NewGuid():N}";

    [Fact]
    public void TheMarkIsThereWhileOnAndGoneWhenOffOrDisposed()
    {
        string name = TestName();
        var onAir = new OnAirSwitch(name);
        Assert.False(OnAirMark.Exists(name));
        onAir.Set(true);
        onAir.Set(true); // (a second "on" takes nothing more)
        Assert.True(onAir.Held);
        Assert.True(OnAirMark.Exists(name));
        onAir.Set(false);
        Assert.False(onAir.Held);
        Assert.False(OnAirMark.Exists(name));
        onAir.Set(true);
        onAir.Dispose();
        Assert.False(OnAirMark.Exists(name));
        Assert.False(OnAirMark.Exists()); // the real mark is never taken by a test
    }

    [Fact]
    public void AMarkThatCannotBeTakenIsReportedAndNothingThrows()
    {
        var failures = new List<Exception>();
        var onAir = new OnAirSwitch(@"Local\a\b", failures.Add); // (a backslash after the namespace: not a valid name)
        onAir.Set(true);
        Assert.False(onAir.Held);
        Assert.Single(failures);
        var silent = new OnAirSwitch(@"Local\a\b", _ => throw new InvalidOperationException("the log fails too"));
        silent.Set(true);
        Assert.False(silent.Held);
    }
}
