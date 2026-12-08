using Axicultus.Util;

namespace Axicultus;

/// <summary>
/// The fonts the song editor and the InfoScreen editor show their text in (Gf.EditorFonts), as each editor's font
/// boxes set them. Kept in the settings' "options" section under the keys the app has always used.
/// </summary>
internal sealed class EditorFontOptions
{
	private const string DefaultFontName = "Microsoft Sans Serif";
	// The sizes the editors accept; reading allowed only 8-20, so a chosen 6 or 7 was back to the default after a restart.
	public const int MinSize = 6;
	public const int MaxSize = 20;

	public string SongMainName = DefaultFontName;
	public int SongMainSize = 12;
	public int SongNotationSize = 10;
	public string InfoMainName = DefaultFontName;
	public int InfoMainSize = 12;

	/// <summary>Reads the saved values; one missing or out of range gets its default.</summary>
	public void Load()
	{
		SongMainName = ReadName("EditMainFontName");
		SongMainSize = ReadSize("EditMainFontSize", 12);
		SongNotationSize = ReadSize("EditNotationFontSize", 10);
		InfoMainName = ReadName("InfoMainFontName");
		InfoMainSize = ReadSize("InfoMainFontSize", 12);
	}

	private static string ReadName(string key)
	{
		string name = RegUtil.GetRegValue("options", key, DefaultFontName);
		return name == "" ? DefaultFontName : name;
	}

	private static int ReadSize(string key, int defaultSize)
	{
		int size = DataUtil.ObjToInt(RegUtil.GetRegValue("options", key, defaultSize));
		return size is < MinSize or > MaxSize ? defaultSize : size;
	}

	public void SaveSongEditor()
	{
		RegUtil.SaveRegValue("options", "EditMainFontName", SongMainName);
		RegUtil.SaveRegValue("options", "EditMainFontSize", SongMainSize);
		RegUtil.SaveRegValue("options", "EditNotationFontSize", SongNotationSize);
	}

	// The InfoScreen notation font size has no saved value, so it is not saved.
	public void SaveInfoScreen()
	{
		RegUtil.SaveRegValue("options", "InfoMainFontName", InfoMainName);
		RegUtil.SaveRegValue("options", "InfoMainFontSize", InfoMainSize);
	}
}
