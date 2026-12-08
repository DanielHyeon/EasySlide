using Axicultus.Util;

namespace Axicultus;

/// <summary>
/// Which keys work while another program has the focus, and what the operator's keys do (Gf.Shortcuts), as the
/// options window sets it. Kept in the settings' "options" section under the keys the app has always used.
/// </summary>
internal sealed class ShortcutOptions
{
	// Global keys: these reach the app while another program (PowerPoint, a browser) has the focus.
	public bool GlobalF7;
	public bool GlobalF8;
	public bool GlobalF9;
	public bool GlobalF10;
	public bool GlobalArrow;
	public bool GlobalCtrlArrow;

	// 1: the alternate keys (Gf.ReMapKeyBoard remaps them; the help window and the status bar show it); 0: the usual keys.
	public int KeyboardOption;

	// The song folders (1..Gf.MAXSONGSFOLDERS) the main window's jump buttons A, B and C open.
	public int JumpToA = 1;
	public int JumpToB = 2;
	public int JumpToC = 3;

	/// <summary>Reads the saved values; one missing or out of range gets its default.</summary>
	public void Load()
	{
		KeyboardOption = DataUtil.ObjToInt(RegUtil.GetRegValue("options", "KeyBoardOption", 0));
		if (KeyboardOption is < 0 or > 1)
		{
			KeyboardOption = 0;
		}
		GlobalF7 = DataUtil.ObjToInt(RegUtil.GetRegValue("options", "GlobalHookKey_F7", 0)) > 0;
		GlobalF8 = DataUtil.ObjToInt(RegUtil.GetRegValue("options", "GlobalHookKey_F8", 0)) > 0;
		GlobalF9 = DataUtil.ObjToInt(RegUtil.GetRegValue("options", "GlobalHookKey_F9", 0)) > 0;
		GlobalF10 = DataUtil.ObjToInt(RegUtil.GetRegValue("options", "GlobalHookKey_F10", 0)) > 0;
		GlobalArrow = DataUtil.ObjToInt(RegUtil.GetRegValue("options", "GlobalHookKey_Arrow", 0)) > 0;
		GlobalCtrlArrow = DataUtil.ObjToInt(RegUtil.GetRegValue("options", "GlobalHookKey_CtrlArrow", 0)) > 0;
		JumpToA = ReadFolder("JumpToA", 1);
		JumpToB = ReadFolder("JumpToB", 2);
		JumpToC = ReadFolder("JumpToC", 3);
	}

	private static int ReadFolder(string key, int defaultFolder)
	{
		int folder = DataUtil.ObjToInt(RegUtil.GetRegValue("options", key, defaultFolder));
		return (folder < 1) | (folder > Gf.MAXSONGSFOLDERS) ? defaultFolder : folder;
	}

	public void Save()
	{
		RegUtil.SaveRegValue("options", "KeyBoardOption", KeyboardOption);
		RegUtil.SaveRegValue("options", "GlobalHookKey_F7", GlobalF7 ? 1 : 0);
		RegUtil.SaveRegValue("options", "GlobalHookKey_F8", GlobalF8 ? 1 : 0);
		RegUtil.SaveRegValue("options", "GlobalHookKey_F9", GlobalF9 ? 1 : 0);
		RegUtil.SaveRegValue("options", "GlobalHookKey_F10", GlobalF10 ? 1 : 0);
		RegUtil.SaveRegValue("options", "GlobalHookKey_Arrow", GlobalArrow ? 1 : 0);
		RegUtil.SaveRegValue("options", "GlobalHookKey_CtrlArrow", GlobalCtrlArrow ? 1 : 0);
		RegUtil.SaveRegValue("options", "JumpToA", JumpToA);
		RegUtil.SaveRegValue("options", "JumpToB", JumpToB);
		RegUtil.SaveRegValue("options", "JumpToC", JumpToC);
	}
}
