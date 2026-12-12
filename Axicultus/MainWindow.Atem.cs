using System;
using System.IO;
using System.Windows;
using Axicultus.Atem;
using Axicultus.Wpf.Settings;
using Axicultus.Wpf.Support;
using Microsoft.Extensions.DependencyInjection;

namespace Axicultus.Wpf;

// a052: the ATEM camera buttons, with the app's theme: on the caption strip's line (a081), or in the output column's own
// row (AtemHost) while there is no strip.
public partial class MainWindow
{
    /// <summary>The ATEM camera buttons once the window has loaded (the harness reads them).</summary>
    internal AtemCameraSwitch? Atem { get; private set; }

    // The caption tab's host (the last tab's: another worship list makes a new one), told of the switch once it is made.
    private Captions.MainViewModelCaptionHost? _captionHostApp;

    private void StartAtem(object sender, RoutedEventArgs e)
    {
        Loaded -= StartAtem;
        try
        {
            // the folder of the settings file in use, as the caption files' (App.ConfigureServices)
            var settings = _services.GetRequiredService<SettingsServiceOptions>();
            string folder = Path.GetDirectoryName(Path.GetFullPath(settings.SettingsFilePath))!;
            // Failures to the error log (as the captions' errors); the state's ordinary changes as the app's other routine
            // diagnostics (Debug): a run without an error leaves no error log.
            var atem = new AtemCameraSwitch(folder, (line, failure) =>
            {
                if (failure) OperationalErrorLog.Default.Write("ATEM", line);
                else System.Diagnostics.Debug.WriteLine("ATEM: " + line);
            });
            Atem = atem;
            Closed += (_, _) => atem.Dispose();
            if (_atemPool != null) _atemPool.Output = atem.Stills; // (the caption tab opened first)
            if (_captionHostApp != null) _captionHostApp.Atem = atem; // (its "ATEM captions" card and ATEM chip)
            atem.Row.StatusDotShown = _captionConsole?.Strip.CaptionTab.IsChecked != true;
            PlaceAtemRow(); // (a click on it leaves the keyboard where it was: its buttons take no focus)
        }
        catch (Exception ex) { OperationalErrorLog.Default.Write("ATEM", ex); }
    }

    // The caption strip that holds the ATEM row, if one does.
    private Captions.CaptionTabStrip? _atemStrip;

    // a082: the live header's output buttons (camera, microphone, black screen, clear, show) on the caption strip's line while
    // there is one, on both tabs; back in the header without one. Their bindings stay on the main view model.
    private (System.Windows.Controls.Panel Home, int At)? _outputButtonsHome;
    private void PlaceOutputButtons()
    {
        var row = ClassicOutputTopStrip;
        if (row.Parent is System.Windows.Controls.Panel home) { _outputButtonsHome ??= (home, home.Children.IndexOf(row)); home.Children.Remove(row); }
        else if (row.Parent is System.Windows.Controls.ContentControl slot) slot.Content = null;
        row.DataContext = _viewModel;
        if (_captionConsole?.Strip is { } strip) strip.Output = row;
        else if (_outputButtonsHome is { } at) at.Home.Children.Insert(Math.Min(at.At, at.Home.Children.Count), row);
    }

    // a081: the ATEM row on the caption strip's line (the live and caption tabs') while there is a strip, else in its own
    // row (AtemHost). Called when the row is made and when a strip comes or goes.
    private void PlaceAtemRow()
    {
        if (Atem is not { } atem) return;
        var strip = _captionConsole?.Strip;
        if (_atemStrip != null && _atemStrip != strip) _atemStrip.Atem = null;
        AtemHost.Content = null;
        if (strip != null) strip.Atem = atem.Row;
        else AtemHost.Content = atem.Row;
        _atemStrip = strip;
    }
}
