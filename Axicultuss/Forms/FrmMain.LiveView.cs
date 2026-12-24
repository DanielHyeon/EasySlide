using System;
using System.Collections.Generic;
using System.Data;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Axicultus.Interop;
using Axicultus.Localization;
using Axicultus.Core;
using Axicultus.Module;
using Axicultus.SQLite;
using Axicultus.Util;
using Axicultus.Licensing;

namespace Axicultus;

/// <summary>
/// The live view of the main window (a062, stage 1): the item settings panel between the worship list and the live column
/// (a079; the preview's Text, Set and Info tabs, re-hosted), the next-item strip at its foot (under the output column while it is folded), the memo button in the worship-order header and
/// the unified search (Ctrl+K). a066: a collapsed panel leaves a rail with its state; the rail opens it over the live area
/// (peek, FrmMain.LiveView.Peek.cs); Ctrl+] pins the panel. a073 (stage 2): no preview column. Its Designer controls stay,
/// hidden in the collapsed splitContainer2.Panel1: the preview item is still drawn on PreviewScreen (the strip's picture),
/// its buttons and verse buttons hold the handlers and the state the menus, the strip and the keys use.
/// </summary>
public partial class FrmMain
{
    // (PreviewPaneShown, the stage 1 column's state, is no longer read; its value is left as it was.)
    private const string Reg_ItemSettingsShown = "ItemSettingsPanelShown";
    private const string Reg_ItemSettingsWidth = "ItemSettingsPanelWidth"; // DIP; 0: never dragged (a118)
    private const string PointLeftGlyph = "«", PointRightGlyph = "»", PinGlyph = "•"; // when an icon cannot be drawn

    private Panel _settingsPanel, _settingsHeader, _settingsTabs, _settingsRail, _settingsRailLive, _settingsRailTitle;
    private Panel _nextStrip, _nextRow, _nextText;
    private Label _settingsItemName, _liveBadge, _nextHead, _nextTitle, _nextPosition;
    private Button _settingsToggle, _settingsEdit, _nextSend, _previousSend;
    private PictureBox _nextThumb;
    private ToolStripMenuItem Menu_ItemSettingsPanel, Menu_SendPreviousItem;
    private Button _copySend, _showSend;
    private ToolStripButton WL_ShowNotes;
    private ToolStripTextBox Main_UnifiedSearch;
    private ListBox _searchResults;
    private string _liveViewKey, _nextKey;
    private string _stripTriesOf; // the strip picture (its key) that could not be drawn, and how often (a078)
    private int _stripTries;
    private int _nextThumbAge;
    private bool _stripSoft; // the large picture is the slides row's small one enlarged: drawn on its own once the row is filled (a079)
    private string _stripShown; // the slide (its key) whose picture the strip shows, null for none (a079)
    private DateTime _stripFileTime; // a PowerPoint item: the exported picture's file as it was read
    private readonly System.Windows.Forms.Timer _stripSoon = new(); // the strip right after another preview slide (a079)
    private int _stripSoonLeft;
    private bool _previewIsLive; // the preview item is the output's (the rail's live mark)
    private bool _fitOutputWhenShown; // FitOutputPicture asked for while the caption tab hid the output column (a076) or the picture was hidden (a079)
    private bool _worshipMode = true; // ModeEnableItems: the praise-book mode has no preview picture
    private readonly SendRepeatGuard _nextGuard = new(() => Environment.TickCount64), _previousGuard = new(() => Environment.TickCount64);

    internal bool ItemSettingsShown { get; private set; } = true;

    private int RailWidth => LogicalToDeviceUnits(32);
    private int RailButtonSize => LogicalToDeviceUnits(28);
    private int RailButtonWidth => RailWidth - LogicalToDeviceUnits(RailStripe) - 1; // (between the band and the line at the right)
    private int SettingsWidth => Math.Max(LogicalToDeviceUnits(300), IndgroupBox1.Width + SystemInformation.VerticalScrollBarWidth + LogicalToDeviceUnits(16));
    // The width taken left of the output column (SizeMainColumns): the pinned panel or its rail. An open peek
    // takes none (it lies over the live area). Open: its least width (a118), not the one dragged to: the window's MinimumSize
    // only ever goes up.
    private int LiveViewSideWidth => ItemSettingsShown ? SettingsWidth + _settingsGrip.Width : _settingsRail.Width;

    private SettingsGrip _settingsGrip; // the open panel's right edge (a118)
    private int _settingsWanted; // the width the operator dragged the panel to, in pixels; 0: never dragged

    private int LiveColumnLeast => splitContainer2.SplitterWidth + Math.Max(CaptionColumnMinimumWidth, HeaderMinimumWidth(panel10)); // (as ApplyHeaderMinimumWidths)
    // From the live side's width only, never the panel's own: that is what this works out.
    private int SettingsShownWidth => ItemSettingsWidth.Shown(_settingsWanted, SettingsWidth, splitContainerMain.Panel2.ClientSize.Width - _settingsGrip.Width - LiveColumnLeast);

    private Color LiveMarkColour => IsModernUiActive ? ModernUiPalette.LiveAccent : SystemColors.Highlight;
    private Color LiveTextColour => IsModernUiActive ? ModernUiPalette.LiveAccentText : SystemColors.ControlText;

