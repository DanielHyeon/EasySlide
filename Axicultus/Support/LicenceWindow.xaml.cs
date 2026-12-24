using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Markup;
using Axicultus.Licensing;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Axicultus.Wpf.Support;

/// <summary>
/// The licence of this PC and the sign-in that registers it (a114). It reads the state the start check left: opening it
/// touches no file, no hardware and no server.
/// </summary>
public partial class LicenceWindow : Window
{
    private readonly LicenceSession _licence;
    private readonly LicenceWindowViewModel _viewModel;

    public LicenceWindow(LicenceSession licence)
    {
        _licence = licence;
        _viewModel = new LicenceWindowViewModel(licence);
        InitializeComponent();
        DataContext = _viewModel;
        licence.Changed += OnLicenceChanged;
    }

    /// <summary>Called after a registration that ended, whatever it brought: the main window shows the state.</summary>
    internal Action? Registered { get; set; }

    // (it can come on any thread)
    private void OnLicenceChanged() => Dispatcher.BeginInvoke(_viewModel.Refresh);

    private async void Register_Click(object sender, RoutedEventArgs e)
    {
        string password = Password.Password;
        Password.Clear(); // it is not kept, not even for a second try
        await _viewModel.RegisterAsync(password);
        Registered?.Invoke();
    }

    private void Password_Changed(object sender, RoutedEventArgs e) => _viewModel.HasPassword = Password.Password.Length > 0;

    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    // The answer of a sign-in (about 10 seconds at most) is seen. The main window closes this one all the same.
    protected override void OnClosing(CancelEventArgs e)
    {
        if (!_viewModel.IsIdle) e.Cancel = true;
        base.OnClosing(e);
    }

    protected override void OnClosed(EventArgs e)
    {
        _licence.Changed -= OnLicenceChanged;
        base.OnClosed(e);
    }
}

public sealed partial class LicenceWindowViewModel(LicenceSession licence) : ObservableObject
{
    public string State => LicenceText.State(licence.Gate);
    public bool HoldsLicence => licence.Gate.HoldsLicence;
    public string Plan => LicenceText.Plan(licence.Gate.Result?.Plan);
    public string DaysLeft => LicenceText.DaysLeft(licence.Gate);
    public IReadOnlyList<string> Details => LicenceText.Details(licence.Gate);
    public bool CanRegister => licence.CanRegister;

    /// <summary>The three boxes have a text: the sign-in can be sent (as in FrmLicence.EnableInputs).</summary>
    public bool IsFilled => HasPassword && Email.Trim().Length > 0 && PcName.Trim().Length > 0;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsFilled))]
    private string _email = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsFilled))]
    private string _pcName = Environment.MachineName;

    // (the password itself stays in its box)
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsFilled))]
    private bool _hasPassword;

    /// <summary>What became of the sign-in.</summary>
    [ObservableProperty]
    private string _message = "";

    [ObservableProperty]
    private bool _isIdle = true;

    internal void Refresh() => OnPropertyChanged(string.Empty); // every property

    internal async Task RegisterAsync(string password)
    {
        IsIdle = false; // (the button is off until the answer)
        Message = LicenceText.Get("Licence", "Window_Working");
        try
        {
            var result = await licence.RegisterAsync(Email.Trim(), password, PcName.Trim()); // (it does not throw)
            Message = LicenceText.Registration(result, licence.Gate);
        }
        finally { IsIdle = true; }
        Refresh();
    }
}

/// <summary>A text of the licence area, which both apps share: <c>{local:LicenceLabel Window_Email}</c>.</summary>
[MarkupExtensionReturnType(typeof(string))]
public sealed class LicenceLabelExtension(string key) : MarkupExtension
{
    public override object ProvideValue(IServiceProvider serviceProvider) => LicenceText.Get("Licence", key);
}
