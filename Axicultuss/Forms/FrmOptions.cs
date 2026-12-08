//using NetOffice.DAOApi;
using System;
using System.ComponentModel;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
using Axicultus.Util;
using Axicultus.Module;
using Axicultus.Global;
using Axicultus.Localization;
using Axicultus.SQLite;
using System.Collections.Generic;

namespace Axicultus;

public partial class FrmOptions : Form
{
    private static int Options_SelectedTabIndex = 0;

    private const int SampleSplitterTop = 6;

    private const int SampleSplitterBottom = 117;

    private int CurFolder;

    private bool InitFormLoad = true;

    private float SampleSplitterVerticalIncrement = 0.96f;

    private float SampleSplitterHorizontalIncrement = 1.4f;

    // Slots 1–40 are cloned on load and written back on OK. Slot 0 has its own defaults.
    private readonly FolderSettings[] tempFolders = new FolderSettings[Gf.MAXSONGSFOLDERS];

    private int[,] tempShowFontVPositionMax = new int[Gf.MAXSONGSFOLDERS, 2];

    private int[,] tempShowFontVPositionMin = new int[Gf.MAXSONGSFOLDERS, 2];

    private bool LoadTempPos = false;

    private BibleVersionCatalog originalBibleVersions;

    // What OK changed, for FrmMain to refresh.
    internal bool MediaDirChanged { get; private set; }
    internal bool FolderListChanged { get; private set; }
    internal bool FolderFormatChanged { get; private set; }
    internal bool BibleListChanged { get; private set; }
    internal bool MaxHistoryListChanged { get; private set; }
    internal bool PreviewAreaChanged { get; private set; }
    internal bool DMChanged { get; private set; }

    private readonly int selectedFolder;

    public FrmOptions(int selectedFolder = 1)
    {
        this.selectedFolder = selectedFolder;
        tempFolders[0] = new FolderSettings { Name = null };
        InitializeComponent();
        UiText.ApplyTo(this);
        // The designer's items, by position (the code reads SelectedIndex only).
        ComboLyricsHeading.Items[0] = UiText.Get(nameof(FrmOptions), "HeadingRegion1Only");
        ComboLyricsHeading.Items[1] = UiText.Get(nameof(FrmOptions), "HeadingRegion1PlusFormatting");
        ComboLyricsHeading.Items[2] = UiText.Get(nameof(FrmOptions), "HeadingFormattingOnly");
        InitModernUi();
    }

    private string _powerPointSourceFolder;
    private string _mediaSourceFolder;

    private void BrowseSourceFolder_Click(object sender, EventArgs e)
    {
        bool powerPoint = sender == choosePowerPointFolder;
        using var picker = new FolderBrowserDialog
        {
            Description = powerPoint ? UiText.Get(nameof(FrmOptions), "ChoosePowerPointFolder") : UiText.Get(nameof(FrmOptions), "ChooseMediaFolder"),
            UseDescriptionForTitle = true,
            SelectedPath = powerPoint ? _powerPointSourceFolder : _mediaSourceFolder
        };
        if (picker.ShowDialog(this) != DialogResult.OK) return;
        if (powerPoint)
        {
            _powerPointSourceFolder = picker.SelectedPath;
            checkBoxPPTab.Checked = true;
        }
        else
        {
            _mediaSourceFolder = picker.SelectedPath;
            checkBoxMediaTab.Checked = true;
        }
    }

    private void FrmOptions_Load(object sender, EventArgs e)
    {
        _powerPointSourceFolder = RegUtil.GetRegValue("options", "PowerPointSourceFolder", "");
        _mediaSourceFolder = RegUtil.GetRegValue("options", "MediaSourceFolder", "");
        for (int i = 1; i < Gf.MAXSONGSFOLDERS; i++)
        {
            // Name, GroupStyle, margins, heading size and option, line spacing, headings, font names, sizes and
            // positions are copied as they are. The flags are reduced to 1 or 0 (> 0 gives 1), as the bool copies
            // were, so a stored 2 or -1 is written back as 1 or 0 on OK, as before.
            tempFolders[i] = Gf.Folders[i].Clone();
            tempFolders[i].Use = ((Gf.Folders[i].Use > 0) ? 1 : 0);
            tempFolders[i].HeadingFontBold[0] = ((Gf.Folders[i].HeadingFontBold[0] > 0) ? 1 : 0);
            tempFolders[i].HeadingFontItalic[0] = ((Gf.Folders[i].HeadingFontItalic[0] > 0) ? 1 : 0);
            tempFolders[i].HeadingFontUnderline[0] = ((Gf.Folders[i].HeadingFontUnderline[0] > 0) ? 1 : 0);
            tempFolders[i].HeadingFontBold[1] = ((Gf.Folders[i].HeadingFontBold[1] > 0) ? 1 : 0);
            tempFolders[i].HeadingFontItalic[1] = ((Gf.Folders[i].HeadingFontItalic[1] > 0) ? 1 : 0);
            tempFolders[i].HeadingFontUnderline[1] = ((Gf.Folders[i].HeadingFontUnderline[1] > 0) ? 1 : 0);
            for (int j = 0; j <= 1; j++)
            {
                tempFolders[i].FontBold[j] = ((Gf.Folders[i].FontBold[j] > 0) ? 1 : 0);
                tempFolders[i].FontItalic[j] = ((Gf.Folders[i].FontItalic[j] > 0) ? 1 : 0);
                tempFolders[i].FontUnderline[j] = ((Gf.Folders[i].FontUnderline[j] > 0) ? 1 : 0);
                tempFolders[i].FontRTL[j] = ((Gf.Folders[i].FontRTL[j] > 0) ? 1 : 0);
                tempFolders[i].FontBold[j + 2] = ((Gf.Folders[i].FontBold[j + 2] > 0) ? 1 : 0);
                tempFolders[i].FontItalic[j + 2] = ((Gf.Folders[i].FontItalic[j + 2] > 0) ? 1 : 0);
                tempFolders[i].FontUnderline[j + 2] = ((Gf.Folders[i].FontUnderline[j + 2] > 0) ? 1 : 0);
            }
            tempShowFontVPositionMax[i, 0] = Gf.Folders[i].FontVPosition[1];
            tempShowFontVPositionMin[i, 1] = Gf.Folders[i].FontVPosition[0];
        }
        char c = '副';
        char c2 = '歌';
        char c3 = '合';
        char c4 = '唱';
        char c5 = '중';
        char c6 = '창';
        tbLyricsHeading0.Items.Clear();
        tbLyricsHeading0.Items.Add("");
        tbLyricsHeading0.Items.Add("PreChorus:"); // not UI text
        tbLyricsHeading0.Items.Add(c + c2 + ":");
        tbLyricsHeading0.Items.Add(c3 + c4 + ":");
        tbLyricsHeading0.Items.Add(c5 + c6 + ":");
        tbLyricsHeading1.Items.Clear();
        tbLyricsHeading1.Items.Add("");
        tbLyricsHeading1.Items.Add("Chorus:"); // not UI text
        tbLyricsHeading1.Items.Add(c + c2 + ":");
        tbLyricsHeading1.Items.Add(c3 + c4 + ":");
        tbLyricsHeading1.Items.Add(c5 + c6 + ":");
        tbLyricsHeading2.Items.Clear();
        tbLyricsHeading2.Items.Add("");
        tbLyricsHeading2.Items.Add("Bridge:"); // not UI text
        tbLyricsHeading3.Items.Clear();
        tbLyricsHeading3.Items.Add("");
        tbLyricsHeading3.Items.Add("End..."); // not UI text
        Gf.BuildFontsList(ref ComboFontName0);
        Gf.BuildFontsList(ref ComboFontName1);
        Gf.BuildFontsList(ref MessageComboFont);
        Gf.BuildFontsList(ref ParentalComboFont);
        Gf.BuildFontsList(ref ReferenceComboFont);
        CurFolder = selectedFolder;
        LoadGeneralSetting();
        BuildFolderList();
        SongFolder.Items[CurFolder - 1].Selected = true;
        SongFolderIndexChanged();
        Apply_FolderUse();
        SetJumpFolders();
        ApplySettings();
        BuildBibleAssociatedFolder();
        BuildBibleList();
        BibleListIndexChanged();
        BuildLicencesList();
        if (Options_SelectedTabIndex <= tabControl1.TabCount)
        {
            tabControl1.SelectedIndex = Options_SelectedTabIndex;
        }
        if (Gf.Show.Running)
        {
            DualMonitorList.Enabled = false;
            DM_AlwaysUseSecondaryMonitor.Enabled = false;
            LyricsMonitorList.Enabled = false;
            LM_AlwaysUse.Enabled = false;
        }
        KyTextBoxesColourBackground();
        UpdateOptFields(1);
        UpdateOptFields(2);
        InitFormLoad = false;
    }

    private void BtnOK_Click(object sender, EventArgs e)
    {
        if (BibleListChanged)
        {
            try
            {
                SaveBibleChanges();
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, UiText.Get(nameof(FrmOptions), "BibleListSaveFailed"), MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }
        }
        SaveVariables();
        SaveLicenceChanges();
        Options_SelectedTabIndex = tabControl1.SelectedIndex;
        base.DialogResult = DialogResult.OK;
        Close();
    }

    private void BtnCancel_Click(object sender, EventArgs e)
    {
        Options_SelectedTabIndex = tabControl1.SelectedIndex;
        base.DialogResult = DialogResult.Cancel;
        Close();
    }

