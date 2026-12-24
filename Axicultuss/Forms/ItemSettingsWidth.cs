using System;
using System.Windows.Forms;

namespace Axicultus;

/// <summary>a118: the open item settings panel's width. The same rule and test table as the WPF app's.</summary>
internal static class ItemSettingsWidth
{
    /// <summary>The narrowest the operator can drag the panel to, in DIP (a121), as the WPF app's. (The tab row with its two send buttons needs 212.)</summary>
    internal const int Least = 260;

    /// <summary>The width wanted (0: never dragged, the default), never under the least; one over the default at most the room.</summary>
    internal static int Shown(int wanted, int normal, int least, int room) => 
        Math.Max(least, Math.Min(wanted > 0 ? wanted : normal, Math.Max(room, normal)));
}

/// <summary>
/// The panel's right edge: a Splitter whose drag can be cancelled. Splitter's own Esc works only with the keyboard focus, which
/// it cannot have. It also applies its last position on every release, so one with no drag is kept from it: after a cancel, and
/// a double click's (it comes after DoubleClick and put the old width back).
/// </summary>
internal sealed class SettingsGrip : Splitter
{
    private bool _dragging;

    /// <summary>The edge is held (and the mouse is still its own).</summary>
    internal bool Dragging => _dragging && Capture;

    /// <summary>SplitterMoved comes from a cancel: its position is not the operator's.</summary>
    internal bool Cancelling { get; private set; }

    /// <summary>Ends a drag without applying it, its line gone; false when none runs.</summary>
    internal bool CancelDrag()
    {
        if (!_dragging) return false;
        _dragging = false;
        Cancelling = true;
        try
        {
            OnSplitterMoving(new SplitterEventArgs(Left, Top, Left, Top)); // (the line at home: no new position to set)
            OnKeyDown(new KeyEventArgs(Keys.Escape)); // the Splitter's own cancel
        }
        finally { Cancelling = false; }
        return true;
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button == MouseButtons.Left) _dragging = e.Clicks == 1;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if ((e.Button & MouseButtons.Left) == 0) CancelDrag(); // (released where this window did not see it)
        base.OnMouseMove(e);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (!_dragging) return;
        _dragging = false; // (before the Splitter gives the mouse back)
        base.OnMouseUp(e);
    }

    protected override void OnMouseCaptureChanged(EventArgs e)
    {
        base.OnMouseCaptureChanged(e);
        if (!Capture) CancelDrag();
    }
}
