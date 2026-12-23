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

// Info screens, PowerPoint files, media files and images: their folders, lists, previews and file operations.
public partial class FrmMain
{
    private void BuildPreviewScreenHandler()
    {
        PreviewScreen.DoubleClick += PreviewScreen_DoubleClick;
    }

    /// <summary>The worship-order row the preview item came from, if it still holds it (its id): the row it was loaded from
    /// (CurItemNo), else the selected row; -1 when neither does.</summary>
    internal static int PreviewOrderRow(IReadOnlyList<string> rowIds, int curItemNo, int selected, string id)
    {
        foreach (int row in new[] { curItemNo - 1, selected })
            if (row >= 0 && row < rowIds.Count && rowIds[row] == id) return row;
        return -1;
    }

    private void PreviewScreen_DoubleClick(object sender, EventArgs e)
    {
        if (Gf.PreviewItem.Type == "D")
        {
            string inIDString = "D" + Gf.PreviewItem.ItemID;
            Edit_Item(inIDString);
        }
        else if (Gf.PreviewItem.Type == "P")
        {
            string inIDString = "P" + Gf.PreviewItem.Path;
            Edit_Item(inIDString);
        }
        else if (Gf.PreviewItem.Type == "B")
        {
            // A passage of the Bible tab is written nowhere; one of the service order into its row.
            if (Gf.PreviewItem.Source == ItemSource.WorshipList && !Licence.Allows(LicenceAction.EditLists)) return;
            string inIDString = "B" + Gf.PreviewItem.ItemID;
            string editedIdString = Edit_Item(inIDString, ref Gf.PreviewItem.Title);
            if (editedIdString != "")
            {
                if (Gf.PreviewItem.Source == ItemSource.HolyBible)
                {
                    HB_CurSelectedPassages = DataUtil.Right(editedIdString, editedIdString.Length - 1);
                    HB_CurSelectedTitle = Gf.PreviewItem.Title;
                    HB_SelectedPassagesChanged(HB_CurSelectedPassages, ref HB_CurSelectedTitle);
                }
                else if (Gf.PreviewItem.Source == ItemSource.WorshipList)
                {
                    // The passage's own row (the edit button works whatever row is selected, a073 D4), selected for the reload.
                    var rows = WorshipListItems.Items;
                    int row = PreviewOrderRow([.. rows.Cast<ListViewItem>().Select(r => r.SubItems[1].Text)], Gf.PreviewItem.CurItemNo, Gf.GetSelectedIndex(WorshipListItems), inIDString);
                    if (row < 0) return; // the row is gone (moved or removed meanwhile): nothing to write back
                    rows[row].SubItems[0].Text = Gf.PreviewItem.Title;
                    rows[row].SubItems[1].Text = editedIdString;
                    if (!rows[row].Selected)
                    {
                        WorshipListItems.SelectedItems.Clear();
                        rows[row].Selected = true;
                    }
                    WorshipListIndexChanged();
                }
            }
        }
        else if (Gf.PreviewItem.Type == "T")
        {
            string inIDString = "T" + Gf.PreviewItem.Path;
            Edit_Item(inIDString);
        }
        else if (Gf.PreviewItem.Type == "W")
        {
            string inIDString = "W" + Gf.PreviewItem.Path;
            Edit_Item(inIDString);
        }
        else if (Gf.PreviewItem.Type == "I")
        {
            string inIDString = "I" + Gf.PreviewItem.Path;
            Edit_Item(inIDString);
        }
        else if (Gf.PreviewItem.Type == "M")
        {
            string inIDString = "M" + Gf.PreviewItem.Path;
            Edit_Item(inIDString);
        }
    }

    private void ThumbImage_MouseUp(object sender, MouseEventArgs e)
    {
        Control control = (Control)sender;
        ThumbImageClicked = Convert.ToInt32(control.Tag);
        if (e.Button == MouseButtons.Right)
        {
            Point position = control.PointToClient(Cursor.Position);
            CMenuImages.Show(control, position);
        }
    }

    private void ThumbImage_MouseDoubleClick(object sender, EventArgs e)
    {
        if (sender is ImageCanvas { Tag: int index })
            ApplyBackground(index, 2);
    }

    private void ExternalFilesPP_DoubleClick(object sender, EventArgs e)
    {
        AddFromPowerpointList();
    }

    private void ExternalFilesPP_MouseUp(object sender, MouseEventArgs e)
    {
        Control control = (Control)sender;
        ThumbImageClicked = Convert.ToInt32(control.Tag);
        if (e.Button == MouseButtons.Left)
        {
            Gf.PreviewItem.Source = ItemSource.ExternalFilePowerpoint;
            string itemIdString = PowerpointCurPreview = "P" + ExternalPPImagename[ThumbImageClicked];
            string InTitle = Path.GetFileNameWithoutExtension(ExternalPPImagename[ThumbImageClicked]);
            Gf.PreviewItem.InMainItemText = InTitle;
            Gf.PreviewItem.InSubItemItem1Text = itemIdString;
            Gf.PreviewItem.CurItemNo = 0;
            LoadItem(Gf.PreviewItem, itemIdString, "", 1, ref InTitle, ScrollToCaret: false);
            LoadExternalPowerpointThumbImages(ThumbImageClicked + 1);
            UpdateDisplayPanelFields();
        }
        else if (e.Button != MouseButtons.Right)
        {
        }
    }

    private void ImagesFolder_SelectedIndexChanged(object sender, EventArgs e)
    {
        ShowPicturesFolderThumbs();
    }

