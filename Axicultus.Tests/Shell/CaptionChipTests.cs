using System;
using System.Linq;
using System.Threading.Tasks;
using Axicultus.Atem;
using Axicultus.Wpf.Captions;
using Axicultus.Wpf.Tests.Atem;
using Xunit;

namespace Axicultus.Wpf.Tests.Shell;

/// <summary>
/// a078: one problem is on one chip. The media pool is on over a network ATEM: the camera buttons' connection (the ATEM chip)
/// and the media pool's own SDK connection, each reporting as a test says.
/// </summary>
public sealed partial class CaptionConsoleTests
{
    private static string Chip(string key, params object[] values) => CaptionText.Format("CaptionConsole", key, values);

    // The console with the media pool on; no camera connection: ATEM set to "not used".
    private static Task WithPoolOn(AtemStillOutputTests.FakeNetwork? camera, AtemStillOutputTests.FakePool sdk, Func<CaptionConsole, Func<Func<bool>, string, Task>, Task> exercise)
    {
        AtemCameraSwitch? atem = null;
        AtemStillOutput? output = null;
        return FakeCaptionHost.WithConsole(async (console, session, _, _) =>
            {
                session.SetStyle(session.Style with { Key = true, KeyMethod = CaptionStyle.PoolMethod });
                try
                {
                    await exercise(console, async (done, what) =>
                    {
                        for (int i = 0; i < 100 && !done(); i++) await Pump(console, 50);
                        Assert.True(done(), $"{what}: ATEM chip {console.AtemChip.State} '{console.AtemChip.Text}' ({console.AtemChip.Detail}), pool chip {console.KeyChip.State} '{console.KeyChip.Text}' ({console.KeyChip.Detail})");
                    });
                }
                finally
                {
                    output?.Dispose();
                    atem?.Dispose();
                }
            },
            setUp: host => host.Atem = atem = new AtemCameraSwitch(System.IO.Path.Combine(System.IO.Path.GetTempPath(), "a078-no-settings"), (_, _) => { }, null, _ => camera),
            keyScreen: session => new CaptionKeyScreen(session, () => null, () => [], null, () => [CaptionKeyScreenTests.Operator], _ => new NoWindow()),
            atemPool: session =>
            {
                output = new AtemStillOutput((_, _) => { });
                if (camera != null) output.Use(camera, () => sdk);
                return new CaptionAtemPool(session) { Output = output };
            });
    }

    // The ATEM lost, whatever the media pool says too: only the ATEM chip is red; what else the pool needs is told under the wait.
    [Theory]
    [InlineData(AtemFailure.UsbNoResponse, null)]
    [InlineData(AtemFailure.SdkNotFound, "PoolSdkMissing")]
    [InlineData(AtemFailure.SdkIncompatible, "PoolSdkIncompatible")]
    public Task WithTheAtemLostOnlyItsChipIsRed(AtemFailure poolFailure, string? alsoTold)
    {
        var (camera, sdk) = (new AtemStillOutputTests.FakeNetwork(), new AtemStillOutputTests.FakePool());
        sdk.Report(new(AtemState.Failed, poolFailure));
        return WithPoolOn(camera, sdk, async (console, until) =>
        {
            string told = Chip("PoolWaits") + (alsoTold == null ? "" : Environment.NewLine + Chip(alsoTold));
            foreach (var lost in new[] { AtemFailure.NoResponse, AtemFailure.ConnectionLost })
            {
                camera.Report(new(AtemState.Failed, lost));
                await until(() => (console.AtemChip.State, console.KeyChip.State) == (ChipState.Problem, ChipState.Unused) && console.KeyChip.Detail == told, $"{lost}: one red chip");
                Assert.Equal(Chip("ToPool"), console.KeyChip.Text);
                camera.Report(new(AtemState.Connecting)); // (its retry: neither is red)
                await until(() => (console.AtemChip.State, console.KeyChip.State) == (ChipState.Unused, ChipState.Unused) && console.KeyChip.Detail == told, "connecting: no red chip");
            }
        });
    }

