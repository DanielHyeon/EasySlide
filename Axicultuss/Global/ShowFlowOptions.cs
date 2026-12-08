using Axicultus.Module;
using Axicultus.Util;

namespace Axicultus;

/// <summary>
/// How a show moves on (Gf.Flow), as the options window and the main menu set it: going past an item's last slide to
/// the next item, rotating slides on their own, and the gap item shown between items. Kept in the settings'
/// "options" section under the keys the app has always used.
/// </summary>
internal sealed class ShowFlowOptions
{
	// Moving on from an item's last slide goes to the next item.
	public bool AdvanceNextItem;

	public bool AutoRotateOn = true;
	// 1-3, the main menu's rotate styles.
	public int AutoRotateStyle = 3;
	public int RotateGap;

	public string GapItemLogoFile = "";
	public bool GapItemUseFade = true;

	private GapType gapItemOption = GapType.None;
	// The gap item the G key turned off, so G turns it back on; cleared when the gap item is set.
	private GapType toggledOffGapItem = GapType.None;

	public GapType GapItemOption
	{
		get => gapItemOption;
		set
		{
			gapItemOption = value;
			toggledOffGapItem = GapType.None;
		}
	}

	/// <summary>The G key: turns the gap item off, or back on to the one it turned off.</summary>
	public void ToggleGapItem() => (gapItemOption, toggledOffGapItem) = gapItemOption == GapType.None
		? (toggledOffGapItem, GapType.None)
		: (GapType.None, gapItemOption);

	public void Load()
	{
		// The old check used "&", which could never be true, so an out-of-range stored value was never repaired.
		RotateGap = MonitorRegistrySettings.ReadRotateGap(RegUtil.Settings);
		AdvanceNextItem = DataUtil.ObjToInt(RegUtil.GetRegValue("options", "AdvanceNextItem", 0)) > 0;
		GapItemOption = MonitorRegistrySettings.ReadGapItemOption(RegUtil.Settings);
		GapItemLogoFile = RegUtil.GetRegValue("options", "GapItemLogoFile", "");
		GapItemUseFade = DataUtil.ObjToInt(RegUtil.GetRegValue("options", "GapItemUseFade", 1)) > 0;
		AutoRotateOn = DataUtil.ObjToInt(RegUtil.GetRegValue("options", "AutoRotateOn", 1)) > 0;
		AutoRotateStyle = DataUtil.ObjToInt(RegUtil.GetRegValue("options", "AutoRotateStyle", 3));
		if (AutoRotateStyle is < 1 or > 3)
		{
			AutoRotateStyle = 3;
		}
	}

	public void Save()
	{
		RegUtil.SaveRegValue("options", "RotateGap", RotateGap);
		RegUtil.SaveRegValue("options", "AdvanceNextItem", AdvanceNextItem ? 1 : 0);
		RegUtil.SaveRegValue("options", "GapItemOption", (int)GapItemOption);
		RegUtil.SaveRegValue("options", "GapItemLogoFile", GapItemLogoFile);
		RegUtil.SaveRegValue("options", "GapItemUseFade", GapItemUseFade ? 1 : 0);
		RegUtil.SaveRegValue("options", "AutoRotateOn", AutoRotateOn ? 1 : 0);
		RegUtil.SaveRegValue("options", "AutoRotateStyle", AutoRotateStyle);
	}
}
