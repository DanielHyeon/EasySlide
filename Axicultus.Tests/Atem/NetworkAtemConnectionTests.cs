using System;
using System.Collections.Concurrent;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Axicultus.Atem;
using Xunit;

namespace Axicultus.Wpf.Tests.Atem;

public sealed class NetworkAtemConnectionTests
{
    private static NetworkAtemConnection.Timing Timing(int silenceMs = 5000, int resendMs = 100, int maxResends = 30, int firstPacketId = 1, int firstRetryMs = 1000, int maxRetryMs = 2000) =>
        new(TimeSpan.FromMilliseconds(5), TimeSpan.FromMilliseconds(silenceMs), TimeSpan.FromMilliseconds(firstRetryMs), TimeSpan.FromMilliseconds(maxRetryMs),
            TimeSpan.FromMilliseconds(resendMs), maxResends, firstPacketId);

    private sealed class Watched : IDisposable
    {
        public readonly NetworkAtemConnection Connection;
        public readonly ConcurrentQueue<AtemStatus> Seen = new();

        public Watched(FakeAtem fake, NetworkAtemConnection.Timing timing, string address = "127.0.0.1")
        {
            Connection = new NetworkAtemConnection(address, fake.Port, timing);
            Connection.StatusChanged += (_, status) => Seen.Enqueue(status);
        }

        public AtemStatus Status => Connection.Status;

        public Task Connected() => Eventually.True(() => Status.State == AtemState.Connected, "connected");

        public Task Is(AtemStatus status) => Eventually.True(() => Status == status, status.ToString());

        public Task<bool> Set(int camera) => Connection.SetProgramInputAsync(camera).Within();

        public void Dispose() => Connection.Dispose();
    }

    private static async Task<Watched> Connect(FakeAtem fake, NetworkAtemConnection.Timing timing)
    {
        var watched = new Watched(fake, timing);
        watched.Connection.Start();
        await watched.Connected();
        return watched;
    }

    private static byte[] Body(int me, int input) => [(byte)me, 0, (byte)(input >> 8), (byte)input];

    private static readonly AtemStatus Lost = new(AtemState.Failed, AtemFailure.ConnectionLost);

    /// <summary>After Dispose: once an event already under way has had time to finish, nothing more is sent or raised.</summary>
    private static async Task NothingAfter(Watched atem, FakeAtem fake)
    {
        await Task.Delay(150);
        int received = fake.Received;
        int events = atem.Seen.Count;
        await Task.Delay(400);
        Assert.Equal(received, fake.Received);
        Assert.Equal(events, atem.Seen.Count);
    }

    [Fact]
    public async Task ConnectsAndReadsTheProgramInput()
    {
        using var fake = new FakeAtem { Program = 3 };
        using var atem = await Connect(fake, Timing());

        Assert.Equal(new AtemStatus(AtemState.Connected, AtemFailure.None, 3), atem.Status);
        await Eventually.True(() => atem.Seen.LastOrDefault() == atem.Status, "the latest status raised");
    }

    [Fact]
    public async Task AcknowledgesTheHandshakeWithTheHelloSessionAndEveryLaterPacketWithTheSwitchers()
    {
        using var fake = new FakeAtem(keepAliveMs: 20);
        using var atem = await Connect(fake, Timing());

        Assert.Equal((0x53ab, 0), fake.Acks[0]);
        int keepAlive = fake.LastSentId;
        await Eventually.True(() => fake.Acks.Contains((fake.Session, keepAlive)), "the empty keep-alive acknowledged");
        Assert.All(fake.Acks.Skip(1), ack => Assert.Equal(fake.Session, ack.Session));
        Assert.NotEqual(fake.HelloSession, fake.Session);
    }

