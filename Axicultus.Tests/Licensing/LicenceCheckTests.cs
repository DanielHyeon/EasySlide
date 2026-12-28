using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Axicultus.Licensing;
using FluentAssertions;
using Xunit;
using static Axicultus.Wpf.Tests.Licensing.TestPc;

namespace Axicultus.Wpf.Tests.Licensing;

/// <summary>
/// The check of a program start and the registration, against the loopback stand-in. The licences are signed here
/// with the fixed test key of the service; the hardware is made up and passed in, so no real PC is read.
/// </summary>
public sealed class LicenceCheckTests : IAsyncLifetime
{
    private readonly TempFolder _folder = new();
    private readonly HttpClient _http = new();
    private StandInServer _server = null!;
    private LicenceStore _store = null!;
    private long _pcClock = Issued;

    public async Task InitializeAsync()
    {
        _server = await StandInServer.StartAsync();
        _store = new LicenceStore(_folder.Path);
    }

    public async Task DisposeAsync()
    {
        try { NoRawValueWasSent(); }
        finally
        {
            _http.Dispose();
            await _server.DisposeAsync();
            _folder.Dispose();
        }
    }

    // ---- what the tests are made of ----

    private LicenceCheck Check(Uri? server = null, TimeSpan? limit = null) =>
        new(new LicenceCheckOptions(server ?? _server.Address, TestLicences.Keys) { TimeLimit = limit ?? TimeSpan.FromSeconds(10) },
            _store, _http, () => DateTimeOffset.FromUnixTimeSeconds(_pcClock));

    /// <summary>
    /// A PC that never reaches the server: nothing listens at the address. The limit is short because Windows
    /// takes about two seconds to report a refused connection; AClosedPortIsAnOfflineStart waits for that report.
    /// </summary>
    private LicenceCheck Offline() => Check(StandInServer.ClosedAddress(), TimeSpan.FromMilliseconds(300));

    /// <summary>For a server that never answers: long enough that the request arrives there first, also on a busy PC.</summary>
    private static readonly TimeSpan ReachesTheServer = TimeSpan.FromSeconds(3);

    private LicenceStoreState Keeps(string? licence = null, long? lastServerTime = null, long? latestTime = null)
    {
        var state = new LicenceStoreState(TestLicences.Device, DeviceToken, licence ?? LicenceOf(Issued, Expires), Salt,
            lastServerTime ?? Issued, latestTime ?? lastServerTime ?? Issued);
        _store.Write(state).Should().BeTrue();
        return state;
    }

    private void RenewalGives(string licence) => _server.RenewalGives(licence);

    private void ServerRefuses(int status, string code) => _server.Refuses(status, code);

    private void ServerRegisters(long serverTime, Func<IReadOnlyList<string>, string>? licence = null) =>
        _server.Registers(serverTime, licence);

    private void NoRawValueWasSent()
    {
        foreach (var seen in _server.Requests)
        {
            foreach (string raw in new[] { RawSerial, RawDisk, RawGuid, RawUuidHex, "001122334455", "6f9619ff" })
                seen.Body.Should().NotContainEquivalentOf(raw, "only hashes leave the PC");
            if (JsonNode.Parse(seen.Body)!["hardware"] is JsonArray hardware)
                hardware.Select(hash => (string)hash!).Should().HaveCount(3)
                    .And.OnlyContain(hash => hash.Length == 64 && hash.All(Uri.IsHexDigit));
        }
    }

    // ---- no state, unreadable hardware ----

    [Fact]
    public async Task APcWithoutStateIsNotRegisteredAndTheServerIsNotAsked()
    {
        var result = await Check().RunAsync(Reads());

        result.Should().BeEquivalentTo(new LicenceCheckResult(LicenceCheckKind.NotRegistered));
        _server.Requests.Should().BeEmpty();
    }

    [Fact]
    public async Task UnreadableHardwareSendsNothing()
    {
        Keeps();
        RenewalGives(LicenceOf(Issued + Day, Expires + Day));

        var noDisk = await Check().RunAsync(Reads(disk: null));
        var noGuid = await Check().RunAsync(Reads(guid: "not a guid"));
        var two = await Check().RunAsync(Reads(disk: null, guid: null));
        var nothing = await Check().RunAsync(null);
        var register = await Check().RegisterAsync(Reads(disk: "0000000000"), "booth@example.org", Password, "Booth PC");

        noDisk.UnreadableKinds.Should().Equal("disk");
        noGuid.UnreadableKinds.Should().Equal("os");
        two.Should().BeEquivalentTo(new LicenceCheckResult(LicenceCheckKind.HardwareUnreadable) { UnreadableKinds = ["disk", "os"] });
        nothing.Should().BeEquivalentTo(new LicenceCheckResult(LicenceCheckKind.HardwareUnreadable) { UnreadableKinds = ["board", "disk", "os"] });
        register.Should().BeEquivalentTo(new LicenceCheckResult(LicenceCheckKind.HardwareUnreadable) { UnreadableKinds = ["disk"] });
        _server.Requests.Should().BeEmpty("fewer than three values are never sent, and no stand-in value is made");
    }

    [Fact]
    public async Task UnreadableHardwareIsSaidBeforeNotRegistered()
    {
        var result = await Check().RunAsync(Reads(disk: null));

        result.Should().BeEquivalentTo(new LicenceCheckResult(LicenceCheckKind.HardwareUnreadable) { UnreadableKinds = ["disk"] });
        _server.Requests.Should().BeEmpty();
    }

    [Theory]
    [InlineData("disk", 5 * Day, LicenceCheckKind.Valid, 16)]
    [InlineData("os", 5 * Day, LicenceCheckKind.Valid, 16)]
    [InlineData("board", 5 * Day, LicenceCheckKind.Valid, 16)]
    [InlineData("disk", 15 * Day, LicenceCheckKind.Warning, 6)]
    [InlineData("disk", 23 * Day, LicenceCheckKind.Grace, 5)]
    [InlineData("disk", 28 * Day, LicenceCheckKind.Locked, 0)]
    public async Task OneUnreadableValueOnARegisteredPcIsJudgedByTheHeldLicenceAndTheServerIsNotAsked(string kind,
        long afterIssue, LicenceCheckKind state, int daysLeft)
    {
        Keeps();
        // An answer that would be taken, were it asked for.
        RenewalGives(LicenceOf(Issued + 30 * Day, Issued + 51 * Day));
        _pcClock = Issued + afterIssue;
        var reads = kind switch
        {
            "disk" => Reads(disk: null),
            "os" => Reads(guid: ""),
            _ => new HardwareReads { SmbiosTable = null, DiskSerial = RawDisk, MachineGuid = RawGuid },
        };

        var result = await Check().RunAsync(reads);

        result.Should().BeEquivalentTo(new LicenceCheckResult(state)
        {
            DaysLeft = daysLeft, Plan = "standard", UnreadableKinds = [kind],
        });
        _server.Requests.Should().BeEmpty("the server refuses fewer than three values");
    }

    [Fact]
    public async Task OneUnreadableValueDoesNotHideAStateFileOfAnotherPc()
    {
        // The two values that are read must both be the licence's: one of them is not.
        Keeps(LicenceOf(Issued, Expires, [ThisPc[0], AnotherPc[1], AnotherPc[2]]));

        var result = await Check().RunAsync(Reads(disk: null));

        result.Should().BeEquivalentTo(new LicenceCheckResult(LicenceCheckKind.NotThisPc) { UnreadableKinds = ["disk"] });
        _server.Requests.Should().BeEmpty();
    }

