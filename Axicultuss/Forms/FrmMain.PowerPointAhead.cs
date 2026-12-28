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
        _slideWorkTimer.Tick += (_, _) => Guard("make a slide picture", MakeSlidePicture);
        Disposed += (_, _) => _slideWorkTimer.Dispose();
    }

    // a138: while a slide show of PowerPoint stands (it may play a video), a deck without pictures gets them one a tick: a key
    // or a click waits for one picture at most. The deck on the preview, or the one just sent: its show starts first.
    private readonly System.Windows.Forms.Timer _slideWorkTimer = new() { Interval = 50 };
    private PowerPoint.SlideImageWork _slideWork;
    private long _slideMadeAt;

    /// <summary>The slide count and the verse markers of the item are set, its pictures follow. False: made at once, as before
    /// (no slide show, the pictures are there, or the file is no .pptx that can be read without PowerPoint).</summary>
    private bool MakeSlidesOneATurn(SongSettings item)
    {
        string prefix = Gf.PowerpointImagePrefix(item, Gf.PreviewSlideImages.Prefix);
        if (!Gf.Show.Running || !Gf.LivePP.SlideShowWindowStands || SlideImageManifest.TryMatch(prefix, item.Path, out _)) return false;
        if (_slideWork?.Prefix != prefix || !_slideWork.IsCurrent)
        {
            var work = Gf.PreviewPPT.BeginSlideImages(item.Path, prefix);
            // A .ppt is made at once; the work of another row's deck goes on after it.
            if (work != null || _slideWork?.Prefix == prefix) EndSlideWork();
            if (work == null) return false;
            _slideWork = work;
            _slideWorkTimer.Start();
        }
        item.TotalSlides = _slideWork.Count;
        Gf.PreviewPPT.LoadVerses(item.Path, Gf.MAX_VERSES, Gf.DB_MAXSLIDES, ref item.SongVerses, ref item.Slide, Gf.SequenceSymbol, allowOpen: false);
        FormatPowerPointThumbContainers(item.OutputStyleScreen ? flowLayoutOutputPowerPoint : flowLayoutPreviewPowerPoint, item.TotalSlides);
        if (item.OutputStyleScreen)
        {
            PowerPoint.DropSlideImages(Gf.OutputSlideImages.FullPath, _slideWork.Count);
            for (int slide = 1; slide <= _slideWork.Made; slide++) CopyToOutput(slide);
        }
        return true;
    }

    private void CopyToOutput(int slide) =>
        System.IO.File.Copy(SlideImageManifest.ImagePath(_slideWork.Prefix, slide), SlideImageManifest.ImagePath(Gf.OutputSlideImages.FullPath, slide), true);

    private void MakeSlidePicture()
    {
        // (the ticks that come during a call come after it all at once, as for OpenShowFile)
        if (_slideWork is not { } work || Environment.TickCount64 - _slideMadeAt < 20 || checkingLivePowerPoint
            || PowerPointCallLimit.Current != null || IdleWork.InputWaiting()) return;
        if (!OnPreview(work) && !OnOutput(work))
        {
            EndSlideWork();
            FinishOutput(work);
            return;
        }
        int made = work.Made;
        bool more = work.Step();
        _slideMadeAt = Environment.TickCount64;
        if (work != _slideWork) return; // (ended by a message during the call)
        if (work.Made > made)
        {
            if (OnPreview(work))
            {
                flowLayoutPreviewPowerPoint.ShowMade(work.Made);
                if (Gf.PreviewItem.CurSlide == work.Made) PP_Preview(Gf.PreviewItem);
            }
            if (OnOutput(work))
            {
                CopyToOutput(work.Made);
                flowLayoutOutputPowerPoint.ShowMade(work.Made);
                if (Gf.OutputItem.CurSlide == work.Made) ShowDualMonitorPP_Preview(Gf.OutputItem);
                if (work.Made == work.Count) PowerPoint.CopyPreviewImages(work.FilePath, work.Prefix, Gf.OutputSlideImages.FullPath);
            }
        }
        if (more) return;
        EndSlideWork();
        FinishOutput(work);
    }

    // The deck on the output lost its turns to another row's, or its file was saved again: its pictures are made now.
    private void FinishOutput(PowerPoint.SlideImageWork last)
    {
        var item = Gf.OutputItem;
        if (item.Type != "P" || SlideImageManifest.TryMatch(Gf.OutputSlideImages.FullPath, item.Path, out _) || (OnOutput(last) && last.IsCurrent)) return;
        if (MakeSlidesOneATurn(item)) DisplayOutputPowerPointThumbnails(item.CurSlide);
    }

    private static bool OnPreview(PowerPoint.SlideImageWork work) =>
        Gf.PreviewItem.Type == "P" && Gf.PreviewSlideImages.FullPath == work.Prefix;

    private static bool OnOutput(PowerPoint.SlideImageWork work) =>
        Gf.OutputItem.Type == "P" && Gf.PowerpointImagePrefix(Gf.OutputItem, Gf.PreviewSlideImages.Prefix) == work.Prefix;

    /// <summary>The rest of the pictures is not made and the file is closed: another row, the show's end, the app's end.</summary>
    internal void EndSlideWork(bool leaveOpen = false)
    {
        _slideWorkTimer.Stop();
        _slideWork?.End(leaveOpen);
        _slideWork = null;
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
