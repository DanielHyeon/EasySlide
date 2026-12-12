#nullable enable
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Windows.Forms;
using Sw = System.Windows;
using SwControls = System.Windows.Controls;
using SwPrimitives = System.Windows.Controls.Primitives;

namespace Axicultus;

/// <summary>
/// a082: the live header's output buttons (camera, black screen, clear, show) on the caption strip's line, on both tabs (the
/// caption tab hides the header). The strip is WPF and they are WinForms: the strip shows stand-ins that press them (their
/// click handlers do all) and show whether they are on; the header's own are hidden meanwhile.
/// </summary>
public partial class FrmMain
{
    private SwControls.StackPanel? _stripOutputRow;
    private readonly List<(CheckBox Box, SwPrimitives.ToggleButton Stand, string Icon)> _stripOutputButtons = [];

    // With PlaceAtemRow: on the strip while there is one, else the header's own shown again.
    private void PlaceOutputButtons()
    {
        var strip = _captionStripHost != null ? _captionConsole?.Strip : null;
        var row = _stripOutputRow ??= OutputButtonRow();
        if (row.Parent is SwControls.ContentControl old && old.Content == row) old.Content = null;
        if (strip != null) strip.Output = row;
        foreach (var (box, _, _) in _stripOutputButtons) box.Visible = strip == null;
        SyncStripOutputButtons();
    }

    private SwControls.StackPanel OutputButtonRow()
    {
        var row = new SwControls.StackPanel { Orientation = SwControls.Orientation.Horizontal, VerticalAlignment = Sw.VerticalAlignment.Center };
        foreach (var (box, icon) in new[] { ((CheckBox)_liveCameraButton!, "video"), (cbOutputBlack, "desktop"), (cbOutputClear, "closed_caption_off"), (cbGoLive, "live") })
        {
            if (box == null) continue;
            string tip = toolTip1.GetToolTip(box);
            var stand = new SwPrimitives.ToggleButton { Name = box.Name, ToolTip = tip };
            stand.SetResourceReference(Sw.FrameworkElement.StyleProperty, "StripToggle"); // (the strip's)
            Sw.Automation.AutomationProperties.SetName(stand, tip);
            stand.Click += (_, _) => Guard($"press {box.Name} on the caption strip", () => { InvokeOnClick(box, EventArgs.Empty); SyncStripOutputButtons(); });
            if (box.ContextMenuStrip is { } menu) // (the camera's: choose the camera)
                stand.MouseRightButtonUp += (_, e) => { e.Handled = true; menu.Show(Cursor.Position); };
            row.Children.Add(stand);
            _stripOutputButtons.Add((box, stand, icon));
        }
        return row;
    }

    // From SyncLiveCameraUi (the live indicators' refresh) and each press: on, off or not to be pressed now, as the header's.
    private void SyncStripOutputButtons()
    {
        foreach (var (box, stand, icon) in _stripOutputButtons)
        {
            if (stand.IsChecked != box.Checked) stand.IsChecked = box.Checked; // (a click toggles it by itself first)
            if (!Equals(stand.Tag, box.Checked)) // (the state its icon is drawn for)
            {
                stand.Tag = box.Checked;
                stand.Content = new SwControls.Image { Source = StripIcon(icon, box.Checked), Width = 16, Height = 16 };
            }
            if (stand.IsEnabled != box.Enabled) stand.IsEnabled = box.Enabled;
        }
    }

    private readonly Dictionary<(string, bool), Sw.Media.ImageSource> _stripIcons = [];

    // The header's icons of the new look: filled in the live colour while on.
    private Sw.Media.ImageSource StripIcon(string name, bool on)
    {
        if (_stripIcons.TryGetValue((name, on), out var made)) return made;
        using var bitmap = ModernIcons.Get(name, on ? ModernIconStyle.Filled : ModernIconStyle.Regular, LogicalToDeviceUnits(16),
            on ? ModernUiPalette.LiveAccent : ModernUiPalette.TextPrimary);
        using var png = new MemoryStream();
        bitmap.Save(png, ImageFormat.Png);
        png.Position = 0;
        var source = Sw.Media.Imaging.BitmapFrame.Create(png, Sw.Media.Imaging.BitmapCreateOptions.None, Sw.Media.Imaging.BitmapCacheOption.OnLoad);
        return _stripIcons[(name, on)] = source;
    }
}
