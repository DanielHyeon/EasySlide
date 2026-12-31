using static Axicultus.Interop.DesktopWindows;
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
using System.Collections.Generic;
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

// The format panels (default and individual) and the preview and output text boxes.
public partial class FrmMain
{
    private void UpdateDefaultFields()
    {
        Gf.AssignDropDownItem(SelectedMenuItemName: (Gf.ListFormat.ShowSongHeadings == 0) ? Def_HeadNoTitles.Name : ((Gf.ListFormat.ShowSongHeadings != 1) ? Def_HeadFirstScreen.Name : Def_HeadAllTitles.Name), SelectedBtn: Def_Head, InMenuItem1: Def_HeadNoTitles, InMenuItem2: Def_HeadAllTitles, InMenuItem3: Def_HeadFirstScreen);
        Gf.AssignDropDownItem(SelectedMenuItemName: (Gf.ListFormat.ShowSongHeadingsAlign == 1) ? Def_HeadAlignAsR2.Name : ((Gf.ListFormat.ShowSongHeadingsAlign == 2) ? Def_HeadAlignLeft.Name : ((Gf.ListFormat.ShowSongHeadingsAlign == 3) ? Def_HeadAlignCentre.Name : ((Gf.ListFormat.ShowSongHeadingsAlign != 4) ? Def_HeadAlignAsR1.Name : Def_HeadAlignRight.Name))), SelectedBtn: Def_HeadAlign, InMenuItem1: Def_HeadAlignAsR1, InMenuItem2: Def_HeadAlignAsR2, InMenuItem3: Def_HeadAlignLeft, InMenuItem4: Def_HeadAlignCentre, InMenuItem5: Def_HeadAlignRight);
        Def_Shadow.Checked = ((Gf.ListFormat.UseShadowFont == 1) ? true : false);
        Def_Outline.Checked = ((Gf.ListFormat.UseOutlineFont == 1) ? true : false);
        Gf.AssignDropDownItem(SelectedMenuItemName: (Gf.ListFormat.ShowLyrics == 0) ? Def_ShowRegion1.Name : ((Gf.ListFormat.ShowLyrics != 1) ? Def_ShowRegionBoth.Name : Def_ShowRegion2.Name), SelectedBtn: Def_Region, InMenuItem1: Def_ShowRegion1, InMenuItem2: Def_ShowRegion2, InMenuItem3: Def_ShowRegionBoth);
        Gf.AssignDropDownItem(SelectedMenuItemName: (Gf.ListFormat.ShowVerticalAlign == 0) ? Def_VAlignTop.Name : ((Gf.ListFormat.ShowVerticalAlign != 1) ? Def_VAlignBottom.Name : Def_VAlignCentre.Name), SelectedBtn: Def_VAlign, InMenuItem1: Def_VAlignTop, InMenuItem2: Def_VAlignCentre, InMenuItem3: Def_VAlignBottom);
        Def_Interlace.Checked = ((Gf.ListFormat.ShowInterlace == 1) ? true : false);
        Def_Notations.Checked = ((Gf.ListFormat.ShowNotations == 1) ? true : false);
        Def_ToZero.Checked = ((Gf.ListFormat.ShowCapoZero == 1) ? true : false);
        Gf.AssignDropDownItem(SelectedMenuItemName: (Gf.ListFormat.BackgroundMode == ImageMode.Tile) ? Def_ImageTile.Name : ((Gf.ListFormat.BackgroundMode != ImageMode.Centre) ? Def_ImageBestFit.Name : Def_ImageCentre.Name), SelectedBtn: Def_ImageMode, InMenuItem1: Def_ImageTile, InMenuItem2: Def_ImageCentre, InMenuItem3: Def_ImageBestFit);
        UpdateDefaultNoImageButton();
        Gf.AssignDropDownItem(SelectedMenuItemName: (Gf.Folders[0].FontAlign[0] == 1) ? Def_R1AlignLeft.Name : ((Gf.Folders[0].FontAlign[0] != 2) ? Def_R1AlignRight.Name : Def_R1AlignCentre.Name), SelectedBtn: Def_R1Align, InMenuItem1: Def_R1AlignLeft, InMenuItem2: Def_R1AlignCentre, InMenuItem3: Def_R1AlignRight);
        Gf.AssignDropDownItem(SelectedMenuItemName: (Gf.Folders[0].FontAlign[1] == 1) ? Def_R2AlignLeft.Name : ((Gf.Folders[0].FontAlign[1] != 2) ? Def_R2AlignRight.Name : Def_R2AlignCentre.Name), SelectedBtn: Def_R2Align, InMenuItem1: Def_R2AlignLeft, InMenuItem2: Def_R2AlignCentre, InMenuItem3: Def_R2AlignRight);
        Def_BackColour.ForeColor = Gf.ListFormat.ShowScreenColour[0];
        Def_R1Colour.ForeColor = Gf.ListFormat.ShowFontColour[0];
        Def_R2Colour.ForeColor = Gf.ListFormat.ShowFontColour[1];
        UpdatingDefaultFields = true;
        Def_TransItem.SelectedIndex = Gf.ListFormat.ShowItemTransition;
        Def_TransSlides.SelectedIndex = Gf.ListFormat.ShowSlideTransition;
        AssignMediaText(Def_AssignMedia, Gf.ListFormat.MediaOption);
        UpdatingDefaultFields = false;
    }

