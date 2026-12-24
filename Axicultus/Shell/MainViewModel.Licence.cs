using System;
using System.IO;
using System.Linq;
using Axicultus.Licensing;
using Axicultus.Wpf.Controls;
using Axicultus.Wpf.Media;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Axicultus.Wpf.Shell;

// a114: what the licence of this PC lets the operator do. LicenceGate has the table and LicenceText the sentences; here is
// where they are asked and shown. A refusal comes before anything changes: no window opens, no item is prepared.
public partial class MainViewModel
{
    internal static readonly TimeSpan LicenceRefusalTime = TimeSpan.FromSeconds(10);

    private readonly LicenceSession _licence;
    private IDisposable? _licenceRefusalDelay;
    private bool _onlyOrderAllowed;

    // The item last prepared for the output was, before it was copied, a row of the open order. Beside _outputFormatSource,
    // which a turned page or an edited look replaces by a copy that is no row any more.
    private bool _outputFromOrder;

    /// <summary>The banner's lasting sentences; "" in the states without a banner.</summary>
    public string LicenceBannerText => LicenceText.Banner(_licence.Gate);

    /// <summary>Why the last send or edit was refused, for <see cref="LicenceRefusalTime"/>.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsLicenceBannerVisible))]
    private string _licenceRefusalText = "";

    public bool IsLicenceBannerVisible => LicenceBannerText.Length > 0 || LicenceRefusalText.Length > 0;

    public string LicenceBannerButtonText => LicenceText.Get("Licence", _licence.Gate.Banner == LicenceBannerKind.Blocked ? "Banner_SignIn" : "Banner_Details");

    /// <summary>
    /// Shows the licence's state as it is now: after the check of the start and after a registration. On the UI thread; a
    /// change that arrives when the window has gone does nothing.
    /// </summary>
    internal void ApplyLicence()
    {
        if (_disposed) return;
        ShowLicenceRefusal(""); // (it told of the state before)
        OnPropertyChanged(nameof(LicenceBannerText));
        OnPropertyChanged(nameof(IsLicenceBannerVisible));
        OnPropertyChanged(nameof(LicenceBannerButtonText));
        bool onlyOrder = OnlyOrderAllowed;
        if (onlyOrder && !_onlyOrderAllowed && !IsShowRunning) UnloadOutsideMedia();
        _onlyOrderAllowed = onlyOrder;
        NotifyCommandStates();
    }

    // The grace period.
    private bool OnlyOrderAllowed => _licence.Gate.Allows(LicenceAction.SendOrderItem) && !_licence.Gate.Allows(LicenceAction.SendOutsideOrder);

    // The player plays what is loaded, also into an audience window that opens later: a clip from the media tab goes, the
    // selected row's own comes back. A clip of a row stays as it is, also while it plays.
    private void UnloadOutsideMedia()
    {
        if (Queue.Any(row => row is { Kind: LiveItemKinds.Media, ContentPath.Length: > 0 } && string.Equals(row.ContentPath, Media.Source, StringComparison.OrdinalIgnoreCase))) return;
        Media.Unload();
        if (SelectedItem is { Kind: LiveItemKinds.Media, ContentPath: { Length: > 0 } path } row) Media.Load(GetItemMediaRequest(row, path));
    }

    private bool IsFromOrder(LiveQueueItem item)
        => IndexOfReference(item) >= 0 || (_outputFromOrder && ReferenceEquals(item, OutputItem));

    // item: as it was before it was prepared for the output, or the output item itself.
    private bool RefuseSend(LiveQueueItem item)
        => !_licence.Gate.Allows(LicenceAction.SendOutsideOrder) && RefuseSend(IsFromOrder(item));

    private bool RefuseSend(bool fromOrder) => RefuseByLicence(fromOrder ? LicenceAction.SendOrderItem : LicenceAction.SendOutsideOrder);

    // A copy of the preview while the output is off sends nothing: the item waits in the output panel.
    private bool RefusePreviewSend(bool starts = false)
        => PreviewItem is { } item && (starts || _session.Current.State is LiveState.Active or LiveState.Hidden) && RefuseSend(item);

    /// <summary>True, with the reason shown, when nothing outside the order may be sent (a caption, an alert, the camera).</summary>
    internal bool RefuseOutsideSend() => RefuseSend(fromOrder: false);

    /// <summary>True, with the reason shown, when the service order and the list files may not be changed.</summary>
    internal bool RefuseListEdit() => RefuseByLicence(LicenceAction.EditLists);

    /// <summary>
    /// For the name given in the dialog of a template's save. While the lists may not be changed only a template's own file
    /// is written: another name could replace a service order. While they may, the name is not looked at.
    /// </summary>
    internal bool RefuseTemplateFile(string path)
        => !ListEditsAllowed && !Path.GetExtension(path).Equals(".est", StringComparison.OrdinalIgnoreCase) && RefuseListEdit();

    private bool ListEditsAllowed => _licence.Gate.Allows(LicenceAction.EditLists);

    // The first save of an order without a name, while edits are refused: the sentence says what works.
    private bool RefuseTakenListName(string name)
        => _worshipLists.ListNames().Contains(name.Trim(), StringComparer.OrdinalIgnoreCase) && Refuse(LicenceText.Get("Licence", "Refuse_Edit_NameTaken"));

    /// <summary><see cref="RefuseListEdit"/> for a change of the previewed item's look: only a row is of the order.</summary>
    internal bool RefusePreviewEdit() => PreviewItem is { } item && IndexOfReference(item) >= 0 && RefuseListEdit();

    private string _refusedNow = "";

    /// <summary>
    /// Runs what a window asks for; the reason when it was the licence that refused it, else "". Not <see cref="LicenceRefusalText"/>:
    /// that stands for a while, and what fails after it may have another reason.
    /// </summary>
    internal string RefusalOf(Action action)
    {
        _refusedNow = "";
        action();
        return _refusedNow;
    }

    private bool RefuseByLicence(LicenceAction action) => LicenceText.Refusal(_licence.Gate, action) is { } why && Refuse(why);

    private bool Refuse(string why)
    {
        _refusedNow = why;
        StatusText = why;
        ShowLicenceRefusal(why);
        NotifyCommandStates();
        return true;
    }

    private void ShowLicenceRefusal(string why)
    {
        _licenceRefusalDelay?.Dispose();
        _licenceRefusalDelay = null;
        LicenceRefusalText = why;
        if (why.Length > 0) _licenceRefusalDelay = _referenceAlertDelayScheduler(LicenceRefusalTime, () => ShowLicenceRefusal(""));
    }
}
