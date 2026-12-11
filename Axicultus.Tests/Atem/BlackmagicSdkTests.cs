using System;
using System.Collections.Concurrent;
using System.Linq;
using System.Threading;
using Axicultus.Atem;
using Xunit;

namespace Axicultus.Wpf.Tests.Atem;

/// <summary>The real COM code of the USB connection, against native objects laid out as the SDK's.</summary>
public sealed class BlackmagicSdkTests
{
    private const int EFail = unchecked((int)0x80004005);
    private const string NothingHeld = "switcher 0, iterator 0, block 0";

    private sealed class Calls
    {
        public int ProgramInputChanged, Disconnected;
    }

    private static (UsbConnect Result, Calls Calls) Connect(NativeSwitcher native, BlackmagicSdk? sdk = null)
    {
        var calls = new Calls();
        var result = (sdk ?? native.Sdk()).Connect("", () => Interlocked.Increment(ref calls.ProgramInputChanged), () => Interlocked.Increment(ref calls.Disconnected));
        return (result, calls);
    }

    [Fact]
    public void ConnectsOverUsbReadsSetsAndLetsEverythingGo()
    {
        var native = new NativeSwitcher { Program = 3 };
        var (result, _) = Connect(native);

        var switcher = Assert.IsAssignableFrom<IUsbSwitcher>(result.Switcher);
        Assert.Equal("", native.Address); // USB only
        Assert.Equal(3, switcher.ProgramInput());
        Assert.True(switcher.SetProgramInput(4));
        Assert.Equal(new long[] { 4 }, native.Sets);
        Assert.NotEqual(IntPtr.Zero, native.SwitcherCallback);
        Assert.NotEqual(IntPtr.Zero, native.BlockCallback);

        switcher.Dispose();

        Assert.Equal(IntPtr.Zero, native.SwitcherCallback); // removed with the pointer that was added
        Assert.Equal(IntPtr.Zero, native.BlockCallback);
        Assert.Equal(NothingHeld, native.Held);
        Assert.Equal(0, native.Switcher.UnusedCalls + native.Block.UnusedCalls);
    }

    [Theory]
    [InlineData(0x73656469, 1)] // 'sedi' disconnected
    [InlineData(0x73657664, 0)] // 'sevd' video mode changed
    [InlineData(0x73657463, 0)] // 'setc' time code changed
    [InlineData(0x73657077, 0)] // 'sepw' power status changed
    public void OnlyTheDisconnectedEventDropsTheConnection(int eventType, int drops)
    {
        var native = new NativeSwitcher();
        var (result, calls) = Connect(native);

        Assert.Equal(0, native.NotifySwitcher(eventType));

        Assert.Equal(drops, calls.Disconnected);
        Assert.Equal(0, calls.ProgramInputChanged);
        result.Switcher!.Dispose();
    }

    [Theory]
    [InlineData(0x70676943, 1)] // 'pgiC' program input changed
    [InlineData(0x70766943, 0)] // 'pviC' preview input changed
    [InlineData(0x74737043, 0)] // 'tspC' transition position changed
    public void OnlyTheProgramInputEventReadsTheInputAgain(int eventType, int reads)
    {
        var native = new NativeSwitcher();
        var (result, calls) = Connect(native);

        Assert.Equal(0, native.NotifyBlock(eventType));

        Assert.Equal(reads, calls.ProgramInputChanged);
        Assert.Equal(0, calls.Disconnected);
        result.Switcher!.Dispose();
    }

    [Fact]
    public void WithoutTheSwitchersCallbackItFailsAndLetsEverythingGo()
    {
        var native = new NativeSwitcher { SwitcherAddCallbackResult = EFail };
        var (result, _) = Connect(native);

        Assert.Null(result.Switcher);
        Assert.Equal(AtemFailure.SdkIncompatible, result.Failure);
        Assert.Contains("80004005", result.Detail);
        Assert.Equal(NothingHeld, native.Held);
    }