    private void SaveVariables()
    {
        for (int i = 1; i < Gf.MAXSONGSFOLDERS; i++)
        {
            if ((Gf.Folders[i].Name != tempFolders[i].Name) | (Gf.Folders[i].GroupStyle != tempFolders[i].GroupStyle) | (Gf.Folders[i].Use != tempFolders[i].Use))
            {
                FolderListChanged = true;
            }
            Gf.Folders[i].Name = tempFolders[i].Name;
            Gf.Folders[i].GroupStyle = tempFolders[i].GroupStyle;
            Gf.Folders[i].Use = tempFolders[i].Use;
            if (Gf.Folders[i].LeftMargin != tempFolders[i].LeftMargin || Gf.Folders[i].RightMargin != tempFolders[i].RightMargin || Gf.Folders[i].BottomMargin != tempFolders[i].BottomMargin || Gf.Folders[i].LineSpacing[0] != tempFolders[i].LineSpacing[0] || Gf.Folders[i].LineSpacing[1] != tempFolders[i].LineSpacing[1] || Gf.Folders[i].HeadingPercentSize != tempFolders[i].HeadingPercentSize || Gf.Folders[i].HeadingOption != tempFolders[i].HeadingOption || Gf.Folders[i].HeadingFontBold[0] != tempFolders[i].HeadingFontBold[0] || Gf.Folders[i].HeadingFontItalic[0] != tempFolders[i].HeadingFontItalic[0] || Gf.Folders[i].HeadingFontUnderline[0] != tempFolders[i].HeadingFontUnderline[0] || Gf.Folders[i].HeadingFontBold[1] != tempFolders[i].HeadingFontBold[1] || Gf.Folders[i].HeadingFontItalic[1] != tempFolders[i].HeadingFontItalic[1] || Gf.Folders[i].HeadingFontUnderline[1] != tempFolders[i].HeadingFontUnderline[1])
            {
                Gf.Folders[i].LeftMargin = tempFolders[i].LeftMargin;
                Gf.Folders[i].RightMargin = tempFolders[i].RightMargin;
                Gf.Folders[i].BottomMargin = tempFolders[i].BottomMargin;
                Gf.Folders[i].LineSpacing[0] = tempFolders[i].LineSpacing[0];
                Gf.Folders[i].LineSpacing[1] = tempFolders[i].LineSpacing[1];
                Gf.Folders[i].HeadingPercentSize = tempFolders[i].HeadingPercentSize;
                Gf.Folders[i].HeadingOption = tempFolders[i].HeadingOption;
                Gf.Folders[i].HeadingFontBold[0] = tempFolders[i].HeadingFontBold[0];
                Gf.Folders[i].HeadingFontItalic[0] = tempFolders[i].HeadingFontItalic[0];
                Gf.Folders[i].HeadingFontUnderline[0] = tempFolders[i].HeadingFontUnderline[0];
                Gf.Folders[i].HeadingFontBold[1] = tempFolders[i].HeadingFontBold[1];
                Gf.Folders[i].HeadingFontItalic[1] = tempFolders[i].HeadingFontItalic[1];
                Gf.Folders[i].HeadingFontUnderline[1] = tempFolders[i].HeadingFontUnderline[1];
                FolderFormatChanged = true;
            }
            for (int j = 0; j < 4; j++)
            {
                if (Gf.Folders[i].LyricsHeading[j] != tempFolders[i].LyricsHeading[j])
                {
                    FolderFormatChanged = true;
                }
                Gf.Folders[i].LyricsHeading[j] = tempFolders[i].LyricsHeading[j];
            }
            for (int j = 0; j <= 1; j++)
            {
                if (Gf.Folders[i].FontSize[j] != tempFolders[i].FontSize[j] || Gf.Folders[i].FontBold[j] != tempFolders[i].FontBold[j] || Gf.Folders[i].FontItalic[j] != tempFolders[i].FontItalic[j] || Gf.Folders[i].FontUnderline[j] != tempFolders[i].FontUnderline[j] || Gf.Folders[i].FontRTL[j] != tempFolders[i].FontRTL[j] || Gf.Folders[i].FontBold[j + 2] != tempFolders[i].FontBold[j + 2] || Gf.Folders[i].FontItalic[j + 2] != tempFolders[i].FontItalic[j + 2] || Gf.Folders[i].FontUnderline[j + 2] != tempFolders[i].FontUnderline[j + 2] || Gf.Folders[i].FontName[j] != tempFolders[i].FontName[j] || Gf.Folders[i].FontVPosition[j] != tempFolders[i].FontVPosition[j])
                {
                    FolderFormatChanged = true;
                }
                Gf.Folders[i].FontSize[j] = tempFolders[i].FontSize[j];
                Gf.Folders[i].FontBold[j] = tempFolders[i].FontBold[j];
                Gf.Folders[i].FontItalic[j] = tempFolders[i].FontItalic[j];
                Gf.Folders[i].FontUnderline[j] = tempFolders[i].FontUnderline[j];
                Gf.Folders[i].FontRTL[j] = tempFolders[i].FontRTL[j];
                Gf.Folders[i].FontBold[j + 2] = tempFolders[i].FontBold[j + 2];
                Gf.Folders[i].FontItalic[j + 2] = tempFolders[i].FontItalic[j + 2];
                Gf.Folders[i].FontUnderline[j + 2] = tempFolders[i].FontUnderline[j + 2];
                Gf.Folders[i].FontName[j] = tempFolders[i].FontName[j];
                Gf.Folders[i].FontVPosition[j] = tempFolders[i].FontVPosition[j];
            }
        }
        Gf.ComputeShowLineSpacing();
        if (_powerPointSourceFolder != RegUtil.GetRegValue("options", "PowerPointSourceFolder", ""))
            RegUtil.SaveRegValue("options", "PowerPointSourceFolder", _powerPointSourceFolder);
        if (_mediaSourceFolder != RegUtil.GetRegValue("options", "MediaSourceFolder", ""))
            RegUtil.SaveRegValue("options", "MediaSourceFolder", _mediaSourceFolder);
        Gf.OperatorScreen.UsePowerpointTab = checkBoxPPTab.Checked;
        Gf.MediaOutput.NoPowerpointPanelOverlay = checkBoxPPNoPanel.Checked;
        Gf.OperatorScreen.UseMediaTab = checkBoxMediaTab.Checked;
        Gf.MediaOutput.NoMediaPanelOverlay = checkBoxMediaNoPanel.Checked;
        Gf.OperatorScreen.ShowLyricsMonitorAlertBox = checkBoxLMBox.Checked;
        if (Gf.TextLayout.UseLargestFontSize != cbUseLargestFont.Checked || Gf.TextLayout.AutoTextOverflow != cbAutoTextOverflow.Checked || Gf.TextLayout.LineBetweenRegions != cbLineBetweenRegions.Checked || Gf.TextLayout.WordWrapLeftAlignIndent != cbWordWrapLeftAlignIndent.Checked)
        {
            Gf.TextLayout.UseLargestFontSize = cbUseLargestFont.Checked;
            Gf.TextLayout.AutoTextOverflow = cbAutoTextOverflow.Checked;
            Gf.TextLayout.LineBetweenRegions = cbLineBetweenRegions.Checked;
            Gf.TextLayout.WordWrapLeftAlignIndent = cbWordWrapLeftAlignIndent.Checked;
            FolderFormatChanged = true;
        }
        Gf.TextLayout.FitTextFileParagraphs = cbFitTextFileParagraphs.Checked;
        Gf.Flow.AdvanceNextItem = cbAdvanceNextItem.Checked;
        if (rbGapItemOption1.Checked)
        {
            Gf.Flow.GapItemOption = GapType.Black;
        }
        else if (rbGapItemOption2.Checked)
        {
            Gf.Flow.GapItemOption = GapType.Default;
        }
        else if (rbGapItemOption3.Checked)
        {
            Gf.Flow.GapItemOption = GapType.User;
        }
        else
        {
            Gf.Flow.GapItemOption = GapType.None;
        }
        Gf.Flow.GapItemLogoFile = DataUtil.Trim(tbGapLogoLocation.Text);
        Gf.Flow.GapItemUseFade = cbGapItemUseFade.Checked;
        Gf.TextLayout.NotationFontPercent = (int)NotationFontFactorUpDown.Value;
        Gf.Lists.BibleMaxVerses = (int)VersesMaxUpDown.Value;
        Gf.Lists.BibleMaxAdhocVerses = (int)AdhocVersesMaxUpDown.Value;
        Gf.Lists.PowerpointMaxFiles = (int)PPMaxUpDown.Value;
        if (EditHistoryMaxUpDown.Value != EditHistory.MaxItems)
        {
            MaxHistoryListChanged = true;
            EditHistory.ChangeMaxItems((int)EditHistoryMaxUpDown.Value);
        }
        if (Gf.OperatorScreen.PreviewShowNotations != cbPreviewShowNotations.Checked || Gf.OperatorScreen.PreviewFontSize != (int)PreviewFontUpDown.Value || Gf.OperatorScreen.PreviewLineBetweenScreens != cbLineBetweenScreens.Checked)
        {
            PreviewAreaChanged = true;
        }
        Gf.OperatorScreen.PreviewShowNotations = cbPreviewShowNotations.Checked;
        Gf.OperatorScreen.PreviewLineBetweenScreens = cbLineBetweenScreens.Checked;
        Gf.OperatorScreen.PreviewFontSize = (int)PreviewFontUpDown.Value;
        string outputName = MonitorPicker.SelectedId(DualMonitorList.ComboBox) ?? Gf.Monitors.OutputName;
        string lyricsName = MonitorPicker.SelectedId(LyricsMonitorList.ComboBox) ?? Gf.Monitors.LyricsName;
        int outputMode = optDM0.Checked ? 0 : 1;
        int lyricsMode = optLM0.Checked ? 0 : 1;
        bool wide = optWide.Checked;

        DMChanged = DMChanged || Gf.Monitors.Wide != wide ||
            Gf.Monitors.OutputName != outputName || Gf.Monitors.LyricsName != lyricsName ||
            Gf.Monitors.OutputUseSecondary != DM_AlwaysUseSecondaryMonitor.Checked ||
            Gf.Monitors.LyricsUseSecondary != LM_AlwaysUse.Checked ||
            Gf.Monitors.OutputOption != outputMode || Gf.Monitors.LyricsOption != lyricsMode ||
            Gf.Monitors.OutputCustomTop != (int)DM1UpDownTop.Value || Gf.Monitors.OutputCustomLeft != (int)DM1UpDownLeft.Value ||
            Gf.Monitors.OutputCustomWidth != (int)DM1UpDownWidth.Value || Gf.Monitors.OutputCustomAsSingle != DM_CustomAsSingleMonitor.Checked ||
            Gf.Monitors.LyricsCustomTop != (int)LM1UpDownTop.Value || Gf.Monitors.LyricsCustomLeft != (int)LM1UpDownLeft.Value ||
            Gf.Monitors.LyricsCustomWidth != (int)LM1UpDownWidth.Value;

        Gf.Monitors.Wide = wide;
        Gf.Monitors.OutputName = outputName;
        Gf.Monitors.OutputUseSecondary = DM_AlwaysUseSecondaryMonitor.Checked;
        Gf.Monitors.OutputOption = outputMode;
        Gf.Monitors.OutputCustomTop = (int)DM1UpDownTop.Value;
        Gf.Monitors.OutputCustomLeft = (int)DM1UpDownLeft.Value;
        Gf.Monitors.OutputCustomWidth = (int)DM1UpDownWidth.Value;
        Gf.Monitors.OutputCustomAsSingle = DM_CustomAsSingleMonitor.Checked;

        Gf.Monitors.LyricsName = lyricsName;
        Gf.Monitors.LyricsUseSecondary = LM_AlwaysUse.Checked;
        Gf.Monitors.LyricsOption = lyricsMode;
        Gf.Monitors.LyricsCustomTop = (int)LM1UpDownTop.Value;
        Gf.Monitors.LyricsCustomLeft = (int)LM1UpDownLeft.Value;
        Gf.Monitors.LyricsCustomWidth = (int)LM1UpDownWidth.Value;
        Gf.LyricsMonitor.TextColour = btnLMTextColour.ForeColor;
        Gf.LyricsMonitor.HighlightColour = btnLMHighlightColour.ForeColor;
        Gf.LyricsMonitor.BackColour = btnLMBackColour.ForeColor;
        Gf.LyricsMonitor.ShowNotations = cbLMShowNotations.Checked;
        Gf.LyricsMonitor.FontSize = (int)LMUpDownFontSize.Value;
        Gf.LyricsMonitor.NotationsFontSize = (int)LMNotationsUpDownFontSize.Value;
        Gf.LyricsMonitor.Bold = LM_Bold.Checked;
        Gf.LyricsMonitor.Italic = LM_Italic.Checked;
        Gf.LyricsMonitor.Underline = LM_Underline.Checked;
        Gf.LyricsMonitor.FontFormat = (Gf.LyricsMonitor.Bold ? 1 : 0) + (Gf.LyricsMonitor.Italic ? 1 : 0) * 2 + (Gf.LyricsMonitor.Underline ? 1 : 0) * 4;
        Gf.Monitors.DisableScreenSaver = cbDisableScreenSaver.Checked;
        Gf.MediaOutput.VideoSize = (int)VideoSizeUpDown1.Value;
        Gf.MediaOutput.VideoVAlign = DataUtil.ObjToInt(Video_VAlign.Tag);
        if (Gf.OperatorScreen.FocusedTextRegionColour != btnTextRegionChangeColour.ForeColor || Gf.OperatorScreen.TextRegionSlideTextColour != btnTextRegionSlideTextColour.ForeColor || Gf.OperatorScreen.TextRegionSlideBackColour != btnTextRegionSlideBackColour.ForeColor || Gf.OperatorScreen.UseFocusedTextRegionColour != TextRegionUseColour.Checked)
        {
            PreviewAreaChanged = true;
        }
        Gf.OperatorScreen.FocusedTextRegionColour = btnTextRegionChangeColour.ForeColor;
        Gf.OperatorScreen.TextRegionSlideTextColour = btnTextRegionSlideTextColour.ForeColor;
        Gf.OperatorScreen.TextRegionSlideBackColour = btnTextRegionSlideBackColour.ForeColor;
        Gf.OperatorScreen.UseFocusedTextRegionColour = TextRegionUseColour.Checked;
        Gf.Shortcuts.JumpToA = toolStripJumpA.SelectedIndex + 1;
        Gf.Shortcuts.JumpToB = toolStripJumpB.SelectedIndex + 1;
        Gf.Shortcuts.JumpToC = toolStripJumpC.SelectedIndex + 1;
        Gf.MediaOutput.CamNumber = cbCaptureDevices.SelectedIndex + 1;
        Gf.MediaOutput.CamVolume = TrackBarVolume.Value;
        Gf.MediaOutput.CamBalance = TrackBarBalance.Value;
        Gf.MediaOutput.CamMute = cbMute.Checked;
        Gf.MediaOutput.CamWidescreen = cbWidescreen.Checked;
        Gf.MediaOutput.NoCamPanelOverlay = checkBoxLiveCamNoPanel.Checked;
        Gf.ParentalAlert.Duration = (int)ParentalAlertUpDown.Value;
        Gf.ParentalAlert.Scroll = Parental_Scroll.Checked;
        Gf.ParentalAlert.Flash = Parental_Flash.Checked;
        Gf.ParentalAlert.Transparent = Parental_Transparent.Checked;
        Gf.ParentalAlert.Heading = ParentalAlert.Text;
        Gf.ParentalAlert.FontName = ((ParentalComboFont.Text != "") ? ParentalComboFont.Text : "Microsoft Sans Serif");
        Gf.ParentalAlert.FontSize = (int)ParentalSizeUpDown.Value;
        Gf.ParentalAlert.Bold = Parental_Bold.Checked;
        Gf.ParentalAlert.Italic = Parental_Italics.Checked;
        Gf.ParentalAlert.Underline = Parental_Underline.Checked;
        Gf.ParentalAlert.Shadow = Parental_Shadow.Checked;
        Gf.ParentalAlert.Outline = Parental_Outline.Checked;
        Gf.ParentalAlert.FontFormat = (Gf.ParentalAlert.Bold ? 1 : 0) + (Gf.ParentalAlert.Italic ? 1 : 0) * 2 + (Gf.ParentalAlert.Underline ? 1 : 0) * 4 + (Gf.ParentalAlert.Shadow ? 1 : 0) * 8 + (Gf.ParentalAlert.Outline ? 1 : 0) * 16;
        Gf.ParentalAlert.TextColour = btnParentalChangeTextColour.ForeColor;
        Gf.ParentalAlert.BackColour = btnParentalChangeBackColour.ForeColor;
        Gf.ParentalAlert.TextAlign = DataUtil.ObjToInt(Parental_Align.Tag);
        Gf.ParentalAlert.VerticalAlign = DataUtil.ObjToInt(Parental_VAlign.Tag);
        Gf.MessageAlert.Duration = (int)MessageAlertDurationUpDown.Value;
        Gf.MessageAlert.Scroll = Message_Scroll.Checked;
        Gf.MessageAlert.Flash = Message_Flash.Checked;
        Gf.MessageAlert.Transparent = Message_Transparent.Checked;
        Gf.MessageAlert.FontName = ((MessageComboFont.Text != "") ? MessageComboFont.Text : "Microsoft Sans Serif");
        Gf.MessageAlert.FontSize = (int)MessageSizeUpDown.Value;
        Gf.MessageAlert.Bold = Message_Bold.Checked;
        Gf.MessageAlert.Italic = Message_Italics.Checked;
        Gf.MessageAlert.Underline = Message_Underline.Checked;
        Gf.MessageAlert.Shadow = Message_Shadow.Checked;
        Gf.MessageAlert.Outline = Message_Outline.Checked;
        Gf.MessageAlert.FontFormat = (Gf.MessageAlert.Bold ? 1 : 0) + (Gf.MessageAlert.Italic ? 1 : 0) * 2 + (Gf.MessageAlert.Underline ? 1 : 0) * 4 + (Gf.MessageAlert.Shadow ? 1 : 0) * 8 + (Gf.MessageAlert.Outline ? 1 : 0) * 16;
        Gf.MessageAlert.TextColour = btnMessageChangeTextColour.ForeColor;
        Gf.MessageAlert.BackColour = btnMessageChangeBackColour.ForeColor;
        Gf.MessageAlert.TextAlign = DataUtil.ObjToInt(Message_Align.Tag);
        Gf.MessageAlert.VerticalAlign = DataUtil.ObjToInt(Message_VAlign.Tag);
        Gf.ReferenceAlert.Duration = (int)ReferenceAlertDurationUpDown.Value;
        Gf.ReferenceAlert.Scroll = Reference_Scroll.Checked;
        Gf.ReferenceAlert.Flash = Reference_Flash.Checked;
        Gf.ReferenceAlert.Transparent = Reference_Transparent.Checked;
        Gf.ReferenceAlert.FontName = ((ReferenceComboFont.Text != "") ? ReferenceComboFont.Text : "Microsoft Sans Serif");
        Gf.ReferenceAlert.FontSize = (int)ReferenceSizeUpDown.Value;
        Gf.ReferenceAlert.Bold = Reference_Bold.Checked;
        Gf.ReferenceAlert.Italic = Reference_Italics.Checked;
        Gf.ReferenceAlert.Underline = Reference_Underline.Checked;
        Gf.ReferenceAlert.Shadow = Reference_Shadow.Checked;
        Gf.ReferenceAlert.Outline = Reference_Outline.Checked;
        Gf.ReferenceAlert.FontFormat = (Gf.ReferenceAlert.Bold ? 1 : 0) + (Gf.ReferenceAlert.Italic ? 1 : 0) * 2 + (Gf.ReferenceAlert.Underline ? 1 : 0) * 4 + (Gf.ReferenceAlert.Shadow ? 1 : 0) * 8 + (Gf.ReferenceAlert.Outline ? 1 : 0) * 16;
        Gf.ReferenceAlert.TextColour = btnReferenceChangeTextColour.ForeColor;
        Gf.ReferenceAlert.BackColour = btnReferenceChangeBackColour.ForeColor;
        Gf.ReferenceAlert.TextAlign = DataUtil.ObjToInt(Reference_Align.Tag);
        Gf.ReferenceAlert.VerticalAlign = DataUtil.ObjToInt(Reference_VAlign.Tag);
        Gf.ReferencePick.UsePick = cbPick.Checked;
        Gf.ReferencePick.BlankIfNotFound = cbPickBlank.Checked;
        Gf.ReferencePick.PickName = tbPick.Text;
        Gf.ReferencePick.Substitute = tbSubstitute.Text;
        if (Reference_Source1.Checked)
        {
            Gf.ReferencePick.Source = 1;
        }
        else if (Reference_Source2.Checked)
        {
            Gf.ReferencePick.Source = 2;
        }
        else if (Reference_Source3.Checked)
        {
            Gf.ReferencePick.Source = 3;
        }
        else if (Reference_Source4.Checked)
        {
            Gf.ReferencePick.Source = 4;
        }
        else
        {
            Gf.ReferencePick.Source = 0;
        }
        if (Gf.Paths.MediaDir != tbMusicLocation.Text)
        {
            Gf.Paths.MediaDir = tbMusicLocation.Text;
            MediaDirChanged = true;
        }
        Gf.Shortcuts.KeyboardOption = ((!rbKeyBoardOpt0.Checked) ? 1 : 0);

        //daniel
        //Global Keyboard F7, F8
        Gf.Shortcuts.GlobalF7 = ChkGlobalHookF7.Checked;
        Gf.Shortcuts.GlobalF8 = ChkGlobalHookF8.Checked;

        //daniel
        //Global Keyboard F9, F10
        Gf.Shortcuts.GlobalF9 = ChkGlobalHookF9.Checked;
        Gf.Shortcuts.GlobalF10 = ChkGlobalHookF10.Checked;

        Gf.Shortcuts.GlobalArrow = ChkGlobalHookArrow.Checked;
        Gf.Shortcuts.GlobalCtrlArrow = ChkGlobalHookCtrlArrow.Checked;

        if (Gf.Shortcuts.GlobalF7 || Gf.Shortcuts.GlobalF8 || Gf.Shortcuts.GlobalF9 || Gf.Shortcuts.GlobalF10)
        {
            FrmMain.frmMain.RemoveHookBlackScreen();
            FrmMain.frmMain.AddHookBlackScreen();
        }
        else
        {
            FrmMain.frmMain.RemoveHookBlackScreen();
        }
        FrmMain.frmMain.UpdateBlackScreenShortcut();

        if (Gf.Shortcuts.GlobalArrow || Gf.Shortcuts.GlobalCtrlArrow)
        {
            FrmMain.frmMain.RemoveHookSlideUpDown();
            FrmMain.frmMain.AddHookSlideUpDown();
        }
        else
        {
            FrmMain.frmMain.RemoveHookSlideUpDown();
        }

        Gf.SaveConfigSettings();
        DisplayInfo.SizeLaunchDisplay();
    }
    private void BuildFolderList()
    {
        ListViewItem listViewItem = new();
        SongFolder.Items.Clear();
        toolStripJumpA.Items.Clear();
        toolStripJumpB.Items.Clear();
        toolStripJumpC.Items.Clear();
        for (int i = 1; i < Gf.MAXSONGSFOLDERS; i++)
        {
            listViewItem = SongFolder.Items.Add(tempFolders[i].Name);
            if (tempFolders[i].Use > 0)
            {
                listViewItem.ImageIndex = 25;
            }
            else
            {
                listViewItem.ImageIndex = 26;
            }
            toolStripJumpA.Items.Add(tempFolders[i].Name);
            toolStripJumpB.Items.Add(tempFolders[i].Name);
            toolStripJumpC.Items.Add(tempFolders[i].Name);
        }
    }

