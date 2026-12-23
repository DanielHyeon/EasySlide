using System;
using System.Linq;
using Axicultus.Licensing;
using FluentAssertions;
using Xunit;

namespace Axicultus.Wpf.Tests.Licensing;

/// <summary>The one table of what a state of the licence allows (openspec a114, design 1).</summary>
public sealed class LicenceGateTests
{
    internal static LicenceGate GateOf(LicenceGateKind kind) => kind switch
    {
        LicenceGateKind.Off => LicenceGate.Off,
        LicenceGateKind.Checking => LicenceGate.Checking,
        _ => LicenceGate.Of(new(Enum.Parse<LicenceCheckKind>(kind.ToString()))),
    };

    [Theory]
    [InlineData(LicenceGateKind.Off, true, true, true, LicenceBannerKind.None)]
    [InlineData(LicenceGateKind.Checking, false, false, true, LicenceBannerKind.None)]
    [InlineData(LicenceGateKind.Valid, true, true, true, LicenceBannerKind.None)]
    [InlineData(LicenceGateKind.Warning, true, true, true, LicenceBannerKind.Warning)]
    [InlineData(LicenceGateKind.Grace, true, false, false, LicenceBannerKind.Grace)]
    [InlineData(LicenceGateKind.Locked, false, false, false, LicenceBannerKind.Blocked)]
    [InlineData(LicenceGateKind.NotRegistered, false, false, true, LicenceBannerKind.Blocked)]
    [InlineData(LicenceGateKind.NotThisPc, false, false, true, LicenceBannerKind.Blocked)]
    [InlineData(LicenceGateKind.HardwareUnreadable, false, false, true, LicenceBannerKind.Blocked)]
    public void TheTableOfWhatIsAllowed(LicenceGateKind kind, bool order, bool outside, bool edit, LicenceBannerKind banner)
    {
        var gate = GateOf(kind);

        gate.Kind.Should().Be(kind);
        gate.Allows(LicenceAction.SendOrderItem).Should().Be(order);
        gate.Allows(LicenceAction.SendOutsideOrder).Should().Be(outside);
        gate.Allows(LicenceAction.EditLists).Should().Be(edit);
        gate.Banner.Should().Be(banner);
    }

    [Fact]
    public void EveryKindOfTheCheckHasTheGateOfItsName()
    {
        foreach (var kind in Enum.GetValues<LicenceCheckKind>())
            LicenceGate.Of(new(kind)).Kind.ToString().Should().Be(kind.ToString());
    }

    [Fact]
    public void AKindThatIsNotKnownHereAllowsNothing() =>
        LicenceGate.Of(new((LicenceCheckKind)99)).Kind.Should().Be(LicenceGateKind.Locked);

    [Fact]
    public void OffAndCheckingHaveNoResultAndNoDays()
    {
        foreach (var gate in new[] { LicenceGate.Off, LicenceGate.Checking })
        {
            gate.Result.Should().BeNull();
            gate.DaysLeft.Should().Be(0);
        }
    }

    [Fact]
    public void TheDaysAndTheResultAreThoseOfTheCheck()
    {
        var result = new LicenceCheckResult(LicenceCheckKind.Grace) { DaysLeft = 3 };

        LicenceGate.Of(result).DaysLeft.Should().Be(3);
        LicenceGate.Of(result).Result.Should().BeSameAs(result);
    }

    [Theory]
    [InlineData(LicenceGateKind.Valid, LicenceGateKind.Locked, true)]
    [InlineData(LicenceGateKind.Warning, LicenceGateKind.Valid, true)]
    [InlineData(LicenceGateKind.Grace, LicenceGateKind.Locked, true)]
    [InlineData(LicenceGateKind.Valid, LicenceGateKind.Checking, true)]
    [InlineData(LicenceGateKind.Locked, LicenceGateKind.Grace, false)] // the order could be sent
    [InlineData(LicenceGateKind.Grace, LicenceGateKind.NotRegistered, false)] // the lists could be changed
    [InlineData(LicenceGateKind.NotRegistered, LicenceGateKind.Grace, false)]
    [InlineData(LicenceGateKind.Grace, LicenceGateKind.Valid, false)]
    [InlineData(LicenceGateKind.Checking, LicenceGateKind.Valid, false)]
    public void AGateAllowsAllOfAnotherOnlyWhenNothingIsTakenAway(LicenceGateKind next, LicenceGateKind now, bool all)
    {
        GateOf(next).AllowsAllOf(GateOf(now)).Should().Be(all);
        var actions = Enum.GetValues<LicenceAction>();
        actions.All(action => GateOf(next).Allows(action) || !GateOf(now).Allows(action)).Should().Be(all);
    }

    [Fact]
    public void OnlyTheFourStatesOfALicenceHoldOne() =>
        Enum.GetValues<LicenceGateKind>().Where(kind => GateOf(kind).HoldsLicence).Should().Equal(
            LicenceGateKind.Valid, LicenceGateKind.Warning, LicenceGateKind.Grace, LicenceGateKind.Locked);
}