    [Fact]
    public void WithoutTheBlocksCallbackItFailsRemovesTheOtherAndLetsEverythingGo()
    {
        var native = new NativeSwitcher { BlockAddCallbackResult = EFail };
        var (result, _) = Connect(native);

        Assert.Null(result.Switcher);
        Assert.Equal(AtemFailure.SdkIncompatible, result.Failure);
        Assert.Contains("80004005", result.Detail);
        Assert.Equal(IntPtr.Zero, native.SwitcherCallback);
        Assert.Equal(NothingHeld, native.Held);
    }

    [Fact]
    public void ASwitcherWithoutAMixEffectBlockFails()
    {
        var native = new NativeSwitcher { NextResult = 1 }; // S_FALSE: the end
        var (result, _) = Connect(native);

        Assert.Null(result.Switcher);
        Assert.Equal(AtemFailure.Unexpected, result.Failure);
        Assert.Equal(NothingHeld, native.Held);
    }

    [Theory]
    [InlineData(0x63666E72, AtemFailure.UsbNoResponse)] // 'cfnr'
    [InlineData(0x63666966, AtemFailure.IncompatibleFirmware)]
    [InlineData(0x12345678, AtemFailure.Unexpected)]
    public void AFailedConnectGivesTheSdksReason(int reason, AtemFailure failure)
    {
        var native = new NativeSwitcher { ConnectToResult = EFail, ConnectToReason = reason };
        var (result, _) = Connect(native);

        Assert.Null(result.Switcher);
        Assert.Equal(failure, result.Failure);
        Assert.Contains($"{reason:X8}", result.Detail);
    }

    [Fact]
    public void TheDiscoveryObjectIsMadeOnceAndKept()
    {
        var native = new NativeSwitcher();
        var sdk = native.Sdk();

        Connect(native, sdk).Result.Switcher!.Dispose();
        Connect(native, sdk).Result.Switcher!.Dispose();

        Assert.Equal(1, native.Creations);
        Assert.Equal(NothingHeld, native.Held);
    }

    [Fact]
    public void WithoutTheClassItIsNotFoundAndTriedAgainNextTime()
    {
        var native = new NativeSwitcher();
        var sdk = native.Sdk(unchecked((int)0x80040154)); // REGDB_E_CLASSNOTREG

        var (first, _) = Connect(native, sdk);
        Connect(native, sdk);

        Assert.Equal(AtemFailure.SdkNotFound, first.Failure);
        Assert.Contains("80040154", first.Detail);
        Assert.Equal(2, native.Creations);
    }

    // ---- a068: the media pool, media player 1 and the keyers ----

    private const string NothingOfTheMediaHeld = "stills 0, player 0, downstream 0, key 0, luma 0, frames 0, iterators 0";

    /// <summary>The connection's SDK thread: what the switcher posts waits here until the test runs it.</summary>
    private sealed class Posted
    {
        public readonly BlockingCollection<Action> Work = [];
        public readonly ConcurrentQueue<string?> Done = new();

        public void Post(Action work) => Work.Add(work);

        public void Finished(string? error) => Done.Enqueue(error);

        /// <summary>Runs the next work posted (waiting for it: a timer posts from its own thread).</summary>
        public void RunNext()
        {
            Assert.True(Work.TryTake(out var work, TimeSpan.FromSeconds(20)), "nothing was posted");
            work();
        }
    }

    // 2 x 2 premultiplied BGRA: a half-clear white pixel, opaque red, clear, opaque green
    private static readonly byte[] Picture = [128, 128, 128, 128, 0, 0, 255, 255, 0, 0, 0, 0, 0, 255, 0, 255];