    // From InitFormControls, before the saved splitters are applied: they are those of the final layout.
    private void BuildLiveView()
    {
        BuildItemSettingsPanel();
        BuildSettingsRail();
        HidePreviewColumn();
        BuildNextStrip();
        BuildNextSlides();
        StartSlidesAhead();
        BuildPeek();
        MoveNotesButton();
        BuildUnifiedSearch();
        AddLiveViewMenu();
        BuildMainLook(); // (after all that adds to the View menu: a087 moves its items)
        BuildLivePictureButton();
        TimerFlasher.Tick += (_, _) => Guard("refresh the live view", RefreshLiveView);
        SetItemSettingsShown(RegUtil.GetRegValue("settings", Reg_ItemSettingsShown, 1) != 0);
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

    private static void SetIcon(Button button, string icon, string fallback, int dip = 16)
    {
        button.Tag = (icon, fallback);
        // (white on the filled next-send button, a087: StyleNextSend)
        bool filled = button.BackColor.ToArgb() == ModernUiPalette.PreviewAccent.ToArgb();
        button.Image = ModernIcons.Get(icon, ModernIconStyle.Regular, button.LogicalToDeviceUnits(dip), filled ? ModernUiPalette.OnAccent : SystemColors.ControlText);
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
        _settingsPanel = new Panel { Name = "itemSettingsPanel", Dock = DockStyle.Left, Width = SettingsWidth, Padding = new Padding(0, 0, 1, 0) };
        _settingsPanel.Paint += (_, e) => PaintPanelEdge(_settingsPanel, e.Graphics, _peek == PeekPane.Settings);
        // Pinned: collapses the panel. In the peek: pins it. At the left end (a079), where the rail's own icon stands when it is
        // collapsed: a second click without moving the mouse brings the panel back.
        _settingsToggle = IconButton("panel_left_contract", PointLeftGlyph, UiText.Get(nameof(FrmMain), "ItemSettingsToggleTip"),
            (_, _) => Guard("collapse or pin the item settings", () => SetItemSettingsShown(_peek == PeekPane.Settings)));
        _settingsToggle.Name = "itemSettingsToggle";
        _settingsToggle.Bounds = new Rectangle(LogicalToDeviceUnits(RailStripe), 0, RailButtonWidth, RailButtonSize);
        // a073 D4: edits the preview item, as a double-click on the preview picture did (a Bible passage chosen again).
        _settingsEdit = IconButton("edit", "\u270E", UiText.Get(nameof(FrmMain), "EditItemTip"),
            (_, _) => Guard("edit the preview item", () => PreviewScreen_DoubleClick(_settingsEdit, EventArgs.Empty)));
        _settingsEdit.Name = "itemSettingsEdit";
        _settingsEdit.Dock = DockStyle.Right;
        _settingsItemName = new Label { Dock = DockStyle.Fill, AutoEllipsis = true, UseMnemonic = false, TextAlign = ContentAlignment.MiddleLeft, Padding = new Padding(LogicalToDeviceUnits(6), 0, 0, 0) };
        _settingsHeader = new Panel { Dock = DockStyle.Top, Height = row, Padding = new Padding(_settingsToggle.Right, 0, 0, 0) };
        _settingsHeader.Controls.AddRange([_settingsItemName, _settingsEdit, _settingsToggle]);
        _liveBadge = new Label { Name = "liveBadge", Dock = DockStyle.Top, Height = LogicalToDeviceUnits(24), UseMnemonic = false, TextAlign = ContentAlignment.MiddleCenter };
        _liveBadge.Font = new Font(_liveBadge.Font, FontStyle.Bold);

        // The tabs as they were under the preview picture: same controls, one group (Text, Set, Info).
        _settingsTabs = new Panel { Dock = DockStyle.Top, Height = IndradioButtonText.Height };
        _settingsTabs.Controls.AddRange([IndradioButtonInfo, IndradioButtonFormat, IndradioButtonText]);
        // The slide list, the format and the info: the preview's top area moves as one (its own Resize handler too).
        panelPreviewTop.Dock = DockStyle.Fill;
        _settingsPanel.Controls.AddRange([panelPreviewTop, _settingsTabs, _liveBadge, _settingsHeader]);
        splitContainerMain.Panel2.Controls.Add(_settingsPanel);
        BuildSettingsGrip();
        // (Tab goes as the columns stand: the worship list, this panel, the live column)
        (_settingsPanel.TabIndex, splitContainer2.TabIndex) = (0, 1);
    }

    // a118: the open panel's right edge, dragged to widen it. A line while dragging, the width on release: every new width
    // makes all of a PowerPoint item's thumbnails again.
    private void BuildSettingsGrip()
    {
        _settingsWanted = LogicalToDeviceUnits(RegUtil.GetRegValue("settings", Reg_ItemSettingsWidth, 0));
        _settingsGrip = new SettingsGrip { Name = "itemSettingsGrip", Dock = DockStyle.Left, Width = LogicalToDeviceUnits(4), AccessibleRole = AccessibleRole.Grip };
        SetTip(_settingsGrip, "ItemSettingsGripTip");
        HookSettingsGrip();
        splitContainerMain.Panel2.Controls.Add(_settingsGrip);
        splitContainerMain.Panel2.Resize += (_, _) => Guard("fit the item settings panel", FitSettingsPanel);
    }

    private void HookSettingsGrip()
    {
        _settingsGrip.SplitterMoved += (_, _) =>
        {
            // (raised for a press without a drag too: the width wanted stays, though a narrow window shows less of it)
            if (_settingsGrip.SplitPosition == SettingsShownWidth) return;
            // The Splitter's own position: a message handled before this event may have fitted the panel to the old width.
            if (!_settingsGrip.Cancelling) _settingsWanted = _settingsGrip.SplitPosition;
            FitSettingsPanel();
        };
        _settingsGrip.DoubleClick += (_, _) => Guard("the item settings panel's default width", () =>
        {
            _settingsWanted = 0;
            FitSettingsPanel();
        });
    }

    // The open panel at the width wanted, as far as the live column leaves room for it.
    private void FitSettingsPanel()
    {
        if (!ItemSettingsShown || WindowState == FormWindowState.Minimized) return;
        _settingsGrip.MinSize = SettingsWidth;
        _settingsGrip.MinExtra = Math.Max(0, LiveColumnLeast - _settingsRail.Width); // (Splitter counts the hidden rail as taken)
        _settingsPanel.Width = SettingsShownWidth;
    }

    // Docked from the back: the rail, the panel, its grip, then the live column that fills the rest. Set again each time they
    // show (as KeepNextStripOrder).
    private void KeepSettingsOrder()
    {
        var area = splitContainerMain.Panel2;
        foreach (Control part in new Control[] { _settingsGrip, _settingsPanel, _settingsRail })
            area.Controls.SetChildIndex(part, area.Controls.Count - 1);
    }

    // A pinned panel: a line on its edge to the live area. A peek: a frame all round (it lies over the live area).
    private static void PaintPanelEdge(Control panel, Graphics g, bool peek)
    {
        if (peek)
            ControlPaint.DrawBorder(g, panel.ClientRectangle, SystemColors.ControlDarkDark, ButtonBorderStyle.Solid);
        else
            g.DrawLine(SystemPens.ControlDark, panel.Width - 1, 0, panel.Width - 1, panel.Height);
    }

    private const int RailStripe = 4; // DIP: the live band at the rail's left edge

    // The collapsed panel's rail (a066), between the worship list and the live column (a079): the icon that brings the panel
    // back, the Text, Set and Info tabs (each opens the peek on its tab), the live mark (a band on the left edge and the word,
    // in a slot of its own so the title does not move) and the item title (the peek too).
    private void BuildSettingsRail()
    {
        int stripe = LogicalToDeviceUnits(RailStripe), gap = LogicalToDeviceUnits(4);
        _settingsRail = new Panel { Name = "itemSettingsRail", Dock = DockStyle.Left, Width = RailWidth, Visible = false, Padding = new Padding(stripe, 0, 1, 0) };
        _settingsRail.Paint += (_, e) =>
        {
            e.Graphics.DrawLine(SystemPens.ControlDark, _settingsRail.Width - 1, 0, _settingsRail.Width - 1, _settingsRail.Height); // (as the open panel's)
            if (!_previewIsLive) return;
            using var band = new SolidBrush(LiveMarkColour);
            e.Graphics.FillRectangle(band, 0, 0, stripe, _settingsRail.Height);
        };
        var open = IconButton("panel_left_expand", PointRightGlyph, UiText.Get(nameof(FrmMain), "ItemSettingsExpandTip"),
            (_, _) => Guard("expand the item settings", () => SetItemSettingsShown(true)));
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
            button.Size = new Size(RailButtonWidth, RailButtonSize);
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

    // a073: the preview column collapsed for good (the output column takes its width). The picture keeps a size of its own
    // in the hidden column: the next strip's picture is taken from it (RefreshNextStrip) and a hidden control is not laid out.
    private void HidePreviewColumn()
    {
        splitContainer2.Panel1Collapsed = true;
        // Not docked: the hidden column's own split would size it (its picture area is a few pixels high there).
        panelPreviewBottom.Dock = DockStyle.None;
        panelPreviewBottom.Size = new Size(LogicalToDeviceUnits(320), LogicalToDeviceUnits(200));
        ResizePreviewBottomPanel();
    }

    // Pinned or collapsed (Ctrl+], the View menu, the header's icon, the peek's pin). Saved at close.
    internal void SetItemSettingsShown(bool shown)
    {
        ClosePeek();
        int picture = OutputHolder.Height; // (the size before a fold)
        if (!shown && ItemSettingsShown && Visible) _lyricsBeforeFold = PictureInView() ? (splitContainerOutput.SplitterDistance, splitContainerOutput.Height) : null; // a080
        ItemSettingsShown = shown;
        splitContainerMain.Panel2.SuspendLayout();
        if (shown) _settingsPanel.Visible = true;
        _settingsRail.Visible = !shown;
        PlaceNextStrip(); // (while both places are visible: a hidden panel gives the keyboard away)
        _settingsPanel.Visible = _settingsGrip.Visible = shown;
        KeepSettingsOrder();
        FitSettingsPanel();
        splitContainerMain.Panel2.ResumeLayout(true);
        if (Menu_ItemSettingsPanel != null) Menu_ItemSettingsPanel.Checked = shown;
        if (!Visible) return; // (at the start ApplyModernUi does it, after the saved splitters)
        SizeMainColumns();
        if (shown && !RestoreLyricsBeforeFold()) FitOutputPicture();
        else if (!shown) KeepOutputPicture(picture); // a080
    }

    private bool PictureInView() => !(CaptionTabShown && !splitContainerOutput.Visible) && LivePictureShown;

    // a080: the live list's height before a fold (and the column's height then), given back when the panel opens again
    // (operator 2026-12-12: a refit there did not bring back the size before the fold). None when the picture was hidden or
    // the caption tab hid the column: the open panel refits then.
    private (int Lyrics, int Column)? _lyricsBeforeFold;

    private bool RestoreLyricsBeforeFold()
    {
        var before = _lyricsBeforeFold;
        _lyricsBeforeFold = null;
        var split = splitContainerOutput;
        if (before is not var (lyrics, column) || !PictureInView() || split.Height <= 0) return false;
        int most = split.Height - split.SplitterWidth - split.Panel2MinSize;
        if (most < split.Panel1MinSize) return false;
        split.SplitterDistance = Math.Clamp(LyricsHeightAt(lyrics, column, split.Height), split.Panel1MinSize, most);
        return true;
    }

    // a080: a fold keeps the live picture's size (it grew into the wider column before, operator 2026-12-12): the picture's
    // half gets just its height (ResizeSampleScreen fits it to the smaller of 90 % of the width and the height less 15), the
    // live list takes the rest.
    private void KeepOutputPicture(int picture)
    {
        var split = splitContainerOutput;
        if (!PictureInView() || picture <= 0 || split.Height <= 0) return;
        int chrome = OutputRowsHeight;
        int most = split.Height - split.SplitterWidth - split.Panel2MinSize;
        if (most < split.Panel1MinSize) return;
        int lyrics = Math.Clamp(split.Height - split.SplitterWidth - (chrome + picture + 15), split.Panel1MinSize, most);
        if (split.SplitterDistance != lyrics) split.SplitterDistance = lyrics;
    }

    // a066: a collapse or an expand gives the live picture the output column's new width (it was fitted at the start only):
    // the picture as ResizeSampleScreen fits it to the whole width, the live lyrics list keeping at least 180 DIP.
    // The fit FitOutputPicture left for the output column once the caption tab no longer hides it (a076).
    private void FitOutputPictureIfPending()
    {
        if (!_fitOutputWhenShown) return;
        _fitOutputWhenShown = false;
        FitOutputPicture();
    }

    // The live tool row and the status row over the picture (the next slides and strip are under the column). Their own heights:
    // a picture squeezed away leaves its half lower than the two.
    private int OutputRowsHeight => panel2.Height + panel8.Height;

    private void FitOutputPicture()
    {
        // a076: the column hidden behind the caption tab (the next slides' rows changed there) is fitted when it shows again;
        // a079: so is the hidden picture.
        if (CaptionTabShown && !splitContainerOutput.Visible || !LivePictureShown)
        {
            _fitOutputWhenShown = true;
            return;
        }
        var split = splitContainerOutput;
        if (split.Height <= 0 || panelOutputBottom.Width <= 0) return;
        if (FittedOutputLyrics(OutputRowsHeight, panelOutputBottom.Width) is int lyrics && split.SplitterDistance != lyrics)
            split.SplitterDistance = lyrics;
    }

    // The live lyrics list's fitted height at the column's size, given its other rows (chrome) and the picture row's width;
    // null when the column is too short for it.
    private int? FittedOutputLyrics(int chrome, int width)
    {
        var split = splitContainerOutput;
        int lyrics = FittedOutputLyricsHeight(split.Height, split.SplitterWidth, chrome, width, Gf.Monitors.Wide, LogicalToDeviceUnits(180));
        int most = split.Height - split.SplitterWidth - split.Panel2MinSize;
        return most < split.Panel1MinSize ? null : Math.Clamp(lyrics, split.Panel1MinSize, most);
    }

    // The live column's other rows and its picture row's inset when the caption tab hid it (ShowCaptionColumn) or the picture
    // was hidden (ShowLivePicture): fixed sizes that need no layout of the hidden column.
    private (int Chrome, int Inset)? _outputRowsWhenHidden;

    // The live lyrics height to save: a fit left for the live tab (a076) or the hidden picture (a079) as it will be made,
    // computed from the hidden column's size and the rows it had when shown; nothing is shown for it. Else the height with the
    // picture shown, also while it is hidden.
    private int OutputLyricsToSave() => Math.Clamp(
        _fitOutputWhenShown && (!splitContainerOutput.Visible || !LivePictureShown) && splitContainerOutput.Height > 0 && _outputRowsWhenHidden is var (chrome, inset)
            && FittedOutputLyrics(chrome, splitContainerOutput.Width - inset) is int lyrics
            ? lyrics : LyricsHeightShown(), LeastLyricsHeight, MostLyricsHeight);

    /// <summary>The live lyrics list's height that leaves the picture its full width: 90 % of the column (ResizeSampleScreen),
    /// 15 px under it, the other rows of the column (chrome) and the splitter; not under least.</summary>
    internal static int FittedOutputLyricsHeight(int height, int splitter, int chrome, int width, bool wide, int least) =>
        Math.Max(least, height - splitter - chrome - (Axicultus.Core.SlideAspectRatio.HeightForWidth(width * 18 / 20, wide) + 15));

    private int SettingsWidthToSave => (int)Math.Round(_settingsWanted * 96.0 / DeviceDpi); // (DIP: the width wanted, not a narrow window's)

    private void SaveLiveViewState()
    {
        RegUtil.SaveRegValue("settings", Reg_ItemSettingsShown, ItemSettingsShown ? 1 : 0);
        RegUtil.SaveRegValue("settings", Reg_ItemSettingsWidth, SettingsWidthToSave);
        RegUtil.SaveRegValue("settings", Reg_NextSlideRows, _nextSlideRows);
        RegUtil.SaveRegValue("settings", Reg_SlidesRowShown, _slidesRowOn ? 1 : 0);
        RegUtil.SaveRegValue("settings", Reg_LivePictureShown, LivePictureShown ? 1 : 0);
    }

    // ---- the next-item strip: at the foot of the open item settings panel, else under the live column (a079) ----

    private void BuildNextStrip()
    {
        int pad = LogicalToDeviceUnits(4), side = LogicalToDeviceUnits(6);
        _nextStrip = new Panel { Name = "nextStrip", Dock = DockStyle.Bottom, TabIndex = 1000 }; // (the last in either column)
        _nextRow = new Panel { Name = "nextRow", Dock = DockStyle.Bottom };
        _nextStrip.Paint += (_, e) => e.Graphics.DrawLine(SystemPens.ControlDark, 0, 0, _nextStrip.Width, 0);
        _nextThumb = new PictureBox { Name = "nextThumb", Dock = DockStyle.Left, SizeMode = PictureBoxSizeMode.Zoom }; // (no picture yet, or none: the strip's own background)
        // Two lines: "Next · 2/5" (or "Live now · 2/5" in the live colour) over the title.
        _nextHead = new Label { Name = "nextHead", Dock = DockStyle.Top, AutoEllipsis = true, UseMnemonic = false, TextAlign = ContentAlignment.BottomLeft, Padding = new Padding(side, 0, 0, 0) };
        _nextTitle = new Label { Name = "nextTitle", AutoEllipsis = true, UseMnemonic = false, TextAlign = ContentAlignment.TopLeft, Padding = new Padding(side, 0, 0, 0) };
        // a073 D7: the preview slide's position right after the title (the kind and status in the title's tooltip).
        _nextPosition = new Label { Name = "nextPosition", AutoSize = true, UseMnemonic = false, Padding = new Padding(side, 0, 0, 0) };
        var titleRow = new Panel { Name = "nextTitleRow", Dock = DockStyle.Fill };
        titleRow.Controls.AddRange([_nextTitle, _nextPosition]);
        titleRow.Resize += (_, _) => PlaceNextTitle();
        _nextText = new Panel { Name = "nextText", Dock = DockStyle.Fill };
        _nextText.Controls.AddRange([titleRow, _nextHead]);
        _nextText.Resize += (_, _) => _nextHead.Height = _nextText.ClientSize.Height / 2;
        _nextSend = SendButton("nextSend", "NextSendButton", "next", "▸");
        _nextSend.FlatAppearance.BorderSize = LogicalToDeviceUnits(2);
        _nextSend.FlatAppearance.BorderColor = IsModernUiActive ? ModernUiPalette.PreviewAccent : SystemColors.Highlight;
        // a080: Copy to Output and move next, the show not started (operator 2026-12-12; Go Live, Move Next stays on F11).
        _nextSend.Click += (_, _) => Guard("send the next item", () => btnToOutputMoveNext_Click(_nextSend, EventArgs.Empty));
        _previousSend = SendButton("previousSend", "PreviousSendButton", "previous", "◂");
        _previousSend.Click += (_, _) => Guard("send the previous item", SendPreviousItem);
        // a081: the other two ways to send as icons beside them, always shown (they were under a \u25BE; operator 2026-12-12).
        _copySend = SendButton("copySend", "CopyToOutputButton", "arrow_enter", "\u2192");
        _copySend.Click += (_, _) => Guard("copy the preview item to the output", () => btnToOutput_Click(_copySend, EventArgs.Empty));
        _showSend = SendButton("showSend", "StartShowButton", "live", "\u25B6");
        _showSend.Click += (_, _) => Guard("copy the preview item and start the show", () => btnToLive_Click(_showSend, EventArgs.Empty));
        foreach (var (strip, old) in new[] { (_copySend, btnToOutput), (_showSend, btnToLive) })
        {
            strip.Enabled = old.Enabled; // (as the Output menu's items: the old buttons know worship mode)
            old.EnabledChanged += (_, _) => strip.Enabled = old.Enabled;
        }
        // a079, from the left (docked in reverse): previous, next, copy, start the show, the picture, the words. Wider between
        // previous and next than anywhere else: a near miss must not send the wrong item.
        int gap = LogicalToDeviceUnits(4);
        _nextRow.Controls.AddRange([_nextText, _nextThumb, StripHost(_showSend, LogicalToDeviceUnits(8)), StripHost(_copySend, gap), StripHost(_nextSend, gap), StripHost(_previousSend, LogicalToDeviceUnits(12))]);
        _nextStrip.Resize += (_, _) => _nextStrip.Invalidate(); // (the line on its edge)
        _nextStrip.Controls.Add(_nextRow);
        // a073 D3: under the whole output column, so it shows under the caption tab (F2) as well.
        splitContainer2.Panel2.Controls.Add(_nextStrip);
        KeepNextStripOrder();
        SizeNextStrip();
        _settingsPanel.Resize += (_, _) => SizeNextStrip();
        _stripSoon.Tick += (_, _) =>
        {
            if (IdleWork.InputWaiting()) return; // (WM_TIMER: after the keys and clicks that wait)
            _stripSoon.Stop();
            Guard("refresh the next strip", RefreshLiveView);
            // Then the flasher's tick, at once for a drawing that failed: its tries are for what passes in a second or two.
            if (_nextKey != null || _stripTries > 0 || MainFormClosing || --_stripSoonLeft <= 0) return;
            _stripSoon.Interval = 50; // not drawn yet (the slides row or PowerPoint draws it)
            _stripSoon.Start();
        };
        Disposed += (_, _) =>
        {
            _stripSoon.Dispose();
            _nextThumb.Image?.Dispose();
        };
    }

    // a079: another preview slide or item: the strip follows as soon as the thread is free, not at the flasher's next tick.
    private void RefreshStripSoon()
    {
        if (_nextStrip == null || MainFormClosing) return;
        _stripSoonLeft = 40;
        _stripSoon.Stop();
        _stripSoon.Interval = 1;
        _stripSoon.Start();
    }

    // a079: one strip in two places. The item settings panel open: at its foot, a large picture over the row. Folded: the row
    // alone under the live column, with a small picture. The row begins at the rail's width in the open panel, so the send
    // buttons stay where they are when the panel folds: a press there must not send another item.
    private void PlaceNextStrip()
    {
        bool open = ItemSettingsShown;
        Control home = open ? _settingsPanel : splitContainer2.Panel2;
        if (_nextStrip.Parent != home)
        {
            Control keyboard = _nextStrip.ContainsFocus ? Control.FromChildHandle(GetFocus()) : null;
            home.Controls.Add(_nextStrip);
            home.Controls.SetChildIndex(_nextStrip, home.Controls.Count - 1); // (docked first: at the edge)
            // a088: Copy to Output and Start the show stand at the right end of the open panel's tab row (operator 2026-12-13);
            // folded, in the row after next (docked from the back: the last added stands at the edge).
            foreach (Control host in new[] { _copySend.Parent, _showSend.Parent })
            {
                (open ? _settingsTabs : _nextRow).Controls.Add(host);
                host.Dock = open ? DockStyle.Right : DockStyle.Left;
            }
            if (!open)
            {
                _nextRow.Controls.SetChildIndex(_showSend.Parent, 1);
                _nextRow.Controls.SetChildIndex(_copySend.Parent, 2);
            }
            (open ? _nextStrip : _nextRow).Controls.Add(_nextThumb);
            _nextThumb.Dock = open ? DockStyle.None : DockStyle.Left;
            if (!open) _nextRow.Controls.SetChildIndex(_nextThumb, 1); // (after the buttons, before the words)
            KeepNextStripOrder();
            keyboard?.Focus();
        }
        SizeNextStrip();
    }

    // Docked before the output column and the caption tab that fill the column (docked from the back): the strip at the
    // bottom, the next item's slides over it, their grip over them (a076). Set again each time the slides show: a hidden
    // control's window is made when it first shows, and WinForms then takes the windows' order as the controls' order.
    private void KeepNextStripOrder()
    {
        var column = splitContainer2.Panel2;
        foreach (Control part in new Control[] { _nextSlidesGrip, _nextSlides, _nextStrip })
            if (part?.Parent == column) column.Controls.SetChildIndex(part, column.Controls.Count - 1);
    }

    // a079: the strip's send buttons, one size whatever they say: an icon, the words and the key in its tooltip and name.
    private Button SendButton(string name, string tip, string icon, string fallback)
    {
        var button = new Button
        {
            Name = name, FlatStyle = FlatStyle.Flat, UseMnemonic = false, Size = new Size(LogicalToDeviceUnits(30), LogicalToDeviceUnits(24)),
            BackColor = SystemColors.Window,
        };
        button.FlatAppearance.BorderColor = IsModernUiActive ? ModernUiPalette.NextSlide : SystemColors.ControlDark;
        button.FlatAppearance.MouseOverBackColor = button.FlatAppearance.MouseDownBackColor = SystemColors.ControlLight;
        SetSendButton(button, tip, icon, fallback);
        button.DpiChangedAfterParent += (_, _) => Redraw();
        button.SystemColorsChanged += (_, _) => Redraw();
        return button;

        void Redraw()
        {
            var (kept, text) = ((string, string))button.Tag;
            SetIcon(button, kept, text, SendIconSize);
        }
    }

    private const int SendIconSize = 16;

    private void SetSendButton(Button button, string tip, string icon, string fallback)
    {
        SetIcon(button, icon, fallback, SendIconSize);
        SetTip(button, tip);
    }

    // A strip button in the middle of the strip's height, with the gap to what comes after it.
    private static Panel StripHost(Button button, int gap)
    {
        var host = new Panel { Name = button.Name + "Host", Dock = DockStyle.Left };
        host.Controls.Add(button);
        host.Width = button.Width + gap; // (sized by AutoSize once it has a parent: the host was 0 wide and hid it)
        host.Resize += (_, _) => button.Top = (host.ClientSize.Height - button.Height) / 2;
        button.SizeChanged += (_, _) => host.Width = button.Width + gap;
        return host;
    }

    // The slide's position right after the title; with too little room the title gives way (an ellipsis).
    private void PlaceNextTitle()
    {
        var row = _nextTitle.Parent.ClientSize;
        int width = Math.Clamp(_nextTitle.GetPreferredSize(Size.Empty).Width + LogicalToDeviceUnits(2), 0, Math.Max(0, row.Width - _nextPosition.Width));
        _nextTitle.Bounds = new Rectangle(0, 0, width, row.Height);
        _nextPosition.Location = new Point(width, 0);
    }

    // The row 56 DIP, its thumbnail 16:9 of its height (shown also while the next item's slides show: a076, operator
    // 2026-12-10). In the open panel the picture over it: the panel's width, the output's shape, smaller in a low window.
    private void SizeNextStrip()
    {
        int row = LogicalToDeviceUnits(56), pad = LogicalToDeviceUnits(4), side = LogicalToDeviceUnits(6);
        bool open = _nextStrip.Parent == _settingsPanel;
        _nextRow.Height = row;
        _nextRow.Padding = new Padding(side + (open ? RailWidth : 0), pad, side, pad);
        if (!open)
        {
            _nextStrip.Height = row;
            _nextThumb.Width = (row - 2 * pad) * 16 / 9;
            _nextThumb.Visible = true; // (hidden in a panel too low for it)
            return;
        }
        var slide = OutputSlideSize();
        int room = _settingsPanel.ClientSize.Width - _settingsPanel.Padding.Horizontal - 2 * side;
        int height = NextPictureHeight(room, slide, _settingsPanel.Height, _settingsHeader.Height + _liveBadge.Height + _settingsTabs.Height + row + 2 * pad, LogicalToDeviceUnits(LeastPanelList));
        int width = height * slide.Width / slide.Height;
        _nextThumb.Bounds = new Rectangle(side + (room - width) / 2, pad, width, height);
        _nextThumb.Visible = height > 0;
        _nextStrip.Height = row + (height > 0 ? height + pad : 0);
    }

    private const int LeastPanelList = 176; // DIP: three rows of a deck's slides (58 each), or six lines of text

    /// <summary>a079: the height of the picture in the open panel: its width's at the output's shape, at most a third of the
    /// panel and what its other rows and the list's least height leave; 0 (no picture) when that is next to nothing.</summary>
    internal static int NextPictureHeight(int width, Size slide, int panel, int rows, int leastList)
    {
        int height = Math.Min(width * slide.Height / Math.Max(1, slide.Width), Math.Min(panel / 3, panel - rows - leastList));
        return height < 24 ? 0 : height;
    }

    // On the flasher's tick (600 ms): the panel's item and badge, the rails and the next strip follow the preview.
    private void RefreshLiveView()
    {
        if (MainFormClosing || _settingsPanel == null) return;
        SongSettings preview = Gf.PreviewItem, output = Gf.OutputItem;
        RefreshNextSlides(); // (its own key: text and format, not the slide)
        bool live = preview.ItemID != "" && IsOutputItem(preview, output);
        string key = $"{live}|{preview.Title}|{preview.Type}{preview.ItemID}|{preview.CurItemNo}|{preview.CurSlide}/{preview.TotalSlides}|{preview.Format.FormatString}|{WorshipListItems.Items.Count}|{IsModernUiActive}";
        // A PowerPoint item's pictures may be exported again after it loaded: taken again every 5 ticks (3 s).
        if (++_nextThumbAge >= 5 && preview.Type == "P" && StripFileTime(preview) != _stripFileTime) _nextKey = null;
        if (key == _liveViewKey)
        {
            RefreshStripPicture(preview); // (only the picture: its own key has the words and the list's format too)
            return;
        }
        _liveViewKey = key;
        _previewIsLive = live;
        // a077: what the panel's text is of: the next item to send, or the one live now
        _settingsItemName.Text = preview.ItemID == "" ? preview.Title : UiText.Format(nameof(FrmMain), live ? "SettingsHeadLive" : "SettingsHeadNext", preview.Title);
        _settingsEdit.Enabled = preview.ItemID != "";
        _liveBadge.Text = UiText.Get(nameof(FrmMain), live ? "LiveBadgeOn" : "LiveBadgeOff");
        _liveBadge.BackColor = live ? (IsModernUiActive ? ModernUiPalette.LiveAccent : SystemColors.Highlight) : SystemColors.Control;
        _liveBadge.ForeColor = live ? (IsModernUiActive ? ModernUiPalette.OnAccent : SystemColors.HighlightText) : SystemColors.GrayText;
        _settingsRail.Invalidate(true);
        RefreshNextStrip(preview, live);
    }

    private void RefreshNextStrip(SongSettings preview, bool live)
    {
        string position = preview.Source == ItemSource.WorshipList && preview.CurItemNo > 0 ? $" · {preview.CurItemNo}/{WorshipListItems.Items.Count}" : "";
        // The preview item already live: the send button sends it again, the strip says so in the live colour.
        _nextHead.Text = UiText.Get(nameof(FrmMain), live ? "NowLiveLabel" : "NextLabel") + position;
        _nextHead.ForeColor = live ? LiveTextColour : IsModernUiActive ? ModernUiPalette.TextSecondary : SystemColors.ControlText;
        _nextHead.Font = live ? _liveBadge.Font : null;
        _nextTitle.Text = preview.Title;
        string slide = NextSlidePosition(preview.CurSlide, preview.TotalSlides);
        _nextPosition.Text = slide;
        _nextPosition.ForeColor = IsModernUiActive ? ModernUiPalette.TextSecondary : SystemColors.GrayText;
        PlaceNextTitle();
        toolTip1.SetToolTip(_nextTitle, preview.ItemID == "" ? null : $"{_nextTitle.Text}{Environment.NewLine}{NextKindText(preview.Type)} · "
            + (slide == "" ? UiText.Get(nameof(FrmMain), "PanelSelected") : UiText.Format(nameof(FrmMain), "PanelSelectedAt", slide)));
        SetSendButton(_nextSend, live ? "SendAgainButton" : "NextSendButton", live ? "arrow_repeat_all" : "next", live ? "↻" : "▸");
        _nextSend.Enabled = preview.ItemID != "";
        RefreshStripPicture(preview);
    }

    // On every tick while there is none yet (a deck never exported: for ever): a look for its file, nothing started or logged.
    private void RefreshStripPicture(SongSettings preview)
    {
        // The thumbnail: the preview slide's picture as the next slides draw it (NextStripPicture), under the caption tab
        // too (not the hidden live picture). Not PreviewScreen: in the collapsed preview column (a073) it has no window, so
        // nothing was taken and the strip showed its back (a076). Not drawn yet: no picture, tried on the next tick.
        // a079: drawn at the picture's own pixels, in either place.
        SizeNextStrip(); // (another output shape or scaling)
        string slide = $"{preview.Type}{preview.ItemID}|{preview.CurSlide}|{preview.Format.FormatString}|{NextSlidesKey(preview)}", key = $"{slide}|{_nextThumb.ClientSize}";
        if (key == _nextKey && !(_stripSoft && _nextSlidesJob is not { Ahead: false })) return;
        if (slide != _stripTriesOf) (_stripTriesOf, _stripTries) = (slide, 0);
        Bitmap thumb = NextStripPicture(preview, _nextThumb.ClientSize, out bool pending);
        _nextKey = pending ? null : key; // (null: taken again on the next tick; the last item's key would end the tries, the strip left without)
        if (pending && slide == _stripShown) return; // (the same slide at its size before, until it is drawn)
        _stripShown = thumb == null ? null : slide;
        if (!pending) _nextThumbAge = _stripTries = 0; // (drawn, or given up: a later failure has all its tries)
        var old = _nextThumb.Image;
        _nextThumb.Image = thumb;
        old?.Dispose();
    }

    /// <summary>a073 D7: "n/m" for an item of more than one slide (as the WPF app's PreviewNavigationPositionLabel), else "".</summary>
    internal static string NextSlidePosition(int current, int total) => total > 1 && current >= 1 ? $"{Math.Min(current, total)}/{total}" : "";

    // The item's kind as the WPF app names it (MainViewModel.BuildPanelSourceText).
    private static string NextKindText(string type) => type switch
    {
        "D" => UiText.Get(nameof(FrmMain), "KindSong"),
        "B" => UiText.Get(nameof(FrmMain), "KindBible"),
        "P" => "PowerPoint", // same in every language
        "M" => UiText.Get(nameof(FrmMain), "KindMedia"),
        "I" => UiText.Get(nameof(FrmMain), "KindNotice"),
        _ => UiText.Get(nameof(FrmMain), "KindItem"),
    };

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
        };
        // a073 D2: the notes show as a strip under the worship order (they were over the preview picture).
        panelPreviewSessionNotes2.Parent = tabWorshipList;
        panelPreviewSessionNotes2.BorderStyle = BorderStyle.FixedSingle;
        IndcbPreviewNotes.CheckedChanged += (_, _) => WL_ShowNotes.Checked = IndcbPreviewNotes.Checked;
        IndcbPreviewNotes.Visible = false;
        toolStripWorshipList1.Items.Add(WL_ShowNotes);
        toolStripWorshipList1.Width += WL_ShowNotes.Width;
        panelWorshipList1.Width += WL_ShowNotes.Width;
    }