    private void SetJumpFolders()
    {
        toolStripJumpA.SelectedIndex = 1;
        toolStripJumpB.SelectedIndex = 1;
        toolStripJumpC.SelectedIndex = 1;
        for (int i = 1; i < Gf.MAXSONGSFOLDERS; i++)
        {
            if (Gf.Shortcuts.JumpToA == i)
            {
                toolStripJumpA.SelectedIndex = i - 1;
            }
            if (Gf.Shortcuts.JumpToB == i)
            {
                toolStripJumpB.SelectedIndex = i - 1;
            }
            if (Gf.Shortcuts.JumpToC == i)
            {
                toolStripJumpC.SelectedIndex = i - 1;
            }
        }
    }

    private void SongFolder_SelectedIndexChanged(object sender, EventArgs e)
    {
        SongFolderIndexChanged();
    }

    private void SongFolderIndexChanged()
    {
        CurFolder = Gf.GetSelectedIndex(SongFolder) + 1;
        cbFolderUse.Checked = tempFolders[CurFolder].Use > 0;
        ApplySettings();
    }

    private void Apply_FolderUse()
    {
        tempFolders[CurFolder].Use = (cbFolderUse.Checked ? 1 : 0);
        ApplySettings();
    }

    private void ApplySettings()
    {
        if (CurFolder >= 1)
        {
            InitFormLoad = true;
            UpdateFolderDetailsGroupBoxName();
            UpdateRegionsPosFields();
            UpdateHeadingFormatting();
            UpdateFontsFields();
            UpdateFontDisplay();
            SongFolder.Items[CurFolder - 1].ImageIndex = ((tempFolders[CurFolder].Use > 0) ? 25 : 26);
            ShowLineSpacingMaxUpDown.Value = (decimal)(((tempFolders[CurFolder].LineSpacing[0] >= 0.5) & (tempFolders[CurFolder].LineSpacing[0] <= 3.0)) ? tempFolders[CurFolder].LineSpacing[0] : 1.0);
            ShowLineSpacing2MaxUpDown.Value = (decimal)(((tempFolders[CurFolder].LineSpacing[1] >= 0.5) & (tempFolders[CurFolder].LineSpacing[1] <= 3.0)) ? tempFolders[CurFolder].LineSpacing[1] : 1.0);
            tbLyricsHeading0.Text = tempFolders[CurFolder].LyricsHeading[0];
            tbLyricsHeading1.Text = tempFolders[CurFolder].LyricsHeading[1];
            tbLyricsHeading2.Text = tempFolders[CurFolder].LyricsHeading[2];
            tbLyricsHeading3.Text = tempFolders[CurFolder].LyricsHeading[3];
            bool @checked = cbFolderUse.Checked;
            SelectedFolderGroupBox.Enabled = @checked;
            GroupBoxFont0.Enabled = @checked;
            GroupBoxFont1.Enabled = @checked;
            GroupBoxHeadings.Enabled = @checked;
            InitFormLoad = false;
        }
    }

    private void UpdateFolderDetailsGroupBoxName()
    {
        if (CurFolder > 0)
        {
            SelectedFolderGroupBox.Text = UiText.Format(nameof(FrmOptions), "FolderSettings", tempFolders[CurFolder].Name);
        }
        else
        {
            SelectedFolderGroupBox.Text = UiText.Get(nameof(FrmOptions), "NoFolderSettings");
        }
    }

