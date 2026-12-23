namespace Axicultus.Licensing;

/// <summary>The kinds of <see cref="LicenceCheckKind"/>, by the same names, and the two moments without a result.</summary>
public enum LicenceGateKind
{
    /// <summary>This build has no accounts service: nothing is checked and everything is allowed.</summary>
    Off,
    /// <summary>The check of this start has not ended.</summary>
    Checking,
    Valid,
    Warning,
    Grace,
    Locked,
    NotRegistered,
    NotThisPc,
    HardwareUnreadable,
}

public enum LicenceAction
{
    /// <summary>To send a row of the service order that is open.</summary>
    SendOrderItem,
    /// <summary>To send anything else: from the list or Bible tab, a notice, an alert, the camera, a caption.</summary>
    SendOutsideOrder,
    /// <summary>To change the service order or a list file.</summary>
    EditLists,
}

/// <summary>What the banner under the menu is for. It cannot be closed.</summary>
public enum LicenceBannerKind
{
    None,
    /// <summary>The days to the expiry.</summary>
    Warning,
    /// <summary>The days that are left of the grace.</summary>
    Grace,
    /// <summary>Sending is off: the way to the sign-in.</summary>
    Blocked,
}

/// <summary>What a program may do in a state of the licence: the one table of both apps. It reads no clock and no file.</summary>
// shortcut: the days are those of the start (the state changes at a start and at a registration only), so a program
// that stays open for days shows an old number; count them again when a church leaves its program open.
public sealed record LicenceGate
{
    private LicenceGate(LicenceGateKind kind, LicenceCheckResult? result) => (Kind, Result) = (kind, result);

    public static LicenceGate Off { get; } = new(LicenceGateKind.Off, null);

    public static LicenceGate Checking { get; } = new(LicenceGateKind.Checking, null);

    /// <summary>The gate of what a start check or a registration found.</summary>
    public static LicenceGate Of(LicenceCheckResult result) => new(result.Kind switch
    {
        LicenceCheckKind.Valid => LicenceGateKind.Valid,
        LicenceCheckKind.Warning => LicenceGateKind.Warning,
        LicenceCheckKind.Grace => LicenceGateKind.Grace,
        LicenceCheckKind.NotRegistered => LicenceGateKind.NotRegistered,
        LicenceCheckKind.NotThisPc => LicenceGateKind.NotThisPc,
        LicenceCheckKind.HardwareUnreadable => LicenceGateKind.HardwareUnreadable,
        _ => LicenceGateKind.Locked, // and a kind added later allows nothing until it has a line here
    }, result);

    public LicenceGateKind Kind { get; }

    /// <summary>What the gate was made of; null for Off and Checking.</summary>
    public LicenceCheckResult? Result { get; }

    /// <summary>Whole days, rounded up: to the expiry (Valid, Warning) or to the end of the grace (Grace); else 0.</summary>
    public int DaysLeft => Result?.DaysLeft ?? 0;

    public bool Allows(LicenceAction action) => action switch
    {
        LicenceAction.SendOrderItem => Kind is LicenceGateKind.Off or LicenceGateKind.Valid or LicenceGateKind.Warning
            or LicenceGateKind.Grace,
        LicenceAction.SendOutsideOrder => Kind is LicenceGateKind.Off or LicenceGateKind.Valid or LicenceGateKind.Warning,
        _ => Kind is not (LicenceGateKind.Grace or LicenceGateKind.Locked),
    };

    public LicenceBannerKind Banner => Kind switch
    {
        LicenceGateKind.Off or LicenceGateKind.Checking or LicenceGateKind.Valid => LicenceBannerKind.None,
        LicenceGateKind.Warning => LicenceBannerKind.Warning,
        LicenceGateKind.Grace => LicenceBannerKind.Grace,
        _ => LicenceBannerKind.Blocked,
    };

    /// <summary>A licence was accepted and judged by the time.</summary>
    public bool HoldsLicence => Kind is LicenceGateKind.Valid or LicenceGateKind.Warning or LicenceGateKind.Grace
        or LicenceGateKind.Locked;

    /// <summary>This gate takes nothing away that the other one allows.</summary>
    public bool AllowsAllOf(LicenceGate other) =>
        (Allows(LicenceAction.SendOrderItem) || !other.Allows(LicenceAction.SendOrderItem))
        && (Allows(LicenceAction.SendOutsideOrder) || !other.Allows(LicenceAction.SendOutsideOrder))
        && (Allows(LicenceAction.EditLists) || !other.Allows(LicenceAction.EditLists));
}
