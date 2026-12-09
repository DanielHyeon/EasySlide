using System;
using System.Collections.Generic;
using System.Data;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Text;
using System.Windows.Forms;
using System.Xml;
using Axicultus.Localization;
using Axicultus.Module;
using Axicultus.Util;

namespace Axicultus;

	internal unsafe partial class Gf
	{

		static string getStrConv(string source, string codepage)
		{
			try
			{
				// Example codepage for simplified Chinese: x-cp20936
				System.Text.Encoding encoding = Encoding.GetEncoding(codepage);

				byte[] bytes = encoding.GetBytes(source);

				return encoding.GetString(bytes);
			}
			catch (Exception e)
			{
				Console.WriteLine(e.Message);
				Console.WriteLine(e.StackTrace);
			}

			return source;
		}

		public static bool ValidateTitleDetails(string InString, string Heading)
		{
			char[] anyOf =
        [
            '[',
				']',
				'*',
				'"',
				'<',
				'>'
			];
			if (InString.IndexOfAny(anyOf) >= 0)
			{
				MessageBox.Show(UiText.Format("gfLyrics", "InvalidTitleChars", Heading));
				return false;
			}
			if (InString.Length > 100)
			{
				MessageBox.Show(UiText.Format("gfLyrics", "TitleTooLong", Heading, InString.Length));
				return false;
			}
			return true;
		}

		public static void Merge_Songs(SongSettings InItem1, SongSettings InItem2, ref string CombinedLyrics, ref string CombinedNotations)
		{
			FormatDisplayLyrics(InItem1, PrepareSlides: false, UseStoredSequence: true);
			FormatDisplayLyrics(InItem2, PrepareSlides: false, UseStoredSequence: true);
			ListViewItem listViewItem = new();
			TempItem1.LyricsAndNotationsList.Items.Clear();
			bool keepFirstHeading = false;
			// The verses in the order of the first item, then those only the second item has, in its order. A heading
			// of the first item places its verse even without lines under it: a song with one language in region 1
			// and two in region 2 keeps some verses in the second item only, and they used to move behind the others.
			// An item without lyrics still lists one empty line as verse 1; that is not a verse of the song.
			string verses = "";
			if (InItem1.CompleteLyrics != "")
			{
				int verse = 1;
				foreach (string line in InItem1.CompleteLyrics.Split('\n'))
				{
					if (verseNumbersByHeading.TryGetValue(line, out int heading))
					{
						if (heading == REGION2)
						{
							continue;
						}
						verse = heading;
					}
					if (!verses.Contains((char)verse))
					{
						verses += (char)verse;
					}
				}
			}
			if (InItem2.CompleteLyrics != "")
			{
				foreach (char verse in InItem2.SongSequence)
				{
					if (!verses.Contains(verse))
					{
						verses += verse;
					}
				}
			}
			for (int i = 0; i < verses.Length; i++)
			{
				int verseIndex = verses[i];
				// Nothing but empty lines in the second item gets no region marker: a single marker right above a
				// heading reads back as the form that keeps all of region 2 after one marker (IsNewR2Format).
				bool inSecondItem = InItem2.CompleteLyrics != "" && InItem2.VersePresent[verseIndex] && InItem2.VerseLineLoc[verseIndex, 1] >= 0;
				if (!InItem1.VersePresent[verseIndex] && !inSecondItem)
				{
					continue; // A heading without lines in either item is not stored.
				}
				// The heading of the first verse is stored when the lyrics have it as a line of their own. A symbol inside
				// a line ("[1]  ", "[1] text") is lyric text: a heading added for it made the saved lyrics hold the symbol
				// twice, which the editor refuses the next time.
				string headingLine = "\n" + VerseSymbol[verseIndex] + "\n";
				if (TempItem1.LyricsAndNotationsList.Items.Count == 0 && (("\n" + InItem1.CompleteLyrics + "\n").Contains(headingLine, StringComparison.Ordinal) || ("\n" + InItem2.CompleteLyrics + "\n").Contains(headingLine, StringComparison.Ordinal)))
				{
					keepFirstHeading = true;
				}
				listViewItem = TempItem1.LyricsAndNotationsList.Items.Add(VerseSymbol[verseIndex]);
				listViewItem.SubItems.Add("");
				// VerseLineLoc only reaches as far as the highest verse of its own item.
				if (InItem1.VersePresent[verseIndex] && InItem1.CompleteLyrics != "")
				{
					for (int j = InItem1.VerseLineLoc[verseIndex, 1]; j >= 0 && j <= InItem1.VerseLineLoc[verseIndex, 2]; j++)
					{
						listViewItem = TempItem1.LyricsAndNotationsList.Items.Add(InItem1.LyricsAndNotationsList.Items[j].SubItems[2].Text);
						listViewItem.SubItems.Add(InItem1.LyricsAndNotationsList.Items[j].SubItems[3].Text);
					}
				}
				if (inSecondItem)
				{
					listViewItem = TempItem1.LyricsAndNotationsList.Items.Add(VerseSymbol[150]);
					listViewItem.SubItems.Add("");
					for (int k = InItem2.VerseLineLoc[verseIndex, 1]; k >= 0 && k <= InItem2.VerseLineLoc[verseIndex, 2]; k++)
					{
						listViewItem = TempItem1.LyricsAndNotationsList.Items.Add(InItem2.LyricsAndNotationsList.Items[k].SubItems[2].Text);
						listViewItem.SubItems.Add(InItem2.LyricsAndNotationsList.Items[k].SubItems[3].Text);
					}
				}
			}
			if (!keepFirstHeading && TempItem1.LyricsAndNotationsList.Items.Count > 0)
			{
				TempItem1.LyricsAndNotationsList.Items[0].Remove();
			}
			CombinedLyrics = "";
			for (int i = 0; i < TempItem1.LyricsAndNotationsList.Items.Count; i++)
			{
				CombinedLyrics = CombinedLyrics + "\n" + TempItem1.LyricsAndNotationsList.Items[i].SubItems[0].Text;
			}
			CombinedLyrics = DataUtil.Mid(CombinedLyrics, 1);
			CombinedNotations = "";
			for (int i = 0; i < TempItem1.LyricsAndNotationsList.Items.Count; i++)
			{
				if (TempItem1.LyricsAndNotationsList.Items[i].SubItems[1].Text != "")
				{
					CombinedNotations = CombinedNotations + "(" + Convert.ToString(i) + ";" + TempItem1.LyricsAndNotationsList.Items[i].SubItems[1].Text + ")";
				}
			}
			CombinedLyrics = DataUtil.TrimEnd(CombinedLyrics);
		}

		public static bool UpdateRefString(string Instring, string InStringDelim, TextBox StoredTextBox, string StoredStringDelim)
		{
			string newEntries = "";
			bool found = false;
			string entry = "";
			string storedEntry = "";
			string[] entries = Instring.Split(InStringDelim[0]);
			string[] storedEntries = StoredTextBox.Text.Split(StoredStringDelim[0]);
			for (int i = 0; i <= entries.GetUpperBound(0); i++)
			{
				entry = DataUtil.Trim(entries[i]).ToLower();
				found = false;
				if (entry == "")
				{
					continue;
				}
				for (int j = 0; j <= storedEntries.GetUpperBound(0); j++)
				{
					storedEntry = DataUtil.Trim(storedEntries[j]).ToLower();
					if (entry == storedEntry)
					{
						found = true;
						j = storedEntries.GetUpperBound(0) + 1;
					}
				}
				if (!found)
				{
					newEntries = newEntries + ((newEntries != "") ? (StoredStringDelim + " ") : "") + DataUtil.Trim(entries[i]);
				}
			}
			if (newEntries != "")
			{
				StoredTextBox.Text = StoredTextBox.Text + ((StoredTextBox.Text != "") ? (StoredStringDelim + " ") : "") + newEntries;
				return true;
			}
			return false;
		}

		public static ListView ExtractLyrics(string InLyrics, string InNotations)
		{
			string OutText = "";
			string OutNotationString = "";
			string OutText2 = "";
			string OutNotationString2 = "";
			return ExtractLyrics(InLyrics, InNotations, ref OutText, ref OutNotationString, ref OutText2, ref OutNotationString2);
		}

		public static ListView ExtractLyrics(string InLyrics, string InNotations, ref string OutText1, ref string OutNotationString1, ref string OutText2, ref string OutNotationString2)
		{
			InLyrics = InLyrics.Replace("\r\n", "\n");
			if (IsNewR2Format(InLyrics))
			{
				return ExtractNewFormatLyrics(InLyrics, InNotations, ref OutText1, ref OutNotationString1, ref OutText2, ref OutNotationString2);
			}
			return ExtractDefaultFormatLyrics(InLyrics, InNotations, ref OutText1, ref OutNotationString1, ref OutText2, ref OutNotationString2);
		}

		public static ListView ExtractNewFormatLyrics(string InLyrics, string InNotations, ref string OutText1, ref string OutNotationString1, ref string OutText2, ref string OutNotationString2)
			=> ExtractLyricRegions(InLyrics, InNotations, true, ref OutText1, ref OutNotationString1, ref OutText2, ref OutNotationString2);

		public static ListView ExtractDefaultFormatLyrics(string InLyrics, string InNotations, ref string OutText1, ref string OutNotationString1, ref string OutText2, ref string OutNotationString2)
			=> ExtractLyricRegions(InLyrics, InNotations, false, ref OutText1, ref OutNotationString1, ref OutText2, ref OutNotationString2);

		private static ListView ExtractLyricRegions(string lyrics, string notations, bool separateRegions,
			ref string firstText, ref string firstNotations, ref string secondText, ref string secondNotations)
		{
			var region1Text = new StringBuilder();
			var region2Text = new StringBuilder();
			var region1Notes = new StringBuilder();
			var region2Notes = new StringBuilder();
			int region1Line = -1, region2Line = -1;
			int lineIndex = -1, notationLineIndex = -1;
			int verseNumber = 1;
			bool inSecondRegion = false;
			string currentVerseHeading = string.Empty;
			ReadOnlySpan<char> remainingNotes = notations;
			ReadOnlySpan<char> noteFields = default;
			ReadOnlySpan<char> text = lyrics;
			var headings = verseNumbersByHeading.GetAlternateLookup<ReadOnlySpan<char>>();
			var rows = new ListView();
			SetListViewColumns(rows, 4);
			foreach (Range range in text.Split('\n'))
			{
				lineIndex++;
				var line = text[range];
				// Stored notation is read in order, with at most one record consumed per lyric line.
				if (notationLineIndex < lineIndex && !remainingNotes.IsEmpty &&
					!TryReadNotationRecord(ref remainingNotes, out notationLineIndex, out noteFields))
					remainingNotes = default;

				bool isHeading = headings.TryGetValue(line, out int heading);
				if (isHeading && heading == REGION2)
				{
					inSecondRegion = true;
					if (!separateRegions && currentVerseHeading.Length > 0)
					{
						region2Text.Append(currentVerseHeading).Append('\n');
						region2Line++;
					}
					continue;
				}
				if (isHeading)
				{
					verseNumber = heading;
					currentVerseHeading = VerseSymbol[heading];
					// In the older format each new verse starts in region 1 again.
					if (!separateRegions)
						inSecondRegion = false;
				}

				int regionLine = inSecondRegion ? ++region2Line : ++region1Line;
				var regionText = inSecondRegion ? region2Text : region1Text;
				regionText.Append(line).Append('\n');
				var chords = lineIndex == notationLineIndex ? noteFields : default;
				if (!chords.IsEmpty)
				{
					var regionNotes = inSecondRegion ? region2Notes : region1Notes;
					regionNotes.Append('(').Append(regionLine).Append(';').Append(chords).Append(')');
				}
				if (!isHeading)
				{
					var row = rows.Items.Add(verseNumber.ToString());
					row.SubItems.Add(inSecondRegion ? "2" : "1");
					row.SubItems.Add(line.ToString());
					row.SubItems.Add(chords.ToString());
				}
			}
			firstText = FinishRegionText(region1Text);
			secondText = FinishRegionText(region2Text);
			firstNotations = region1Notes.ToString();
			secondNotations = region2Notes.ToString();
			return rows;

			static string FinishRegionText(StringBuilder region)
			{
				while (region.Length > 0 && region[^1] is '\r' or '\n')
					region.Length--;
				return region.ToString();
			}
		}

		public static string RTFCheck(string InString)
		{
			InString = InString.Replace("{", "\\{");
			return InString.Replace("}", "\\}");
		}

		public static string Html_MusicDisplayName(string title1, string title2, string HTMLIndexDir)
		{
			string DirPath = "";
			string FileName = "";
			if (GetMusicFileName(title1, title2, ref DirPath, ref FileName, StoreDirPath: true) == "")
			{
				return "";
			}
			int commonPrefixEnd = 0;
			if (DirPath == HTMLIndexDir)
			{
				return FileName;
			}
			for (int i = 0; i < HTMLIndexDir.Length; i++)
			{
				if (DataUtil.Mid(HTMLIndexDir, i, 1) != DataUtil.Mid(DirPath, i, 1))
				{
					commonPrefixEnd = i - 1;
					i = HTMLIndexDir.Length;
				}
			}
			if (commonPrefixEnd < 1)
			{
				return DirPath + FileName;
			}
			string relativePath = "";
			for (int i = commonPrefixEnd + 1; i <= HTMLIndexDir.Length; i++)
			{
				if (DataUtil.Mid(HTMLIndexDir, i, 1) == "\\")
				{
					relativePath += "..\\";
				}
			}
			relativePath += DataUtil.Mid(DirPath, commonPrefixEnd + 1);
			return relativePath + FileName;
		}

		// GetMusicFileName methods redirect to GetMediaFileName for compatibility
		public static void AlertSettings(AlertType InAlertType)
		{
			Alert.StopLive();
			Alert.TimeRemaining = 0;
			AlertStyle style;
			switch (InAlertType)
			{
				case AlertType.Parental:
					style = ParentalAlert;
					Alert.Text = DataUtil.Trim(ParentalAlert.Heading) + " " + Alert.ParentalDetails;
					break;
				case AlertType.Message:
					style = MessageAlert;
					Alert.Text = Alert.MessageDetails;
					break;
				default:
					return;
			}
			Alert.TextAlign = style.TextAlign;
			Alert.VerticalAlign = style.VerticalAlign;
			Alert.TextColour = style.TextColour;
			Alert.BackColour = style.BackColour;
			Alert.Flash = style.Flash;
			Alert.Scroll = style.Scroll;
			Alert.Transparent = style.Transparent;
			Alert.TimeRemaining = style.Duration;
			Alert.Font = GetReusedFont(Alert.Font, ref Alert.FontKey, style.FontName, style.FontSize, style.Bold, style.Italic, style.Underline);
			Alert.FontShadow = style.Shadow;
			Alert.FontOutline = style.Outline;
			if (InAlertType == AlertType.Parental)
			{
				Alert.ParentalLive = true;
			}
			else
			{
				Alert.MessageLive = true;
			}
		}

		private const int AlertHistoryLimit = 20;

		internal static void RecordAlertHistory(ComboBox history, string filePath)
		{
			if (history.Items.Count == 0 || history.Text != history.Items[0].ToString())
			{
				history.Items.Insert(0, history.Text);
			}
			else if (history.Items.Count <= AlertHistoryLimit)
			{
				return;
			}

			while (history.Items.Count > AlertHistoryLimit)
			{
				history.Items.RemoveAt(history.Items.Count - 1);
			}
			SaveComboBoxToTextFile(history, filePath);
		}

		public static void LoadComboBoxFromTextFile(ComboBox InComboBox, string InTextFile)
		{
			InComboBox.Items.Clear();
			string InString = "";
			if (gfFileHelpers.LoadFileContents(InTextFile, ref InString))
			{
				InString = InString.Replace("\r\n", "\n");
				try
				{
					string[] lines = InString.Split("\n"[0]);
					for (int i = 0; i <= lines.GetUpperBound(0) && i < AlertHistoryLimit; i++)
					{
						if (DataUtil.Trim(lines[i]) != "")
						{
							InComboBox.Items.Add(DataUtil.Trim(lines[i]));
						}
					}
				}
				catch
				{
				}
			}
			InComboBox.Text = "";
		}

		public static void SaveComboBoxToTextFile(ComboBox InComboBox, string InTextFile)
		{
			string fileContents = "";
			for (int i = 0; i < InComboBox.Items.Count && i < AlertHistoryLimit; i++)
			{
				if (DataUtil.Trim(InComboBox.Items[i].ToString()) != "")
				{
					fileContents = fileContents + DataUtil.TrimEnd(DataUtil.Trim(InComboBox.Items[i].ToString())) + "\r\n";
				}
			}
			FileUtil.CreateNewFile(InTextFile, FileUtil.FileContentsType.DoubleByte, fileContents);
		}

		public static void LoadListViewFromTextFile(ListView InListView, string InTextFile)
		{
			InListView.Items.Clear();
			string InString = "";
			if (gfFileHelpers.LoadFileContents(InTextFile, ref InString))
			{
				InString = InString.Replace("\r\n", "\n");
				try
				{
					string[] lines = InString.Split("\n"[0]);
					for (int i = 0; i <= lines.GetUpperBound(0); i++)
					{
						if (DataUtil.Trim(lines[i]) != "")
						{
							InListView.Items.Add(DataUtil.Trim(lines[i]));
						}
					}
				}
				catch
				{
				}
			}
			InListView.Text = "";
		}

		public static void SaveListViewToTextFile(ListView InListView, string InTextFile)
		{
			string fileContents = "";
			for (int i = 0; i < InListView.Items.Count; i++)
			{
				if (DataUtil.Trim(InListView.Items[i].Text) != "")
				{
					fileContents = fileContents + DataUtil.TrimEnd(DataUtil.Trim(InListView.Items[i].Text)) + "\r\n";
				}
			}
			FileUtil.CreateNewFile(InTextFile, FileUtil.FileContentsType.DoubleByte, fileContents);
		}

		public static string ConvertSequenceToTextString(string InSequence)
		{
			if (InSequence.Length > 0)
			{
				var symbols = new List<string>();
				foreach (int verseCode in InSequence)
				{
					// A character that is no verse code (text saved by another program) has no symbol: left out with its comma.
					string symbol = (verseCode is > 0 and < 13) ? verseCode.ToString() : verseCode < SequenceSymbol.Length ? SequenceSymbol[verseCode] : "";
					if (symbol.Length > 0) symbols.Add(symbol);
				}
				return string.Join(",", symbols);
			}
			return "";
		}

		public static string ConvertTextStringToSequence(string InSequence)
		{
			if (InSequence.Length > 0)
			{
				// Token text: a tab or a line break between the tokens or at either end separates them as a comma does (a050 design 22).
				InSequence = InSequence.Trim().Replace('\t', ',').Replace('\r', ',').Replace('\n', ',').ToLower();
				string token = "";
				int verseCode = -1;
				string sequence = "";
				while (InSequence != "")
				{
					token = DataUtil.ExtractOneInfo(ref InSequence, ',');
					verseCode = -1;
					if (token != "")
					{
						switch (token)
						{
							case "c":
								verseCode = 0;
								break;
							case "b":
								verseCode = 100;
								break;
							case "w":
								verseCode = 103;
								break;
							case "e":
								verseCode = 101;
								break;
							case "t":
								verseCode = 102;
								break;
							case "p":
								verseCode = 111;
								break;
							case "q":
								verseCode = 112;
								break;
							default:
								verseCode = DataUtil.StringToInt(token, Minus1IfBlank: true);
								// Verses 1-99, as ConvertSequenceToTextString writes them (the original's limit of 9 dropped 10 and up; a050 design 24).
								if (verseCode is > 99 or < 0)
								{
									verseCode = -1;
								}
								break;
						}
					}
					if (verseCode >= 0)
					{
						sequence += (char)verseCode;
					}
				}
				return sequence;
			}
			return "";
		}

		public static string FormatMode(int part) => PraiseBookFormat.TextStyles[part].ToRtf(part);


		public static bool LoadDataIntoItem(SongSettings InItem, DataTable dt, string InID)
		{
			try
			{
				DataRow[] arrRows = null;
				arrRows = dt.Select("SONGID='" + InID + "'");

				if (arrRows != null && arrRows.Length > 0)
				{
					return LoadDataIntoItem(InItem, arrRows[0]);
				}

				InitialiseIndividualData(InItem);
			}
			catch
			{
			}
			return false;
		}

		public static bool LoadDataIntoItem(SongSettings InItem, DataRow dr)
		{
			InitialiseIndividualData(InItem);
			try
			{
				InItem.Title = DataUtil.GetDataString(dr, "Title_1");
				InItem.Title2 = DataUtil.GetDataString(dr, "Title_2");
				InItem.SongNumber = DataUtil.GetDataInt(dr, "song_number");
				InItem.CompleteLyrics = DataUtil.GetDataString(dr, "Lyrics");
				InItem.FolderNo = DataUtil.GetDataInt(dr, "FolderNo");
				InItem.Copyright = DataUtil.GetDataString(dr, "Copyright");
				InItem.Show_LicAdminInfo1 = DataUtil.GetDataString(dr, "LICENCE_ADMIN1");
				InItem.Show_LicAdminInfo2 = DataUtil.GetDataString(dr, "LICENCE_ADMIN2");
				InItem.Format.FormatString = DataUtil.GetDataString(dr, "FORMATDATA");
				InItem.Notations = DataUtil.GetDataString(dr, "msc");
				InItem.Capo = DataUtil.GetDataInt(dr, "capo", Minus1IfBlank: true);
				InItem.SongSequence = DataUtil.GetDataString(dr, "Sequence");
				InItem.Writer = DataUtil.GetDataString(dr, "Writer");
				InItem.Book_Reference = DataUtil.GetDataString(dr, "Book_Reference");
				InItem.User_Reference = DataUtil.GetDataString(dr, "User_Reference");
				InItem.Timing = DataUtil.GetDataString(dr, "timing");
				InItem.MusicKey = DataUtil.GetDataString(dr, "key");
				InItem.Category = DataUtil.GetDataString(dr, "category");
				InItem.Settings = DataUtil.GetDataString(dr, "SETTINGS");
				return true;
			}
			catch
			{
			}
			return false;
		}
	}
