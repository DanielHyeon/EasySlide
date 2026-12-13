using System;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace Axicultus;

/// <summary>
/// A tab control whose tabs are, in the new look, segments on a track (a087, as the WPF app's): the chosen tab a white
/// chip, the others plain words on the track. With Segmented off (high contrast, or the new look switched off) it is the
/// system's tab control, untouched. The tabs keep the system's places and sizes (GetTabRect), so the mouse and the
/// keyboard work as they did; only the drawing is its own (D24's owner-drawn tabs kept the raised frames, these do not).
/// </summary>
internal sealed class ModernTabControl : TabControl
{
    private const ControlStyles Painted = ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw;

    private bool _segmented;

    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal bool Segmented
    {
        get => _segmented;
        set
        {
            if (_segmented == value) return;
            _segmented = value;
            SetStyle(Painted, value);
            UpdateStyles();
            Invalidate();
        }
    }

    // A control that paints itself is not given its font (Control sends WM_SETFONT only without UserPaint), and the tabs
    // would be sized for the system font: the style is off while the base class hands the font over.
    protected override void OnHandleCreated(EventArgs e) => WithSystemPaint(() => base.OnHandleCreated(e));

    protected override void OnFontChanged(EventArgs e) => WithSystemPaint(() => base.OnFontChanged(e));

    private void WithSystemPaint(Action work)
    {
        if (!_segmented)
        {
            work();
            return;
        }
        SetStyle(ControlStyles.UserPaint, false);
        try { work(); }
        finally { SetStyle(ControlStyles.UserPaint, true); }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        if (!_segmented)
        {
            base.OnPaint(e);
            return;
        }
        var g = e.Graphics;
        g.Clear(Parent?.BackColor ?? SystemColors.Control);
        if (TabCount == 0) return;
        Rectangle track = GetTabRect(0);
        for (int i = 1; i < TabCount; i++) track = Rectangle.Union(track, GetTabRect(i));
        g.SmoothingMode = SmoothingMode.AntiAlias;
        int gap = LogicalToDeviceUnits(2);
        track.Inflate(Math.Min(gap, track.X), 0); // (the system keeps this much free beside the first tab, for its chosen tab's growth)
        using var border = new Pen(ModernUiPalette.Border);
        using (var shape = Rounded(track, LogicalToDeviceUnits(6)))
        using (var fill = new SolidBrush(ModernUiPalette.Hover))
        {
            g.FillPath(fill, shape);
            g.DrawPath(border, shape);
        }
        for (int i = 0; i < TabCount; i++)
        {
            Rectangle chip = Rectangle.Inflate(GetTabRect(i), 0, -gap); // (the tab's full width: the system sizes a tab tightly around its word)
            bool chosen = i == SelectedIndex;
            if (chosen)
            {
                using var shape = Rounded(chip, LogicalToDeviceUnits(4));
                using var fill = new SolidBrush(ModernUiPalette.Surface);
                g.FillPath(fill, shape);
                g.DrawPath(border, shape);
            }
            TextRenderer.DrawText(g, TabPages[i].Text, Font, chip, chosen ? ModernUiPalette.TextPrimary : ModernUiPalette.TextSecondary,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
            if (chosen && Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(g, Rectangle.Inflate(chip, -gap, -gap));
        }
    }

    private static GraphicsPath Rounded(Rectangle bounds, int radius)
    {
        int d = Math.Min(2 * radius, Math.Min(bounds.Width, bounds.Height) - 1);
        var area = new Rectangle(bounds.X, bounds.Y, bounds.Width - 1, bounds.Height - 1);
        var path = new GraphicsPath();
        if (d <= 0)
        {
            path.AddRectangle(area);
            return path;
        }
        path.AddArc(area.X, area.Y, d, d, 180, 90);
        path.AddArc(area.Right - d, area.Y, d, d, 270, 90);
        path.AddArc(area.Right - d, area.Bottom - d, d, d, 0, 90);
        path.AddArc(area.X, area.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }
}