    private void DisplayPreviewPowerPointThumbnails(int selectedSlide)
    {
        if (Gf.PreviewItem.Type == "P")
            DisplayPowerPointThumbnails(flowLayoutPreviewPowerPoint, Gf.PreviewItem.TotalSlides, Gf.PreviewSlideImages.FullPath, selectedSlide);
    }

    private void MakePowerpointPreviewVisible(SongSettings InItem, bool MakeVisible)
    {
        if (InItem.OutputStyleScreen)
        {
            flowLayoutOutputPowerPoint.Visible = MakeVisible;
        }
        else
        {
            flowLayoutPreviewPowerPoint.Visible = MakeVisible;
        }
    }

    private void ShowDualMonitorPP_Preview(SongSettings InItem)
    {
        if (InItem.TotalSlides != 0)
        {
            try
            {
                int slideNo = (InItem.CurSlide < 0) ? InItem.TotalSlides : InItem.CurSlide;
                InItem.Format.BackgroundPicture = (InItem.OutputStyleScreen ? Gf.OutputSlideImages.FullPath : Gf.PreviewSlideImages.FullPath) + slideNo + ".jpg";
                InItem.UseDefaultFormat = false;
                InItem.Format.BackgroundMode = ImageMode.BestFit;
                Gf.DrawText(InItem, ref PreviewScreen, ref OutputScreen, InItem.LyricsAndNotationsList);
                if (InItem.OutputStyleScreen)
                {
                    Gf.SetShowBackground(InItem, ref OutputScreen);
                }
                else
                {
                    Gf.SetShowBackground(InItem, ref PreviewScreen);
                }
                Gf.DrawText(InItem, ref PreviewScreen, ref OutputScreen, InItem.LyricsAndNotationsList);
            }
            catch
            {
            }
        }
    }

    private void DisplayOutputPowerPointThumbnails(int selectedSlide)
    {
        if (Gf.OutputItem.Type == "P")
        {
            DisplayPowerPointThumbnails(flowLayoutOutputPowerPoint, Gf.OutputItem.TotalSlides, Gf.OutputSlideImages.FullPath, selectedSlide);
            RefreshLiveIndicators();
        }
    }

    private void MakePowerpointOutputVisible(SongSettings InItem, bool MakeVisible)
    {
        if (InItem.OutputStyleScreen)
        {
            flowLayoutOutputPowerPoint.Visible = MakeVisible;
        }
        else
        {
            flowLayoutPreviewPowerPoint.Visible = MakeVisible;
        }
    }

    private void ShowDualMonitorPP_Output(SongSettings InItem)
    {
        if (InItem.TotalSlides != 0)
        {
            try
            {
                InItem.UseDefaultFormat = false;
                Gf.DrawText(InItem, ref OutputScreen, ref OutputScreen, InItem.LyricsAndNotationsList);
                Gf.SetShowBackground(InItem, ref OutputScreen);
                Gf.DrawText(InItem, ref OutputScreen, ref OutputScreen, InItem.LyricsAndNotationsList);
            }
            catch
            {
            }
        }
    }

    private void InfoScreenList_ItemDrag(object sender, ItemDragEventArgs e)
    {
        DragListView = DragDropSource.InfoScreenList.ToString();
        try
        {
            InfoScreenList.DoDragDrop(InfoScreenList.SelectedItems, DragDropEffects.Link);
        }
        finally
        {
            DragListView = "";
        }
    }

    private void PowerpointList_ItemDrag(object sender, ItemDragEventArgs e)
    {
        DragListView = DragDropSource.PowerpointList.ToString();
        try
        {
            PowerpointList.DoDragDrop(PowerpointList.SelectedItems, DragDropEffects.Link);
        }
        finally
        {
            DragListView = "";
        }
    }

    private void MediaList_ItemDrag(object sender, ItemDragEventArgs e)
    {
        DragListView = DragDropSource.MediaList.ToString();
        try
        {
            MediaList.DoDragDrop(MediaList.SelectedItems, DragDropEffects.Link);
        }
        finally
        {
            DragListView = "";
        }
    }

    private void HighlightCopyMoveExternalItems(ListView InListView, int SelectedFolderIndex, HashSet<string> fileKeys, string InFileSymbol)
    {
        if (fileKeys.Count == 0)
        {
            return;
        }
        if (InFileSymbol == "I")
        {
            tabControlSource.SelectedIndex = GetTabIndex(tabControlSource, "tabFiles");
            InfoScreenFolder.SelectedIndex = SelectedFolderIndex;
            ShowInfoScreenFolderContents();
        }
        else if (InFileSymbol == "P")
        {
            tabControlSource.SelectedIndex = GetTabIndex(tabControlSource, "tabPowerpoint");
            Gf.Lists.PowerpointListingStyle = 0;
            SetPowerpointListingButton();
            PowerpointFolder.SelectedIndex = SelectedFolderIndex;
            ShowPowerpointFolderContents(ShowThumbs: false);
        }
        SelectTransferredItems(InListView, fileKeys.Contains);
        if (InFileSymbol == "I")
        {
            InfoScreenListIndexChanged();
        }
        else
        {
            PowerpointListIndexChanged();
        }
    }

    private void InfoScreen_EditBtns_Click(object sender, EventArgs e)
    {
        ToolStripButton toolStripButton = (ToolStripButton)sender;
        string name = toolStripButton.Name;
        if (name == "InfoScreen_New")
        {
            EF_New_Clicked();
        }
        else if (name == "InfoScreen_Edit")
        {
            EF_Edit_Clicked();
        }
        else if (name == "InfoScreen_Copy")
        {
            EF_Copy_Clicked();
        }
        else if (name == "InfoScreen_Move")
        {
            EF_Move_Clicked();
        }
        else if (name == "InfoScreen_Delete")
        {
            EF_Delete_Clicked();
        }
    }

