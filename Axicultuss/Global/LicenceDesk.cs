#nullable enable
using System;
using System.IO;
using Axicultus.Licensing;
using Axicultus.Module;

namespace Axicultus;

/// <summary>
/// The one place where the main form and its windows ask whether the licence allows an action (a114). A refusal is told
/// through <see cref="Refused"/>; the caller only stops.
/// </summary>
internal sealed class LicenceDesk(Func<LicenceGate> gate)
{
    internal LicenceGate Gate => gate();

    /// <summary>An action was refused: the sentence for the operator.</summary>
    internal event Action<string>? Refused;

    /// <summary>Why the action is refused (told to the operator too); null when it is allowed.</summary>
    internal string? Refuse(LicenceAction action)
    {
        string? why = LicenceText.Refusal(Gate, action);
        if (why != null) Refused?.Invoke(why);
        return why;
    }

    internal bool Allows(LicenceAction action) => Refuse(action) == null;

    /// <summary>
    /// For the name given in the dialog of a template's save. While the lists may not be changed only a template's own file
    /// is written: another name could replace a service order. While they may, the name is not looked at.
    /// </summary>
    internal bool AllowsTemplateFile(string path) =>
        Gate.Allows(LicenceAction.EditLists) || Path.GetExtension(path).Equals(".est", StringComparison.OrdinalIgnoreCase) || Allows(LicenceAction.EditLists);

    /// <summary>
    /// For the preview or output item. Both parts are needed for an item of the open service order: a praise book entry
    /// has a number too, and an order item whose row was removed has 0.
    /// </summary>
    internal bool AllowsSending(ItemSource source, int orderNo) =>
        Allows(source == ItemSource.WorshipList && orderNo > 0 ? LicenceAction.SendOrderItem : LicenceAction.SendOutsideOrder);
}
