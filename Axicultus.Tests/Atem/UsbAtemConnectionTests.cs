using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Axicultus.Atem;
using Microsoft.Win32;
using Xunit;

namespace Axicultus.Wpf.Tests.Atem;

public sealed class UsbAtemConnectionTests
{
    private static UsbAtemConnection.Timing Timing(int limitMs = 600_000, int retryMs = 50) =>
        new(TimeSpan.FromMilliseconds(limitMs), TimeSpan.FromMilliseconds(retryMs), TimeSpan.FromMilliseconds(200));

    private static readonly AtemStatus TimedOut = new(AtemState.Failed, AtemFailure.UsbConnectTimedOut);

    private sealed class FakeSwitcher(long program) : IUsbSwitcher
    {
        public long Program = program;
        public readonly ConcurrentQueue<(string Call, Thread Thread)> Calls = new();
        public readonly List<long> Sets = [];
        public ManualResetEventSlim? SetGate, ReadGate;
        public bool ThrowOnDispose;
        public volatile bool Disposed;

        public long ProgramInput()
        {
            Calls.Enqueue(("ProgramInput", Thread.CurrentThread));
            ReadGate?.Wait();
            return Program;
        }

        public bool SetProgramInput(long input)
        {
            Calls.Enqueue(("SetProgramInput", Thread.CurrentThread));
            SetGate?.Wait();
            lock (Sets) Sets.Add(input);
            return true;
        }

        // a068: the media pool calls, recorded with their thread; an upload ends when the test lets it (FinishUpload)
        public Action<Action>? UploadPost;
        public Action<string?>? UploadDone;

        public AtemVideoSize? VideoSize()
        {
            Calls.Enqueue(("VideoSize", Thread.CurrentThread));
            return new(1920, 1080);
        }

        public string?[]? StillNames()
        {
            Calls.Enqueue(("StillNames", Thread.CurrentThread));
            return new string?[20];
        }

        public void Upload(int index, string name, byte[] pixels, int width, int height, Action<Action> post, Action<string?> done)
        {
            Calls.Enqueue(($"Upload {index} {name}", Thread.CurrentThread));
            (UploadPost, UploadDone) = (post, done);
        }

        /// <summary>The SDK's answer, from one of its own threads: posted to the SDK thread as the real switcher does.</summary>
        public void FinishUpload(string? error) => UploadPost!(() => UploadDone!(error));

        public AtemPlayerSource? PlayerSource() => new AtemPlayerSource(AtemSdkValues.PlayerSourceStill, 0);

        public bool SetPlayerSource(AtemPlayerSource source)
        {
            Calls.Enqueue(($"SetPlayerSource {source.Index}", Thread.CurrentThread));
            return true;
        }

        public AtemKeyerState? Keyer(AtemKeyer keyer) => new(1, 2, false, false);

        public bool ApplyKeyer(AtemKeyer keyer, AtemKeyerState state) => true;

        public bool SetOnAir(AtemKeyer keyer, bool onAir, bool auto)
        {
            Calls.Enqueue(($"SetOnAir {keyer} {onAir} {auto}", Thread.CurrentThread));
            return true;
        }

        public void Dispose()
        {
            Calls.Enqueue(("Dispose", Thread.CurrentThread));
            Disposed = true;
            if (ThrowOnDispose) throw new InvalidComObjectException("COM object that has been separated from its underlying RCW cannot be used.");
        }
    }

    private sealed class FakeSdk : IUsbSdk
    {
        public readonly ConcurrentQueue<Func<UsbConnect>> Results = new();
        public readonly ConcurrentQueue<(string Call, Thread Thread)> Calls = new();
        public ManualResetEventSlim? Gate;
        public volatile Action? ProgramInputChanged, Disconnected;
        private int _connects;

        public int Connects => Volatile.Read(ref _connects);

        public FakeSdk Then(UsbConnect result) => Then(() => result);

        public FakeSdk Then(Func<UsbConnect> result)
        {
            Results.Enqueue(result);
            return this;
        }

