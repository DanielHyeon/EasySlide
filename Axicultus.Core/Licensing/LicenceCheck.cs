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
    /// <summary>A hardware value could not be read; nothing was sent to the server.</summary>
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

    /// <summary>The server gave an answer that was used: a licence that was accepted, or a refusal.</summary>
    public bool ServerAnswered { get; init; }

    /// <summary>The server's error code of a refusal. A refusal alone never locks: the kept licence runs on.</summary>
    public string? RefusalCode { get; init; }

    /// <summary>An answer came but was not accepted (signature, device, hardware or an older time); it was not used.</summary>
    public bool AnswerRejected { get; init; }

    /// <summary>The state file could not be written: the next start will not know what this one learned.</summary>
    public bool StoreNotWritten { get; init; }

    /// <summary>For HardwareUnreadable: the kinds (board, disk, os) with no value.</summary>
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
    /// </summary>
    public async Task<LicenceCheckResult> RunAsync(HardwareReads? hardware, CancellationToken cancellation = default)
    {
        var state = _store.Read();
        var unreadable = HardwareIdentity.MissingKindsOf(hardware);
        if (unreadable.Count > 0) return new(LicenceCheckKind.HardwareUnreadable) { UnreadableKinds = unreadable };
        if (state is null) return new(LicenceCheckKind.NotRegistered);
        var hashes = HardwareIdentity.From(hardware, state.HardwareSalt).Hashes;

        var renewal = await _accounts
            .RenewAsync(state.DeviceId, state.DeviceToken, hashes, _options.TimeLimit, cancellation)
            .ConfigureAwait(false);
        var result = new LicenceCheckResult(LicenceCheckKind.NotRegistered)
        {
            ServerAnswered = renewal.Outcome != AccountsOutcome.NoAnswer,
            RefusalCode = renewal.ErrorCode,
        };

        if (renewal.Ok)
        {
            // Only the licence is signed; the answer's own server_time and expires_at are not used.
            var renewed = LicenceToken.Verify(renewal.Value.Licence, _options.PublicKeys);
            if (renewed.Ok && renewed.Licence.Device == state.DeviceId
                && SameMachine.Check(renewed.Licence.Hardware, hashes)
                && renewed.Licence.IssuedAt >= state.LastServerTime)
            {
                long serverTime = renewed.Licence.IssuedAt;
                bool written = _store.Write(state with
                {
                    Licence = renewal.Value.Licence,
                    LastServerTime = serverTime,
                    LatestTime = serverTime,
                });
                // The server just told the time, so the PC clock is not asked.
                return Stated(result with { StoreNotWritten = !written }, renewed.Licence,
                    LicenceState.At(renewed.Licence.ExpiresAt, serverTime, serverTime, serverTime, serverTime));
            }
            // An answer that cannot be trusted is no answer: the held licence decides.
            result = result with { ServerAnswered = false, AnswerRejected = true };
        }

        var held = LicenceToken.Verify(state.Licence, _options.PublicKeys);
        // A kept licence that is not the server's, or not of the kept device, is no licence.
        if (!held.Ok || held.Licence.Device != state.DeviceId) return result;
        if (!SameMachine.Check(held.Licence.Hardware, hashes)) return result with { Kind = LicenceCheckKind.NotThisPc };
        return Stated(result, held.Licence, LicenceState.At(held.Licence.ExpiresAt, held.Licence.IssuedAt,
            state.LastServerTime, state.LatestTime, _clock()));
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

        long serverTime = licence.Licence.IssuedAt;
        bool written = _store.Write(new(device.DeviceId, device.DeviceToken, device.Licence, salt, serverTime, serverTime));
        return Stated(new(LicenceCheckKind.NotRegistered) { ServerAnswered = true, StoreNotWritten = !written },
            licence.Licence,
            LicenceState.At(licence.Licence.ExpiresAt, serverTime, serverTime, serverTime, serverTime));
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
