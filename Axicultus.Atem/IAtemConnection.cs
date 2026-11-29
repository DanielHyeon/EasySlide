using System;
using System.Threading.Tasks;

namespace Axicultus.Atem;

public enum AtemState
{
    NotConnected,
    Connecting,
    Connected,
    Failed,
}

/// <summary>Why a connection is <see cref="AtemState.Failed"/> (<see cref="None"/> otherwise). The screen words it.</summary>
public enum AtemFailure
{
    None,

    /// <summary>Network: the address is not an IPv4 address. Nothing is sent.</summary>
    InvalidAddress,

    /// <summary>Network: nothing answered at the address yet. Still retrying.</summary>
    NoResponse,

    /// <summary>Network: the switcher stopped answering. Still retrying.</summary>
    ConnectionLost,

    /// <summary>Network: the switcher answered but did not take the connection (it may have no room for another). Still retrying.</summary>
    Refused,

    /// <summary>USB: the SDK of ATEM Software Control is not installed, or not its 64-bit part.</summary>
    SdkNotFound,

    /// <summary>USB: the installed SDK does not give the interfaces this app was written against.</summary>
    SdkIncompatible,

    /// <summary>USB: no switcher answered ('cfnr'). Retried every 30 s.</summary>
    UsbNoResponse,

    /// <summary>USB: the switcher's firmware does not match the SDK ('cfif').</summary>
    IncompatibleFirmware,

    /// <summary>USB: the switcher sent data the SDK could not read ('cfcd').</summary>
    CorruptData,

    /// <summary>USB: the SDK could not take the switcher's state ('cfss').</summary>
    StateSync,

    /// <summary>USB: taking the switcher's state timed out ('cfst').</summary>
    StateSyncTimedOut,

    /// <summary>USB: the SDK did not finish connecting in time. Retried every 30 s.</summary>
    UsbConnectTimedOut,

    /// <summary>USB: the connection dropped (another program may have taken control). Not retried until <see cref="IAtemConnection.Reconnect"/>.</summary>
    UsbConnectionLost,

    /// <summary>Anything else; <see cref="AtemStatus.Detail"/> says what.</summary>
    Unexpected,
}

/// <param name="ProgramInput">The camera on program, 1-4; 0 for any other input (black, bars, media players...) and when not connected.</param>
/// <param name="Detail">Technical text for the log (an HRESULT, an exception), not for the screen.</param>
public sealed record AtemStatus(AtemState State, AtemFailure Failure = AtemFailure.None, int ProgramInput = 0, string? Detail = null);

/// <summary>
/// One ATEM switcher. Nothing happens before <see cref="Start"/>. <see cref="StatusChanged"/> is raised on a pool
/// thread, one event at a time, in order, the last one carrying the latest status (a status replaced before its event
/// went out is skipped); no method here waits for a handler. After <see cref="IDisposable.Dispose"/> no event starts
/// (one already being raised may finish). Nothing here blocks the caller for long, and no failure throws.
/// </summary>
public interface IAtemConnection : IDisposable
{
    AtemStatus Status { get; }

    event EventHandler<AtemStatus>? StatusChanged;

    /// <summary>Starts connecting. Subscribe to <see cref="StatusChanged"/> first.</summary>
    void Start();

    /// <summary>Drops the connection, if any, and connects again (the operator's "reconnect").</summary>
    void Reconnect();

    /// <summary>
    /// Cuts the program output to camera 1-4. True once the switcher has taken the command, false when it was not
    /// connected or the command was lost. <see cref="Status"/> follows only when the switcher reports the change.
    /// </summary>
    Task<bool> SetProgramInputAsync(int camera);
}