        public volatile string? Address; // the last connect's

        public UsbConnect Connect(string address, Action programInputChanged, Action disconnected)
        {
            Address = address;
            Calls.Enqueue(("Connect", Thread.CurrentThread));
            Interlocked.Increment(ref _connects);
            ProgramInputChanged = programInputChanged;
            Disconnected = disconnected;
            Gate?.Wait();
            return Results.TryDequeue(out var result) ? result() : new UsbConnect(null, AtemFailure.UsbNoResponse);
        }
    }

    private sealed class Watched : IDisposable
    {
        public readonly UsbAtemConnection Connection;
        public readonly ConcurrentQueue<AtemStatus> Seen = new();

        /// <param name="thread">By default the test's own, so no test waits behind another's SDK call.</param>
        public Watched(FakeSdk sdk, UsbAtemConnection.Timing timing, SdkThread? thread = null, string address = "")
        {
            Connection = new UsbAtemConnection(sdk, timing, thread ?? new SdkThread(), address);
            Connection.StatusChanged += (_, status) => Seen.Enqueue(status);
        }

        public AtemStatus Status => Connection.Status;

        public Task Is(AtemState state) => Eventually.True(() => Status.State == state, state.ToString());

        public Task Is(AtemStatus status) => Eventually.True(() => Status == status, status.ToString());

        public Task<bool> Set(int camera) => Connection.SetProgramInputAsync(camera).Within();

        public void Dispose() => Connection.Dispose();
    }

    private static void FromAnotherThread(Action? callback)
    {
        var thread = new Thread(() => callback!());
        thread.Start();
        thread.Join();
    }

    [Theory]
    [InlineData(2, 2)]
    [InlineData(4, 4)]
    [InlineData(0, 0)]
    [InlineData(1000, 0)]
    [InlineData(3010, 0)]
    public async Task ConnectsAndReadsTheProgramInput(long input, int camera)
    {
        var sdk = new FakeSdk().Then(new UsbConnect(new FakeSwitcher(input)));
        using var atem = new Watched(sdk, Timing());
        atem.Connection.Start();

        await atem.Is(new AtemStatus(AtemState.Connected, AtemFailure.None, camera));
        await Eventually.True(() => atem.Seen.LastOrDefault() == atem.Status, "the latest status raised");
    }

    // a068: the SDK connection for a network ATEM's media pool goes to its address; USB gives none.
    [Theory]
    [InlineData("", "")]
    [InlineData(" 192.168.10.240 ", "192.168.10.240")]
    public async Task TheSdkIsAskedForTheAddress(string given, string asked)
    {
        var sdk = new FakeSdk().Then(new UsbConnect(new FakeSwitcher(1)));
        using var atem = new Watched(sdk, Timing(), address: given);
        atem.Connection.Start();
        await atem.Is(AtemState.Connected);
        Assert.Equal(asked, sdk.Address);
    }

    [Theory]
    [InlineData("192.168.1")]
    [InlineData("192.168.010.240")]
    [InlineData("atem.local")]
    public async Task AnAddressThatIsNotFourPlainPartsIsNeverAsked(string address)
    {
        var sdk = new FakeSdk().Then(new UsbConnect(new FakeSwitcher(1)));
        using var atem = new Watched(sdk, Timing(), address: address);
        atem.Connection.Start();
        await atem.Is(new AtemStatus(AtemState.Failed, AtemFailure.InvalidAddress));
        atem.Connection.Reconnect();
        await Task.Delay(100);
        Assert.Equal(0, sdk.Connects);
        Assert.Equal(AtemFailure.InvalidAddress, atem.Status.Failure);
    }

    [Fact]
    public async Task FollowsTheSdksProgramInputCallback()
    {
        var switcher = new FakeSwitcher(1);
        var sdk = new FakeSdk().Then(new UsbConnect(switcher));
        using var atem = new Watched(sdk, Timing());
        atem.Connection.Start();
        await atem.Is(AtemState.Connected);

        switcher.Program = 3;
        FromAnotherThread(sdk.ProgramInputChanged);

        await Eventually.True(() => atem.Status.ProgramInput == 3, "camera 3");
    }

