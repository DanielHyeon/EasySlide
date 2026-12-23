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

	/// <summary>What the song editor and the info screen editor share: their common controls, state and handlers.</summary>
	public class LyricsEditorForm : Form
	{
		// The forms' UI texts are keyed by the form's own name.
		private protected string FormTextKey => GetType().Name;

		// The settings keys of the window's place and options: "<prefix>Left", "<prefix>_WordWrap" and so on.
		private protected readonly string Reg_FormLeft, Reg_FormTop, Reg_FormWidth, Reg_FormHeight, Reg_FormMax, Reg_FormWordWrap, Reg_FormSetChordsMenu, Reg_FormLyricsSplit, Reg_FormRegion2Tab;

		// For the WinForms designer only: the forms pass their own settings prefix.
		public LyricsEditorForm() : this("")
		{
		}

		private protected LyricsEditorForm(string settingsPrefix)
		{
			Reg_FormLeft = settingsPrefix + "Left";
			Reg_FormTop = settingsPrefix + "Top";
			Reg_FormWidth = settingsPrefix + "Width";
			Reg_FormHeight = settingsPrefix + "Height";
			Reg_FormMax = settingsPrefix + "Max";
			Reg_FormWordWrap = settingsPrefix + "_WordWrap";
			Reg_FormSetChordsMenu = settingsPrefix + "_ChordsMenu";
			Reg_FormLyricsSplit = settingsPrefix + "_LyricsSplit";
			Reg_FormRegion2Tab = settingsPrefix + "_Region2Tab";
		}

		// Each form has its own version of these. (Not abstract: the designer cannot open a form whose base is abstract.)
		private protected virtual DialogResult ActionBeforeNextEvent() => throw new NotImplementedException();
		private protected virtual void ApplyFonts() => throw new NotImplementedException();
		private protected virtual void ClearErrorMessage(int Region) => throw new NotImplementedException();
		private protected virtual void GetExternalDocumentContents(string InFileName, int RegNum) => throw new NotImplementedException();
		private protected virtual void Menu_EditHistory_Click(object sender, EventArgs e) => throw new NotImplementedException();
		private protected virtual void ResetAll() => throw new NotImplementedException();
		private protected virtual void ResizeTitleFields() => throw new NotImplementedException();

		private protected enum ControlsBtn
		{
			PlayPausebtn,
			Stopbtn,
			FFbtn,
			FRbtn,
			Closebtn
		}

		private protected const int MaxRotateContainers = 1024;

		private protected bool InitLoad = true;

		// The two panes as the item was opened. A song stored with lyrics above its first heading is saved all the same,
		// as the WPF song editor saves it (SongEditorLyrics.ContentProblem): the lines are lines of verse 1 in both apps.
		private readonly string[] openedLyrics = ["", ""];

		private protected void RememberOpenedLyrics()
		{
			openedLyrics[0] = tbLyrics1.Text;
			openedLyrics[1] = tbLyrics2.Text;
		}

		// The check of ValidateContents on a pane as it was opened, as SongEditorLyrics.HeadingBelowLyrics: of the headings
		// the lyrics have now, one other than the chorus (0) is in that text, and lyrics stand above the first of them
		// (the screen break, 151, is no heading).
		private bool LyricsAboveFirstHeading(string text)
		{
			int first = int.MaxValue;
			bool verseMarked = false;
			for (int verse = 0; verse <= 112; verse++)
			{
				int at = VersePresent[verse] && !string.IsNullOrEmpty(Gf.VerseSymbol[verse]) ? text.IndexOf(Gf.VerseSymbol[verse], StringComparison.Ordinal) : -1;
				if (at < 0) continue;
				first = Math.Min(first, at);
				verseMarked |= verse != 0;
			}
			return verseMarked && text.AsSpan(0, first).Trim("\r\n").Length > 0;
		}

		private protected PopupWindowHelper popupHelper = null;

		// The text box the open popup edits.
		private protected TextBox popupField;

		private protected string wArray = "";

		private protected int[] VerseListIndex = new int[160];

		private protected bool VerseSymbolChanged;

		private protected bool[] prevVersePresent = new bool[160];

		private protected bool[] VersePresent = new bool[160];

		private protected int[] VersePresentNewScreenCount = new int[160];

//		private bool InsertAction;

//		private int LeftMargin;

//		private byte[] VerseArray;

		private protected string SavedWriterInfo;

		private protected string SavedCopyrightInfo;

		private protected string SavedSequence;

		private protected string SavedFolder;

		private protected string SavedUserReference;

		private protected string SavedBookReference;

		private protected string SavedSongNumber;

		private protected string SavedTitle2;

		private protected string SavedTitle;

		private protected string OrderListSequence;

//		private string SavedMusicNotations;

		private protected string SavedSongTiming;

		private protected string SavedSongKey;

		private protected string SavedCapo;

		private protected string SavedLicAdminInfo2;

		private protected string SavedLicAdminInfo1;

		private protected string SavedRotateString;

//		private int countc;

//		private int counta;

		private protected bool Title2IgnoreChange;

		private protected string InitSongTitle2;

		private protected int FormState;

//		private string IndicatorEnd = "";

		private protected string[] sArray;

//		private bool LoadingSong = false;

//		private int LastCurPos = 0;

		private protected System.Drawing.Font MainFont;

		private protected System.Drawing.Font NotationFont;

//		private bool CurFolderFound = false;

		private protected bool FormCanClose = false;

		private protected bool IgnoreChange = false;

		private protected bool InsertingPresetItem = false;

		private protected bool SetWordWrap = true;

		private protected bool SetRightToLeft1 = true;

		private protected bool SetRightToLeft2 = true;

		private protected bool SetChordsMenu = true;

		private protected string formattedLyrics1;

		private protected string formattedLyrics2;

		private protected readonly LyricsEditHistory regionOneHistory = new();

		private protected readonly LyricsEditHistory regionTwoHistory = new();

		private protected string CombinedLyrics = "";

		private protected string CombinedNotations = "";

		private protected bool InitFontsLists = true;

//		private int PrevSplitterDistance = 0;

//		private bool TopPanelLocked = true;

		private protected RichTextBox tbWorkspace = new();

		private protected readonly RichTextBox tbTempSpace = new();

		private protected string Lyrics1SavedNotations = "";

		private protected string Lyrics1SavedCopy = "";

		private protected string Lyrics1Only = "";

		private protected string Lyrics2SavedNotations = "";

		private protected string Lyrics2SavedCopy = "";

		private protected string Lyrics2Only = "";

		private protected ListView tempSequenceCopied = new();

		private protected ListView ScreenBreaks1 = new();

		private protected ListView ScreenBreaks2 = new();

		private protected bool ScreenBreak1Available = false;

		private protected bool ScreenBreak2Available = false;

		private protected string RotateString = "";

		private protected static readonly DateTime InitDateTime = RotationTimingPanel.StartTime;

		private protected double TimeIncrement = 1.0;

		private protected int AttemptConnectCount = 0;

		private protected int MaxAttemptConnectCount = 60;

		private protected double CurMediaPosition = 0.0;

		private protected double CurMediaLength = 0.0;

		private protected int[] VerseScreenCount = new int[160];

		private protected DShowLib DShowPlayer = new();

		private protected bool PlayerOK = false;

		private protected int tbLyrics1MouseUpPos = 0;

		private protected int tbLyrics2MouseUpPos = 0;

		protected override void OnHandleCreated(EventArgs e)
		{
			popupHelper.AssignHandle(base.Handle);
		}

		private protected void Btn_Click(object sender, EventArgs e)
		{
			TextBox field = ((Button)sender).Name switch
			{
				"Btn_Title" => SongTitle,
				"Btn_Title2" => SongTitle2,
				"Btn_Writer" => WriterInfo,
				"Btn_Copyright" => CopyrightInfo,
				"Btn_BookRef" => BookReference,
				"Btn_UserRef" => UserReference,
				_ => null
			};
			if (field == null) return;
			popupField = field;
			popupHelper.ShowPopup(this, new FrmPopupText(field.Text, field.MaxLength), field.PointToScreen(new Point(0, field.Height)));
		}

		private protected void popupHelper_PopupClosed(object sender, PopupClosedEventArgs e)
		{
			if (popupField != null && e.Popup is FrmPopupText popup)
			{
				popupField.Text = popup.Value;
			}
		}

		private protected void focustbLyrics1()
		{
			tbLyrics1.Focus();
		}

		private protected void BuildFolderList()
		{
			SongFolder.Items.Clear();
			for (int i = 1; i < Gf.MAXSONGSFOLDERS; i++)
			{
				if (Gf.Folders[i].Use > 0)
				{
					SongFolder.Items.Add(Gf.Folders[i].Name);
				}
			}
			if (SongFolder.Items.Count == 0)
			{
				SongFolder.Items.Add(Gf.Folders[1].Name);
			}
			SongFolder.Text = SongFolder.Items[0].ToString();
		}

		private protected void BuildEditHistoryMenuItems()
		{
			Menu_EditHistoryList.DropDownItems.Clear();
			ToolStripMenuItem toolStripMenuItem = new();
			for (int i = 0; i < Gf.AbsoluteMaxHitoryItems - 1; i++)
			{
				toolStripMenuItem = new ToolStripMenuItem();
				toolStripMenuItem.Name = "Menu_EditHistory" + i;
				toolStripMenuItem.Text = "";
				Menu_EditHistoryList.DropDownItems.Add(toolStripMenuItem);
				Menu_EditHistoryList.DropDownItems[i].Tag = i.ToString();
			}
			EventHandler value = new EventHandler(Menu_EditHistory_Click).Invoke;
			foreach (ToolStripMenuItem dropDownItem in Menu_EditHistoryList.DropDownItems)
			{
				dropDownItem.Click += value;
			}
		}

		private protected static string DragDropItemType(DragEventArgs e)
		{
			int lastFormatIndex = e.Data.GetFormats().Length - 1;
			for (int i = 0; i <= lastFormatIndex; i++)
			{
				if (e.Data.GetFormats()[i].Equals(DataFormats.FileDrop))
				{
					return DataFormats.FileDrop;
				}
			}
			return "";
		}

		private protected void tbLyrics1_DragDrop(object sender, DragEventArgs e)
		{
			if (e.Data.GetDataPresent(DataFormats.FileDrop))
			{
				string[] fileNames = (string[])e.Data.GetData(DataFormats.FileDrop);
				GetExternalDocumentContents(fileNames[0], 1);
				e.Effect = DragDropEffects.None;
			}
		}

		private protected void tbLyrics2_DragDrop(object sender, DragEventArgs e)
		{
			if (e.Data.GetDataPresent(DataFormats.FileDrop))
			{
				string[] fileNames = (string[])e.Data.GetData(DataFormats.FileDrop);
				GetExternalDocumentContents(fileNames[0], 2);
				e.Effect = DragDropEffects.None;
			}
		}

		private protected void EnableFontNameSize(bool EnableState)
		{
			ComboFontName.Enabled = EnableState;
			ComboMainFontSize.Enabled = EnableState;
			ComboNotationFontSize.Enabled = EnableState;
		}

		private protected void BuildTempItems()
		{
			tempSequenceCopied.Clear();
			tempSequenceCopied.Columns.Add("tempSequenceCopied1");
			tempSequenceCopied.Columns.Add("tempSequenceCopied2");
			ScreenBreaks1.Columns.Add("ScreenBreak1");
			ScreenBreaks1.Columns.Add("ScreenBreak2");
			tbWorkspace.WordWrap = false;
			tbTempSpace.WordWrap = false;
		}

		private protected void Menu_New_Click(object sender, EventArgs e)
		{
			NewItem();
		}

		private protected void Menu_Import_Click(object sender, EventArgs e)
		{
			ExternalDocumentBtnPressed();
		}

		private protected void Menu_WordWrap_Click(object sender, EventArgs e)
		{
			SetLyricsWordWrap(Menu_WordWrap.Checked);
		}

		private protected void SetLyricsWordWrap(bool IsChecked)
		{
			SetWordWrap = IsChecked;
			Main_WordWrap.Checked = SetWordWrap;
			Menu_WordWrap.Checked = SetWordWrap;
			tbLyrics1.WordWrap = SetWordWrap;
			tbLyrics2.WordWrap = SetWordWrap;
		}

		private protected void Menu_Exit_Click(object sender, EventArgs e)
		{
			QuitEditor();
		}

		private protected void Menu_TransposeDown_Click(object sender, EventArgs e)
		{
			BtnChordsClick(-1);
		}

		private protected void Menu_TransposeUp_Click(object sender, EventArgs e)
		{
			BtnChordsClick(1);
		}

		private protected void Main_New_Click(object sender, EventArgs e)
		{
			NewItem();
		}

		private protected void Main_Import_Click(object sender, EventArgs e)
		{
			ExternalDocumentBtnPressed();
		}

		private protected void Main_WordWrap_Click(object sender, EventArgs e)
		{
			SetLyricsWordWrap(Main_WordWrap.Checked);
		}

		private protected void Main_TransposeDown_Click(object sender, EventArgs e)
		{
			BtnChordsClick(-1);
		}

		private protected void Main_TransposeUp_Click(object sender, EventArgs e)
		{
			BtnChordsClick(1);
		}

		private protected (RichTextBox Editor, LyricsEditHistory History) GetLyricsEditor(int region) =>
			region == 1 ? (tbLyrics1, regionOneHistory) : (tbLyrics2, regionTwoHistory);

		/// <summary>
		/// Lets the user pick a Word or text document and imports its contents as a new item.
		/// </summary>
		private protected void ExternalDocumentBtnPressed()
		{
			OpenFileDialog1.Filter = UiText.Get(FormTextKey, "DocumentFilter");
			OpenFileDialog1.InitialDirectory = Gf.Paths.EditOpenDocumentDir;
			OpenFileDialog1.FileName = "";
			if (OpenFileDialog1.ShowDialog() == DialogResult.OK)
			{
				Gf.Paths.EditOpenDocumentDir = Path.GetDirectoryName(OpenFileDialog1.FileName);
				RegUtil.SaveRegValue("options", "EditOpenDocumentDir", Gf.Paths.EditOpenDocumentDir);
				string fileName = OpenFileDialog1.FileName;
				GetExternalDocumentContents(fileName, 3);
			}
		}

		private protected void SwitchChinese(int Region)
		{
			int chineseType = -1;
			switch (Region)
			{
			case 1:
			{
				chineseType = Gf.SwitchChinese(tbLyrics1);
				string fieldText = SongTitle.Text;
				Gf.SwitchChinese(ref fieldText, chineseType);
				SongTitle.Text = fieldText;
				fieldText = SongTitle2.Text;
				Gf.SwitchChinese(ref fieldText, chineseType);
				SongTitle2.Text = fieldText;
				fieldText = WriterInfo.Text;
				Gf.SwitchChinese(ref fieldText, chineseType);
				WriterInfo.Text = fieldText;
				fieldText = CopyrightInfo.Text;
				Gf.SwitchChinese(ref fieldText, chineseType);
				CopyrightInfo.Text = fieldText;
				break;
			}
			case 2:
				Gf.SwitchChinese(tbLyrics2);
				break;
			}
		}

		private protected void BtnChordsClick(int steps)
		{
			int spelling = Gf.TransposeEditorKeyAndCapo(SongKey, SongCapo, steps);
			IgnoreChange = true;
			try
			{
				Gf.TransposeEditorRegion(tbLyrics1, steps, spelling, MainFont, NotationFont,
					tbWorkspace, tbTempSpace, out Lyrics1SavedNotations, out Lyrics1Only);
				Gf.TransposeEditorRegion(tbLyrics2, steps, spelling, MainFont, NotationFont,
					tbWorkspace, tbTempSpace, out Lyrics2SavedNotations, out Lyrics2Only);
				Gf.FormatEditorLyrics(tbLyrics1, ref formattedLyrics1, sArray, MainFont, NotationFont, formatAll: true);
				Gf.FormatEditorLyrics(tbLyrics2, ref formattedLyrics2, sArray, MainFont, NotationFont, formatAll: true);
			}
			finally
			{
				IgnoreChange = false;
			}
		}

		public static int GetAssociatedLyricsLineCurPos(RichTextBox IntextBox, int MusicNotationCoOrdX, int LyricsCurPosMin, int LyricsCurPosMax)
		{
			int lastLeftOffset = 0;
			int charOffset = lastLeftOffset;
			for (charOffset = lastLeftOffset; charOffset <= LyricsCurPosMax - LyricsCurPosMin + 1; charOffset++)
			{
				if (IntextBox.GetPositionFromCharIndex(charOffset + LyricsCurPosMin).X <= MusicNotationCoOrdX)
				{
					lastLeftOffset = charOffset;
					continue;
				}
				return lastLeftOffset;
			}
			return charOffset - 1;
		}

		private protected bool NewItem()
		{
			ClearErrorMessage(0);
			if (ActionBeforeNextEvent() == DialogResult.Cancel)
			{
				return false;
			}
			ResetAll();
			return true;
		}

		private protected void QuitEditor()
		{
			ClearErrorMessage(0);
			Save_FormPos_To_Registry();
			if (ActionBeforeNextEvent() != DialogResult.Cancel)
			{
				FormCanClose = true;
				Close();
			}
		}

		private protected void ShowMessage(int Region, string MsgText)
		{
			if (Region is 0 or 1)
			{
				Gf.SetControlFont(LabeltbLyrics, new Font(LabeltbLyrics.Font, FontStyle.Bold));
				LabeltbLyrics.BackColor = Color.Yellow;
				LabeltbLyrics.Text = MsgText;
			}
			if (Region is 0 or 2)
			{
				Gf.SetControlFont(LabeltbLyrics2, new Font(LabeltbLyrics2.Font, FontStyle.Bold));
				LabeltbLyrics2.BackColor = Color.Yellow;
				LabeltbLyrics2.Text = MsgText;
			}
		}

		private protected void Save_FormPos_To_Registry()
		{
			if (base.WindowState == FormWindowState.Maximized)
			{
				RegUtil.SaveRegValue("settings", Reg_FormMax, 1);
				RegUtil.SaveRegValue("settings", Reg_FormWordWrap, tbLyrics1.WordWrap ? 1 : 0);
				RegUtil.SaveRegValue("settings", Reg_FormSetChordsMenu, SetChordsMenu ? 1 : 0);
				RegUtil.SaveRegValue("settings", Reg_FormRegion2Tab, tabRightPane.SelectedIndex);
			}
			else if (base.WindowState != FormWindowState.Maximized)
			{
				RegUtil.SaveRegValue("settings", Reg_FormMax, 0);
				RegUtil.SaveRegValue("settings", Reg_FormLeft, base.Left);
				RegUtil.SaveRegValue("settings", Reg_FormTop, base.Top);
				RegUtil.SaveRegValue("settings", Reg_FormWidth, base.Width);
				RegUtil.SaveRegValue("settings", Reg_FormHeight, base.Height);
				RegUtil.SaveRegValue("settings", Reg_FormWordWrap, tbLyrics1.WordWrap ? 1 : 0);
				RegUtil.SaveRegValue("settings", Reg_FormSetChordsMenu, SetChordsMenu ? 1 : 0);
				RegUtil.SaveRegValue("settings", Reg_FormLyricsSplit, splitContainer1.SplitterDistance * 1000 / splitContainer1.Width);
				RegUtil.SaveRegValue("settings", Reg_FormRegion2Tab, tabRightPane.SelectedIndex);
			}
		}

		private protected void SongTitle2_Change()
		{
			if (Title2IgnoreChange)
			{
				return;
			}
			if (DataUtil.Trim(SongTitle2.Text) == "")
			{
				LinkTitle2Pic.Visible = false;
			}
			else
			{
				bool titleFound = false;
				try
				{
					using DataTable datatable = DbController.GetDataTable(Gf.Paths.MainDbConnection,
						"select Title_1 from SONG where lower(Title_1) like @title limit 1", ("@title", SongTitle2.Text.ToLower()));

					if (datatable.Rows.Count > 0)
					{
						LinkTitle2Pic.Visible = true;
						Title2IgnoreChange = true;
						SongTitle2.Text = DataUtil.ObjToString(datatable.Rows[0]["Title_1"]);
						Title2IgnoreChange = false;
						titleFound = true;
					}
				}
				catch
				{
				}
				if (!titleFound)
				{
					LinkTitle2Pic.Visible = false;
				}
			}
			ClearErrorMessage(0);
		}

		private protected bool ValidateSequence()
		{
			for (int i = 0; i <= OrderList.Items.Count - 1; i++)
			{
				int verseIndex = DataUtil.StringToInt(OrderList.Items[i].SubItems[1].Text);
				if (!VersePresent[verseIndex])
				{
					if (verseIndex is > 0 and < 13)
					{
						ShowMessage(1, UiText.Format(FormTextKey, "SequenceHasMissingVerse", Gf.VerseTitle[verseIndex]));
					}
					else
					{
						ShowMessage(1, UiText.Format(FormTextKey, "SequenceHasMissingItem", Gf.VerseTitle[verseIndex]));
					}
					i = OrderList.Items.Count - 1;
					return false;
				}
			}
			return true;
		}

		private protected bool ValidateContents()
		{
			if (!ValidateContents(tbLyrics1, 1))
			{
				return false;
			}
			if (!ValidateContents(tbLyrics2, 2))
			{
				return false;
			}
			return true;
		}

		private protected bool ValidateContents(RichTextBox InTextBox, int Region)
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
				ShowMessage(Region, UiText.Get(FormTextKey, "Region2NotPermitted"));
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
					ShowMessage(Region, UiText.Format(FormTextKey, "DuplicateVerse", Gf.VerseTitle[verseIndex]));
				}
				else
				{
					ShowMessage(Region, UiText.Format(FormTextKey, "DuplicateIndicator", Gf.VerseTitle[verseIndex]));
				}
				InTextBox.Focus();
				InTextBox.SelectionStart = duplicatePos;
				InTextBox.SelectionLength = Gf.VerseSymbol[verseIndex].Length;
				return false;
			}
			if (missingVerse > 0)
			{
				ShowMessage(Region, UiText.Format(FormTextKey, "VerseMissing", missingVerse));
				return false;
			}
			if (foundIndicator > 0 && tbWorkspace.Text.AsSpan(0, firstVersePos).Trim('\n').Length > 0 && !LyricsAboveFirstHeading(openedLyrics[Region - 1]))
			{
				if (firstVerseIndex is > 0 and < 13)
				{
					ShowMessage(Region, UiText.Format(FormTextKey, "IndicatorRequiredBeforeVerse", firstVerseIndex));
				}
				else
				{
					ShowMessage(Region, UiText.Format(FormTextKey, "IndicatorRequiredBefore", Gf.VerseTitle[firstVerseIndex]));
				}
				return false;
			}
			ClearErrorMessage(Region);
			return true;
		}

		private protected void UpdateVersesList()
		{
			if (InitLoad)
			{
				return;
			}
			ListViewItem listViewItem = new();
			wArray = "";
			VerseSymbolChanged = false;
			bool anyVerseFound = false;
			int symbolPos = -1;
			for (int i = 0; i < 160; i++)
			{
				if (i is not (<= 99 or >= 100 and <= 112 or >= 150 and < 152))
				{
					continue;
				}
				symbolPos = tbLyrics1.Text.IndexOf(Gf.VerseSymbol[i], 0);
				if (Gf.VerseSymbol[i] != "" && symbolPos >= 0)
				{
					VersePresent[i] = true;
					VersePresentNewScreenCount[i] = CountVerseScreens(tbLyrics1.Text, symbolPos + 1);
					anyVerseFound = true;
				}
				else
				{
					symbolPos = tbLyrics2.Text.IndexOf(Gf.VerseSymbol[i], 0);
					if (Gf.VerseSymbol[i] != "" && symbolPos >= 0)
					{
						VersePresent[i] = true;
						VersePresentNewScreenCount[i] = CountVerseScreens(tbLyrics2.Text, symbolPos + 1);
						anyVerseFound = true;
					}
					else
					{
						VersePresent[i] = false;
						VersePresentNewScreenCount[i] = 0;
					}
				}
				if (VersePresent[i] != prevVersePresent[i])
				{
					VerseSymbolChanged = true;
				}
				wArray += (VersePresent[i] ? ("," + Gf.VerseSymbol[i]) : "");
			}
			if (wArray != "")
			{
				wArray = DataUtil.Mid(wArray, 1);
			}
			sArray = wArray.Split(',');
			if (VerseSymbolChanged)
			{
				VersesList.Items.Clear();
				for (int i = 1; i <= 99; i++)
				{
					if (VersePresent[i])
					{
						listViewItem = VersesList.Items.Add(Gf.VerseTitle[i]);
						listViewItem.SubItems.Add(i.ToString());
						listViewItem.SubItems.Add(VersePresentNewScreenCount[i].ToString());
					}
					prevVersePresent[i] = VersePresent[i];
				}
				if (VersePresent[0])
				{
					listViewItem = VersesList.Items.Add(Gf.VerseTitle[0]);
					listViewItem.SubItems.Add(0.ToString());
					listViewItem.SubItems.Add(VersePresentNewScreenCount[0].ToString());
				}
				prevVersePresent[0] = VersePresent[0];
				for (int i = 100; i <= 112; i++)
				{
					if (VersePresent[i])
					{
						listViewItem = VersesList.Items.Add(Gf.VerseTitle[i]);
						listViewItem.SubItems.Add(i.ToString());
						listViewItem.SubItems.Add(VersePresentNewScreenCount[i].ToString());
					}
					prevVersePresent[i] = VersePresent[i];
				}
			}
			if ((VersesList.Items.Count == 0 && (tbLyrics1.Text != "" || tbLyrics2.Text != "")) || (VersesList.Items.Count > 0 && (!VersePresent[1] || tbLyrics1.Text == "" || tbLyrics1.Text[0] != '[')))
			{
				VersePresentNewScreenCount[1] = CountVerseScreens(tbLyrics1.Text, 0);
				if (VersePresentNewScreenCount[1] < 1)
				{
					VersePresentNewScreenCount[1] = 1;
				}
				VersePresent[1] = true;
				listViewItem = VersesList.Items.Add(Gf.VerseTitle[1]);
				listViewItem.SubItems.Add("1");
				listViewItem.SubItems.Add(VersePresentNewScreenCount[1].ToString());
				prevVersePresent[1] = VersePresent[1];
				anyVerseFound = true;
			}
			CopyVerseListToRotateVerseList();
			if (anyVerseFound || VerseSymbolChanged)
			{
				UpdateRotateTimePositions();
			}
		}

		private protected static int CountVerseScreens(string InText, int StartIndex)
		{
			int nextVersePos = InText.IndexOf('[', StartIndex);
			if (nextVersePos < 0)
			{
				nextVersePos = InText.Length;
			}
			int screenCount = 1;
			int breakPos = InText.IndexOf("\n\n", StartIndex);
			if (breakPos >= 0)
			{
				while (breakPos >= 0 && breakPos < nextVersePos)
				{
					screenCount++;
					breakPos = ((breakPos + 2 >= InText.Length) ? (-1) : InText.IndexOf("\n\n", breakPos + 2));
				}
			}
			return screenCount;
		}

		private protected void ComboFonts_SelectedIndexChanged(object sender, EventArgs e)
		{
			ApplyFonts();
		}

		private protected void tbLyrics1_TextChanged(object sender, EventArgs e)
		{
			if (!IgnoreChange)
			{
				Lyrics_TextChanged(1);
			}
		}

		private protected void tbLyrics2_TextChanged(object sender, EventArgs e)
		{
			if (!IgnoreChange)
			{
				Lyrics_TextChanged(2);
			}
		}

		private protected void Lyrics_TextChanged(int Region)
		{
			IgnoreChange = true;
			try
			{
				if ((tbLyrics1.Text != "") || (tbLyrics2.Text != ""))
				{
					if (ComboFontName.Enabled)
					{
						EnableFontNameSize(EnableState: false);
					}
				}
				else
				{
					EnableFontNameSize(EnableState: true);
				}
				ClearErrorMessage(Region);
				UpdateVersesList();

				if (Region == 1)
				{
					Gf.FormatEditorLyrics(tbLyrics1, ref formattedLyrics1, sArray, MainFont, NotationFont);
					tbLyrics1.Focus();
				}
				else
				{
					Gf.FormatEditorLyrics(tbLyrics2, ref formattedLyrics2, sArray, MainFont, NotationFont);
					tbLyrics2.Focus();
				}
			}
			finally
			{
				IgnoreChange = false;
			}
			if (!InsertingPresetItem)
			{
				var (editor, history) = GetLyricsEditor(Region);
				history.Record(new(editor.Rtf, editor.SelectionStart));
			}
		}

		private protected void SongFolder_SelectedIndexChanged(object sender, EventArgs e)
		{
			int folderNumber = Gf.GetFolderNumber(SongFolder.Items[SongFolder.SelectedIndex].ToString());
			try
			{
				SetRightToLeft1 = Gf.Folders[folderNumber].FontRTL[0] > 0;
				SetRightToLeft2 = Gf.Folders[folderNumber].FontRTL[1] > 0;
			}
			catch
			{
				SetRightToLeft1 = false;
				SetRightToLeft2 = false;
			}
			SetRightToLeftAtRegion(1, SetRightToLeft1);
			SetRightToLeftAtRegion(2, SetRightToLeft2);
			ClearErrorMessage(0);
		}

		private protected void splitContainerMain_SplitterMoved(object sender, SplitterEventArgs e)
		{
			SetTopPanel();
		}

		private protected void SetTopPanel()
		{
			if (base.WindowState == FormWindowState.Normal)
			{
				splitContainerMain.FixedPanel = FixedPanel.Panel1;
			}
			else if (base.WindowState == FormWindowState.Maximized)
			{
				splitContainerMain.FixedPanel = FixedPanel.None;
			}
		}

		private protected void R1Chinese_Click(object sender, EventArgs e)
		{
			SwitchChinese(1);
		}

		private protected void R2Chinese_Click(object sender, EventArgs e)
		{
			SwitchChinese(2);
		}

		private protected void R1UndoRedo_Click(object sender, EventArgs e)
		{
			Button button = (Button)sender;
			switch (DataUtil.ObjToInt(button.Tag))
			{
			case 0:
				cmdUndo_Click(1);
				break;
			case 1:
				cmdRedo_Click(1);
				break;
			}
		}

		private protected void R2UndoRedo_Click(object sender, EventArgs e)
		{
			Button button = (Button)sender;
			switch (DataUtil.ObjToInt(button.Tag))
			{
			case 0:
				cmdUndo_Click(2);
				break;
			case 1:
				cmdRedo_Click(2);
				break;
			}
		}

		private protected void ClearStack(int region)
		{
			if (region is 0 or 1)
				regionOneHistory.Reset(new(tbLyrics1.Rtf, tbLyrics1.SelectionStart));
			if (region is 0 or 2)
				regionTwoHistory.Reset(new(tbLyrics2.Rtf, tbLyrics2.SelectionStart));
		}

		private protected void cmdUndo_Click(int region) => RestoreLyricsEdit(region, redo: false);

		private protected void cmdRedo_Click(int region) => RestoreLyricsEdit(region, redo: true);

		private protected void RestoreLyricsEdit(int region, bool redo)
		{
			var (editor, history) = GetLyricsEditor(region);
			if (history.TryMove(redo, out var snapshot))
			{
				bool wasIgnoringChanges = IgnoreChange;
				IgnoreChange = true;
				try
				{
					editor.Rtf = snapshot.Rtf;
					editor.Select(snapshot.Caret, 0);
					if (region == 1)
						formattedLyrics1 = editor.Text;
					else
						formattedLyrics2 = editor.Text;
					UpdateVersesList();
				}
				finally
				{
					IgnoreChange = wasIgnoringChanges;
				}
			}
			editor.Focus();
		}

		private protected void Verses_Add_Click(object sender, EventArgs e)
		{
			ToolStripButton toolStripButton = (ToolStripButton)sender;
			if (toolStripButton.Name == "Verses_Add")
			{
				AddBtn_Click(VersesList, OrderList, ref OrderListSequence);
			}
			else
			{
				SmartAddBtn_Click(OrderList, ref OrderListSequence);
			}
		}

		private protected void AddBtn_Click(ListView InVersesList, ListView InOrderList, ref string InSequence)
		{
			ListViewItem listViewItem = new();
			ClearErrorMessage(0);
			for (int i = 0; i <= InVersesList.Items.Count - 1; i++)
			{
				if (InVersesList.Items[i].Selected)
				{
					listViewItem = InOrderList.Items.Add(InVersesList.Items[i].Text);
					listViewItem.SubItems.Add(InVersesList.Items[i].SubItems[1].Text);
				}
			}
			UpdateSequence(InOrderList, ref InSequence);
		}

		private protected void UpdateSequence(ListView InOrderList, ref string InSequence)
		{
			InSequence = "";
			if (InOrderList.Items.Count > 0)
			{
				for (int i = 0; i < InOrderList.Items.Count; i++)
				{
					InSequence += (char)DataUtil.StringToInt(InOrderList.Items[i].SubItems[1].Text);
				}
			}
			if (InOrderList.Name == "Rotate_OrderList")
			{
				UpdateRotateTimePositions();
			}
		}

		private protected void SmartAddBtn_Click(ListView InOrderList, ref string InSequence)
		{
			ListViewItem listViewItem = new();
			ClearErrorMessage(0);
			InOrderList.Items.Clear();
			tbWorkspace.Text = tbLyrics1.Text;
			int firstIndicatorPos = tbWorkspace.Text.IndexOf('[');
			if (tbWorkspace.Text.IndexOf(Gf.VerseSymbol[0]) == firstIndicatorPos && firstIndicatorPos >= 0)
			{
				listViewItem = InOrderList.Items.Add(Gf.VerseTitle[0]);
				listViewItem.SubItems.Add(0.ToString());
			}
			for (int i = 1; i < 99; i++)
			{
				if (!VersePresent[i])
				{
					continue;
				}
				listViewItem = InOrderList.Items.Add(Gf.VerseTitle[i]);
				listViewItem.SubItems.Add(i.ToString());
				if (VersePresent[111])
				{
					if (!VersePresent[i + 1] && VersePresent[112])
					{
						listViewItem = InOrderList.Items.Add(Gf.VerseTitle[112]);
						listViewItem.SubItems.Add(112.ToString());
					}
					else
					{
						listViewItem = InOrderList.Items.Add(Gf.VerseTitle[111]);
						listViewItem.SubItems.Add(111.ToString());
					}
				}
				if (VersePresent[0])
				{
					if (!VersePresent[i + 1] && VersePresent[102])
					{
						listViewItem = InOrderList.Items.Add(Gf.VerseTitle[102]);
						listViewItem.SubItems.Add(102.ToString());
					}
					else
					{
						listViewItem = InOrderList.Items.Add(Gf.VerseTitle[0]);
						listViewItem.SubItems.Add(0.ToString());
					}
				}
				if ((i == 1) && VersePresent[100])
				{
					listViewItem = InOrderList.Items.Add(Gf.VerseTitle[100]);
					listViewItem.SubItems.Add(100.ToString());
				}
			}
			if (VersePresent[101])
			{
				listViewItem = InOrderList.Items.Add(Gf.VerseTitle[101]);
				listViewItem.SubItems.Add(101.ToString());
			}
			UpdateSequence(InOrderList, ref InSequence);
		}

		private protected void OrderList_Btn_Click(object sender, EventArgs e)
		{
			ToolStripButton toolStripButton = (ToolStripButton)sender;
			if (toolStripButton.Name == "OrderList_Up")
			{
				MoveUPBtn_Click(OrderList, ref OrderListSequence);
			}
			else if (toolStripButton.Name == "OrderList_Down")
			{
				MoveDownBtn_Click(OrderList, ref OrderListSequence);
			}
			else
			{
				DelBtn_Click(OrderList, ref OrderListSequence);
			}
		}

		private protected void MoveUPBtn_Click(ListView InOrderList, ref string InSequence)
		{
			ClearErrorMessage(0);
			int count = InOrderList.Items.Count;
			if (count < 1)
			{
				return;
			}
			int selectedIndex = 0;
			for (int i = 0; i < count; i++)
			{
				if (InOrderList.Items[i].Selected)
				{
					if (selectedIndex < 1)
					{
						selectedIndex = i;
						continue;
					}
					i = count;
					selectedIndex = 0;
				}
			}
			if (selectedIndex >= 1)
			{

				var current = InOrderList.Items[selectedIndex];
				var adjacent = InOrderList.Items[selectedIndex - 1];
				(current.Text, adjacent.Text) = (adjacent.Text, current.Text);
				(current.SubItems[1].Text, adjacent.SubItems[1].Text) = (adjacent.SubItems[1].Text, current.SubItems[1].Text);
				InOrderList.Items[selectedIndex].Selected = false;
				InOrderList.Items[selectedIndex - 1].Selected = true;
				UpdateSequence(InOrderList, ref InSequence);
			}
		}

		private protected void MoveDownBtn_Click(ListView InOrderList, ref string InSequence)
		{
			ClearErrorMessage(0);
			int count = InOrderList.Items.Count;
			if (count <= 1)
			{
				return;
			}
			int selectedIndex = 0;
			for (int i = 0; i <= count - 1; i++)
			{
				if (InOrderList.Items[i].Selected)
				{
					if (selectedIndex < 1)
					{
						selectedIndex = i;
						continue;
					}
					i = count;
					selectedIndex = -1;
				}
			}
			if (selectedIndex >= 0 && selectedIndex != count - 1)
			{

				var current = InOrderList.Items[selectedIndex];
				var adjacent = InOrderList.Items[selectedIndex + 1];
				(current.Text, adjacent.Text) = (adjacent.Text, current.Text);
				(current.SubItems[1].Text, adjacent.SubItems[1].Text) = (adjacent.SubItems[1].Text, current.SubItems[1].Text);
				InOrderList.Items[selectedIndex].Selected = false;
				InOrderList.Items[selectedIndex + 1].Selected = true;
				UpdateSequence(InOrderList, ref InSequence);
			}
		}

		private protected void DelBtn_Click(ListView InOrderList, ref string InSequence)
		{
			ClearErrorMessage(0);
			if (InOrderList.Items.Count == 0)
			{
				return;
			}
			int lastRemovedIndex = 0;
			for (int i = InOrderList.Items.Count - 1; i >= 0; i--)
			{
				if (InOrderList.Items[i].Selected)
				{
					InOrderList.Items[i].Remove();
					lastRemovedIndex = i;
				}
			}
			if (lastRemovedIndex > 0)
			{
				lastRemovedIndex--;
			}
			if (InOrderList.Items.Count > 0)
			{
				InOrderList.Items[lastRemovedIndex].Selected = true;
			}
			UpdateSequence(InOrderList, ref InSequence);
		}

		private protected void OrderList_KeyUp(object sender, KeyEventArgs e)
		{
			Action_OrderList_KeyUpEvent(OrderList, e, ref OrderListSequence);
		}

		private protected void Action_OrderList_KeyUpEvent(ListView InOrderList, KeyEventArgs e, ref string InSequence)
		{
			if (e.Control && e.KeyCode == Keys.A)
			{
				for (int i = 0; i <= InOrderList.Items.Count - 1; i++)
				{
					InOrderList.Items[i].Selected = true;
				}
			}
			else if (e.Control && e.KeyCode == Keys.C)
			{
				tempSequenceCopied.Items.Clear();
				ListViewItem listViewItem = new();
				for (int i = 0; i <= InOrderList.Items.Count - 1; i++)
				{
					if (InOrderList.Items[i].Selected)
					{
						listViewItem = tempSequenceCopied.Items.Add(InOrderList.Items[i].Text);
						listViewItem.SubItems.Add(InOrderList.Items[i].SubItems[1].Text);
					}
				}
			}
			else if (e.Control && e.KeyCode == Keys.V)
			{
				ListViewItem listViewItem = new();
				for (int i = 0; i <= tempSequenceCopied.Items.Count - 1; i++)
				{
					listViewItem = InOrderList.Items.Add(tempSequenceCopied.Items[i].Text);
					listViewItem.SubItems.Add(tempSequenceCopied.Items[i].SubItems[1].Text);
				}
				UpdateSequence(InOrderList, ref InSequence);
			}
			else if (e.KeyCode == Keys.Delete)
			{
				DelBtn_Click(InOrderList, ref InSequence);
			}
		}

		private protected void VersesList_DoubleClick(object sender, EventArgs e)
		{
			if (VersesList.SelectedItems.Count > 0)
			{
				AddBtn_Click(VersesList, OrderList, ref OrderListSequence);
			}
		}

		private protected void SongTitle2_TextChanged(object sender, EventArgs e)
		{
			SongTitle2_Change();
		}

		private protected void R1VerseFormat_Click(object sender, EventArgs e)
		{
			Gf.FormatPlainLyrics(tbLyrics1);
		}

		private protected void R2VerseFormat_Click(object sender, EventArgs e)
		{
			Gf.FormatPlainLyrics(tbLyrics2);
		}

		// The history size changes this editor has applied (EditHistory.MaxItemsChanges).
		private protected int appliedMaxItemsChanges = EditHistory.MaxItemsChanges;

		private protected void Title2_LookUp_Click(object sender, EventArgs e)
		{
			string pattern = (SongTitle2.Text == "") ? "*" : ("*" + DataUtil.Trim(SongTitle2.Text) + "*");
			using FrmLookupTitles frmLookupTitles = new(pattern);
			if (frmLookupTitles.ShowDialog() == DialogResult.OK && frmLookupTitles.SelectedTitle != "")
			{
				SongTitle2.Text = frmLookupTitles.SelectedTitle;
				if (frmLookupTitles.BookReference != "")
				{
					Gf.UpdateRefString(frmLookupTitles.BookReference, ",", BookReference, ",");
				}
				if (frmLookupTitles.UserReference != "")
				{
					Gf.UpdateRefString(frmLookupTitles.UserReference, ",", UserReference, ",");
				}
			}
		}

		private protected void SyncBtnUpDown_Click(object sender, EventArgs e)
		{
			Button button = (Button)sender;
			int direction = DataUtil.ObjToInt(button.Tag);
			ScrollBothLyrics(direction);
		}

		private protected void ScrollBothLyrics(int Direction)
		{
			int selectionStart = tbLyrics1.SelectionStart;
			int selectionLength = tbLyrics1.SelectionLength;
			int NewPosition = 0;
			int NewPositionLength = selectionLength;
			if (!ScreenBreak1Available)
			{
				Gf.MapLyricsBreak(ScreenBreaks1, tbLyrics1, ref ScreenBreak1Available);
			}
			if (!ScreenBreak2Available)
			{
				Gf.MapLyricsBreak(ScreenBreaks2, tbLyrics2, ref ScreenBreak2Available);
			}
			string LookupVerseSym = "";
			int LookupScreenCount = 0;
			if (selectionStart == 0 && selectionLength == 0)
			{
				selectionStart = -1;
			}
			Gf.GetBreakPosition(ScreenBreaks1, selectionStart, Direction, ref NewPosition, ref NewPositionLength, ref LookupVerseSym, ref LookupScreenCount);
			int NewPosition2 = 0;
			int NewPositionLength2 = 0;
			Gf.GetBreakPosition(ScreenBreaks2, ref NewPosition2, ref NewPositionLength2, LookupVerseSym, LookupScreenCount);
			tbLyrics1.SelectionStart = NewPosition;
			tbLyrics1.SelectionLength = ((NewPositionLength >= 0) ? NewPositionLength : (tbLyrics1.Text.Length - NewPositionLength));
			tbLyrics1.ScrollToCaret();
			tbLyrics2.SelectionStart = NewPosition2;
			tbLyrics2.SelectionLength = ((NewPositionLength2 >= 0) ? NewPositionLength2 : (tbLyrics2.Text.Length - NewPositionLength2));
			tbLyrics2.ScrollToCaret();
			tbLyrics1.Focus();
		}

		private protected void TextBox_Leave(object sender, EventArgs e)
		{
			TextBox textBox = (TextBox)sender;
			TextBoxBtnMovement(textBox.Name);
		}

		private protected void SetTextBoxInvisible()
		{
			Btn_Title.Visible = false;
			Btn_Title2.Visible = false;
			Btn_Writer.Visible = false;
			Btn_Copyright.Visible = false;
			Btn_BookRef.Visible = false;
			Btn_UserRef.Visible = false;
		}

		private protected void TextBox_Enter(object sender, EventArgs e)
		{
			TextBox textBox = (TextBox)sender;
			TextBoxBtnMovement(textBox.Name);
		}

		private protected void Btn_Enter(object sender, EventArgs e)
		{
			Button button = (Button)sender;
			TextBoxBtnMovement(button.Name);
		}

		private protected void TextBoxBtnMovement(string InName)
		{
			SetTextBoxInvisible();
			switch (InName)
			{
			case "SongTitle":
			case "Btn_Title":
				Btn_Title.Visible = true;
				break;
			case "SongTitle2":
			case "Btn_Title2":
				Btn_Title2.Visible = true;
				break;
			case "WriterInfo":
			case "Btn_Writer":
				Btn_Writer.Visible = true;
				break;
			case "CopyrightInfo":
			case "Btn_Copyright":
				Btn_Copyright.Visible = true;
				break;
			case "BookReference":
			case "Btn_BookRef":
				Btn_BookRef.Visible = true;
				break;
			case "UserReference":
			case "Btn_UserRef":
				Btn_UserRef.Visible = true;
				break;
			}
			ResizeTitleFields();
		}

		private protected void tbLyrics1_KeyDown(object sender, KeyEventArgs e)
		{
			if (e.Control && e.KeyCode == Keys.Z)
			{
				cmdUndo_Click(1);
			}
			else if (e.Control && e.KeyCode == Keys.Y)
			{
				cmdRedo_Click(1);
			}
		}

		private protected void tbLyrics1_KeyUp(object sender, KeyEventArgs e)
		{
			if (e.KeyCode == Keys.F8)
			{
				InsertingPresetItem = true;
				Gf.InsertIndicator(tbLyrics1, 152);
				InsertingPresetItem = false;
				Lyrics_TextChanged(1);
			}
		}

		private protected void tbLyrics2_KeyDown(object sender, KeyEventArgs e)
		{
			if (e.Control && e.KeyCode == Keys.Z)
			{
				cmdUndo_Click(2);
			}
			else if (e.Control && e.KeyCode == Keys.Y)
			{
				cmdRedo_Click(2);
			}
		}

		private protected void tbLyrics2_KeyUp(object sender, KeyEventArgs e)
		{
			if (e.KeyCode == Keys.F8)
			{
				InsertingPresetItem = true;
				Gf.InsertIndicator(tbLyrics2, 152);
				InsertingPresetItem = false;
				Lyrics_TextChanged(2);
			}
		}

		private protected void splitContainerRotate_SplitterMoved(object sender, SplitterEventArgs e)
		{
			SetRotatePanel();
			if (splitContainerRotate.SplitterDistance < 112)
			{
				splitContainerRotate.SplitterDistance = 112;
			}
			groupBoxRotateVerses.Height = splitContainerRotate.Panel1.Height - 2;
			panelRotate_Verses.Height = groupBoxRotateVerses.Height - 15;
			panelRotate_OrderList.Height = panelRotate_Verses.Height;
		}

		private protected void SetRotatePanel()
		{
			if (base.WindowState == FormWindowState.Normal)
			{
				splitContainerRotate.FixedPanel = FixedPanel.Panel1;
			}
			else if (base.WindowState == FormWindowState.Maximized)
			{
				splitContainerRotate.FixedPanel = FixedPanel.None;
			}
		}

		private protected void UpdateRotateTimePositions()
		{
			UpdateRotateTimePositions(InTotalRotateTime: (int)Rotate_TimeTotal.Value.Subtract(InitDateTime).TotalSeconds, InStyle: (!Rotate_Multiple.Checked) ? 1 : 2, InGapRotateTime: (int)Rotate_SlidesGapUpDown.Value, InRotateTimings: "", UseRotateTimings: false, ResetAll: false);
		}

		private protected void UpdateRotateTimePositions(int InStyle, int InGapRotateTime, int InTotalRotateTime, string InRotateTimings, bool UseRotateTimings, bool ResetAll)
		{
			if (InStyle == 2)
			{
				Rotate_Multiple.Checked = true;
			}
			else
			{
				Rotate_Equal.Checked = true;
			}
			Rotate_SlidesGapUpDown.Value = InGapRotateTime;
			Rotate_TimeTotal.Value = InitDateTime.AddSeconds(InTotalRotateTime);
			flowLayoutRotate.UpdateRows(Rotate_OrderList, VersePresentNewScreenCount, InRotateTimings, UseRotateTimings, ResetAll);
		}

		private protected void InitMediaPlayer()
		{
			if (Gf.WMP_Present)
			{
				try
				{
					DShowPlayer.Parent = this;
					DShowPlayer.Parent = panelRotate_Media;
					DShowPlayer.Location = new System.Drawing.Point(0, 0);
					DShowPlayer.SetDefaultSize(0, 0, panelRotate_Media.Width, panelRotate_Media.Height, (VAlign)Gf.MediaOutput.VideoVAlign);
					DShowPlayer.ForeColorChanged += DShowPlayer_ForeColorChanged;
					PlayerOK = true;
				}
				catch
				{
					PlayerOK = false;
				}
			}
			if (PlayerOK)
			{
				DShowPlayer.Dock = DockStyle.Fill;
				DShowPlayer.newFilename = Rotate_tbSourceLocation.Text;
				panelNoPlayer.Visible = false;
				EnableMediaControls(MediaOn: true);
				DShowPlayer.Visible = true;
			}
			else
			{
				EnableMediaControls(MediaOn: false);
				panelNoPlayer.Dock = DockStyle.Fill;
				panelNoPlayer.Visible = true;
			}
		}

		private protected void DShowPlayer_ForeColorChanged(object sender, EventArgs e)
		{
			switch (DShowPlayer.currentState)
			{
			case PlayState.Running:
				PlayPauseBtn.Enabled = true;
				StopBtn.Enabled = true;
				PlayPauseBtn.Text = UiText.Get(FormTextKey, "Pause");
				LabelMediaType.Text = DShowPlayer.GetStatusText();
				Cursor = Cursors.Default;
				break;
			case PlayState.Paused:
				PlayPauseBtn.Text = UiText.Get(FormTextKey, "Play");
				Cursor = Cursors.Default;
				break;
			case PlayState.Stopped:
				StopBtn.Enabled = false;
				PlayPauseBtn.Text = UiText.Get(FormTextKey, "Play");
				Cursor = Cursors.Default;
				break;
			default:
				StopBtn.Enabled = false;
				PlayPauseBtn.Text = UiText.Get(FormTextKey, "Play");
				break;
			}
		}

		private protected void EnableMediaControls(bool MediaOn)
		{
			bool enabled = MediaOn && PlayerOK;
			btnDuration.Enabled = enabled;
			btnAddPosition.Enabled = enabled;
			panelPlayBtns.Enabled = enabled;
			TrackBarVolume.Enabled = enabled;
			labelVol.Enabled = enabled;
			labelPos.Enabled = enabled;
			LabelDuration.Enabled = enabled;
			LabelPosition.Enabled = enabled;
			LabelMediaType.Enabled = enabled;
			labelMed.Enabled = enabled;
		}

		private protected void Rotate_LocationBtn_Click(object sender, EventArgs e)
		{
			Rotate_tbSourceLocation.Text = DataUtil.Trim(Rotate_tbSourceLocation.Text);
			string initialDir = "";
			try
			{
				initialDir = Path.GetDirectoryName(Rotate_tbSourceLocation.Text);
			}
			catch
			{
			}
			initialDir = ((initialDir != "") ? initialDir : Gf.Paths.MediaDir);
			OpenFileDialog1.Filter = UiText.Get(FormTextKey, "AllFilesFilter");
			OpenFileDialog1.InitialDirectory = initialDir;
			OpenFileDialog1.AddExtension = true;
			OpenFileDialog1.FileName = Rotate_tbSourceLocation.Text;
			bool dialogFailed = false;
			try
			{
				if (OpenFileDialog1.ShowDialog() == DialogResult.OK)
				{
					ApplyPlayControls(ControlsBtn.Stopbtn);
					Rotate_tbSourceLocation.Text = OpenFileDialog1.FileName;
					if (PlayerOK)
					{
						DShowPlayer.newFilename = Rotate_tbSourceLocation.Text;
					}
					ApplySoundControls(ApplyMute: false);
				}
			}
			catch
			{
				dialogFailed = true;
			}
			if (dialogFailed)
			{
				try
				{
					OpenFileDialog1.FileName = "";
					if (OpenFileDialog1.ShowDialog() == DialogResult.OK)
					{
						ApplyPlayControls(ControlsBtn.Stopbtn);
						Rotate_tbSourceLocation.Text = OpenFileDialog1.FileName;
						if (PlayerOK)
						{
							DShowPlayer.newFilename = Rotate_tbSourceLocation.Text;
						}
					}
				}
				catch
				{
				}
			}
		}

		private protected void ApplyPlayControls(ControlsBtn InAction)
		{
			if (!PlayerOK)
			{
				return;
			}
			TimerFast.Stop();
			switch (InAction)
			{
			case ControlsBtn.PlayPausebtn:
				if (DShowPlayer.currentState is PlayState.Running or PlayState.Paused)
				{
					DShowPlayer.PausePlayClip();
					break;
				}
				Rotate_tbSourceLocation.Text = DataUtil.Trim(Rotate_tbSourceLocation.Text);
				try
				{
					DShowPlayer.newFilename = Rotate_tbSourceLocation.Text;
					if (DShowPlayer.newFilename != "")
					{
						DShowPlayer.OpenClip();
						AttemptConnectCount = 0;
						LabelMediaType.Text = DShowPlayer.GetStatusText();
					}
					else
					{
						ResetMediaMessages();
					}
				}
				catch
				{
					DShowPlayer.newFilename = "";
					ResetMediaMessages();
				}
				return;
			case ControlsBtn.Stopbtn:
				DShowPlayer.StopClip();
				break;
			case ControlsBtn.FFbtn:
				ApplySoundControls(ApplyMute: true);
				IncrementCurrentPosition(1.0);
				TimeIncrement = 5.0;
				TimerFast.Start();
				break;
			case ControlsBtn.FRbtn:
				ApplySoundControls(ApplyMute: true);
				IncrementCurrentPosition(-1.0);
				TimeIncrement = -5.0;
				TimerFast.Start();
				break;
			case ControlsBtn.Closebtn:
				DShowPlayer.StopClip();
				break;
			}
			Cursor = Cursors.Default;
		}

		private protected void ResetMediaMessages()
		{
			if (PlayerOK)
			{
				LabelMediaType.Text = DShowPlayer.GetStatusText();
			}
			else
			{
				LabelMediaType.Text = "";
			}
			Cursor = Cursors.Default;
		}

		private protected void SetDurationSettings()
		{
			if (PlayerOK && DShowPlayer.GetClipDuration() > 0)
			{
				SetDurationSettings(ResetAll: false);
			}
			else
			{
				SetDurationSettings(ResetAll: true);
			}
		}

		private protected void SetDurationSettings(bool ResetAll)
		{
			if (ResetAll)
			{
				if (PlayerOK && DShowPlayer.LastStatusWasMedia) // (LabelMediaType shows that status)
				{
					LabelDuration.Text = UiText.Get(FormTextKey, "Stream");
				}
				else
				{
					LabelDuration.Text = "00:00";
				}
				LabelPosition.Text = "00:00";
				TrackBarDuration.Maximum = 0;
				TrackBarDuration.Value = 0;
			}
			else if (PlayerOK)
			{
				LabelDuration.Text = ((DShowPlayer.newFilename != "") ? DShowPlayer.GetClipDurationString() : "00:00");
				CurMediaPosition = DShowPlayer.GetCurrentPosition();
				CurMediaLength = DShowPlayer.GetClipDuration();
				LabelPosition.Text = DShowPlayer.GetCurrentPositionString();
				TrackBarDuration.Maximum = DShowPlayer.GetClipDuration();
				TrackBarDuration.Value = ((DShowPlayer.GetCurrentPosition() > TrackBarDuration.Maximum) ? TrackBarDuration.Maximum : DShowPlayer.GetCurrentPosition());
			}
			else
			{
				LabelDuration.Text = "00:00";
				LabelPosition.Text = "00:00";
				TrackBarDuration.Maximum = 1000;
				TrackBarDuration.Value = 0;
			}
		}

		private protected void ApplySoundControls(bool ApplyMute)
		{
			if (PlayerOK)
			{
				DShowPlayer.SetVolume(TrackBarVolume.Value);
				Gf.ListFormat.MediaVolume = TrackBarVolume.Value;
			}
		}

		private protected void PlayPauseBtn_Click(object sender, EventArgs e)
		{
			ApplyPlayControls(ControlsBtn.PlayPausebtn);
		}

		private protected void StopBtn_Click(object sender, EventArgs e)
		{
			ApplyPlayControls(ControlsBtn.Stopbtn);
		}

		private protected void FastReverseBtn_MouseDown(object sender, MouseEventArgs e)
		{
			ApplyPlayControls(ControlsBtn.FRbtn);
		}

		private protected void FastReverseBtn_MouseUp(object sender, MouseEventArgs e)
		{
			ReturnToPreviousState();
		}

		private protected void FastForwardBtn_MouseDown(object sender, MouseEventArgs e)
		{
			ApplyPlayControls(ControlsBtn.FFbtn);
		}

		private protected void FastForwardBtn_MouseUp(object sender, MouseEventArgs e)
		{
			ReturnToPreviousState();
		}

		private protected void ReturnToPreviousState()
		{
			TimerFast.Stop();
			ApplySoundControls(ApplyMute: false);
		}

		private protected void TimerTrack_Tick(object sender, EventArgs e)
		{
			SetDurationSettings();
		}

		private protected void TrackBarDuration_Scroll(object sender, EventArgs e)
		{
			if (PlayerOK)
			{
				DShowPlayer.SetCurrentPosition(TrackBarDuration.Value);
			}
		}

		private protected void TrackBarVolume_ValueChanged(object sender, EventArgs e)
		{
			if (!InitLoad)
			{
				ApplySoundControls(ApplyMute: false);
			}
		}

		private protected void btnAddPosition_Click(object sender, EventArgs e)
		{
			flowLayoutRotate.AddPosition((int)CurMediaPosition);
		}

		private protected void Rotate_Option_CheckedChanged(object sender, EventArgs e)
		{
			MediaOption_Changed();
		}

		private protected void MediaOption_Changed()
		{
			EnableMediaControls(Rotate_Multiple.Checked && PlayerOK);
			panelRotateLeftTop2.Enabled = Rotate_Multiple.Checked;
			flowLayoutRotate.Enabled = Rotate_Multiple.Checked;
			groupBoxRotateVerses.Enabled = Rotate_Multiple.Checked;
			Rotate_tbSourceLocation.Enabled = Rotate_Multiple.Checked;
			panelLoc.Enabled = Rotate_Multiple.Checked;
			if (Rotate_Multiple.Checked)
			{
				ApplyPlayControls(ControlsBtn.Closebtn);
			}
		}

		private protected void btnClearMediaPositions_Click(object sender, EventArgs e)
		{
			flowLayoutRotate.ClearPositions();
			Rotate_TimeTotal.Value = InitDateTime;
		}

		private protected void TimerFast_Tick(object sender, EventArgs e)
		{
			IncrementCurrentPosition(TimeIncrement);
		}

		private protected void IncrementCurrentPosition(double InIncrement)
		{
			if (PlayerOK)
			{
				DShowPlayer.SetCurrentPosition((double)DShowPlayer.GetCurrentPosition() + InIncrement);
				SetDurationSettings();
			}
		}

		private protected void panelRotate_Sample_Resize(object sender, EventArgs e)
		{
			Rotate_tbSourceLocation.Width = panelRotate_Sample.Width - Rotate_tbSourceLocation.Left - panelLoc.Width - 6;
			panelLoc.Left = Rotate_tbSourceLocation.Left + Rotate_tbSourceLocation.Width + 2;
		}

		private protected string GenerateRotateString()
		{
			return flowLayoutRotate.Serialize(Rotate_Equal.Checked ? 1 : 2, (int)Rotate_SlidesGapUpDown.Value,
				(int)(Rotate_TimeTotal.Value - InitDateTime).TotalSeconds, Rotate_OrderList);
		}

		private protected void TimerAttemptConnect_Tick(object sender, EventArgs e)
		{
			if (PlayerOK)
			{
				if (AttemptConnectCount >= MaxAttemptConnectCount)
				{
					TimerAttemptConnect.Stop();
					LabelMediaType.Text = DShowPlayer.GetStatusText();
					DShowPlayer.StopClip();
					Cursor = Cursors.Default;
				}
				else
				{
					Cursor = Cursors.AppStarting;
					AttemptConnectCount++;
					LabelMediaType.Text = DShowPlayer.GetStatusText();
				}
			}
			else
			{
				TimerAttemptConnect.Stop();
				SetDurationSettings(ResetAll: true);
			}
		}

		private protected void CopyVerseListToRotateVerseList()
		{
			if (VersesList.Items.Count > 0)
			{
				ListViewItem listViewItem = new();
				Rotate_VersesList.Items.Clear();
				for (int i = 0; i < VersesList.Items.Count; i++)
				{
					listViewItem = (ListViewItem)VersesList.Items[i].Clone();
					Rotate_VersesList.Items.Add(listViewItem);
				}
			}
			else
			{
				Rotate_VersesList.Items.Clear();
			}
		}

		private protected void Rotate_Verses_Add_Click(object sender, EventArgs e)
		{
			ToolStripButton toolStripButton = (ToolStripButton)sender;
			string InSequence = "";
			if (toolStripButton.Name == "Rotate_Verses_Add")
			{
				AddBtn_Click(Rotate_VersesList, Rotate_OrderList, ref InSequence);
			}
			else
			{
				SmartAddBtn_Click(Rotate_OrderList, ref InSequence);
			}
		}

		private protected void Rotate_VersesList_DoubleClick(object sender, EventArgs e)
		{
			string InSequence = "";
			if (Rotate_VersesList.SelectedItems.Count > 0)
			{
				AddBtn_Click(Rotate_VersesList, Rotate_OrderList, ref InSequence);
			}
		}

		private protected void Rotate_OrderList_Btn_Click(object sender, EventArgs e)
		{
			ToolStripButton toolStripButton = (ToolStripButton)sender;
			string InSequence = "";
			if (toolStripButton.Name == "Rotate_OrderList_Up")
			{
				MoveUPBtn_Click(Rotate_OrderList, ref InSequence);
			}
			else if (toolStripButton.Name == "Rotate_OrderList_Down")
			{
				MoveDownBtn_Click(Rotate_OrderList, ref InSequence);
			}
			else
			{
				DelBtn_Click(Rotate_OrderList, ref InSequence);
			}
		}

		private protected void Rotate_OrderList_KeyUp(object sender, KeyEventArgs e)
		{
			string InSequence = "";
			Action_OrderList_KeyUpEvent(Rotate_OrderList, e, ref InSequence);
		}

		private protected void btnDuration_Click(object sender, EventArgs e)
		{
			DateTime value = InitDateTime.Add(new TimeSpan(0, 0, (int)CurMediaLength));
			Rotate_TimeTotal.Value = value;
		}

		private protected void CMRegion1_Copy_Click(object sender, EventArgs e)
		{
			Gf.ClipboardCopyTextBox(tbLyrics1);
		}

		private protected void CMRegion1_Paste_Click(object sender, EventArgs e)
		{
			Gf.ClipboardPasteTextBox(tbLyrics1, tbLyrics1.SelectionStart);
		}

		private protected void CMRegion2_Copy_Click(object sender, EventArgs e)
		{
			Gf.ClipboardCopyTextBox(tbLyrics2);
		}

		private protected void CMRegion2_Paste_Click(object sender, EventArgs e)
		{
			Gf.ClipboardPasteTextBox(tbLyrics2, tbLyrics2.SelectionStart);
		}

		private protected void BuildLyricsContextMenu(int InRegion)
		{
			if (InRegion == 1)
			{
				BuildContextMenuItems(CMRegion1, InRegion, SetChordsMenu);
			}
			else
			{
				BuildContextMenuItems(CMRegion2, InRegion, SetChordsMenu);
			}
		}

		private protected void BuildContextMenuItems(ContextMenuStrip InContextMenu, int InRegion, bool InSetChordsMenu)
		{
			InContextMenu.Items.Clear();
			ToolStripMenuItem toolStripMenuItem = new();
			toolStripMenuItem = new ToolStripMenuItem();
			toolStripMenuItem.Name = InContextMenu.Name + "_Copy";
			toolStripMenuItem.Text = UiText.Get(FormTextKey, "Copy");
			InContextMenu.Items.Add(toolStripMenuItem);
			if (InRegion == 1)
			{
				toolStripMenuItem.Click += new EventHandler(CMRegion1_Copy_Click).Invoke;
			}
			else
			{
				toolStripMenuItem.Click += new EventHandler(CMRegion2_Copy_Click).Invoke;
			}
			toolStripMenuItem = new ToolStripMenuItem();
			toolStripMenuItem.Name = InContextMenu.Name + "_Paste";
			toolStripMenuItem.Text = UiText.Get(FormTextKey, "Paste");
			InContextMenu.Items.Add(toolStripMenuItem);
			if (InRegion == 1)
			{
				toolStripMenuItem.Click += new EventHandler(CMRegion1_Paste_Click).Invoke;
			}
			else
			{
				toolStripMenuItem.Click += new EventHandler(CMRegion2_Paste_Click).Invoke;
			}
			if (InSetChordsMenu)
				Gf.AddChordMenuItems(InContextMenu, InRegion, ContextMenuChords_Click);
		}

		private protected void ContextMenuChords_Click(object sender, EventArgs e)
		{
			try
			{
				ToolStripMenuItem toolStripMenuItem = (ToolStripMenuItem)sender;
				if (DataUtil.ObjToInt(toolStripMenuItem.Tag) == 1)
				{
					tbLyrics1.SelectionStart = tbLyrics1MouseUpPos;
					tbLyrics1.SelectionLength = 0;
					InsertingPresetItem = true;
					Gf.InsertChordAboveCurrentLine(tbLyrics1, toolStripMenuItem.Text);
					InsertingPresetItem = false;
					Lyrics_TextChanged(1);
				}
				else
				{
					tbLyrics2.SelectionStart = tbLyrics2MouseUpPos;
					tbLyrics2.SelectionLength = 0;
					InsertingPresetItem = true;
					Gf.InsertChordAboveCurrentLine(tbLyrics2, toolStripMenuItem.Text);
					InsertingPresetItem = false;
					Lyrics_TextChanged(2);
				}
			}
			catch
			{
			}
		}

		private protected void RightToLeft_Click(object sender, EventArgs e)
		{
			CheckBox checkBox = (CheckBox)sender;
			string name = checkBox.Name;
			if (name == "R1RightToLeft")
			{
				SetRightToLeftAtRegion(1, checkBox.Checked);
			}
			else if (name == "R2RightToLeft")
			{
				SetRightToLeftAtRegion(2, checkBox.Checked);
			}
		}

		private protected void SetRightToLeftAtRegion(int InRegion, bool IsTrue)
		{
			if (InRegion == 1)
			{
				SetRightToLeft1 = IsTrue;
				tbLyrics1.RightToLeft = (IsTrue ? RightToLeft.Yes : RightToLeft.No);
				ClearErrorMessage(1);
				tbLyrics1.Invalidate();
			}
			else
			{
				SetRightToLeft2 = IsTrue;
				tbLyrics2.RightToLeft = (IsTrue ? RightToLeft.Yes : RightToLeft.No);
				ClearErrorMessage(2);
				tbLyrics2.Invalidate();
			}
		}

		private protected void tbLyrics1_MouseUp(object sender, MouseEventArgs e)
		{
			if (e.Button == MouseButtons.Right)
			{
				tbLyrics1MouseUpPos = tbLyrics1.GetCharIndexFromPosition(new System.Drawing.Point(e.X, e.Y));
			}
		}

		private protected void tbLyrics2_MouseUp(object sender, MouseEventArgs e)
		{
			if (e.Button == MouseButtons.Right)
			{
				tbLyrics2MouseUpPos = tbLyrics2.GetCharIndexFromPosition(new System.Drawing.Point(e.X, e.Y));
			}
		}

		private protected void Main_ChordsMenu_Click(object sender, EventArgs e)
		{
			SetMenuChordsMenu(Main_ChordsMenu.Checked);
		}

		private protected void Menu_ChordsMenu_Click(object sender, EventArgs e)
		{
			SetMenuChordsMenu(Menu_ChordsMenu.Checked);
		}

		private protected void SetMenuChordsMenu(bool IsChecked)
		{
			SetChordsMenu = IsChecked;
			Main_ChordsMenu.Checked = SetChordsMenu;
			Menu_ChordsMenu.Checked = SetChordsMenu;
			BuildLyricsContextMenu(1);
			BuildLyricsContextMenu(2);
		}

		private protected Button Btn_BookRef;

		private protected Button Btn_Copyright;

		private protected Button Btn_Title;

		private protected Button Btn_Title2;

		private protected Button Btn_UserRef;

		private protected Button Btn_Writer;

		private protected Button btnAddPosition;

		private protected Button btnClearMediaPositions;

		private protected Button btnDuration;

		private protected Button FastForwardBtn;

		private protected Button FastReverseBtn;

		private protected Button PlayPauseBtn;

		private protected Button R1Chinese;

		private protected Button R1Redo;

		private protected Button R1Undo;

		private protected Button R1VerseFormat;

		private protected Button R2Chinese;

		private protected Button R2Redo;

		private protected Button R2Undo;

		private protected Button R2VerseFormat;

		private protected Button StopBtn;

		private protected Button SyncBtnDown;

		private protected Button SyncBtnUp;

		private protected CheckBox R1RightToLeft;

		private protected CheckBox R2RightToLeft;

		private protected ColumnHeader columnHeader1;

		private protected ColumnHeader columnHeader10;

		private protected ColumnHeader columnHeader2;

		private protected ColumnHeader columnHeader3;

		private protected ColumnHeader columnHeader4;

		private protected ColumnHeader columnHeader6;

		private protected ColumnHeader columnHeader7;

		private protected ColumnHeader columnHeader8;

		private protected ColumnHeader columnHeader9;

		private protected ComboBox LicAdminInfo1;

		private protected ComboBox LicAdminInfo2;

		private protected ComboBox SongCapo;

		private protected ComboBox SongFolder;

		private protected ComboBox SongKey;

		private protected ComboBox SongTiming;

		private protected ContextMenuStrip CMRegion1;

		private protected ContextMenuStrip CMRegion2;

		private protected DateTimePicker Rotate_TimeTotal;

		private protected RotationTimingPanel flowLayoutRotate;

		private protected GroupBox groupBox1;

		private protected GroupBox groupBox2;

		private protected GroupBox groupBox3;

		private protected GroupBox groupBoxRotateVerses;

		private protected Label label10;

		private protected Label label11;

		private protected Label label12;

		private protected Label label13;

		private protected Label label14;

		private protected Label label16;

		private protected Label label17;

		private protected Label label19;

		private protected Label label2;

		private protected Label label21;

		private protected Label label23;

		private protected Label label24;

		private protected Label label3;

		private protected Label label4;

		private protected Label label5;

		private protected Label label6;

		private protected Label label7;

		private protected Label label8;

		private protected Label label9;

		private protected Label labelDur;

		private protected Label LabelDuration;

		private protected Label labelMed;

		private protected Label LabelMediaType;

		private protected Label labelNoPlayer1;

		private protected Label labelNoPlayer2;

		private protected Label labelPos;

		private protected Label LabelPosition;

		private protected Label LabeltbLyrics;

		private protected Label LabeltbLyrics2;

		private protected Label labelVol;

		private protected ListView OrderList;

		private protected ListView Rotate_OrderList;

		private protected ListView Rotate_VersesList;

		private protected ListView VersesList;

		private protected MenuStrip menuStripMain;

		private protected NumericUpDown Rotate_SlidesGapUpDown;

		private protected OpenFileDialog OpenFileDialog1;

		private protected Panel LinkTitle2Pic;

		private protected Panel panel1;

		private protected Panel panel10;

		private protected Panel panel12;

		private protected Panel panel13;

		private protected Panel panel14;

		private protected Panel panel2;

		private protected Panel panel4;

		private protected Panel panel6;

		private protected Panel panel7;

		private protected Panel panel8;

		private protected Panel panelLinkTitle2Lookup;

		private protected Panel panelLoc;

		private protected Panel panelNoPlayer;

		private protected Panel panelOrderList;

		private protected Panel panelPlayBtns;

		private protected Panel panelR1Left;

		private protected Panel panelR1Top;

		private protected Panel panelR2All;

		private protected Panel panelR2Left;

		private protected Panel panelR2Top;

		private protected Panel panelRotate;

		private protected Panel panelRotate_Media;

		private protected Panel panelRotate_OrderList;

		private protected Panel panelRotate_Sample;

		private protected Panel panelRotate_Verses;

		private protected Panel panelRotateLeft;

		private protected Panel panelRotateLeftTop1;

		private protected Panel panelRotateLeftTop2;

		private protected Panel panelSeqSet;

		private protected Panel panelSeqUpDown;

		private protected Panel panelVerses;

		private protected RadioButton Rotate_Equal;

		private protected RadioButton Rotate_Multiple;

		private protected RichTextBox tbLyrics1;

		private protected RichTextBox tbLyrics2;

		private protected SplitContainer splitContainer1;

		private protected SplitContainer splitContainerMain;

		private protected SplitContainer splitContainerRotate;

		private protected StatusStrip statusStrip1;

		private protected TabControl tabRightPane;

		private protected TabPage tabRight_Region2;

		private protected TabPage tabRight_Rotate;

		private protected TextBox BookReference;

		private protected TextBox CopyrightInfo;

		private protected TextBox Rotate_tbSourceLocation;

		private protected TextBox SongNumber;

		private protected TextBox SongTitle;

		private protected TextBox SongTitle2;

		private protected TextBox UserReference;

		private protected TextBox WriterInfo;

		private protected Timer TimerAttemptConnect;

		private protected Timer TimerEditRequest;

		private protected Timer TimerFast;

		private protected Timer TimerTrack;

		private protected ToolStrip toolStrip1;

		private protected ToolStrip toolStrip2;

		private protected ToolStrip toolStrip3;

		private protected ToolStrip toolStripRotate_SeqSet;

		private protected ToolStrip toolStripRotate_SeqUpDown;

		private protected ToolStrip toolStripSeqSet;

		private protected ToolStrip toolStripSeqUpDown;

		private protected ToolStripButton Main_ChordsMenu;

		private protected ToolStripButton Main_Import;

		private protected ToolStripButton Main_New;

		private protected ToolStripButton Main_Save;

		private protected ToolStripButton Main_SaveExit;

		private protected ToolStripButton Main_TransposeDown;

		private protected ToolStripButton Main_TransposeUp;

		private protected ToolStripButton Main_WordWrap;

		private protected ToolStripButton OrderList_Delete;

		private protected ToolStripButton OrderList_Down;

		private protected ToolStripButton OrderList_Up;

		private protected ToolStripButton Rotate_LocationBtn;

		private protected ToolStripButton Rotate_OrderList_Delete;

		private protected ToolStripButton Rotate_OrderList_Down;

		private protected ToolStripButton Rotate_OrderList_Up;

		private protected ToolStripButton Rotate_Verses_Add;

		private protected ToolStripButton Rotate_Verses_SmartAdd;

		private protected ToolStripButton Title2_LookUp;

		private protected ToolStripButton Verses_Add;

		private protected ToolStripButton Verses_SmartAdd;

		private protected ToolStripComboBox ComboFontName;

		private protected ToolStripComboBox ComboMainFontSize;

		private protected ToolStripComboBox ComboNotationFontSize;

		private protected ToolStripMenuItem CMRegion1_Copy;

		private protected ToolStripMenuItem CMRegion1_Paste;

		private protected ToolStripMenuItem CMRegion2_Copy;

		private protected ToolStripMenuItem CMRegion2_Paste;

		private protected ToolStripMenuItem Menu_ChordsMenu;

		private protected ToolStripMenuItem Menu_EditHistoryList;

		private protected ToolStripMenuItem Menu_Exit;

		private protected ToolStripMenuItem Menu_Import;

		private protected ToolStripMenuItem Menu_MainFile;

		private protected ToolStripMenuItem Menu_MainTools;

		private protected ToolStripMenuItem Menu_New;

		private protected ToolStripMenuItem Menu_Save;

		private protected ToolStripMenuItem Menu_SaveExit;

		private protected ToolStripMenuItem Menu_TransposeDown;

		private protected ToolStripMenuItem Menu_TransposeUp;

		private protected ToolStripMenuItem Menu_WordWrap;

		private protected ToolStripSeparator Menu_EditHistorySeparator;

		private protected ToolStripSeparator toolStripSeparator1;

		private protected ToolStripSeparator toolStripSeparator16;

		private protected ToolStripSeparator toolStripSeparator18;

		private protected ToolStripSeparator toolStripSeparator2;

		private protected ToolStripSeparator toolStripSeparator3;

		private protected ToolStripSeparator toolStripSeparator4;

		private protected ToolStripSeparator toolStripSeparator5;

		private protected ToolStripStatusLabel toolStripStatusLabel1;

		private protected ToolTip toolTip1;

		private protected TrackBar TrackBarDuration;

		private protected TrackBar TrackBarVolume;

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

		private protected void tbLyrics_DragEnter(object sender, DragEventArgs e)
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
	}
