using Axicultus.SQLite;

namespace Axicultus;

/// <summary>
/// The searches handed from the find window and the quick find box to the main window's lists (Gf.Search), and the
/// Bible version tab they and the Bible list use.
/// </summary>
internal sealed class SearchState
{
	// The songs search the "Search Results:" folder shows; null when none was asked for.
	public BoundQuery SongQuery;
	// The Bible search to show next; cleared once shown.
	public BoundQuery BibleQuery;
	// The Bible version tab chosen last (-1 before any).
	public int BibleVersionIndex = -1;
}
