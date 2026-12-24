using System;
using System.Globalization;
using System.Linq;
using Axicultus.Licensing;
using FluentAssertions;
using Xunit;
using static Axicultus.Wpf.Tests.Licensing.LicenceGateTests;

namespace Axicultus.Wpf.Tests.Licensing;

/// <summary>The sentences for the operator, in both languages.</summary>
public sealed class LicenceTextTests
{
    private static readonly LicenceGateKind[] Kinds = Enum.GetValues<LicenceGateKind>();

    // Says it in English, then in Korean; each time with the text of a key in the same language.
    private static void InBothLanguages(Action check)
    {
        var before = CultureInfo.CurrentUICulture;
        try
        {
            foreach (string language in new[] { "en", "ko" })
            {
                CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(language);
                check();
            }
        }
        finally { CultureInfo.CurrentUICulture = before; }
    }

    private static string Text(string key, params object?[] args) => LicenceText.Format("Licence", key, args);

    private static LicenceGate Gate(LicenceCheckKind kind, Func<LicenceCheckResult, LicenceCheckResult>? with = null) =>
        LicenceGate.Of(with?.Invoke(new(kind)) ?? new(kind));

    // A text that is not found is shown as its key in brackets.
    private static void IsFound(string text) => text.Should().NotBeNullOrWhiteSpace().And.NotContain("[Licence.").And.NotContain("{");

    [Fact]
    public void TheTextsAreFoundAndDifferByLanguage()
    {
        LicenceText.Catalog.Manager("Licence").GetString("Window_Title", CultureInfo.GetCultureInfo("en")).Should().Be("Licence");
        LicenceText.Catalog.Manager("Licence").GetString("Window_Title", CultureInfo.GetCultureInfo("ko")).Should().Be("사용권");
    }

    [Fact]
    public void EveryKindHasAStateLine() => InBothLanguages(() =>
    {
        foreach (var kind in Kinds) IsFound(LicenceText.State(GateOf(kind)));
    });

    [Fact]
    public void ABannerHasATextExactlyWhenTheGateShowsOne() => InBothLanguages(() =>
    {
        foreach (var kind in Kinds)
            if (GateOf(kind).Banner == LicenceBannerKind.None) LicenceText.Banner(GateOf(kind)).Should().BeEmpty();
            else IsFound(LicenceText.Banner(GateOf(kind)));
    });

    [Fact]
    public void TheDaysLeftAreInTheBannerAndTheStateLine() => InBothLanguages(() =>
    {
        LicenceText.Banner(Gate(LicenceCheckKind.Grace, r => r with { DaysLeft = 3 })).Should().Contain("3");
        LicenceText.Banner(Gate(LicenceCheckKind.Warning, r => r with { DaysLeft = 5 })).Should().Contain("5");
        LicenceText.State(Gate(LicenceCheckKind.Grace, r => r with { DaysLeft = 3 })).Should().Contain("3");
        LicenceText.State(Gate(LicenceCheckKind.Warning, r => r with { DaysLeft = 5 })).Should().Contain("5");
        LicenceText.State(Gate(LicenceCheckKind.Valid, r => r with { DaysLeft = 20 })).Should().Contain("20");
    });

    // A gate that is locked may still carry a number.
    [Fact]
    public void TheDaysLeftAreANumberOnlyWhereDaysCount()
    {
        foreach (var kind in Enum.GetValues<LicenceCheckKind>())
            LicenceText.DaysLeft(Gate(kind, r => r with { DaysLeft = 5 })).Should()
                .Be(kind is LicenceCheckKind.Valid or LicenceCheckKind.Warning or LicenceCheckKind.Grace ? "5" : "", kind.ToString());
        LicenceText.DaysLeft(LicenceGate.Off).Should().BeEmpty();
        LicenceText.DaysLeft(LicenceGate.Checking).Should().BeEmpty();
    }

