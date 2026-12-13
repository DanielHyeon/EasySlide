using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Axicultus.Atem;
using Xunit;

namespace Axicultus.Wpf.Tests.Atem;

/// <summary>
/// The media pool destination's rules (a068) against a fake USB connection with a media pool: the slot range, the order of
/// uploads, rolling, switching, the keyer set and put back, reconnects and power loss. No COM: the SDK calls themselves are
/// BlackmagicSdkTests'.
/// </summary>
public sealed class AtemStillOutputTests
{
    private static readonly AtemKeyerState OperatorsDownstream = new(1, 2, false, false);
    private static readonly AtemKeyerState OperatorsUpstream = new(3, 4, false, false, 0x6368726D); // a chroma key
    private static readonly AtemKeyerState OurDownstream = new(3010, 3011, true, false);
    private static readonly AtemKeyerState OurUpstream = new(3010, 3011, true, false, AtemSdkValues.KeyTypeLuma);

    /// <summary>A USB connection with a switcher's media pool, keyers and media player 1; every call answered on a pool thread.</summary>
    internal sealed class FakePool : IAtemConnection, IAtemMediaPool
    {
        private volatile AtemStatus _status = new(AtemState.Connected);
        public readonly ConcurrentQueue<string> Log = new();
        public string?[] Names = new string?[20];
        public readonly Dictionary<AtemKeyer, AtemKeyerState> Keyers = new() { [AtemKeyer.Downstream1] = OperatorsDownstream, [AtemKeyer.Upstream1] = OperatorsUpstream };
        public AtemPlayerSource Player = new(AtemSdkValues.PlayerSourceStill, 2);
        public volatile bool HoldUploads;
        public volatile string? UploadFails;
        public readonly SemaphoreSlim Released = new(0);
        public int Reconnects;
        public volatile byte[]? LastPixels; // the last picture uploaded
        public volatile AtemVideoSize Size = new(1920, 1080);
        public volatile bool ApplyFails; // a keyer is not set
        public TaskCompletionSource? HoldNextOnAir; // the next on-air call waits for it

        public AtemStatus Status => _status;
        public event EventHandler<AtemStatus>? StatusChanged;

        public int Starts;
        public volatile bool Disposed;

        public void Start() => Interlocked.Increment(ref Starts);
        public void Reconnect() => Interlocked.Increment(ref Reconnects);
        public Task<bool> SetProgramInputAsync(int camera) => Task.FromResult(true);
        public void Dispose() => Disposed = true;

        public void Report(AtemStatus status)
        {
            _status = status;
            Task.Run(() => StatusChanged?.Invoke(this, status));
        }

        private Task<T> Answer<T>(string? call, Func<T> answer) => Task.Run(() =>
        {
            if (call != null) Log.Enqueue(call);
            lock (this) return answer();
        });

        private bool Up => _status.State == AtemState.Connected;

        public Task<AtemVideoSize?> ReadVideoSizeAsync() => Answer<AtemVideoSize?>(null, () => Up ? Size : null);
        public Task<string?[]?> ReadStillNamesAsync() => Answer(null, () => Up ? (string?[]?)Names.ToArray() : null);
        public Task<AtemPlayerSource?> ReadPlayerSourceAsync() => Answer<AtemPlayerSource?>(null, () => Up ? Player : null);
        public Task<AtemKeyerState?> ReadKeyerAsync(AtemKeyer keyer) => Answer(null, () => Up ? Keyers[keyer] : null);

        public Task<bool> SetPlayerSourceAsync(AtemPlayerSource source) => Answer($"player {source.Index + 1}", () =>
        {
            Player = source;
            return Up;
        });

        public Task<bool> ApplyKeyerAsync(AtemKeyer keyer, AtemKeyerState state) => Answer($"{keyer} fill {state.Fill} key {state.Cut} premultiplied {state.PreMultiplied} type {state.Type:X}", () =>
        {
            if (ApplyFails) return false;
            Keyers[keyer] = state with { OnAir = Keyers[keyer].OnAir };
            return Up;
        });

        public async Task<bool> SetOnAirAsync(AtemKeyer keyer, bool onAir, bool auto)
        {
            if (Interlocked.Exchange(ref HoldNextOnAir, null) is { } hold) await hold.Task;
            return await SetOnAir(keyer, onAir, auto);
        }