    [Fact]
    public async Task OneUnreadableValueAndAHeldLicenceThatIsNoLicenceIsNotRegistered()
    {
        Keeps("not-a-licence");

        var result = await Check().RunAsync(Reads(guid: null));

        result.Should().BeEquivalentTo(new LicenceCheckResult(LicenceCheckKind.NotRegistered) { UnreadableKinds = ["os"] });
        _server.Requests.Should().BeEmpty();
    }

    // ---- registration ----

    [Fact]
    public async Task FirstRegistration_SignsInRegistersAndKeepsTheState()
    {
        long serverTime = Issued + 3 * Day;
        ServerRegisters(serverTime);
        _pcClock = Issued - 1000 * Day; // a dead clock battery: the licence's own time is used, and it is no set back

        var result = await Check().RegisterAsync(Reads(), "booth@example.org", Password, "Booth PC");

        result.Should().BeEquivalentTo(new LicenceCheckResult(LicenceCheckKind.Valid)
        {
            DaysLeft = 21, Plan = "standard", ServerAnswered = true,
        });

        var requests = _server.Requests.ToList();
        requests.Select(seen => seen.Path).Should().Equal("/v1/sessions", "/v1/devices");
        requests[0].Authorization.Should().BeNull();
        requests[1].Authorization.Should().Be("Bearer " + SessionToken);
        var body = JsonNode.Parse(requests[1].Body)!;
        ((string)body["name"]!).Should().Be("Booth PC");
        body["hardware"]!.AsArray().Select(hash => (string)hash!).Should().Equal(ThisPc);
        NoRawValueWasSent();

        var kept = _store.Read()!;
        kept.DeviceId.Should().Be(TestLicences.Device);
        kept.DeviceToken.Should().Be("device-token-new");
        kept.HardwareSalt.Should().Be(Salt);
        kept.LastServerTime.Should().Be(serverTime);
        kept.LatestTime.Should().Be(serverTime);
        LicenceToken.Verify(kept.Licence, TestLicences.Keys).Licence!.IssuedAt.Should().Be(serverTime);

        // The session token, the password and the address are used and dropped.
        string file = File.ReadAllText(Path.Combine(_folder.Path, LicenceStore.FileName));
        file.Should().NotContain(SessionToken).And.NotContain(Password).And.NotContain("booth@example.org");
    }

    [Fact]
    public async Task AfterTheRegistrationTheNextStartRenewsWithTheDeviceToken()
    {
        ServerRegisters(Issued);
        await Check().RegisterAsync(Reads(), "booth@example.org", Password, "Booth PC");
        RenewalGives(LicenceOf(Issued + Day, Issued + 22 * Day));
        _pcClock = Issued + Day;

        var result = await Check().RunAsync(Reads());

        result.Kind.Should().Be(LicenceCheckKind.Valid);
        result.ServerAnswered.Should().BeTrue();
        var renewal = _server.Requests.Last();
        renewal.Path.Should().Be($"/v1/devices/{TestLicences.Device}/licence");
        renewal.Authorization.Should().Be("Bearer device-token-new");
    }

    [Fact]
    public async Task ARegistrationOfAKnownPcWithOnePartReplacedIsAccepted()
    {
        // The server keeps the place and signs the hashes of the first registration: two of three are today's.
        string[] registered = [ThisPc[0], ThisPc[1], "the-os-hash-of-last-year"];
        ServerRegisters(Issued, _ => LicenceOf(Issued, Expires, registered));

        var result = await Check().RegisterAsync(Reads(), "booth@example.org", Password, "Booth PC");

        result.Kind.Should().Be(LicenceCheckKind.Valid);
        _store.Read().Should().NotBeNull();
    }

    [Fact]
    public async Task ARefusedSignInRegistersNothing()
    {
        ServerRefuses(401, "bad_credentials");

        var result = await Check().RegisterAsync(Reads(), "booth@example.org", "a wrong password", "Booth PC");

        result.Should().BeEquivalentTo(new LicenceCheckResult(LicenceCheckKind.NotRegistered)
        {
            ServerAnswered = true, RefusalCode = "bad_credentials",
        });
        _server.Requests.Select(seen => seen.Path).Should().Equal("/v1/sessions");
        _store.Read().Should().BeNull();
    }

    [Theory]
    [InlineData(401, "not_signed_in")]
    [InlineData(422, "body_invalid")]
    [InlineData(403, "not_allowed")]
    [InlineData(422, "name_missing")]
    [InlineData(422, "name_too_long")]
    [InlineData(422, "name_invalid")]
    [InlineData(422, "hardware_invalid")]
    [InlineData(422, "hardware_too_few")]
    [InlineData(402, "no_subscription")]
    [InlineData(402, "subscription_ended")]
    [InlineData(409, "over_device_limit")]
    [InlineData(409, "device_limit")]
    [InlineData(500, "internal")]
    public async Task ARefusedRegistrationKeepsItsCodeAndWritesNothing(int status, string code)
    {
        ServerRegisters(Issued);
        var signIn = _server.Answer;
        _server.Answer = seen => seen.Path == "/v1/sessions"
            ? signIn(seen)
            : new StandInServer.Reply(status, $$"""{"error":"{{code}}"}""");

        var result = await Check().RegisterAsync(Reads(), "booth@example.org", Password, "Booth PC");

        result.Should().BeEquivalentTo(new LicenceCheckResult(LicenceCheckKind.NotRegistered)
        {
            ServerAnswered = true, RefusalCode = code,
        });
        _server.Requests.Should().HaveCount(2);
        _store.Read().Should().BeNull();
    }

    [Fact]
    public async Task ARegistrationWithoutAnAnswerIsNotRegistered()
    {
        var result = await Offline().RegisterAsync(Reads(), "booth@example.org", Password, "Booth PC");

        result.Should().BeEquivalentTo(new LicenceCheckResult(LicenceCheckKind.NotRegistered));
        _store.Read().Should().BeNull();
    }

    [Theory]
    [InlineData("another key")]
    [InlineData("another device")]
    [InlineData("another pc")]
    [InlineData("no licence")]
    public async Task ARegistrationAnswerThatDoesNotVerifyIsNotKept(string what)
    {
        var old = Keeps();
        ServerRegisters(Issued + Day, sent => what switch
        {
            "another key" => LicenceOf(Issued + Day, Expires + Day, sent, keyValue: 8),
            "another device" => LicenceOf(Issued + Day, Expires + Day, sent, device: "0196f1c8-0000-7000-8000-00000000ffff"),
            "another pc" => LicenceOf(Issued + Day, Expires + Day, AnotherPc),
            _ => "not-a-licence",
        });

        var result = await Check().RegisterAsync(Reads(), "booth@example.org", Password, "Booth PC");

        result.Should().BeEquivalentTo(new LicenceCheckResult(LicenceCheckKind.NotRegistered) { AnswerRejected = true });
        _store.Read().Should().Be(old, "what was kept before stays");
    }

    [Theory]
    [InlineData(40, LicenceCheckKind.Valid, 21)] // a PC clock that is right
    [InlineData(15 * Day, LicenceCheckKind.Warning, 6)]
    [InlineData(400 * Day, LicenceCheckKind.Locked, 0)] // a recorded answer, given back by another server
    public async Task ARegistrationWithoutAKeptStateDoesNotTellTheTime(long clockAfterIssue, LicenceCheckKind kind,
        int daysLeft)
    {
        long serverTime = Issued + 3 * Day;
        ServerRegisters(serverTime);
        _pcClock = serverTime + clockAfterIssue;

        var result = await Check().RegisterAsync(Reads(), "booth@example.org", Password, "Booth PC");

        // Nothing shows that the answer is of now, so the PC clock is asked.
        result.Should().BeEquivalentTo(new LicenceCheckResult(kind)
        {
            DaysLeft = daysLeft, Plan = "standard", ServerAnswered = true,
        });
        var kept = _store.Read()!;
        kept.LastServerTime.Should().Be(serverTime);
        kept.LatestTime.Should().Be(serverTime);
    }

