namespace Axicultus;

/// <summary>What the start-up steps tell each other and the splash screen (Gf.Startup).</summary>
internal sealed class StartupState
{
	// The songs database is to be restored from the installed copy (first run, missing file, or the operator chose it).
	public bool RestoreSongsDatabase;
	// The splash screen may close: the main window is up, or start-up stopped.
	public bool SplashCanClose;
	// Requests to send the splash screen behind (a start-up message is to be seen) and to bring it to the front;
	// its timer carries each out and clears both.
	public bool SplashBack;
	public bool SplashFront;
}
