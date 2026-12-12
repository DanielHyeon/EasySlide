using System;
using System.Drawing;
using System.Windows.Forms;
using Axicultus.Localization;
using Axicultus.Util;

namespace Axicultus;

/// <summary>
/// a079: the live tab's big picture hidden and shown by one button in the live item's title band, over the list: it stays
/// under the mouse whatever the picture does. Hidden, the picture's half of splitContainerOutput is collapsed (its splitter
/// too) and the button and status rows stand under the live list, which takes the height. The picture goes on being drawn
/// unseen; nothing that goes out is taken from it.
/// </summary>
public partial class FrmMain
{
    private const string Reg_LivePictureShown = "LivePictureShown";
    private const int LeastLyricsHeight = 25, MostLyricsHeight = 1500; // (ApplySplitterValues reads a saved height within these)
    private Button _livePictureButton;
    private Button _livePictureStripButton; // a080: the same in the button row right over the picture (stays when it is hidden)

    // The column's height the live list's height (SplitterDistance, kept by the collapsed container) was set at.
    private int _lyricsHiddenAt;

    internal bool LivePictureShown => !splitContainerOutput.Panel2Collapsed;

    // From BuildLiveView: before the saved splitters, which the collapsed container keeps as they are.
    private void BuildLivePictureButton()
    {
        // (takes no keyboard: it stays where it was)
        _livePictureButton = new RailButton
        {
            Name = "livePictureButton", Dock = DockStyle.Right, TabStop = false, UseMnemonic = false, FlatStyle = FlatStyle.Flat,
            TextImageRelation = TextImageRelation.Overlay, ImageAlign = ContentAlignment.MiddleLeft, TextAlign = ContentAlignment.MiddleRight, // (the arrow clear of the icon)
        };
        _livePictureButton.FlatAppearance.BorderSize = 0; // (as the band's icons)
        _livePictureButton.Click += (_, _) => Guard("hide or show the live picture", () => ShowLivePicture(!LivePictureShown));
        _livePictureButton.DpiChangedAfterParent += (_, _) => DrawLivePictureButton();
        _livePictureButton.SystemColorsChanged += (_, _) => DrawLivePictureButton();
        panel10.Controls.Add(_livePictureButton);
        PlaceLivePictureButton();
        _livePictureStripButton = new RailButton
        {
            Name = "livePictureStripButton", Dock = DockStyle.Right, TabStop = false, UseMnemonic = false, FlatStyle = FlatStyle.Flat,
            AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, TextImageRelation = TextImageRelation.ImageBeforeText,
        };
        _livePictureStripButton.FlatAppearance.BorderSize = 0;
        _livePictureStripButton.Click += (_, _) => Guard("hide or show the live picture", () => ShowLivePicture(!LivePictureShown));
        _livePictureStripButton.DpiChangedAfterParent += (_, _) => DrawLivePictureButton();
        panel2.Controls.Add(_livePictureStripButton); // (last: docked first, at the right edge)
        OutputPanelDisplayName.Resize += (_, _) => OutputPanelDisplayName.Columns[0].Width = OutputPanelDisplayName.Width - 5; // (the title ends in an ellipsis where the list does)
        Shown += (_, _) => // (hidden at the start: the saved height is for the column as it starts)
        {
            _lyricsHiddenAt = splitContainerOutput.Height;
            KeepOutputRows();
        };
        if (RegUtil.GetRegValue("settings", Reg_LivePictureShown, 1) == 0) ShowLivePicture(false);
        DrawLivePictureButton();
    }

    // Left of the band's icons (docked after them), the title after it in what is left.
    private void PlaceLivePictureButton()
    {
        panel10.Controls.SetChildIndex(_livePictureButton, 0);
        panel10.Controls.SetChildIndex(OutputPanelDisplayName, 0);
    }

