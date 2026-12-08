using System;
using System.ComponentModel;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
using Axicultus.Global;
using Axicultus.Localization;
using Axicultus.Module;
using Axicultus.Util;

namespace Axicultus;

	public partial class FrmUpdateFileName : Form
	{

		private string ListText;

		private string InputDir;

		internal enum ListAction { Add, Rename, CopyToPraiseBook, CopyToWorshipList }

		private readonly ListAction action;

		// The format data a new list starts with (Add).
		private readonly string newListFormat;

		/// <summary>The list name: the one to rename, or the path of the list to copy; after OK with Add or Rename the new name.</summary>
		internal string ListName { get; private set; }

		internal FrmUpdateFileName(ListAction action, string listName = "", string newListFormat = "")
		{
			this.action = action;
			ListName = listName;
			this.newListFormat = newListFormat;
			InitializeComponent();
			UiText.ApplyTo(this);
		}

		private void frmUpdateFileName_Load(object sender, EventArgs e)
		{
			if (Gf.OpenLists.Mode == UsageMode.Worship)
			{
				InputDir = Gf.Paths.WorshipDir;
				ListText = UiText.Get(nameof(FrmUpdateFileName), "WorshipList");
			}
			else
			{
				InputDir = Gf.Paths.PraiseBookDir;
				ListText = UiText.Get(nameof(FrmUpdateFileName), "PraiseBookList");
			}
			if (action == ListAction.Add)
			{
				Text = UiText.Format(nameof(FrmUpdateFileName), "AddNewTitle", ListText);
				Mess.Text = UiText.Format(nameof(FrmUpdateFileName), "EnterNewTitle", ListText);
			}
			else if (action == ListAction.Rename)
			{
				Text = UiText.Format(nameof(FrmUpdateFileName), "RenameTitle", ListText);
				Mess.Text = UiText.Format(nameof(FrmUpdateFileName), "RenameTo", ListName);
				tbFileName.Text = ListName;
				tbFileName.SelectAll();
			}
			else if (action == ListAction.CopyToPraiseBook)
			{
				Text = UiText.Get(nameof(FrmUpdateFileName), "CopySessionTitle");
				string source = ListName;
				tbFileName.Text = Gf.GetDisplayNameOnly(ref source, UpdateByRef: false, KeepExt: false);
				tbFileName.SelectAll();
				InputDir = Gf.Paths.PraiseBookDir;
				Mess.Text = UiText.Format(nameof(FrmUpdateFileName), "CopyAs", tbFileName.Text);
			}
			else if (action == ListAction.CopyToWorshipList)
			{
				Text = UiText.Get(nameof(FrmUpdateFileName), "CopyPraiseBookTitle");
				string source = ListName;
				tbFileName.Text = Gf.GetDisplayNameOnly(ref source, UpdateByRef: false, KeepExt: false);
				tbFileName.SelectAll();
				InputDir = Gf.Paths.WorshipDir;
				Mess.Text = UiText.Format(nameof(FrmUpdateFileName), "CopyAs", tbFileName.Text);
			}
		}

		private bool PerformAction()
		{
			string requestedName = tbFileName.Text;
			string listExtension = "";
			if (action == ListAction.Add)
			{
				listExtension = ".json";
				if (!Gf.ValidateDirNameFormat(requestedName, UiText.Format(nameof(FrmUpdateFileName), "ListTitleHeading", ListText)))
				{
					return false;
				}
				if (File.Exists(InputDir + requestedName + listExtension))
				{
					MessageBox.Show(UiText.Get(nameof(FrmUpdateFileName), "NameExists"), "", MessageBoxButtons.OK, MessageBoxIcon.Exclamation);
					return false;
				}
				Gf.ValidateDir(InputDir, CreateDir: true);
				try
				{
					string inNotes = "";
					ListView noRows = new(); // a new list: SaveAllItems false writes no rows
					try
					{
						gfFileHelpers.SaveIndexFile(InputDir + requestedName + listExtension, ref noRows, UsageMode.Worship, SaveAllItems: false, newListFormat, inNotes);
					}
					finally
					{
						noRows.Dispose();
					}
					ListName = requestedName;
				}
				catch
				{
					MessageBox.Show(UiText.Format(nameof(FrmUpdateFileName), "CreateFailed", InputDir), "", MessageBoxButtons.OK, MessageBoxIcon.Exclamation);
					return false;
				}
			}
			else if (action == ListAction.Rename)
			{
				listExtension = ".json";
				if (!Gf.ValidateDirNameFormat(requestedName, UiText.Format(nameof(FrmUpdateFileName), "ListTitleHeading", ListText)))
				{
					return false;
				}
				if (File.Exists(InputDir + requestedName + listExtension))
				{
					MessageBox.Show(UiText.Get(nameof(FrmUpdateFileName), "NameExists"), "", MessageBoxButtons.OK, MessageBoxIcon.Exclamation);
					return false;
				}
				Gf.ValidateDir(InputDir, CreateDir: true);
				try
				{
					File.Move(InputDir + ListName + listExtension, InputDir + requestedName + listExtension);
					ListName = requestedName;
				}
				catch
				{
					MessageBox.Show(UiText.Get(nameof(FrmUpdateFileName), "RenameFailed"), "", MessageBoxButtons.OK, MessageBoxIcon.Exclamation);
					return false;
				}
			}
			else
			{
				if (action == ListAction.CopyToPraiseBook)
				{
					string praiseBookPath = Gf.Paths.PraiseBookDir + DataUtil.Trim(tbFileName.Text) + ".json";
					try
					{
						if (!File.Exists(praiseBookPath))
						{
							File.Copy(ListName, praiseBookPath, overwrite: true);
							return true;
						}
						if (MessageBox.Show(UiText.Get(nameof(FrmUpdateFileName), "PraiseBookExists"), UiText.Get(nameof(FrmUpdateFileName), "Overwrite"), MessageBoxButtons.YesNo) == DialogResult.Yes)
						{
							File.Copy(ListName, praiseBookPath, overwrite: true);
							return true;
						}
						return false;
					}
					catch
					{
						MessageBox.Show(UiText.Get(nameof(FrmUpdateFileName), "SaveFailed"));
						return false;
					}
				}
				if (action == ListAction.CopyToWorshipList)
				{
					string worshipListPath = Gf.Paths.WorshipDir + DataUtil.Trim(tbFileName.Text) + ".json";
					try
					{
						if (!File.Exists(worshipListPath))
						{
							File.Copy(ListName, worshipListPath, overwrite: true);
							return true;
						}
						if (MessageBox.Show(UiText.Get(nameof(FrmUpdateFileName), "WorshipListExists"), UiText.Get(nameof(FrmUpdateFileName), "Overwrite"), MessageBoxButtons.YesNo) == DialogResult.Yes)
						{
							File.Copy(ListName, worshipListPath, overwrite: true);
							return true;
						}
						return false;
					}
					catch
					{
						MessageBox.Show(UiText.Get(nameof(FrmUpdateFileName), "SaveFailed"));
						return false;
					}
				}
			}
			return true;
		}

		private void BtnOK_Click(object sender, EventArgs e)
		{
			if (PerformAction())
			{
				base.DialogResult = DialogResult.OK;
				Close();
			}
		}
	}