    [Fact]
    public async Task SetSendsCPgIAndTheStatusFollowsOnlyTheSwitchersPrgI()
    {
        using var fake = new FakeAtem { Program = 1, EchoProgram = false };
        using var atem = await Connect(fake, Timing());

        Assert.True(await atem.Set(3));

        var command = Assert.Single(fake.Commands);
        Assert.Equal("CPgI", command.Name);
        Assert.Equal(Body(0, 3), command.Body);
        Assert.Equal(3, fake.Program);
        Assert.Equal(1, atem.Status.ProgramInput);

        fake.SendProgramState();
        await Eventually.True(() => atem.Status.ProgramInput == 3, "the PrgI followed");
    }

    [Fact]
    public async Task FollowsAChangeMadeOnTheSwitcher()
    {
        using var fake = new FakeAtem { Program = 1 };
        using var atem = await Connect(fake, Timing());

        fake.SetProgram(2);
        await Eventually.True(() => atem.Status.ProgramInput == 2, "camera 2");
        fake.SetProgram(4);
        await Eventually.True(() => atem.Status.ProgramInput == 4, "camera 4");
    }

    [Fact]
    public async Task EventsComeOneAtATimeInOrderAndTheLastIsTheLatestStatus()
    {
        using var fake = new FakeAtem { Program = 1 };
        using var atem = await Connect(fake, Timing());
        await Eventually.True(() => atem.Seen.LastOrDefault()?.ProgramInput == 1, "camera 1 raised");
        var finished = new ConcurrentQueue<int>();
        int inside = 0;
        bool overlapped = false;
        atem.Connection.StatusChanged += (_, status) =>
        {
            if (Interlocked.Increment(ref inside) > 1) overlapped = true;
            Thread.Sleep(30); // a slow screen
            finished.Enqueue(status.ProgramInput);
            Interlocked.Decrement(ref inside);
        };

        for (int input = 2; input <= 4; input++)
        {
            fake.SetProgram(input);
            await Task.Delay(10);
        }

        await Eventually.True(() => finished.LastOrDefault() == 4, "camera 4 raised");
        Assert.False(overlapped);
        Assert.Equal(finished.Order(), finished); // some may be skipped, none comes back after a newer one
    }

    [Theory]
    [InlineData(0)]     // black
    [InlineData(5)]
    [InlineData(1000)]  // colour bars
    [InlineData(2001)]  // colour 1
    [InlineData(3010)]  // media player 1
    [InlineData(10010)] // program
    public async Task AnInputThatIsNotACameraReportsZero(int input)
    {
        using var fake = new FakeAtem { Program = 2 };
        using var atem = await Connect(fake, Timing());

        fake.SetProgram(input);
        await Eventually.True(() => atem.Status.ProgramInput == 0, "no camera");
        fake.SetProgram(4);
        await Eventually.True(() => atem.Status.ProgramInput == 4, "camera 4 again");
    }

    [Fact]
    public async Task AHandlerThatThrowsDoesNotKeepTheStatusFromTheOthers()
    {
        using var fake = new FakeAtem { Program = 2 };
        using var atem = new NetworkAtemConnection("127.0.0.1", fake.Port, Timing());
        var seen = new ConcurrentQueue<AtemStatus>();
        atem.StatusChanged += (_, _) => throw new InvalidOperationException("a broken screen"); // the first subscriber
        atem.StatusChanged += (_, status) => seen.Enqueue(status);
        atem.Start();

        await Eventually.True(() => seen.LastOrDefault() == new AtemStatus(AtemState.Connected, AtemFailure.None, 2), "the second subscriber told");
    }

    [Fact]
    public async Task AHandlerThatThrowsDoesNotStopTheConnection()
    {
        using var fake = new FakeAtem { Program = 1 };
        using var atem = new Watched(fake, Timing());
        atem.Connection.StatusChanged += (_, _) => throw new InvalidOperationException("a broken screen");
        atem.Connection.Start();
        await atem.Connected();

        fake.SetProgram(2);

        await Eventually.True(() => atem.Status.ProgramInput == 2, "camera 2");
        await Eventually.True(() => atem.Seen.LastOrDefault()?.ProgramInput == 2, "later events still raised");
    }

