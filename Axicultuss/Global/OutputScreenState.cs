using System.Drawing;

namespace Axicultus;

/// <summary>
/// Where the show goes and the size slides are drawn at (Gf.OutputScreen), set by DisplayInfo from the monitor
/// settings and the displays present.
/// </summary>
internal sealed class OutputScreenState
{
	// The show window's place on the desktop.
	public Rectangle Bounds;
	// The show is on a monitor of its own, not over the operator's window.
	public bool Dual;
	// The status bar's tooltip for the output monitor.
	public string MonitorText = "";

	// The size slides are drawn at: the output size, scaled to 768 high when the output is smaller.
	public int BufferWidth;
	public int BufferHeight;
	public int TopBorderSize;
	// The font size from which text is outlined, for this buffer width.
	public int OutlineThreshold = 58;

	public int LyricsMonitorWidth;

	/// <summary>Takes a new placement of the output screen and the lyrics monitor.</summary>
	public void Apply(Rectangle output, bool dual, string monitorText, int lyricsMonitorWidth)
	{
		Bounds = output;
		Dual = dual;
		MonitorText = monitorText;
		if (output.Height >= 768)
		{
			BufferHeight = output.Height;
			BufferWidth = output.Width;
		}
		else
		{
			float bufferScale = 768f / output.Height;
			BufferHeight = 768;
			BufferWidth = (int)(output.Width * bufferScale);
		}
		TopBorderSize = (int)(BufferHeight * Gf.TopBorderFactor);
		OutlineThreshold = Gf.TextLayout.OutlineFontSizeThreshold * BufferWidth / 960;
		LyricsMonitorWidth = lyricsMonitorWidth;
	}
}
