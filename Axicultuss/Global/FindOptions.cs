using System;
using Axicultus.Util;

namespace Axicultus;

/// <summary>
/// The find window's options (Gf.Find): where to look and which dates, kept in the settings' "options" section
/// ("FindItemInTitle", ...). MediaOnly is not saved.
/// </summary>
internal sealed class FindOptions
{
	public bool InTitle = true;
	public bool InContents = true;
	public bool InSongNumber = true;
	public bool InBookRef = true;
	public bool InUserRef = true;
	public bool InLicAdmin;
	public bool InWriter;
	public bool InCopyright;
	public bool MediaOnly;
	public bool UseDates;
	public DateTime DateFrom;
	public DateTime DateTo;

	public void Load()
	{
		InTitle = Flag("FindItemInTitle", 1);
		InContents = Flag("FindItemInContents", 1);
		InSongNumber = Flag("FindItemInSongNumber", 1);
		InBookRef = Flag("FindItemInBookRef", 1);
		InUserRef = Flag("FindItemInUserRef", 1);
		InLicAdmin = Flag("FindItemInLicAdmin", 1);
		InWriter = Flag("FindItemInWriter", 1);
		InCopyright = Flag("FindItemInCopyright", 1);
		UseDates = Flag("FindItemUseDates", 0);
		// Saved as yyyy-MM-dd; older versions saved DateTime.ToString() of the regional format (Korean or English).
		DateFrom = DataUtil.TryParseStoredDate(RegUtil.GetRegValue("options", "FindItemDateFrom", ""), out DateTime dateFrom)
			? dateFrom.Date
			: DateTime.Today.Subtract(TimeSpan.FromDays(91.0));
		DateTo = DataUtil.TryParseStoredDate(RegUtil.GetRegValue("options", "FindItemDateTo", ""), out DateTime dateTo)
			? dateTo.Date
			: DateTime.Today;
	}

	private static bool Flag(string key, int fallback) => DataUtil.ObjToInt(RegUtil.GetRegValue("options", key, fallback)) > 0;

	public void Save()
	{
		RegUtil.SaveRegValue("options", "FindItemInTitle", InTitle ? 1 : 0);
		RegUtil.SaveRegValue("options", "FindItemInContents", InContents ? 1 : 0);
		RegUtil.SaveRegValue("options", "FindItemInSongNumber", InSongNumber ? 1 : 0);
		RegUtil.SaveRegValue("options", "FindItemInBookRef", InBookRef ? 1 : 0);
		RegUtil.SaveRegValue("options", "FindItemInUserRef", InUserRef ? 1 : 0);
		RegUtil.SaveRegValue("options", "FindItemInLicAdmin", InLicAdmin ? 1 : 0);
		RegUtil.SaveRegValue("options", "FindItemInWriter", InWriter ? 1 : 0);
		RegUtil.SaveRegValue("options", "FindItemInCopyright", InCopyright ? 1 : 0);
		RegUtil.SaveRegValue("options", "FindItemUseDates", UseDates ? 1 : 0);
		RegUtil.SaveRegValue("options", "FindItemDateFrom", DataUtil.ToStoredDate(DateFrom));
		RegUtil.SaveRegValue("options", "FindItemDateTo", DataUtil.ToStoredDate(DateTo));
	}
}