    [Fact]
    public async Task AHandlerThatWaitsForTheCallerNeverHoldsTheCaller()
    {
        // What Dispatcher.Invoke in a screen's handler does while the UI thread presses "reconnect" or closes the window.
        using var fake = new FakeAtem { Program = 1 };
        using var atem = await Connect(fake, Timing());
        var callerReturned = new ManualResetEventSlim();
        var handlerWaiting = new ManualResetEventSlim();
        bool handlerGaveUp = false;
        atem.Connection.StatusChanged += (_, status) =>
        {
            if (status.ProgramInput != 3) return;
            handlerWaiting.Set();
            handlerGaveUp = !callerReturned.Wait(TimeSpan.FromSeconds(30));
        };
        fake.SetProgram(3);
        await Task.Run(() => handlerWaiting.Wait(TimeSpan.FromSeconds(20)));
        Assert.True(handlerWaiting.IsSet);

        atem.Connection.Reconnect();
        _ = atem.Connection.SetProgramInputAsync(2);
        atem.Connection.Dispose();
        callerReturned.Set();

        Assert.False(handlerGaveUp);
    }

    [Fact]
    public async Task TheCallersOwnChangeIsNeverRaisedOnTheCallersThread()
    {
        using var fake = new FakeAtem { Program = 1 };
        using var atem = await Connect(fake, Timing());
        await Eventually.True(() => atem.Seen.LastOrDefault() == atem.Status, "events settled");
        var callerReturned = new ManualResetEventSlim();
        var handlerWaiting = new ManualResetEventSlim();
        var handlerDone = new ManualResetEventSlim();
        bool handlerGaveUp = false;
        int caller = Environment.CurrentManagedThreadId;
        bool onCaller = false;
        atem.Connection.StatusChanged += (_, _) =>
        {
            if (handlerWaiting.IsSet) return;
            onCaller = Environment.CurrentManagedThreadId == caller;
            handlerWaiting.Set();
            handlerGaveUp = !callerReturned.Wait(TimeSpan.FromSeconds(30));
            handlerDone.Set();
        };

        atem.Connection.Reconnect(); // raises "connecting"
        Assert.True(handlerWaiting.Wait(TimeSpan.FromSeconds(20))); // the handler runs, and waits, while the caller goes on
        _ = atem.Connection.SetProgramInputAsync(2);
        atem.Connection.Dispose();
        callerReturned.Set();

        await Task.Run(() => handlerDone.Wait(TimeSpan.FromSeconds(40)));
        Assert.False(handlerGaveUp);
        Assert.False(onCaller);
    }

    [Fact]
    public async Task OnlyTheFirstMixEffectBlockCounts()
    {
        using var fake = new FakeAtem { Program = 1 };
        using var atem = await Connect(fake, Timing());

        fake.SendCommands([.. FakeAtem.Command("PrgI", Body(0, 2)), .. FakeAtem.Command("PrgI", Body(1, 4))]);

        await Eventually.True(() => atem.Status.ProgramInput == 2, "ME 0's camera 2");
        fake.SetProgram(3);
        await Eventually.True(() => atem.Status.ProgramInput == 3, "camera 3");
        Assert.DoesNotContain(atem.Seen, s => s.ProgramInput == 4);
    }

    public static readonly TheoryData<byte[]> Malformed = new()
    {
        new byte[] { 0x00, 0x04, 0x00, 0x00, (byte)'P', (byte)'r', (byte)'g', (byte)'I' },              // length below 8
        new byte[] { 0x00, 0x00, 0x00, 0x00, (byte)'P', (byte)'r', (byte)'g', (byte)'I', 0, 0, 0, 4 }, // length 0
        new byte[] { 0x00, 0xff, 0x00, 0x00, (byte)'P', (byte)'r', (byte)'g', (byte)'I', 0, 0, 0, 4 }, // longer than the packet
    };

