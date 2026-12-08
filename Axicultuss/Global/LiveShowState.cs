using System;

namespace Axicultus;

/// <summary>
/// State of the running show (Gf.Show) that the show window, its media player and the drawing code share.
/// </summary>
internal sealed class LiveShowState
{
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

	// The live media item's timing, kept by the show window and its media player window.
	public bool MediaDoRotate;
	public bool MediaLengthAsRotateLength;
	public DateTime MediaStartTime;
	public TimeSpan MediaPlayedTime;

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
