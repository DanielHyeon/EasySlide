using Axicultus.Util;

namespace Axicultus;

/// <summary>
/// How the output screen shows media (Gf.MediaOutput), as the options window sets it: the video size and place, the
/// live camera, and which items leave the operator's panel uncovered on a two-monitor setup. Kept in the settings'
/// "options" and "monitors" sections under the keys the app has always used.
/// </summary>
internal sealed class MediaOutputOptions
{
	// Percent of the output screen a video fills (25-100), and where it sits (0 top, 1 middle, 2 bottom).
	public int VideoSize = 100;
	public int VideoVAlign = 1;

	// The live camera: the capture device (1-5) and how it plays.
	public int CamNumber = 1;
	public int CamVolume = 50;
	public int CamBalance;
	public bool CamMute;
	public bool CamWidescreen;

	// With two monitors, the show window leaves the operator's panel uncovered for these items.
	public bool NoPowerpointPanelOverlay;
	public bool NoMediaPanelOverlay;
	public bool NoCamPanelOverlay;

	/// <summary>Reads the saved values; one missing or out of range gets its default.</summary>
	public void Load()
	{
		NoPowerpointPanelOverlay = DataUtil.ObjToInt(RegUtil.GetRegValue("options", "NoPowerpointPanelOverlay", 0)) > 0;
		NoMediaPanelOverlay = DataUtil.ObjToInt(RegUtil.GetRegValue("options", "NoMediaPanelOverlay", 0)) > 0;
		VideoSize = DataUtil.ObjToInt(RegUtil.GetRegValue("monitors", "VideoSize", 100));
		if ((VideoSize < 25) | (VideoSize > 100))
		{
			VideoSize = 100;
		}
		VideoVAlign = DataUtil.ObjToInt(RegUtil.GetRegValue("monitors", "VideoVAlign", 1));
		if ((VideoVAlign < 0) | (VideoVAlign > 2))
		{
			VideoVAlign = 1;
		}
		CamNumber = DataUtil.ObjToInt(RegUtil.GetRegValue("monitors", "LiveCamNumber", 1));
		if ((CamNumber < 1) | (CamNumber > 5))
		{
			CamNumber = 1;
		}
		CamVolume = DataUtil.ObjToInt(RegUtil.GetRegValue("monitors", "LiveCamVolume", 50));
		if ((CamVolume < 0) | (CamVolume > 100))
		{
			CamVolume = 50;
		}
		CamBalance = DataUtil.ObjToInt(RegUtil.GetRegValue("monitors", "LiveCamBalance", 0));
		if ((CamBalance < -100) | (CamBalance > 100))
		{
			CamBalance = 0;
		}
		CamWidescreen = DataUtil.ObjToInt(RegUtil.GetRegValue("monitors", "LiveCamWidescreen", 0)) > 0;
		CamMute = DataUtil.ObjToInt(RegUtil.GetRegValue("monitors", "LiveCamMute", 0)) > 0;
		NoCamPanelOverlay = DataUtil.ObjToInt(RegUtil.GetRegValue("monitors", "LiveCamNoPanelOverlay", 0)) > 0;
	}

	public void Save()
	{
		RegUtil.SaveRegValue("options", "NoPowerpointPanelOverlay", NoPowerpointPanelOverlay ? 1 : 0);
		RegUtil.SaveRegValue("options", "NoMediaPanelOverlay", NoMediaPanelOverlay ? 1 : 0);
		RegUtil.SaveRegValue("monitors", "VideoSize", VideoSize);
		RegUtil.SaveRegValue("monitors", "VideoVAlign", VideoVAlign);
		RegUtil.SaveRegValue("monitors", "LiveCamNumber", CamNumber);
		RegUtil.SaveRegValue("monitors", "LiveCamVolume", CamVolume);
		RegUtil.SaveRegValue("monitors", "LiveCamBalance", CamBalance);
		RegUtil.SaveRegValue("monitors", "LiveCamWidescreen", CamWidescreen ? 1 : 0);
		RegUtil.SaveRegValue("monitors", "LiveCamNoPanelOverlay", NoCamPanelOverlay ? 1 : 0);
		RegUtil.SaveRegValue("monitors", "LiveCamMute", CamMute ? 1 : 0);
	}
}