    [Theory]
    [MemberData(nameof(Malformed))]
    public async Task AMalformedCommandEndsTheParseOfItsPacketAndNothingElse(byte[] malformed)
    {
        using var fake = new FakeAtem { Program = 1 };
        using var atem = await Connect(fake, Timing());

        fake.SendCommands([.. FakeAtem.Command("PrgI", Body(0, 2)), .. malformed, .. FakeAtem.Command("PrgI", Body(0, 4))]);
        await Eventually.True(() => atem.Status.ProgramInput == 2, "the command before the malformed one");
        fake.SendCommands(FakeAtem.Command("PrgI", 0, 0)); // a body too short to hold the source
        fake.SetProgram(3);

        await Eventually.True(() => atem.Status.ProgramInput == 3, "the next packet");
        Assert.DoesNotContain(atem.Seen, s => s.ProgramInput == 4);
        Assert.Equal(AtemState.Connected, atem.Status.State);
    }

    [Fact]
    public async Task ADatagramWhoseSizeDoesNotMatchItsHeaderIsIgnored()
    {
        using var fake = new FakeAtem { Program = 1 };
        using var atem = await Connect(fake, Timing());
        var datagram = fake.NextReliable(FakeAtem.Command("PrgI", Body(0, 4)));

        fake.SendRaw([.. datagram, 0]);   // longer than its header says
        fake.SendRaw(datagram[..^1]);     // shorter than its header says
        fake.SendRaw(datagram[..11]);     // shorter than a header
        await Task.Delay(300);
        Assert.Equal(1, atem.Status.ProgramInput);

        fake.SetProgram(2); // the id the ignored ones carried
        await Eventually.True(() => atem.Status.ProgramInput == 2, "the real packet with that id");
    }

    [Fact]
    public async Task APacketAfterAGapIsNeitherTakenNorAcknowledgedUntilTheGapIsFilled()
    {
        using var fake = new FakeAtem { Program = 1 };
        using var atem = await Connect(fake, Timing());
        fake.Retransmit = false;
        int gap = fake.NextId;
        fake.DropToClient = 1;

        fake.SetProgram(2); // lost
        fake.SetProgram(3); // arrives after the gap, as do the keep-alives
        await Task.Delay(300);

        Assert.Equal(1, atem.Status.ProgramInput);
        Assert.DoesNotContain(fake.Acks, ack => ack.Id == gap || ack.Id == (gap + 1) % 32768);
        fake.Retransmit = true;
        await Eventually.True(() => atem.Status.ProgramInput == 3, "both in order once the gap is filled");
        Assert.Contains(fake.Acks, ack => ack.Id == (gap + 1) % 32768);
    }

    [Fact]
    public async Task ReorderedAndDuplicatedPacketsEndInTheSwitchersOrder()
    {
        using var fake = new FakeAtem { Program = 1 };
        using var atem = await Connect(fake, Timing());

        fake.ReorderNext = true;
        fake.SetProgram(2);
        fake.SetProgram(3);
        await Eventually.True(() => atem.Status.ProgramInput == 3, "camera 3 after camera 2");
        fake.DuplicateToClient = true;
        int id = fake.NextId;
        fake.SetProgram(4);

        await Eventually.True(() => atem.Status.ProgramInput == 4, "camera 4");
        await Eventually.True(() => fake.Acks.Count(ack => ack.Id == id) >= 2, "the copy acknowledged again");
        Assert.Equal(AtemState.Connected, atem.Status.State);
    }

    [Fact]
    public async Task ResendsACommandTheSwitcherDidNotGet()
    {
        using var fake = new FakeAtem { DropFromClient = 2 };
        using var atem = await Connect(fake, Timing(resendMs: 60, maxResends: 1000)); // no give-up within the test

        Assert.True(await atem.Set(2));

        Assert.Single(fake.Commands, c => c.Name == "CPgI");
        Assert.True(fake.ClientIds.Length >= 3);
        Assert.All(fake.ClientIds, id => Assert.Equal(1, id));
    }

