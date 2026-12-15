using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using Xunit;

namespace Axicultus.Wpf.Tests.Shell;

// a089 task 2.9: the on-air mark while any audience output is on (the test run's own mark name: TestOnAirMark).
public partial class MainViewModelTests
{
    [Fact]
    public async Task OnAirMark_IsHeldWhileAnOutputIsOnAndGoesWithTheLastOneAndWithTheApp()
    {
        var sut = CreateSut(seedSampleQueue: false);
        sut.OnAirMarkHeld.Should().BeFalse("nothing is on air yet");

        sut.OpenOutputCommand.Execute(null);
        sut.OnAirMarkHeld.Should().BeTrue("the output window is open");
        Mutex.TryOpenExisting(TestOnAirMark.Name, out var seen).Should().BeTrue("the mark is a named mutex others can see");
        seen!.Dispose();

        sut.KeyScreenShown = true;
        await sut.CloseOutputCommand.ExecuteAsync(null);
        sut.OnAirMarkHeld.Should().BeTrue("the key screen is still on");
        sut.KeyScreenShown = false;
        sut.OnAirMarkHeld.Should().BeFalse("the last output went off");

        sut.KeyScreenShown = true;
        sut.OnAirMarkHeld.Should().BeTrue();
        sut.Dispose();
        sut.OnAirMarkHeld.Should().BeFalse("the app closes");
        sut.KeyScreenShown = true;
        sut.OnAirMarkHeld.Should().BeFalse("nothing takes it again after the app has closed");
    }
}
