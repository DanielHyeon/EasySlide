#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using Axicultus.Licensing;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.NetworkManagement.IpHelper;
using Windows.Win32.NetworkManagement.Ndis;
using Windows.Win32.Storage.FileSystem;
using Windows.Win32.System.Ioctl;
using Windows.Win32.System.SystemInformation;

// HardwareReadTests gives made-up answers to the parts of the reads that need no PC (they are internal).
[assembly: InternalsVisibleTo("Axicultus.Tests")]

namespace Axicultus.Interop;

/// <summary>The values that tell one PC from another, as Windows gives them (a090: the licence belongs to a PC).
/// Every read answers null (or an empty list) when the value cannot be read; none throws and none needs
/// administrator rights. The values are raw: the caller trims, normalises and hashes them, and they must not reach
/// a log or the server as they are.</summary>
public static class HardwareRead
{
    // Far above any real table or descriptor: a call that reports more is taken as a failed read.
    private const uint TableLimit = 1 << 20;
    private const uint DescriptorLimit = 1 << 16;

    // An IOCTL_STORAGE_QUERY_PROPERTY query and its answer both start with 8 bytes (property id and query type;
    // version and size) before the property's own structure.
    private const int QueryHead = 8;
    private const int IdentifyBytes = 4096;
    private const int IdentifySerialStart = 4;
    private const int IdentifySerialBytes = 20;

    /// <summary>All reads, for the licence check of both apps: one place, because the hashes made of them must be the
    /// same in both.</summary>
    public static HardwareReads All() => new()
    {
        SmbiosTable = SmbiosTable(),
        DiskSerial = SystemDiskSerial(),
        MachineGuid = MachineGuid(),
        OnboardNetworkAddresses = OnboardNetworkAddresses(),
    };

    /// <summary>The raw SMBIOS table as GetSystemFirmwareTable gives it, with its 8-byte header.</summary>
    public static unsafe byte[]? SmbiosTable()
    {
        uint size = PInvoke.GetSystemFirmwareTable(FIRMWARE_TABLE_PROVIDER.RSMB, 0, null, 0);
        if (size == 0 || size > TableLimit) return null;
        byte[] table = new byte[size];
        uint written;
        fixed (byte* buffer = table)
            written = PInvoke.GetSystemFirmwareTable(FIRMWARE_TABLE_PROVIDER.RSMB, 0, buffer, size);
        if (written == 0 || written > size) return null;
        return written == size ? table : table[..(int)written];
    }

    /// <summary>The serial of the disk that holds Windows, as the disk gives it (padding spaces included). An NVMe
    /// disk gives the serial number of its Identify Controller data, every other disk the serial of its device
    /// descriptor.</summary>
    public static unsafe string? SystemDiskSerial()
    {
        string? root = Path.GetPathRoot(Environment.GetFolderPath(Environment.SpecialFolder.System));
        if (root is not { Length: >= 2 } || root[1] != ':') return null;
        // Desired access 0 is enough for the storage queries and is what a standard user may open.
        HANDLE opened = PInvoke.CreateFile(@"\\.\" + root[..2], 0,
            FILE_SHARE_MODE.FILE_SHARE_READ | FILE_SHARE_MODE.FILE_SHARE_WRITE, null,
            FILE_CREATION_DISPOSITION.OPEN_EXISTING, 0, default);
        using SafeFileHandle volume = new((nint)opened, ownsHandle: true);
        if (volume.IsInvalid) return null;

        STORAGE_PROPERTY_QUERY query = new()
        {
            PropertyId = STORAGE_PROPERTY_ID.StorageDeviceProperty,
            QueryType = STORAGE_QUERY_TYPE.PropertyStandardQuery
        };
        ReadOnlySpan<byte> queryBytes = new(&query, sizeof(STORAGE_PROPERTY_QUERY));
        // An answer of header size only reports how many bytes the whole descriptor needs.
        STORAGE_DESCRIPTOR_HEADER header;
        if (Query(volume, queryBytes, new Span<byte>(&header, sizeof(STORAGE_DESCRIPTOR_HEADER)))
            < sizeof(STORAGE_DESCRIPTOR_HEADER)) return null;
        if (header.Size < sizeof(STORAGE_DEVICE_DESCRIPTOR) || header.Size > DescriptorLimit) return null;
        byte[] descriptor = new byte[header.Size];
        uint length = Query(volume, queryBytes, descriptor);
        if (length < sizeof(STORAGE_DEVICE_DESCRIPTOR)) return null;
        STORAGE_DEVICE_DESCRIPTOR device = MemoryMarshal.Read<STORAGE_DEVICE_DESCRIPTOR>(descriptor);

        return ChosenSerial(device.BusType, () => NvmeSerial(volume),
            Text(descriptor.AsSpan(0, (int)length), device.SerialNumberOffset));
    }

