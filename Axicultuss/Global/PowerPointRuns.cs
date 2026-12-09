namespace Axicultus;

/// <summary>
/// What the show window and the main form know about the PowerPoint runs of this session (Gf.PowerPointRuns).
/// </summary>
internal sealed class PowerPointRuns
{
	// What the show window's last item load did with PowerPoint (set by FrmLaunchShow.LoadItem): None for an item it
	// did not run as a slide show (not a PowerPoint item, or a live camera show), Started or NotStarted after
	// RunPowerpointSong for a PowerPoint item.
	public Gf.LivePowerPointRun LiveRun;
	// Counts the show window's item loads (FrmLaunchShow.LoadItem). The main form uses it to tell whether the show
	// window's run state belongs to a load it has not seen yet, and not to an earlier load of the same file.
	public int LiveLoadSerial;
	// Counts the slide show runs (RunPowerpointSong) and PowerPoint item loads. A delayed lowering of the slide show
	// windows (FrmLaunchShow, after a non-PowerPoint item) is dropped when a slide show was run since it was asked for.
	public int SlideShowRunCount;
}
