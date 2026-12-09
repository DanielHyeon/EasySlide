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

	// Rotation: an item's timed slide changes, and the items a rotating show skips.
	internal unsafe partial class Gf
	{
		public static void GetRotationStyle(SongSettings InItem)
		{
			string InString = InItem.RotateString;
			string InString2 = "";
			string sequenceText = "";
			// The rotate timings follow a '»' separator; also accept the mis-encoded "Â»" form and the '?' that songs
			// converted from old EasiSlides data carry in its place (the string is otherwise digits and ';').
			string[] parts = InString.Replace("Â»", "»").Replace('?', '»').Split('»');
			if (parts.GetUpperBound(0) >= 0)
			{
				InString = parts[0];
				if (parts.GetUpperBound(0) >= 1)
				{
					InString2 = parts[1];
				}
			}
			int rotateStyle = DataUtil.StringToInt(DataUtil.ExtractOneInfo(ref InString, ';', RemoveExtract: true, MinusOneIfBlank: false));
			if (rotateStyle is < 1 or > 2)
			{
				rotateStyle = 1;
			}
			InItem.RotateStyle = rotateStyle;
			int rotateValue = DataUtil.StringToInt(DataUtil.ExtractOneInfo(ref InString, ';', RemoveExtract: true, MinusOneIfBlank: false));
			if (rotateValue is < 0 or > 99999)
			{
				rotateValue = 0;
			}
			InItem.RotateGap = rotateValue;
			int rotateTotal = DataUtil.StringToInt(DataUtil.ExtractOneInfo(ref InString, ';', RemoveExtract: true, MinusOneIfBlank: false));
			if (rotateTotal is < 0 or > 3599)
			{
				rotateTotal = 0;
			}
			InItem.RotateTotal = rotateTotal;
			sequenceText = InString;
			InItem.RotateTimings = "";
			InItem.RotateSequence = "";
			while (sequenceText != "")
			{
				rotateValue = DataUtil.StringToInt(DataUtil.ExtractOneInfo(ref sequenceText, ';', RemoveExtract: true, MinusOneIfBlank: true));
				if (rotateValue is >= 0 and < 99 or >= 100 and < 112)
				{
					InItem.RotateSequence += (char)rotateValue;
				}
			}
			int selectedStyle = rotateStyle;
			if (selectedStyle != 2)
			{
				return;
			}
			ListBox listBox = new();
			listBox.Sorted = false;
			while (InString2 != "")
			{
				rotateValue = DataUtil.StringToInt(DataUtil.ExtractOneInfo(ref InString2, ';', RemoveExtract: true, MinusOneIfBlank: true));
				if (rotateValue is > 0 and <= 99999)
				{
					listBox.Items.Add(rotateValue.ToString("00000"));
				}
			}
			if (listBox.Items.Count > 0)
			{
				listBox.Sorted = true;
				string timing = "";
				for (int i = 0; i < listBox.Items.Count; i++)
				{
					timing = DataUtil.StringToInt(listBox.Items[i].ToString()).ToString();
					InItem.RotateTimings = InItem.RotateTimings + timing + ';';
				}
			}
		}

		internal static int GetNextNonRotateItem(bool CurrentItemIsGapItem)
		{
			int startPresAt = Show.StartPresAt;
			int searchFrom = Show.StartPresAt;
			int firstNonRotate = -1;
			int secondNonRotate = -1;
			if (TotalWorshipListItems > 0)
			{
				var scratch = new SongSettings();
				int itemIndex = searchFrom + 1;
				for (itemIndex = searchFrom + 1; itemIndex <= TotalWorshipListItems; itemIndex++)
				{
					int itemRotateResult = GetItemRotateResult(scratch, WorshipSongs[itemIndex].IdString);
					if (itemRotateResult < 1)
					{
						if (firstNonRotate < 0)
						{
							firstNonRotate = itemIndex;
						}
						else if (secondNonRotate < 0)
						{
							secondNonRotate = itemIndex;
						}
						if (secondNonRotate > 0)
						{
							itemIndex = TotalWorshipListItems;
						}
					}
				}
				if (firstNonRotate > 0)
				{
					if (Flow.GapItemOption == GapType.None)
					{
						return firstNonRotate;
					}
					if (!CurrentItemIsGapItem)
					{
						return firstNonRotate - 1;
					}
					if (firstNonRotate == searchFrom + 1)
					{
						return firstNonRotate;
					}
					return firstNonRotate - 1;
				}
			}
			return startPresAt;
		}

		internal static int GetItemRotateResult(string InIDString)
		{
			return GetItemRotateResult(TempItem1, InIDString);
		}

		internal static int GetItemRotateResult(SongSettings InItem, string InIDString)
		{
			string idPrefix = DataUtil.Left(InIDString, 1);
			if (idPrefix is "I" or "D")
			{
				string InTitle = "";
				LoadIndividualData(InItem, InIDString, "", 1, ref InTitle);
				MediaBackgroundStyle mediaBackgroundType = GetMediaBackgroundType(InItem, UpdateVariables: false);
				switch (InItem.RotateStyle)
				{
					case 1:
						if (InItem.RotateGap > 0)
						{
							return (mediaBackgroundType is not MediaBackgroundStyle.Video and not MediaBackgroundStyle.SameAsPrevious) ? 1 : 2;
						}
						break;
					case 2:
						if (InItem.RotateTimings != "" || InItem.RotateTotal > 0)
						{
							return (mediaBackgroundType is not MediaBackgroundStyle.Video and not MediaBackgroundStyle.SameAsPrevious) ? 1 : 2;
						}
						break;
				}
			}
			return 0;
		}
	}
