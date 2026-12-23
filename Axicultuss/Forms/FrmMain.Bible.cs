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
using Axicultus.Licensing;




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

// The Bible tab: looking up passages, their text box and adding them to the lists.
public partial class FrmMain
{
    private void BookLookup_SelectedIndexChanged(object sender, EventArgs e)
    {
        BookLookupChanged();
    }

    private void TabBibleVersions_Click(object sender, EventArgs e)
    {
        if (TabBibleVersions.SelectedIndex != Gf.Search.BibleVersionIndex)
        {
            TabBibleVersionsChanged();
        }
    }

    //private void Images_Btn_MouseUp(object sender, MouseEventArgs e)
    //{
    //	ToolStripButton toolStripButton = (ToolStripButton)sender;
    //	string name = toolStripButton.Name;
    //	if (name == "Images_Left")
    //	{
    //		LoadBackgroundThumbImages();
    //	}
    //	else if (name == "Images_Right")
    //	{
    //		LoadBackgroundThumbImages();
    //	}
    //}

    private void Bibles_Btn_MouseUp(object sender, MouseEventArgs e)
    {
        ToolStripButton toolStripButton = (ToolStripButton)sender;
        string name = toolStripButton.Name;
        if (name == "Bibles_ShowVerses")
        {
            TabBibleVersionsChanged();
        }
        else if (name == "Bibles_Go")
        {
            BibleUserLookup_Submit();
        }
    }

    private void BibleUserLookup_Submit()
    {
        string inText = DataUtil.Trim(BibleUserLookup.Text);
        if (inText == "")
        {
            return;
        }
        int startChapterNo = 0;
        int startVerseNo = 0;
        int endChapterNo = 0;
        int endVerseNo = 0;
        bool isVerseLookup = BibleUserLookupValidation(ref inText, ref startChapterNo, ref startVerseNo, ref endChapterNo, ref endVerseNo);
        if (isVerseLookup)
        {
            BibleUserLookup.Text = inText;
            BibleUserLookup_ShowVerses();
            return;
        }
        bool hasLetters = false;
        foreach (char c in inText)
        {
            if (char.IsLetter(c))
            {
                hasLetters = true;
                break;
            }
        }
        if (hasLetters)
        {
            if (Gf.BibleVersions.Count < 1)
            {
                return;
            }
            Gf.Search.BibleQuery = Gf.BuildBibleSearchQuery(inText, TabBibleVersions.SelectedIndex);
            BibleVerseSearch();
        }
    }

