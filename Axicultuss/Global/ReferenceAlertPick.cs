using Axicultus.Util;

namespace Axicultus;

/// <summary>
/// What the reference alert shows (Gf.ReferencePick), as the options window sets it: Source picks the item's text
/// (1 title, 2 song number, 3 book reference, 4 user reference, 0 none); with UsePick, only the part from PickName
/// to the next Separator character is kept. Kept in the settings' "options" section under the keys the app has
/// always used.
/// </summary>
internal sealed class ReferenceAlertPick
{
	public int Source;
	public bool UsePick;
	public bool BlankIfNotFound;
	public string PickName = "";
	public string Substitute = "";
	public string Separator = ",";

	public void Load()
	{
		UsePick = DataUtil.ObjToInt(RegUtil.GetRegValue("options", "ReferenceAlertUsePick", 0)) > 0;
		BlankIfNotFound = DataUtil.ObjToInt(RegUtil.GetRegValue("options", "ReferenceAlertBlankIfPickNotFound", 0)) > 0;
		Source = DataUtil.ObjToInt(RegUtil.GetRegValue("options", "ReferenceAlertSource", 0));
		PickName = RegUtil.GetRegValue("options", "ReferenceAlertPickName", "");
		Substitute = RegUtil.GetRegValue("options", "ReferenceAlertPickSubstitute", "");
		Separator = RegUtil.GetRegValue("options", "ReferenceAlertPickSeparator", ",");
	}

	public void Save()
	{
		RegUtil.SaveRegValue("options", "ReferenceAlertUsePick", UsePick ? 1 : 0);
		RegUtil.SaveRegValue("options", "ReferenceAlertBlankIfPickNotFound", BlankIfNotFound ? 1 : 0);
		RegUtil.SaveRegValue("options", "ReferenceAlertSource", Source);
		RegUtil.SaveRegValue("options", "ReferenceAlertPickName", PickName);
		RegUtil.SaveRegValue("options", "ReferenceAlertPickSubstitute", Substitute);
		RegUtil.SaveRegValue("options", "ReferenceAlertPickSeparator", Separator);
	}

	/// <summary>
	/// The part of the reference text the alert shows: from PickName (written as Substitute when one is given) up to
	/// the next Separator character; the text unchanged when picking is off, and blank when PickName is not in it and
	/// BlankIfNotFound is on.
	/// </summary>
	public string Apply(string referenceText)
	{
		if (!UsePick || referenceText == "" || PickName == "")
		{
			return referenceText;
		}
		int pickNameStart = referenceText.IndexOf(PickName);
		if (pickNameStart < 0)
		{
			return BlankIfNotFound ? "" : referenceText;
		}
		int pickNameEnd = pickNameStart + PickName.Length;
		if (referenceText.Length == pickNameEnd)
		{
			return Substitute;
		}
		int partEnd = Separator != "" ? referenceText.IndexOfAny(Separator.ToCharArray(), pickNameEnd) : -1;
		if (partEnd < 0)
		{
			partEnd = referenceText.Length;
		}
		return ((Substitute == "") ? PickName : Substitute) + DataUtil.Mid(referenceText, pickNameEnd, partEnd - pickNameEnd);
	}
}