    [Fact]
    public void ASaveUnderATakenNameSaysWhatWorks() => InBothLanguages(() =>
    {
        IsFound(Text("Refuse_Edit_NameTaken"));
        Text("Refuse_Edit_NameTaken").Should().Contain(CultureInfo.CurrentUICulture.Name == "en" ? "a name that is not used yet" : "아직 쓰지 않은 이름");
    });

    // "Connect to the internet" helps only when the server gave no answer.
    [Theory]
    [InlineData(LicenceCheckKind.Warning)]
    [InlineData(LicenceCheckKind.Grace)]
    [InlineData(LicenceCheckKind.Locked)]
    public void TheBannerSaysWhatHelps(LicenceCheckKind kind) => InBothLanguages(() =>
    {
        string offline = LicenceText.Banner(Gate(kind));
        offline.Should().Be(Text("Banner_" + kind, 0));

        LicenceText.Banner(Gate(kind, r => r with { ServerAnswered = true, RefusalCode = "subscription_ended" }))
            .Should().Be(Text($"Banner_{kind}_Reason", 0, Text("Error_subscription_ended")));
        LicenceText.Banner(Gate(kind, r => r with { AnswerRejected = true }))
            .Should().Be(Text($"Banner_{kind}_Reason", 0, Text("Detail_AnswerRejected")));
        LicenceText.Banner(Gate(kind, r => r with { UnreadableKinds = ["disk"] }))
            .Should().Contain(Text("Kind_disk")).And.NotBe(offline);
        LicenceText.Banner(Gate(kind, r => r with { ServerAnswered = true }))
            .Should().Be(Text($"Banner_{kind}_Online", 0)).And.NotBe(offline);
        offline.Should().Contain(CultureInfo.CurrentUICulture.Name == "en" ? "Connect to the internet" : "인터넷에 연결");
    });

    // The licence may have weeks left: what is wrong is the clock. What the server said is in the details.
    [Theory]
    [InlineData(LicenceCheckKind.Grace)]
    [InlineData(LicenceCheckKind.Locked)]
    public void AClockSetBackIsNamedAndNotAnEndedLicence(LicenceCheckKind kind)
    {
        var plain = Gate(kind, r => r with { DaysLeft = 4, ClockSetBack = true });
        var refused = Gate(kind, r => r with
        {
            DaysLeft = 4, ClockSetBack = true, ServerAnswered = true, RefusalCode = "subscription_ended",
        });
        var rejected = Gate(kind, r => r with { DaysLeft = 4, ClockSetBack = true, AnswerRejected = true });
        InBothLanguages(() =>
        {
            bool english = CultureInfo.CurrentUICulture.Name == "en";
            foreach (var gate in new[] { plain, refused, rejected })
                foreach (string text in new[] { LicenceText.Banner(gate), LicenceText.State(gate) })
                {
                    IsFound(text);
                    text.Should().Contain(english ? "clock" : "PC 시계").And.Contain(english ? "internet" : "인터넷")
                        .And.NotContain(english ? "has ended" : "끝났").And.NotContain(english ? "has ended" : "끝나");
                    if (kind == LicenceCheckKind.Grace) text.Should().Contain("4");
                }
            LicenceText.Details(refused).Should().Contain(Text("Detail_Refused", Text("Error_subscription_ended")));
            LicenceText.Details(rejected).Should().Contain(Text("Detail_AnswerRejected"));
        });
    }

    [Theory]
    [InlineData(LicenceAction.SendOrderItem)]
    [InlineData(LicenceAction.SendOutsideOrder)]
    [InlineData(LicenceAction.EditLists)]
    public void ARefusalOnALockedPcSaysWhyTheServerRefusedAndPromisesNoSignIn(LicenceAction action) => InBothLanguages(() =>
    {
        foreach (string code in new[] { "subscription_ended", "internal" })
            foreach (bool clockSetBack in new[] { false, true }) // the reason of the server comes before the clock
            {
                string text = LicenceText.Refusal(Gate(LicenceCheckKind.Locked,
                    r => r with { ServerAnswered = true, RefusalCode = code, ClockSetBack = clockSetBack }), action)!;
                IsFound(text);
                text.Should().Be(Text("Refuse_Locked_Reason", Text("Error_" + code))).And.Contain(Text("Error_" + code));
            }
        LicenceText.Refusal(Gate(LicenceCheckKind.Locked), action)
            .Should().Be(Text(action == LicenceAction.EditLists ? "Refuse_Edit_Locked" : "Refuse_Send_Locked"));
        // In the grace the order can still be sent, whatever the server said.
        LicenceText.Refusal(Gate(LicenceCheckKind.Grace, r => r with { RefusalCode = "subscription_ended" }), LicenceAction.EditLists)
            .Should().Be(Text("Refuse_Edit_Grace"));
    });

