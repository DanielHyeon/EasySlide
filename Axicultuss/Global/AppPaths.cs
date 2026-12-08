namespace Axicultus;

/// <summary>
/// The app's folders, files and database connections (Gf.Paths). Gf.InitAxicultusDir sets the working folder and the
/// databases at start, Gf.LoadSavedData the folders under it and the folders last used.
/// </summary>
internal sealed class AppPaths
{
	// The working folder (with a trailing separator) and the folders under it.
	public string Root;
	public string WorshipDir;
	public string PraiseBookDir;
	public string InfoScreenDir;
	public string PowerpointDir;
	public string BibleDir;
	public string WorshipTemplatesDir;
	public string SettingsTemplatesDir;
	public string MediaDir;
	public string DocumentsDir;
	public string ImagesDir;

	// The folders last used to export, import, write praise books and open documents from.
	public string ExportToDir;
	public string ImportFromDir;
	public string PraiseOutputDir;
	public string EditOpenDocumentDir;

	// The databases and their connection strings.
	public string MainDbFile = "";
	public string UsageDbFile = "";
	public string BibleDbFile = "";
	public string MainDbConnection = "";
	public string UsageDbConnection = "";
	public string BibleDbConnection = "";

	// Other files.
	public string HelpFile;
	public string AlertsFile = "";
	public string ParentalFile = "";
}
