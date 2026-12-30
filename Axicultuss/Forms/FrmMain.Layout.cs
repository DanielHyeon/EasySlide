using Axicultus.Properties;
using OfficeLib;
using System;
using System.ComponentModel;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Text;
using System.Windows.Forms;
using System.Xml;
using System.Linq;
using System.Data;
using System.Threading.Tasks;
using Axicultus.Util;
using Axicultus.Localization;
using System.Threading;
using Axicultus.SQLite;
using Axicultus.Module;
using MethodInvoker = System.Windows.Forms.MethodInvoker;
using Type = System.Type;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Resources;
using System.Collections;
using System.Drawing.Imaging;
using System.ComponentModel.Design;

#if SQLite
using DbConnection = System.Data.SQLite.SQLiteConnection;
using DbCommand = System.Data.SQLite.SQLiteCommand;
using DbDataReader = System.Data.SQLite.SQLiteDataReader;
#elif MariaDB
using DbConnection = MySql.Data.MySqlClient.MySqlConnection;
using DbDataAdapter = MySql.Data.MySqlClient.MySqlDataAdapter;
using DbCommandBuilder = MySql.Data.MySqlClient.MySqlCommandBuilder;
using DbCommand = MySql.Data.MySqlClient.MySqlCommand;
using DbDataReader = MySql.Data.MySqlClient.MySqlDataReader;
using DbTransaction = MySql.Data.MySqlClient.MySqlTransaction;
#endif

namespace Axicultus;

public partial class FrmMain : Form
{
    private void ApplySplitterValues()
    {
        int splitterDistance = 0;
        splitterDistance = RegUtil.GetRegValue("settings", Splitter_FolderWidth, 230);
        if (splitterDistance is < 25 or > 1500)
        {
            splitterDistance = 230;
        }
        splitContainerMain.SplitterDistance = splitterDistance;
        splitterDistance = RegUtil.GetRegValue("settings", Splitter_FolderHeight, 250);
        if (splitterDistance is < 25 or > 1500)
        {
            splitterDistance = 250;
        }
        splitContainer1.SplitterDistance = splitterDistance;
        splitterDistance = RegUtil.GetRegValue("settings", Splitter_outputLyricsHeight, 250);
        if (splitterDistance is < LeastLyricsHeight or > MostLyricsHeight)
        {
            splitterDistance = 250;
        }
        splitContainerOutput.SplitterDistance = splitterDistance;
    }

    /// <summary>
    /// Restores the main window position and splitters, sets up the panels and loads the lists.
    /// Returns false when the application data could not be initialised.
    /// </summary>
    private bool InitFormControls()
    {
        Gf.Monitors.Wide = ((DataUtil.ObjToInt(RegUtil.GetRegValue("monitors", "IsMonitorWide", 0)) > 0) ? true : false);

        Gf.ShowTaskBar();
        int mainLeft = RegUtil.GetRegValue("settings", "MainLeft", -1);
        int mainTop = RegUtil.GetRegValue("settings", "MainTop", -1);
        int mainWidth = RegUtil.GetRegValue("settings", "MainWidth", 720);
        int mainHeight = RegUtil.GetRegValue("settings", "MainHeight", 560);
        var saved = new Rectangle(mainLeft, mainTop, mainWidth > 0 ? mainWidth : 720, mainHeight > 0 ? mainHeight : 560);
        Bounds = MonitorLayout.RestoreOperatorBounds(saved, Screen.AllScreens.Select(screen => screen.WorkingArea),
            Screen.PrimaryScreen.WorkingArea);
        frmLeft = Left;
        frmTop = Top;
        frmHeight = Height;
        frmWidth = Width;
        BuildLiveView(); // the item settings panel and the rails take their width before the saved splitters (a062)
        if (RegUtil.GetRegValue("settings", "MainMax", 0) > 0)
        {
            base.WindowState = FormWindowState.Maximized;
        }
        else
        {
            ApplySplitterValues();
        }
        DefPanel.Dock = DockStyle.Fill;
        IndPanel.Dock = DockStyle.Fill;
        PreviewInfo.Dock = DockStyle.Fill;
        IndradioButtonText.Checked = true;
        PreviewScreen.Parent = PreviewHolder;
        PreviewScreen.Dock = DockStyle.Fill;
        OutputScreen.Parent = OutputHolder;
        OutputScreen.Dock = DockStyle.Fill;
        PreviewNotes.Dock = DockStyle.Fill;
        panelPreviewSessionNotes2.Visible = false;
        flowLayoutExternalPowerPoint.Dock = DockStyle.Fill;
        flowLayoutImages.Dock = DockStyle.Fill;
        flowLayoutPreviewPowerPoint.Dock = DockStyle.Fill;
        flowLayoutOutputPowerPoint.Dock = DockStyle.Fill;
        flowLayoutPreviewLyrics.Dock = DockStyle.Fill;
        flowLayoutOutputLyrics.Dock = DockStyle.Fill;
        BuildPreviewScreenHandler();
        flowLayoutPreviewPowerPoint.Visible = false;
        flowLayoutOutputPowerPoint.Visible = false;
        flowLayoutPreviewLyrics.Visible = true;
        flowLayoutOutputLyrics.Visible = true;
        SingleMonIcon = (Bitmap)imageListSys.Images[12];
        DualMonIcon = (Bitmap)imageListSys.Images[13];
        Keyboard1Icon = (Bitmap)imageListSys.Images[14];
        SetPreviewAreas();
        Gf.BuildFontsList(Ind_Reg1FontsList);
        Gf.BuildFontsList(Ind_Reg2FontsList);
        Gf.BuildFontsList(Def_PanelFontList);
        PreviewScreen.BuildTransitionsList(Def_TransItem);
        PreviewScreen.BuildTransitionsList(Def_TransSlides);
        PreviewScreen.BuildTransitionsList(Ind_TransItem);
        PreviewScreen.BuildTransitionsList(Ind_TransSlides);
        if (!Gf.InitAppData())
        {
            return false;
        }
        BuildFolderSortMenu();
        ApplyModernUi();
        ApplyUseSongNumbers(Gf.Lists.UseSongNumbers);
        BuildFolderList();

        SetJumpToolTips();
        SetMainDefaultBackScreen();

        var task2 = Task.Factory.StartNew(() =>
        {
            PopulatePraiseBooksList();
        }, CancellationToken.None, TaskCreationOptions.None, TaskScheduler.Current);

        PraiseBook.Text = "";
        Gf.NormalTextRegionBackColour = SongFolder.BackColor;

        PopulateWorshipList();

        ApplyWorshipMode();
        SetItemFontSettings(Gf.PreviewItem);
        ResetMainPictureBox(Gf.OutputItem);
        BuildPicturesFolderList();
        BuildInfoScreenFolderList();
        BuildMediaFolderList();
        SetPowerpointListingButton();
        SetTabsVisibility();
        Gf.LoadBibleVersions(TabBibleVersions);

        TabBibleVersionsChanged();

        InitFormLoad = false;
        BuildVerseButtons(Gf.PreviewItem, Reset: true);
        BuildVerseButtons(Gf.OutputItem, Reset: true);
        TimerFlasher.Enabled = true;
        DefaultButtonForeColour = btnToOutput.ForeColor;
        PreviewScreen.AllowDrop = true;
        BuildEditHistoryMenuItems();
        EnableEditHistory();
        SetAutoRotateButtons();
        PreviewNotations(Gf.OperatorScreen.PreviewShowNotations);
        SetNotesPreview(NotesChecked: false);
        AlertWindow.OnMessage += AlertWindow_OnMessage;
        Text = "Axicultuss" + ((Gf.Registration.User != "") ? (" - " + Gf.Registration.User) : "");

        return true;
    }

    private void ResizePreviewBottomPanel()
    {
        ResizeSampleScreen(panelPreviewBottom, PreviewHolder, PreviewBack);
    }

    private void ResizeOutputBottomPanel()
    {
        ResizeSampleScreen(panelOutputBottom, OutputHolder, OutputBack);
    }

    private void ResizeSampleScreen(Panel InPanelContainer, Panel InHolder, Panel InBack)
    {
        var available = new Rectangle(0, 0, InPanelContainer.Width * 18 / 20,
            Math.Max(0, InPanelContainer.Height - 15));
        Size size = MonitorLayout.Fit(available, Gf.Monitors.Wide).Size;
        int shade = size.Height / 40;
        InHolder.SetBounds((InPanelContainer.Width - size.Width - shade) / 2,
            (InPanelContainer.Height - size.Height) / 2, size.Width, size.Height);
        InBack.SetBounds(InHolder.Left + shade + 1, InHolder.Top + shade + 1, size.Width, size.Height);
        SetStatusbarSize();
    }

    private void SetPreviewAreas()
    {
        flowLayoutPreviewLyrics.Visible = IndradioButtonText.Checked;
        IndPanel.Visible = IndradioButtonFormat.Checked;
        PreviewInfo.Visible = IndradioButtonInfo.Checked;
        // A PowerPoint item's thumbnails are the Preview page only: they stood over the Set and Info pages (operator 2026-12-13).
        if (IndradioButtonText.Checked) flowLayoutPreviewPowerPoint.BringToFront(); else flowLayoutPreviewPowerPoint.SendToBack();
        RefreshMediaViews(); // (the media page is the Preview page's too)
        IndradioButtonText.ForeColor = (IndradioButtonText.Checked ? Gf.ButtonPressedForeColour : Gf.ButtonDefaultForeColour);
        IndradioButtonFormat.ForeColor = (IndradioButtonFormat.Checked ? Gf.ButtonPressedForeColour : Gf.ButtonDefaultForeColour);
        IndradioButtonInfo.ForeColor = (IndradioButtonInfo.Checked ? Gf.ButtonPressedForeColour : Gf.ButtonDefaultForeColour);
        if (IndradioButtonText.Checked)
        {
            ApplyPreviewArea_Setup(0);
        }
        FocusPreviewArea();
    }

    private void SetNotesPreview(bool NotesChecked)
    {
        panelPreviewSessionNotes2.Visible = NotesChecked;
        ResizetabControlLists(); // the notes strip takes its room from the worship order (a073 D2)
    }