    [Fact]
    public void AnUploadFillsAFrameTakesTheLockUploadsAndGivesTheLockBack()
    {
        var native = new NativeSwitcher();
        var switcher = Connect(native).Result.Switcher!;
        var posted = new Posted();

        switcher.Upload(10, "AX 1", Picture, 2, 2, posted.Post, posted.Finished);

        Assert.Equal(AtemSdkValues.PixelFormat8BitArgb, native.Media.Format);
        Assert.Equal(new[] { "CreateFrame 2x2", "Lock" }, native.Media.Log);
        Assert.NotEqual(IntPtr.Zero, native.Media.StillsCallback);
        Assert.Equal(0, FromAnotherThread(native.Media.Obtain)); // the SDK's answer only queues the upload
        Assert.Equal(2, native.Media.Log.Count);
        posted.RunNext();
        Assert.Equal("Upload 10 AX 1", native.Media.Log[^1]);
        // each row at the frame's own stride (2 x 4 bytes and 8 of padding)
        Assert.Equal(Picture[..8], native.Media.Uploaded![..8]);
        Assert.Equal(Picture[8..], native.Media.Uploaded[16..24]);
        Assert.Empty(posted.Done);

        Assert.Equal(0, FromAnotherThread(() => native.Media.NotifyStills(0x68617368, 10))); // 'hash' changed: not the end
        Assert.Equal(0, FromAnotherThread(() => native.Media.NotifyStills(AtemSdkValues.MediaPoolTransferCompleted, 3))); // another slot's
        Assert.Equal(0, FromAnotherThread(() => native.Media.NotifyStills(AtemSdkValues.MediaPoolTransferCompleted, 10)));
        posted.RunNext();

        Assert.Equal(new string?[] { null }, posted.Done);
        Assert.Equal("Unlock", native.Media.Log[^1]);
        Assert.DoesNotContain("CancelTransfer", native.Media.Log);
        Assert.Empty(posted.Work);
        Assert.Equal("AX 1", switcher.StillNames()![10]);
        switcher.Dispose();
        Assert.Equal(IntPtr.Zero, native.Media.StillsCallback);
        Assert.Equal(NothingOfTheMediaHeld, native.MediaHeld);
        Assert.Equal(NothingHeld, native.Held);
    }

    [Fact]
    public void ALockNeverObtainedEndsTheUploadWithoutUploading()
    {
        var native = new NativeSwitcher();
        var switcher = Connect(native, native.Sdk(lockLimit: TimeSpan.FromMilliseconds(50))).Result.Switcher!;
        var posted = new Posted();

        switcher.Upload(10, "AX 1", Picture, 2, 2, posted.Post, posted.Finished);
        posted.RunNext(); // the limit

        Assert.Equal(new[] { "the media pool lock timed out" }, posted.Done);
        Assert.Equal(new[] { "CreateFrame 2x2", "Lock", "Unlock" }, native.Media.Log);
        Assert.Equal(IntPtr.Zero, native.Media.LockCallback);
        // an answer that comes after does nothing
        switcher.Dispose();
        Assert.Equal(NothingOfTheMediaHeld, native.MediaHeld);
    }

