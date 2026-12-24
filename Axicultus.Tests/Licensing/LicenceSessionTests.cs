using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Axicultus.Licensing;
using FluentAssertions;
using Xunit;
using static Axicultus.Wpf.Tests.Licensing.TestPc;

namespace Axicultus.Wpf.Tests.Licensing;

/// <summary>
/// The licence state of one run of a program, against the loopback stand-in and a clock that the tests move. The
/// hardware is made up; no real PC is read and no file outside the test's folder is written.
/// </summary>
public sealed class LicenceSessionTests : IAsyncLifetime
{
    private const string Email = "booth@example.org";
    private static readonly TimeSpan Soon = TimeSpan.FromSeconds(10);

    private readonly TempFolder _folder = new();
    private readonly HttpClient _http = new();
    private readonly ManualTime _time = new();
    private readonly List<LicenceSession> _sessions = [];
    private StandInServer _server = null!;
    private LicenceStore _store = null!;

    public async Task InitializeAsync()
    {
        _server = await StandInServer.StartAsync();
        _store = new LicenceStore(_folder.Path);
    }

    public async Task DisposeAsync()
    {
        foreach (var session in _sessions) session.Dispose();
        _http.Dispose();
        await _server.DisposeAsync();
        _folder.Dispose();
    }

    private LicenceSession Session(Func<HardwareReads?>? read = null, TimeSpan? limit = null, Uri? server = null)
    {
        var session = new LicenceSession(
            new LicenceCheckOptions(server ?? _server.Address, TestLicences.Keys) { TimeLimit = limit ?? Soon },
            _folder.Path, read ?? (static () => Reads()), _http, _time);
        _sessions.Add(session);
        return session;
    }

    // Nothing listens there; the short limit is because Windows takes about two seconds to say so.
    private LicenceSession Offline() => Session(limit: TimeSpan.FromMilliseconds(300), server: StandInServer.ClosedAddress());

    private LicenceStoreState Keeps(string? licence = null, long? latestTime = null)
    {
        var state = new LicenceStoreState(TestLicences.Device, DeviceToken, licence ?? LicenceOf(Issued, Expires), Salt,
            Issued, latestTime ?? Issued);
        _store.Write(state).Should().BeTrue();
        return state;
    }

    private IEnumerable<string> Paths => _server.Requests.Select(seen => seen.Path);

    private static async Task Until(Func<bool> done)
    {
        for (int tries = 0; !done(); tries++)
        {
            tries.Should().BeLessThan(500, "it should have happened by now");
            await Task.Delay(20);
        }
    }

    // ---- off ----

    [Fact]
    public async Task AnOffSessionAllowsEverythingAndTouchesNothing()
    {
        string folder = Path.Combine(_folder.Path, "not-made");
        int notices = 0;
        using (var session = new LicenceSession(null, folder, () => throw new InvalidOperationException("the hardware was read"), _http, _time))
        {
            session.Changed += () => notices++;

            session.StartAsync().IsCompletedSuccessfully.Should().BeTrue();
            (await session.RegisterAsync(Email, Password, "Booth PC")).Should().BeNull();
            session.CountOpenTime();

            session.Gate.Should().BeSameAs(LicenceGate.Off);
            session.CanRegister.Should().BeFalse();
        }
        using (LicenceSession.Off()) LicenceSession.Off().Gate.Should().BeSameAs(LicenceGate.Off);
        new LicenceSession(null, null, static () => null).Gate.Should().BeSameAs(LicenceGate.Off);

        notices.Should().Be(0);
        Directory.Exists(folder).Should().BeFalse();
        _server.Requests.Should().BeEmpty();
        _time.Timers.Should().BeEmpty();
    }

    [Fact]
    public async Task AFixedSessionStaysInItsGate()
    {
        var gate = LicenceGateTests.GateOf(LicenceGateKind.Grace);
        using var session = LicenceSession.Fixed(gate);

        await session.StartAsync();

        (await session.RegisterAsync(Email, Password, "Booth PC")).Should().BeNull();
        session.Gate.Should().BeSameAs(gate);
        session.CanRegister.Should().BeFalse();
    }

    // ---- the start check ----

