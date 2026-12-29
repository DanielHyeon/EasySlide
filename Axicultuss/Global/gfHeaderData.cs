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

	// Item headers and format strings: reading, writing and filling their gaps.
	internal unsafe partial class Gf
	{
		public static int Load32HeaderData(string InFileName, string InContents, string[] ThisHeaderData)
		{
			return Load32HeaderData(InFileName, InContents, ThisHeaderData, '>');
		}

		public static int Load32HeaderData(string InFileName, string InContents, string[] ThisHeaderData, char SeparatorSym)
		{
			for (int i = 0; i < 255; i++)
			{
				ThisHeaderData[i] = "";
			}
			int openPos = InContents.IndexOf('[');
			int closePos = InContents.IndexOf(']', openPos + 1);
			if (openPos == 0 && closePos > 1)
			{
				openPos++;
				int dataStart = closePos + 1;
				string InFormatString = DataUtil.Mid(InContents, openPos, closePos - openPos + 1);
				if (DataUtil.Convertv32FormatString(ref InFormatString, SeparatorSym) == 320)
				{
					LoadHeaderData(InFormatString, ThisHeaderData, '>');
					return closePos;
				}
			}
			openPos = 0;
			closePos = 0;
			InContents = "";
			return closePos;
		}

		public static string ExtractHeaderInfo(string InString, int Index, char Separator)
		{
			// A key counts only at the start of the string or right after a separator (as LoadHeaderData reads
			// them): "1=" must not match the end of "21=", which gave keys 1..9 the value of 11..99 when those
			// came first.
			string key = Index + "=";
			int valueStart = InString.IndexOf(key);
			while (valueStart > 0 && InString[valueStart - 1] != Separator)
			{
				valueStart = InString.IndexOf(key, valueStart + 1);
			}
			if (valueStart >= 0)
			{
				valueStart += Index.ToString().Length + 1;
				int valueEnd = InString.IndexOf(Separator, valueStart);
				if (valueEnd <= valueStart)
				{
					return "";
				}
				return DataUtil.Mid(InString, valueStart, valueEnd - valueStart);
			}
			return "";
		}


		public static int LoadHeaderData(string InFormatString, string[] ThisHeaderData, char SeparatorSym)
		{
			for (int index = 0; index < HeaderDataMax; index++)
				ThisHeaderData[index] = string.Empty;
			if (InFormatString == "" || InFormatString[0] == '[')
			{
				return -1;
			}
			// Stored session fields always use '>' and the last occurrence of a key wins.
			ReadOnlySpan<char> header = InFormatString;
			foreach (Range field in header.Split('>'))
			{
				var entry = header[field];
				int equals = entry.IndexOf('=');
				var key = equals < 0 ? entry : entry[..equals];
				if (int.TryParse(key, out int index) && index > 0 && index < HeaderDataMax)
				{
					ThisHeaderData[index] = equals < 0 ? string.Empty : entry[(equals + 1)..].ToString();
				}
			}
			return 1;
		}

		public static void ApplyHeaderData()
		{
			ApplyHeaderData(0);
		}

		public static void ApplyHeaderData(int InMode)
		{
			if (InMode != 1)
			{
				ListFormat.Read(HeaderData);
			}
			PraiseBookFormat.Read(HeaderData);
		}

		private static string GapFormatString(SongSettings InItem)
		{
			InItem.UseDefaultFormat = false;
			switch (Flow.GapItemOption)
			{
				case GapType.Black:
					InItem.Format.ShowScreenColour[0] = BlackScreenColour.ToArgb();
					InItem.Format.ShowScreenColour[1] = BlackScreenColour.ToArgb();
					InItem.Format.ShowScreenStyle = 11;
					InItem.Format.BackgroundPicture = "";
					break;
				case GapType.User:
					{
						InItem.Format.BackgroundPicture = Flow.GapItemLogoFile;
						string directoryName = Path.GetDirectoryName(InItem.Format.BackgroundPicture);
						if (directoryName == Paths.Root + "Images\\Tiles")
						{
							InItem.Format.BackgroundMode = ImageMode.Tile;
						}
						else
						{
							InItem.Format.BackgroundMode = ImageMode.BestFit;
						}
						break;
					}
				case GapType.Default:
					InItem.Format.ShowScreenColour[0] = ListFormat.ShowScreenColour[0].ToArgb();
					InItem.Format.ShowScreenColour[1] = ListFormat.ShowScreenColour[1].ToArgb();
					InItem.Format.ShowScreenStyle = ListFormat.ShowScreenStyle;
					InItem.Format.BackgroundPicture = ListFormat.BackgroundPicture;
					InItem.Format.BackgroundMode = ListFormat.BackgroundMode;
					break;
				default:
					return "";
			}
			InItem.Format.ShowItemTransition = (Flow.GapItemUseFade ? 15 : 0);
			InItem.Format.ShowSlideTransition = InItem.Format.ShowItemTransition;
			StringBuilder stringBuilder = new();
			// SongFormat colours are already ARGB ints: serialise them as-is (same as the former .ToArgb()).
			stringBuilder.Append(Convert.ToString(26) + "=" + Convert.ToString(InItem.Format.ShowScreenColour[0]) + '>');
			stringBuilder.Append(Convert.ToString(27) + "=" + Convert.ToString(InItem.Format.ShowScreenColour[1]) + '>');
			stringBuilder.Append(Convert.ToString(28) + "=" + InItem.Format.ShowScreenStyle.ToString() + '>');
			stringBuilder.Append(Convert.ToString(50) + "=" + Convert.ToString(InItem.Format.MediaOption) + '>');
			stringBuilder.Append(Convert.ToString(51) + "=" + InItem.Format.MediaLocation + '>');
			stringBuilder.Append(Convert.ToString(52) + "=" + Convert.ToString(InItem.Format.MediaVolume) + '>');
			stringBuilder.Append(Convert.ToString(53) + "=" + Convert.ToString(InItem.Format.MediaBalance) + '>');
			int mediaFlags = InItem.Format.MediaMute + InItem.Format.MediaRepeat * 2 + InItem.Format.MediaWidescreen * 4;
			stringBuilder.Append(Convert.ToString(54) + "=" + mediaFlags.ToString() + '>');
			stringBuilder.Append(Convert.ToString(55) + "=" + Convert.ToString(InItem.Format.MediaCaptureDeviceNumber) + '>');
			stringBuilder.Append(Convert.ToString(56) + "=" + InItem.Format.MediaOutputMonitorName + '>');
			stringBuilder.Append(Convert.ToString(61) + "=" + InItem.Format.BackgroundPicture + '>');
			stringBuilder.Append(Convert.ToString(62) + "=" + Convert.ToString((int)InItem.Format.BackgroundMode) + '>');
			stringBuilder.Append(Convert.ToString(72) + "=" + tempScreen.GetTransitionText(InItem.Format.ShowItemTransition) + '>');
			stringBuilder.Append(Convert.ToString(73) + "=" + tempScreen.GetTransitionText(InItem.Format.ShowSlideTransition) + '>');
			return stringBuilder.ToString();
		}

		public static bool IsNewR2Format(string InLyrics)
		{
			ReadOnlySpan<char> lyrics = InLyrics;
			ReadOnlySpan<char> marker = VerseSymbol[REGION2];
			if (marker.IsEmpty)
				return false;

			int sectionCount = 0;
			ReadOnlySpan<char> secondSection = default;
			foreach (Range range in lyrics.Split(marker))
			{
				var section = lyrics[range];
				if (section.IsEmpty)
					continue;
				sectionCount++;
				if (sectionCount == 2)
					secondSection = section;
				else if (sectionCount > 2)
					return false;
			}
			if (sectionCount != 2)
				return false;
			if (secondSection.StartsWith("\r\n", StringComparison.Ordinal))
				secondSection = secondSection[2..];
			else if (secondSection[0] == '\n')
				secondSection = secondSection[1..];
			return ReadVerseIndicator(secondSection).Length > 0;
		}










		private static void ReadIndividualFormatHeader(string format, Span<string> slots)
		{
			int terminator = format.IndexOf('>');
			slots.Fill(string.Empty);
			if (terminator < 0)
				return;

			Span<bool> seen = stackalloc bool[HeaderDataMax];
			seen.Clear();
			ReadOnlySpan<char> remaining = format;
			do
			{
				var entry = remaining[..terminator];
				remaining = remaining[(terminator + 1)..];
				int key = GetIndividualHeaderKey(entry, out int valueStart);
				if (key >= 0 && !seen[key])
				{
					slots[key] = entry[valueStart..].ToString();
					seen[key] = true;
				}
				terminator = remaining.IndexOf('>');
			} while (terminator >= 0);
		}

		private static int GetIndividualHeaderKey(ReadOnlySpan<char> entry, out int valueStart)
		{
			int equals = entry.IndexOf('=');
			valueStart = equals + 1;
			if (entry.IsEmpty)
				return -1;
			if (equals >= 0 && !entry[..equals].ContainsAnyExceptInRange('0', '9'))
			{
				if (equals is < 1 or > 3 || (equals > 1 && entry[0] == '0') ||
					!byte.TryParse(entry[..equals], NumberStyles.None, CultureInfo.InvariantCulture, out byte key) || key >= HeaderDataMax)
					return -1;

				// Combining marks in the value can affect the linguistic match of the preceding '='.
				return entry.IndexOf(entry[..valueStart], StringComparison.CurrentCulture) == 0 ? key : -1;
			}

			// Old headers used culture-sensitive IndexOf. For example, an ignorable character inside
			// "12=" can match, but the value still starts three UTF-16 code units into the entry.
			var comparison = CultureInfo.CurrentCulture.CompareInfo;
			int separator = comparison.IndexOf(entry, "=");
			if (separator <= 0)
				return -1;
			var legacyDigits = entry[..separator];
			Span<char> marker = stackalloc char[4];
			for (int key = 0; key < HeaderDataMax; key++)
			{
				key.TryFormat(marker, out int length, provider: CultureInfo.InvariantCulture);
				if (comparison.Compare(legacyDigits, marker[..length]) != 0)
					continue;
				marker[length] = '=';
				var prefix = marker[..(length + 1)];
				if (comparison.IndexOf(entry, prefix) == 0)
				{
					valueStart = prefix.Length;
					return key;
				}
			}
			return -1;
		}

		public static void LoadIndividualFormatData(SongSettings InItem, string InFormatString)
		{
			ReadIndividualFormatHeader(InFormatString, InItem.Format.HeaderData.AsSpan(0, HeaderDataMax));
			int folderNo = InItem.FolderNo;
			int region2FolderNo = folderNo;
			int region2FontIndex = 1;
			if (InItem.Type == "B")
			{
				region2FolderNo = InItem.HBR2_FolderNo;
				region2FontIndex = 0;
			}
			if (folderNo >= 0)
			{
				InItem.FolderNo = folderNo;
				Folders[0].FontBold[0] = Folders[folderNo].FontBold[0];
				Folders[0].FontBold[1] = Folders[region2FolderNo].FontBold[region2FontIndex];
				Folders[0].FontItalic[0] = Folders[folderNo].FontItalic[0];
				Folders[0].FontItalic[1] = Folders[region2FolderNo].FontItalic[region2FontIndex];
				Folders[0].FontUnderline[0] = Folders[folderNo].FontUnderline[0];
				Folders[0].FontUnderline[1] = Folders[region2FolderNo].FontUnderline[region2FontIndex];
				Folders[0].FontRTL[0] = Folders[folderNo].FontRTL[0];
				Folders[0].FontRTL[1] = Folders[region2FolderNo].FontRTL[region2FontIndex];
				Folders[0].FontBold[2] = Folders[folderNo].FontBold[0];
				Folders[0].FontBold[3] = Folders[region2FolderNo].FontBold[region2FontIndex];
				Folders[0].FontItalic[2] = Folders[folderNo].FontItalic[2];
				Folders[0].FontItalic[3] = Folders[region2FolderNo].FontItalic[3];
				Folders[0].FontUnderline[2] = Folders[folderNo].FontUnderline[0];
				Folders[0].FontUnderline[3] = Folders[region2FolderNo].FontUnderline[region2FontIndex];
				Folders[0].FontName[0] = Folders[folderNo].FontName[0];
				Folders[0].FontName[1] = Folders[region2FolderNo].FontName[region2FontIndex];
				Folders[0].FontSize[0] = Folders[folderNo].FontSize[0] * InItem.FontSizeFactor / 100;
				Folders[0].FontSize[1] = Folders[region2FolderNo].FontSize[region2FontIndex] * ((InItem.Type == "B") ? InItem.HBR2_FontSizeFactor : InItem.FontSizeFactor) / 100;
				if (Folders[0].FontSize[0] <= 0)
				{
					Folders[0].FontSize[0] = 6;
				}
				if (Folders[0].FontSize[1] <= 0)
				{
					Folders[0].FontSize[1] = 6;
				}
				Folders[0].FontVPosition[0] = Folders[folderNo].FontVPosition[0];
				Folders[0].FontVPosition[1] = Folders[folderNo].FontVPosition[1];
				Folders[0].HeadingFontBold[0] = Folders[folderNo].HeadingFontBold[0];
				Folders[0].HeadingFontItalic[0] = Folders[folderNo].HeadingFontItalic[0];
				Folders[0].HeadingFontUnderline[0] = Folders[folderNo].HeadingFontUnderline[0];
				Folders[0].HeadingFontBold[1] = Folders[folderNo].HeadingFontBold[1];
				Folders[0].HeadingFontItalic[1] = Folders[folderNo].HeadingFontItalic[1];
				Folders[0].HeadingFontUnderline[1] = Folders[folderNo].HeadingFontUnderline[1];
				Folders[0].HeadingPercentSize = Folders[folderNo].HeadingPercentSize;
				Folders[0].HeadingOption = Folders[folderNo].HeadingOption;
				Folders[0].LineSpacing[0] = Folders[folderNo].LineSpacing[0];
				Folders[0].LineSpacing[1] = Folders[folderNo].LineSpacing[1];
			}
			int headerValue = ExtractNumericData(InItem.Format.HeaderData[21]);
			InItem.Format.ShowSongHeadings = ((headerValue is < 0 or > 3) ? ListFormat.ShowSongHeadings : headerValue);
			headerValue = ExtractNumericData(InItem.Format.HeaderData[22]);
			InItem.Format.UseShadowFont = ((headerValue < 0) ? ListFormat.UseShadowFont : DataUtil.GetBitValue(headerValue, 2));
			InItem.Format.ShowNotations = ((headerValue < 0) ? ListFormat.ShowNotations : DataUtil.GetBitValue(headerValue, 3));
			InItem.Format.ShowInterlace = ((headerValue < 0) ? ListFormat.ShowInterlace : DataUtil.GetBitValue(headerValue, 5));
			InItem.Format.UseOutlineFont = ((headerValue < 0) ? ListFormat.UseOutlineFont : DataUtil.GetBitValue(headerValue, 6));
			InItem.Format.HideDisplayPanel = ((headerValue >= 0) ? DataUtil.GetBitValue(headerValue, 7) : 0);
			headerValue = ExtractNumericData(InItem.Format.HeaderData[23]);
			InItem.Format.ShowSongHeadingsAlign = ((headerValue is < 0 or > 4) ? ListFormat.ShowSongHeadingsAlign : headerValue);
			headerValue = ExtractNumericData(InItem.Format.HeaderData[25]);
			InItem.Format.ShowLyrics = ((headerValue is < 0 or > 2) ? ListFormat.ShowLyrics : headerValue);
			headerValue = ExtractNumericData(InItem.Format.HeaderData[26]);
			// SongFormat stores colours as ARGB ints: convert the Color result with .ToArgb() (FromArgb -> ToArgb round-trips the same value).
			InItem.Format.ShowScreenColour[0] = ((InItem.Format.HeaderData[26] == "" || !ValidateColour(headerValue)) ? ListFormat.ShowScreenColour[0] : Color.FromArgb(Convert.ToInt32(headerValue))).ToArgb();
			headerValue = ExtractNumericData(InItem.Format.HeaderData[27]);
			InItem.Format.ShowScreenColour[1] = ((InItem.Format.HeaderData[27] == "" || !ValidateColour(headerValue)) ? ListFormat.ShowScreenColour[0] : Color.FromArgb(Convert.ToInt32(headerValue))).ToArgb();
			headerValue = ExtractNumericData(InItem.Format.HeaderData[28]);
			InItem.Format.ShowScreenStyle = ((headerValue < 0 || headerValue > Patterns.MaxStyleIndex) ? ListFormat.ShowScreenStyle : headerValue);
			headerValue = ExtractNumericData(InItem.Format.HeaderData[29]);
			InItem.Format.ShowFontColour[0] = ((InItem.Format.HeaderData[29] == "" || !ValidateColour(headerValue)) ? ListFormat.ShowFontColour[0] : Color.FromArgb(Convert.ToInt32(headerValue))).ToArgb();
			headerValue = ExtractNumericData(InItem.Format.HeaderData[30]);
			InItem.Format.ShowFontColour[1] = ((InItem.Format.HeaderData[30] == "" || !ValidateColour(headerValue)) ? ListFormat.ShowFontColour[1] : Color.FromArgb(Convert.ToInt32(headerValue))).ToArgb();
			headerValue = ExtractNumericData(InItem.Format.HeaderData[31]);
			InItem.Format.ShowFontAlign[0] = ((headerValue is < 1 or > 3) ? Folders[0].FontAlign[0] : headerValue);
			headerValue = ExtractNumericData(InItem.Format.HeaderData[32]);
			InItem.Format.ShowFontAlign[1] = ((headerValue is < 1 or > 3) ? Folders[0].FontAlign[1] : headerValue);
			headerValue = ExtractNumericData(InItem.Format.HeaderData[41]);
			InItem.Format.ShowFontBold[0] = ((headerValue is < 0 or > 127) ? Folders[0].FontBold[0] : DataUtil.GetBitValue(headerValue, 1));
			InItem.Format.ShowFontItalic[0] = ((headerValue is < 0 or > 127) ? Folders[0].FontItalic[0] : DataUtil.GetBitValue(headerValue, 2));
			InItem.Format.ShowFontUnderline[0] = ((headerValue is < 0 or > 127) ? Folders[0].FontUnderline[0] : DataUtil.GetBitValue(headerValue, 3));
			InItem.Format.ShowFontBold[2] = ((headerValue is < 0 or > 127) ? Folders[0].FontBold[1] : DataUtil.GetBitValue(headerValue, 4));
			InItem.Format.ShowFontItalic[2] = ((headerValue is < 0 or > 127) ? Folders[0].FontItalic[2] : DataUtil.GetBitValue(headerValue, 5));
			InItem.Format.ShowFontUnderline[2] = ((headerValue is < 0 or > 127) ? Folders[0].FontUnderline[1] : DataUtil.GetBitValue(headerValue, 6));
			headerValue = ExtractNumericData(InItem.Format.HeaderData[42]);
			InItem.Format.ShowFontBold[1] = ((headerValue is < 0 or > 127) ? Folders[0].FontBold[1] : DataUtil.GetBitValue(headerValue, 1));
			InItem.Format.ShowFontItalic[1] = ((headerValue is < 0 or > 127) ? Folders[0].FontItalic[1] : DataUtil.GetBitValue(headerValue, 2));
			InItem.Format.ShowFontUnderline[1] = ((headerValue is < 0 or > 127) ? Folders[0].FontUnderline[1] : DataUtil.GetBitValue(headerValue, 3));
			InItem.Format.ShowFontBold[3] = ((headerValue is < 0 or > 127) ? Folders[0].FontBold[3] : DataUtil.GetBitValue(headerValue, 4));
			InItem.Format.ShowFontItalic[3] = ((headerValue is < 0 or > 127) ? Folders[0].FontItalic[3] : DataUtil.GetBitValue(headerValue, 5));
			InItem.Format.ShowFontUnderline[3] = ((headerValue is < 0 or > 127) ? Folders[0].FontUnderline[3] : DataUtil.GetBitValue(headerValue, 6));
			InItem.Format.ShowFontName[0] = ((InItem.Format.HeaderData[43] == "") ? Folders[0].FontName[0] : InItem.Format.HeaderData[43]);
			InItem.Format.ShowFontName[1] = ((InItem.Format.HeaderData[44] == "") ? Folders[0].FontName[1] : InItem.Format.HeaderData[44]);
			headerValue = ExtractNumericData(InItem.Format.HeaderData[45]);
			InItem.Format.ShowFontVPosition[0] = ((headerValue is < 0 or > 100) ? Folders[0].FontVPosition[0] : headerValue);
			headerValue = ExtractNumericData(InItem.Format.HeaderData[46]);
			InItem.Format.ShowFontVPosition[1] = ((headerValue < InItem.Format.ShowFontVPosition[0] || headerValue > 100) ? Folders[0].FontVPosition[1] : headerValue);
			headerValue = ExtractNumericData(InItem.Format.HeaderData[47]);
			InItem.Format.ShowFontSize[0] = ((headerValue is < 6 or > 100) ? Folders[0].FontSize[0] : headerValue);
			headerValue = ExtractNumericData(InItem.Format.HeaderData[48]);
			InItem.Format.ShowFontSize[1] = ((headerValue is < 6 or > 100) ? Folders[0].FontSize[1] : headerValue);
			headerValue = ExtractNumericData(InItem.Format.HeaderData[71]);
			InItem.Format.TransposeOffset = ((headerValue is not (< 0 or > 11)) ? headerValue : 0);
			InItem.Format.PreviousTransposeOffset = InItem.Format.TransposeOffset;
			InItem.Format.BackgroundPicture = ProductStorage.ResolveLegacyBackground(InItem.Format.HeaderData[61], Paths.Root);
			headerValue = ExtractNumericData(InItem.Format.HeaderData[50]);
			InItem.Format.MediaOption = ((headerValue is < 0 or > 3) ? ListFormat.MediaOption : headerValue);
			InItem.Format.MediaLocation = InItem.Format.HeaderData[51];
			headerValue = ExtractNumericData(InItem.Format.HeaderData[52]);
			InItem.Format.MediaVolume = ((headerValue is < 0 or > 100) ? ListFormat.MediaVolume : headerValue);
			headerValue = ExtractNumericData(InItem.Format.HeaderData[53]);
			InItem.Format.MediaBalance = ((InItem.Format.HeaderData[53] == "" || headerValue is < -100 or > 100) ? ListFormat.MediaBalance : headerValue); // (a missing number reads as -1)
			headerValue = ExtractNumericData(InItem.Format.HeaderData[54]);
			InItem.Format.MediaMute = ((headerValue < 0) ? ListFormat.MediaMute : DataUtil.GetBitValue(headerValue, 1));
			InItem.Format.MediaRepeat = ((headerValue < 0) ? ListFormat.MediaRepeat : DataUtil.GetBitValue(headerValue, 2));
			InItem.Format.MediaWidescreen = ((headerValue < 0) ? ListFormat.MediaWidescreen : DataUtil.GetBitValue(headerValue, 3));
			if (InItem.Type == "M")
			{
				InItem.Format.ShowSongHeadings = 0;
				InItem.Format.MediaOption = 2;
				InItem.Format.MediaLocation = InItem.ItemID;
			}
			headerValue = ExtractNumericData(InItem.Format.HeaderData[55]);
			InItem.Format.MediaCaptureDeviceNumber = ((headerValue is < 1 or > 5) ? 1 : headerValue);
			InItem.Format.MediaOutputMonitorName = InItem.Format.HeaderData[56];
			headerValue = ExtractNumericData(InItem.Format.HeaderData[62]);
			InItem.Format.BackgroundMode = (ImageMode)((headerValue is < 0 or > 2) ? ((int)ListFormat.BackgroundMode) : headerValue);
			headerValue = ExtractNumericData(InItem.Format.HeaderData[63]);
			InItem.Format.ShowVerticalAlign = ((headerValue is < 0 or > 2) ? ListFormat.ShowVerticalAlign : headerValue);
			var marginFolder = Folders[Math.Max(0, folderNo)];
			headerValue = ExtractNumericData(InItem.Format.HeaderData[64]);
			InItem.Format.ShowLeftMargin = ((headerValue is < 0 or > 40) ? marginFolder.LeftMargin : headerValue);
			headerValue = ExtractNumericData(InItem.Format.HeaderData[65]);
			InItem.Format.ShowRightMargin = ((headerValue is < 0 or > 40) ? marginFolder.RightMargin : headerValue);
			headerValue = ExtractNumericData(InItem.Format.HeaderData[66]);
			InItem.Format.ShowBottomMargin = ((headerValue is < 0 or > 100) ? marginFolder.BottomMargin : headerValue);
			if (InItem.Format.HeaderData[72] != "")
			{
				InItem.Format.ShowItemTransition = GlobalImageCanvas.GetTransitionType(InItem.Format.HeaderData[72]);
			}
			else
			{
				InItem.Format.ShowItemTransition = ListFormat.ShowItemTransition;
			}
			if (InItem.Format.HeaderData[73] != "")
			{
				InItem.Format.ShowSlideTransition = GlobalImageCanvas.GetTransitionType(InItem.Format.HeaderData[73]);
			}
			else
			{
				InItem.Format.ShowSlideTransition = ListFormat.ShowSlideTransition;
			}
			InItem.Format.FormatString = InFormatString;
			InItem.UseDefaultFormat = ((InFormatString == "") ? true : false);
			if (InItem.Format.ImageString != "" && InItem.Format.BackgroundPicture != "")
			{
				InItem.Format.TempImageFileName = dumpImageToFile(Convert.FromBase64String(InItem.Format.ImageString), InItem.Format.BackgroundPicture);
			}
		}
	}