    // Under the worship order, its width, while the memo button is on (IndcbPreviewNotes: Visible is false on a hidden tab).
    private void PlaceSessionNotes()
    {
        if (panelPreviewSessionNotes2.Parent != tabWorshipList || !IndcbPreviewNotes.Checked) return;
        int gap = LogicalToDeviceUnits(4), height = Math.Min(LogicalToDeviceUnits(80), WorshipListItems.Height / 2);
        WorshipListItems.Height -= height + gap;
        panelPreviewSessionNotes2.SetBounds(WorshipListItems.Left, WorshipListItems.Bottom + gap, WorshipListItems.Width, height);
    }

    // ---- the View menu ----

    private void AddLiveViewMenu()
    {
        // Ctrl+] (a066): taken before a focused text box, where a rich text box sizes its font with it. It pins or collapses;
        // the rail opens the peek. (Ctrl+[, the preview column's, does nothing now: ProcessCmdKey.)
        Menu_ItemSettingsPanel = new ToolStripMenuItem(MenuText.View_ItemSettingsPanel)
        {
            Name = "Menu_ItemSettingsPanel", Checked = true, ShortcutKeys = Keys.Control | Keys.OemCloseBrackets, ShortcutKeyDisplayString = "Ctrl+]",
        };
        Menu_ItemSettingsPanel.Click += (_, _) => Guard("collapse or expand the item settings", () => SetItemSettingsShown(!ItemSettingsShown));
        Menu_MainView.DropDownItems.Insert(Menu_MainView.DropDownItems.IndexOf(Menu_StatusBar) + 1, Menu_ItemSettingsPanel);
        Menu_SendPreviousItem = new ToolStripMenuItem(MenuText.Output_SendPreviousItem) { Name = "Menu_SendPreviousItem", ShortcutKeys = Keys.Shift | Keys.F11 };
        Menu_SendPreviousItem.Click += (_, _) => Guard("send the previous item", SendPreviousItem);
        Menu_MainOutput.DropDownItems.Insert(Menu_MainOutput.DropDownItems.IndexOf(Menu_GoLiveWithPreview) + 1, Menu_SendPreviousItem);
        int after = Menu_MainOutput.DropDownItems.IndexOf(Menu_SendPreviousItem) + 1;
        foreach (var item in SendWayItems()) Menu_MainOutput.DropDownItems.Insert(after++, item);
    }