    private void Powerpoint_EditBtns_Click(object sender, EventArgs e)
    {
        ToolStripButton toolStripButton = (ToolStripButton)sender;
        string name = toolStripButton.Name;
        if (name == "Powerpoint_Edit")
        {
            PP_Edit_Clicked();
        }
        else if (name == "Powerpoint_Copy")
        {
            PP_Copy_Clicked();
        }
        else if (name == "Powerpoint_Move")
        {
            PP_Move_Clicked();
        }
        else if (name == "Powerpoint_Delete")
        {
            PP_Delete_Clicked();
        }
    }

    private void CMenuImages_AddItem_Click(object sender, EventArgs e)
    {
        ApplyBackground(ThumbImageClicked, 1);
    }

    private void CMenuImages_AddDefault_Click(object sender, EventArgs e)
    {
        ApplyBackground(ThumbImageClicked, 0);
    }

    private void CMenuImages_Refresh_Click(object sender, EventArgs e)
    {
        BuildPicturesFolderList();
    }

    private void CMenuImages_Opening(object sender, CancelEventArgs e)
    {
        CMenuImages_AddItem.Enabled = ((Gf.PreviewItem.ItemID != "") ? true : false);
    }

    private void ShowInfoScreen(string TitleString)
    {
        if (Application.OpenForms.OfType<FrmInfoScreen>().FirstOrDefault() is { } open)
        {
            open.Request(TitleString);
            return;
        }
        FrmInfoScreen frmInfoScreen = new(TitleString);
        frmInfoScreen.ItemChanged += OnInfoScreenItemChanged;
        frmInfoScreen.Show();
    }

    private void OnInfoScreenItemChanged(string fileName, bool saved)
    {
        AddToEditHistory("I" + fileName);
        if (!saved)
        {
            return;
        }
        if (Gf.PreviewItem.Source == ItemSource.WorshipList && Gf.PreviewItem.ItemID == fileName)
        {
            WorshipListIndexChanged();
        }
        else
        {
            if (!IsSelectedTab(tabControlSource, "tabFiles"))
            {
                tabControlSource.SelectedIndex = GetTabIndex(tabControlSource, "tabFiles");
            }
            HighlightNewInfoScreenItem(fileName);
        }
    }

    private void HighlightNewInfoScreenItem(string fileName)
    {
        BuildInfoScreenFolderList();
        int groupIndex = -1;
        string folderPath = Path.GetDirectoryName(fileName) + "\\";
        for (int i = 0; i < Gf.InfoScreenGroups.Count; i++)
        {
            if (folderPath == Gf.InfoScreenGroups[i].Path)
            {
                groupIndex = i;
                i = Gf.InfoScreenGroups.Count;
            }
        }
        if (groupIndex >= 0)
        {
            InfoScreenFolder.SelectedIndex = groupIndex;
            string displayNameOnly = Gf.GetDisplayNameOnly(ref fileName, UpdateByRef: false);
            try
            {
                for (int i = 0; i < InfoScreenList.Items.Count; i++)
                {
                    if (InfoScreenList.Items[i].SubItems[0].Text == displayNameOnly)
                    {
                        InfoScreenList.Items[i].Selected = true;
                        InfoScreenListIndexChanged();
                        InfoScreenList.EnsureVisible(i);
                        i = InfoScreenList.Items.Count;
                    }
                }
            }
            catch
            {
            }
        }
    }

    private void InfoScreenFolder_SelectedIndexChanged(object sender, EventArgs e)
    {
        ShowInfoScreenFolderContents();
    }

    private void ShowInfoScreenFolderContents()
    {
        if (InfoScreenFolder.Items.Count > 0)
        {
            Cursor = Cursors.WaitCursor;
            ListBox listBox = new();
            listBox.Items.Clear();
            listBox.Sorted = false;
            ListViewItem listViewItem = new();
            try
            {
                string path = Gf.InfoScreenGroups[InfoScreenFolder.SelectedIndex].Path;
                string[] files = Directory.GetFiles(path, "*.esi");
                string[] esiFiles = files;
                foreach (string filePath in esiFiles)
                {
                    if (filePath != "")
                    {
                        listBox.Items.Add(filePath);
                    }
                }
            }
            catch
            {
            }
            listBox.Sorted = true;
            InfoScreenList.Items.Clear();
            string fileName = "";
            for (int j = 0; j < listBox.Items.Count; j++)
            {
                fileName = listBox.Items[j].ToString();
                listViewItem = InfoScreenList.Items.Add(Gf.GetDisplayNameOnly(ref fileName, UpdateByRef: false, KeepExt: false));
                listViewItem.SubItems.Add("I" + listBox.Items[j]);
            }
            SetInfoScreenListColWidth();
            listBox.Dispose();
            Cursor = Cursors.Default;
        }
    }

    private void InfoScreenList_KeyUp(object sender, KeyEventArgs e)
    {
        if (e.Control && e.KeyCode == Keys.A)
        {
            ListViewSelectItems(InfoScreenList, SelectAll: true);
        }
        else if (IsCopyKey(e))
        {
            EF_Copy_Clicked();
        }
        else if (e.KeyCode == Keys.Delete)
        {
            EF_Delete_Clicked();
            InfoScreenList.Focus();
        }
        else
        {
            InfoScreenListIndexChanged(1, ScrollToCaret: false);
            InfoScreenList.Focus();
        }
    }

    private void InfoScreenList_MouseDoubleClick(object sender, MouseEventArgs e)
    {
        if (Gf.OpenLists.Mode == UsageMode.Worship && Gf.GetSelectedIndex(InfoScreenList) >= 0)
        {
            AddToWorshipList();
        }
    }