    private void UpdateRegionsPosFields()
    {
        try
        {
            LoadTempPos = true;
            Gf.UpdatePosUpDowns(ref FontPositionUpDown0, ref FontPositionUpDown1, ref FontPositionUpDownBottom, ref tempFolders[CurFolder].FontVPosition[0], ref tempFolders[CurFolder].FontVPosition[1], tempFolders[CurFolder].BottomMargin);
            LeftMarginUpDown.Value = tempFolders[CurFolder].LeftMargin;
            RightMarginUpDown.Value = tempFolders[CurFolder].RightMargin;
            SamplePanel_Top.Height = (int)((float)FontPositionUpDown0.Value * SampleSplitterVerticalIncrement);
            SamplePanel_Region1.Height = (int)(((float)FontPositionUpDown1.Value - (float)FontPositionUpDown0.Value) * SampleSplitterVerticalIncrement);
            SamplePanel_Region2.Height = (int)(((float)FontPositionUpDown1.Maximum - (float)FontPositionUpDown1.Value) * SampleSplitterVerticalIncrement);
            SamplePanel_Left.Width = (int)((float)LeftMarginUpDown.Value * SampleSplitterHorizontalIncrement);
            SamplePanel_Right.Width = (int)((float)RightMarginUpDown.Value * SampleSplitterHorizontalIncrement);
            LoadTempPos = false;
        }
        catch
        {
        }
    }

    private void UpdateHeadingFormatting()
    {
        ShowHeadingsPercentSizeUpDown.Value = (((tempFolders[CurFolder].HeadingPercentSize >= 0) & (tempFolders[CurFolder].HeadingPercentSize <= 150)) ? tempFolders[CurFolder].HeadingPercentSize : 100);
        if (tempFolders[CurFolder].HeadingOption == 2)
        {
            ComboLyricsHeading.SelectedIndex = 0;
        }
        else if (tempFolders[CurFolder].HeadingOption == 1)
        {
            ComboLyricsHeading.SelectedIndex = 1;
        }
        else
        {
            ComboLyricsHeading.SelectedIndex = 2;
        }
        HeadingsFont_Bold.Checked = tempFolders[CurFolder].HeadingFontBold[0] > 0;
        Gf.AssignDropDownItem(SelectedMenuItemName: ((tempFolders[CurFolder].HeadingFontItalic[0] > 0) && (tempFolders[CurFolder].HeadingFontItalic[1] > 0)) ? HeadingsFont_Italics1.Name : ((!(tempFolders[CurFolder].HeadingFontItalic[1] > 0)) ? HeadingsFont_Italics0.Name : HeadingsFont_Italics2.Name), SelectedBtn: ref HeadingsFont_Italics, InMenuItem1: HeadingsFont_Italics0, InMenuItem2: HeadingsFont_Italics1, InMenuItem3: HeadingsFont_Italics2);
        HeadingsFont_Underline.Checked = tempFolders[CurFolder].HeadingFontUnderline[0] > 0;
    }

    private void UpdateFontsFields()
    {
        ComboFontName0.Text = tempFolders[CurFolder].FontName[0];
        ComboFontName1.Text = tempFolders[CurFolder].FontName[1];
        FontSizeUpDown0.Value = tempFolders[CurFolder].FontSize[0];
        FontSizeUpDown1.Value = tempFolders[CurFolder].FontSize[1];
        ToolBarFont_R1Bold.Checked = tempFolders[CurFolder].FontBold[0] > 0;
        Gf.AssignDropDownItem(SelectedMenuItemName: ((tempFolders[CurFolder].FontItalic[0] > 0) && (tempFolders[CurFolder].FontItalic[2] > 0)) ? ToolBarFont_R1Italics1.Name : ((!(tempFolders[CurFolder].FontItalic[2] > 0)) ? ToolBarFont_R1Italics0.Name : ToolBarFont_R1Italics2.Name), SelectedBtn: ref ToolBarFont_R1Italics, InMenuItem1: ToolBarFont_R1Italics0, InMenuItem2: ToolBarFont_R1Italics1, InMenuItem3: ToolBarFont_R1Italics2);
        ToolBarFont_R1Underline.Checked = tempFolders[CurFolder].FontUnderline[0] > 0;
        ToolBarFont_R1RTL.Checked = tempFolders[CurFolder].FontRTL[0] > 0;
        ToolBarFont_R2Bold.Checked = tempFolders[CurFolder].FontBold[1] > 0;
        Gf.AssignDropDownItem(SelectedMenuItemName: ((tempFolders[CurFolder].FontItalic[1] > 0) && (tempFolders[CurFolder].FontItalic[3] > 0)) ? ToolBarFont_R2Italics1.Name : ((!(tempFolders[CurFolder].FontItalic[3] > 0)) ? ToolBarFont_R2Italics0.Name : ToolBarFont_R2Italics2.Name), SelectedBtn: ref ToolBarFont_R2Italics, InMenuItem1: ToolBarFont_R2Italics0, InMenuItem2: ToolBarFont_R2Italics1, InMenuItem3: ToolBarFont_R2Italics2);
        ToolBarFont_R2Underline.Checked = tempFolders[CurFolder].FontUnderline[1] > 0;
        ToolBarFont_R2RTL.Checked = tempFolders[CurFolder].FontRTL[1] > 0;
        UpdateFontDisplay();
    }

    private void HeadingsFont_Click(object sender, EventArgs e)
    {
        tempFolders[CurFolder].HeadingFontBold[0] = (HeadingsFont_Bold.Checked ? 1 : 0);
        tempFolders[CurFolder].HeadingFontUnderline[0] = (HeadingsFont_Underline.Checked ? 1 : 0);
    }

    private void HeadingsFont_Italics_DropDownItemClicked(object sender, ToolStripItemClickedEventArgs e)
    {
        Gf.AssignDropDownItem(ref HeadingsFont_Italics, e.ClickedItem.Name, HeadingsFont_Italics0, HeadingsFont_Italics1, HeadingsFont_Italics2);
        int italicMode = DataUtil.ObjToInt(HeadingsFont_Italics.Tag);
        if (italicMode == 2)
        {
            tempFolders[CurFolder].HeadingFontItalic[0] = 0;
            tempFolders[CurFolder].HeadingFontItalic[1] = 1;
        }
        else
        {
            tempFolders[CurFolder].HeadingFontItalic[0] = ((italicMode > 0) ? 1 : 0);
            tempFolders[CurFolder].HeadingFontItalic[1] = ((italicMode > 0) ? 1 : 0);
        }
    }

    private void ComboFontName0_SelectedIndexChanged(object sender, EventArgs e)
    {
        tempFolders[CurFolder].FontName[0] = ComboFontName0.Text;
        UpdateFontDisplay();
    }

    private void ComboFontName1_SelectedIndexChanged(object sender, EventArgs e)
    {
        tempFolders[CurFolder].FontName[1] = ComboFontName1.Text;
        UpdateFontDisplay();
    }

    private void tbLyricsHeading_TextChanged(object sender, EventArgs e)
    {
        if (!InitFormLoad)
        {
            tempFolders[CurFolder].LyricsHeading[0] = tbLyricsHeading0.Text;
            tempFolders[CurFolder].LyricsHeading[1] = tbLyricsHeading1.Text;
            tempFolders[CurFolder].LyricsHeading[2] = tbLyricsHeading2.Text;
            tempFolders[CurFolder].LyricsHeading[3] = tbLyricsHeading3.Text;
        }
    }

    private void ComboLyricsHeading_SelectedIndexChanged(object sender, EventArgs e)
    {
        if (!InitFormLoad)
        {
            if (ComboLyricsHeading.SelectedIndex == 0)
            {
                tempFolders[CurFolder].HeadingOption = 0;
            }
            else if (ComboLyricsHeading.SelectedIndex == 1)
            {
                tempFolders[CurFolder].HeadingOption = 1;
            }
            else if (ComboLyricsHeading.SelectedIndex == 2)
            {
                tempFolders[CurFolder].HeadingOption = 2;
            }
        }
    }

    private void FontPositionUpDown0_ValueChanged(object sender, EventArgs e)
    {
        if (!LoadTempPos)
        {
            UpdateRegionsPosTempValues(0);
        }
    }

    private void FontPositionUpDown1_ValueChanged(object sender, EventArgs e)
    {
        if (!LoadTempPos)
        {
            UpdateRegionsPosTempValues(1);
        }
    }

    private void FontPositionUpDownBottom_ValueChanged(object sender, EventArgs e)
    {
        if (!LoadTempPos)
        {
            tempFolders[CurFolder].BottomMargin = (int)FontPositionUpDownBottom.Value;
            ApplySettings();
        }
    }

    private void LeftRightMarginUpDown_ValueChanged(object sender, EventArgs e)
    {
        if (!LoadTempPos)
        {
            tempFolders[CurFolder].LeftMargin = (int)LeftMarginUpDown.Value;
            tempFolders[CurFolder].RightMargin = (int)RightMarginUpDown.Value;
            ApplySettings();
        }
    }

    private void UpdateRegionsPosTempValues(int InArea)
    {
        if (InArea != 0 && InArea == 1 && FontPositionUpDown1.Value < FontPositionUpDown0.Value)
        {
            FontPositionUpDown1.Value = FontPositionUpDown0.Value;
        }
        tempFolders[CurFolder].FontVPosition[0] = (int)FontPositionUpDown0.Value;
        tempShowFontVPositionMax[CurFolder, 0] = (int)FontPositionUpDown1.Value;
        tempFolders[CurFolder].FontVPosition[1] = (int)FontPositionUpDown1.Value;
        tempShowFontVPositionMin[CurFolder, 0] = (int)FontPositionUpDown0.Value;
        ApplySettings();
    }

    private void cbFolderUse_CheckedChanged(object sender, EventArgs e)
    {
        Apply_FolderUse();
    }

    private void FontSizeUpDown0_ValueChanged(object sender, EventArgs e)
    {
        tempFolders[CurFolder].FontSize[0] = (int)FontSizeUpDown0.Value;
    }

    private void FontSizeUpDown1_ValueChanged(object sender, EventArgs e)
    {
        tempFolders[CurFolder].FontSize[1] = (int)FontSizeUpDown1.Value;
    }

    private void ToolBarFont_R1_Click(object sender, EventArgs e)
    {
        ToolStripButton toolStripButton = (ToolStripButton)sender;
        bool @checked = toolStripButton.Checked;
        string name = toolStripButton.Name;
        if (name == "ToolBarFont_R1Bold")
        {
            tempFolders[CurFolder].FontBold[0] = (@checked ? 1 : 0);
        }
        else if (name == "ToolBarFont_R1Underline")
        {
            tempFolders[CurFolder].FontUnderline[0] = (@checked ? 1 : 0);
        }
        else if (name == "ToolBarFont_R1RTL")
        {
            tempFolders[CurFolder].FontRTL[0] = (@checked ? 1 : 0);
        }
        UpdateFontDisplay();
    }

    private void ToolBarFont_R1Italics_DropDownItemClicked(object sender, ToolStripItemClickedEventArgs e)
    {
        Gf.AssignDropDownItem(ref ToolBarFont_R1Italics, e.ClickedItem.Name, ToolBarFont_R1Italics0, ToolBarFont_R1Italics1, ToolBarFont_R1Italics2);
        int italicMode = DataUtil.ObjToInt(ToolBarFont_R1Italics.Tag);
        if (italicMode == 2)
        {
            tempFolders[CurFolder].FontItalic[0] = 0;
            tempFolders[CurFolder].FontItalic[2] = 1;
        }
        else
        {
            tempFolders[CurFolder].FontItalic[0] = ((italicMode > 0) ? 1 : 0);
            tempFolders[CurFolder].FontItalic[2] = ((italicMode > 0) ? 1 : 0);
        }
        UpdateFontDisplay();
    }

    private void ToolBarFont_R2_Click(object sender, EventArgs e)
    {
        ToolStripButton toolStripButton = (ToolStripButton)sender;
        bool @checked = toolStripButton.Checked;
        string name = toolStripButton.Name;
        if (name == "ToolBarFont_R2Bold")
        {
            tempFolders[CurFolder].FontBold[1] = (@checked ? 1 : 0);
        }
        else if (name == "ToolBarFont_R2Underline")
        {
            tempFolders[CurFolder].FontUnderline[1] = (@checked ? 1 : 0);
        }
        else if (name == "ToolBarFont_R2RTL")
        {
            tempFolders[CurFolder].FontRTL[1] = (@checked ? 1 : 0);
        }
        UpdateFontDisplay();
    }

