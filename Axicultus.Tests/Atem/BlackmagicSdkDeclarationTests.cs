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
        // a068: the same in the 8.5 IDL and in SDK 11.0's
        {
            typeof(IBMDSwitcherMediaPool), "33D14916-8E2C-46CC-A63B-2C9213A572C1",
            [
                "GetStills", "GetClip", "GetClipCount", "CreateFrame", "CreateAudio", "GetFrameTotalForClips", "GetClipMaxFrameCounts",
                "SetClipMaxFrameCounts", "Clear", "DoesVideoModeChangeClearMediaPool", "AddCallback", "RemoveCallback",
            ]
        },
        {
            typeof(IBMDSwitcherStills), "235C654C-7389-4D3E-AB46-D0078D065940",
            [
                "GetCount", "IsValid", "GetName", "SetName", "GetHash", "SetInvalid", "Lock", "Unlock", "Upload", "Download", "CancelTransfer",
                "GetProgress", "AddCallback", "RemoveCallback",
            ]
        },
        { typeof(IBMDSwitcherStillsCallback), "7AF82DC6-9A43-4CD2-9712-585E6BA159BA", ["Notify"] },
        { typeof(IBMDSwitcherLockCallback), "56663D7A-85A8-4DA0-9B13-2A52D3C7740C", ["Obtained"] },
        { typeof(IBMDSwitcherFrame), "35A1F6A6-D317-4F89-A565-0F0BD414CF77", ["GetWidth", "GetHeight", "GetRowBytes", "GetPixelFormat", "GetBytes"] },
        { typeof(IBMDSwitcherMediaPlayerIterator), "E910816F-59CB-4224-A77F-06DE3D232275", ["Next"] },
        {
            typeof(IBMDSwitcherMediaPlayer), "B5240E1F-CE0A-4C38-9FAB-D7FAC227205A",
            [
                "GetSource", "SetSource", "GetPlaying", "SetPlaying", "GetLoop", "SetLoop", "GetAtBeginning", "SetAtBeginning", "GetClipFrame",
                "SetClipFrame", "AddCallback", "RemoveCallback",
            ]
        },
        { typeof(IBMDSwitcherDownstreamKeyIterator), "AF65039F-C4D0-4C85-8CB0-AE060EDDC0B9", ["Next"] },
        {
            typeof(IBMDSwitcherDownstreamKey), "F54F9E1D-5EEE-40D2-A77A-85197A7D344E",
            [
                "GetInputCut", "SetInputCut", "GetInputFill", "SetInputFill", "GetCutInputAvailabilityMask", "GetFillInputAvailabilityMask",
                "GetTie", "SetTie", "GetRate", "SetRate", "GetOnAir", "SetOnAir", "PerformAutoTransition", "PerformAutoTransitionInDirection",
                "IsTransitioning", "IsAutoTransitioning", "IsTransitionTowardsOnAir", "GetFramesRemaining", "GetPreMultiplied", "SetPreMultiplied",
                "GetClip", "SetClip", "GetGain", "SetGain", "GetInverse", "SetInverse", "GetMasked", "SetMasked", "GetMaskTop", "SetMaskTop",
                "GetMaskBottom", "SetMaskBottom", "GetMaskLeft", "SetMaskLeft", "GetMaskRight", "SetMaskRight", "ResetMask", "AddCallback",
                "RemoveCallback",
            ]
        },
        { typeof(IBMDSwitcherKeyIterator), "63032A58-35FC-4AE3-86E3-49DFF879EA4A", ["Next"] },
        {
            typeof(IBMDSwitcherKey), "4D5D7497-26E1-4AEF-9276-14532BD611FD",
            [
                "DoesSupportAdvancedChroma", "GetType", "SetType", "GetInputCut", "SetInputCut", "GetInputFill", "SetInputFill",
                "GetCutInputAvailabilityMask", "GetFillInputAvailabilityMask", "GetOnAir", "SetOnAir", "CanBeDVEKey", "GetMasked", "SetMasked",
                "GetMaskTop", "SetMaskTop", "GetMaskBottom", "SetMaskBottom", "GetMaskLeft", "SetMaskLeft", "GetMaskRight", "SetMaskRight",
                "ResetMask", "GetTransitionSelectionMask", "AddCallback", "RemoveCallback",
            ]
        },
        {
            typeof(IBMDSwitcherKeyLumaParameters), "EE88B575-6044-4372-B1D6-9733AF342DCA",
            ["GetPreMultiplied", "SetPreMultiplied", "GetClip", "SetClip", "GetGain", "SetGain", "GetInverse", "SetInverse", "AddCallback", "RemoveCallback"]
        },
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
        { typeof(IBMDSwitcher), "GetVideoMode", typeof(int), [typeof(int).MakeByRefType()] },
        { typeof(IBMDSwitcherMediaPool), "GetStills", typeof(int), [typeof(IntPtr).MakeByRefType()] },
        { typeof(IBMDSwitcherMediaPool), "CreateFrame", typeof(int), [typeof(int), typeof(uint), typeof(uint), typeof(IntPtr).MakeByRefType()] },
        { typeof(IBMDSwitcherStills), "GetCount", typeof(int), [typeof(uint).MakeByRefType()] },
        { typeof(IBMDSwitcherStills), "IsValid", typeof(int), [typeof(uint), typeof(int).MakeByRefType()] },
        { typeof(IBMDSwitcherStills), "GetName", typeof(int), [typeof(uint), typeof(string).MakeByRefType()] },
        { typeof(IBMDSwitcherStills), "Lock", typeof(int), [typeof(IBMDSwitcherLockCallback)] },
        { typeof(IBMDSwitcherStills), "Unlock", typeof(int), [typeof(IBMDSwitcherLockCallback)] },
        { typeof(IBMDSwitcherStills), "Upload", typeof(int), [typeof(uint), typeof(string), typeof(IBMDSwitcherFrame)] },
        { typeof(IBMDSwitcherStills), "CancelTransfer", typeof(int), [] },
        { typeof(IBMDSwitcherStills), "AddCallback", typeof(int), [typeof(IBMDSwitcherStillsCallback)] },
        { typeof(IBMDSwitcherStills), "RemoveCallback", typeof(int), [typeof(IBMDSwitcherStillsCallback)] },
        { typeof(IBMDSwitcherStillsCallback), "Notify", typeof(int), [typeof(int), typeof(IntPtr), typeof(int)] },
        { typeof(IBMDSwitcherLockCallback), "Obtained", typeof(int), [] },
        { typeof(IBMDSwitcherFrame), "GetRowBytes", typeof(int), [] },
        { typeof(IBMDSwitcherFrame), "GetBytes", typeof(int), [typeof(IntPtr).MakeByRefType()] },
        { typeof(IBMDSwitcherMediaPlayerIterator), "Next", typeof(int), [typeof(IntPtr).MakeByRefType()] },
        { typeof(IBMDSwitcherMediaPlayer), "GetSource", typeof(int), [typeof(int).MakeByRefType(), typeof(uint).MakeByRefType()] },
        { typeof(IBMDSwitcherMediaPlayer), "SetSource", typeof(int), [typeof(int), typeof(uint)] },
        { typeof(IBMDSwitcherDownstreamKeyIterator), "Next", typeof(int), [typeof(IntPtr).MakeByRefType()] },
        { typeof(IBMDSwitcherDownstreamKey), "GetInputCut", typeof(int), [typeof(long).MakeByRefType()] },
        { typeof(IBMDSwitcherDownstreamKey), "SetInputCut", typeof(int), [typeof(long)] },
        { typeof(IBMDSwitcherDownstreamKey), "GetInputFill", typeof(int), [typeof(long).MakeByRefType()] },
        { typeof(IBMDSwitcherDownstreamKey), "SetInputFill", typeof(int), [typeof(long)] },
        { typeof(IBMDSwitcherDownstreamKey), "GetOnAir", typeof(int), [typeof(int).MakeByRefType()] },
        { typeof(IBMDSwitcherDownstreamKey), "SetOnAir", typeof(int), [typeof(int)] },
        { typeof(IBMDSwitcherDownstreamKey), "PerformAutoTransitionInDirection", typeof(int), [typeof(int)] },
        { typeof(IBMDSwitcherDownstreamKey), "GetPreMultiplied", typeof(int), [typeof(int).MakeByRefType()] },
        { typeof(IBMDSwitcherDownstreamKey), "SetPreMultiplied", typeof(int), [typeof(int)] },
        { typeof(IBMDSwitcherKeyIterator), "Next", typeof(int), [typeof(IntPtr).MakeByRefType()] },
        { typeof(IBMDSwitcherKey), "GetType", typeof(int), [typeof(int).MakeByRefType()] },
        { typeof(IBMDSwitcherKey), "SetType", typeof(int), [typeof(int)] },
        { typeof(IBMDSwitcherKey), "GetInputCut", typeof(int), [typeof(long).MakeByRefType()] },
        { typeof(IBMDSwitcherKey), "SetInputCut", typeof(int), [typeof(long)] },
        { typeof(IBMDSwitcherKey), "GetInputFill", typeof(int), [typeof(long).MakeByRefType()] },
        { typeof(IBMDSwitcherKey), "SetInputFill", typeof(int), [typeof(long)] },
        { typeof(IBMDSwitcherKey), "GetOnAir", typeof(int), [typeof(int).MakeByRefType()] },
        { typeof(IBMDSwitcherKey), "SetOnAir", typeof(int), [typeof(int)] },
        { typeof(IBMDSwitcherKeyLumaParameters), "GetPreMultiplied", typeof(int), [typeof(int).MakeByRefType()] },
        { typeof(IBMDSwitcherKeyLumaParameters), "SetPreMultiplied", typeof(int), [typeof(int)] },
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
