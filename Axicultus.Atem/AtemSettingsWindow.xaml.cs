using System;
using System.Windows;

namespace Axicultus.Atem;

/// <summary>The ATEM connection settings (a052), opened by the camera row's settings button. OK saves through the owner.</summary>
public partial class AtemSettingsWindow : Window
{
    /// <summary>The church's ATEM, offered while no address is saved. Nothing connects to it before OK; the texts name it too.</summary>
    internal const string DefaultAddress = "192.168.5.245";

    private readonly Func<AtemSettings, bool> _save;

    /// <param name="save">Saves and applies the settings; false when they could not be saved (the window stays open).</param>
    internal AtemSettingsWindow(AtemSettings settings, Func<AtemSettings, bool> save)
    {
        InitializeComponent();
        _save = save;
        (settings.Mode switch { AtemMode.Usb => UsbChoice, AtemMode.Network => NetworkChoice, _ => NotUsedChoice }).IsChecked = true;
        AddressBox.Text = settings.Address.Length > 0 ? settings.Address : DefaultAddress;
        MaxHeight = SystemParameters.WorkArea.Height; // (with a section added it may be taller than a small screen: it scrolls)
        Closed += (_, _) => Extra.Content = null; // (the section is the captions' own: the next window takes it)
    }

    /// <summary>A section of another library under the connection (a077: the captions' "ATEM captions" card).</summary>
    public void AddSection(UIElement section) => Extra.Content = section;

    /// <summary>The section added, if any.</summary>
    public UIElement? Section => Extra.Content as UIElement;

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