    [Theory]
    [InlineData(399 * Day)] // a later licence was held since the recorded answer
    [InlineData(0)] // the same second is not later
    public async Task ARegistrationOfTheSameDeviceThatIsNotLaterThanItsLastServerTimeDoesNotTellTheTime(
        long lastServerTimeAfterIssue)
    {
        Keeps(lastServerTime: Issued + lastServerTimeAfterIssue, latestTime: Issued + 399 * Day);
        ServerRegisters(Issued);
        _pcClock = Issued + 400 * Day;

        var result = await Check().RegisterAsync(Reads(), "booth@example.org", Password, "Booth PC");

        result.Should().BeEquivalentTo(new LicenceCheckResult(LicenceCheckKind.Locked)
        {
            Plan = "standard", ServerAnswered = true,
        });
        var kept = _store.Read()!;
        kept.DeviceToken.Should().Be("device-token-new");
        kept.LastServerTime.Should().Be(Issued + lastServerTimeAfterIssue, "a time of the server is never taken back");
        kept.LatestTime.Should().Be(Issued + 399 * Day, "an answer that does not tell the time never makes it smaller");
    }

    [Fact]
    public async Task ALaterRegistrationOfTheSameDeviceTellsTheTimeAndHealsALatestTimeThatWasFarAhead()
    {
        // A clock that was once far ahead left its time in the file, and it is still wrong at this start.
        Keeps(latestTime: Issued + 400 * Day);
        long serverTime = Issued + 3 * Day;
        ServerRegisters(serverTime);
        _pcClock = Issued + 400 * Day;

        var result = await Check().RegisterAsync(Reads(), "booth@example.org", Password, "Booth PC");

        result.Should().BeEquivalentTo(new LicenceCheckResult(LicenceCheckKind.Valid)
        {
            DaysLeft = 21, Plan = "standard", ServerAnswered = true,
        });
        var kept = _store.Read()!;
        kept.DeviceToken.Should().Be("device-token-new");
        kept.LastServerTime.Should().Be(serverTime);
        kept.LatestTime.Should().Be(serverTime);

        // The clock is put right: the next start without the server runs.
        _pcClock = serverTime + Day;
        var offline = await Offline().RunAsync(Reads());

        offline.Should().BeEquivalentTo(new LicenceCheckResult(LicenceCheckKind.Valid) { DaysLeft = 20, Plan = "standard" });
    }

    // Two recorded answers of this device, given back in turn by another server. The clock is right and nobody edits the file.
    [Fact]
    public async Task ARecordedRegistrationDoesNotMakeARecordedRenewalFreshAgain()
    {
        string renewal = LicenceOf(Issued + 10 * Day, Expires + 10 * Day);
        Keeps(renewal, lastServerTime: Issued + 10 * Day);
        foreach (int day in new[] { 400, 800 })
        {
            _pcClock = Issued + day * Day;
            ServerRegisters(Issued);
            var registered = await Check().RegisterAsync(Reads(), "booth@example.org", Password, "Booth PC");
            var afterRegistration = _store.Read()!;
            RenewalGives(renewal);
            var started = await Check().RunAsync(Reads());

            registered.Kind.Should().Be(LicenceCheckKind.Locked);
            afterRegistration.LastServerTime.Should().Be(Issued + 10 * Day);
            started.Kind.Should().Be(LicenceCheckKind.Locked, "day {0}: the renewal is one this PC has had", day);
            _store.Read()!.LastServerTime.Should().Be(Issued + 10 * Day);
            _store.Read()!.LatestTime.Should().Be(_pcClock);
        }
    }

    [Fact]
    public async Task TheHeldLicenceGivenBackAsARegistrationTellsNoTimeWhenTheKeptTimesWereMadeSmaller()
    {
        Keeps(LicenceOf(Issued, Expires), lastServerTime: 0, latestTime: 0);
        ServerRegisters(Issued);
        _pcClock = Issued + 400 * Day;

        var result = await Check().RegisterAsync(Reads(), "booth@example.org", Password, "Booth PC");

        result.Kind.Should().Be(LicenceCheckKind.Locked, "the held licence is signed, and it is not older than the answer");
        _store.Read()!.LastServerTime.Should().Be(Issued);
    }

    [Fact]
    public async Task ARegistrationThatDoesNotTellTheTimeIsJudgedByTheKeptLatestTimeAsAStartIs()
    {
        Keeps(latestTime: Issued + 399 * Day);
        ServerRegisters(Issued);
        _pcClock = Issued + Day; // set back

        var before = await Offline().RunAsync(Reads());
        var registered = await Check().RegisterAsync(Reads(), "booth@example.org", Password, "Booth PC");
        var after = await Offline().RunAsync(Reads());

        new[] { before.Kind, registered.Kind, after.Kind }.Should().AllBeEquivalentTo(LicenceCheckKind.Locked);
        _store.Read()!.LatestTime.Should().Be(Issued + 399 * Day);
    }

    [Theory]
    [InlineData(Day, LicenceCheckKind.Valid, false)] // the margin
    [InlineData(Day + 1, LicenceCheckKind.Grace, true)]
    public async Task ARegistrationThatDoesNotTellTheTimeSeesAClockSetBackBehindTheKeptServerTime(long behind,
        LicenceCheckKind kind, bool setBack)
    {
        Keeps(LicenceOf(Issued + 10 * Day, Expires + 10 * Day), lastServerTime: Issued + 10 * Day);
        ServerRegisters(Issued);
        _pcClock = Issued + 10 * Day - behind;

        var result = await Check().RegisterAsync(Reads(), "booth@example.org", Password, "Booth PC");

        result.Kind.Should().Be(kind);
        result.ClockSetBack.Should().Be(setBack);
    }

    // A server time is a fact about the server's clock, whatever device the kept state is of.
    [Theory]
    [InlineData(true)] // the numbers of the file hold the time
    [InlineData(false)] // only the signed licence does
    public async Task TheStateOfAnotherDeviceGivesTheFloorToo(bool numbersKept)
    {
        LicenceStoreState Other(long issued) => new("0196f1c8-0000-7000-8000-00000000ffff", DeviceToken,
            LicenceOf(issued, issued + 21 * Day, device: "0196f1c8-0000-7000-8000-00000000ffff"), Salt,
            numbersKept ? issued : 0, Issued + 400 * Day);
        _pcClock = Issued + 400 * Day;

        _store.Write(Other(Issued + 5 * Day)).Should().BeTrue();
        ServerRegisters(Issued + 3 * Day);
        var notLater = await Check().RegisterAsync(Reads(), "booth@example.org", Password, "Booth PC");

        notLater.Kind.Should().Be(LicenceCheckKind.Locked);
        _store.Read()!.DeviceId.Should().Be(TestLicences.Device);
        _store.Read()!.LastServerTime.Should().Be(Issued + 5 * Day);
        _store.Read()!.LatestTime.Should().Be(Issued + 400 * Day);

        _store.Write(Other(Issued)).Should().BeTrue();
        var later = await Check().RegisterAsync(Reads(), "booth@example.org", Password, "Booth PC");

        later.Should().BeEquivalentTo(new LicenceCheckResult(LicenceCheckKind.Valid)
        {
            DaysLeft = 21, Plan = "standard", ServerAnswered = true,
        });
        _store.Read()!.LastServerTime.Should().Be(Issued + 3 * Day);
        _store.Read()!.LatestTime.Should().Be(Issued + 3 * Day, "the answer heals a time that was far ahead");
    }

