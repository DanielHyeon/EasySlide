using System;
using System.Collections.Generic;
using System.IO;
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
        if (source != null && IsZipFile(path))
        {
            var item = new SongSettingsBase { Type = "P", Path = path, Title = Gf.GetDisplayNameOnly(ref path, UpdateByRef: false) };
            Gf.PreviewPPT.BuildScreenDumps(item.Path, Gf.PowerpointImagePrefix(item, Gf.PreviewSlideImages.Prefix), ref item.TotalSlides,
                Gf.MAX_VERSES, Gf.DB_MAXSLIDES, ref item.SongVerses, ref item.Slide, Gf.SequenceSymbol, () => stopped |= !MayExportAhead());
        }
        if (!stopped) _slidesAheadDone.Add(version);
    }

    // A presentation with a password is not a zip file: PowerPoint would ask for the password with nobody having clicked.
    // An old .ppt cannot be told apart, so it is exported at the click as before.
    internal static bool IsZipFile(string path)
    {
        try
        {
            using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            return file.ReadByte() == 'P' && file.ReadByte() == 'K';
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}
