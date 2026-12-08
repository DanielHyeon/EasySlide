using System;
using System.ComponentModel;
using System.Drawing;
using System.Windows.Forms;
using Axicultus.Localization;

namespace Axicultus;

	public partial class FrmMove : Form
	{

		private readonly int selectedCount;

		/// <summary>After OK: the song folder number picked.</summary>
		internal int Folder { get; private set; } = -1;

		public FrmMove(int selectedCount)
		{
			this.selectedCount = selectedCount;
			InitializeComponent();
			UiText.ApplyTo(this);
		}

		private void FrmMove_Load(object sender, EventArgs e)
		{
			Label1.Text = UiText.Format(nameof(FrmMove), selectedCount > 1 ? "SelectedItems" : "SelectedItem", selectedCount);
			SongFolder.Items.Clear();
			for (int i = 1; i <= 40; i++)
			{
				if (Gf.Folders[i].Use > 0)
				{
					SongFolder.Items.Add(Gf.Folders[i].Name);
				}
			}
		}

		private void BtnOK_Click(object sender, EventArgs e)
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
					MessageBox.Show(UiText.Get(nameof(FrmMove), "SelectFolder"));
				}
			}
			else
			{
				MessageBox.Show(UiText.Get(nameof(FrmMove), "NoFolders"));
			}
		}

		private void SongFolder_DoubleClick(object sender, EventArgs e)
		{
			BtnOK.PerformClick();
		}
	}
