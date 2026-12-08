using System.Drawing;
using Axicultus.Util;

namespace Axicultus;

/// <summary>
/// The lyrics monitor's look (Gf.LyricsMonitor), kept in the settings under "LyricsMonitor..." keys of the "monitors"
/// and "options" sections.
/// </summary>
internal sealed class LyricsMonitorStyle
{
	public Color TextColour = Gf.BlackScreenColour;
	public Color HighlightColour = Color.Red;
	public Color BackColour = Color.White;
	public bool ShowNotations = true;
	public int FontSize = 20;
	public int NotationsFontSize = 20;
	public bool Bold;
	public bool Italic;
	public bool Underline;
	public int FontFormat;

	/// <summary>The lyrics' font style: Bold, Italic and Underline.</summary>
	public FontStyle Style => (Bold ? FontStyle.Bold : FontStyle.Regular) | (Italic ? FontStyle.Italic : FontStyle.Regular) | (Underline ? FontStyle.Underline : FontStyle.Regular);

	/// <summary>The chord lines' size against the lyrics' (NotationsFontSize to FontSize).</summary>
	public float NotationScale => (FontSize > 0 && NotationsFontSize > 0) ? (float)NotationsFontSize / FontSize : 1f;

	/// <summary>Reads the saved values; one missing or out of range keeps its default.</summary>
	public void Load()
	{
		TextColour = Color.FromArgb(DataUtil.ObjToInt(RegUtil.GetRegValue("monitors", "LyricsMonitorTextColour", TextColour.ToArgb())));
		HighlightColour = Color.FromArgb(DataUtil.ObjToInt(RegUtil.GetRegValue("monitors", "LyricsMonitorHighlightColour", HighlightColour.ToArgb())));
		BackColour = Color.FromArgb(DataUtil.ObjToInt(RegUtil.GetRegValue("monitors", "LyricsMonitorBackColour", BackColour.ToArgb())));
		ShowNotations = DataUtil.ObjToInt(RegUtil.GetRegValue("monitors", "LyricsMonitorShowNotations", 1)) > 0;
		FontSize = DataUtil.ObjToInt(RegUtil.GetRegValue("monitors", "LyricsMonitorFontSize", 22));
		if ((FontSize < 8) | (FontSize > 40))
		{
			FontSize = 20;
		}
		NotationsFontSize = MonitorRegistrySettings.ReadNotationsFontSize(RegUtil.Settings);
		FontFormat = DataUtil.ObjToInt(RegUtil.GetRegValue("options", "LyricsMonitorFontFormat", 0));
		if ((FontFormat < 0) | (FontFormat > 7))
		{
			FontFormat = 0;
		}
		Bold = DataUtil.GetBitBoolean(FontFormat, 1);
		Italic = DataUtil.GetBitBoolean(FontFormat, 2);
		Underline = DataUtil.GetBitBoolean(FontFormat, 3);
	}

	public void Save()
	{
		RegUtil.SaveRegValue("monitors", "LyricsMonitorTextColour", TextColour.ToArgb());
		RegUtil.SaveRegValue("monitors", "LyricsMonitorHighlightColour", HighlightColour.ToArgb());
		RegUtil.SaveRegValue("monitors", "LyricsMonitorBackColour", BackColour.ToArgb());
		RegUtil.SaveRegValue("monitors", "LyricsMonitorShowNotations", ShowNotations ? 1 : 0);
		RegUtil.SaveRegValue("monitors", "LyricsMonitorFontSize", FontSize);
		MonitorRegistrySettings.SaveNotationsFontSize(RegUtil.Settings, NotationsFontSize);
		RegUtil.SaveRegValue("options", "LyricsMonitorFontFormat", FontFormat);
	}
}
