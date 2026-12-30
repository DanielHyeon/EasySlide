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

// The worship list and the praise book: adding, moving, removing and dragging items, and their files and documents.
public partial class FrmMain
{
    internal static (bool Preview, bool Output) ApplyWorshipListDefaults(ListView.ListViewItemCollection rows,
        SongSettings preview, SongSettings output)
    {
        foreach (ListViewItem row in rows)
        {
            if (!row.SubItems[1].Text.StartsWith("I", StringComparison.Ordinal))
                row.SubItems[2].Text = "";
        }
        return (ResetFormat(preview), ResetFormat(output));

        bool ResetFormat(SongSettings item)
        {
            int index = item.CurItemNo - 1;
            if (item.Source != ItemSource.WorshipList || item.Type == "I" ||
                index < 0 || index >= rows.Count || rows[index].SubItems[1].Text != item.Type + item.ItemID) return false;
            Gf.LoadIndividualFormatData(item, "");
            return true;
        }
    }

    private void SessionList_SelectedValueChanged(object sender, EventArgs e)
    {
        if (!InitFormLoad)
        {
            SessionList_Change();
        }
    }

    private void SetSortButtonPB(SortBy Inmode)
    {
        switch (Inmode)
        {
            case SortBy.Alpha:
                PB_WordCount.Checked = false;
                Gf.PraiseBookFormat.CJKGroupStyle = SortBy.Alpha;
                break;
            case SortBy.WordCount:
                PB_WordCount.Checked = true;
                Gf.PraiseBookFormat.CJKGroupStyle = SortBy.WordCount;
                break;
        }
        string FirstCharSym = "";
        string songNumber = "000000";
        Cursor = Cursors.WaitCursor;
        if (Gf.Lists.UseSongNumbers)
        {
            for (int i = 0; i <= PraiseBookItems.Items.Count - 1; i++)
            {
                string inTitle = Gf.RemoveMusicSym(PraiseBookItems.Items[i].SubItems[2].Text);
                songNumber = DataUtil.Format6(PraiseBookItems.Items[i].SubItems[5].Text);
                PraiseBookItems.Items[i].SubItems[0].Text = songNumber + DataUtil.GetCJKTitle(inTitle, Gf.PraiseBookFormat.CJKGroupStyle, ref FirstCharSym);
                PraiseBookItems.Items[i].SubItems[4].Text = FirstCharSym;
            }
        }
        else
        {
            for (int i = 0; i <= PraiseBookItems.Items.Count - 1; i++)
            {
                string inTitle = Gf.RemoveMusicSym(PraiseBookItems.Items[i].SubItems[2].Text);
                PraiseBookItems.Items[i].SubItems[0].Text = DataUtil.GetCJKTitle(inTitle, Gf.PraiseBookFormat.CJKGroupStyle, ref FirstCharSym);
                PraiseBookItems.Items[i].SubItems[4].Text = FirstCharSym;
            }
        }
        SortPraiseBookList();
        Cursor = Cursors.Default;
    }

    private void SavePraiseBook(bool persist = true)
    {
        if (DataUtil.Trim(PraiseBook.Text) != "")
        {
            Gf.OpenLists.PraiseBook = PraiseBook.Text;
            Gf.PraiseBookFormat.TextStyles[3].Visible = true;
            Gf.PraiseBookFormat.TextStyles[4].Visible = true;
            for (int i = 1; i <= PraiseBookItems.Items.Count; i++)
            {
                Gf.DocumentSongs[i].Title = Gf.RemoveMusicSym(DataUtil.Trim(PraiseBookItems.Items[i - 1].SubItems[2].Text));
                Gf.DocumentSongs[i].IdString = DataUtil.Trim(PraiseBookItems.Items[i - 1].SubItems[3].Text);
                Gf.DocumentSongs[i].NumberAndInfo = "";
            }
            string path = Gf.Paths.PraiseBookDir + Gf.OpenLists.PraiseBook + ".json";
            if (persist && ListUnchangedOnDisk(path, () => Gf.Paths.PraiseBookDir + Gf.OpenLists.PraiseBook + ".json", () => { LoadPraiseBook(0); PraiseBookIndexChanged(); })
                && gfFileHelpers.SaveIndexFile(path, PraiseBookItems, UsageMode.PraiseBook, SaveAllItems: true, "", CurPraiseBookNotes, out var stamp)
                && stamp != null)
            {
                _listStamps[path] = stamp;
            }
        }
    }

    private void SortPraiseBookList()
    {
        if (PraiseBookItems.Items.Count == 0)
        {
            return;
        }
        Cursor = Cursors.WaitCursor;
        PraiseBookItems.Sorting = SortOrder.Ascending;
        PraiseBookItems.Sort();
        if (Gf.Lists.UseSongNumbers)
        {
            for (int i = 0; i <= PraiseBookItems.Items.Count - 1; i++)
            {
                PraiseBookItems.Items[i].SubItems[1].Text = PraiseBookItems.Items[i].SubItems[5].Text;
            }
        }
        else if (!Gf.Lists.UseSongNumbers)
        {
            for (int i = 0; i <= PraiseBookItems.Items.Count - 1; i++)
            {
                PraiseBookItems.Items[i].SubItems[1].Text = Convert.ToString(i + 1);
            }
        }
        PraiseBookItems.Columns[1].Width = -1;
        if (PraiseBookItems.Columns.Count > 0)
        {
            PraiseBookItems.Columns[2].Width = ((PraiseBookItems.Width - PraiseBookItems.Columns[1].Width - 20 >= 0) ? (PraiseBookItems.Width - PraiseBookItems.Columns[1].Width - 20) : 0);
        }
        ShowStatusBarSummary();
        SavePraiseBook();
        Cursor = Cursors.Default;
    }

    private void WorshipList_MouseUp(object sender, MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Right)
        {
            ListViewItem itemAt = WorshipListItems.GetItemAt(e.X, e.Y);
            string OutString = "";
            if (itemAt != null)
            {
                itemAt.Selected = true;
                WorshipListIndexChanged();
            }
            Point point = default(Point);
            point = WorshipListItems.PointToClient(Cursor.Position);
            Gf.GetSelectedIndex(WorshipListItems, ref OutString);
            Gf.SetMenuItem(CMenuWorship_Edit, OutString, UiText.Get(nameof(FrmMain), "EditItem"), UiText.Get(nameof(FrmMain), "Edit"), DisableWhenBlank: true);
            bool canPlayMedia = IsSelectedWorshipListMediaItem();
            CMenuWorship_Play.Enabled = WorshipListItems.SelectedItems.Count == 1; // (a126: a song row's linked medium too)
            CMenuWorship_PlayOnOutput.Enabled = canPlayMedia;
            CMenuWorship.Show(WorshipListItems, point);
        }
        else
        {
            WorshipListIndexChanged();
        }