    private void UpdateDefaultNoImageButton()
    {
        if (Gf.ListFormat.BackgroundPicture != "")
        {
            Def_NoImage.Enabled = true;
            Def_NoImage.ToolTipText = UiText.Format(nameof(FrmMain), "RemoveDefaultBackground", Gf.ListFormat.BackgroundPicture);
        }
        else
        {
            Def_NoImage.ToolTipText = UiText.Get(nameof(FrmMain), "NoDefaultBackground");
            Def_NoImage.Enabled = false;
        }
    }

    private void UpdateDisplayPanelFields()
    {
        Def_PanelTransparent.Checked = ((Gf.ListFormat.PanelBackColourTransparent > 0) ? true : false);
        Def_PanelAsR1.Checked = ((Gf.ListFormat.PanelTextColourAsRegion1 > 0) ? true : false);
        Def_PanelShow.Checked = ((Gf.ListFormat.ShowDataDisplayMode > 0) ? true : false);
        Def_PanelSong.Checked = ((Gf.ListFormat.ShowDataDisplaySongs > 0) ? true : false);
        Def_PanelSlides.Checked = ((Gf.ListFormat.ShowDataDisplaySlides > 0) ? true : false);
        Def_PanelTitle.Checked = ((Gf.ListFormat.ShowDataDisplayTitle > 0) ? true : false);
        Def_PanelCopyright.Checked = ((Gf.ListFormat.ShowDataDisplayCopyright > 0) ? true : false);
        Def_PanelPrevNext.Checked = ((Gf.ListFormat.ShowDataDisplayPrevNext > 0) ? true : false);
        Def_PanelFontBold.Checked = ((Gf.ListFormat.ShowDataDisplayFontBold > 0) ? true : false);
        Def_PanelFontItalics.Checked = ((Gf.ListFormat.ShowDataDisplayFontItalic > 0) ? true : false);
        Def_PanelFontUnderline.Checked = ((Gf.ListFormat.ShowDataDisplayFontUnderline > 0) ? true : false);
        Def_PanelFontShadow.Checked = ((Gf.ListFormat.ShowDataDisplayFontShadow > 0) ? true : false);
        Def_PanelFontOutline.Checked = ((Gf.ListFormat.ShowDataDisplayFontOutline > 0) ? true : false);
        int heightPercent = (int)(Gf.ListFormat.BottomBorderFactor * 100.0);
        if (heightPercent is < 6 or > 20)
        {
            heightPercent = 6;
        }
        // The clamped value, kept within the control's own range (setting Value out of range throws).
        Def_PanelHeight.Value = Math.Max(Def_PanelHeight.Minimum, Math.Min(Def_PanelHeight.Maximum, heightPercent));
        Def_PanelFontOutline.Checked = ((Gf.ListFormat.ShowDataDisplayFontOutline > 0) ? true : false);
        Def_PanelTextColour.ForeColor = Gf.ListFormat.PanelTextColour;
        Def_PanelBackColour.ForeColor = Gf.ListFormat.PanelBackColour;
        Def_PanelFontList.Text = Gf.ListFormat.ShowDataDisplayFontName;
    }

    private void UpdateDisplayPanelData(bool RefreshSlides)
    {
        SaveWorshipList();
        if (Gf.PreviewItem.ItemID != "")
        {
            RefreshSlidesFonts(Gf.PreviewItem, ImageTransitionControl.TransitionAction.None);
        }
        if (Gf.OutputItem.ItemID != "")
        {
            RefreshSlidesFonts(Gf.OutputItem, ImageTransitionControl.TransitionAction.None);
        }
        if (Gf.Show.Running)
        {
            RemoteControlLiveShow(LiveShowAction.Remote_FormatChanged);
            if (RefreshSlides)
            {
                RemoteControlLiveShow(LiveShowAction.Remote_FormatChanged);
            }
            else
            {
                RemoteControlLiveShow(LiveShowAction.Remote_PanelChanged);
            }
        }
    }

    private void DefApplyDefaultsBtn_Click(object sender, EventArgs e)
    {
        if (WorshipListItems.Items.Count == 0) return;
        var (previewChanged, outputChanged) = ApplyWorshipListDefaults(WorshipListItems.Items, Gf.PreviewItem, Gf.OutputItem);
        if (previewChanged)
        {
            AllowIndividualFormat(AllowFormat: true, BoxChecked: false);
            UpdateFormatFields();
        }
        SaveWorshipList();
        if (previewChanged) RefreshDefaultPreview(true, ImageTransitionControl.TransitionAction.None);
        if (outputChanged) RefreshDefaultOutput(true, ImageTransitionControl.TransitionAction.None);
    }

    private void ApplyDefaultData(bool StartAtFirstSlide)
    {
        ApplyDefaultData(StartAtFirstSlide, ImageTransitionControl.TransitionAction.None);
    }

