using System;
using System.Drawing;
using System.Text;
using Axicultus.Module;
using Axicultus.Util;

namespace Axicultus;

/// <summary>
/// The worship list's default format (Gf.ListFormat): what an item that uses the default format is shown with. It is
/// kept in the list header ("11=...>12=...>"), read by Read and written by AppendTo with the same numbers.
/// </summary>
internal sealed class ListDefaultFormat
{
	// The information panel at the bottom of the screen.
	public Color PanelBackColour;
	public int PanelBackColourTransparent = 1;
	public Color PanelTextColour;
	public int PanelTextColourAsRegion1 = 1;
	public int ShowDataDisplayMode;
	public int ShowDataDisplaySlides;
	public int ShowDataDisplaySongs;
	public int ShowDataDisplayTitle;
	public int ShowDataDisplayCopyright;
	public int ShowDataDisplayPrevNext;
	public double BottomBorderFactor = 0.08;
	public string ShowDataDisplayFontName = "Microsoft Sans Serif";
	public int ShowDataDisplayFontBold;
	public int ShowDataDisplayFontItalic;
	public int ShowDataDisplayFontUnderline;
	public int ShowDataDisplayFontShadow;
	public int ShowDataDisplayFontOutline;
	public int ShowDataDisplayIndicatorsFontSize = 11;

	// The lyrics.
	public int ShowSongHeadings;
	public int ShowSongHeadingsAlign;
	public int UseShadowFont;
	public int ShowNotations;
	public int ShowCapoZero;
	public int ShowInterlace;
	public int UseOutlineFont;
	public int ShowLyrics;
	public int ShowVerticalAlign = 1;
	public readonly Color[] ShowFontColour = new Color[2];

	// The background and the transitions.
	public readonly Color[] ShowScreenColour = new Color[2];
	public int ShowScreenStyle;
	public string BackgroundPicture = "";
	public ImageMode BackgroundMode = ImageMode.Tile;
	public int ShowItemTransition;
	public int ShowSlideTransition;

	// The media played with the items.
	public int MediaOption;
	public string MediaLocation = "";
	public int MediaVolume = 50;
	public int MediaBalance;
	public int MediaMute;
	public int MediaRepeat;
	public int MediaWidescreen;
	public int MediaCaptureDeviceNumber = 1;
	public string MediaOutputMonitorName = "";