    private void InfoScreenList_MouseUp(object sender, MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left)
        {
            InfoScreenListIndexChanged();
        }
        else if (e.Button == MouseButtons.Right)
        {
            ListViewItem itemAt = InfoScreenList.GetItemAt(e.X, e.Y);
            string OutString = "";
            if (itemAt != null)
            {
                itemAt.Selected = true;
                InfoScreenListIndexChanged();
            }
            Gf.GetSelectedIndex(InfoScreenList, ref OutString);
        }
        InfoScreenList.Focus();
    }

    private void InfoScreenListIndexChanged()
    {
        InfoScreenListIndexChanged(1);
    }

    private void InfoScreenListIndexChanged(int StartingSlide)
    {
        InfoScreenListIndexChanged(StartingSlide, ScrollToCaret: true);
    }

    private void InfoScreenListIndexChanged(int StartingSlide, bool ScrollToCaret)
    {
        int selectedIndex = Gf.GetSelectedIndex(InfoScreenList);
        if (selectedIndex >= 0)
        {
            Gf.PreviewItem.Source = ItemSource.ExternalFileInfoScreen;
            string idString = InfoScreenList.Items[selectedIndex].SubItems[1].Text;
            string InTitle = InfoScreenList.Items[selectedIndex].SubItems[0].Text;
            Gf.PreviewItem.InMainItemText = InTitle;
            Gf.PreviewItem.InSubItemItem1Text = idString;
            Gf.PreviewItem.CurItemNo = 0;
            LoadItem(Gf.PreviewItem, idString, "", StartingSlide, ref InTitle, ScrollToCaret);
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
            DisplayLyrics(Gf.PreviewItem, 0, ScrollToCaret: true);
            UpdateDisplayPanelFields();
        }
    }

    private void InfoScreen_OpenFolder_Click(object sender, EventArgs e)
    {
        string folderPath = Gf.InfoScreenGroups[InfoScreenFolder.SelectedIndex].Path;
        if (Gf.ValidateDir(folderPath, CreateDir: true))
        {
            Gf.RunProcess(folderPath);
        }
    }

    private void EF_New_Clicked()
    {
        ShowInfoScreen("");
    }

    private void EF_Edit_Clicked()
    {
        if (InfoScreenList.Items.Count > 0)
        {
            if (InfoScreenList.SelectedItems.Count > 0)
            {
                Edit_Item(InfoScreenList.SelectedItems[0].SubItems[1].Text);
            }
            else
            {
                MessageBox.Show(UiText.Get(nameof(FrmMain), "SelectOneInfoScreenToEdit"));
            }
        }
    }

    private void EF_Copy_Clicked()
    {
        CopyExternalItems(InfoScreenList, "I");
    }

    private void EF_Move_Clicked()
    {
        MoveExternalItems(InfoScreenList, "I");
    }

    private void EF_Delete_Clicked()
    {
        RemoveExternalItems(InfoScreenList, "I");
    }

    private void CopyExternalItems(ListView InListView, string InFileSymbol)
    {
        if (InListView.SelectedItems.Count <= 0)
        {
            return;
        }
        using FrmCopyMoveExternal frmCopyMoveExternal = new(copy: true, InFileSymbol, InListView.SelectedItems.Count);
        if (frmCopyMoveExternal.ShowDialog() != DialogResult.OK)
        {
            return;
        }
        int target = frmCopyMoveExternal.Folder;
        if (target >= 0)
        {
            string folder = InFileSymbol == "I" ? Gf.InfoScreenGroups[target].Path : Gf.PowerpointGroups[target].Path;
            var fileKeys = TransferFiles(SelectedItemKeys(InListView), folder, Gf.CopyExternalFile);
            HighlightCopyMoveExternalItems(InListView, target, fileKeys, InFileSymbol);
        }
        else
        {
            if (InFileSymbol != "I")
            {
                return;
            }
            int songFolder = -target;
            var copiedIds = CopyInfoScreensToSongFolder(InListView, songFolder, Gf.Paths.MainDbConnection);
            HighlightCopyMoveItems(songFolder, copiedIds);
        }
    }

    internal static HashSet<int> CopyInfoScreensToSongFolder(ListView source, int folder, string connectionString)
    {
        HashSet<int> copiedIds = [];
        foreach (string key in SelectedItemKeys(source))
        {
            if (key.Length < 2)
                continue;
            string fileName = key[1..];
            Gf.InitialiseIndividualData(Gf.TempItem1);
            Gf.TempItem1.Settings = "";
            if (!gfFileHelpers.LoadInfoFile(fileName, Gf.TempItem1))
                continue;

            if (string.IsNullOrWhiteSpace(Gf.TempItem1.Title))
                Gf.TempItem1.Title = Path.GetFileNameWithoutExtension(fileName);
            Gf.TempItem1.FolderNo = folder;
            int newSongId = Gf.InsertItemIntoDatabase(connectionString, Gf.TempItem1);
            if (newSongId > 0)
                copiedIds.Add(newSongId);
        }
        return copiedIds;
    }

    internal static IEnumerable<string> SelectedItemKeys(ListView source)
    {
        foreach (ListViewItem item in source.SelectedItems)
            yield return item.SubItems[1].Text;
    }

    internal static HashSet<string> TransferFiles(IEnumerable<string> itemKeys, string folder, Func<string, string, string> transfer)
    {
        HashSet<string> fileKeys = [with(StringComparer.OrdinalIgnoreCase)];
        foreach (string key in itemKeys)
        {
            if (key.Length < 2)
                continue;
            string destination = transfer(key[1..], folder);
            if (destination.Length > 0)
                fileKeys.Add(key[0] + destination);
        }
        return fileKeys;
    }

    private void MoveExternalItems(ListView InListView, string InFileSymbol)
    {
        if (InListView.SelectedItems.Count <= 0)
        {
            return;
        }
        using FrmCopyMoveExternal frmCopyMoveExternal = new(copy: false, InFileSymbol, InListView.SelectedItems.Count);
        int sourceFolder = InFileSymbol == "I" ? InfoScreenFolder.SelectedIndex : PowerpointFolder.SelectedIndex;
        if (frmCopyMoveExternal.ShowDialog() != DialogResult.OK || frmCopyMoveExternal.Folder < 0 || frmCopyMoveExternal.Folder == sourceFolder)
        {
            return;
        }
        int target = frmCopyMoveExternal.Folder;
        string folder = InFileSymbol == "I" ? Gf.InfoScreenGroups[target].Path : Gf.PowerpointGroups[target].Path;
        var fileKeys = TransferFiles(SelectedItemKeys(InListView), folder, Gf.MoveExternalFile);
        HighlightCopyMoveExternalItems(InListView, target, fileKeys, InFileSymbol);
    }

    private void RemoveExternalItems(ListView InListView, string InFileSymbol)
    {
        if (InListView.SelectedItems.Count <= 0)
        {
            return;
        }
        string itemKind = "";
        if (InFileSymbol == "I")
        {
            itemKind = UiText.Get(nameof(FrmMain), "KindInfoScreens");
        }
        else
        {
            if (InFileSymbol != "P")
            {
                return;
            }
            itemKind = UiText.Get(nameof(FrmMain), "KindPowerPoints");
        }
        if (MessageBox.Show(UiText.Format(nameof(FrmMain), "RecycleConfirm", itemKind), UiText.Format(nameof(FrmMain), "RecycleTitle", itemKind), MessageBoxButtons.YesNo) != DialogResult.Yes)
        {
            return;
        }
        string InFileName = "";
        if (Gf.OutputItem.Type == InFileSymbol)
        {
            InFileName = Gf.OutputItem.ItemID;
            Gf.GetDisplayNameOnly(ref InFileName, UpdateByRef: true);
        }
        ListView.SelectedListViewItemCollection selectedItems = InListView.SelectedItems;
        int index = selectedItems[selectedItems.Count - 1].Index;
        for (int i = selectedItems.Count - 1; i >= 0; i--)
        {
            if (selectedItems[i].Text != InFileName)
            {
                try
                {
                    if (Gf.RecycleBin(DataUtil.Mid(selectedItems[i].SubItems[1].Text, 1)))
                    {
                        selectedItems[i].Remove();
                    }
                }
                catch
                {
                }
            }
        }
        if (InListView.Items.Count > index)
        {
            if (index >= 0)
            {
                InListView.Items[index].Selected = true;
            }
        }
        else if (InListView.Items.Count > 0)
        {
            if (index - 1 >= 0 && index <= InListView.Items.Count)
            {
                InListView.Items[index - 1].Selected = true;
            }
            else
            {
                InListView.Items[InListView.Items.Count - 1].Selected = true;
            }
        }
        if (InFileSymbol == "I")
        {
            InfoScreenListIndexChanged();
        }
        else if (InFileSymbol == "P")
        {
            PowerpointListIndexChanged();
        }
    }

    private void PowerpointListIndexChanged()
    {
        PowerpointListIndexChanged(1);
    }

    private void PowerpointListIndexChanged(int StartingSlide)
    {
        PowerpointListIndexChanged(StartingSlide, ScrollToCaret: true);
    }

    private void PowerpointListIndexChanged(int StartingSlide, bool ScrollToCaret)
    {
        int selectedIndex = Gf.GetSelectedIndex(PowerpointList);
        if (selectedIndex >= 0)
        {
            Gf.PreviewItem.Source = ItemSource.ExternalFilePowerpoint;
            string idString = PowerpointList.Items[selectedIndex].SubItems[1].Text;
            string InTitle = Path.GetFileNameWithoutExtension(DataUtil.Right(idString, idString.Length - 1));
            Gf.PreviewItem.InMainItemText = InTitle;
            Gf.PreviewItem.InSubItemItem1Text = idString;
            Gf.PreviewItem.CurItemNo = 0;
            LoadItem(Gf.PreviewItem, idString, "", 1, ref InTitle, ScrollToCaret: false);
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
            DisplayLyrics(Gf.PreviewItem, 0, ScrollToCaret: true);
            UpdateDisplayPanelFields();
        }
    }

    private void PP_Style_DropDownItemClicked(object sender, ToolStripItemClickedEventArgs e)
    {
        if (e.ClickedItem == PP_SortByNumber || e.ClickedItem == PP_SortByTitle)
        {
            var order = e.ClickedItem == PP_SortByTitle ? PowerPointSortOrder.Title : PowerPointSortOrder.HymnNumber;
            if (order != Gf.Lists.PowerpointSortOrder)
            {
                Gf.Lists.PowerpointSortOrder = order;
                UpdatePowerPointSortMenu();
                SortPowerPointFolderContents();
            }
            return;
        }
        if (e.ClickedItem != PP_ListStyle && e.ClickedItem != PP_PreviewStyle) return;
        Gf.AssignDropDownItem(PP_ListType, e.ClickedItem.Name, PP_ListStyle, PP_PreviewStyle);
        Gf.Lists.PowerpointListingStyle = DataUtil.ObjToInt(PP_ListType.Tag);
        PowerpointStyle_Changed(RebuildPowerpointFolders: false);
    }

    private void PowerpointStyle_Changed(bool RebuildPowerpointFolders)
    {
        UpdatePowerPointSortMenu();
        PP_OpenFolder.ToolTipText = UiText.Get(nameof(FrmMain), "OpenPowerPointFolder");
        if (Gf.Lists.PowerpointListingStyle == 0)
        {
            PowerpointList.Visible = true;
            flowLayoutExternalPowerPoint.Visible = false;
        }
        else
        {
            PowerpointList.Visible = false;
            flowLayoutExternalPowerPoint.Visible = true;
        }
        if (RebuildPowerpointFolders)
        {
            BuildPowerpointFolderList();
        }
        else
        {
            ShowPowerpointFolderContents((Gf.Lists.PowerpointListingStyle == 1) ? true : false);
        }
    }

    private void UpdatePowerPointSortMenu()
    {
        PP_SortByNumber.Checked = Gf.Lists.PowerpointSortOrder == PowerPointSortOrder.HymnNumber;
        PP_SortByTitle.Checked = Gf.Lists.PowerpointSortOrder == PowerPointSortOrder.Title;
        PP_ListType.ToolTipText = UiText.Get(nameof(FrmMain), "PowerPointViewAndSort");
    }

    private void PP_Edit_Clicked()
    {
        if (PowerpointList.Items.Count > 0)
        {
            if (PowerpointList.SelectedItems.Count > 0)
            {
                Edit_Item(PowerpointList.SelectedItems[0].SubItems[1].Text);
            }
            else
            {
                MessageBox.Show(UiText.Get(nameof(FrmMain), "SelectOnePowerPointToEdit"));
            }
        }
    }

    private void PP_Copy_Clicked()
    {
        if (DataUtil.ObjToInt(PP_ListType.Tag) == 0)
        {
            CopyExternalItems(PowerpointList, "P");
        }
    }

    private void PP_Move_Clicked()
    {
        if (DataUtil.ObjToInt(PP_ListType.Tag) == 0)
        {
            MoveExternalItems(PowerpointList, "P");
        }
    }

    private void PP_Delete_Clicked()
    {
        if (DataUtil.ObjToInt(PP_ListType.Tag) == 0)
        {
            RemoveExternalItems(PowerpointList, "P");
        }
    }

    private void PP_Btn_Click(object sender, EventArgs e)
    {
        string folderPath = Gf.PowerpointGroups[PowerpointFolder.SelectedIndex].Path;
        if (Gf.ValidateDir(folderPath, CreateDir: true))
        {
            Gf.RunProcess(folderPath);
        }
    }

    private void CMenuFiles_SelectAll_Click(object sender, EventArgs e)
    {
        if (IsSelectedTab(tabControlSource, "tabFiles"))
        {
            ListViewSelectItems(InfoScreenList, SelectAll: true);
        }
        else if (IsSelectedTab(tabControlSource, "tabPowerpoint"))
        {
            ListViewSelectItems(PowerpointList, SelectAll: true);
        }
        else if (IsSelectedTab(tabControlSource, "tabMedia"))
        {
            ListViewSelectItems(MediaList, SelectAll: true);
        }
    }

    private void CMenuFiles_UnselectAll_Click(object sender, EventArgs e)
    {
        if (IsSelectedTab(tabControlSource, "tabFiles"))
        {
            ListViewSelectItems(InfoScreenList, SelectAll: false);
        }
        else if (IsSelectedTab(tabControlSource, "tabPowerpoint"))
        {
            ListViewSelectItems(PowerpointList, SelectAll: false);
        }
        else if (IsSelectedTab(tabControlSource, "tabMedia"))
        {
            ListViewSelectItems(MediaList, SelectAll: false);
        }
    }

    private static void ListViewSelectItems(ListView InListView, bool SelectAll)
    {
        if (InListView.Items.Count > 0)
        {
            Cursor.Current = Cursors.WaitCursor;
            for (int i = 0; i <= InListView.Items.Count - 1; i++)
            {
                InListView.Items[i].Selected = SelectAll;
            }
            InListView.Focus();
            Cursor.Current = Cursors.Default;
        }
    }

    private void CMenuFiles_AddShow_Click(object sender, EventArgs e)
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

    private void CMenuFiles_Edit_Click(object sender, EventArgs e)
    {
        if (IsSelectedTab(tabControlSource, "tabFiles"))
        {
            EF_Edit_Clicked();
        }
        else if (IsSelectedTab(tabControlSource, "tabPowerpoint"))
        {
            PP_Edit_Clicked();
        }
    }

    private void CMenuFiles_Copy_Click(object sender, EventArgs e)
    {
        if (IsSelectedTab(tabControlSource, "tabFiles"))
        {
            EF_Copy_Clicked();
        }
        else if (IsSelectedTab(tabControlSource, "tabPowerpoint"))
        {
            PP_Copy_Clicked();
        }
    }

    private void CMenuFiles_Refresh_Click(object sender, EventArgs e)
    {
        RefreshItems();
    }

    private void PowerpointFolder_SelectedIndexChanged(object sender, EventArgs e)
    {
        ShowPowerpointFolderContents((Gf.Lists.PowerpointListingStyle == 1) ? true : false);
    }

    private void PowerpointList_KeyUp(object sender, KeyEventArgs e)
    {
        if (e.Control && e.KeyCode == Keys.A)
        {
            ListViewSelectItems(PowerpointList, SelectAll: true);
        }
        else if (IsCopyKey(e))
        {
            PP_Copy_Clicked();
        }
        else if (e.KeyCode == Keys.Delete)
        {
            PP_Delete_Clicked();
            PowerpointList.Focus();
        }
        else
        {
            PowerpointListIndexChanged(1, ScrollToCaret: false);
            PowerpointList.Focus();
        }
    }

    private void PowerpointList_MouseDoubleClick(object sender, MouseEventArgs e)
    {
        if (Gf.OpenLists.Mode == UsageMode.Worship && Gf.GetSelectedIndex(PowerpointList) >= 0)
        {
            AddToWorshipList();
        }
    }

    private void PowerpointList_MouseUp(object sender, MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left)
        {
            PowerpointListIndexChanged();
        }
        else if (e.Button == MouseButtons.Right)
        {
            ListViewItem itemAt = PowerpointList.GetItemAt(e.X, e.Y);
            string OutString = "";
            if (itemAt != null)
            {
                itemAt.Selected = true;
                PowerpointListIndexChanged();
            }
            Gf.GetSelectedIndex(PowerpointList, ref OutString);
        }
        PowerpointList.Focus();
    }

    private void MediaFolder_SelectedIndexChanged(object sender, EventArgs e)
    {
        ShowMediaFolderContents();
    }

    private void ShowMediaFolderContents()
    {
        Cursor = Cursors.WaitCursor;
        MediaList.BeginUpdate();
        try
        {
            MediaList.Items.Clear();
            var index = MediaFolder.SelectedIndex;
            if (index < 0 || index >= Gf.MediaGroups.Count) return;
            var extensions = Gf.MediaFileExtensions.Select(media => media.Extension).ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var path in Directory.EnumerateFiles(Gf.MediaGroups[index].Path, "*", SourceFileFolder.SearchOptions(true))
                         .Where(path => extensions.Contains(Path.GetExtension(path))).Order(StringComparer.CurrentCultureIgnoreCase))
            {
                var row = MediaList.Items.Add(Path.GetFileName(path));
                row.SubItems.Add("M" + path);
            }
        }
        catch (IOException) { } // The selected drive can disappear between choosing it and listing its files.
        catch (UnauthorizedAccessException) { }
        finally
        {
            MediaList.EndUpdate();
            SetMediaListColWidth();
            Cursor = Cursors.Default;
        }
    }

    private void MediaListIndexChanged()
    {
        int selectedIndex = Gf.GetSelectedIndex(MediaList);
        if (selectedIndex >= 0)
        {
            Gf.PreviewItem.Source = ItemSource.ExternalFileMedia;
            string idString = MediaList.Items[selectedIndex].SubItems[1].Text;
            string InFileName = MediaList.Items[selectedIndex].SubItems[0].Text;
            Gf.GetDisplayNameOnly(ref InFileName, UpdateByRef: true);
            Gf.PreviewItem.InMainItemText = InFileName;
            Gf.PreviewItem.InSubItemItem1Text = idString;
            Gf.PreviewItem.CurItemNo = 0;
            LoadItem(Gf.PreviewItem, idString, "", 1, ref InFileName, ScrollToCaret: false);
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
            DisplayLyrics(Gf.PreviewItem, 0, ScrollToCaret: true);
            UpdateDisplayPanelFields();
        }
    }

    private void MediaList_KeyUp(object sender, KeyEventArgs e)
    {
        if (e.Control && e.KeyCode == Keys.A)
        {
            ListViewSelectItems(MediaList, SelectAll: true);
        }
        else if (!e.Control || e.KeyCode != Keys.C)
        {
            if (e.KeyCode == Keys.Delete)
            {
                MediaList.Focus();
                return;
            }
            MediaListIndexChanged();
            MediaList.Focus();
        }
    }

    private void MediaList_MouseDoubleClick(object sender, MouseEventArgs e)
    {
        if (Gf.OpenLists.Mode == UsageMode.Worship && Gf.GetSelectedIndex(MediaList) >= 0)
        {
            AddToWorshipList();
        }
    }

    private void MediaList_MouseUp(object sender, MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left)
        {
            MediaListIndexChanged();
        }
        else if (e.Button == MouseButtons.Right)
        {
            ListViewItem itemAt = MediaList.GetItemAt(e.X, e.Y);
            string OutString = "";
            if (itemAt != null)
            {
                itemAt.Selected = true;
                MediaListIndexChanged();
            }
            Gf.GetSelectedIndex(MediaList, ref OutString);
        }
        MediaList.Focus();
    }

    private void Media_OpenFolder_Click(object sender, EventArgs e)
    {
        string folderPath = Gf.MediaGroups[MediaFolder.SelectedIndex].Path;
        if (Gf.ValidateDir(folderPath, CreateDir: true))
        {
            Gf.RunProcess(folderPath);
        }
    }

    private void Image_OpenFolder_Click(object sender, EventArgs e)
    {
        string folderPath = Gf.PictureGroups[ImagesFolder.SelectedIndex].Path;
        if (Gf.ValidateDir(folderPath, CreateDir: true))
        {
            Gf.RunProcess(folderPath);
        }
    }

    private void Image_Import_Click(object sender, EventArgs e)
    {
        string folderPath = Gf.PictureGroups[ImagesFolder.SelectedIndex].Path;
        openFileDialog1.Filter = UiText.Format(nameof(FrmMain), "ImageFileFilter", "*.jpg,*.jpeg,*.bmp,*.gif,*.ico", "*.jpg;*.jpeg;*.bmp;*.gif;*.ico");
        openFileDialog1.Title = UiText.Format(nameof(FrmMain), "ImportImageTitle", ImagesFolder.Text);
        if (openFileDialog1.ShowDialog() == DialogResult.OK)
        {
            string fileName = openFileDialog1.FileName;
            try
            {
                File.Copy(fileName, folderPath + Path.GetFileName(fileName));
                ShowPicturesFolderThumbs();
            }
            catch
            {
                MessageBox.Show(UiText.Get(nameof(FrmMain), "ImageImportFailed"));
            }
        }
    }

    private void InfoScreen_Import_Click(object sender, EventArgs e)
    {
        string folderPath = Gf.InfoScreenGroups[InfoScreenFolder.SelectedIndex].Path;
        openFileDialog1.Filter = UiText.Get(nameof(FrmMain), "InfoScreenFileFilter");
        openFileDialog1.Title = UiText.Format(nameof(FrmMain), "ImportInfoScreenTitle", InfoScreenFolder.Text);
        if (openFileDialog1.ShowDialog() == DialogResult.OK)
        {
            string fileName = openFileDialog1.FileName;
            try
            {
                File.Copy(fileName, folderPath + Path.GetFileName(fileName));
                ShowInfoScreenFolderContents();
                int index = 0;
                while (true)
                {
                    if (index >= InfoScreenList.Items.Count)
                    {
                        return;
                    }
                    if (DataUtil.Mid(InfoScreenList.Items[index].SubItems[1].Text, 1) == folderPath + Path.GetFileName(fileName))
                    {
                        break;
                    }
                    index++;
                }
                InfoScreenList.Items[index].Selected = true;
                InfoScreenList.Items[index].EnsureVisible();
                InfoScreenListIndexChanged();
            }
            catch
            {
                MessageBox.Show(UiText.Get(nameof(FrmMain), "InfoScreenImportFailed"));
            }
        }
    }

    private void PP_Import_Click(object sender, EventArgs e)
    {
        string folderPath = Gf.PowerpointGroups[PowerpointFolder.SelectedIndex].Path;
        //openFileDialog1.Filter = "Powerpoint Files (*.ppt)|*.ppt";

        openFileDialog1.Filter = UiText.Get(nameof(FrmMain), "PowerPointFileFilter");
        openFileDialog1.Title = UiText.Format(nameof(FrmMain), "ImportPowerPointTitle", PowerpointFolder.Text);
        if (openFileDialog1.ShowDialog() == DialogResult.OK)
        {
            string fileName = openFileDialog1.FileName;
            try
            {
                File.Copy(fileName, folderPath + Path.GetFileName(fileName));
                ShowPowerpointFolderContents((Gf.Lists.PowerpointListingStyle == 1) ? true : false);
                if (Gf.Lists.PowerpointListingStyle == 0)
                {
                    ShowPowerpointFolderContents(ShowThumbs: false);
                    int index = 0;
                    while (true)
                    {
                        if (index >= PowerpointList.Items.Count)
                        {
                            return;
                        }
                        if (DataUtil.Mid(PowerpointList.Items[index].SubItems[1].Text, 1) == folderPath + Path.GetFileName(fileName))
                        {
                            break;
                        }
                        index++;
                    }
                    PowerpointList.Items[index].Selected = true;
                    PowerpointList.Items[index].EnsureVisible();
                    PowerpointListIndexChanged();
                }
            }
            catch
            {
                MessageBox.Show(UiText.Get(nameof(FrmMain), "PowerPointImportFailed"));
            }
        }
    }

    private void Media_Import_Click(object sender, EventArgs e)
    {
        string folderPath = Gf.MediaGroups[MediaFolder.SelectedIndex].Path;
        string filterLabel = "";
        string filterPattern = "";
        for (int i = 0; i < Gf.MediaFileExtensions.Count; i++)
        {
            filterLabel = filterLabel + ((i > 0) ? "," : "") + "*" + Gf.MediaFileExtensions[i].Extension.ToLower();
            filterPattern = filterPattern + ((i > 0) ? ";" : "") + "*" + Gf.MediaFileExtensions[i].Extension.ToLower();
        }
        string filter = (Gf.MediaFileExtensions.Count > 0) ? UiText.Format(nameof(FrmMain), "MediaFilesFilter", filterLabel, filterPattern) : "";
        openFileDialog1.Filter = filter;
        openFileDialog1.Title = UiText.Format(nameof(FrmMain), "ImportMediaTitle", MediaFolder.Text);
        if (openFileDialog1.ShowDialog() == DialogResult.OK)
        {
            string fileName = openFileDialog1.FileName;
            try
            {
                File.Copy(fileName, folderPath + Path.GetFileName(fileName));
                ShowMediaFolderContents();
                int i = 0;
                while (true)
                {
                    if (i >= MediaList.Items.Count)
                    {
                        return;
                    }
                    if (DataUtil.Mid(MediaList.Items[i].SubItems[1].Text, 1) == folderPath + Path.GetFileName(fileName))
                    {
                        break;
                    }
                    i++;
                }
                MediaList.Items[i].Selected = true;
                MediaList.Items[i].EnsureVisible();
                MediaListIndexChanged();
            }
            catch
            {
                MessageBox.Show(UiText.Get(nameof(FrmMain), "MediaImportFailed"));
            }
        }
    }

    private static void SaveInfoFilePreview(bool ReloadImageData)
    {
        if (Gf.PreviewItem.Type != "I")
        {
            return;
        }
        string songSequence = Gf.PreviewItem.SongSequence;
        Gf.PreviewItem.SongSequence = Gf.PreviewItem.SongOriginalLoadedSequence;
        if (Gf.SaveXMLInfoScreen(Gf.PreviewItem, Gf.PreviewItem.ItemID, null, ReloadImageData, UseOriginalNotations: true)
            && Application.OpenForms.OfType<FrmInfoScreen>().FirstOrDefault() is { } infoScreen)
        {
            infoScreen.UpdateFormat(Gf.PreviewItem.ItemID, Gf.PreviewItem.Format.FormatString, Gf.PreviewItem.Format.BackgroundPicture, ReloadImageData);
        }
        Gf.PreviewItem.SongSequence = songSequence;
    }
}