    [Fact]
    public void ATransferThatHangsIsCancelledAndOneTheSwitcherFailedIsNot()
    {
        // Only the limit waited for is short (a078): on a busy machine the other ran out before the test's next call.
        var native = new NativeSwitcher();
        var switcher = Connect(native, native.Sdk(transferLimit: TimeSpan.FromMilliseconds(50))).Result.Switcher!;
        var posted = new Posted();

        switcher.Upload(10, "AX 1", Picture, 2, 2, posted.Post, posted.Finished);
        FromAnotherThread(native.Media.Obtain);
        posted.RunNext(); // the lock: uploading
        posted.RunNext(); // the transfer's limit
        Assert.Equal(new[] { "the upload timed out" }, posted.Done);
        Assert.Equal(new[] { "CreateFrame 2x2", "Lock", "Upload 10 AX 1", "CancelTransfer", "Unlock" }, native.Media.Log);

        native.Media.Log.Clear();
        switcher.Upload(11, "AX 2", Picture, 2, 2, posted.Post, posted.Finished); // another starts after it
        Assert.Equal(new[] { "CreateFrame 2x2", "Lock" }, native.Media.Log);
        switcher.Dispose();
        Assert.Equal(NothingOfTheMediaHeld, native.MediaHeld);

        native = new NativeSwitcher();
        switcher = Connect(native).Result.Switcher!;
        var slow = new Posted();
        switcher.Upload(11, "AX 2", Picture, 2, 2, slow.Post, slow.Finished);
        FromAnotherThread(native.Media.Obtain);
        slow.RunNext();
        FromAnotherThread(() => native.Media.NotifyStills(AtemSdkValues.MediaPoolTransferFailed, 11));
        slow.RunNext();
        Assert.Equal(new[] { "the transfer ended 0x6661696C" }, slow.Done);
        Assert.Equal(new[] { "CreateFrame 2x2", "Lock", "Upload 11 AX 2", "Unlock" }, native.Media.Log);
        switcher.Dispose();
        Assert.Equal(NothingOfTheMediaHeld, native.MediaHeld);
    }

    [Fact]
    public void OneUploadAtATimeAndADisposeEndsTheOneUnderWay()
    {
        var native = new NativeSwitcher();
        var switcher = Connect(native).Result.Switcher!;
        var posted = new Posted();

        switcher.Upload(10, "AX 1", Picture, 2, 2, posted.Post, posted.Finished);
        switcher.Upload(11, "AX 2", Picture, 2, 2, posted.Post, posted.Finished);
        Assert.Equal(new[] { "another upload is under way" }, posted.Done);
        FromAnotherThread(native.Media.Obtain);
        posted.RunNext();

        switcher.Dispose();

        Assert.Equal(new[] { "another upload is under way", "the connection closed" }, posted.Done);
        Assert.Equal(new[] { "CreateFrame 2x2", "Lock", "Upload 10 AX 1", "CancelTransfer", "Unlock" }, native.Media.Log);
        Assert.Equal(NothingOfTheMediaHeld, native.MediaHeld);
        Assert.Equal(NothingHeld, native.Held);
    }

    [Fact]
    public void AFailedLockOrUploadEndsTheUploadAndLetsTheFrameGo()
    {
        var native = new NativeSwitcher();
        native.Media.LockResult = EFail;
        var switcher = Connect(native).Result.Switcher!;
        var posted = new Posted();

        switcher.Upload(10, "AX 1", Picture, 2, 2, posted.Post, posted.Finished);
        Assert.Equal(new[] { "Lock 0x80004005" }, posted.Done);

        native.Media.LockResult = 0;
        native.Media.UploadResult = EFail;
        switcher.Upload(10, "AX 1", Picture, 2, 2, posted.Post, posted.Finished);
        FromAnotherThread(native.Media.Obtain);
        posted.RunNext();
        Assert.Equal("Upload 0x80004005", posted.Done.Last());
        Assert.Equal("Unlock", native.Media.Log[^1]);
        Assert.DoesNotContain("CancelTransfer", native.Media.Log);
        switcher.Dispose();
        Assert.Equal(NothingOfTheMediaHeld, native.MediaHeld);
    }

    [Fact]
    public void TheVideoModeTheStillsAndMediaPlayer1AreRead()
    {
        var native = new NativeSwitcher { VideoMode = 0x37327030 }; // '72p0'
        native.Media.Names[0] = "Logo";
        native.Media.Names[12] = "";
        native.Media.PlayerIndex = 4;
        var switcher = Connect(native).Result.Switcher!;

        Assert.Equal(new AtemVideoSize(1280, 720), switcher.VideoSize());
        var names = switcher.StillNames()!;
        Assert.Equal(20, names.Length);
        Assert.Equal("Logo", names[0]);
        Assert.Equal("", names[12]); // (valid, without a name)
        Assert.Null(names[11]);
        Assert.Equal(new AtemPlayerSource(AtemSdkValues.PlayerSourceStill, 4), switcher.PlayerSource());
        Assert.True(switcher.SetPlayerSource(new(AtemSdkValues.PlayerSourceStill, 12)));
        Assert.Equal(12u, native.Media.PlayerIndex);

        switcher.Dispose();
        Assert.Equal(NothingOfTheMediaHeld, native.MediaHeld);
    }

