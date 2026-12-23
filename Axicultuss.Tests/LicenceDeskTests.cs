using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using Axicultus.Licensing;
using Axicultus.Module;
using Xunit;

namespace Axicultus.Tests;

/// <summary>a114: the one class that says what the licence allows in the main window.</summary>
public sealed class LicenceDeskTests
{
    internal static LicenceGate Gate(LicenceGateKind kind) => kind switch
    {
        LicenceGateKind.Off => LicenceGate.Off,
        LicenceGateKind.Checking => LicenceGate.Checking,
        _ => LicenceGate.Of(new LicenceCheckResult(Enum.Parse<LicenceCheckKind>(kind.ToString())) { DaysLeft = 5, Plan = "standard" }),
    };

    [Theory]
    [InlineData(LicenceGateKind.Off, true, true, true)]
    [InlineData(LicenceGateKind.Checking, false, false, true)]
    [InlineData(LicenceGateKind.Valid, true, true, true)]
    [InlineData(LicenceGateKind.Warning, true, true, true)]
    [InlineData(LicenceGateKind.Grace, true, false, false)]
    [InlineData(LicenceGateKind.Locked, false, false, false)]
    [InlineData(LicenceGateKind.NotRegistered, false, false, true)]
    [InlineData(LicenceGateKind.NotThisPc, false, false, true)]
    [InlineData(LicenceGateKind.HardwareUnreadable, false, false, true)]
    public void EachStateAllowsItsActionsAndTellsEachRefusalOnce(LicenceGateKind kind, bool order, bool outside, bool edits)
    {
        var gate = Gate(kind);
        var desk = new LicenceDesk(() => gate);
        var told = new List<string>();
        desk.Refused += told.Add;

        Assert.Equal(order, desk.AllowsSending(ItemSource.WorshipList, 1));
        Assert.Equal(outside, desk.AllowsSending(ItemSource.SongsList, 0));
        Assert.Equal(edits, desk.Allows(LicenceAction.EditLists));

        var expected = new List<string>();
        foreach (var (allowed, action) in new[] { (order, LicenceAction.SendOrderItem), (outside, LicenceAction.SendOutsideOrder), (edits, LicenceAction.EditLists) })
            if (!allowed) expected.Add(LicenceText.Refusal(gate, action)!);
        Assert.Equal(expected, told);
    }

    // The grace period sends the open order only.
    [Theory]
    [InlineData(ItemSource.WorshipList, 3, true)]
    [InlineData(ItemSource.WorshipList, 0, false)] // its row was removed from the order
    [InlineData(ItemSource.PraiseBook, 3, false)] // a praise book entry has a number too
    [InlineData(ItemSource.HolyBible, 0, false)]
    [InlineData(ItemSource.TextFile, 1, false)]
    public void AnItemOfTheOrderHasTheOrderAsSourceAndANumber(ItemSource source, int number, bool allowed) =>
        Assert.Equal(allowed, new LicenceDesk(() => Gate(LicenceGateKind.Grace)).AllowsSending(source, number));

    [Fact]
    public void ARefusalGivesItsSentenceBackAndAnAllowedActionNothing()
    {
        var desk = new LicenceDesk(() => Gate(LicenceGateKind.Grace));
        Assert.Equal(LicenceText.Refusal(desk.Gate, LicenceAction.SendOutsideOrder), desk.Refuse(LicenceAction.SendOutsideOrder));
        Assert.Null(desk.Refuse(LicenceAction.SendOrderItem));
    }

    // (one test for both: the session is one for the process)
    [Fact]
    public void TheMainWindowChecksNothingUntilTheProgramStartsTheLicence()
    {
        Assert.Null(FrmMain.LicenceSession);
        Assert.Same(LicenceGate.Off, FrmMain.Licence.Gate);
        string folder = Path.Combine(Path.GetTempPath(), "LicenceDeskTests-" + Guid.NewGuid().ToString("N"));
        var keys = new Dictionary<string, string> { ["test-1"] = "BB4YUy_UdUwC8wQdnHXOszuD_9gax85P6ILMscmLxYlupGwxHE4v9A3ZajZT5uRURdMt_khuztdcepDGoYiBwKM" }; // (a test key)
        using var read = new ManualResetEventSlim();
        using var checkedNow = new ManualResetEventSlim();
        using var session = new LicenceSession(new LicenceCheckOptions(new Uri("http://127.0.0.1:9/"), keys), folder, () => { read.Wait(TimeSpan.FromSeconds(10)); return null; });
        session.Changed += checkedNow.Set;
        try
        {
            Program.StartLicence(session); // returns while the hardware is still being read
            Assert.Equal(LicenceGateKind.Checking, FrmMain.Licence.Gate.Kind);
            read.Set();
            Assert.True(checkedNow.Wait(TimeSpan.FromSeconds(10)));
            Assert.Equal(LicenceGateKind.HardwareUnreadable, FrmMain.Licence.Gate.Kind);
        }
        finally
        {
            FrmMain.LicenceSession = null;
            if (Directory.Exists(folder)) Directory.Delete(folder, true);
        }
    }
}