    // The three ways to send the preview item (a073 D1: the preview column's buttons, now in the Output menu; a081: and the
    // strip's icons). Each follows its old button: same handler, enabled with it (worship mode).
    private ToolStripMenuItem[] SendWayItems() =>
    [
        SendWayItem("Menu_CopyToOutput", MenuText.Output_CopyToOutput, btnToOutput, btnToOutput_Click, "F8"),
        SendWayItem("Menu_CopyToOutputMoveNext", MenuText.Output_CopyToOutputMoveNext, btnToOutputMoveNext, btnToOutputMoveNext_Click),
        SendWayItem("Menu_CopyToOutputStartShow", MenuText.Output_CopyToOutputStartShow, btnToLive, btnToLive_Click),
    ];

    private ToolStripMenuItem SendWayItem(string name, string text, Button button, EventHandler click, string keys = null)
    {
        // F8 only shown: the key is ProcessCmdKey's (or the global hook's), a menu shortcut would send twice with the hook.
        var item = new ToolStripMenuItem(text) { Name = name, ShortcutKeyDisplayString = keys, Enabled = button.Enabled };
        button.EnabledChanged += (_, _) => item.Enabled = button.Enabled;
        item.Click += (s, e) => Guard("send the preview item", () => click(s, e));
        return item;
    }