    private void ApplyDefaultData(bool StartAtFirstSlide, ImageTransitionControl.TransitionAction TransitionAction)
    {
        // a071: NoIndividualFormat cuts the preview's slides again already: the preview keeps the line of the slides before.
        int[,] previewSlides = (int[,])Gf.PreviewItem.Slide.Clone();
        int previewTotal = Gf.PreviewItem.TotalSlides;
        if (Ind_checkBox.Checked)
        {
            ApplyIndividualFormat(Gf.PreviewItem);
        }
        else
        {
            NoIndividualFormat();
        }
        if (!StartAtFirstSlide)
        {
            Gf.KeepShownLine(Gf.PreviewItem, previewSlides, previewTotal);
        }
        SaveWorshipList();
        RefreshDefaultPreview(StartAtFirstSlide, TransitionAction);
        RefreshDefaultOutput(StartAtFirstSlide, TransitionAction);
    }

    private void RefreshDefaultPreview(bool StartAtFirstSlide, ImageTransitionControl.TransitionAction TransitionAction)
    {
        Gf.SetShowBackground(Gf.PreviewItem, ref PreviewScreen);
        if (Gf.PreviewItem.ItemID != "")
        {
            if (StartAtFirstSlide)
            {
                Gf.PreviewItem.CurSlide = 1;
            }
            RefreshSlidesFonts(Gf.PreviewItem, TransitionAction, keepShownLine: !StartAtFirstSlide);
            ApplyLyricsRichTextBoxFont(0);
        }
        else
        {
            ResetMainPictureBox(Gf.PreviewItem);
        }
    }

    private void RefreshDefaultOutput(bool StartAtFirstSlide, ImageTransitionControl.TransitionAction TransitionAction)
    {
        if (!Gf.OutputItem.UseDefaultFormat || Gf.OutputItem.ItemID == "")
        {
            return;
        }
        if (StartAtFirstSlide)
        {
            Gf.OutputItem.CurSlide = 1;
        }
        else if (Gf.OutputItem.Type is not ("P" or "M"))
        {
            // a071: the slides can be cut otherwise (shown chords take room on every line): the output, and the show
            // that loads the item on the output's slide, stay on the line shown.
            SetItemFontSettings(Gf.OutputItem);
            Gf.FormatKeepingShownLine(Gf.OutputItem);
        }
        if (Gf.Show.Running)
        {
            Gf.Show.LastItemTransition = TransitionAction;
            RemoteControlLiveShow(LiveShowAction.Remote_SongReloaded);
        }
        RefreshSlidesFonts(Gf.OutputItem, TransitionAction);
        ApplyLyricsRichTextBoxFont(1);
    }

    private bool RefreshSlidesFonts(SongSettings InItem)
    {
        return RefreshSlidesFonts(InItem, ImageTransitionControl.TransitionAction.AsStored);
    }

    private bool RefreshSlidesFonts(SongSettings InItem, ImageTransitionControl.TransitionAction TransitionAction, bool keepShownLine = false)
    {
        SetItemFontSettings(InItem);
        if (InItem.Type == "P")
        {
            // No lyrics to cut into slides: the slide count and the verse marks are the file's and stay (a137).
            return ShowSlide(InItem, TransitionAction);
        }
        if (keepShownLine)
        {
            Gf.FormatKeepingShownLine(InItem);
        }
        else
        {
            Gf.FormatDisplayLyrics(InItem, PrepareSlides: true, UseStoredSequence: true);
        }
        return ShowSlide(InItem, TransitionAction);
    }

