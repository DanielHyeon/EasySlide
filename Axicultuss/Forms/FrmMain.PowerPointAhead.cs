using System;
using System.Collections.Generic;
using Axicultus.Interop;
using Axicultus.Module;
using Axicultus.Util;
using OfficeLib;

namespace Axicultus;

/// <summary>
/// The worship list's presentations are exported ahead while the operator does nothing (a092), so their pictures are
/// there at the first click. One row a tick, on the UI thread (the only one that may call PowerPoint); an export ends
/// before its next slide when input waits, and is started again later.
/// </summary>
public partial class FrmMain
{
    private readonly System.Windows.Forms.Timer _slidesAheadTimer = new() { Interval = 500 };
    // The file versions done, or that could not be exported: not tried again in this session.
    private readonly HashSet<string> _slidesAheadDone = new(StringComparer.OrdinalIgnoreCase);
    private int _slidesAheadRow;

    private void StartSlidesAhead()
    {
        _slidesAheadTimer.Tick += (_, _) => Guard("export the list's presentations ahead", ExportSlidesAhead);
        Disposed += (_, _) => _slidesAheadTimer.Dispose();
        _slidesAheadTimer.Start();
        _showFilesTimer.Tick += (_, _) => Guard("open the show's PowerPoint files", OpenShowFile);
        Disposed += (_, _) => _showFilesTimer.Dispose();
        _showFilesTimer.Start();
    }

    // a135: the running show's PowerPoint files are opened one a tick, so a key or a click waits for one file at most.
    // A timer's message comes only when nothing else waits for this thread.
    private readonly System.Windows.Forms.Timer _showFilesTimer = new() { Interval = 100 };
    private long _showFileOpenedAt;

    // Not before the show window stands and its item is drawn. An alert's text goes on (a file takes less than a step of
    // it). While PowerPoint does not answer nothing is asked here: the item that is sent next asks (RunPowerpointSong),
    // and the rest follows when it answered.
    private void OpenShowFile()
    {
        // COM puts the ticks that come during a call back into the queue, all at once: only a tick of its own time counts, so
        // what the global keys posted in the meantime goes before the next file.
        if (Environment.TickCount64 - _showFileOpenedAt < 20) return;
        if (gfFileHelpers.HasPowerpointFilesToOpen && !MainFormClosing && Gf.Show.Running
            && LiveShow is { Visible: true, StartInitCompleted: true, TransitionPending: false }
            && PowerPointCallLimit.Current == null && !PowerPointGate.NotResponding && !IdleWork.InputWaiting())
        {
            gfFileHelpers.OpenNextPowerpointFile();
            // The show was ended while PowerPoint was opening the file (a message sent to the app gets in between): its end
            // did not see this copy.
            if (!Gf.Show.Running) Gf.ClearUpPowerpointWindows();
            _showFileOpenedAt = Environment.TickCount64;
        }
    }

    // Only while this window is the active one: not behind a dialog, nor while the operator edits in PowerPoint.
    private bool MayExportAhead() => !MainFormClosing && !Gf.Show.Running && ActiveForm == this && !_drawingNextSlide
        && !IdleWork.InputWaiting();

    private void ExportSlidesAhead()
    {
        if (!MayExportAhead() || PowerPointCallLimit.Current != null || PowerPointGate.NotResponding
            || Gf.PreviewPPT.prePowerPointApp == null || WorshipListItems.Items.Count == 0) return;
        _slidesAheadRow = (_slidesAheadRow + 1) % WorshipListItems.Items.Count;
        string id = WorshipListItems.Items[_slidesAheadRow].SubItems[1].Text;
        if (DataUtil.Left(id, 1) != "P") return;
        string path = DataUtil.Mid(id, 1);
        // The pictures on a screen now are not written over; a missing file is not looked for at every turn.
        if (IsPowerPointFile(Gf.PreviewItem, path) || IsPowerPointFile(Gf.OutputItem, path) || _slidesAheadDone.Contains(path)) return;
        var source = SlideImageManifest.ReadSource(path);
        string version = source == null ? path : $"{path}|{source.LastWriteTicks}|{source.Length}";
        if (_slidesAheadDone.Contains(version)) return;

        bool stopped = false;
        if (source != null && SlideImageManifest.IsZipFile(path))
        {
            var item = new SongSettingsBase { Type = "P", Path = path, Title = Gf.GetDisplayNameOnly(ref path, UpdateByRef: false) };
            Gf.PreviewPPT.BuildScreenDumps(item.Path, Gf.PowerpointImagePrefix(item, Gf.PreviewSlideImages.Prefix), ref item.TotalSlides,
                Gf.MAX_VERSES, Gf.DB_MAXSLIDES, ref item.SongVerses, ref item.Slide, Gf.SequenceSymbol, () => stopped |= !MayExportAhead());
        }
        if (!stopped) _slidesAheadDone.Add(version);
    }
}
