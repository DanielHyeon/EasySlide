using System;

namespace Axicultus.Licensing;

public enum LicenceStateKind
{
    Valid,
    /// <summary>The last days before the expiry.</summary>
    Warning,
    /// <summary>Past the expiry, inside the days the program still runs.</summary>
    Grace,
    Locked,
}

/// <param name="DaysLeft">
/// Whole days, rounded up: to the expiry (Valid, Warning) or to the end of the grace (Grace). 0 when locked.
/// </param>
/// <param name="ClockSetBack">
/// The PC clock is more than <see cref="LicenceState.ClockSetBackMargin"/> before a time the server gave: the
/// licence counts as expired.
/// </param>
public readonly record struct LicenceStateResult(LicenceStateKind State, int DaysLeft, bool ClockSetBack);

/// <summary>The state of a held licence at a point in time. The PC clock is not trusted alone.</summary>
public static class LicenceState
{
    public const int WarningDays = 7;

    /// <summary>The same days as GRACE_DAYS of the accounts service, which counts a release by them.</summary>
    public const int GraceDays = 7;

    private const long Day = 86_400;

    /// <summary>
    /// How far (seconds) the PC clock may be behind the last server time before it counts as set back. PC clocks
    /// differ by seconds or minutes from the server's, and a wrong time zone setting moves a clock by hours; such a
    /// PC must not lose its licence when it starts again soon after a renewal. The margin gives no time: the time
    /// used is never before the last server time.
    /// </summary>
    public const long ClockSetBackMargin = Day;

    /// <param name="lastServerTime">The issued_at of the newest licence this PC ever accepted (Unix seconds).</param>
    /// <param name="latestTime">The furthest time this PC is known to have reached (Unix seconds).</param>
    public static LicenceStateResult At(long expiresAt, long issuedAt, long lastServerTime, long latestTime,
        DateTimeOffset pcClock) =>
        At(expiresAt, issuedAt, lastServerTime, latestTime, pcClock.ToUnixTimeSeconds());

    public static LicenceStateResult At(long expiresAt, long issuedAt, long lastServerTime, long latestTime,
        long pcClock)
    {
        // The stored times lie in a plain file; the licence's own issued_at is signed, so it is a floor for both.
        long serverTime = Math.Max(lastServerTime, issuedAt);
        // Int128 from here on: the times can lie at the ends of the number, where a difference of two longs wraps.
        bool setBack = pcClock < (Int128)serverTime - ClockSetBackMargin;
        long now = Math.Max(Math.Max(pcClock, latestTime), serverTime);
        // A clock that was set back counts as expired: the state is Grace at best. Its days are counted by the latest
        // time alone, so they start to fall once the open time has passed the expiry.
        if (setBack) now = Math.Max(now, expiresAt);

        Int128 left = (Int128)expiresAt - now;
        if (left > WarningDays * Day) return new(LicenceStateKind.Valid, DaysUp(left), setBack);
        if (left > 0) return new(LicenceStateKind.Warning, DaysUp(left), setBack);
        Int128 graceLeft = left + GraceDays * Day;
        if (graceLeft > 0) return new(LicenceStateKind.Grace, DaysUp(graceLeft), setBack);
        return new(LicenceStateKind.Locked, 0, setBack);
    }

    private static int DaysUp(Int128 seconds) => (int)Int128.Min(int.MaxValue, (seconds + Day - 1) / Day);
}
