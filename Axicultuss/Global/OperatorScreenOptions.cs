using System.Drawing;
using Axicultus.Util;

namespace Axicultus;

/// <summary>
/// How the operator's main window looks (Gf.OperatorScreen), as the options window sets it: the preview area, the
/// colours of the focused lyrics box and of the selected slide, the modern look, and which optional tabs and boxes
/// show. Kept in the settings' "options" section under the keys the app has always used.
/// </summary>
internal sealed class OperatorScreenOptions
{
	private static readonly Color DefaultSlideTextColour = Color.Red;
	private static readonly Color DefaultSlideBackColour = Color.Yellow;

	public int PreviewFontSize = 8;
	public bool PreviewShowNotations = true;
	// The preview's lyrics box has a border line between screens.
	public bool PreviewLineBetweenScreens = true;

	// The lyrics box with the focus takes FocusedTextRegionColour as its background.
	public bool UseFocusedTextRegionColour = true;
	public Color FocusedTextRegionColour = Color.FromArgb(-2097921);
	public Color TextRegionSlideTextColour = DefaultSlideTextColour;
	public Color TextRegionSlideBackColour = DefaultSlideBackColour;

	// Missing value or a settings read failure = modern look; 0, or a value that is not a positive number = previous look.
	public bool UseModernMainUi = true;

	public bool UsePowerpointTab;
	public bool UseMediaTab;
	public bool ShowLyricsMonitorAlertBox;

	// Compare ARGB values: colours read from the settings are not named colours, so Color equality with Color.Red
	// would always be false.
	public bool SlideColoursAreDefault =>
		TextRegionSlideTextColour.ToArgb() == DefaultSlideTextColour.ToArgb()
		&& TextRegionSlideBackColour.ToArgb() == DefaultSlideBackColour.ToArgb();

	/// <summary>Reads the saved values; one missing or out of range gets its default.</summary>
	public void Load()
	{
		UsePowerpointTab = DataUtil.ObjToInt(RegUtil.GetRegValue("options", "UsePowerpointTab", 0)) > 0;
		UseMediaTab = DataUtil.ObjToInt(RegUtil.GetRegValue("options", "UseMediaTab", 0)) > 0;
		ShowLyricsMonitorAlertBox = DataUtil.ObjToInt(RegUtil.GetRegValue("options", "ShowLyricsMonitorAlertBox", 0)) > 0;
		PreviewFontSize = DataUtil.ObjToInt(RegUtil.GetRegValue("options", "PreviewAreaFontSize", 8));
		if ((PreviewFontSize < 8) | (PreviewFontSize > 20))
		{
			PreviewFontSize = 8;
		}
		PreviewShowNotations = DataUtil.ObjToInt(RegUtil.GetRegValue("options", "PreviewAreaShowNotations", 0)) > 0;
		PreviewLineBetweenScreens = DataUtil.ObjToInt(RegUtil.GetRegValue("options", "PreviewAreaLineBetweenScreens", 0)) > 0;
		UseFocusedTextRegionColour = DataUtil.ObjToInt(RegUtil.GetRegValue("options", "UseFocusedBackColour", 1)) > 0;
		FocusedTextRegionColour = Color.FromArgb(DataUtil.ObjToInt(RegUtil.GetRegValue("options", "FocusedBackColour", FocusedTextRegionColour.ToArgb())));
		TextRegionSlideTextColour = Color.FromArgb(DataUtil.ObjToInt(RegUtil.GetRegValue("options", "SelectedSlideTextColour", TextRegionSlideTextColour.ToArgb())));
		TextRegionSlideBackColour = Color.FromArgb(DataUtil.ObjToInt(RegUtil.GetRegValue("options", "SelectedSlideBackColour", TextRegionSlideBackColour.ToArgb())));
		UseModernMainUi = RegUtil.GetRegValue("options", RegUtil.Reg_ModernMainUi, 1) > 0;
	}

	// UseModernMainUi is only read: no window changes it.
	public void Save()
	{
		RegUtil.SaveRegValue("options", "UsePowerpointTab", UsePowerpointTab ? 1 : 0);
		RegUtil.SaveRegValue("options", "UseMediaTab", UseMediaTab ? 1 : 0);
		RegUtil.SaveRegValue("options", "ShowLyricsMonitorAlertBox", ShowLyricsMonitorAlertBox ? 1 : 0);
		RegUtil.SaveRegValue("options", "PreviewAreaShowNotations", PreviewShowNotations ? 1 : 0);
		RegUtil.SaveRegValue("options", "PreviewAreaLineBetweenScreens", PreviewLineBetweenScreens ? 1 : 0);
		RegUtil.SaveRegValue("options", "PreviewAreaFontSize", PreviewFontSize);
		RegUtil.SaveRegValue("options", "FocusedBackColour", FocusedTextRegionColour.ToArgb());
		RegUtil.SaveRegValue("options", "SelectedSlideTextColour", TextRegionSlideTextColour.ToArgb());
		RegUtil.SaveRegValue("options", "SelectedSlideBackColour", TextRegionSlideBackColour.ToArgb());
		RegUtil.SaveRegValue("options", "UseFocusedBackColour", UseFocusedTextRegionColour ? 1 : 0);
	}
}
