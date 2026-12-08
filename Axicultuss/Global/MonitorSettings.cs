using Axicultus.Util;

namespace Axicultus;

/// <summary>
/// Where the output (congregation) screen and the lyrics monitor go (Gf.Monitors), as the options window sets them;
/// DisplayInfo resolves them against the displays present. Kept in the settings' "options" and "monitors" sections
/// under the keys the app has always used.
/// </summary>
internal sealed class MonitorSettings
{
	// The output screen: a display by name (MonitorLayout.Auto: the secondary one), or the custom area when
	// OutputOption is 1.
	public string OutputName = MonitorLayout.Auto;
	public bool OutputUseSecondary = true;
	public int OutputOption;
	public int OutputCustomLeft;
	public int OutputCustomTop;
	public int OutputCustomWidth = 1;
	public bool OutputCustomAsSingle;

	// The lyrics monitor: a display by name ("None": no lyrics monitor), or the custom area when LyricsOption is 1.
	public string LyricsName = "None";
	public bool LyricsUseSecondary = true;
	public int LyricsOption;
	public int LyricsCustomLeft;
	public int LyricsCustomTop;
	public int LyricsCustomWidth = 1;

	// Both screens are laid out 16:9 rather than 4:3.
	public bool Wide;

	// The screen saver is kept off while a show runs.
	public bool DisableScreenSaver = true;

	/// <summary>Reads the saved values; one missing or out of range gets its default.</summary>
	public void Load()
	{
		OutputName = RegUtil.GetRegValue("options", "OutputmonitorName", MonitorLayout.Auto);
		LyricsName = RegUtil.GetRegValue("options", "LyricsMonitorName", "None");
		MonitorRegistrySettings.MigrateLegacyDualMonitorValues(RegUtil.Settings);
		OutputUseSecondary = MonitorRegistrySettings.ReadDualMonitorValue(RegUtil.Settings, RegUtil.Reg_DMAlwaysUse, 1) > 0;
		Wide = DataUtil.ObjToInt(RegUtil.GetRegValue("monitors", "IsMonitorWide", 0)) > 0;
		// 0: a display picked from the list, 1: the custom area.
		OutputOption = MonitorRegistrySettings.ReadDualMonitorValue(RegUtil.Settings, RegUtil.Reg_DMOption, 0);
		if ((OutputOption < 0) | (OutputOption > 1))
		{
			OutputOption = 0;
		}
		OutputCustomLeft = MonitorRegistrySettings.ReadDualMonitorValue(RegUtil.Settings, RegUtil.Reg_DMOptionCusLeft, 0);
		if ((OutputCustomLeft < -9999) | (OutputCustomLeft > 9999))
		{
			OutputCustomLeft = 0;
		}
		OutputCustomTop = MonitorRegistrySettings.ReadDualMonitorValue(RegUtil.Settings, RegUtil.Reg_DMOptionCusTop, 0);
		if ((OutputCustomTop < -9999) | (OutputCustomTop > 9999))
		{
			OutputCustomTop = 0;
		}
		OutputCustomWidth = MonitorRegistrySettings.ReadDualMonitorValue(RegUtil.Settings, RegUtil.Reg_DMOptionCusWidth, 1);
		if ((OutputCustomWidth < 1) | (OutputCustomWidth > 9999))
		{
			OutputCustomWidth = 100;
		}
		OutputCustomAsSingle = DataUtil.ObjToInt(RegUtil.GetRegValue("monitors", "DualMonitorOptionCustomAsSingle", 0)) > 0;
		LyricsUseSecondary = DataUtil.ObjToInt(RegUtil.GetRegValue("monitors", "AlwaysTrySecondaryLyricsMonitor", 1)) > 0;
		LyricsOption = DataUtil.ObjToInt(RegUtil.GetRegValue("monitors", "LyricsMonitorOption", 0));
		if ((LyricsOption < 0) | (LyricsOption > 1))
		{
			LyricsOption = 0;
		}
		LyricsCustomLeft = DataUtil.ObjToInt(RegUtil.GetRegValue("monitors", "LyricsMonitorOptionCustomLeft", 0));
		if ((LyricsCustomLeft < -9999) | (LyricsCustomLeft > 9999))
		{
			LyricsCustomLeft = 0;
		}
		LyricsCustomTop = DataUtil.ObjToInt(RegUtil.GetRegValue("monitors", "LyricsMonitorOptionCustomTop", 0));
		if ((LyricsCustomTop < -9999) | (LyricsCustomTop > 9999))
		{
			LyricsCustomTop = 0;
		}
		LyricsCustomWidth = DataUtil.ObjToInt(RegUtil.GetRegValue("monitors", "LyricsMonitorOptionCustomWidth", 1));
		if ((LyricsCustomWidth < 1) | (LyricsCustomWidth > 9999))
		{
			LyricsCustomWidth = 100;
		}
		DisableScreenSaver = DataUtil.ObjToInt(RegUtil.GetRegValue("monitors", "DisableSreenSaver", 1)) > 0;
	}

	public void Save()
	{
		RegUtil.SaveRegValue("options", "OutputmonitorName", OutputName);
		RegUtil.SaveRegValue("options", "LyricsMonitorName", LyricsName);
		RegUtil.SaveRegValue("monitors", "AlwaysTryDualMonitor", OutputUseSecondary ? 1 : 0);
		RegUtil.SaveRegValue("monitors", "IsMonitorWide", Wide ? 1 : 0);
		RegUtil.SaveRegValue("monitors", "DualMonitorOption", OutputOption);
		RegUtil.SaveRegValue("monitors", "DualMonitorOptionCustomLeft", OutputCustomLeft);
		RegUtil.SaveRegValue("monitors", "DualMonitorOptionCustomTop", OutputCustomTop);
		RegUtil.SaveRegValue("monitors", "DualMonitorOptionCustomWidth", OutputCustomWidth);
		RegUtil.SaveRegValue("monitors", "DualMonitorOptionCustomAsSingle", OutputCustomAsSingle ? 1 : 0);
		RegUtil.SaveRegValue("monitors", "AlwaysTrySecondaryLyricsMonitor", LyricsUseSecondary ? 1 : 0);
		RegUtil.SaveRegValue("monitors", "LyricsMonitorOption", LyricsOption);
		RegUtil.SaveRegValue("monitors", "LyricsMonitorOptionCustomLeft", LyricsCustomLeft);
		RegUtil.SaveRegValue("monitors", "LyricsMonitorOptionCustomTop", LyricsCustomTop);
		RegUtil.SaveRegValue("monitors", "LyricsMonitorOptionCustomWidth", LyricsCustomWidth);
		RegUtil.SaveRegValue("monitors", "DisableSreenSaver", DisableScreenSaver ? 1 : 0);
	}
}