    // The ATEM answers and the media pool's own connection does not: the pool's problem, red through its retries.
    [Fact]
    public Task ThePoolsOwnConnectionFailingIsRedOnItsChipUntilItConnects()
    {
        var sdk = new AtemStillOutputTests.FakePool();
        sdk.Report(new(AtemState.Connecting));
        return WithPoolOn(new(), sdk, async (console, until) =>
        {
            await until(() => (console.AtemChip.State, console.KeyChip.State) == (ChipState.Ok, ChipState.Unused), "connecting for the first time: grey");
            var states = new System.Collections.Generic.List<ChipState>();
            sdk.Report(new(AtemState.Failed, AtemFailure.UsbNoResponse));
            await until(() => console.KeyChip.State == ChipState.Problem && console.KeyChip.Detail == Chip("PoolConnectRetrying"), "failed: red");
            Assert.Equal((ChipState.Ok, Chip("ChipKeyProblem", Chip("ToPool"))), (console.AtemChip.State, console.KeyChip.Text));
            // (the card in the ATEM settings window, the chip's fix, says the same)
            Assert.Equal(CaptionText.Format("CaptionSettingsWindow", "PoolStatus", Chip("PoolConnectRetrying")), console.AtemCard.PoolStatus.Text);
            sdk.Report(new(AtemState.Connecting)); // the retry, 30 s later
            for (int i = 0; i < 10; i++)
            {
                await Pump(console, 50);
                states.Add(console.KeyChip.State);
            }
            Assert.All(states, state => Assert.Equal(ChipState.Problem, state));
            sdk.Report(new(AtemState.Failed, AtemFailure.IncompatibleFirmware)); // (not tried again by itself)
            await until(() => console.KeyChip.State == ChipState.Problem && console.KeyChip.Detail == Chip("PoolConnectFailed"), "failed for good: red");
            // Connected, and being set up (held at the keyer): no longer red.
            var hold = sdk.HoldNextOnAir = new(TaskCreationOptions.RunContinuationsAsynchronously);
            sdk.Keyers[AtemKeyer.Downstream1] = sdk.Keyers[AtemKeyer.Downstream1] with { OnAir = true };
            sdk.Report(new(AtemState.Connected));
            await until(() => sdk.HoldNextOnAir == null, "setting up");
            await Pump(console, 100);
            Assert.Equal((ChipState.Unused, Chip("PoolSettingUp")), (console.KeyChip.State, console.KeyChip.Detail));
            hold.SetResult();
            await until(() => console.KeyChip.State == ChipState.Ok, "set up: green");
        });
    }

    // The SDK missing while the ATEM answers is the pool's own problem, through its connection's retries too.
    [Fact]
    public Task TheSdkMissingWhileTheAtemAnswersIsRedOnThePoolsChip()
    {
        var sdk = new AtemStillOutputTests.FakePool();
        sdk.Report(new(AtemState.Failed, AtemFailure.SdkNotFound));
        return WithPoolOn(new(), sdk, (console, until) =>
            until(() => (console.AtemChip.State, console.KeyChip.State, console.KeyChip.Detail) == (ChipState.Ok, ChipState.Problem, Chip("PoolSdkMissing")), "the SDK missing"));
    }

    // The media pool on with the ATEM set to "not used": nothing could go out, and only the pool's chip says so.
    [Fact]
    public Task ThePoolOnWithNoAtemSetUpIsRedOnItsChip() => WithPoolOn(null, new(), async (console, until) =>
    {
        await until(() => (console.AtemChip.State, console.KeyChip.State) == (ChipState.Unused, ChipState.Problem), "no ATEM set up");
        Assert.Equal((Chip("ChipPoolSetUp", Chip("ToPool")), Chip("PoolNoAtem")), (console.KeyChip.Text, console.KeyChip.Detail));
        Assert.Contains(Chip("ChipAtemSettings"), console.KeyChip.Fixes.Select(fix => fix.Name));
        console.ToKey.IsChecked = false;
        await until(() => console.KeyChip.State == ChipState.Unused, "the destination off: grey");
    });
}
