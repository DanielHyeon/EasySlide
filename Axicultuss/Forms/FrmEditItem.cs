//using NetOffice.DAOApi;
using System;
using System.ComponentModel;
using System.Data;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
using Axicultus.Localization;
using Axicultus.Module;
using Axicultus.Properties;
using Axicultus.SQLite;
using Axicultus.Util;

namespace Axicultus;

	public partial class FrmEditItem : LyricsEditorForm
	{
		private int CurSongID;

		// The song to open, or 0 for a new song in initialFolder (the main window's folder).
		private readonly int initialSongId;

		private readonly string initialFolder;

		/// <summary>A song was saved, or opened from the edit history: FrmMain updates its lists and preview.</summary>
		internal event Action<EditorItemChange> ItemChanged;

		// (tests make the window with no song: Activator.CreateInstance needs a parameterless constructor)
		public FrmEditItem() : this(0, "")
		{
		}

		// The song being edited and its second-language lyrics.
		private readonly SongSettings editItem1 = new(), editItem2 = new();

		public FrmEditItem(int songId, string folderName) : base("EditDB")
		{
			editItem1.Initialise();
			editItem2.Initialise();
			initialSongId = songId;
			initialFolder = folderName;
			InitializeComponent();
			UiText.ApplyTo(this);
			popupHelper = new PopupWindowHelper();
			popupHelper.PopupClosed += popupHelper_PopupClosed;
			RegionSlideNavigation.Apply(SyncBtnUp, SyncBtnDown);
			ConfigureEditorLayout();
		}

		private void FrmEdit_Load(object sender, EventArgs e)
		{
			int formLeft = DataUtil.ObjToInt(RegUtil.GetRegValue("settings", Reg_FormLeft, -1));
			int formTop = DataUtil.ObjToInt(RegUtil.GetRegValue("settings", Reg_FormTop, -1));
			int formWidth = DataUtil.ObjToInt(RegUtil.GetRegValue("settings", Reg_FormWidth, LogicalToDeviceUnits(820)));
			int formHeight = DataUtil.ObjToInt(RegUtil.GetRegValue("settings", Reg_FormHeight, LogicalToDeviceUnits(620)));
			FormState = DataUtil.ObjToInt(RegUtil.GetRegValue("settings", Reg_FormMax, 0));
			int lyricsSplitPerMille = DataUtil.ObjToInt(RegUtil.GetRegValue("settings", Reg_FormLyricsSplit, 520));
			int region2TabIndex = DataUtil.ObjToInt(RegUtil.GetRegValue("settings", Reg_FormRegion2Tab, 0));
			if (formWidth > Screen.PrimaryScreen.Bounds.Width)
			{
				formWidth = Screen.PrimaryScreen.Bounds.Width - 20;
			}
			if (formHeight > Screen.PrimaryScreen.Bounds.Height)
			{
				formHeight = Screen.PrimaryScreen.Bounds.Height - 30;
			}
			if (formLeft < 0)
			{
				formLeft = (Screen.PrimaryScreen.Bounds.Width - formWidth) / 2;
			}
			if (formTop < 0)
			{
				formTop = (Screen.PrimaryScreen.Bounds.Height - formHeight) / 2;
			}
			if (formTop > 0)
			{
				formTop = formTop * 2 / 3;
			}
			if (formLeft + formWidth > Screen.PrimaryScreen.Bounds.Width)
			{
				formLeft = (Screen.PrimaryScreen.Bounds.Width - formWidth) / 2;
			}
			if (formTop + formHeight > Screen.PrimaryScreen.Bounds.Height)
			{
				formTop = (Screen.PrimaryScreen.Bounds.Height - formHeight) / 2;
			}
			base.Top = formTop;
			base.Left = formLeft;
			base.Width = formWidth;
			base.Height = formHeight;
			if (FormState > 0)
			{
				base.WindowState = FormWindowState.Maximized;
			}
			splitContainerMain.SplitterDistance = Math.Max(splitContainerMain.Panel1MinSize, Math.Min(groupBox1.Height + LogicalToDeviceUnits(30), splitContainerMain.Height / 2));
			lyricsSplitPerMille = ((lyricsSplitPerMille is < 0 or > 1000) ? 520 : lyricsSplitPerMille);
			int lyricsSplitterDistance = splitContainer1.Width * lyricsSplitPerMille / 1000;
			if (lyricsSplitterDistance < splitContainer1.Panel1MinSize)
			{
				lyricsSplitterDistance = splitContainer1.Panel1MinSize;
			}
			splitContainer1.SplitterDistance = lyricsSplitterDistance;
			region2TabIndex = ((region2TabIndex is >= 0 and <= 1) ? region2TabIndex : 0);
			tabRightPane.SelectedIndex = region2TabIndex;
			BuildTempItems();
			sArray = Gf.SymbolsString.Split(',');
			InitMediaPlayer();
			BuildFolderList();
			ResetAll();
			SetWordWrap = RegUtil.GetRegValue("settings", Reg_FormWordWrap, 0) > 0;
			SetLyricsWordWrap(SetWordWrap);
			SetChordsMenu = RegUtil.GetRegValue("settings", Reg_FormSetChordsMenu, 0) > 0;
			SetMenuChordsMenu(SetChordsMenu);
			Gf.BuildFontsList(ComboFontName);
			Gf.BuildFontSizeList(ComboMainFontSize);
			Gf.BuildFontSizeList(ComboNotationFontSize);
			ComboFontName.Text = Gf.EditorFonts.SongMainName;
			ComboMainFontSize.Text = Gf.EditorFonts.SongMainSize.ToString();
			ComboNotationFontSize.Text = Gf.EditorFonts.SongNotationSize.ToString();
			InitFontsLists = false;
			ApplyFonts();
			EnableFontNameSize(EnableState: true);
			LoadLists();
			if (Gf.ValidSongID(initialSongId))
			{
				EnableFontNameSize(EnableState: false);
				IgnoreChange = true;
				LoadSong(initialSongId);
				IgnoreChange = false;
				tbLyrics1.Focus();
			}
			else if (initialFolder != "")
			{
				SongFolder.Text = initialFolder;
				SavedFolder = Gf.GetFolderNumber(SongFolder.Items[SongFolder.SelectedIndex].ToString()).ToString();
			}
			BuildEditHistoryMenuItems();
			EnableEditHistory();
			AddToEditHistory("D" + Convert.ToString(initialSongId));
			tbLyrics1.DragEnter += tbLyrics_DragEnter;
			tbLyrics1.DragDrop += tbLyrics1_DragDrop;
			tbLyrics2.DragEnter += tbLyrics_DragEnter;
			tbLyrics2.DragDrop += tbLyrics2_DragDrop;
			TrackBarVolume.Value = ((Gf.ListFormat.MediaVolume is >= 0 and <= 100) ? Gf.ListFormat.MediaVolume : 20);
			TimerTrack.Start();
			TimerEditRequest.Start();
			BeginInvoke(new MethodInvoker(focustbLyrics1));
			InitLoad = false;
		}

		private void tbLyrics_DragEnter(object sender, DragEventArgs e)
		{
			string itemType = DragDropItemType(e);
			if (itemType == DataFormats.FileDrop)
			{
				bool acceptDrop = true;
				string[] fileNames = (string[])e.Data.GetData(DataFormats.FileDrop);
				if (fileNames == null)
				{
					acceptDrop = false;
				}
				else
				{
					string strExt = Path.GetExtension(fileNames[0]).ToLower();
					if (strExt is not ".doc" and not ".docx" and not ".txt")
					{
						acceptDrop = false;
					}
				}

				e.Effect = (acceptDrop ? DragDropEffects.Copy : DragDropEffects.None);
			}
		}

		private void Menu_Save_Click(object sender, EventArgs e)
		{
			SaveBtn_Click();
		}

		private void Menu_SaveExit_Click(object sender, EventArgs e)
		{
			SaveExitBtn_Click();
		}

		private void Main_Save_Click(object sender, EventArgs e)
		{
			SaveBtn_Click();
		}

		private void Main_SaveExit_Click(object sender, EventArgs e)
		{
			SaveExitBtn_Click();
		}

		private void LoadLists()
		{
			Gf.LoadSongKeyCapoTiming(SongCapo, SongKey, SongTiming);
			Gf.PopulateLicenseAdministratorChoices(LicAdminInfo1, LicAdminInfo2);
		}

		private protected override void ResetAll()
		{
			Gf.InitialiseIndividualData(editItem1);
			Gf.InitialiseIndividualData(editItem2);
			CurSongID = -1;
			SongTitle.Text = "";
			SongTitle2.Text = "";
			InitSongTitle2 = "";
			WriterInfo.Text = "";
			BookReference.Text = "";
			UserReference.Text = "";
			CopyrightInfo.Text = "";
			LicAdminInfo1.Text = "";
			LicAdminInfo2.Text = "";
			tbLyrics1.Text = "";
			tbLyrics2.Text = "";
			SongNumber.Text = "";
			SongCapo.Text = "";
			SongKey.Text = "";
			SongTiming.Text = "";
			Lyrics1SavedNotations = "";
			Lyrics2SavedNotations = "";
			CombinedLyrics = "";
			CombinedNotations = "";
			VersesList.Items.Clear();
			OrderList.Items.Clear();
			Rotate_VersesList.Items.Clear();
			Rotate_OrderList.Items.Clear();
			Rotate_TimeTotal.MinDate = InitDateTime;
			Rotate_TimeTotal.Value = InitDateTime;
			CurMediaLength = 0.0;
			LabelDuration.Text = "00:00";
			if (PlayerOK)
			{
				DShowPlayer.newFilename = "";
			}
			OrderListSequence = "";
			LinkTitle2Pic.Visible = false;
			Title2IgnoreChange = false;
			for (int i = 0; i < 160; i++)
			{
				prevVersePresent[i] = false;
				VersePresent[i] = false;
			}
			tempSequenceCopied.Items.Clear();
			RotateString = "";
			Rotate_tbSourceLocation.Text = "";
			if (!Rotate_Equal.Checked)
			{
				Rotate_Equal.Checked = true;
			}
			else
			{
				MediaOption_Changed();
			}
			UpdateRotateTimePositions(1, 0, 0, "", UseRotateTimings: true, ResetAll: true);
			UpdateSavedStrings();
			ClearStack(0);
		}

		private void UpdateSavedStrings()
		{
			Lyrics1SavedCopy = tbLyrics1.Text;
			Lyrics2SavedCopy = tbLyrics2.Text;
			SavedTitle = SongTitle.Text;
			SavedTitle2 = SongTitle2.Text;
			SavedSongNumber = SongNumber.Text;
			SavedBookReference = BookReference.Text;
			SavedUserReference = UserReference.Text;
			SavedWriterInfo = WriterInfo.Text;
			SavedCopyrightInfo = CopyrightInfo.Text;
			SavedLicAdminInfo1 = LicAdminInfo1.Text;
			SavedLicAdminInfo2 = LicAdminInfo2.Text;
			SavedCapo = SongCapo.Text;
			SavedSongKey = SongKey.Text;
			SavedSongTiming = SongTiming.Text;
			SavedFolder = Gf.GetFolderNumber(SongFolder.Items[SongFolder.SelectedIndex].ToString()).ToString();
			SavedSequence = OrderListSequence;
			SavedRotateString = RotateString;
		}

		private protected override void ApplyFonts()
		{
			if (!InitFontsLists)
			{
				Gf.EditorFonts.SongMainSize = DataUtil.StringToInt(ComboMainFontSize.Text);
				if (Gf.EditorFonts.SongMainSize is < EditorFontOptions.MinSize or > EditorFontOptions.MaxSize)
				{
					Gf.EditorFonts.SongMainSize = 12;
				}
				Gf.EditorFonts.SongNotationSize = DataUtil.StringToInt(ComboNotationFontSize.Text);
				if (Gf.EditorFonts.SongNotationSize is < EditorFontOptions.MinSize or > EditorFontOptions.MaxSize)
				{
					Gf.EditorFonts.SongNotationSize = 10;
				}
				MainFont = Gf.GetNewFont(ComboFontName.Text, Gf.EditorFonts.SongMainSize, InBold: false, InItalic: false, InUnderline: false, ShowErrorMsg: false);
				Gf.EditorFonts.SongMainName = MainFont.Name;
				tbLyrics1.Font = MainFont;
				tbLyrics2.Font = MainFont;
				tbWorkspace.Font = MainFont;
				tbTempSpace.Font = MainFont;
				NotationFont = Gf.GetNewFont(Gf.EditorFonts.SongMainName, Gf.EditorFonts.SongNotationSize, InBold: false, InItalic: false, InUnderline: false, ShowErrorMsg: false);
				Gf.EditorFonts.SaveSongEditor();
			}
		}

		private protected override void GetExternalDocumentContents(string InFileName, int RegNum)
		{
			Cursor = Cursors.WaitCursor;
			string OutText = "";
			string OutText2 = "";
			string inLyrics = "";
			string newTitle = "";
			string newTitle2 = "";
			bool contentsLoaded = false;

			string strExt = Path.GetExtension(InFileName).ToLower();

			switch (strExt)
			{
				case ".doc":
				case ".docx":
					inLyrics = Gf.GetOfficeDocContents(InFileName);
					contentsLoaded = true;
					break;
				case ".txt":
					inLyrics = gfFileHelpers.LoadTextFile(InFileName, ShowErrorMsg: true);
					contentsLoaded = true;
					break;
			}
			if (contentsLoaded)
			{
				Gf.ExtractLyrics(inLyrics, "", ref OutText, ref Lyrics1SavedNotations, ref OutText2, ref Lyrics2SavedNotations);
				string region1Lyrics = "";
				string region2Lyrics = "";
				if (RegNum is 1 or 3)
				{
					newTitle = Gf.GetDisplayNameOnly(ref InFileName, UpdateByRef: false);
					region1Lyrics = OutText;
					region2Lyrics = OutText2;
				}
				else if (OutText2 != "")
				{
					region1Lyrics = OutText;
					region2Lyrics = OutText2;
				}
				else
				{
					region2Lyrics = OutText;
					if (SongTitle2.Text == "")
					{
						newTitle2 = Gf.GetDisplayNameOnly(ref InFileName, UpdateByRef: false);
					}
				}
				if (RegNum == 3 || (tbLyrics1.Text != "" && region1Lyrics != "") || (tbLyrics2.Text != "" && region2Lyrics != ""))
				{
					if (!NewItem())
					{
						Cursor = Cursors.Default;
						return;
					}
					SongTitle.Text = Gf.GetDisplayNameOnly(ref InFileName, UpdateByRef: false);
				}
				if (newTitle != "")
				{
					SongTitle.Text = newTitle;
				}
				if (newTitle2 != "")
				{
					SongTitle2.Text = newTitle2;
				}
				if (region1Lyrics != "")
				{
					tbLyrics1.Text = Gf.CombineLyricsAndNotations(region1Lyrics, Lyrics1SavedNotations, MainFont, NotationFont, tbWorkspace, tbTempSpace);
				}
				if (region2Lyrics != "")
				{
					tbLyrics2.Text = Gf.CombineLyricsAndNotations(region2Lyrics, Lyrics2SavedNotations, MainFont, NotationFont, tbWorkspace, tbTempSpace);
				}
			}
			Cursor = Cursors.Default;
		}

		public static void BuildListofNotationLines(RichTextBox InTextBox, ListView StoreNotationsList, ref string InLyricsOnly, int TotalLines)
		{
			ListViewItem listViewItem = new();
			int InMin = 0;
			int InMax = 0;
			InLyricsOnly = "";
			StoreNotationsList.Items.Clear();
			for (int i = 0; i <= TotalLines - 1; i++)
			{
				string lineText = InTextBox.Lines[i];
				bool isNotationLine = lineText.Contains('»');
				if (isNotationLine)
				{
					if (i < TotalLines - 1)
					{
						if (InTextBox.Lines[i + 1].Contains('»'))
						{
							isNotationLine = false;
						}
						else if (DataUtil.TrimEnd(InTextBox.Lines[i + 1]) == "")
						{
							isNotationLine = false;
						}
					}
					else
					{
						isNotationLine = false;
					}
				}
				listViewItem = StoreNotationsList.Items.Add(Convert.ToString(i));
				if (isNotationLine)
				{
					listViewItem.SubItems.Add("»");
					listViewItem.SubItems.Add("");
					continue;
				}
				listViewItem.SubItems.Add("");
				listViewItem.SubItems.Add("");
				Gf.GetMinMaxfromTextBox(InTextBox, i, ref InMin, ref InMax);
				lineText = DataUtil.Mid(InTextBox.Text, InMin, InMax - InMin + 1);
				InLyricsOnly = InLyricsOnly + lineText + ((i < TotalLines - 1) ? "\n" : "");
			}
			InLyricsOnly = InLyricsOnly.Replace(" »", "");
			InLyricsOnly = InLyricsOnly.Replace(" »", "");
			InLyricsOnly = InLyricsOnly.Replace("»", "");
		}

		public static void OldGetMinMaxfromTextBox(RichTextBox InBox, int InLineNumber, ref int InMin, ref int InMax)
		{
			string boxText = InBox.Text + "\n";
			InMax = -1;
			for (int i = 0; i <= InLineNumber; i++)
			{
				InMin = InMax + 1;
				InMax = boxText.IndexOf('\n', InMin);
				if (InMax < 0)
				{
					i = InLineNumber;
				}
			}
			InMax--;
		}

		public static bool FindNextNotation(RichTextBox IntextBox, ref int StartMusicCurPos, ref string MusicNotationName, ref System.Drawing.Point MusicNotationCoOrd, int MusicCurPosMin, int MusicCurPosMax)
		{
			bool inNotation = false;
			IntextBox.SelectionLength = 0;
			MusicNotationName = "";
			if (StartMusicCurPos > MusicCurPosMax - MusicCurPosMin + 1)
			{
				return false;
			}
			for (int i = StartMusicCurPos; i <= MusicCurPosMax - MusicCurPosMin + 1; i++)
			{
				string currentChar = DataUtil.Mid(IntextBox.Text, MusicCurPosMin + i, 1);
				if (currentChar is not " " and not "»")
				{
					if (!inNotation)
					{
						inNotation = true;
						int index = IntextBox.SelectionStart = MusicCurPosMin + i;
						MusicNotationCoOrd = IntextBox.GetPositionFromCharIndex(index);
						int notationX = MusicNotationCoOrd.X;
					}
					MusicNotationName += currentChar;
				}
				else if (inNotation)
				{
					StartMusicCurPos = i;
					return true;
				}
			}
			return false;
		}

		private void EnableEditHistory()
		{
			Gf.EditorHistory.Load();
			UpdateMenu_EditHistory();
		}

		private void AddToEditHistory(string InItemID)
		{
			if (Gf.EditorHistory.Add(InItemID))
			{
				UpdateMenu_EditHistory();
				Gf.EditorHistory.Save();
			}
		}

		private void UpdateMenu_EditHistory()
		{
			try
			{
				Gf.EditorHistory.Refresh();
				for (int i = 1; i < Gf.AbsoluteMaxHitoryItems; i++)
				{
					Menu_EditHistoryList.DropDownItems[i - 1].Text = i + " " + Gf.EditorHistory.Items[i].Title;
					Menu_EditHistoryList.DropDownItems[i - 1].Visible = i <= Gf.EditorHistory.Count;
				}
			}
			catch
			{
			}
		}

		private protected override void ClearErrorMessage(int Region)
		{
			if (Region is 0 or 1)
			{
				Gf.SetControlFont(LabeltbLyrics, new Font(LabeltbLyrics.Font, FontStyle.Regular));
				LabeltbLyrics.BackColor = label1.BackColor;
				LabeltbLyrics.Text = SetRightToLeft1 ? UiText.Get(nameof(FrmEditItem), "LyricsRegion1RightToLeft") : UiText.Get(nameof(FrmEditItem), "LyricsRegion1");
				ScreenBreak1Available = false;
			}
			if (Region is 0 or 2)
			{
				Gf.SetControlFont(LabeltbLyrics2, new Font(LabeltbLyrics2.Font, FontStyle.Regular));
				LabeltbLyrics2.BackColor = label1.BackColor;
				LabeltbLyrics2.Text = SetRightToLeft2 ? UiText.Get(nameof(FrmEditItem), "AdditionalLyricsRightToLeft") : UiText.Get(nameof(FrmEditItem), "AdditionalLyrics");
				ScreenBreak2Available = false;
			}
		}

		private protected override DialogResult ActionBeforeNextEvent()
		{
			if (!ChangesMade())
			{
				return DialogResult.Yes;
			}
			string prompt = (CurSongID >= 0) ? UiText.Format(nameof(FrmEditItem), "SaveChangesPrompt", SongTitle.Text) : UiText.Format(nameof(FrmEditItem), "SaveNewItemPrompt", SongTitle.Text);
			switch (MessageBox.Show(prompt, "", MessageBoxButtons.YesNoCancel))
			{
			case DialogResult.Yes:
				SaveBtn_Click();
				if (!ChangesMade())
				{
					return DialogResult.Yes;
				}
				return DialogResult.Cancel;
			case DialogResult.No:
				return DialogResult.No;
			default:
				return DialogResult.Cancel;
			}
		}

		private bool ChangesMade()
		{
			if (tbLyrics1.Text != Lyrics1SavedCopy || tbLyrics2.Text != Lyrics2SavedCopy || SongTitle.Text != SavedTitle || SongTitle2.Text != SavedTitle2 || SongNumber.Text != SavedSongNumber || BookReference.Text != SavedBookReference || UserReference.Text != SavedUserReference || WriterInfo.Text != SavedWriterInfo || CopyrightInfo.Text != SavedCopyrightInfo || LicAdminInfo1.Text != SavedLicAdminInfo1 || LicAdminInfo2.Text != SavedLicAdminInfo2 || SongKey.Text != SavedSongKey || SongTiming.Text != SavedSongTiming || SongCapo.Text != SavedCapo || GenerateRotateString() != SavedRotateString || Gf.GetFolderNumber(SongFolder.Items[SongFolder.SelectedIndex].ToString()) != DataUtil.StringToInt(SavedFolder) || OrderListSequence != SavedSequence)
			{
				return true;
			}
			return false;
		}

		private bool SaveBtn_Click()
		{
			ClearErrorMessage(0);
			Cursor = Cursors.WaitCursor;
			if (ValidateAllDetails())
			{
				SaveSong();
				Cursor = Cursors.Default;
				return true;
			}
			Cursor = Cursors.Default;
			return false;
		}

		private void SaveExitBtn_Click()
		{
			if (SaveBtn_Click())
			{
				QuitEditor();
			}
		}

		private void SaveSong()
		{
			ClearErrorMessage(0);
			if (!Gf.ValidateDB(DatabaseType.Songs))
			{
				return;
			}
			bool itemSaved = false;
			bool isNew = CurSongID < 0;
			string title = DataUtil.Left(SongTitle.Text, 100);
			int folder = Gf.GetFolderNumber(SongFolder.Items[SongFolder.SelectedIndex].ToString());
			editItem1.Title = title;
			editItem1.Title2 = SongTitle2.Text;
			editItem1.SongNumber = DataUtil.StringToInt(SongNumber.Text);
			editItem1.FolderNo = folder;
			editItem1.CompleteLyrics = CombinedLyrics;
			editItem1.Notations = CombinedNotations;
			editItem1.SongSequence = OrderListSequence;
			editItem1.Writer = WriterInfo.Text;
			editItem1.Copyright = CopyrightInfo.Text;
			editItem1.Category = "";
			editItem1.Timing = SongTiming.Text;
			editItem1.MusicKey = SongKey.Text;
			editItem1.Capo = StoredCapo(SongCapo);
			editItem1.Show_LicAdminInfo1 = LicAdminInfo1.Text;
			editItem1.Show_LicAdminInfo2 = LicAdminInfo2.Text;
			editItem1.Book_Reference = BookReference.Text;
			editItem1.User_Reference = UserReference.Text;
			editItem1.RotateString = GenerateRotateString();
			editItem1.Settings = Gf.CombineSettings(editItem1);
			if (isNew)
			{
				if (SongNumber.Text == "")
				{
					SongNumber.Text = "0";
				}
				int newSongID = Gf.InsertItemIntoDatabase(Gf.Paths.MainDbConnection, editItem1.Title, editItem1.Title2, editItem1.SongNumber, editItem1.FolderNo, editItem1.CompleteLyrics, editItem1.SongSequence, editItem1.Writer, editItem1.Copyright, editItem1.Capo, editItem1.Timing, editItem1.MusicKey, editItem1.Notations, "", editItem1.Show_LicAdminInfo1, editItem1.Show_LicAdminInfo2, editItem1.Book_Reference, editItem1.User_Reference, editItem1.Settings, editItem1.Format.FormatString);
				if (newSongID > 0)
				{
					itemSaved = true;
					CurSongID = newSongID;
				}
			}
			else
			{
				Gf.LoadDBFormatString(editItem1);
				itemSaved = Gf.UpdateDatabaseItem(Gf.Paths.MainDbConnection, CurSongID, editItem1.Title, editItem1.Title2, editItem1.SongNumber, editItem1.FolderNo, editItem1.CompleteLyrics, editItem1.SongSequence, editItem1.Writer, editItem1.Copyright, editItem1.Capo, editItem1.Timing, editItem1.MusicKey, editItem1.Notations, "", editItem1.Show_LicAdminInfo1, editItem1.Show_LicAdminInfo2, editItem1.Book_Reference, editItem1.User_Reference, editItem1.Settings, editItem1.Format.DBStoredFormat);
			}
			if (itemSaved)
			{
				ShowMessage(1, UiText.Get(nameof(FrmEditItem), "SongSaved"));
			}
			else
			{
				ShowMessage(1, UiText.Get(nameof(FrmEditItem), "SaveFailed"));
			}
			// (compared with the strings of the last save before they are replaced)
			bool titleChanged = itemSaved && !isNew && SongTitle.Text != SavedTitle;
			bool folderChanged = itemSaved && !isNew && folder != DataUtil.StringToInt(SavedFolder);
			RotateString = editItem1.RotateString;
			// A failed save keeps the changes unsaved, so closing still asks to save them.
			if (itemSaved)
			{
				UpdateSavedStrings();
			}
			AddToEditHistory("D" + CurSongID);
			ItemChanged?.Invoke(new EditorItemChange(CurSongID, isNew, titleChanged, folderChanged, title, folder));
		}

		private void LoadSong(int InDB_CurSongID)
		{
			if (Gf.ValidateDB(DatabaseType.Songs) && Gf.ValidSongID(InDB_CurSongID))
			{
				ResetAll();
				CurSongID = InDB_CurSongID;
				string OutText = "";
				string OutText2 = "";
				Gf.InitialiseIndividualData(editItem1);
				Gf.LoadIndividualData(editItem1, "D" + InDB_CurSongID, "", 1);
				editItem1.Show_LicAdminInfo1 = editItem1.In_LicAdminInfo1;
				editItem1.Show_LicAdminInfo2 = editItem1.In_LicAdminInfo2;
				SongTitle.Text = editItem1.Title;
				SelectSongFolder(SongFolder, editItem1.FolderNo, Gf.Folders[editItem1.FolderNo].Name);
				Title2IgnoreChange = true;
				SongTitle2.Text = editItem1.Title2;
				SongNumber.Text = editItem1.SongNumber.ToString();
				BookReference.Text = editItem1.Book_Reference;
				UserReference.Text = editItem1.User_Reference;
				InitSongTitle2 = SongTitle.Text;
				CopyrightInfo.Text = editItem1.Copyright;
				LicAdminInfo1.Text = editItem1.Show_LicAdminInfo1;
				LicAdminInfo2.Text = editItem1.Show_LicAdminInfo2;
				WriterInfo.Text = editItem1.Writer;
				OrderListSequence = editItem1.SongSequence;
				string capoText = editItem1.Capo.ToString();
				SongCapo.Text = ((capoText is "" or "-1") ? "" : Gf.CapoItemText(capoText));
				if (SongCapo.Text == "")
				{
					SongCapo.SelectedIndex = 0;
				}
				SongTiming.Text = editItem1.Timing;
				SongKey.Text = editItem1.MusicKey;
				Lyrics1SavedNotations = editItem1.Notations;
				Gf.ExtractLyrics(editItem1.CompleteLyrics, Lyrics1SavedNotations, ref OutText, ref Lyrics1SavedNotations, ref OutText2, ref Lyrics2SavedNotations);
				InitLoad = true;
				tbLyrics1.Text = Gf.CombineLyricsAndNotations(OutText, Lyrics1SavedNotations, MainFont, NotationFont, tbWorkspace, tbTempSpace);
				tbLyrics2.Text = Gf.CombineLyricsAndNotations(OutText2, Lyrics2SavedNotations, MainFont, NotationFont, tbWorkspace, tbTempSpace);
				InitLoad = false;
				UpdateVersesList();
				IgnoreChange = true;
				Gf.FormatEditorLyrics(tbLyrics1, ref formattedLyrics1, sArray, MainFont, NotationFont, formatAll: true);
				Gf.FormatEditorLyrics(tbLyrics2, ref formattedLyrics2, sArray, MainFont, NotationFont, formatAll: true);
				IgnoreChange = false;
				RotateString = editItem1.RotateString;
				OrderList.Items.Clear();
				Rotate_OrderList.Items.Clear();
				Rotate_tbSourceLocation.Text = Gf.GetMediaFileName(SongTitle.Text, SongTitle2.Text);
				ListViewItem listViewItem = new();
				if (OrderListSequence.Length > 0)
				{
					try
					{
						for (int i = 0; i < OrderListSequence.Length; i++)
						{
							int verseIndex = OrderListSequence[i];
							listViewItem = OrderList.Items.Add(Gf.VerseTitle[verseIndex]);
							listViewItem.SubItems.Add(verseIndex.ToString());
						}
					}
					catch
					{
					}
				}
				if (editItem1.RotateSequence.Length > 0)
				{
					try
					{
						for (int i = 0; i < editItem1.RotateSequence.Length; i++)
						{
							int verseIndex = editItem1.RotateSequence[i];
							listViewItem = Rotate_OrderList.Items.Add(Gf.VerseTitle[verseIndex]);
							listViewItem.SubItems.Add(verseIndex.ToString());
						}
					}
					catch
					{
					}
				}
				UpdateRotateTimePositions(editItem1.RotateStyle, editItem1.RotateGap, editItem1.RotateTotal, editItem1.RotateTimings, UseRotateTimings: true, ResetAll: false);
				UpdateSavedStrings();
				Title2IgnoreChange = false;
				SongTitle2_Change();
				tbLyrics1.Focus();
				tbLyrics1.SelectionLength = 0;
				ClearStack(0);
			}
		}

		// -1 is "no capo". A new song is reset before the list is filled and has nothing selected (index -1);
		// it was stored as -2.
		internal static int StoredCapo(ComboBox capo) => Math.Max(capo.SelectedIndex, 0) - 1;

		// The list only holds folders in use and ignores a name it does not have: a song from any other folder
		// was shown with the first folder, and saving moved it there.
		internal static void SelectSongFolder(ComboBox folders, int folderNo, string folderName)
		{
			if (folderNo > 0 && !string.IsNullOrEmpty(folderName) && !folders.Items.Contains(folderName))
			{
				folders.Items.Add(folderName);
			}
			folders.Text = folderName;
		}

		private bool ValidateAllDetails()
		{
			if (!ValidateTitles())
			{
				return false;
			}
			if (!ValidateSequence())
			{
				return false;
			}
			int selectionStart = tbLyrics1.SelectionStart;
			int selectionStart2 = tbLyrics2.SelectionStart;
			if (!ValidateContents())
			{
				return false;
			}
			Gf.ReadEditorNotations(tbLyrics1, out Lyrics1SavedNotations, out Lyrics1Only);
			Gf.ReadEditorNotations(tbLyrics2, out Lyrics2SavedNotations, out Lyrics2Only);
			tbLyrics1.SelectionStart = selectionStart;
			tbLyrics1.SelectionLength = 0;
			tbLyrics1.ScrollToCaret();
			tbLyrics2.SelectionStart = selectionStart2;
			tbLyrics2.SelectionLength = 0;
			tbLyrics2.ScrollToCaret();
			editItem1.CompleteLyrics = Lyrics1Only;
			editItem1.Notations = Lyrics1SavedNotations;
			editItem1.OriginalNotations = Lyrics1SavedNotations;
			editItem2.CompleteLyrics = Lyrics2Only;
			editItem2.Notations = Lyrics2SavedNotations;
			editItem2.OriginalNotations = Lyrics2SavedNotations;
			Gf.Merge_Songs(editItem1, editItem2, ref CombinedLyrics, ref CombinedNotations);
			return true;
		}

		private bool ValidateTitles()
		{
			if (DataUtil.Trim(SongTitle.Text) == "")
			{
				ShowMessage(1, UiText.Get(nameof(FrmEditItem), "NoSongTitle"));
				return false;
			}
			if (!Gf.ValidateTitleDetails(SongTitle.Text, UiText.Get(nameof(FrmEditItem), "FieldSongTitle")))
			{
				return false;
			}
			if (!Gf.ValidateTitleDetails(SongTitle2.Text, UiText.Get(nameof(FrmEditItem), "FieldLinkTitle")))
			{
				return false;
			}
			if (!Gf.ValidateTitleDetails(CopyrightInfo.Text, UiText.Get(nameof(FrmEditItem), "FieldCopyright")))
			{
				return false;
			}
			if (!Gf.ValidateTitleDetails(BookReference.Text, UiText.Get(nameof(FrmEditItem), "FieldBookReference")))
			{
				return false;
			}
			if (!Gf.ValidateTitleDetails(WriterInfo.Text, UiText.Get(nameof(FrmEditItem), "FieldWriter")))
			{
				return false;
			}
			if (SongNumber.Text != "")
			{
				int songNumber = DataUtil.StringToInt(SongNumber.Text, Minus1IfBlank: true);
				if (songNumber < 0)
				{
					MessageBox.Show(UiText.Get(nameof(FrmEditItem), "SongNumberNotNumeric"));
					return false;
				}
			}
			if ((tbLyrics1.TextLength < 1) && (tbLyrics2.TextLength < 1))
			{
				ShowMessage(1, UiText.Get(nameof(FrmEditItem), "NoLyricsToSave"));
				return false;
			}
			return true;
		}

		private protected override bool ValidateContents(RichTextBox InTextBox, int Region)
		{
			IgnoreChange = true;
			InTextBox.Text = InTextBox.Text.Replace("\r\n", "\n");
			if (Region == 1)
			{
				Gf.FormatEditorLyrics(tbLyrics1, ref formattedLyrics1, sArray, MainFont, NotationFont, formatAll: true);
			}
			else
			{
				Gf.FormatEditorLyrics(tbLyrics2, ref formattedLyrics2, sArray, MainFont, NotationFont, formatAll: true);
			}
			IgnoreChange = false;
			bool keepScanning = true;
			bool duplicateFound = false;
			int verseIndex = 0;
			while (keepScanning)
			{
				if (VersePresent[verseIndex])
				{
					int symbolPos = InTextBox.Text.IndexOf(Gf.VerseSymbol[verseIndex]);
					if (symbolPos is >= 0 and not 0)
					{
						if (DataUtil.Mid(InTextBox.Text, symbolPos - 1, 1) != "\n")
						{
							Gf.ClipboardPasteTextBox(InTextBox, symbolPos - 1, "\r\n\r\n");
							symbolPos = InTextBox.SelectionStart + 1;
						}
						symbolPos += Gf.VerseSymbol[verseIndex].Length;
						if (DataUtil.Mid(InTextBox.Text, symbolPos, 1) != "\n")
						{
							Gf.ClipboardPasteTextBox(InTextBox, symbolPos, "\r\n\r\n");
							symbolPos = InTextBox.SelectionStart + 1;
						}
					}
				}
				verseIndex++;
				if (verseIndex > 150)
				{
					keepScanning = false;
				}
			}
			tbWorkspace.Text = InTextBox.Text.Replace("\r\n", "\n");
			int region2IndicatorPos = tbWorkspace.Text.IndexOf(Gf.VerseSymbol[150]);
			if (region2IndicatorPos >= 0)
			{
				ShowMessage(Region, UiText.Get(nameof(FrmEditItem), "Region2NotPermitted"));
				InTextBox.Focus();
				InTextBox.SelectionStart = region2IndicatorPos;
				InTextBox.SelectionLength = Gf.VerseSymbol[150].Length;
				return false;
			}
			keepScanning = true;
			duplicateFound = false;
			verseIndex = 0;
			int missingVerse = -1;
			int firstVerseIndex = -1;
			int firstVersePos = int.MaxValue;
			int foundIndicator = 0;
			while (verseIndex < 160 && keepScanning)
			{
				if (VersePresent[verseIndex])
				{
					int symbolPos = tbWorkspace.Text.IndexOf(Gf.VerseSymbol[verseIndex]);
					if (symbolPos >= 0)
					{
						// The screen break (151) is no heading: an empty first line hid the lyrics above the first heading,
						// and the pane was stored as text this check refuses the next time.
						if (symbolPos < firstVersePos && verseIndex <= 112)
						{
							firstVersePos = symbolPos;
							firstVerseIndex = verseIndex;
						}
						if (verseIndex is >= 0 and <= 112)
						{
							int duplicatePos = tbWorkspace.Text.IndexOf(Gf.VerseSymbol[verseIndex], symbolPos + Gf.VerseSymbol[verseIndex].Length);
							if (duplicatePos >= 0)
							{
								duplicateFound = true;
							}
							if (verseIndex is > 1 and < 100)
							{
								if (!VersePresent[verseIndex - 1] && missingVerse < 0)
								{
									missingVerse = verseIndex - 1;
								}
								if (foundIndicator < 1)
								{
									foundIndicator = 1;
								}
							}
							else
							{
								foundIndicator = verseIndex;
							}
						}
					}
				}
				if (duplicateFound)
				{
					keepScanning = false;
					continue;
				}
				verseIndex++;
			}
			if (duplicateFound)
			{
				int symbolPos = -1;
				int duplicatePos = -1;
				for (int i = 0; i <= tbWorkspace.TextLength; i++)
				{
					tbWorkspace.SelectionStart = i;
					tbWorkspace.SelectionLength = Gf.VerseSymbol[verseIndex].Length;
					if (tbWorkspace.SelectedText == Gf.VerseSymbol[verseIndex])
					{
						if (symbolPos < 0)
						{
							symbolPos = i;
							continue;
						}
						duplicatePos = i;
						i = tbWorkspace.TextLength;
					}
				}
				if (verseIndex is > 0 and < 13)
				{
					ShowMessage(Region, UiText.Format(nameof(FrmEditItem), "DuplicateVerse", Gf.VerseTitle[verseIndex]));
				}
				else
				{
					ShowMessage(Region, UiText.Format(nameof(FrmEditItem), "DuplicateIndicator", Gf.VerseTitle[verseIndex]));
				}
				InTextBox.Focus();
				InTextBox.SelectionStart = duplicatePos;
				InTextBox.SelectionLength = Gf.VerseSymbol[verseIndex].Length;
				return false;
			}
			if (missingVerse > 0)
			{
				ShowMessage(Region, UiText.Format(nameof(FrmEditItem), "VerseMissing", missingVerse));
				return false;
			}
			if (foundIndicator > 0 && tbWorkspace.Text.AsSpan(0, firstVersePos).Trim('\n').Length > 0)
			{
				if (firstVerseIndex is > 0 and < 13)
				{
					ShowMessage(Region, UiText.Format(nameof(FrmEditItem), "IndicatorRequiredBeforeVerse", firstVerseIndex));
				}
				else
				{
					ShowMessage(Region, UiText.Format(nameof(FrmEditItem), "IndicatorRequiredBefore", Gf.VerseTitle[firstVerseIndex]));
				}
				return false;
			}
			ClearErrorMessage(Region);
			return true;
		}

		private void FrmEditItem_Resize(object sender, EventArgs e)
		{
			SetTopPanel();
			SetRotatePanel();
		}

		private protected override void ResizeTitleFields()
		{
			SongTitle.Width = panel8.Left - SongTitle.Left - 7;
			WriterInfo.Width = SongTitle.Width;
			CopyrightInfo.Width = SongTitle.Width;
			SongTitle2.Width = SongTitle.Width - (panelLinkTitle2Lookup.Width + LinkTitle2Pic.Width) - 3;
			LinkTitle2Pic.Left = SongTitle.Left + SongTitle2.Width + 3;
			panelLinkTitle2Lookup.Left = LinkTitle2Pic.Left + LinkTitle2Pic.Width;
			Btn_Title.Left = SongTitle.Left + SongTitle.Width - Btn_Title.Width;
			Btn_Title2.Left = SongTitle2.Left + SongTitle2.Width - Btn_Title2.Width;
			Btn_Writer.Left = WriterInfo.Left + WriterInfo.Width - Btn_Writer.Width;
			Btn_Copyright.Left = CopyrightInfo.Left + CopyrightInfo.Width - Btn_Copyright.Width;
			UserReference.Width = (Btn_UserRef.Visible ? (162 - Btn_UserRef.Width) : 162);
			BookReference.Width = (Btn_BookRef.Visible ? (162 - Btn_BookRef.Width) : 162);
			SongTitle.Width -= (Btn_Title.Visible ? Btn_Title.Width : 0);
			SongTitle2.Width -= (Btn_Title2.Visible ? Btn_Title2.Width : 0);
			WriterInfo.Width -= (Btn_Writer.Visible ? Btn_Writer.Width : 0);
			CopyrightInfo.Width -= (Btn_Copyright.Visible ? Btn_Copyright.Width : 0);
		}

		private void Title_TextChanged(object sender, EventArgs e)
		{
			ClearErrorMessage(0);
		}

		private void FrmEditItem_FormClosing(object sender, FormClosingEventArgs e)
		{
			if (!FormCanClose)
			{
				ClearErrorMessage(0);
				Save_FormPos_To_Registry();
				if (ActionBeforeNextEvent() == DialogResult.Cancel)
				{
					e.Cancel = true;
					return;
				}
			}
			try
			{
				DShowPlayer.TidyUp();
				TimerEditRequest.Stop();
				ApplyPlayControls(ControlsBtn.Closebtn);
				TimerTrack.Stop();
				TimerFast.Stop();
			}
			catch
			{
			}
		}

		private protected override void Menu_EditHistory_Click(object sender, EventArgs e)
		{
			try
			{
				ToolStripMenuItem toolStripMenuItem = (ToolStripMenuItem)sender;
				int historyIndex = DataUtil.ObjToInt(toolStripMenuItem.Tag) + 1;
				if (ActionBeforeNextEvent() != DialogResult.Cancel)
				{
					int songId = DataUtil.StringToInt(DataUtil.Mid(Gf.EditorHistory.Items[historyIndex].Id, 1));
					LoadSong(songId);
					AddToEditHistory("D" + songId);
					ItemChanged?.Invoke(new EditorItemChange(songId, IsNew: false, TitleChanged: false, FolderChanged: false, "", 0));
				}
			}
			catch
			{
			}
		}

		/// <summary>FrmMain asks the open window for a song (songId &gt; 0) or a new one.</summary>
		internal void Request(int songId)
		{
			ClearErrorMessage(0);
			if (base.WindowState == FormWindowState.Minimized)
			{
				base.WindowState = FormWindowState.Normal;
			}
			base.TopMost = true;
			Focus();
			base.TopMost = false;
			if (songId > 0)
			{
				if (ActionBeforeNextEvent() == DialogResult.Cancel)
				{
					return;
				}
				LoadSong(songId);
				AddToEditHistory("D" + songId);
			}
			else
			{
				NewItem();
			}
		}

		private void TimerEditRequest_Tick(object sender, EventArgs e)
		{
			if (appliedMaxItemsChanges != EditHistory.MaxItemsChanges)
			{
				appliedMaxItemsChanges = EditHistory.MaxItemsChanges;
				Gf.EditorHistory.Save();
				UpdateMenu_EditHistory();
			}
		}

		            }

/// <summary>What FrmEditItem saved or opened: the song, and for a save whether it is new and whether its title or folder changed.</summary>
internal readonly record struct EditorItemChange(int ItemId, bool IsNew, bool TitleChanged, bool FolderChanged, string Title, int Folder);