    // ---- the unified search (Ctrl+K) ----

    // Open: true when the row was picked or the item added (and picked).
    // PreviewOnly: opened into the preview, never sent from the search (a whole Bible chapter: the operator looks first).
    // Adds: the item is added to the order: asked before the search is closed.
    private sealed record SearchHit(string Text, Func<bool> Open, bool PreviewOnly = false, bool Adds = false)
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
        if (!SendRepeatGuard.IsAutoRepeat(msg)) _usedKeys.Pressed(keyData & Keys.KeyCode, used: false);
        if (keyData == Keys.Escape && EscCancelsTheDrag(msg)) return true;
        if (keyData == Keys.Escape && PeekOpen && !EscIsTheFocusedControls())
        {
            Guard("close the peek", () => ClosePeek());
            return true;
        }
        // a116: Esc acts on what the audience sees (MediaKeys.ForEsc); a held key once. Over a video the hook has taken it.
        if (keyData == Keys.Escape && !SendRepeatGuard.IsAutoRepeat(msg) && !EscStaysHere(msg.HWnd)
            && MediaKeys.ForEsc(VideoOnScreen || LiveVideoPlaying, Gf.Show.Running, SoundFileInUse) is not MediaKeyAction.None and var esc)
        {
            Guard("Esc", () => RunMediaKey(esc));
            return true;
        }
        // a116: a sound file with no show has the player's keys in this window. Not in the hook: a dialog, a menu and a text
        // keep theirs.
        if (SoundFileAlone && MediaKeys.ForPlayer(keyData) is not MediaKeyAction.None and var play
            && !EscStaysHere(msg.HWnd))
        {
            _usedKeys.Pressed(keyData, used: true);
            if (!SendRepeatGuard.IsAutoRepeat(msg)) Guard("media key", () => RunMediaKey(play));
            return true;
        }
        // Normally the hook has taken these; here for a hook that Windows has dropped (a long wait for PowerPoint).
        if (keyData is MediaKeys.SoundPausePlay or MediaKeys.SoundStop)
        {
            if (!SendRepeatGuard.IsAutoRepeat(msg)) Guard("music key", () => RunMediaKey(keyData == MediaKeys.SoundStop ? MediaKeyAction.StopSound : MediaKeyAction.SoundPausePlay));
            return true;
        }
        if (keyData == (Keys.Control | Keys.K) && Main_UnifiedSearch != null && !KeepsCtrlK())
        {
            OpenUnifiedSearch();
            return true;
        }
        // a073: Ctrl+[ collapsed the preview column; taken still, so a text box does not make it an Esc character.
        if (keyData == (Keys.Control | Keys.OemOpenBrackets)) return true;
        // F8 copies the preview to the output in the app as well (a073 D1); with the global F8 option the hook does it.
        if (keyData == Keys.F8 && !Gf.Shortcuts.GlobalF8 && btnToOutput.Enabled)
        {
            if (!SendRepeatGuard.IsAutoRepeat(msg)) Guard("copy the preview to the output", () => btnToOutput_Click(this, EventArgs.Empty)); // one copy per press
            return true;
        }
        // A held F11 / Shift+F11 sends once: the key's repeats are dropped (each press sends and moves on).
        if ((keyData & Keys.KeyCode) == Keys.F11 && SendRepeatGuard.IsAutoRepeat(msg)) return true;
        return base.ProcessCmdKey(ref msg, keyData);
    }

    private bool _escCancelledDrag; // (that press is held still, as far as known)

    /// <summary>a118: Esc while the item settings panel's edge is dragged cancels the drag and does nothing else; nor do that
    /// press's repeats. The show window asks here too; the keyboard hook takes the key first (WireMediaKeys).</summary>
    internal bool EscCancelsTheDrag(Message msg)
    {
        if (_settingsGrip?.CancelDrag() == true) return _escCancelledDrag = true;
        return _escCancelledDrag &= SendRepeatGuard.IsAutoRepeat(msg);
    }

    private readonly UsedKeys _usedKeys = new();

    // Each control asks its parents before it handles a key message.
    protected override bool ProcessKeyPreview(ref Message m) =>
        m.Msg == 0x101 /* WM_KEYUP */ && _usedKeys.Released((Keys)(int)m.WParam) || base.ProcessKeyPreview(ref m);

    [DllImport("user32.dll")]
    private static extern IntPtr GetFocus();

    // Esc that the focused control uses itself: the unified search (clears it), an open drop-down list (closes it).
    private bool EscIsTheFocusedControls() =>
        Control.FromChildHandle(GetFocus()) is var focused && (focused == Main_UnifiedSearch.TextBox || focused is ComboBox { DroppedDown: true });

    // Esc that does not end the show or stop a sound file: a menu bar's or open menu's (it is sent to the strip), the caption
    // tab's (it hides the caption), the search's, the find box's (it clears it), any text box's.
    private bool EscStaysHere(nint target) =>
        Control.FromHandle(target) is ToolStrip || _captionTabHost?.ContainsFocus == true || _searchResults?.Visible == true
        || songFind?.ContainsFocus == true || EscIsTheFocusedControls() || IsTextEntry(Control.FromChildHandle(target));

    /// <summary>Whether Ctrl+K stays with the focused control: a text being typed (the search box itself excepted).</summary>
    internal bool KeepsCtrlK()
    {
        if (_globalShortcuts.TypingInCaptions()) return true; // the caption tab's direct input and its settings
        Control focused = Control.FromChildHandle(GetFocus());
        return focused != Main_UnifiedSearch.TextBox && IsTextEntry(focused);
    }

    /// <summary>A control that takes typed text: an editable text box, a number box, an editable combo box. The boxes that only
    /// hold the keyboard for their area (OutputInfo, PreviewInfo) are read-only.</summary>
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
        if (hit.Adds && !Licence.Allows(LicenceAction.EditLists)) return;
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
                return new SearchHit($"{group} · {title}", () => AddSongToWorshipList(DataUtil.GetDataString(song, "SONGID")), Adds: true);
            })
            .ToList();
    }

    // As a double click in the praise book list: after the selected row, saved, picked.
    private bool AddSongToWorshipList(string id)
    {
        if (!Licence.Allows(LicenceAction.EditLists)) return false;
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
        }, PreviewOnly: chapter, Adds: !chapter);
    }
}