    [Fact]
    public async Task SetCallsTheSdkAndTheStatusWaitsForItsCallback()
    {
        var switcher = new FakeSwitcher(2);
        var sdk = new FakeSdk().Then(new UsbConnect(switcher));
        using var atem = new Watched(sdk, Timing());
        atem.Connection.Start();
        await atem.Is(AtemState.Connected);

        Assert.True(await atem.Set(3));

        Assert.Equal(new long[] { 3 }, switcher.Sets);
        Assert.Equal(2, atem.Status.ProgramInput);
        switcher.Program = 3;
        FromAnotherThread(sdk.ProgramInputChanged);
        await Eventually.True(() => atem.Status.ProgramInput == 3, "camera 3");
    }

    [Fact]
    public async Task EverySdkCallRunsOnOneMtaThreadAndNeverInsideACallback()
    {
        var switcher = new FakeSwitcher(1);
        var sdk = new FakeSdk().Then(new UsbConnect(switcher));
        var atem = new Watched(sdk, Timing());
        atem.Connection.Start();
        await atem.Is(AtemState.Connected);
        Thread? callbackThread = null;
        var callback = new Thread(() =>
        {
            callbackThread = Thread.CurrentThread;
            sdk.ProgramInputChanged!();
        });
        callback.Start();
        callback.Join();
        await Eventually.True(() => switcher.Calls.Count == 2, "the queued read");
        await atem.Set(2);
        var sdkThread = sdk.Calls.Single().Thread;
        Assert.Equal(ApartmentState.MTA, sdkThread.GetApartmentState());
        atem.Dispose();
        await Eventually.True(() => switcher.Disposed, "released");

        Assert.Same(sdkThread, Assert.Single(sdk.Calls.Concat(switcher.Calls).Select(c => c.Thread).Distinct()));
        Assert.NotEqual(Thread.CurrentThread, sdkThread);
        Assert.NotEqual(callbackThread, sdkThread);
        Assert.Equal(new[] { "ProgramInput", "ProgramInput", "SetProgramInput", "Dispose" }, switcher.Calls.Select(c => c.Call));
        Assert.True(sdkThread.IsAlive); // the SDK thread outlives the connection
    }

    [Fact]
    public async Task AnEstablishedConnectionThatDropsIsNotRetriedUntilReconnect()
    {
        var first = new FakeSwitcher(1);
        var sdk = new FakeSdk().Then(new UsbConnect(first)).Then(new UsbConnect(new FakeSwitcher(2)));
        using var atem = new Watched(sdk, Timing(retryMs: 20));
        atem.Connection.Start();
        await atem.Is(AtemState.Connected);

        FromAnotherThread(sdk.Disconnected);

        await atem.Is(new AtemStatus(AtemState.Failed, AtemFailure.UsbConnectionLost));
        await Eventually.True(() => first.Disposed, "the dropped switcher released");
        Assert.False(await atem.Set(2));
        await Task.Delay(400); // twenty retry intervals
        Assert.Equal(1, sdk.Connects);

        atem.Connection.Reconnect();
        await atem.Is(new AtemStatus(AtemState.Connected, AtemFailure.None, 2));
        Assert.Equal(2, sdk.Connects);
    }

    [Fact]
    public async Task WhenNoSwitcherAnswersItTriesAgain()
    {
        var sdk = new FakeSdk().Then(new UsbConnect(null, AtemFailure.UsbNoResponse)).Then(new UsbConnect(new FakeSwitcher(4)));
        using var atem = new Watched(sdk, Timing(retryMs: 1000));
        atem.Connection.Start();

        await atem.Is(new AtemStatus(AtemState.Failed, AtemFailure.UsbNoResponse));
        await atem.Is(AtemState.Connected);
        Assert.Equal(2, sdk.Connects);
    }

