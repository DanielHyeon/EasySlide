using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace Axicultus.Licensing;

/// <param name="Server">The base address of the accounts service (https outside tests).</param>
/// <param name="PublicKeys">The licence keys built into the program, by key id (base64url of 0x04||X||Y).</param>
public sealed record LicenceCheckOptions(Uri Server, IReadOnlyDictionary<string, string> PublicKeys)
{
    /// <summary>
    /// The accounts service and the licence keys of this build; null while there is no service, and the check is then
    /// off. A value of the code: no setting and no environment variable is read for it.
    /// </summary>
    public static LicenceCheckOptions? BuiltIn => null;

    /// <summary>The limit of each call to the server: a start must not wait on a dead network.</summary>
    public TimeSpan TimeLimit { get; init; } = TimeSpan.FromSeconds(5);
}

public enum LicenceCheckKind
{
    Valid,
    Warning,
    Grace,
    Locked,
    /// <summary>Nothing usable is kept on this PC: a member must sign in and register it.</summary>
    NotRegistered,
    /// <summary>The kept licence is of other hardware (a file copied from another PC).</summary>
    NotThisPc,
    /// <summary>
    /// Two or more hardware values could not be read, or one on a PC that is not registered; nothing was sent to
    /// the server.
    /// </summary>
    HardwareUnreadable,
}

/// <summary>What the apps decide on. It holds no text for a screen: the apps choose the words.</summary>
public sealed record LicenceCheckResult(LicenceCheckKind Kind)
{
    /// <summary>Whole days, rounded up: to the expiry (Valid, Warning) or to the end of the grace (Grace).</summary>
    public int DaysLeft { get; init; }

    /// <summary>The plan of the licence in use, null when there is none.</summary>
    public string? Plan { get; init; }

    public bool ClockSetBack { get; init; }

    /// <summary>
    /// The server gave an answer that was used: a licence that was accepted, or a refusal. An accepted licence
    /// tells the time only when it is newer than every licence this PC has had; else the PC clock is still asked.
    /// </summary>
    public bool ServerAnswered { get; init; }

    /// <summary>The server's error code of a refusal. A refusal alone never locks: the kept licence runs on.</summary>
    public string? RefusalCode { get; init; }

    /// <summary>An answer came but was not accepted (signature, device, hardware or an older time); it was not used.</summary>
    public bool AnswerRejected { get; init; }

    /// <summary>The state file could not be written: the next start will not know what this one learned.</summary>
    public bool StoreNotWritten { get; init; }

    /// <summary>
    /// The kinds (board, disk, os) with no value. With exactly one on a registered PC the kind is the state of the
    /// held licence, judged by the two values that were read, and the server was not asked.
    /// </summary>
    public IReadOnlyList<string> UnreadableKinds { get; init; } = [];
}

/// <summary>
/// The licence check of a program start, and the registration of a PC. Nothing is shown to a user here. The two
/// calls never throw; the constructor does for options that cannot work (a programming error, not a state of the PC).
/// </summary>
public sealed class LicenceCheck
{
    private readonly LicenceCheckOptions _options;
    private readonly LicenceStore _store;
    private readonly AccountsClient _accounts;
    private readonly Func<DateTimeOffset> _clock;

