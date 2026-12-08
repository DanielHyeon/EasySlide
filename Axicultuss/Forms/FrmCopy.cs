using System;
using System.ComponentModel;
using System.Drawing;
using System.Windows.Forms;
using Axicultus.Localization;

namespace Axicultus;

	public partial class FrmCopy : Form
	{

		private readonly int selectedCount;

		/// <summary>After OK: the song folder number picked, or minus (1 + the info screen folder index).</summary>
		internal int Folder { get; private set; } = -1;

		public FrmCopy(int selectedCount)
		{
			this.selectedCount = selectedCount;
			InitializeComponent();
			UiText.ApplyTo(this);
		}

		private void FrmCopy_Load(object sender, EventArgs e)
		{
			Label1.Text = UiText.Format(nameof(FrmCopy), selectedCount > 1 ? "SelectedItems" : "SelectedItem", selectedCount);
			SongFolder.Items.Clear();
			for (int i = 1; i <= 40; i++)
			{
				if (Gf.Folders[i].Use > 0)
				{
                SongFolder.Items.Add(Gf.Folders[i].Name);
				}
			}
			ExternalFilesFolder.Items.Clear();
			for (int i = 0; i < Gf.InfoScreenGroups.Count; i++)
			{
				ExternalFilesFolder.Items.Add(Gf.InfoScreenGroups[i].Name);
			}
		}

		private void BtnOK_Click(object sender, EventArgs e)
		{
			if (optCopyToFolder.Checked)
			{
				if (SongFolder.Items.Count > 0)
				{
					if (SongFolder.SelectedItems.Count > 0)
					{
						Folder = Gf.GetFolderNumber(SongFolder.SelectedItems[0].Text);
						base.DialogResult = DialogResult.OK;
						Close();
					}
					else
					{
						MessageBox.Show(UiText.Get(nameof(FrmCopy), "SelectFolder"));
					}
				}
				else
				{
					MessageBox.Show(UiText.Get(nameof(FrmCopy), "NoFolders"));
				}
			}
			else if (ExternalFilesFolder.SelectedItems.Count > 0)
			{
				Folder = -1 * (1 + Gf.GetSelectedIndex(ExternalFilesFolder));
				base.DialogResult = DialogResult.OK;
				Close();
			}
			else
			{
				MessageBox.Show(UiText.Get(nameof(FrmCopy), "SelectFolder"));
			}
		}

		private void SongFolder_DoubleClick(object sender, EventArgs e)
		{
			SelectOptCopyToFolder(0);
			BtnOK.PerformClick();
		}

		private void SongFolder_KeyUp(object sender, KeyEventArgs e)
		{
			SelectOptCopyToFolder(0);
		}

		private void SongFolder_MouseUp(object sender, MouseEventArgs e)
		{
			SelectOptCopyToFolder(0);
		}

		private void ExternalFilesFolder_DoubleClick(object sender, EventArgs e)
		{
			SelectOptCopyToFolder(1);
			BtnOK.PerformClick();
		}

		private void ExternalFilesFolder_KeyUp(object sender, KeyEventArgs e)
		{
			SelectOptCopyToFolder(1);
		}

		private void ExternalFilesFolder_MouseUp(object sender, MouseEventArgs e)
		{
			SelectOptCopyToFolder(1);
		}

		private void SelectOptCopyToFolder(int SelectedOpt)
		{
			if (SelectedOpt == 0)
			{
				optCopyToFolder.Checked = true;
			}
			else
			{
				optCopyToInfoScreen.Checked = true;
			}
		}
	}