        ResetListViewBackgroundColour(WorshipListItems);
        if (WorshipListDoubleClick)
        {
            WorshipListDoubleClick = false;
        }
        else
        {
            WorshipListItems.Focus();
        }
    }

    private void ResetListViewBackgroundColour(ListView InListView)
    {
        for (int i = 0; i <= InListView.Items.Count - 1; i++)
        {
            InListView.Items[i].BackColor = SongFolder.BackColor;
        }
    }

    private void WorshipList_KeyUp(object sender, KeyEventArgs e)
    {
        HandleListViewKeyEvent(
            e,
            WorshipList_SelectAll,
            () => { if (RemoveWorshipListSong()) SaveWorshipList(); },
            WorshipListIndexChanged,
            WorshipListItems
        );
    }

    /// <summary>
    /// Shared key event handling for the list views.
    /// </summary>
    private static void HandleListViewKeyEvent(KeyEventArgs e, Action selectAllAction, Action deleteAction, Action indexChangedAction, Control focusControl, Action copyAction = null)
    {
        if (e.Control && e.KeyCode == Keys.A)
        {
            selectAllAction?.Invoke();
            return;
        }

        if (IsCopyKey(e) && copyAction != null)
        {
            copyAction?.Invoke();
            return;
        }

        if (e.KeyCode == Keys.Delete)
        {
            deleteAction?.Invoke();
        }
        else
        {
            indexChangedAction?.Invoke();
        }

        focusControl?.Focus();
    }

    //static String prePreviewItemID = "";

    private void WorshipListItems_DoubleClick(object sender, EventArgs e)
    {
        if (Gf.PreviewItem.Type == "M")
        {
            string mediaPath = Gf.PreviewItem.Path;
            if (mediaPath == "")
            {
                int selectedIndex = Gf.GetSelectedIndex(WorshipListItems);
                if (selectedIndex >= 0)
                {
                    string idString = WorshipListItems.Items[selectedIndex].SubItems[1].Text;
                    if (DataUtil.Left(idString, 1) == "M")
                    {
                        mediaPath = DataUtil.Mid(idString, 1);
                    }
                }
            }
            if (mediaPath != "" && (PlaySoundRow(mediaPath) || Gf.RunProcess(mediaPath)))
            {
                WorshipListDoubleClick = true;
                FocusOutputArea();
                return;
            }
        }
        if (Gf.Show.Running)
        {
            if (Gf.PreviewItem.ItemID != "")
            {
                //if(prePreviewItemID != Gf.PreviewItem.ItemID)
                if (!CopyPreviewToOutput()) return;
            }
        }
        else if (Gf.PreviewItem.ItemID != "")
        {
            //if (prePreviewItemID != Gf.PreviewItem.ItemID)
            //{
            if (!MaySendPreview()) return;
            CopyPreviewToOutput();
            GoLive(InStatus: true);
            //}
            // A modal show (single-monitor mode) returns here only when it ends; the main form may have been
            // closed meanwhile.
            if (MainFormClosing)
            {
                return;
            }
        }
        WorshipListDoubleClick = true;
        FocusOutputArea();

        //prePreviewItemID = Gf.PreviewItem.ItemID;
    }

    private void WorshipList_SelectAll()
    {
        if (WorshipListItems.Items.Count != 0)
        {
            Cursor = Cursors.WaitCursor;
            for (int i = 0; i <= WorshipListItems.Items.Count - 1; i++)
            {
                WorshipListItems.Items[i].Selected = true;
            }
            ClearLyrics(flowLayoutPreviewLyrics);
            ResetMainPictureBox(Gf.PreviewItem);
            Cursor = Cursors.Default;
        }
    }

    private void WorshipList_UnselectAll()
    {
        if (WorshipListItems.Items.Count != 0)
        {
            Cursor = Cursors.WaitCursor;
            for (int i = 0; i <= WorshipListItems.Items.Count - 1; i++)
            {
                WorshipListItems.Items[i].Selected = false;
            }
            ClearLyrics(flowLayoutPreviewLyrics);
            WorshipListIndexChanged();
            Cursor = Cursors.Default;
        }
    }

    private void PraiseBookItems_KeyUp(object sender, KeyEventArgs e)
    {
        HandleListViewKeyEvent(
            e,
            PraiseBookList_SelectAll,
            RemovePraiseBookListSong,
            PraiseBookListIndexChanged,
            PraiseBookItems
        );
    }

    private void PraiseBookList_SelectAll()
    {
        if (PraiseBookItems.Items.Count != 0)
        {
            Cursor = Cursors.WaitCursor;
            for (int i = 0; i <= PraiseBookItems.Items.Count - 1; i++)
            {
                PraiseBookItems.Items[i].Selected = true;
            }
            ClearLyrics(flowLayoutPreviewLyrics);
            Cursor = Cursors.Default;
            DisplayLyrics(Gf.PreviewItem, 1, ImageTransitionControl.TransitionAction.None);
        }
    }

    private void PraiseBookList_UnselectAll()
    {
        if (PraiseBookItems.Items.Count != 0)
        {
            Cursor = Cursors.WaitCursor;
            for (int i = 0; i <= PraiseBookItems.Items.Count - 1; i++)
            {
                PraiseBookItems.Items[i].Selected = false;
            }
            ClearLyrics(flowLayoutPreviewLyrics);
            PraiseBookListIndexChanged();
            Cursor = Cursors.Default;
        }
    }

    private void PraiseBookItems_MouseUp(object sender, MouseEventArgs e)
    {
        if (tabControlLists.SelectedTab != tabPraiseBook) return;
        if (e.Button == MouseButtons.Right)
        {
            ListViewItem itemAt = PraiseBookItems.GetItemAt(e.X, e.Y);
            string OutString = "";
            if (itemAt != null)
            {
                itemAt.Selected = true;
                DisplayLyrics(Gf.PreviewItem, 1, ImageTransitionControl.TransitionAction.None);
            }
            Point point = default(Point);
            point = PraiseBookItems.PointToClient(Cursor.Position);
            Gf.GetSelectedIndex(PraiseBookItems, ref OutString, "", 2);
            Gf.SetMenuItem(CMenuPraiseB_Edit, OutString, UiText.Get(nameof(FrmMain), "EditItem"), UiText.Get(nameof(FrmMain), "Edit"), DisableWhenBlank: true);
            CMenuPraiseB.Show(PraiseBookItems, point);
        }
        else
        {
            PraiseBookListIndexChanged();
        }
        PraiseBookItems.Focus();
    }

    private void PraiseBookItems_MouseDoubleClick(object sender, MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left || PraiseBookItems.GetItemAt(e.X, e.Y) is not { } entry) return;
        if (!Licence.Allows(LicenceAction.EditLists)) return;
        string id = entry.SubItems[3].Text;
        using var connection = DbController.GetDbConnection(Gf.Paths.MainDbConnection);
        var song = connection == null ? null : SongQueries.FindPraiseBookSong(connection, id);
        if (song == null)
        {
            ReportErrorNotice(UiText.Get(nameof(FrmMain), "PraiseBookSongNotFound"));
            return;
        }

        int index = GetWorshipListNextSelectedLoc();
        tabControlLists.SelectedTab = tabWorshipList;
        Gf.TotalMusicFiles = -1;
        WorshipListItems.Items.Insert(index, CreateWorshipSongRow(song, id));
        var saved = SaveWorshipList(PreloadPowerpoint: false);
        SetWorshipPraiseListColWidth();
        SelectWorshipListItem(index, 1);
        WorshipListItems.EnsureVisible(index);
        UpdateOutputCurItemNo();
        ShowStatusBarSummary();
        if (!saved) ReportErrorNotice(UiText.Get(nameof(FrmMain), "SongAddedListNotSaved"));
    }

    private void PraiseBookListIndexChanged()
    {
        int selectedIndex = Gf.GetSelectedIndex(PraiseBookItems);
        if (selectedIndex >= 0)
        {
            string idString = PraiseBookItems.Items[selectedIndex].SubItems[3].Text;
            Gf.PreviewItem.CurItemNo = selectedIndex + 1;
            Gf.PreviewItem.TotalItems = PraiseBookItems.Items.Count;
            Gf.PreviewItem.Source = ItemSource.PraiseBook;
            LoadItem(Gf.PreviewItem, idString);
        }
        else
        {
            Gf.PreviewItem.Type = "";
            Gf.PreviewItem.ItemID = "";
            ClearLyrics(flowLayoutPreviewLyrics);
        }
    }

    private void Edit_PraiseBookSong()
    {
        if (PraiseBookItems.Items.Count == 0)
        {
            return;
        }
        if (PraiseBookItems.SelectedItems.Count != 1)
        {
            MessageBox.Show(UiText.Get(nameof(FrmMain), "SelectOnePraiseBookItemToEdit"));
            return;
        }
        string OutString = "PraiseBook List";
        int selectedIndex = Gf.GetSelectedIndex(PraiseBookItems, ref OutString);
        if (selectedIndex >= 0)
        {
            string idString = PraiseBookItems.Items[selectedIndex].SubItems[3].Text;
            Edit_Item(idString);
        }
    }

    private bool AddToWorshipList()
    {
        if (IsSelectedTab(tabControlSource, "tabFolders"))
        {
            return AddFromSongsList();
        }
        if (IsSelectedTab(tabControlSource, "tabFiles"))
        {
            return AddFromInfoScreensList();
        }
        if (IsSelectedTab(tabControlSource, "tabPowerpoint"))
        {
            return AddFromPowerpointList();
        }
        if (IsSelectedTab(tabControlSource, "tabBibles"))
        {
            return AddFromHolyBible();
        }
        if (IsSelectedTab(tabControlSource, "tabMedia"))
        {
            return AddFromMediaFilesList();
        }
        return AddFromPreview();
    }

    private bool AddFromPreview()
    {
        return AddFromPreview(GetWorshipListNextSelectedLoc());
    }

    private bool AddFromPreview(int AddToLocation)
    {
        if (Gf.PreviewItem.Source == ItemSource.SongsList)
        {
            return AddFromSongsList(AddToLocation);
        }
        if (Gf.PreviewItem.Source == ItemSource.ExternalFileInfoScreen)
        {
            return AddFromInfoScreensList(AddToLocation);
        }
        if (Gf.PreviewItem.Source == ItemSource.ExternalFileMedia)
        {
            return AddFromMediaFilesList(AddToLocation);
        }
        if (Gf.PreviewItem.Source == ItemSource.ExternalFilePowerpoint)
        {
            return AddFromPowerpointList();
        }
        if (Gf.PreviewItem.Source == ItemSource.HolyBible)
        {
            return AddFromHolyBible(AddToLocation);
        }
        return false;
    }

    private bool AddFromSongsList()
    {
        return AddFromSongsList(GetWorshipListNextSelectedLoc());
    }

    private bool AddFromSongsList(int AddToLocation)
    {
        if (!Licence.Allows(LicenceAction.EditLists)) return false;
        if (SongsList.Items.Count == 0 || SongsList.SelectedItems.Count == 0)
        {
            return false;
        }
        Cursor = Cursors.WaitCursor;
        if (AddToLocation < 0 || AddToLocation > WorshipListItems.Items.Count)
        {
            AddToLocation = WorshipListItems.Items.Count;
        }
        int addedCount = 0;
        Gf.TotalMusicFiles = -1;
        try
        {
            string searchString = "Select * from SONG";
            using DataTable dt = DbController.GetDataTable(Gf.Paths.MainDbConnection, searchString);

            DataColumn[] primarykey = [dt.Columns["SONGID"]];
            dt.PrimaryKey = primarykey;

            for (int i = 0; i < SongsList.SelectedItems.Count; i++)
            {
                string idString = SongsList.SelectedItems[i].SubItems[1].Text;
                string songId = DataUtil.Mid(idString, 1, idString.Length - 1);
                try
                {
                    DataRow dr = dt.Rows.Find(songId);
                    if (dr != null)
                    {
                        WorshipListItems.Items.Insert(AddToLocation, CreateWorshipSongRow(dr, idString));
                        AddToLocation++;
                        addedCount++;
                    }
                }
                catch
                {
                }
            }
        }
        catch
        {
        }
        SetWorshipPraiseListColWidth();
        if (addedCount == 0)
        {
            Cursor = Cursors.Default;
            return false;
        }
        ShowStatusBarSummary();
        SelectWorshipListItem(AddToLocation - addedCount, addedCount);
        SaveWorshipList();
        UpdateOutputCurItemNo();
        Cursor = Cursors.Default;
        return true;
    }

    private ListViewItem CreateWorshipSongRow(DataRow song, string id)
    {
        string title = DataUtil.GetDataString(song, "Title_1");
        if (Gf.MusicFound(title, DataUtil.GetDataString(song, "Title_2"))) title += " <#>";
        int folderNo = DataUtil.GetDataInt(song, "FolderNo");
        return new ListViewItem(new[] {
            title, id, DataUtil.GetDataString(song, "FORMATDATA"), DataUtil.GetDataInt(song, "song_number").ToString(),
            DataUtil.GetDataString(song, "LICENCE_ADMIN1"), DataUtil.GetDataString(song, "LICENCE_ADMIN2"), "",
            folderNo > 0 && folderNo < Gf.Folders.Length ? Gf.Folders[folderNo].Name : SongFolder.Text
        }, 0);
    }

    private int GetWorshipListNextSelectedLoc()
    {
        int selectedIndex = Gf.GetSelectedIndex(WorshipListItems);
        return (selectedIndex < 0) ? WorshipListItems.Items.Count : (selectedIndex + 1);
    }

    private void SelectWorshipListItem(int InIndex, int SelCount)
    {
        if (InIndex >= 0)
        {
            for (int i = 0; i < WorshipListItems.Items.Count; i++)
            {
                if (i >= InIndex && i < InIndex + SelCount)
                {
                    WorshipListItems.Items[i].Selected = true;
                }
                else
                {
                    WorshipListItems.Items[i].Selected = false;
                }
            }
        }
        WorshipListIndexChanged();
    }

    private bool AddFromInfoScreensList()
    {
        return AddFromInfoScreensList(GetWorshipListNextSelectedLoc());
    }

    private bool AddFromInfoScreensList(int AddToLocation)
    {
        if (!Licence.Allows(LicenceAction.EditLists)) return false;
        if (InfoScreenList.SelectedItems.Count > 0)
        {
            if (AddToLocation < 0)
            {
                AddToLocation = WorshipListItems.Items.Count;
            }
            int addedCount = 0;
            for (int i = 0; i < InfoScreenList.SelectedItems.Count; i++)
            {
                AddExternalFileToWorshipList(DataUtil.Mid(InfoScreenList.SelectedItems[i].SubItems[1].Text, 1), AddToLocation + addedCount);
                addedCount++;
            }
            if (InfoScreenList.SelectedItems.Count > 0)
            {
                SelectWorshipListItem(AddToLocation, addedCount);
            }
            return true;
        }
        return false;
    }

    private bool AddFromMediaFilesList()
    {
        return AddFromMediaFilesList(GetWorshipListNextSelectedLoc());
    }

    private bool AddFromMediaFilesList(int AddToLocation)
    {
        if (!Licence.Allows(LicenceAction.EditLists)) return false;
        if (MediaList.SelectedItems.Count > 0)
        {
            if (AddToLocation < 0)
            {
                AddToLocation = WorshipListItems.Items.Count;
            }
            int addedCount = 0;
            for (int i = 0; i < MediaList.SelectedItems.Count; i++)
            {
                AddExternalFileToWorshipList(DataUtil.Mid(MediaList.SelectedItems[i].SubItems[1].Text, 1), AddToLocation + addedCount);
                addedCount++;
            }
            if (MediaList.SelectedItems.Count > 0)
            {
                SelectWorshipListItem(AddToLocation, addedCount);
            }
            return true;
        }
        return false;
    }

    private bool AddFromPowerpointList()
    {
        return AddFromPowerpointList(GetWorshipListNextSelectedLoc());
    }

    private bool AddFromPowerpointList(int AddToLocation)
    {
        if (Gf.Lists.PowerpointListingStyle == 0)
        {
            if (PowerpointList.SelectedItems.Count > 0)
            {
                if (AddToLocation < 0)
                {
                    AddToLocation = WorshipListItems.Items.Count;
                }
                int addedCount = 0;
                for (int i = 0; i < PowerpointList.SelectedItems.Count; i++)
                {
                    if (!AddExternalFileToWorshipList(DataUtil.Mid(PowerpointList.SelectedItems[i].SubItems[1].Text, 1), AddToLocation + addedCount))
                    {
                        return false;
                    }
                    addedCount++;
                }
                if (PowerpointList.SelectedItems.Count > 0)
                {
                    SelectWorshipListItem(AddToLocation, addedCount);
                }
                return true;
            }
            return false;
        }
        if (AddExternalFileToWorshipList(DataUtil.Mid(PowerpointCurPreview, 1), AddToLocation))
        {
            return true;
        }
        return false;
    }

    private void AddToPraiseBookList()
    {
        if (DataUtil.Trim(PraiseBook.Text) != "" && SongsList.SelectedItems.Count >= 1)
        {
            string FirstCharSym = "";
            ListViewItem listViewItem = new();
            string songNumber = "000000";
            Cursor = Cursors.WaitCursor;
            PraiseBookItems.Sorting = SortOrder.None;
            ListViewItem[] newItems = new ListViewItem[SongsList.SelectedItems.Count];
            PraiseBookItems.BeginUpdate();
            for (int i = 0; i < SongsList.SelectedItems.Count; i++)
            {
                string title = Gf.RemoveMusicSym(SongsList.SelectedItems[i].Text);
                songNumber = (Gf.Lists.UseSongNumbers ? DataUtil.Format6(SongsList.SelectedItems[i].SubItems[4].Text) : "");
                newItems[i] = new ListViewItem(
                [
                    songNumber + DataUtil.GetCJKTitle(title, Gf.PraiseBookFormat.CJKGroupStyle, ref FirstCharSym),
                    " ",
                    title,
                    SongsList.SelectedItems[i].SubItems[1].Text,
                    FirstCharSym,
                    SongsList.SelectedItems[i].SubItems[4].Text
                ]);
            }
            PraiseBookItems.Items.AddRange(newItems);
            SortPraiseBookList();
            PraiseBookItems.EndUpdate();
            Cursor = Cursors.Default;
        }
    }

    private void WL_Btn_MouseUp(object sender, MouseEventArgs e)
    {
        ToolStripButton toolStripButton = (ToolStripButton)sender;
        string name = toolStripButton.Name;
        if (name == "WL_Manage")
        {
            WorshipListsManage();
        }
        else if (name == "WL_Add")
        {
            AddToWorshipList();
        }
        else if (name == "WL_Open")
        {
            LocateFileWorshipList();
        }
        else if (name == "WL_Up")
        {
            if (MoveSongUp()) SaveWorshipList();
        }
        else if (name == "WL_Down")
        {
            if (MoveSongDown()) SaveWorshipList();
        }
        else if (name == "WL_Delete")
        {
            if (RemoveWorshipListSong()) SaveWorshipList();
        }
        else if (name == "WL_Word")
        {
            SetDocLayout(PraiseBookLayout.WorshipList);
        }
        else if (name == "WL_Notes")
        {
            EditSessionNotes();
        }
    }

    private void EditSessionNotes()
    {
        if (!Licence.Allows(LicenceAction.EditLists)) return;
        using FrmEditNotes frmEditNotes = new(UiText.Get(nameof(FrmMain), "EditSessionNotes"), CurSessionNotes);
        if (frmEditNotes.ShowDialog() == DialogResult.OK)
        {
            CurSessionNotes = frmEditNotes.Notes;
            PreviewNotes.Text = CurSessionNotes;
            SaveWorshipList();
        }
    }

    private void PB_Btn_MouseUp(object sender, MouseEventArgs e)
    {
        ToolStripButton toolStripButton = (ToolStripButton)sender;
        string name = toolStripButton.Name;
        if (name == "PB_Manage")
        {
            PraiseBooksManage();
        }
        else if (name == "PB_Add")
        {
            AddToPraiseBookList();
        }
        else if (name == "PB_WordCount")
        {
            SetSortButtonPB(toolStripButton.Checked ? SortBy.WordCount : SortBy.Alpha);
        }
        else if (name == "PB_Delete")
        {
            RemovePraiseBookListSong();
        }
        else if (name == "PB_Word")
        {
            SetDocLayout(PraiseBookLayout.PraiseBook);
        }
        else if (name == "PB_Html")
        {
            GenerateHTMLPB();
        }
    }

    private void GenerateHTMLPB()
    {
        SavePraiseBook();
        if (PraiseBookItems.Items.Count > 0)
        {
            if (ValidatePraiseBookItems() < 0)
            {
                using FrmGenerateHtml frmGenerateHtml = new();
                frmGenerateHtml.ShowDialog();
            }
        }
        else
        {
            MessageBox.Show(UiText.Get(nameof(FrmMain), "PraiseBookEmptyGenerate"));
        }
    }

    // False only when the licence refuses it: the caller then saves nothing (as the two below).
    private bool MoveSongUp()
    {
        if (!Licence.Allows(LicenceAction.EditLists)) return false;
        int count = WorshipListItems.Items.Count;
        if (count < 1)
        {
            return true;
        }
        int selectedIndex = Gf.GetSelectedIndex(WorshipListItems);
        if (selectedIndex >= 1)
        {
            TimerFlasher.Stop();
            for (int i = 0; i <= 7; i++)
            {
                (WorshipListItems.Items[selectedIndex - 1].SubItems[i].Text, WorshipListItems.Items[selectedIndex].SubItems[i].Text) = (WorshipListItems.Items[selectedIndex].SubItems[i].Text, WorshipListItems.Items[selectedIndex - 1].SubItems[i].Text);
            }
            (WorshipListItems.Items[selectedIndex - 1].ImageIndex, WorshipListItems.Items[selectedIndex].ImageIndex) = (WorshipListItems.Items[selectedIndex].ImageIndex, WorshipListItems.Items[selectedIndex - 1].ImageIndex);
            SwapMediaPlayerRow(WorshipListItems.Items[selectedIndex - 1], WorshipListItems.Items[selectedIndex]);
            WorshipListItems.Items[selectedIndex].Selected = false;
            WorshipListItems.Items[selectedIndex - 1].Selected = true;
            Gf.PreviewItem.CurItemNo = selectedIndex;
            UpdateOutputCurItemNo();
            UpdateWorshipShowIcons();
            // Both calls above scroll to the output row; keep the moved row in view.
            WorshipListItems.EnsureVisible(selectedIndex - 1);
            TimerFlasher.Start();
        }
        return true;
    }

    private bool MoveSongDown()
    {
        if (!Licence.Allows(LicenceAction.EditLists)) return false;
        int count = WorshipListItems.Items.Count;
        if (count <= 1)
        {
            return true;
        }
        int selectedIndex = Gf.GetSelectedIndex(WorshipListItems);
        if (!(selectedIndex < 0 || selectedIndex == count - 1))
        {
            TimerFlasher.Stop();
            for (int i = 0; i <= 7; i++)
            {
                (WorshipListItems.Items[selectedIndex + 1].SubItems[i].Text, WorshipListItems.Items[selectedIndex].SubItems[i].Text) = (WorshipListItems.Items[selectedIndex].SubItems[i].Text, WorshipListItems.Items[selectedIndex + 1].SubItems[i].Text);
            }
            (WorshipListItems.Items[selectedIndex + 1].ImageIndex, WorshipListItems.Items[selectedIndex].ImageIndex) = (WorshipListItems.Items[selectedIndex].ImageIndex, WorshipListItems.Items[selectedIndex + 1].ImageIndex);
            SwapMediaPlayerRow(WorshipListItems.Items[selectedIndex + 1], WorshipListItems.Items[selectedIndex]);
            WorshipListItems.Items[selectedIndex].Selected = false;
            WorshipListItems.Items[selectedIndex + 1].Selected = true;
            Gf.PreviewItem.CurItemNo = selectedIndex + 2;
            UpdateOutputCurItemNo();
            UpdateWorshipShowIcons();
            // Both calls above scroll to the output row; keep the moved row in view.
            WorshipListItems.EnsureVisible(selectedIndex + 1);
            TimerFlasher.Start();
        }
        return true;
    }

    private bool RemoveWorshipListSong()
    {
        return RemoveWorshipListSong(UpdateCurItemNo: true);
    }

    /// <summary>
    /// True when one of the removed worship-list rows (0-based) is the row on output. outputItemNo is
    /// OutputItem.CurItemNo: 1-based, 0 when the output item does not come from the worship list. Comparing
    /// with only the lowest removed row missed the output row in a multi-row removal, and matched an output
    /// item from outside the list (0) when no row was selected, which then sent the preview to output.
    /// </summary>
    internal static bool RemovedRowsIncludeOutput(int outputItemNo, IEnumerable<int> removedRows)
        => outputItemNo > 0 && removedRows.Contains(outputItemNo - 1);

    private bool RemoveWorshipListSong(bool UpdateCurItemNo)
    {
        if (!Licence.Allows(LicenceAction.EditLists)) return false;
        WriteDebugLog($"RemoveWorshipListSong() called - Current count: {WorshipListItems.Items.Count}");
        bool removedOutputItem = false;
        // Another list than the live item's can be open: its row of the live item's number is another item (a137). A marked row
        // is the live item's own, a gap item's too.
        bool outputRowIsHere = !Gf.Show.Running || OutputIsRowOfOpenList()
            || WorshipListItems.Items.Cast<ListViewItem>().Any(row => row.SubItems[6].Text == "O");
        int lastRemovedIndex = -1;
        if (WorshipListItems.Items.Count == 0)
        {
            WriteDebugLog("RemoveWorshipListSong() - No items to remove");
            return true;
        }
        int removedCount = 0;
        var removedRows = new List<int>();
        for (int i = WorshipListItems.Items.Count - 1; i >= 0; i--)
        {
            if (WorshipListItems.Items[i].Selected)
            {
                WorshipListItems.Items[i].Remove();
                lastRemovedIndex = i;
                removedRows.Add(i);
                removedCount++;
            }
        }
        WriteDebugLog($"RemoveWorshipListSong() - Removed {removedCount} items, New count: {WorshipListItems.Items.Count}");
        if (!UpdateCurItemNo)
        {
            return true;
        }
        if (outputRowIsHere && RemovedRowsIncludeOutput(Gf.OutputItem.CurItemNo, removedRows))
        {
            removedOutputItem = true;
            Gf.Show.MediaRow = -1; // (another row of its file takes the number: it is not the row that was paused, a141)
        }
        if (WorshipListItems.Items.Count > lastRemovedIndex)
        {
            if (lastRemovedIndex >= 0)
            {
                WorshipListItems.Items[lastRemovedIndex].Selected = true;
            }
        }
        else if (WorshipListItems.Items.Count > 0)
        {
            if (lastRemovedIndex - 1 >= 0 && lastRemovedIndex <= WorshipListItems.Items.Count)
            {
                WorshipListItems.Items[lastRemovedIndex - 1].Selected = true;
            }
            else
            {
                WorshipListItems.Items[WorshipListItems.Items.Count - 1].Selected = true;
            }
        }
        ShowStatusBarSummary();
        WorshipListIndexChanged();
        UpdateOutputCurItemNo(removedOutputItem);
        if (removedOutputItem)
        {
            CopyPreviewToOutput();
        }
        return true;
    }

    private void SetDocLayout(PraiseBookLayout InLayout)
    {
        bool worshipList = InLayout == PraiseBookLayout.WorshipList;
        string documentName;
        bool prepared;
        if (worshipList)
        {
            LoadWorshipList(1);
            documentName = Gf.OpenLists.WorshipList;
            prepared = PrepareWorshipListLyricsForRTF();
        }
        else
        {
            LoadPraiseBook(1);
            documentName = Gf.OpenLists.PraiseBook;
            prepared = PreparePraiseBookLyricsForRTF();
        }
        if (!prepared)
        {
            return;
        }
        using FrmGenerateDoc frmGenerateDoc = new(InLayout, documentName, Gf.Paths.Root + "Documents\\" + documentName + ".rtf");
        frmGenerateDoc.ShowDialog();
        if (frmGenerateDoc.FormatChanged)
        {
            if (worshipList)
            {
                if (Licence.Allows(LicenceAction.EditLists)) SaveWorshipList();
                // The document is made; the format it was made with is not kept. Not LoadWorshipList: it takes the place of
                // the show back to the start.
                else LoadIndexFile(1, Gf.Paths.WorshipDir + Gf.OpenLists.WorshipList + ".json", WorshipListItems, UsageMode.Worship, ref CurSessionNotes);
            }
            else
            {
                SavePraiseBook();
            }
        }
    }

    private bool PrepareWorshipListLyricsForRTF()
    {
        if (WorshipListItems.Items.Count > 0)
        {
            int invalidIndex = ValidateWorshipListItems(ShowErrorMessage: true);
            if (invalidIndex >= 0)
            {
                return false;
            }
            Gf.DocumentSongs.Clear();
            for (int i = 0; i <= WorshipListItems.Items.Count - 1; i++)
            {
                Gf.DocumentSongs[i + 1].IdString = Gf.WorshipSongs[i + 1].IdString;
                Gf.DocumentSongs[i + 1].Type = Gf.WorshipSongs[i + 1].Type;
                Gf.DocumentSongs[i + 1].Title = Gf.RemoveMusicSym(DataUtil.Trim(Gf.WorshipSongs[i + 1].Title));
                Gf.DocumentSongs[i + 1].IndexGroup = Gf.WorshipSongs[i + 1].Flag;
                Gf.DocumentSongs[i + 1].NumberAndInfo = '>' + Gf.ExtractHeaderInfo(Gf.WorshipSongs[i + 1].FormatString, 71, '>');
                Gf.DocumentSongs[i + 1].Text = Gf.WorshipSongs[i + 1].Text;
            }
            return true;
        }
        MessageBox.Show(UiText.Get(nameof(FrmMain), "WorshipListEmptyDocument"));
        return false;
    }

    private bool PreparePraiseBookLyricsForRTF()
    {
        if (PraiseBookItems.Items.Count > 0)
        {
            ValidatePraiseBookItems();
            return true;
        }
        MessageBox.Show(UiText.Get(nameof(FrmMain), "PraiseBookEmptyDocument"));
        return false;
    }

    private void RemovePraiseBookListSong()
    {
        int lastRemovedIndex = -1;
        if (PraiseBookItems.Items.Count == 0)
        {
            return;
        }
        for (int i = PraiseBookItems.Items.Count - 1; i >= 0; i--)
        {
            if (PraiseBookItems.Items[i].Selected)
            {
                PraiseBookItems.Items[i].Remove();
                lastRemovedIndex = i;
            }
        }
        SavePraiseBook();
        if (PraiseBookItems.Items.Count > lastRemovedIndex)
        {
            PraiseBookItems.Items[lastRemovedIndex].Selected = true;
        }
        else if (PraiseBookItems.Items.Count > 0)
        {
            if (lastRemovedIndex - 1 >= 0 && lastRemovedIndex <= PraiseBookItems.Items.Count)
            {
                PraiseBookItems.Items[lastRemovedIndex - 1].Selected = true;
            }
            else
            {
                PraiseBookItems.Items[PraiseBookItems.Items.Count - 1].Selected = true;
            }
        }
        PraiseBookListIndexChanged();
        if (Gf.Lists.UseSongNumbers)
        {
            for (int i = 0; i <= PraiseBookItems.Items.Count - 1; i++)
            {
                PraiseBookItems.Items[i].SubItems[1].Text = PraiseBookItems.Items[i].SubItems[5].Text;
            }
        }
        else
        {
            for (int i = 0; i <= PraiseBookItems.Items.Count - 1; i++)
            {
                PraiseBookItems.Items[i].SubItems[1].Text = Convert.ToString(i + 1);
            }
        }
        ShowStatusBarSummary();
    }

    /// <summary>
    /// Lets the operator pick an external file (PowerPoint, Word, text, InfoScreen, worship list or
    /// media) and adds it to the worship list.
    /// </summary>
    private void LocateFileWorshipList()
    {
        if (!Licence.Allows(LicenceAction.EditLists)) return;
        int powerpointCount = 0;
        for (int i = 0; i <= WorshipListItems.Items.Count - 1; i++)
        {
            if (DataUtil.Left(WorshipListItems.Items[i].SubItems[1].Text, 1) == "P")
            {
                powerpointCount++;
            }
        }
        string filter = UiText.Get(nameof(FrmMain), "ExternalFileFilter");
        if (Gf.MediaFileExtensions.Count > 0)
        {
            string mediaLabel = "";
            string mediaPattern = "";
            for (int i = 0; i < Gf.MediaFileExtensions.Count; i++)
            {
                string ext = Gf.MediaFileExtensions[i].Extension.ToLower();
                if (i > 0)
                {
                    mediaLabel += ",";
                    mediaPattern += ";";
                }
                mediaLabel += "*" + ext;
                mediaPattern += "*" + ext;
            }
            filter += "|" + UiText.Format(nameof(FrmMain), "MediaFilesFilter", mediaLabel, mediaPattern);
        }
        openFileDialog1.Filter = filter;
        openFileDialog1.InitialDirectory = Gf.Paths.DocumentsDir;
        if (openFileDialog1.ShowDialog() == DialogResult.OK)
        {
            string fileName = openFileDialog1.FileName;
            AddExternalFileToWorshipList(fileName);
        }
    }

    private bool AddExternalFileToWorshipList(string FullPathFileName)
    {
        return AddExternalFileToWorshipList(FullPathFileName, GetWorshipListNextSelectedLoc());
    }

    /// <summary>
    /// Adds an external file (PowerPoint, Word, text, InfoScreen, media, or the items of a worship
    /// list file) to the worship list.
    /// </summary>
    /// <param name="FullPathFileName">Full path of the file to add.</param>
    /// <param name="AddToLocation">Worship list index to insert at (appended when out of range).</param>
    /// <returns>False when the items of a worship list file could not be inserted, or the licence refuses the change.</returns>
    private bool AddExternalFileToWorshipList(string FullPathFileName, int AddToLocation)
    {
        if (!Licence.Allows(LicenceAction.EditLists)) return false;
        ListViewItem listViewItem = new();
        string displayName = Gf.GetDisplayNameOnly(ref FullPathFileName, UpdateByRef: false);
        string musicTitle = displayName;
        string musicTitle2 = "";
        string typeSymbol = "";
        int imageIndex = 0;
        string extension = Path.GetExtension(FullPathFileName).ToLower();//daniel DataUtil.Right(FullPathFileName, 4);
        bool preloadPowerpoint = false;
        if (AddToLocation < 0 || AddToLocation > WorshipListItems.Items.Count)
        {
            AddToLocation = WorshipListItems.Items.Count;
        }
        if (extension is ".ppt" or ".pptx")
        {
            typeSymbol = "P";
            imageIndex = 2;
            if (Gf.Show.Running)
            {
                preloadPowerpoint = true;
            }
        }
        else if (extension == ".txt")
        {
            typeSymbol = "T";
            imageIndex = 6;
        }
        else if (extension is ".doc" or ".docx")
        {
            typeSymbol = "W";
            imageIndex = 10;
        }
        else if (extension == ".esi")
        {
            typeSymbol = "I";
            imageIndex = 8;
            string InTitle = "";
            Gf.LoadIndividualData(Gf.TempItem1, typeSymbol + FullPathFileName, "", 1, ref InTitle);
            musicTitle = Gf.TempItem1.Title;
            musicTitle2 = Gf.TempItem1.Title2;
        }
        else if (ValidMediaExt(extension))
        {
            typeSymbol = "M";
            imageIndex = 28;
        }
        else if (extension is ".esw" or ".json")
        {
            bool inserted = InsertIndexFileItems(FullPathFileName, WorshipListItems, AddToLocation, ref CurSessionNotes);
            if (inserted)
            {
                SaveWorshipList(preloadPowerpoint);
                UpdateOutputCurItemNo();
            }
            return inserted;
        }
        if (typeSymbol != "")
        {
            if (Gf.MusicFound(musicTitle, musicTitle2))
            {
                displayName += " <#>";
            }
            listViewItem = WorshipListItems.Items.Insert(AddToLocation, displayName);
            listViewItem.ImageIndex = imageIndex;
            listViewItem.SubItems.Add(typeSymbol + FullPathFileName);
            listViewItem.SubItems.Add("");
            listViewItem.SubItems.Add("");
            listViewItem.SubItems.Add("");
            listViewItem.SubItems.Add("");
            listViewItem.SubItems.Add("");
            listViewItem.SubItems.Add("");
            AddToLocation++;
        }
        SaveWorshipList(preloadPowerpoint);
        // The live row's number moves with rows put in before it, as after a song is added (a137).
        UpdateOutputCurItemNo();
        return true;
    }

    private static bool ValidMediaExt(string InExt)
    {
        for (int i = 0; i < Gf.MediaFileExtensions.Count; i++)
        {
            if (string.Equals(InExt, Gf.MediaFileExtensions[i].Extension, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }
        return false;
    }

    private string DragDropItemType(DragEventArgs e)
    {
        int lastFormatIndex = e.Data.GetFormats().Length - 1;
        for (int i = 0; i <= lastFormatIndex; i++)
        {
            if (e.Data.GetFormats()[i].Equals("System.Windows.Forms.ListView+SelectedListViewItemCollection"))
            {
                if (DragListView == DragDropSource.WorshipList.ToString())
                {
                    return DragDropSource.WorshipList.ToString();
                }
                if (DragListView == DragDropSource.SongsList.ToString())
                {
                    return DragDropSource.SongsList.ToString();
                }
                if (DragListView == DragDropSource.InfoScreenList.ToString())
                {
                    return DragDropSource.InfoScreenList.ToString();
                }
                if (DragListView == DragDropSource.PowerpointList.ToString())
                {
                    return DragDropSource.PowerpointList.ToString();
                }
                if (DragListView == DragDropSource.MediaList.ToString())
                {
                    return DragDropSource.MediaList.ToString();
                }
                return "";
            }
            if (e.Data.GetFormats()[i].Equals(DataFormats.FileDrop))
            {
                return DataFormats.FileDrop;
            }
            if (e.Data.GetFormats()[i].Equals(DragDropSource.BiblePassage.ToString()))
            {
                return DragDropSource.BiblePassage.ToString();
            }
        }
        return "";
    }

    // Each list passes its own selected items. DragListView names the source only while the drag runs
    // (DoDragDrop returns when it ends), so a later drag from outside this form is never taken for it.
    private void SongsList_ItemDrag(object sender, ItemDragEventArgs e)
    {
        DragListView = DragDropSource.SongsList.ToString();
        try
        {
            DragAndDrop(SongsList, SongsList.SelectedItems);
        }
        finally
        {
            DragListView = "";
        }
    }

    private void WorshipList_ItemDrag(object sender, ItemDragEventArgs e)
    {
        DragListView = DragDropSource.WorshipList.ToString();
        worshipListDragLeftItsRows = false;
        try
        {
            DragAndDrop(WorshipListItems, WorshipListItems.SelectedItems);
        }
        finally
        {
            DragListView = "";
        }
    }

    /// <summary>
    /// A drag enters the worship list: no place is marked yet, and the drop effect is offered for the
    /// dragged data (list items, Bible passages and supported files, including .docx).
    /// </summary>
    /// <param name="sender">The worship list.</param>
    /// <param name="e">The drag data.</param>
    private void WorshipList_DragEnter(object sender, DragEventArgs e)
    {
        EndWorshipListDragWait();
        WorshipListInsertAt = -1;
        e.Effect = WorshipListDropEffect(e);
    }

    /// <summary>
    /// The drop effect the worship list offers for the dragged data, wherever it is dropped (Link for
    /// list items, Bible passages and supported files; None for anything else).
    /// </summary>
    private DragDropEffects WorshipListDropEffect(DragEventArgs e)
    {
        string dragType = DragDropItemType(e);
        if (dragType == DragDropSource.WorshipList.ToString())
        {
            return DragDropEffects.Link;
        }
        else if (dragType == DragDropSource.SongsList.ToString())
        {
            return DragDropEffects.Link;
        }
        else if (dragType == DragDropSource.InfoScreenList.ToString())
        {
            return DragDropEffects.Link;
        }
        else if (dragType == DragDropSource.PowerpointList.ToString())
        {
            return DragDropEffects.Link;
        }
        else if (dragType == DragDropSource.MediaList.ToString())
        {
            return DragDropEffects.Link;
        }
        else if (dragType == DataFormats.FileDrop)
        {
            bool allSupported = true;
            string[] files = (string[])e.Data.GetData(DataFormats.FileDrop);
            if (!Gf.SupportedImageFormat(files[0]))
            {
                for (int i = 0; i <= files.Length - 1; i++)
                {
                    string strExt = Path.GetExtension(files[i]).ToLower();
                    bool isPowerpoint = strExt is ".ppt" or ".pptx";
                    bool isDoc = strExt is ".doc" or ".docx";
                    bool isText = strExt == ".txt";
                    bool isInfo = strExt == ".esi";
                    bool isWorship = strExt is ".esw" or ".json";
                    bool isMedia = ValidMediaExt(strExt);
                    if ((!isPowerpoint && !isDoc && !isText && !isInfo && !isWorship && !isMedia) || (isPowerpoint && Gf.Show.Running))
                    {
                        allSupported = false;
                    }
                }
            }
            return (allSupported ? DragDropEffects.Link : DragDropEffects.None);
        }
        else if (dragType == DragDropSource.BiblePassage.ToString())
        {
            return DragDropEffects.Link;
        }
        return DragDropEffects.None;
    }

    /// <summary>
    /// Shows where the dragged items will go: a line at the gap, or a frame round the row a picture file
    /// becomes the background of. "No drop" and no mark for what cannot be taken; no mark either where a
    /// move leaves the order as it is. The mark only shows the place; the drop finds its own again.
    /// </summary>
    private void WorshipList_DragOver(object sender, DragEventArgs e)
    {
        e.Effect = (WorshipListDropPlace(e) < 0) ? DragDropEffects.None : WorshipListDropEffect(e);
        if (e.Effect == DragDropEffects.None)
        {
            EndWorshipListDragWait();
            WorshipListInsertAt = -1;
            return;
        }
        worshipListDrag = (new Point(e.X, e.Y), DragDropItemType(e) == DragDropSource.WorshipList.ToString(), IsPictureDrop(e));
        worshipListDragTimer.Start();
        ShowWorshipListDragPlace();
    }

    /// <summary>
    /// Scrolls the list when the pointer has rested on a row long enough, then marks the place of the drop.
    /// </summary>
    private void ShowWorshipListDragPlace()
    {
        (Point pointer, bool ownRows, bool picture) = worshipListDrag;
        int row = WorshipListDropIndex(pointer.X, pointer.Y);
        if (row >= 0 && row < WorshipListItems.Items.Count && !WorshipListItems.Items[row].Selected)
        {
            worshipListDragLeftItsRows = true;
        }
        long now = WorshipListDragClock();
        if (row != worshipListScrollRow || (ownRows && !worshipListDragLeftItsRows))
        {
            worshipListScrollRow = row;
            worshipListScrollSince = now;
        }
        else if (now - worshipListScrollSince >= WorshipListDragScrollMs)
        {
            worshipListScrollSince = now;
            if (ShowWorshipListNeighbours(row))
            {
                worshipListScrollRow = WorshipListDropIndex(pointer.X, pointer.Y);
            }
        }
        int dropAt = WorshipListDropPlace(pointer, picture);
        bool marked = picture
            ? dropAt >= 0 && dropAt < WorshipListItems.Items.Count
            : !ownRows || WorshipListMoveChangesOrder(pointer);
        WorshipListInsertAt = marked ? dropAt : -1;
        if (marked)
        {
            DrawWorshipListDropMark(wholeRow: picture);
        }
    }

    private void EndWorshipListDragWait()
    {
        worshipListDragTimer.Stop();
        worshipListScrollRow = -1;
    }

    /// <summary>
    /// Scrolls the rows above and below the given row into view (the last row itself, which can be cut off),
    /// so a drag reaches the whole list.
    /// </summary>
    /// <returns>True when the list scrolled: another row is under the pointer now.</returns>
    private bool ShowWorshipListNeighbours(int row)
    {
        int count = WorshipListItems.Items.Count;
        if (row < 0 || row >= count)
        {
            return false;
        }
        int top = WorshipListItems.Items[0].Bounds.Top;
        if (row > 0)
        {
            WorshipListItems.Items[row - 1].EnsureVisible();
        }
        WorshipListItems.Items[Math.Min(row + 1, count - 1)].EnsureVisible();
        if (WorshipListItems.Items[0].Bounds.Top == top)
        {
            return false;
        }
        // The scroll copied the pixels of the mark to another place.
        WorshipListItems.Invalidate();
        return true;
    }

    /// <summary>
    /// Draws the mark of the drag at WorshipListInsertAt over the list as it is on the screen (the list's
    /// own insertion mark does not exist in the details view). Drawn again at each DragOver and by the timer
    /// while the pointer rests, so a repaint of a row takes it away only for a moment.
    /// </summary>
    private void DrawWorshipListDropMark(bool wholeRow)
    {
        ListView list = WorshipListItems;
        int thickness = list.LogicalToDeviceUnits(3);
        int width = (list.Columns.Count > 0) ? list.Columns[0].Width : list.ClientSize.Width;
        int count = list.Items.Count;
        Rectangle mark;
        if (wholeRow)
        {
            Rectangle row = list.Items[WorshipListInsertAt].Bounds;
            mark = new Rectangle(0, row.Top, width, row.Height);
        }
        else
        {
            int y = (count == 0) ? 0
                : (WorshipListInsertAt < count) ? list.Items[WorshipListInsertAt].Bounds.Top
                : list.Items[count - 1].Bounds.Bottom;
            // Inside the list also where the rows fill its height.
            mark = new Rectangle(0, Math.Max(0, Math.Min(y, list.ClientSize.Height - thickness)), width, thickness);
        }
        // The rows under the old mark are painted before the new one is drawn.
        list.Update();
        using Graphics graphics = Graphics.FromHwnd(list.Handle);
        using SolidBrush brush = new(IsModernUiActive ? ModernUiPalette.PreviewAccent : SystemColors.WindowText);
        if (wholeRow)
        {
            graphics.ExcludeClip(Rectangle.Inflate(mark, -thickness, -thickness));
        }
        graphics.FillRectangle(brush, mark);
        worshipListDropMark = mark;
    }

    /// <summary>
    /// The gap nearest to the pointer, 0 to count. The same rule and the same test table as in Axicultus.
    /// </summary>
    /// <param name="rowUnderPointer">The row level with the pointer; negative below the last row or in an empty list.</param>
    internal static int InsertIndex(int rowUnderPointer, int count, double y, double rowTop, double rowHeight)
    {
        if (rowUnderPointer < 0)
        {
            return count;
        }
        return (y < rowTop + rowHeight / 2) ? rowUnderPointer : rowUnderPointer + 1;
    }

    /// <summary>
    /// Where a drop at the point of the event goes: the nearest gap (0 to Items.Count), or for a picture
    /// file, which becomes a background, the row itself (WorshipListDropIndex).
    /// </summary>
    private int WorshipListDropPlace(DragEventArgs e) => WorshipListDropPlace(new Point(e.X, e.Y), IsPictureDrop(e));

    private int WorshipListDropPlace(Point pointer, bool picture)
    {
        if (picture)
        {
            return WorshipListDropIndex(pointer.X, pointer.Y);
        }
        int count = WorshipListItems.Items.Count;
        int row = WorshipListRowBeside(pointer, out int y);
        if (row >= count)
        {
            return InsertIndex(-1, count, y, 0, 0);
        }
        Rectangle bounds = WorshipListItems.Items[row].Bounds;
        return InsertIndex(row, count, y, bounds.Top, bounds.Height);
    }

    /// <summary>
    /// The row level with the pointer; Items.Count below the last row or in an empty list. The border of the
    /// list and the space above the first row count as the row beside them. y: the pointer inside the list.
    /// </summary>
    private int WorshipListRowBeside(Point pointer, out int y)
    {
        Point point = WorshipListItems.PointToClient(pointer);
        y = Math.Max(0, Math.Min(point.Y, WorshipListItems.ClientSize.Height - 1));
        int row = WorshipListDropIndex(pointer.X, pointer.Y - point.Y + y);
        return (row < 0) ? WorshipListItems.TopItem?.Index ?? 0 : row;
    }

    private bool IsPictureDrop(DragEventArgs e)
    {
        return DragDropItemType(e) == DataFormats.FileDrop && Gf.SupportedImageFormat(((string[])e.Data.GetData(DataFormats.FileDrop))[0]);
    }

    /// <summary>
    /// The worship list row level with a point (screen coordinates); Items.Count when the point is below
    /// the last row or the list is empty; -1 anywhere else (no row can be told). Only the height counts: the
    /// list shows column 0 alone (the other columns are 0 wide), and GetItemAt finds no row to the right
    /// of it, so X is taken into column 0 first. With no header, -1 is left only for the list's own top
    /// border, above the first visible row.
    /// </summary>
    private int WorshipListDropIndex(int screenX, int screenY)
    {
        Point point = WorshipListItems.PointToClient(new Point(screenX, screenY));
        int columnWidth = (WorshipListItems.Columns.Count > 0) ? WorshipListItems.Columns[0].Width : WorshipListItems.ClientSize.Width;
        int x = Math.Max(0, Math.Min(point.X, columnWidth - 1));
        ListViewItem itemAt = WorshipListItems.GetItemAt(x, point.Y);
        if (itemAt != null)
        {
            return itemAt.Index;
        }
        int count = WorshipListItems.Items.Count;
        if (count == 0 || point.Y >= WorshipListItems.Items[count - 1].Bounds.Bottom)
        {
            return count;
        }
        return -1;
    }

    /// <summary>
    /// Whether dropping the selected rows at the pointer (screen coordinates) changes the order of the list. Never on
    /// one of these rows, nor below the last row when it is one of them and the pointer has been nowhere else:
    /// that can be a click taken for a drag, also when the rows are not next to each other.
    /// </summary>
    private bool WorshipListMoveChangesOrder(Point pointer)
    {
        int row = WorshipListRowBeside(pointer, out _);
        int count = WorshipListItems.Items.Count;
        bool onDraggedRow = (row < count) ? WorshipListItems.Items[row].Selected
            : count > 0 && WorshipListItems.Items[count - 1].Selected && !worshipListDragLeftItsRows;
        return !onDraggedRow && WorshipListMoveChangesOrder(WorshipListDropPlace(pointer, picture: false));
    }

    /// <summary>
    /// Whether moving the selected worship list rows before row InsertAt changes the order of the list.
    /// The result order is: the other rows before InsertAt, the selected rows (in list order), the other
    /// rows from InsertAt on - the same order the move in WorshipList_DragDrop produces.
    /// </summary>
    private bool WorshipListMoveChangesOrder(int InsertAt)
    {
        var before = new System.Collections.Generic.List<ListViewItem>();
        var moved = new System.Collections.Generic.List<ListViewItem>();
        var after = new System.Collections.Generic.List<ListViewItem>();
        for (int i = 0; i < WorshipListItems.Items.Count; i++)
        {
            ListViewItem item = WorshipListItems.Items[i];
            if (item.Selected)
            {
                moved.Add(item);
            }
            else if (i < InsertAt)
            {
                before.Add(item);
            }
            else
            {
                after.Add(item);
            }
        }
        if (moved.Count == 0)
        {
            return false;
        }
        before.AddRange(moved);
        before.AddRange(after);
        for (int i = 0; i < before.Count; i++)
        {
            if (!ReferenceEquals(before[i], WorshipListItems.Items[i]))
            {
                return true;
            }
        }
        return false;
    }

    private void WorshipList_DragDrop(object sender, DragEventArgs e)
    {
        EndWorshipListDragWait(); // first: reading the dragged data can fail
        // The place comes from the drop point, never from the gap DragOver marked last: DragOver may not
        // have run at all (a click the list control took for the start of a drag) or may be stale.
        int dropAt = WorshipListDropPlace(e);
        WorshipListInsertAt = -1;
        string dragType = DragDropItemType(e);
        // Asked once for every source, and only when the drop would change something (not for a click taken for a drag).
        // After a refusal nothing more than the mark of the drag goes: the closing calls below move the place of the show.
        bool changes = dropAt >= 0 && (dragType != DragDropSource.WorshipList.ToString() || WorshipListMoveChangesOrder(new Point(e.X, e.Y)));
        if (changes && !Licence.Allows(LicenceAction.EditLists))
        {
            ResetListViewBackgroundColour(WorshipListItems);
            return;
        }
        if (dragType == DragDropSource.WorshipList.ToString())
        {
            e.Effect = DragDropEffects.Link;
            // A drop on a dragged row, or one that leaves the order as it is (in a gap beside the dragged rows),
            // changes nothing and saves nothing; the row objects stay, so the output and preview marks stay too.
            if (changes)
            {
                MoveSelectedWorshipListRows(dropAt);
            }
        }
        // From the other lists, files and Bible passages: inserted in the gap nearest to the drop point
        // (at the end below the last row). Only a picture file can be without a place (dropAt -1).
        else if (dragType == DragDropSource.SongsList.ToString())
        {
            e.Effect = DragDropEffects.Copy;
            if (dropAt >= 0)
            {
                AddFromSongsList(dropAt);
            }
        }
        else if (dragType == DragDropSource.InfoScreenList.ToString())
        {
            e.Effect = DragDropEffects.Copy;
            if (dropAt >= 0)
            {
                AddFromInfoScreensList(dropAt);
            }
        }
        else if (dragType == DragDropSource.PowerpointList.ToString())
        {
            e.Effect = DragDropEffects.Copy;
            if (dropAt >= 0)
            {
                AddFromPowerpointList(dropAt);
            }
        }
        else if (dragType == DragDropSource.MediaList.ToString())
        {
            e.Effect = DragDropEffects.Copy;
            if (dropAt >= 0)
            {
                AddFromMediaFilesList(dropAt);
            }
        }
        else if (dragType == DataFormats.FileDrop)
        {
            string[] files = (string[])e.Data.GetData(DataFormats.FileDrop);
            if (Gf.SupportedImageFormat(files[0]))
            {
                // An image is not inserted: it becomes the background of the row it is dropped on (that
                // row alone: ApplyBackground writes the preview item's format into every selected row),
                // or, dropped below the last row, the default background (no row selected). Where no
                // place can be told nothing happens: the default background would change the output.
                if (dropAt >= WorshipListItems.Items.Count)
                {
                    WorshipList_UnselectAll();
                    ApplyBackground(files[0]);
                }
                else if (dropAt >= 0)
                {
                    SelectWorshipListItem(dropAt, 1);
                    ApplyBackground(files[0]);
                }
            }
            else if (dropAt >= 0)
            {
                int addedCount = 0;
                for (int i = 0; i <= files.Length - 1; i++)
                {
                    // A list file puts in as many rows as it holds; the next file goes after them.
                    int before = WorshipListItems.Items.Count;
                    AddExternalFileToWorshipList(files[i], dropAt + addedCount);
                    addedCount += WorshipListItems.Items.Count - before;
                }
                if (addedCount > 0)
                {
                    SelectWorshipListItem(dropAt, addedCount);
                }
            }
        }
        else if (dragType == DragDropSource.BiblePassage.ToString())
        {
            if (dropAt >= 0)
            {
                AddFromHolyBible(dropAt);
            }
        }
        ResetListViewBackgroundColour(WorshipListItems);
        WorshipListIndexChanged();
        UpdateOutputCurItemNo();
    }

    /// <summary>
    /// Moves the selected worship list rows before row InsertAt (an index of the list before the move;
    /// Items.Count for the end), keeps them selected and saves the list. All or nothing: when a copy of a
    /// row cannot be inserted, the copies already inserted are taken out again, the list and its
    /// selection stay as they were, nothing is saved and the operator is told.
    /// </summary>
    private void MoveSelectedWorshipListRows(int InsertAt)
    {
        if (!Licence.Allows(LicenceAction.EditLists)) return;
        int insertAt = InsertAt;
        int selectedCount = WorshipListItems.SelectedItems.Count;
        int selectedBefore = 0;
        for (int i = 0; i < insertAt; i++)
        {
            if (WorshipListItems.Items[i].Selected)
            {
                selectedBefore++;
            }
        }
        ListViewItem[] selectedRows = new ListViewItem[selectedCount];
        WorshipListItems.SelectedItems.CopyTo(selectedRows, 0);
        var inserted = new System.Collections.Generic.List<ListViewItem>();
        try
        {
            foreach (ListViewItem selectedItem in selectedRows)
            {
                ListViewItem copy = (ListViewItem)selectedItem.Clone();
                WorshipListItems.Items.Insert(insertAt + inserted.Count, copy);
                inserted.Add(copy);
            }
        }
        catch (Exception ex)
        {
            foreach (ListViewItem copy in inserted)
            {
                try
                {
                    WorshipListItems.Items.Remove(copy);
                }
                catch
                {
                }
            }
            WriteDebugLogThrottled("MoveSelectedWorshipListRows", ex);
            ReportErrorNotice(UiText.Get(nameof(FrmMain), "WorshipItemNotMoved"));
            return;
        }
        if (Array.IndexOf(selectedRows, _mediaPlayerItem) is >= 0 and var played) _mediaPlayerItem = inserted[played];
        if (Array.IndexOf(selectedRows, _previewRow.Row) is >= 0 and var chosen) _previewRow.Row = inserted[chosen];
        RemoveWorshipListSong(UpdateCurItemNo: false);
        insertAt -= selectedBefore;
        // Rows moved to the top (insertAt 0) are selected as well.
        for (int i = insertAt; i < selectedCount + insertAt && i < WorshipListItems.Items.Count; i++)
        {
            WorshipListItems.Items[i].Selected = true;
        }
        SaveWorshipList();
    }

    private void WorshipList_DragLeave(object sender, EventArgs e)
    {
        EndWorshipListDragWait();
        WorshipListInsertAt = -1;
        worshipListDragLeftItsRows = true;
    }

    private void PraiseBookItems_DragEnter(object sender, DragEventArgs e)
    {
        string dragType = DragDropItemType(e);
        if (dragType == "SongsList")
        {
            e.Effect = DragDropEffects.Link;
        }
        else
        {
            e.Effect = DragDropEffects.None;
        }
    }

    private void PraiseBookItems_DragDrop(object sender, DragEventArgs e)
    {
        string dragType = DragDropItemType(e);
        if (dragType == "SongsList")
        {
            e.Effect = DragDropEffects.Link;
            AddToPraiseBookList();
        }
    }

    /// <summary>
    /// Checks every worship list item (and an ad hoc output item) and fills Gf.WorshipSongs from them.
    /// </summary>
    /// <param name="ShowErrorMessage">Whether a problem is shown in a message box.</param>
    /// <returns>-1 when all items are valid; else the index of the first invalid item (1 when there are more PowerPoint files than permitted).</returns>
    private int ValidateWorshipListItems(bool ShowErrorMessage)
    {
        var checkedPowerPointExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        string typeSymbol = "";
        int powerpointCount = 0;

        using DbConnection connection = DbController.GetDbConnection(Gf.Paths.MainDbConnection);

        Gf.Show.AdHocItemPresent = ((Gf.OutputItem.Source != ItemSource.WorshipList) ? true : false);
        for (int i = 0; i <= WorshipListItems.Items.Count - ((!Gf.Show.AdHocItemPresent) ? 1 : 0); i++)
        {
            string title;
            string idString;
            string inString;
            int songIndex;
            if (Gf.Show.AdHocItemPresent && i == WorshipListItems.Items.Count)
            {
                title = Gf.OutputItem.InMainItemText;
                idString = Gf.OutputItem.InSubItemItem1Text;
                inString = Gf.OutputItem.Format.FormatString;
                songIndex = 0;
            }
            else
            {
                title = WorshipListItems.Items[i].Text;
                idString = WorshipListItems.Items[i].SubItems[1].Text;
                inString = WorshipListItems.Items[i].SubItems[2].Text;
                songIndex = i + 1;
            }
            Gf.WorshipSongs[songIndex].Text = songIndex == 0 ? null : gfFileHelpers.EntryText(WorshipListItems.Items[i]);
            typeSymbol = DataUtil.Left(idString, 1);
            string idValue = DataUtil.Right(idString, idString.Length - 1);
            if (typeSymbol == "D")
            {
                bool songFound = false;
                int folderNo = 0;
                try
                {
                    using DbCommand comm = DbController.CreateCommand(connection, "Select FolderNo From SONG Where SONGID=@id", ("@id", idValue));

                    object objValue = comm.ExecuteScalar();

                    if (objValue != null)
                    {
                        Gf.WorshipSongs[songIndex].IdString = idString;
                        Gf.WorshipSongs[songIndex].Type = "D";
                        Gf.WorshipSongs[songIndex].Title = Gf.RemoveMusicSym(title);
                        Gf.WorshipSongs[songIndex].Flag = " ";
                        Gf.WorshipSongs[songIndex].FormatString = DataUtil.Trim(inString);
                        folderNo = DataUtil.ObjToInt(objValue);
                        songFound = true;
                    }
                }
                catch
                {
                }
                if (!songFound)
                {
                    if (ShowErrorMessage)
                    {
                        MessageBox.Show(this, UiText.Format(nameof(FrmMain), "SongNotInDatabase", Gf.RemoveMusicSym(title)));
                    }
                    return i;
                }
                if (folderNo == 0)
                {
                    if (ShowErrorMessage)
                    {
                        MessageBox.Show(this, UiText.Format(nameof(FrmMain), "SongDeleted", Gf.RemoveMusicSym(title)));
                    }
                    return i;
                }
            }
            else if (typeSymbol == "P")
            {
                string powerpointPath = idValue;
                if (!File.Exists(powerpointPath))
                {
                    if (ShowErrorMessage)
                    {
                        MessageBox.Show(this, UiText.Format(nameof(FrmMain), "PowerPointFileMissing", Gf.RemoveMusicSym(title)));
                    }
                    return i;
                }
                if (checkedPowerPointExtensions.Add(Path.GetExtension(powerpointPath)) && !Gf.HasAssociatedExecutable(powerpointPath))
                {
                    if (ShowErrorMessage)
                        MessageBox.Show(this, UiText.Format(nameof(FrmMain), "NoPowerPointApp", Gf.RemoveMusicSym(title)));
                    return i;
                }
                powerpointCount++;
                Gf.WorshipSongs[songIndex].IdString = "P" + powerpointPath;
                Gf.WorshipSongs[songIndex].Type = "P";
                Gf.WorshipSongs[songIndex].Title = Gf.RemoveMusicSym(title);
                Gf.WorshipSongs[songIndex].Flag = " ";
                Gf.WorshipSongs[songIndex].FormatString = "";
            }
            else if (typeSymbol == "B")
            {
                Gf.WorshipSongs[songIndex].IdString = idString;
                Gf.WorshipSongs[songIndex].Type = "B";
                Gf.WorshipSongs[songIndex].Title = title;
                Gf.WorshipSongs[songIndex].Flag = " ";
                Gf.WorshipSongs[songIndex].FormatString = DataUtil.Trim(inString);
            }
            else if (typeSymbol == "T")
            {
                Gf.WorshipSongs[songIndex].IdString = idString;
                Gf.WorshipSongs[songIndex].Type = "T";
                Gf.WorshipSongs[songIndex].Title = title;
                Gf.WorshipSongs[songIndex].Flag = " ";
                Gf.WorshipSongs[songIndex].FormatString = DataUtil.Trim(inString);
            }
            else if (typeSymbol == "I")
            {
                Gf.WorshipSongs[songIndex].IdString = idString;
                Gf.WorshipSongs[songIndex].Type = "I";
                Gf.WorshipSongs[songIndex].Title = title;
                Gf.WorshipSongs[songIndex].Flag = " ";
                Gf.WorshipSongs[songIndex].FormatString = DataUtil.Trim(inString);
            }
            else if (typeSymbol == "W")
            {
                Gf.WorshipSongs[songIndex].IdString = idString;
                Gf.WorshipSongs[songIndex].Type = "W";
                Gf.WorshipSongs[songIndex].Title = title;
                Gf.WorshipSongs[songIndex].Flag = " ";
                Gf.WorshipSongs[songIndex].FormatString = DataUtil.Trim(inString);
            }
            else if (typeSymbol == "M")
            {
                Gf.WorshipSongs[songIndex].IdString = idString;
                Gf.WorshipSongs[songIndex].Type = "M";
                Gf.WorshipSongs[songIndex].Title = title;
                Gf.WorshipSongs[songIndex].Flag = " ";
                Gf.WorshipSongs[songIndex].FormatString = DataUtil.Trim(inString);
            }
        }

        Gf.TotalWorshipListItems = WorshipListItems.Items.Count;
        if (powerpointCount > Gf.Lists.PowerpointMaxFiles)
        {
            string maxFilesMessage = UiText.Format(nameof(FrmMain), "TooManyPowerPoints", powerpointCount, Gf.Lists.PowerpointMaxFiles);
            if (ShowErrorMessage)
            {
                MessageBox.Show(this, maxFilesMessage);
            }
            else if (Gf.FirstPowerpointMaxFilesReport())
            {
                // During a show: a box would block the operator (and hide behind the show window in single
                // monitor mode). Once per show.
                WriteDebugLog("ValidateWorshipListItems: " + maxFilesMessage);
                ReportErrorNotice(maxFilesMessage);
            }
            return 1;
        }

        return -1;
    }

    private void Menu_WorshipLists_Click(object sender, EventArgs e)
    {
        WorshipListsManage();
    }

    private void WorshipListsManage()
    {
        string newListFormat = LoadWorshipList(2, Gf.Paths.WorshipTemplatesDir + "Default.est");
        if (newListFormat == "")
        {
            newListFormat = " ";
        }
        string sessionFile = Gf.Paths.WorshipDir + Gf.OpenLists.WorshipList + ".json";
        bool sessionFileExisted = File.Exists(sessionFile);
        using FrmManageItemLists frmManageItemLists = new(newListFormat);
        frmManageItemLists.ShowDialog();
        if (frmManageItemLists.PraiseBooksListChanged)
        {
            string curPraiseBook = Gf.OpenLists.PraiseBook;
            PopulatePraiseBooksList();
            Gf.OpenLists.PraiseBook = curPraiseBook;
        }
        if (Gf.OpenLists.WorshipList != SessionList.Text)
        {
            WriteCurSession();
            PopulateWorshipList();
            LoadWorshipList(0);
            SessionList.Text = Gf.OpenLists.WorshipList;
        }
        else if (frmManageItemLists.WorshipListsChanged)
        {
            PopulateWorshipList();
            if (SessionListWasRestored(sessionFileExisted, File.Exists(sessionFile)))
            {
                LoadWorshipList(0);
            }
        }
    }

    /// <summary>
    /// The current session had no file when the list manager opened (it was cleared: its file is in Trash, the
    /// list on screen is empty) and has one now: a list was restored from Trash under the session's name. That
    /// list is shown; otherwise the next change would save the cleared list over it.
    /// </summary>
    internal static bool SessionListWasRestored(bool fileExistedBefore, bool fileExistsNow)
        => !fileExistedBefore && fileExistsNow;

    private void Menu_PraiseBooks_Click(object sender, EventArgs e)
    {
        PraiseBooksManage();
    }

    private void PraiseBooksManage()
    {
        Gf.OpenLists.PraiseBook = PraiseBook.Text;
        using FrmManageItemLists frmManageItemLists = new();
        frmManageItemLists.ShowDialog();
        if (frmManageItemLists.WorshipListsChanged)
        {
            string curSession = Gf.OpenLists.WorshipList;
            PopulateWorshipList();
            Gf.OpenLists.WorshipList = curSession;
        }
        if (Gf.OpenLists.PraiseBook != PraiseBook.Text)
        {
            WriteCurPraiseBook();
            PopulatePraiseBooksList();
            LoadPraiseBook(0);
            PraiseBook.Text = Gf.OpenLists.PraiseBook;
        }
        else if (frmManageItemLists.PraiseBooksListChanged)
        {
            PopulatePraiseBooksList();
        }
    }

    private void CMenuWorship_SelectAll_Click(object sender, EventArgs e)
    {
        WorshipList_SelectAll();
    }

    private void CMenuWorship_UnselectAll_Click(object sender, EventArgs e)
    {
        WorshipList_UnselectAll();
    }

    private void CMenuWorship_Clear_Click(object sender, EventArgs e)
    {
        if (!Licence.Allows(LicenceAction.EditLists)) return;
        if (WorshipListItems.Items.Count == 0)
        {
            MessageBox.Show(UiText.Get(nameof(FrmMain), "WorshipListAlreadyEmpty"));
            return;
        }

        string currentSession = Gf.OpenLists.WorshipList;
        if (string.IsNullOrEmpty(currentSession))
        {
            MessageBox.Show(UiText.Get(nameof(FrmMain), "NoWorshipListLoaded"));
            return;
        }

        DialogResult result = MessageBox.Show(
            UiText.Format(nameof(FrmMain), "ClearWorshipListConfirm", currentSession),
            UiText.Get(nameof(FrmMain), "ClearWorshipListTitle"),
            MessageBoxButtons.YesNo,
            MessageBoxIcon.Question);

        if (result == DialogResult.Yes)
        {
            try
            {
                string sourceFile = Gf.Paths.WorshipDir + currentSession + ".json";
                string trashDir = Gf.Paths.WorshipDir + "Trash\\";

                if (!Directory.Exists(trashDir))
                {
                    Directory.CreateDirectory(trashDir);
                }

                string destFile = trashDir + currentSession + ".json";

                if (File.Exists(destFile))
                {
                    string timestamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
                    destFile = trashDir + currentSession + "_" + timestamp + ".json";
                }

                if (File.Exists(sourceFile))
                {
                    File.Move(sourceFile, destFile);
                }

                WorshipListItems.Items.Clear();
                WorshipListIndexChanged();
            }
            catch (Exception ex)
            {
                MessageBox.Show(UiText.Format(nameof(FrmMain), "MoveToTrashFailed", ex.Message), UiText.Get(nameof(FrmMain), "ErrorTitle"), MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }
    }

    private void CMenuWorship_Edit_Click(object sender, EventArgs e)
    {
        Edit_WorshipListSong();
    }

    private void Edit_WorshipListSong()
    {
        if (WorshipListItems.Items.Count == 0)
        {
            return;
        }
        if (WorshipListItems.SelectedItems.Count != 1)
        {
            MessageBox.Show(UiText.Get(nameof(FrmMain), "SelectOneWorshipItemToEdit"));
            return;
        }
        string OutString = "Worship List";
        int selectedIndex = Gf.GetSelectedIndex(WorshipListItems, ref OutString);
        if (selectedIndex < 0)
        {
            return;
        }
        string idString = WorshipListItems.Items[selectedIndex].SubItems[1].Text;
        if (DataUtil.Left(idString, 1) == "B")
        {
            if (!Licence.Allows(LicenceAction.EditLists)) return; // (written into the row; a media row is asked for in UseCorrectEditor)
            string InTitle = WorshipListItems.Items[selectedIndex].SubItems[0].Text;
            string editedIdString = Edit_Item(idString, ref InTitle);
            WorshipListItems.Items[selectedIndex].SubItems[0].Text = InTitle;
            if (editedIdString != "")
            {
                WorshipListItems.Items[selectedIndex].SubItems[1].Text = editedIdString;
                WorshipListIndexChanged();
            }
        }
        else
        {
            Edit_Item(idString);
        }
    }

    private void CMenuWorship_AddUsages_Click(object sender, EventArgs e)
    {
        AddToUsages();
    }

    private void CMenuPraiseB_SelectAll_Click(object sender, EventArgs e)
    {
        PraiseBookList_SelectAll();
    }

    private void CMenuPraiseB_UnselectAll_Click(object sender, EventArgs e)
    {
        PraiseBookList_UnselectAll();
    }

    private void CMenuPraiseB_Clear_Click(object sender, EventArgs e)
    {
        PraiseBookItems.Items.Clear();
        PraiseBookListIndexChanged();
        SavePraiseBook();
    }

    private void CMenuPraiseB_Edit_Click(object sender, EventArgs e)
    {
        Edit_PraiseBookSong();
    }

    private void Menu_AddToUsages_Click(object sender, EventArgs e)
    {
        AddToUsages();
    }

    private void Menu_ViewUsages_Click(object sender, EventArgs e)
    {
        using FrmUsages frmUsages = new();
        frmUsages.ShowDialog();
    }

    private void AddToUsages()
    {
        if (WorshipListItems.Items.Count == 0)
        {
            MessageBox.Show(UiText.Get(nameof(FrmMain), "WorshipListNoItems"));
            return;
        }
        int addedCount = 0;
        bool insertAttempted = false;
        int itemNo = 0;
        if (!Gf.ValidateDB(DatabaseType.Usages))
        {
            return;
        }
        try
        {
            using DbConnection connection = DbController.GetDbConnection(Gf.Paths.UsageDbConnection);
           string sql = "";
            for (int i = 0; i < WorshipListItems.Items.Count; i++)
            {
                if (DataUtil.Left(WorshipListItems.Items[i].SubItems[1].Text, 1) == "D")
                {
                    itemNo = i + 1;
                    sql = "Insert into [USAGE] (WORSHIP_DATE,WORSHIP_LIST,SONG_TITLE,SONG_NUMBER,SONG_ID,ADMIN_1,ADMIN_2) Values (?,?,?,?,?,?,?)";
                    using DbCommand command = new(sql, connection);
                    insertAttempted = true;
                    command.CommandText = sql;
                    command.Parameters.AddWithValue("@WORSHIP_DATE", DateTime.Now.Date);
                    command.Parameters.AddWithValue("@WORSHIP_LIST", DataUtil.Left(SessionList.Text, 50));
                    command.Parameters.AddWithValue("@SONG_TITLE", Gf.RemoveMusicSym(DataUtil.Left(WorshipListItems.Items[i].SubItems[0].Text, 100)));
                    command.Parameters.AddWithValue("@SONG_NUMBER", DataUtil.StringToInt(WorshipListItems.Items[i].SubItems[3].Text));
                    command.Parameters.AddWithValue("@SONG_ID", DataUtil.Mid(WorshipListItems.Items[i].SubItems[1].Text, 2));
                    command.Parameters.AddWithValue("@ADMIN_1", DataUtil.Left(WorshipListItems.Items[i].SubItems[4].Text, 50));
                    command.Parameters.AddWithValue("@ADMIN_2", DataUtil.Left(WorshipListItems.Items[i].SubItems[5].Text, 50));
                    command.ExecuteNonQuery();
                    addedCount++;
                }
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine(ex.Message);
            Console.WriteLine(ex.ToString());

            insertAttempted = true;
            if (itemNo < 1)
            {
                MessageBox.Show(UiText.Get(nameof(FrmMain), "UsagesWriteFailed"));
            }
            else
            {
                MessageBox.Show(UiText.Format(nameof(FrmMain), "UsageItemWriteFailed", itemNo));
            }
        }
        switch (addedCount)
        {
            case 0:
                if (!insertAttempted)
                {
                    MessageBox.Show(UiText.Get(nameof(FrmMain), "NoDatabaseItemsOnList"));
                }
                break;
            case 1:
                MessageBox.Show(UiText.Format(nameof(FrmMain), "UsageAddedOne", addedCount));
                break;
            default:
                MessageBox.Show(UiText.Format(nameof(FrmMain), "UsageAddedMany", addedCount));
                break;
        }
    }

    private int ValidatePraiseBookItems()
    {
        Gf.DocumentSongs.Clear();
        for (int i = 0; i < PraiseBookItems.Items.Count; i++)
        {
            Gf.DocumentSongs[i + 1].IdString = PraiseBookItems.Items[i].SubItems[3].Text;
            Gf.DocumentSongs[i + 1].Type = "D";
            Gf.DocumentSongs[i + 1].Title = Gf.RemoveMusicSym(DataUtil.Trim(PraiseBookItems.Items[i].SubItems[2].Text));
            Gf.DocumentSongs[i + 1].IndexGroup = PraiseBookItems.Items[i].SubItems[4].Text;
            Gf.DocumentSongs[i + 1].NumberAndInfo = (Gf.Lists.UseSongNumbers ? PraiseBookItems.Items[i].SubItems[5].Text : "") + '>';
        }
        return -1;
    }
}