    [Fact]
    public async Task UntilTheCheckEndsTheGateIsChecking()
    {
        Keeps();
        using var answer = new ManualResetEventSlim();
        string renewed = LicenceOf(Issued + Day, Expires + Day);
        _server.Answer = _ => { answer.Wait(Soon); return new(200, $$"""{"licence":"{{renewed}}","server_time":1,"expires_at":2}"""); };
        var session = Session();
        session.Gate.Should().BeSameAs(LicenceGate.Checking);

        var start = session.StartAsync();
        await Until(() => !_server.Requests.IsEmpty);
        session.Gate.Should().BeSameAs(LicenceGate.Checking);
        session.CanRegister.Should().BeTrue();
        answer.Set();
        await start;

        session.Gate.Kind.Should().Be(LicenceGateKind.Valid);
        session.Gate.Result!.ServerAnswered.Should().BeTrue();
        session.Gate.DaysLeft.Should().Be(21);
    }

    [Fact]
    public async Task TheCheckRunsOffTheCallersThread()
    {
        using var read = new ManualResetEventSlim();
        var session = Session(() => { read.Wait(Soon); return Reads(); });

        var start = session.StartAsync();
        start.IsCompleted.Should().BeFalse("the reading of the hardware must not hold the window up");
        read.Set();
        await start;

        session.Gate.Kind.Should().Be(LicenceGateKind.NotRegistered);
        _server.Requests.Should().BeEmpty("there is nothing to renew");
    }

    [Fact]
    public async Task TheCheckIsDoneOnceHoweverOftenItIsAsked()
    {
        Keeps();
        _server.RenewalGives(LicenceOf(Issued + Day, Expires + Day));
        var session = Session();

        var first = session.StartAsync();
        session.StartAsync().Should().BeSameAs(first);
        await first;
        session.StartAsync().Should().BeSameAs(first);

        _server.Requests.Should().HaveCount(1);
        _time.Timers.Should().HaveCount(1);
    }

    [Fact]
    public async Task AStartWithoutTheServerRunsOnTheKeptLicence()
    {
        Keeps();
        _time.Clock = Issued + 2 * Day;
        var session = Offline();

        await session.StartAsync();

        session.Gate.Kind.Should().Be(LicenceGateKind.Valid);
        session.Gate.Result!.ServerAnswered.Should().BeFalse();
    }

    [Fact]
    public async Task AReaderThatThrowsIsUnreadableHardware()
    {
        var session = Session(() => throw new InvalidOperationException("no hardware"));

        await session.StartAsync();

        session.Gate.Kind.Should().Be(LicenceGateKind.HardwareUnreadable);
    }

    [Fact]
    public async Task ACheckThatFailsLeavesAWayOutAndNotChecking()
    {
        // The one way in for an exception that the check does not catch: the values are asked while it runs.
        var session = Session(() => new HardwareReads
        {
            SmbiosTable = Smbios.Table(Smbios.Bios(), Smbios.End()),
            OnboardNetworkAddresses = new ThrowingList(),
        });

        await session.StartAsync();

        session.Gate.Kind.Should().Be(LicenceGateKind.NotRegistered);
        (await session.RegisterAsync(Email, Password, "Booth PC"))!.Kind.Should().Be(LicenceCheckKind.NotRegistered);
    }

    private sealed class ThrowingList : IReadOnlyList<byte[]>
    {
        public byte[] this[int index] => throw new InvalidOperationException("no addresses");
        public int Count => 1;
        public IEnumerator<byte[]> GetEnumerator() => throw new InvalidOperationException("no addresses");
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }

    [Fact]
    public async Task TheNoticeComesOnceAfterTheGateIsSetAndPastAHandlerThatThrows()
    {
        var session = Session();
        var seen = new List<LicenceGateKind>();
        session.Changed += () => throw new ObjectDisposedException("a window that is closing");
        session.Changed += () => seen.Add(session.Gate.Kind);

        await session.StartAsync();

        seen.Should().Equal(LicenceGateKind.NotRegistered);
    }

    [Fact]
    public async Task ClosingDuringTheCheckEndsItWithoutAGate()
    {
        var kept = Keeps();
        _server.Answer = _ => new(200, "", Hang: true);
        var session = Session(limit: TimeSpan.FromMinutes(5));
        int notices = 0;
        session.Changed += () => notices++;
        var start = session.StartAsync();
        await Until(() => !_server.Requests.IsEmpty);

        session.Dispose();
        await start.WaitAsync(Soon);

        session.Gate.Should().BeSameAs(LicenceGate.Checking);
        notices.Should().Be(0);
        // (the check may still make its timer before the end takes it away)
        _time.Timers.Where(timer => !timer.Disposed).Should().BeEmpty("a timer that is made after the end would never be stopped");
        _store.Read().Should().Be(kept);
    }