    [Fact]
    public async Task ResendsEverythingFromWhereTheSwitcherAsks()
    {
        using var fake = new FakeAtem();
        using var atem = await Connect(fake, Timing(resendMs: 600_000, firstPacketId: 7));
        fake.DropFromClient = 2;

        var first = atem.Set(4);
        var second = atem.Set(2);
        await Eventually.True(() => fake.DropFromClient == 0, "both first copies dropped");
        fake.RequestRetransmit(7);

        Assert.True(await first);
        Assert.True(await second);
        Assert.Equal(new[] { 7, 8, 7, 8 }, fake.ClientIds);
    }

    [Fact]
    public async Task ARetransmitRequestForAPacketNeverSentRestartsTheConnection()
    {
        using var fake = new FakeAtem();
        using var atem = await Connect(fake, Timing());
        int hellos = fake.Hellos;
        fake.IgnoreHellos = true;

        fake.RequestRetransmit(500);

        await atem.Is(Lost);
        fake.IgnoreHellos = false;
        await Eventually.True(() => fake.Hellos > hellos && atem.Status.State == AtemState.Connected, "connected again");
    }

    [Fact]
    public async Task AnAcknowledgementCoversOnlyWhatItAcknowledges()
    {
        using var fake = new FakeAtem { HoldAcks = true };
        using var atem = await Connect(fake, Timing(resendMs: 500, maxResends: 1000)); // no give-up within the test

        var first = atem.Set(2);
        await Eventually.True(() => fake.Commands.Length == 1, "the first command applied, its ack held");
        fake.DropFromClient = int.MaxValue;
        var second = atem.Connection.SetProgramInputAsync(3);
        await Eventually.True(() => fake.ClientIds.Length >= 2, "the second command dropped");
        fake.ReleaseAcks(); // acknowledges the first only

        Assert.True(await first);
        await Task.Delay(200);
        Assert.False(second.IsCompleted); // nothing acknowledged it
        atem.Connection.Dispose();
        Assert.False(await second.Within());
    }

    [Fact]
    public async Task GivesUpOnACommandAfterTheResendsAndStartsOverWithFreshIds()
    {
        using var fake = new FakeAtem { DropFromClient = int.MaxValue };
        using var atem = await Connect(fake, Timing(resendMs: 20, maxResends: 5, firstPacketId: 1));
        int hellos = fake.Hellos;
        fake.IgnoreHellos = true;

        Assert.False(await atem.Set(2));
        await Eventually.True(() => fake.ClientIds.Length == 6, "the command and its five resends");
        await atem.Is(Lost);
        fake.DropFromClient = 0;
        fake.IgnoreHellos = false;
        await Eventually.True(() => fake.Hellos > hellos && atem.Status.State == AtemState.Connected, "connected again");

        Assert.True(await atem.Set(3));
        Assert.Equal(1, fake.ClientIds[^1]);
    }

    [Fact]
    public async Task SilenceMeansLostThenItReconnectsAndThePendingCommandFails()
    {
        using var fake = new FakeAtem { HoldAcks = true };
        using var atem = await Connect(fake, Timing(silenceMs: 500));
        int firstSession = fake.Session;

        var pending = atem.Set(2);
        await Eventually.True(() => fake.Commands.Length == 1, "the command arrived, its ack held");
        fake.Silent = true;

        await atem.Is(Lost);
        Assert.False(await pending);
        Assert.False(await atem.Set(3));

        fake.HoldAcks = false;
        fake.Silent = false;
        await atem.Connected();
        Assert.NotEqual(firstSession, fake.Session);
        Assert.True(await atem.Set(3));
    }

