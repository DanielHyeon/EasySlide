using System.Collections.Generic;
using Axicultus.Licensing;
using FluentAssertions;
using Xunit;

namespace Axicultus.Wpf.Tests.Licensing;

/// <summary>
/// The vectors were printed by the server's own code (crates/licence of axicultus-cloud, key = 32 bytes of value 7):
/// what the server accepts and refuses, this reader must too.
/// </summary>
public class LicenceTokenTests
{
    private const string Key = TestLicences.PublicKey;

    // {"v":1,"kid":"test-1","church":"0196f1c8-0000-7000-8000-000000000001","device":"0196f1c8-0000-7000-8000-000000000002",
    //  "hardware":["a","b","c"],"plan":"standard","issued_at":1800000000,"expires_at":1801814400} (one line, no spaces)
    private const string V1Payload =
        "eyJ2IjoxLCJraWQiOiJ0ZXN0LTEiLCJjaHVyY2giOiIwMTk2ZjFjOC0wMDAwLTcwMDAtODAwMC0wMDAwMDAwMDAwMDEiLCJkZXZpY2UiOiIwMTk2ZjFjOC0wMDAwLTcwMDAtODAwMC0wMDAwMDAwMDAwMDIiLCJoYXJkd2FyZSI6WyJhIiwiYiIsImMiXSwicGxhbiI6InN0YW5kYXJkIiwiaXNzdWVkX2F0IjoxODAwMDAwMDAwLCJleHBpcmVzX2F0IjoxODAxODE0NDAwfQ";
    private const string V1Signature = "OHJ3pnmZ7GkhZmKYpJ2GClGY4V3531gUlB_2HKs1ruvokH9d0fhJX98xIk0cWWsAnFR4LOqRdjlrMA9qBrX8Xg";
    private const string V1 = V1Payload + "." + V1Signature;

