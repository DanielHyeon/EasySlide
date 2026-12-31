#nullable enable
using System;
using System.Drawing;
using System.Windows.Forms;
using Axicultus.Licensing;
using Axicultus.Localization;

namespace Axicultus;

// a114: the licence in the main window: who asks it (Licence), the banner under the menu and the licence window. The
// check itself runs in Axicultus.Core and never holds the window or a running show back.
public partial class FrmMain
{
    /// <summary>The licence state of this run, set by Program.StartLicence. Null (tests, harness): no check.</summary>
    internal static LicenceSession? LicenceSession;

    /// <summary>Asked before every send and every change of the service order or a list file.</summary>
    internal static readonly LicenceDesk Licence = new(() => LicenceSession?.Gate ?? LicenceGate.Off);

    /// <summary>How long a refusal is shown (ms), here and in the list window.</summary>
    internal const int LicenceRefusalTime = 10_000;

    private volatile bool _licenceReady; // the window has been painted: the banner may move its layout
    private string? _licenceRefusal; // shown in the banner in place of the state, for a few seconds
    private Timer? _licenceRefusalTimer;
    private Panel? _licenceBanner;
    private Label? _licenceBannerText;
    private Button? _licenceBannerButton;
    private FrmLicence? _licenceWindow;

    // From Form1_Load. The banner comes after the first paint: the saved splitter distances are those without it.
    private void WatchLicence()
    {
        Licence.Refused += ShowLicenceRefusal;
        Disposed += (_, _) =>
        {
            Licence.Refused -= ShowLicenceRefusal;
            _licenceRefusalTimer?.Dispose();
        };
        if (LicenceSession is { } session)
        {
            session.Changed += LicenceChanged;
            Disposed += (_, _) => session.Changed -= LicenceChanged;
        }
        void Once(object? sender, EventArgs e)
        {
            Application.Idle -= Once;
            _licenceReady = true;
            Guard("show the licence state", ApplyLicence);
        }
        Shown += (_, _) => Application.Idle += Once;
    }

    // On any thread, also after the close. Before the first paint it is left to Once, which reads the gate of that moment.
    private void LicenceChanged()
    {
        if (!_licenceReady || MainFormClosing || !IsHandleCreated) return;
        try { BeginInvoke(() => Guard("show the licence state", ApplyLicence)); }
        catch (InvalidOperationException) when (MainFormClosing || !IsHandleCreated) { }
    }

    /// <summary>The window follows the gate: format panels, banner and licence window. A running show is not touched.</summary>
    internal void ApplyLicence()
    {
        if (MainFormClosing) return;
        _licenceRefusalTimer?.Stop();
        _licenceRefusal = null; // said about the gate before
        EnableFormatPanels(_worshipMode);
        ShowLicenceBanner();
        _licenceWindow?.ShowState();
    }

    // The format panels write the list file on every click: off while the lists may not be changed (nothing is asked, so
    // no refusal is told; the banner says why). Only the save of a template, which changes no list, stays on.
    private void EnableFormatPanels(bool worshipMode)
    {
        DefPanel.Enabled = IndPanel.Enabled = worshipMode;
        bool edits = Licence.Gate.Allows(LicenceAction.EditLists);
        foreach (Control part in new Control[] { DefgroupBox1, DefgroupBox2, DefgroupBox3, DefApplyDefaultsBtn }) part.Enabled = edits;
        Def_LoadTemplate.Enabled = Ind_LoadTemplate.Enabled = edits;
        EnableItemFormatParts();
    }

    // What the previewed item allows (AllowIndividualFormat), kept to come back when the lists may be changed again.
    private bool _itemTakesFormat = true;
    private bool _itemHasFormat = true;

    private void EnableItemFormatParts()
    {
        bool edits = Licence.Gate.Allows(LicenceAction.EditLists);
        Ind_checkBox.Enabled = edits && _itemTakesFormat;
        foreach (Control part in new Control[] { IndgroupBox1, IndgroupBox2, IndgroupBox3, IndgroupBox4 }) part.Enabled = edits && _itemHasFormat;
        panelIndTemplate.Enabled = _itemHasFormat;
    }

