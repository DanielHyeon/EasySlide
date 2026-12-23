using System;
using Axicultus.Licensing;
using FluentAssertions;
using Xunit;

namespace Axicultus.Wpf.Tests.Licensing;

public class LicenceStateTests
{
    private const long Day = 86_400;
    private const long Issued = 1_800_000_000;
    private const long Expires = Issued + 21 * Day;

    /// <summary>A PC that is online at every start: both kept times are the licence's issued_at.</summary>
    private static LicenceStateResult At(long pcClock, long expires = Expires, long lastServerTime = Issued,
        long latestTime = Issued) =>
        LicenceState.At(expires, Issued, lastServerTime, latestTime, pcClock);

    [Fact]
    public void TheWarningAndTheGraceAreSevenDaysAsTheServerCountsThem()
    {
        LicenceState.WarningDays.Should().Be(7);
        LicenceState.GraceDays.Should().Be(7, "GRACE_DAYS of the accounts service");
    }

    [Theory]
    [InlineData(0, LicenceStateKind.Valid, 21)] // the moment it was issued
    [InlineData(1, LicenceStateKind.Valid, 21)]
    [InlineData(14 * Day - 1, LicenceStateKind.Valid, 8)] // the last second before the warning
    [InlineData(14 * Day, LicenceStateKind.Warning, 7)] // exactly 7 days before the expiry
    [InlineData(14 * Day + 1, LicenceStateKind.Warning, 7)]
    [InlineData(15 * Day, LicenceStateKind.Warning, 6)]
    [InlineData(20 * Day - 1, LicenceStateKind.Warning, 2)]
    [InlineData(20 * Day, LicenceStateKind.Warning, 1)]
    [InlineData(21 * Day - 1, LicenceStateKind.Warning, 1)] // the last second of the licence
    [InlineData(21 * Day, LicenceStateKind.Grace, 7)] // the second of the expiry
    [InlineData(21 * Day + 1, LicenceStateKind.Grace, 7)]
    [InlineData(22 * Day, LicenceStateKind.Grace, 6)]
    [InlineData(27 * Day, LicenceStateKind.Grace, 1)]
    [InlineData(28 * Day - 1, LicenceStateKind.Grace, 1)] // the last second of the grace
    [InlineData(28 * Day, LicenceStateKind.Locked, 0)]
    [InlineData(28 * Day + 1, LicenceStateKind.Locked, 0)]
    [InlineData(400 * Day, LicenceStateKind.Locked, 0)]
    public void TheStateAtEachEdgeToTheSecond(long secondsAfterIssue, LicenceStateKind state, int daysLeft) =>
        At(Issued + secondsAfterIssue).Should().Be(new LicenceStateResult(state, daysLeft, ClockSetBack: false));

    [Fact]
    public void TheClockAsADateGivesTheSameState()
    {
        var clock = DateTimeOffset.FromUnixTimeSeconds(Expires).AddMilliseconds(-1);
        LicenceState.At(Expires, Issued, Issued, Issued, clock)
            .Should().Be(new LicenceStateResult(LicenceStateKind.Warning, 1, false));
        LicenceState.At(Expires, Issued, Issued, Issued, DateTimeOffset.FromUnixTimeSeconds(Expires))
            .Should().Be(new LicenceStateResult(LicenceStateKind.Grace, 7, false));
    }

    [Theory]
    [InlineData(-Day - 1)] // the first second past the margin
    [InlineData(-10 * Day)]
    [InlineData(-10_000 * Day)]
    public void AClockMoreThanADayBeforeTheLastServerTimeIsExpiredAtOnce(long secondsBeforeIssue) =>
        At(Issued + secondsBeforeIssue).Should().Be(new LicenceStateResult(LicenceStateKind.Grace, 7, ClockSetBack: true));

    [Theory]
    [InlineData(-1)] // a clock a second slow, started again right after a renewal
    [InlineData(-120)]
    [InlineData(-9 * 3600)] // a wrong time zone
    [InlineData(-Day)] // the last second inside the margin
    public void AClockUpToADayBeforeTheLastServerTimeIsNotSetBackAndGainsNoTime(long secondsBeforeIssue)
    {
        LicenceState.ClockSetBackMargin.Should().Be(Day);

        // The time used is the last server time, as for a clock that is right at that second.
        At(Issued + secondsBeforeIssue).Should().Be(At(Issued))
            .And.Be(new LicenceStateResult(LicenceStateKind.Valid, 21, ClockSetBack: false));
        // Near the end the margin gives nothing either: the licence expired by the server's time.
        At(Expires + secondsBeforeIssue, lastServerTime: Expires, latestTime: Expires)
            .Should().Be(new LicenceStateResult(LicenceStateKind.Grace, 7, ClockSetBack: false));
    }

    [Fact]
    public void AClockSetBackIsMeasuredAgainstTheNewestServerTime()
    {
        // The PC renewed on day 10 and its clock now says day 5: inside the licence, but before a time the server gave.
        At(Issued + 5 * Day, lastServerTime: Issued + 10 * Day, latestTime: Issued + 10 * Day)
            .Should().Be(new LicenceStateResult(LicenceStateKind.Grace, 7, true));
        At(Issued + 10 * Day, lastServerTime: Issued + 10 * Day, latestTime: Issued + 10 * Day)
            .Should().Be(new LicenceStateResult(LicenceStateKind.Valid, 11, false));
    }