    private void FocusPreviewArea()
    {
        HighlightPreviewRichTextBox(OnEnter: true, ScrollToTop: true);
        PreviewInfo.Focus();
    }

    private void FocusOutputArea()
    {
        HighlightOutputRichTextBox(OnEnter: true, ScrollToTop: true);
        if (FocusCaptionTabInstead()) return; // the caption tab shown: the keyboard goes there (FrmMain.Captions.cs)
        OutputInfo.Focus();
    }

    private void AllowIndividualFormat(bool AllowFormat)
    {
        AllowIndividualFormat(AllowFormat, BoxChecked: false);
    }

    private void AllowIndividualFormat(bool AllowFormat, bool BoxChecked)
    {
        if (AllowFormat)
        {
            Gf.PreviewItem.UseDefaultFormat = !BoxChecked;
        }
        else
        {
            Gf.PreviewItem.UseDefaultFormat = Gf.PreviewItem.Type != "P";
        }
        Ind_checkBox.Checked = BoxChecked;
        _itemTakesFormat = AllowFormat;
        _itemHasFormat = BoxChecked && AllowFormat;
        EnableItemFormatParts();
    }

    /// <summary>
    /// Adds output PowerPoint thumbnail <paramref name="index"/> to its panel, creating it when needed.
    /// </summary>
    public void FormatPowerPointThumbContainers2(int index)
    {
        if (index >= flowLayoutOutputPowerPoint.Controls.Count)
            FormatPowerPointThumbContainers(flowLayoutOutputPowerPoint, checked(index + 1));
    }

    private void FormatPowerPointThumbContainers(PowerPointThumbnailPanel panel, int count)
    {
        panel.SetSlideCount(count, toolTip1, index =>
        {
            var canvas = new ImageCanvas
            {
                Name = panel == flowLayoutPreviewPowerPoint ? "PP_Preview" : "PP_Output",
                Tag = index.ToString(),
                SlideNumber = index + 1,
                PowerPoint = true
            };
            canvas.MouseUp += PowerPointImage_MouseUp;
            canvas.DoubleClick += PowerPointImage_DoubleClick;
            canvas.KeyUp += PowerPointImage_KeyUp;
            ApplyModernThumbStyle(canvas, panel);
            return canvas;
        });
    }

    private void DisplayPowerPointThumbnails(PowerPointThumbnailPanel panel, int count, string prefix, int selectedSlide)
    {
        if (panel.Controls.Count != count)
            FormatPowerPointThumbContainers(panel, count);
        panel.Display(prefix, selectedSlide, toolTip1);
    }

    private void PowerPointImage_DoubleClick(object sender, EventArgs e)
    {
        try
        {
            // Set the double-click flag
            pptDoubleClickInProgress = true;

            // Handled through KeyboardActionHandler
            _keyboardHandler.HandlePowerPointThumbnailDoubleClick((Control)sender);
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Error in PowerPointImage_DoubleClick: {ex.Message}");
        }
        finally
        {
            // Clear the double-click flag (allows the next click)
            System.Threading.Tasks.Task.Delay(100).ContinueWith(_ =>
            {
                this.BeginInvoke(new Action(() =>
                {
                    pptDoubleClickInProgress = false;
                }));
            });
        }
    }


    private static void SetCanvasVisible(ref ImageCanvas[] InCanvas, bool MakeVisible)
    {
        //for (int i = 0; i < 1024; i++)
        for (int i = 0; i < InCanvas.Length; i++)
        {
            InCanvas[i]?.Visible = MakeVisible;
        }
    }

    private void BuildEditHistoryMenuItems()
    {
        Menu_EditHistoryList.DropDownItems.Clear();
        ToolStripMenuItem toolStripMenuItem = new();
        for (int i = 0; i < Gf.AbsoluteMaxHitoryItems - 1; i++)
        {
            toolStripMenuItem = new ToolStripMenuItem();
            toolStripMenuItem.Name = "Menu_EditHistory" + i;
            toolStripMenuItem.Text = "";
            Menu_EditHistoryList.DropDownItems.Add(toolStripMenuItem);
            Menu_EditHistoryList.DropDownItems[i].Tag = i.ToString();
        }
        EventHandler value = new EventHandler(Menu_EditHistory_Click).Invoke;
        foreach (ToolStripMenuItem dropDownItem in Menu_EditHistoryList.DropDownItems)
        {
            dropDownItem.Click += value;
        }
    }

    /// <summary>
    /// Makes Inmode the current folder sort order and shows it on the sort button: checked for any
    /// order other than title, the tooltip names the order (openspec change add-song-number-sort, N3).
    /// An unknown value is title order.
    /// </summary>
    private void SetSortButton(SortBy Inmode)
    {
        CurStyle = Inmode is SortBy.WordCount or SortBy.Number ? Inmode : SortBy.Alpha;
        Folders_WordCount.Checked = CurStyle != SortBy.Alpha;
        Folders_WordCount.ToolTipText = FolderSortToolTip(CurStyle);
    }

    private void SetPowerpointListingButton()
    {
        Gf.AssignDropDownItem(SelectedMenuItemName: (Gf.Lists.PowerpointListingStyle != 0) ? PP_PreviewStyle.Name : PP_ListStyle.Name, SelectedBtn: PP_ListType, InMenuItem1: PP_ListStyle, InMenuItem2: PP_PreviewStyle);
        PowerpointStyle_Changed(RebuildPowerpointFolders: true);
    }

    private void ModeEnableItems(bool EnableWorshipMode)
    {
        ImagesFolder.Enabled = EnableWorshipMode;
        flowLayoutImages.Enabled = EnableWorshipMode;
        BookLookup.Enabled = EnableWorshipMode;
        toolStripBible2.Enabled = EnableWorshipMode;
        BibleUserLookup.Enabled = EnableWorshipMode;
        TabBibleVersions.Enabled = EnableWorshipMode;
        BibleText.Enabled = EnableWorshipMode;
        InfoScreenList.Enabled = EnableWorshipMode;
        MediaList.Enabled = EnableWorshipMode;
        panelExternalFiles1.Enabled = EnableWorshipMode;
        flowLayoutPreviewPowerPoint.Enabled = EnableWorshipMode;
        EnableFormatPanels(EnableWorshipMode);
        btnToOutput.Enabled = EnableWorshipMode;
        btnToLive.Enabled = EnableWorshipMode;
        btnToOutputMoveNext.Enabled = EnableWorshipMode;
        IndradioButtonText.Checked = true;
        SetPreviewAreas();
        Menu_WorshipSessions.Enabled = EnableWorshipMode && !Gf.Show.Running;
        // The praise book mode has no preview picture (the preview's top area, its slide list, is in the item settings panel).
        foreach (Control part in new Control[] { panelPreviewBottom, panel7, panel1 }) part.Visible = EnableWorshipMode;
        bool slides = _nextSlides != null && NextSlidesShown;
        _worshipMode = EnableWorshipMode;
        if (_nextSlides != null)
        {
            PlaceNextSlides();
            if (NextSlidesShown != slides) FitOutputPicture();
        }
        Menu_PraiseBookTemplates.Enabled = !EnableWorshipMode;
    }

    private void ClearLyrics(LyricsSlidePanel panel)
    {
        FormatLyricsContainers(panel == flowLayoutPreviewLyrics ? Gf.PreviewItem : Gf.OutputItem, Reset: true, SetFocus: false);
    }

    // Error notice of the status strip: created on the first error, written by nothing else,
    // hidden again by a click on it (which also restarts its count).
    private ToolStripStatusLabel errorNoticeLabel;
    private int errorNoticeCount;
    // Message part of the notice shown now (count, prefix and suffix are added when it is laid out).
    private string errorNoticeMessage = "";

    private static Action<string> noticeGiven = null; // (set by the tests)
    private const string ErrorNoticeLogName = "Axicultus_Debug.log"; // not UI text
    // While a notice is shown, the output monitor pane keeps at least this width (logical pixels),
    // and the summary and preview panes give up width down to PaneMinWidth before the notice is cut.
    private const int OutputPaneMinWidth = 120;
    private const int PaneMinWidth = 40;
    private const TextFormatFlags NoticeTextFlags = TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix;

    /// <summary>
    /// True once this form has been shown, whether or not Form1_Load ran to the end. From then on
    /// an unhandled exception is reported in the error notice; before that
    /// Program.OnUiThreadException shows a message box.
    /// </summary>
    internal bool ReadyForErrorNotices { get; private set; }

    private void WatchFirstShown()
    {
        Shown += (sender, e) => ReadyForErrorNotices = true;
    }

    protected override void OnLoad(EventArgs e)
    {
        try
        {
            base.OnLoad(e);
        }
        finally
        {
            // WinForms raises Shown only when the Load handlers completed (measured: a Form1_Load
            // that throws means no Shown), and Activated is no substitute (it comes before Load).
            // The window is shown either way, so the flag is set here as well. It is posted, so it
            // runs when this thread next handles its message queue, after Load has been abandoned and
            // the exception has been reported. Nothing depends on whether the window is already
            // visible at that moment. Measured with the start-up message box Program shows
            // (DefaultDesktopOnly): it did not run while that box was open (15 s).
            if (!ReadyForErrorNotices && IsHandleCreated)
            {
                BeginInvoke((MethodInvoker)delegate { ReadyForErrorNotices = true; });
            }
        }
    }

    /// <summary>
    /// Shows <paramref name="message"/> in the main form's error notice, from any code and any
    /// thread (a screen's paint, the show window). Does nothing while the main form has not been
    /// shown yet (the caller logs the error itself). Never throws.
    /// </summary>
    internal static void ReportErrorNotice(string message)
    {
        noticeGiven?.Invoke(message);
        try
        {
            FrmMain form = frmMain;
            if (form != null && form.ReadyForErrorNotices)
            {
                form.ShowErrorNotice(message);
            }
        }
        catch
        {
        }
    }