    private void Def_Items_MouseUp(object sender, MouseEventArgs e)
    {
        ToolStripButton toolStripButton = (ToolStripButton)sender;
        string name = toolStripButton.Name;
        if (name == "Def_LoadTemplate")
        {
            LoadWorshipListTemplate();
        }
        else if (name == "Def_SaveTemplate")
        {
            SaveWorshipListTemplate(Gf.Paths.WorshipDir + Gf.OpenLists.WorshipList + ".est", Gf.Paths.WorshipTemplatesDir);
        }
        else if (name == "Def_Shadow")
        {
            Gf.ListFormat.UseShadowFont = (toolStripButton.Checked ? 1 : 0);
            ApplyDefaultData(StartAtFirstSlide: false);
        }
        else if (name == "Def_Outline")
        {
            Gf.ListFormat.UseOutlineFont = (toolStripButton.Checked ? 1 : 0);
            ApplyDefaultData(StartAtFirstSlide: false);
        }
        else if (name == "Def_Interlace")
        {
            Gf.ListFormat.ShowInterlace = (toolStripButton.Checked ? 1 : 0);
            ApplyDefaultData(StartAtFirstSlide: false);
        }
        else if (name == "Def_Notations")
        {
            Gf.ListFormat.ShowNotations = (toolStripButton.Checked ? 1 : 0);
            ApplyDefaultData(StartAtFirstSlide: false); // a071: the preview, the output and the show stay on their lines
        }
        else if (name == "Def_ToZero")
        {
            Gf.ListFormat.ShowCapoZero = (toolStripButton.Checked ? 1 : 0);
            ApplyDefaultData(StartAtFirstSlide: true);
        }
        else if (name == "Def_R1Colour")
        {
            if (Gf.SelectColorFromBtn(Def_R1Colour, ref Gf.ListFormat.ShowFontColour[0]))
            {
                ApplyDefaultData(StartAtFirstSlide: false);
            }
        }
        else if (name == "Def_R2Colour")
        {
            if (Gf.SelectColorFromBtn(Def_R2Colour, ref Gf.ListFormat.ShowFontColour[1]))
            {
                ApplyDefaultData(StartAtFirstSlide: false);
            }
        }
        else if (name == "Def_NoImage")
        {
            Def_SetNoImage();
        }
        else if (name == "Def_BackColour")
        {
            if (Gf.SelectBackgroundColors(Def_BackColour, ref Gf.ListFormat.ShowScreenColour[0], ref Gf.ListFormat.ShowScreenColour[1], ref Gf.ListFormat.ShowScreenStyle, IsDefault: true))
            {
                SetMainDefaultBackScreen();
                Def_SetNoImage();
            }
        }
        else if (name == "Def_AssignMedia")
        {
            Def_Media_Clicked();
        }
        else if (name == "Def_PanelAsR1")
        {
            Gf.ListFormat.PanelTextColourAsRegion1 = (toolStripButton.Checked ? 1 : 0);
            UpdateDisplayPanelData(RefreshSlides: false);
        }
        else if (name == "Def_PanelTextColour")
        {
            if (Gf.SelectColorFromBtn(Def_PanelTextColour, ref Gf.ListFormat.PanelTextColour))
            {
                UpdateDisplayPanelData(RefreshSlides: false);
            }
        }
        else if (name == "Def_PanelTransparent")
        {
            Gf.ListFormat.PanelBackColourTransparent = (toolStripButton.Checked ? 1 : 0);
            UpdateDisplayPanelData(RefreshSlides: false);
        }
        else if (name == "Def_PanelBackColour")
        {
            if (Gf.SelectColorFromBtn(Def_PanelBackColour, ref Gf.ListFormat.PanelBackColour))
            {
                UpdateDisplayPanelData(RefreshSlides: false);
            }
        }
        else if (name == "Def_PanelShow")
        {
            Gf.ListFormat.ShowDataDisplayMode = (toolStripButton.Checked ? 1 : 0);
            UpdateDisplayPanelData(RefreshSlides: false);
        }
        else if (name == "Def_PanelSong")
        {
            Gf.ListFormat.ShowDataDisplaySongs = (toolStripButton.Checked ? 1 : 0);
            UpdateDisplayPanelData(RefreshSlides: false);
        }
        else if (name == "Def_PanelSlides")
        {
            Gf.ListFormat.ShowDataDisplaySlides = (toolStripButton.Checked ? 1 : 0);
            UpdateDisplayPanelData(RefreshSlides: false);
        }
        else if (name == "Def_PanelTitle")
        {
            Gf.ListFormat.ShowDataDisplayTitle = (toolStripButton.Checked ? 1 : 0);
            UpdateDisplayPanelData(RefreshSlides: false);
        }
        else if (name == "Def_PanelCopyright")
        {
            Gf.ListFormat.ShowDataDisplayCopyright = (toolStripButton.Checked ? 1 : 0);
            UpdateDisplayPanelData(RefreshSlides: false);
        }
        else if (name == "Def_PanelPrevNext")
        {
            Gf.ListFormat.ShowDataDisplayPrevNext = (toolStripButton.Checked ? 1 : 0);
            UpdateDisplayPanelData(RefreshSlides: false);
        }
        else if (name == "Def_PanelFontBold")
        {
            Gf.ListFormat.ShowDataDisplayFontBold = (toolStripButton.Checked ? 1 : 0);
            UpdateDisplayPanelData(RefreshSlides: false);
        }
        else if (name == "Def_PanelFontItalics")
        {
            Gf.ListFormat.ShowDataDisplayFontItalic = (toolStripButton.Checked ? 1 : 0);
            UpdateDisplayPanelData(RefreshSlides: false);
        }
        else if (name == "Def_PanelFontUnderline")
        {
            Gf.ListFormat.ShowDataDisplayFontUnderline = (toolStripButton.Checked ? 1 : 0);
            UpdateDisplayPanelData(RefreshSlides: false);
        }
        else if (name == "Def_PanelFontShadow")
        {
            Gf.ListFormat.ShowDataDisplayFontShadow = (toolStripButton.Checked ? 1 : 0);
            UpdateDisplayPanelData(RefreshSlides: false);
        }
        else if (name == "Def_PanelFontOutline")
        {
            Gf.ListFormat.ShowDataDisplayFontOutline = (toolStripButton.Checked ? 1 : 0);
            UpdateDisplayPanelData(RefreshSlides: false);
        }
    }

    private void Def_PanelHeight_MouseUp(object sender, MouseEventArgs e)
    {
        Gf.ListFormat.BottomBorderFactor = (double)Def_PanelHeight.Value / 100.0;
            UpdateDisplayPanelData(RefreshSlides: true);
    }

    private void Def_PanelFontList_SelectedIndexChanged(object sender, EventArgs e)
    {
        if (!InitFormLoad)
        {
            Gf.ListFormat.ShowDataDisplayFontName = Def_PanelFontList.Text;
            UpdateDisplayPanelData(RefreshSlides: false);
        }
    }

