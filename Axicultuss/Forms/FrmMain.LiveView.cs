using System;
using System.Collections.Generic;
using System.Data;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Axicultus.Localization;
using Axicultus.Core;
using Axicultus.Module;
using Axicultus.SQLite;
using Axicultus.Util;

namespace Axicultus;

/// <summary>
/// The live view of the main window (a062, stage 1): the item settings panel at the right edge (the preview's Text, Set
/// and Info tabs, re-hosted), the collapsible preview column, the next-item strip under the live picture, the memo button
/// in the worship-order header and the unified search (Ctrl+K).
/// </summary>
public partial class FrmMain
{
    private const string Reg_ItemSettingsShown = "ItemSettingsPanelShown", Reg_PreviewShown = "PreviewPaneShown";
    private const string Expand = "«", Collapse = "»"; // « and », the panel's icons

    private Panel _settingsPanel, _settingsHeader, _settingsTabs, _previewRail, _previewRailTitle, _nextStrip;
    private Label _settingsItemName, _liveBadge, _nextTitle;
    private Button _settingsToggle, _previewToggle, _nextSend, _previousSend;
    private PictureBox _nextThumb;
    private ToolStripMenuItem Menu_ItemSettingsPanel, Menu_PreviewPane, Menu_SendPreviousItem;
    private ToolStripButton WL_ShowNotes;
    private ToolStripTextBox Main_UnifiedSearch;
    private ListBox _searchResults;
    private int _previewKeptWidth;
    private string _liveViewKey, _nextKey;
    private int _nextThumbAge;

    internal bool ItemSettingsShown { get; private set; } = true;
    internal bool PreviewShown => !splitContainer2.Panel1Collapsed;

    private int RailWidth => LogicalToDeviceUnits(28);
    private int SettingsWidth => Math.Max(LogicalToDeviceUnits(300), IndgroupBox1.Width + SystemInformation.VerticalScrollBarWidth + LogicalToDeviceUnits(16));
    // The width the right edge takes from the preview and output columns (SizeMainColumns).
    private int LiveViewSideWidth => (_settingsPanel?.Width ?? 0) + (_previewRail is { Visible: true } ? _previewRail.Width : 0);

    // From InitFormControls, before the saved splitters are applied: they are those of the final layout.
    private void BuildLiveView()
    {
        BuildItemSettingsPanel();
        BuildPreviewHeader();
        BuildPreviewRail();
        BuildNextStrip();
        MoveNotesButton();
        BuildUnifiedSearch();
        AddLiveViewMenu();
        TimerFlasher.Tick += (_, _) => Guard("refresh the live view", RefreshLiveView);
        SetItemSettingsShown(RegUtil.GetRegValue("settings", Reg_ItemSettingsShown, 1) != 0);
        // After the first layout (a maximized window gets its splitters only then, Form1_Resize).
        Shown += (_, _) => Guard("restore the preview column", () => SetPreviewShown(RegUtil.GetRegValue("settings", Reg_PreviewShown, 1) != 0));
    }

    private Button IconButton(string text, string tip, EventHandler click)
    {
        var button = new Button
        {
            Text = text, AccessibleName = tip, TabStop = false, FlatStyle = FlatStyle.Flat, UseMnemonic = false,
            Font = new Font("Segoe UI", 10f, FontStyle.Bold), Size = new Size(RailWidth, LogicalToDeviceUnits(26)),
        };
        button.FlatAppearance.BorderSize = 0;
        button.Click += click;
        toolTip1.SetToolTip(button, tip);
        return button;
    }

    // ---- the item settings panel ----

