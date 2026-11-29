using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;
using Axicultus.Atem;

namespace Axicultus.Wpf.Tests.Atem;

/// <summary>A hand-made native COM object: a vtable of function pointers, a reference count, QueryInterface by IID.</summary>
internal sealed class NativeObject
{
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int QueryFn(IntPtr self, IntPtr iid, IntPtr result);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int CountFn(IntPtr self);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int UnusedFn(IntPtr self);

    private static readonly List<Delegate> Alive = []; // the function pointers must outlive every test
    private static readonly Guid Unknown = new("00000000-0000-0000-C000-000000000046");
    private readonly Guid _iid;
    private int _refs = 1;

    /// <param name="slots">The methods after IUnknown's three, by vtable slot; the others fail with E_NOTIMPL and are counted.</param>
    public NativeObject(Guid iid, int methods, Dictionary<int, Delegate> slots)
    {
        _iid = iid;
        var vtable = Marshal.AllocHGlobal((3 + methods) * IntPtr.Size);
        Marshal.WriteIntPtr(vtable, 0, Pointer(new QueryFn(Query)));
        Marshal.WriteIntPtr(vtable, IntPtr.Size, Pointer(new CountFn(_ => Interlocked.Increment(ref _refs))));
        Marshal.WriteIntPtr(vtable, 2 * IntPtr.Size, Pointer(new CountFn(_ => Interlocked.Decrement(ref _refs))));
        for (int slot = 3; slot < 3 + methods; slot++)
            Marshal.WriteIntPtr(vtable, slot * IntPtr.Size, Pointer(slots.TryGetValue(slot, out var method) ? method : new UnusedFn(_ =>
            {
                Interlocked.Increment(ref UnusedCalls);
                return unchecked((int)0x80004001);
            })));
        Address = Marshal.AllocHGlobal(IntPtr.Size);
        Marshal.WriteIntPtr(Address, vtable);
    }

    public IntPtr Address { get; }

    /// <summary>References held beyond the one the object starts with (the SDK's own).</summary>
    public int Held => Volatile.Read(ref _refs) - 1;

    public int UnusedCalls;

    /// <summary>A new reference, as a method returning the object hands one out.</summary>
    public IntPtr HandOut()
    {
        Interlocked.Increment(ref _refs);
        return Address;
    }

    private static IntPtr Pointer(Delegate method)
    {
        lock (Alive) Alive.Add(method);
        return Marshal.GetFunctionPointerForDelegate(method);
    }

    private int Query(IntPtr self, IntPtr iid, IntPtr result)
    {
        var wanted = Marshal.PtrToStructure<Guid>(iid);
        if (wanted == Unknown || wanted == _iid)
        {
            Interlocked.Increment(ref _refs);
            Marshal.WriteIntPtr(result, self);
            return 0;
        }
        Marshal.WriteIntPtr(result, IntPtr.Zero);
        return unchecked((int)0x80004002);
    }
}

/// <summary>The SDK's discovery, switcher, M/E block iterator and M/E block as native objects, laid out as the IDL says.</summary>
internal sealed class NativeSwitcher
{
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int ConnectToFn(IntPtr self, IntPtr address, IntPtr switcher, IntPtr reason);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int PointerFn(IntPtr self, IntPtr pointer);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int IteratorFn(IntPtr self, IntPtr iid, IntPtr result);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int SetFn(IntPtr self, long value);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] public delegate int SwitcherNotify(IntPtr self, int eventType, int coreVideoMode);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] public delegate int BlockNotify(IntPtr self, int eventType);

    public readonly NativeObject Discovery, Switcher, Iterator, Block;
    public readonly List<long> Sets = [];
    public long Program = 2;
    public string? Address;
    public int ConnectToResult, ConnectToReason, SwitcherAddCallbackResult, BlockAddCallbackResult, NextResult;
    public IntPtr SwitcherCallback, BlockCallback;
    public int Creations;

    public NativeSwitcher()
    {
        Discovery = new NativeObject(typeof(IBMDSwitcherDiscovery).GUID, 1, new()
        {
            [3] = new ConnectToFn((_, address, switcher, reason) =>
            {
                Address = Marshal.PtrToStringBSTR(address);
                Marshal.WriteInt32(reason, ConnectToReason);
                Marshal.WriteIntPtr(switcher, ConnectToResult < 0 ? IntPtr.Zero : Switcher!.HandOut());
                return ConnectToResult;
            }),
        });
        Switcher = new NativeObject(typeof(IBMDSwitcher).GUID, 34, new()
        {
            [34] = new IteratorFn((_, iid, result) =>
            {
                bool right = Marshal.PtrToStructure<Guid>(iid) == typeof(IBMDSwitcherMixEffectBlockIterator).GUID;
                Marshal.WriteIntPtr(result, right ? Iterator!.HandOut() : IntPtr.Zero);
                return right ? 0 : unchecked((int)0x80004002);
            }),
            [35] = new PointerFn((_, callback) => Add(ref SwitcherCallback, callback, SwitcherAddCallbackResult)),
            [36] = new PointerFn((_, callback) => Remove(ref SwitcherCallback, callback)),
        });
        Iterator = new NativeObject(typeof(IBMDSwitcherMixEffectBlockIterator).GUID, 1, new()
        {
            [3] = new PointerFn((_, block) =>
            {
                Marshal.WriteIntPtr(block, NextResult == 0 ? Block!.HandOut() : IntPtr.Zero);
                return NextResult;
            }),
        });
        Block = new NativeObject(typeof(IBMDSwitcherMixEffectBlock).GUID, 25, new()
        {
            [3] = new PointerFn((_, value) =>
            {
                Marshal.WriteInt64(value, Interlocked.Read(ref Program));
                return 0;
            }),
            [4] = new SetFn((_, value) =>
            {
                lock (Sets) Sets.Add(value);
                return 0;
            }),
            [26] = new PointerFn((_, callback) => Add(ref BlockCallback, callback, BlockAddCallbackResult)),
            [27] = new PointerFn((_, callback) => Remove(ref BlockCallback, callback)),
        });
    }

    /// <summary>The SDK as the app makes it, with CoCreateInstance standing in.</summary>
    public BlackmagicSdk Sdk(int creation = 0) => new((out IntPtr unknown) =>
    {
        Creations++;
        unknown = creation < 0 ? IntPtr.Zero : Discovery.HandOut();
        return creation;
    });

    public int NotifySwitcher(int eventType) => Slot3<SwitcherNotify>(SwitcherCallback)(SwitcherCallback, eventType, 0);

    public int NotifyBlock(int eventType) => Slot3<BlockNotify>(BlockCallback)(BlockCallback, eventType);

    /// <summary>References the app still holds on the switcher's objects (the discovery object is kept on purpose).</summary>
    public string Held => $"switcher {Switcher.Held}, iterator {Iterator.Held}, block {Block.Held}";

    private static T Slot3<T>(IntPtr comInterface) where T : Delegate =>
        Marshal.GetDelegateForFunctionPointer<T>(Marshal.ReadIntPtr(Marshal.ReadIntPtr(comInterface), 3 * IntPtr.Size));

    private static int Add(ref IntPtr slot, IntPtr callback, int result)
    {
        if (result < 0) return result;
        Marshal.AddRef(callback);
        slot = callback;
        return 0;
    }

    private static int Remove(ref IntPtr slot, IntPtr callback)
    {
        if (callback != slot) return unchecked((int)0x80070057); // E_INVALIDARG: not the one added
        Marshal.Release(callback);
        slot = IntPtr.Zero;
        return 0;
    }
}
