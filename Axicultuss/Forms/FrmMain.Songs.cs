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

// The song folders: the song list, finding songs, editing, copying, moving and deleting them, and folder listings.
public partial class FrmMain
{
    // Methods moved to partial classes (Batch 2)

    // Batch 3 (Corrected) - Ind UpDowns, Layout buttons, Modes, StatusBar, PopulateLists moved to partial classes

    // Batch 3 (PraiseBook, PowerPoint, Media folders, SongFolder) moved to partial classes

    // Batch 5 - SongNumbering, FolderLists, Thumbnails, TabControl moved to partial classes

    // Batch 6 - Bible handling, Session loading, Index Parsing moved to partial classes











    private void SongsList_KeyUp(object sender, KeyEventArgs e)
    {
        if (e.Control && e.KeyCode == Keys.A)
        {
            SongsList_SelectAll();
        }
        else if (IsCopyKey(e))
        {
            Copy_Song();
        }
        else if (e.KeyCode == Keys.Delete)
        {
            RemoveSongsListSong();
            SongsList.Focus();
        }
        else if (e.Control && e.Alt && e.KeyCode == Keys.V)
        {
            Gf.ShowDebugVideoMessages = !Gf.ShowDebugVideoMessages;
            MessageBox.Show(Gf.ShowDebugVideoMessages ? UiText.Get(nameof(FrmMain), "VideoDebugOn") : UiText.Get(nameof(FrmMain), "VideoDebugOff"));
        }
        else
        {
            SongsListIndexChanged(1, ScrollToCaret: false);
            SongsList.Focus();
        }
    }

