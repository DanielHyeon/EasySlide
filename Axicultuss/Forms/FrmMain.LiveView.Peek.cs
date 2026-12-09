using System;
using System.Drawing;
using System.Windows.Forms;
using Axicultus.Localization;

namespace Axicultus;

/// <summary>
/// a066 peek: a collapsed preview or item settings panel opened from its rail over the live area, the live lyrics list and
/// the live picture left where they are. It closes on Esc (the media hook leaves Esc alone meanwhile), on a press outside it
/// (swallowed: PeekClickFilter), on its rail again, and on its pin, which pins it open as before (saved). The keyboard goes
/// back where it was. Ctrl+[, Ctrl+] and the View menu pin and collapse; they close a peek first.
/// </summary>
public partial class FrmMain
{
    private enum PeekPane { None, Preview, Settings }

    private PeekPane _peek;
    private Panel _previewPeekHost;
    private Control _peekReturnFocus;
    private int _settingsPanelIndex;
    private PeekClickFilter _peekClicks;

    internal bool PeekOpen => _peek != PeekPane.None;

    private void BuildPeek()
    {
        // The preview column's content is moved into this frame while it peeks (its own column stays collapsed).
        _previewPeekHost = new Panel { Name = "previewPeek", Visible = false, Padding = new Padding(1) };
        _previewPeekHost.Paint += (_, e) => PaintPanelEdge(_previewPeekHost, e.Graphics, peek: true, left: false);
        splitContainerMain.Panel2.Controls.Add(_previewPeekHost);
        _peekClicks = new PeekClickFilter(PeekOutside, () => Guard("close the peek", () => ClosePeek()));
        Application.AddMessageFilter(_peekClicks);
        Disposed += (_, _) => Application.RemoveMessageFilter(_peekClicks);
        // Only while the main window has the keyboard: Esc pressed in another window (OBS, the media player) is not this
        // window's, so it still stops the video.
        _globalShortcuts.InPeek = () => PeekOpen && ActiveForm == this;
        // A new size of the area (window, splitters): the peek's bounds are no longer right.
        splitContainerMain.Panel2.Resize += (_, _) => { if (PeekOpen) Guard("close the peek", () => ClosePeek()); };
    }

    private void TogglePreviewPeek()
    {
        if (_peek == PeekPane.Preview) ClosePeek();
        else OpenPeek(PeekPane.Preview);
    }

    // The rail's icon and title toggle the peek; a tab button opens it on its tab (or moves it there).
    private void ToggleSettingsPeek(RadioButton tab)
    {
        if (_peek == PeekPane.Settings && tab == null)
        {
            ClosePeek();
            return;
        }
        OpenPeek(PeekPane.Settings);
        if (tab is { Checked: false }) tab.PerformClick();
    }

    private void OpenPeek(PeekPane pane)
    {
        if (_peek == pane || (pane == PeekPane.Settings ? ItemSettingsShown : PreviewShown)) return; // (a pinned one has no rail)
        Control returnTo = PeekOpen ? _peekReturnFocus : Control.FromChildHandle(GetFocus());
        ClosePeek(restoreFocus: false);
        var area = splitContainerMain.Panel2;
        area.SuspendLayout();
        if (pane == PeekPane.Settings)
        {
            // Out of the docking (its index kept: the docking order is the z-order), over the live area left of its rail.
            _settingsPanelIndex = area.Controls.GetChildIndex(_settingsPanel);
            _settingsPanel.Dock = DockStyle.None;
            _settingsPanel.Padding = new Padding(1);
            _settingsPanel.Bounds = new Rectangle(_settingsRail.Left - _settingsPanel.Width, 0, _settingsPanel.Width, area.ClientSize.Height);
            _settingsPanel.Visible = true;
            _settingsPanel.BringToFront();
        }
        else
        {
            // At the width it had pinned, not wider than the room right of the rail.
            int room = area.ClientSize.Width - _previewRail.Right - (ItemSettingsShown ? _settingsPanel.Width : _settingsRail.Width);
            int width = Math.Min(Math.Max(SavedPreviewWidth + 2, LogicalToDeviceUnits(120)), room);
            _previewPeekHost.Bounds = new Rectangle(_previewRail.Right, 0, width, area.ClientSize.Height);
            _previewPeekHost.Controls.Add(splitContainerPreview);
            _previewPeekHost.Visible = true;
            _previewPeekHost.BringToFront();
        }
        _peek = pane;
        if (pane == PeekPane.Preview) PlacePreviewPicture(); // the picture back in the column the peek shows
        area.ResumeLayout(true);
        _peekReturnFocus = returnTo;
        SetToggleIcons();
    }

    private void ClosePeek(bool restoreFocus = true)
    {
        if (!PeekOpen) return;
        var pane = _peek;
        _peek = PeekPane.None;
        var area = splitContainerMain.Panel2;
        area.SuspendLayout();
        if (pane == PeekPane.Settings)
        {
            _settingsPanel.Visible = ItemSettingsShown;
            _settingsPanel.Padding = new Padding(1, 0, 0, 0);
            _settingsPanel.Dock = DockStyle.Right;
            area.Controls.SetChildIndex(_settingsPanel, _settingsPanelIndex);
        }
        else
        {
            _previewPeekHost.Visible = false;
            splitContainer2.Panel1.Controls.Add(splitContainerPreview);
            PlacePreviewPicture();
        }
        area.ResumeLayout(true);
        SetToggleIcons();
        Control returnTo = _peekReturnFocus;
        _peekReturnFocus = null;
        if (restoreFocus && returnTo is { IsDisposed: false, CanFocus: true }) returnTo.Focus();
    }

    // The header icons: collapse when pinned, a pin in the peek.
    private void SetToggleIcons()
    {
        bool preview = _peek == PeekPane.Preview, settings = _peek == PeekPane.Settings;
        SetIcon(_previewToggle, preview ? "pin" : "chevron_left", preview ? PinGlyph : PointLeftGlyph);
        SetTip(_previewToggle, preview ? "PeekPinTip" : "PreviewToggleTip");
        SetIcon(_settingsToggle, settings ? "pin" : "panel_right_contract", settings ? PinGlyph : PointRightGlyph);
        SetTip(_settingsToggle, settings ? "PeekPinTip" : "ItemSettingsToggleTip");
        _settingsPanel.Invalidate();
    }

    // For the window a press went to: outside the open peek and its rail (true), inside (false), or not the main window's
    // or no peek open (null).
    private bool? PeekOutside(IntPtr window)
    {
        if (!PeekOpen) return null;
        Control target = Control.FromChildHandle(window);
        if (target == null || target.FindForm() != this) return null;
        Control surface = _peek == PeekPane.Settings ? _settingsPanel : _previewPeekHost;
        Control rail = _peek == PeekPane.Settings ? _settingsRail : _previewRail;
        return !Within(target, surface) && !Within(target, rail);
    }

    private static bool Within(Control control, Control root)
    {
        for (var c = control; c != null; c = c.Parent)
            if (c == root) return true;
        return false;
    }
}
