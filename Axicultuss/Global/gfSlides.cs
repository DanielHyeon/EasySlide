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

	// Slides: splitting an item's lyrics into screens and making each screen's text.
	internal unsafe partial class Gf
	{
		public static void FormatText(SongSettings InItem, Color PanelBackColour, int PanelBackColorAsScreen, Color PanelTextColor, int PaneltextColourAsRegion1)
		{
			FormatText(InItem, PanelBackColour, PanelBackColorAsScreen, PanelTextColor, PaneltextColourAsRegion1, UseDefault: true);
		}

		public static void FormatText(SongSettings InItem, Color PanelBackColour, int PanelBackColorAsScreen, Color PanelTextColor, int PaneltextColourAsRegion1, bool UseDefault)
		{
			//using var perf = PerfLog.Enabled ? PerfLog.Scope("FormatText", $"folder={(InItem != null ? InItem.FolderNo : -1)} type={(InItem != null ? InItem.Type : "null")} useDefault={UseDefault}") : null;
			var folder = Folders[InItem.FolderNo];
			var format = InItem.Format;
			ReadOnlySpan<int> fontAligns = UseDefault ? Folders[0].FontAlign : format.ShowFontAlign;
			ReadOnlySpan<int> fontBolds = UseDefault ? folder.FontBold : format.ShowFontBold;
			ReadOnlySpan<int> fontItalics = UseDefault ? folder.FontItalic : format.ShowFontItalic;
			ReadOnlySpan<int> fontUnderlines = UseDefault ? folder.FontUnderline : format.ShowFontUnderline;
			ReadOnlySpan<string> fontNames = UseDefault ? folder.FontName : format.ShowFontName;
			ReadOnlySpan<int> fontSizes = UseDefault && InItem.Type != "B" ? folder.FontSize : format.ShowFontSize;
			ReadOnlySpan<int> fontVPositions = UseDefault ? folder.FontVPosition : format.ShowFontVPosition;
			int buffer_LS_Width = OutputScreen.BufferWidth;
			int buffer_LS_Height = OutputScreen.BufferHeight;
			double previewFactor = PreviewSampleFactor;
			int leftMargin = UseDefault ? folder.LeftMargin : format.ShowLeftMargin;
			int rightMargin = UseDefault ? folder.RightMargin : format.ShowRightMargin;
			int bottomMargin = UseDefault ? folder.BottomMargin : format.ShowBottomMargin;
			int headingAlign = (UseDefault ? ListFormat.ShowSongHeadingsAlign : format.ShowSongHeadingsAlign) switch
			{
				1 => fontAligns[1],
				2 => 1,
				3 => 2,
				4 => 3,
				_ => fontAligns[0]
			};
			int headingOption = folder.HeadingOption;
			bool headingBold = folder.HeadingFontBold[0] > 0;
			bool headingItalic = folder.HeadingFontItalic[0] > 0;
			bool headingUnderline = folder.HeadingFontUnderline[0] > 0;
			bool headingChorusItalic = folder.HeadingFontItalic[1] > 0;
			int lyricsLeft = leftMargin * buffer_LS_Width / 100;
			int lyricsWidth = buffer_LS_Width - (lyricsLeft + rightMargin * buffer_LS_Width / 100);
			int lyricsAreaHeight = buffer_LS_Height - (int)(TopBorderFactor * (double)buffer_LS_Height + (ListFormat.BottomBorderFactor + 0.029999999329447746) * (double)buffer_LS_Height + (double)(bottomMargin * buffer_LS_Height / 100));
			OutputScreen.TopBorderSize = (int)((double)buffer_LS_Height * TopBorderFactor);

			using var image = new Bitmap(lyricsWidth, 1, PixelFormat.Format24bppRgb);
			using var graphics = Graphics.FromImage(image);
			SizeF layoutArea = new(lyricsWidth, 32000f);
			int i;
			FontStyle fontStyle;
			int fontSize;
			double previewFontSize;
			for (i = 0; i <= 2; i++)
			{
				int formatIndex = (i < 2) ? i : 0;
				fontStyle = FontStyle.Regular;
				FontStyle chorusFontStyle = FontStyle.Regular;
				if (i == 2 && headingOption != 0)
				{
					if (headingOption == 2)
					{
						if (headingBold)
						{
							fontStyle |= FontStyle.Bold;
							chorusFontStyle |= FontStyle.Bold;
						}
						if (headingItalic)
						{
							fontStyle |= FontStyle.Italic;
						}
						if (headingChorusItalic)
						{
							chorusFontStyle |= FontStyle.Italic;
						}
						if (headingUnderline)
						{
							fontStyle |= FontStyle.Underline;
							chorusFontStyle |= FontStyle.Underline;
						}
					}
					else
					{
						if (fontBolds[formatIndex] > 0 || headingBold)
						{
							fontStyle |= FontStyle.Bold;
							chorusFontStyle |= FontStyle.Bold;
						}
						if (fontItalics[formatIndex] > 0 || headingItalic)
						{
							fontStyle |= FontStyle.Italic;
						}
						if (fontItalics[formatIndex] > 0 || headingChorusItalic)
						{
							chorusFontStyle |= FontStyle.Italic;
						}
						if (fontUnderlines[formatIndex] > 0 || headingUnderline)
						{
							fontStyle |= FontStyle.Underline;
							chorusFontStyle |= FontStyle.Underline;
						}
					}
				}
				else
				{
					if (fontBolds[formatIndex] > 0)
					{
						fontStyle |= FontStyle.Bold;
						chorusFontStyle |= FontStyle.Bold;
					}
					if (fontItalics[formatIndex] > 0)
					{
						fontStyle |= FontStyle.Italic;
					}
					if (fontUnderlines[formatIndex] > 0)
					{
						fontStyle |= FontStyle.Underline;
						chorusFontStyle |= FontStyle.Underline;
					}
					if (fontItalics[formatIndex] > 0 || fontItalics[formatIndex + 2] > 0)
					{
						chorusFontStyle |= FontStyle.Italic;
					}
				}
				InItem.Lyrics[i].ForeColour = UseDefault ? ListFormat.ShowFontColour[formatIndex].ToArgb() : format.ShowFontColour[formatIndex];
            InItem.Lyrics[i].TextAlign = ((i == 2) ? headingAlign : fontAligns[formatIndex]) switch
            {
                3 => StringAlignment.Far,
                1 => StringAlignment.Near,
                _ => StringAlignment.Center,
            };
            fontSize = DisplayFontSize(fontSizes[formatIndex], buffer_LS_Width, i, InItem.FolderNo);
				previewFontSize = (double)fontSize / previewFactor;
				// The item's fonts are only measured here; elsewhere only their name, style and size are read,
				// so the ones replaced can be disposed.
				try
				{
					ReplaceFont(ref InItem.Lyrics[i].FS_Font, new Font(fontNames[formatIndex], fontSize, fontStyle));
					ReplaceFont(ref InItem.Lyrics[i].FS_ChorusFont, new Font(fontNames[formatIndex], fontSize, chorusFontStyle));
				}
				catch
				{
					ReplaceFont(ref InItem.Lyrics[i].FS_Font, new Font("Microsoft Sans Serif", fontSize, fontStyle));
					ReplaceFont(ref InItem.Lyrics[i].FS_ChorusFont, new Font("Microsoft Sans Serif", fontSize, chorusFontStyle));
				}
				try
				{
					ReplaceFont(ref InItem.Lyrics[i].Font, new Font(fontNames[formatIndex], (float)((previewFontSize > 0.0) ? previewFontSize : 1.0), fontStyle));
					ReplaceFont(ref InItem.Lyrics[i].ChorusFont, new Font(fontNames[formatIndex], (float)((previewFontSize > 0.0) ? previewFontSize : 1.0), chorusFontStyle));
				}
				catch
				{
					ReplaceFont(ref InItem.Lyrics[i].Font, new Font("Microsoft Sans Serif", (float)((previewFontSize > 0.0) ? previewFontSize : 1.0), fontStyle));
					ReplaceFont(ref InItem.Lyrics[i].ChorusFont, new Font("Microsoft Sans Serif", (float)((previewFontSize > 0.0) ? previewFontSize : 1.0), chorusFontStyle));
				}
			}
			double headingHeight = (double)graphics.MeasureString("A", InItem.Lyrics[2].FS_Font, layoutArea).Height * 1.1;
			if (headingHeight > (double)lyricsAreaHeight / 4.0)
			{
				headingHeight = (double)lyricsAreaHeight / 4.0;
			}
			for (i = 0; i <= 2; i++)
			{
				InItem.Lyrics[i].Visible = false;
				InItem.Lyrics[i].FS_Width = lyricsWidth;
				InItem.Lyrics[i].FS_Left = lyricsLeft;
				InItem.Lyrics[i].FS_Top = SetLyricsTopPos(fontVPositions[(i < 2) ? i : 0], buffer_LS_Height) + ((i == 0) ? ((int)headingHeight) : 0);
				if (i == 2)
				{
					InItem.Lyrics[i].FS_Height = (int)headingHeight;
					InItem.Lyrics[i].FS_Height_R2Bound = InItem.Lyrics[i].FS_Height;
					InItem.Lyrics[0].FS_Height_R2Bound = InItem.Lyrics[1].FS_Top - InItem.Lyrics[0].FS_Top;
					InItem.Lyrics[0].Height_R2Bound = Convert.ToInt32((double)InItem.Lyrics[0].FS_Height_R2Bound / previewFactor);
				}
				else
				{
					InItem.Lyrics[i].FS_Height = lyricsAreaHeight - InItem.Lyrics[i].FS_Top;
					InItem.Lyrics[i].FS_Height_R2Bound = InItem.Lyrics[i].FS_Height;
				}
				InItem.Lyrics[i].Width = Convert.ToInt32((double)InItem.Lyrics[i].FS_Width / previewFactor);
				InItem.Lyrics[i].Left = Convert.ToInt32((double)InItem.Lyrics[i].FS_Left / previewFactor);
				InItem.Lyrics[i].Top = Convert.ToInt32((double)InItem.Lyrics[i].FS_Top / previewFactor);
				InItem.Lyrics[i].Height = Convert.ToInt32((double)InItem.Lyrics[i].FS_Height / previewFactor);
				InItem.Lyrics[i].Height_R2Bound = Convert.ToInt32((double)InItem.Lyrics[i].FS_Height_R2Bound / previewFactor);
			}
			i = 3;
			InItem.Lyrics[i].BackColour = PanelBackColour.ToArgb();
			InItem.Lyrics[i].Transparent = ((PanelBackColorAsScreen > 0) ? true : false);
			InItem.Lyrics[i].ForeColour = ((PaneltextColourAsRegion1 > 0) ? InItem.Lyrics[0].ForeColour : ListFormat.PanelTextColour.ToArgb());
			InItem.Lyrics[i].FS_Width = buffer_LS_Width - buffer_LS_Width / 50;
			InItem.Lyrics[i].FS_Left = (buffer_LS_Width - InItem.Lyrics[i].FS_Width) / 2;
			fontStyle = FontStyle.Regular;
			if (ListFormat.ShowDataDisplayFontBold > 0)
			{
				fontStyle |= FontStyle.Bold;
			}
			if (ListFormat.ShowDataDisplayFontItalic > 0)
			{
				fontStyle |= FontStyle.Italic;
			}
			if (ListFormat.ShowDataDisplayFontUnderline > 0)
			{
				fontStyle |= FontStyle.Underline;
			}
			InItem.Lyrics[i].TextAlign = StringAlignment.Near;
			double bottomBorderHeight = ListFormat.BottomBorderFactor * (double)buffer_LS_Height;
			InItem.Lyrics[i].FS_Height = (int)(bottomBorderHeight * 0.8);
			InItem.Lyrics[i].FS_Top = buffer_LS_Height - InItem.Lyrics[i].FS_Height;
			fontSize = 40;
			Font font;
			try
			{
				font = new Font(ListFormat.ShowDataDisplayFontName, fontSize, fontStyle);
			}
			catch
			{
				font = new Font("Microsoft Sans Serif", fontSize, fontStyle);
			}
			while (graphics.MeasureString("A", font, layoutArea).Height > (float)(InItem.Lyrics[i].FS_Height * 9 / 20) && font.Size > 1f)
			{
				fontSize--;
				ReplaceFont(ref font, new Font(font.Name, fontSize, fontStyle));
			}
			fontSize = (int)font.Size + 1;
			previewFontSize = (double)font.Size / previewFactor;
			InItem.Lyrics[i].FS_Height_R2Bound = InItem.Lyrics[i].FS_Height;
			InItem.Lyrics[i].Width = (int)((double)InItem.Lyrics[i].FS_Width / previewFactor);
			InItem.Lyrics[i].Left = (int)((double)InItem.Lyrics[i].FS_Left / previewFactor);
			InItem.Lyrics[i].Top = (int)((double)InItem.Lyrics[i].FS_Top / previewFactor);
			InItem.Lyrics[i].Height = (int)((double)InItem.Lyrics[i].FS_Height / previewFactor);
			InItem.Lyrics[i].Height_R2Bound = (int)((double)InItem.Lyrics[i].FS_Height_R2Bound / previewFactor);
			ReplaceFont(ref InItem.Lyrics[i].FS_Font, new Font(font.Name, fontSize, fontStyle));
			ReplaceFont(ref InItem.Lyrics[i].Font, new Font(font.Name, (!(previewFontSize > 0.0)) ? 1 : ((int)previewFontSize), fontStyle));
			font.Dispose();
			//graphics.Dispose();
			//image.Dispose();
		}

		// The current slide within the item's slides and a real folder, before the show draws the item: a refresh can
		// leave the slide past a shorter item's end, and folder 0 has no line spacing or headings of its own.
		internal static void KeepSlideInRange(SongSettings item)
		{
			item.CurSlide = item.CurSlide < 1 ? 1 : (item.CurSlide > item.TotalSlides ? item.TotalSlides : item.CurSlide);
			item.FolderNo = item.FolderNo <= 0 ? 1 : item.FolderNo;
		}

		// The slide count can change when the operator toggles paragraph fitting mid-item.
		// Locate its first text line again even if repeated blank separators have collapsed.
		internal static bool RepaginateTextFile(SongSettings item)
		{
			if (item.Type != "T")
				return false;

			int firstLine = 0;
			int column = 1;
			if (item.CurSlide > 0 && item.CurSlide <= item.TotalSlides)
			{
				column = item.Slide[item.CurSlide, 1] >= 0 ? 1 : 3;
				firstLine = item.Slide[item.CurSlide, column];
			}
			var rows = item.LyricsAndNotationsList.Items;
			int linesBefore = 0;
			for (int i = 0; i < firstLine; i++)
				if (!string.IsNullOrWhiteSpace(rows[i].SubItems[2].Text))
					linesBefore++;

			FormatDisplayLyrics(item, PrepareSlides: true, UseStoredSequence: true);
			item.CurSlide = Math.Clamp(item.CurSlide, 1, Math.Max(1, item.TotalSlides));
			for (int line = 0; line < rows.Count; line++)
			{
				if (string.IsNullOrWhiteSpace(rows[line].SubItems[2].Text) || linesBefore-- > 0)
					continue;
				for (int slide = 1; slide <= item.TotalSlides; slide++)
				{
					if (item.Slide[slide, column] >= 0 && item.Slide[slide, column] <= line && line <= item.Slide[slide, column + 1])
					{
						item.CurSlide = slide;
						break;
					}
				}
				break;
			}
			return true;
		}

		// a071: shown chords take room on every line (GetOneScreen), so the slides are cut again when they are switched.
		// Formats the item's slides again and stays on the slide holding the line the item showed first.
		internal static void FormatKeepingShownLine(SongSettings item)
		{
			int[,] before = (int[,])item.Slide.Clone();
			int totalBefore = item.TotalSlides;
			FormatDisplayLyrics(item, PrepareSlides: true, UseStoredSequence: true);
			KeepShownLine(item, before, totalBefore);
		}

		// After the item's slides were cut again: the slide holding the line it showed first on the slides cut before.
		internal static void KeepShownLine(SongSettings item, int[,] before, int totalBefore)
		{
			// A PowerPoint or media item counts its own slides: its slide stays.
			if (item.Type is "P" or "M")
				return;
			item.CurSlide = SlideAtSameLine(before, totalBefore, item.CurSlide, item.Slide, item.TotalSlides);
		}

		// The slide of the slides cut now that holds the first line of a slide cut before, at the same place in the song's
		// sequence (a chorus sung again stays the one shown). Without such a line, the slide number within the new slides.
		internal static int SlideAtSameLine(int[,] before, int totalBefore, int slide, int[,] after, int totalAfter)
		{
			int kept = Math.Clamp(slide, 1, Math.Max(1, totalAfter));
			if (slide < 1 || slide > totalBefore)
				return kept;
			int column = before[slide, 1] >= 0 ? 1 : 3;
			int line = before[slide, column];
			if (line < 0)
				return kept;
			static bool Holds(int[,] slides, int slide, int column, int line) =>
				slides[slide, column] >= 0 && slides[slide, column] <= line && line <= slides[slide, column + 1];
			int repeats = 0;
			for (int earlier = 1; earlier < slide; earlier++)
				if (Holds(before, earlier, column, line))
					repeats++;
			for (int now = 1; now <= totalAfter; now++)
				if (Holds(after, now, column, line) && repeats-- == 0)
					return now;
			return kept;
		}

		private static bool FitWholeLyricPage(SongSettings item) =>
			item.Type != "B" && (!TextLayout.AutoTextOverflow || item.RotateStyle == 2 || (item.Type == "T" && TextLayout.FitTextFileParagraphs));

		public static void FormatDisplayLyrics(SongSettings InItem, bool PrepareSlides, bool UseStoredSequence)
		{
			//using var perf = PerfLog.Enabled ? PerfLog.Scope("FormatDisplayLyrics", $"prepare={PrepareSlides} useStored={UseStoredSequence} lyricsLen={(InItem != null && InItem.CompleteLyrics != null ? InItem.CompleteLyrics.Length : 0)}") : null;
			int showNotations = InItem.UseDefaultFormat ? ListFormat.ShowNotations : InItem.Format.ShowNotations;
			int transposeOffset = (!InItem.UseDefaultFormat) ? InItem.Format.TransposeOffset : ((ListFormat.ShowCapoZero == 1) ? IncrementChord(ref InItem.Capo, 0) : 0);
			ListViewItem listViewItem;
			InItem.CompleteLyrics = InItem.CompleteLyrics.Replace("\r\n", "\n");
			if (InItem != null && InItem.Capo < 0)
			{
				InItem.Capo = -1;
			}
			if (Show.NotationsToggled == 1)
			{
				showNotations = ((showNotations <= 0) ? 1 : 0);
			}
			// The chords the show displays (shown or not, transposed or not) belong to a list with slides. A list
			// without slides is merged and saved (Merge_Songs, FrmSmartMerge) and keeps the chords of the item.
			if (PrepareSlides && showNotations == 1)
			{
				if (transposeOffset > 0)
				{
					InItem.Notations = TransposeNotations(InItem.OriginalNotations, InItem.Format.PreviousTransposeOffset, transposeOffset, InItem.MusicKey);
				}
				else
				{
					InItem.Notations = InItem.OriginalNotations;
				}
			}
			Array.Clear(InItem.VersePresent);
			bool fitParagraphs = InItem.Type == "T" && TextLayout.FitTextFileParagraphs;
			string lyrics = fitParagraphs ? InItem.CompleteLyrics.Replace('\r', '\n') : InItem.CompleteLyrics;
			using ListView listView = ExtractLyrics(lyrics, InItem.Notations);
			InItem.LyricsAndNotationsList.Items.Clear();
			int highestVerse = 1;
			if (InItem.RotateStyle == 2)
			{
				InItem.SongSequence = InItem.RotateSequence;
			}
			InItem.SongBasicSequence = "";
			for (int i = 0; i < listView.Items.Count; i++)
			{
				var row = listView.Items[i];
				if (fitParagraphs && string.IsNullOrWhiteSpace(row.SubItems[2].Text))
					row.SubItems[2].Text = "";
				int verseNumber = DataUtil.StringToInt(row.Text);
				if (!InItem.VersePresent[verseNumber])
				{
					InItem.VersePresent[verseNumber] = true;
					InItem.SongBasicSequence += (char)verseNumber;
					highestVerse = Math.Max(highestVerse, verseNumber);
				}
			}
			for (int i = 0; i <= highestVerse; i++)
			{
				if (!InItem.VersePresent[i])
				{
					continue;
				}
				for (int j = 0; j < listView.Items.Count; j++)
				{
					if (listView.Items[j].SubItems[0].Text == i.ToString() && listView.Items[j].SubItems[1].Text == "1")
					{
						string verseKey = i.ToString();
						listViewItem = InItem.LyricsAndNotationsList.Items.Add(verseKey);
						listViewItem.SubItems.Add("1");
						listViewItem.SubItems.Add(listView.Items[j].SubItems[2].Text);
						listViewItem.SubItems.Add(listView.Items[j].SubItems[3].Text);
						listViewItem.SubItems.Add("");
					}
				}
				for (int j = 0; j < listView.Items.Count; j++)
				{
					if (listView.Items[j].SubItems[0].Text == i.ToString() && listView.Items[j].SubItems[1].Text == "2")
					{
						string verseKey = i.ToString();
						listViewItem = InItem.LyricsAndNotationsList.Items.Add(verseKey);
						listViewItem.SubItems.Add("2");
						listViewItem.SubItems.Add(listView.Items[j].SubItems[2].Text);
						listViewItem.SubItems.Add(listView.Items[j].SubItems[3].Text);
						listViewItem.SubItems.Add("");
						InItem.VersePresent[150] = true;
					}
				}
			}
			for (int i = InItem.LyricsAndNotationsList.Items.Count - 1; i >= 0; i--)
			{
				if (InItem.LyricsAndNotationsList.Items[i].SubItems[2].Text == "")
				{
					InItem.LyricsAndNotationsList.Items[i].Remove();
				}
				else
				{
					i = 0;
				}
			}
			for (int i = InItem.LyricsAndNotationsList.Items.Count - 1; i >= 1; i--)
			{
				if (InItem.LyricsAndNotationsList.Items[i].SubItems[2].Text == "" && InItem.LyricsAndNotationsList.Items[i - 1].SubItems[2].Text == "")
				{
					InItem.LyricsAndNotationsList.Items[i].Remove();
				}
			}
			if (InItem.LyricsAndNotationsList.Items.Count > 0 && InItem.LyricsAndNotationsList.Items[0].SubItems[2].Text == "")
			{
				InItem.LyricsAndNotationsList.Items[0].Remove();
			}
			if (highestVerse >= InItem.VerseLineLoc.GetLength(0))
				InItem.VerseLineLoc = new int[highestVerse + 1, 5];
			var locations = InItem.VerseLineLoc;
			for (int verse = 0; verse < locations.GetLength(0); verse++)
			{
				for (int column = 0; column < 5; column++)
					locations[verse, column] = -1;
			}
			for (int lineIndex = 0; lineIndex < InItem.LyricsAndNotationsList.Items.Count; lineIndex++)
			{
				var line = InItem.LyricsAndNotationsList.Items[lineIndex];
				int verse = DataUtil.StringToInt(line.Text);
				int endColumn = DataUtil.StringToInt(line.SubItems[1].Text) * 2;
				if (locations[verse, endColumn - 1] < 0)
					locations[verse, endColumn - 1] = lineIndex;
				locations[verse, endColumn] = lineIndex;
			}
			if (PrepareSlides)
			{
				if (UseStoredSequence)
				{
					ValidateSequence(InItem);
				}
				else
				{
					InItem.SongSequence = InItem.SongBasicSequence;
				}
				BuildSlides(InItem, InItem.LyricsAndNotationsList, ref InItem.SongSequence, ref InItem.TotalSlides, ref InItem.SongVerses, ref InItem.ChorusSlides, ref InItem.Slide, showNotations);
				if (InItem == null)
				{
				}
			}
			else
			{
				InItem.SongSequence = InItem.SongBasicSequence;
			}
		}

		public static string GetSlideContents(SongSettings InItem, int CurSlide, int RegionNumber, Font InFont, bool PreviewNotations)
		{
			tbWorkspace.WordWrap = false;
			tbTempSpace.WordWrap = false;
			int startColumn = RegionNumber == 0 ? 1 : 3;
			int firstRow = InItem.Slide[CurSlide, startColumn];
			var rows = InItem.LyricsAndNotationsList.Items;
			int lastRow = Math.Min(InItem.Slide[CurSlide, startColumn + 1], rows.Count - 1);
			if (firstRow < 0 || firstRow > lastRow)
				return "\n";

			var lyrics = new StringBuilder();
			StringBuilder notes = null;
			for (int i = firstRow; i <= lastRow; i++)
			{
				var fields = rows[i].SubItems;
				lyrics.Append(fields[2].Text).Append('\n');
				if (PreviewNotations)
				{
					string chords = fields[3].Text;
					if (notes != null || chords.Length > 0)
					{
						notes ??= new StringBuilder();
						notes.Append('(').Append(i - firstRow).Append(';').Append(chords).Append(')');
					}
				}
			}

			string text = lyrics.ToString();
			if (notes != null)
				text = CombineLyricsAndNotations(text, notes.ToString(), InFont, InFont, tbWorkspace, tbTempSpace);
			else if (!PreviewNotations)
				SubstituteDashes(ref text, 0);
			if (InItem.Type == "B")
				text = text.Replace("\u0098", "");
			var content = text.AsSpan().TrimEnd("\r\n");
			if (text.EndsWith('\n') && content.Length == text.Length - 1)
				return text;
			return string.Concat(content, "\n");
		}

		private static void AppendLyricSlide(ref int[,] slides, ref int slideCount)
		{
			int nextSlide = slideCount + 1;
			if (nextSlide >= slides.GetLength(0))
			{
				int rows = Math.Max(nextSlide + 1, slides.GetLength(0) * 2);
				var expanded = new int[rows, slides.GetLength(1)];
				Array.Copy(slides, expanded, slides.Length);
				slides = expanded;
			}
			slideCount = nextSlide;
		}

		public static void BuildSlides(SongSettings InItem, ListView LyricsLists, ref string SongSequence, ref int CurSongMaxSlides, ref int[] SongVerses, ref int[] ChorusSlides, ref int[,] Slide, int InShowNotations)
		{
			List<(int Start, int End)> splitRanges = InItem?.SplitScreens == true ? [] : null;
			int folderNo = 1;
			for (int i = 0; i <= 9; i++)
			{
				SongVerses[i] = 0;
				ChorusSlides[i] = 0;
			}
			CurSongMaxSlides = 0;
			if (InItem != null)
			{
				InItem.Verse2Present = InItem.VersePresent[2];
				folderNo = InItem.FolderNo;
			}
			Slide[0, 3] = -1;
			foreach (int verseIndex in SongSequence)
			{
				bool lastSubScreen = false;
				if (verseIndex < InItem.VerseLineLoc.GetLength(0) && InItem.VersePresent[verseIndex])
				{
					// Region 1 starts at its first line of text. An empty line before it is no screen: counted as one,
					// the last screen was never reached and the screens region 2 has left over were not shown, and a
					// verse with nothing else in region 1 lost its region 2 altogether.
					int region1Start = InItem.VerseLineLoc[verseIndex, 1];
					while (region1Start >= 0 && region1Start <= InItem.VerseLineLoc[verseIndex, 2] && LyricsLists.Items[region1Start].SubItems[2].Text == "")
					{
						region1Start++;
					}
					if (region1Start > InItem.VerseLineLoc[verseIndex, 2])
					{
						region1Start = -1;
					}
					int verseScreenCount = GetVerseScreenCount(LyricsLists, region1Start, InItem.VerseLineLoc[verseIndex, 2]);
					if (verseScreenCount > 0)
					{
						try
						{
							for (int j = 1; j <= verseScreenCount; j++)
							{
								int verseScreenLoc = GetVerseScreenLoc(LyricsLists, region1Start, InItem.VerseLineLoc[verseIndex, 2], j);
								if (verseScreenLoc >= 0)
								{
									AppendLyricSlide(ref Slide, ref CurSongMaxSlides);
									if (j == 1)
									{
										Slide[CurSongMaxSlides, 0] = verseIndex;
									}
									else
									{
										Slide[CurSongMaxSlides, 0] = -1;
									}
									Slide[CurSongMaxSlides, 1] = verseScreenLoc;
									Slide[CurSongMaxSlides, 2] = GetVerseScreenEndLoc(LyricsLists, verseScreenLoc, InItem.VerseLineLoc[verseIndex, 2]);
									Slide[CurSongMaxSlides, 3] = -1;
									Slide[CurSongMaxSlides, 4] = -1;
									int endLine = Slide[CurSongMaxSlides, 2];
									int screenCount = endLine >= 0 && splitRanges != null
										? GetScreensRequired(InItem, InItem.Lyrics[0], LyricsLists, verseScreenLoc, endLine, splitRanges, InItem.VersePresent[150], 0, folderNo, InShowNotations)
										: 1;
									if (screenCount > 1)
									{
										CurSongMaxSlides--;
										for (int k = 0; k < screenCount; k++)
										{
											AppendLyricSlide(ref Slide, ref CurSongMaxSlides);
											if (j == 1 && k == 0)
											{
												Slide[CurSongMaxSlides, 0] = verseIndex;
											}
											else
											{
												Slide[CurSongMaxSlides, 0] = -1;
											}
											(Slide[CurSongMaxSlides, 1], Slide[CurSongMaxSlides, 2]) = splitRanges[k];
											Slide[CurSongMaxSlides, 3] = -1;
											Slide[CurSongMaxSlides, 4] = -1;
										}
									}
									if (InItem.VerseLineLoc[verseIndex, 3] >= 0 && InItem.VerseLineLoc[verseIndex, 4] >= InItem.VerseLineLoc[verseIndex, 3])
									{
										Slide[0, 3] = 1;
										if (j == verseScreenCount)
										{
											lastSubScreen = true;
										}
										BuildSlidesReg2(LyricsLists, InItem.VerseLineLoc[verseIndex, 3], InItem.VerseLineLoc[verseIndex, 4], ref Slide, ref CurSongMaxSlides, screenCount, j, lastSubScreen);
									}
								}
							}
						}
						catch
						{
						}
					}
					else
					{
						try
						{
							Slide[0, 3] = 2;
							verseScreenCount = GetVerseScreenCount(LyricsLists, InItem.VerseLineLoc[verseIndex, 3], InItem.VerseLineLoc[verseIndex, 4]);
							for (int j = 1; j <= verseScreenCount; j++)
							{
								int verseScreenLoc = GetVerseScreenLoc(LyricsLists, InItem.VerseLineLoc[verseIndex, 3], InItem.VerseLineLoc[verseIndex, 4], j);
								if (verseScreenLoc >= 0)
								{
									AppendLyricSlide(ref Slide, ref CurSongMaxSlides);
									if (j == 1)
									{
										Slide[CurSongMaxSlides, 0] = verseIndex;
									}
									else
									{
										Slide[CurSongMaxSlides, 0] = -1;
									}
									Slide[CurSongMaxSlides, 1] = -1;
									Slide[CurSongMaxSlides, 2] = -1;
									Slide[CurSongMaxSlides, 3] = verseScreenLoc;
									Slide[CurSongMaxSlides, 4] = GetVerseScreenEndLoc(LyricsLists, verseScreenLoc, InItem.VerseLineLoc[verseIndex, 4]);
									int endLine = Slide[CurSongMaxSlides, 4];
									if (endLine >= 0 && splitRanges != null && GetScreensRequired(InItem, InItem.Lyrics[1], LyricsLists, verseScreenLoc, endLine, splitRanges, Region2Present: true, 1, folderNo, InShowNotations) > 1)
									{
										CurSongMaxSlides--;
										for (int k = 0; k < splitRanges.Count; k++)
										{
											AppendLyricSlide(ref Slide, ref CurSongMaxSlides);
											if (k == 0)
											{
												Slide[CurSongMaxSlides, 0] = verseIndex;
											}
											else
											{
												Slide[CurSongMaxSlides, 0] = -1;
											}
											Slide[CurSongMaxSlides, 1] = -1;
											Slide[CurSongMaxSlides, 2] = -1;
											(Slide[CurSongMaxSlides, 3], Slide[CurSongMaxSlides, 4]) = splitRanges[k];
										}
									}
								}
							}
						}
						catch
						{
						}
					}
				}
			}
			try
			{
				int chorusCount = 1;
				for (int i = CurSongMaxSlides; i >= 1; i--)
				{
					if (Slide[i, 0] is > 0 and <= 9)
					{
						SongVerses[Slide[i, 0]] = i;
					}
					else if (Slide[i, 0] == 0 && chorusCount <= 9)
					{
						SongVerses[0] = i;
						ChorusSlides[chorusCount] = i;
						chorusCount++;
					}
				}
			}
			catch
			{
			}
		}


		// ========== GetVerseScreenCount (Line 2168) ==========

		public static int GetVerseScreenCount(ListView LyricsLists, int StartLoc, int EndLoc)
		{
			if (StartLoc > EndLoc || StartLoc < 0 || EndLoc < 0)
			{
				return -1;
			}
			int screenCount = 0;
			for (int i = StartLoc; i <= EndLoc; i++)
			{
				if (LyricsLists.Items[i].SubItems[2].Text == "" || i == EndLoc)
				{
					screenCount++;
				}
			}
			return screenCount;
		}

		public static int GetVerseScreenLoc(ListView LyricsLists, int StartLoc, int EndLoc, int InScreenNumber)
		{
			if (StartLoc > EndLoc)
			{
				return -1;
			}
			if (StartLoc + 1 <= EndLoc && LyricsLists.Items[StartLoc].SubItems[2].Text == "")
			{
				StartLoc++;
			}
			int screenNumber = 1;
			for (int i = StartLoc; i <= EndLoc; i++)
			{
				if (LyricsLists.Items[i].SubItems[2].Text == "")
				{
					screenNumber++;
				}
				if (InScreenNumber == screenNumber)
				{
					if (LyricsLists.Items[i].SubItems[2].Text != "")
					{
						return i;
					}
					if (i < EndLoc)
					{
						return i + 1;
					}
					return -1;
				}
			}
			return -1;
		}

		public static int GetVerseScreenEndLoc(ListView LyricsLists, int StartLoc, int EndLoc)
		{
			if (StartLoc > EndLoc)
			{
				return -1;
			}
			if (StartLoc == EndLoc)
			{
				return EndLoc;
			}
			if (LyricsLists.Items[StartLoc].SubItems[2].Text == "")
			{
				StartLoc++;
			}
			for (int i = StartLoc; i < EndLoc; i++)
			{
				if (LyricsLists.Items[i].SubItems[2].Text == "")
				{
					return i - 1;
				}
			}
			return EndLoc;
		}

		private static void BuildSlidesReg2(ListView LyricsLists, int StartLoc, int EndLoc, ref int[,] Slide, ref int CurSlideNumber, int region1ScreenCount, int InScreenNumber, bool LastSubScreen)
		{
			if (StartLoc > EndLoc || region1ScreenCount < 1)
			{
				return;
			}
			int screenStart = -1;
			int screenEnd = EndLoc;
			screenStart = GetVerseScreenLoc(LyricsLists, StartLoc, EndLoc, InScreenNumber);
			if (screenStart < 0)
			{
				return;
			}
			screenEnd = GetVerseScreenEndLoc(LyricsLists, screenStart, EndLoc);
			int nextLine = screenStart;
			for (int i = 1; i <= region1ScreenCount; i++)
			{
				int slideIndex = CurSlideNumber - region1ScreenCount + i;
				int region1LineCount = Slide[slideIndex, 2] - Slide[slideIndex, 1] + 1;
				if (region1LineCount <= 0 || nextLine < 0)
				{
					continue;
				}
				Slide[slideIndex, 3] = nextLine;
				if (nextLine < 0)
				{
					continue;
				}
				if (screenEnd - nextLine + 1 >= region1LineCount)
				{
					if (i == region1ScreenCount)
					{
						Slide[slideIndex, 4] = screenEnd;
						nextLine = -1;
					}
					else
					{
						Slide[slideIndex, 4] = nextLine + region1LineCount - 1;
						nextLine += region1LineCount;
					}
				}
				else
				{
					Slide[slideIndex, 4] = screenEnd;
					nextLine = -1;
				}
			}
			if (EndLoc <= screenEnd || !LastSubScreen)
			{
				return;
			}
			screenStart = screenEnd + 1;
			for (int j = 1; j <= GetVerseScreenCount(LyricsLists, screenStart, EndLoc); j++)
			{
				int verseScreenLoc = GetVerseScreenLoc(LyricsLists, screenStart, EndLoc, j);
				if (verseScreenLoc >= 0)
				{
					AppendLyricSlide(ref Slide, ref CurSlideNumber);
					Slide[CurSlideNumber, 0] = -1;
					Slide[CurSlideNumber, 1] = -1;
					Slide[CurSlideNumber, 2] = -1;
					Slide[CurSlideNumber, 3] = verseScreenLoc;
					Slide[CurSlideNumber, 4] = GetVerseScreenEndLoc(LyricsLists, verseScreenLoc, EndLoc);
				}
			}
		}


		// ========== GetScreensRequired (Line 2309) ==========

		private static int GetScreensRequired(SongSettings InItem, SongLyrics InLyricsFormat, ListView LyricsLists, int StartLoc, int EndLoc, List<(int Start, int End)> splitRanges, bool Region2Present, int RegionNumber, int FolderNo, int InShowNotations)
		{
			using Graphics g = LyricsLists.CreateGraphics();
			splitRanges.Clear();
			int startLine = StartLoc;
			int endline = EndLoc;
			while (GetOneScreen(InItem, InLyricsFormat, LyricsLists, g, startLine, ref endline, EndLoc, Region2Present, RegionNumber, FolderNo, InShowNotations) > 0)
			{
				splitRanges.Add((startLine, endline));
				startLine = endline + 1;
				endline = EndLoc;
			}
			return splitRanges.Count;
		}

		public static int GetOneScreen(SongSettings InItem, SongLyrics InLyricsFormat, ListView LyricsLists, Graphics g, int startline, ref int endline, int EndLoc, bool Region2Present, int RegionNumber, int FolderNo, int InShowNotations)
		{
			return GetOneScreen(InItem, InLyricsFormat, LyricsLists, g, startline, ref endline, EndLoc, Region2Present, RegionNumber, FolderNo, InShowNotations, FitAllIntoOneScreen: FitWholeLyricPage(InItem), UseLargestFontSize: false);
		}

		public static int GetOneScreen(SongSettings InItem, SongLyrics InLyricsFormat, ListView LyricsLists, Graphics g, int startline, ref int endline, int EndLoc, bool Region2Present, int RegionNumber, int FolderNo, int InShowNotations, bool FitAllIntoOneScreen, bool UseLargestFontSize)
		{
			if (endline < startline)
			{
				return 0;
			}
			using var initialFont = new Font(InLyricsFormat.Font.Name, InLyricsFormat.Font.Size, InLyricsFormat.Font.Style);
			Font MainFont = initialFont;
			SizeF layoutArea = new(InLyricsFormat.FS_Width, 32000f);
			double lineSpacingFactor = Folders[FolderNo].FontSpacingFactor[0] + ((InShowNotations > 0) ? TextLayout.NotationFontFactor : 0.0);
			int availableHeight = (int)((double)(Region2Present ? InLyricsFormat.FS_Height_R2Bound : InLyricsFormat.FS_Height) / lineSpacingFactor);
			if (FitAllIntoOneScreen)
			{
				var screenText = new StringBuilder();
				for (int i = startline; i <= endline; i++)
				{
					screenText.Append(LyricsLists.Items[i].SubItems[2].Text).Append('\n');
				}
				if (screenText.Length > 1)
					screenText.Length--;
				ReduceFontToFit(g, screenText.ToString(), ref MainFont, InLyricsFormat.FS_Width, availableHeight, MultiLine: true);
			}
			int lineHeight = (int)g.MeasureString("A", InLyricsFormat.FS_Font, layoutArea).Height;
			int usedHeight = 0;
			for (int i = startline; i <= EndLoc; i++)
			{
				if (i == startline)
				{
					ReduceFontToFit(g, LyricsLists.Items[i].SubItems[2].Text, ref MainFont, InLyricsFormat.FS_Width, availableHeight, MultiLine: true);
					ShrinkToDrawnHeight(LyricsLists, g, ref MainFont, startline, FitAllIntoOneScreen ? endline : startline, layoutArea, lineSpacingFactor,
						Region2Present ? InLyricsFormat.FS_Height_R2Bound : InLyricsFormat.FS_Height);
				}
				usedHeight += GetLinesRequiredAndAddBreakPlusFont(LyricsLists, MainFont, g, i, layoutArea.Width) * lineHeight;
				if (!FitAllIntoOneScreen && usedHeight > availableHeight)
				{
					endline = ((i > startline) ? (i - 1) : startline);
					return 1;
				}
			}
			endline = EndLoc;
			return 1;
		}

		// ReduceFontToFit measures with GDI+'s own wrapping, but the slide is drawn with the breaks of LyricLineMeasurement,
		// which can need a display line more: one long line (a screen of its own with AutoTextOverflow) then ran off the top
		// and bottom of the slide. Shrink until the screen's display lines, at the height GetOneRegionHeight draws them,
		// fit the region.
		private static void ShrinkToDrawnHeight(ListView LyricsLists, Graphics g, ref Font MainFont, int first, int last, SizeF layoutArea, double lineSpacingFactor, int regionHeight)
		{
			while (MainFont.Size > MinFontSize)
			{
				int displayLines = 0;
				for (int i = first; i <= last; i++)
				{
					displayLines += GetLinesRequiredAndAddBreakPlusFont(LyricsLists, MainFont, g, i, layoutArea.Width);
				}
				if (displayLines * (int)((double)g.MeasureString("A", MainFont, layoutArea).Height * lineSpacingFactor) <= regionHeight)
				{
					return;
				}
				MainFont = RenderingCache.GetFont(MainFont.Name, MainFont.Size - FontSizeStep, MainFont.Style);
			}
		}

		public static string ActionWordWrapSpacesAtStart(ref string InString)
		{
			int prefixLength = TextLayout.WordWrapIgnoreStartSpaces;
			if (prefixLength <= 0 || InString.Length <= prefixLength)
				return "";

			ReadOnlySpan<char> prefix = InString.AsSpan(0, prefixLength);
			if (!prefix.Contains(' '))
				return "";

			var spacePositions = new StringBuilder();
			for (int i = 0; i < prefix.Length; i++)
			{
				if (prefix[i] == ' ')
					spacePositions.Append(i).Append(';');
			}
			InString = string.Create(InString.Length, (InString, prefixLength), static (chars, state) =>
			{
				state.InString.CopyTo(chars);
				chars[..state.prefixLength].Replace(' ', '_');
			});
			return spacePositions.ToString();
		}

		public static void ActionUndoWordWrapSpacesAtStart(ref string ExtractedText, ref string ReplacedLog)
		{
			int spacePos = DataUtil.StringToInt(DataUtil.ExtractOneInfo(ref ReplacedLog, ';'));
			string result = ExtractedText;
			while (spacePos < ExtractedText.Length && spacePos >= 0)
			{
				result = result.Remove(spacePos, 1);
				result = result.Insert(spacePos, " ");
				spacePos = DataUtil.StringToInt(DataUtil.ExtractOneInfo(ref ReplacedLog, ';'));
			}
			ExtractedText = result;
			if (spacePos > ExtractedText.Length)
			{
				ReplacedLog = spacePos.ToString() + ';' + ReplacedLog;
			}
			int baseOffset = spacePos;
			result = "";
			while (ReplacedLog != "")
			{
				spacePos = DataUtil.StringToInt(DataUtil.ExtractOneInfo(ref ReplacedLog, ';'));
				result = result + Convert.ToString(spacePos - baseOffset) + ';';
			}
			ReplacedLog = result;
		}

		public static int GetLinesRequiredAndAddBreakPlusFont(ListView LyricsLists, Font MainFont, Graphics g, int LyricsIndex, float InWidth)
		{
			string InString = LyricsLists.Items[LyricsIndex].SubItems[2].Text;
			ActionWordWrapSpacesAtStart(ref InString);
			StringBuilder breaks = new();
			int count = LyricLineMeasurement.Count(InString, MainFont, g, InWidth, breaks);
			if (count > 0)
				LyricsLists.Items[LyricsIndex].SubItems[4].Text = $"{count}>{MainFont.Size}>{breaks}";
			return count;
		}


		// ========== SubstituteDashes (Line 2587) ==========

		public static void SubstituteDashes(ref string ExtractedText, int InShowNotations)
		{
			if (InShowNotations < 1)
			{
				ExtractedText = ExtractedText.Replace(DashesString, DashesStringSubstitute);
				ExtractedText = ExtractedText.Replace(DashesStringSubstitute + "---", "");
				ExtractedText = ExtractedText.Replace(DashesStringSubstitute + "--", "");
				ExtractedText = ExtractedText.Replace(DashesStringSubstitute + "-", "");
				ExtractedText = ExtractedText.Replace(DashesStringSubstitute, "");
			}
		}

		public static void SubDivideOneOutputText(string InText, Font MainFont, Font NotationsFont, Graphics g, int InWidth, int InShowNotations, string NotationsString, int TextLength, int InSetLength, int StartPos, ref int EndExtractedTextPos, ref string ExtractedText)
		{
			int lastSpacePos = -1;
			bool hasSpace = false;
			int nextStartPos = 0;
			if (InSetLength == 0)
			{
				ExtractedText = InText;
				EndExtractedTextPos = TextLength;
				return;
			}
			if (InSetLength > 0)
			{
				for (int i = StartPos; i <= StartPos + InSetLength - 1; i++)
				{
					if (DataUtil.Mid(InText, i, 1) == " ")
					{
						StartPos++;
						InSetLength--;
					}
					else
					{
						i = StartPos + InSetLength;
					}
				}
				ExtractedText = DataUtil.Mid(InText, StartPos, InSetLength);
				EndExtractedTextPos = StartPos + InSetLength - 1;
				return;
			}
			for (int i = StartPos; i <= TextLength; i++)
			{
				if (DataUtil.Mid(InText, i, 1) == " ")
				{
					lastSpacePos = i;
					hasSpace = true;
					if (i == TextLength)
					{
						ExtractedText = DataUtil.Mid(InText, StartPos, TextLength - StartPos + 1);
						EndExtractedTextPos = TextLength;
					}
				}
				else if (g.MeasureString(DataUtil.Mid(InText, StartPos, i - StartPos + 1), MainFont).Width > (float)InWidth)
				{
					if (hasSpace)
					{
						ExtractedText = DataUtil.Mid(InText, StartPos, lastSpacePos - StartPos);
						nextStartPos = lastSpacePos + 1;
						EndExtractedTextPos = nextStartPos - 1;
						i = TextLength;
					}
					else
					{
						ExtractedText = DataUtil.Mid(InText, StartPos, i - StartPos);
						nextStartPos = i;
						EndExtractedTextPos = nextStartPos - 1;
						i = TextLength;
					}
				}
				else if (i == TextLength)
				{
					ExtractedText = DataUtil.Mid(InText, StartPos, TextLength - StartPos + 1);
					EndExtractedTextPos = TextLength;
				}
			}
			if (nextStartPos <= 0)
			{
				return;
			}
			for (int j = EndExtractedTextPos + 1; j <= TextLength; j++)
			{
				if (DataUtil.Mid(InText, j, 1) == " ")
				{
					EndExtractedTextPos++;
				}
				else
				{
					j = TextLength + 1;
				}
			}
		}
	}