    [Fact]
    public async Task ALicenceInTheFileThatIsNotTheServersGivesNoFloor()
    {
        Keeps(LicenceOf(Issued + 50 * Day, Expires + 50 * Day, keyValue: 8));
        ServerRegisters(Issued + Day);

        await Check().RegisterAsync(Reads(), "booth@example.org", Password, "Booth PC");

        _store.Read()!.LastServerTime.Should().Be(Issued + Day);
    }

    [Theory]
    [InlineData(-1000 * Day)] // a dead clock
    [InlineData(0)]
    public async Task AFirstRegistrationWithAClockInThePastIsNotAClockSetBack(long clockError)
    {
        ServerRegisters(Issued);
        _pcClock = Issued + clockError;

        var result = await Check().RegisterAsync(Reads(), "booth@example.org", Password, "Booth PC");

        result.Should().BeEquivalentTo(new LicenceCheckResult(LicenceCheckKind.Valid)
        {
            DaysLeft = 21, Plan = "standard", ServerAnswered = true,
        });
    }

    [Fact]
    public async Task ARegistrationThatCannotBeWrittenSaysSo()
    {
        // A file stands where the state folder should be.
        string taken = Path.Combine(_folder.Path, "taken");
        File.WriteAllText(taken, "x");
        _store = new LicenceStore(taken);
        ServerRegisters(Issued);

        var result = await Check().RegisterAsync(Reads(), "booth@example.org", Password, "Booth PC");

        result.Kind.Should().Be(LicenceCheckKind.Valid, "the licence of this start is good");
        result.StoreNotWritten.Should().BeTrue("the next start will find no state");
    }

    // ---- renewal ----

    [Fact]
    public async Task ARenewalThatIsAcceptedIsKeptAndTheServersTimeDecides()
    {
        var before = Keeps();
        long serverTime = Issued + 10 * Day;
        string renewed = LicenceOf(serverTime, serverTime + 21 * Day, plan: "pro");
        RenewalGives(renewed);
        _pcClock = serverTime + 40;

        var result = await Check().RunAsync(Reads());

        result.Should().BeEquivalentTo(new LicenceCheckResult(LicenceCheckKind.Valid)
        {
            DaysLeft = 21, Plan = "pro", ServerAnswered = true,
        });
        _store.Read().Should().Be(before with { Licence = renewed, LastServerTime = serverTime, LatestTime = serverTime });

        var seen = _server.Requests.Should().ContainSingle().Subject;
        seen.Path.Should().Be($"/v1/devices/{TestLicences.Device}/licence");
        seen.Authorization.Should().Be("Bearer " + DeviceToken);
        JsonNode.Parse(seen.Body)!["hardware"]!.AsArray().Select(hash => (string)hash!).Should().Equal(ThisPc);
        NoRawValueWasSent();
    }

    [Fact]
    public async Task AFreshRenewalHealsALatestTimeThatWasFarAhead()
    {
        // A dead clock battery, or a wrong date typed in, once left a time far ahead in the file.
        var before = Keeps(latestTime: Issued + 400 * Day);
        _pcClock = Issued + 2 * Day;
        var locked = await Offline().RunAsync(Reads());

        long serverTime = Issued + 2 * Day;
        string renewed = LicenceOf(serverTime, serverTime + 21 * Day);
        RenewalGives(renewed);
        _pcClock = serverTime + 40;
        var healed = await Check().RunAsync(Reads());
        var kept = _store.Read();

        _pcClock = serverTime + Day;
        var nextDay = await Offline().RunAsync(Reads());

        locked.Should().BeEquivalentTo(new LicenceCheckResult(LicenceCheckKind.Locked) { Plan = "standard" });
        healed.Should().BeEquivalentTo(new LicenceCheckResult(LicenceCheckKind.Valid)
        {
            DaysLeft = 21, Plan = "standard", ServerAnswered = true,
        });
        kept.Should().Be(before with { Licence = renewed, LastServerTime = serverTime, LatestTime = serverTime });
        nextDay.Should().BeEquivalentTo(new LicenceCheckResult(LicenceCheckKind.Valid) { DaysLeft = 20, Plan = "standard" });
    }

    [Fact]
    public async Task WithAFreshRenewalAPcClockFarAheadIsNotKeptAsTheLatestTime()
    {
        Keeps();
        long serverTime = Issued + 10 * Day;
        RenewalGives(LicenceOf(serverTime, serverTime + 21 * Day));
        _pcClock = serverTime + 400 * Day;

        var result = await Check().RunAsync(Reads());

        result.Kind.Should().Be(LicenceCheckKind.Valid);
        _store.Read()!.LatestTime.Should().Be(serverTime, "online the signed time counts, not the PC clock");
    }

    [Fact]
    public async Task ARenewalThatIsNotFreshDoesNotMakeTheLatestTimeSmaller()
    {
        var before = Keeps(latestTime: Issued + 400 * Day);
        // Another server on the address gives back the held licence.
        RenewalGives(before.Licence);
        _pcClock = Issued + Day;

        var result = await Check().RunAsync(Reads());

        result.Should().BeEquivalentTo(new LicenceCheckResult(LicenceCheckKind.Locked)
        {
            Plan = "standard", ServerAnswered = true,
        });
        _store.Read().Should().Be(before);
    }

    [Theory]
    [InlineData(-300 * Day)] // the PC clock was set back
    [InlineData(400 * Day)] // the PC clock runs far ahead
    public async Task WithAnAcceptedRenewalAWrongPcClockDoesNotCount(long clockError)
    {
        // An earlier start with the wrong clock also left a latest time far ahead.
        Keeps(latestTime: Issued + 100 * Day);
        long serverTime = Issued + 10 * Day;
        RenewalGives(LicenceOf(serverTime, serverTime + 21 * Day));
        _pcClock = serverTime + clockError;

        var result = await Check().RunAsync(Reads());

        // The state of this start is the server's time alone.
        result.Should().BeEquivalentTo(new LicenceCheckResult(LicenceCheckKind.Valid)
        {
            DaysLeft = 21, Plan = "standard", ServerAnswered = true,
        });
        // So is the latest time: neither what was kept nor the PC clock is added to it.
        _store.Read()!.LatestTime.Should().Be(serverTime);
    }

    [Fact]
    public async Task AnAcceptedRenewalMovesTheLatestTimeToTheServersTimeWhenThatIsTheLatest()
    {
        Keeps();
        long serverTime = Issued + 10 * Day;
        RenewalGives(LicenceOf(serverTime, serverTime + 21 * Day));
        _pcClock = Issued - 300 * Day;

        await Check().RunAsync(Reads());

        _store.Read()!.LatestTime.Should().Be(serverTime);
    }

    [Fact]
    public async Task AShortLicenceOfAnEndingSubscriptionStartsInTheWarning()
    {
        Keeps();
        long serverTime = Issued + 10 * Day;
        RenewalGives(LicenceOf(serverTime, serverTime + 3 * Day));

        var result = await Check().RunAsync(Reads());

        result.Kind.Should().Be(LicenceCheckKind.Warning);
        result.DaysLeft.Should().Be(3);
    }

    [Fact]
    public async Task ARenewalForAPcWithOnePartReplacedIsAccepted()
    {
        // Registered last year with another Windows: the licence holds those hashes, two of three are today's.
        string[] registered = [ThisPc[0], "the-disk-hash-of-last-year", ThisPc[2]];
        Keeps(LicenceOf(Issued, Expires, registered));
        long serverTime = Issued + Day;
        RenewalGives(LicenceOf(serverTime, serverTime + 21 * Day, registered));

        var result = await Check().RunAsync(Reads());

        result.Kind.Should().Be(LicenceCheckKind.Valid);
        result.ServerAnswered.Should().BeTrue();
        _store.Read()!.LastServerTime.Should().Be(serverTime);
    }

