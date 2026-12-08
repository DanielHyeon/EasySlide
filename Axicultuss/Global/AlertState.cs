using System.Drawing;

namespace Axicultus;

/// <summary>
/// Runtime state of the message and parental alerts (Gf.Alert). Their settings stay in Gf.
/// </summary>
internal sealed class AlertState
{
	// Set by the alert window; the live show starts the alert and clears them.
	public bool MessageRequested;
	public bool ParentalRequested;

	// The overlay's timer thread reads these to end an alert that was stopped.
	public volatile bool MessageLive;
	public volatile bool ParentalLive;

	// Texts last entered in the alert windows.
	public string MessageDetails = "";
	public string ParentalDetails = "";
	public string LyricsDetails = "";

	// Set when the alert window is asked to open while it is already open.
	public bool RestoreWindow;

	// The alert on screen, copied from the message or parental settings by Gf.AlertSettings.
	public string Text = "";
	public int TimeRemaining;
	public Font Font = new("Microsoft Sans Serif", 30f);
	public string FontKey; // the request Font was made for (Gf.GetReusedFont)
	public bool Scroll = true;
	public bool Flash = true;
	public bool Transparent = true;
	public bool FontShadow = true;
	public bool FontOutline = true;
	public Color TextColour = Color.Red;
	public Color BackColour = Color.White;
	public int TextAlign = 3;
	public int VerticalAlign = 2;

	public void StopLive()
	{
		MessageLive = false;
		ParentalLive = false;
	}
}
