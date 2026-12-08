//using NetOffice.DAOApi;
using System;
using System.ComponentModel;
using System.Data;
using System.Drawing;
using System.Windows.Forms;
using Axicultus.Localization;
using Axicultus.SQLite;
using Axicultus.Util;

namespace Axicultus;

	public partial class FrmRecoverDeleted : Form
	{
		private int sortColumn = -1;

		private bool InitListItems = true;

		public FrmRecoverDeleted()
		{
			InitializeComponent();
			UiText.ApplyTo(this);
		}

		private void FrmRecoverDeleted_Load(object sender, EventArgs e)
		{
			try
			{
				InitListItems = true;
				int originalFolderNumber = 0;
				ListViewItem listViewItem = new();
				string fullSearchString = "select * from SONG where FolderNo=" + 0 + " order by LastModified";

				using DataTable datatable = DbController.GetDataTable(Gf.Paths.MainDbConnection, fullSearchString);

				SongsList.Sorting = SortOrder.None;
				if (datatable.Rows.Count > 0)
				{
					//recordSet.MoveFirst();
					//while (!recordSet.EOF)
					foreach (DataRow dr in datatable.Rows)
					{
						originalFolderNumber = DataUtil.ObjToInt(dr["OldFolder"]);
						if ((originalFolderNumber < 0) | (originalFolderNumber > Gf.MAXSONGSFOLDERS))
						{
							originalFolderNumber = 1;
						}
						// An empty or unreadable date stays empty (it used to show today's date).
						string deletedOn = DataUtil.TryParseStoredDate(dr["LastModified"], out DateTime dateTime) ? DataUtil.ToStoredDate(dateTime) : "";
						listViewItem = SongsList.Items.Add(DataUtil.ObjToString(dr["Title_1"]));
						listViewItem.SubItems.Add(Gf.Folders[originalFolderNumber].Name);
						listViewItem.SubItems.Add(deletedOn);
						listViewItem.SubItems.Add(DataUtil.ObjToString(dr["SongID"]));
						listViewItem.SubItems.Add(originalFolderNumber.ToString());
					}
				}

				SongsList.Sorting = SortOrder.Ascending;
				SongsList.Sort();
				SongsList.Sorting = SortOrder.None;
			}
			catch
			{
			}
			InitListItems = false;
			SetButtons();
		}

		private void BtnOK_Click(object sender, EventArgs e)
		{
			if (SongsList.CheckedItems.Count <= 0)
			{
				return;
			}
			Cursor = Cursors.WaitCursor;
			if (MessageBox.Show(UiText.Get(nameof(FrmRecoverDeleted), "RecoverConfirm"), UiText.Get(nameof(FrmRecoverDeleted), "RecoverCaption"), MessageBoxButtons.YesNo) == DialogResult.Yes)
			{
				if (Gf.ReFileSelectedSongs(ref SongsList) == 0)
				{
					Cursor = Cursors.Default;
					base.DialogResult = DialogResult.OK;
					Close();
				}
				else
				{
					MessageBox.Show(UiText.Get(nameof(FrmRecoverDeleted), "NotAllRecovered"));
					SetButtons();
				}
			}
			else
			{
				SetButtons();
			}
			Cursor = Cursors.Default;
		}

		private void SetButtons()
		{
			if (SongsList.Items.Count == 0)
			{
				return;
			}
			InitListItems = true;
			if (cbTickAll.CheckState == CheckState.Checked)
			{
				for (int songIndex = SongsList.Items.Count - 1; songIndex >= 0; songIndex--)
				{
					SongsList.Items[songIndex].Checked = true;
				}
			}
			else if (cbTickAll.CheckState == CheckState.Unchecked)
			{
				for (int songIndex = SongsList.Items.Count - 1; songIndex >= 0; songIndex--)
				{
					SongsList.Items[songIndex].Checked = false;
				}
			}
			SongsList.Columns[0].Text = UiText.Format(nameof(FrmRecoverDeleted), "ListedTicked", SongsList.Items.Count, SongsList.CheckedItems.Count);
			BtnOK.Enabled = ((SongsList.CheckedItems.Count > 0) ? true : false);
			InitListItems = false;
		}

		private void SongsList_ItemChecked(object sender, ItemCheckedEventArgs e)
		{
			if (!InitListItems)
			{
				SongsListItemTicked();
			}
		}

		private void SongsListItemTicked()
		{
			if (SongsList.Items.Count == SongsList.CheckedItems.Count)
			{
				cbTickAll.CheckState = CheckState.Checked;
			}
			else if (SongsList.CheckedItems.Count == 0)
			{
				cbTickAll.CheckState = CheckState.Unchecked;
			}
			else
			{
				cbTickAll.CheckState = CheckState.Indeterminate;
			}
			SetButtons();
		}

		private void cbTickAll_CheckedChanged(object sender, EventArgs e)
		{
			SetButtons();
		}

		private void SongsList_ColumnClick(object sender, ColumnClickEventArgs e)
		{
			Lv.Sort(ref SongsList, ref sortColumn, e.Column, FlipSort: true);
		}

		private void oldSongsList_ColumnClick(object sender, ColumnClickEventArgs e)
		{
			if (e.Column != sortColumn)
			{
				sortColumn = e.Column;
				SongsList.Sorting = SortOrder.Ascending;
			}
			else if (SongsList.Sorting == SortOrder.Ascending)
			{
				SongsList.Sorting = SortOrder.Descending;
			}
			else
			{
				SongsList.Sorting = SortOrder.Ascending;
			}
			SongsList.Sort();
			SongsList.ListViewItemSorter = new ListViewItemComparer(e.Column, SongsList.Sorting);
		}

		            }
