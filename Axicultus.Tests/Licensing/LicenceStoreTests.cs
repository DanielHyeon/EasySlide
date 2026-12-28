using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json.Nodes;
using Axicultus.Licensing;
using FluentAssertions;
using Xunit;

namespace Axicultus.Wpf.Tests.Licensing;

public sealed class LicenceStoreTests : IDisposable
{
    private readonly TempFolder _folder = new();
    private readonly LicenceStore _store;

    private static readonly LicenceStoreState State =
        new("0196f1c8-0000-7000-8000-000000000002", "device-token-for-tests", "payload.signature", "salt-for-tests",
            LastServerTime: 1_800_000_000, LatestTime: 1_800_000_500);

    public LicenceStoreTests() => _store = new LicenceStore(_folder.Path);

    public void Dispose() => _folder.Dispose();

    private string FilePath => Path.Combine(_folder.Path, LicenceStore.FileName);

    [Fact]
    public void WithoutAFileThereIsNoState()
    {
        _store.Read().Should().BeNull();
        new LicenceStore(Path.Combine(_folder.Path, "no", "such", "folder")).Read().Should().BeNull();
    }

    [Fact]
    public void WhatWasWrittenIsReadBack()
    {
        _store.Write(State).Should().BeTrue();

        _store.Read().Should().Be(State);
        new LicenceStore(_folder.Path).Read().Should().Be(State, "another program start reads the same file");
    }

    [Fact]
    public void TheStateIsOneFileAndNoTempFileIsLeft()
    {
        _store.Write(State).Should().BeTrue();
        _store.Write(State with { LatestTime = 1_800_000_900 }).Should().BeTrue();

        Directory.GetFileSystemEntries(_folder.Path).Should().Equal(FilePath);
        _store.Read()!.LatestTime.Should().Be(1_800_000_900);
    }

    [Fact]
    public void TheFileHasTheFormatVersionAndTheNamesOfTheFields()
    {
        _store.Write(State);

        var file = JsonNode.Parse(File.ReadAllText(FilePath))!.AsObject();
        file.Should().HaveCount(7);
        ((int)file["version"]!).Should().Be(1);
        ((string)file["device_id"]!).Should().Be(State.DeviceId);
        ((string)file["device_token"]!).Should().Be(State.DeviceToken);
        ((string)file["licence"]!).Should().Be(State.Licence);
        ((string)file["hardware_salt"]!).Should().Be(State.HardwareSalt);
        ((long)file["last_server_time"]!).Should().Be(State.LastServerTime);
        ((long)file["latest_time"]!).Should().Be(State.LatestTime);
    }

    [Fact]
    public void AFileWrittenByHandInThisFormatIsRead()
    {
        File.WriteAllText(FilePath,
            """{"version":1,"device_id":"d","device_token":"t","licence":"l","hardware_salt":"s","last_server_time":5,"latest_time":9,"later_field":true}""");

        _store.Read().Should().Be(new LicenceStoreState("d", "t", "l", "s", 5, 9));
    }