    [Fact]
    public async Task ReconnectsAfterTheSwitcherRestarts()
    {
        using var fake = new FakeAtem();
        using var atem = await Connect(fake, Timing(silenceMs: 1500));
        int firstSession = fake.Session;
        int hellos = fake.Hellos;
        fake.IgnoreHellos = true;

        fake.RestartSession();

        await atem.Is(Lost);
        fake.IgnoreHellos = false;
        await Eventually.True(() => fake.Hellos > hellos && atem.Status.State == AtemState.Connected, "connected to the restarted switcher");
        Assert.NotEqual(firstSession, fake.Session);
    }

    [Fact]
    public async Task ExplicitReconnectEndsTheOldSessionAndStartsANewOne()
    {
        using var fake = new FakeAtem();
        using var atem = await Connect(fake, Timing());
        int hellos = fake.Hellos;
        int oldSession = fake.Session;

        atem.Connection.Reconnect();

        await Eventually.True(() => fake.Hellos > hellos && atem.Status.State == AtemState.Connected, "connected again");
        Assert.Equal(new[] { oldSession }, fake.Disconnects);
        Assert.NotEqual(oldSession, fake.Session);
    }

    [Fact]
    public async Task AReconnectShowsTheNewSessionsStateOnly()
    {
        using var fake = new FakeAtem { Program = 3 };
        using var atem = await Connect(fake, Timing());
        int hellos = fake.Hellos;
        fake.DumpWithoutPrgI = true;

        atem.Connection.Reconnect();

        await Eventually.True(() => fake.Hellos > hellos && atem.Status.State == AtemState.Connected, "connected again");
        Assert.Equal(0, atem.Status.ProgramInput);
    }

    [Fact]
    public async Task NothingIsSentBeforeTheSwitcherSaysItsStateIsComplete()
    {
        using var fake = new FakeAtem { WithholdInCm = true, Program = 2 };
        using var atem = new Watched(fake, Timing());
        atem.Connection.Start();
        await Eventually.True(() => fake.Acks.Length >= 2, "the handshake and the dump acknowledged");

        Assert.Equal(AtemState.Connecting, atem.Status.State);
        Assert.False(await atem.Set(3));
        Assert.Empty(fake.ClientIds);

        fake.SendInitComplete();
        await atem.Connected();
        Assert.Equal(2, atem.Status.ProgramInput);
        Assert.True(await atem.Set(3));
    }

    [Fact]
    public async Task ALateHelloAnswerIsIgnored()
    {
        using var fake = new FakeAtem { Program = 1 };
        using var atem = await Connect(fake, Timing());
        var answer = FakeAtem.Header(0x02, 20, 0x53ab, 0, 500);
        answer[12] = 0x02;

        fake.SendRaw(answer);
        fake.SetProgram(3);

        await Eventually.True(() => atem.Status.ProgramInput == 3, "the session goes on");
        Assert.True(await atem.Set(2));
    }

    [Fact]
    public async Task ConnectsWhenItsFirstHandshakeAckIsLost()
    {
        // The switcher sends its hello answer again until the handshake is acknowledged, and no state before that.
        using var fake = new FakeAtem { DropHandshakeAcks = 1, Program = 3 };
        using var atem = new Watched(fake, Timing());
        atem.Connection.Start();

        await atem.Is(new AtemStatus(AtemState.Connected, AtemFailure.None, 3));
        Assert.Equal(1, fake.Hellos); // the same attempt, no start-over
    }

    [Fact]
    public async Task ASwitcherThatStopsAnsweringAfterARefusalShowsNoResponse()
    {
        using var fake = new FakeAtem { HelloAnswer = 0x03 };
        using var atem = new Watched(fake, Timing(firstRetryMs: 200, maxRetryMs: 400));
        atem.Connection.Start();
        await Eventually.True(() => atem.Status.Failure == AtemFailure.Refused, "refused");

        fake.IgnoreHellos = true;

        await atem.Is(new AtemStatus(AtemState.Failed, AtemFailure.NoResponse));
    }

