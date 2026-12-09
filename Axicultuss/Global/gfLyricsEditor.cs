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

	// The editors' text boxes: verse markers, screen breaks, highlighting and Chinese conversion.
	internal unsafe partial class Gf
	{
		public static int GetAssociatedLyricsLineCurPosX(RichTextBox IntextBox, int InCurPos)
		{
			return GetAssociatedLyricsLineCurPosX(IntextBox, InCurPos, 0);
		}

		public static int GetAssociatedLyricsLineCurPosX(RichTextBox IntextBox, int InCurPos, int LyricsCurPosMin)
		{
			return GetAssociatedLyricsLineCurPosX(IntextBox, InCurPos, LyricsCurPosMin, 64000);
		}

		public static int GetAssociatedLyricsLineCurPosX(RichTextBox IntextBox, int InCurPos, int LyricsCurPosMin, int LyricsCurPosMax)
		{
			if (InCurPos < 0)
			{
				InCurPos = 0;
			}
			if (InCurPos > LyricsCurPosMax - LyricsCurPosMin + 1)
			{
				Point positionFromCharIndex = IntextBox.GetPositionFromCharIndex(LyricsCurPosMax - LyricsCurPosMin + 1);
				Point positionFromCharIndex2 = IntextBox.GetPositionFromCharIndex(LyricsCurPosMax - LyricsCurPosMin);
				return positionFromCharIndex.X + (positionFromCharIndex.X - positionFromCharIndex2.X);
			}
			return IntextBox.GetPositionFromCharIndex(InCurPos + LyricsCurPosMin).X;
		}


		public static void GetMinMaxfromTextBox(RichTextBox InBox, int InLineNumber, ref int InMin, ref int InMax)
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

		public static void GetMinMaxfromTextString(string InString, int InLineNumber, ref int InMin, ref int InMax)
		{
			if (InString == "")
			{
				InMin = -1;
				InMax = -1;
			}
			int lineIndex = 0;
			string textWithLf = InString + "\n";
			InMax = -1;
			for (lineIndex = 0; lineIndex <= InLineNumber; lineIndex++)
			{
				InMin = InMax + 1;
				InMax = textWithLf.IndexOf('\n', InMin);
				if (InMax < 0)
				{
					InMin = -1;
					InMax = -1;
					lineIndex = InLineNumber;
				}
			}
			InMax--;
		}

		public static int GetVerseIndicator(string InString)
		{
			for (int i = 0; i <= 150; i++)
			{
				if ((i < 13 || (i >= 100 && i <= 112) || i == 150) && InString.Contains(VerseSymbol[i], StringComparison.CurrentCulture))
				{
					return i;
				}
			}
			return -1;
		}

		public static void SwitchChineseLyricsNotationListView(SongSettings InItem, int ChangeTo)
		{
			if (InItem.LyricsAndNotationsList.Items.Count > 0)
			{
				for (int i = 0; i <= InItem.LyricsAndNotationsList.Items.Count - 1; i++)
				{
					string InString = InItem.LyricsAndNotationsList.Items[i].SubItems[2].Text;
					SwitchChinese(ref InString, ChangeTo);
					InItem.LyricsAndNotationsList.Items[i].SubItems[2].Text = InString;
					SwitchChinese(ref InItem.Title, ChangeTo);
					SwitchChinese(ref InItem.Title2, ChangeTo);
					SwitchChinese(ref InItem.Copyright, ChangeTo);
				}
			}
		}

		public static int SwitchChinese(RichTextBox InTextBox)
		{
			string InString = InTextBox.Text;
			int conversionType = SwitchChinese(ref InString);
			string[] lines = InString.Split("\n"[0]);
			int lineStart = 0;
			int lineEnd = -1;
			int lineLength = 0;
			string lineText = "";
			lineStart = 0;
			SendMessage(InTextBox.Handle, 11u, 0u, 0u);
			for (int i = 0; i <= lines.GetUpperBound(0); i++)
			{
				lineEnd = InString.IndexOf("\n"[0], lineStart);
				SwitchChinese(ref lines[i], conversionType);
				lineText = lines[i];
				lineLength = lineEnd - lineStart;
				if (lineEnd >= 0)
				{
					InTextBox.SelectionStart = lineStart;
					InTextBox.SelectionLength = lineLength;
					InTextBox.SelectedText = lineText;
					lineStart = lineEnd + 1;
				}
				else if (lineStart <= InString.Length)
				{
					InTextBox.SelectionStart = lineStart;
					InTextBox.SelectionLength = InString.Length - lineStart;
					InTextBox.SelectedText = lineText;
				}
			}
			SendMessage(InTextBox.Handle, 11u, 1u, 0u);
			return conversionType;
		}

		public static int SwitchChinese(ref string InString)
		{
			return SwitchChinese(ref InString, -1);
		}

		public static int SwitchChinese(ref string InString, int SelectedType)
		{
			try
			{
				string placeholder = "\uE000#\uE001";
				char placeholderChar = '\uE002';
				string converted = InString;
				//str = Strings.StrConv(str, VbStrConv.SimplifiedChinese, CultureInfo.CurrentCulture.LCID);

				converted = getStrConv(converted, "utf-8");

				switch (SelectedType)
				{
					case 1:
						if (converted != InString)
						{
							InString = converted;
						}
						return 1;
					case 0:
						if (converted == InString)
						{
							converted = converted.Replace(placeholderChar.ToString(), placeholder);
							converted = getStrConv(converted, "utf-8");
							//str = Strings.StrConv(str, VbStrConv.TraditionalChinese, CultureInfo.CurrentCulture.LCID);
							converted = (InString = converted.Replace(placeholder, placeholderChar.ToString()));
						}
						return 0;
					default:
						if (converted == InString)
						{
							converted = converted.Replace(placeholderChar.ToString(), placeholder);
							converted = getStrConv(converted, "utf-8");
							//str = Strings.StrConv(str, VbStrConv.TraditionalChinese, CultureInfo.CurrentCulture.LCID);
							converted = (InString = converted.Replace(placeholder, placeholderChar.ToString()));
							return 0;
						}
						InString = converted;
						return 1;
				}
			}
			catch (Exception e)
			{
				Console.WriteLine(e.Message);
				Console.WriteLine(e.StackTrace);
			}

			return 1;
		}

		public static void FormatPlainLyrics(RichTextBox InTextBox)
		{
			string normalizedText = InTextBox.Text.Replace("\r\n", "\n").Replace("\r", "");
			if (normalizedText.Length == 0)
			{
				InTextBox.Text = normalizedText;
				return;
			}

			string[] lines = normalizedText.Split('\n');
			System.Collections.Generic.List<string> outputLines = [with(lines.Length)];

			for (int i = 0; i < lines.Length; i++)
			{
				string line = lines[i];
				if (line.Length == 0)
				{
					outputLines.Add("");
					continue;
				}

				if (TryNormalizeVersePrefix(line, out string verseNormalized))
				{
					line = verseNormalized;
				}

				if (TryExtractChorus(line, out string chorusRemainder))
				{
					AppendHeading(outputLines, "[chorus]", chorusRemainder);
					continue;
				}

				if (TryExtractNumberHeading(line, out int verseNo, out string numberRemainder))
				{
					AppendHeading(outputLines, "[" + verseNo + "]", numberRemainder);
					continue;
				}

				outputLines.Add(line);
			}

			for (int i = 0; i < outputLines.Count; i++)
			{
				if (outputLines[i].Contains('\t'))
				{
					outputLines[i] = outputLines[i].Replace("\t", "");
				}
			}

			System.Collections.Generic.List<string> cleaned = [with(outputLines.Count)];
			for (int i = 0; i < outputLines.Count; i++)
			{
				string line = outputLines[i];
				if (IsHeadingLine(line))
				{
					if (cleaned.Count > 0 && cleaned[cleaned.Count - 1].Length == 0)
					{
						cleaned.RemoveAt(cleaned.Count - 1);
					}
					cleaned.Add(line);
					continue;
				}
				if (line.Length == 0 && cleaned.Count > 0 && IsHeadingLine(cleaned[cleaned.Count - 1]))
				{
					continue;
				}
				cleaned.Add(line);
			}

			System.Collections.Generic.List<string> collapsed = [with(cleaned.Count)];
			int emptyRun = 0;
			for (int i = 0; i < cleaned.Count; i++)
			{
				string line = cleaned[i];
				if (line.Length == 0)
				{
					emptyRun++;
					if (emptyRun <= 2)
					{
						collapsed.Add(line);
					}
				}
				else
				{
					emptyRun = 0;
					collapsed.Add(line);
				}
			}

			string result = string.Join("\n", collapsed);
			result = result.Replace("\t\n", "\n");
			result = result.Replace("\n\n[", "\n[");
			result = DataUtil.TrimEnd(result);
			if (result.Contains("[2]", StringComparison.CurrentCulture) && result.IndexOf("[1]") < 0)
			{
				result = "[1]\n" + result;
			}
			InTextBox.Text = result;

			static void AppendHeading(System.Collections.Generic.List<string> target, string heading, string remainder)
			{
				target.Add(heading);
				if (!string.IsNullOrEmpty(remainder))
				{
					target.Add(remainder);
				}
			}

			static bool TryExtractNumberHeading(string line, out int verseNo, out string remainder)
			{
				verseNo = 0;
				remainder = "";
				if (line.Length == 0 || line[0] < '0' || line[0] > '9')
				{
					return false;
				}
				int index = 0;
				while (index < line.Length && line[index] >= '0' && line[index] <= '9')
				{
					index++;
				}
				if (!int.TryParse(line.AsSpan(0, index), out verseNo) || verseNo < 1 || verseNo > 99)
				{
					return false;
				}
				if (index < line.Length)
				{
					char next = line[index];
					if (next is not '.' and not ':' and not ' ' and not '\t')
					{
						return false;
					}
				}
				if (index < line.Length && (line[index] == '.' || line[index] == ':'))
				{
					index++;
				}
				while (index < line.Length && (line[index] == ' ' || line[index] == '\t'))
				{
					index++;
				}
				if (index < line.Length)
				{
					remainder = line.Substring(index);
				}
				return true;
			}

			static bool TryExtractChorus(string line, out string remainder)
			{
				remainder = "";
				if (line.Length < 6)
				{
					return false;
				}
				if (!line.StartsWith("chorus", StringComparison.OrdinalIgnoreCase))
				{
					return false;
				}
				int index = 6;
				if (index < line.Length && (line[index] == '.' || line[index] == ':'))
				{
					index++;
				}
				while (index < line.Length && (line[index] == ' ' || line[index] == '\t'))
				{
					index++;
				}
				if (index < line.Length)
				{
					remainder = line.Substring(index);
				}
				return true;
			}

			static bool TryNormalizeVersePrefix(string line, out string normalized)
			{
				normalized = line;
				int prefixLen = 0;
				if (line.StartsWith("verse", StringComparison.OrdinalIgnoreCase))
				{
					prefixLen = 5;
				}
				else if (line.StartsWith("ver", StringComparison.OrdinalIgnoreCase))
				{
					prefixLen = 3;
				}
				else if (line.StartsWith("v", StringComparison.OrdinalIgnoreCase))
				{
					prefixLen = 1;
				}
				if (prefixLen == 0 || line.Length <= prefixLen)
				{
					return false;
				}
				int index = prefixLen;
				while (index < line.Length && (line[index] == ' ' || line[index] == '\t'))
				{
					index++;
				}
				int startDigits = index;
				while (index < line.Length && line[index] >= '0' && line[index] <= '9')
				{
					index++;
				}
				if (index == startDigits)
				{
					return false;
				}
				if (!int.TryParse(line.AsSpan(startDigits, index - startDigits), out int verseNo) || verseNo < 1 || verseNo > 99)
				{
					return false;
				}
				normalized = verseNo + line.Substring(index);
				return true;
			}

			static bool IsHeadingLine(string line)
			{
				return line.Length >= 3 && line[0] == '[' && line[line.Length - 1] == ']';
			}
		}

		public static void MapLyricsBreak(ListView screenBreaks, RichTextBox editor, ref bool screenBreakListDone)
		{
			string lyrics = DataUtil.TrimStart(editor.Text);
			editor.Text = lyrics;
			screenBreaks.Items.Clear();
			editor.Focus();

			string currentHeading = ValidateVerseIndicator(lyrics, 0);
			AddItemToScreenBreak(screenBreaks, 0, currentHeading, 0);
			int nextScreenNumber = 1;
			for (int position = Math.Max(1, currentHeading.Length); position < lyrics.Length; position++)
			{
				if (lyrics[position] == '[')
				{
					string heading = ValidateVerseIndicator(lyrics, position);
					if (heading.Length == 0)
						continue;
					if (heading != currentHeading)
						nextScreenNumber = 0;
					currentHeading = heading;
					AddItemToScreenBreak(screenBreaks, position, currentHeading, nextScreenNumber++);
					position += heading.Length - 1;
				}
				else if (lyrics[position] == '\n' && position + 1 < lyrics.Length && lyrics[position + 1] == '\n')
				{
					position++;
					AddItemToScreenBreak(screenBreaks, position + 1, currentHeading, nextScreenNumber++);
				}
			}
			screenBreakListDone = true;
		}

		public static string ValidateVerseIndicator(string lyrics, int position)
		{
			ReadOnlySpan<char> text = lyrics;
			return (uint)position < (uint)text.Length ? ReadVerseIndicator(text[position..]) : string.Empty;
		}

		private static string ReadVerseIndicator(ReadOnlySpan<char> text)
		{
			if (text.IsEmpty || text[0] != '[')
				return string.Empty;

			var afterBracket = text[1..];
			int end = afterBracket.IndexOfAny('[', ']', '\n');
			if (end < 0 || afterBracket[end] != ']')
				return string.Empty;

			var heading = text[..(end + 2)];
			var headings = verseNumbersByHeading.GetAlternateLookup<ReadOnlySpan<char>>();
			return headings.TryGetValue(heading, out int verse) && verse != REGION2 ? VerseSymbol[verse] : string.Empty;
		}

		public static void AddItemToScreenBreak(ListView InListView, int NewPosition, string VerseSym, int ScreenBreakCount)
		{
			ListViewItem listViewItem = InListView.Items.Add(NewPosition.ToString());
			listViewItem.SubItems.Add(VerseSym);
			listViewItem.SubItems.Add(ScreenBreakCount.ToString());
		}

		public static void GetBreakPosition(ListView InListView, int CurPosition, int Direction, ref int NewPosition, ref int NewPositionLength, ref string LookupVerseSym, ref int LookupScreenCount)
		{
			if (InListView.Items.Count == 0)
			{
				LookupVerseSym = "";
				NewPosition = 0;
				NewPositionLength = -1;
				LookupScreenCount = 0;
				return;
			}
			int breakIndex = -1;
			if (Direction == 0)
			{
				int itemIndex = InListView.Items.Count - 1;
				while (true)
				{
					if (itemIndex >= 0)
					{
						if (DataUtil.StringToInt(InListView.Items[itemIndex].SubItems[0].Text) < CurPosition)
						{
							breakIndex = itemIndex;
							break;
						}
						itemIndex--;
						continue;
					}
					breakIndex = 0;
					break;
				}
			}
			else
			{
				int itemIndex = 0;
				while (true)
				{
					if (itemIndex < InListView.Items.Count)
					{
						if (DataUtil.StringToInt(InListView.Items[itemIndex].SubItems[0].Text) > CurPosition)
						{
							if (NewPositionLength == 0 && itemIndex > 0)
							{
								itemIndex--;
							}
							breakIndex = itemIndex;
							break;
						}
						itemIndex++;
						continue;
					}
					breakIndex = InListView.Items.Count - 1;
					break;
				}
			}
			NewPosition = DataUtil.StringToInt(InListView.Items[breakIndex].SubItems[0].Text);
			// A blank-line break and the following verse heading can share an offset.
			// Select the verse that actually contains text and use its heading for Region 2.
			while (breakIndex + 1 < InListView.Items.Count &&
				DataUtil.StringToInt(InListView.Items[breakIndex + 1].Text) == NewPosition)
				breakIndex++;
			LookupVerseSym = InListView.Items[breakIndex].SubItems[1].Text;
			LookupScreenCount = DataUtil.StringToInt(InListView.Items[breakIndex].SubItems[2].Text);
			if (breakIndex < InListView.Items.Count - 1)
			{
				int nextPosition = DataUtil.StringToInt(InListView.Items[breakIndex + 1].SubItems[0].Text);
				NewPositionLength = nextPosition - NewPosition;
			}
			else
			{
				NewPositionLength = -1;
			}
		}

		public static void GetBreakPosition(ListView InListView, ref int NewPosition, ref int NewPositionLength, string LookupVerseSym, int LookupScreenCount)
		{
			if (InListView.Items.Count == 0)
			{
				LookupVerseSym = "";
				NewPosition = 0;
				NewPositionLength = 0;
				LookupScreenCount = 0;
				return;
			}
			int breakIndex = -1;
			int itemIndex = 0;
			while (true)
			{
				if (itemIndex < InListView.Items.Count)
				{
					if (InListView.Items[itemIndex].SubItems[1].Text == LookupVerseSym && DataUtil.StringToInt(InListView.Items[itemIndex].SubItems[2].Text) == LookupScreenCount)
					{
						breakIndex = itemIndex;
						break;
					}
					itemIndex++;
					continue;
				}
				if (breakIndex >= 0)
				{
					break;
				}
				LookupVerseSym = "";
				NewPosition = 0;
				NewPositionLength = 0;
				LookupScreenCount = 0;
				return;
			}
			NewPosition = DataUtil.StringToInt(InListView.Items[breakIndex].SubItems[0].Text);
			if (breakIndex < InListView.Items.Count - 1)
			{
				int nextPosition = DataUtil.StringToInt(InListView.Items[breakIndex + 1].SubItems[0].Text);
				NewPositionLength = nextPosition - NewPosition;
			}
			else
			{
				NewPositionLength = -1;
			}
		}

		internal static void FormatEditorLyrics(RichTextBox editor, ref string previousText, string[] headings,
			Font lyricFont, Font chordFont, bool formatAll = false)
		{
			// RichEdit returns LF offsets after its native handle has been created.
			_ = editor.Handle;
			string text = editor.Text;
			if (text.Length > 0)
			{
				int start = 0;
				int end = text.Length;
				if (!formatAll && previousText != null)
					FindEditedLines(text, previousText, editor.SelectionStart, out start, out end);
				if (start < end || start == text.Length)
					FormatLyricsRange(editor, text, start, end, headings, lyricFont, chordFont);
			}
			previousText = text;
		}

		private static void FindEditedLines(string text, string previous, int caret, out int start, out int end)
		{
			// Match the suffix beyond the caret first so that pasting a duplicate line formats the new copy.
			int after = text.Length;
			int oldAfter = previous.Length;
			while (after > caret && oldAfter > 0 && text[after - 1] == previous[oldAfter - 1])
			{
				after--;
				oldAfter--;
			}
			int first = text.AsSpan(0, after).CommonPrefixLength(previous.AsSpan(0, oldAfter));
			while (after > first && oldAfter > first && text[after - 1] == previous[oldAfter - 1])
			{
				after--;
				oldAfter--;
			}

			start = text.AsSpan(0, first).LastIndexOf('\n') + 1;
			// Adding or removing complete rows leaves the next row intact. A split or join
			// within a row also needs the unchanged suffix of that row to be styled.
			bool suffixStartsRow = (after == 0 || text[after - 1] == '\n')
				&& (oldAfter == 0 || previous[oldAfter - 1] == '\n');
			if (suffixStartsRow && (after > first || oldAfter > first))
				end = after;
			else
			{
				int newline = text.IndexOf('\n', after);
				end = newline < 0 ? text.Length : newline + 1;
			}
		}

		private static void FormatLyricsRange(RichTextBox editor, string text, int start, int end,
			string[] headings, Font lyricFont, Font chordFont)
		{
			int selectionStart = editor.SelectionStart;
			int selectionLength = editor.SelectionLength;
			bool suspendRedraw = editor.Visible;
			if (suspendRedraw)
				SendMessage(editor.Handle, WM_SETREDRAW, 0u, 0u);
			try
			{
				ApplyLyricStyle(editor, start, end - start, lyricFont, NormalTextColour);
				var range = text.AsSpan(start, end - start);
				foreach (string heading in headings.AsSpan())
				{
					if (string.IsNullOrEmpty(heading))
						continue;
					int offset = 0;
					while (offset < range.Length)
					{
						int match = range[offset..].IndexOf(heading.AsSpan(), StringComparison.Ordinal);
						if (match < 0)
							break;
						offset += match;
						editor.Select(start + offset, heading.Length);
						editor.SelectionColor = SelectedTextColour;
						if (heading != VerseSymbol[150])
							break;
						offset += heading.Length;
					}
				}

				int lineStart = start;
				while (lineStart < end)
				{
					int marker = text.IndexOf('»', lineStart, end - lineStart);
					if (marker < 0)
						break;
					lineStart += text.AsSpan(lineStart, marker - lineStart).LastIndexOf('\n') + 1;
					int newline = text.IndexOf('\n', marker, end - marker);
					int lineEnd = newline < 0 ? end : newline + 1;
					ApplyLyricStyle(editor, lineStart, lineEnd - lineStart, chordFont, NotationColour);
					lineStart = lineEnd;
				}
			}
			finally
			{
				editor.Select(selectionStart, selectionLength);
				if (suspendRedraw)
					SendMessage(editor.Handle, WM_SETREDRAW, 1u, 0u);
				editor.Refresh();
			}
		}

		private static void ApplyLyricStyle(RichTextBox editor, int start, int length, Font font, Color color)
		{
			editor.Select(start, length);
			editor.SelectionCharOffset = 0;
			editor.SelectionFont = font;
			editor.SelectionColor = color;
		}

		public static void MarkSelectedRTB(RichTextBox InTextBox, int SelStartPos, int SelLen, int InMode, Font MainFont, Font NotationFont)
		{
			SendMessage(InTextBox.Handle, 11u, 0u, 0u);
			InTextBox.SelectionStart = SelStartPos;
			InTextBox.SelectionLength = SelLen;
			switch (InMode)
			{
				case 0:
					InTextBox.SelectionCharOffset = 0;
					InTextBox.SelectionFont = MainFont;
					InTextBox.SelectionColor = NormalTextColour;
					break;
				case 1:
					InTextBox.SelectionCharOffset = 0;
					InTextBox.SelectionFont = MainFont;
					InTextBox.SelectionColor = SelectedTextColour;
					break;
				case 2:
					InTextBox.SelectionCharOffset = 0;
					InTextBox.SelectionFont = NotationFont;
					InTextBox.SelectionColor = NotationColour;
					break;
			}
			InTextBox.SelectionStart = SelStartPos + SelLen;
			InTextBox.SelectionLength = 0;
			InTextBox.SelectionColor = NormalTextColour;
			SendMessage(InTextBox.Handle, 11u, 1u, 0u);
			InTextBox.Refresh();
		}

		public static void HighlightDisplaySlidesText(SongSettings InItem, RichTextBox InTextBox)
		{
			HighlightDisplaySlidesText(InItem, InTextBox, ScrollToCaret: true);
		}

		public static void HighlightDisplaySlidesText(SongSettings InItem, RichTextBox InTextBox, bool ScrollToCaret)
		{
			HighlightDisplaySlidesText(InItem, InTextBox, ScrollToCaret, BlackScreenColour, Color.Red);
		}

		public static void HighlightDisplaySlidesText(SongSettings InItem, RichTextBox InTextBox, bool ScrollToCaret, Color TextColour, Color HighlightColour)
		{
			InItem.CurSlide = ((InItem.CurSlide < 1) ? 1 : ((InItem.CurSlide > InItem.TotalSlides) ? InItem.TotalSlides : InItem.CurSlide));
			InTextBox.Select(0, InTextBox.Text.Length);
			InTextBox.SelectionColor = TextColour;
			InTextBox.Select(InItem.Slide[InItem.CurSlide, 5], InItem.Slide[InItem.CurSlide, 6]);
			InTextBox.SelectionColor = HighlightColour;
			InTextBox.SelectionLength = 0;
			if (ScrollToCaret)
			{
				InTextBox.Select(InItem.Slide[InItem.CurSlide, 5] + InItem.Slide[InItem.CurSlide, 6] + 90, 0);
				InTextBox.ScrollToCaret();
				InTextBox.Select(InItem.Slide[InItem.CurSlide, 5], 0);
				InTextBox.ScrollToCaret();
			}
		}

		public static void DisplaySlidesFormattedLyrics(SongSettings InItem, RichTextBox PInTextBox, RichTextBox OInTextBox, bool ScrollToCaret, bool PreviewNotations)
		{
			if (InItem.OutputStyleScreen)
			{
				DisplaySlidesFormattedLyrics(InItem, OInTextBox, ScrollToCaret, PreviewNotations);
			}
			else
			{
				DisplaySlidesFormattedLyrics(InItem, PInTextBox, ScrollToCaret, PreviewNotations);
			}
		}

		/// <param name="NotationScale">The chord lines' size against the lyrics' (1: the same font).</param>
		public static void DisplaySlidesFormattedLyrics(SongSettings InItem, RichTextBox InTextBox, bool ScrollToCaret, bool PreviewNotations, float NotationScale = 1f)
		{
			using Font notationFont = (PreviewNotations && NotationScale != 1f) ? new Font(InTextBox.Font.FontFamily, Math.Max(1f, InTextBox.Font.Size * NotationScale), InTextBox.Font.Style) : null;
			//using var perf = PerfLog.Enabled ? PerfLog.Scope("DisplaySlidesFormattedLyrics", $"total={(InItem != null ? InItem.TotalSlides : 0)} previewNotations={PreviewNotations}") : null;
			InItem.CurSlide = ((InItem.CurSlide < 1) ? 1 : ((InItem.CurSlide > InItem.TotalSlides) ? InItem.TotalSlides : InItem.CurSlide));
			InItem.FolderNo = ((InItem.FolderNo <= 0) ? 1 : InItem.FolderNo);
			InTextBox.Text = "";
			if (InItem.Type == "P")
			{
				return;
			}
			StringBuilder textBuilder = new();
			int slideStart = 0;
			int slideLength = 0;
			for (int i = 1; i <= InItem.TotalSlides; i++)
			{
				slideStart = textBuilder.Length;
				int headingLength = 0;
				try
				{
					if (InItem.Slide[i, 0] >= 0)
					{
						if (i > 1)
						{
							textBuilder.Append('\n');
						}
						if (InItem.Slide[i, 0] == 0)
						{
							textBuilder.Append((Folders[InItem.FolderNo].LyricsHeading[1] != "") ? Folders[InItem.FolderNo].LyricsHeading[1] : "Chorus:");
						}
						else if (InItem.Slide[i, 0] == 102)
						{
							textBuilder.Append((Folders[InItem.FolderNo].LyricsHeading[1] != "") ? (Folders[InItem.FolderNo].LyricsHeading[1] + " (2)") : "Chorus 2:");
						}
						else if (InItem.Slide[i, 0] == 111)
						{
							textBuilder.Append((Folders[InItem.FolderNo].LyricsHeading[0] != "") ? Folders[InItem.FolderNo].LyricsHeading[0] : "Prechorus:");
						}
						else if (InItem.Slide[i, 0] == 112)
						{
							textBuilder.Append((Folders[InItem.FolderNo].LyricsHeading[0] != "") ? (Folders[InItem.FolderNo].LyricsHeading[0] + " (2)") : "Prechorus 2:");
						}
						else if (InItem.Slide[i, 0] == 100)
						{
							textBuilder.Append((Folders[InItem.FolderNo].LyricsHeading[2] != "") ? Folders[InItem.FolderNo].LyricsHeading[2] : "Bridge:");
						}
						else if (InItem.Slide[i, 0] == 103)
						{
							textBuilder.Append((Folders[InItem.FolderNo].LyricsHeading[2] != "") ? (Folders[InItem.FolderNo].LyricsHeading[2] + " (2)") : "Bridge 2:");
						}
						else if (InItem.Slide[i, 0] == 101)
						{
							textBuilder.Append((Folders[InItem.FolderNo].LyricsHeading[3] != "") ? Folders[InItem.FolderNo].LyricsHeading[3] : "Ending:");
						}
						else if (InItem.Verse2Present || (i > 1 && InItem.Slide[i, 0] == 1))
						{
							textBuilder.Append(VerseTitle[InItem.Slide[i, 0]] + ".");
							int verseNumber = InItem.Slide[i, 0];
						}
						headingLength = textBuilder.Length - slideStart;
					}
				}
				catch
				{
					MessageBox.Show(UiText.Get("gfLyrics", "Error"));
				}
				textBuilder.Append('\n');
				if (InItem.Slide[i, 2] >= 0)
				{
					textBuilder.Append(GetSlideContents(InItem, i, 0, InTextBox.Font, PreviewNotations, notationFont));
				}
				if (InItem.Slide[i, 4] >= 0)
				{
					textBuilder.Append(GetSlideContents(InItem, i, 1, InTextBox.Font, PreviewNotations, notationFont));
				}
				slideLength = textBuilder.Length - slideStart + 1;
				InItem.Slide[i, 5] = slideStart;
				InItem.Slide[i, 6] = slideLength;
				InItem.Slide[i, 7] = headingLength;
			}
			InTextBox.Text = textBuilder.ToString();
			for (int i = 1; i <= InItem.TotalSlides; i++)
			{
				if (InItem.Slide[i, 7] > 0)
				{
					InTextBox.Select(InItem.Slide[i, 5], InItem.Slide[i, 7]);
					using Font headingFont = new(InTextBox.Font, FontStyle.Regular);
					InTextBox.SelectionFont = headingFont;
					InTextBox.SelectionLength = 0;
				}
			}
			if (notationFont != null)
			{
				FormatNotationLines(InTextBox, notationFont);
			}
			HighlightDisplaySlidesText(InItem, InTextBox, ScrollToCaret);
		}

		/// <summary>Builds the lyrics monitor's text of an item in tbLyricsMonitorSpace, in the lyrics monitor's font style and chord size.</summary>
		public static void FormatLyricsMonitorText(SongSettings InItem)
		{
			Font font = tbLyricsMonitorSpace.Font;
			if (font.Style != LyricsMonitor.Style)
			{
				SetControlFont(tbLyricsMonitorSpace, new Font(font.FontFamily, font.Size, LyricsMonitor.Style));
			}
			DisplaySlidesFormattedLyrics(InItem, tbLyricsMonitorSpace, ScrollToCaret: true, LyricsMonitor.ShowNotations, LyricsMonitor.NotationScale);
		}
	}