    [Theory]
    [InlineData(AtemFailure.SdkNotFound)]
    [InlineData(AtemFailure.SdkIncompatible)]
    [InlineData(AtemFailure.IncompatibleFirmware)]
    [InlineData(AtemFailure.CorruptData)]
    [InlineData(AtemFailure.StateSync)]
    [InlineData(AtemFailure.StateSyncTimedOut)]
    [InlineData(AtemFailure.Unexpected)]
    public async Task OtherFailuresAreShownAndNotRetried(AtemFailure failure)
    {
        var sdk = new FakeSdk().Then(new UsbConnect(null, failure, "0x80004005"));
        using var atem = new Watched(sdk, Timing(retryMs: 20));
        atem.Connection.Start();

        await atem.Is(new AtemStatus(AtemState.Failed, failure, 0, "0x80004005"));
        await Task.Delay(400);
        Assert.Equal(1, sdk.Connects);
    }

    [Fact]
    public async Task AConnectThatTakesTooLongIsAbandonedAndItsLateSuccessReleased()
    {
        var late = new FakeSwitcher(1);
        var gate = new ManualResetEventSlim();
        var sdk = new FakeSdk { Gate = gate }.Then(new UsbConnect(late));
        using var atem = new Watched(sdk, Timing(limitMs: 50, retryMs: 600_000));
        atem.Connection.Start();

        await atem.Is(TimedOut);
        gate.Set();

        await Eventually.True(() => late.Disposed, "the late switcher released");
        Assert.Equal(TimedOut, atem.Status);
        Assert.DoesNotContain(late.Calls, c => c.Call != "Dispose");
    }

    [Fact]
    public async Task WhileATimedOutConnectIsStillInsideTheSdkNothingElseIsQueuedAndThenItGoesOn()
    {
        var late = new FakeSwitcher(1);
        var next = new FakeSwitcher(3);
        var gate = new ManualResetEventSlim();
        var sdk = new FakeSdk { Gate = gate }.Then(new UsbConnect(late)).Then(new UsbConnect(next));
        using var atem = new Watched(sdk, Timing(limitMs: 2000, retryMs: 100)); // the next attempt has the same limit to beat
        atem.Connection.Start();
        await atem.Is(TimedOut);

        await Task.Delay(600); // several retry intervals: the retries wait for the hung call
        Assert.Equal(TimedOut, atem.Status);
        atem.Connection.Reconnect(); // the operator's press waits for it too
        await Task.Delay(300);
        Assert.Equal(TimedOut, atem.Status);
        Assert.Equal(1, sdk.Connects);

        gate.Set(); // the hung call returns

        await atem.Is(new AtemStatus(AtemState.Connected, AtemFailure.None, 3));
        Assert.True(late.Disposed);
        Assert.False(next.Disposed);
        Assert.Equal(2, sdk.Connects);
    }

    [Fact]
    public async Task AfterATimeOutItTriesAgain()
    {
        var late = new FakeSwitcher(1);
        var next = new FakeSwitcher(3);
        var gate = new ManualResetEventSlim();
        var sdk = new FakeSdk { Gate = gate }.Then(new UsbConnect(late)).Then(new UsbConnect(next));
        using var atem = new Watched(sdk, Timing(limitMs: 2000, retryMs: 20));
        atem.Connection.Start();
        await atem.Is(TimedOut);

        gate.Set();

        await atem.Is(AtemState.Connected);
        Assert.Equal(3, atem.Status.ProgramInput);
        Assert.True(late.Disposed);
        Assert.False(next.Disposed);
    }

