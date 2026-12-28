using System;

namespace Axicultus;

/// <summary>
/// The item whose slide show runs wait for the posted report of Gf.ReportSlideShowRaiseError, and what its runs did.
/// </summary>
internal sealed class SlideShowRaiseReport
{
	public string ItemPath;
	public IntPtr RaisedWindow;
	public string Error;
	public string RunFailure;
	// The run failed because PowerPoint could not open the item's file. Lives for this one sending of the row.
	public bool FileNotOpened;
	// When the report was posted; MinValue when none is waiting.
	public DateTime PostedAtUtc = DateTime.MinValue;
	// "Not raised on purpose" is logged once per session.
	public bool SkippedLogged;
}