    [Fact]
    public async Task AStartAfterTheEndDoesNothing()
    {
        Keeps();
        bool read = false;
        var session = Session(() => { read = true; return Reads(); });
        session.Dispose();

        await session.StartAsync();

        read.Should().BeFalse();

        _server.Requests.Should().BeEmpty();
        session.Gate.Should().BeSameAs(LicenceGate.Checking);
    }

    // ---- the registration ----

    [Fact]
    public async Task ARegistrationOpensAPcThatWasNotRegistered()
    {
        _server.Registers(Issued);
        var session = Session();
        var seen = new List<LicenceGateKind>();
        session.Changed += () => seen.Add(session.Gate.Kind);
        await session.StartAsync();

        var result = await session.RegisterAsync(Email, Password, "Booth PC");

        result!.Kind.Should().Be(LicenceCheckKind.Valid);
        session.Gate.Result.Should().BeSameAs(result);
        seen.Should().Equal(LicenceGateKind.NotRegistered, LicenceGateKind.Valid);
        _store.Read()!.DeviceToken.Should().Be("device-token-new");
        LicenceText.Registration(result, session.Gate).Should().Be(LicenceText.Get("Licence", "Register_Done"));

        // The open time counts from the registration on.
        _time.Seconds += 50;
        session.CountOpenTime();
        _store.Read()!.LatestTime.Should().Be(Issued + 50);
    }

    [Fact]
    public async Task ARegistrationDoesNotHoldTheWindowUp()
    {
        _server.Registers(Issued);
        using var read = new ManualResetEventSlim(true);
        bool wasRead = false;
        var session = Session(() => { read.Wait(Soon); wasRead = true; return Reads(); });
        await session.StartAsync();
        read.Reset();
        wasRead = false;

        var registration = session.RegisterAsync(Email, Password, "Booth PC");
        wasRead.Should().BeFalse("the call must not wait for the hardware");
        read.Set();

        (await registration)!.Kind.Should().Be(LicenceCheckKind.Valid);
    }

    [Fact]
    public async Task ARefusedRegistrationLeavesTheGate()
    {
        Keeps();
        _time.Clock = Expires + 100 * Day;
        _server.Refuses(402, "subscription_ended");
        var session = Session();
        await session.StartAsync();
        var before = session.Gate;
        var kept = _store.Read();
        int notices = 0;
        session.Changed += () => notices++;

        var result = await session.RegisterAsync(Email, Password, "Booth PC");

        before.Kind.Should().Be(LicenceGateKind.Locked);
        result!.Kind.Should().Be(LicenceCheckKind.NotRegistered);
        result.RefusalCode.Should().Be("subscription_ended");
        session.Gate.Should().BeSameAs(before);
        notices.Should().Be(0);
        _store.Read().Should().Be(kept);
    }

    [Fact]
    public async Task ARefusedRegistrationDoesNotTurnUnreadableHardwareIntoNotRegistered()
    {
        // NotRegistered allows as much as HardwareUnreadable, so only "a licence was accepted" keeps the state.
        int reads = 0;
        var session = Session(() => reads++ == 0 ? null : Reads());
        _server.Refuses(401, "bad_credentials");
        await session.StartAsync();

        (await session.RegisterAsync(Email, Password, "Booth PC"))!.RefusalCode.Should().Be("bad_credentials");

        session.Gate.Kind.Should().Be(LicenceGateKind.HardwareUnreadable);
    }

    [Fact]
    public async Task ARegistrationNeverTakesAwayWhatWasAllowed()
    {
        Keeps();
        _server.RenewalGives(LicenceOf(Issued + Day, Expires + Day));
        var session = Session();
        await session.StartAsync();
        var before = session.Gate;
        // The clock is wrong by months, and the answer is no newer than what is kept, so the clock is asked.
        _time.Clock = Expires + 100 * Day;
        _server.Registers(Issued + Day);

        var result = await session.RegisterAsync(Email, Password, "Booth PC");

        before.Kind.Should().Be(LicenceGateKind.Valid);
        result!.Kind.Should().Be(LicenceCheckKind.Locked);
        session.Gate.Should().BeSameAs(before, "a show may be running");
        LicenceText.Registration(result, session.Gate).Should().Be(LicenceText.Get("Licence", "Register_DoneRestart"));
    }

