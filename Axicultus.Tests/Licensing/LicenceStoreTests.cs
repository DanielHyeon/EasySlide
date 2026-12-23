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

    private static DateTimeOffset Clock(long seconds) => DateTimeOffset.FromUnixTimeSeconds(seconds);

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
        _store.MoveLatestTimeForward(Clock(1_900_000_000), 60).Should().BeNull();
        File.Exists(FilePath).Should().BeFalse();
    }

    [Fact]
    public void APcClockAheadMovesTheLatestTimeToIt()
    {
        _store.Write(State);

        var moved = _store.MoveLatestTimeForward(Clock(1_800_100_000), 60);

        moved.Should().Be(State with { LatestTime = 1_800_100_000 });
        new LicenceStore(_folder.Path).Read().Should().Be(moved);
    }

    [Fact]
    public void WithAPcClockBehindTheOpenTimeIsAdded()
    {
        _store.Write(State);

        // The clock was set back a year; the program was open for 60 and then 90 seconds.
        _store.MoveLatestTimeForward(Clock(1_768_000_000), 60)!.LatestTime.Should().Be(1_800_000_560);
        _store.MoveLatestTimeForward(Clock(1_768_000_090), 90)!.LatestTime.Should().Be(1_800_000_650);
        _store.Read()!.LatestTime.Should().Be(1_800_000_650);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(-1_000_000)]
    [InlineData(long.MinValue)]
    public void TheLatestTimeNeverGoesBack(long secondsOpen)
    {
        _store.Write(State);

        _store.MoveLatestTimeForward(Clock(1_000), secondsOpen).Should().Be(State);
        _store.Read().Should().Be(State);
    }

    [Fact]
    public void OnlyTheLatestTimeIsChanged()
    {
        _store.Write(State);

        var moved = _store.MoveLatestTimeForward(Clock(1_800_000_000), 3600)!;

        moved.Should().Be(State with { LatestTime = State.LatestTime + 3600 });
    }

    [Theory]
    [InlineData(100, 50, 10, 110)] // clock behind: the open time counts
    [InlineData(100, 200, 10, 200)] // clock ahead
    [InlineData(100, 110, 10, 110)]
    [InlineData(100, 50, 0, 100)]
    [InlineData(100, 50, -5, 100)]
    [InlineData(long.MaxValue - 1, 0, 10, long.MaxValue)] // no wrap to a time long ago
    public void TheLatestTimeIsTheLaterOfTheClockAndTheOpenTime(long latest, long clock, long open, long expected) =>
        LicenceStore.LatestTime(latest, clock, open).Should().Be(expected);

    [Fact]
    public void ThePrintedStateHoldsNoTokenAndNoSalt()
    {
        State.ToString().Should().NotContain(State.DeviceToken).And.NotContain(State.HardwareSalt)
            .And.NotContain(State.Licence);
    }
}