    [Fact]
    public async Task AConnectionWaitingBehindAnothersHungCallTimesOutAndGoesOnAfterIt()
    {
        var thread = new SdkThread();
        var gate = new ManualResetEventSlim();
        var hung = new FakeSdk { Gate = gate }.Then(new UsbConnect(new FakeSwitcher(1)));
        var waiting = new FakeSdk().Then(new UsbConnect(new FakeSwitcher(2)));
        using var first = new Watched(hung, Timing(limitMs: 100, retryMs: 600_000), thread);
        using var second = new Watched(waiting, Timing(limitMs: 2000, retryMs: 100), thread);
        first.Connection.Start();
        await Eventually.True(() => hung.Connects == 1, "the first inside the SDK");

        second.Connection.Start();

        await second.Is(TimedOut);
        Assert.Equal(0, waiting.Connects);
        gate.Set();
        await second.Is(new AtemStatus(AtemState.Connected, AtemFailure.None, 2));
        Assert.Equal(1, waiting.Connects);
    }

    [Fact]
    public async Task DisposeDuringConnectDoesNotWaitForTheSdk()
    {
        var late = new FakeSwitcher(1);
        var gate = new ManualResetEventSlim();
        var sdk = new FakeSdk { Gate = gate }.Then(new UsbConnect(late));
        var atem = new Watched(sdk, Timing());
        atem.Connection.Start();
        await Eventually.True(() => sdk.Connects == 1, "connecting");

        var dispose = Task.Run(atem.Dispose);
        Assert.Same(dispose, await Task.WhenAny(dispose, Task.Delay(TimeSpan.FromSeconds(30))));
        gate.Set();

        await Eventually.True(() => late.Disposed, "the late switcher released");
        Assert.Equal(1, sdk.Connects);
    }

    [Fact]
    public async Task DisposeWhenConnectedReleasesTheSwitcherAndFailsAPendingSet()
    {
        var switcher = new FakeSwitcher(1) { SetGate = new ManualResetEventSlim() };
        var sdk = new FakeSdk().Then(new UsbConnect(switcher));
        var atem = new Watched(sdk, Timing());
        atem.Connection.Start();
        await atem.Is(AtemState.Connected);
        var pending = atem.Set(2);
        await Eventually.True(() => switcher.Calls.Any(c => c.Call == "SetProgramInput"), "the set reached the SDK");

        atem.Dispose();

        Assert.False(await pending);
        switcher.SetGate.Set();
        await Eventually.True(() => switcher.Disposed, "released");
        Assert.False(await atem.Set(3));
        atem.Connection.Reconnect();
        atem.Connection.Start();
        await Task.Delay(200);
        Assert.Equal(1, sdk.Connects);
        Assert.Equal(new long[] { 2 }, switcher.Sets);
    }

    [Fact]
    public async Task ASetQueuedBeforeDisposeIsNotSentAfterIt()
    {
        var switcher = new FakeSwitcher(1);
        var sdk = new FakeSdk().Then(new UsbConnect(switcher));
        var atem = new Watched(sdk, Timing());
        atem.Connection.Start();
        await atem.Is(AtemState.Connected);
        switcher.SetGate = new ManualResetEventSlim();
        var first = atem.Set(2);
        await Eventually.True(() => switcher.Calls.Any(c => c.Call == "SetProgramInput"), "the first set reached the SDK");
        var second = atem.Set(3); // waits behind the first on the SDK thread

        atem.Dispose();
        switcher.SetGate.Set();

        Assert.False(await second);
        Assert.False(await first);
        await Eventually.True(() => switcher.Disposed, "released");
        Assert.Equal(new long[] { 2 }, switcher.Sets);
    }

    [Fact]
    public async Task AnExceptionFromTheSdkFailsTheConnectionAndLeavesTheThreadWorking()
    {
        var sdk = new FakeSdk().Then(() => throw new InvalidOperationException("broken SDK")).Then(new UsbConnect(new FakeSwitcher(2)));
        using var atem = new Watched(sdk, Timing());
        atem.Connection.Start();

        await atem.Is(AtemState.Failed);
        Assert.Equal(AtemFailure.Unexpected, atem.Status.Failure);
        Assert.Contains("broken SDK", atem.Status.Detail);

        atem.Connection.Reconnect();
        await atem.Is(AtemState.Connected);
    }