    [Fact]
    public async Task ARenewalOfTheSameSecondIsKeptButDoesNotTellTheTime()
    {
        var before = Keeps();
        string renewed = LicenceOf(Issued, Expires + 5, plan: "pro");
        RenewalGives(renewed);
        _pcClock = Issued + 5 * Day;

        var result = await Check().RunAsync(Reads());

        // Nothing shows that this answer is of now, so the PC clock is asked: 16 days and 5 seconds are left, not 21.
        result.Should().BeEquivalentTo(new LicenceCheckResult(LicenceCheckKind.Valid)
        {
            DaysLeft = 17, Plan = "pro", ServerAnswered = true,
        });
        _store.Read().Should().Be(before with { Licence = renewed, LatestTime = Issued + 5 * Day });
    }

    [Theory]
    [InlineData(10)]
    [InlineData(23)]
    [InlineData(30)]
    [InlineData(400)]
    [InlineData(4000)]
    public async Task AServerThatGivesBackTheHeldLicenceGivesTheSameStateAsNoAnswer(int daysAfterIssue)
    {
        // As a real last start left it; the latest time was counted on to a day before this start.
        _pcClock = Issued + daysAfterIssue * Day;
        var before = Keeps(latestTime: _pcClock - Day);
        var offline = await Offline().RunAsync(Reads());
        _store.Write(before).Should().BeTrue();

        // Another server on the address, without a key: it answers with the text of the state file.
        RenewalGives(before.Licence);
        var replayed = await Check().RunAsync(Reads());
        var again = await Check().RunAsync(Reads());

        replayed.Should().BeEquivalentTo(offline with { ServerAnswered = true });
        again.Should().BeEquivalentTo(replayed);
        replayed.Kind.Should().Be(daysAfterIssue switch
        {
            10 => LicenceCheckKind.Valid,
            23 => LicenceCheckKind.Grace,
            _ => LicenceCheckKind.Locked,
        });
        replayed.DaysLeft.Should().Be(daysAfterIssue switch { 10 => 11, 23 => 5, _ => 0 });
        _store.Read().Should().Be(before with { LatestTime = _pcClock }, "the latest time is not written back");
    }

    [Fact]
    public async Task TheHeldLicenceGivenBackTellsNoTimeWhenTheKeptTimesWereMadeSmaller()
    {
        // The plain numbers of the file were set to 0; the signed issued_at of the held licence still counts.
        var before = Keeps(lastServerTime: 0, latestTime: 0);
        RenewalGives(before.Licence);
        _pcClock = Issued + 30 * Day;

        var result = await Check().RunAsync(Reads());

        result.Should().BeEquivalentTo(new LicenceCheckResult(LicenceCheckKind.Locked)
        {
            Plan = "standard", ServerAnswered = true,
        });
        _store.Read().Should().Be(before with { LatestTime = Issued + 30 * Day });
    }

    [Fact]
    public async Task AnOlderLicenceThanTheHeldOneIsNeverTakenWhateverTheFileSays()
    {
        // The plain numbers of the file were set to 0, so that an older recorded licence looks new.
        string held = LicenceOf(Issued + 10 * Day, Issued + 31 * Day);
        Keeps(held, lastServerTime: 0, latestTime: 0);
        RenewalGives(LicenceOf(Issued, Expires));
        _pcClock = Issued + 100 * Day;

        var result = await Check().RunAsync(Reads());

        result.Should().BeEquivalentTo(new LicenceCheckResult(LicenceCheckKind.Locked)
        {
            Plan = "standard", AnswerRejected = true,
        });
        _store.Read()!.Licence.Should().Be(held);
    }

    [Fact]
    public async Task ANewerLicenceThatIsNotLaterThanTheLastServerTimeIsKeptAndJudgedByThePcClock()
    {
        // The file says a later licence was once held than the one that is in it.
        var before = Keeps(lastServerTime: Issued + 2 * Day);
        string renewed = LicenceOf(Issued + Day, Issued + 22 * Day);
        RenewalGives(renewed);
        _pcClock = Issued + 10 * Day;

        var result = await Check().RunAsync(Reads());

        result.Should().BeEquivalentTo(new LicenceCheckResult(LicenceCheckKind.Valid)
        {
            DaysLeft = 12, Plan = "standard", ServerAnswered = true,
        });
        _store.Read().Should().Be(before with { Licence = renewed, LatestTime = Issued + 10 * Day });
    }

    [Theory]
    [InlineData("another key")]
    [InlineData("unknown key id")]
    [InlineData("another device")]
    [InlineData("another pc")]
    [InlineData("older than the held one")]
    [InlineData("a later format")]
    [InlineData("no licence")]
    public async Task ARenewalAnswerThatIsNotAcceptedLeavesTheHeldLicenceInUse(string what)
    {
        var before = Keeps(LicenceOf(Issued + 2 * Day, Expires), lastServerTime: Issued + 2 * Day);
        long serverTime = Issued + 10 * Day;
        RenewalGives(what switch
        {
            "another key" => LicenceOf(serverTime, serverTime + 400 * Day, keyValue: 8),
            "unknown key id" => LicenceOf(serverTime, serverTime + 400 * Day, keyId: "test-9"),
            "another device" => LicenceOf(serverTime, serverTime + 400 * Day, device: "0196f1c8-0000-7000-8000-00000000ffff"),
            "another pc" => LicenceOf(serverTime, serverTime + 400 * Day, [ThisPc[0], AnotherPc[1], AnotherPc[2]]),
            "older than the held one" => LicenceOf(Issued + 2 * Day - 1, serverTime + 400 * Day),
            "a later format" => LicenceOf(serverTime, serverTime + 400 * Day, version: 2),
            _ => "not-a-licence",
        });
        _pcClock = serverTime;

        var result = await Check().RunAsync(Reads());

        // As if no answer had come: the held licence by the PC clock.
        result.Should().BeEquivalentTo(new LicenceCheckResult(LicenceCheckKind.Valid)
        {
            DaysLeft = 11, Plan = "standard", AnswerRejected = true,
        });
        _store.Read().Should().Be(before with { LatestTime = serverTime });
    }

    [Theory]
    [InlineData(404, "not_found")]
    [InlineData(400, "body_invalid")]
    [InlineData(422, "hardware_invalid")]
    [InlineData(422, "hardware_too_few")]
    [InlineData(401, "not_signed_in")]
    [InlineData(401, "device_unknown")]
    [InlineData(403, "hardware_mismatch")]
    [InlineData(402, "no_subscription")]
    [InlineData(402, "subscription_ended")]
    [InlineData(409, "over_device_limit")]
    [InlineData(500, "internal")]
    [InlineData(405, "method_not_allowed")]
    public async Task ARefusedRenewalLeavesTheHeldLicenceRunning(int status, string code)
    {
        var before = Keeps();
        ServerRefuses(status, code);
        _pcClock = Issued + 5 * Day;

        var result = await Check().RunAsync(Reads());

        result.Should().BeEquivalentTo(new LicenceCheckResult(LicenceCheckKind.Valid)
        {
            DaysLeft = 16, Plan = "standard", ServerAnswered = true, RefusalCode = code,
        });
        _store.Read().Should().Be(before with { LatestTime = Issued + 5 * Day });
    }

    [Theory]
    [InlineData(15 * Day, LicenceCheckKind.Warning, 6)]
    [InlineData(23 * Day, LicenceCheckKind.Grace, 5)]
    [InlineData(28 * Day, LicenceCheckKind.Locked, 0)]
    public async Task AfterARefusalOnlyTheTimeRulesChangeTheState(long afterIssue, LicenceCheckKind kind, int daysLeft)
    {
        Keeps();
        ServerRefuses(402, "subscription_ended");
        _pcClock = Issued + afterIssue;

        var result = await Check().RunAsync(Reads());

        result.Should().BeEquivalentTo(new LicenceCheckResult(kind)
        {
            DaysLeft = daysLeft, Plan = "standard", ServerAnswered = true, RefusalCode = "subscription_ended",
        });
    }