        private Task<bool> SetOnAir(AtemKeyer keyer, bool onAir, bool auto) => Answer($"{keyer} {(onAir ? "on" : "off")} air{(auto ? " auto" : "")}", () =>
        {
            Keyers[keyer] = Keyers[keyer] with { OnAir = onAir };
            return Up;
        });

        public async Task<string?> UploadStillAsync(int index, string name, byte[] pixels, int width, int height)
        {
            Log.Enqueue($"upload {index + 1} {name}");
            Assert.Equal(width * height * 4, pixels.Length);
            LastPixels = pixels;
            if ((width, height) != (Size.Width, Size.Height)) return "the frame is not the video mode's size";
            if (HoldUploads) await Released.WaitAsync();
            await Task.Yield();
            if (!Up) return "not connected";
            if (UploadFails is { } error) return error;
            lock (this) Names[index] = name;
            return null;
        }

        /// <summary>The ATEM loses power: the media pool empties and the keyers come back as saved (the operator's).</summary>
        public void PowerCycle()
        {
            lock (this)
            {
                Names = new string?[20];
                Keyers[AtemKeyer.Downstream1] = OperatorsDownstream;
                Keyers[AtemKeyer.Upstream1] = OperatorsUpstream;
                Player = new(AtemSdkValues.PlayerSourceStill, 2);
            }
        }

        public string[] Calls() => [.. Log];

        public string[] Uploads() => [.. Log.Where(call => call.StartsWith("upload", StringComparison.Ordinal))];
    }

    /// <summary>The network connection: no media pool.</summary>
    internal sealed class FakeNetwork : IAtemConnection
    {
        public AtemStatus Status { get; private set; } = new(AtemState.Connected);
        public event EventHandler<AtemStatus>? StatusChanged;
        public void Start() { }
        public void Reconnect() { }
        public Task<bool> SetProgramInputAsync(int camera) => Task.FromResult(true);
        public void Dispose() { }

        public void Report(AtemStatus status)
        {
            Status = status;
            StatusChanged?.Invoke(this, status);
        }
    }

    private static AtemStill Page(int number) => new($"page {number}", (width, height) => Task.FromResult(new byte[width * height * 4]));

    private static IReadOnlyList<AtemStill> Pages(params int[] numbers) => [.. numbers.Select(Page)];

    private sealed record Run(AtemStillOutput Output, FakePool Atem, ConcurrentQueue<string> Log, ConcurrentQueue<string> Failures)
    {
        public Task Is(AtemStillState state) => Until(() => Output.Status.State == state, $"{state} (now {Output.Status})");

        /// <summary>Waits until nothing is left to do (a078: not until it is quiet for a while, which a busy machine is in between).</summary>
        public Task Settled() => Until(() => !Output.Working, $"settled (now {Output.Status})");

        public string Slot(int page) => Output.Name(Page(page));

        /// <summary>The 1-based slot holding the page.</summary>
        public int SlotOf(int page) => Array.IndexOf(Atem.Names, Slot(page)) + 1;
    }

    private static Task With(Func<Run, Task> exercise, FakePool? atem = null) => StaHelper.RunOnStaAsync(async () =>
    {
        var log = new ConcurrentQueue<string>();
        var failures = new ConcurrentQueue<string>();
        var output = new AtemStillOutput((line, failure) =>
        {
            log.Enqueue(line);
            if (failure) failures.Enqueue(line);
        }) { RetryAfter = TimeSpan.FromMilliseconds(100) };
        atem ??= new FakePool();
        output.Use(atem);
        try { await exercise(new Run(output, atem, log, failures)); }
        finally { output.Dispose(); }
    });

