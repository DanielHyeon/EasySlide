using System.Collections.Generic;
using System.Linq;
using Axicultus.Localization;

namespace Axicultus.Licensing;

/// <summary>
/// The licence texts of both apps in the UI language (Localization/Text/Licence.resx and Licence.ko.resx). Labels and
/// buttons: <c>LicenceText.Get("Licence", "Window_Email")</c>.
/// </summary>
public static class LicenceText
{
    private const string Area = "Licence";

    public static readonly UiTextCatalog Catalog = new(typeof(LicenceText).Assembly, "Axicultus.Module.Localization.Text");

    public static string Get(string area, string key) => Catalog.Get(area, key);

    public static string Format(string area, string key, params object?[] args) => Catalog.Format(area, key, args);

    /// <summary>The banner's sentences: the state and what to do about it. "" when the gate has no banner.</summary>
    public static string Banner(LicenceGate gate)
    {
        if (gate.Banner == LicenceBannerKind.None) return "";
        string key = "Banner_" + gate.Kind;
        // The licence may have weeks left: it counts as ended for the clock alone. What the server said is in the details.
        if (gate.Result!.ClockSetBack) return Format(Area, key + "_Clock", gate.DaysLeft);
        // What helps depends on what the start found. "Connect to the internet" is only for a server that gave no answer.
        if (gate.Kind is LicenceGateKind.Warning or LicenceGateKind.Grace or LicenceGateKind.Locked)
        {
            if (Reason(gate.Result!) is { } reason) return Format(Area, key + "_Reason", gate.DaysLeft, reason);
            if (gate.Result!.ServerAnswered) key += "_Online";
        }
        return Format(Area, key, gate.DaysLeft);
    }

    // Why this start brought no new licence, when it is not that the server gave no answer.
    private static string? Reason(LicenceCheckResult result) =>
        result.RefusalCode is { } code ? Error(code)
        : result.AnswerRejected ? Get(Area, "Detail_AnswerRejected")
        : result.UnreadableKinds.Count > 0 ? Format(Area, "Detail_Unreadable", Kinds(result))
        : null;

    /// <summary>The state in one sentence, for every kind; <see cref="Details"/> has what belongs to it.</summary>
    public static string State(LicenceGate gate) => gate.Result is { ClockSetBack: true }
        || gate.Banner == LicenceBannerKind.Blocked && gate.Kind != LicenceGateKind.Locked
        ? Banner(gate) : Format(Area, "State_" + gate.Kind, gate.DaysLeft);

    /// <summary>The days for the licence window; "" where none count (a locked gate may still carry a number).</summary>
    public static string DaysLeft(LicenceGate gate) =>
        gate.Kind is LicenceGateKind.Valid or LicenceGateKind.Warning or LicenceGateKind.Grace ? gate.DaysLeft.ToString() : "";

    /// <summary>Why the action is refused; null when the gate allows it.</summary>
    public static string? Refusal(LicenceGate gate, LicenceAction action) =>
        gate.Allows(action) ? null
        // A sign-in would get the same refusal, so it is not promised to help.
        : gate is { Kind: LicenceGateKind.Locked, Result.RefusalCode: { } code } ? Format(Area, "Refuse_Locked_Reason", Error(code))
        : gate is { Kind: LicenceGateKind.Locked, Result.ClockSetBack: true } ? Get(Area, "Refuse_Locked_Clock")
        : action == LicenceAction.EditLists ? Get(Area, "Refuse_Edit_" + gate.Kind)
        : gate.Kind == LicenceGateKind.Grace ? Get(Area, "Refuse_Outside_Grace")
        : Get(Area, "Refuse_Send_" + gate.Kind);

    /// <summary>For the licence window: what the start check or the registration found besides the state.</summary>
    public static IReadOnlyList<string> Details(LicenceGate gate)
    {
        var lines = new List<string>();
        if (gate.Result is not { } result) return lines;
        if (result.RefusalCode is { } code) lines.Add(Format(Area, "Detail_Refused", Error(code)));
        if (result.AnswerRejected) lines.Add(Get(Area, "Detail_AnswerRejected"));
        if (gate.HoldsLicence && !result.ServerAnswered && !result.AnswerRejected && result.UnreadableKinds.Count == 0)
            lines.Add(Get(Area, gate.Kind == LicenceGateKind.Locked ? "Detail_NoAnswer_Locked" : "Detail_NoAnswer"));
        if (result.UnreadableKinds.Count > 0) lines.Add(Format(Area, "Detail_Unreadable", Kinds(result)));
        if (result.ClockSetBack) lines.Add(Get(Area, "Detail_ClockSetBack"));
        if (result.StoreNotWritten) lines.Add(Get(Area, "Detail_StoreNotWritten"));
        return lines;
    }

    /// <summary>The sentence after <see cref="LicenceSession.RegisterAsync"/>.</summary>
    /// <param name="gateNow">The gate of the session after the call.</param>
    public static string Registration(LicenceCheckResult? result, LicenceGate gateNow)
    {
        if (result is null) return State(LicenceGate.Off);
        if (LicenceGate.Of(result).HoldsLicence)
            return Get(Area, result.StoreNotWritten ? "Register_NotSaved"
                : ReferenceEquals(gateNow.Result, result) && result.Kind is LicenceCheckKind.Valid or LicenceCheckKind.Warning
                    ? "Register_Done" : "Register_DoneRestart");
        if (result.Kind == LicenceCheckKind.HardwareUnreadable)
            return Format(Area, "Register_HardwareUnreadable", Kinds(result));
        if (result.RefusalCode is { } code) return Error(code);
        return Get(Area, result.AnswerRejected ? "Register_AnswerRejected" : "Register_NoAnswer");
    }

    /// <summary>The sentence of a server's error code; one without a text of its own is shown with the code.</summary>
    public static string Error(string code) => Catalog.Find(Area, "Error_" + code) ?? Format(Area, "Error_Other", code);

    /// <summary>The name of a plan; one this program does not know is shown as it is.</summary>
    public static string Plan(string? plan) => Catalog.Find(Area, "Plan_" + plan) ?? plan ?? "";

    private static string Kinds(LicenceCheckResult result) =>
        string.Join(", ", result.UnreadableKinds.Select(kind => Get(Area, "Kind_" + kind)));
}