    /// <summary>Which serial counts. The descriptor's serial of an NVMe disk depends on the storage driver (Microsoft's
    /// gives the EUI-64 form, another driver may give the printed serial), and a Windows reinstall that brings another
    /// driver must not change the value. The Identify Controller data comes from the disk itself.</summary>
    internal static string? ChosenSerial(STORAGE_BUS_TYPE bus, Func<string?> identify, string? descriptor) =>
        bus == STORAGE_BUS_TYPE.BusTypeNvme && identify() is { } identified ? identified : descriptor;

    /// <summary>Windows' own identifier of this installation (HKLM\SOFTWARE\Microsoft\Cryptography, MachineGuid).</summary>
    public static string? MachineGuid()
    {
        try
        {
            // The 64-bit view: in the 32-bit view the key is there but the value is not.
            using RegistryKey machine = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
            using RegistryKey? key = machine.OpenSubKey(@"SOFTWARE\Microsoft\Cryptography");
            return key?.GetValue("MachineGuid") as string;
        }
        // Whatever the registry refuses with, the answer is "cannot be read": the caller runs at program start.
        catch (Exception) { return null; }
    }

    /// <summary>The permanent addresses (6 bytes each, lowest first) of the network cards on the PCI bus: the
    /// mainboard's own cards and plugged-in ones, not USB or virtual adapters. Those of the Ethernet cards when
    /// there is one, else those of the wireless cards.</summary>
    // shortcut: a card that Windows cannot give an entry for (disabled or removed) is skipped, so a PC on the
    // network fallback can change its board value when its lowest card is disabled; keep the address of the
    // registration beside the licence state when a church meets that.
    public static IReadOnlyList<byte[]> OnboardNetworkAddresses()
    {
        List<(byte[] Address, uint Type)> cards = new();
        try
        {
            using RegistryKey? adapters = Registry.LocalMachine.OpenSubKey(
                @"SYSTEM\CurrentControlSet\Control\Class\{4d36e972-e325-11ce-bfc1-08002be10318}");
            if (adapters == null) return ChosenAddresses(cards);
            foreach (string name in adapters.GetSubKeyNames())
            {
                try
                {
                    using RegistryKey? adapter = adapters.OpenSubKey(name);
                    if (adapter?.GetValue("DeviceInstanceID") is string device
                        && IsOnPciBus(device)
                        && adapter.GetValue("NetCfgInstanceId") is string id
                        && Guid.TryParse(id, out Guid guid)
                        && PermanentAddress(guid) is { } card)
                        cards.Add(card);
                }
                // The class key also holds subkeys ("Properties") that only an administrator may open.
                catch (Exception) { }
            }
        }
        // As in MachineGuid: no failure of the registry may stop the program's start.
        catch (Exception) { cards.Clear(); }
        return ChosenAddresses(cards);
    }