    [Fact]
    public async Task ARegistrationWaitsForTheStartCheck()
    {
        Keeps();
        _server.Registers(Issued + Day);
        var registers = _server.Answer;
        _server.Answer = seen =>
        {
            if (seen.Path is "/v1/sessions" or "/v1/devices") return registers(seen);
            Thread.Sleep(200);
            return new(401, """{"error":"device_unknown"}""");
        };
        var session = Session();

        await session.RegisterAsync(Email, Password, "Booth PC"); // the start was not even asked for

        Paths.Should().HaveCount(3);
        Paths.Skip(1).Should().Equal("/v1/sessions", "/v1/devices");
        session.Gate.Kind.Should().Be(LicenceGateKind.Valid);
    }

    [Fact]
    public async Task TwoRegistrationsRunOneAfterTheOther()
    {
        _server.Registers(Issued);
        var registers = _server.Answer;
        _server.Answer = seen => { Thread.Sleep(150); return registers(seen); };
        var session = Session();
        await session.StartAsync();

        await Task.WhenAll(session.RegisterAsync(Email, Password, "Booth PC"), session.RegisterAsync(Email, Password, "Booth PC"));

        Paths.Should().Equal("/v1/sessions", "/v1/devices", "/v1/sessions", "/v1/devices");
    }

    [Fact]
    public async Task ARegistrationReadsTheHardwareAgain()
    {
        int reads = 0;
        _server.Registers(Issued);
        var session = Session(() => reads++ == 0 ? null : Reads());
        await session.StartAsync();
        session.Gate.Kind.Should().Be(LicenceGateKind.HardwareUnreadable);

        await session.RegisterAsync(Email, Password, "Booth PC");

        session.Gate.Kind.Should().Be(LicenceGateKind.Valid);
    }

    [Fact]
    public async Task TheSessionsOwnClientFollowsNoRedirect()
    {
        _server.Answer = seen => seen.Path == "/v1/sessions" ? new(307, "", Location: "/elsewhere") : new(200, "{}");
        using var session = new LicenceSession(new(_server.Address, TestLicences.Keys) { TimeLimit = Soon }, _folder.Path,
            static () => Reads(), time: _time);

        var result = await session.RegisterAsync(Email, Password, "Booth PC");

        result!.Kind.Should().Be(LicenceCheckKind.NotRegistered);
        Paths.Should().Equal("/v1/sessions"); // the password went to the one address only
    }

    [Fact]
    public async Task ARegistrationAfterTheEndGivesNoAnswerAndNoFault()
    {
        var session = Session();
        await session.StartAsync();
        session.Dispose();
        session.Dispose();

        var result = await session.RegisterAsync(Email, Password, "Booth PC");

        result.Should().BeEquivalentTo(new LicenceCheckResult(LicenceCheckKind.NotRegistered));
        _server.Requests.Should().BeEmpty();
    }

    // ---- the open time ----