    /// <summary>
    /// Tells the operator in the status strip that an error occurred (an unhandled UI-thread
    /// exception, a failed paint, or a failed action on the show window; details in the debug
    /// log). Posted, so it never blocks the caller and is safe from any thread; does nothing
    /// when this form is not usable. Never throws.
    /// </summary>
    internal void ShowErrorNotice(string message)
    {
        try
        {
            if (IsDisposed || Disposing || !IsHandleCreated)
            {
                return;
            }
            BeginInvoke((MethodInvoker)delegate { ShowErrorNoticeNow(message); });
        }
        catch
        {
        }
    }

    private void ShowErrorNoticeNow(string message)
    {
        try
        {
            if (IsDisposed || statusStripMain.IsDisposed)
            {
                return;
            }
            if (errorNoticeLabel == null)
            {
                errorNoticeLabel = new ToolStripStatusLabel
                {
                    Name = "StatusBarErrorNotice",
                    AutoSize = false,
                    AutoToolTip = false,
                    ForeColor = Color.Red,
                    TextAlign = ContentAlignment.MiddleLeft,
                    Visible = false
                };
                errorNoticeLabel.Click += (sender, e) =>
                {
                    // Dismissed: the next error starts counting from 1 again.
                    errorNoticeLabel.Visible = false;
                    statusStripMain.ShowItemToolTips = false;
                    errorNoticeCount = 0;
                    errorNoticeMessage = "";
                    HideStatusStripShownForNotice();
                    SetStatusbarSize();
                };
                // The full text of a shortened notice is in its tool tip. The strip shows item tool
                // tips only while the pointer is on the notice. The other panes have AutoToolTip = true
                // (designer), and ShowStatusBarSummary / ShowStatusBarOutputArea also give panes 2-4 a
                // ToolTipText, but none was ever shown because ShowItemToolTips was off; that stays so.
                errorNoticeLabel.MouseEnter += (sender, e) => statusStripMain.ShowItemToolTips = true;
                errorNoticeLabel.MouseLeave += (sender, e) => statusStripMain.ShowItemToolTips = false;
                // Appended after the four panes, which other code addresses by index.
                statusStripMain.Items.Add(errorNoticeLabel);
            }
            if (!Menu_StatusBar.Checked && !statusStripMain.Visible)
            {
                // The operator has hidden the status bar (View > Status Bar), so the notice would not
                // be seen: show the bar while the notice is up. The menu check stays as the operator
                // set it, and the bar is hidden again when the notice is dismissed.
                statusStripShownForNotice = true;
                statusStripMain.Visible = true;
            }
            errorNoticeCount++;
            string shortMessage = (message ?? "").Replace("\r", " ").Replace("\n", " ").Trim();
            if (shortMessage.Length > 500)
            {
                shortMessage = shortMessage.Substring(0, 500);
            }
            // The newest message is shown: a failure that repeats (a timer, a paint) leaves the text as
            // it is and only raises the count.
            errorNoticeMessage = shortMessage;
            errorNoticeLabel.ToolTipText = UiText.Format(nameof(FrmMain), "ErrorNoticeTip", ErrorNoticeText(errorNoticeMessage));
            errorNoticeLabel.Visible = true;
            SetStatusbarSize();
        }
        catch
        {
        }
    }

    // True while the status bar is shown only because of the error notice (the operator hid it).
    private bool statusStripShownForNotice;

    /// <summary>
    /// Hides the status bar again if the notice had shown it. Setting Visible makes the form lay
    /// out its docked panels again, as View > Status Bar does.
    /// </summary>
    private void HideStatusStripShownForNotice()
    {
        if (statusStripShownForNotice)
        {
            statusStripShownForNotice = false;
            statusStripMain.Visible = Menu_StatusBar.Checked;
        }
    }

    private string ErrorNoticeText(string shownMessage)
    {
        return UiText.Format(nameof(FrmMain), "ErrorNotice", errorNoticeCount, shownMessage, ErrorNoticeLogName);
    }

    private int NoticeTextWidth(string text)
    {
        // Label padding plus a few pixels for the text renderer's own margins.
        return TextRenderer.MeasureText(text, errorNoticeLabel.Font, Size.Empty, NoticeTextFlags).Width + errorNoticeLabel.Padding.Horizontal + 6;
    }

    /// <summary>
    /// Notice text that fits <paramref name="width"/>: the full text, or the message cut and ended
    /// with an ellipsis, or (when even the count and suffix do not fit) the whole text cut.
    /// </summary>
    private string FitErrorNoticeText(int width)
    {
        string full = ErrorNoticeText(errorNoticeMessage);
        if (NoticeTextWidth(full) <= width)
        {
            return full;
        }
        const string Ellipsis = "…";
        if (NoticeTextWidth(ErrorNoticeText(Ellipsis)) <= width)
        {
            return ErrorNoticeText(errorNoticeMessage.Substring(0, LongestFittingLength(errorNoticeMessage.Length, n => ErrorNoticeText(errorNoticeMessage.Substring(0, n).TrimEnd() + Ellipsis), width)).TrimEnd() + Ellipsis);
        }
        return string.Concat(full.AsSpan(0, LongestFittingLength(full.Length, n => string.Concat(full.AsSpan(0, n), Ellipsis), width)), Ellipsis);
    }

    private int LongestFittingLength(int maxLength, Func<int, string> textOfLength, int width)
    {
        // Binary search for the longest n whose text fits; 0 when none does.
        int low = 0;
        int high = maxLength;
        while (low < high)
        {
            int mid = (low + high + 1) / 2;
            if (NoticeTextWidth(textOfLength(mid)) <= width)
            {
                low = mid;
            }
            else
            {
                high = mid - 1;
            }
        }
        return low;
    }

    internal void ShowStatusBarSummary()
    {
        string paneText = "";
        if (!IsSelectedTab(tabControlSource, "tabBibles"))
        {
            paneText = (IsSelectedTab(tabControlSource, "tabFiles") ? UiText.Format(nameof(FrmMain), "StatusInfoScreens", InfoScreenList.Items.Count) : ((!IsSelectedTab(tabControlSource, "tabMedia")) ? UiText.Format(nameof(FrmMain), "StatusFolder", SongFolderCountText()) : UiText.Format(nameof(FrmMain), "StatusMedia", MediaList.Items.Count)));
        }
        else if (BibleText.Text != "")
        {
            paneText = UiText.Format(nameof(FrmMain), "StatusVerses", Gf.HB_VersesLocation[0].Version);
        }
        else if (Gf.BibleVersions.Count > 0)
        {
            paneText = UiText.Format(nameof(FrmMain), "StatusVerses", 0);
        }
        if (Gf.OpenLists.Mode == UsageMode.Worship)
        {
            paneText += UiText.Format(nameof(FrmMain), (WorshipListItems.Items.Count < 1) ? "StatusWorshipItem" : "StatusWorshipItems", WorshipListItems.Items.Count);
        }
        else if (Gf.OpenLists.Mode == UsageMode.PraiseBook)
        {
            paneText += UiText.Format(nameof(FrmMain), (PraiseBookItems.Items.Count < 1) ? "StatusPraiseBookItem" : "StatusPraiseBookItems", PraiseBookItems.Items.Count);
        }
        statusStripMain.Items[0].Text = paneText;
        paneText = "";
        if (Gf.PreviewItem.Source == ItemSource.SongsList)
        {
            if (Gf.PreviewItem.Type == "D" && Gf.PreviewItem.FolderNo > 0)
            {
                paneText = paneText + " " + Gf.Folders[Gf.PreviewItem.FolderNo].Name;
            }
        }
        else if (Gf.PreviewItem.Source == ItemSource.ExternalFileInfoScreen)
        {
            paneText += InfoScreenFolder.Text;
        }
        else if (Gf.PreviewItem.Source == ItemSource.ExternalFileMedia)
        {
            paneText += MediaFolder.Text;
        }
        else if (Gf.PreviewItem.Source == ItemSource.ExternalFilePowerpoint)
        {
            paneText += PowerpointFolder.Text;
        }
        else if (Gf.PreviewItem.Source == ItemSource.HolyBible)
        {
            paneText += UiText.Get(nameof(FrmMain), "SourceBible");
        }
        else if (Gf.PreviewItem.Source == ItemSource.WorshipList)
        {
            paneText += UiText.Get(nameof(FrmMain), "SourceWorship");
            if (Gf.PreviewItem.Type == "D" && Gf.PreviewItem.FolderNo > 0)
            {
                paneText = paneText + " (" + Gf.Folders[Gf.PreviewItem.FolderNo].Name + ")";
            }
        }
        else if (Gf.PreviewItem.Source == ItemSource.PraiseBook)
        {
            paneText += UiText.Get(nameof(FrmMain), "SourcePraiseBook");
            if (Gf.PreviewItem.Type == "D" && Gf.PreviewItem.FolderNo > 0)
            {
                paneText = paneText + " (" + Gf.Folders[Gf.PreviewItem.FolderNo].Name + ")";
            }
        }
        else
        {
            paneText = (paneText ?? "");
        }
        statusStripMain.Items[1].Text = paneText + ((Gf.PreviewItem.User_Reference != "") ? (" [" + Gf.PreviewItem.User_Reference + "]") : "") + ((Gf.PreviewItem.Book_Reference != "") ? (" [" + Gf.PreviewItem.Book_Reference + "]") : "") + " " + KeyCapoText;
        statusStripMain.Items[1].ToolTipText = statusStripMain.Items[1].Text;
        (StatusBarOutputPaneMess, _readyTold) = (ShowStatusBarOutputArea(), false);
        SetStatusBarMediaTimings();
        SetStatusbarSize();
    }

    private bool _readyTold; // the output pane tells what is ready, not where the output item is

    /// <summary>With no show an item sent is only prepared: said in the output pane until it has something newer to tell (a141, Axicultus' status line).</summary>
    // andNext: the send that moves on tells it in a show too, but not over the news of a file that is missing.
    internal void TellReady(string nextTitle = "", bool andNext = false)
    {
        if (Gf.OutputItem.ItemID == "" || Gf.OutputItem.Type == "G") return;
        if (Gf.Show.Running && (!andNext || (Gf.OutputItem.Type == "M" && !Gf.MediaIsThere(Gf.OutputItem.ItemID)))) return;
        (StatusBarOutputPaneMess, _readyTold) = (nextTitle == "" ? UiText.Format(nameof(FrmMain), "OutputReady", Gf.OutputItem.Title)
            : UiText.Format(nameof(FrmMain), "OutputReadyNextPreview", Gf.OutputItem.Title, nextTitle), !Gf.Show.Running);
        SetStatusBarMediaTimings();
    }