    private void SongsList_MouseUp(object sender, MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left)
        {
            SongsListIndexChanged();
        }
        else if (e.Button == MouseButtons.Right)
        {
            ListViewItem itemAt = SongsList.GetItemAt(e.X, e.Y);
            string OutString = "";
            if (itemAt != null)
            {
                itemAt.Selected = true;
                SongsListIndexChanged();
            }
            Gf.GetSelectedIndex(SongsList, ref OutString);
            Gf.SetMenuItem(CMenuSongs_Edit, OutString, UiText.Get(nameof(FrmMain), "EditItem"), UiText.Get(nameof(FrmMain), "Edit"), DisableWhenBlank: true);
            CMenuSongs.Show(SongsList, e.X, e.Y);
        }
        SongsList.Focus();
    }


    private void Menu_EditHistory_Click(object sender, EventArgs e)
    {
        try
        {
            ToolStripMenuItem toolStripMenuItem = (ToolStripMenuItem)sender;
            int historyIndex = DataUtil.ObjToInt(toolStripMenuItem.Tag) + 1;
            Edit_Item(Gf.MainHistory.Items[historyIndex].Id);
        }
        catch
        {
        }
    }

    //private void Ind_MarginUpDown_MouseUp(object sender, MouseEventArgs e)
    //{
    //    if (!UpdatingFormatFields)
    //    {
    //        UpDownBase upDownBase = (UpDownBase)sender;
    //        string name = upDownBase.Name;
    //        UpdatingFormatFields = true;
    //        if (name == "Ind_Reg1TopUpDown")
    //        {
    //            Gf.PreviewItem.Format.ShowFontVPosition[0] = (int)Ind_Reg1TopUpDown.Value;
    //            UpdatingFormatFields = true;
    //            Gf.UpdatePosUpDowns(ref Ind_Reg1TopUpDown, ref Ind_Reg2TopUpDown, ref Ind_BottomUpDown, ref Gf.PreviewItem.Format.ShowFontVPosition[0], ref Gf.PreviewItem.Format.ShowFontVPosition[1], Gf.PreviewItem.Format.ShowBottomMargin);
    //        }
    //        else if (name == "Ind_Reg2TopUpDown")
    //        {
    //            Gf.PreviewItem.Format.ShowFontVPosition[1] = (int)Ind_Reg2TopUpDown.Value;
    //            UpdatingFormatFields = true;
    //            Gf.UpdatePosUpDowns(ref Ind_Reg1TopUpDown, ref Ind_Reg2TopUpDown, ref Ind_BottomUpDown, ref Gf.PreviewItem.Format.ShowFontVPosition[0], ref Gf.PreviewItem.Format.ShowFontVPosition[1], Gf.PreviewItem.Format.ShowBottomMargin);
    //        }
    //        else if (name == "Ind_LeftUpDown")
    //        {
    //            Gf.PreviewItem.Format.ShowLeftMargin = (int)Ind_LeftUpDown.Value;
    //        }
    //        else if (name == "Ind_RightUpDown")
    //        {
    //            Gf.PreviewItem.Format.ShowRightMargin = (int)Ind_RightUpDown.Value;
    //        }
    //        else if (name == "Ind_BottomUpDown")
    //        {
    //            Gf.PreviewItem.Format.ShowBottomMargin = (int)Ind_BottomUpDown.Value;
    //            UpdatingFormatFields = true;
    //            Gf.UpdatePosUpDowns(ref Ind_Reg1TopUpDown, ref Ind_Reg2TopUpDown, ref Ind_BottomUpDown, ref Gf.PreviewItem.Format.ShowFontVPosition[0], ref Gf.PreviewItem.Format.ShowFontVPosition[1], Gf.PreviewItem.Format.ShowBottomMargin);
    //        }
    //        UpdatingFormatFields = false;
    //        UpdateFormatData();
    //    }
    //}

    private void Menu_useSongNumbering_Click(object sender, EventArgs e)
    {
        ApplyUseSongNumbers(Menu_UseSongNumbering.Checked);
        ImplementFolderChange = true;
        SongFolder_Change();
    }

    private void SongFolder_SelectedIndexChanged(object sender, EventArgs e)
    {
        if (!InitFormLoad)
        {
            SongFolder_Change();
        }
    }

    private void SongsList_MouseDoubleClick(object sender, MouseEventArgs e)
    {
        if (Gf.GetSelectedIndex(SongsList) >= 0)
        {
            if (Gf.OpenLists.Mode == UsageMode.Worship)
            {
                AddToWorshipList();
            }
            else
            {
                AddToPraiseBookList();
            }
        }
    }

    // ----- Folder sort menu (openspec change add-song-number-sort, design N3) -----

    /// <summary>The choices of the folder sort menu, in menu order.</summary>
    private static (SortBy Mode, string Text)[] FolderSortChoices =>
    [
        (SortBy.Alpha, UiText.Get(nameof(FrmMain), "SortByTitle")),
        (SortBy.WordCount, UiText.Get(nameof(FrmMain), "SortByWordCount")),
        (SortBy.Number, UiText.Get(nameof(FrmMain), "SortBySongNumber")),
    ];

    private static string FolderSortToolTip(SortBy mode)
    {
        foreach (var (choice, toolTip) in FolderSortChoices)
        {
            if (choice == mode)
            {
                return toolTip;
            }
        }
        return FolderSortChoices[0].Text;
    }

    /// <summary>
    /// The menu of the folder sort button. The designer button stays a ToolStripButton (no designer type
    /// change, every existing reference keeps working); it opens this menu instead of toggling.
    /// </summary>
    private void BuildFolderSortMenu()
    {
        // The button has no text: without a name, accessibility tools list it as a nameless check box.
        Folders_WordCount.AccessibleName = "Song list sort order";
        folderSortMenu = new ContextMenuStrip(components) { Name = "CMenuFolderSort" };
        foreach (var (mode, label) in FolderSortChoices)
        {
            ToolStripMenuItem item = new(label)
            {
                Name = "FolderSort_" + mode,
                Tag = mode,
            };
            item.Click += FolderSortMenuItem_Click;
            folderSortMenu.Items.Add(item);
        }
    }

    /// <summary>
    /// Click (left mouse button, keyboard or accessibility Invoke) opens the sort menu below the button,
    /// the current order checked. Opening it writes nothing.
    /// </summary>
    private void Folders_WordCount_Click(object sender, EventArgs e)
    {
        if (!Folders_WordCount.Enabled || folderSortMenu == null)
        {
            return;
        }
        foreach (ToolStripItem entry in folderSortMenu.Items)
        {
            if (entry is ToolStripMenuItem item && item.Tag is SortBy mode)
            {
                item.Checked = mode == CurStyle;
            }
        }
        // Bounds are relative to the strip that shows the button (the overflow drop-down when it overflows).
        ToolStrip owner = Folders_WordCount.GetCurrentParent() ?? toolStripFolders;
        Rectangle bounds = Folders_WordCount.Bounds;
        folderSortMenu.Show(owner, new Point(bounds.Left, bounds.Bottom));
    }

    private void FolderSortMenuItem_Click(object sender, EventArgs e)
    {
        if (sender is ToolStripMenuItem { Tag: SortBy mode })
        {
            ChangeFolderSortStyle(mode);
        }
    }

    /// <summary>
    /// Makes mode the current folder's sort order: stored for that folder (FOLDER.GroupStyle) and the list
    /// refilled. Choosing the current order does nothing. On "Search Results:" there is no folder: the
    /// results are refilled in the new order and nothing is stored (before, folder 1 got the order).
    /// </summary>
    private void ChangeFolderSortStyle(SortBy mode)
    {
        if (mode == CurStyle)
        {
            return;
        }
        int folderNumber = Gf.GetFolderNumber(SongFolder.Text, ZeroIfInvalid: true);
        if (folderNumber <= 0)
        {
            // No folder: only the shown search results can be re-sorted, and only from the query that
            // produced them (Gf.Search.SongQuery may have been cleared or replaced by the Find dialog since).
            // Without it the list and the button stay as they are.
            if (SongFolder.Text != SongSearchResultsFolder || searchResultsSql == null)
            {
                return;
            }
            SetSortButton(mode);
            var findSql = Gf.Search.SongQuery;
            Gf.Search.SongQuery = searchResultsSql;
            try
            {
                SongsList.Items.Clear();
                FillList(-1, "", searchResultsMusicOnly);
            }
            finally
            {
                Gf.Search.SongQuery = findSql;
            }
            return;
        }
        SetSortButton(mode);
        Gf.Folders[folderNumber].GroupStyle = CurStyle;
        Gf.SaveConfigSettings();
        SongFolder_Change();
    }

    private void Menu_ListingOfSelectedFolder_Click(object sender, EventArgs e)
    {
        ListingOfSelectedFolder_Clicked();
    }

    private void ListingOfSelectedFolder_Clicked()
    {
        if (IsSelectedTab(tabControlSource, "tabFolders"))
        {
            // The listing is of the whole folder: a filter of the find box is dropped first (design D26).
            ShowWholeSongFolderForReport();
            if (SongsList.Items.Count > 0)
            {
                GenerateIndexReport();
            }
            else
            {
                MessageBox.Show(UiText.Get(nameof(FrmMain), "SelectFolderForIndex"));
            }
        }
        else
        {
            MessageBox.Show(UiText.Get(nameof(FrmMain), "IndexDatabaseItemsOnly"));
        }
    }

    //private void cbOutputCam_Click(object sender, EventArgs e)
    //{
    //    LiveCam(cbOutputCam.Checked);
    //}

    private void Menu_SelectAll_Click(object sender, EventArgs e)
    {
        SongsList_SelectAll();
    }

    private void SongsList_SelectAll()
    {
        if (SongsList.Items.Count > 0)
        {
            Cursor.Current = Cursors.WaitCursor;
            for (int i = 0; i <= SongsList.Items.Count - 1; i++)
            {
                SongsList.Items[i].Selected = true;
            }
            SongsList.Focus();
            Cursor.Current = Cursors.Default;
        }
    }

    private void Menu_Find_Click(object sender, EventArgs e)
    {
        Find_Items();
    }

    private void Menu_ReArrangeSongFolders_Click(object sender, EventArgs e)
    {
        using FrmRearrangeFolderPositions frmRearrangeFolderPositions = new();
        if (frmRearrangeFolderPositions.ShowDialog() == DialogResult.OK)
        {
            BuildFolderList();
            SetJumpToolTips();
        }
    }

    private void Menu_AddSong_Click(object sender, EventArgs e)
    {
        if (IsSelectedTab(tabControlSource, "tabFolders"))
        {
            AddNew();
        }
        else if (tabControlSource.SelectedTab.Name == "tabFiles")
        {
            EF_New_Clicked();
        }
    }

    private void Menu_EditSong_Click(object sender, EventArgs e)
    {
        if (IsSelectedTab(tabControlSource, "tabFolders"))
        {
            Edit_SongsListSong();
        }
        else if (IsSelectedTab(tabControlSource, "tabFiles"))
        {
            EF_Edit_Clicked();
        }
        else if (IsSelectedTab(tabControlSource, "tabPowerpoint"))
        {
            PP_Edit_Clicked();
        }
    }

    private void Menu_CopySong_Click(object sender, EventArgs e)
    {
        if (IsSelectedTab(tabControlSource, "tabFolders"))
        {
            Copy_Song();
        }
        else if (IsSelectedTab(tabControlSource, "tabFiles"))
        {
            EF_Copy_Clicked();
        }
        else if (IsSelectedTab(tabControlSource, "tabPowerpoint"))
        {
            PP_Copy_Clicked();
        }
    }

    private void Menu_MoveSong_Click(object sender, EventArgs e)
    {
        if (IsSelectedTab(tabControlSource, "tabFolders"))
        {
            Move_Song();
        }
        else if (IsSelectedTab(tabControlSource, "tabFiles"))
        {
            EF_Move_Clicked();
        }
        else if (IsSelectedTab(tabControlSource, "tabPowerpoint"))
        {
            PP_Move_Clicked();
        }
    }

    private void Menu_DeleteSong_Click(object sender, EventArgs e)
    {
        if (IsSelectedTab(tabControlSource, "tabFolders"))
        {
            RemoveSongsListSong();
        }
        else if (IsSelectedTab(tabControlSource, "tabFiles"))
        {
            EF_Delete_Clicked();
        }
        else if (IsSelectedTab(tabControlSource, "tabPowerpoint"))
        {
            PP_Delete_Clicked();
        }
    }

    private void Copy_Song()
    {
        int selectedCount = SongsList.SelectedItems.Count;
        if (selectedCount == 0)
        {
            return;
        }
        using FrmCopy frmCopy = new(selectedCount);
        if (frmCopy.ShowDialog() != DialogResult.OK)
        {
            return;
        }
        int infoScreenGroupIndex = 0;
        string infoScreenDir = "";
        int copyTo = frmCopy.Folder;
        if (copyTo < 0)
        {
            infoScreenGroupIndex = -copyTo - 1;
            infoScreenDir = Gf.InfoScreenGroups[infoScreenGroupIndex].Path;
        }
        var (songIds, fileKeys) = CopySelectedSongs(SongsList, copyTo, infoScreenDir, Gf.Paths.MainDbConnection);
        if (copyTo > 0)
            HighlightCopyMoveItems(copyTo, songIds);
        else
            HighlightCopyMoveExternalItems(InfoScreenList, infoScreenGroupIndex, fileKeys, "I");
    }

    internal static (HashSet<int> SongIds, HashSet<string> FileKeys) CopySelectedSongs(ListView songs, int folder, string infoScreenDir, string connectionString)
    {
        HashSet<int> copiedIds = [];
        HashSet<string> fileKeys = [with(StringComparer.OrdinalIgnoreCase)];
        foreach (string key in SelectedItemKeys(songs))
        {
            try
            {
                if (key.Length < 2 || !int.TryParse(key.AsSpan(1), out int songId))
                    continue;

                using DataTable table = DbController.GetDataTable(connectionString, "select * from SONG where songid=@id", ("@id", songId));
                if (table == null || table.Rows.Count == 0)
                    continue;

                DataRow row = table.Rows[0];
                if (folder > 0)
                {
                    int newId = Gf.InsertItemIntoDatabase(connectionString, row["Title_1"], row["Title_2"], row["song_number"],
                        folder, row["Lyrics"], row["Sequence"], row["writer"], row["copyright"], row["capo"], row["Timing"],
                        row["Key"], row["msc"], row["CATEGORY"], row["LICENCE_ADMIN1"], row["LICENCE_ADMIN2"],
                        row["BOOK_REFERENCE"], row["USER_REFERENCE"], row["SETTINGS"], row["FORMATDATA"]);
                    if (newId > 0)
                        copiedIds.Add(newId);
                }
                else if (Gf.LoadDataIntoItem(Gf.TempItem1, row))
                {
                    string path = Gf.SaveInfoScreenCopy(Gf.TempItem1, infoScreenDir);
                    if (path.Length > 0)
                        fileKeys.Add("I" + path);
                }
            }
            catch (Exception ex)
            {
                Trace.WriteLine($"CopySelectedSongs failed: {ex}");
            }
        }
        return (copiedIds, fileKeys);
    }

    private void Move_Song()
    {
        int selectedCount = SongsList.SelectedItems.Count;
        if (selectedCount == 0)
        {
            return;
        }
        using FrmMove frmMove = new(selectedCount);
        if (frmMove.ShowDialog() != DialogResult.OK)
        {
            return;
        }
        int folderNumber = Gf.GetFolderNumber(SongFolder.Text);
        if (frmMove.Folder > 0)
        {
            var movedIds = Gf.ReFileSelectedSongs(SongsList, folderNumber, frmMove.Folder, false, Gf.Paths.MainDbConnection);
            HighlightCopyMoveItems(frmMove.Folder, movedIds);
        }
    }

    private void RemoveSongsListSong()
    {
        int selectedCount = SongsList.SelectedItems.Count;
        string prompt = "";
        if (selectedCount == 1)
        {
            prompt = UiText.Get(nameof(FrmMain), "DeleteSongConfirm");
        }
        else
        {
            if (selectedCount <= 1)
            {
                return;
            }
            prompt = UiText.Format(nameof(FrmMain), "DeleteSongsConfirm", selectedCount);
        }
        if (MessageBox.Show(prompt, UiText.Get(nameof(FrmMain), "DeleteSongsTitle"), MessageBoxButtons.YesNo) != DialogResult.Yes)
        {
            return;
        }
        Cursor = Cursors.WaitCursor;
        int folderNumber = Gf.GetFolderNumber(SongFolder.Text);
        int firstSelectedIndex = 0;
        for (int i = SongsList.Items.Count - 1; i >= 0; i--)
        {
            if (SongsList.Items[i].Selected)
            {
                firstSelectedIndex = i;
            }
        }
        Gf.ReFileSelectedSongs(SongsList, folderNumber, 0, true, Gf.Paths.MainDbConnection);
        if (SongsList.Items.Count > firstSelectedIndex)
        {
            if (firstSelectedIndex >= 0)
            {
                SongsList.Items[firstSelectedIndex].Selected = true;
            }
        }
        else if (SongsList.Items.Count > 0 && firstSelectedIndex - 1 >= 0 && SongsList.Items.Count >= firstSelectedIndex - 1)
        {
            SongsList.Items[firstSelectedIndex - 1].Selected = true;
        }
        SongsListIndexChanged();
        ShowStatusBarSummary();
        UpdateMenuEditHistory();
        Cursor = Cursors.Default;
    }

    private void HighlightCopyMoveItems(int InFolderNo, HashSet<int> songIds)
    {
        if (songIds.Count == 0)
        {
            return;
        }
        if (tabControlSource.SelectedTab.Name != "tabFolders")
        {
            tabControlSource.SelectedIndex = 0;
        }
        if (SongFolder.Text == Gf.Folders[InFolderNo].Name)
        {
            SongFolder_Change();
        }
        else
        {
            SongFolder.Text = Gf.Folders[InFolderNo].Name;
        }
        SelectTransferredItems(SongsList, key => key.Length > 1 && int.TryParse(key.AsSpan(1), out int id) && songIds.Contains(id));
        SongsListIndexChanged();
    }

    internal static void SelectTransferredItems(ListView destination, Predicate<string> matches)
    {
        ListViewItem firstMatch = null;
        destination.SelectedIndices.Clear();
        for (int i = 0; i < destination.Items.Count; i++)
        {
            var row = destination.Items[i];
            if (matches(row.SubItems[1].Text))
            {
                row.Selected = true;
                firstMatch ??= row;
            }
        }
        firstMatch?.EnsureVisible();
    }

    private void Menu_Recover_Click(object sender, EventArgs e)
    {
        using FrmRecoverDeleted frmRecoverDeleted = new();
        if (frmRecoverDeleted.ShowDialog() == DialogResult.OK)
        {
            SongFolder_Change();
        }
    }

    private void Main_EditBtns_Click(object sender, EventArgs e)
    {
        ToolStripButton toolStripButton = (ToolStripButton)sender;
        string name = toolStripButton.Name;
        if (IsSelectedTab(tabControlSource, "tabFolders"))
        {
            if (name == "Main_New")
            {
                AddNew();
            }
            else if (name == "Main_Edit")
            {
                Edit_SongsListSong();
            }
            else if (name == "Main_Copy")
            {
                Copy_Song();
            }
            else if (name == "Main_Move")
            {
                Move_Song();
            }
            else if (name == "Main_Delete")
            {
                RemoveSongsListSong();
            }
        }
        else if (IsSelectedTab(tabControlSource, "tabFiles"))
        {
            if (name == "Main_New")
            {
                EF_New_Clicked();
            }
            else if (name == "Main_Edit")
            {
                EF_Edit_Clicked();
            }
            else if (name == "Main_Copy")
            {
                EF_Copy_Clicked();
            }
            else if (name == "Main_Move")
            {
                EF_Move_Clicked();
            }
            else if (name == "Main_Delete")
            {
                EF_Delete_Clicked();
            }
        }
        else if (IsSelectedTab(tabControlSource, "tabPowerpoint"))
        {
            if (name == "Main_Edit")
            {
                PP_Edit_Clicked();
            }
            else if (name == "Main_Copy")
            {
                PP_Copy_Clicked();
            }
            else if (name == "Main_Move")
            {
                PP_Move_Clicked();
            }
            else if (name == "Main_Delete")
            {
                PP_Delete_Clicked();
            }
        }
    }

    private void Main_Find_Click(object sender, EventArgs e)
    {
        Find_Items();
    }

    private void Main_QuickFind_KeyUp(object sender, KeyEventArgs e)
    {
        if (e.KeyCode != Keys.Return)
        {
            return;
        }
        Main_QuickFind.Text = DataUtil.Trim(Main_QuickFind.Text);
        if (Main_QuickFind.Text == "")
        {
            return;
        }
        Cursor = Cursors.WaitCursor;
        if (IsSelectedTab(tabControlSource, "tabFolders"))
        {
            Gf.Search.SongQuery = Gf.BuildItemSearchQuery(Main_QuickFind.Text, activeFoldersOnly: true);
            Do_Find(folderItems: true, InMusicOnly: false);
        }
        else if (IsSelectedTab(tabControlSource, "tabBibles"))
        {
            if (Gf.BibleVersions.Count < 1)
            {
                Cursor = Cursors.Default;
                return;
            }
            Gf.Search.BibleQuery = Gf.BuildBibleSearchQuery(Main_QuickFind.Text, TabBibleVersions.SelectedIndex);
            BibleVerseSearch();
        }
        if (Main_QuickFind.Items.Count == 0 || Main_QuickFind.Text != Main_QuickFind.Items[0].ToString())
        {
            try
            {
                Main_QuickFind.Items.Insert(0, Main_QuickFind.Text);
                if (Main_QuickFind.Items.Count > 20)
                {
                    // Keep the 20 most recent entries (indexes 0..19).
                    for (int index = Main_QuickFind.Items.Count - 1; index >= 20; index--)
                    {
                        Main_QuickFind.Items.RemoveAt(index);
                    }
                }
            }
            catch
            {
            }
        }
        Cursor = Cursors.Default;
    }

    /// <summary>Shows the results of Gf.Search.SongQuery (folderItems) or of Gf.Search.BibleQuery.</summary>
    private void Do_Find(bool folderItems, bool InMusicOnly)
    {
        if (folderItems)
        {
            tabControlSource.SelectedIndex = GetTabIndex(tabControlSource, "tabFolders");
            ImplementFolderChange = false;
            if (SongFolder.Text != SongSearchResultsFolder)
            {
                SongFolder.Items.Add(SongSearchResultsFolder);
            }
            SongFolder.SelectedIndex = SongFolder.Items.Count - 1;
            ImplementFolderChange = true;
            SongsList.Items.Clear();
            SongsList.RightToLeft = RightToLeft.No;
            SongsList.RightToLeftLayout = false;
            statusStripMain.Items[0].Text = "";
            statusStripMain.Items[0].ToolTipText = "";
            searchResultsMusicOnly = InMusicOnly;
            searchResultsSql = Gf.Search.SongQuery;
            FillList(-1, "", InMusicOnly);
        }
        else if (Gf.Search.BibleQuery != null)
        {
            BibleVerseSearch();
        }
    }

    private void Main_QuickFind_Enter(object sender, EventArgs e)
    {
        if (Gf.OperatorScreen.UseFocusedTextRegionColour)
        {
            Color InBackground = Main_QuickFind.BackColor;
            Gf.SetEnterColour(ref InBackground);
            Main_QuickFind.BackColor = InBackground;
        }
        Main_QuickFind.SelectAll();
    }

    private void Main_QuickFind_Leave(object sender, EventArgs e)
    {
        Color InBackground = Main_QuickFind.BackColor;
        Gf.SetLeaveColor(ref InBackground);
        Main_QuickFind.BackColor = InBackground;
    }

    private void Find_Items()
    {
        if (Application.OpenForms.OfType<FrmFind>().FirstOrDefault() is { } open)
        {
            open.RestoreWindow();
            return;
        }
        FrmFind frmFind = new(bibleVerses: IsSelectedTab(tabControlSource, "tabBibles"));
        frmFind.SearchRequested += folderItems => Do_Find(folderItems, Gf.Find.MediaOnly);
        frmFind.Show();
    }

    private void CMenuSongs_SelectAll_Click(object sender, EventArgs e)
    {
        SongsList_SelectAll();
    }

    private void CMenuSongs_UnselectAll_Click(object sender, EventArgs e)
    {
        SongsList_UnselectAll();
    }

    private void SongsList_UnselectAll()
    {
        if (SongsList.Items.Count > 0)
        {
            Cursor = Cursors.WaitCursor;
            for (int i = 0; i < SongsList.Items.Count; i++)
            {
                SongsList.Items[i].Selected = false;
            }
            SongsListIndexChanged();
            Cursor = Cursors.Default;
        }
    }

    private void CMenuSongs_AddShow_Click(object sender, EventArgs e)
    {
        if (AddToWorshipList())
        {
            int selectedIndex = Gf.GetSelectedIndex(WorshipListItems);
            WorshipListItems.EnsureVisible(selectedIndex);
            if (!MaySendPreview()) return; // added, not sent: the next show starts where it would have
            Gf.Show.StartPresAt = selectedIndex + 1;
            PreviewItemToLive();
        }
    }

    private void CMenuSongs_Edit_Click(object sender, EventArgs e)
    {
        Edit_SongsListSong();
    }

    private void CMenuSongs_Copy_Click(object sender, EventArgs e)
    {
        Copy_Song();
    }

    private void CMenuSongs_Refresh_Click(object sender, EventArgs e)
    {
    }

    private void Menu_SmartMerge_Click(object sender, EventArgs e)
    {
        using FrmSmartMerge frmSmartMerge = new();
        frmSmartMerge.ShowDialog();
    }

    private void AddNew()
    {
        if (Application.OpenForms.OfType<FrmEditItem>().FirstOrDefault() is { } open)
        {
            open.Request(0);
        }
        else
        {
            ShowEditItemForm(0, SongFolder.Text);
        }
    }

    private void Edit_SongsListSong()
    {
        if (SongsList.Items.Count == 0)
        {
            return;
        }
        if (SongsList.SelectedItems.Count != 1)
        {
            MessageBox.Show(UiText.Get(nameof(FrmMain), "SelectOneSongToEdit"));
            return;
        }
        string OutString = "Songs List";
        int selectedIndex = Gf.GetSelectedIndex(SongsList, ref OutString);
        if (selectedIndex >= 0)
        {
            string idString = SongsList.Items[selectedIndex].SubItems[1].Text;
            Edit_Item(idString);
        }
    }

    private string Edit_Item(string InIDString)
    {
        string InTitle = "";
        return Edit_Item(InIDString, ref InTitle);
    }

    private string Edit_Item(string InIDString, ref string InTitle)
    {
        Cursor = Cursors.WaitCursor;
        string result = UseCorrectEditor(InIDString, ref InTitle);
        Cursor = Cursors.Default;
        return result;
    }

    /// <summary>
    /// Opens the right editor for the item (database song, PowerPoint, Bible passage, text, InfoScreen,
    /// Word document or media).
    /// </summary>
    /// <param name="InIDString">Item ID: the type symbol followed by the song ID or the file path.</param>
    /// <param name="InTitle">The item title; updated when a Bible passage is edited.</param>
    /// <returns>The edited ID string of a Bible passage; otherwise an empty string.</returns>
    private string UseCorrectEditor(string InIDString, ref string InTitle)
    {
        string typeSymbol = DataUtil.Left(InIDString, 1);
        if (typeSymbol == "M" && !Licence.Allows(LicenceAction.EditLists)) return ""; // its settings are kept in the list file
        AddToEditHistory(InIDString);
        string idValue = DataUtil.Right(InIDString, InIDString.Length - 1);
        string strExt = Path.GetExtension(idValue).ToLower();
        if (typeSymbol == "D")
        {
            int songId = DataUtil.StringToInt(idValue);
            if (Gf.ValidSongID(songId))
            {
                if (Application.OpenForms.OfType<FrmEditItem>().FirstOrDefault() is { } open)
                {
                    open.Request(songId);
                }
                else
                {
                    ShowEditItemForm(songId, "");
                }
            }
            return "";
        }
        if (typeSymbol == "P")
        {
            if (File.Exists(idValue))
            {
                if (!Gf.RunProcess(idValue))
                {
                    MessageBox.Show(UiText.Get(nameof(FrmMain), "PowerPointNotInstalled"));
                }
            }
            else
            {
                MessageBox.Show(UiText.Get(nameof(FrmMain), "PowerPointFileGone"));
            }
            return "";
        }
        if (typeSymbol == "B")
        {
            using FrmEditBibleItem frmEditBibleItem = new(InIDString, InTitle);
            if (frmEditBibleItem.ShowDialog() == DialogResult.OK)
            {
                InTitle = frmEditBibleItem.ItemTitle;
            }
            return frmEditBibleItem.NewIdString;
        }
        if (typeSymbol == "T")
        {
            if (strExt != ".txt")
            {
                return "";
            }
            if (File.Exists(idValue))
            {
                if (!Gf.RunProcess(idValue))
                {
                    MessageBox.Show(UiText.Get(nameof(FrmMain), "NoTextEditor"));
                }
            }
            else
            {
                MessageBox.Show(UiText.Get(nameof(FrmMain), "TextFileGone"));
            }
        }
        else if (typeSymbol == "I")
        {
            if (strExt != ".esi")
            {
                return "";
            }
            ShowInfoScreen(idValue);
        }
        else if (typeSymbol == "W")
        {
            if (strExt is not ".doc" and not ".docx")
            {
                return "";
            }
            if (File.Exists(idValue))
            {
                if (!Gf.RunProcess(idValue))
                {
                    MessageBox.Show(UiText.Get(nameof(FrmMain), "WordNotInstalled"));
                }
            }
            else
            {
                MessageBox.Show(UiText.Get(nameof(FrmMain), "WordFileGone"));
            }
        }
        else if (typeSymbol == "M")
        {
            Ind_checkBox.Checked = true;
            Ind_checkBox_Action();
            Ind_Media_Clicked();
        }
        return "";
    }

    private void ShowEditItemForm(int songId, string folderName)
    {
        FrmEditItem frmEditItem = new(songId, folderName);
        frmEditItem.ItemChanged += OnEditorItemChanged;
        frmEditItem.Show();
    }

    private void OnEditorItemChanged(EditorItemChange change)
    {
        AddToEditHistory("D" + change.ItemId);
        if (change.IsNew || change.FolderChanged || change.TitleChanged)
        {
            HighlightNewFolderItem(change);
        }
        if (Gf.PreviewItem.ItemID == change.ItemId.ToString())
        {
            if (Gf.PreviewItem.Source == ItemSource.SongsList)
            {
                SongsListIndexChanged();
            }
            else if (Gf.PreviewItem.Source == ItemSource.WorshipList)
            {
                WorshipListIndexChanged();
            }
            else if (Gf.PreviewItem.Source == ItemSource.PraiseBook)
            {
                PraiseBookListIndexChanged();
            }
        }
    }

    private void HighlightNewFolderItem(EditorItemChange change)
    {
        // A song list reloaded from the database shows the new title already.
        bool renameInSongsList = change.TitleChanged;
        if (change.IsNew || change.FolderChanged || SongFolder.Text != Gf.Folders[change.Folder].Name)
        {
            ImplementFolderChange = true;
            if (SongFolder.Text == Gf.Folders[change.Folder].Name)
            {
                SongFolder_Change();
            }
            else
            {
                SongFolder.Text = Gf.Folders[change.Folder].Name;
            }
            renameInSongsList = false;
        }
        for (int i = 0; i < SongsList.Items.Count; i++)
        {
            if (DataUtil.Mid(SongsList.Items[i].SubItems[1].Text, 1) == change.ItemId.ToString())
            {
                if (renameInSongsList)
                {
                    SongsList.Items[i].SubItems[0].Text = change.Title;
                }
                SongsList.Items[i].Selected = true;
                SongsList.EnsureVisible(i);
                break;
            }
        }
        // A title rewritten in place under a find-box filter: the filter is applied again (design D26).
        ReapplySongFindAfterEdit();
        if (change.TitleChanged)
        {
            // The rows keep the item ID as "D" + song ID (worship list: second column, praise book: fourth).
            string itemId = "D" + change.ItemId;
            bool renamed = false;
            for (int i = 0; i < WorshipListItems.Items.Count; i++)
            {
                if (WorshipListItems.Items[i].SubItems[1].Text == itemId)
                {
                    WorshipListItems.Items[i].SubItems[0].Text = change.Title;
                    renamed = true;
                }
            }
            if (renamed)
            {
                SaveWorshipList();
            }
            for (int i = 0; i < PraiseBookItems.Items.Count; i++)
            {
                if (PraiseBookItems.Items[i].SubItems[3].Text == itemId)
                {
                    PraiseBookList_Change();
                    break;
                }
            }
        }
    }

    private void GenerateIndexReport()
    {
        if (GenerateListingFileName == "")
        {
            GenerateListingFileName = "Index Of Database Items.rtf";
        }
        if (GenerateListingDir == "")
        {
            GenerateListingDir = Gf.Paths.Root + "Documents\\";
        }
        string fileName = SaveListingOfFolder(ref GenerateListingFileName, ref GenerateListingDir);
        if (Path.GetExtension(fileName) == ".rtf")
        {
            GenerateIndexReportRTF(fileName);
        }
        else if (Path.GetExtension(fileName) == ".txt")
        {
            GenerateIndexReportTabText(fileName);
        }
        else if (fileName != "")
        {
            MessageBox.Show(UiText.Get(nameof(FrmMain), "ListingTypeUnsupported"));
        }
    }

    private void GenerateIndexReportRTF(string OutputFileName)
    {
        try
        {
            Cursor = Cursors.WaitCursor;
            using StreamWriter streamWriter = new(OutputFileName, append: false, FileUtil.Utf8WithBom);
            try
            {
                streamWriter.AutoFlush = true;

                const string songListTabs = "\\pard\\tx1200\\tx3500\\tx8200\\tx9000 ";
                string rtfHeader = "{\\rtf1\\ansi\\ansicpg1252\\deff0\\deflang1033{\\fonttbl{\\f0\\fnil\\fcharset0 Microsoft Sans Serif;}}\\viewkind1\\uc1\\pard\\f0\\fs24\\margr600\\margl1000\\margt900\\margb1000\\cols2\\colno1\\colw4650\\colsr750\\colno2\\colw4650 ";

                streamWriter.Write(rtfHeader);
                streamWriter.Write(DataUtil.UnicodeToAscii_RTF("\\b1\\ul " + SongFolder.Text + "\\b0\\ulnone " + Gf.RTFNewLine));
                streamWriter.Write(DataUtil.UnicodeToAscii_RTF(Gf.RTFNewLine));
                for (int i = 0; i < SongsList.Items.Count; i++)
                {
                    streamWriter.Write(DataUtil.UnicodeToAscii_RTF(songListTabs + Gf.RemoveMusicSym(SongsList.Items[i].SubItems[0].Text) + Gf.RTFNewLine));
                }
                streamWriter.Write(DataUtil.UnicodeToAscii_RTF(Gf.RTFNewLine));
                streamWriter.Write(DataUtil.UnicodeToAscii_RTF("(Total: " + SongsList.Items.Count + " items)" + Gf.RTFNewLine));
                streamWriter.Write("}");
                //streamWriter.Flush();
                //streamWriter.Close();
                Gf.RunProcess(OutputFileName);
            }
            catch
            {
                //streamWriter.Flush();
                //streamWriter.Close();
                MessageBox.Show(UiText.Format(nameof(FrmMain), "ListingFailed", OutputFileName));
            }
        }
        catch
        {
        }
        Cursor = Cursors.Default;
    }


    private void GenerateIndexReportTabText(string OutputFileName)
    {
        Cursor = Cursors.WaitCursor;
        StringBuilder stringBuilder = new();
        try
        {
            string bookReference = "";
            string referenceNumber = "";
            string columns = "";
            string songId = "";
            string writer = "";
            int codeIndex = -1;

            using DbConnection connection = DbController.GetDbConnection(Gf.Paths.MainDbConnection);
            stringBuilder.Append("Song Title\tWriter\tMP\tSF\tTS\r\n");

            for (int i = 0; i < SongsList.Items.Count; i++)
            {
                songId = DataUtil.Mid(SongsList.Items[i].SubItems[1].Text, 1);
                bookReference = "";
                columns = "";
                writer = "";

                DataRow dataRow = DbController.GetDataRowScalar(connection, "Select BOOK_REFERENCE, writer From SONG Where SONGID=@id", ("@id", songId));

                if (dataRow != null)
                {
                    bookReference = DataUtil.GetDataString(dataRow, "BOOK_REFERENCE");
                    writer = DataUtil.GetDataString(dataRow, "Writer");
                    referenceNumber = "";
                    columns = "\t" + writer;
                    codeIndex = bookReference.IndexOf("MP");
                    if (codeIndex >= 0)
                    {
                        int numberStart = codeIndex + 2;
                        int numberEnd = bookReference.IndexOfAny(Gf.ReferencePick.Separator.ToCharArray(), numberStart);
                        numberEnd = ((numberEnd >= 0) ? numberEnd : bookReference.Length);
                        referenceNumber = DataUtil.Mid(bookReference, numberStart, numberEnd - numberStart);
                    }
                    columns = columns + "\t" + referenceNumber;
                    referenceNumber = "";
                    codeIndex = bookReference.IndexOf("SF");
                    if (codeIndex >= 0)
                    {
                        int numberStart = codeIndex + 2;
                        int numberEnd = bookReference.IndexOfAny(Gf.ReferencePick.Separator.ToCharArray(), numberStart);
                        numberEnd = ((numberEnd >= 0) ? numberEnd : bookReference.Length);
                        referenceNumber = DataUtil.Mid(bookReference, numberStart, numberEnd - numberStart);
                    }
                    columns = columns + "\t" + referenceNumber;
                    referenceNumber = "";
                    codeIndex = bookReference.IndexOf("TS");
                    if (codeIndex >= 0)
                    {
                        int numberStart = codeIndex + 2;
                        int numberEnd = bookReference.IndexOfAny(Gf.ReferencePick.Separator.ToCharArray(), numberStart);
                        numberEnd = ((numberEnd >= 0) ? numberEnd : bookReference.Length);
                        referenceNumber = DataUtil.Mid(bookReference, numberStart, numberEnd - numberStart);
                    }
                    columns = columns + "\t" + referenceNumber;
                }
                else
                {
                    columns = "\t\t\t\t";
                }
                stringBuilder.Append(Gf.RemoveMusicSym(SongsList.Items[i].SubItems[0].Text) + columns + "\r\n");
            }
            FileUtil.CreateNewFile(OutputFileName, FileUtil.FileContentsType.DoubleByte, stringBuilder.ToString());
            Gf.RunProcess(OutputFileName);
        }
        catch
        {
        }
        Cursor = Cursors.Default;
    }


    private string SaveListingOfFolder(ref string InFileName, ref string InitDirectory)
    {
        saveFileDialog1.Filter = UiText.Get(nameof(FrmMain), "ListingFileFilter");
        saveFileDialog1.Title = UiText.Get(nameof(FrmMain), "ListingTitle");
        saveFileDialog1.InitialDirectory = InitDirectory;
        saveFileDialog1.OverwritePrompt = true;
        saveFileDialog1.AddExtension = true;
        string extension = Path.GetExtension(InFileName);
        saveFileDialog1.FileName = Gf.GetDisplayNameOnly(ref InFileName, UpdateByRef: false, KeepExt: false);
        saveFileDialog1.DefaultExt = string.Equals(extension, ".txt", StringComparison.OrdinalIgnoreCase) ? ".txt" : ".rtf";
        if (saveFileDialog1.ShowDialog() == DialogResult.OK)
        {
            InFileName = Path.GetFileName(saveFileDialog1.FileName);
            InitDirectory = Path.GetDirectoryName(saveFileDialog1.FileName);
            return saveFileDialog1.FileName;
        }
        return "";
    }

    private void Main_QuickFind_Click(object sender, EventArgs e)
    {

    }
}