    private void Ind_MarginUpDown_MouseUp(object sender, MouseEventArgs e)
    {
        if (!UpdatingFormatFields)
        {
            UpDownBase upDownBase = (UpDownBase)sender;
            string name = upDownBase.Name;
            UpdatingFormatFields = true;
            try
            {
                if (name == "Ind_Reg1TopUpDown")
                {
                    Gf.PreviewItem.Format.ShowFontVPosition[0] = (int)Ind_Reg1TopUpDown.Value;
                    Gf.UpdatePosUpDowns(Ind_Reg1TopUpDown, Ind_Reg2TopUpDown, Ind_BottomUpDown, ref Gf.PreviewItem.Format.ShowFontVPosition[0], ref Gf.PreviewItem.Format.ShowFontVPosition[1], Gf.PreviewItem.Format.ShowBottomMargin);
                }
                else if (name == "Ind_Reg2TopUpDown")
                {
                    Gf.PreviewItem.Format.ShowFontVPosition[1] = (int)Ind_Reg2TopUpDown.Value;
                    Gf.UpdatePosUpDowns(Ind_Reg1TopUpDown, Ind_Reg2TopUpDown, Ind_BottomUpDown, ref Gf.PreviewItem.Format.ShowFontVPosition[0], ref Gf.PreviewItem.Format.ShowFontVPosition[1], Gf.PreviewItem.Format.ShowBottomMargin);
                }
                else if (name == "Ind_LeftUpDown")
                {
                    Gf.PreviewItem.Format.ShowLeftMargin = (int)Ind_LeftUpDown.Value;
                }
                else if (name == "Ind_RightUpDown")
                {
                    Gf.PreviewItem.Format.ShowRightMargin = (int)Ind_RightUpDown.Value;
                }
                else if (name == "Ind_BottomUpDown")
                {
                    Gf.PreviewItem.Format.ShowBottomMargin = (int)Ind_BottomUpDown.Value;
                    Gf.UpdatePosUpDowns(Ind_Reg1TopUpDown, Ind_Reg2TopUpDown, Ind_BottomUpDown, ref Gf.PreviewItem.Format.ShowFontVPosition[0], ref Gf.PreviewItem.Format.ShowFontVPosition[1], Gf.PreviewItem.Format.ShowBottomMargin);
                }
            }
            finally
            {
                UpdatingFormatFields = false;
            }
            UpdateFormatData();
        }
    }

    private void Ind_FontsList_SelectedIndexChanged(object sender, EventArgs e)
    {
        if (!(UpdatingFormatFields || InitFormLoad))
        {
            Gf.PreviewItem.Format.ShowFontName[0] = Ind_Reg1FontsList.Text;
            Gf.PreviewItem.Format.ShowFontName[1] = Ind_Reg2FontsList.Text;
            UpdateFormatData();
        }
    }

    private void Ind_TransSelectedIndexChanged(object sender, EventArgs e)
    {
        if (!(UpdatingFormatFields || InitFormLoad))
        {
            ToolStripComboBox toolStripComboBox = (ToolStripComboBox)sender;
            ImageTransitionControl.TransitionAction transitionAction = (toolStripComboBox.Name == "Ind_TransItem") ? ImageTransitionControl.TransitionAction.AsStoredItem : ImageTransitionControl.TransitionAction.AsStoredSlide;
            Gf.PreviewItem.Format.ShowItemTransition = Ind_TransItem.SelectedIndex;
            Gf.PreviewItem.Format.ShowSlideTransition = Ind_TransSlides.SelectedIndex;
            UpdateFormatData(StartAtFirstSlide: false, transitionAction);
        }
    }

    private void Ind_FontSizeUpDown_MouseUp(object sender, MouseEventArgs e)
    {
        if (!UpdatingFormatFields)
        {
            Gf.PreviewItem.Format.ShowFontSize[0] = (int)Ind_Reg1SizeUpDown.Value;
            Gf.PreviewItem.Format.ShowFontSize[1] = (int)Ind_Reg2SizeUpDown.Value;
            UpdateFormatData();
        }
    }

    private void DisplaySettingsLabel(SongSettings Initem)
    {
        if (InvokeRequired)
        {
            this.Invoke(new MethodInvoker(delegate
            {
                if (Initem != null)
                {
                    ListViewItem listViewItem;
                    if (Initem.OutputStyleScreen)
                    {
                        OutputPanelDisplayName.Items.Clear();
                        listViewItem = OutputPanelDisplayName.Items.Add(Initem.Title);
                        toolTip1.SetToolTip(OutputPanelDisplayName, Initem.Title);
                    }
                    else
                    {
                        PreviewPanelDisplayName.Items.Clear();
                        listViewItem = PreviewPanelDisplayName.Items.Add(Initem.Title);
                        toolTip1.SetToolTip(PreviewPanelDisplayName, Initem.Title);
                    }
                    if (Initem.Type == "D")
                    {
                        listViewItem.ImageIndex = 0;
                    }
                    else if (Initem.Type == "P")
                    {
                        listViewItem.ImageIndex = 2;
                    }
                    else if (Initem.Type == "B")
                    {
                        listViewItem.ImageIndex = 4;
                    }
                    else if (Initem.Type == "T")
                    {
                        listViewItem.ImageIndex = 6;
                    }
                    else if (Initem.Type == "I")
                    {
                        listViewItem.ImageIndex = 8;
                    }
                    else if (Initem.Type == "W")
                    {
                        listViewItem.ImageIndex = 10;
                    }
                    else if (Initem.Type == "M")
                    {
                        listViewItem.ImageIndex = 28;
                    }
                    ApplyTitleListWordIcon(Initem.OutputStyleScreen ? OutputPanelDisplayName : PreviewPanelDisplayName, Initem);
                }

            }));
        }
        else
        {
            if (Initem != null)
            {
                ListViewItem listViewItem;
                if (Initem.OutputStyleScreen)
                {
                    OutputPanelDisplayName.Items.Clear();
                    listViewItem = OutputPanelDisplayName.Items.Add(Initem.Title);
                    toolTip1.SetToolTip(OutputPanelDisplayName, Initem.Title);
                }
                else
                {
                    PreviewPanelDisplayName.Items.Clear();
                    listViewItem = PreviewPanelDisplayName.Items.Add(Initem.Title);
                    toolTip1.SetToolTip(PreviewPanelDisplayName, Initem.Title);
                }
                if (Initem.Type == "D")
                {
                    listViewItem.ImageIndex = 0;
                }
                else if (Initem.Type == "P")
                {
                    listViewItem.ImageIndex = 2;
                }
                else if (Initem.Type == "B")
                {
                    listViewItem.ImageIndex = 4;
                }
                else if (Initem.Type == "T")
                {
                    listViewItem.ImageIndex = 6;
                }
                else if (Initem.Type == "I")
                {
                    listViewItem.ImageIndex = 8;
                }
                else if (Initem.Type == "W")
                {
                    listViewItem.ImageIndex = 10;
                }
                else if (Initem.Type == "M")
                {
                    listViewItem.ImageIndex = 28;
                }
                ApplyTitleListWordIcon(Initem.OutputStyleScreen ? OutputPanelDisplayName : PreviewPanelDisplayName, Initem);
            }
        }

    }