    private string ShowStatusBarOutputArea()
    {
        string outputText = "";
        if (Gf.OutputItem.CurItemNo < 1)
        {
            if (Gf.OutputItem.ItemID != "")
            {
                string previousText = outputText;
                outputText = UiText.Format(nameof(FrmMain), "StatusAdHocSlide", previousText, Gf.OutputItem.CurSlide, Gf.OutputItem.TotalSlides);
            }
            else
            {
                outputText = (outputText ?? "");
            }
        }
        else
        {
            // Worship list item: its position in the list, its title and the slide (daniel, 2022-04-01).
            string previousText = outputText;
            outputText = $"[{Convert.ToString(Gf.OutputItem.CurItemNo)}/{WorshipListItems.Items.Count}] {Gf.OutputItem.Title} {previousText}{Gf.OutputItem.CurSlide}/{Gf.OutputItem.TotalSlides} ";
        }
        string gapText = Gf.Flow.GapItemOption switch
        {
            GapType.Black => UiText.Get(nameof(FrmMain), "StatusGapBlack"),
            GapType.Default => UiText.Get(nameof(FrmMain), "StatusGapDefault"),
            GapType.User => UiText.Get(nameof(FrmMain), "StatusGapUser"),
            _ => ""
        };
        outputText += ((gapText != "") ? (((outputText == "") ? "" : " ") + gapText) : "");
        statusStripMain.Items[2].Image = (Gf.OutputScreen.Dual ? DualMonIcon : SingleMonIcon);
        statusStripMain.Items[2].Text = outputText;
        statusStripMain.Items[2].ToolTipText = Gf.OutputScreen.MonitorText;
        if (Gf.Shortcuts.KeyboardOption == 1)
        {
            statusStripMain.Items[3].Image = Keyboard1Icon;
            statusStripMain.Items[3].ToolTipText = UiText.Get(nameof(FrmMain), "AlternateKeys");
        }
        else
        {
            statusStripMain.Items[3].Image = null;
            statusStripMain.Items[3].ToolTipText = "";
        }
        return outputText;
    }

    private void SetStatusBarMediaTimings()
    {
        string mediaTimings = "";
        if (Gf.Show.Running)
        {
            if (_readyTold) (StatusBarOutputPaneMess, _readyTold) = (ShowStatusBarOutputArea(), false); // (it is live now)
            // (the live camera's state in the media timings' place: connected, not connected, in use)
            mediaTimings = Gf.ShowLiveCam ? CaptureDevices.StatusText : RemoteControlLiveShow(LiveShowAction.Remote_GetMediaTimings);
            // (the live item's camera, by its device's name, a140)
            if (!Gf.ShowLiveCam && LiveShow?.MediaPlayer is { CameraStatus.Length: > 0 } camera)
                mediaTimings = mediaTimings == "" ? camera.CameraStatus : mediaTimings + " · " + camera.CameraStatus;
            // (an item's capture number just bound to a camera: said for a few seconds)
            string bound = CaptureDevices.BoundNotice;
            if (bound != "") mediaTimings = mediaTimings == "" ? bound : mediaTimings + " · " + bound;
        }
        statusStripMain.Items[2].Text = MediaStatusText(StatusBarOutputPaneMess, mediaTimings, _mediaPlayerWindow is { IsDisposed: false } player ? player.UnseenFile : null);
    }

    /// <summary>The output pane's text with the live item's media timings and the sound file playing with no window (a116), if any.</summary>
    internal static string MediaStatusText(string pane, string timings, string soundFile)
    {
        string sound = soundFile == null ? "" : UiText.Format(nameof(FrmMain), "SoundFilePlaying", System.IO.Path.GetFileName(soundFile));
        return string.Join(" - ", new[] { pane, sound, timings }.Where(part => !string.IsNullOrEmpty(part)));
    }

    private void SetStatusbarSize()
    {
        // Room the strip lays its items out in: the client width less the strip's padding (its
        // right padding holds the sizing grip) and the items' margins, less 1 px: the strip's table
        // layout does not place an item that ends exactly at the edge (measured). The old fixed
        // "- 16" was 3 px short of the designer padding (1 + 18), so the output monitor pane and the
        // keyboard pane after it were not placed at all.
        int room = statusStripMain.DisplayRectangle.Width - 1;
        foreach (ToolStripItem item in statusStripMain.Items)
        {
            if (item.Available)
            {
                room -= item.Margin.Horizontal;
            }
        }
        int summaryWidth = splitContainerMain.Panel1.Width + 1;
        int keyboardWidth = (Gf.Shortcuts.KeyboardOption == 1) ? 40 : 0;
        // a073: no preview column; the preview pane shares the output column's width with the output pane.
        int previewWidth = Math.Max(0, (room - summaryWidth - keyboardWidth) / 2);
        int noticeWidth = 0;
        // Available, not Visible: Visible reads false while the strip has no room to place the label.
        if (errorNoticeLabel != null && errorNoticeLabel.Available)
        {
            // The notice takes at most half the strip and never more than is left once the output
            // pane has its minimum; the summary and preview panes shrink to make room for it first.
            int wanted = Math.Max(0, Math.Min(NoticeTextWidth(ErrorNoticeText(errorNoticeMessage)), room / 2));
            int paneMin = LogicalToDeviceUnits(PaneMinWidth);
            int shortage = wanted - (room - summaryWidth - previewWidth - keyboardWidth - LogicalToDeviceUnits(OutputPaneMinWidth));
            if (shortage > 0)
            {
                int cut = Math.Min(shortage, Math.Max(previewWidth - paneMin, 0));
                previewWidth -= cut;
                shortage -= cut;
            }
            if (shortage > 0)
            {
                int cut = Math.Min(shortage, Math.Max(summaryWidth - paneMin, 0));
                summaryWidth -= cut;
                shortage -= cut;
            }
            noticeWidth = Math.Max(0, wanted - Math.Max(shortage, 0));
            errorNoticeLabel.Width = noticeWidth;
            string noticeText = FitErrorNoticeText(noticeWidth);
            if (errorNoticeLabel.Text != noticeText)
            {
                errorNoticeLabel.Text = noticeText;
            }
        }
        statusStripMain.Items[0].Width = summaryWidth;
        statusStripMain.Items[1].Width = previewWidth;
        statusStripMain.Items[3].Width = keyboardWidth;
        int outputWidth = room - (summaryWidth + previewWidth + keyboardWidth + noticeWidth);
        statusStripMain.Items[2].Width = ((outputWidth > 0) ? outputWidth : 0);
    }

    private int GetImagesPanelWidth()
    {
        return (SongsList.Width - 25 - 5 * (Gf.ThumbImagesPerRow - 1)) / Gf.ThumbImagesPerRow;
    }

    private void FormatBackgroundThumbContainers() => LoadBackgroundThumbImages();

    private void FormatExternalPowerpointThumbContainers() => LoadExternalPowerpointThumbImages(0);

    private void SetWorshipPraiseListColWidth()
    {
        if (WorshipListItems.Columns.Count > 0)
        {
            WorshipListItems.Columns[0].Width = ((WorshipListItems.Width - 25 >= 0) ? (WorshipListItems.Width - 25) : 0);
        }
        if (PraiseBookItems.Items.Count > 0)
        {
            PraiseBookItems.Columns[2].Width = ((PraiseBookItems.Width - PraiseBookItems.Columns[1].Width - 25 >= 0) ? (PraiseBookItems.Width - PraiseBookItems.Columns[1].Width - 25) : 0);
        }
    }

    private void BuildVerseButtons(SongSettings InItem)
    {
        BuildVerseButtons(InItem, Reset: false);
    }

    private void BuildVerseButtons(SongSettings InItem, bool Reset)
    {
        if (InItem.OutputStyleScreen)
        {
            BuildOutputVerseButtons(Reset);
        }
        else
        {
            BuildPreviewVerseButtons(Reset);
        }
    }

    private void BuildOutputVerseButtons()
    {
        BuildOutputVerseButtons(Reset: false);
    }

    private void BuildOutputVerseButtons(bool Reset)
    {
        OutputBtnVersePreChorus.Visible = false;
        OutputBtnVersePreChorus2.Visible = false;
        OutputBtnVerseChorus.Visible = false;
        OutputBtnVerseChorus2.Visible = false;
        OutputBtnVerseBridge.Visible = false;
        OutputBtnVerseBridge2.Visible = false;
        OutputBtnVerseEnding.Visible = false;
        if (Reset)
        {
            OutputBtnVerse1.Visible = false;
            OutputBtnVerse2.Visible = false;
            OutputBtnVerse3.Visible = false;
            OutputBtnVerse4.Visible = false;
            OutputBtnVerse5.Visible = false;
            OutputBtnVerse6.Visible = false;
            OutputBtnVerse7.Visible = false;
            OutputBtnVerse8.Visible = false;
            OutputBtnVerse9.Visible = false;
            return;
        }
        OutputBtnVerse1.Visible = ((Gf.OutputItem.SongVerses[1] > 0) ? true : false);
        OutputBtnVerse2.Visible = ((Gf.OutputItem.SongVerses[2] > 0) ? true : false);
        OutputBtnVerse3.Visible = ((Gf.OutputItem.SongVerses[3] > 0) ? true : false);
        OutputBtnVerse4.Visible = ((Gf.OutputItem.SongVerses[4] > 0) ? true : false);
        OutputBtnVerse5.Visible = ((Gf.OutputItem.SongVerses[5] > 0) ? true : false);
        OutputBtnVerse6.Visible = ((Gf.OutputItem.SongVerses[6] > 0) ? true : false);
        OutputBtnVerse7.Visible = ((Gf.OutputItem.SongVerses[7] > 0) ? true : false);
        OutputBtnVerse8.Visible = ((Gf.OutputItem.SongVerses[8] > 0) ? true : false);
        OutputBtnVerse9.Visible = ((Gf.OutputItem.SongVerses[9] > 0) ? true : false);
        bool hasChorus = false;
        bool hasBridge = false;
        bool hasBridge2 = false;
        bool hasChorus2 = false;
        bool hasEnding = false;
        bool hasPreChorus = false;
        bool hasPreChorus2 = false;
        for (int i = 1; i <= Gf.OutputItem.TotalSlides; i++)
        {
            if (Gf.OutputItem.Slide[i, 0] == 111)
            {
                hasPreChorus = true;
            }
            if (Gf.OutputItem.Slide[i, 0] == 112)
            {
                hasPreChorus2 = true;
            }
            if (Gf.OutputItem.Slide[i, 0] == 0)
            {
                hasChorus = true;
            }
            if (Gf.OutputItem.Slide[i, 0] == 102)
            {
                hasChorus2 = true;
            }
            if (Gf.OutputItem.Slide[i, 0] == 100)
            {
                hasBridge = true;
            }
            if (Gf.OutputItem.Slide[i, 0] == 103)
            {
                hasBridge2 = true;
            }
            if (Gf.OutputItem.Slide[i, 0] == 101)
            {
                hasEnding = true;
            }
        }
        if (hasPreChorus)
        {
            OutputBtnVersePreChorus.Visible = true;
        }
        if (hasPreChorus2)
        {
            OutputBtnVersePreChorus2.Visible = true;
        }
        if (hasChorus)
        {
            OutputBtnVerseChorus.Visible = true;
        }
        if (hasChorus2)
        {
            OutputBtnVerseChorus2.Visible = true;
        }
        if (hasBridge)
        {
            OutputBtnVerseBridge.Visible = true;
        }
        if (hasBridge2)
        {
            OutputBtnVerseBridge2.Visible = true;
        }
        if (hasEnding)
        {
            OutputBtnVerseEnding.Visible = true;
        }
    }