    [Fact]
    public async Task AnExceptionOnTheSdkThreadAfterDisposeEndsNothing()
    {
        var thread = new SdkThread();
        var throwing = new FakeSwitcher(1) { ThrowOnDispose = true };
        var sdk = new FakeSdk().Then(new UsbConnect(throwing));
        var atem = new Watched(sdk, Timing(), thread);
        atem.Connection.Start();
        await atem.Is(AtemState.Connected);

        atem.Dispose(); // the release throws on the SDK thread
        await Eventually.True(() => throwing.Disposed, "the release ran");
        FromAnotherThread(sdk.ProgramInputChanged); // a callback after the end
        FromAnotherThread(sdk.Disconnected);

        using var after = new Watched(new FakeSdk().Then(new UsbConnect(new FakeSwitcher(4))), Timing(), thread);
        after.Connection.Start();
        await after.Is(new AtemStatus(AtemState.Connected, AtemFailure.None, 4)); // the same thread still works
    }

    [Fact]
    public async Task AnOldAttemptsCallbackDoesNotChangeTheStatusOfANewOne()
    {
        var old = new FakeSwitcher(1);
        var gate = new ManualResetEventSlim(true);
        var sdk = new FakeSdk { Gate = gate }.Then(new UsbConnect(old)).Then(new UsbConnect(new FakeSwitcher(2)));
        using var atem = new Watched(sdk, Timing());
        atem.Connection.Start();
        await atem.Is(new AtemStatus(AtemState.Connected, AtemFailure.None, 1));
        var oldCallback = sdk.ProgramInputChanged;
        old.ReadGate = new ManualResetEventSlim();
        old.Program = 4;
        FromAnotherThread(oldCallback);
        await Eventually.True(() => old.Calls.Count(c => c.Call == "ProgramInput") == 2, "the old read inside the SDK");
        gate.Reset(); // the next connect will wait

        atem.Connection.Reconnect();
        old.ReadGate.Set(); // the old read returns while the new attempt is under way
        await Eventually.True(() => sdk.Connects == 2, "the new attempt inside the SDK");
        await Task.Delay(200);

        Assert.Equal(new AtemStatus(AtemState.Connecting), atem.Status);
        gate.Set();
        await atem.Is(new AtemStatus(AtemState.Connected, AtemFailure.None, 2));
    }

    [Fact]
    public async Task AHandlerThatWaitsForTheCallerNeverHoldsTheCaller()
    {
        var switcher = new FakeSwitcher(1);
        var sdk = new FakeSdk().Then(new UsbConnect(switcher)).Then(new UsbConnect(new FakeSwitcher(2)));
        using var atem = new Watched(sdk, Timing());
        var callerReturned = new ManualResetEventSlim();
        var handlerWaiting = new ManualResetEventSlim();
        bool handlerGaveUp = false;
        atem.Connection.StatusChanged += (_, status) =>
        {
            if (status.ProgramInput != 3) return;
            handlerWaiting.Set();
            handlerGaveUp = !callerReturned.Wait(TimeSpan.FromSeconds(30));
        };
        atem.Connection.Start();
        await atem.Is(AtemState.Connected);
        switcher.Program = 3;
        FromAnotherThread(sdk.ProgramInputChanged);
        await Task.Run(() => handlerWaiting.Wait(TimeSpan.FromSeconds(20)));
        Assert.True(handlerWaiting.IsSet);

        atem.Connection.Reconnect();
        _ = atem.Connection.SetProgramInputAsync(2);
        atem.Connection.Dispose();
        callerReturned.Set();

        Assert.False(handlerGaveUp);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(5)]
    public void OnlyCameras1To4CanBeSet(int camera)
    {
        using var atem = new UsbAtemConnection(new FakeSdk(), Timing());
        Assert.Throws<ArgumentOutOfRangeException>(() => { _ = atem.SetProgramInputAsync(camera); });
    }

    // ---- a068: the media pool calls ----