    private const string V2aLastBitTurned = V1Payload + ".OHJ3pnmZ7GkhZmKYpJ2GClGY4V3531gUlB_2HKs1ruvokH9d0fhJX98xIk0cWWsAnFR4LOqRdjlrMA9qBrX8Xw";
    private const string V2bAYearMore =
        "eyJ2IjoxLCJraWQiOiJ0ZXN0LTEiLCJjaHVyY2giOiIwMTk2ZjFjOC0wMDAwLTcwMDAtODAwMC0wMDAwMDAwMDAwMDEiLCJkZXZpY2UiOiIwMTk2ZjFjOC0wMDAwLTcwMDAtODAwMC0wMDAwMDAwMDAwMDIiLCJoYXJkd2FyZSI6WyJhIiwiYiIsImMiXSwicGxhbiI6InN0YW5kYXJkIiwiaXNzdWVkX2F0IjoxODAwMDAwMDAwLCJleHBpcmVzX2F0IjoxODMzMzUwNDAwfQ."
        + V1Signature;
    private const string V2cOtherKey = V1Payload + ".6EftYjkNBLOZ-d8EL6AXXjyJdqB2M3FF8DNuv1_FodSLn_5f2JFJqEZ1eEH0jdQzQnFUs2cHpTJR1kh9pVj2pw";
    private const string V3aOtherHardware =
        "eyJ2IjoxLCJraWQiOiJ0ZXN0LTEiLCJjaHVyY2giOiIwMTk2ZjFjOC0wMDAwLTcwMDAtODAwMC0wMDAwMDAwMDAwMDEiLCJkZXZpY2UiOiIwMTk2ZjFjOC0wMDAwLTcwMDAtODAwMC0wMDAwMDAwMDAwMDIiLCJoYXJkd2FyZSI6WyJhIiwieCIsInkiXSwicGxhbiI6InN0YW5kYXJkIiwiaXNzdWVkX2F0IjoxODAwMDAwMDAwLCJleHBpcmVzX2F0IjoxODAxODE0NDAwfQ.hCNQoY8GFk7lKi5ELYiEgGQu_zeQNm-kzkjOMbZrNdKW8qoquztmVLx_1bmnPN6aKBWZbdhoFfg3zt_AlDcO_Q";
    private const string V3bOnePartReplaced =
        "eyJ2IjoxLCJraWQiOiJ0ZXN0LTEiLCJjaHVyY2giOiIwMTk2ZjFjOC0wMDAwLTcwMDAtODAwMC0wMDAwMDAwMDAwMDEiLCJkZXZpY2UiOiIwMTk2ZjFjOC0wMDAwLTcwMDAtODAwMC0wMDAwMDAwMDAwMDIiLCJoYXJkd2FyZSI6WyJhIiwiYiIsInoiXSwicGxhbiI6InN0YW5kYXJkIiwiaXNzdWVkX2F0IjoxODAwMDAwMDAwLCJleHBpcmVzX2F0IjoxODAxODE0NDAwfQ.D06CyNZsNhxVPUJtFrcKf4DYKZDK0ghb3Q2SG4-ABni6jiiixA_yj1jsJGESZMNglfcBG-Zz6xrJEASwV7ECSA";
    private const string V4LaterFormat =
        "eyJ2IjoyLCJraWQiOiJ0ZXN0LTEiLCJjaHVyY2giOiIwMTk2ZjFjOC0wMDAwLTcwMDAtODAwMC0wMDAwMDAwMDAwMDEiLCJkZXZpY2UiOiIwMTk2ZjFjOC0wMDAwLTcwMDAtODAwMC0wMDAwMDAwMDAwMDIiLCJoYXJkd2FyZSI6WyJhIiwiYiIsImMiXSwicGxhbiI6InN0YW5kYXJkIiwiaXNzdWVkX2F0IjoxODAwMDAwMDAwLCJleHBpcmVzX2F0IjoxODAxODE0NDAwfQ.MN_1C0qaFB49S3Qt64mWlGg6YbE6KHfKfahUI4aoNGB9Um7L4c2_1p99V2PTa3fwN_7PiQjEasUPvbgJATffmw";
    private const string V5OldLicence =
        "eyJ2IjoxLCJraWQiOiJ0ZXN0LTEiLCJjaHVyY2giOiIwMTk2ZjFjOC0wMDAwLTcwMDAtODAwMC0wMDAwMDAwMDAwMDEiLCJkZXZpY2UiOiIwMTk2ZjFjOC0wMDAwLTcwMDAtODAwMC0wMDAwMDAwMDAwMDIiLCJoYXJkd2FyZSI6WyJhIiwiYiIsImMiXSwicGxhbiI6InN0YW5kYXJkIiwiaXNzdWVkX2F0IjoxNzAwMDAwMDAwLCJleHBpcmVzX2F0IjoxNzAxODE0NDAwfQ.T-a3gPbzbmrj_Kio8G-w11Ey_wKPhsKjzBj5jTb0nZD_bDNEHQZ0lJLY4OV8S2I7eFe5WAe3JuB7lpls_XGtEA";
    private const string V6OtherS = V1Payload + ".OHJ3pnmZ7GkhZmKYpJ2GClGY4V3531gUlB_2HKs1rusXb4ChLge2oSDO3bLjppT_IJKCgLyGKEuIibtY9a0o8w";

    private static readonly string[] ThisPc = ["a", "b", "c"];

    private static Licence Good(string token)
    {
        var result = LicenceToken.Verify(token, Key);
        result.Error.Should().Be(LicenceTokenError.None);
        result.Ok.Should().BeTrue();
        return result.Licence!;
    }

    private static void Refused(string? token, LicenceTokenError reason, string? key = Key)
    {
        var result = LicenceToken.Verify(token, key);
        result.Ok.Should().BeFalse();
        result.Licence.Should().BeNull();
        result.Error.Should().Be(reason);
    }