    // A picture and a fold's mark (open, closed); what a press does is its tooltip and name.
    private void DrawLivePictureButton()
    {
        bool modern = IsModernUiActive; // (the band's tint and the icon's colour change together: high contrast)
        _livePictureButton.BackColor = modern ? ModernUiPalette.LiveTint : SystemColors.Control;
        _livePictureButton.FlatAppearance.MouseOverBackColor = _livePictureButton.FlatAppearance.MouseDownBackColor = modern ? ModernUiPalette.SurfaceAlt : SystemColors.ControlLight;
        _livePictureButton.Width = LogicalToDeviceUnits(40);
        _livePictureButton.Padding = new Padding(LogicalToDeviceUnits(3), 0, LogicalToDeviceUnits(1), 0);
        _livePictureButton.Image = ModernIcons.Get("image", ModernIconStyle.Regular, LogicalToDeviceUnits(16), SystemColors.ControlText);
        _livePictureButton.Text = LivePictureShown ? "▾" : "▸";
        SetTip(_livePictureButton, LivePictureShown ? "LivePictureHide" : "LivePictureShow");
        if (_livePictureStripButton == null) return;
        // a080: an icon alone, what a press does: the area at the bottom folded or opened
        _livePictureStripButton.Image = ModernIcons.Get(LivePictureShown ? "panel_bottom_contract" : "panel_bottom_expand", ModernIconStyle.Regular, LogicalToDeviceUnits(16), SystemColors.ControlText);
        _livePictureStripButton.FlatAppearance.MouseOverBackColor = _livePictureStripButton.FlatAppearance.MouseDownBackColor = _livePictureButton.FlatAppearance.MouseOverBackColor;
        SetTip(_livePictureStripButton, LivePictureShown ? "LivePictureHide" : "LivePictureShow");
    }

    /// <summary>The big live picture shown or hidden, at once (saved at close). The front screen and the keyboard are not touched.</summary>
    internal void ShowLivePicture(bool shown)
    {
        if (shown == LivePictureShown) return;
        var split = splitContainerOutput;
        bool keyboardInList = flowLayoutOutputLyrics.ContainsFocus;
        Control inRows = Control.FromChildHandle(GetFocus()) is { } focused && (Within(focused, panel2) || Within(focused, panel8)) ? focused : null;
        int lyrics = LyricsHeightShown(), set = -1;
        split.SuspendLayout();
        try
        {
            if (shown)
            {
                split.Panel2Collapsed = false;
                PlaceLiveRows(split.Panel2, DockStyle.Top, panel8, panel2);
                int most = split.Height - split.SplitterWidth - split.Panel2MinSize;
                if (most >= split.Panel1MinSize) split.SplitterDistance = set = Math.Clamp(lyrics, split.Panel1MinSize, most);
            }
            else
            {
                _lyricsHiddenAt = split.Height;
                KeepOutputRows();
                PlaceLiveRows(split.Panel1, DockStyle.Bottom, panel2, panel8);
                split.Panel2Collapsed = true;
            }
        }
        finally { split.ResumeLayout(true); }
        // The layout scales the distance by the container's own ratio, floored: 113 of 1096 came back 112, one less a press.
        if (set >= 0 && split.SplitterDistance != set) split.SplitterDistance = set;
        inRows?.Focus(); // (a moved row loses the keyboard)
        DrawLivePictureButton();
        if (shown) FitOutputPictureIfPending(); // (a fit asked for while it was hidden)
        // the live line or slide in view in the list's new height
        flowLayoutOutputLyrics.ShowSelected(takeFocus: keyboardInList);
        if (flowLayoutOutputPowerPoint is { Visible: true, SelectedSlide: > 0 and var slide } && slide <= flowLayoutOutputPowerPoint.Controls.Count)
            flowLayoutOutputPowerPoint.ScrollControlIntoView(flowLayoutOutputPowerPoint.SlideAt(slide - 1));
    }

    // The button and status rows docked in a half of the live column (the later one is docked first, at its edge).
    private static void PlaceLiveRows(SplitterPanel half, DockStyle edge, Panel inner, Panel outer)
    {
        foreach (var row in new[] { inner, outer })
        {
            row.Dock = edge;
            half.Controls.Add(row);
            half.Controls.SetChildIndex(row, half.Controls.Count - 1);
        }
    }

    // The live column is about to be hidden, or its picture: the sizes a fit is worked out from meanwhile.
    private void KeepOutputRows() =>
        _outputRowsWhenHidden = (panel2.Height + panel8.Height, splitContainerOutput.Width - splitContainerOutput.Panel1.ClientSize.Width);

    // The live list's height with the picture shown: as it was when hidden, in step with the column's height since.
    private int LyricsHeightShown() => LivePictureShown ? splitContainerOutput.SplitterDistance
        : LyricsHeightAt(splitContainerOutput.SplitterDistance, _lyricsHiddenAt, splitContainerOutput.Height);

    internal static int LyricsHeightAt(int lyrics, int columnThen, int column) =>
        columnThen <= 0 || column <= 0 || column == columnThen ? lyrics : (int)Math.Round((double)lyrics * column / columnThen);
}