    private void ShowLicenceRefusal(string sentence)
    {
        if (MainFormClosing) return;
        _kept = default; // (a send that is refused leaves no place for a later one, a141)
        _licenceRefusal = sentence;
        if (_licenceRefusalTimer == null)
        {
            _licenceRefusalTimer = new Timer { Interval = LicenceRefusalTime };
            _licenceRefusalTimer.Tick += (_, _) =>
            {
                _licenceRefusalTimer.Stop();
                _licenceRefusal = null;
                Guard("take the licence refusal off", ShowLicenceBanner);
            };
        }
        _licenceRefusalTimer.Stop(); // (the full time for each refusal)
        _licenceRefusalTimer.Start();
        Guard("show the licence refusal", ShowLicenceBanner);
    }

    private void ShowLicenceBanner()
    {
        if (MainFormClosing) return;
        var gate = Licence.Gate;
        string text = _licenceRefusal ?? LicenceText.Banner(gate);
        if (text == "")
        {
            HideLicenceBanner();
            return;
        }
        if (_licenceBanner == null) AddLicenceBanner();
        bool stops = _licenceRefusal != null || gate.Banner is LicenceBannerKind.Grace or LicenceBannerKind.Blocked;
        if (IsModernUiActive)
        {
            _licenceBanner!.BackColor = ModernUiPalette.SurfaceAlt;
            _licenceBanner.ForeColor = stops ? ModernUiPalette.Danger : ModernUiPalette.TextPrimary;
        }
        else
        {
            _licenceBanner!.BackColor = SystemColors.Info;
            _licenceBanner.ForeColor = SystemColors.InfoText;
        }
        _licenceBannerText!.Text = text;
        _licenceBannerButton!.Text = LicenceText.Get("Licence", gate.Banner == LicenceBannerKind.Blocked ? "Banner_SignIn" : "Banner_Details");
        _licenceBanner.Visible = true;
    }

    // Also before the splitter distances are saved: those of the layout without the banner.
    private void HideLicenceBanner()
    {
        if (_licenceBanner != null) _licenceBanner.Visible = false;
    }

    // One fixed height, two lines of text: the state's sentence and a refusal take each other's place without a move.
    private void AddLicenceBanner()
    {
        _licenceBannerText = new Label { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, AutoEllipsis = true, UseMnemonic = false };
        _licenceBannerButton = new Button { Dock = DockStyle.Right, Width = LogicalToDeviceUnits(110), UseVisualStyleBackColor = true, ForeColor = SystemColors.ControlText };
        _licenceBannerButton.Click += (_, _) => OpenLicenceWindow();
        _licenceBanner = new Panel
        {
            Name = "licenceBanner",
            Dock = DockStyle.Top,
            Visible = false,
            Height = Font.Height * 2 + LogicalToDeviceUnits(8),
            Padding = new Padding(LogicalToDeviceUnits(8), LogicalToDeviceUnits(3), LogicalToDeviceUnits(8), LogicalToDeviceUnits(3)),
        };
        _licenceBanner.Controls.Add(_licenceBannerText);
        _licenceBanner.Controls.Add(_licenceBannerButton);
        Controls.Add(_licenceBanner);
        Controls.SetChildIndex(_licenceBanner, Controls.GetChildIndex(menuStripMain)); // docked after the menu, before the rest
    }

    // Help > Licence...
    private void AddLicenceMenu()
    {
        var licence = new ToolStripMenuItem(MenuText.Help_Licence) { Name = "Menu_Licence" };
        licence.Click += (_, _) => OpenLicenceWindow();
        Menu_MainHelp.DropDownItems.Insert(Menu_MainHelp.DropDownItems.IndexOf(Menu_Register), licence);
    }

    /// <summary>The licence window, only on the operator's click. Not modal: a running show stays in reach.</summary>
    internal void OpenLicenceWindow()
    {
        if (_licenceWindow is { IsDisposed: false })
        {
            _licenceWindow.Activate();
            return;
        }
        _licenceWindow = new FrmLicence(LicenceSession);
        _licenceWindow.FormClosed += (_, _) => _licenceWindow = null;
        _licenceWindow.Show(this);
    }
}
