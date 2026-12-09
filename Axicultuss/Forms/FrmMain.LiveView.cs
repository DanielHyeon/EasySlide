using System;
using System.Collections.Generic;
using System.Data;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Axicultus.Localization;
using Axicultus.Module;
using Axicultus.SQLite;
using Axicultus.Util;

namespace Axicultus;

/// <summary>
/// The live view of the main window (a062, stage 1): the item settings panel at the right edge (the preview's Text, Set
/// and Info tabs, re-hosted), the collapsible preview column, the next-item strip under the live picture, the memo button
/// in the worship-order header and the unified search (Ctrl+K). a066: a collapsed panel leaves a rail with its state; the
/// rail opens it over the live area (peek, FrmMain.LiveView.Peek.cs); Ctrl+[ and Ctrl+] pin the preview and the panel.
/// </summary>
public partial class FrmMain
{
    private const string Reg_ItemSettingsShown = "ItemSettingsPanelShown", Reg_PreviewShown = "PreviewPaneShown", Reg_PreviewPairShown = "PreviewPairShown";
    private const string PointLeftGlyph = "«", PointRightGlyph = "»", PinGlyph = "•"; // when an icon cannot be drawn

    private Panel _settingsPanel, _settingsHeader, _settingsTabs, _settingsRail, _settingsRailLive, _settingsRailTitle;
    private Panel _previewRail, _previewRailTitle, _nextStrip, _nextText, _pvwPane, _pairGrip;
    private Label _settingsItemName, _liveBadge, _nextHead, _nextTitle, _pvwLabel, _pgmLabel;
    private Button _settingsToggle, _previewToggle, _nextSend, _previousSend, _railToOutput, _railToOutputMoveNext, _railToLive;
    private PictureBox _nextThumb;
    private ToolStripMenuItem Menu_ItemSettingsPanel, Menu_PreviewPane, Menu_SendPreviousItem;
    private ToolStripButton WL_ShowNotes;
    private ToolStripTextBox Main_UnifiedSearch;
    private ListBox _searchResults;
    private int _previewKeptWidth;
    private string _liveViewKey, _nextKey;
    private int _nextThumbAge;
    private bool _previewIsLive; // the preview item is the output's (the rail's live mark)
    private bool _worshipMode = true; // ModeEnableItems: the praise-book mode has no preview picture
    private int _previewBottomIndex;
    private bool _pairOpen; // the grip's "two lines": the preview picture beside the live one (saved; one line by default)
    private int? _gripFrom; // a drag on the grip: the screen Y since its last snap
    private readonly SendRepeatGuard _nextGuard = new(() => Environment.TickCount64), _previousGuard = new(() => Environment.TickCount64);

    internal bool ItemSettingsShown { get; private set; } = true;
    internal bool PreviewShown => !splitContainer2.Panel1Collapsed;

    private int RailWidth => LogicalToDeviceUnits(32);
    private int RailButtonSize => LogicalToDeviceUnits(28);
    private int SettingsWidth => Math.Max(LogicalToDeviceUnits(300), IndgroupBox1.Width + SystemInformation.VerticalScrollBarWidth + LogicalToDeviceUnits(16));
    // The width the right edge takes from the preview and output columns (SizeMainColumns): the pinned panel or its rail, and
    // the collapsed preview's rail. An open peek takes none (it lies over the live area).
    private int LiveViewSideWidth => (ItemSettingsShown ? _settingsPanel?.Width ?? 0 : _settingsRail?.Width ?? 0)
        + (_previewRail is { Visible: true } ? _previewRail.Width : 0);

    private Color LiveMarkColour => IsModernUiActive ? ModernUiPalette.LiveAccent : SystemColors.Highlight;
    private Color LiveTextColour => IsModernUiActive ? ModernUiPalette.LiveAccentText : SystemColors.ControlText;

    // From InitFormControls, before the saved splitters are applied: they are those of the final layout.
    private void BuildLiveView()
    {
        BuildItemSettingsPanel();
        BuildSettingsRail();
        BuildPreviewHeader();
        BuildPreviewRail();
        BuildNextStrip();
        BuildPreviewPair();
        BuildPeek();
        MoveNotesButton();
        BuildUnifiedSearch();
        AddLiveViewMenu();
        TimerFlasher.Tick += (_, _) => Guard("refresh the live view", RefreshLiveView);
        SetItemSettingsShown(RegUtil.GetRegValue("settings", Reg_ItemSettingsShown, 1) != 0);
        // After the first layout (a maximized window gets its splitters only then, Form1_Resize).
        Shown += (_, _) => Guard("restore the preview column", () => SetPreviewShown(RegUtil.GetRegValue("settings", Reg_PreviewShown, 1) != 0, refit: false));
    }

    private Button IconButton(string icon, string fallback, string tip, EventHandler click)
    {
        var button = new RailButton
        {
            AccessibleName = tip, TabStop = false, FlatStyle = FlatStyle.Flat, UseMnemonic = false,
            Size = new Size(RailWidth, RailButtonSize), ImageAlign = ContentAlignment.MiddleCenter,
        };
        button.FlatAppearance.BorderSize = 0;
        button.Click += click;
        toolTip1.SetToolTip(button, tip);
        SetIcon(button, icon, fallback);
        // As RegionSlideNavigation: drawn again for a new DPI or system colours (high contrast).
        button.DpiChangedAfterParent += (_, _) => SetIcon(button, ((string, string))button.Tag);
        button.SystemColorsChanged += (_, _) => SetIcon(button, ((string, string))button.Tag);
        return button;
    }

    // A 16 DIP Fluent icon (design D18) in the system's text colour; its glyph when the icon cannot be drawn.
    private static void SetIcon(Button button, (string Icon, string Fallback) icon) => SetIcon(button, icon.Icon, icon.Fallback);

    private static void SetIcon(Button button, string icon, string fallback)
    {
        button.Tag = (icon, fallback);
        button.Image = ModernIcons.Get(icon, ModernIconStyle.Regular, button.LogicalToDeviceUnits(16), SystemColors.ControlText);
        button.Text = button.Image == null ? fallback : "";
    }

    private void SetTip(Control control, string key)
    {
        string tip = UiText.Get(nameof(FrmMain), key);
        toolTip1.SetToolTip(control, tip);
        control.AccessibleName = tip;
    }