    private void Menu_PreviewNotations_Click(object sender, EventArgs e)
    {
        PreviewNotations(Menu_PreviewNotations.Checked);
    }

    private void PreviewNotations(bool ShowNotations)
    {
        Gf.OperatorScreen.PreviewShowNotations = ShowNotations;
        Menu_PreviewNotations.Checked = ShowNotations;
        ApplyPreviewArea_Setup(2);
    }

    private void RefreshTextFilePages(SongSettings item)
    {
        if (Gf.RepaginateTextFile(item))
        {
            BuildVerseButtons(item);
            DisplayLyrics(item, item.CurSlide);
        }
    }

    private void Ind_Head_DropDownItemClicked(object sender, ToolStripItemClickedEventArgs e)
    {
        Gf.AssignDropDownItem(Ind_Head, e.ClickedItem.Name, Ind_HeadNoTitles, Ind_HeadAllTitles, Ind_HeadFirstScreen);
        Gf.PreviewItem.Format.ShowSongHeadings = DataUtil.ObjToInt(Ind_Head.Tag);
        UpdateFormatData(StartAtFirstSlide: false);
    }

    private void Def_Head_DropDownItemClicked(object sender, ToolStripItemClickedEventArgs e)
    {
        Gf.AssignDropDownItem(Def_Head, e.ClickedItem.Name, Def_HeadNoTitles, Def_HeadAllTitles, Def_HeadFirstScreen);
        Gf.ListFormat.ShowSongHeadings = DataUtil.ObjToInt(Def_Head.Tag);
        ApplyDefaultData(StartAtFirstSlide: false);
    }

    private void Ind_HeadAlign_DropDownItemClicked(object sender, ToolStripItemClickedEventArgs e)
    {
        Gf.AssignDropDownItem(Ind_HeadAlign, e.ClickedItem.Name, Ind_HeadAlignAsR1, Ind_HeadAlignAsR2, Ind_HeadAlignLeft, Ind_HeadAlignCentre, Ind_HeadAlignRight);
        Gf.PreviewItem.Format.ShowSongHeadingsAlign = DataUtil.ObjToInt(Ind_HeadAlign.Tag);
        UpdateFormatData(StartAtFirstSlide: false);
    }

    private void Def_HeadAlign_DropDownItemClicked(object sender, ToolStripItemClickedEventArgs e)
    {
        Gf.AssignDropDownItem(Def_HeadAlign, e.ClickedItem.Name, Def_HeadAlignAsR1, Def_HeadAlignAsR2, Def_HeadAlignLeft, Def_HeadAlignCentre, Def_HeadAlignRight);
        Gf.ListFormat.ShowSongHeadingsAlign = DataUtil.ObjToInt(Def_HeadAlign.Tag);
        ApplyDefaultData(StartAtFirstSlide: false);
    }

    private void ApplyPreviewArea_Setup(int InMode)
    {
        try
        {
            ApplyLyricsRichTextBoxFont(InMode);
            SetPreviewAreaFont(BibleText);
            SetPreviewAreaFont(SongsList);
            SetPreviewAreaFont(InfoScreenList);
            SetPreviewAreaFont(WorshipListItems);
            SetPreviewAreaFont(PraiseBookItems);
            SetPreviewAreaFont(PreviewInfo);
        }
        catch
        {
        }
    }

    // Sets the preview-area font size on a control, keeping its font name and style.
    // The replaced font is disposed only when this form created it; designer fonts and fonts
    // inherited from a parent are never disposed.
    private void SetPreviewAreaFont(Control InControl)
    {
        Font font = new(InControl.Font.Name, Gf.OperatorScreen.PreviewFontSize, InControl.Font.Style);
        InControl.Font = font;
        if (!ReferenceEquals(InControl.Font, font))
        {
            // The control did not keep this instance: either its current font is equal to it, or
            // (RichTextBox with a handle and text) it stores its own copy. Nothing references it.
            font.Dispose();
            return;
        }
        if (previewAreaOwnedFonts.TryGetValue(InControl, out Font previous))
        {
            previous.Dispose();
        }
        previewAreaOwnedFonts[InControl] = font;
    }