    // The licence may have weeks left: a sign-in does not help, the right time does.
    [Theory]
    [InlineData(LicenceAction.SendOrderItem)]
    [InlineData(LicenceAction.SendOutsideOrder)]
    [InlineData(LicenceAction.EditLists)]
    public void ARefusalOnAPcLockedByItsClockNamesTheClock(LicenceAction action) => InBothLanguages(() =>
    {
        bool english = CultureInfo.CurrentUICulture.Name == "en";
        string text = LicenceText.Refusal(Gate(LicenceCheckKind.Locked, r => r with { ClockSetBack = true }), action)!;
        IsFound(text);
        text.Should().Be(Text("Refuse_Locked_Clock"))
            .And.Contain(english ? "clock" : "PC 시계").And.Contain(english ? "internet" : "인터넷")
            .And.NotContain(english ? "has ended" : "끝나").And.NotContain(english ? "Sign in" : "로그인");
    });

    [Fact]
    public void ARefusalHasATextExactlyWhenTheGateForbids() => InBothLanguages(() =>
    {
        foreach (var kind in Kinds)
            foreach (var action in Enum.GetValues<LicenceAction>())
                if (GateOf(kind).Allows(action)) LicenceText.Refusal(GateOf(kind), action).Should().BeNull();
                else IsFound(LicenceText.Refusal(GateOf(kind), action)!);
    });

    [Theory]
    [InlineData(LicenceGateKind.Grace, LicenceAction.SendOutsideOrder, "Refuse_Outside_Grace")]
    [InlineData(LicenceGateKind.Grace, LicenceAction.EditLists, "Refuse_Edit_Grace")]
    [InlineData(LicenceGateKind.Locked, LicenceAction.EditLists, "Refuse_Edit_Locked")]
    [InlineData(LicenceGateKind.Locked, LicenceAction.SendOrderItem, "Refuse_Send_Locked")]
    [InlineData(LicenceGateKind.Checking, LicenceAction.SendOrderItem, "Refuse_Send_Checking")]
    [InlineData(LicenceGateKind.NotThisPc, LicenceAction.SendOutsideOrder, "Refuse_Send_NotThisPc")]
    public void TheRefusalIsThatOfTheStateAndTheAction(LicenceGateKind kind, LicenceAction action, string key) =>
        LicenceText.Refusal(GateOf(kind), action).Should().Be(Text(key));

    [Fact]
    public void EveryErrorCodeOfTheServiceHasItsOwnText() => InBothLanguages(() =>
    {
        foreach (string code in new[]
                 {
                     "bad_credentials", "not_signed_in", "not_allowed", "name_missing", "name_too_long", "name_invalid",
                     "hardware_too_few", "hardware_invalid", "no_subscription", "subscription_ended", "device_limit",
                     "over_device_limit", "body_invalid", "internal", "device_unknown", "hardware_mismatch",
                 })
        {
            IsFound(LicenceText.Error(code));
            LicenceText.Error(code).Should().NotBe(Text("Error_Other", code));
        }
        LicenceText.Error("release_limit").Should().Be(Text("Error_Other", "release_limit")).And.Contain("release_limit");
    });