    [Fact]
    public async Task TheTimerMovesTheLatestTimeByTheTimeOpen()
    {
        long kept = Keeps(latestTime: Issued + Day).LatestTime;
        _time.Clock = Issued - 365 * Day; // behind: only the count can move the time
        var session = Offline();
        await session.StartAsync();
        var timer = _time.Timers.Should().ContainSingle().Subject;
        (timer.DueTime, timer.Period).Should().Be((TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(5)));

        _time.Seconds += 300;
        timer.Fire();
        _store.Read()!.LatestTime.Should().Be(kept + 300);
        _time.Seconds += 300;
        timer.Fire();
        _store.Read()!.LatestTime.Should().Be(kept + 600, "the time counts from the start, once");

        _time.Seconds += 100;
        session.Dispose();
        _store.Read()!.LatestTime.Should().Be(kept + 700, "the end counts what the timer had not yet");
        timer.Disposed.Should().BeTrue();

        _time.Seconds += 100;
        timer.Fire(); // one that was on its way
        _store.Read()!.LatestTime.Should().Be(kept + 700);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task TwoProgramsOnOneFolderCountOnce(bool firstFirst)
    {
        long kept = Keeps().LatestTime;
        var (one, other) = (Offline(), Offline());
        await one.StartAsync();
        await other.StartAsync();
        var order = firstFirst ? new[] { one, other } : [other, one];

        foreach (long open in new[] { 600, 900 })
        {
            _time.Seconds = open;
            foreach (var session in order) session.CountOpenTime();
            _store.Read()!.LatestTime.Should().Be(kept + open);
        }
    }

    [Fact]
    public async Task AWrongClockThatAnAnswerHasPutRightDoesNotComeBack()
    {
        Keeps();
        _time.Clock = Issued + 400 * Day;
        _server.RenewalGives(LicenceOf(Issued + Day, Expires + Day));
        var first = Session();
        await first.StartAsync();
        _time.Seconds += 600;
        first.CountOpenTime();
        first.Dispose();
        _store.Read()!.LatestTime.Should().Be(Issued + Day + 600, "the clock of the PC has no part in the open time");

        _time.Clock = Issued + 2 * Day; // set right, and no internet
        var next = Offline();
        await next.StartAsync();

        next.Gate.Kind.Should().Be(LicenceGateKind.Valid);
    }

    [Fact]
    public async Task AfterTheOtherProgramsRenewalThisOneCountsFromTheTimeOfTheAnswer()
    {
        Keeps(latestTime: Issued + 400 * Day);
        _time.Clock = Issued + 400 * Day;
        var offline = Offline();
        await offline.StartAsync();
        offline.Gate.Kind.Should().Be(LicenceGateKind.Locked);
        _server.RenewalGives(LicenceOf(Issued + Day, Expires + Day));
        await Session().StartAsync();

        _time.Seconds += 600;
        offline.CountOpenTime();
        _store.Read()!.LatestTime.Should().Be(Issued + Day, "its open time belongs to the time that was wrong");
        _time.Seconds += 300;
        offline.CountOpenTime();
        _store.Read()!.LatestTime.Should().Be(Issued + Day + 300);
        offline.Gate.Kind.Should().Be(LicenceGateKind.Locked, "the state changes at a start and at a registration only");
    }

    [Fact]
    public async Task AReadThatFailsOnceDoesNotDropTheCount()
    {
        long kept = Keeps().LatestTime;
        var session = Offline();
        await session.StartAsync();

        _time.Seconds += 100;
        using (new FileStream(Path.Combine(_folder.Path, LicenceStore.FileName), FileMode.Open, FileAccess.Read, FileShare.None))
            session.CountOpenTime();
        _store.Read()!.LatestTime.Should().Be(kept);
        _time.Seconds += 100;
        session.CountOpenTime();

        _store.Read()!.LatestTime.Should().Be(kept + 200);
    }

    [Fact]
    public async Task ATickThatFindsTheLockTakenIsMadeUpForByTheNextOne()
    {
        long kept = Keeps().LatestTime;
        var session = Offline();
        await session.StartAsync();

        _time.Seconds += 300;
        using (new LockHolder(_folder.Path)) session.CountOpenTime();
        _store.Read()!.LatestTime.Should().Be(kept);
        _time.Seconds += 300;
        session.CountOpenTime();

        _store.Read()!.LatestTime.Should().Be(kept + 600);
    }

    [Fact]
    public async Task TheWaitForTheLockIsNotCountedTwice()
    {
        Keeps();
        var session = Offline();
        await session.StartAsync();
        long renewed = Issued + Day; // by the other program: this one needs a new start of its count
        _store.Write(new(TestLicences.Device, DeviceToken, LicenceOf(renewed, Expires + Day), Salt, renewed, renewed)).Should().BeTrue();

        using (var other = new LockHolder(_folder.Path, beforeLeaving: () => _time.Seconds += 100))
        using (new Timer(_ => other.Leave(), null, 200, Timeout.Infinite))
            session.CountOpenTime();
        _time.Seconds += 10;
        session.CountOpenTime();

        _store.Read()!.LatestTime.Should().Be(renewed + 10, "the time is taken after the file was read");
    }

    [Fact]
    public async Task ACountThatFailsDoesNotEndTheProgram()
    {
        Keeps();
        var session = Offline();
        await session.StartAsync();
        _time.Broken = true;

        var tick = _time.Timers.Single().Fire;

        tick.Should().NotThrow("on the timer's thread it would end the program");
    }

    [Fact]
    public async Task OpenTimeWithoutAStateWritesNothing()
    {
        var session = Session();
        await session.StartAsync();
        _time.Seconds += 600;
        _time.Timers.Single().Fire();
        session.Dispose();

        Directory.EnumerateFileSystemEntries(_folder.Path).Should().BeEmpty();
    }
}