    private void BuildPreviewVerseButtons()
    {
        BuildPreviewVerseButtons(Reset: false);
    }

    private void BuildPreviewVerseButtons(bool Reset)
    {
        PreviewBtnVersePreChorus.Visible = false;
        PreviewBtnVersePreChorus2.Visible = false;
        PreviewBtnVerseChorus.Visible = false;
        PreviewBtnVerseChorus2.Visible = false;
        PreviewBtnVerseBridge.Visible = false;
        PreviewBtnVerseBridge2.Visible = false;
        PreviewBtnVerseEnding.Visible = false;
        if (Reset)
        {
            PreviewBtnVerse1.Visible = false;
            PreviewBtnVerse2.Visible = false;
            PreviewBtnVerse3.Visible = false;
            PreviewBtnVerse4.Visible = false;
            PreviewBtnVerse5.Visible = false;
            PreviewBtnVerse6.Visible = false;
            PreviewBtnVerse7.Visible = false;
            PreviewBtnVerse8.Visible = false;
            PreviewBtnVerse9.Visible = false;
            return;
        }
        PreviewBtnVerse1.Visible = ((Gf.PreviewItem.SongVerses[1] > 0) ? true : false);
        PreviewBtnVerse2.Visible = ((Gf.PreviewItem.SongVerses[2] > 0) ? true : false);
        PreviewBtnVerse3.Visible = ((Gf.PreviewItem.SongVerses[3] > 0) ? true : false);
        PreviewBtnVerse4.Visible = ((Gf.PreviewItem.SongVerses[4] > 0) ? true : false);
        PreviewBtnVerse5.Visible = ((Gf.PreviewItem.SongVerses[5] > 0) ? true : false);
        PreviewBtnVerse6.Visible = ((Gf.PreviewItem.SongVerses[6] > 0) ? true : false);
        PreviewBtnVerse7.Visible = ((Gf.PreviewItem.SongVerses[7] > 0) ? true : false);
        PreviewBtnVerse8.Visible = ((Gf.PreviewItem.SongVerses[8] > 0) ? true : false);
        PreviewBtnVerse9.Visible = ((Gf.PreviewItem.SongVerses[9] > 0) ? true : false);
        bool hasChorus = false;
        bool hasBridge = false;
        bool hasBridge2 = false;
        bool hasChorus2 = false;
        bool hasEnding = false;
        bool hasPreChorus = false;
        bool hasPreChorus2 = false;
        for (int i = 1; i <= Gf.PreviewItem.TotalSlides; i++)
        {
            if (Gf.PreviewItem.Slide[i, 0] == 111)
            {
                hasPreChorus = true;
            }
            if (Gf.PreviewItem.Slide[i, 0] == 112)
            {
                hasPreChorus2 = true;
            }
            if (Gf.PreviewItem.Slide[i, 0] == 0)
            {
                hasChorus = true;
            }
            if (Gf.PreviewItem.Slide[i, 0] == 102)
            {
                hasChorus2 = true;
            }
            if (Gf.PreviewItem.Slide[i, 0] == 100)
            {
                hasBridge = true;
            }
            if (Gf.PreviewItem.Slide[i, 0] == 103)
            {
                hasBridge2 = true;
            }
            if (Gf.PreviewItem.Slide[i, 0] == 101)
            {
                hasEnding = true;
            }
        }
        if (hasPreChorus)
        {
            PreviewBtnVersePreChorus.Visible = true;
        }
        if (hasPreChorus2)
        {
            PreviewBtnVersePreChorus2.Visible = true;
        }
        if (hasChorus)
        {
            PreviewBtnVerseChorus.Visible = true;
        }
        if (hasChorus2)
        {
            PreviewBtnVerseChorus2.Visible = true;
        }
        if (hasBridge)
        {
            PreviewBtnVerseBridge.Visible = true;
        }
        if (hasBridge2)
        {
            PreviewBtnVerseBridge2.Visible = true;
        }
        if (hasEnding)
        {
            PreviewBtnVerseEnding.Visible = true;
        }
    }

    private void UpdateFormatData()
    {
        UpdateFormatData(StartAtFirstSlide: true);
    }

    private void UpdateFormatData(bool StartAtFirstSlide)
    {
        UpdateFormatData(StartAtFirstSlide, ImageTransitionControl.TransitionAction.None);
    }

    private void UpdateFormatData(bool StartAtFirstSlide, ImageTransitionControl.TransitionAction TransitionAction)
    {
        Gf.PreviewItem.Format.FormatString = ((!Ind_checkBox.Checked) ? "" : GetNewFormatString());
        if (Gf.PreviewItem.Type == "I")
        {
            SaveInfoFilePreview(ReloadImageData: false);
        }
        if (Gf.PreviewItem.Source == ItemSource.WorshipList)
        {
            int selectedIndex = Gf.GetSelectedIndex(WorshipListItems);
            if (selectedIndex < 0)
            {
                return;
            }
            WorshipListItems.Items[selectedIndex].SubItems[2].Text = Gf.PreviewItem.Format.FormatString;
            Gf.SaveFormatStringToDatabase(Gf.PreviewItem.ItemID, Gf.PreviewItem.Format.FormatString);
            SaveWorshipList();
        }
        else if (Gf.PreviewItem.Source == ItemSource.SongsList)
        {
            Gf.SaveFormatStringToDatabase(Gf.PreviewItem.ItemID, Gf.PreviewItem.Format.FormatString);
        }
        else if (Gf.PreviewItem.Source == ItemSource.HolyBible)
        {
            HB_CurSelectedFormat = Gf.PreviewItem.Format.FormatString;
        }
        if (StartAtFirstSlide)
        {
            ShowSong(Gf.PreviewItem, 0, TransitionAction);
        }
        else
        {
            RefreshSlidesFonts(Gf.PreviewItem, TransitionAction, keepShownLine: true); // a071: the slides can be cut otherwise
        }
        FormatLyricsContainers(Gf.PreviewItem);
        ApplyPreviewChangesToLive();
    }

    /// <summary>
    /// Whether <paramref name="item"/> is the item in the output: the same item from the same place, and on a worship list
    /// the same row (the same song on another row has a format of its own). a062.
    /// </summary>
    internal static bool IsOutputItem(SongSettings item, SongSettings output) =>
        !string.IsNullOrEmpty(output.ItemID) && item.Source == output.Source
        && string.Equals(item.Type + item.ItemID, output.Type + output.ItemID, StringComparison.OrdinalIgnoreCase)
        && (item.Source != ItemSource.WorshipList || item.CurItemNo == output.CurItemNo);

    /// <summary>
    /// a062: a change of the preview item's own format, made while that item is in the output, reaches the output column
    /// and the show at once, on the slide shown (the default format's changes do the same, RefreshDefaultOutput).
    /// </summary>
    private void ApplyPreviewChangesToLive()
    {
        // PowerPoint and media items are not redrawn: their format has no text, and a reload would restart them in the show.
        if (!IsOutputItem(Gf.PreviewItem, Gf.OutputItem) || Gf.OutputItem.Type is "P" or "M")
        {
            return;
        }
        Gf.LoadIndividualFormatData(Gf.OutputItem, Gf.PreviewItem.Format.FormatString);
        Gf.SetShowBackground(Gf.OutputItem, ref OutputScreen);
        SetItemFontSettings(Gf.OutputItem);
        // Another font size, or the chords shown or hidden, can give a text other pages: the output stays on its line (a071).
        Gf.FormatKeepingShownLine(Gf.OutputItem);
        Gf.KeepSlideInRange(Gf.OutputItem);
        ShowSlide(Gf.OutputItem, ImageTransitionControl.TransitionAction.None);
        FormatLyricsContainers(Gf.OutputItem);
        if (!Gf.Show.Running)
        {
            return;
        }
        if (Gf.OutputItem.CurItemNo == 0)
        {
            Gf.WorshipSongs[0].FormatString = Gf.PreviewItem.Format.FormatString; // (the show reads an ad hoc item's format there)
        }
        // The show loads the item again from the list (its format saved there) on the output's slide.
        Gf.Show.LastItemTransition = ImageTransitionControl.TransitionAction.None;
        RemoteControlLiveShow(LiveShowAction.Remote_SongReloaded);
    }