    private void ApplyLyricsRichTextBoxFont(int mode)
    {
        FormatLyricsContainers(Gf.PreviewItem);
        if (mode is 1 or 2)
            FormatLyricsContainers(Gf.OutputItem);
    }

    private void Menu_RefreshOutput_Click(object sender, EventArgs e)
    {
        Gf.RefreshWindowsDesktop();
        if (Gf.Show.Running)
        {
            RemoteControlLiveShow(LiveShowAction.Remote_RefreshMediaWindow);
        }
    }

    private void FormatLyricsContainers(SongSettings InItem)
    {
        FormatLyricsContainers(InItem, Reset: false, SetFocus: false);
    }

    private void FormatLyricsContainers(SongSettings InItem, bool Reset, bool SetFocus)
    {
        var panel = InItem.OutputStyleScreen ? flowLayoutOutputLyrics : flowLayoutPreviewLyrics;
        Font font = panel.PrepareFont(Gf.OperatorScreen.PreviewFontSize);
        string[] slides = Reset ? [""] : Gf.BuildLyricsSlideTexts(InItem, font, Gf.OperatorScreen.PreviewShowNotations);
        panel.SetSlides(slides, !Reset && Gf.OperatorScreen.PreviewLineBetweenScreens, Reset);
        if (Reset)
        {
            if (SetFocus) panel.Focus();
            return;
        }
        HighlightLyricsPanel(panel, InItem, onEnter: false, scrollToTop: false);
    }

    private void LyricsRichTextBox_MouseUp(object sender, MouseEventArgs e)
    {
        RichTextBox richTextBox = (RichTextBox)sender;
        richTextBox.SelectionStart = 0;
        richTextBox.SelectionLength = 0;
        int newSlideNumber = (int)richTextBox.Tag;
        if (richTextBox.Name == "Output")
        {
            LyricsRichTextBox_ShowSlide(Gf.OutputItem, newSlideNumber);
        }
        else
        {
            LyricsRichTextBox_ShowSlide(Gf.PreviewItem, newSlideNumber);
            flowLayoutPreviewLyrics.Focus();
        }
        Debug.WriteLine($"LyricsRichTextBox_MouseUp name={richTextBox.Name} focus={ActiveControl?.Name}");
    }

    private void LyricsRichTextBox_KeyUp(object sender, KeyEventArgs e)
    {
        Keys keyCode = e.KeyCode;
        RichTextBox richTextBox = (RichTextBox)sender;
        if (richTextBox.Name == "Output")
        {
            ItemKeyPressed(Gf.OutputItem, keyCode, e.Shift);
            FocusOutputArea();
        }
        else
        {
            ItemKeyPressed(Gf.PreviewItem, keyCode, e.Shift);
        }
    }

    private void LyricsRichTextBox_ShowSlide(SongSettings InItem, int NewSlideNumber)
    {
        if (InItem.OutputStyleScreen)
        {
            OutputRichTextBox_ShowSlide(NewSlideNumber);
        }
        else
        {
            PreviewRichTextBox_ShowSlide(NewSlideNumber);
        }
    }

    private void OutputRichTextBox_ShowSlide(int NewSlideNumber)
    {
        Gf.OutputItem.CurSlide = NewSlideNumber;
        if (ImplementSlideMove(Gf.OutputItem, ScrollToTop: false) && Gf.Show.Running)
        {
            RemoteControlLiveShow(LiveShowAction.Remote_SlideChanged);
        }
        FocusOutputArea();
    }

    private void PreviewRichTextBox_ShowSlide(int NewSlideNumber)
    {
        Gf.PreviewItem.CurSlide = NewSlideNumber;
        ImplementSlideMove(Gf.PreviewItem, ScrollToTop: false);
    }

    private void HighlightLyricsPanel(LyricsSlidePanel panel, SongSettings item, bool onEnter, bool scrollToTop)
    {
        GetLyricsSelectionColours(panel, out Color selectedText, out Color selectedBack);
        // a066: the live line has a 4 DIP bar at its left (new look only, design D7).
        if (panel == flowLayoutOutputLyrics)
            panel.SetMarker(IsModernUiActive ? ModernUiPalette.LiveAccent : Color.Empty, IsModernUiActive ? LogicalToDeviceUnits(4) : 0);
        if (onEnter)
            Gf.Control_Enter(panel);
        else
            Gf.Control_Leave(panel);
        // a076: under the caption tab a slide move (a next-slide thumbnail's click) leaves the keyboard in the tab.
        panel.Highlight(onEnter && item.GapItemOnDisplay ? 0 : item.CurSlide,
            selectedText, selectedBack, navigate: onEnter, alignTop: scrollToTop, takeFocus: !CaptionTabShown || panel.ContainsFocus);
    }

    private void HighlightPreviewRichTextBox(bool OnEnter, bool ScrollToTop)
    {
        HighlightLyricsPanel(flowLayoutPreviewLyrics, Gf.PreviewItem, OnEnter, ScrollToTop);
    }

    private void HighlightOutputRichTextBox(bool OnEnter, bool ScrollToTop)
    {
        HighlightLyricsPanel(flowLayoutOutputLyrics, Gf.OutputItem, OnEnter, ScrollToTop);
        ShowStatusBarSummary();
    }