    public LicenceCheck(LicenceCheckOptions options, LicenceStore store, HttpClient http, Func<DateTimeOffset> clock)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(options.PublicKeys);
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(clock);
        _options = options;
        _store = store;
        _accounts = new AccountsClient(http, options.Server);
        _clock = clock;
    }

    /// <summary>
    /// At a start: asks for a new licence (one call under the time limit), then gives the state of the licence
    /// that is then held. Without an answer the held licence runs by the time rules of <see cref="LicenceState"/>.
    /// The latest time this PC reached is moved forward in the state file, or set to the time of an answer that
    /// told it (one write, when something changed).
    /// </summary>
    public async Task<LicenceCheckResult> RunAsync(HardwareReads? hardware, CancellationToken cancellation = default)
    {
        var state = _store.Read();
        var unreadable = HardwareIdentity.MissingKindsOf(hardware);
        // A registration needs all three values. A registered PC with one value gone is still known by the other two.
        if (unreadable.Count > (state is null ? 0 : 1))
            return new(LicenceCheckKind.HardwareUnreadable) { UnreadableKinds = unreadable };
        if (state is null) return new(LicenceCheckKind.NotRegistered);
        var identity = HardwareIdentity.From(hardware, state.HardwareSalt);
        var hashes = identity.ReadHashes;
        long pcClock = PcClock();
        var result = new LicenceCheckResult(LicenceCheckKind.NotRegistered) { UnreadableKinds = unreadable };

        var held = LicenceToken.Verify(state.Licence, _options.PublicKeys);
        // A kept licence that is not the server's, or not of the kept device, is no licence.
        var licence = held.Ok && held.Licence.Device == state.DeviceId ? held.Licence : null;
        var kept = state;
        long? serverTime = null;

        // The server refuses fewer than three hashes, so with a value unreadable it is not asked.
        if (identity.Ok)
        {
            var renewal = await _accounts
                .RenewAsync(state.DeviceId, state.DeviceToken, identity.Hashes, _options.TimeLimit, cancellation)
                .ConfigureAwait(false);
            result = result with
            {
                ServerAnswered = renewal.Outcome != AccountsOutcome.NoAnswer,
                RefusalCode = renewal.ErrorCode,
            };
            if (renewal.Ok)
            {
                // Only the licence is signed; the answer's own server_time and expires_at are not used.
                var renewed = LicenceToken.Verify(renewal.Value.Licence, _options.PublicKeys);
                // An older licence than the held one is never taken, whatever the plain numbers of the file say.
                if (renewed.Ok && renewed.Licence.Device == state.DeviceId
                    && SameMachine.Check(renewed.Licence.Hardware, hashes)
                    && (licence is null || renewed.Licence.IssuedAt >= licence.IssuedAt))
                {
                    // A signature does not show that an answer is new: another server on this address can give back
                    // the held licence, or one recorded earlier. So an answer tells the time only when it was issued
                    // later than everything this PC has kept; else the PC clock and the kept times decide below.
                    // Not stopped: an answer that is later than everything kept but not new - one recorded and held
                    // back, or one recorded and used with an older copy of the state file. That needs a value from
                    // the PC that the server signs into the licence (a change of the contract, the operator's
                    // decision).
                    if (renewed.Licence.IssuedAt > Math.Max(state.LastServerTime, licence?.IssuedAt ?? long.MinValue))
                    {
                        serverTime = renewed.Licence.IssuedAt;
                        kept = kept with { LastServerTime = renewed.Licence.IssuedAt };
                    }
                    kept = kept with { Licence = renewal.Value.Licence };
                    licence = renewed.Licence;
                }
                // An answer that cannot be trusted is no answer: the held licence decides.
                else result = result with { ServerAnswered = false, AnswerRejected = true };
            }
        }

        if (licence is not null)
        {
            // The server just told the time, so the PC clock and the kept times are not asked.
            if (serverTime is { } told)
                result = Stated(result, licence, LicenceState.At(licence.ExpiresAt, told, told, told, told));
            else if (!SameMachine.Check(licence.Hardware, hashes))
                result = result with { Kind = LicenceCheckKind.NotThisPc };
            else
                result = Stated(result, licence, LicenceState.At(licence.ExpiresAt, licence.IssuedAt,
                    state.LastServerTime, state.LatestTime, pcClock));
        }

        // An answer that told the time is the latest time, also when that is smaller and whatever the PC clock says:
        // else a clock that was once far ahead would lock every later start without the server. On every other
        // path the latest time only moves forward: a clock set back at a later start is judged by it.
        kept = kept with { LatestTime = serverTime ?? Math.Max(state.LatestTime, pcClock) };
        // The other program may have registered this PC or renewed while this start waited for the server. Its state then
        // stays and StoreNotWritten stays false: a licence of the old registration is worth nothing, and one of the
        // same registration differs from the kept one by the seconds between the two answers. The clock of this start is
        // judged again at the next one.
        if (kept != state && !_store.WriteUnlessReplaced(state, kept)) result = result with { StoreNotWritten = true };
        return result;
    }

    /// <summary>
    /// For the sign-in dialog: signs in, registers this PC under the name, checks the licence and writes the state.
    /// The session token is used for the one call and dropped. A refusal of either call is in the result, with the
    /// kind NotRegistered.
    /// </summary>
    public async Task<LicenceCheckResult> RegisterAsync(HardwareReads? hardware, string email, string password,
        string pcName, CancellationToken cancellation = default)
    {
        var unreadable = HardwareIdentity.MissingKindsOf(hardware);
        if (unreadable.Count > 0) return new(LicenceCheckKind.HardwareUnreadable) { UnreadableKinds = unreadable };

        var signedIn = await _accounts.SignInAsync(email, password, _options.TimeLimit, cancellation)
            .ConfigureAwait(false);
        if (!signedIn.Ok) return NotRegistered(signedIn.Outcome, signedIn.ErrorCode);
        string salt = signedIn.Value.HardwareSalt;
        var hashes = HardwareIdentity.From(hardware, salt).Hashes;

        var registered = await _accounts
            .RegisterAsync(signedIn.Value.Token, pcName, hashes, _options.TimeLimit, cancellation)
            .ConfigureAwait(false);
        if (!registered.Ok) return NotRegistered(registered.Outcome, registered.ErrorCode);

        var device = registered.Value;
        var licence = LicenceToken.Verify(device.Licence, _options.PublicKeys);
        if (!licence.Ok || licence.Licence.Device != device.DeviceId || !SameMachine.Check(licence.Licence.Hardware, hashes))
            return new(LicenceCheckKind.NotRegistered) { AnswerRejected = true };

        long issuedAt = licence.Licence.IssuedAt;
        var state = default(LicenceStateResult);
        // The kept state is read, compared and replaced under one lock: the other program may just be writing a renewal.
        bool written = _store.Update(before =>
        {
            // Another server on this address can give back a recorded registration. So the answer tells the time only
            // when it was issued later than everything this PC has kept, as a renewal, and the time of the server never
            // goes back: else a recorded renewal would be new again after it. A server time is a fact about the server's
            // clock, so the kept times count whatever device they were kept for. With no state at all nothing shows that
            // the answer is new, so then the PC clock is asked too.
            var kept = before is null ? null : LicenceToken.Verify(before.Licence, _options.PublicKeys).Licence;
            long floor = before is null ? long.MinValue : Math.Max(before.LastServerTime, kept?.IssuedAt ?? long.MinValue);
            bool toldTheTime = before is not null && issuedAt > floor;
            long serverTime = Math.Max(floor, issuedAt);
            long latest = before is null || toldTheTime ? issuedAt : Math.Max(before.LatestTime, issuedAt);
            // A PC clock before issued_at counts as issued_at: a PC with a dead clock that registers for the first time
            // is not a cheat, and the floor gives a clock in the past no time. Behind a kept server time it is a clock
            // set back.
            long now = toldTheTime ? issuedAt : Math.Max(issuedAt, PcClock());
            state = LicenceState.At(licence.Licence.ExpiresAt, issuedAt, serverTime, latest, now);
            // The other program registered this PC while this answer was on its way: the server signed the kept licence
            // later, so it has already ended the token of this answer. Only the signed licence shows that, not the
            // numbers of the file, and a state whose licence is of another device is no use to a start.
            if (before?.DeviceId == device.DeviceId && kept?.Device == device.DeviceId && kept.IssuedAt > issuedAt) return null;
            // Else the new token is kept: the server has ended the old one.
            return new(device.DeviceId, device.DeviceToken, device.Licence, salt, serverTime, latest);
        });
        return Stated(new(LicenceCheckKind.NotRegistered) { ServerAnswered = true, StoreNotWritten = !written },
            licence.Licence, state);
    }

    /// <summary>The PC clock in Unix seconds. A clock that cannot be asked counts as one far in the past.</summary>
    private long PcClock()
    {
        try
        {
            return _clock().ToUnixTimeSeconds();
        }
        // The clock is the caller's function, and no exception may leave the two calls.
        catch (Exception)
        {
            return long.MinValue;
        }
    }

    private static LicenceCheckResult NotRegistered(AccountsOutcome outcome, string? code) =>
        new(LicenceCheckKind.NotRegistered) { ServerAnswered = outcome != AccountsOutcome.NoAnswer, RefusalCode = code };

    private static LicenceCheckResult Stated(LicenceCheckResult result, Licence licence, LicenceStateResult state) =>
        result with
        {
            Kind = state.State switch
            {
                LicenceStateKind.Valid => LicenceCheckKind.Valid,
                LicenceStateKind.Warning => LicenceCheckKind.Warning,
                LicenceStateKind.Grace => LicenceCheckKind.Grace,
                _ => LicenceCheckKind.Locked,
            },
            DaysLeft = state.DaysLeft,
            Plan = licence.Plan,
            ClockSetBack = state.ClockSetBack,
        };
}
