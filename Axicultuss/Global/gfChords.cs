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

	// Chords and notations: reading them, padding and transposing them, and setting them beside the lyrics.
	internal unsafe partial class Gf
	{
		public static string RTFFormatNotationString(string InText, string InNotationString, Font MainFont, Font NotationFont)
		{
			string remainingNotations = "";
			string chord = "";
			int lyricsPos = 0;
			int targetPosX = 0;
			string notationLine = "";
			tbWorkspace.Font = MainFont;
			tbWorkspace.WordWrap = false;
			tbWorkspace.Text = InText;
			tbTempSpace.Font = NotationFont;
			tbTempSpace.WordWrap = false;
			tbTempSpace.Text = "";
			while (InNotationString != "")
			{
				remainingNotations = InNotationString;
				chord = DataUtil.ExtractOneInfo(ref remainingNotations, ';');
				lyricsPos = Convert.ToInt32(DataUtil.ExtractOneInfo(ref remainingNotations, ';'));
				InNotationString = remainingNotations;
				targetPosX = GetAssociatedLyricsLineCurPosX(tbWorkspace, lyricsPos, 0);
				while (GetAssociatedLyricsLineCurPosX(tbTempSpace, tbTempSpace.Text.Length - 1) < targetPosX - 1)
				{
					notationLine += " ";
					tbTempSpace.Text = notationLine;
					MarkSelectedRTB(tbTempSpace, 0, tbTempSpace.Text.Length, 2, MainFont, NotationFont);
				}
				notationLine += ((notationLine.Length > 1 && DataUtil.Right(notationLine, 1) != " ") ? (" " + chord) : chord);
				tbTempSpace.Text = notationLine;
				MarkSelectedRTB(tbTempSpace, 0, tbTempSpace.Text.Length, 2, MainFont, NotationFont);
			}
			return notationLine;
		}

		// Keep offsets in the original RichEdit text when translating chord positions to lyric columns.
		internal static void ReadEditorNotations(RichTextBox editor, out string notations, out string lyrics)
		{
			// Before handle creation Text can still contain CRLF, whereas native caret offsets count LF.
			_ = editor.Handle;
			string text = editor.Text;
			notations = string.Empty;
			lyrics = text;
			if (!text.Contains('»'))
				return;

			var lyricText = new StringBuilder(text.Length);
			var records = new StringBuilder();
			int lyricRow = 0;
			int start = 0;
			while (start < text.Length)
			{
				int end = text.IndexOf('\n', start);
				if (end < 0)
					end = text.Length;
				var line = text.AsSpan(start, end - start);
				if (line.Contains('»') && end + 1 < text.Length)
				{
					int nextStart = end + 1;
					int nextEnd = text.IndexOf('\n', nextStart);
					if (nextEnd < 0)
						nextEnd = text.Length;
					var next = text.AsSpan(nextStart, nextEnd - nextStart);
					if (!next.IsEmpty && !next.Contains('»'))
					{
						records.Append('(').Append(lyricRow).Append(';');
						AppendEditorChords(records, editor, line, start, nextStart, next.Length);
						records.Append(')');
						line = next;
						end = nextEnd;
					}
				}

				if (line.Contains('»'))
					lyricText.Append(line.ToString().Replace(" »", "").Replace(" »", "").Replace("»", ""));
				else
					lyricText.Append(line);
				if (end < text.Length)
					lyricText.Append('\n');
				start = end + 1;
				lyricRow++;
			}
			notations = records.ToString();
			lyrics = lyricText.ToString();
		}

		private static void AppendEditorChords(StringBuilder records, RichTextBox editor, ReadOnlySpan<char> line,
			int chordLineStart, int lyricStart, int lyricLength)
		{
			int offset = 0;
			int previousX = int.MinValue;
			for (int start = 0; start < line.Length;)
			{
				if (line[start] is ' ' or '»')
				{
					start++;
					continue;
				}
				int length = line[start..].IndexOfAny(' ', '»');
				if (length < 0)
					break;
				int x = editor.GetPositionFromCharIndex(chordLineStart + start).X;
				if (x < previousX)
					offset = 0;
				while (offset <= lyricLength && editor.GetPositionFromCharIndex(lyricStart + offset).X <= x)
					offset++;
				previousX = x;
				records.Append(line.Slice(start, length)).Append(';').Append(Math.Max(0, offset - 1)).Append(';');
				start += length;
			}
		}

		internal static void TransposeEditorRegion(RichTextBox editor, int steps, int spelling, Font lyricFont,
			Font chordFont, RichTextBox workspace, RichTextBox scratch, out string notations, out string lyrics)
		{
			ReadEditorNotations(editor, out notations, out lyrics);
			if (notations.Length == 0)
			{
				if (editor.Text != lyrics)
					editor.Text = lyrics;
				return;
			}
			notations = TransposeNotations(notations, steps, spelling);
			string display = CombineLyricsAndNotations(lyrics, notations, lyricFont, chordFont, workspace, scratch);
			editor.Text = lyrics.EndsWith('\n') ? display + "\n" : display;
		}

		public static string CombineLyricsAndNotations(string InText, string InNotations, Font MainFont, Font NotationFont, RichTextBox InWorkspace, RichTextBox InTempSpace)
		{
			if (string.IsNullOrEmpty(InNotations) || string.IsNullOrEmpty(InText))
				return InText;

			InWorkspace.WordWrap = false;
			InWorkspace.Text = InText;
			InWorkspace.SelectAll();
			InWorkspace.SelectionFont = MainFont;
			InTempSpace.WordWrap = false;
			string lyrics = InWorkspace.Text;
			int lineCount = DataUtil.CountLf(lyrics) + (lyrics.EndsWith('\n') ? 0 : 1);
			var notationsByLine = GetNotationsByLine(InNotations, lineCount);
			var result = new StringBuilder(lyrics.Length + InNotations.Length);
			var chordLine = new StringBuilder();
			int lineStart = 0;
			for (int row = 0; row < lineCount; row++)
			{
				int lineEnd = lyrics.IndexOf('\n', lineStart);
				if (lineEnd < 0)
					lineEnd = lyrics.Length;
				if (notationsByLine.TryGetValue(row, out string notation) && notation.Length > 0)
				{
					chordLine.Clear();
					ReadOnlySpan<char> fields = notation;
					while (!fields.IsEmpty)
					{
						var chord = TakeNotationField(ref fields);
						int position = int.Parse(TakeNotationField(ref fields));
						int target = GetAssociatedLyricsLineCurPosX(InWorkspace, position, lineStart, lineEnd - 1) - 4;
						int padding = GetRichTextChordPadding(InTempSpace, NotationFont, chordLine, target);
						chordLine.Append(' ', padding);
						if (chordLine.Length > 1 && chordLine[^1] != ' ')
							chordLine.Append(' ');
						chordLine.Append(chord);
					}
					result.Append(chordLine).Append(" »\n");
				}
				result.Append(lyrics.AsSpan(lineStart, lineEnd - lineStart));
				if (row + 1 < lineCount)
					result.Append('\n');
				lineStart = lineEnd + 1;
			}
			return result.ToString();
		}

		private static int GetRichTextChordPadding(RichTextBox scratch, Font chordFont, StringBuilder line, int targetX)
		{
			if (targetX <= 0)
				return 0;

			// RichEdit aligns on the start of the last character, including for a single space.
			// Lay out a run once and look up the first caret position which reaches the target.
			int prefix = line.Length;
			int high = Math.Max(8, targetX / 4 + 2);
			int low = 0;
			int RightEdge(int spaces) => scratch.GetPositionFromCharIndex(Math.Max(0, prefix + spaces - 1)).X;
			while (true)
			{
				line.Append(' ', high);
				scratch.Text = line.ToString();
				// Set the character format explicitly. RichEdit's default font can substitute
				// different advances after Korean or right-to-left text.
				scratch.SelectAll();
				scratch.SelectionFont = chordFont;
				line.Length = prefix;
				if (RightEdge(0) >= targetX)
					return 0;
				int edge = RightEdge(high);
				if (edge >= targetX)
					break;
				if (low > 0 && edge <= RightEdge(low))
					return low;
				low = high;
				high *= 2;
			}
			while (high - low > 1)
			{
				int mid = low + (high - low) / 2;
				if (RightEdge(mid) < targetX)
					low = mid;
				else
					high = mid;
			}
			return high;
		}

		public static string TransposeNotations(string InNotationsData, int PreviousTransposeTo, int TransposeTo, string StoredMusicKey)
		{
			if (PreviousTransposeTo > TransposeTo)
			{
				TransposeTo -= 12;
			}
			int flatSharpKey = TransposeKey(ref StoredMusicKey, TransposeTo);
			return TransposeNotations(InNotationsData, TransposeTo, flatSharpKey);
		}

		internal static string TransposeNotations(string data, int steps, int spelling)
		{
			ReadOnlySpan<char> remaining = data;
			if (!TryReadNotationRecord(ref remaining, out int lineNumber, out var chords) || lineNumber < 0)
				return string.Empty;
			var result = new StringBuilder();
			do
			{
				result.Append('(').Append(lineNumber).Append(';');
				AppendTransposedChords(result, chords, steps, spelling);
				result.Append(')');
			} while (TryReadNotationRecord(ref remaining, out lineNumber, out chords) && lineNumber >= 0);
			return result.ToString();
		}

		internal static Dictionary<int, string> GetNotationsByLine(string notationData, int lineCount)
		{
			var notations = new Dictionary<int, string>();
			ReadOnlySpan<char> remaining = notationData;
			while (TryReadNotationRecord(ref remaining, out int lineNumber, out var chords) && lineNumber >= 0)
			{
				if (lineNumber < lineCount)
					notations[lineNumber] = chords.ToString();
			}
			return notations;
		}

		public static string FormatNotationString(ListView InListView, string InString, string InNotation, Font MainFont, Font NotationsFont)
		{
			using var graphics = InListView.CreateGraphics();
			using var layout = StringFormat.GenericDefault;
			return FormatNotationString(graphics, layout, InString, InNotation, MainFont, NotationsFont);
		}

		private static string FormatNotationString(Graphics graphics, StringFormat layout, string lyrics, string notations, Font lyricFont, Font chordFont)
		{
			ReadOnlySpan<char> fields = notations;
			var chord = TakeNotationField(ref fields);
			var position = TakeNotationField(ref fields);
			if (chord.SequenceEqual("-1") || position.SequenceEqual("-1"))
				return " ";

			using var typographic = StringFormat.GenericTypographic;
			int markerWidth = (int)graphics.MeasureString("i", chordFont, 1000, typographic).Width;
			float spaceAdvance = (graphics.MeasureString("        i", chordFont, PointF.Empty, layout).Width
				- graphics.MeasureString("i", chordFont, PointF.Empty, layout).Width) / 8;
			var screenLine = new StringBuilder();
			var printLine = Lists.PrinterSpaces ? new StringBuilder() : null;
			ReadOnlySpan<char> text = lyrics;
			while (!chord.SequenceEqual("-1") && !position.SequenceEqual("-1"))
			{
				var prefix = text[..Math.Clamp(int.Parse(position), 0, text.Length)];
				if (!prefix.IsEmpty && prefix[^1] == ' ')
					prefix = string.Concat(prefix[..^1], "i");
				int target = (int)graphics.MeasureString(prefix, lyricFont, 32000, layout).Width + markerWidth;
				int padding = GetChordPadding(graphics, layout, chordFont, screenLine, target, spaceAdvance);
				screenLine.Append(' ', padding);
				if (screenLine.Length > 0 && screenLine[^1] != ' ')
					screenLine.Append(' ');
				screenLine.Append(chord);
				printLine?.Append(' ', padding + padding / 12).Append(chord);
				chord = TakeNotationField(ref fields);
				position = TakeNotationField(ref fields);
			}
			return screenLine.Length == 0 ? " " : (printLine ?? screenLine).ToString();
		}

		private static int GetChordPadding(Graphics graphics, StringFormat layout, Font font, StringBuilder line, int targetWidth, float spaceAdvance)
		{
			int prefixLength = line.Length;
			float Measure(int spaces)
			{
				line.Append(' ', spaces).Append('i');
				float width = graphics.MeasureString(line.ToString(), font, PointF.Empty, layout).Width;
				line.Length = prefixLength;
				return width;
			}

			float currentWidth = Measure(0);
			if (currentWidth >= targetWidth || spaceAdvance <= 0)
				return 0;

			// The space advance gives a starting estimate. Measure the actual font run to
			// preserve kerning and choose the first space that reaches the original pixel target.
			int limit = (int)Math.Ceiling(targetWidth / spaceAdvance) + 2;
			int high = Math.Clamp((int)Math.Ceiling((targetWidth - currentWidth) / spaceAdvance), 1, limit);
			int low = 0;
			while (Measure(high) < targetWidth)
			{
				if (high == limit)
					return 0; // The font run could not reach the target with visible padding.
				low = high;
				high = Math.Min(high * 2, limit);
			}
			if (high - low > 1 && Measure(high - 1) < targetWidth)
				return high;
			while (high - low > 1)
			{
				int mid = low + (high - low) / 2;
				if (Measure(mid) < targetWidth)
					low = mid;
				else
					high = mid;
			}
			return high;
		}

		public static string TransposeOneNotationString(string NotationString, int TransposeTo, int FlatSharpKey)
		{
			if (string.IsNullOrEmpty(NotationString))
				return string.Empty;
			var result = new StringBuilder(NotationString.Length);
			AppendTransposedChords(result, NotationString, TransposeTo, FlatSharpKey);
			return result.ToString();
		}

		private static void AppendTransposedChords(StringBuilder result, ReadOnlySpan<char> fields, int steps, int spelling)
		{
			while (!fields.IsEmpty)
			{
				var chord = TakeNotationField(ref fields);
				if (steps == 0)
					result.Append(chord);
				else
					result.Append(TransposeChord(chord, steps, spelling));
				result.Append(';').Append(TakeNotationField(ref fields)).Append(';');
			}
		}

		private static ReadOnlySpan<char> TakeNotationField(ref ReadOnlySpan<char> fields)
		{
			if (fields.IsEmpty)
				return "-1"; // The position is missing after the last chord.
			int separator = fields.IndexOf(';');
			if (separator < 0)
			{
				var lastField = fields;
				fields = default;
				return lastField;
			}
			var field = fields[..separator];
			fields = fields[(separator + 1)..];
			return field;
		}

		public static int ExtractOneNotationsLine(ref string InString, ref string ResultString)
		{
			if (InString is null or "")
			{
				ResultString = "";
				return -1;
			}
			ReadOnlySpan<char> remaining = InString;
			if (!TryReadNotationRecord(ref remaining, out int lineNumber, out var chords))
				return -1;
			InString = remaining.ToString();
			ResultString = chords.ToString();
			return lineNumber;
		}

		private static bool TryReadNotationRecord(ref ReadOnlySpan<char> remaining, out int lineNumber, out ReadOnlySpan<char> chords)
		{
			lineNumber = -1;
			chords = default;
			int opening = remaining.IndexOf('(');
			if (opening < 0)
				return false;
			var record = remaining[(opening + 1)..];
			int closing = ChordNotation.FindRecordEnd(record);
			if (closing < 0)
				return false;

			remaining = record[(closing + 1)..];
			record = record[..closing];
			if (!record.IsEmpty)
			{
				int separator = record.IndexOf(';');
				var number = separator < 0 ? record : record[..separator];
				// Legacy files treat a nonnumeric line label as zero and an empty record as the end.
				lineNumber = int.TryParse(number, out int parsed) ? parsed : 0;
				if (separator >= 0)
					chords = record[(separator + 1)..];
			}
			return true;
		}

		public static void ChangeNotationLineNumber(ref string InOneNotationLine, int InNewLineNumber)
		{
			if (InOneNotationLine.Length > 0)
			{
				string InString = InOneNotationLine;
				string chord = DataUtil.ExtractOneInfo(ref InString, ';');
				int lineNumber = Convert.ToInt32(DataUtil.ExtractOneInfo(ref InString, ';'));
				if (chord != "-1" && lineNumber >= 0)
				{
					InOneNotationLine = chord + ';' + InNewLineNumber + ';' + InString;
				}
			}
		}

		public static void GetCurPosInLine(string instring, ref int CurPos)
		{
			MoveToPosInLine(instring, ref CurPos, 0);
		}

		public static void MoveToPosInLine(string instring, ref int CurPos, int InMode)
		{
			if (instring.Length == 0)
			{
				return;
			}
			bool found = false;
			int pos = CurPos + ((InMode == 0) ? (-1) : 0);
			string ch = "";
			while (pos >= 0 && pos < instring.Length && !found)
			{
				ch = DataUtil.Mid(instring, pos, 1);
				if (ch is "\r" or "\n")
				{
					found = true;
					CurPos = pos + ((InMode == 0) ? 1 : 0);
					pos = 0;
				}
				else
				{
					pos += ((InMode != 0) ? 1 : (-1));
				}
			}
			if (!found)
			{
				CurPos = ((InMode != 0) ? instring.Length : 0);
			}
		}

		public static void InsertChordAboveCurrentLine(RichTextBox InTextBox, string InChordString)
		{
			bool isSlashChord = (InChordString[0].ToString() == "/") ? true : false;
			int insertPos = InTextBox.SelectionStart;
			int curPos = insertPos;
			int selectionStart = insertPos;
			int length = InTextBox.Text.Length;
			Point caretPoint = InTextBox.GetPositionFromCharIndex(insertPos);
			int lineFromCharIndex = InTextBox.GetLineFromCharIndex(insertPos);
			bool needChordLine = false;
			int markerPos = InTextBox.Text.IndexOf('»', insertPos);
			if (InTextBox.GetLineFromCharIndex(markerPos) != lineFromCharIndex)
			{
				markerPos = -1;
			}
			int chordLinePos = -1;
			if (markerPos >= 0)
			{
				chordLinePos = insertPos;
			}
			else
			{
				InChordString += " ";
				if (lineFromCharIndex < 1)
				{
					needChordLine = true;
				}
				else
				{
					string textFromPreviousLine = GetTextFromPreviousLine(InTextBox.Text, curPos);
					if (textFromPreviousLine.IndexOf('»') < 0)
					{
						needChordLine = true;
					}
				}
				if (needChordLine)
				{
					InsertIndicator(InTextBox, 151);
					InTextBox.SelectionStart -= 1;
					InsertIndicator(InTextBox, 152);
					insertPos = InTextBox.SelectionStart;
				}
				else
				{
					GetCurPosInLine(InTextBox.Text, ref insertPos);
					insertPos--;
				}
			}
			int endPos = -1;
			MoveToPosInLine(InTextBox.Text, ref endPos, 1);
			GetCurPosInLine(InTextBox.Text, ref insertPos);
			int lineStartPos = insertPos;
			InTextBox.SelectionStart = insertPos;
			markerPos = InTextBox.Text.IndexOf('»', insertPos);
			if (markerPos < 0)
			{
				return;
			}
			if (chordLinePos >= 0)
			{
				insertPos = chordLinePos;
			}
			InTextBox.SelectionStart = markerPos;
			Point markerPoint = InTextBox.GetPositionFromCharIndex(InTextBox.SelectionStart);
			while (markerPoint.X < caretPoint.X)
			{
				InTextBox.SelectedText = " ";
				markerPoint = InTextBox.GetPositionFromCharIndex(InTextBox.SelectionStart);
			}
			GetCurPosInLine(InTextBox.Text, ref insertPos);
			for (; InTextBox.GetPositionFromCharIndex(insertPos).X < caretPoint.X; insertPos++)
			{
			}
			bool atWordBoundary = false;
			while (insertPos > lineStartPos && insertPos < markerPos && !atWordBoundary)
			{
				if (InTextBox.Text[insertPos - 1].ToString() == " ")
				{
					atWordBoundary = true;
				}
				else if (InTextBox.Text[insertPos].ToString() == " ")
				{
					insertPos++;
					atWordBoundary = true;
				}
				else
				{
					insertPos++;
				}
			}
			Point nextCharPoint = new(-1, -1);
			int nextCharPos = -1;
			for (int j = insertPos; j <= markerPos; j++)
			{
				if (InTextBox.Text[j].ToString() != " ")
				{
					nextCharPoint = InTextBox.GetPositionFromCharIndex(j);
					nextCharPos = j;
					j = markerPos + 1;
				}
			}
			InTextBox.SelectionStart = insertPos;
			InTextBox.SelectedText = InChordString;
			InTextBox.SelectedText = "";
			if (nextCharPos >= 0)
			{
				nextCharPos += InChordString.Length - 1;
				int nextCharX = InTextBox.GetPositionFromCharIndex(nextCharPos).X;
				while (nextCharX >= nextCharPoint.X && InTextBox.Text[nextCharPos - 1].ToString() == " " && InTextBox.Text[nextCharPos - 2].ToString() == " ")
				{
					InTextBox.SelectionStart = nextCharPos;
					InTextBox.SelectionLength = 1;
					InTextBox.SelectedText = "";
					nextCharPos--;
					nextCharX = InTextBox.GetPositionFromCharIndex(nextCharPos).X;
				}
			}
			InTextBox.SelectionStart = ((chordLinePos >= 0) ? (chordLinePos + InChordString.Length) : (selectionStart + (InTextBox.Text.Length - length)));
			InTextBox.SelectedText = "";
		}

		public static string GetTextFromPreviousLine(string InString, int CurPos)
		{
			GetCurPosInLine(InString, ref CurPos);
			if (CurPos > 0)
			{
				CurPos--;
			}
			int lineEnd = CurPos;
			GetCurPosInLine(InString, ref CurPos);
			int lineLength = lineEnd - CurPos;
			string previousLine = "";
			if (lineLength > 0)
			{
				previousLine = DataUtil.Mid(InString, CurPos, lineLength);
			}
			return DataUtil.Trim(previousLine);
		}

		public static string AddNotationLineNumber(string InOneNotationLine, int InNewLineNumber)
		{
			if (InOneNotationLine != "")
			{
				return "(" + InNewLineNumber + ';' + InOneNotationLine + ")";
			}
			return "";
		}

		public static void SubDivideTextAndNotations(string InString, string InNotation, Font MainFont, Font NotationsFont, ListView TextNotationsList, int InWidth)
		{
			//using var perf = PerfLog.Enabled ? PerfLog.Scope("SubDivideTextAndNotations", $"textLen={(InString != null ? InString.Length : 0)} notationLen={(InNotation != null ? InNotation.Length : 0)} width={InWidth}") : null;
			InWidth /= 15;
			using var graphics = TextNotationsList.CreateGraphics();
			using var layout = StringFormat.GenericDefault;
			ListViewItem listViewItem = new();
			int charOffset = 0;
			TextNotationsList.Items.Clear();
			while (InString != "")
			{
				int length = InString.Length;
				for (int chunkLength = length; chunkLength >= 1; chunkLength--)
				{
					string chunk = DataUtil.Left(InString, chunkLength);
					// Consume at least one character even if a leading space is wider than the page.
					bool singleWord = !chunk.Contains(' ');
					if (chunkLength == 1 || ((singleWord || graphics.MeasureString(chunk, MainFont, 32000, layout).Width <= InWidth)
						&& (singleWord || chunk.EndsWith(' ') || chunkLength == length)))
					{
						listViewItem = TextNotationsList.Items.Add(chunk);
						listViewItem.SubItems.Add("");
						string InString2 = InNotation;
						StringBuilder notationBuilder = new();
						while (InString2 != "")
						{
							string chord = DataUtil.ExtractOneInfo(ref InString2, ';');
							string chordPos = DataUtil.ExtractOneInfo(ref InString2, ';');
							if (chord != "-1" && chordPos != "-1" && Convert.ToInt32(chordPos) >= charOffset)
							{
								if (Convert.ToInt32(chordPos) >= charOffset + chunkLength && chunkLength < length)
								{
									InString2 = "";
									continue;
								}
								notationBuilder.Append(chord);
								notationBuilder.Append(';');
								notationBuilder.Append(Convert.ToString(Convert.ToInt32(chordPos) - charOffset));
								notationBuilder.Append(';');
							}
						}
						listViewItem.SubItems.Add((notationBuilder.Length > 0) ? notationBuilder.ToString() : " ");
						listViewItem.SubItems.Add(Convert.ToString(charOffset));
						charOffset += chunkLength;
						InString = DataUtil.Mid(InString, chunkLength);
						chunkLength = 0;
					}
				}
			}
			for (int i = 0; i < TextNotationsList.Items.Count; i++)
			{
				var row = TextNotationsList.Items[i];
				row.SubItems[1].Text = FormatNotationString(graphics, layout, row.Text, row.SubItems[2].Text, MainFont, NotationsFont);
			}
		}

		/// <summary>Shows the chord lines (the lines CombineLyricsAndNotations ends with " »") in their own font.</summary>
		public static void FormatNotationLines(RichTextBox InTextBox, Font NotationFont)
		{
			string text = InTextBox.Text;
			int lineStart = 0;
			while (lineStart < text.Length)
			{
				int lineEnd = text.IndexOf('\n', lineStart);
				if (lineEnd < 0)
				{
					lineEnd = text.Length;
				}
				if (text.AsSpan(lineStart, lineEnd - lineStart).EndsWith(" »"))
				{
					InTextBox.Select(lineStart, lineEnd - lineStart);
					InTextBox.SelectionFont = NotationFont;
				}
				lineStart = lineEnd + 1;
			}
			InTextBox.SelectionLength = 0;
		}
	}
