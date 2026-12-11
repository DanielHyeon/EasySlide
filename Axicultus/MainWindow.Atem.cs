using System;
using System.IO;
using System.Windows;
using Axicultus.Atem;
using Axicultus.Wpf.Settings;
using Axicultus.Wpf.Support;
using Microsoft.Extensions.DependencyInjection;

namespace Axicultus.Wpf;

// a052: the ATEM camera buttons, the row of the output column under the caption strip (AtemHost), with the app's theme.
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
            AtemHost.Content = atem.Row; // (a click on it leaves the keyboard where it was: its buttons take no focus)
        }
        catch (Exception ex) { OperationalErrorLog.Default.Write("ATEM", ex); }
    }
}
