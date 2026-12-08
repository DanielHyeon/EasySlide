using Axicultus.Module;

namespace Axicultus;

/// <summary>
/// The worship list and praise book open in the main window, and which of the two the list area shows (Gf.OpenLists).
/// The names are kept in the settings' "config" section (current_session, current_praisebook).
/// </summary>
internal sealed class OpenListsState
{
	// The worship list's name: its file name in the worship list folder, without the extension.
	public string WorshipList;
	// The praise book's name, likewise in the praise book folder.
	public string PraiseBook;
	public UsageMode Mode = UsageMode.Worship;
}