    private string GetNewFormatString()
    {
        int region1FontStyle = Gf.PreviewItem.Format.ShowFontBold[0] + Gf.PreviewItem.Format.ShowFontItalic[0] * 2 + Gf.PreviewItem.Format.ShowFontUnderline[0] * 4 + Gf.PreviewItem.Format.ShowFontBold[2] * 8 + Gf.PreviewItem.Format.ShowFontItalic[2] * 16 + Gf.PreviewItem.Format.ShowFontUnderline[2] * 32;
        int region2FontStyle = Gf.PreviewItem.Format.ShowFontBold[1] + Gf.PreviewItem.Format.ShowFontItalic[1] * 2 + Gf.PreviewItem.Format.ShowFontUnderline[1] * 4 + Gf.PreviewItem.Format.ShowFontBold[3] * 8 + Gf.PreviewItem.Format.ShowFontItalic[3] * 16 + Gf.PreviewItem.Format.ShowFontUnderline[3] * 32;
        int mediaFlags = Gf.PreviewItem.Format.MediaMute + Gf.PreviewItem.Format.MediaRepeat * 2 + Gf.PreviewItem.Format.MediaWidescreen * 4;
        int displayFlags = Gf.PreviewItem.Format.UseShadowFont * 2 + Gf.PreviewItem.Format.ShowNotations * 4 + Gf.PreviewItem.Format.ShowInterlace * 16 + Gf.PreviewItem.Format.UseOutlineFont * 32 + Gf.PreviewItem.Format.HideDisplayPanel * 64;
        StringBuilder stringBuilder = new();
        stringBuilder.Append(Convert.ToString(21) + "=" + Convert.ToString(Gf.PreviewItem.Format.ShowSongHeadings) + '>');
        stringBuilder.Append(Convert.ToString(23) + "=" + Convert.ToString(Gf.PreviewItem.Format.ShowSongHeadingsAlign) + '>');
        stringBuilder.Append(Convert.ToString(22) + "=" + displayFlags.ToString() + '>');
        stringBuilder.Append(Convert.ToString(25) + "=" + Convert.ToString(Gf.PreviewItem.Format.ShowLyrics) + '>');
        // SongFormat colours are already ARGB ints and are written as they are (the same values .ToArgb() gave before).
        stringBuilder.Append(Convert.ToString(26) + "=" + Convert.ToString(Gf.PreviewItem.Format.ShowScreenColour[0]) + '>');
        stringBuilder.Append(Convert.ToString(27) + "=" + Convert.ToString(Gf.PreviewItem.Format.ShowScreenColour[1]) + '>');
        stringBuilder.Append(Convert.ToString(28) + "=" + Gf.PreviewItem.Format.ShowScreenStyle.ToString() + '>');
        stringBuilder.Append(Convert.ToString(29) + "=" + Convert.ToString(Gf.PreviewItem.Format.ShowFontColour[0]) + '>');
        stringBuilder.Append(Convert.ToString(30) + "=" + Convert.ToString(Gf.PreviewItem.Format.ShowFontColour[1]) + '>');
        stringBuilder.Append(Convert.ToString(31) + "=" + Convert.ToString(Gf.PreviewItem.Format.ShowFontAlign[0]) + '>');
        stringBuilder.Append(Convert.ToString(32) + "=" + Convert.ToString(Gf.PreviewItem.Format.ShowFontAlign[1]) + '>');
        stringBuilder.Append(Convert.ToString(41) + "=" + region1FontStyle.ToString() + '>');
        stringBuilder.Append(Convert.ToString(42) + "=" + region2FontStyle.ToString() + '>');
        stringBuilder.Append(Convert.ToString(43) + "=" + Gf.PreviewItem.Format.ShowFontName[0] + '>');
        stringBuilder.Append(Convert.ToString(44) + "=" + Gf.PreviewItem.Format.ShowFontName[1] + '>');
        stringBuilder.Append(Convert.ToString(45) + "=" + Convert.ToString(Gf.PreviewItem.Format.ShowFontVPosition[0]) + '>');
        stringBuilder.Append(Convert.ToString(46) + "=" + Convert.ToString(Gf.PreviewItem.Format.ShowFontVPosition[1]) + '>');
        stringBuilder.Append(Convert.ToString(47) + "=" + Convert.ToString(Gf.PreviewItem.Format.ShowFontSize[0]) + '>');
        stringBuilder.Append(Convert.ToString(48) + "=" + Convert.ToString(Gf.PreviewItem.Format.ShowFontSize[1]) + '>');
        stringBuilder.Append(Convert.ToString(50) + "=" + Convert.ToString(Gf.PreviewItem.Format.MediaOption) + '>');
        stringBuilder.Append(Convert.ToString(51) + "=" + Gf.PreviewItem.Format.MediaLocation + '>');
        stringBuilder.Append(Convert.ToString(52) + "=" + Convert.ToString(Gf.PreviewItem.Format.MediaVolume) + '>');
        stringBuilder.Append(Convert.ToString(53) + "=" + Convert.ToString(Gf.PreviewItem.Format.MediaBalance) + '>');
        stringBuilder.Append(Convert.ToString(54) + "=" + mediaFlags.ToString() + '>');
        stringBuilder.Append(Convert.ToString(55) + "=" + Convert.ToString(Gf.PreviewItem.Format.MediaCaptureDeviceNumber) + '>');
        stringBuilder.Append(Convert.ToString(56) + "=" + Gf.PreviewItem.Format.MediaOutputMonitorName + '>');
        stringBuilder.Append(Convert.ToString(61) + "=" + Gf.PreviewItem.Format.BackgroundPicture + '>');
        stringBuilder.Append(Convert.ToString(62) + "=" + Convert.ToString((int)Gf.PreviewItem.Format.BackgroundMode) + '>');
        stringBuilder.Append(Convert.ToString(63) + "=" + Convert.ToString(Gf.PreviewItem.Format.ShowVerticalAlign) + '>');
        stringBuilder.Append(Convert.ToString(64) + "=" + Convert.ToString(Gf.PreviewItem.Format.ShowLeftMargin) + '>');
        stringBuilder.Append(Convert.ToString(65) + "=" + Convert.ToString(Gf.PreviewItem.Format.ShowRightMargin) + '>');
        stringBuilder.Append(Convert.ToString(66) + "=" + Convert.ToString(Gf.PreviewItem.Format.ShowBottomMargin) + '>');
        stringBuilder.Append(Convert.ToString(71) + "=" + Convert.ToString(Gf.PreviewItem.Format.TransposeOffset) + '>');
        stringBuilder.Append(Convert.ToString(72) + "=" + PreviewScreen.GetTransitionText(Gf.PreviewItem.Format.ShowItemTransition) + '>');
        stringBuilder.Append(Convert.ToString(73) + "=" + PreviewScreen.GetTransitionText(Gf.PreviewItem.Format.ShowSlideTransition) + '>');
        return stringBuilder.ToString();
    }

