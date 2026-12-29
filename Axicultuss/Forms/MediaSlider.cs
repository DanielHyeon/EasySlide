using System;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace Axicultus;

/// <summary>
/// a140: the media page's playback bar and volume. Like RailButton it takes no keyboard focus, so the arrow keys and the media
/// keys go where they went (the system's TrackBar takes both). A press on the track jumps there, a press on the thumb holds it;
/// a press on the thumb without a move changes nothing.
/// </summary>
internal sealed class MediaSlider : Control
{
    private double _value, _maximum;
    private bool _held, _moved;
    private int _grip; // where the hand holds the thumb, from its middle

    /// <summary>The hand moved the thumb: at each place while it is held.</summary>
    internal event Action<double> Dragged;

    /// <summary>The hand let go of a thumb it had moved; once a drag.</summary>
    internal event Action<double> Released;

    public MediaSlider()
    {
        SetStyle(ControlStyles.Selectable, false);
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        TabStop = false;
        AccessibleRole = AccessibleRole.Slider;
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal Color FillColour { get; set; } = SystemColors.Highlight;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal double Maximum
    {
        get => _maximum;
        set
        {
            if (_maximum == value) return;
            _maximum = value;
            Invalidate();
        }
    }

    /// <summary>The thumb's place; while the hand holds it, the hand's (a set is left out then).</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal double Value
    {
        get => _value;
        set
        {
            if (_held || _value == value) return;
            _value = value;
            Invalidate();
        }
    }

    /// <summary>The hand's hold ends and nothing is asked for (another clip, the slider off).</summary>
    internal void CancelDrag() => _held = _moved = false;

    private int Thumb => LogicalToDeviceUnits(12);

    private int Track => Math.Max(1, Width - Thumb);

    private int ThumbMiddle => Thumb / 2 + (_maximum > 0 ? (int)Math.Round(Track * Math.Clamp(_value / _maximum, 0, 1)) : 0);

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left || _maximum <= 0) return;
        _held = true;
        _moved = false;
        _grip = Math.Abs(e.X - ThumbMiddle) <= Thumb / 2 ? e.X - ThumbMiddle : 0;
        if (_grip == 0 && e.X != ThumbMiddle) MoveTo(e.X);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_held && e.X - _grip != ThumbMiddle) MoveTo(e.X - _grip);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (e.Button != MouseButtons.Left) return;
        bool moved = _held && _moved;
        CancelDrag();
        if (moved) Released?.Invoke(_value);
    }

    // Another window took the mouse: the drag is off.
    protected override void OnMouseCaptureChanged(EventArgs e)
    {
        base.OnMouseCaptureChanged(e);
        if (!Capture) CancelDrag();
    }

    protected override void OnEnabledChanged(EventArgs e)
    {
        base.OnEnabledChanged(e);
        CancelDrag();
        Invalidate();
    }

    private void MoveTo(int middle)
    {
        double value = Math.Clamp((middle - Thumb / 2) / (double)Track, 0, 1) * _maximum;
        if (value == _value) return;
        _value = value;
        _moved = true;
        Invalidate();
        Dragged?.Invoke(value);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        int middle = ThumbMiddle, line = LogicalToDeviceUnits(4), top = (Height - line) / 2;
        bool on = Enabled && _maximum > 0;
        using var rest = new SolidBrush(SystemColors.ControlDark);
        using var fill = new SolidBrush(on ? FillColour : SystemColors.ControlDark);
        g.FillRectangle(rest, Thumb / 2, top, Track, line);
        if (!on) return; // (off: the line alone)
        g.FillRectangle(fill, Thumb / 2, top, middle - Thumb / 2, line);
        g.FillEllipse(fill, middle - Thumb / 2, (Height - Thumb) / 2, Thumb, Thumb);
    }

    protected override AccessibleObject CreateAccessibilityInstance() => new Readable(this);

    private sealed class Readable(MediaSlider owner) : ControlAccessibleObject(owner)
    {
        public override string Value => $"{owner.Value:0} / {owner.Maximum:0}";
    }
}