    [Fact]
    public void V1_TheServersLicenceIsReadWithItsFields()
    {
        var licence = Good(V1);
        licence.Version.Should().Be(1u);
        licence.KeyId.Should().Be("test-1");
        licence.Church.Should().Be("0196f1c8-0000-7000-8000-000000000001");
        licence.Device.Should().Be("0196f1c8-0000-7000-8000-000000000002");
        licence.Hardware.Should().Equal("a", "b", "c");
        licence.Plan.Should().Be("standard");
        licence.IssuedAt.Should().Be(1_800_000_000);
        licence.ExpiresAt.Should().Be(1_801_814_400);
        SameMachine.Check(licence.Hardware, ThisPc).Should().BeTrue();
    }

    [Fact]
    public void V2a_ASignatureWithOneBitTurnedIsRefused() => Refused(V2aLastBitTurned, LicenceTokenError.Signature);

    [Fact]
    public void V2b_AChangedPayloadUnderTheOldSignatureIsRefused() => Refused(V2bAYearMore, LicenceTokenError.Signature);

    [Fact]
    public void V2c_ALicenceSignedWithAnotherKeyIsRefused()
    {
        Refused(V2cOtherKey, LicenceTokenError.Signature);
        LicenceToken.Verify(V2cOtherKey, TestLicences.OtherPublicKey).Ok.Should().BeTrue("it is that key's licence");
        Refused(V1, LicenceTokenError.Signature, TestLicences.OtherPublicKey);
    }

    [Fact]
    public void V3a_ALicenceOfOtherHardwareIsReadButIsNotThisPc()
    {
        var licence = Good(V3aOtherHardware);
        licence.Hardware.Should().Equal("a", "x", "y");
        SameMachine.Check(licence.Hardware, ThisPc).Should().BeFalse();
    }

    [Fact]
    public void V3b_OneReplacedPartIsStillThisPc()
    {
        var licence = Good(V3bOnePartReplaced);
        licence.Hardware.Should().Equal("a", "b", "z");
        SameMachine.Check(licence.Hardware, ThisPc).Should().BeTrue();
    }

    [Fact]
    public void V4_ALaterFormatIsRefusedWithItsNumber()
    {
        var result = LicenceToken.Verify(V4LaterFormat, Key);
        result.Ok.Should().BeFalse();
        result.Error.Should().Be(LicenceTokenError.Version);
        result.UnknownVersion.Should().Be(2u);
    }

    [Fact]
    public void V5_AnOldLicenceIsStillAGoodSignature()
    {
        var licence = Good(V5OldLicence);
        licence.IssuedAt.Should().Be(1_700_000_000);
        licence.ExpiresAt.Should().Be(1_701_814_400);
    }

    [Fact]
    public void V6_TheOtherSOfTheSameSignatureIsTheSameLicence()
    {
        // No low-s rule: the server's signatures are often high-s, and n-s verifies on the server too.
        var licence = Good(V6OtherS);
        licence.Should().BeEquivalentTo(Good(V1));
    }

    [Theory]
    [InlineData(V1Payload)] // no dot
    [InlineData("not base64.%%")]
    [InlineData("")]
    [InlineData(".")]
    [InlineData(null)]
    [InlineData(V1Payload + ".")] // no signature
    [InlineData(V1Payload + ".AAAA")] // a signature that is not 64 bytes
    [InlineData(V1 + "." + V1Signature)] // split at the first dot: the rest is no base64url
    public void TextThatIsNotATokenIsAFormError(string? token) => Refused(token, LicenceTokenError.Form);

    [Theory]
    [InlineData(V1Payload + "==." + V1Signature)]
    [InlineData(V1Payload + "." + V1Signature + "==")]
    [InlineData(V1Payload + "=." + V1Signature)]
    [InlineData(" " + V1)]
    [InlineData(V1 + "\n")]
    [InlineData(V1Payload + " ." + V1Signature)]
    public void PaddingAndWhiteSpaceAreRefusedAsTheServerRefusesThem(string token) =>
        Refused(token, LicenceTokenError.Form);