    private void UpdateFormatFields()
    {
        WriteDebugLog("UpdateFormatFields() called - Setting UpdatingFormatFields = true");
        UpdatingFormatFields = true;
        try
        {
            string alignItemName = "";
            Gf.AssignDropDownItem(SelectedMenuItemName: (Gf.PreviewItem.Format.ShowSongHeadings == 0) ? Ind_HeadNoTitles.Name : ((Gf.PreviewItem.Format.ShowSongHeadings != 1) ? Ind_HeadFirstScreen.Name : Ind_HeadAllTitles.Name), SelectedBtn: Ind_Head, InMenuItem1: Ind_HeadNoTitles, InMenuItem2: Ind_HeadAllTitles, InMenuItem3: Ind_HeadFirstScreen);
            Gf.AssignDropDownItem(SelectedMenuItemName: (Gf.PreviewItem.Format.ShowSongHeadingsAlign == 1) ? Ind_HeadAlignAsR2.Name : ((Gf.PreviewItem.Format.ShowSongHeadingsAlign == 2) ? Ind_HeadAlignLeft.Name : ((Gf.PreviewItem.Format.ShowSongHeadingsAlign == 3) ? Ind_HeadAlignCentre.Name : ((Gf.PreviewItem.Format.ShowSongHeadingsAlign != 4) ? Ind_HeadAlignAsR1.Name : Ind_HeadAlignRight.Name))), SelectedBtn: Ind_HeadAlign, InMenuItem1: Ind_HeadAlignAsR1, InMenuItem2: Ind_HeadAlignAsR2, InMenuItem3: Ind_HeadAlignLeft, InMenuItem4: Ind_HeadAlignCentre, InMenuItem5: Ind_HeadAlignRight);
            Ind_Shadow.Checked = ((Gf.PreviewItem.Format.UseShadowFont == 1) ? true : false);
            Ind_Outline.Checked = ((Gf.PreviewItem.Format.UseOutlineFont == 1) ? true : false);
            Gf.AssignDropDownItem(SelectedMenuItemName: (Gf.PreviewItem.Format.ShowLyrics == 0) ? Ind_ShowRegion1.Name : ((Gf.PreviewItem.Format.ShowLyrics != 1) ? Ind_ShowRegionBoth.Name : Ind_ShowRegion2.Name), SelectedBtn: Ind_Region, InMenuItem1: Ind_ShowRegion1, InMenuItem2: Ind_ShowRegion2, InMenuItem3: Ind_ShowRegionBoth);
            Gf.AssignDropDownItem(SelectedMenuItemName: (Gf.PreviewItem.Format.ShowVerticalAlign == 0) ? Ind_VAlignTop.Name : ((Gf.PreviewItem.Format.ShowVerticalAlign != 1) ? Ind_VAlignBottom.Name : Ind_VAlignCentre.Name), SelectedBtn: Ind_VAlign, InMenuItem1: Ind_VAlignTop, InMenuItem2: Ind_VAlignCentre, InMenuItem3: Ind_VAlignBottom);
            Ind_Interlace.Checked = ((Gf.PreviewItem.Format.ShowInterlace == 1) ? true : false);
            Ind_Notations.Checked = ((Gf.PreviewItem.Format.ShowNotations == 1) ? true : false);
            Ind_HideDisplayPanel.Checked = ((Gf.PreviewItem.Format.HideDisplayPanel == 1) ? true : false);
            Ind_LeftUpDown.Value = Gf.PreviewItem.Format.ShowLeftMargin;
            Ind_RightUpDown.Value = Gf.PreviewItem.Format.ShowRightMargin;
            Gf.UpdatePosUpDowns(Ind_Reg1TopUpDown, Ind_Reg2TopUpDown, Ind_BottomUpDown, ref Gf.PreviewItem.Format.ShowFontVPosition[0], ref Gf.PreviewItem.Format.ShowFontVPosition[1], Gf.PreviewItem.Format.ShowBottomMargin);
            Gf.AssignDropDownItem(SelectedMenuItemName: (Gf.PreviewItem.Format.BackgroundMode == ImageMode.Tile) ? Ind_ImageTile.Name : ((Gf.PreviewItem.Format.BackgroundMode != ImageMode.Centre) ? Ind_ImageBestFit.Name : Ind_ImageCentre.Name), SelectedBtn: Ind_ImageMode, InMenuItem1: Ind_ImageTile, InMenuItem2: Ind_ImageCentre, InMenuItem3: Ind_ImageBestFit);
            Ind_NoImage.Enabled = ((Gf.PreviewItem.Format.BackgroundPicture != "") ? true : false);
            Ind_BackColour.ForeColor = Color.FromArgb(Gf.PreviewItem.Format.ShowScreenColour[0]);
            Ind_R1Bold.Checked = ((Gf.PreviewItem.Format.ShowFontBold[0] > 0) ? true : false);
            Gf.AssignDropDownItem(SelectedMenuItemName: (Gf.PreviewItem.Format.ShowFontItalic[0] > 0 && Gf.PreviewItem.Format.ShowFontItalic[2] > 0) ? Ind_R1Italics1.Name : ((Gf.PreviewItem.Format.ShowFontItalic[2] <= 0) ? Ind_R1Italics0.Name : Ind_R1Italics2.Name), SelectedBtn: Ind_R1Italics, InMenuItem1: Ind_R1Italics0, InMenuItem2: Ind_R1Italics1, InMenuItem3: Ind_R1Italics2);
            Ind_R1Underline.Checked = ((Gf.PreviewItem.Format.ShowFontUnderline[0] > 0) ? true : false);
            alignItemName = ((Gf.PreviewItem.Format.ShowFontAlign[0] == 1) ? Ind_R1AlignLeft.Name : ((Gf.PreviewItem.Format.ShowFontAlign[0] != 2) ? Ind_R1AlignRight.Name : Ind_R1AlignCentre.Name));
            Ind_R1Colour.ForeColor = Color.FromArgb(Gf.PreviewItem.Format.ShowFontColour[0]);
            Gf.AssignDropDownItem(Ind_R1Align, alignItemName, Ind_R1AlignLeft, Ind_R1AlignCentre, Ind_R1AlignRight);
            Ind_Reg1FontsList.Text = Gf.PreviewItem.Format.ShowFontName[0];
            Ind_Reg1SizeUpDown.Value = Gf.PreviewItem.Format.ShowFontSize[0];
            Ind_R2Bold.Checked = ((Gf.PreviewItem.Format.ShowFontBold[1] > 0) ? true : false);
            Gf.AssignDropDownItem(SelectedMenuItemName: (Gf.PreviewItem.Format.ShowFontItalic[1] > 0 && Gf.PreviewItem.Format.ShowFontItalic[3] > 0) ? Ind_R2Italics1.Name : ((Gf.PreviewItem.Format.ShowFontItalic[3] <= 0) ? Ind_R2Italics0.Name : Ind_R2Italics2.Name), SelectedBtn: Ind_R2Italics, InMenuItem1: Ind_R2Italics0, InMenuItem2: Ind_R2Italics1, InMenuItem3: Ind_R2Italics2);
            Ind_R2Underline.Checked = ((Gf.PreviewItem.Format.ShowFontUnderline[1] > 0) ? true : false);
            alignItemName = ((Gf.PreviewItem.Format.ShowFontAlign[1] == 1) ? Ind_R2AlignLeft.Name : ((Gf.PreviewItem.Format.ShowFontAlign[1] != 2) ? Ind_R2AlignRight.Name : Ind_R2AlignCentre.Name));
            Ind_R2Colour.ForeColor = Color.FromArgb(Gf.PreviewItem.Format.ShowFontColour[1]);
            Gf.AssignDropDownItem(Ind_R2Align, alignItemName, Ind_R2AlignLeft, Ind_R2AlignCentre, Ind_R2AlignRight);
            Ind_Reg2FontsList.Text = Gf.PreviewItem.Format.ShowFontName[1];
            Ind_Reg2SizeUpDown.Value = Gf.PreviewItem.Format.ShowFontSize[1];
            Ind_TransItem.SelectedIndex = Gf.PreviewItem.Format.ShowItemTransition;
            Ind_TransSlides.SelectedIndex = Gf.PreviewItem.Format.ShowSlideTransition;
            AssignMediaText(Ind_AssignMedia, Gf.PreviewItem.Format.MediaOption);
        }
        catch (Exception ex)
        {
            WriteDebugLog($"ERROR in UpdateFormatFields(): {ex.Message}");
            throw;
        }
        finally
        {
            WriteDebugLog("UpdateFormatFields() completed - Setting UpdatingFormatFields = false");
            UpdatingFormatFields = false;
        }
    }

    //private void UpdateDefaultNoImageButton()
    //{
    //}

    private void UpdateBackgroundImageButtons(int InMode, int BackgroundImageMode)
    {
        if (BackgroundImageMode is < 0 or > 2)
        {
            return;
        }
        string imageModeItemName = "";
        if (InMode is 1 or 2)
        {
            imageModeItemName = "";
            if (!Ind_checkBox.Checked)
            {
                if (BackgroundImageMode.ToString() == Ind_ImageTile.Tag.ToString())
                {
                    imageModeItemName = "Ind_ImageTile";
                }
                else if (BackgroundImageMode.ToString() == Ind_ImageCentre.Tag.ToString())
                {
                    imageModeItemName = "Ind_ImageCentre";
                }
                else if (BackgroundImageMode.ToString() == Ind_ImageBestFit.Tag.ToString())
                {
                    imageModeItemName = "Ind_ImageBestFit";
                }
                if (imageModeItemName != "")
                {
                    Gf.AssignDropDownItem(Ind_ImageMode, imageModeItemName, Ind_ImageTile, Ind_ImageCentre, Ind_ImageBestFit);
                }
            }
        }
        if (InMode is 0 or 2)
        {
            imageModeItemName = "";
            if (BackgroundImageMode.ToString() == Def_ImageTile.Tag.ToString())
            {
                imageModeItemName = "Def_ImageTile";
            }
            else if (BackgroundImageMode.ToString() == Def_ImageCentre.Tag.ToString())
            {
                imageModeItemName = "Def_ImageCentre";
            }
            else if (BackgroundImageMode.ToString() == Def_ImageBestFit.Tag.ToString())
            {
                imageModeItemName = "Def_ImageBestFit";
            }
            if (imageModeItemName != "")
            {
                Gf.AssignDropDownItem(Def_ImageMode, imageModeItemName, Def_ImageTile, Def_ImageCentre, Def_ImageBestFit);
            }
        }
        UpdateDefaultNoImageButton();
    }

    // Extract and SaveImage moved to FrmMain.Logic.cs
    // Form1_Resize moved to FrmMain.Events.cs
    // ApplySplitterValues moved to FrmMain.Layout.cs


    // LiveShow_OnMessage moved to FrmMain.Events.cs
    // InitFormControls moved to FrmMain.Layout.cs
    // AlertWindow_OnMessage moved to FrmMain.Events.cs
    // Panel Resize methods and Click handlers moved to FrmMain.Events.cs
    // ResizeSampleScreen methods and Focus/SetArea methods moved to FrmMain.Layout.cs
    // SaveFormStateToRegistry moved to FrmMain.Logic.cs

    // Wired to SizeChanged, not Resize: TabControl raises Resize before it drops its cached
    // DisplayRectangle, so the toolbars would be placed for the previous width.
    private void tabControlSource_Resize(object sender, EventArgs e)
    {
        ResizetabControlSouceItems();
    }

    private void tabControlLists_Resize(object sender, EventArgs e)
    {
        ResizetabControlLists();
    }

    private void ConfigureSourceToolbars()
    {
        FitSourceToolbar(InfoScreentoolstrip2);
        FitSourceToolbar(toolStripPowerpoint2);
        FitSourceToolbar(toolStripFolders, SongFolder);
        FitSourceToolbar(InfoScreentoolstrip1, InfoScreenFolder);
        FitSourceToolbar(toolStripPowerpoint1, PowerpointFolder);
        FitSourceToolbar(toolStripMedia1, MediaFolder);
        FitSourceToolbar(toolStripImage1, ImagesFolder);
        FitSourceToolbar(toolStripBible2, BibleUserLookup);
        FitSourceToolbar(toolStripDefTemplates, DefApplyDefaultsBtn);
    }

    internal static void FitSourceToolbar(ToolStrip strip, Control headerField = null)
    {
        var host = strip.Parent;
        bool vertical = headerField == null;
        int slot = strip.LogicalToDeviceUnits(24);
        int height = headerField?.Height ?? slot;
        int icon = Math.Min(strip.LogicalToDeviceUnits(16), Math.Max(1, height - strip.LogicalToDeviceUnits(4)));
        strip.SuspendLayout();
        try
        {
            strip.AutoSize = false;
            strip.Padding = Padding.Empty;
            strip.Dock = DockStyle.Fill;
            strip.LayoutStyle = vertical ? ToolStripLayoutStyle.VerticalStackWithOverflow : ToolStripLayoutStyle.HorizontalStackWithOverflow;
            strip.ImageScalingSize = new Size(icon, icon);
            int totalWidth = 0;
            foreach (ToolStripItem item in strip.Items)
            {
                int width = slot + (item is ToolStripDropDownButton ? strip.LogicalToDeviceUnits(12) : 0);
                item.AutoSize = false;
                item.Padding = item.Margin = Padding.Empty;
                item.Size = new Size(width, height);
                item.ImageScaling = ToolStripItemImageScaling.SizeToFit;
                totalWidth += width;
            }
            host.Size = vertical ? new Size(slot, height * strip.Items.Count) : new Size(totalWidth, height);
            if (!vertical)
                host.Top = headerField.Top;
        }
        finally
        {
            strip.ResumeLayout(true);
        }
    }

