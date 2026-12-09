using System;
using System.Windows.Forms;

namespace Axicultus;

/// <summary>
/// a066: a button of the live view's rails and panel headers that leaves the keyboard where it was (the live list keeps its
/// arrow keys). It cannot be selected, so PerformClick does nothing on it: UI Automation's Invoke and a screen reader's
/// default action raise Click themselves.
/// </summary>
internal sealed class RailButton : Button
{
    public RailButton() => SetStyle(ControlStyles.Selectable, false);

    protected override AccessibleObject CreateAccessibilityInstance() => new Invokable(this);

    private sealed class Invokable(RailButton owner) : ButtonBaseAccessibleObject(owner)
    {
        public override void DoDefaultAction() => owner.OnClick(EventArgs.Empty);
    }
}
