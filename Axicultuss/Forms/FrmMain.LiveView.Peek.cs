using System;
using System.Drawing;
using System.Windows.Forms;
using Axicultus.Localization;

namespace Axicultus;

/// <summary>
/// a066 peek: the collapsed item settings panel opened from its rail over the live area, the live lyrics list and the live
/// picture left where they are. It closes on Esc (the media hook leaves Esc alone meanwhile), on a press outside it
/// (swallowed: PeekClickFilter), on its rail's title again, and on its pin, which pins it open as before (saved). The keyboard goes
/// back where it was. Ctrl+] and the View menu pin and collapse; they close a peek first. (a073: the preview column and its
/// peek are gone.)
/// </summary>
public partial class FrmMain
{
    private enum PeekPane { None, Settings }

    private PeekPane _peek;
    private Control _peekReturnFocus;
    private int _settingsPanelIndex;
    private PeekClickFilter _peekClicks;

    internal bool PeekOpen => _peek != PeekPane.None;

    private void BuildPeek()
    {
        _peekClicks = new PeekClickFilter(PeekOutside, () => Guard("close the peek", () => ClosePeek()));
        Application.AddMessageFilter(_peekClicks);
        Disposed += (_, _) => Application.RemoveMessageFilter(_peekClicks);
        // Only while the main window has the keyboard: Esc pressed in another window (OBS, the media player) is not this
        // window's, so it still stops the video.
        _globalShortcuts.InPeek = () => PeekOpen && ActiveForm == this;
        // A new size of the area (window, splitters): the peek's bounds are no longer right.
        splitContainerMain.Panel2.Resize += (_, _) => { if (PeekOpen) Guard("close the peek", () => ClosePeek()); };
    }

    // The rail's title toggles the peek; a tab button opens it on its tab (or moves it there), and a086: closes it on its own tab.
    private void ToggleSettingsPeek(RadioButton tab)
    {
        if (_peek == PeekPane.Settings && (tab == null || tab.Checked))
        {
            ClosePeek();
            return;
        }
        OpenPeek(PeekPane.Settings);
        if (tab is { Checked: false }) tab.PerformClick();
    }

    private void OpenPeek(PeekPane pane)
    {
        if (_peek == pane || ItemSettingsShown) return; // (a pinned one has no rail)
        Control returnTo = PeekOpen ? _peekReturnFocus : Control.FromChildHandle(GetFocus());
        ClosePeek(restoreFocus: false);
        var area = splitContainerMain.Panel2;
        area.SuspendLayout();
        // Out of the docking (its index kept: the docking order is the z-order), over the live area right of its rail.
        _settingsPanelIndex = area.Controls.GetChildIndex(_settingsPanel);
        _settingsPanel.Dock = DockStyle.None;
        _settingsPanel.Padding = new Padding(1);
        _settingsPanel.Bounds = new Rectangle(_settingsRail.Right, 0, Math.Min(SettingsShownWidth, area.ClientSize.Width - _settingsRail.Right), area.PointToClient(_nextStrip.PointToScreen(Point.Empty)).Y); // (a079: the next strip stays free)
        _settingsPanel.Visible = true;
        _settingsPanel.BringToFront();
        _peek = pane;
        area.ResumeLayout(true);
        _peekReturnFocus = returnTo;
        SetToggleIcons();
    }

    private void ClosePeek(bool restoreFocus = true)
    {
        if (!PeekOpen) return;
        _peek = PeekPane.None;
        // a079: unless a send from the strip gave the keyboard to the live list meanwhile. The form's own active control, so also
        // while a menu has the keyboard or the form is not the active one.
        Control active = ActiveControl;
        while (active is ContainerControl { ActiveControl: { } inner }) active = inner;
        restoreFocus &= active == null || Within(active, _settingsPanel);
        var area = splitContainerMain.Panel2;
        area.SuspendLayout();
        _settingsPanel.Visible = ItemSettingsShown;
        _settingsPanel.Padding = new Padding(0, 0, 1, 0);
        _settingsPanel.Dock = DockStyle.Left;
        area.Controls.SetChildIndex(_settingsPanel, _settingsPanelIndex);
        area.ResumeLayout(true);
        SetToggleIcons();
        Control returnTo = _peekReturnFocus;
        _peekReturnFocus = null;
        if (restoreFocus && returnTo is { IsDisposed: false, CanFocus: true }) returnTo.Focus();
    }

    // The header icon: collapse when pinned, a pin in the peek.
    private void SetToggleIcons()
    {
        bool settings = _peek == PeekPane.Settings;
        SetIcon(_settingsToggle, settings ? "pin" : "panel_left_contract", settings ? PinGlyph : PointLeftGlyph);
        SetTip(_settingsToggle, settings ? "PeekPinTip" : "ItemSettingsToggleTip");
        _settingsPanel.Invalidate();
    }

    // For the window a press went to: outside the open peek and its rail (true), inside (false; a079: the next strip too, its
    // buttons send with the peek open as F11 does), or not the main window's or no peek open (null).
    private bool? PeekOutside(IntPtr window)
    {
        if (!PeekOpen) return null;
        Control target = Control.FromChildHandle(window);
        if (target == null || target.FindForm() != this) return null;
        return !Within(target, _settingsPanel) && !Within(target, _settingsRail) && !Within(target, _nextStrip);
    }

    private static bool Within(Control control, Control root)
    {
        for (var c = control; c != null; c = c.Parent)
            if (c == root) return true;
        return false;
    }
}
