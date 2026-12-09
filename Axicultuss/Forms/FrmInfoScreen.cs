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

	public partial class FrmInfoScreen : LyricsEditorForm
	{
		private static int InfoNotationFontSize = 10;

		private string SavedFileName;

		private string ThisItemFileName = "";

		private string[] Info_HeaderData = new string[255];

		private string CurFileName = "";

		private string PreviousFileDir = "";

		// The file to open ("*NEW*>folder>title" for a new item), or "".
		private readonly string initialFile;

		// Set when FrmMain sent this item's format with a new background: saves then store the image again.
		private bool loadNewBackground;

		/// <summary>An item was saved (true) or opened from the edit history (false): FrmMain updates its lists.</summary>
		internal event Action<string, bool> ItemChanged;

		// (tests make the window with no file: Activator.CreateInstance needs a parameterless constructor)
		public FrmInfoScreen() : this("")
		{
		}

		// The info screen being edited and its second-language lyrics.
		private readonly SongSettings infoItem1 = new(), infoItem2 = new();

		public FrmInfoScreen(string fileName) : base("InfoScreenDB")
		{
			infoItem1.Initialise();
			infoItem2.Initialise();
			initialFile = fileName;
			InitializeComponent();
			UiText.ApplyTo(this);
			popupHelper = new PopupWindowHelper();
			popupHelper.PopupClosed += popupHelper_PopupClosed;
			RegionSlideNavigation.Apply(SyncBtnUp, SyncBtnDown);
			ConfigureEditorLayout();
			tbLyrics1.Focus();
		}

		private void FrmInfoScreen_Load(object sender, EventArgs e)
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
			ShowAllButtons(DataUtil.ObjToInt(RegUtil.GetRegValue("settings", "InfoMainShowAllButtons", 0)) > 0);
			Gf.BuildFontsList(ComboFontName);
			Gf.BuildFontSizeList(ComboMainFontSize);
			Gf.BuildFontSizeList(ComboNotationFontSize);
			ComboFontName.Text = Gf.EditorFonts.InfoMainName;
			ComboMainFontSize.Text = Gf.EditorFonts.InfoMainSize.ToString();
			ComboNotationFontSize.Text = InfoNotationFontSize.ToString();
			InitFontsLists = false;
			ApplyFonts();
			EnableFontNameSize(EnableState: true);
			LoadLists();
			BuildEditHistoryMenuItems();
			EnableEditHistory();
			if (initialFile != "")
			{
				CurFileName = initialFile;
				if (DataUtil.Left(initialFile, "*NEW*".Length) == "*NEW*")
				{
					string newItemSpec = CurFileName;
					if (NewItem())
					{
						DataUtil.ExtractOneInfo(ref newItemSpec, '>');
						string folderNumberText = DataUtil.ExtractOneInfo(ref newItemSpec, '>');
						if (DataUtil.StringToInt(folderNumberText) < 1)
						{
							folderNumberText = "1";
						}
						SongFolder.Text = Gf.Folders[DataUtil.StringToInt(folderNumberText)].Name;
						SongTitle.Text = DataUtil.ExtractOneInfo(ref newItemSpec, '>');
						tbLyrics1.Paste();
					}
				}
				else
				{
					LoadInfoScreen(CurFileName);
					AddToEditHistory("I" + CurFileName);
				}
			}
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

		/// <summary>
		/// Shows the copy cursor when a supported document file is dragged over a lyrics box.
		/// </summary>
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
				e.Effect = acceptDrop ? DragDropEffects.Copy : DragDropEffects.None;
			}
		}

		private void R1Btn_Click(object sender, EventArgs e)
		{
			InsertingPresetItem = true;
			Button button = (Button)sender;
			Gf.InsertIndicator(tbLyrics1, DataUtil.ObjToInt(button.Tag));
			InsertingPresetItem = false;
			Lyrics_TextChanged(1);
		}

		private void R2Btn_Click(object sender, EventArgs e)
		{
			InsertingPresetItem = true;
			Button button = (Button)sender;
			Gf.InsertIndicator(tbLyrics2, DataUtil.ObjToInt(button.Tag));
			InsertingPresetItem = false;
			Lyrics_TextChanged(2);
		}

		private void Menu_Save_Click(object sender, EventArgs e)
		{
			SaveBtn_Click(UseDialog: false);
		}

		private void Menu_SaveAs_Click(object sender, EventArgs e)
		{
			SaveBtn_Click(UseDialog: true);
		}

		private void Menu_SaveExit_Click(object sender, EventArgs e)
		{
			SaveExitBtn_Click(UseDialog: false);
		}

		private void Menu_ShowAllButtons_Click(object sender, EventArgs e)
		{
			ShowAllButtons(Menu_ShowAllButtons.Checked);
		}

		private void Main_Save_Click(object sender, EventArgs e)
		{
			SaveBtn_Click(UseDialog: false);
		}

		private void Main_SaveExit_Click(object sender, EventArgs e)
		{
			SaveExitBtn_Click(UseDialog: false);
		}

		private void LoadLists()
		{
			SongCapo.Items.Clear();
			SongCapo.Items.Add("");
			for (int fret = 0; fret <= 11; fret++)
			{
				SongCapo.Items.Add(Gf.CapoItemText(fret));
			}
			SongKey.Items.Clear();
			SongKey.Items.Add("");
			SongKey.Items.Add("A");
			SongKey.Items.Add("B");
			SongKey.Items.Add("C");
			SongKey.Items.Add("D");
			SongKey.Items.Add("E");
			SongKey.Items.Add("F");
			SongKey.Items.Add("G");
			SongKey.Items.Add("Am");
			SongKey.Items.Add("Bm");
			SongKey.Items.Add("Cm");
			SongKey.Items.Add("Dm");
			SongKey.Items.Add("Em");
			SongKey.Items.Add("Fm");
			SongKey.Items.Add("Gm");
			SongKey.Items.Add("Ab");
			SongKey.Items.Add("Bb");
			SongKey.Items.Add("Db");
			SongKey.Items.Add("Eb");
			SongKey.Items.Add("Gb");
			SongKey.Items.Add("Abm");
			SongKey.Items.Add("Bbm");
			SongKey.Items.Add("Dbm");
			SongKey.Items.Add("Ebm");
			SongKey.Items.Add("Gbm");
			SongKey.Items.Add("F#");
			SongKey.Items.Add("F#m");
			SongTiming.Items.Clear();
			SongTiming.Items.Add("");
			SongTiming.Items.Add("3/4");
			SongTiming.Items.Add("4/4");
			Gf.PopulateLicenseAdministratorChoices(LicAdminInfo1, LicAdminInfo2);
		}

		private protected override void ResetAll()
		{
			Gf.InitialiseIndividualData(infoItem1);
			Gf.InitialiseIndividualData(infoItem2);
			ThisItemFileName = "";
			CurFileName = "";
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
			toolStripStatusLabel1.Text = "";
		}

		private void UpdateSavedStrings()
		{
			Lyrics1SavedCopy = tbLyrics1.Text;
			Lyrics2SavedCopy = tbLyrics2.Text;
			SavedFileName = ThisItemFileName;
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
			SavedRotateString = GenerateRotateString();
		}

		private protected override void ApplyFonts()
		{
			if (!InitFontsLists)
			{
				Gf.EditorFonts.InfoMainSize = DataUtil.StringToInt(ComboMainFontSize.Text);
				if (Gf.EditorFonts.InfoMainSize is < EditorFontOptions.MinSize or > EditorFontOptions.MaxSize)
				{
					Gf.EditorFonts.InfoMainSize = 12;
				}
				InfoNotationFontSize = DataUtil.StringToInt(ComboNotationFontSize.Text);
				if (InfoNotationFontSize is < EditorFontOptions.MinSize or > EditorFontOptions.MaxSize)
				{
					InfoNotationFontSize = 10;
				}
				MainFont = Gf.GetNewFont(ComboFontName.Text, Gf.EditorFonts.InfoMainSize, InBold: false, InItalic: false, InUnderline: false, ShowErrorMsg: false);
				Gf.EditorFonts.InfoMainName = MainFont.Name;
				tbLyrics1.Font = MainFont;
				tbLyrics2.Font = MainFont;
				tbWorkspace.Font = MainFont;
				tbTempSpace.Font = MainFont;
				NotationFont = Gf.GetNewFont(Gf.EditorFonts.InfoMainName, InfoNotationFontSize, InBold: false, InItalic: false, InUnderline: false, ShowErrorMsg: false);
				Gf.EditorFonts.SaveInfoScreen();
			}
		}

		/// <summary>
		/// Loads lyrics from a .doc, .docx or .txt file into region 1, region 2, or a new item (RegNum 3).
		/// </summary>
		private protected override void GetExternalDocumentContents(string InFileName, int RegNum)
		{
			Cursor = Cursors.WaitCursor;
			string OutText = "";
			string OutText2 = "";
			string inLyrics = "";
			string newTitle = "";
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
					SongTitle.Text = Gf.GetDisplayNameOnly(ref InFileName, UpdateByRef: false);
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
				Gf.GetMinMaxfromTextBox(InTextBox, Convert.ToInt32(i), ref InMin, ref InMax);
				lineText = DataUtil.Mid(InTextBox.Text, InMin, InMax - InMin + 1);
				InLyricsOnly = InLyricsOnly + lineText + ((i < TotalLines - 1) ? "\n" : "");
			}
			InLyricsOnly = InLyricsOnly.Replace(" »", "");
			InLyricsOnly = InLyricsOnly.Replace(" »", "");
			InLyricsOnly = InLyricsOnly.Replace("»", "");
		}

		public static void oldGetMinMaxfromTextBox(RichTextBox InBox, int InLineNumber, ref int InMin, ref int InMax)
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

		public static bool FindNextNotation(RichTextBox IntextBox, ref int StartMusicCurPos, ref string MusicNotationName, ref Point MusicNotationCoOrd, int MusicCurPosMin, int MusicCurPosMax)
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
			Gf.InfoScreenHistory.Load();
			UpdateMenu_EditHistory();
		}

		private void AddToEditHistory(string InItemID)
		{
			if (Gf.InfoScreenHistory.Add(InItemID))
			{
				UpdateMenu_EditHistory();
				Gf.InfoScreenHistory.Save();
			}
		}

		private void UpdateMenu_EditHistory()
		{
			try
			{
				Gf.InfoScreenHistory.Refresh();
				for (int i = 1; i < Gf.AbsoluteMaxHitoryItems; i++)
				{
					Menu_EditHistoryList.DropDownItems[i - 1].Text = i + " " + Gf.InfoScreenHistory.Items[i].Title;
					Menu_EditHistoryList.DropDownItems[i - 1].Visible = i <= Gf.InfoScreenHistory.Count;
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
				LabeltbLyrics.BackColor = label2.BackColor;
				LabeltbLyrics.Text = SetRightToLeft1 ? UiText.Get(nameof(FrmInfoScreen), "Region1RightToLeft") : UiText.Get(nameof(FrmInfoScreen), "Region1");
				ScreenBreak1Available = false;
			}
			if (Region is 0 or 2)
			{
				Gf.SetControlFont(LabeltbLyrics2, new Font(LabeltbLyrics2.Font, FontStyle.Regular));
				LabeltbLyrics2.BackColor = label2.BackColor;
				LabeltbLyrics2.Text = SetRightToLeft2 ? UiText.Get(nameof(FrmInfoScreen), "Region2RightToLeft") : UiText.Get(nameof(FrmInfoScreen), "Region2");
				ScreenBreak2Available = false;
			}
		}

		private protected override DialogResult ActionBeforeNextEvent()
		{
			if (!ChangesMade())
			{
				return DialogResult.Yes;
			}
			string prompt = UiText.Get(nameof(FrmInfoScreen), "SavePrompt");
			switch (MessageBox.Show(prompt, "", MessageBoxButtons.YesNoCancel))
			{
			case DialogResult.Yes:
				SaveBtn_Click(UseDialog: false);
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
			if (tbLyrics1.Text != Lyrics1SavedCopy || tbLyrics2.Text != Lyrics2SavedCopy || ThisItemFileName != SavedFileName || SongTitle.Text != SavedTitle || SongTitle2.Text != SavedTitle2 || SongNumber.Text != SavedSongNumber || BookReference.Text != SavedBookReference || UserReference.Text != SavedUserReference || WriterInfo.Text != SavedWriterInfo || CopyrightInfo.Text != SavedCopyrightInfo || LicAdminInfo1.Text != SavedLicAdminInfo1 || LicAdminInfo2.Text != SavedLicAdminInfo2 || SongKey.Text != SavedSongKey || SongTiming.Text != SavedSongTiming || SongCapo.Text != SavedCapo || GenerateRotateString() != SavedRotateString || Gf.GetFolderNumber(SongFolder.Items[SongFolder.SelectedIndex].ToString()) != DataUtil.StringToInt(SavedFolder) || OrderListSequence != SavedSequence)
			{
				return true;
			}
			return false;
		}

		private bool SaveBtn_Click(bool UseDialog)
		{
			ClearErrorMessage(0);
			Cursor = Cursors.WaitCursor;
			if (ValidateAllDetails())
			{
				if (SaveDataToFile(UseDialog))
				{
					UpdateSavedStrings();
					AddToEditHistory("I" + CurFileName);
					toolStripStatusLabel1.Text = " " + CurFileName;
					ItemChanged?.Invoke(CurFileName, true);
					Cursor = Cursors.Default;
					return true;
				}
				Cursor = Cursors.Default;
				return false;
			}
			Cursor = Cursors.Default;
			return false;
		}

		private void SaveExitBtn_Click(bool UseDialog)
		{
			if (SaveBtn_Click(UseDialog: false))
			{
				QuitEditor();
			}
		}

		private bool SaveDataToFile(bool UseDialog)
		{
			infoItem1.Title = SongTitle.Text;
			infoItem1.FolderNo = Gf.GetFolderNumber(SongFolder.Text);
			infoItem1.Title2 = SongTitle2.Text;
			infoItem1.SongNumber = DataUtil.StringToInt(SongNumber.Text);
			infoItem1.CompleteLyrics = CombinedLyrics;
			infoItem1.Notations = CombinedNotations;
			infoItem1.SongSequence = OrderListSequence;
			infoItem1.Writer = WriterInfo.Text;
			infoItem1.Copyright = CopyrightInfo.Text;
			infoItem1.Category = "";
			infoItem1.Timing = SongTiming.Text;
			infoItem1.MusicKey = SongKey.Text;
			infoItem1.Capo = FrmEditItem.StoredCapo(SongCapo); // nothing selected is "no capo" (-1), not -2
			infoItem1.Show_LicAdminInfo1 = LicAdminInfo1.Text;
			infoItem1.Show_LicAdminInfo2 = LicAdminInfo2.Text;
			infoItem1.Book_Reference = BookReference.Text;
			infoItem1.User_Reference = UserReference.Text;
			infoItem1.RotateString = GenerateRotateString();
			infoItem1.Settings = Gf.CombineSettings(infoItem1);
			return SaveInfoScreenFileName(UseDialog);
		}

		private bool SaveInfoScreenFileName(bool UseDialog)
		{
			string fileName = CurFileName;
			string initialDirectory = "";
			try
			{
				initialDirectory = Path.GetDirectoryName(CurFileName);
			}
			catch
			{
				if (PreviousFileDir == "")
				{
					initialDirectory = Gf.Paths.InfoScreenDir;
				}
			}
			try
			{
				if (CurFileName == "" || UseDialog)
				{
					saveFileDialog1.Filter = UiText.Get(nameof(FrmInfoScreen), "SaveFilter");
					saveFileDialog1.Title = UiText.Get(nameof(FrmInfoScreen), "SaveDialogTitle");
					saveFileDialog1.InitialDirectory = initialDirectory;
					saveFileDialog1.FileName = ThisItemFileName;
					saveFileDialog1.OverwritePrompt = true;
					saveFileDialog1.AddExtension = true;
					saveFileDialog1.DefaultExt = ".esi";
					if (saveFileDialog1.ShowDialog() != DialogResult.OK)
					{
						return false;
					}
					fileName = saveFileDialog1.FileName;
					if (fileName != "")
					{
						PreviousFileDir = Path.GetDirectoryName(fileName);
					}
				}
			}
			catch
			{
				ShowMessage(1, UiText.Get(nameof(FrmInfoScreen), "SaveFailed"));
				return false;
			}
			try
			{
				Gf.SaveXMLInfoScreen(infoItem1, fileName, Info_HeaderData, loadNewBackground, UseOriginalNotations: false);
				ShowMessage(1, UiText.Get(nameof(FrmInfoScreen), "Saved"));
				CurFileName = fileName;
				ThisItemFileName = Gf.GetDisplayNameOnly(ref CurFileName, UpdateByRef: false);
				return true;
			}
			catch
			{
				ShowMessage(1, UiText.Get(nameof(FrmInfoScreen), "SaveFailed"));
				return false;
			}
		}

		private void LoadInfoScreen(string InFileName)
		{
			ResetAll();
			string OutText = "";
			string OutText2 = "";
			Title2IgnoreChange = true;
        gfFileHelpers.LoadInfoFile(InFileName, infoItem1);
			infoItem1.Show_LicAdminInfo1 = infoItem1.In_LicAdminInfo1;
			infoItem1.Show_LicAdminInfo2 = infoItem1.In_LicAdminInfo2;
			ThisItemFileName = Gf.GetDisplayNameOnly(ref InFileName, UpdateByRef: false);
			int region1FontAlign = DataUtil.StringToInt(DataUtil.ExtractOneInfo(ref Info_HeaderData[31], '>', RemoveExtract: false, MinusOneIfBlank: false));
			SongTitle.Text = infoItem1.Title;
			SongFolder.Text = Gf.Folders[infoItem1.FolderNo].Name;
			Title2IgnoreChange = true;
			SongTitle2.Text = infoItem1.Title2;
			SongNumber.Text = infoItem1.SongNumber.ToString();
			BookReference.Text = infoItem1.Book_Reference;
			UserReference.Text = infoItem1.User_Reference;
			InitSongTitle2 = SongTitle.Text;
			CopyrightInfo.Text = infoItem1.Copyright;
			LicAdminInfo1.Text = infoItem1.Show_LicAdminInfo1;
			LicAdminInfo2.Text = infoItem1.Show_LicAdminInfo2;
			WriterInfo.Text = infoItem1.Writer;
			OrderListSequence = infoItem1.SongSequence;
			string capoText = infoItem1.Capo.ToString();
			SongCapo.Text = ((capoText is "" or "-1") ? "" : Gf.CapoItemText(capoText));
			if (SongCapo.Text == "")
			{
				SongCapo.SelectedIndex = 0;
			}
			SongTiming.Text = infoItem1.Timing;
			SongKey.Text = infoItem1.MusicKey;
			Lyrics1SavedNotations = infoItem1.Notations;
			string completeLyrics = infoItem1.CompleteLyrics;
			Gf.ExtractLyrics(completeLyrics, Lyrics1SavedNotations, ref OutText, ref Lyrics1SavedNotations, ref OutText2, ref Lyrics2SavedNotations);
			InitLoad = true;
			tbLyrics1.Text = Gf.CombineLyricsAndNotations(OutText, Lyrics1SavedNotations, MainFont, NotationFont, tbWorkspace, tbTempSpace);
			tbLyrics2.Text = Gf.CombineLyricsAndNotations(OutText2, Lyrics2SavedNotations, MainFont, NotationFont, tbWorkspace, tbTempSpace);
			InitLoad = false;
			UpdateVersesList();
			IgnoreChange = true;
			Gf.FormatEditorLyrics(tbLyrics1, ref formattedLyrics1, sArray, MainFont, NotationFont, formatAll: true);
			Gf.FormatEditorLyrics(tbLyrics2, ref formattedLyrics2, sArray, MainFont, NotationFont, formatAll: true);
			IgnoreChange = false;
			RotateString = infoItem1.RotateString;
			OrderList.Items.Clear();
			Rotate_OrderList.Items.Clear();
			Rotate_tbSourceLocation.Text = Gf.GetMediaFileName(ThisItemFileName, SongTitle2.Text);
			ListViewItem listViewItem = new();
			if (OrderListSequence.Length > 0)
			{
				for (int i = 0; i < OrderListSequence.Length; i++)
				{
					int verseIndex = OrderListSequence[i];
					listViewItem = OrderList.Items.Add(Gf.VerseTitle[verseIndex]);
					listViewItem.SubItems.Add(verseIndex.ToString());
				}
			}
			if (infoItem1.RotateSequence.Length > 0)
			{
				try
				{
					for (int i = 0; i < infoItem1.RotateSequence.Length; i++)
					{
						int verseIndex = infoItem1.RotateSequence[i];
						listViewItem = Rotate_OrderList.Items.Add(Gf.VerseTitle[verseIndex]);
						listViewItem.SubItems.Add(verseIndex.ToString());
					}
				}
				catch
				{
				}
			}
			UpdateRotateTimePositions(infoItem1.RotateStyle, infoItem1.RotateGap, infoItem1.RotateTotal, infoItem1.RotateTimings, UseRotateTimings: true, ResetAll: false);
			UpdateSavedStrings();
			Title2IgnoreChange = false;
			SongTitle2_Change();
			tbLyrics1.Focus();
			tbLyrics1.SelectionLength = 0;
			ClearStack(0);
			CurFileName = InFileName;
			toolStripStatusLabel1.Text = " " + CurFileName;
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
			infoItem1.CompleteLyrics = Lyrics1Only;
			infoItem1.Notations = Lyrics1SavedNotations;
			infoItem2.CompleteLyrics = Lyrics2Only;
			infoItem2.Notations = Lyrics2SavedNotations;
			Gf.Merge_Songs(infoItem1, infoItem2, ref CombinedLyrics, ref CombinedNotations);
			return true;
		}

		private bool ValidateTitles()
		{
			if (!Gf.ValidateTitleDetails(SongTitle.Text, UiText.Get(nameof(FrmInfoScreen), "FieldTitle")))
			{
				return false;
			}
			if (!Gf.ValidateTitleDetails(SongTitle2.Text, UiText.Get(nameof(FrmInfoScreen), "FieldLinkTitle")))
			{
				return false;
			}
			if (!Gf.ValidateTitleDetails(CopyrightInfo.Text, UiText.Get(nameof(FrmInfoScreen), "FieldCopyright")))
			{
				return false;
			}
			if (!Gf.ValidateTitleDetails(BookReference.Text, UiText.Get(nameof(FrmInfoScreen), "FieldBookReference")))
			{
				return false;
			}
			if (!Gf.ValidateTitleDetails(WriterInfo.Text, UiText.Get(nameof(FrmInfoScreen), "FieldWriter")))
			{
				return false;
			}
			if (SongNumber.Text != "")
			{
				int songNumber = DataUtil.StringToInt(SongNumber.Text, Minus1IfBlank: true);
				if (songNumber < 0)
				{
					MessageBox.Show(UiText.Get(nameof(FrmInfoScreen), "SongNumberNotNumeric"));
					return false;
				}
			}
			if ((tbLyrics1.TextLength < 1) && (tbLyrics2.TextLength < 1))
			{
				ShowMessage(1, UiText.Get(nameof(FrmInfoScreen), "NoContentsToSave"));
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
				ShowMessage(Region, UiText.Get(nameof(FrmInfoScreen), "Region2NotPermitted"));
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
			int firstVersePos = 30000;
			int foundIndicator = 0;
			while (verseIndex < 160 && keepScanning)
			{
				if (VersePresent[verseIndex])
				{
					int symbolPos = tbWorkspace.Text.IndexOf(Gf.VerseSymbol[verseIndex]);
					if (symbolPos >= 0)
					{
						if (symbolPos < firstVersePos)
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
					ShowMessage(Region, UiText.Format(nameof(FrmInfoScreen), "DuplicateVerse", Gf.VerseTitle[verseIndex]));
				}
				else
				{
					ShowMessage(Region, UiText.Format(nameof(FrmInfoScreen), "DuplicateIndicator", Gf.VerseTitle[verseIndex]));
				}
				InTextBox.Focus();
				InTextBox.SelectionStart = duplicatePos;
				InTextBox.SelectionLength = Gf.VerseSymbol[verseIndex].Length;
				return false;
			}
			if (missingVerse > 0)
			{
				ShowMessage(Region, UiText.Format(nameof(FrmInfoScreen), "VerseMissing", missingVerse));
				return false;
			}
			if (foundIndicator > 0 && firstVersePos != 0)
			{
				if (firstVerseIndex is > 0 and < 13)
				{
					ShowMessage(Region, UiText.Format(nameof(FrmInfoScreen), "IndicatorRequiredBeforeVerse", firstVerseIndex));
				}
				else
				{
					ShowMessage(Region, UiText.Format(nameof(FrmInfoScreen), "IndicatorRequiredBefore", Gf.VerseTitle[firstVerseIndex]));
				}
				return false;
			}
			ClearErrorMessage(Region);
			return true;
		}

		private void FrmInfoScreen_Resize(object sender, EventArgs e)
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
			int folderWidth = WriterInfo.Width - (SongFolder.Left - WriterInfo.Left);
			SongFolder.Width = ((folderWidth < 20) ? 20 : folderWidth);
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

		private void FileName_TextChanged(object sender, EventArgs e)
		{
			ClearErrorMessage(0);
		}

		private void FrmInfoScreen_FormClosing(object sender, FormClosingEventArgs e)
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
					CurFileName = DataUtil.Mid(Gf.InfoScreenHistory.Items[historyIndex].Id, 1);
					LoadInfoScreen(CurFileName);
					AddToEditHistory("I" + CurFileName);
					ItemChanged?.Invoke(CurFileName, false);
				}
			}
			catch
			{
			}
		}

		/// <summary>FrmMain asks the open window for a file, or for a new item when the name is "".</summary>
		internal void Request(string fileName)
		{
			ClearErrorMessage(0);
			if (base.WindowState == FormWindowState.Minimized)
			{
				base.WindowState = FormWindowState.Normal;
			}
			base.TopMost = true;
			Focus();
			base.TopMost = false;
			if (fileName != "")
			{
				if (ActionBeforeNextEvent() == DialogResult.Cancel)
				{
					return;
				}
				LoadInfoScreen(fileName);
				AddToEditHistory("I" + fileName);
			}
			else
			{
				NewItem();
			}
		}

		/// <summary>FrmMain saved a new format for an item: taken over when it is the item open here.</summary>
		internal void UpdateFormat(string fileName, string formatString, string backgroundPicture, bool newBackground)
		{
			if (fileName != "" && fileName == Gf.Paths.InfoScreenDir + ThisItemFileName + ".esi")
			{
				infoItem1.Format.FormatString = formatString;
				if (newBackground)
				{
					loadNewBackground = true;
					infoItem1.Format.BackgroundPicture = backgroundPicture;
				}
			}
		}

		private void TimerEditRequest_Tick(object sender, EventArgs e)
		{
			if (appliedMaxItemsChanges != EditHistory.MaxItemsChanges)
			{
				appliedMaxItemsChanges = EditHistory.MaxItemsChanges;
				Gf.InfoScreenHistory.Save();
				UpdateMenu_EditHistory();
			}
		}

		private void ShowAllButtons(bool ShowAllBtns)
		{
			Menu_ShowAllButtons.Checked = ShowAllBtns;
			RegUtil.SaveRegValue("settings", "InfoMainShowAllButtons", ShowAllBtns ? 1 : 0);
			panelR1LeftMiddle.Visible = ShowAllBtns;
			panelR2LeftMiddle.Visible = ShowAllBtns;
		}
	}
