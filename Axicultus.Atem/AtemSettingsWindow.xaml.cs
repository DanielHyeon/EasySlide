using System;
using System.Windows;

namespace Axicultus.Atem;

/// <summary>The ATEM connection settings (a052), opened by the camera row's settings button. OK saves through the owner.</summary>
public partial class AtemSettingsWindow : Window
{
    private readonly Func<AtemSettings, bool> _save;

    /// <param name="save">Saves and applies the settings; false when they could not be saved (the window stays open).</param>
    internal AtemSettingsWindow(AtemSettings settings, Func<AtemSettings, bool> save)
    {
        InitializeComponent();
        _save = save;
        (settings.Mode switch { AtemMode.Usb => UsbChoice, AtemMode.Network => NetworkChoice, _ => NotUsedChoice }).IsChecked = true;
        AddressBox.Text = settings.Address;
    }

    // The row's words, but for "not used" without its hint to the settings button (this is the window it opened).
    internal void ShowStatus(AtemStatus? status) =>
        StatusText.Text = status is null ? AtemText.Get(nameof(AtemSettingsWindow), "StatusNotUsed") : AtemCameraRow.Describe(status);

    private void Ok_Click(object sender, RoutedEventArgs e)
    {
        var mode = NetworkChoice.IsChecked == true ? AtemMode.Network : UsbChoice.IsChecked == true ? AtemMode.Usb : AtemMode.NotUsed;
        string address = AddressBox.Text.Trim();
        // (the library's rule: an address it would not connect to is told here, before it is saved)
        if (mode == AtemMode.Network && NetworkAtemConnection.Dotted(address) is null) Tell(AtemText.Get(nameof(AtemSettingsWindow), "InvalidAddress"));
        else if (!_save(new AtemSettings(mode, address))) Tell(AtemText.Get(nameof(AtemSettingsWindow), "NotSaved"));
        else Close();
    }

    private void Tell(string error)
    {
        ErrorText.Text = error;
        ErrorText.Visibility = Visibility.Visible;
    }

    private void Cancel_Click(object sender, RoutedEventArgs e) => Close(); // (Esc too: IsCancel)
}
