using System;
using Axicultus.Util;

namespace Axicultus;

/// <summary>
/// How lyrics and text are fitted onto a slide (Gf.TextLayout), as the options window sets it. Kept in the
/// settings' "options" section under the keys the app has always used.
/// </summary>
internal sealed class TextLayoutOptions
{
	// Text that does not fit goes on to another slide rather than shrinking.
	public bool AutoTextOverflow = true;
	// A text file item keeps each paragraph on one slide.
	public bool FitTextFileParagraphs = true;
	// Every region takes the largest font size that fits all of its slides.
	public bool UseLargestFontSize = true;
	public bool LineBetweenRegions = true;
	// Off unless chosen: indenting the wrapped lines made the first line look shifted to the left.
	public bool WordWrapLeftAlignIndent;
	public int WordWrapIgnoreStartSpaces = 8;
	// Chord (notation) font size as a fraction of the lyrics font size.
	public double NotationFontFactor = 0.75;
	// The font size from which text is drawn outlined, scaled to the output width.
	public int OutlineFontSizeThreshold = 55;

	/// <summary>
	/// NotationFontFactor as the whole percent the options window shows and the settings store. Rounded: the factor
	/// holds a float, so 57 is 0.5699999, and truncating it saved 56 (29, 57, 58 and 113-116 lost one percent).
	/// </summary>
	public int NotationFontPercent
	{
		get => (int)Math.Round(NotationFontFactor * 100.0);
		set => NotationFontFactor = (float)value / 100f;
	}

	/// <summary>Reads the saved values; one missing or out of range gets its default.</summary>
	public void Load()
	{
		AutoTextOverflow = AutoTextOverflowAfterMigration(
			(name, fallback) => RegUtil.GetRegValue("options", name, fallback), (name, value) => RegUtil.SaveRegValue("options", name, value));
		FitTextFileParagraphs = RegUtil.GetRegValue("options", RegUtil.Reg_FitTextFileParagraphs, 1) > 0;
		UseLargestFontSize = DataUtil.ObjToInt(RegUtil.GetRegValue("options", "UseLargestFontSize", 0)) > 0;
		LineBetweenRegions = DataUtil.ObjToInt(RegUtil.GetRegValue("options", "LineBetweenRegions", 1)) > 0;
		WordWrapLeftAlignIndent = DataUtil.ObjToInt(RegUtil.GetRegValue("options", "WordWrapLeftAlignIndent", 0)) > 0;
		WordWrapIgnoreStartSpaces = DataUtil.ObjToInt(RegUtil.GetRegValue("options", "WordWrapIgnoreStartSpaces", 8));
		if (WordWrapIgnoreStartSpaces is < 1 or > 15)
		{
			WordWrapIgnoreStartSpaces = 9;
		}
		int notationFontPercent = DataUtil.ObjToInt(RegUtil.GetRegValue("options", "NotationFontFactor", 75));
		NotationFontPercent = notationFontPercent is < 20 or > 200 ? 75 : notationFontPercent;
		OutlineFontSizeThreshold = DataUtil.ObjToInt(RegUtil.GetRegValue("options", "OutlineFontSizeThreshold", 55));
		if ((OutlineFontSizeThreshold < 25) | (OutlineFontSizeThreshold > 100))
		{
			OutlineFontSizeThreshold = 55;
		}
	}

	internal const string AutoTextOverflowDefaultOnMarker = "AutoTextOverflowDefaultOn";

	/// <summary>
	/// a066 (operator, 2026-12-10): long text goes on to more slides by default. A profile that saved the option off (as
	/// this one's defaults once did) gets it on once, with a marker written; from then on the operator's choice stands.
	/// </summary>
	internal static bool AutoTextOverflowAfterMigration(Func<string, int, int> read, Action<string, int> save)
	{
		if (read(AutoTextOverflowDefaultOnMarker, 0) > 0)
			return read("AutoTextOverflow", 1) > 0;
		save("AutoTextOverflow", 1);
		save(AutoTextOverflowDefaultOnMarker, 1);
		return true;
	}

	public void Save()
	{
		RegUtil.SaveRegValue("options", "AutoTextOverflow", AutoTextOverflow ? 1 : 0);
		RegUtil.SaveRegValue("options", RegUtil.Reg_FitTextFileParagraphs, FitTextFileParagraphs ? 1 : 0);
		RegUtil.SaveRegValue("options", "UseLargestFontSize", UseLargestFontSize ? 1 : 0);
		RegUtil.SaveRegValue("options", "LineBetweenRegions", LineBetweenRegions ? 1 : 0);
		RegUtil.SaveRegValue("options", "WordWrapLeftAlignIndent", WordWrapLeftAlignIndent ? 1 : 0);
		RegUtil.SaveRegValue("options", "WordWrapIgnoreStartSpaces", WordWrapIgnoreStartSpaces);
		RegUtil.SaveRegValue("options", "NotationFontFactor", NotationFontPercent);
		RegUtil.SaveRegValue("options", "OutlineFontSizeThreshold", OutlineFontSizeThreshold);
	}
}