    internal static async Task Until(Func<bool> done, string what)
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        while (!done())
        {
            if (clock.Elapsed > TimeSpan.FromSeconds(20)) throw new TimeoutException("Gave up waiting: " + what);
            await Task.Delay(10);
        }
    }

    [Fact]
    public Task TheCurrentPageGoesUpFirstThenItsNeighboursOnlyIntoTheRange() => With(async run =>
    {
        var operators = Enumerable.Range(1, 10).Select(slot => $"Logo {slot}").ToArray();
        operators.CopyTo(run.Atem.Names, 0);

        run.Output.Show(true, Page(5), Pages(6, 4, 7, 3), onAir: false);
        await run.Settled();

        Assert.Equal(AtemStillState.Ready, run.Output.Status.State);
        var uploads = run.Atem.Uploads();
        Assert.Equal(5, uploads.Length);
        Assert.Equal($"upload 11 {run.Slot(5)}", uploads[0]);
        Assert.Equal(new[] { 6, 4, 7, 3 }.Select(page => run.Slot(page)), uploads.Skip(1).Select(upload => upload.Split(' ', 3)[2]));
        Assert.All(uploads, upload => Assert.InRange(int.Parse(upload.Split(' ')[1]), 11, 20));
        Assert.Equal(operators, run.Atem.Names[..10]); // slots 1-10 never written
        Assert.Equal(new AtemPlayerSource(AtemSdkValues.PlayerSourceStill, 10), run.Atem.Player);
        Assert.Equal(OurDownstream, run.Atem.Keyers[AtemKeyer.Downstream1]);
        // the keyer is set before the page is shown, and stays off air
        var calls = run.Atem.Calls();
        Assert.True(Array.IndexOf(calls, "Downstream1 fill 3010 key 3011 premultiplied True type 0") < Array.IndexOf(calls, "player 11"));
        Assert.DoesNotContain(calls, call => call.Contains("on air"));
        Assert.Contains(run.Log, line => line.StartsWith("media pool: still 11 uploaded in ", StringComparison.Ordinal));
        Assert.Empty(run.Failures);
    });

    // A run that was killed left its page keyed on air; the next run (the destination off) takes it off air and nothing else.
    [Theory]
    [InlineData(AtemKeyer.Downstream1)]
    [InlineData(AtemKeyer.Upstream1)]
    public Task APageLeftOnAirByAnEarlierRunIsTakenOffAirWhileTheDestinationIsOff(AtemKeyer keyer)
    {
        var atem = new FakePool { Player = new(AtemSdkValues.PlayerSourceStill, 10) };
        atem.Names[10] = "AX 0123456789AB";
        atem.Keyers[keyer] = (keyer == AtemKeyer.Upstream1 ? OurUpstream : OurDownstream) with { OnAir = true };
        return With(async run =>
        {
            await Until(() => !run.Atem.Keyers[keyer].OnAir, "the leftover off air");
            await run.Settled();
            Assert.Equal(new[] { $"{keyer} off air" }, run.Atem.Calls());
            Assert.Contains(run.Log, line => line.Contains("left by an earlier run", StringComparison.Ordinal));
            Assert.Empty(run.Failures);
            Assert.Equal(AtemStillState.Off, run.Output.Status.State);

            run.Atem.Keyers[keyer] = run.Atem.Keyers[keyer] with { OnAir = true }; // the operator's doing, later: not looked at again
            run.Output.Settings = new AtemStillSettings(Auto: true);
            await run.Settled();
            Assert.Single(run.Atem.Calls());
        }, atem);
    }

    // What the operator has on air is never taken off: another still in media player 1, or a keyer filled by something else.
    [Theory]
    [InlineData("Logo 3", 3010, 3011)]
    [InlineData("AX 0123456789AB", 1, 2)]
    public Task WhatTheOperatorHasOnAirIsLeftAloneWhileTheDestinationIsOff(string still, long fill, long key)
    {
        var atem = new FakePool { Player = new(AtemSdkValues.PlayerSourceStill, 10) };
        atem.Names[10] = still;
        atem.Keyers[AtemKeyer.Downstream1] = new(fill, key, true, true);
        return With(async run =>
        {
            await run.Settled();
            await Task.Delay(100);
            await run.Settled();
            Assert.Empty(run.Atem.Calls());
            Assert.True(run.Atem.Keyers[AtemKeyer.Downstream1].OnAir);
        }, atem);
    }

    [Fact]
    public Task AnUploadedPageIsShownWithoutAnotherUpload() => With(async run =>
    {
        run.Output.Show(true, Page(1), Pages(2, 3), onAir: true);
        await run.Settled();
        int uploads = run.Atem.Uploads().Length;
        Assert.True(run.Atem.Keyers[AtemKeyer.Downstream1].OnAir);

        run.Atem.Log.Clear();
        run.Output.Show(true, Page(2), Pages(3, 1), onAir: true);
        await run.Settled();

        Assert.Equal(new[] { $"player {run.SlotOf(2)}" }, run.Atem.Calls());
        Assert.Equal(uploads, run.Atem.Names.Count(name => name != null));
        Assert.True(run.Atem.Keyers[AtemKeyer.Downstream1].OnAir);
    });

    [Fact]
    public Task APageNotUploadedYetTakesTheKeyerOffAirUntilItIsShown() => With(async run =>
    {
        run.Output.Show(true, Page(1), Pages(2), onAir: true);
        await run.Settled();
        run.Atem.Log.Clear();
        run.Atem.HoldUploads = true;

        run.Output.Show(true, Page(9), [], onAir: true);
        await run.Is(AtemStillState.Uploading);
        await Until(() => run.Atem.Uploads().Length == 1, "the upload began");

        Assert.False(run.Atem.Keyers[AtemKeyer.Downstream1].OnAir); // page 1 is not left on air in page 9's place
        Assert.Equal(run.SlotOf(1), (int)run.Atem.Player.Index + 1);
        run.Atem.Released.Release();
        await run.Is(AtemStillState.Ready);
        await run.Settled();

        Assert.Equal(new[] { "Downstream1 off air", $"upload {run.SlotOf(9)} {run.Slot(9)}", $"player {run.SlotOf(9)}", "Downstream1 on air" }, run.Atem.Calls());
        Assert.NotEqual(run.SlotOf(1), run.SlotOf(9)); // (page 1, still wanted a moment ago, was not overwritten while shown)
    });

    [Fact]
    public Task WithMorePagesThanSlotsTheWindowRollsWithTheCurrentPage() => With(async run =>
    {
        run.Output.Settings = new AtemStillSettings(First: 11, Last: 13);

        run.Output.Show(true, Page(1), Pages(2, 3, 4, 5), onAir: false);
        await run.Settled();
        Assert.Equal(new[] { 1, 2, 3 }.Select(run.Slot), run.Atem.Names[10..13]);

        run.Output.Show(true, Page(3), Pages(4, 2, 5, 1), onAir: false);
        await run.Settled();

        // pages 3, 4 and 2 are kept around page 3: 4 went into page 1's slot, and 3 and 2 were not written again
        Assert.Equal(new[] { 4, 2, 3 }.Select(run.Slot), run.Atem.Names[10..13]);
        Assert.Equal(4, run.Atem.Uploads().Length);
        Assert.Equal(13, (int)run.Atem.Player.Index + 1);
        Assert.All(run.Atem.Names[13..], Assert.Null);
    });

    [Fact]
    public Task F6PutsTheKeyerOnAndOffAirByCutOrByAuto() => With(async run =>
    {
        run.Output.Show(true, Page(1), [], onAir: false);
        await run.Settled();
        run.Atem.Log.Clear();

        run.Output.Show(true, Page(1), [], onAir: true);
        await run.Settled();
        run.Output.Settings = new AtemStillSettings(Auto: true);
        run.Output.Show(true, Page(1), [], onAir: false);
        await run.Settled();

        Assert.Equal(new[] { "Downstream1 on air", "Downstream1 off air auto" }, run.Atem.Calls());
    });

    [Fact]
    public Task TurningTheDestinationOffPutsTheKeyerAndMediaPlayerBack() => With(async run =>
    {
        run.Output.Show(true, Page(1), Pages(2), onAir: true);
        await run.Settled();
        Assert.Equal(OurDownstream with { OnAir = true }, run.Atem.Keyers[AtemKeyer.Downstream1]);

        run.Output.Show(false, null, [], onAir: false);
        await run.Is(AtemStillState.Off);
        await run.Settled();

        Assert.Equal(OperatorsDownstream, run.Atem.Keyers[AtemKeyer.Downstream1]);
        Assert.Equal(new AtemPlayerSource(AtemSdkValues.PlayerSourceStill, 2), run.Atem.Player);
        Assert.Contains("media pool: Downstream1 put back", run.Log);
    });

    [Fact]
    public Task AKeyerTheOperatorHadOnAirIsPutBackOnAir() => With(async run =>
    {
        run.Atem.Keyers[AtemKeyer.Downstream1] = OperatorsDownstream with { OnAir = true };

        run.Output.Show(true, Page(1), [], onAir: false);
        await run.Settled();
        Assert.False(run.Atem.Keyers[AtemKeyer.Downstream1].OnAir); // off before media player 1 is its fill
        var calls = run.Atem.Calls();
        Assert.True(Array.IndexOf(calls, "Downstream1 off air") < Array.IndexOf(calls, "Downstream1 fill 3010 key 3011 premultiplied True type 0"));

        run.Output.Show(false, null, [], onAir: false);
        await run.Settled();

        Assert.Equal(OperatorsDownstream with { OnAir = true }, run.Atem.Keyers[AtemKeyer.Downstream1]);
    });

    [Fact]
    public Task TheUpstreamKeyIsALumaKeyAndChangingKeyersPutsTheFirstBack() => With(async run =>
    {
        run.Output.Show(true, Page(1), [], onAir: true);
        await run.Settled();

        run.Output.Settings = new AtemStillSettings(Keyer: AtemKeyer.Upstream1, Auto: true);
        await run.Settled();

        Assert.Equal(OperatorsDownstream, run.Atem.Keyers[AtemKeyer.Downstream1]);
        Assert.Equal(OurUpstream with { OnAir = true }, run.Atem.Keyers[AtemKeyer.Upstream1]);
        Assert.Contains($"Upstream1 fill 3010 key 3011 premultiplied True type {AtemSdkValues.KeyTypeLuma:X}", run.Atem.Calls());
        Assert.Contains("Upstream1 on air auto", run.Atem.Calls()); // (the switcher's part cuts it: BlackmagicSdkTests)
    });

    [Fact]
    public Task AfterAReconnectNothingTheSwitcherStillHoldsIsUploadedAgain() => With(async run =>
    {
        run.Output.Show(true, Page(1), Pages(2, 3), onAir: true);
        await run.Settled();
        int uploads = run.Atem.Uploads().Length;

        run.Atem.Report(new AtemStatus(AtemState.Failed, AtemFailure.UsbConnectionLost));
        await run.Is(AtemStillState.NotConnected);
        run.Atem.Report(new AtemStatus(AtemState.Connected));
        await run.Is(AtemStillState.Ready);
        await run.Settled();

        Assert.Equal(uploads, run.Atem.Uploads().Length);
        Assert.True(run.Atem.Keyers[AtemKeyer.Downstream1].OnAir);
        // what was kept from before is still the operator's, not this destination's own settings read after the reconnect
        run.Output.Show(false, null, [], onAir: false);
        await run.Settled();
        Assert.Equal(OperatorsDownstream, run.Atem.Keyers[AtemKeyer.Downstream1]);
    });

    [Fact]
    public Task AfterAPowerLossThePagesGoUpAgainAndTheKeyerIsSetAgainByItself() => With(async run =>
    {
        run.Output.Show(true, Page(1), Pages(2, 3), onAir: true);
        await run.Settled();

        run.Atem.Report(new AtemStatus(AtemState.Failed, AtemFailure.UsbConnectionLost));
        await Until(() => run.Atem.Reconnects == 1, "reconnected by itself");
        run.Atem.PowerCycle();
        run.Atem.Report(new AtemStatus(AtemState.Connected));
        await run.Is(AtemStillState.Ready);
        await run.Settled();

        Assert.Equal(new[] { 1, 2, 3 }.Select(run.Slot), run.Atem.Names[10..13]);
        Assert.Equal(OurDownstream with { OnAir = true }, run.Atem.Keyers[AtemKeyer.Downstream1]);
        Assert.Equal(11, (int)run.Atem.Player.Index + 1);
        Assert.Equal(1, run.Atem.Reconnects);
    });

    [Fact]
    public Task AStillClearedOnTheSwitcherIsUploadedAgainBeforeItIsShown() => With(async run =>
    {
        run.Output.Show(true, Page(1), Pages(2), onAir: false);
        await run.Settled();
        lock (run.Atem) run.Atem.Names[run.SlotOf(2) - 1] = null; // (cleared in ATEM Software Control)
        run.Atem.Log.Clear();

        run.Output.Show(true, Page(2), Pages(1), onAir: false);
        await run.Settled();

        Assert.Single(run.Atem.Uploads());
        Assert.Equal($"player {run.SlotOf(2)}", run.Atem.Calls()[^1]);
    });

    [Fact]
    public Task AFailedUploadIsToldKeepsTheKeyerOffAirAndIsTriedAgain() => With(async run =>
    {
        run.Atem.UploadFails = "the media pool lock timed out";

        run.Output.Show(true, Page(1), [], onAir: true);
        await run.Is(AtemStillState.Failed);

        Assert.Contains("lock timed out", run.Output.Status.Detail);
        Assert.False(run.Atem.Keyers[AtemKeyer.Downstream1].OnAir);
        Assert.Single(run.Failures, line => line.Contains("lock timed out"));
        run.Atem.UploadFails = null;
        await run.Is(AtemStillState.Ready); // (the retry)
        await run.Settled();
        Assert.True(run.Atem.Keyers[AtemKeyer.Downstream1].OnAir);
    });

    [Fact]
    public Task NoSlotsOfTheRangeOnTheSwitcherIsAFailure() => With(async run =>
    {
        run.Output.Settings = new AtemStillSettings(First: 21, Last: 30);
        run.Output.Show(true, Page(1), [], onAir: true);

        await run.Is(AtemStillState.Failed);
        Assert.Contains("none in 21-30", run.Output.Status.Detail);
        Assert.Empty(run.Atem.Uploads());
    });

    [Fact]
    public Task WithoutTheUsbConnectionItSaysSo() => StaHelper.RunOnStaAsync(async () =>
    {
        using var output = new AtemStillOutput((_, _) => { });
        output.Show(true, Page(1), [], onAir: true);
        await Until(() => output.Status.State == AtemStillState.NotConnected, "no connection");

        output.Use(new FakeNetwork());
        await Until(() => output.Status.State == AtemStillState.UsbOnly, "the network connection");

        output.Show(false, null, [], onAir: false);
        await Until(() => output.Status.State == AtemStillState.Off, "off");
    });

    [Fact]
    public Task AnotherConnectionOrTheEndPutsTheKeyerBackAtOnce() => StaHelper.RunOnStaAsync(async () =>
    {
        var atem = new FakePool();
        var output = new AtemStillOutput((_, _) => { });
        output.Use(atem);
        output.Show(true, Page(1), [], onAir: true);
        await Until(() => output.Status.State == AtemStillState.Ready && atem.Keyers[AtemKeyer.Downstream1].OnAir, "on air");

        output.Use(null); // (the camera switch's settings were saved)

        Assert.Equal(OperatorsDownstream, atem.Keyers[AtemKeyer.Downstream1]);
        Assert.Equal(new AtemPlayerSource(AtemSdkValues.PlayerSourceStill, 2), atem.Player);

        output.Use(atem);
        await Until(() => output.Status.State == AtemStillState.Ready && atem.Keyers[AtemKeyer.Downstream1].OnAir, "on air again");
        output.Dispose();
        Assert.Equal(OperatorsDownstream, atem.Keyers[AtemKeyer.Downstream1]);
    });

    [Fact]
    public void TheNameIsTheContentAndTheSize()
    {
        StaHelper.RunOnSta(() =>
        {
            using var output = new AtemStillOutput((_, _) => { });
            var name = output.Name(Page(1));
            Assert.StartsWith("AX ", name);
            Assert.Equal(15, name.Length);
            Assert.Equal(name, output.Name(new AtemStill("page 1", (_, _) => Task.FromResult<byte[]>([]))));
            Assert.NotEqual(name, output.Name(Page(2)));
        });
    }

    // The drawing is awaited (it runs off the UI thread): a page asked for no more by the time it is drawn is not uploaded.
    [Fact]
    public Task APageDrawnAfterAnotherWasAskedForIsNotUploaded() => With(async run =>
    {
        var drawing = new TaskCompletionSource<byte[]>();
        run.Output.Show(true, new AtemStill("slow page", (_, _) => drawing.Task), [], onAir: true);
        await run.Is(AtemStillState.Uploading);
        run.Output.Show(true, Page(2), [], onAir: true);
        drawing.SetResult(new byte[1920 * 1080 * 4]);
        await run.Is(AtemStillState.Ready);
        await run.Settled();

        Assert.Equal(new[] { $"upload 11 {run.Slot(2)}" }, run.Atem.Uploads());
        Assert.True(run.Atem.Keyers[AtemKeyer.Downstream1].OnAir);
    });

    // ---- a network ATEM: the camera buttons' UDP connection, and an SDK connection to the same address for the media pool ----

    [Fact]
    public Task ANetworkAtemsMediaPoolGoesThroughAnSdkConnectionOpenedWhenTheDestinationIsOn() => StaHelper.RunOnStaAsync(async () =>
    {
        var sdk = new FakePool();
        int opened = 0;
        var output = new AtemStillOutput((_, _) => { });
        output.Use(new FakeNetwork(), () =>
        {
            opened++;
            return sdk;
        });
        await Task.Delay(200);
        Assert.Equal(0, opened); // (not while the destination is off)

        output.Show(true, Page(1), [], onAir: true);
        await Until(() => output.Status.State == AtemStillState.Ready && sdk.Keyers[AtemKeyer.Downstream1].OnAir, "on air through the SDK");
        Assert.Equal((1, 1), (opened, sdk.Starts));
        Assert.Single(sdk.Uploads());

        output.Show(false, null, [], onAir: false);
        await Until(() => sdk.Keyers[AtemKeyer.Downstream1] == OperatorsDownstream, "put back");
        output.Show(true, Page(1), [], onAir: false);
        await Until(() => output.Status.State == AtemStillState.Ready, "on again");
        Assert.Equal(1, opened); // (kept open)

        output.Use(null); // the camera switch's connection changed: the keyer put back and the SDK connection closed
        Assert.True(sdk.Disposed);
        Assert.Equal(OperatorsDownstream, sdk.Keyers[AtemKeyer.Downstream1]);
        output.Dispose();
    });

    [Theory]
    [InlineData(AtemFailure.SdkNotFound, AtemStillState.SdkMissing)]
    [InlineData(AtemFailure.SdkIncompatible, AtemStillState.SdkIncompatible)]
    [InlineData(AtemFailure.UsbNoResponse, AtemStillState.NotConnected)]
    public Task WithoutTheSdkTheStatusSaysSo(AtemFailure failure, AtemStillState state) => StaHelper.RunOnStaAsync(async () =>
    {
        var sdk = new FakePool();
        sdk.Report(new AtemStatus(AtemState.Failed, failure));
        using var output = new AtemStillOutput((_, _) => { });
        output.Use(new FakeNetwork(), () => sdk);
        output.Show(true, Page(1), [], onAir: true);
        await Until(() => output.Status.State == state, $"{state} (now {output.Status})");
        Assert.Empty(sdk.Calls());
    });

    [Fact]
    public Task AnSdkConnectionToANetworkAtemThatDropsIsTakenBackAndSetUpAgain() => StaHelper.RunOnStaAsync(async () =>
    {
        var sdk = new FakePool();
        using var output = new AtemStillOutput((_, _) => { }) { RetryAfter = TimeSpan.FromMilliseconds(100) };
        output.Use(new FakeNetwork(), () => sdk);
        output.Show(true, Page(1), [], onAir: true);
        await Until(() => output.Status.State == AtemStillState.Ready && sdk.Keyers[AtemKeyer.Downstream1].OnAir, "on air");

        sdk.Report(new AtemStatus(AtemState.Failed, AtemFailure.UsbConnectionLost));
        await Until(() => sdk.Reconnects == 1, "reconnected by itself");
        sdk.PowerCycle();
        sdk.Report(new AtemStatus(AtemState.Connected));
        await Until(() => output.Status.State == AtemStillState.Ready && sdk.Keyers[AtemKeyer.Downstream1].OnAir && sdk.Names[10] != null, "set up again");
    });

    // a078: dropped while the destination was off, the pool's own connection has nobody else to take it back.
    [Fact]
    public Task AnSdkConnectionDroppedWhileOffIsTakenBackWhenTheDestinationIsOnAgain() => StaHelper.RunOnStaAsync(async () =>
    {
        var sdk = new FakePool();
        using var output = new AtemStillOutput((_, _) => { }) { RetryAfter = TimeSpan.FromSeconds(30) }; // (not waited for: the drop is an old one)
        output.Use(new FakeNetwork(), () => sdk);
        output.Show(true, Page(1), [], onAir: false);
        await Until(() => output.Status.State == AtemStillState.Ready, "up");
        output.Show(false, null, [], onAir: false);
        await Until(() => output.Status.State == AtemStillState.Off, "off");
        sdk.Report(new AtemStatus(AtemState.Failed, AtemFailure.UsbConnectionLost));
        await Task.Delay(300);
        Assert.Equal(0, sdk.Reconnects); // (not while it is off)
        output.Show(true, Page(1), [], onAir: false);
        await Until(() => sdk.Reconnects == 1, "taken back");
        await Task.Delay(300);
        Assert.Equal(1, sdk.Reconnects);
    });

    // a078: the keyer left for another is not put back: nothing can go out meanwhile, and the status says so until it can.
    [Fact]
    public Task AKeyerThatIsNotPutBackIsToldUntilItIs() => With(async run =>
    {
        run.Output.RetryAfter = TimeSpan.FromMilliseconds(100);
        run.Output.Show(true, Page(1), [], onAir: false);
        await run.Is(AtemStillState.Ready);
        run.Atem.ApplyFails = true;
        run.Output.Settings = new AtemStillSettings(AtemKeyer.Upstream1);
        await run.Is(AtemStillState.Failed);
        run.Atem.ApplyFails = false;
        await run.Is(AtemStillState.Ready);
        Assert.Equal(OperatorsDownstream, run.Atem.Keyers[AtemKeyer.Downstream1]);
    });

    // A release cut short (the app ends while the keyer goes off air) leaves the keyer owed: the end puts it all back.
    [Fact]
    public Task AReleaseCutShortIsFinishedWhenTheAppEnds() => With(async run =>
    {
        run.Output.Show(true, Page(1), [], onAir: true);
        await Until(() => run.Output.Status.State == AtemStillState.Ready && run.Atem.Keyers[AtemKeyer.Downstream1].OnAir, "on air");
        var hold = new TaskCompletionSource();
        run.Atem.HoldNextOnAir = hold;

        run.Output.Show(false, null, [], onAir: false);
        await Until(() => run.Atem.HoldNextOnAir == null, "the release began");
        run.Output.Dispose();
        hold.SetResult();

        Assert.Equal(OperatorsDownstream, run.Atem.Keyers[AtemKeyer.Downstream1]);
        Assert.Equal(new AtemPlayerSource(AtemSdkValues.PlayerSourceStill, 2), run.Atem.Player);
    });

    // A set-up that fails part way (taken off air, not set) is tried again; the original stays the first reading.
    [Fact]
    public Task ASetUpThatFailedPartWayKeepsTheOriginal() => With(async run =>
    {
        run.Atem.Keyers[AtemKeyer.Downstream1] = OperatorsDownstream with { OnAir = true };
        run.Atem.ApplyFails = true;

        run.Output.Show(true, Page(1), [], onAir: false);
        await run.Is(AtemStillState.Failed);
        Assert.False(run.Atem.Keyers[AtemKeyer.Downstream1].OnAir);
        await Until(() => run.Atem.Calls().Count(call => call.StartsWith("Downstream1 fill", StringComparison.Ordinal)) >= 2, "tried again");
        run.Atem.ApplyFails = false;
        await run.Is(AtemStillState.Ready);

        run.Output.Show(false, null, [], onAir: false);
        await run.Settled();
        Assert.Equal(OperatorsDownstream with { OnAir = true }, run.Atem.Keyers[AtemKeyer.Downstream1]);
    });

    // Turned off while the set-up keeps failing, what it changed is put back all the same.
    [Fact]
    public Task TurnedOffAfterAFailedSetUpTheKeyerIsPutBack() => With(async run =>
    {
        run.Atem.Keyers[AtemKeyer.Downstream1] = OperatorsDownstream with { OnAir = true };
        run.Atem.ApplyFails = true;
        run.Output.Show(true, Page(1), [], onAir: false);
        await run.Is(AtemStillState.Failed);

        run.Atem.ApplyFails = false;
        run.Output.Show(false, null, [], onAir: false);
        await run.Settled();
        Assert.Equal(OperatorsDownstream with { OnAir = true }, run.Atem.Keyers[AtemKeyer.Downstream1]);
    });

    [Fact]
    public Task AVideoModeChangedWhileConnectedIsReadAgain() => With(async run =>
    {
        run.Output.Show(true, Page(1), [], onAir: false);
        await run.Is(AtemStillState.Ready);
        run.Atem.Size = new(1280, 720);

        run.Output.Show(true, Page(2), [], onAir: false);
        await run.Settled();

        Assert.Equal(AtemStillState.Ready, run.Output.Status.State);
        Assert.Equal(1280 * 720 * 4, run.Atem.LastPixels!.Length);
        Assert.Empty(run.Failures);
    });

    [Fact]
    public Task AFailureThatKeepsComingBackIsLoggedOnce() => With(async run =>
    {
        run.Output.Settings = new AtemStillSettings(First: 21, Last: 22); // (the fake has 20 stills)
        run.Output.Show(true, Page(1), [], onAir: false);
        await run.Is(AtemStillState.Failed);
        await Task.Delay(600); // (tried again every 100 ms)

        Assert.Single(run.Failures);
        Assert.Equal(AtemStillState.Failed, run.Output.Status.State);
    });
}
