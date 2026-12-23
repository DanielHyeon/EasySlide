using System;
using System.Collections.Generic;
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

    [Fact]
    public void WithoutASessionTheMainWindowChecksNothing()
    {
        Assert.Null(FrmMain.LicenceSession);
        Assert.Same(LicenceGate.Off, FrmMain.Licence.Gate);
    }
}