    // ---- offline ----

    [Theory]
    [InlineData(0, LicenceCheckKind.Valid, 21)]
    [InlineData(5 * Day, LicenceCheckKind.Valid, 16)]
    [InlineData(14 * Day - 1, LicenceCheckKind.Valid, 8)]
    [InlineData(14 * Day, LicenceCheckKind.Warning, 7)]
    [InlineData(21 * Day - 1, LicenceCheckKind.Warning, 1)]
    [InlineData(21 * Day, LicenceCheckKind.Grace, 7)]
    [InlineData(28 * Day - 1, LicenceCheckKind.Grace, 1)]
    [InlineData(28 * Day, LicenceCheckKind.Locked, 0)]
    [InlineData(300 * Day, LicenceCheckKind.Locked, 0)]
    public async Task AnOfflineStartGoesByTheHeldLicenceAndThePcClock(long afterIssue, LicenceCheckKind kind, int daysLeft)
    {
        var before = Keeps();
        _pcClock = Issued + afterIssue;

        var result = await Offline().RunAsync(Reads());

        result.Should().BeEquivalentTo(new LicenceCheckResult(kind) { DaysLeft = daysLeft, Plan = "standard" });
        _store.Read().Should().Be(before with { LatestTime = Issued + afterIssue });
    }

    [Fact]
    public async Task AClosedPortIsAnOfflineStart()
    {
        Keeps();
        _pcClock = Issued + 5 * Day;

        var result = await Check(StandInServer.ClosedAddress()).RunAsync(Reads());

        result.Should().BeEquivalentTo(new LicenceCheckResult(LicenceCheckKind.Valid) { DaysLeft = 16, Plan = "standard" });
    }

    [Fact]
    public async Task AnOfflineStartWithAClockSetBackCountsAsExpired()
    {
        var before = Keeps(LicenceOf(Issued, Expires), lastServerTime: Issued + 10 * Day);
        _pcClock = Issued + 9 * Day - 1; // inside the licence, but more than a day before the time of the last renewal

        var result = await Offline().RunAsync(Reads());

        result.Should().BeEquivalentTo(new LicenceCheckResult(LicenceCheckKind.Grace)
        {
            DaysLeft = 7, Plan = "standard", ClockSetBack = true,
        });
        _store.Read().Should().Be(before, "a clock behind the latest time moves nothing");
    }

    [Fact]
    public async Task AnOfflineStartWithAClockADayBehindTheServersIsNotSetBack()
    {
        Keeps(LicenceOf(Issued, Expires), lastServerTime: Issued + 10 * Day);
        _pcClock = Issued + 9 * Day; // a wrong time zone, or a start right after a renewal with a slow clock

        var result = await Offline().RunAsync(Reads());

        // The time used is still the last server time, so the margin gives no day.
        result.Should().BeEquivalentTo(new LicenceCheckResult(LicenceCheckKind.Valid) { DaysLeft = 11, Plan = "standard" });
    }

    [Fact]
    public async Task AnOfflineStartKeepsItsClockAsTheLatestTimeAndALaterClockSetBackIsJudgedByIt()
    {
        var before = Keeps();
        _pcClock = Expires + 2 * Day;
        var late = await Offline().RunAsync(Reads());

        late.Should().BeEquivalentTo(new LicenceCheckResult(LicenceCheckKind.Grace) { DaysLeft = 5, Plan = "standard" });
        _store.Read().Should().Be(before with { LatestTime = Expires + 2 * Day });

        // The clock is put back to inside the licence, not before the last server time: no "set back" is seen.
        _pcClock = Issued + Day;
        var setBack = await Offline().RunAsync(Reads());
        ServerRefuses(402, "subscription_ended");
        var refused = await Check().RunAsync(Reads());

        setBack.Should().BeEquivalentTo(late);
        refused.Should().BeEquivalentTo(late with { ServerAnswered = true, RefusalCode = "subscription_ended" });
        _store.Read().Should().Be(before with { LatestTime = Expires + 2 * Day });
    }

    [Fact]
    public async Task ALatestTimeThatCannotBeWrittenIsSaid()
    {
        var before = Keeps();
        _pcClock = Issued + 5 * Day;
        LicenceCheckResult result;
        // Another program holds the file open: Windows then refuses to put the new file in its place.
        using (new FileStream(Path.Combine(_folder.Path, LicenceStore.FileName), FileMode.Open, FileAccess.Read,
            FileShare.ReadWrite | FileShare.Delete))
            result = await Offline().RunAsync(Reads());

        result.Should().BeEquivalentTo(new LicenceCheckResult(LicenceCheckKind.Valid)
        {
            DaysLeft = 16, Plan = "standard", StoreNotWritten = true,
        });
        _store.Read().Should().Be(before);
    }

    [Fact]
    public async Task AStartThatLearnedNothingWritesNothing()
    {
        Keeps(latestTime: Issued + 5 * Day);
        _pcClock = Issued + 4 * Day;
        LicenceCheckResult result;
        using (new FileStream(Path.Combine(_folder.Path, LicenceStore.FileName), FileMode.Open, FileAccess.Read,
            FileShare.ReadWrite | FileShare.Delete))
            result = await Offline().RunAsync(Reads());

        result.StoreNotWritten.Should().BeFalse("there was nothing to keep");
    }

    [Fact]
    public async Task AClockThatThrowsCountsAsAClockFarInThePast()
    {
        var before = Keeps();
        var check = new LicenceCheck(
            new LicenceCheckOptions(StandInServer.ClosedAddress(), TestLicences.Keys) { TimeLimit = TimeSpan.FromMilliseconds(300) },
            _store, _http, () => throw new InvalidOperationException("the clock failed"));

        var result = await check.RunAsync(Reads());

        result.Should().BeEquivalentTo(new LicenceCheckResult(LicenceCheckKind.Grace)
        {
            DaysLeft = 7, Plan = "standard", ClockSetBack = true,
        });
        _store.Read().Should().Be(before);
    }

    [Fact]
    public async Task AFolderWhereTheStateFileShouldBeIsNoState()
    {
        Directory.CreateDirectory(Path.Combine(_folder.Path, LicenceStore.FileName));

        _store.Read().Should().BeNull();
        var result = await Check().RunAsync(Reads());

        result.Should().BeEquivalentTo(new LicenceCheckResult(LicenceCheckKind.NotRegistered));
        _server.Requests.Should().BeEmpty();
    }

    [Fact]
    public async Task AnOfflineStartCountsTheLatestTimeThisPcReached()
    {
        Keeps(latestTime: Expires + 2 * Day);
        _pcClock = Issued + Day; // not before the last server time, yet this PC has been past the expiry

        var result = await Offline().RunAsync(Reads());

        result.Should().BeEquivalentTo(new LicenceCheckResult(LicenceCheckKind.Grace) { DaysLeft = 5, Plan = "standard" });
    }

