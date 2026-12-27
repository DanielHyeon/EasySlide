using System;
using System.Collections.Generic;

namespace Axicultus;

/// <summary>
/// The PowerPoint notices given in this show, so each is given once: ended slide show (per item and run), navigation
/// error (per item), file missing or not opened when its row was sent (per item), file not pre-opened (per file), the
/// main form's PowerPoint not attached again, too many PowerPoint files. Cleared at show start and end.
/// </summary>
internal sealed class PowerPointShowNotices
{
	public string ShowLostPath;
	public readonly HashSet<string> NavigationError = new(StringComparer.OrdinalIgnoreCase);
	public readonly HashSet<string> MissingFile = new(StringComparer.OrdinalIgnoreCase);
	public readonly HashSet<string> PreloadFailure = new(StringComparer.OrdinalIgnoreCase);
	public bool AttachFailure;
	public bool PowerpointMaxFiles;

	public void Clear()
	{
		ShowLostPath = null;
		NavigationError.Clear();
		MissingFile.Clear();
		PreloadFailure.Clear();
		AttachFailure = false;
		PowerpointMaxFiles = false;
	}
}