    // A text turned 90 degrees, read from the top, its end an ellipsis when it does not fit (the rails' titles).
    private void PaintRailText(Control area, Graphics g, string text, Color colour, Font font)
    {
        var bounds = area.ClientRectangle;
        using var format = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap, LineAlignment = StringAlignment.Center };
        g.TranslateTransform(bounds.Width, 0);
        g.RotateTransform(90);
        using var brush = new SolidBrush(colour);
        g.DrawString(text, font, brush, new RectangleF(LogicalToDeviceUnits(6), 0, bounds.Height - LogicalToDeviceUnits(12), bounds.Width), format);
        g.ResetTransform();
    }

    // A rail's title: a hand and a light back under the mouse (it opens the peek).
    private void MakeClickable(Control area, Action click)
    {
        area.Cursor = Cursors.Hand;
        area.MouseEnter += (_, _) => area.BackColor = SystemColors.ControlLight;
        area.MouseLeave += (_, _) => area.BackColor = Color.Empty;
        area.Click += (_, _) => Guard("open the collapsed panel", click);
    }

    // ---- the item settings panel ----

    private void BuildItemSettingsPanel()
    {
        int row = LogicalToDeviceUnits(30);
        _settingsPanel = new Panel { Name = "itemSettingsPanel", Dock = DockStyle.Right, Width = SettingsWidth, Padding = new Padding(1, 0, 0, 0) };
        _settingsPanel.Paint += (_, e) => PaintPanelEdge(_settingsPanel, e.Graphics, _peek == PeekPane.Settings, left: true);
        // Pinned: collapses the panel. In the peek: pins it.
        _settingsToggle = IconButton("panel_right_contract", PointRightGlyph, UiText.Get(nameof(FrmMain), "ItemSettingsToggleTip"),
            (_, _) => Guard("collapse or pin the item settings", () => SetItemSettingsShown(_peek == PeekPane.Settings)));
        _settingsToggle.Name = "itemSettingsToggle";
        _settingsToggle.Dock = DockStyle.Right;
        _settingsItemName = new Label { Dock = DockStyle.Fill, AutoEllipsis = true, UseMnemonic = false, TextAlign = ContentAlignment.MiddleLeft, Padding = new Padding(LogicalToDeviceUnits(6), 0, 0, 0) };
        _settingsHeader = new Panel { Dock = DockStyle.Top, Height = row };
        _settingsHeader.Controls.AddRange([_settingsItemName, _settingsToggle]);
        _liveBadge = new Label { Name = "liveBadge", Dock = DockStyle.Top, Height = LogicalToDeviceUnits(24), UseMnemonic = false, TextAlign = ContentAlignment.MiddleCenter };
        _liveBadge.Font = new Font(_liveBadge.Font, FontStyle.Bold);

        // The tabs as they were under the preview picture: same controls, one group (Text, Set, Info).
        _settingsTabs = new Panel { Dock = DockStyle.Top, Height = IndradioButtonText.Height };
        _settingsTabs.Controls.AddRange([IndradioButtonInfo, IndradioButtonFormat, IndradioButtonText]);
        // The slide list, the format and the info: the preview's top area moves as one (its own Resize handler too).
        panelPreviewTop.Dock = DockStyle.Fill;
        _settingsPanel.Controls.AddRange([panelPreviewTop, _settingsTabs, _liveBadge, _settingsHeader]);
        splitContainerMain.Panel2.Controls.Add(_settingsPanel);
        FitPreviewToolRow();
    }

    // A pinned panel: a line on its edge to the live area. A peek: a frame all round (it lies over the live area).
    private static void PaintPanelEdge(Control panel, Graphics g, bool peek, bool left)
    {
        if (peek)
            ControlPaint.DrawBorder(g, panel.ClientRectangle, SystemColors.ControlDarkDark, ButtonBorderStyle.Solid);
        else
        {
            int x = left ? 0 : panel.Width - 1;
            g.DrawLine(SystemPens.ControlDark, x, 0, x, panel.Height);
        }
    }

    // The collapsed panel's rail (a066): the open icon, the Text, Set and Info tabs (each opens the peek on its tab), the
    // live mark (a band on the left edge and the word, in a slot of its own so the title does not move) and the item title.
    private void BuildSettingsRail()
    {
        int stripe = LogicalToDeviceUnits(4), gap = LogicalToDeviceUnits(4);
        _settingsRail = new Panel { Name = "itemSettingsRail", Dock = DockStyle.Right, Width = RailWidth, Visible = false, Padding = new Padding(stripe, 0, 0, 0) };
        _settingsRail.Paint += (_, e) =>
        {
            if (!_previewIsLive)
            {
                e.Graphics.DrawLine(SystemPens.ControlDark, 0, 0, 0, _settingsRail.Height);
                return;
            }
            using var band = new SolidBrush(LiveMarkColour);
            e.Graphics.FillRectangle(band, 0, 0, stripe, _settingsRail.Height);
        };
        var open = IconButton("panel_right_expand", PointLeftGlyph, UiText.Get(nameof(FrmMain), "ItemSettingsPeekTip"),
            (_, _) => Guard("open the item settings", () => ToggleSettingsPeek(null)));
        open.Name = "itemSettingsRailOpen";
        open.Dock = DockStyle.Top;
        var tabs = new FlowLayoutPanel
        {
            Name = "itemSettingsRailTabs", Dock = DockStyle.Top, FlowDirection = FlowDirection.TopDown, WrapContents = false,
            Height = 3 * (RailButtonSize + gap), Padding = Padding.Empty,
        };
        foreach (var (tab, icon, name) in new[] { (IndradioButtonText, "slide_text", "Text"), (IndradioButtonFormat, "text_t", "Format"), (IndradioButtonInfo, "info", "Info") })
        {
            var button = IconButton(icon, tab.Text, tab.Text, (_, _) => Guard("open the item settings", () => ToggleSettingsPeek(tab)));
            button.Name = "itemSettingsRail" + name;
            button.Size = new Size(RailButtonSize, RailButtonSize);
            button.Margin = new Padding(0, gap / 2, 0, gap / 2);
            button.FlatAppearance.BorderSize = 1;
            button.FlatAppearance.BorderColor = SystemColors.ControlDark;
            tabs.Controls.Add(button);
        }
        _settingsRailLive = new Panel { Name = "itemSettingsRailLive", Dock = DockStyle.Top, Height = LogicalToDeviceUnits(52) };
        _settingsRailLive.Paint += (_, e) =>
        {
            if (_previewIsLive) PaintRailText(_settingsRailLive, e.Graphics, UiText.Get(nameof(FrmMain), "RailLive"), LiveTextColour, _liveBadge.Font);
        };
        _settingsRailTitle = new Panel { Name = "itemSettingsRailTitle", Dock = DockStyle.Fill };
        _settingsRailTitle.Paint += (_, e) => PaintRailText(_settingsRailTitle, e.Graphics, Gf.PreviewItem?.Title ?? "", ForeColor, Font);
        MakeClickable(_settingsRailTitle, () => ToggleSettingsPeek(null));
        toolTip1.SetToolTip(_settingsRailTitle, UiText.Get(nameof(FrmMain), "ItemSettingsPeekTip"));
        _settingsRail.Controls.AddRange([_settingsRailTitle, _settingsRailLive, tabs, open]);
        splitContainerMain.Panel2.Controls.Add(_settingsRail);
    }

    // What is left under the preview picture: the verse buttons and the slide buttons.
    private void FitPreviewToolRow() =>
        panel3.Width = panel3.Controls.Cast<Control>().Where(c => c != IndcbPreviewNotes).Sum(c => c.Width);

    // The preview column without its top area: the header above the picture, with the column's collapse button at its
    // left end (the column's least width counts it: HeaderMinimumWidth).
    private void BuildPreviewHeader()
    {
        splitContainerPreview.Panel2.Controls.Add(panel9); // the last: docked first, at the top
        // Pinned: collapses the column. In the peek: pins it.
        _previewToggle = IconButton("chevron_left", PointLeftGlyph, UiText.Get(nameof(FrmMain), "PreviewToggleTip"),
            (_, _) => Guard("collapse or pin the preview", () => SetPreviewShown(_peek == PeekPane.Preview)));
        _previewToggle.Name = "previewToggle";
        _previewToggle.Dock = DockStyle.Left;
        _previewToggle.Height = panel9.Height;
        panel9.Controls.Add(_previewToggle);
        panel9.Controls.SetChildIndex(PreviewPanelDisplayName, 0); // the title fills what the buttons leave
        // The title's column follows the title list itself (its row moved out of panelPreviewTop, whose Resize set it).
        PreviewPanelDisplayName.Resize += (_, _) => FitPreviewTitleColumn();
        FitPreviewTitleColumn();
        splitContainerPreview.Panel1Collapsed = true;
    }

    private void FitPreviewTitleColumn()
    {
        if (PreviewPanelDisplayName.Columns.Count > 0)
            PreviewPanelDisplayName.Columns[0].Width = Math.Max(0, PreviewPanelDisplayName.Width - 5); // as the output's title
    }

    // Pinned or collapsed (Ctrl+], the View menu, the header's icon, the peek's pin). Saved at close.
    internal void SetItemSettingsShown(bool shown)
    {
        ClosePeek();
        ItemSettingsShown = shown;
        KeepingPreviewWidth(() =>
        {
            splitContainerMain.Panel2.SuspendLayout();
            _settingsPanel.Visible = shown;
            _settingsRail.Visible = !shown;
            splitContainerMain.Panel2.ResumeLayout(true);
        });
        if (Menu_ItemSettingsPanel != null) Menu_ItemSettingsPanel.Checked = shown;
        if (!Visible) return; // (at the start ApplyModernUi does it, after the saved splitters)
        SizeMainColumns();
        FitOutputPicture();
    }

    // The preview column keeps its width when the right edge changes (the output column takes the change).
    private void KeepingPreviewWidth(Action change)
    {
        int kept = splitContainer2.SplitterDistance;
        change();
        if (!splitContainer2.Panel1Collapsed) SetDistance(splitContainer2, kept);
    }

    private static void SetDistance(SplitContainer split, int distance)
    {
        int most = split.Width - split.SplitterWidth - split.Panel2MinSize;
        if (most < split.Panel1MinSize) return; // too narrow for now: the split keeps its own
        distance = Math.Clamp(distance, split.Panel1MinSize, most);
        if (split.SplitterDistance != distance) split.SplitterDistance = distance;
    }

    // a066: a collapse or an expand gives the live picture the output column's new width (it was fitted at the start only):
    // the picture as ResizeSampleScreen fits it to the whole width, the live lyrics list keeping at least 180 DIP.
    private void FitOutputPicture()
    {
        var split = splitContainerOutput;
        if (split.Height <= 0 || panelOutputBottom.Width <= 0) return;
        int chrome = split.Panel2.Height - panelOutputBottom.Height; // the live tool row, the status row and the next strip
        int lyrics = FittedOutputLyricsHeight(split.Height, split.SplitterWidth, chrome, panelOutputBottom.Width, Gf.Monitors.Wide, LogicalToDeviceUnits(180));
        int most = split.Height - split.SplitterWidth - split.Panel2MinSize;
        if (most < split.Panel1MinSize) return;
        lyrics = Math.Clamp(lyrics, split.Panel1MinSize, most);
        if (split.SplitterDistance != lyrics) split.SplitterDistance = lyrics;
    }

    /// <summary>The live lyrics list's height that leaves the picture its full width: 90 % of the column (ResizeSampleScreen),
    /// 15 px under it, the other rows of the column (chrome) and the splitter; not under least.</summary>
    internal static int FittedOutputLyricsHeight(int height, int splitter, int chrome, int width, bool wide, int least) =>
        Math.Max(least, height - splitter - chrome - (Axicultus.Core.SlideAspectRatio.HeightForWidth(width * 18 / 20, wide) + 15));

    // ---- the collapsible preview column ----

    // The collapsed column's rail: the open icon and the title on top (they open the peek), the header's send buttons with
    // the header's pictures at the foot, 8 DIP and a line apart (a click that misses a send button opens nothing).
    private void BuildPreviewRail()
    {
        _previewRail = new Panel { Name = "previewRail", Dock = DockStyle.Left, Width = RailWidth, Visible = false };
        _previewRail.Paint += (_, e) => e.Graphics.DrawLine(SystemPens.ControlDark, _previewRail.Width - 1, 0, _previewRail.Width - 1, _previewRail.Height);
        var open = IconButton("chevron_right", PointRightGlyph, UiText.Get(nameof(FrmMain), "PreviewPeekTip"), (_, _) => Guard("open the preview", TogglePreviewPeek));
        open.Name = "previewExpand";
        open.Dock = DockStyle.Top;
        _previewRailTitle = new Panel { Name = "previewRailTitle", Dock = DockStyle.Fill };
        _previewRailTitle.Paint += (_, e) => PaintRailText(_previewRailTitle, e.Graphics,
            UiText.Get(nameof(FrmMain), "PreviewRailTitle") + " · " + (Gf.PreviewItem?.Title ?? ""), ForeColor, Font);
        MakeClickable(_previewRailTitle, TogglePreviewPeek);
        toolTip1.SetToolTip(_previewRailTitle, UiText.Get(nameof(FrmMain), "PreviewPeekTip"));
        var gap = new Panel { Name = "previewRailGap", Dock = DockStyle.Bottom, Height = LogicalToDeviceUnits(8) };
        gap.Paint += (_, e) => e.Graphics.DrawLine(SystemPens.ControlDark, LogicalToDeviceUnits(4), gap.Height / 2, gap.Width - LogicalToDeviceUnits(5), gap.Height / 2);
        var sends = new FlowLayoutPanel
        {
            Name = "previewRailSends", Dock = DockStyle.Bottom, FlowDirection = FlowDirection.TopDown, WrapContents = false,
            Height = 3 * (RailButtonSize + LogicalToDeviceUnits(4)), Padding = Padding.Empty,
        };
        // The header's buttons, same actions and pictures (imageListSys, then the new look's list): F8 (to the output),
        // F11 (to the output, next item), → (live). Their keys only in the tooltip (design D13, ShortcutTooltipTable).
        Button Send(Button header)
        {
            var send = new RailButton
            {
                Name = "previewRail" + header.Name, TabStop = false, FlatStyle = FlatStyle.Flat, Text = "", Size = new Size(RailButtonSize, RailButtonSize),
                ImageList = header.ImageList, ImageIndex = header.ImageIndex, ImageAlign = ContentAlignment.MiddleCenter,
                Margin = new Padding(LogicalToDeviceUnits(1), LogicalToDeviceUnits(2), 0, LogicalToDeviceUnits(2)),
                AccessibleName = toolTip1.GetToolTip(header) is { Length: > 0 } tip ? tip : header.Text,
            };
            send.FlatAppearance.BorderSize = 1;
            send.FlatAppearance.BorderColor = SystemColors.ControlDark;
            // The header's own Click: PerformClick does nothing while the header is hidden with its column (CanSelect).
            // Disabled with the header (ModeEnableItems: the praise-book mode sends nothing).
            send.Enabled = header.Enabled;
            header.EnabledChanged += (_, _) => send.Enabled = header.Enabled;
            send.Click += (_, _) => { if (header.Enabled) InvokeOnClick(header, EventArgs.Empty); };
            toolTip1.SetToolTip(send, send.AccessibleName);
            return send;
        }
        _railToOutput = Send(btnToOutput);
        _railToOutputMoveNext = Send(btnToOutputMoveNext);
        _railToLive = Send(btnToLive);
        sends.Controls.AddRange([_railToOutput, _railToOutputMoveNext, _railToLive]); // → the lowest
        _previewRail.Controls.AddRange([_previewRailTitle, gap, sends, open]);
        splitContainerMain.Panel2.Controls.Add(_previewRail);
    }

    // Pinned or collapsed (Ctrl+[, the View menu, the header's icon, the peek's pin). Saved at close. refit: false when the
    // saved state is restored at the start (the saved split between the live list and the picture is kept).
    internal void SetPreviewShown(bool shown, bool refit = true)
    {
        ClosePeek();
        if (shown == PreviewShown)
        {
            if (Menu_PreviewPane != null) Menu_PreviewPane.Checked = shown;
            return;
        }
        if (!shown) _previewKeptWidth = splitContainer2.SplitterDistance;
        splitContainerMain.Panel2.SuspendLayout();
        splitContainer2.Panel1Collapsed = !shown;
        _previewRail.Visible = !shown;
        SizeNextStrip();
        PlacePreviewPicture();
        splitContainerMain.Panel2.ResumeLayout(true);
        if (shown && _previewKeptWidth > 0) SetDistance(splitContainer2, _previewKeptWidth);
        Menu_PreviewPane.Checked = shown;
        SizeMainColumns();
        if (refit) FitOutputPicture();
    }

    // The preview's width the form saves at close: the one it had before it was collapsed.
    private int SavedPreviewWidth => PreviewShown || _previewKeptWidth <= 0 ? splitContainer2.SplitterDistance : _previewKeptWidth;

    private void SaveLiveViewState()
    {
        RegUtil.SaveRegValue("settings", Reg_ItemSettingsShown, ItemSettingsShown ? 1 : 0);
        RegUtil.SaveRegValue("settings", Reg_PreviewShown, PreviewShown ? 1 : 0);
        RegUtil.SaveRegValue("settings", Reg_PreviewPairShown, _pairOpen ? 1 : 0);
    }

    // ---- the next-item strip under the live picture ----

    private void BuildNextStrip()
    {
        int pad = LogicalToDeviceUnits(4), side = LogicalToDeviceUnits(6);
        _nextStrip = new Panel { Name = "nextStrip", Dock = DockStyle.Bottom, Padding = new Padding(side, pad, side, pad) };
        _nextStrip.Paint += (_, e) => e.Graphics.DrawLine(SystemPens.ControlDark, 0, 0, _nextStrip.Width, 0);
        _nextThumb = new PictureBox { Name = "nextThumb", Dock = DockStyle.Left, SizeMode = PictureBoxSizeMode.Zoom, BackColor = Color.Black };
        // Two lines: "Next · 2/5" (or "Live now · 2/5" in the live colour) over the title.
        _nextHead = new Label { Name = "nextHead", Dock = DockStyle.Top, AutoEllipsis = true, UseMnemonic = false, TextAlign = ContentAlignment.BottomLeft, Padding = new Padding(side, 0, 0, 0) };
        _nextTitle = new Label { Name = "nextTitle", Dock = DockStyle.Fill, AutoEllipsis = true, UseMnemonic = false, TextAlign = ContentAlignment.TopLeft, Padding = new Padding(side, 0, 0, 0) };
        _nextText = new Panel { Name = "nextText", Dock = DockStyle.Fill };
        _nextText.Controls.AddRange([_nextTitle, _nextHead]);
        _nextText.Resize += (_, _) => _nextHead.Height = _nextText.ClientSize.Height / 2;
        _nextSend = StripButton("nextSend", UiText.Get(nameof(FrmMain), "NextSendButton"));
        _nextSend.Click += (_, _) => Guard("send the next item", () => Menu_PreviewGoLiveNext_Click(_nextSend, EventArgs.Empty));
        _previousSend = StripButton("previousSend", UiText.Get(nameof(FrmMain), "PreviousSendButton"));
        _previousSend.Click += (_, _) => Guard("send the previous item", SendPreviousItem);
        _nextStrip.Controls.AddRange([_nextText, StripHost(_nextSend, DockStyle.Right), _nextThumb, StripHost(_previousSend, DockStyle.Left)]);
        SizeNextStrip();
        splitContainerOutput.Panel2.Controls.Add(_nextStrip);
        Disposed += (_, _) => _nextThumb.Image?.Dispose();
    }

    // The strip's buttons at the scale's button height (26 DIP), as wide as their text, in the middle of the strip (a066).
    private Button StripButton(string name, string text)
    {
        int height = LogicalToDeviceUnits(26);
        return new Button
        {
            Name = name, Text = text, UseMnemonic = false, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
            MinimumSize = new Size(0, height), MaximumSize = new Size(0, height),
        };
    }

    private static Panel StripHost(Button button, DockStyle dock)
    {
        var host = new Panel { Name = button.Name + "Host", Dock = dock };
        host.Controls.Add(button);
        host.Width = button.Width; // (sized by AutoSize once it has a parent: the host was 0 wide and hid it)
        host.Resize += (_, _) => button.Top = (host.ClientSize.Height - button.Height) / 2;
        button.SizeChanged += (_, _) => host.Width = button.Width;
        return host;
    }

    // 56 DIP, the thumbnail 16:9 of its height (hidden while the pair shows the preview picture itself).
    private void SizeNextStrip()
    {
        _nextStrip.Height = LogicalToDeviceUnits(56);
        _nextThumb.Width = (_nextStrip.Height - _nextStrip.Padding.Vertical) * 16 / 9;
    }

    // ---- the preview and live pictures side by side while the preview column is collapsed (a066, operator 2026-12-10) ----

    // With the preview column collapsed the bottom of the output column is "one line" (the strip, the live picture keeps the
    // room) or, dragged up on the grip over the strip, "two lines": as a video switcher's PVW/PGM pair, the preview's own
    // picture (panelPreviewBottom, moved here, drawn as in its column) in the left half labelled "Next (F11)", the live
    // picture in the right half labelled "Live output", over the strip. Only these two: the grip snaps, a double click toggles.
    private void BuildPreviewPair()
    {
        var area = splitContainerOutput.Panel2;
        _pairGrip = new Panel
        {
            Name = "previewPairGrip", Dock = DockStyle.Bottom, Height = LogicalToDeviceUnits(8), Cursor = Cursors.SizeNS, Visible = false,
            AccessibleRole = AccessibleRole.Grip, AccessibleName = UiText.Get(nameof(FrmMain), "PairGripTip"),
        };
        _pairGrip.Paint += (_, e) =>
        {
            int width = LogicalToDeviceUnits(32), x = (_pairGrip.Width - width) / 2, y = _pairGrip.Height / 2;
            e.Graphics.DrawLine(SystemPens.ControlDark, x, y - 1, x + width, y - 1);
            e.Graphics.DrawLine(SystemPens.ControlDark, x, y + 1, x + width, y + 1);
        };
        // The snap is on the move (12 DIP up opens, down closes); the release decides nothing (a drag may go on past a snap).
        _pairGrip.MouseDown += (_, e) =>
        {
            _gripFrom = null;
            if (e.Button != MouseButtons.Left) return;
            if (e.Clicks > 1) Guard("toggle the preview picture", () => SetPreviewPair(!_pairOpen));
            else _gripFrom = _pairGrip.PointToScreen(e.Location).Y;
        };
        _pairGrip.MouseMove += (_, e) =>
        {
            if (_gripFrom is not int from) return;
            int y = _pairGrip.PointToScreen(e.Location).Y, snap = LogicalToDeviceUnits(12);
            if (_pairOpen ? y < from + snap : y > from - snap) return;
            _gripFrom = y;
            Guard("toggle the preview picture", () => SetPreviewPair(!_pairOpen));
        };
        _pairGrip.MouseUp += (_, _) => _gripFrom = null;
        _pairGrip.MouseCaptureChanged += (_, _) => _gripFrom = null;
        toolTip1.SetToolTip(_pairGrip, _pairGrip.AccessibleName);
        _pvwLabel = PairLabel("previewPairLabel");
        _pgmLabel = PairLabel("outputPairLabel");
        _pgmLabel.Text = UiText.Get(nameof(FrmMain), "OutputPairLabel");
        _pgmLabel.Visible = false;
        _pvwPane = new Panel { Name = "previewPair", Dock = DockStyle.Left, Visible = false };
        _pvwPane.Controls.Add(_pvwLabel);
        area.Controls.AddRange([_pairGrip, _pvwPane, _pgmLabel]);
        area.Resize += (_, _) => _pvwPane.Width = area.ClientSize.Width / 2;
        _previewBottomIndex = splitContainerPreview.Panel2.Controls.GetChildIndex(panelPreviewBottom);
        RestorePreviewPair();
    }

    // The saved state (one line by default); laid out when the preview column is collapsed.
    private void RestorePreviewPair()
    {
        _pairOpen = RegUtil.GetRegValue("settings", Reg_PreviewPairShown, 0) != 0;
        PlacePreviewPicture();
    }

    private bool PairShown => !PreviewShown && _pairOpen && _worshipMode;

    /// <summary>The grip's two states with the preview collapsed: two lines (the pair) or one line (the strip). Saved at close.</summary>
    internal void SetPreviewPair(bool open)
    {
        if (open == _pairOpen) return;
        _pairOpen = open;
        PlacePreviewPicture();
        FitOutputPicture();
        _nextKey = null; // the strip's thumbnail drawn again when it shows
    }

    private Label PairLabel(string name) => new()
    {
        Name = name, Dock = DockStyle.Top, AutoSize = false, UseMnemonic = false, AutoEllipsis = true, TextAlign = ContentAlignment.MiddleLeft,
        Height = Font.Height + LogicalToDeviceUnits(6), Padding = new Padding(LogicalToDeviceUnits(6), 0, 0, 0),
    };

    // The preview's picture in the pair with two lines (and its peek not open: the peek shows the whole column, the pair's
    // half stays, empty, so the live picture does not move); in its column otherwise. The grip shows while the column is
    // collapsed: over the strip with one line, under the rows (the top of the two lines) with two.
    private void PlacePreviewPicture()
    {
        bool pair = PairShown;
        var area = splitContainerOutput.Panel2;
        area.SuspendLayout();
        // Docked in reverse z-order: the rows and the strip, the grip (over the strip, or under the rows with two lines), the
        // left half, the right half's label, the live picture. Each moved to the live picture's index in turn ends in that order.
        int at = area.Controls.GetChildIndex(panelOutputBottom);
        foreach (Control part in new Control[] { _pairGrip, _pvwPane, _pgmLabel, panelOutputBottom }) area.Controls.SetChildIndex(part, at);
        _pairGrip.Visible = !PreviewShown && _worshipMode;
        _pairGrip.Dock = pair ? DockStyle.Top : DockStyle.Bottom;
        _nextThumb.Visible = !pair;
        _pvwPane.Width = area.ClientSize.Width / 2;
        _pvwPane.Visible = _pgmLabel.Visible = pair;
        Control home = pair && _peek != PeekPane.Preview ? _pvwPane : splitContainerPreview.Panel2;
        if (panelPreviewBottom.Parent != home)
        {
            panelPreviewBottom.Parent = home;
            if (home == _pvwPane) panelPreviewBottom.BringToFront(); // filled under the label: docked last
            else home.Controls.SetChildIndex(panelPreviewBottom, _previewBottomIndex);
        }
        area.ResumeLayout(true);
    }

    // On the flasher's tick (600 ms): the panel's item and badge, the rails and the next strip follow the preview.
    private void RefreshLiveView()
    {
        if (MainFormClosing || _settingsPanel == null) return;
        SongSettings preview = Gf.PreviewItem, output = Gf.OutputItem;
        bool live = preview.ItemID != "" && IsOutputItem(preview, output);
        string key = $"{live}|{preview.Title}|{preview.Type}{preview.ItemID}|{preview.CurItemNo}|{preview.CurSlide}|{preview.Format.FormatString}|{WorshipListItems.Items.Count}|{IsModernUiActive}";
        // The picture may be drawn after the item changed (PowerPoint dumps): taken again every 5 ticks (3 s).
        if (++_nextThumbAge >= 5) _nextKey = null;
        if (key == _liveViewKey && _nextKey != null) return;
        _liveViewKey = key;
        _previewIsLive = live;
        _settingsItemName.Text = preview.Title;
        _liveBadge.Text = UiText.Get(nameof(FrmMain), live ? "LiveBadgeOn" : "LiveBadgeOff");
        _liveBadge.BackColor = live ? (IsModernUiActive ? ModernUiPalette.LiveAccent : SystemColors.Highlight) : SystemColors.Control;
        _liveBadge.ForeColor = live ? (IsModernUiActive ? ModernUiPalette.OnAccent : SystemColors.HighlightText) : SystemColors.GrayText;
        _previewRailTitle.Invalidate();
        _settingsRail.Invalidate(true);
        RefreshNextStrip(preview, live);
    }

    private void RefreshNextStrip(SongSettings preview, bool live)
    {
        string position = preview.Source == ItemSource.WorshipList && preview.CurItemNo > 0 ? $" · {preview.CurItemNo}/{WorshipListItems.Items.Count}" : "";
        // The preview item already live: F11 sends it again, the strip says so in the live colour.
        _nextHead.Text = UiText.Get(nameof(FrmMain), live ? "NowLiveLabel" : "NextLabel") + position;
        _nextHead.ForeColor = live ? LiveTextColour : IsModernUiActive ? ModernUiPalette.TextSecondary : SystemColors.ControlText;
        _nextHead.Font = live ? _liveBadge.Font : null;
        _nextTitle.Text = preview.Title;
        _nextSend.Text = UiText.Get(nameof(FrmMain), live ? "SendAgainButton" : "NextSendButton");
        _nextSend.Enabled = preview.ItemID != "";
        _pvwLabel.Text = UiText.Get(nameof(FrmMain), live ? "NowLiveLabel" : "PreviewPairLabel");
        _pvwLabel.ForeColor = _nextHead.ForeColor;
        _pvwLabel.Font = _nextHead.Font;
        _pgmLabel.ForeColor = IsModernUiActive ? ModernUiPalette.TextSecondary : SystemColors.ControlText;
        if (PairShown)
        {
            _nextKey = "pair"; // no thumbnail: the pair shows the preview picture itself (and the tick need not refresh)
            return;
        }
        // The thumbnail: the preview picture as it is drawn now (no new rendering; hidden with the column, it is still drawn).
        string key = $"{preview.Type}{preview.ItemID}|{preview.CurSlide}|{preview.Format.FormatString}|{PreviewScreen.Size}";
        if (key == _nextKey || PreviewScreen.Width < 2 || PreviewScreen.Height < 2 || !PreviewScreen.IsHandleCreated) return;
        _nextKey = key;
        _nextThumbAge = 0;
        var thumb = new Bitmap(PreviewScreen.Width, PreviewScreen.Height);
        PreviewScreen.DrawToBitmap(thumb, new Rectangle(Point.Empty, thumb.Size));
        var old = _nextThumb.Image;
        _nextThumb.Image = preview.ItemID == "" ? null : thumb;
        if (_nextThumb.Image == null) thumb.Dispose();
        old?.Dispose();
    }

    /// <summary>Shift+F11: the worship-order item before the live one, sent (as the live tool row's previous item button).</summary>
    internal void SendPreviousItem() => _previousGuard.Run(() =>
    {
        // Nothing before the first row (the move would send row 1 again from its first slide).
        if (Gf.OutputItem.CurItemNo <= 1 && Gf.OutputItem.Type != "G") return false;
        ManualMoveToItem(Gf.OutputItem, KeyDirection.PrevOne);
        FocusOutputArea();
        return true;
    });

    // ---- the memo button in the worship-order header ----

    private void MoveNotesButton()
    {
        WL_ShowNotes = new ToolStripButton
        {
            Name = "WL_ShowNotes", CheckOnClick = true, DisplayStyle = ToolStripItemDisplayStyle.Image,
            Image = imageListSys.Images[IndcbPreviewNotes.ImageIndex], Size = WL_Open.Size,
            ToolTipText = toolTip1.GetToolTip(IndcbPreviewNotes),
        };
        WL_ShowNotes.CheckedChanged += (_, _) =>
        {
            if (IndcbPreviewNotes.Checked == WL_ShowNotes.Checked) return;
            IndcbPreviewNotes.Checked = WL_ShowNotes.Checked; // the state the notes code reads
            SetNotesPreview(WL_ShowNotes.Checked);
            if (WL_ShowNotes.Checked && !PreviewShown) SetPreviewShown(true); // the notes show over the preview picture
        };
        IndcbPreviewNotes.CheckedChanged += (_, _) => WL_ShowNotes.Checked = IndcbPreviewNotes.Checked;
        IndcbPreviewNotes.Visible = false;
        toolStripWorshipList1.Items.Add(WL_ShowNotes);
        toolStripWorshipList1.Width += WL_ShowNotes.Width;
        panelWorshipList1.Width += WL_ShowNotes.Width;
    }

    // ---- the View menu ----

    private void AddLiveViewMenu()
    {
        // Ctrl+[ and Ctrl+] (a066): taken before a focused text box, where Windows makes Ctrl+[ an Esc character and a rich
        // text box sizes its font with them. They pin or collapse; the rails open the peek.
        Menu_ItemSettingsPanel = new ToolStripMenuItem(UiText.Get(nameof(FrmMain), "ItemSettingsMenu"))
        {
            Name = "Menu_ItemSettingsPanel", Checked = true, ShortcutKeys = Keys.Control | Keys.OemCloseBrackets, ShortcutKeyDisplayString = "Ctrl+]",
        };
        Menu_ItemSettingsPanel.Click += (_, _) => Guard("collapse or expand the item settings", () => SetItemSettingsShown(!ItemSettingsShown));
        Menu_PreviewPane = new ToolStripMenuItem(UiText.Get(nameof(FrmMain), "PreviewMenu"))
        {
            Name = "Menu_PreviewPane", Checked = true, ShortcutKeys = Keys.Control | Keys.OemOpenBrackets, ShortcutKeyDisplayString = "Ctrl+[",
        };
        Menu_PreviewPane.Click += (_, _) => Guard("collapse or expand the preview", () => SetPreviewShown(!PreviewShown));
        int at = Menu_MainView.DropDownItems.IndexOf(Menu_StatusBar) + 1;
        Menu_MainView.DropDownItems.Insert(at, Menu_PreviewPane);
        Menu_MainView.DropDownItems.Insert(at, Menu_ItemSettingsPanel);
        Menu_SendPreviousItem = new ToolStripMenuItem(UiText.Get(nameof(FrmMain), "SendPreviousItemMenu")) { Name = "Menu_SendPreviousItem", ShortcutKeys = Keys.Shift | Keys.F11 };
        Menu_SendPreviousItem.Click += (_, _) => Guard("send the previous item", SendPreviousItem);
        Menu_MainOutput.DropDownItems.Insert(Menu_MainOutput.DropDownItems.IndexOf(Menu_GoLiveWithPreview) + 1, Menu_SendPreviousItem);
    }

    // ---- the unified search (Ctrl+K) ----

    // Open: true when the row was picked or the item added (and picked).
    // PreviewOnly: opened into the preview, never sent from the search (a whole Bible chapter: the operator looks first).
    private sealed record SearchHit(string Text, Func<bool> Open, bool PreviewOnly = false)
    {
        public override string ToString() => Text;
    }

    private void BuildUnifiedSearch()
    {
        Main_UnifiedSearch = new ToolStripTextBox { Name = "Main_UnifiedSearch", AutoSize = false, Width = LogicalToDeviceUnits(240) };
        Main_UnifiedSearch.TextBox.PlaceholderText = UiText.Get(nameof(FrmMain), "UnifiedSearchPlaceholder");
        Main_UnifiedSearch.AccessibleName = Main_UnifiedSearch.TextBox.PlaceholderText;
        Main_UnifiedSearch.ToolTipText = Main_UnifiedSearch.TextBox.PlaceholderText;
        toolStripMain.Items.Insert(toolStripMain.Items.IndexOf(Main_Find), Main_UnifiedSearch);
        _searchResults = new ListBox { Name = "unifiedSearchResults", Visible = false, IntegralHeight = false, TabStop = false };
        Controls.Add(_searchResults);
        Main_UnifiedSearch.TextChanged += (_, _) => Guard("search", RunUnifiedSearch);
        Main_UnifiedSearch.KeyDown += UnifiedSearch_KeyDown;
        // Back in the box: the results again, for the list as it is now (they were hidden with the focus).
        Main_UnifiedSearch.GotFocus += (_, _) => Guard("search", () => { if (Main_UnifiedSearch.Text.Length > 0 && !_searchResults.Visible) RunUnifiedSearch(); });
        Main_UnifiedSearch.LostFocus += (_, _) => BeginInvoke(() =>
        {
            if (!_searchResults.Focused && !Main_UnifiedSearch.Focused) _searchResults.Visible = false;
        });
        _searchResults.MouseClick += (_, _) => Guard("open the search result", () => OpenSearchHit(ModifierKeys.HasFlag(Keys.Control)));
    }

    /// <summary>Ctrl+K opens the search, unless the keyboard is in a text being typed (it keeps the key). Esc closes an open
    /// peek (a066; the media hook leaves it alone then: GlobalShortcutRouter.InPeek).</summary>
    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == Keys.Escape && PeekOpen && !EscIsTheFocusedControls())
        {
            Guard("close the peek", () => ClosePeek());
            return true;
        }
        if (keyData == (Keys.Control | Keys.K) && Main_UnifiedSearch != null && !KeepsCtrlK())
        {
            OpenUnifiedSearch();
            return true;
        }
        // A held F11 / Shift+F11 sends once: the key's repeats are dropped (each press sends and moves on).
        if ((keyData & Keys.KeyCode) == Keys.F11 && SendRepeatGuard.IsAutoRepeat(msg)) return true;
        return base.ProcessCmdKey(ref msg, keyData);
    }

    [DllImport("user32.dll")]
    private static extern IntPtr GetFocus();

    // Esc that the focused control uses itself: the unified search (clears it), an open drop-down list (closes it).
    private bool EscIsTheFocusedControls() =>
        Control.FromChildHandle(GetFocus()) is var focused && (focused == Main_UnifiedSearch.TextBox || focused is ComboBox { DroppedDown: true });

    /// <summary>Whether Ctrl+K stays with the focused control: a text being typed (the search box itself excepted).</summary>
    internal bool KeepsCtrlK()
    {
        if (_globalShortcuts.TypingInCaptions()) return true; // the caption tab's direct input and its settings
        Control focused = Control.FromChildHandle(GetFocus());
        return focused != Main_UnifiedSearch.TextBox && IsTextEntry(focused);
    }

    /// <summary>A control that takes typed text: an editable text box, a number box, an editable combo box.</summary>
    internal static bool IsTextEntry(Control control) => control switch
    {
        TextBoxBase box => !box.ReadOnly || box.Parent is UpDownBase,
        UpDownBase => true,
        ComboBox combo => combo.DropDownStyle != ComboBoxStyle.DropDownList,
        _ => false,
    };

    internal void OpenUnifiedSearch()
    {
        Main_UnifiedSearch.Focus();
        Main_UnifiedSearch.SelectAll();
        if (Main_UnifiedSearch.Text.Length > 0) RunUnifiedSearch();
    }

    internal bool SearchResultsShown => _searchResults.Visible;

    internal IReadOnlyList<string> SearchResultTexts => _searchResults.Items.Cast<SearchHit>().Select(hit => hit.Text).ToList();

    private void UnifiedSearch_KeyDown(object sender, KeyEventArgs e)
    {
        switch (e.KeyCode)
        {
            case Keys.Escape:
                CloseUnifiedSearch();
                break;
            case Keys.Down or Keys.Up when _searchResults.Visible:
                int step = e.KeyCode == Keys.Down ? 1 : -1;
                _searchResults.SelectedIndex = Math.Clamp(_searchResults.SelectedIndex + step, 0, _searchResults.Items.Count - 1);
                break;
            case Keys.Enter when _searchResults.Visible:
                Guard("open the search result", () => OpenSearchHit(e.Control));
                break;
            default:
                return;
        }
        e.Handled = e.SuppressKeyPress = true;
    }

    private void CloseUnifiedSearch()
    {
        _searchResults.Visible = false;
        Main_UnifiedSearch.Text = "";
        WorshipListItems.Focus();
    }

    // Enter: the order row picked, or the song or verses added to the order after the selected row and picked.
    // Ctrl+Enter: the same, then sent live (as → in the preview header). A whole Bible chapter ("Ps 23"): in the preview
    // only with either key, not added nor sent (the operator steps through its slides, then sends with F11).
    internal void OpenSearchHit(bool send)
    {
        if (!_searchResults.Visible || _searchResults.SelectedItem is not SearchHit hit) return;
        _searchResults.Visible = false;
        Main_UnifiedSearch.Text = "";
        tabControlLists.SelectedTab = tabWorshipList;
        if (hit.Open() && send && !hit.PreviewOnly) PreviewItemToLive();
        // Not for a chapter in the preview: Enter's key-up in the worship list would load its selected row over it.
        else if (!hit.PreviewOnly) WorshipListItems.Focus();
    }

    private void RunUnifiedSearch()
    {
        string query = Main_UnifiedSearch.Text;
        var hits = new List<SearchHit>();
        if (UnifiedSearch.Key(query).Length > 0)
        {
            string order = UiText.Get(nameof(FrmMain), "SearchGroupOrder");
            for (int i = 0; i < WorshipListItems.Items.Count; i++)
            {
                int row = i;
                if (UnifiedSearch.RowMatches(query, WorshipListItems.Items[i].Text))
                    hits.Add(new($"{order} · {i + 1}. {WorshipListItems.Items[i].Text}", () => PickWorshipRow(row)));
            }
            hits.AddRange(FindSongHits(query));
            if (FindBibleHit(query) is { } verses) hits.Add(verses);
        }
        _searchResults.BeginUpdate();
        _searchResults.Items.Clear();
        _searchResults.Items.AddRange([.. hits]);
        if (hits.Count > 0) _searchResults.SelectedIndex = 0;
        _searchResults.EndUpdate();
        PlaceSearchResults(hits.Count);
    }

    private void PlaceSearchResults(int count)
    {
        if (count == 0)
        {
            _searchResults.Visible = false;
            return;
        }
        Rectangle box = Main_UnifiedSearch.Bounds;
        Point at = PointToClient(toolStripMain.PointToScreen(new Point(box.Left, box.Bottom)));
        int width = Math.Max(box.Width, LogicalToDeviceUnits(360));
        int height = Math.Min(count, 14) * _searchResults.ItemHeight + LogicalToDeviceUnits(4);
        _searchResults.SetBounds(Math.Min(at.X, Math.Max(0, ClientSize.Width - width)), at.Y, width, height);
        _searchResults.Visible = true;
        _searchResults.BringToFront();
    }

    private bool PickWorshipRow(int row)
    {
        if (row >= WorshipListItems.Items.Count) return false;
        SelectWorshipListItem(row, 1);
        WorshipListItems.EnsureVisible(row);
        return true;
    }

    // Songs of the folders in use, best first (UnifiedSearch.SongRank), at most 15.
    private IEnumerable<SearchHit> FindSongHits(string query)
    {
        string key = UnifiedSearch.Key(query);
        string like = "%" + key.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_") + "%";
        int number = int.TryParse(key, out int n) ? n : -1;
        using DataTable songs = DbController.GetDataTable(Gf.Paths.MainDbConnection,
            "select SONGID, TITLE_1, FOLDERNO, SONG_NUMBER, substr(LYRICS, 1, 300) as LYRICS from SONG where FOLDERNO > 0 and " +
            "(replace(TITLE_1, ' ', '') like @q escape '\\' or replace(substr(LYRICS, 1, 300), ' ', '') like @q escape '\\' or SONG_NUMBER = @n)",
            ("@q", like), ("@n", number));
        if (songs == null) return [];
        string group = UiText.Get(nameof(FrmMain), "SearchGroupSong");
        return songs.Rows.Cast<DataRow>()
            .Where(song => DataUtil.GetDataInt(song, "FolderNo") is int folder && folder < Gf.Folders.Length && Gf.Folders[folder].Use > 0)
            .Select(song => (Song: song, Rank: UnifiedSearch.SongRank(query, DataUtil.GetDataString(song, "Title_1"),
                DataUtil.GetDataString(song, "LYRICS"), DataUtil.GetDataInt(song, "SONG_NUMBER"))))
            .Where(s => s.Rank >= 0)
            .OrderBy(s => s.Rank).ThenBy(s => DataUtil.GetDataString(s.Song, "Title_1"), StringComparer.CurrentCulture)
            .Take(15)
            .Select(s =>
            {
                DataRow song = s.Song;
                int songNumber = DataUtil.GetDataInt(song, "SONG_NUMBER");
                string title = DataUtil.GetDataString(song, "Title_1") + (songNumber > 0 ? $" ({songNumber})" : "");
                return new SearchHit($"{group} · {title}", () => AddSongToWorshipList(DataUtil.GetDataString(song, "SONGID")));
            })
            .ToList();
    }

    // As a double click in the praise book list: after the selected row, saved, picked.
    private bool AddSongToWorshipList(string id)
    {
        using DataTable rows = DbController.GetDataTable(Gf.Paths.MainDbConnection, "select * from SONG where SONGID = @id", ("@id", id));
        if (rows is not { Rows.Count: > 0 }) return false;
        DataRow song = rows.Rows[0];
        int index = GetWorshipListNextSelectedLoc();
        Gf.TotalMusicFiles = -1;
        WorshipListItems.Items.Insert(index, CreateWorshipSongRow(song, "D" + DataUtil.GetDataString(song, "SONGID")));
        var saved = SaveWorshipList(PreloadPowerpoint: false);
        SetWorshipPraiseListColWidth();
        SelectWorshipListItem(index, 1);
        WorshipListItems.EnsureVisible(index);
        UpdateOutputCurItemNo();
        ShowStatusBarSummary();
        if (!saved) ReportErrorNotice(UiText.Get(nameof(FrmMain), "SongAddedListNotSaved"));
        return true;
    }

    // A reference in the open Bible: through the Bible tab's own lookup (book, then "3:16-18" in its lookup box). The lookup
    // previews the selected verses (HB_SelectedPassagesChanged: LoadItem pages them as an order's Bible item); verses are
    // then added to the order, a whole chapter stays in the preview only.
    private SearchHit FindBibleHit(string query)
    {
        if (BookLookup.Items.Count < 66 || Gf.BibleVersions.Count < 1) return null;
        var books = BookLookup.Items.Cast<object>().Take(66).Select(book => book.ToString()).ToList();
        if (UnifiedSearch.ParseBibleReference(query, books) is not var (book, reference)) return null;
        bool chapter = UnifiedSearch.IsChapterOnly(reference);
        return new SearchHit($"{UiText.Get(nameof(FrmMain), "SearchGroupBible")} · {books[book - 1]} {reference}", () =>
        {
            if (BookLookup.SelectedIndex != book - 1) BookLookup.SelectedIndex = book - 1;
            BibleText.SelectionLength = 0; // the lookup selects the verses only when it finds them: nothing older is added
            BibleUserLookup.Text = reference;
            BibleUserLookup_ShowVerses();
            if (chapter) return BibleText.SelectionLength > 0 && Gf.PreviewItem is { Type: "B", Source: ItemSource.HolyBible };
            if (!AddFromHolyBible(GetWorshipListNextSelectedLoc())) return false;
            if (Gf.GetSelectedIndex(WorshipListItems) is int row and >= 0) WorshipListItems.EnsureVisible(row);
            return true;
        }, PreviewOnly: chapter);
    }
}
