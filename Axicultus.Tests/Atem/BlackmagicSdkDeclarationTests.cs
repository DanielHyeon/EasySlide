using System;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using Axicultus.Atem;
using Xunit;

namespace Axicultus.Wpf.Tests.Atem;

/// <summary>
/// The hand-written COM declarations against Blackmagic's BMDSwitcherAPI.idl (SDK 8.5-8.6.1, the interface set whose
/// IIDs an 8.6.1 type library confirmed). A method out of place calls the wrong vtable slot and crashes the process, so
/// each interface's methods are pinned to the IDL's order, transcribed below.
/// </summary>
public sealed class BlackmagicSdkDeclarationTests
{
    public static readonly TheoryData<Type, string, string[]> Idl = new()
    {
        { typeof(IBMDSwitcherDiscovery), "1BE1FC40-E404-48C5-BAB6-535D27D8AF88", ["ConnectTo"] },
        {
            typeof(IBMDSwitcher), "00E7C247-9504-452B-AC97-F56EC3A180DE",
            [
                "GetProductName", "GetVideoMode", "SetVideoMode", "DoesSupportVideoMode", "DoesVideoModeChangeRequireReconfiguration",
                "GetMethodForDownConvertedSD", "SetMethodForDownConvertedSD", "GetDownConvertedHDVideoMode", "SetDownConvertedHDVideoMode",
                "DoesSupportDownConvertedHDVideoMode", "GetMultiViewVideoMode", "SetMultiViewVideoMode", "DoesSupportMultiViewVideoMode",
                "Get3GSDIOutputLevel", "Set3GSDIOutputLevel", "GetPowerStatus", "GetTimeCode", "SetTimeCode", "RequestTimeCode",
                "GetTimeCodeLocked", "GetTimeCodeMode", "SetTimeCodeMode", "GetAreOutputsConfigurable", "GetSuperSourceCascade",
                "SetSuperSourceCascade", "SuspendStreaming", "AllowStreamingToResume", "DoesSupportAutoVideoMode", "GetAutoVideoMode",
                "GetAutoVideoModeDetected", "SetAutoVideoMode", "CreateIterator", "AddCallback", "RemoveCallback",
            ]
        },
        { typeof(IBMDSwitcherCallback), "EE50FC2C-D0D7-42D6-965A-57498CECC1F6", ["Notify"] },
        { typeof(IBMDSwitcherMixEffectBlockIterator), "EA8D1E06-4A59-47EF-AF68-C7F074A35FE9", ["Next"] },
        {
            typeof(IBMDSwitcherMixEffectBlock), "6604B7AD-A814-46B2-8C69-C1C38815419A",
            [
                "GetProgramInput", "SetProgramInput", "GetPreviewInput", "SetPreviewInput", "GetPreviewLive", "GetPreviewTransition",
                "SetPreviewTransition", "PerformAutoTransition", "PerformCut", "GetInTransition", "GetTransitionPosition",
                "SetTransitionPosition", "GetTransitionFramesRemaining", "PerformFadeToBlack", "GetFadeToBlackRate", "SetFadeToBlackRate",
                "GetFadeToBlackFramesRemaining", "GetFadeToBlackFullyBlack", "SetFadeToBlackFullyBlack", "GetInFadeToBlack",
                "GetFadeToBlackInTransition", "GetInputAvailabilityMask", "CreateIterator", "AddCallback", "RemoveCallback",
            ]
        },
        { typeof(IBMDSwitcherMixEffectBlockCallback), "5BC629A0-4271-4597-9E87-9B563F519238", ["Notify"] },
    };