    private void BuildItemSettingsPanel()
    {
        int row = LogicalToDeviceUnits(30);
        string tip = UiText.Get(nameof(FrmMain), "ItemSettingsToggleTip");
        _settingsPanel = new Panel { Name = "itemSettingsPanel", Dock = DockStyle.Right, Width = SettingsWidth, Padding = new Padding(1, 0, 0, 0) };
        _settingsPanel.Paint += (_, e) => e.Graphics.DrawLine(SystemPens.ControlDark, 0, 0, 0, _settingsPanel.Height);
        _settingsToggle = IconButton(Collapse, tip, (_, _) => Guard("collapse or expand the item settings", () => SetItemSettingsShown(!ItemSettingsShown)));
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

    // What is left under the preview picture: the verse buttons and the slide buttons.
    private void FitPreviewToolRow() =>
        panel3.Width = panel3.Controls.Cast<Control>().Where(c => c != IndcbPreviewNotes).Sum(c => c.Width);

    // The preview column without its top area: the header above the picture, with the column's collapse button at its
    // left end (the column's least width counts it: HeaderMinimumWidth).
    private void BuildPreviewHeader()
    {
        splitContainerPreview.Panel2.Controls.Add(panel9); // the last: docked first, at the top
        _previewToggle = IconButton(Expand, UiText.Get(nameof(FrmMain), "PreviewToggleTip"), (_, _) => Guard("collapse the preview", () => SetPreviewShown(false)));
        _previewToggle.Name = "previewToggle";
        _previewToggle.Dock = DockStyle.Left;
        _previewToggle.Height = panel9.Height;
        panel9.Controls.Add(_previewToggle);
        panel9.Controls.SetChildIndex(PreviewPanelDisplayName, 0); // the title fills what the buttons leave
        splitContainerPreview.Panel1Collapsed = true;
    }

    internal void SetItemSettingsShown(bool shown)
    {
        ItemSettingsShown = shown;
        KeepingPreviewWidth(() =>
        {
            _settingsPanel.SuspendLayout();
            foreach (Control part in _settingsPanel.Controls)
                if (part != _settingsHeader) part.Visible = shown;
            _settingsItemName.Visible = shown;
            _settingsToggle.Dock = shown ? DockStyle.Right : DockStyle.Fill;
            _settingsToggle.Text = shown ? Collapse : Expand;
            _settingsPanel.Width = shown ? SettingsWidth : RailWidth;
            _settingsPanel.ResumeLayout(true);
        });
        if (Menu_ItemSettingsPanel != null) Menu_ItemSettingsPanel.Checked = shown;
        if (Visible) SizeMainColumns(); // (at the start ApplyModernUi does it, after the saved splitters)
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

    // ---- the collapsible preview column ----

    private void BuildPreviewRail()
    {
        _previewRail = new Panel { Name = "previewRail", Dock = DockStyle.Left, Width = RailWidth, Visible = false };
        _previewRail.Paint += (_, e) => e.Graphics.DrawLine(SystemPens.ControlDark, _previewRail.Width - 1, 0, _previewRail.Width - 1, _previewRail.Height);
        var expand = IconButton(Collapse, UiText.Get(nameof(FrmMain), "PreviewToggleTip"), (_, _) => Guard("expand the preview", () => SetPreviewShown(true)));
        expand.Name = "previewExpand";
        expand.Dock = DockStyle.Top;
        // The header's send buttons, same actions: F8 (to the output), F11 (to the output, next item), → (live).
        Button Send(string text, Button header)
        {
            var send = IconButton(text, toolTip1.GetToolTip(header) is { Length: > 0 } tip ? tip : header.Text, (_, _) => header.PerformClick());
            send.Font = new Font("Segoe UI", 7.5f, FontStyle.Bold);
            send.Dock = DockStyle.Bottom;
            send.Height = LogicalToDeviceUnits(30);
            send.Name = "previewRail" + header.Name;
            return send;
        }
        _previewRailTitle = new Panel { Dock = DockStyle.Fill };
        _previewRailTitle.Paint += PaintPreviewRailTitle;
        // Bottom docks from the back: → lowest of the three... F8 nearest the title.
        _previewRail.Controls.AddRange([_previewRailTitle, Send("F8", btnToOutput), Send("F11", btnToOutputMoveNext), Send("→", btnToLive), expand]);
        splitContainerMain.Panel2.Controls.Add(_previewRail);
    }

    private void PaintPreviewRailTitle(object sender, PaintEventArgs e)
    {
        var area = _previewRailTitle.ClientRectangle;
        string title = UiText.Get(nameof(FrmMain), "PreviewRailTitle") + " · " + (Gf.PreviewItem?.Title ?? "");
        using var format = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap, LineAlignment = StringAlignment.Center };
        e.Graphics.TranslateTransform(area.Width, 0);
        e.Graphics.RotateTransform(90);
        using var brush = new SolidBrush(ForeColor);
        e.Graphics.DrawString(title, Font, brush, new RectangleF(LogicalToDeviceUnits(6), 0, area.Height - LogicalToDeviceUnits(12), area.Width), format);
    }

    internal void SetPreviewShown(bool shown)
    {
        if (shown == PreviewShown)
        {
            if (Menu_PreviewPane != null) Menu_PreviewPane.Checked = shown;
            return;
        }
        if (!shown) _previewKeptWidth = splitContainer2.SplitterDistance;
        splitContainerMain.Panel2.SuspendLayout();
        splitContainer2.Panel1Collapsed = !shown;
        _previewRail.Visible = !shown;
        splitContainerMain.Panel2.ResumeLayout(true);
        if (shown && _previewKeptWidth > 0) SetDistance(splitContainer2, _previewKeptWidth);
        Menu_PreviewPane.Checked = shown;
        SizeMainColumns();
    }

    // The preview's width the form saves at close: the one it had before it was collapsed.
    private int SavedPreviewWidth => PreviewShown || _previewKeptWidth <= 0 ? splitContainer2.SplitterDistance : _previewKeptWidth;

    private void SaveLiveViewState()
    {
        RegUtil.SaveRegValue("settings", Reg_ItemSettingsShown, ItemSettingsShown ? 1 : 0);
        RegUtil.SaveRegValue("settings", Reg_PreviewShown, PreviewShown ? 1 : 0);
    }

    // ---- the next-item strip under the live picture ----

    private void BuildNextStrip()
    {
        int height = LogicalToDeviceUnits(56);
        _nextStrip = new Panel { Name = "nextStrip", Dock = DockStyle.Bottom, Height = height, Padding = new Padding(LogicalToDeviceUnits(6), LogicalToDeviceUnits(4), LogicalToDeviceUnits(6), LogicalToDeviceUnits(4)) };
        _nextStrip.Paint += (_, e) => e.Graphics.DrawLine(SystemPens.ControlDark, 0, 0, _nextStrip.Width, 0);
        int thumbHeight = height - _nextStrip.Padding.Vertical;
        _nextThumb = new PictureBox { Dock = DockStyle.Left, Width = thumbHeight * 16 / 9, SizeMode = PictureBoxSizeMode.Zoom, BackColor = Color.Black };
        _nextTitle = new Label { Dock = DockStyle.Fill, AutoEllipsis = true, UseMnemonic = false, TextAlign = ContentAlignment.MiddleLeft, Padding = new Padding(LogicalToDeviceUnits(6), 0, 0, 0) };
        _nextSend = new Button { Name = "nextSend", Dock = DockStyle.Right, AutoSize = true, Text = UiText.Get(nameof(FrmMain), "NextSendButton"), UseMnemonic = false };
        _nextSend.Click += (_, _) => Guard("send the next item", () => Menu_PreviewGoLiveNext_Click(_nextSend, EventArgs.Empty));
        _previousSend = new Button { Name = "previousSend", Dock = DockStyle.Left, AutoSize = true, Text = UiText.Get(nameof(FrmMain), "PreviousSendButton"), UseMnemonic = false };
        _previousSend.Click += (_, _) => Guard("send the previous item", SendPreviousItem);
        _nextStrip.Controls.AddRange([_nextTitle, _nextSend, _nextThumb, _previousSend]);
        splitContainerOutput.Panel2.Controls.Add(_nextStrip);
        Disposed += (_, _) => _nextThumb.Image?.Dispose();
    }

    // On the flasher's tick (600 ms): the panel's item and badge, the rail's title and the next strip follow the preview.
    private void RefreshLiveView()
    {
        if (MainFormClosing || _settingsPanel == null) return;
        SongSettings preview = Gf.PreviewItem, output = Gf.OutputItem;
        bool live = preview.ItemID != "" && IsOutputItem(preview, output);
        string key = $"{live}|{preview.Title}|{preview.Type}{preview.ItemID}|{preview.CurItemNo}|{preview.CurSlide}|{preview.Format.FormatString}|{WorshipListItems.Items.Count}";
        // The picture may be drawn after the item changed (PowerPoint dumps): taken again every 5 ticks (3 s).
        if (++_nextThumbAge >= 5) _nextKey = null;
        if (key == _liveViewKey && _nextKey != null) return;
        _liveViewKey = key;
        _settingsItemName.Text = preview.Title;
        _liveBadge.Text = UiText.Get(nameof(FrmMain), live ? "LiveBadgeOn" : "LiveBadgeOff");
        _liveBadge.BackColor = live ? (IsModernUiActive ? ModernUiPalette.LiveAccent : SystemColors.Highlight) : SystemColors.Control;
        _liveBadge.ForeColor = live ? (IsModernUiActive ? ModernUiPalette.OnAccent : SystemColors.HighlightText) : SystemColors.GrayText;
        _previewRailTitle.Invalidate();
        RefreshNextStrip(preview);
    }

    private void RefreshNextStrip(SongSettings preview)
    {
        string position = preview.Source == ItemSource.WorshipList && preview.CurItemNo > 0 ? $" · {preview.CurItemNo}/{WorshipListItems.Items.Count}" : "";
        _nextTitle.Text = UiText.Get(nameof(FrmMain), "NextLabel") + position + "\n" + preview.Title;
        _nextSend.Enabled = preview.ItemID != "";
        // The thumbnail: the preview picture as it is drawn now (no new rendering).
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
    internal void SendPreviousItem()
    {
        // Nothing before the first row (the move would send row 1 again from its first slide).
        if (Gf.OutputItem.CurItemNo <= 1 && Gf.OutputItem.Type != "G") return;
        ManualMoveToItem(Gf.OutputItem, KeyDirection.PrevOne);
        FocusOutputArea();
    }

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
        Menu_ItemSettingsPanel = new ToolStripMenuItem(UiText.Get(nameof(FrmMain), "ItemSettingsMenu")) { Name = "Menu_ItemSettingsPanel", Checked = true };
        Menu_ItemSettingsPanel.Click += (_, _) => Guard("collapse or expand the item settings", () => SetItemSettingsShown(!ItemSettingsShown));
        Menu_PreviewPane = new ToolStripMenuItem(UiText.Get(nameof(FrmMain), "PreviewMenu")) { Name = "Menu_PreviewPane", Checked = true };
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
    private sealed record SearchHit(string Text, Func<bool> Open)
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

    /// <summary>Ctrl+K opens the search, unless the keyboard is in a text being typed (it keeps the key).</summary>
    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == (Keys.Control | Keys.K) && Main_UnifiedSearch != null && !KeepsCtrlK())
        {
            OpenUnifiedSearch();
            return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    [DllImport("user32.dll")]
    private static extern IntPtr GetFocus();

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
    // Ctrl+Enter: the same, then sent live (as → in the preview header).
    internal void OpenSearchHit(bool send)
    {
        if (!_searchResults.Visible || _searchResults.SelectedItem is not SearchHit hit) return;
        _searchResults.Visible = false;
        Main_UnifiedSearch.Text = "";
        tabControlLists.SelectedTab = tabWorshipList;
        if (hit.Open() && send) PreviewItemToLive();
        else WorshipListItems.Focus();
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

    // A reference in the open Bible: through the Bible tab's own lookup (book, then "3:16-18" in its lookup box).
    private SearchHit FindBibleHit(string query)
    {
        if (BookLookup.Items.Count < 66 || Gf.BibleVersions.Count < 1) return null;
        var books = BookLookup.Items.Cast<object>().Take(66).Select(book => book.ToString()).ToList();
        if (UnifiedSearch.ParseBibleReference(query, books) is not var (book, reference)) return null;
        return new SearchHit($"{UiText.Get(nameof(FrmMain), "SearchGroupBible")} · {books[book - 1]} {reference}", () =>
        {
            if (BookLookup.SelectedIndex != book - 1) BookLookup.SelectedIndex = book - 1;
            BibleText.SelectionLength = 0; // the lookup selects the verses only when it finds them: nothing older is added
            BibleUserLookup.Text = reference;
            BibleUserLookup_ShowVerses();
            if (!AddFromHolyBible(GetWorshipListNextSelectedLoc())) return false;
            if (Gf.GetSelectedIndex(WorshipListItems) is int row and >= 0) WorshipListItems.EnsureVisible(row);
            return true;
        });
    }
}
