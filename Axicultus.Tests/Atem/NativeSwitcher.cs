using System;
using System.Collections.Generic;
using System.Linq;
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

    /// <summary>Other interfaces of the same SDK object, each answered by its own native object (the media pool of the switcher).</summary>
    public Dictionary<Guid, NativeObject> Also { get; } = [];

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
        if (Also.TryGetValue(wanted, out var other))
        {
            Marshal.WriteIntPtr(result, other.HandOut());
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
    public readonly NativeMediaPool Media = new();
    public int VideoMode = 0x31307039; // '10p9', 1080p59.94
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
            [4] = new PointerFn((_, mode) =>
            {
                Marshal.WriteInt32(mode, VideoMode);
                return 0;
            }),
            [34] = new IteratorFn((_, iid, result) =>
            {
                var wanted = Marshal.PtrToStructure<Guid>(iid);
                var iterator = wanted == typeof(IBMDSwitcherMixEffectBlockIterator).GUID ? Iterator
                    : wanted == typeof(IBMDSwitcherMediaPlayerIterator).GUID ? Media.PlayerIterator
                    : wanted == typeof(IBMDSwitcherDownstreamKeyIterator).GUID ? Media.DownstreamIterator : null;
                Marshal.WriteIntPtr(result, iterator?.HandOut() ?? IntPtr.Zero);
                return iterator != null ? 0 : unchecked((int)0x80004002);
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
            [25] = new IteratorFn((_, iid, result) =>
            {
                bool right = Marshal.PtrToStructure<Guid>(iid) == typeof(IBMDSwitcherKeyIterator).GUID;
                Marshal.WriteIntPtr(result, right ? Media.KeyIterator.HandOut() : IntPtr.Zero);
                return right ? 0 : unchecked((int)0x80004002);
            }),
            [26] = new PointerFn((_, callback) => Add(ref BlockCallback, callback, BlockAddCallbackResult)),
            [27] = new PointerFn((_, callback) => Remove(ref BlockCallback, callback)),
        });
        Switcher.Also[typeof(IBMDSwitcherMediaPool).GUID] = Media.Pool;
    }

    /// <summary>The SDK as the app makes it, with CoCreateInstance standing in.</summary>
    public BlackmagicSdk Sdk(int creation = 0, TimeSpan? lockLimit = null, TimeSpan? transferLimit = null) => new((out IntPtr unknown) =>
    {
        Creations++;
        unknown = creation < 0 ? IntPtr.Zero : Discovery.HandOut();
        return creation;
    })
    {
        LockLimit = lockLimit ?? TimeSpan.FromSeconds(10),
        TransferLimit = transferLimit ?? TimeSpan.FromSeconds(60),
    };

    public int NotifySwitcher(int eventType) => Slot3<SwitcherNotify>(SwitcherCallback)(SwitcherCallback, eventType, 0);

    public int NotifyBlock(int eventType) => Slot3<BlockNotify>(BlockCallback)(BlockCallback, eventType);

    /// <summary>References the app still holds on the switcher's objects (the discovery object is kept on purpose).</summary>
    public string Held => $"switcher {Switcher.Held}, iterator {Iterator.Held}, block {Block.Held}";

    /// <summary>The same for the media pool's objects (a068).</summary>
    public string MediaHeld => Media.Held;

    internal static T Slot3<T>(IntPtr comInterface) where T : Delegate =>
        Marshal.GetDelegateForFunctionPointer<T>(Marshal.ReadIntPtr(Marshal.ReadIntPtr(comInterface), 3 * IntPtr.Size));

    internal static int Add(ref IntPtr slot, IntPtr callback, int result)
    {
        if (result < 0) return result;
        Marshal.AddRef(callback);
        slot = callback;
        return 0;
    }

    internal static int Remove(ref IntPtr slot, IntPtr callback)
    {
        if (callback != slot) return unchecked((int)0x80070057); // E_INVALIDARG: not the one added
        Marshal.Release(callback);
        slot = IntPtr.Zero;
        return 0;
    }
}

/// <summary>
/// The SDK's media pool, stills, frames, media player 1, downstream key 1 and upstream key 1 (with its luma parameters) as
/// native objects laid out as the IDL says (a068). Each call is logged; the lock and the transfer are answered only when the
/// test says (<see cref="Obtain"/>, <see cref="NotifyStills"/>), from the test's thread, as the SDK answers from its own.
/// </summary>
internal sealed class NativeMediaPool
{
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int PointerFn(IntPtr self, IntPtr pointer);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int NoArgumentFn(IntPtr self);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int IntFn(IntPtr self, int value);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int LongFn(IntPtr self, long value);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int IndexPointerFn(IntPtr self, uint index, IntPtr pointer);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int TwoPointersFn(IntPtr self, IntPtr first, IntPtr second);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int SourceFn(IntPtr self, int type, uint index);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int CreateFrameFn(IntPtr self, int format, uint width, uint height, IntPtr frame);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int UploadFn(IntPtr self, uint index, IntPtr name, IntPtr frame);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int StillsNotifyFn(IntPtr self, int eventType, IntPtr frame, int index);

