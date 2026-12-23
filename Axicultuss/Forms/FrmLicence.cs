#nullable enable
using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using Axicultus.Licensing;

namespace Axicultus;

/// <summary>
/// The licence window (a114): the state, and the sign-in that registers this PC. Owned by the main form and not modal.
/// The password is kept nowhere but in its box, which is emptied after the call.
/// </summary>
internal sealed class FrmLicence : Form
{
    private readonly LicenceSession? _session;
    private readonly Label _state = Line(), _plan = Line(), _daysLeft = Line(), _details = Line(), _answer = Line();
    private readonly TextBox _email = new() { Name = "email" };
    private readonly TextBox _password = new() { Name = "password", UseSystemPasswordChar = true };
    private readonly TextBox _pcName = new() { Name = "pcName", Text = Environment.MachineName };
    private readonly Button _register = new() { Name = "register", Text = Get("Window_Register"), AutoSize = true, Enabled = false };
    private readonly Button _close = new() { Name = "close", Text = Get("Window_Close"), AutoSize = true, DialogResult = DialogResult.Cancel };
    private bool _busy;

    internal FrmLicence(LicenceSession? session)
    {
        _session = session;
        Text = Get("Window_Title");
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = MinimizeBox = ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Padding = new Padding(LogicalToDeviceUnits(12));

        var table = new TableLayoutPanel { ColumnCount = 2, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Dock = DockStyle.Fill };
        void Row(string label, Control value)
        {
            value.Width = LogicalToDeviceUnits(360);
            value.Margin = new Padding(LogicalToDeviceUnits(3));
            if (value is TextBox) value.AccessibleName = Get(label);
            table.Controls.Add(new Label { Text = Get(label), AutoSize = true, Margin = value.Margin, Anchor = AnchorStyles.Left });
            table.Controls.Add(value);
        }
        void Whole(Control value)
        {
            value.Margin = new Padding(LogicalToDeviceUnits(3));
            table.Controls.Add(value);
            table.SetColumnSpan(value, 2);
        }

        Row("Window_State", _state);
        Row("Window_Plan", _plan);
        Row("Window_DaysLeft", _daysLeft);
        Whole(_details);
        if (session is { CanRegister: true }) // (no server to sign in at: the state only)
        {
            Whole(new Label { Text = Get("Window_SignInHeading"), AutoSize = true, Font = new Font(Font, FontStyle.Bold) });
            Row("Window_Email", _email);
            Row("Window_Password", _password);
            Row("Window_PcName", _pcName);
            Whole(_register);
            Whole(_answer);
            AcceptButton = _register;
            foreach (var box in new[] { _email, _password, _pcName }) box.TextChanged += (_, _) => EnableInputs();
            _register.Click += Register_Click;
        }
        Whole(_close);
        CancelButton = _close;
        _close.Click += (_, _) => Close();
        Controls.Add(table);
        ShowState();
    }

    private static Label Line() => new() { AutoSize = true, UseMnemonic = false, Anchor = AnchorStyles.Left };

    private static string Get(string key) => LicenceText.Get("Licence", key);

    internal void ShowState()
    {
        var gate = _session?.Gate ?? LicenceGate.Off;
        _state.Text = LicenceText.State(gate);
        _plan.Text = LicenceText.Plan(gate.Result?.Plan);
        _daysLeft.Text = gate.Kind is LicenceGateKind.Valid or LicenceGateKind.Warning or LicenceGateKind.Grace ? gate.DaysLeft.ToString() : "";
        _details.Text = string.Join(Environment.NewLine, LicenceText.Details(gate));
        foreach (var line in new[] { _state, _plan, _daysLeft, _details }) line.MaximumSize = new Size(LogicalToDeviceUnits(480), 0);
        _answer.MaximumSize = new Size(LogicalToDeviceUnits(480), 0);
    }

    private async void Register_Click(object? sender, EventArgs e)
    {
        if (_busy || _session is null) return;
        SetBusy(true);
        _answer.Text = Get("Window_Working");
        var result = await _session.RegisterAsync(_email.Text.Trim(), _password.Text, _pcName.Text.Trim()); // (never throws)
        if (IsDisposed) return; // the program was closed meanwhile
        _password.Clear();
        SetBusy(false);
        ShowState();
        _answer.Text = LicenceText.Registration(result, _session.Gate);
        ActiveControl = _password; // (the box in use was switched off)
    }

    private void SetBusy(bool busy)
    {
        _busy = busy;
        UseWaitCursor = busy;
        _close.Enabled = !busy;
        EnableInputs();
    }

    private void EnableInputs()
    {
        _email.Enabled = _password.Enabled = _pcName.Enabled = !_busy;
        _register.Enabled = !_busy && _email.Text.Trim() != "" && _password.Text != "" && _pcName.Text.Trim() != "";
    }

    // Closed by the operator only when no answer is due. The program's own close is never held up.
    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (_busy && e.CloseReason == CloseReason.UserClosing) e.Cancel = true;
        base.OnFormClosing(e);
    }
}
