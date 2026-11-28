#nullable enable
using System;
using System.Windows.Forms;

namespace Axicultus.Captions;

/// <summary>
/// The rows the operator picks in the worship list (a047 design 2g.4, 2g.5): a left click, told once the double-click
/// time has passed without a double-click (a double-click goes live, and the caption tab's send must not delay it), or a
/// key that moved the selection. Not a pick: a right click (its menu), a key that left the selection where it was (Tab
/// into the list, a function key, Alt), a selection the app makes itself (the first row at the start, a list read again).
/// Its handlers run after the list's own, so the row is in the preview by then.
/// </summary>
internal sealed class WorshipListPicks : IDisposable
{
    private readonly ListView _list;
    private readonly Timer _click = new();
    private ListViewItem? _clicked, _beforeKey;
    private bool _keyDown, _inDoubleClick;
    private long _doubleClickedAt = long.MinValue / 2;

    internal WorshipListPicks(ListView list, int doubleClickTime)
    {
        _list = list;
        _click.Interval = Math.Max(1, doubleClickTime);
        _click.Tick += (_, _) =>
        {
            _click.Stop();
            Pick(_clicked);
        };
        list.MouseDown += OnMouseDown;
        list.MouseUp += OnMouseUp;
        list.DoubleClick += OnDoubleClick;
        list.KeyDown += OnKeyDown;
        list.KeyUp += OnKeyUp;
        list.LostFocus += OnLostFocus;
    }

    /// <summary>The row last picked (it may have left the list or the selection since: the reader checks).</summary>
    internal ListViewItem? Picked { get; private set; }

    private ListViewItem? Selected => Gf.GetSelectedIndex(_list) is int index and >= 0 ? _list.Items[index] : null;

    private void OnMouseDown(object? sender, MouseEventArgs e) => Pressed(e.Button, e.Clicks);
    private void OnLostFocus(object? sender, EventArgs e) => FocusLost();
    private void OnMouseUp(object? sender, MouseEventArgs e) => Released(e.Button);
    private void OnDoubleClick(object? sender, EventArgs e) => DoubleClicked();
    private void OnKeyDown(object? sender, KeyEventArgs e) => KeyPressed();
    private void OnKeyUp(object? sender, KeyEventArgs e) => KeyReleased(e.KeyData);

    internal void Released(MouseButtons button)
    {
        if (button != MouseButtons.Left) return;
        if (_inDoubleClick) { _inDoubleClick = false; return; } // (the release that ends a double-click)
        if (Environment.TickCount64 - _doubleClickedAt < _click.Interval) return; // (the same, if its second press was not seen)
        _clicked = Selected;
        _click.Stop();
        _click.Start();
    }

    // The second press of a double-click: the list tells DoubleClick only at its release, after its own handler, and a
    // slow double-click would let the first click's wait run out before that.
    internal void Pressed(MouseButtons button, int clicks)
    {
        if (button != MouseButtons.Left) return;
        _inDoubleClick = clicks >= 2; // (a single press clears it: a double-click whose release the list did not tell)
        if (_inDoubleClick) _click.Stop();
    }

    // A key released where the list does not see it (Alt+Tab, the Windows key) leaves no key half pressed.
    internal void FocusLost() => _keyDown = false;

    internal void DoubleClicked()
    {
        _click.Stop();
        _doubleClickedAt = Environment.TickCount64;
    }

    internal void KeyPressed()
    {
        if (_keyDown) return; // (a held key repeats: the row before its first press counts)
        _keyDown = true;
        _beforeKey = Selected;
    }

    // As HandleListViewKeyEvent: Delete, Ctrl+A and Ctrl+C are edits, not picks.
    internal void KeyReleased(Keys keyData)
    {
        if (!_keyDown) return; // (pressed elsewhere: Tab into the list, a shortcut)
        _keyDown = false;
        Keys key = keyData & Keys.KeyCode;
        if (key == Keys.Delete || keyData.HasFlag(Keys.Control) && key is Keys.A or Keys.C) return;
        if (Selected is { } now && !ReferenceEquals(now, _beforeKey))
        {
            _click.Stop(); // (a click just before is overtaken by the key)
            Pick(now);
        }
    }

    private void Pick(ListViewItem? row)
    {
        if (row is { ListView: not null, Selected: true }) Picked = row;
    }

    public void Dispose()
    {
        _list.MouseDown -= OnMouseDown;
        _list.LostFocus -= OnLostFocus;
        _list.MouseUp -= OnMouseUp;
        _list.DoubleClick -= OnDoubleClick;
        _list.KeyDown -= OnKeyDown;
        _list.KeyUp -= OnKeyUp;
        _click.Dispose();
    }
}
