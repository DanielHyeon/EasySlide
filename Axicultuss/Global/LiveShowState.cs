using System;

namespace Axicultus;

/// <summary>
/// State of the running show (Gf.Show) that the show window, its media player and the drawing code share.
/// </summary>
internal sealed class LiveShowState
{
	// The show is on (the show window, or PowerPoint's slide show, on the output display).
	public bool Running
	{
		get => _running;
		set
		{
			if (_running == value) return;
			_running = value;
			if (value) PowerPointShowMayBeUp = true;
			RunningChanged?.Invoke(this, EventArgs.Empty);
		}
	}

	private bool _running;

	// Running changed (a089: the main window holds the on-air mark while the show is on).
	public event EventHandler RunningChanged;

	// a089: a slide show of the app may still be on the output. Set by each show start; cleared only by a show end's
	// PowerPoint clean-up that reports no show copy left open (Gf.ClearUpPowerpointWindows). After a clean-up that failed
	// or gave up it stays set until a later one succeeds. The main window holds the on-air mark while it is set.
	public bool PowerPointShowMayBeUp
	{
		get => _powerPointShowMayBeUp;
		set
		{
			if (_powerPointShowMayBeUp == value) return;
			_powerPointShowMayBeUp = value;
			PowerPointShowMayBeUpChanged?.Invoke(this, EventArgs.Empty);
		}
	}

	private bool _powerPointShowMayBeUp;

	public event EventHandler PowerPointShowMayBeUpChanged;

	// The worship list item the output shows (1-based; 0 before the first item or for an item from elsewhere).
	public int StartPresAt;

	// The worship list the output item was sent from ("" for an item from elsewhere): the row number is a row of that list only (a137).
	// The name is enough: every list is a file of one folder, and saving under another name does not open the new list.
	public string OutputList = "";

	// The congregation screen is blacked out, or cleared to its background, by the operator.
	public bool Black;
	public bool Clear;

	// The operator's toggles while the show runs, laid over each item's own format; ResetToggles clears them.
	// Offsets are added to the item's value (lyrics regions and vertical alignment mod 3, headings mod 2);
	// the others are 1 when the item's setting is turned over.
	public int LyricsOffset;
	public int HeadingsOffset;
	public int VerticalAlignOffset;
	public int NotationsToggled;
	public int ShadowToggled;
	public int OutlineToggled;
	public int InterlaceToggled;

	// The media file or device the live screen plays ("" for none).
	public string MediaLocation = "";

	// The list's row that medium was sent for (two rows may have one file); it moves with the live row (UpdateOutputCurItemNo).
	public int MediaRow;

	// The live media item's timing, kept by the show window and its media player window.
	public bool MediaDoRotate;
	/// <summary>The item is as long as its clip and ends with it (a140): its clock is the clip's, waits with it at a pause, and is it again when the clip is played again.</summary>
	public bool MediaRotates;
	public bool MediaLengthAsRotateLength;
	public DateTime MediaStartTime;
	public TimeSpan MediaPlayedTime;

	/// <summary>The live clip was moved to a place (a140): a rotation that follows it counts on from there.</summary>
	public void MediaMovedTo(double seconds, DateTime now)
	{
		MediaPlayedTime = TimeSpan.FromSeconds(seconds);
		MediaStartTime = now - MediaPlayedTime;
	}

	/// <summary>The live clip is stopped by hand: the item's own clock goes on from where the clip was.</summary>
	public void MediaStopped(DateTime now)
	{
		if (MediaRotates && MediaDoRotate) MediaMovedTo(MediaPlayedTime.TotalSeconds, now);
		MediaDoRotate = false;
	}

	// The worship list item the show window loads from (dual monitor: kept apart from StartPresAt).
	public int LaunchStartPresAt;

	// The output item is not from the worship list: the show runs it as an extra item after the list.
	public bool AdHocItemPresent;

	// The transition of the main window's last item change; format and panel changes redraw with it.
	public ImageTransitionControl.TransitionAction LastItemTransition = ImageTransitionControl.TransitionAction.AsStored;

	// Set by the show window after it showed an item change: the main window takes the focus back (dual monitor).
	public bool SongChangeShown;

	// Another list is being loaded: a deck's show that runs is not told to go to the slide it is on, which would end its video or
	// transition (a137).
	public bool ListLoading;

	// "Restart current item": asked (RestartCurrentItem) and carried out once (RestartItemActioned).
	public bool RestartCurrentItem;
	public bool RestartItemActioned;

	public void ResetToggles()
	{
		LyricsOffset = 0;
		HeadingsOffset = 0;
		VerticalAlignOffset = 0;
		NotationsToggled = 0;
		ShadowToggled = 0;
		OutlineToggled = 0;
		InterlaceToggled = 0;
	}
}