    [Fact]
    public void LooseLastBitsAreRefusedAsTheServerRefusesThem()
    {
        // 64 bytes end in a character that carries two bits; 'h' holds the same two bits as 'g' and loose ones.
        V1Signature.Should().EndWith("g");
        Refused(V1Payload + "." + V1Signature[..^1] + "h", LicenceTokenError.Form);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not a key")]
    [InlineData("%%")]
    [InlineData("AAAA")] // too short
    // 65 bytes that start with 3 and not 4
    [InlineData("Ax4YUy_UdUwC8wQdnHXOszuD_9gax85P6ILMscmLxYlupGwxHE4v9A3ZajZT5uRURdMt_khuztdcepDGoYiBwKM")]
    // 0x04 and 64 bytes of value 1: not a point of the curve
    [InlineData("BAEBAQEBAQEBAQEBAQEBAQEBAQEBAQEBAQEBAQEBAQEBAQEBAQEBAQEBAQEBAQEBAQEBAQEBAQEBAQEBAQEBAQE")]
    public void ABadKeyTextIsAReasonAndNoException(string? key) => Refused(V1, LicenceTokenError.Key, key);

    [Fact]
    public void AKeyTextWithSpaceAroundItIsRead() =>
        LicenceToken.Verify(V1, "  " + Key + "\r\n").Ok.Should().BeTrue();

    [Theory]
    [InlineData(Key + "=")] // padding
    // white space inside the text
    [InlineData("BB4YUy_UdUwC8wQdnHXOszuD_9gax85P6ILMscmLxYlu pGwxHE4v9A3ZajZT5uRURdMt_khuztdcepDGoYiBwKM")]
    [InlineData("BB4YUy_UdUwC8wQdnHXOszuD_9gax85P6ILMscmLxYlu\r\npGwxHE4v9A3ZajZT5uRURdMt_khuztdcepDGoYiBwKM")]
    // a loose last bit: 'N' is 'M' with a bit set that belongs to no byte
    [InlineData("BB4YUy_UdUwC8wQdnHXOszuD_9gax85P6ILMscmLxYlupGwxHE4v9A3ZajZT5uRURdMt_khuztdcepDGoYiBwKN")]
    public void AKeyTextIsReadAsStrictlyAsATokenPart(string key)
    {
        Key.Should().EndWith("M");
        Refused(V1, LicenceTokenError.Key, key);
        LicenceToken.Verify(V1, new Dictionary<string, string> { ["test-1"] = key }).Error.Should().Be(LicenceTokenError.Key);
    }

    [Fact]
    public void WithKeysByIdTheLicenceMustNameTheKeyThatSignedIt()
    {
        LicenceToken.Verify(V1, TestLicences.Keys).Ok.Should().BeTrue();

        var twoKeys = new Dictionary<string, string> { ["test-2"] = TestLicences.OtherPublicKey, ["test-1"] = Key };
        LicenceToken.Verify(V1, twoKeys).Licence!.KeyId.Should().Be("test-1");

        // The right key under another id: the licence says "test-1", so it is not this key's.
        var otherId = new Dictionary<string, string> { ["test-9"] = Key };
        LicenceToken.Verify(V1, otherId).Error.Should().Be(LicenceTokenError.Signature);

        // An unknown key id: no key that is held made the signature.
        var otherKey = new Dictionary<string, string> { ["test-1"] = TestLicences.OtherPublicKey };
        LicenceToken.Verify(V1, otherKey).Error.Should().Be(LicenceTokenError.Signature);

        LicenceToken.Verify(V1, new Dictionary<string, string>()).Error.Should().Be(LicenceTokenError.Signature);
        LicenceToken.Verify(V1, (IReadOnlyDictionary<string, string>?)null).Error.Should().Be(LicenceTokenError.Signature);
        LicenceToken.Verify(V1, new Dictionary<string, string> { ["test-1"] = "not a key" }).Error
            .Should().Be(LicenceTokenError.Key);
        LicenceToken.Verify(V4LaterFormat, TestLicences.Keys).Error.Should().Be(LicenceTokenError.Version);
        LicenceToken.Verify(V1Payload, TestLicences.Keys).Error.Should().Be(LicenceTokenError.Form);
    }

    [Fact]
    public void TheTestSignerGivesWhatTheVerifierAndTheVectorsKeyAccept()
    {
        string payload = TestLicences.Payload(["a", "b", "c"], 1_800_000_000, 1_801_814_400);
        string token = TestLicences.Sign(payload);

        // The same payload bytes as the server's vector, under another signature of the same key.
        token.Should().StartWith(V1Payload + ".");
        Good(token).Should().BeEquivalentTo(Good(V1));
        Refused(TestLicences.Sign(payload, keyValue: 8), LicenceTokenError.Signature);
    }

    [Theory]
    // a field is missing (expires_at)
    [InlineData("""{"v":1,"kid":"test-1","church":"c","device":"d","hardware":["a"],"plan":"basic","issued_at":1}""")]
    [InlineData("""{"v":1,"kid":null,"church":"c","device":"d","hardware":["a"],"plan":"basic","issued_at":1,"expires_at":2}""")]
    [InlineData("""{"v":1,"kid":"test-1","church":"c","device":"d","hardware":["a",null],"plan":"basic","issued_at":1,"expires_at":2}""")]
    [InlineData("""{"v":1,"kid":"test-1","church":"c","device":"d","hardware":null,"plan":"basic","issued_at":1,"expires_at":2}""")]
    [InlineData("""{"v":"1","kid":"test-1","church":"c","device":"d","hardware":["a"],"plan":"basic","issued_at":1,"expires_at":2}""")]
    [InlineData("""{"v":-1,"kid":"test-1","church":"c","device":"d","hardware":["a"],"plan":"basic","issued_at":1,"expires_at":2}""")]
    [InlineData("""{"v":1,"kid":"test-1","church":"c","device":"d","hardware":["a"],"plan":"basic","issued_at":1.5,"expires_at":2}""")]
    // a field twice
    [InlineData("""{"v":1,"v":1,"kid":"test-1","church":"c","device":"d","hardware":["a"],"plan":"basic","issued_at":1,"expires_at":2}""")]
    [InlineData("""{"V":1,"KID":"test-1","church":"c","device":"d","hardware":["a"],"plan":"basic","issued_at":1,"expires_at":2}""")]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("not json")]
    [InlineData("")]
    public void AWellSignedPayloadThatDoesNotFitIsAFormError(string payload) =>
        Refused(TestLicences.Sign(payload), LicenceTokenError.Form);

    [Fact]
    public void AFieldThisProgramDoesNotKnowIsReadPast()
    {
        string payload = """{"v":1,"kid":"test-1","church":"c","device":"d","hardware":["a"],"plan":"basic","issued_at":1,"expires_at":2,"later":{"x":[1]}}""";
        Good(TestLicences.Sign(payload)).Plan.Should().Be("basic");
    }

    [Theory]
    [InlineData(63)]
    [InlineData(64)] // the default limit of the JSON reader, which the server does not have
    [InlineData(200)]
    [InlineData(1000)]
    public void AFieldThisProgramDoesNotKnowIsReadPastHoweverDeepItIsNested(int depth)
    {
        string nested = new string('[', depth) + new string(']', depth);
        string payload = $$"""{"v":1,"kid":"test-1","church":"c","device":"d","hardware":["a"],"plan":"basic","issued_at":1,"expires_at":2,"later":{{nested}}}""";

        Good(TestLicences.Sign(payload)).ExpiresAt.Should().Be(2);
    }
}