    [Fact]
    public async Task AServerThatDoesNotAnswerWithinTheLimitIsAnOfflineStart()
    {
        Keeps();
        _server.Answer = _ => new StandInServer.Reply(200, "", Hang: true);
        _pcClock = Issued + 5 * Day;
        var watch = Stopwatch.StartNew();

        var result = await Check(limit: ReachesTheServer).RunAsync(Reads());

        watch.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(8));
        result.Should().BeEquivalentTo(new LicenceCheckResult(LicenceCheckKind.Valid) { DaysLeft = 16, Plan = "standard" });
        _server.Requests.Should().ContainSingle("one call, not a second try");
    }

    [Fact]
    public async Task ACancelledStartIsAnOfflineStartAndNoException()
    {
        Keeps();
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();

        var result = await Check().RunAsync(Reads(), cancelled.Token);

        result.Should().BeEquivalentTo(new LicenceCheckResult(LicenceCheckKind.Valid) { DaysLeft = 21, Plan = "standard" });
    }

    [Fact]
    public void TheTimeLimitIsFiveSecondsUnlessSaid() =>
        new LicenceCheckOptions(new Uri("https://accounts.example.org/"), TestLicences.Keys).TimeLimit
            .Should().Be(TimeSpan.FromSeconds(5));

    // ---- another program writes the file while this start waits for the server ----

    [Theory]
    [InlineData("refused")]
    [InlineData("no answer")]
    [InlineData("a licence of the old registration")]
    public async Task ARegistrationOfTheOtherProgramDuringTheStartIsNotWrittenOver(string answer)
    {
        Keeps();
        var registered = new LicenceStoreState(TestLicences.Device, "device-token-of-the-other-program",
            LicenceOf(Issued, Expires), Salt, Issued, Issued); // the server time of a registration need not be later
        _pcClock = Issued + 5 * Day; // later than what is kept, so this start has something to write
        _server.Answer = _ =>
        {
            _store.Write(registered).Should().BeTrue();
            return answer switch
            {
                "refused" => new(401, """{"error":"device_unknown"}"""),
                "no answer" => new(200, "", Hang: true),
                _ => new(200, $$"""{"licence":"{{LicenceOf(Issued + 2 * Day, Expires + 2 * Day)}}","server_time":1,"expires_at":2}"""),
            };
        };

        var result = await Check(limit: answer == "no answer" ? ReachesTheServer : null).RunAsync(Reads());

        _store.Read().Should().Be(registered, "the old device token is dead on the server");
        result.Kind.Should().Be(LicenceCheckKind.Valid);
        result.StoreNotWritten.Should().BeFalse("the next start finds the newer registration");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ARenewalOfTheOtherProgramDuringTheStartIsNotWrittenOver(bool answered)
    {
        // The latest time was far ahead, and the other program's answer has put it right.
        var before = Keeps(latestTime: Issued + 400 * Day);
        var renewed = before with
        {
            Licence = LicenceOf(Issued + 5 * Day, Expires + 5 * Day), LastServerTime = Issued + 5 * Day, LatestTime = Issued + 5 * Day,
        };
        _pcClock = Issued + 401 * Day;
        _server.Answer = _ =>
        {
            _store.Write(renewed).Should().BeTrue();
            return answered
                ? new(200, $$"""{"licence":"{{LicenceOf(Issued + 5 * Day - 1, Expires + 5 * Day - 1)}}","server_time":1,"expires_at":2}""")
                : new(200, "", Hang: true);
        };

        var result = await Check(limit: answered ? null : ReachesTheServer).RunAsync(Reads());

        _store.Read().Should().Be(renewed);
        result.StoreNotWritten.Should().BeFalse();
    }

    [Theory]
    [InlineData(false, 600)] // no new time: the open time that the other program counted stays
    [InlineData(true, 3 * Day)] // an answer that tells the time is the latest time, also when that is smaller
    public async Task OpenTimeCountedByTheOtherProgramDuringTheStart(bool fresh, long expected)
    {
        var before = Keeps(latestTime: fresh ? Issued + 400 * Day : Issued);
        string renewed = LicenceOf(fresh ? Issued + 3 * Day : Issued, Expires + 5, plan: "pro");
        _server.Answer = _ =>
        {
            _store.MoveLatestTimeForward(before, 600)!.LatestTime.Should().Be(before.LatestTime + 600);
            return new(200, $$"""{"licence":"{{renewed}}","server_time":1,"expires_at":2}""");
        };

        await Check().RunAsync(Reads());

        _store.Read()!.Licence.Should().Be(renewed);
        _store.Read()!.LatestTime.Should().Be(Issued + expected);
    }

    [Fact]
    public async Task AStateFileThatIsGoneAfterTheAnswerIsWrittenAgain()
    {
        var before = Keeps();
        string renewed = LicenceOf(Issued + Day, Expires + Day);
        _server.Answer = _ =>
        {
            File.Delete(Path.Combine(_folder.Path, LicenceStore.FileName));
            return new(200, $$"""{"licence":"{{renewed}}","server_time":1,"expires_at":2}""");
        };

        await Check().RunAsync(Reads());

        _store.Read().Should().Be(before with { Licence = renewed, LastServerTime = Issued + Day, LatestTime = Issued + Day });
    }

    [Fact]
    public async Task ARegistrationIsWrittenWhenOnlyTheNumbersOfTheFileAreLater()
    {
        Keeps();
        ServerRegisters(Issued + Day);
        var registers = _server.Answer;
        _server.Answer = seen =>
        {
            Keeps(lastServerTime: Issued + 9 * Day).Should().NotBeNull(); // the other program renewed with the old token
            return registers(seen);
        };

        var result = await Check().RegisterAsync(Reads(), "booth@example.org", Password, "Booth PC");

        result.StoreNotWritten.Should().BeFalse();
        _store.Read()!.DeviceToken.Should().Be("device-token-new", "only a signed licence shows a later answer of the server");
        _store.Read()!.LastServerTime.Should().Be(Issued + 9 * Day, "the renewal of the other program is the later time");
    }

    [Theory]
    [InlineData(true)] // the server is honest: the registration is issued after the renewal
    [InlineData(false)] // another server gives back a recorded registration
    public async Task ARenewalOfTheOtherProgramJustBeforeARegistrationIsWrittenIsSeen(bool honest)
    {
        _store = new LicenceStore(_folder.Path) { LockWait = TimeSpan.FromMinutes(1) };
        Keeps();
        long renewed = Issued + 10 * Day;
        string renewal = LicenceOf(renewed, renewed + 21 * Day);
        ServerRegisters(honest ? renewed + 1 : Issued);
        _pcClock = Issued + 400 * Day;
        using var other = new LockHolder(_folder.Path, beforeLeaving: () => _store.Write(
            new(TestLicences.Device, DeviceToken, renewal, Salt, renewed, renewed)));

        var registration = Task.Run(() => Check().RegisterAsync(Reads(), "booth@example.org", Password, "Booth PC"));
        while (_server.Requests.Count < 2) await Task.Delay(5);
        await Task.Delay(150); // now it waits for the lock
        other.Leave();
        var registered = await registration;

        registered.Kind.Should().Be(honest ? LicenceCheckKind.Valid : LicenceCheckKind.Locked);
        _store.Read()!.DeviceToken.Should().Be(honest ? "device-token-new" : DeviceToken, "the later answer of the server is kept");
        _store.Read()!.LastServerTime.Should().Be(honest ? renewed + 1 : renewed);
        RenewalGives(renewal); // the recorded renewal again
        (await Check().RunAsync(Reads())).Kind.Should().Be(LicenceCheckKind.Locked);
    }

    // Two programs sign in at the same time. The server answers A, then B, and so ends the token of A; A's answer is late.
    [Theory]
    [InlineData(false)]
    [InlineData(true)] // a third program stays inside, so A goes on without the lock
    public async Task ALateAnswerDoesNotReplaceTheLaterRegistrationOfTheOtherProgram(bool withoutTheLock)
    {
        _server.Registers(Issued + 10, deviceToken: "device-token-a");
        var answerToA = _server.Answer;
        _server.Registers(Issued + 12, deviceToken: "device-token-b");
        var answerToB = _server.Answer;
        using var letAGoOn = new ManualResetEventSlim();
        var aIsAnswered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        int registrations = 0;
        _server.Answer = seen =>
        {
            if (seen.Path != "/v1/devices" || Interlocked.Increment(ref registrations) > 1) return answerToB(seen);
            aIsAnswered.SetResult();
            letAGoOn.Wait(TimeSpan.FromSeconds(8));
            return answerToA(seen);
        };
        _pcClock = Issued + 12;

        var a = Task.Run(() => Check().RegisterAsync(Reads(), "booth@example.org", Password, "Booth PC"));
        await aIsAnswered.Task;
        var b = await Check().RegisterAsync(Reads(), "booth@example.org", Password, "Booth PC");
        var keptByB = _store.Read()!;
        LicenceCheckResult late;
        using (withoutTheLock ? new LockHolder(_folder.Path) : null)
        {
            letAGoOn.Set();
            late = await a;
        }

        foreach (var result in new[] { late, b })
            result.Should().BeEquivalentTo(new LicenceCheckResult(LicenceCheckKind.Valid)
            {
                DaysLeft = 21, Plan = "standard", ServerAnswered = true,
            });
        keptByB.DeviceToken.Should().Be("device-token-b");
        keptByB.LastServerTime.Should().Be(Issued + 12);
        _store.Read().Should().Be(keptByB, "the server has already ended the token of the late answer");

        RenewalGives(LicenceOf(Issued + Day, Expires + Day));
        var started = await Check().RunAsync(Reads());

        started.Kind.Should().Be(LicenceCheckKind.Valid);
        started.RefusalCode.Should().BeNull();
        _server.Requests.Last().Authorization.Should().Be("Bearer device-token-b");
    }

    [Theory]
    [InlineData("the same second")]
    [InlineData("an earlier licence")]
    [InlineData("another device")]
    [InlineData("a licence of another key")]
    [InlineData("a licence of another device")]
    [InlineData("a licence of this device in a state of another")]
    public async Task ARegistrationIsWrittenUnlessALaterLicenceOfThisDeviceIsKept(string kept)
    {
        const string another = "0196f1c8-0000-7000-8000-00000000ffff";
        long answered = Issued + 10 * Day, later = answered + Day;
        string licence = kept switch
        {
            "the same second" => LicenceOf(answered, answered + 21 * Day),
            "an earlier licence" => LicenceOf(answered - 1, answered + 21 * Day),
            "a licence of another key" => LicenceOf(later, later + 21 * Day, keyValue: 8),
            "a licence of this device in a state of another" => LicenceOf(later, later + 21 * Day),
            "another device" or "a licence of another device" => LicenceOf(later, later + 21 * Day, device: another),
            _ => throw new ArgumentOutOfRangeException(nameof(kept)),
        };
        _store.Write(new(kept is "another device" or "a licence of this device in a state of another" ? another : TestLicences.Device,
                DeviceToken, licence, Salt, Issued, Issued))
            .Should().BeTrue();
        ServerRegisters(answered);
        _pcClock = answered;

        var result = await Check().RegisterAsync(Reads(), "booth@example.org", Password, "Booth PC");

        result.Kind.Should().Be(LicenceCheckKind.Valid);
        _store.Read()!.DeviceId.Should().Be(TestLicences.Device);
        _store.Read()!.DeviceToken.Should().Be("device-token-new");
    }

    // ---- the held licence is checked at every start ----

    [Fact]
    public async Task AStateFileFromAnotherPcIsNotThisPc()
    {
        Keeps(LicenceOf(Issued, Expires, AnotherPc));

        var offline = await Offline().RunAsync(Reads());
        ServerRefuses(403, "hardware_mismatch");
        var online = await Check().RunAsync(Reads());

        offline.Should().BeEquivalentTo(new LicenceCheckResult(LicenceCheckKind.NotThisPc));
        online.Should().BeEquivalentTo(new LicenceCheckResult(LicenceCheckKind.NotThisPc)
        {
            ServerAnswered = true, RefusalCode = "hardware_mismatch",
        });
    }

    [Fact]
    public async Task OneSharedValueWithTheLicenceIsNotThisPc()
    {
        // The same mainboard model with a default serial: one hash of three is the same.
        Keeps(LicenceOf(Issued, Expires, [ThisPc[0], AnotherPc[1], AnotherPc[2]]));

        (await Offline().RunAsync(Reads())).Kind.Should().Be(LicenceCheckKind.NotThisPc);
    }

    [Theory]
    [InlineData("another-disk-777", RawGuid)] // a new disk
    [InlineData(RawDisk, "11111111-2222-3333-4444-555555555555")] // Windows installed again
    public async Task APcWithOnePartReplacedSinceTheRegistrationIsStillThisPc(string disk, string guid)
    {
        Keeps();
        _pcClock = Issued + 5 * Day;

        var result = await Offline().RunAsync(Reads(disk, guid));

        result.Should().BeEquivalentTo(new LicenceCheckResult(LicenceCheckKind.Valid) { DaysLeft = 16, Plan = "standard" });
    }

    [Fact]
    public async Task TwoPartsReplacedIsNotThisPc()
    {
        Keeps();

        var result = await Offline().RunAsync(Reads("another-disk-777", "11111111-2222-3333-4444-555555555555"));

        result.Kind.Should().Be(LicenceCheckKind.NotThisPc);
    }

    [Theory]
    [InlineData("another key")]
    [InlineData("another device")]
    [InlineData("changed by hand")]
    [InlineData("no licence")]
    public async Task AHeldLicenceThatIsNotTheServersForThisDeviceIsNoLicence(string what)
    {
        string good = LicenceOf(Issued, Expires);
        Keeps(what switch
        {
            "another key" => LicenceOf(Issued, Expires, keyValue: 8),
            "another device" => LicenceOf(Issued, Expires, device: "0196f1c8-0000-7000-8000-00000000ffff"),
            // the payload of a licence to the year 2100 under the signature of the real one
            "changed by hand" => LicenceOf(Issued, 4_102_444_800).Split('.')[0] + "." + good.Split('.')[1],
            _ => "not-a-licence",
        });

        var result = await Offline().RunAsync(Reads());

        result.Should().BeEquivalentTo(new LicenceCheckResult(LicenceCheckKind.NotRegistered));
    }

    [Fact]
    public async Task AnAcceptedRenewalReplacesAHeldLicenceThatWasNoLicence()
    {
        Keeps("not-a-licence");
        RenewalGives(LicenceOf(Issued + Day, Issued + 22 * Day));

        var result = await Check().RunAsync(Reads());

        result.Kind.Should().Be(LicenceCheckKind.Valid);
        LicenceToken.Verify(_store.Read()!.Licence, TestLicences.Keys).Ok.Should().BeTrue();
    }

    [Fact]
    public async Task AKeptTimeMadeSmallerByHandDoesNotHideAClockSetBack()
    {
        // The plain numbers of the file were set to 0; the signed issued_at of the licence still counts.
        Keeps(lastServerTime: 0, latestTime: 0);
        _pcClock = Issued - Day - 1;

        var result = await Offline().RunAsync(Reads());

        result.Kind.Should().Be(LicenceCheckKind.Grace);
        result.ClockSetBack.Should().BeTrue();
    }

    [Fact]
    public void OptionsThatCannotWorkAreRefusedWhenTheCheckIsMade()
    {
        var noKeys = () => new LicenceCheck(new LicenceCheckOptions(_server.Address, null!), _store, _http, () => default);
        var noServer = () => new LicenceCheck(new LicenceCheckOptions(null!, TestLicences.Keys), _store, _http, () => default);

        noKeys.Should().Throw<ArgumentNullException>();
        noServer.Should().Throw<ArgumentNullException>();
    }
}