    private void PlaceSourceToolbar(Control field, Panel toolbar)
    {
        int gap = LogicalToDeviceUnits(2);
        int availableWidth = tabControlSource.DisplayRectangle.Width;
        if (field.Parent.Dock == DockStyle.Top && field.Parent.Parent is TabPage page)
            availableWidth -= page.Padding.Horizontal;
        field.Width = Math.Max(0, availableWidth - field.Left - toolbar.Width - 2 * gap);
        toolbar.Location = new Point(field.Right + gap, field.Top);
    }

    private void ResizetabControlSouceItems()
    {
        FitSourceTabs();
        ResizeTabList(tabControlSource, SongsList, ToolBarMargin: false);
        // The find box above the song list (new look only) takes its height from the list (design D26).
        LayoutSongFind(listHeightIsBase: true);
        InfoScreenList.Height = PowerpointList.Height = tabControlSource.Height - 58;
        PlaceSourceToolbar(InfoScreenList, panelInfoScreen2);
        PlaceSourceToolbar(PowerpointList, panelPowerpoint2);
        ResizeTabList(tabControlSource, MediaList, ToolBarMargin: false);
        SetSongListColWidth();
        SetInfoScreenListColWidth();
        SetMediaListColWidth();
        SetPowerpointListColWidth();
        PlaceSourceToolbar(SongFolder, panelFolders);
        PlaceSourceToolbar(InfoScreenFolder, panelInfoScreen1);
        PlaceSourceToolbar(MediaFolder, panelMedia1);
        PlaceSourceToolbar(PowerpointFolder, panelExternalFiles1);
        PlaceSourceToolbar(ImagesFolder, panelImage1);
        if (tabControlSource.SelectedTab != null && tabControlSource.SelectedTab.Name == "tabImages")
        {
            LoadBackgroundThumbImages();
        }
        else
        {
            TabSourceImagesChanged = true;
        }
        if (IsSelectedTab(tabControlSource, "tabPowerpoint") && Gf.Lists.PowerpointListingStyle > 0)
        {
            LoadExternalPowerpointThumbImages(0);
            TabSourceExternalFilesChanged = false;
        }
        if (IsSelectedTab(tabControlSource, "tabFiles"))
        {
            TabSourceExternalFilesChanged = true;
        }
        int lookupWidth = tabControlSource.Width * 7 / 12;
        lookupWidth = ((lookupWidth < 60) ? 60 : lookupWidth);
        BookLookup.Width = lookupWidth;
        BibleUserLookup.Left = BookLookup.Left + BookLookup.Width + 2;
        PlaceSourceToolbar(BibleUserLookup, panelBible2);
        BibleText.Width = tabControlSource.Width - 15;
        BibleText.Height = tabControlSource.Height - 80;
        TabBibleVersions.Left = BibleText.Left;
        TabBibleVersions.Top = BibleText.Top + BibleText.Height;
        TabBibleVersions.Width = BibleText.Width;
        int availableWidth = tabControlSource.DisplayRectangle.Width - SystemInformation.VerticalScrollBarWidth;
        int contentWidth = Math.Max(DefgroupBox1.Width, DefApplyDefaultsBtn.Width + panelDefTemplate.Width);
        int groupBoxLeft = Math.Max(0, (availableWidth - contentWidth) / 2) + DefPanel.AutoScrollPosition.X;
        DefApplyDefaultsBtn.Left = groupBoxLeft;
        panelDefTemplate.Left = DefApplyDefaultsBtn.Left + DefApplyDefaultsBtn.Width;
        DefgroupBox1.Left = groupBoxLeft;
        DefgroupBox2.Left = groupBoxLeft;
        DefgroupBox3.Left = groupBoxLeft;
    }

    private void SetSongListColWidth()
    {
        if (SongsList.Columns.Count > 0)
        {
            SongsList.Columns[0].Width = ((SongsList.Width - SongsList.Columns[4].Width - 25 >= 0) ? (SongsList.Width - SongsList.Columns[4].Width - 25) : 0);
        }
    }

    private void SetInfoScreenListColWidth()
    {
        if (InfoScreenList.Columns.Count > 0)
        {
            InfoScreenList.Columns[0].Width = ((InfoScreenList.Width - 25 >= 0) ? (InfoScreenList.Width - 25) : 0);
        }
    }

    private void SetMediaListColWidth()
    {
        if (MediaList.Columns.Count > 0)
        {
            MediaList.Columns[0].Width = ((MediaList.Width - 25 >= 0) ? (MediaList.Width - 25) : 0);
        }
    }

    private void SetPowerpointListColWidth()
    {
        if (PowerpointList.Columns.Count > 0)
        {
            PowerpointList.Columns[0].Width = ((PowerpointList.Width - 25 >= 0) ? (PowerpointList.Width - 25) : 0);
        }
    }

    private void ResizetabControlLists()
    {
        ResizeTabList(tabControlLists, WorshipListItems, ToolBarMargin: true);
        PlaceSessionNotes();
        ResizeComboAndToolBar(tabControlLists, SessionList, panelWorshipList1);
        RelocateRightToolBar(WorshipListItems, panelWorshipList2);
        ResizeTabList(tabControlLists, PraiseBookItems, ToolBarMargin: true);
        ResizeComboAndToolBar(tabControlLists, PraiseBook, panelPraiseBook1);
        RelocateRightToolBar(PraiseBookItems, panelPraiseBook2);
        SetWorshipPraiseListColWidth();
    }

    private static void ResizeTabList(TabControl InTabControl, ListView InList, bool ToolBarMargin)
    {
        InList.Height = InTabControl.Height - 58;
        InList.Width = InTabControl.Width - (ToolBarMargin ? 42 : 15);
        InList.Width = ((InList.Width < 60) ? 60 : InList.Width);
    }

    private static void ResizeComboAndToolBar(TabControl InTabControl, ComboBox InCombo)
    {
        Panel InToolBarPanel = new();
        InToolBarPanel.Width = 0;
        InToolBarPanel.Height = 1;
        ResizeComboAndToolBar(InTabControl, InCombo, InToolBarPanel);
    }

    private static void ResizeComboAndToolBar(TabControl InTabControl, ComboBox InCombo, Panel InToolBarPanel)
    {
        InCombo.Width = InTabControl.Width - (InToolBarPanel.Width + 15);
        InCombo.Width = ((InCombo.Width < 60) ? 60 : InCombo.Width);
        InToolBarPanel.Left = InCombo.Left + InCombo.Width + 1;
    }

    private static void RelocateRightToolBar(ListView InListView, Panel InToolBarPanel)
    {
        InToolBarPanel.Left = InListView.Left + InListView.Width + 3;
    }

    private void PostitionBlackClearGapLabels()
    {
        if (Gf.Show.Black)
        {
            labelBlackScreen.Left = 0;
        }
        labelBlackScreen.Visible = (Gf.Show.Black ? true : false);
        if (Gf.Show.Clear)
        {
            labelHideText.Left = (Gf.Show.Black ? labelBlackScreen.Width : 0);
        }
        labelHideText.Visible = (Gf.Show.Clear ? true : false);
        if (Gf.OutputItem.Type == "G")
        {
            labelGapItem.Left = (Gf.Show.Black ? labelBlackScreen.Width : 0) + (Gf.Show.Clear ? labelHideText.Width : 0);
        }
        labelGapItem.Visible = ((Gf.OutputItem.Type == "G") ? true : false);
        ResizeOutputBottomPanel();
        RefreshLiveIndicators();
    }

    private void SetTabsVisibility()
    {
        SetOneTab(tabControlSource, tabPowerpoint, Gf.OperatorScreen.UsePowerpointTab, tabFiles.Name);
        SetOneTab(tabControlSource, tabMedia, Gf.OperatorScreen.UseMediaTab, tabImages.Name);
        FitSourceTabs();
        ResizePreviewBottomPanel();
        ResizeOutputBottomPanel();
    }

    private bool fittingSourceTabs;

    // The source tabs share the strip's width, so every tab name shows without the scroll arrows (a061). When the strip is
    // too narrow for the longest name, the tabs size to their names again and the strip scrolls.
    private void FitSourceTabs()
    {
        int count = tabControlSource.TabCount;
        if (count == 0 || fittingSourceTabs)
            return;
        int height = tabControlSource.ItemSize.Height; // (the measured tab height until the first fit, then the fixed one)
        if (height <= 0)
            return;
        // Setting ItemSize nudges the control's size, which raises Resize and comes back here: one fit at a time.
        fittingSourceTabs = true;
        try
        {
            int width = (tabControlSource.ClientSize.Width - LogicalToDeviceUnits(4)) / count;
            int longest = 0;
            foreach (TabPage page in tabControlSource.TabPages)
                longest = Math.Max(longest, TextRenderer.MeasureText(page.Text, tabControlSource.Font, Size.Empty, TextFormatFlags.NoPadding).Width);
            if (width < longest + LogicalToDeviceUnits(4))
            {
                tabControlSource.SizeMode = TabSizeMode.Normal;
                return;
            }
            tabControlSource.SizeMode = TabSizeMode.Fixed;
            if (tabControlSource.ItemSize != new System.Drawing.Size(width, height))
                tabControlSource.ItemSize = new System.Drawing.Size(width, height);
        }
        finally
        {
            fittingSourceTabs = false;
        }
    }

    internal static void SetOneTab(TabControl tabs, TabPage page, bool visible, string insertAfterTabName)
    {
        if (!visible)
        {
            if (tabs.TabPages.Contains(page)) tabs.TabPages.Remove(page);
            return;
        }
        if (tabs.TabPages.Contains(page)) return;

        int anchor = tabs.TabPages.IndexOfKey(insertAfterTabName);
        tabs.TabPages.Insert(anchor < 0 ? tabs.TabCount : anchor + 1, page);
    }
}
