#nullable enable
using System;
using System.Windows.Forms;
using System.Windows.Forms.Integration;
using Axicultus.Atem;
using Axicultus.Captions;
using Axicultus.Wpf.Captions;
using Sw = System.Windows;

namespace Axicultus;

/// <summary>
/// The ATEM camera buttons (a052): the shared Axicultus.Atem row (WPF, in an ElementHost) docked over the output column,
/// under the caption strip, there whether or not the captions started. The row and its connection never take the main
/// form down: the switch logs its own failures under "ATEM", and its start here is guarded.
/// </summary>
public partial class FrmMain
{
    private AtemCameraSwitch? _atem;
    private ElementHost? _atemHost;

    // From Form1_Load. The row is made once the window has first been painted: WPF's first load in the process (measured
    // about 0.5 s, Debug) would otherwise hold back the window's first showing; it is placed under the caption strip whether
    // that strip came before it or comes later.
    private void StartAtemAfterFirstPaint()
    {
        void Once(object? sender, EventArgs e)
        {
            Application.Idle -= Once;
            if (!MainFormClosing) StartAtem();
        }
        Shown += (_, _) => Application.Idle += Once; // (idle after the first paint, which comes before it)
    }

    // In the caption files' folder (CaptionStorage), with the captions' light look.
    private void StartAtem()
    {
        var column = splitContainer2.Panel2;
        var watch = System.Diagnostics.Stopwatch.StartNew();
        try
        {
            // (failures and the state's ordinary changes alike: Axicultus_Debug.log is the app's running log, not an error log)
            _atem = new AtemCameraSwitch(CaptionStorage.Folder(), (line, _) => WriteDebugLog("ATEM: " + line), element =>
            {
                CaptionTheme.Apply(element, dark: false); // (Axicultuss has a light look only)
                if (element is Sw.Window settings) ElementHost.EnableModelessKeyboardInterop(settings); // typing in the settings window
            });
            var atem = _atem;
            Disposed += (_, _) => Guard("ATEM: close the connection", atem.Dispose);
            if (_atemPool != null) _atemPool.Output = atem.Stills; // (the captions started first)
            if (_captionHost != null) _captionHost.Atem = atem; // (the caption tab's "ATEM captions" card and ATEM chip)
            atem.Row.StatusDotShown = !CaptionTabShown;
            // (a click on the row leaves the keyboard where it was: its buttons take no focus)
            // While the settings window is the active window its keys are its own (Down on a choice, Esc), not the hooks'.
            _globalShortcuts.InAtemSettings = () => atem.SettingsWindow is { IsActive: true };
            var row = _atemHost = new ElementHost { Name = "atemHost", Dock = DockStyle.Top, Height = 0, TabStop = false, Child = atem.Row };
            KeepingOutputSplit(() =>
            {
                column.Controls.Add(row);
                KeepUnderStrip(column, row);
                // (the caption strip comes later, once OBS's settings are read)
                column.ControlAdded += (_, _) => Guard("ATEM: keep the row under the caption strip", () => KeepUnderStrip(column, row));
                // the height at once from its WPF content, as the strip's (FitStripHost)
                atem.Row.Measure(new Sw.Size(double.PositiveInfinity, double.PositiveInfinity));
                row.Height = (int)Math.Ceiling(atem.Row.DesiredSize.Height * DeviceDpi / 96.0);
                column.PerformLayout();
            });
            WriteDebugLog($"ATEM: the camera row was made in {watch.ElapsedMilliseconds} ms"); // (the start-up's cost of WPF's first load)
        }
        catch (Exception error) // nothing of it is left half made
        {
            WriteDebugLogThrottled("ATEM: start", error);
            _globalShortcuts.InAtemSettings = () => false;
            if (_atemPool != null) Guard("ATEM: leave the media pool", () => _atemPool.Output = null);
            if (_captionHost != null) Guard("ATEM: leave the captions", () => _captionHost.Atem = null);
            Guard("ATEM: close the connection", () => _atem?.Dispose());
            if (_atemHost is { } host)
                Guard("ATEM: remove the row", () => KeepingOutputSplit(() =>
                {
                    column.Controls.Remove(host);
                    host.Dispose();
                }));
            (_atem, _atemHost) = (null, null);
        }
    }

    // Docked from the back: the caption strip (when there is one) first, then this row, then what fills the column.
    private void KeepUnderStrip(Control column, Control row)
    {
        if (row.Parent != column) return;
        column.Controls.SetChildIndex(row, column.Controls.Count - 1);
        if (_captionStripHost is { } strip && strip.Parent == column) column.Controls.SetChildIndex(strip, column.Controls.Count - 1);
    }
}