    [Fact]
    public void TheDownstreamKeyIsReadSetAndPutOnAirByCutOrByItsOwnTransition()
    {
        var native = new NativeSwitcher();
        native.Media.DownstreamPremultiplied = 0;
        var switcher = Connect(native).Result.Switcher!;

        Assert.Equal(new AtemKeyerState(1, 2, false, false), switcher.Keyer(AtemKeyer.Downstream1));
        Assert.True(switcher.ApplyKeyer(AtemKeyer.Downstream1, new(3010, 3011, true, false)));
        Assert.True(switcher.SetOnAir(AtemKeyer.Downstream1, true, auto: true));
        Assert.True(switcher.SetOnAir(AtemKeyer.Downstream1, true, auto: true)); // (on air already: no transition)
        Assert.True(switcher.SetOnAir(AtemKeyer.Downstream1, false, auto: false));

        Assert.Equal(new[] { "DSK fill 3010", "DSK cut 3011", "DSK premultiplied 1", "DSK auto 1", "DSK on air 0" }, native.Media.Log);
        Assert.Equal(new AtemKeyerState(3010, 3011, true, false), switcher.Keyer(AtemKeyer.Downstream1));
        switcher.Dispose();
        Assert.Equal(NothingOfTheMediaHeld, native.MediaHeld);
    }

    [Fact]
    public void TheUpstreamKeyIsALumaKeyWithItsOwnPremultipliedAndIsAlwaysCut()
    {
        var native = new NativeSwitcher();
        var switcher = Connect(native).Result.Switcher!;

        Assert.Equal(new AtemKeyerState(3, 4, false, false, 0x6368726D), switcher.Keyer(AtemKeyer.Upstream1));
        Assert.True(switcher.ApplyKeyer(AtemKeyer.Upstream1, new(3010, 3011, true, false, AtemSdkValues.KeyTypeLuma)));
        Assert.True(switcher.SetOnAir(AtemKeyer.Upstream1, true, auto: true));

        Assert.Equal(new[] { "USK type 6C756D61", "USK fill 3010", "USK cut 3011", "USK premultiplied 1", "USK on air 1" }, native.Media.Log);
        switcher.Dispose();
        Assert.Equal(NothingOfTheMediaHeld, native.MediaHeld);
    }

    [Theory]
    [InlineData(0x31307039, 1920, 1080)] // '10p9'
    [InlineData(0x31306930, 1920, 1080)] // '10i0'
    [InlineData(0x31307074, 1920, 1080)] // '10pt'
    [InlineData(0x37327036, 1280, 720)]  // '72p6' (SDK 11)
    [InlineData(0x34483239, 3840, 2160)] // '4H29'
    [InlineData(0x38483530, 7680, 4320)] // '8H50'
    [InlineData(0x6E747363, 720, 486)]   // 'ntsc'
    [InlineData(0x70616C41, 720, 576)]   // 'palA'
    public void EachVideoModeHasItsSize(int mode, int width, int height) =>
        Assert.Equal(new AtemVideoSize(width, height), AtemSdkValues.VideoSize(mode));

    [Theory]
    [InlineData(0x756E6B6E)] // 'unkn'
    [InlineData(0)]
    public void AnUnknownVideoModeHasNoSize(int mode) => Assert.Null(AtemSdkValues.VideoSize(mode));

    private static T FromAnotherThread<T>(Func<T> call)
    {
        T result = default!;
        var thread = new Thread(() => result = call());
        thread.Start();
        thread.Join();
        return result;
    }
}
