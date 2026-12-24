using Axicultus.Licensing;
using FluentAssertions;
using Xunit;

namespace Axicultus.Wpf.Tests.Licensing;

/// <summary>The cases of the server's own tests (crates/licence/src/lib.rs), so both sides call the same PCs one PC.</summary>
public class SameMachineTests
{
    private static readonly string[] Registered = ["board", "cpu", "disk"];

    [Fact]
    public void MostHashesTheSameIsOnePc()
    {
        SameMachine.Check(Registered, ["board", "cpu", "disk"]).Should().BeTrue();
        SameMachine.Check(Registered, ["board", "cpu", "new disk"]).Should().BeTrue();
        SameMachine.Check(Registered, ["cpu", "disk"]).Should().BeTrue("a value that can no longer be read");
        SameMachine.Check(Registered, ["board", "other cpu", "other disk"]).Should().BeFalse("one shared value");
        SameMachine.Check(Registered, ["board"]).Should().BeFalse();
        SameMachine.Check(["board"], Registered).Should().BeFalse("the larger of the two sets counts, on either side");
        SameMachine.Check(Registered, []).Should().BeFalse();
        SameMachine.Check([], []).Should().BeFalse();
    }

    [Fact]
    public void EmptyAndRepeatedHashesDoNotCount()
    {
        SameMachine.Check(Registered, ["board", "board", "board"]).Should().BeFalse();
        SameMachine.Check(["", "", "cpu"], ["", "", "other"]).Should().BeFalse();
        SameMachine.Usable([" board ", "", "board", "cpu"]).Should().Equal("board", "cpu");
    }

    [Fact]
    public void ThePlaceOfAHashDoesNotCountButItsCaseDoes()
    {
        SameMachine.Check(Registered, ["disk", "board", "cpu"]).Should().BeTrue();
        SameMachine.Check(Registered, ["BOARD", "CPU", "disk"]).Should().BeFalse();
    }

    [Fact]
    public void WhiteSpaceIsTrimmedAsTheServerTrimsIt()
    {
        SameMachine.Usable(["\t board\r\n", "\u00A0cpu\u3000", " \t "]).Should().Equal("board", "cpu");
        // U+001F is white space neither for .NET nor for the server: both keep it as part of the value.
        SameMachine.Usable(["\u001Fboard\u001F"]).Should().Equal("\u001Fboard\u001F");
        SameMachine.Usable(["bo ard"]).Should().Equal("bo ard");
    }

    [Fact]
    public void NothingGivenIsNoPc()
    {
        SameMachine.Check(null, null).Should().BeFalse();
        SameMachine.Check(Registered, null).Should().BeFalse();
        SameMachine.Check(Registered, [null, null, "board"]).Should().BeFalse();
        SameMachine.Usable(null).Should().BeEmpty();
    }
}