    [Fact]
    public async Task ARefusalThatRepeatsRaisesNoNewEvent()
    {
        using var fake = new FakeAtem { HelloAnswer = 0x03 };
        using var atem = new Watched(fake, Timing(firstRetryMs: 100, maxRetryMs: 100));
        atem.Connection.Start();
        await Eventually.True(() => atem.Seen.LastOrDefault()?.Failure == AtemFailure.Refused, "refused");
        int events = atem.Seen.Count;
        int hellos = fake.Hellos;

        await Eventually.True(() => fake.Hellos >= hellos + 3, "three more refused attempts");
        await Task.Delay(150);

        Assert.Equal(events, atem.Seen.Count);
        Assert.DoesNotContain(atem.Seen, s => s.Failure == AtemFailure.Refused && s.Detail is null);
    }

    [Fact]
    public async Task ASwitcherThatRefusesShowsWhyAndIsTriedAgain()
    {
        using var fake = new FakeAtem { HelloAnswer = 0x03 };
        using var atem = new Watched(fake, Timing(firstRetryMs: 200, maxRetryMs: 400));
        atem.Connection.Start();

        await Eventually.True(() => atem.Status.Failure == AtemFailure.Refused, "refused");
        Assert.Equal(AtemState.Failed, atem.Status.State);
        Assert.Contains("0x03", atem.Status.Detail);
        int hellos = fake.Hellos;
        await Eventually.True(() => fake.Hellos > hellos, "tried again");
        Assert.Equal(AtemFailure.Refused, atem.Status.Failure);

        fake.HelloAnswer = null;
        await atem.Connected();
    }

    [Fact]
    public async Task AnAddressThatNeverAnswersFailsKeepsTryingAndAfterDisposeSendsNothing()
    {
        using var fake = new FakeAtem { Silent = true };
        using var atem = new Watched(fake, Timing(firstRetryMs: 20, maxRetryMs: 60));
        atem.Connection.Start();

        await atem.Is(new(AtemState.Failed, AtemFailure.NoResponse));
        await Eventually.True(() => fake.Received >= 3, "hellos again");

        atem.Connection.Dispose();
        await NothingAfter(atem, fake);
        Assert.Empty(fake.Disconnects); // there was no session to end
    }

    public static readonly TheoryData<string> States = ["not started", "connecting", "failed", "connected", "sending"];

    [Theory]
    [MemberData(nameof(States))]
    public async Task DisposeEndsEverythingInEveryState(string state)
    {
        using var fake = new FakeAtem { Silent = state is "connecting" or "failed", HoldAcks = state == "sending" };
        var atem = new Watched(fake, state == "connecting" ? Timing(firstRetryMs: 600_000) : Timing(firstRetryMs: 20, maxRetryMs: 60));
        Task<bool>? pending = null;
        if (state != "not started") atem.Connection.Start();
        if (state == "connecting") await Eventually.True(() => fake.Received == 1, "the hello");
        if (state == "failed") await Eventually.True(() => atem.Status.State == AtemState.Failed, "failed");
        if (state is "connected" or "sending") await atem.Connected();
        int session = fake.Session;
        if (state == "sending")
        {
            pending = atem.Set(2);
            await Eventually.True(() => atem.Status.ProgramInput == 2, "the command applied, its ack held");
        }

        atem.Connection.Dispose();
        atem.Connection.Dispose();
        atem.Connection.Start();
        atem.Connection.Reconnect();

        Assert.False(await atem.Set(1));
        if (pending is not null) Assert.False(await pending);
        if (state is "connected" or "sending") await Eventually.True(() => fake.Disconnects.SequenceEqual([session]), "the session ended once");
        await NothingAfter(atem, fake);
    }

    [Fact]
    public async Task TheSwitchersPacketIdsWrapAt32768()
    {
        using var fake = new FakeAtem(keepAliveMs: 20) { HandshakePacketId = 32765, Program = 1 };
        using var atem = await Connect(fake, Timing());

        await Eventually.True(() => fake.Acks.Contains((fake.Session, 32767)) && fake.Acks.Contains((fake.Session, 1)), "acks across the wrap");
        fake.SetProgram(2);
        await Eventually.True(() => atem.Status.ProgramInput == 2, "a change after the wrap");
    }