    [Fact]
    public void WithAClockSetBackTheGraceRunsOutByTheLatestTime()
    {
        long setBack = Issued - 30 * Day;

        At(setBack, latestTime: Expires - 1).Should().Be(new LicenceStateResult(LicenceStateKind.Grace, 7, true));
        At(setBack, latestTime: Expires + 3 * Day).Should().Be(new LicenceStateResult(LicenceStateKind.Grace, 4, true));
        At(setBack, latestTime: Expires + 7 * Day - 1).Should().Be(new LicenceStateResult(LicenceStateKind.Grace, 1, true));
        At(setBack, latestTime: Expires + 7 * Day).Should().Be(new LicenceStateResult(LicenceStateKind.Locked, 0, true));
    }

    [Fact]
    public void TheSignedIssueTimeCountsWhenTheKeptTimesWereMadeSmaller()
    {
        // The two kept times lie in a plain file. The issued_at of the licence is signed, so it is still a floor.
        At(Issued - Day - 1, lastServerTime: 0, latestTime: 0)
            .Should().Be(new LicenceStateResult(LicenceStateKind.Grace, 7, true));
        At(Issued - Day, lastServerTime: 0, latestTime: 0)
            .Should().Be(new LicenceStateResult(LicenceStateKind.Valid, 21, false));
    }

    [Theory]
    [InlineData(3 * Day, 0, LicenceStateKind.Warning, 3)] // a cancelled subscription near its end: warning from the start
    [InlineData(3 * Day, 3 * Day - 1, LicenceStateKind.Warning, 1)]
    [InlineData(3 * Day, 3 * Day, LicenceStateKind.Grace, 7)]
    [InlineData(7 * Day, 0, LicenceStateKind.Warning, 7)]
    [InlineData(7 * Day + 1, 0, LicenceStateKind.Valid, 8)]
    [InlineData(1, 0, LicenceStateKind.Warning, 1)]
    [InlineData(0, 0, LicenceStateKind.Grace, 7)]
    public void ALicenceShorterThanTheWarningStartsInTheWarning(long length, long secondsAfterIssue,
        LicenceStateKind state, int daysLeft) =>
        At(Issued + secondsAfterIssue, expires: Issued + length)
            .Should().Be(new LicenceStateResult(state, daysLeft, false));

    [Fact]
    public void TheLatestTimeCountsWhenItIsAheadOfThePcClock()
    {
        // The PC clock is past the last server time (not "set back"), but this PC has already been further.
        long clock = Issued + Day;

        At(clock, latestTime: Expires - 7 * Day - 1).Should().Be(new LicenceStateResult(LicenceStateKind.Valid, 8, false));
        At(clock, latestTime: Expires - 2 * Day).Should().Be(new LicenceStateResult(LicenceStateKind.Warning, 2, false));
        At(clock, latestTime: Expires + Day).Should().Be(new LicenceStateResult(LicenceStateKind.Grace, 6, false));
        At(clock, latestTime: Expires + 7 * Day).Should().Be(new LicenceStateResult(LicenceStateKind.Locked, 0, false));
        // A latest time behind the clock changes nothing.
        At(clock, latestTime: Issued - 50 * Day).Should().Be(new LicenceStateResult(LicenceStateKind.Valid, 20, false));
    }

    [Fact]
    public void TimesAtTheEndsOfTheNumberGiveTheRightState()
    {
        var locked = new LicenceStateResult(LicenceStateKind.Locked, 0, ClockSetBack: false);
        var lockedSetBack = locked with { ClockSetBack = true };

        // An expiry at the low end is long past for every clock.
        LicenceState.At(long.MinValue, 0, 0, 0, 1_800_000_000).Should().Be(locked);
        LicenceState.At(long.MinValue, 0, 0, 0, long.MaxValue).Should().Be(locked);
        LicenceState.At(long.MinValue, 0, 0, 0, long.MinValue).Should().Be(lockedSetBack);
        LicenceState.At(long.MinValue + Day, 0, 0, 0, 0).Should().Be(locked);
        LicenceState.At(long.MinValue, long.MinValue, long.MinValue, long.MinValue, long.MinValue)
            .Should().Be(new LicenceStateResult(LicenceStateKind.Grace, 7, false), "the second of the expiry");
        LicenceState.At(-1, 0, 0, 0, 1_800_000_000).Should().Be(locked);

        // An expiry at the high end is far away for the earliest clock, and for the earliest date .NET has.
        var valid = new LicenceStateResult(LicenceStateKind.Valid, int.MaxValue, ClockSetBack: false);
        LicenceState.At(long.MaxValue, long.MinValue, long.MinValue, long.MinValue, long.MinValue).Should().Be(valid);
        LicenceState.At(long.MaxValue, long.MinValue, long.MinValue, long.MinValue, DateTimeOffset.MinValue)
            .Should().Be(valid);
        LicenceState.At(long.MaxValue, 0, 0, 0, 0).Should().Be(valid);
        LicenceState.At(long.MaxValue, 0, 0, 0, long.MaxValue)
            .Should().Be(new LicenceStateResult(LicenceStateKind.Grace, 7, false), "the second of the expiry");
        // A clock set back counts as the expiry itself.
        LicenceState.At(long.MaxValue, 0, 0, 0, long.MinValue)
            .Should().Be(new LicenceStateResult(LicenceStateKind.Grace, 7, true));
        // The margin does not wrap at the low end: no clock is before a server time at the lowest number.
        LicenceState.At(0, long.MinValue, long.MinValue, long.MinValue, 0)
            .Should().Be(new LicenceStateResult(LicenceStateKind.Grace, 7, false));
    }
}