	/// <summary>Reads the list header's default format; a value missing or out of range gets its default.</summary>
	public void Read(string[] header)
	{
		int Numeric(int index) => Gf.ExtractNumericData(header[index]);
		int headerValue;

		headerValue = Numeric(11);
		PanelBackColour = ((header[11] == "" || !Gf.ValidateColour(headerValue)) ? Gf.DefaultBackColour : Color.FromArgb(Convert.ToInt32(headerValue)));
		headerValue = Numeric(12);
		PanelBackColourTransparent = ((headerValue is < 0 or > 1) ? 1 : headerValue);
		headerValue = Numeric(13);
		PanelTextColour = ((header[13] == "" || !Gf.ValidateColour(headerValue)) ? Gf.DefaultForeColour : Color.FromArgb(Convert.ToInt32(headerValue)));
		headerValue = Numeric(14);
		PanelTextColourAsRegion1 = ((headerValue is < 0 or > 1) ? 1 : headerValue);
		headerValue = Numeric(15);
		headerValue = ((headerValue < 0) ? 31 : headerValue);
		ShowDataDisplayMode = DataUtil.GetBitValue(headerValue, 1);
		ShowDataDisplaySlides = DataUtil.GetBitValue(headerValue, 2);
		ShowDataDisplaySongs = DataUtil.GetBitValue(headerValue, 3);
		ShowDataDisplayTitle = DataUtil.GetBitValue(headerValue, 4);
		ShowDataDisplayCopyright = DataUtil.GetBitValue(headerValue, 5);
		ShowDataDisplayPrevNext = DataUtil.GetBitValue(headerValue, 6);
		headerValue = Numeric(16);
		headerValue = ((headerValue is < 6 or > 20) ? 8 : headerValue);
		BottomBorderFactor = (double)headerValue / 100.0;
		ShowDataDisplayFontName = header[17];
		if (ShowDataDisplayFontName == "")
		{
			ShowDataDisplayFontName = "Microsoft Sans Serif";
		}
		headerValue = Numeric(18);
		headerValue = ((headerValue >= 0) ? headerValue : 0);
		ShowDataDisplayFontBold = DataUtil.GetBitValue(headerValue, 1);
		ShowDataDisplayFontItalic = DataUtil.GetBitValue(headerValue, 2);
		ShowDataDisplayFontUnderline = DataUtil.GetBitValue(headerValue, 3);
		ShowDataDisplayFontShadow = DataUtil.GetBitValue(headerValue, 4);
		ShowDataDisplayFontOutline = DataUtil.GetBitValue(headerValue, 5);
		headerValue = Numeric(19);
		ShowDataDisplayIndicatorsFontSize = ((headerValue is < 8 or > 20) ? 8 : headerValue);
		headerValue = Numeric(21);
		ShowSongHeadings = ((headerValue is < 0 or > 3) ? 1 : headerValue);
		headerValue = Numeric(22);
		headerValue = ((headerValue < 0) ? 2 : headerValue);
		UseShadowFont = DataUtil.GetBitValue(headerValue, 2);
		ShowNotations = DataUtil.GetBitValue(headerValue, 3);
		ShowCapoZero = DataUtil.GetBitValue(headerValue, 4);
		ShowInterlace = DataUtil.GetBitValue(headerValue, 5);
		UseOutlineFont = DataUtil.GetBitValue(headerValue, 6);
		headerValue = Numeric(23);
		ShowSongHeadingsAlign = ((headerValue is not (< 0 or > 4)) ? headerValue : 0);
		headerValue = Numeric(25);
		ShowLyrics = ((headerValue is < 0 or > 2) ? 2 : headerValue);
		headerValue = Numeric(26);
		ShowScreenColour[0] = ((header[26] == "" || !Gf.ValidateColour(headerValue)) ? Gf.DefaultBackColour : Color.FromArgb(Convert.ToInt32(headerValue)));
		headerValue = Numeric(27);
		ShowScreenColour[1] = ((header[27] == "" || !Gf.ValidateColour(headerValue)) ? ShowScreenColour[0] : Color.FromArgb(Convert.ToInt32(headerValue)));
		headerValue = Numeric(28);
		ShowScreenStyle = ((!(headerValue < 0 || headerValue > Patterns.MaxStyleIndex)) ? headerValue : 0);
		headerValue = Numeric(29);
		ShowFontColour[0] = ((header[29] == "" || !Gf.ValidateColour(headerValue)) ? Gf.DefaultForeColour : Color.FromArgb(Convert.ToInt32(headerValue)));
		headerValue = Numeric(30);
		ShowFontColour[1] = ((header[30] == "" || !Gf.ValidateColour(headerValue)) ? Gf.DefaultForeColour : Color.FromArgb(Convert.ToInt32(headerValue)));
		headerValue = Numeric(31);
		Gf.Folders[0].FontAlign[0] = ((headerValue is < 0 or > 3) ? 2 : headerValue);
		headerValue = Numeric(32);
		Gf.Folders[0].FontAlign[1] = ((headerValue is < 0 or > 3) ? 2 : headerValue);
		headerValue = Numeric(50);
		MediaOption = ((headerValue is not (< 0 or > 3)) ? headerValue : 0);
		MediaLocation = header[51];
		headerValue = Numeric(52);
		MediaVolume = ((headerValue is < 0 or > 100) ? 50 : headerValue);
		headerValue = Numeric(53);
		MediaBalance = ((header[53] != "" && headerValue is not (< -100 or > 100)) ? headerValue : 0); // (a missing number reads as -1)
		headerValue = Numeric(54);
		MediaMute = DataUtil.GetBitValue(headerValue, 1);
		MediaRepeat = DataUtil.GetBitValue(headerValue, 2);
		MediaWidescreen = DataUtil.GetBitValue(headerValue, 3);
		headerValue = Numeric(55);
		MediaCaptureDeviceNumber = ((headerValue is < 1 or > 5) ? 1 : headerValue);
		MediaOutputMonitorName = header[56];
		BackgroundPicture = ProductStorage.ResolveLegacyBackground(header[61], Gf.Paths.Root);
		headerValue = Numeric(62);
		BackgroundMode = (ImageMode)((headerValue is < 0 or > 2) ? 2 : headerValue);
		headerValue = Numeric(63);
		ShowVerticalAlign = ((headerValue is < 0 or > 2) ? 1 : headerValue);
		headerValue = Numeric(64);
		Gf.Folders[0].LeftMargin = ((headerValue is < 0 or > 40) ? 2 : headerValue);
		headerValue = Numeric(65);
		Gf.Folders[0].RightMargin = ((headerValue is < 0 or > 40) ? 2 : headerValue);
		headerValue = Numeric(66);
		Gf.Folders[0].BottomMargin = ((headerValue is not (< 0 or > 100)) ? headerValue : 0);
		ShowItemTransition = Gf.GlobalImageCanvas.GetTransitionType(header[72]);
		ShowSlideTransition = Gf.GlobalImageCanvas.GetTransitionType(header[73]);
	}