    [Theory]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("{}")]
    // another format version
    [InlineData("""{"version":2,"device_id":"d","device_token":"t","licence":"l","hardware_salt":"s","last_server_time":5,"latest_time":9}""")]
    [InlineData("""{"device_id":"d","device_token":"t","licence":"l","hardware_salt":"s","last_server_time":5,"latest_time":9}""")]
    // a field is missing or empty
    [InlineData("""{"version":1,"device_token":"t","licence":"l","hardware_salt":"s","last_server_time":5,"latest_time":9}""")]
    [InlineData("""{"version":1,"device_id":"d","device_token":"","licence":"l","hardware_salt":"s","last_server_time":5,"latest_time":9}""")]
    [InlineData("""{"version":1,"device_id":"d","device_token":"t","licence":null,"hardware_salt":"s","last_server_time":5,"latest_time":9}""")]
    [InlineData("""{"version":1,"device_id":"d","device_token":"t","licence":"l","last_server_time":5,"latest_time":9}""")]
    // a time that is no number
    [InlineData("""{"version":1,"device_id":"d","device_token":"t","licence":"l","hardware_salt":"s","last_server_time":"5","latest_time":9}""")]
    // cut in the middle of a write
    [InlineData("""{"version":1,"device_id":"d","device_token":"t","lic""")]
    public void AFileInAnotherFormIsNoState(string content)
    {
        File.WriteAllText(FilePath, content);

        _store.Read().Should().BeNull();
    }

    [Fact]
    public void AFileThatCannotBeOpenedIsNoState()
    {
        _store.Write(State);
        using (new FileStream(FilePath, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            _store.Read().Should().BeNull();

        _store.Read().Should().Be(State);
    }

    [Fact]
    public void AFileThatIsHeldForAMomentIsReadAtTheNextTry()
    {
        _store.Write(State);
        using var held = new FileStream(FilePath, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        var waits = new List<TimeSpan>();
        // The other program lets go of the file while this one waits after its first try.
        var store = new LicenceStore(_folder.Path, wait =>
        {
            waits.Add(wait);
            held.Dispose();
        });

        store.Read().Should().Be(State, "a start at that moment must not find \"no state\"");
        waits.Should().Equal(TimeSpan.FromMilliseconds(20));
    }

    [Fact]
    public void AFileThatStaysHeldIsNoStateAfterFiveTries()
    {
        _store.Write(State);
        var waits = new List<TimeSpan>();
        var store = new LicenceStore(_folder.Path, waits.Add);

        using (new FileStream(FilePath, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            store.Read().Should().BeNull();

        waits.Should().HaveCount(4, "five tries, 20 ms apart").And.OnlyContain(wait => wait == TimeSpan.FromMilliseconds(20));
    }

    [Fact]
    public void TheStoreOfTheProgramsReallyWaitsBetweenItsTries()
    {
        _store.Write(State).Should().BeTrue();
        using var held = new FileStream(FilePath, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        var watch = System.Diagnostics.Stopwatch.StartNew();

        _store.Read().Should().BeNull();

        // Four waits of 20 ms. Only the lower side is asked, so a busy PC cannot fail it; a sleep may end a little early.
        watch.ElapsedMilliseconds.Should().BeGreaterThan(50);
    }

    [Fact]
    public void AMissingFileOrBadContentIsNoStateAtOnce()
    {
        var waits = new List<TimeSpan>();
        var store = new LicenceStore(_folder.Path, waits.Add);

        store.Read().Should().BeNull();
        new LicenceStore(Path.Combine(_folder.Path, "no", "such", "folder"), waits.Add).Read().Should().BeNull();
        File.WriteAllText(FilePath, "not json");
        store.Read().Should().BeNull();

        waits.Should().BeEmpty("waiting does not bring a file or mend its content");
    }

    [Fact]
    public void AReadDoesNotStandInTheWayOfAnotherProgram()
    {
        _store.Write(State);

        // What Read asks for must go together with every way another program has the file open.
        foreach (var access in new[] { FileAccess.Read, FileAccess.ReadWrite })
            foreach (var share in new[] { FileShare.ReadWrite | FileShare.Delete, FileShare.Read | FileShare.Delete, FileShare.Read })
            {
                if (access == FileAccess.ReadWrite && share == FileShare.Read) continue; // refuses every reader's sharing but its own
                using var other = new FileStream(FilePath, FileMode.Open, access, share);
                new LicenceStore(_folder.Path, _ => { }).Read().Should().Be(State, "{0} with {1}", access, share);
            }
    }

    [Fact]
    public void AWriteWhileTheOldFileIsHeldForAMomentIsDoneAtTheNextTry()
    {
        _store.Write(State);
        // Windows refuses to replace a file that is open, whatever sharing its holder asked for.
        using var held = new FileStream(FilePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        var waits = new List<TimeSpan>();
        var store = new LicenceStore(_folder.Path, wait =>
        {
            waits.Add(wait);
            held.Dispose();
        });
        var later = State with { LatestTime = 1_800_000_900 };

        store.Write(later).Should().BeTrue();

        waits.Should().Equal(TimeSpan.FromMilliseconds(20));
        _store.Read().Should().Be(later);
        Directory.GetFileSystemEntries(_folder.Path).Should().Equal(FilePath);
    }

    [Fact]
    public void AWriteWhileTheOldFileStaysHeldFailsAfterFiveTriesAndLeavesNoTempFile()
    {
        _store.Write(State);
        var waits = new List<TimeSpan>();
        var store = new LicenceStore(_folder.Path, waits.Add);

        using (new FileStream(FilePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            store.Write(State with { LatestTime = 1 }).Should().BeFalse();

        waits.Should().HaveCount(4);
        _store.Read().Should().Be(State);
        Directory.GetFileSystemEntries(_folder.Path).Should().Equal(FilePath);
    }

    [Fact]
    public void WritingMakesTheFolder()
    {
        string folder = Path.Combine(_folder.Path, "licence", "state");
        var store = new LicenceStore(folder);

        store.Write(State).Should().BeTrue();

        store.Read().Should().Be(State);
    }

    [Fact]
    public void AWriteThatFailsSaysSoAndKeepsTheOldFile()
    {
        // A file stands where the folder should be.
        string notAFolder = Path.Combine(_folder.Path, "taken");
        File.WriteAllText(notAFolder, "x");
        new LicenceStore(notAFolder).Write(State).Should().BeFalse();
        new LicenceStore(notAFolder).Read().Should().BeNull();

        // The file is held by another program.
        _store.Write(State).Should().BeTrue();
        using (new FileStream(FilePath, FileMode.Open, FileAccess.Read, FileShare.Read))
            _store.Write(State with { LatestTime = 1 }).Should().BeFalse();
        _store.Read().Should().Be(State);
    }

    [Fact]
    public void WithoutAFolderThereIsNoStore()
    {
        var none = () => new LicenceStore(null!);
        var empty = () => new LicenceStore(" ");

        none.Should().Throw<ArgumentException>();
        empty.Should().Throw<ArgumentException>();
    }

    // ---- the latest time ----

    [Fact]
    public void WithoutAStateNoLatestTimeIsKept()
    {
        _store.MoveLatestTimeForward(State, 60).Should().BeNull();
        File.Exists(FilePath).Should().BeFalse();
    }

    [Fact]
    public void TheOpenTimeCountsFromTheStart()
    {
        _store.Write(State);

        // All seconds since the start each time, not those since the last call.
        _store.MoveLatestTimeForward(State, 60)!.LatestTime.Should().Be(1_800_000_560);
        _store.MoveLatestTimeForward(State, 150)!.LatestTime.Should().Be(1_800_000_650);
        _store.Read()!.LatestTime.Should().Be(1_800_000_650);
    }

    [Fact]
    public void TwoProgramsThatAreOpenTogetherCountTheTimeOnce()
    {
        _store.Write(State);
        var other = new LicenceStore(_folder.Path);

        _store.MoveLatestTimeForward(State, 300);
        other.MoveLatestTimeForward(State, 300)!.LatestTime.Should().Be(State.LatestTime + 300);
        other.MoveLatestTimeForward(State, 600);
        _store.MoveLatestTimeForward(State, 590)!.LatestTime.Should().Be(State.LatestTime + 600, "the kept time never goes back");
        _store.Read()!.LatestTime.Should().Be(State.LatestTime + 600);
    }

    [Fact]
    public void AProgramThatStartedLaterCountsFromWhatItFound()
    {
        _store.Write(State);
        var found = _store.MoveLatestTimeForward(State, 300)!;

        // The second program started at 300 s and has been open for 300 s; the first one for 600 s.
        _store.MoveLatestTimeForward(found, 300)!.LatestTime.Should().Be(State.LatestTime + 600);
        _store.MoveLatestTimeForward(State, 600)!.LatestTime.Should().Be(State.LatestTime + 600);
    }

    [Fact]
    public void OpenTimeFromBeforeAnAnswerOfTheServerIsNotAdded()
    {
        // A wrong clock once left a time far ahead; the other program's answer has put it right.
        var farAhead = State with { LatestTime = State.LatestTime + 1_000_000 };
        var healed = State with { LastServerTime = State.LastServerTime + 900, LatestTime = State.LastServerTime + 900 };
        _store.Write(healed);

        _store.MoveLatestTimeForward(farAhead, 3600).Should().Be(healed);
        _store.Read().Should().Be(healed);
        // From the state that came back it goes on.
        _store.MoveLatestTimeForward(healed, 60)!.LatestTime.Should().Be(healed.LatestTime + 60);
    }

    [Fact]
    public void OpenTimeFromTheStateOfAnotherDeviceIsNotAdded()
    {
        _store.Write(State);

        _store.MoveLatestTimeForward(State with { DeviceId = "0196f1c8-0000-7000-8000-00000000ffff" }, 3600).Should().Be(State);
    }

    [Fact]
    public void WithoutAStateToCountFromNothingIsMoved()
    {
        _store.Write(State);

        _store.MoveLatestTimeForward(null, 3600).Should().Be(State);
        _store.Read().Should().Be(State);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(-1_000_000)]
    [InlineData(long.MinValue)]
    public void TheLatestTimeNeverGoesBack(long secondsOpen)
    {
        _store.Write(State);

        _store.MoveLatestTimeForward(State, secondsOpen).Should().Be(State);
        _store.Read().Should().Be(State);
    }

    [Fact]
    public void OnlyTheLatestTimeIsChanged()
    {
        _store.Write(State);

        var moved = _store.MoveLatestTimeForward(State, 3600)!;

        moved.Should().Be(State with { LatestTime = State.LatestTime + 3600 });
        _store.Read().Should().Be(moved);
    }

    [Theory]
    [InlineData(100, 100, 10, 110)]
    [InlineData(120, 100, 10, 120)] // another program is further
    [InlineData(100, 100, 0, 100)]
    [InlineData(100, 100, -5, 100)]
    [InlineData(0, long.MaxValue - 1, 10, long.MaxValue)] // no wrap to a time long ago
    [InlineData(long.MaxValue, 100, 10, long.MaxValue)]
    public void TheLatestTimeIsTheLaterOfTheKeptTimeAndTheCount(long kept, long from, long open, long expected) =>
        LicenceStore.LatestTime(kept, from, open).Should().Be(expected);

    // ---- the lock between two programs ----

    [Fact]
    public void WhileAnotherProgramIsInsideNoOpenTimeIsWritten()
    {
        _store.Write(State);
        using (new LockHolder(_folder.Path))
            _store.MoveLatestTimeForward(State, 60).Should().Be(State, "this call's copy of the file could be the older one");

        _store.Read().Should().Be(State);
        _store.MoveLatestTimeForward(State, 120)!.LatestTime.Should().Be(State.LatestTime + 120, "the next call makes up for it");
    }

    [Fact]
    public void AWriteWaitsForAnotherProgramAndIsDoneAfterIt()
    {
        var order = new List<string>();
        using var other = new LockHolder(_folder.Path, beforeLeaving: () => order.Add("the other program: " + File.Exists(FilePath)));
        using var later = new System.Threading.Timer(_ => other.Leave(), null, 200, System.Threading.Timeout.Infinite);

        _store.Write(State).Should().BeTrue();

        order.Should().Equal("the other program: False");
        _store.Read().Should().Be(State);
    }

    [Fact]
    public void AStartThatWaitedForTheLockSeesTheRegistrationThatWasWrittenMeanwhile()
    {
        _store.Write(State);
        var registered = State with { DeviceToken = "device-token-of-the-other-program" };
        bool left = false;
        using var other = new LockHolder(_folder.Path, beforeLeaving: () => left = _store.Write(registered));
        using var later = new System.Threading.Timer(_ => other.Leave(), null, 200, System.Threading.Timeout.Infinite);

        new LicenceStore(_folder.Path) { LockWait = TimeSpan.FromMinutes(1) }
            .WriteUnlessReplaced(State, State with { LatestTime = State.LatestTime + 1 }).Should().BeTrue();

        left.Should().BeTrue("it waits for the other program");
        _store.Read().Should().Be(registered);
    }

    [Fact]
    public void AWriteIsAlsoDoneWhenAnotherProgramStaysInside()
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        using (new LockHolder(_folder.Path))
        {
            _store.Write(State).Should().BeTrue("a registration is never dropped for the lock");
            _store.WriteUnlessReplaced(State, State with { LatestTime = State.LatestTime + 1 }).Should().BeTrue();
            _store.Update(kept => kept! with { DeviceToken = "new" }).Should().BeTrue();
        }

        _store.Read().Should().Be(State with { DeviceToken = "new", LatestTime = State.LatestTime + 1 });
        watch.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(30), "a start does not wait long for it");
    }

    [Fact]
    public void AProgramThatEndedInsideDoesNotStopTheNextOne()
    {
        _store.Write(State);
        using var first = new System.Threading.Mutex(false, LicenceStore.LockName(_folder.Path)); // the lock outlives the thread
        using (new LockHolder(_folder.Path, abandon: true)) { }

        _store.MoveLatestTimeForward(State, 60)!.LatestTime.Should().Be(State.LatestTime + 60);
    }

    [Fact]
    public void TheLockIsOneForAFolderHoweverItIsWritten()
    {
        string name = LicenceStore.LockName(_folder.Path);

        LicenceStore.LockName(_folder.Path.ToUpperInvariant()).Should().Be(name);
        LicenceStore.LockName(_folder.Path + "\\").Should().Be(name);
        LicenceStore.LockName(Path.Combine(_folder.Path, "x", "..")).Should().Be(name);
        LicenceStore.LockName(Path.Combine(_folder.Path, "x")).Should().NotBe(name);
        name.Should().StartWith(@"Local\Axicultus.Licence.");
    }

    [Fact]
    public void ThePrintedStateHoldsNoTokenAndNoSalt()
    {
        State.ToString().Should().NotContain(State.DeviceToken).And.NotContain(State.HardwareSalt)
            .And.NotContain(State.Licence);
    }
}
