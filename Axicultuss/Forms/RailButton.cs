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

/// <summary>a140: a RailButton that is on or off (the media page's mute and repeat): it shows its state, the player changes it.</summary>
internal sealed class RailToggle : CheckBox
{
    public RailToggle()
    {
        SetStyle(ControlStyles.Selectable, false);
        (Appearance, AutoCheck, TabStop) = (Appearance.Button, false, false);
    }

    // WinForms' own width leaves no room for the icon beside the words: they broke into a second line.
    public override System.Drawing.Size GetPreferredSize(System.Drawing.Size proposedSize) =>
        new(TextRenderer.MeasureText(Text, Font).Width + LogicalToDeviceUnits(16 + 14), LogicalToDeviceUnits(28));
}
