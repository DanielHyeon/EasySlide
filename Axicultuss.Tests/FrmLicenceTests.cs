using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using Axicultus.Licensing;
using Xunit;

namespace Axicultus.Tests;

/// <summary>a114: the licence window. No server is called: the made-up PC has no readable hardware.</summary>
public sealed class FrmLicenceTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "FrmLicenceTests-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_folder)) Directory.Delete(_folder, true);
    }

    private static T Named<T>(Form form, string name) where T : Control => form.Controls.Find(name, true).OfType<T>().SingleOrDefault();

    private static bool Shows(Form form, string text) => All(form).OfType<Label>().Any(label => label.Text == text);

    private static IEnumerable<Control> All(Control parent) => parent.Controls.Cast<Control>().SelectMany(child => All(child).Prepend(child));

    private static FrmLicence Open(LicenceSession session)
    {
        var form = new FrmLicence(session) { StartPosition = FormStartPosition.Manual, Location = new(-32000, -32000) };
        form.Show();
        return form;
    }

    private static void Pump(Func<bool> done)
    {
        for (var watch = Stopwatch.StartNew(); !done() && watch.ElapsedMilliseconds < 5000; Thread.Sleep(5)) Application.DoEvents();
        Assert.True(done());
    }

    [Theory]
    [InlineData(LicenceGateKind.Off)]
    [InlineData(LicenceGateKind.Valid)]
    [InlineData(LicenceGateKind.Warning)]
    [InlineData(LicenceGateKind.Grace)]
    [InlineData(LicenceGateKind.Locked)]
    public void ItShowsTheStateAndNoSignInWithoutAServer(LicenceGateKind kind) => MonitorPresentationTests.RunOnSta(() =>
    {
        var gate = LicenceDeskTests.Gate(kind);
        using var form = Open(LicenceSession.Fixed(gate));
        Assert.True(Shows(form, LicenceText.State(gate)));
        if (kind != LicenceGateKind.Off) Assert.True(Shows(form, LicenceText.Plan("standard")));
        Assert.Equal(kind is LicenceGateKind.Valid or LicenceGateKind.Warning or LicenceGateKind.Grace, Shows(form, "5"));
        Assert.Null(Named<TextBox>(form, "password"));
        Assert.Null(Named<Button>(form, "register"));
    });

    [Fact]
    public void ARegistrationHoldsTheWindowOpenThenEmptiesThePasswordAndSaysTheResult() => MonitorPresentationTests.RunOnSta(() =>
    {
        const string publicKey = "BB4YUy_UdUwC8wQdnHXOszuD_9gax85P6ILMscmLxYlupGwxHE4v9A3ZajZT5uRURdMt_khuztdcepDGoYiBwKM"; // (a test key)
        using var answer = new ManualResetEventSlim();
        using var session = new LicenceSession(new LicenceCheckOptions(new Uri("http://127.0.0.1:9/"), new Dictionary<string, string> { ["test-1"] = publicKey }),
            _folder, () => { answer.Wait(TimeSpan.FromSeconds(10)); return null; });
        using var form = Open(session);
        var (email, password, pcName) = (Named<TextBox>(form, "email"), Named<TextBox>(form, "password"), Named<TextBox>(form, "pcName"));
        var (register, close) = (Named<Button>(form, "register"), Named<Button>(form, "close"));
        Assert.True(password.UseSystemPasswordChar);
        Assert.Equal(Environment.MachineName, pcName.Text);
        Assert.False(register.Enabled); // nothing typed yet
        email.Text = "member@example.org";
        Assert.False(register.Enabled);
        password.Text = "secret";
        Assert.True(register.Enabled);
        pcName.Text = " ";
        Assert.False(register.Enabled);
        pcName.Text = "Booth";

        register.PerformClick();
        Assert.True(Shows(form, LicenceText.Get("Licence", "Window_Working")));
        Assert.All(new Control[] { email, password, pcName, register, close }, control => Assert.False(control.Enabled));
        form.Close();
        Assert.False(form.IsDisposed); // an answer is due

        answer.Set();
        Pump(() => close.Enabled);
        Assert.Equal("", password.Text);
        Assert.Equal("member@example.org", email.Text);
        Assert.False(register.Enabled);
        var unreadable = new LicenceCheckResult(LicenceCheckKind.HardwareUnreadable) { UnreadableKinds = ["board", "disk", "os"] };
        Assert.True(Shows(form, LicenceText.Registration(unreadable, session.Gate)));
        form.Close();
        Assert.True(form.IsDisposed);
    });
}