    private void BibleUserLookup_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.KeyCode is Keys.Enter or Keys.Return)
        {
            e.SuppressKeyPress = true;
            BibleUserLookup_Submit();
        }
    }

    private bool AddFromHolyBible()
    {
        return AddFromHolyBible(GetWorshipListNextSelectedLoc());
    }

    private bool AddFromHolyBible(int AddToLocation)
    {
        if (!Licence.Allows(LicenceAction.EditLists)) return false;
        if (BibleText.Text == "" || BibleText.SelectionLength < 1)
        {
            return false;
        }
        if (Gf.PreviewItem.Type != "B" || Gf.PreviewItem.Source != ItemSource.HolyBible)
        {
            HB_SelectedPassagesChanged(HB_CurSelectedPassages, ref HB_CurSelectedTitle);
        }
        ListViewItem listViewItem = new();
        if (AddToLocation < 0 || AddToLocation > WorshipListItems.Items.Count)
        {
            AddToLocation = WorshipListItems.Items.Count;
        }
        listViewItem = WorshipListItems.Items.Insert(AddToLocation, HB_CurSelectedTitle);
        listViewItem.ImageIndex = 4;
        listViewItem.SubItems.Add("B" + HB_CurSelectedPassages);
        listViewItem.SubItems.Add(HB_CurSelectedFormat);
        listViewItem.SubItems.Add("");
        listViewItem.SubItems.Add("");
        listViewItem.SubItems.Add("");
        listViewItem.SubItems.Add("");
        listViewItem.SubItems.Add("");
        listViewItem.SubItems.Add("");
        ShowStatusBarSummary();
        SelectWorshipListItem(AddToLocation, 1);
        SaveWorshipList();
        UpdateOutputCurItemNo();
        return true;
    }

    private void HB_SelectedPassagesChanged(string InBibleString, ref string InTitle)
    {
        Cursor = Cursors.WaitCursor;
        Gf.PreviewItem.Source = ItemSource.HolyBible;
        if (InBibleString != "")
        {
            string idString = "B" + InBibleString;
            Gf.PreviewItem.InMainItemText = InTitle;
            Gf.PreviewItem.InSubItemItem1Text = idString;
            Gf.PreviewItem.CurItemNo = 0;
            Gf.PreviewItem.Type = "B";
            LoadItem(Gf.PreviewItem, idString, "", 1, ref InTitle, ScrollToCaret: true);
            UpdateDisplayPanelFields();
        }
        else
        {
            Gf.PreviewItem.Type = "";
            Gf.PreviewItem.Title = "";
            Gf.PreviewItem.ItemID = "";
            Gf.PreviewItem.CurItemNo = 0;
            Gf.LoadIndividualFormatData(Gf.PreviewItem, "");
            AllowIndividualFormat(AllowFormat: false);
            UpdateFormatFields();
            BuildVerseButtons(Gf.PreviewItem);
            DisplayLyrics(Gf.PreviewItem, 1);
            UpdateDisplayPanelFields();
        }
        Cursor = Cursors.Default;
    }

    private void BibleText_MouseUp(object sender, MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left)
        {
            HB_StartBuildStringProcess();
        }
    }

    private void BibleText_KeyUp(object sender, KeyEventArgs e)
    {
        if (e.Control && e.KeyCode == Keys.A)
        {
            HB_SelectAll();
        }
        else if (IsCopyKey(e))
        {
            HB_CopyText();
        }
        else if (e.KeyCode == Keys.ShiftKey)
        {
            HB_StartBuildStringProcess();
        }
    }

    private void BibleText_MouseDown(object sender, MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left)
        {
            if (BibleText.Text != "")
            {
                Point point = default(Point);
                point = BibleText.PointToClient(Cursor.Position);
                int charIndexFromPosition = BibleText.GetCharIndexFromPosition(point);
                if (!(charIndexFromPosition < BibleText.SelectionStart || charIndexFromPosition > BibleText.SelectionStart + BibleText.SelectionLength - 1))
                {
                    string data = "";
                    BibleText.DoDragDrop(new DataObject(DragDropSource.BiblePassage.ToString(), data), DragDropEffects.Link);
                }
            }
        }
        else if (e.Button == MouseButtons.Right)
        {
            for (int i = 0; i <= CMenuBible.Items.Count - 1; i++)
            {
                CMenuBible.Items[i].Enabled = base.Enabled;
            }
            if (BibleText.Text == "")
            {
                CMenuBible.Items[0].Enabled = false;
                CMenuBible.Items[1].Enabled = false;
                CMenuBible.Items[2].Enabled = false;
            }
            if (BibleText.SelectedText != "")
            {
                CMenuBible.Items[4].Enabled = true;
                BuildBibleTextR2SubMenus();
            }
        }
    }

    private void BuildBibleTextR2SubMenus()
    {
        CMenuBible_AddRegion2.DropDownItems.Clear();
        for (int index = 0; index < Gf.BibleVersions.Count; index++)
        {
            var item = new ToolStripMenuItem(Gf.BibleVersions[index].Name, null, BibleR2MenuClickHandler) { Tag = index };
            CMenuBible_AddRegion2.DropDownItems.Add(item);
        }
    }

    private void BibleUserLookup_ShowVerses()
    {
        Cursor = Cursors.WaitCursor;
        string InText = BibleUserLookup.Text;
        int StartChapterNo = 0;
        int StartVerseNo = 0;
        int EndChapterNo = 0;
        int EndVerseNo = 0;
        bool isValid = BibleUserLookupValidation(ref InText, ref StartChapterNo, ref StartVerseNo, ref EndChapterNo, ref EndVerseNo);
        BibleUserLookup.Text = InText;
        if (isValid)
        {
            int startIndex = 0;
            int endIndex = 0;
            for (int i = 1; i <= Gf.HB_VersesLocation[0].Version; i++)
            {
                if (StartChapterNo == Gf.HB_VersesLocation[i].Chapter && StartVerseNo == Gf.HB_VersesLocation[i].Verse)
                {
                    startIndex = i;
                }
            }
            if (startIndex > 0)
            {
                for (int i = startIndex; i <= Gf.HB_VersesLocation[0].Version; i++)
                {
                    if (EndChapterNo >= Gf.HB_VersesLocation[i].Chapter && EndVerseNo >= Gf.HB_VersesLocation[i].Verse)
                    {
                        endIndex = i;
                    }
                }
                if (endIndex > 0)
                {
                    EndVerseNo = Gf.HB_VersesLocation[endIndex].Verse;
                    BibleText.SelectionLength = 0;
                    BibleText.SelectionStart = Gf.HB_VersesLocation[startIndex].Start;
                    BibleText.ScrollToCaret();
                    if (EndChapterNo < 1)
                    {
                        if (StartVerseNo > 0)
                        {
                            HB_StartBuildStringProcess();
                        }
                        BibleUserLookup.Focus();
                    }
                    else if (EndVerseNo > 0)
                    {
                        BibleText.SelectionLength = Gf.HB_VersesLocation[endIndex].Start - Gf.HB_VersesLocation[startIndex].Start + Gf.HB_VersesLocation[endIndex].Length - 2;
                        HB_StartBuildStringProcess();
                        BibleUserLookup.Focus();
                    }
                }
            }
        }
        Cursor = Cursors.Default;
    }

    private bool BibleUserLookupValidation(ref string InText, ref int StartChapterNo, ref int StartVerseNo, ref int EndChapterNo, ref int EndVerseNo)
    {
        if (BookLookup.Text == "" || BookLookup.SelectedIndex == 66 || DataUtil.Trim(InText) == "")
        {
            return false;
        }
        string reference = DataUtil.Trim(InText);
        if (reference.Contains("  ", StringComparison.CurrentCulture))
        {
            return false;
        }
        reference = reference.Replace('.', ':');
        reference = reference.Replace('v', ':');
        reference = reference.Replace('V', ':');
        string startPart = reference;
        string endPart = "";
        bool chapterOnly = true;
        if (reference.IndexOf('-') < 0)
        {
            int spaceIndex = reference.IndexOf(' ');
            if (spaceIndex >= 0)
            {
                int colonIndex = reference.IndexOf(':');
                if (colonIndex >= 0 && colonIndex < spaceIndex)
                {
                    reference = reference.Insert(spaceIndex, "-");
                    reference = reference.Remove(spaceIndex + 1, 1);
                }
                else
                {
                    spaceIndex = reference.IndexOf(' ', spaceIndex + 1);
                    if (spaceIndex >= 0)
                    {
                        reference = reference.Insert(spaceIndex, "-");
                        reference = reference.Remove(spaceIndex + 1, 1);
                    }
                    else
                    {
                        reference = reference.Replace(" ", "-");
                    }
                }
            }
        }
        if (reference.Contains('-'))
        {
            sArray = reference.Split('-');
            startPart = DataUtil.Trim(sArray[0]);
            endPart = DataUtil.Trim(sArray[1]);
        }
        else if (reference.Contains(' '))
        {
            sArray = reference.Split('-');
            startPart = DataUtil.Trim(sArray[0]);
            endPart = DataUtil.Trim(sArray[1]);
        }
        startPart = startPart.Replace(' ', ':');
        endPart = endPart.Replace(' ', ':');
        InText = startPart + ((endPart != "") ? ("-" + endPart) : "");
        StartChapterNo = 1;
        StartVerseNo = 1;
        EndChapterNo = 1;
        EndVerseNo = 1;
        sArray = startPart.Split(':');
        StartChapterNo = DataUtil.StringToInt(sArray[0]);
        if (StartChapterNo <= 0)
        {
            return false;
        }
        if (sArray.GetUpperBound(0) < 1)
        {
            StartVerseNo = 1;
        }
        else
        {
            StartVerseNo = 1;
            int startVerse = DataUtil.StringToInt(sArray[1]);
            if (startVerse > 0)
            {
                StartVerseNo = startVerse;
            }
            chapterOnly = false;
        }
        if (endPart == "")
        {
            EndChapterNo = StartChapterNo;
            if (chapterOnly)
            {
                EndVerseNo = 200;
            }
            else
            {
                EndVerseNo = StartVerseNo;
            }
        }
        else
        {
            sArray = endPart.Split(':');
            if (sArray.GetUpperBound(0) < 1)
            {
                if (chapterOnly)
                {
                    EndChapterNo = DataUtil.StringToInt(sArray[0]);
                    EndVerseNo = 200;
                }
                else
                {
                    EndChapterNo = StartChapterNo;
                    EndVerseNo = DataUtil.StringToInt(sArray[0]);
                }
            }
            else
            {
                EndChapterNo = DataUtil.StringToInt(sArray[0]);
                EndVerseNo = 1;
                EndVerseNo = DataUtil.StringToInt(sArray[1]);
            }
        }
        return true;
    }

    private void BibleVerseSearch()
    {
        Cursor = Cursors.WaitCursor;
        HB_SearchInProgress = true;
        tabControlSource.SelectedIndex = GetTabIndex(tabControlSource, "tabBibles");
        TabBibleVersions.SelectedIndex = Gf.Search.BibleVersionIndex;
        TabBibleVersionsChanged();
        BibleText.Text = "";
        HB_CurSelectedPassages = "";
        HB_CurSelectedTitle = "";
        Gf.SearchBiblePassages(TabBibleVersions.SelectedIndex, BookLookup, Gf.Search.BibleQuery, BibleText, Gf.HB_ShowVerses);
        Gf.Search.BibleQuery = null;
        HB_SequentialListing = false;
        HB_SearchInProgress = false;
        ShowStatusBarSummary();
        Cursor = Cursors.Default;
    }

    private void CMenuBible_SelectAll_Click(object sender, EventArgs e)
    {
        HB_SelectAll();
    }

    private void CMenuBible_UnselectAll_Click(object sender, EventArgs e)
    {
        HB_UnselectAll();
    }

    private void CMenuBible_AddShow_Click(object sender, EventArgs e)
    {
        if (!Licence.Allows(LicenceAction.EditLists)) return;
        if (HB_StartBuildStringProcess() && AddToWorshipList())
        {
            int selectedIndex = Gf.GetSelectedIndex(WorshipListItems);
            WorshipListItems.EnsureVisible(selectedIndex);
            if (!MaySendPreview()) return; // added, not sent: the next show starts where it would have
            Gf.Show.StartPresAt = selectedIndex + 1;
            PreviewItemToLive();
        }
    }

    private void BibleR2MenuClickHandler(object sender, EventArgs e)
    {
        ToolStripMenuItem toolStripMenuItem = (ToolStripMenuItem)sender;
        AddRegion2ToBiblePassage(DataUtil.ObjToInt(toolStripMenuItem.Tag));
    }

    private void AddRegion2ToBiblePassage(int InVersionNo)
    {
        if (!Gf.BibleVersions.ContainsIndex(InVersionNo))
            return;
        string arg = DataUtil.ExtractOneInfo(ref HB_CurSelectedPassages, ';') + ';';
        arg = arg + DataUtil.ExtractOneInfo(ref HB_CurSelectedPassages, ';') + ';';
        DataUtil.ExtractOneInfo(ref HB_CurSelectedPassages, ';');
        arg = arg + Gf.BibleVersions[InVersionNo].FileName + ';';
        HB_CurSelectedPassages = arg + HB_CurSelectedPassages;
        HB_SelectedPassagesChanged(HB_CurSelectedPassages, ref HB_CurSelectedTitle);
        HB_CurSelectedFormat = Gf.PreviewItem.Format.FormatString;
        BibleText.Focus();
    }

    private void CMenuBible_Copy_Click(object sender, EventArgs e)
    {
        HB_CopyText();
    }

    private void CMenuBible_CopyInfoScreen_Click(object sender, EventArgs e)
    {
        if (BibleText.Text != "")
        {
            string lyrics = Gf.PreviewItem.CompleteLyrics.Replace('\u0098'.ToString(), "");
            if (lyrics != "")
            {
                Clipboard.SetDataObject(lyrics);
                int versionIndex = TabBibleVersions.SelectedIndex;
                int folder = Gf.BibleVersions.ContainsIndex(versionIndex)
                    ? Gf.BibleVersions[versionIndex].SongFolder : Gf.PreviewItem.FolderNo;
                string infoScreenId = $"*NEW*>{folder}>{Gf.PreviewItem.Title}";
                ShowInfoScreen(infoScreenId);
            }
        }
    }

    private void HB_SelectAll()
    {
        if (BibleText.Text != "")
        {
            BibleText.SelectionStart = 0;
            BibleText.SelectionLength = BibleText.Text.Length;
            HB_StartBuildStringProcess();
        }
    }

    private void HB_UnselectAll()
    {
        BibleText.SelectionLength = 0;
        HB_CurSelectedPassages = "";
        HB_CurSelectedTitle = "";
        HB_SelectedPassagesChanged(HB_CurSelectedPassages, ref HB_CurSelectedTitle);
    }

    private void HB_CopyText()
    {
        if (BibleText.Text != "")
        {
            Clipboard.SetDataObject(BibleText.SelectedText);
        }
    }
}