    [Theory]
    [MemberData(nameof(Idl))]
    public void EachMethodSitsInTheIdlsVtableSlot(Type type, string iid, string[] methods)
    {
        Assert.True(type.IsImport);
        Assert.Equal(ComInterfaceType.InterfaceIsIUnknown, type.GetCustomAttribute<InterfaceTypeAttribute>()!.Value);
        Assert.Equal(new Guid(iid), type.GUID);
        Assert.Empty(type.GetInterfaces());
        // The runtime lays out a [ComImport] interface's vtable in method definition order, after IUnknown's 3 slots.
        var declared = type.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly)
            .OrderBy(m => m.MetadataToken).Select(m => m.Name);
        Assert.Equal(methods, declared);
    }

    public static readonly TheoryData<Type, string, Type, Type[]> Called = new()
    {
        { typeof(IBMDSwitcherDiscovery), "ConnectTo", typeof(int), [typeof(string), typeof(IntPtr).MakeByRefType(), typeof(int).MakeByRefType()] },
        { typeof(IBMDSwitcher), "CreateIterator", typeof(int), [typeof(Guid).MakeByRefType(), typeof(IntPtr).MakeByRefType()] },
        { typeof(IBMDSwitcher), "AddCallback", typeof(int), [typeof(IBMDSwitcherCallback)] },
        { typeof(IBMDSwitcher), "RemoveCallback", typeof(int), [typeof(IBMDSwitcherCallback)] },
        { typeof(IBMDSwitcherCallback), "Notify", typeof(int), [typeof(int), typeof(int)] },
        { typeof(IBMDSwitcherMixEffectBlockIterator), "Next", typeof(int), [typeof(IntPtr).MakeByRefType()] },
        { typeof(IBMDSwitcherMixEffectBlock), "GetProgramInput", typeof(int), [typeof(long).MakeByRefType()] },
        { typeof(IBMDSwitcherMixEffectBlock), "SetProgramInput", typeof(int), [typeof(long)] },
        { typeof(IBMDSwitcherMixEffectBlock), "AddCallback", typeof(int), [typeof(IBMDSwitcherMixEffectBlockCallback)] },
        { typeof(IBMDSwitcherMixEffectBlock), "RemoveCallback", typeof(int), [typeof(IBMDSwitcherMixEffectBlockCallback)] },
        { typeof(IBMDSwitcherMixEffectBlockCallback), "Notify", typeof(int), [typeof(int)] },
    };

    [Theory]
    [MemberData(nameof(Called))]
    public void TheMethodsCalledHaveTheIdlsSignatureAndReturnTheirHresult(Type type, string name, Type returns, Type[] parameters)
    {
        var method = type.GetMethod(name)!;
        Assert.Equal(returns, method.ReturnType);
        Assert.Equal(parameters, method.GetParameters().Select(p => p.ParameterType));
        Assert.True(method.MethodImplementationFlags.HasFlag(MethodImplAttributes.PreserveSig));
    }

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int SwitcherNotify(IntPtr self, int eventType, int coreVideoMode);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int BlockNotify(IntPtr self, int eventType);

    private sealed class Callbacks : IBMDSwitcherCallback, IBMDSwitcherMixEffectBlockCallback
    {
        public readonly System.Collections.Generic.List<string> Calls = [];

        int IBMDSwitcherCallback.Notify(int eventType, int coreVideoMode)
        {
            Calls.Add($"switcher {eventType:X8} {coreVideoMode}");
            return 0;
        }

        int IBMDSwitcherMixEffectBlockCallback.Notify(int eventType)
        {
            Calls.Add($"block {eventType:X8}");
            return 0;
        }
    }

    private static T Slot3<T>(IntPtr comInterface) where T : Delegate =>
        Marshal.GetDelegateForFunctionPointer<T>(Marshal.ReadIntPtr(Marshal.ReadIntPtr(comInterface), 3 * IntPtr.Size));

    [Fact]
    public void TheSdkReachesBothCallbacksOfOneObjectThroughTheirInterfaces()
    {
        // What the SDK does with the object passed to AddCallback: QueryInterface for the callback's IID, call slot 3.
        var callbacks = new Callbacks();
        var unknown = Marshal.GetIUnknownForObject(callbacks);
        try
        {
            Assert.Equal(0, Marshal.QueryInterface(unknown, typeof(IBMDSwitcherCallback).GUID, out var switcher));
            Assert.Equal(0, Marshal.QueryInterface(unknown, typeof(IBMDSwitcherMixEffectBlockCallback).GUID, out var block));
            Assert.Equal(0, Slot3<SwitcherNotify>(switcher)(switcher, BlackmagicSdk.EventDisconnected, 7));
            Assert.Equal(0, Slot3<BlockNotify>(block)(block, BlackmagicSdk.EventProgramInputChanged));
            Marshal.Release(switcher);
            Marshal.Release(block);
        }
        finally { Marshal.Release(unknown); }
        Assert.Equal(new[] { "switcher 73656469 7", "block 70676943" }, callbacks.Calls);
    }

    [Fact]
    public void TheEnumValuesAndTheClassAreTheIdls()
    {
        Assert.Equal(new Guid("ACB00FD2-ABE1-467F-A2D5-5D77001815D1"), BlackmagicSdk.DiscoveryClass);
        Assert.Equal(0x73656469, BlackmagicSdk.EventDisconnected);           // 'sedi'
        Assert.Equal(0x70676943, BlackmagicSdk.EventProgramInputChanged);    // 'pgiC'
        Assert.Equal(AtemFailure.UsbNoResponse, BlackmagicSdk.Reason(0x63666E72));        // 'cfnr'
        Assert.Equal(AtemFailure.IncompatibleFirmware, BlackmagicSdk.Reason(0x63666966)); // 'cfif'
        Assert.Equal(AtemFailure.CorruptData, BlackmagicSdk.Reason(0x63666364));          // 'cfcd'
        Assert.Equal(AtemFailure.StateSync, BlackmagicSdk.Reason(0x63667373));            // 'cfss'
        Assert.Equal(AtemFailure.StateSyncTimedOut, BlackmagicSdk.Reason(0x63667374));    // 'cfst'
        Assert.Equal(AtemFailure.Unexpected, BlackmagicSdk.Reason(0x63666430));           // 'cfd0', deprecated
    }
}