    private void ToolBarFont_R2Italics_DropDownItemClicked(object sender, ToolStripItemClickedEventArgs e)
    {
        Gf.AssignDropDownItem(ref ToolBarFont_R2Italics, e.ClickedItem.Name, ToolBarFont_R2Italics0, ToolBarFont_R2Italics1, ToolBarFont_R2Italics2);
        int italicMode = DataUtil.ObjToInt(ToolBarFont_R2Italics.Tag);
        if (italicMode == 2)
        {
            tempFolders[CurFolder].FontItalic[1] = 0;
            tempFolders[CurFolder].FontItalic[3] = 1;
        }
        else
        {
            tempFolders[CurFolder].FontItalic[1] = ((italicMode > 0) ? 1 : 0);
            tempFolders[CurFolder].FontItalic[3] = ((italicMode > 0) ? 1 : 0);
        }
        UpdateFontDisplay();
    }

    private void UpdateFontDisplay()
    {
        try
        {
            FontStyle fontStyle = FontStyle.Regular;
            if (tempFolders[CurFolder].FontBold[0] > 0)
            {
                fontStyle |= FontStyle.Bold;
            }
            if ((tempFolders[CurFolder].FontItalic[0] > 0) || (tempFolders[CurFolder].FontItalic[2] > 0))
            {
                fontStyle |= FontStyle.Italic;
            }
            if (tempFolders[CurFolder].FontUnderline[0] > 0)
            {
                fontStyle |= FontStyle.Underline;
            }
            Gf.SetControlFont(labelPreviewCentreTop, new Font(tempFolders[CurFolder].FontName[0], 11f, fontStyle));
            fontStyle = FontStyle.Regular;
            if (tempFolders[CurFolder].FontBold[1] > 0)
            {
                fontStyle |= FontStyle.Bold;
            }
            if ((tempFolders[CurFolder].FontItalic[1] > 0) || (tempFolders[CurFolder].FontItalic[3] > 0))
            {
                fontStyle |= FontStyle.Italic;
            }
            if (tempFolders[CurFolder].FontUnderline[1] > 0)
            {
                fontStyle |= FontStyle.Underline;
            }
            Gf.SetControlFont(labelPreviewCentreBottom, new Font(tempFolders[CurFolder].FontName[1], 11f, fontStyle));
        }
        catch
        {
        }
    }

    private void ShowLineSpacingMaxUpDown_ValueChanged(object sender, EventArgs e)
    {
        tempFolders[CurFolder].LineSpacing[0] = (double)ShowLineSpacingMaxUpDown.Value;
    }

    private void ShowLineSpacing2MaxUpDown_ValueChanged(object sender, EventArgs e)
    {
        tempFolders[CurFolder].LineSpacing[1] = (double)ShowLineSpacing2MaxUpDown.Value;
    }