    [Fact]
    public async Task AnUploadWaitsForTheSdksAnswerWithoutHoldingTheSdkThread()
    {
        var switcher = new FakeSwitcher(1);
        var sdk = new FakeSdk().Then(new UsbConnect(switcher));
        using var atem = new Watched(sdk, Timing());
        atem.Connection.Start();
        await atem.Is(AtemState.Connected);

        var upload = atem.Connection.UploadStillAsync(10, "AX 1", new byte[16], 2, 2);
        await Eventually.True(() => switcher.UploadDone != null, "the upload started");
        // (a cut while the switcher has not answered the upload is not held behind it)
        Assert.True(await atem.Set(3));
        Assert.True(await atem.Connection.SetPlayerSourceAsync(new(AtemSdkValues.PlayerSourceStill, 10)).Within());
        Assert.False(upload.IsCompleted);

        switcher.FinishUpload(null);

        Assert.Null(await upload.Within());
        var sdkThread = sdk.Calls.Single().Thread;
        Assert.All(switcher.Calls, call => Assert.Same(sdkThread, call.Thread));
        Assert.Equal(new[] { "ProgramInput", "Upload 10 AX 1", "SetProgramInput", "SetPlayerSource 10" }, switcher.Calls.Select(c => c.Call));
    }

    [Fact]
    public async Task AnUploadTellsTheSwitchersReason()
    {
        var switcher = new FakeSwitcher(1);
        using var atem = new Watched(new FakeSdk().Then(new UsbConnect(switcher)), Timing());
        atem.Connection.Start();
        await atem.Is(AtemState.Connected);

        var upload = atem.Connection.UploadStillAsync(0, "AX 1", new byte[16], 2, 2);
        await Eventually.True(() => switcher.UploadDone != null, "the upload started");
        switcher.FinishUpload("the media pool lock timed out");

        Assert.Equal("the media pool lock timed out", await upload.Within());
    }

    [Fact]
    public async Task MediaPoolCallsFailAtOnceWhenNotConnectedAndWhenDisposedMeanwhile()
    {
        var switcher = new FakeSwitcher(1);
        var atem = new Watched(new FakeSdk().Then(new UsbConnect(switcher)), Timing());
        Assert.Equal("not connected", await atem.Connection.UploadStillAsync(0, "AX 1", new byte[16], 2, 2).Within());
        Assert.Null(await atem.Connection.ReadStillNamesAsync().Within());
        Assert.False(await atem.Connection.SetOnAirAsync(AtemKeyer.Downstream1, true, false).Within());

        atem.Connection.Start();
        await atem.Is(AtemState.Connected);
        Assert.Equal(20, (await atem.Connection.ReadStillNamesAsync().Within())!.Length);
        Assert.Equal(new AtemVideoSize(1920, 1080), await atem.Connection.ReadVideoSizeAsync().Within());
        var upload = atem.Connection.UploadStillAsync(0, "AX 1", new byte[16], 2, 2);
        await Eventually.True(() => switcher.UploadDone != null, "the upload started");

        atem.Dispose();

        Assert.Equal("not connected", await upload.Within());
    }

    private static bool SdkRegistered()
    {
        using var key = Registry.ClassesRoot.OpenSubKey(@"CLSID\{ACB00FD2-ABE1-467F-A2D5-5D77001815D1}");
        return key is not null;
    }

    [Fact]
    public async Task WithoutTheSdkTheRealConnectionSaysItIsNotFound()
    {
        // Where the SDK is installed (the broadcast PC) this would really connect over USB and could take the switcher
        // from ATEM Software Control, so it only runs where the SDK is missing, which is every development PC and CI.
        if (SdkRegistered()) return;

        var direct = await Task.Factory.StartNew(() => BlackmagicSdk.Shared.Connect("", () => { }, () => { }), CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
        Assert.Null(direct.Switcher);
        Assert.Equal(AtemFailure.SdkNotFound, direct.Failure);
        Assert.Contains("80040154", direct.Detail);

        using var atem = new UsbAtemConnection();
        atem.Start();
        await Eventually.True(() => atem.Status.State == AtemState.Failed, "failed");
        Assert.Equal(AtemFailure.SdkNotFound, atem.Status.Failure);
    }
}