    private void flowLayoutOutputLyrics_Click(object sender, EventArgs e)
    {
        if (Gf.OutputItem.TotalSlides > 0)
        {
            LyricsRichTextBox_ShowSlide(Gf.OutputItem, Gf.OutputItem.TotalSlides);
            HighlightOutputRichTextBox(OnEnter: true, ScrollToTop: false);
        }
    }

    private void flowLayoutPreviewLyrics_Click(object sender, EventArgs e)
    {
        if (Gf.PreviewItem.TotalSlides > 0)
        {
            LyricsRichTextBox_ShowSlide(Gf.PreviewItem, Gf.PreviewItem.TotalSlides);
            HighlightPreviewRichTextBox(OnEnter: true, ScrollToTop: false);
        }
        flowLayoutPreviewLyrics.Focus();
        Debug.WriteLine($"flowLayoutPreviewLyrics_Click focus={ActiveControl?.Name}");
    }

    private void flowLayoutPreviewLyrics_Leave(object sender, EventArgs e)
    {
        HighlightPreviewRichTextBox(OnEnter: false, ScrollToTop: false);
    }

    private void flowLayoutPreviewLyrics_PreviewKeyDown(object sender, PreviewKeyDownEventArgs e)
    {
        if (e.KeyCode is Keys.Up or Keys.Down)
        {
            e.IsInputKey = true;
        }
        Debug.WriteLine($"flowLayoutPreviewLyrics_PreviewKeyDown key={e.KeyCode} input={e.IsInputKey} focus={ActiveControl?.Name}");
    }

    // Beside the media page Space is the running show's (a141, as Axicultus); the other keys are the chosen row's.
    private static SongSettings PreviewKeysItem(Keys key) =>
        key == Keys.Space && Gf.Show.Running && Gf.PreviewItem.Type == "M" ? Gf.OutputItem : Gf.PreviewItem;

    private void flowLayoutPreviewLyrics_KeyUp(object sender, KeyEventArgs e)
    {
        Keys keyCode = e.KeyCode;
        ItemKeyPressed(PreviewKeysItem(keyCode), keyCode, e.Shift);
        Debug.WriteLine($"flowLayoutPreviewLyrics_KeyUp key={e.KeyCode} shift={e.Shift} focus={ActiveControl?.Name}");
    }

    private void flowLayoutOutputLyrics_Leave(object sender, EventArgs e)
    {
        HighlightOutputRichTextBox(OnEnter: false, ScrollToTop: false);
    }

    private void OutputInfo_KeyUp(object sender, KeyEventArgs e)
    {
        Keys keyCode = e.KeyCode;
        ItemKeyPressed(Gf.OutputItem, keyCode, e.Shift);
    }

    private void PreviewInfo_KeyUp(object sender, KeyEventArgs e)
    {
        Keys keyCode = e.KeyCode;
        ItemKeyPressed(Gf.PreviewItem, keyCode, e.Shift);
        Debug.WriteLine($"PreviewInfo_KeyUp key={e.KeyCode} shift={e.Shift} focus={ActiveControl?.Name}");
    }

    private void Ind_checkBox_Click(object sender, EventArgs e)
    {
        Ind_checkBox_Action();
    }

    private void Ind_checkBox_Action()
    {
        if (Ind_checkBox.Checked)
        {
            Gf.PreviewItem.Format.BackgroundPicture = Gf.ListFormat.BackgroundPicture;
            Gf.PreviewItem.Format.BackgroundMode = Gf.ListFormat.BackgroundMode;
            Ind_NoImage.Enabled = ((Gf.PreviewItem.Format.BackgroundPicture != "") ? true : false);
            Gf.LoadIndividualFormatData(Gf.PreviewItem, GetNewFormatString());
            AllowIndividualFormat(AllowFormat: true, BoxChecked: true);
            if (Gf.PreviewItem.Source == ItemSource.WorshipList)
            {
                int selectedIndex = Gf.GetSelectedIndex(WorshipListItems);
                if (selectedIndex >= 0)
                {
                    WorshipListItems.Items[selectedIndex].SubItems[2].Text = Gf.PreviewItem.Format.FormatString;
                }
                SaveWorshipList();
            }
            else if (Gf.PreviewItem.Source == ItemSource.SongsList)
            {
                Gf.SaveFormatStringToDatabase(Gf.PreviewItem.ItemID, Gf.PreviewItem.Format.FormatString);
            }
        }
        else
        {
            string formatString = Gf.PreviewItem.Format.FormatString;
            ClearFormatPicture();
            NoIndividualFormat();
            if (Gf.PreviewItem.Source == ItemSource.WorshipList)
            {
                if (formatString != Gf.PreviewItem.Format.FormatString)
                {
                    WorshipListIndexChanged();
                }
            }
            else if (Gf.PreviewItem.Source == ItemSource.SongsList)
            {
                Gf.SaveFormatStringToDatabase(Gf.PreviewItem.ItemID, "");
            }
        }
        SaveInfoFilePreview(ReloadImageData: true);
        // a062: on or off, the item in the output gets it at once, on its slide (only the output's own row or source
        // item: this used to send the preview row, at its slide, when only the song matched).
        ApplyPreviewChangesToLive();
    }
}