    private bool ValidateFolderRename(string NewFolderName, int SelectedItem)
    {
        for (int i = 0; i <= SongFolder.Items.Count - 1; i++)
        {
            if (SelectedItem != i && string.Equals(SongFolder.Items[i].Text, NewFolderName, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }
        }
        return true;
    }

    private void SongFolder_KeyUp(object sender, KeyEventArgs e)
    {
        if (e.KeyCode == Keys.F2)
        {
            EditSongFolderName();
        }
    }

    private void SongFolder_Rename_Click(object sender, EventArgs e)
    {
        EditSongFolderName();
    }

    private void EditSongFolderName()
    {
        if (!((SongFolder.Items.Count == 0) | (Gf.GetSelectedIndex(SongFolder) < 0)))
        {
            SongFolder.Items[Gf.GetSelectedIndex(SongFolder)].BeginEdit();
        }
    }

    private void SongFolder_AfterLabelEdit(object sender, LabelEditEventArgs e)
    {
        int selectedIndex = Gf.GetSelectedIndex(SongFolder);
        if (e.Label == null)
        {
            return;
        }
        string label = e.Label;
        if (!((label == SongFolder.Items[selectedIndex].Text) | (label == SongFolder.Items[selectedIndex].Text)))
        {
            if (ValidateFolderRename(label, selectedIndex))
            {
                tempFolders[selectedIndex + 1].Name = label;
                ApplySettings();
            }
            else
            {
                MessageBox.Show(UiText.Get(nameof(FrmOptions), "FolderNameTaken"));
                e.CancelEdit = true;
                SongFolder.Items[selectedIndex].BeginEdit();
            }
        }
    }

    private void BuildBibleList()
    {
        originalBibleVersions = null;
        BibleList.Items.Clear();
        try
        {
            originalBibleVersions = BibleVersionCatalog.Load(Gf.Paths.BibleDbConnection);
            foreach (var version in originalBibleVersions)
                AddBibleRow(version);
            if (BibleList.Items.Count > 0)
                BibleList.Items[0].Selected = true;
        }
        catch (Exception ex)
        {
            Console.WriteLine(ex);
        }
    }

    private void AddBibleRow(BibleVersion version)
    {
        bool available = File.Exists(Gf.Paths.BibleDir + version.FileName);
        string description = available ? version.Description : UiText.Get(nameof(FrmOptions), "BibleNotFound");
        BibleList.Items.Add(new ListViewItem([version.Name, description, Path.GetFileName(version.FileName),
            version.Copyright, version.SongFolder.ToString(), version.FontSize.ToString()], available ? 4 : 27)
            { Tag = version });
    }

    private void BuildBibleAssociatedFolder()
    {
        BibleAssociatedFolder.Items.Clear();
        for (int i = 1; i < Gf.MAXSONGSFOLDERS; i++)
        {
            BibleAssociatedFolder.Items.Add(tempFolders[i].Name);
        }
        if (BibleAssociatedFolder.Items.Count > 0)
        {
            BibleAssociatedFolder.SelectedIndex = 0;
        }
    }

    private void btnBibleSearch_Click(object sender, EventArgs e)
    {
        Cursor = Cursors.WaitCursor;
        BibleSearchList.Items.Clear();
        var listedFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (ListViewItem row in BibleList.Items)
            listedFiles.Add(((BibleVersion)row.Tag).FileName);
        try
        {
            foreach (string path in FindUnlistedBibleFiles(Gf.Paths.BibleDir, listedFiles))
            {
                string name = "", description = "", copyright = "", info = "";
                if (Gf.LookUpBibleName(path, ref name, ref description, ref copyright, ref info))
                {
                    BibleSearchList.Items.Add(new ListViewItem([name, description, Path.GetFileName(path), copyright], 4));
                }
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine(ex);
        }
        finally
        {
            Cursor = Cursors.Default;
        }
    }

    internal static IEnumerable<string> FindUnlistedBibleFiles(string directory, HashSet<string> listedFiles)
    {
        foreach (string path in Directory.EnumerateFiles(directory))
        {
            string extension = Path.GetExtension(path);
            if ((extension.Equals(".db", StringComparison.OrdinalIgnoreCase) ||
                 extension.Equals(".mdb", StringComparison.OrdinalIgnoreCase)) && !listedFiles.Contains(Path.GetFileName(path)))
                yield return path;
        }
    }

    private void btnBibleAdd_Click(object sender, EventArgs e)
    {
        AddBibleToList();
    }

    private void BibleSearchList_DoubleClick(object sender, EventArgs e)
    {
        AddBibleToList();
    }

    private void AddBibleToList()
    {
        if (BibleSearchList.Items.Count == 0)
        {
            MessageBox.Show(UiText.Get(nameof(FrmOptions), "NoBiblesToAdd"));
            return;
        }
        if (Gf.GetSelectedIndex(BibleSearchList) < 0)
        {
            MessageBox.Show(UiText.Get(nameof(FrmOptions), "SelectBibleToAdd"));
            return;
        }
        for (int index = BibleSearchList.Items.Count - 1; index >= 0; index--)
        {
            var result = BibleSearchList.Items[index];
            if (result.Selected)
            {
                AddBibleRow(new(null, result.Text, result.SubItems[2].Text, result.SubItems[1].Text,
                    result.SubItems[3].Text, 1, 80));
                result.Remove();
            }
        }
        BibleListChanged = true;
    }

    private void btnBibleRemove_Click(object sender, EventArgs e)
    {
        if (BibleList.Items.Count == 0)
        {
            MessageBox.Show(UiText.Get(nameof(FrmOptions), "NoBiblesToRemove"));
            return;
        }
        if (Gf.GetSelectedIndex(BibleList) < 0)
        {
            MessageBox.Show(UiText.Get(nameof(FrmOptions), "SelectBibleToRemove"));
            return;
        }
        for (int bibleIndex = BibleList.Items.Count - 1; bibleIndex >= 0; bibleIndex--)
        {
            if (BibleList.Items[bibleIndex].Selected)
            {
                BibleList.Items[bibleIndex].Remove();
            }
        }
        BibleListChanged = true;
    }

    private void Bibles_Click(object sender, EventArgs e)
    {
        ToolStripButton toolStripButton = (ToolStripButton)sender;
        string name = toolStripButton.Name;
        if (name == "Bibles_Info")
        {
            DisplayBibleInfo();
        }
        else if (name == "Bibles_Up")
        {
            MoveSelectedBible(-1);
        }
        else if (name == "Bibles_Down")
        {
            MoveSelectedBible(1);
        }
    }

    private void DisplayBibleInfo()
    {
        int count = BibleList.Items.Count;
        if (count < 1)
        {
            return;
        }
        int selectedIndex = Gf.GetSelectedIndex(BibleList);
        if (selectedIndex >= 0)
        {
            string fileName = Gf.Paths.BibleDir + ((BibleVersion)BibleList.Items[selectedIndex].Tag).FileName;
            string Name = "";
            string Description = "";
            string Copyright = "";
            string Info = "";
            if (Gf.LookUpBibleName(fileName, ref Name, ref Description, ref Copyright, ref Info) && Info != "")
            {
                MessageBox.Show(Info, BibleList.Items[selectedIndex].SubItems[1].Text);
            }
        }
    }

    private void MoveSelectedBible(int offset)
    {
        int index = Gf.GetSelectedIndex(BibleList);
        int destination = index + offset;
        if (index < 0 || destination < 0 || destination >= BibleList.Items.Count)
            return;

        var item = BibleList.Items[index];
        item.Remove();
        BibleList.Items.Insert(destination, item);
        item.Selected = true;
        item.Focused = true;
        item.EnsureVisible();
        BibleListChanged = true;
    }

    public void SaveBibleChanges()
    {
        if (originalBibleVersions == null)
            throw new InvalidOperationException(UiText.Get(nameof(FrmOptions), "ReopenToReloadBibles"));
        var edited = new List<BibleVersion>(BibleList.Items.Count);
        foreach (ListViewItem item in BibleList.Items)
            edited.Add((BibleVersion)item.Tag);
        originalBibleVersions.Save(Gf.Paths.BibleDbConnection, edited);
    }

    private void btnBibleNameChange_Click(object sender, EventArgs e)
    {
        int selectedIndex = Gf.GetSelectedIndex(BibleList);
        if (selectedIndex < 0)
        {
            return;
        }
        var item = BibleList.Items[selectedIndex];
        var otherNames = new List<string>(BibleList.Items.Count - 1);
        foreach (ListViewItem other in BibleList.Items)
        {
            if (other != item) otherNames.Add(other.Text);
        }
        using var dialog = new FrmBibleRename(item.Text, otherNames);
        if (dialog.ShowDialog(this) == DialogResult.OK)
        {
            item.Tag = ((BibleVersion)item.Tag) with { Name = dialog.BibleName };
            item.Text = dialog.BibleName;
            BibleListChanged = true;
        }
    }

    private void BibleList_SelectedIndexChanged(object sender, EventArgs e)
    {
        BibleListIndexChanged();
    }

    private void BibleListIndexChanged()
    {
        int selectedIndex = Gf.GetSelectedIndex(BibleList);
        if (selectedIndex >= 0)
        {
            var version = (BibleVersion)BibleList.Items[selectedIndex].Tag;
            bool wasLoading = InitFormLoad;
            InitFormLoad = true;
            BibleAssociatedFolder.SelectedIndex = version.SongFolder - 1;
            BibleFontSizeUpDown.Value = version.FontSize;
            InitFormLoad = wasLoading;
        }
    }

    private void BibleAssociatedFolder_SelectedIndexChanged(object sender, EventArgs e)
    {
        int index = Gf.GetSelectedIndex(BibleList);
        if (InitFormLoad || index < 0 || BibleAssociatedFolder.SelectedIndex < 0)
            return;
        var item = BibleList.Items[index];
        int folder = BibleAssociatedFolder.SelectedIndex + 1;
        item.Tag = ((BibleVersion)item.Tag) with { SongFolder = folder };
        item.SubItems[4].Text = folder.ToString();
        BibleListChanged = true;
    }

    private void BibleFontSizeUpDown_ValueChanged(object sender, EventArgs e)
    {
        int index = Gf.GetSelectedIndex(BibleList);
        if (InitFormLoad || index < 0)
            return;
        var item = BibleList.Items[index];
        int size = (int)BibleFontSizeUpDown.Value;
        item.Tag = ((BibleVersion)item.Tag) with { FontSize = size };
        item.SubItems[5].Text = size.ToString();
        BibleListChanged = true;
    }

    private void BuildLicencesList()
    {
        AdminLic4.Text = Gf.LicenseAdministrators[4].Name;
        AdminLic5.Text = Gf.LicenseAdministrators[5].Name;
        AdminLic6.Text = Gf.LicenseAdministrators[6].Name;
        AdminLic7.Text = Gf.LicenseAdministrators[7].Name;
        AdminLic8.Text = Gf.LicenseAdministrators[8].Name;
        AdminLicNo3.Text = Gf.LicenseAdministrators[3].Number;
        AdminLicNo4.Text = Gf.LicenseAdministrators[4].Number;
        AdminLicNo5.Text = Gf.LicenseAdministrators[5].Number;
        AdminLicNo6.Text = Gf.LicenseAdministrators[6].Number;
        AdminLicNo7.Text = Gf.LicenseAdministrators[7].Number;
        AdminLicNo8.Text = Gf.LicenseAdministrators[8].Number;
        AdminLicPreview3.Text = Gf.LicenseAdministrators[3].DisplayText;
        AdminLicPreview4.Text = Gf.LicenseAdministrators[4].DisplayText;
        AdminLicPreview5.Text = Gf.LicenseAdministrators[5].DisplayText;
        AdminLicPreview6.Text = Gf.LicenseAdministrators[6].DisplayText;
        AdminLicPreview7.Text = Gf.LicenseAdministrators[7].DisplayText;
        AdminLicPreview8.Text = Gf.LicenseAdministrators[8].DisplayText;
        tbNumberSymbol.Text = Gf.Registration.LicenceNumberSymbol;
        cbEnforceDisplay.Checked = Gf.Registration.EnforceLicenceDisplay;
    }

    /// <summary>
    /// Keeps the Licence tab: numbers, number symbol and first-showing choice in the settings, the names of
    /// administrators 4-8 in the songs database (written only when one changed), then reloads the licence lines.
    /// </summary>
    private void SaveLicenceChanges()
    {
        TextBox[] numbers = [null, null, null, AdminLicNo3, AdminLicNo4, AdminLicNo5, AdminLicNo6, AdminLicNo7, AdminLicNo8];
        string[] names = ["", "", "", "", AdminLic4.Text, AdminLic5.Text, AdminLic6.Text, AdminLic7.Text, AdminLic8.Text];
        for (int administratorIndex = 3; administratorIndex <= 8; administratorIndex++)
        {
            Gf.LicenseAdministrators[administratorIndex].Number = DataUtil.Trim(numbers[administratorIndex].Text);
        }
        Gf.Registration.LicenceNumberSymbol = tbNumberSymbol.Text;
        Gf.Registration.EnforceLicenceDisplay = cbEnforceDisplay.Checked;
        Gf.SaveLicenceConfigSettings();
        bool namesChanged = false;
        for (int administratorIndex = 4; administratorIndex <= 8; administratorIndex++)
        {
            namesChanged |= DataUtil.Trim(names[administratorIndex]) != Gf.LicenseAdministrators[administratorIndex].Name;
        }
        if (namesChanged)
        {
            try
            {
                using var connection = DbController.GetDbConnection(Gf.Paths.MainDbConnection);
                Gf.SaveLicenceAdministratorNames(connection, names);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, UiText.Format("gfDatabase", "WriteFailed", ex.Message));
            }
        }
        Gf.LoadLicAdminDetails();
    }

    private void AdminLic_TextChanged(object sender, EventArgs e)
    {
        LicencesPreview();
    }

    private void LicencesPreview()
    {
        AdminLicPreview3.Text = (((DataUtil.Trim(AdminLic3.Text) != "") & (DataUtil.Trim(AdminLicNo3.Text) != "")) ? (DataUtil.Trim(AdminLic3.Text) + tbNumberSymbol.Text + DataUtil.Trim(AdminLicNo3.Text)) : "");
        AdminLicPreview4.Text = (((DataUtil.Trim(AdminLic4.Text) != "") & (DataUtil.Trim(AdminLicNo4.Text) != "")) ? (DataUtil.Trim(AdminLic4.Text) + tbNumberSymbol.Text + DataUtil.Trim(AdminLicNo4.Text)) : "");
        AdminLicPreview5.Text = (((DataUtil.Trim(AdminLic5.Text) != "") & (DataUtil.Trim(AdminLicNo5.Text) != "")) ? (DataUtil.Trim(AdminLic5.Text) + tbNumberSymbol.Text + DataUtil.Trim(AdminLicNo5.Text)) : "");
        AdminLicPreview6.Text = (((DataUtil.Trim(AdminLic6.Text) != "") & (DataUtil.Trim(AdminLicNo6.Text) != "")) ? (DataUtil.Trim(AdminLic6.Text) + tbNumberSymbol.Text + DataUtil.Trim(AdminLicNo6.Text)) : "");
        AdminLicPreview7.Text = (((DataUtil.Trim(AdminLic7.Text) != "") & (DataUtil.Trim(AdminLicNo7.Text) != "")) ? (DataUtil.Trim(AdminLic7.Text) + tbNumberSymbol.Text + DataUtil.Trim(AdminLicNo7.Text)) : "");
        AdminLicPreview8.Text = (((DataUtil.Trim(AdminLic8.Text) != "") & (DataUtil.Trim(AdminLicNo8.Text) != "")) ? (DataUtil.Trim(AdminLic8.Text) + tbNumberSymbol.Text + DataUtil.Trim(AdminLicNo8.Text)) : "");
    }

    private void LoadGeneralSetting()
    {
        VersesMaxUpDown.Value = Gf.Lists.BibleMaxVerses;
        AdhocVersesMaxUpDown.Value = Gf.Lists.BibleMaxAdhocVerses;
        PPMaxUpDown.Value = Gf.Lists.PowerpointMaxFiles;
        EditHistoryMaxUpDown.Value = EditHistory.MaxItems;
        BuildMonitorsList();
        cbDisableScreenSaver.Checked = Gf.Monitors.DisableScreenSaver;
        VideoSizeUpDown1.Value = Gf.MediaOutput.VideoSize;
        Gf.AssignDropDownItem(SelectedMenuItemName: (Gf.MediaOutput.VideoVAlign == 0) ? Video_VAlignTop.Name : ((Gf.MediaOutput.VideoVAlign != 1) ? Video_VAlignBottom.Name : Video_VAlignCentre.Name), SelectedBtn: ref Video_VAlign, InMenuItem1: Video_VAlignTop, InMenuItem2: Video_VAlignCentre, InMenuItem3: Video_VAlignBottom);
        UpdateVideoSizeSample();
        DM_AlwaysUseSecondaryMonitor.Checked = Gf.Monitors.OutputUseSecondary;
        if (Gf.Monitors.OutputOption == 0)
        {
            optDM0.Checked = true;
        }
        else
        {
            optDM1.Checked = true;
        }
        // daniel
        // 스크린 옵션 추가
        optWide.Checked = (Gf.Monitors.Wide) ? true : false;

        DM1UpDownTop.Value = Gf.Monitors.OutputCustomTop;
        DM1UpDownLeft.Value = Gf.Monitors.OutputCustomLeft;
        DM1UpDownWidth.Value = (Gf.Monitors.OutputCustomWidth < 1) ? 1 : Gf.Monitors.OutputCustomWidth;
        DM_CustomAsSingleMonitor.Checked = Gf.Monitors.OutputCustomAsSingle;
        LM_AlwaysUse.Checked = Gf.Monitors.LyricsUseSecondary;
        if (Gf.Monitors.LyricsOption == 1)
        {
            optLM1.Checked = true;
        }
        else
        {
            optLM0.Checked = true;
        }
        LM1UpDownTop.Value = Gf.Monitors.LyricsCustomTop;
        LM1UpDownLeft.Value = Gf.Monitors.LyricsCustomLeft;
        LM1UpDownWidth.Value = ((Gf.Monitors.LyricsCustomWidth < 1) ? 1 : Gf.Monitors.LyricsCustomWidth);
        UpdateCustomMonitorHeights();
        btnLMTextColour.ForeColor = Gf.LyricsMonitor.TextColour;
        btnLMHighlightColour.ForeColor = Gf.LyricsMonitor.HighlightColour;
        btnLMBackColour.ForeColor = Gf.LyricsMonitor.BackColour;
        PreviewFontUpDown.Value = ((Gf.OperatorScreen.PreviewFontSize >= 8) ? Gf.OperatorScreen.PreviewFontSize : 8);
        LMUpDownFontSize.Value = ((Gf.LyricsMonitor.FontSize is >= 8 and <= 40) ? Gf.LyricsMonitor.FontSize : 20);
        LMNotationsUpDownFontSize.Value = ((Gf.LyricsMonitor.NotationsFontSize is >= 8 and <= 40) ? Gf.LyricsMonitor.NotationsFontSize : 20);
        cbLMShowNotations.Checked = Gf.LyricsMonitor.ShowNotations;
        LM_Bold.Checked = Gf.LyricsMonitor.Bold;
        LM_Italic.Checked = Gf.LyricsMonitor.Italic;
        LM_Underline.Checked = Gf.LyricsMonitor.Underline;
        btnTextRegionChangeColour.ForeColor = Gf.OperatorScreen.FocusedTextRegionColour;
        btnTextRegionSlideTextColour.ForeColor = Gf.OperatorScreen.TextRegionSlideTextColour;
        btnTextRegionSlideBackColour.ForeColor = Gf.OperatorScreen.TextRegionSlideBackColour;
        TextRegionUseColour.Checked = Gf.OperatorScreen.UseFocusedTextRegionColour;
        checkBoxPPTab.Checked = Gf.OperatorScreen.UsePowerpointTab;
        checkBoxPPNoPanel.Checked = Gf.MediaOutput.NoPowerpointPanelOverlay;
        checkBoxMediaTab.Checked = Gf.OperatorScreen.UseMediaTab;
        checkBoxMediaNoPanel.Checked = Gf.MediaOutput.NoMediaPanelOverlay;
        checkBoxLMBox.Checked = Gf.OperatorScreen.ShowLyricsMonitorAlertBox;
        cbUseLargestFont.Checked = Gf.TextLayout.UseLargestFontSize;
        cbAutoTextOverflow.Checked = Gf.TextLayout.AutoTextOverflow;
        cbFitTextFileParagraphs.Checked = Gf.TextLayout.FitTextFileParagraphs;
        cbAdvanceNextItem.Checked = Gf.Flow.AdvanceNextItem;
        cbLineBetweenRegions.Checked = Gf.TextLayout.LineBetweenRegions;
        cbWordWrapLeftAlignIndent.Checked = Gf.TextLayout.WordWrapLeftAlignIndent;
        if (Gf.Flow.GapItemOption == GapType.Black)
        {
            rbGapItemOption1.Checked = true;
        }
        else if (Gf.Flow.GapItemOption == GapType.Default)
        {
            rbGapItemOption2.Checked = true;
        }
        else if (Gf.Flow.GapItemOption == GapType.User)
        {
            rbGapItemOption3.Checked = true;
        }
        else
        {
            rbGapItemOption0.Checked = true;
        }
        tbGapLogoLocation.Text = Gf.Flow.GapItemLogoFile;
        cbGapItemUseFade.Checked = Gf.Flow.GapItemUseFade;
        NotationFontFactorUpDown.Value = Gf.TextLayout.NotationFontPercent;
        cbPreviewShowNotations.Checked = Gf.OperatorScreen.PreviewShowNotations;
        cbLineBetweenScreens.Checked = Gf.OperatorScreen.PreviewLineBetweenScreens;
        PreviewFontUpDown.Value = ((Gf.OperatorScreen.PreviewFontSize >= 8) ? Gf.OperatorScreen.PreviewFontSize : 8);
        tbMusicLocation.Text = Gf.Paths.MediaDir;
        tbMusicLocation.BackColor = tbGapLogoLocation.BackColor;
        Gf.LoadBlankCaptureDevices(ref cbCaptureDevices);
        if (Gf.WMP_Present)
        {
            try
            {
                DShowLib.ListCaptureDevices(ref cbCaptureDevices);
            }
            catch
            {
            }
        }
        cbCaptureDevices.SelectedIndex = Gf.MediaOutput.CamNumber - 1;
        TrackBarVolume.Value = (((Gf.MediaOutput.CamVolume >= 0) & (Gf.MediaOutput.CamVolume <= 100)) ? Gf.MediaOutput.CamVolume : 30);
        TrackBarBalance.Value = (((Gf.MediaOutput.CamBalance >= -100) & (Gf.MediaOutput.CamBalance <= 100)) ? Gf.MediaOutput.CamBalance : 0);
        cbMute.Checked = Gf.MediaOutput.CamMute;
        cbWidescreen.Checked = Gf.MediaOutput.CamWidescreen;
        checkBoxLiveCamNoPanel.Checked = Gf.MediaOutput.NoCamPanelOverlay;
        MessageAlertDurationUpDown.Value = Gf.MessageAlert.Duration;
        Message_Scroll.Checked = Gf.MessageAlert.Scroll;
        Message_Flash.Checked = Gf.MessageAlert.Flash;
        Message_Transparent.Checked = Gf.MessageAlert.Transparent;
        MessageComboFont.Text = Gf.MessageAlert.FontName;
        MessageSizeUpDown.Value = Gf.MessageAlert.FontSize;
        btnMessageChangeTextColour.ForeColor = Gf.MessageAlert.TextColour;
        btnMessageChangeBackColour.ForeColor = Gf.MessageAlert.BackColour;
        Gf.AssignDropDownItem(SelectedMenuItemName: (Gf.MessageAlert.TextAlign == 1) ? Message_AlignLeft.Name : ((Gf.MessageAlert.TextAlign != 2) ? Message_AlignRight.Name : Message_AlignCentre.Name), SelectedBtn: ref Message_Align, InMenuItem1: Message_AlignLeft, InMenuItem2: Message_AlignCentre, InMenuItem3: Message_AlignRight);
        Gf.AssignDropDownItem(SelectedMenuItemName: (Gf.MessageAlert.VerticalAlign != 0) ? Message_VAlignBottom.Name : Message_VAlignTop.Name, SelectedBtn: ref Message_VAlign, InMenuItem1: Message_VAlignTop, InMenuItem2: Message_VAlignBottom);
        Message_Bold.Checked = Gf.MessageAlert.Bold;
        Message_Italics.Checked = Gf.MessageAlert.Italic;
        Message_Underline.Checked = Gf.MessageAlert.Underline;
        Message_Shadow.Checked = Gf.MessageAlert.Shadow;
        Message_Outline.Checked = Gf.MessageAlert.Outline;
        ParentalAlertUpDown.Value = Gf.ParentalAlert.Duration;
        Parental_Scroll.Checked = Gf.ParentalAlert.Scroll;
        Parental_Flash.Checked = Gf.ParentalAlert.Flash;
        Parental_Transparent.Checked = Gf.ParentalAlert.Transparent;
        ParentalComboFont.Text = Gf.ParentalAlert.FontName;
        ParentalSizeUpDown.Value = Gf.ParentalAlert.FontSize;
        btnParentalChangeTextColour.ForeColor = Gf.ParentalAlert.TextColour;
        btnParentalChangeBackColour.ForeColor = Gf.ParentalAlert.BackColour;
        ParentalAlert.Text = Gf.ParentalAlert.Heading;
        Gf.AssignDropDownItem(SelectedMenuItemName: (Gf.ParentalAlert.TextAlign == 1) ? Parental_AlignLeft.Name : ((Gf.ParentalAlert.TextAlign != 2) ? Parental_AlignRight.Name : Parental_AlignCentre.Name), SelectedBtn: ref Parental_Align, InMenuItem1: Parental_AlignLeft, InMenuItem2: Parental_AlignCentre, InMenuItem3: Parental_AlignRight);
        Gf.AssignDropDownItem(SelectedMenuItemName: (Gf.ParentalAlert.VerticalAlign != 0) ? Parental_VAlignBottom.Name : Parental_VAlignTop.Name, SelectedBtn: ref Parental_VAlign, InMenuItem1: Parental_VAlignTop, InMenuItem2: Parental_VAlignBottom);
        Parental_Bold.Checked = Gf.ParentalAlert.Bold;
        Parental_Italics.Checked = Gf.ParentalAlert.Italic;
        Parental_Underline.Checked = Gf.ParentalAlert.Underline;
        Parental_Shadow.Checked = Gf.ParentalAlert.Shadow;
        Parental_Outline.Checked = Gf.ParentalAlert.Outline;
        ReferenceAlertDurationUpDown.Value = Gf.ReferenceAlert.Duration;
        Reference_Scroll.Checked = Gf.ReferenceAlert.Scroll;
        Reference_Flash.Checked = Gf.ReferenceAlert.Flash;
        Reference_Transparent.Checked = Gf.ReferenceAlert.Transparent;
        ReferenceComboFont.Text = Gf.ReferenceAlert.FontName;
        ReferenceSizeUpDown.Value = Gf.ReferenceAlert.FontSize;
        btnReferenceChangeTextColour.ForeColor = Gf.ReferenceAlert.TextColour;
        btnReferenceChangeBackColour.ForeColor = Gf.ReferenceAlert.BackColour;
        Gf.AssignDropDownItem(SelectedMenuItemName: (Gf.ReferenceAlert.TextAlign == 1) ? Reference_AlignLeft.Name : ((Gf.ReferenceAlert.TextAlign != 2) ? Reference_AlignRight.Name : Reference_AlignCentre.Name), SelectedBtn: ref Reference_Align, InMenuItem1: Reference_AlignLeft, InMenuItem2: Reference_AlignCentre, InMenuItem3: Reference_AlignRight);
        Gf.AssignDropDownItem(SelectedMenuItemName: (Gf.ReferenceAlert.VerticalAlign == 0) ? Reference_VAlignTop.Name : ((Gf.ReferenceAlert.VerticalAlign != 2) ? Reference_VAlignCentre.Name : Reference_VAlignBottom.Name), SelectedBtn: ref Reference_VAlign, InMenuItem1: Reference_VAlignTop, InMenuItem2: Reference_VAlignCentre, InMenuItem3: Reference_VAlignBottom);
        Reference_Bold.Checked = Gf.ReferenceAlert.Bold;
        Reference_Italics.Checked = Gf.ReferenceAlert.Italic;
        Reference_Underline.Checked = Gf.ReferenceAlert.Underline;
        Reference_Shadow.Checked = Gf.ReferenceAlert.Shadow;
        Reference_Outline.Checked = Gf.ReferenceAlert.Outline;
        cbPick.Checked = Gf.ReferencePick.UsePick;
        cbPickBlank.Checked = Gf.ReferencePick.BlankIfNotFound;
        tbPick.Text = Gf.ReferencePick.PickName;
        tbSubstitute.Text = Gf.ReferencePick.Substitute;
        if (Gf.ReferencePick.Source == 1)
        {
            Reference_Source1.Checked = true;
        }
        else if (Gf.ReferencePick.Source == 2)
        {
            Reference_Source2.Checked = true;
        }
        else if (Gf.ReferencePick.Source == 3)
        {
            Reference_Source3.Checked = true;
        }
        else if (Gf.ReferencePick.Source == 4)
        {
            Reference_Source4.Checked = true;
        }
        else
        {
            Reference_Source0.Checked = true;
        }
        if (Gf.Shortcuts.KeyboardOption == 0)
        {
            rbKeyBoardOpt0.Checked = true;
        }
        else
        {
            rbKeyBoardOpt1.Checked = true;
        }

        ///Global Hook F7 F8
        ChkGlobalHookF7.Checked = Gf.Shortcuts.GlobalF7;
        ChkGlobalHookF8.Checked = Gf.Shortcuts.GlobalF8;

        ///Global Hook F9 F10
        ChkGlobalHookF9.Checked = Gf.Shortcuts.GlobalF9;
        ChkGlobalHookF10.Checked = Gf.Shortcuts.GlobalF10;

        ChkGlobalHookArrow.Checked = Gf.Shortcuts.GlobalArrow;
        ChkGlobalHookCtrlArrow.Checked = Gf.Shortcuts.GlobalCtrlArrow;

    }

    private void optDM_CheckedChanged(object sender, EventArgs e)
    {
        UpdateOptFields(1);
    }

    private void optLM_CheckedChanged(object sender, EventArgs e)
    {
        UpdateOptFields(2);
    }

    private void UpdateOptFields(int MonitorType)
    {
        if (MonitorType == 1)
        {
            DualMonitorList.Enabled = (optDM0.Checked ? true : false);
            DM_AlwaysUseSecondaryMonitor.Enabled = (optDM0.Checked ? true : false);
            DM1UpDownTop.Enabled = (optDM1.Checked ? true : false);
            DM1UpDownLeft.Enabled = (optDM1.Checked ? true : false);
            DM1UpDownWidth.Enabled = (optDM1.Checked ? true : false);
            DM_CustomAsSingleMonitor.Enabled = (optDM1.Checked ? true : false);
            groupBoxDM.Enabled = !Gf.Show.Running;
        }
        else
        {
            LyricsMonitorList.Enabled = (optLM0.Checked ? true : false);
            LM_AlwaysUse.Enabled = (optLM0.Checked ? true : false);
            LM1UpDownTop.Enabled = (optLM1.Checked ? true : false);
            LM1UpDownLeft.Enabled = (optLM1.Checked ? true : false);
            LM1UpDownWidth.Enabled = (optLM1.Checked ? true : false);
            groupBoxLM.Enabled = !Gf.Show.Running;
        }
    }

    private void DM1UpDownWidth_ValueChanged(object sender, EventArgs e) => UpdateCustomMonitorHeights();

    private void LM1UpDownWidth_ValueChanged(object sender, EventArgs e) => UpdateCustomMonitorHeights();

    private void UpdateCustomMonitorHeights()
    {
        DM1UpDownHeight.Value = MonitorLayout.HeightForWidth((int)DM1UpDownWidth.Value, optWide.Checked);
        LM1UpDownHeight.Value = MonitorLayout.HeightForWidth((int)LM1UpDownWidth.Value, optWide.Checked);
    }
    private void btnLMTextColour_Click(object sender, EventArgs e)
    {
        Color ColourSymbol = btnLMTextColour.ForeColor;
        Gf.SelectColorFromBtn(ref btnLMTextColour, ref ColourSymbol);
    }

    private void btnLMHighlightColour_Click(object sender, EventArgs e)
    {
        Color ColourSymbol = btnLMHighlightColour.ForeColor;
        Gf.SelectColorFromBtn(ref btnLMHighlightColour, ref ColourSymbol);
    }

    private void btnLMBackColour_Click(object sender, EventArgs e)
    {
        Color ColourSymbol = btnLMBackColour.ForeColor;
        Gf.SelectColorFromBtn(ref btnLMBackColour, ref ColourSymbol);
    }


    public void BuildMonitorsList()
    {
        var displays = DisplayInfo.GetDisplays();
        MonitorPicker.Populate(DualMonitorList.ComboBox, displays, MonitorPurpose.Output, Gf.Monitors.OutputName);
        MonitorPicker.Populate(LyricsMonitorList.ComboBox, displays, MonitorPurpose.Lyrics, Gf.Monitors.LyricsName);
    }

    private void Monitor_Info_Click(object sender, EventArgs e)
    {
        var displays = DisplayInfo.GetDisplays();
        string name = MonitorPicker.SelectedId(DualMonitorList.ComboBox);
        if (name == MonitorLayout.Auto)
            name = MonitorLayout.ResolveOutput(displays, name, DM_AlwaysUseSecondaryMonitor.Checked, optWide.Checked).DeviceName;
        ShowMonitorInfo(MonitorLayout.FindDisplay(displays, name), UiText.Get(nameof(FrmOptions), "NoOutputMonitor"));
    }

    private void LyricsMonitor_Info_Click(object sender, EventArgs e)
    {
        var display = MonitorLayout.FindDisplay(DisplayInfo.GetDisplays(), MonitorPicker.SelectedId(LyricsMonitorList.ComboBox));
        ShowMonitorInfo(display is { IsPrimary: false } ? display : null, UiText.Get(nameof(FrmOptions), "NoLyricsMonitor"));
    }

    private static void ShowMonitorInfo(MonitorDevice display, string missingMessage)
    {
        if (display == null)
        {
            MessageBox.Show(missingMessage);
            return;
        }
        Rectangle bounds = display.Bounds;
        MessageBox.Show(UiText.Format(nameof(FrmOptions), "MonitorInfo", display.Label, bounds.Top, bounds.Left, bounds.Width, bounds.Height));
    }
    private void btnTextRegionChangeColour_Click(object sender, EventArgs e)
    {
        Color ColourSymbol = btnTextRegionChangeColour.ForeColor;
        Gf.SelectColorFromBtn(ref btnTextRegionChangeColour, ref ColourSymbol);
    }

    private void btnTextRegionSlideTextColour_Click(object sender, EventArgs e)
    {
        Color ColourSymbol = btnTextRegionSlideTextColour.ForeColor;
        Gf.SelectColorFromBtn(ref btnTextRegionSlideTextColour, ref ColourSymbol);
    }

    private void btnTextRegionSlideBackColour_Click(object sender, EventArgs e)
    {
        Color ColourSymbol = btnTextRegionSlideBackColour.ForeColor;
        Gf.SelectColorFromBtn(ref btnTextRegionSlideBackColour, ref ColourSymbol);
    }

    private void Message_Align_DropDownItemClicked(object sender, ToolStripItemClickedEventArgs e)
    {
        Gf.AssignDropDownItem(ref Message_Align, e.ClickedItem.Name, Message_AlignLeft, Message_AlignCentre, Message_AlignRight);
    }

    private void Message_VAlign_DropDownItemClicked(object sender, ToolStripItemClickedEventArgs e)
    {
        Gf.AssignDropDownItem(ref Message_VAlign, e.ClickedItem.Name, Message_VAlignTop, Message_VAlignBottom);
    }

    private void Parental_Align_DropDownItemClicked(object sender, ToolStripItemClickedEventArgs e)
    {
        Gf.AssignDropDownItem(ref Parental_Align, e.ClickedItem.Name, Parental_AlignLeft, Parental_AlignCentre, Parental_AlignRight);
    }

    private void Parental_VAlign_DropDownItemClicked(object sender, ToolStripItemClickedEventArgs e)
    {
        Gf.AssignDropDownItem(ref Parental_VAlign, e.ClickedItem.Name, Parental_VAlignTop, Parental_VAlignBottom);
    }

    private void Reference_Align_DropDownItemClicked(object sender, ToolStripItemClickedEventArgs e)
    {
        Gf.AssignDropDownItem(ref Reference_Align, e.ClickedItem.Name, Reference_AlignLeft, Reference_AlignCentre, Reference_AlignRight);
    }

    private void Reference_VAlign_DropDownItemClicked(object sender, ToolStripItemClickedEventArgs e)
    {
        Gf.AssignDropDownItem(ref Reference_VAlign, e.ClickedItem.Name, Reference_VAlignTop, Reference_VAlignCentre, Reference_VAlignBottom);
    }

    private void btnParentalChangeTextColour_Click(object sender, EventArgs e)
    {
        Color ColourSymbol = btnParentalChangeTextColour.ForeColor;
        Gf.SelectColorFromBtn(ref btnParentalChangeTextColour, ref ColourSymbol);
    }

    private void btnParentalChangeBackColour_Click(object sender, EventArgs e)
    {
        Color ColourSymbol = btnParentalChangeBackColour.ForeColor;
        Gf.SelectColorFromBtn(ref btnParentalChangeBackColour, ref ColourSymbol);
    }

    private void btnMessageChangeTextColour_Click(object sender, EventArgs e)
    {
        Color ColourSymbol = btnMessageChangeTextColour.ForeColor;
        Gf.SelectColorFromBtn(ref btnMessageChangeTextColour, ref ColourSymbol);
    }

    private void btnMessageChangeBackColour_Click(object sender, EventArgs e)
    {
        Color ColourSymbol = btnMessageChangeBackColour.ForeColor;
        Gf.SelectColorFromBtn(ref btnMessageChangeBackColour, ref ColourSymbol);
    }

    private void btnReferenceChangeTextColour_Click(object sender, EventArgs e)
    {
        Color ColourSymbol = btnReferenceChangeTextColour.ForeColor;
        Gf.SelectColorFromBtn(ref btnReferenceChangeTextColour, ref ColourSymbol);
    }

    private void btnReferenceChangeBackColour_Click(object sender, EventArgs e)
    {
        Color ColourSymbol = btnReferenceChangeBackColour.ForeColor;
        Gf.SelectColorFromBtn(ref btnReferenceChangeBackColour, ref ColourSymbol);
    }

    private void ShowHeadingsPercentSizeUpDown_ValueChanged(object sender, EventArgs e)
    {
        tempFolders[CurFolder].HeadingPercentSize = (int)ShowHeadingsPercentSizeUpDown.Value;
    }

    private void rbHeadingFontSettings_CheckedChanged(object sender, EventArgs e)
    {
        Control control = (Control)sender;
        if (Convert.ToInt32(control.Tag) == 0)
        {
            tempFolders[CurFolder].HeadingOption = 0;
        }
        else if (Convert.ToInt32(control.Tag) == 1)
        {
            tempFolders[CurFolder].HeadingOption = 1;
        }
        else if (Convert.ToInt32(control.Tag) == 2)
        {
            tempFolders[CurFolder].HeadingOption = 2;
        }
    }

    private void KyTextBoxesColourBackground()
    {
        Color backColor = AdminLicNo3.BackColor;
        Color backColor2 = BackColor;
        kbAction0.BackColor = backColor;
        kbAction1.BackColor = backColor;
        kbAction2.BackColor = backColor;
        kbAction3.BackColor = backColor;
        kbAction4.BackColor = backColor;
        kbAction5.BackColor = backColor;
        kbAction6.BackColor = backColor;
        kbAction7.BackColor = backColor;
        kbSelect00.BackColor = backColor2;
        kbSelect01.BackColor = backColor2;
        kbSelect02.BackColor = backColor2;
        kbSelect03.BackColor = backColor2;
        kbSelect04.BackColor = backColor2;
        kbSelect05.BackColor = backColor2;
        kbSelect06.BackColor = backColor2;
        kbSelect07.BackColor = backColor2;
        kbSelect10.BackColor = backColor2;
        kbSelect11.BackColor = backColor2;
        kbSelect12.BackColor = backColor2;
        kbSelect13.BackColor = backColor2;
        kbSelect14.BackColor = backColor2;
        kbSelect15.BackColor = backColor2;
        kbSelect16.BackColor = backColor2;
        kbSelect17.BackColor = backColor2;
        if (rbKeyBoardOpt0.Checked)
        {
            kbSelect00.BackColor = backColor;
            kbSelect01.BackColor = backColor;
            kbSelect02.BackColor = backColor;
            kbSelect03.BackColor = backColor;
            kbSelect04.BackColor = backColor;
            kbSelect05.BackColor = backColor;
            kbSelect06.BackColor = backColor;
            kbSelect07.BackColor = backColor;
        }
        else
        {
            kbSelect10.BackColor = backColor;
            kbSelect11.BackColor = backColor;
            kbSelect12.BackColor = backColor;
            kbSelect13.BackColor = backColor;
            kbSelect14.BackColor = backColor;
            kbSelect15.BackColor = backColor;
            kbSelect16.BackColor = backColor;
            kbSelect17.BackColor = backColor;
        }
    }

    private void rbKeyBoardOpt0_CheckedChanged(object sender, EventArgs e)
    {
        KyTextBoxesColourBackground();
    }

    private void MusicLocationBtn_Click(object sender, EventArgs e)
    {
        folderBrowserDialog1.SelectedPath = ((DataUtil.Trim(tbMusicLocation.Text) != "") ? DataUtil.Trim(tbMusicLocation.Text) : Gf.Paths.MediaDir);
        folderBrowserDialog1.Description = UiText.Get(nameof(FrmOptions), "MediaFolderDescription");
        if (folderBrowserDialog1.ShowDialog() == DialogResult.OK)
        {
            tbMusicLocation.Text = folderBrowserDialog1.SelectedPath;
            if (DataUtil.Right(tbMusicLocation.Text, 1) != "\\")
            {
                tbMusicLocation.Text += "\\";
            }
        }
    }

    private void GapLogoLocationBtn_Click(object sender, EventArgs e)
    {
        tbGapLogoLocation.Text = DataUtil.Trim(tbGapLogoLocation.Text);
        string initialDirectory = (tbGapLogoLocation.Text != "") ? Path.GetDirectoryName(tbGapLogoLocation.Text) : "";
        if (initialDirectory == "")
        {
            initialDirectory = Gf.Paths.ImagesDir;
        }
        OpenFileDialog1.Filter = UiText.Get(nameof(FrmOptions), "ImageFilter");
        OpenFileDialog1.InitialDirectory = initialDirectory;
        OpenFileDialog1.AddExtension = true;
        OpenFileDialog1.FileName = "";
        if (OpenFileDialog1.ShowDialog() == DialogResult.OK)
        {
            tbGapLogoLocation.Text = OpenFileDialog1.FileName;
            rbGapItemOption3.Checked = true;
        }
    }

    private void tbGapLogoLocation_TextChanged(object sender, EventArgs e)
    {
        if (!InitFormLoad)
        {
            rbGapItemOption3.Checked = true;
        }
    }

    private void VideoSizeUpDown1_ValueChanged(object sender, EventArgs e)
    {
        UpdateVideoSizeSample();
    }

    private void UpdateVideoSizeSample()
    {
        int sampleWidth = panelVideoHolder.Width * (int)VideoSizeUpDown1.Value / 100;
        int sampleHeight = sampleWidth * 3 / 4;
        int sampleLeft = (panelVideoHolder.Width - sampleWidth) / 2 - 1;
        sampleLeft = ((sampleLeft >= 0) ? sampleLeft : 0);
        panelVideoSize.Left = sampleLeft;
        panelVideoSize.Width = sampleWidth;
        panelVideoSize.Height = sampleHeight;
        var sampleTop = DataUtil.ObjToInt(Video_VAlign.Tag) switch
        {
            2 => panelVideoHolder.Height - sampleHeight,
            1 => (panelVideoHolder.Height - sampleHeight) / 2,
            _ => 0,
        };
        int top = sampleTop;
        panelVideoSize.Top = top;
    }

    private void Video_VAlign_DropDownItemClicked(object sender, ToolStripItemClickedEventArgs e)
    {
        Gf.AssignDropDownItem(ref Video_VAlign, e.ClickedItem.Name, Video_VAlignTop, Video_VAlignCentre, Video_VAlignBottom);
        UpdateVideoSizeSample();
    }

                    private void optStandard_CheckedChanged(object sender, EventArgs e)
    {

    }

    private void optWide_CheckedChanged(object sender, EventArgs e) => UpdateCustomMonitorHeights();

    private void ChkGlobalHookArrow_CheckedChanged(object sender, EventArgs e)
    {
        if(ChkGlobalHookArrow.Checked)
        {
            ChkGlobalHookCtrlArrow.Checked = false;
        }
    }

    private void ChkGlobalHookCtrlArrow_CheckedChanged(object sender, EventArgs e)
    {
        if (ChkGlobalHookCtrlArrow.Checked)
        {
            ChkGlobalHookArrow.Checked = false;
        }
    }
}