    internal static bool IsOnPciBus(string deviceInstanceId) =>
        deviceInstanceId.StartsWith(@"PCI\", StringComparison.OrdinalIgnoreCase);

    // The permanent address and the interface type of one card, null when Windows has no entry for it.
    private static (byte[] Address, uint Type)? PermanentAddress(Guid card)
    {
        if (PInvoke.ConvertInterfaceGuidToLuid(card, out NET_LUID_LH luid) != WIN32_ERROR.NO_ERROR) return null;
        MIB_IF_ROW2 row = new() { InterfaceLuid = luid };
        return PInvoke.GetIfEntry2(ref row) == WIN32_ERROR.NO_ERROR ? AddressOf(row) : null;
    }

    /// <summary>The address the card was made with, not the current one, which a user can set.</summary>
    internal static (byte[] Address, uint Type) AddressOf(in MIB_IF_ROW2 row)
    {
        ReadOnlySpan<byte> permanent = row.PermanentPhysicalAddress.AsReadOnlySpan();
        // The one length of the entry is that of both its addresses.
        int length = (int)Math.Min(row.PhysicalAddressLength, (uint)permanent.Length);
        return (permanent[..length].ToArray(), row.Type);
    }

    /// <summary>Which of the cards' addresses count: 6 bytes that are not all 00 or all FF; the Ethernet cards'
    /// when there is one, else the wireless cards'; lowest first, because Windows gives the cards in no promised
    /// order. With an Ethernet card in the PC, a wireless card that is switched off, put in or taken out then
    /// changes nothing.</summary>
    internal static IReadOnlyList<byte[]> ChosenAddresses(IEnumerable<(byte[] Address, uint Type)> cards)
    {
        List<byte[]> ethernet = new(), wireless = new();
        foreach ((byte[] address, uint type) in cards)
        {
            if (address.Length != 6 || address.AsSpan().IndexOfAnyExcept((byte)0x00) < 0
                || address.AsSpan().IndexOfAnyExcept((byte)0xFF) < 0) continue;
            if (type == PInvoke.IF_TYPE_ETHERNET_CSMACD) ethernet.Add(address);
            else if (type == PInvoke.IF_TYPE_IEEE80211) wireless.Add(address);
        }
        List<byte[]> chosen = ethernet.Count > 0 ? ethernet : wireless;
        chosen.Sort((a, b) => a.AsSpan().SequenceCompareTo(b));
        return chosen;
    }

    // The serial number field of the NVMe Identify Controller data (CNS 01h), or null when the query fails or the
    // field is empty.
    private static string? NvmeSerial(SafeFileHandle volume)
    {
        byte[] buffer = IdentifyQuery();
        return IdentifySerial(buffer.AsSpan(0, (int)Math.Min(Query(volume, buffer, buffer), (uint)buffer.Length)));
    }

    /// <summary>The query for the Identify Controller data, in a buffer that has room for the answer.</summary>
    internal static unsafe byte[] IdentifyQuery()
    {
        byte[] buffer = new byte[QueryHead + sizeof(STORAGE_PROTOCOL_SPECIFIC_DATA) + IdentifyBytes];
        // The query structure ends in one byte of "additional parameters" where the protocol structure starts,
        // so the second write goes over the first one's tail.
        MemoryMarshal.Write(buffer, new STORAGE_PROPERTY_QUERY
        {
            PropertyId = STORAGE_PROPERTY_ID.StorageAdapterProtocolSpecificProperty,
            QueryType = STORAGE_QUERY_TYPE.PropertyStandardQuery
        });
        MemoryMarshal.Write(buffer.AsSpan(QueryHead), new STORAGE_PROTOCOL_SPECIFIC_DATA
        {
            ProtocolType = STORAGE_PROTOCOL_TYPE.ProtocolTypeNvme,
            DataType = (uint)STORAGE_PROTOCOL_NVME_DATA_TYPE.NVMeDataTypeIdentify,
            ProtocolDataRequestValue = 1, // CNS 01h: the controller
            ProtocolDataOffset = (uint)sizeof(STORAGE_PROTOCOL_SPECIFIC_DATA),
            ProtocolDataLength = IdentifyBytes
        });
        return buffer;
    }

    /// <summary>The serial number in the answer to the Identify Controller query (the bytes that came back), or
    /// null when the answer does not hold one.</summary>
    internal static unsafe string? IdentifySerial(ReadOnlySpan<byte> answer)
    {
        if (answer.Length < QueryHead + sizeof(STORAGE_PROTOCOL_SPECIFIC_DATA)) return null;
        STORAGE_PROTOCOL_SPECIFIC_DATA protocol = MemoryMarshal.Read<STORAGE_PROTOCOL_SPECIFIC_DATA>(answer[QueryHead..]);
        long start = QueryHead + (long)protocol.ProtocolDataOffset + IdentifySerialStart;
        // The data lies after the protocol structure. An offset inside it would give the structure's own bytes as
        // the serial, the same text on every PC with such a driver.
        if (protocol.ProtocolDataOffset < sizeof(STORAGE_PROTOCOL_SPECIFIC_DATA)
            || protocol.ProtocolDataLength < IdentifySerialStart + IdentifySerialBytes
            || start + IdentifySerialBytes > answer.Length) return null;
        string serial = Encoding.ASCII.GetString(answer.Slice((int)start, IdentifySerialBytes));
        return serial.Trim(' ', '\0').Length == 0 ? null : serial;
    }

    // One IOCTL_STORAGE_QUERY_PROPERTY: how many bytes came back, 0 when the call failed.
    private static unsafe uint Query(SafeFileHandle device, ReadOnlySpan<byte> query, Span<byte> answer)
    {
        uint returned = 0;
        fixed (byte* input = query, output = answer)
        {
            return PInvoke.DeviceIoControl((HANDLE)device.DangerousGetHandle(), PInvoke.IOCTL_STORAGE_QUERY_PROPERTY,
                input, (uint)query.Length, output, (uint)answer.Length, &returned, null) ? returned : 0;
        }
    }

    // The NUL-ended ASCII text at an offset of a descriptor. Offset 0, or one past the bytes that came back, means
    // the device gave none.
    private static string? Text(ReadOnlySpan<byte> descriptor, uint offset)
    {
        if (offset == 0 || offset >= descriptor.Length) return null;
        ReadOnlySpan<byte> text = descriptor[(int)offset..];
        int end = text.IndexOf((byte)0);
        return Encoding.ASCII.GetString(end < 0 ? text : text[..end]);
    }
}
