using System;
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
        var result = (sdk ?? native.Sdk()).Connect(() => Interlocked.Increment(ref calls.ProgramInputChanged), () => Interlocked.Increment(ref calls.Disconnected));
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
}
