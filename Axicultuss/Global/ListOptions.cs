using Axicultus.Module;
using Axicultus.Util;

namespace Axicultus;

/// <summary>
/// How the source lists show and how much they take (Gf.Lists), as the options window, the main menu and the
/// praise book window set it. Kept in the settings' "options" section under the keys the app has always used.
/// </summary>
internal sealed class ListOptions
{
	// Songs are listed and printed with their song numbers.
	public bool UseSongNumbers;
	// Chord lines in a praise book document are spaced for the printer, not the screen.
	public bool PrinterSpaces;

	// The most verses one Bible selection takes (1-1000), and one typed reference (1-500).
	public int BibleMaxVerses = 500;
	public int BibleMaxAdhocVerses = 200;

	// The most PowerPoint files a list may hold before the operator is warned (0-100).
	public int PowerpointMaxFiles = 20;
	// 0: the PowerPoint tab lists file names; 1: it shows first-slide pictures.
	public int PowerpointListingStyle;
	public PowerPointSortOrder PowerpointSortOrder = PowerPointSortOrder.HymnNumber;

	/// <summary>
	/// Reads the saved values; one missing or out of range gets its default or the nearest allowed value, as before.
	/// A value below the options window's range is read as the default too:
	/// the window could not show it and threw an error on opening.
	/// </summary>
	public void Load()
	{
		UseSongNumbers = DataUtil.ObjToInt(RegUtil.GetRegValue("options", "UseSongNumbers", 0)) > 0;
		PrinterSpaces = DataUtil.ObjToInt(RegUtil.GetRegValue("options", "PrinterSpaces", 0)) > 0;
		BibleMaxVerses = DataUtil.ObjToInt(RegUtil.GetRegValue("options", "BibleMaxSelectVerses", 500));
		if (BibleMaxVerses > 1000)
		{
			BibleMaxVerses = 1000;
		}
		else if (BibleMaxVerses < 1)
		{
			BibleMaxVerses = 500;
		}
		BibleMaxAdhocVerses = DataUtil.ObjToInt(RegUtil.GetRegValue("options", "BibleMaxAdhocVersesSelection", 200));
		if (BibleMaxAdhocVerses is > 500 or < 1)
		{
			BibleMaxAdhocVerses = 200;
		}
		PowerpointMaxFiles = DataUtil.ObjToInt(RegUtil.GetRegValue("options", "PowerpointMaxFiles", 20));
		if (PowerpointMaxFiles > 100)
		{
			PowerpointMaxFiles = 100;
		}
		else if (PowerpointMaxFiles < 0)
		{
			PowerpointMaxFiles = 20;
		}
		PowerpointListingStyle = DataUtil.ObjToInt(RegUtil.GetRegValue("options", "ExternalListing", 0));
		if (PowerpointListingStyle is < 0 or > 1)
		{
			PowerpointListingStyle = 0;
		}
		PowerpointSortOrder = DataUtil.ObjToInt(RegUtil.GetRegValue("options", "PowerPointSortByTitle", 0)) == 1
			? PowerPointSortOrder.Title : PowerPointSortOrder.HymnNumber;
	}

	public void Save()
	{
		RegUtil.SaveRegValue("options", "PrinterSpaces", PrinterSpaces ? 1 : 0);
		RegUtil.SaveRegValue("options", "UseSongNumbers", UseSongNumbers ? 1 : 0);
		RegUtil.SaveRegValue("options", "BibleMaxSelectVerses", BibleMaxVerses);
		RegUtil.SaveRegValue("options", "BibleMaxAdhocVersesSelection", BibleMaxAdhocVerses);
		RegUtil.SaveRegValue("options", "BibleShowVerses", 1);
		RegUtil.SaveRegValue("options", "PowerpointMaxFiles", PowerpointMaxFiles);
		RegUtil.SaveRegValue("options", "ExternalListing", PowerpointListingStyle);
		RegUtil.SaveRegValue("options", "PowerPointSortByTitle", PowerpointSortOrder == PowerPointSortOrder.Title ? 1 : 0);
	}
}