    public readonly NativeObject Pool, Stills, PlayerIterator, Player, DownstreamIterator, Downstream, KeyIterator, Key, Luma;
    public readonly List<NativeObject> Frames = [];
    public readonly List<string> Log = [];
    public string?[] Names = new string?[20];
    public int PlayerType = 0x736D7073, Format, LockResult, UploadResult;
    public uint PlayerIndex;
    public long DownstreamFill = 1, DownstreamCut = 2, KeyFill = 3, KeyCut = 4;
    public int DownstreamPremultiplied, DownstreamOnAir, KeyType = 0x6368726D, KeyOnAir, LumaPremultiplied; // ('chrm')
    public IntPtr LockCallback, StillsCallback;
    public byte[]? Uploaded; // the uploaded frame's bytes, rows as the frame holds them
    public int RowBytes;

    public NativeMediaPool()
    {
        Pool = new NativeObject(typeof(IBMDSwitcherMediaPool).GUID, 12, new()
        {
            [3] = new PointerFn((_, stills) =>
            {
                Marshal.WriteIntPtr(stills, Stills!.HandOut());
                return 0;
            }),
            [6] = new CreateFrameFn((_, format, width, height, frame) =>
            {
                Format = format;
                RowBytes = (int)width * 4 + 8; // (padded: rows are copied at the frame's own stride)
                var buffer = Marshal.AllocHGlobal(RowBytes * (int)height);
                var made = new NativeObject(typeof(IBMDSwitcherFrame).GUID, 5, new()
                {
                    [3] = new NoArgumentFn(_ => (int)width),
                    [4] = new NoArgumentFn(_ => (int)height),
                    [5] = new NoArgumentFn(_ => RowBytes),
                    [6] = new NoArgumentFn(_ => format),
                    [7] = new PointerFn((_, bytes) =>
                    {
                        Marshal.WriteIntPtr(bytes, buffer);
                        return 0;
                    }),
                });
                FrameBuffers[made] = (buffer, RowBytes * (int)height);
                lock (Frames) Frames.Add(made);
                Logged($"CreateFrame {width}x{height}");
                Marshal.WriteIntPtr(frame, made.Address); // (the reference it starts with is the caller's)
                return 0;
            }),
        });
        Stills = new NativeObject(typeof(IBMDSwitcherStills).GUID, 14, new()
        {
            [3] = new PointerFn((_, count) =>
            {
                Marshal.WriteInt32(count, Names.Length);
                return 0;
            }),
            [4] = new IndexPointerFn((_, index, valid) =>
            {
                Marshal.WriteInt32(valid, Names[index] != null ? 1 : 0);
                return 0;
            }),
            [5] = new IndexPointerFn((_, index, name) =>
            {
                Marshal.WriteIntPtr(name, Marshal.StringToBSTR(Names[index] ?? ""));
                return 0;
            }),
            [9] = new PointerFn((_, callback) =>
            {
                Logged("Lock");
                if (LockResult < 0) return LockResult;
                Marshal.AddRef(callback);
                LockCallback = callback;
                return 0;
            }),
            [10] = new PointerFn((_, callback) =>
            {
                Logged(callback == LockCallback ? "Unlock" : "Unlock (another callback)");
                if (callback == LockCallback && callback != IntPtr.Zero)
                {
                    Marshal.Release(callback);
                    LockCallback = IntPtr.Zero;
                }
                return 0;
            }),
            [11] = new UploadFn((_, index, name, frame) =>
            {
                string text = Marshal.PtrToStringBSTR(name);
                Logged($"Upload {index} {text}");
                if (UploadResult < 0) return UploadResult;
                var (buffer, length) = FrameBuffers.Single(pair => pair.Key.Address == frame).Value;
                Uploaded = new byte[length];
                Marshal.Copy(buffer, Uploaded, 0, length);
                Names[index] = text; // (valid once complete, in the real SDK; the test notifies that)
                return 0;
            }),
            [13] = new NoArgumentFn(_ =>
            {
                Logged("CancelTransfer");
                return 0;
            }),
            [15] = new PointerFn((_, callback) => NativeSwitcher.Add(ref StillsCallback, callback, 0)),
            [16] = new PointerFn((_, callback) => NativeSwitcher.Remove(ref StillsCallback, callback)),
        });
        Player = new NativeObject(typeof(IBMDSwitcherMediaPlayer).GUID, 12, new()
        {
            [3] = new TwoPointersFn((_, type, index) =>
            {
                Marshal.WriteInt32(type, PlayerType);
                Marshal.WriteInt32(index, (int)PlayerIndex);
                return 0;
            }),
            [4] = new SourceFn((_, type, index) =>
            {
                Logged($"SetSource {type:X8} {index}");
                (PlayerType, PlayerIndex) = (type, index);
                return 0;
            }),
        });
        PlayerIterator = Iterating(typeof(IBMDSwitcherMediaPlayerIterator).GUID, () => Player);
        Downstream = new NativeObject(typeof(IBMDSwitcherDownstreamKey).GUID, 39, new()
        {
            [3] = Read(() => DownstreamCut),
            [4] = new LongFn((_, value) => Set($"DSK cut {value}", () => DownstreamCut = value)),
            [5] = Read(() => DownstreamFill),
            [6] = new LongFn((_, value) => Set($"DSK fill {value}", () => DownstreamFill = value)),
            [13] = Read(() => DownstreamOnAir),
            [14] = new IntFn((_, value) => Set($"DSK on air {value}", () => DownstreamOnAir = value)),
            [16] = new IntFn((_, value) => Set($"DSK auto {value}", () => DownstreamOnAir = value)),
            [21] = Read(() => DownstreamPremultiplied),
            [22] = new IntFn((_, value) => Set($"DSK premultiplied {value}", () => DownstreamPremultiplied = value)),
        });
        DownstreamIterator = Iterating(typeof(IBMDSwitcherDownstreamKeyIterator).GUID, () => Downstream);
        Luma = new NativeObject(typeof(IBMDSwitcherKeyLumaParameters).GUID, 10, new()
        {
            [3] = Read(() => LumaPremultiplied),
            [4] = new IntFn((_, value) => Set($"USK premultiplied {value}", () => LumaPremultiplied = value)),
        });
        Key = new NativeObject(typeof(IBMDSwitcherKey).GUID, 26, new()
        {
            [4] = Read(() => KeyType),
            [5] = new IntFn((_, value) => Set($"USK type {value:X8}", () => KeyType = value)),
            [6] = Read(() => KeyCut),
            [7] = new LongFn((_, value) => Set($"USK cut {value}", () => KeyCut = value)),
            [8] = Read(() => KeyFill),
            [9] = new LongFn((_, value) => Set($"USK fill {value}", () => KeyFill = value)),
            [12] = Read(() => KeyOnAir),
            [13] = new IntFn((_, value) => Set($"USK on air {value}", () => KeyOnAir = value)),
        });
        Key.Also[typeof(IBMDSwitcherKeyLumaParameters).GUID] = Luma;
        KeyIterator = Iterating(typeof(IBMDSwitcherKeyIterator).GUID, () => Key);
    }