    [Fact]
    public void TheSentenceAfterARegistration() => InBothLanguages(() =>
    {
        static LicenceCheckResult Result(LicenceCheckKind kind) => new(kind) { ServerAnswered = true };
        static string After(LicenceCheckResult result, bool applied) =>
            LicenceText.Registration(result, applied ? LicenceGate.Of(result) : GateOf(LicenceGateKind.Locked));

        LicenceText.Registration(null, LicenceGate.Off).Should().Be(Text("State_Off"));
        After(Result(LicenceCheckKind.Valid), applied: true).Should().Be(Text("Register_Done"));
        After(Result(LicenceCheckKind.Warning), applied: true).Should().Be(Text("Register_Done"));
        // Not in use yet, or in use and of no help: the next start asks the server again.
        After(Result(LicenceCheckKind.Valid), applied: false).Should().Be(Text("Register_DoneRestart"));
        After(Result(LicenceCheckKind.Locked), applied: true).Should().Be(Text("Register_DoneRestart"));
        After(Result(LicenceCheckKind.Valid) with { StoreNotWritten = true }, applied: true).Should().Be(Text("Register_NotSaved"));
        After(Result(LicenceCheckKind.NotRegistered) with { RefusalCode = "bad_credentials" }, applied: false)
            .Should().Be(Text("Error_bad_credentials"));
        After(new(LicenceCheckKind.NotRegistered) { AnswerRejected = true }, applied: false).Should().Be(Text("Register_AnswerRejected"));
        After(new(LicenceCheckKind.NotRegistered), applied: false).Should().Be(Text("Register_NoAnswer"));
        After(new(LicenceCheckKind.HardwareUnreadable) { UnreadableKinds = ["disk", "os"] }, applied: false)
            .Should().Be(Text("Register_HardwareUnreadable", Text("Kind_disk") + ", " + Text("Kind_os")));
    });

    [Fact]
    public void TheDetailsNameWhatTheStartFound() => InBothLanguages(() =>
    {
        LicenceText.Details(LicenceGate.Off).Should().BeEmpty();
        LicenceText.Details(LicenceGate.Checking).Should().BeEmpty();
        LicenceText.Details(Gate(LicenceCheckKind.NotRegistered)).Should().BeEmpty();
        LicenceText.Details(Gate(LicenceCheckKind.Valid, r => r with { ServerAnswered = true })).Should().BeEmpty();
        LicenceText.Details(Gate(LicenceCheckKind.Valid)).Should().Equal(Text("Detail_NoAnswer"));
        LicenceText.Details(Gate(LicenceCheckKind.Locked)).Should().Equal(Text("Detail_NoAnswer_Locked")); // no licence is in use
        LicenceText.Details(Gate(LicenceCheckKind.Valid, r => r with { ServerAnswered = true, RefusalCode = "device_unknown" }))
            .Should().Equal(Text("Detail_Refused", Text("Error_device_unknown")));
        LicenceText.Details(Gate(LicenceCheckKind.Valid, r => r with { AnswerRejected = true }))
            .Should().Equal(Text("Detail_AnswerRejected"));
        // The server was not asked, so it is not said that it gave no answer.
        LicenceText.Details(Gate(LicenceCheckKind.Valid, r => r with { UnreadableKinds = ["disk"] }))
            .Should().Equal(Text("Detail_Unreadable", Text("Kind_disk")));
        LicenceText.Details(Gate(LicenceCheckKind.Valid,
                r => r with { ServerAnswered = true, ClockSetBack = true, StoreNotWritten = true }))
            .Should().Equal(Text("Detail_ClockSetBack"), Text("Detail_StoreNotWritten"));
    });

    [Fact]
    public void EveryPlanAndEveryHardwareKindHasAName() => InBothLanguages(() =>
    {
        foreach (string plan in new[] { "basic", "standard", "pro" })
        {
            IsFound(LicenceText.Plan(plan));
            LicenceText.Plan(plan).Should().NotBe(plan);
        }
        LicenceText.Plan("cathedral").Should().Be("cathedral");
        LicenceText.Plan(null).Should().BeEmpty();
        foreach (string kind in new[] { HardwareIdentity.Board, HardwareIdentity.Disk, HardwareIdentity.Os })
            IsFound(LicenceText.Get("Licence", "Kind_" + kind));
    });
}