	public void AppendTo(StringBuilder builder)
	{
		int mediaFlags = MediaMute + MediaRepeat * 2 + MediaWidescreen * 4;
		builder.AppendFormat("{0}={1}>", 11, Convert.ToString(PanelBackColour.ToArgb()));
		builder.AppendFormat("{0}={1}>", 12, PanelBackColourTransparent);
		builder.AppendFormat("{0}={1}>", 13, Convert.ToString(PanelTextColour.ToArgb()));
		builder.AppendFormat("{0}={1}>", 14, PanelTextColourAsRegion1);
		builder.AppendFormat("{0}={1}>", 15, ShowDataDisplayMode + ShowDataDisplaySlides * 2 + ShowDataDisplaySongs * 4 + ShowDataDisplayTitle * 8 + ShowDataDisplayCopyright * 16 + ShowDataDisplayPrevNext * 32);
		builder.AppendFormat("{0}={1}>", 16, Convert.ToString((int)(BottomBorderFactor * 100.0)));
		builder.AppendFormat("{0}={1}>", 17, ShowDataDisplayFontName);
		builder.AppendFormat("{0}={1}>", 18, ShowDataDisplayFontBold + ShowDataDisplayFontItalic * 2 + ShowDataDisplayFontUnderline * 4 + ShowDataDisplayFontShadow * 8 + ShowDataDisplayFontOutline * 16);
		builder.AppendFormat("{0}={1}>", 19, ShowDataDisplayIndicatorsFontSize);
		builder.AppendFormat("{0}={1}>", 21, ShowSongHeadings);
		builder.AppendFormat("{0}={1}>", 23, ShowSongHeadingsAlign);
		builder.AppendFormat("{0}={1}>", 22, UseShadowFont * 2 + ShowNotations * 4 + ShowCapoZero * 8 + ShowInterlace * 16 + UseOutlineFont * 32);
		builder.AppendFormat("{0}={1}>", 25, ShowLyrics);
		builder.AppendFormat("{0}={1}>", 26, Convert.ToString(ShowScreenColour[0].ToArgb()));
		builder.AppendFormat("{0}={1}>", 27, Convert.ToString(ShowScreenColour[1].ToArgb()));
		builder.AppendFormat("{0}={1}>", 28, ShowScreenStyle.ToString());
		builder.AppendFormat("{0}={1}>", 29, Convert.ToString(ShowFontColour[0].ToArgb()));
		builder.AppendFormat("{0}={1}>", 30, Convert.ToString(ShowFontColour[1].ToArgb()));
		builder.AppendFormat("{0}={1}>", 31, Gf.Folders[0].FontAlign[0]);
		builder.AppendFormat("{0}={1}>", 32, Gf.Folders[0].FontAlign[1]);
		builder.AppendFormat("{0}={1}>", 50, MediaOption);
		builder.AppendFormat("{0}={1}>", 51, MediaLocation);
		builder.AppendFormat("{0}={1}>", 52, MediaVolume);
		builder.AppendFormat("{0}={1}>", 53, MediaBalance);
		builder.AppendFormat("{0}={1}>", 54, mediaFlags.ToString());
		builder.AppendFormat("{0}={1}>", 55, MediaCaptureDeviceNumber.ToString());
		builder.AppendFormat("{0}={1}>", 56, MediaOutputMonitorName);
		builder.AppendFormat("{0}={1}>", 61, BackgroundPicture);
		builder.AppendFormat("{0}={1}>", 62, Convert.ToString((int)BackgroundMode));
		builder.AppendFormat("{0}={1}>", 63, ShowVerticalAlign);
		builder.AppendFormat("{0}={1}>", 64, Gf.Folders[0].LeftMargin);
		builder.AppendFormat("{0}={1}>", 65, Gf.Folders[0].RightMargin);
		builder.AppendFormat("{0}={1}>", 66, Gf.Folders[0].BottomMargin);
		builder.AppendFormat("{0}={1}>", 72, Gf.GlobalImageCanvas.GetTransitionText(ShowItemTransition));
		builder.AppendFormat("{0}={1}>", 73, Gf.GlobalImageCanvas.GetTransitionText(ShowSlideTransition));
	}
}