    private readonly Dictionary<NativeObject, (IntPtr Buffer, int Length)> FrameBuffers = [];

    /// <summary>References the app still holds on these objects (each frame made is counted).</summary>
    public string Held =>
        $"stills {Stills.Held}, player {Player.Held}, downstream {Downstream.Held}, key {Key.Held}, luma {Luma.Held}, frames {Frames.Sum(frame => frame.Held + 1)}, "
        + $"iterators {PlayerIterator.Held + DownstreamIterator.Held + KeyIterator.Held}";

    /// <summary>The lock is the app's now (from the SDK's thread).</summary>
    public int Obtain() => NativeSwitcher.Slot3<NoArgumentFn>(LockCallback)(LockCallback);

    public int NotifyStills(int eventType, int index) => NativeSwitcher.Slot3<StillsNotifyFn>(StillsCallback)(StillsCallback, eventType, IntPtr.Zero, index);

    private void Logged(string line)
    {
        lock (Log) Log.Add(line);
    }

    private int Set(string line, Action set)
    {
        Logged(line);
        set();
        return 0;
    }

    private static PointerFn Read(Func<long> value) => new((_, result) =>
    {
        Marshal.WriteInt64(result, value());
        return 0;
    });

    private static PointerFn Read(Func<int> value) => new((_, result) =>
    {
        Marshal.WriteInt32(result, value());
        return 0;
    });

    private static NativeObject Iterating(Guid iid, Func<NativeObject> item) => new(iid, 1, new()
    {
        [3] = new PointerFn((_, result) =>
        {
            Marshal.WriteIntPtr(result, item().HandOut()); // (the app asks once per iterator)
            return 0;
        }),
    });
}
