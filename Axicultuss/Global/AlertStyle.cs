using System.Drawing;
using Axicultus.Util;

namespace Axicultus;

/// <summary>
/// The look and timing of one kind of alert (Gf.ParentalAlert, Gf.MessageAlert, Gf.ReferenceAlert), kept in the
/// settings' "options" section under the kind's prefix ("ParentalAlertDuration", "MessageAlertFontName", ...).
/// </summary>
internal sealed class AlertStyle
{
	private readonly string prefix;
	private readonly bool hasHeading;
	private readonly int maxDuration;
	private readonly int defaultTextAlign;
	private readonly int defaultVerticalAlign;
	private readonly int defaultStyleFlags;

	public string Heading = "";
	public int Duration = 20;
	public Color TextColour;
	public Color BackColour = Color.White;
	public int TextAlign;
	public int VerticalAlign;
	public bool Scroll;
	public bool Flash;
	public bool Transparent;
	public string FontName = "";
	public int FontSize = 25;
	public int FontFormat;
	public bool Bold;
	public bool Italic;
	public bool Underline;
	public bool Shadow;
	public bool Outline;

	/// <param name="styleFlags">Scroll (1), flash (2) and transparent (4) as the settings keep them.</param>
	public AlertStyle(string prefix, bool hasHeading, int maxDuration, int textAlign, int verticalAlign, int styleFlags, Color textColour)
	{
		this.prefix = prefix;
		this.hasHeading = hasHeading;
		this.maxDuration = maxDuration;
		defaultTextAlign = TextAlign = textAlign;
		defaultVerticalAlign = VerticalAlign = verticalAlign;
		defaultStyleFlags = styleFlags;
		SetStyleFlags(styleFlags);
		TextColour = textColour;
	}

	private int StyleFlags => (Scroll ? 1 : 0) + (Flash ? 1 : 0) * 2 + (Transparent ? 1 : 0) * 4;

	private void SetStyleFlags(int flags)
	{
		Scroll = DataUtil.GetBitBoolean(flags, 1);
		Flash = DataUtil.GetBitBoolean(flags, 2);
		Transparent = DataUtil.GetBitBoolean(flags, 3);
	}

	/// <summary>Reads the saved values; one missing or out of range keeps its default.</summary>
	public void Load()
	{
		if (hasHeading)
		{
			Heading = RegUtil.GetRegValue("options", prefix + "Heading", "");
		}
		Duration = DataUtil.ObjToInt(RegUtil.GetRegValue("options", prefix + "Duration", 20));
		if ((Duration < 1) | (Duration > maxDuration))
		{
			Duration = 30;
		}
		TextColour = Color.FromArgb(DataUtil.ObjToInt(RegUtil.GetRegValue("options", prefix + "TextColour", TextColour.ToArgb())));
		BackColour = Color.FromArgb(DataUtil.ObjToInt(RegUtil.GetRegValue("options", prefix + "BackColour", BackColour.ToArgb())));
		TextAlign = DataUtil.ObjToInt(RegUtil.GetRegValue("options", prefix + "TextAlign", defaultTextAlign));
		if ((TextAlign < 1) | (TextAlign > 3))
		{
			TextAlign = defaultTextAlign;
		}
		VerticalAlign = DataUtil.ObjToInt(RegUtil.GetRegValue("options", prefix + "VerticalAlign", defaultVerticalAlign));
		if ((VerticalAlign < 0) | (VerticalAlign > 2))
		{
			VerticalAlign = defaultVerticalAlign;
		}
		SetStyleFlags(DataUtil.ObjToInt(RegUtil.GetRegValue("options", prefix + "Style", defaultStyleFlags)));
		FontName = RegUtil.GetRegValue("options", prefix + "FontName", "Microsoft Sans Serif");
		if (FontName == "")
		{
			FontName = "Microsoft Sans Serif";
		}
		FontSize = DataUtil.ObjToInt(RegUtil.GetRegValue("options", prefix + "FontSize", 22));
		if ((FontSize < 20) | (FontSize > 50))
		{
			FontSize = 25;
		}
		FontFormat = DataUtil.ObjToInt(RegUtil.GetRegValue("options", prefix + "FontFormat", 0));
		if ((FontFormat < 0) | (FontFormat > 100))
		{
			FontFormat = 0;
		}
		Bold = DataUtil.GetBitBoolean(FontFormat, 1);
		Italic = DataUtil.GetBitBoolean(FontFormat, 2);
		Underline = DataUtil.GetBitBoolean(FontFormat, 3);
		Shadow = DataUtil.GetBitBoolean(FontFormat, 4);
		Outline = DataUtil.GetBitBoolean(FontFormat, 5);
	}

	public void Save()
	{
		if (hasHeading)
		{
			RegUtil.SaveRegValue("options", prefix + "Heading", Heading);
		}
		RegUtil.SaveRegValue("options", prefix + "Duration", Duration);
		RegUtil.SaveRegValue("options", prefix + "TextColour", TextColour.ToArgb());
		RegUtil.SaveRegValue("options", prefix + "BackColour", BackColour.ToArgb());
		RegUtil.SaveRegValue("options", prefix + "TextAlign", TextAlign);
		RegUtil.SaveRegValue("options", prefix + "VerticalAlign", VerticalAlign);
		RegUtil.SaveRegValue("options", prefix + "Style", StyleFlags);
		RegUtil.SaveRegValue("options", prefix + "FontName", FontName);
		RegUtil.SaveRegValue("options", prefix + "FontSize", FontSize);
		RegUtil.SaveRegValue("options", prefix + "FontFormat", FontFormat);
	}
}