    [Fact]
    public async Task OwnPacketIdsWrapAt32768AndOneAckCoversThemAll()
    {
        using var fake = new FakeAtem { HoldAcks = true };
        using var atem = await Connect(fake, Timing(resendMs: 500, maxResends: 1000, firstPacketId: 32766));

        var sent = new[] { atem.Set(2), atem.Set(3), atem.Set(4) };
        await Eventually.True(() => fake.Commands.Length == 3, "three commands applied");
        fake.ReleaseAcks();

        Assert.Equal(new[] { true, true, true }, await Task.WhenAll(sent));
        Assert.Equal(new[] { 32766, 32767, 0 }, fake.ClientIds.Distinct());
        Assert.True(await atem.Set(1));
        Assert.Equal(1, fake.ClientIds[^1]);
    }

    [Fact]
    public async Task ConnectsToTheRecordedConnectDumpOfARealAtemMini()
    {
        using var fake = new FakeAtem(AtemMiniConnect.Datagrams);
        using var atem = await Connect(fake, Timing());

        Assert.Equal(new AtemStatus(AtemState.Connected, AtemFailure.None, 3), atem.Status); // PrgI 00000003 in the dump
        Assert.Equal((0x53ab, 0), fake.Acks[0]);
        await Eventually.True(() => fake.Acks.Contains((0x8030, 9)), "the empty packet 9 acknowledged with the switcher's session");
        Assert.Equal(Enumerable.Range(1, 9), fake.Acks.Skip(1).Select(a => a.Id).Distinct());
        Assert.All(fake.Acks.Skip(1), ack => Assert.Equal(0x8030, ack.Session));
    }

    [Fact]
    public async Task AConnectionResetFromWindowsDoesNotEndTheReceiveLoop()
    {
        using var fake = new FakeAtem(reopenable: true);
        using var atem = await Connect(fake, Timing(silenceMs: 60_000, resendMs: 100, maxResends: 600));

        fake.GoAway();
        var sent = atem.Set(2); // lands on a closed port: ICMP, then 10054 on the next receive
        await Task.Delay(400);
        fake.ComeBack();

        Assert.True(await sent);
        await Eventually.True(() => atem.Status.ProgramInput == 2, "the answer read after the reset");
    }

    [Theory]
    [InlineData("")]
    [InlineData("atem.local")]
    [InlineData("::1")]
    [InlineData("300.1.1.1")]
    [InlineData("192.168.1")]
    [InlineData("10")]
    [InlineData("192.168.010.240")] // IPAddress reads a leading zero as octal: 192.168.8.240
    [InlineData("127.0.0.01")]
    [InlineData("0x7f.0.0.1")]      // hex: 127.0.0.1
    [InlineData("+1.2.3.4")]
    [InlineData("1.2.3.-4")]
    [InlineData("1. 2.3.4")]
    [InlineData("1.2.3.256")]
    [InlineData("1.2.3.4 5")]
    [InlineData("１.2.3.4")]        // a full-width digit
    [InlineData("1.2.3.")]
    public async Task AnAddressThatIsNotIPv4FailsWithoutSendingAnything(string address)
    {
        using var fake = new FakeAtem();
        using var atem = new Watched(fake, Timing(), address);
        atem.Connection.Start();

        Assert.Equal(new AtemStatus(AtemState.Failed, AtemFailure.InvalidAddress), atem.Status);
        Assert.False(await atem.Set(1));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(5)]
    public void OnlyCameras1To4CanBeSet(int camera)
    {
        using var atem = new NetworkAtemConnection("127.0.0.1", 9, Timing());
        Assert.Throws<ArgumentOutOfRangeException>(() => { _ = atem.SetProgramInputAsync(camera); });
    }
}
