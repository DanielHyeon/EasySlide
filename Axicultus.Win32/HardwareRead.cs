#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Storage.FileSystem;
using Windows.Win32.System.Ioctl;
using Windows.Win32.System.SystemInformation;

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

        // The descriptor's serial of an NVMe disk depends on the storage driver (Microsoft's gives the EUI-64
        // form, another driver may give the printed serial), and a Windows reinstall that brings another driver
        // must not change the value. The Identify Controller data comes from the disk itself.
        if (device.BusType == STORAGE_BUS_TYPE.BusTypeNvme && NvmeSerial(volume) is { } identified) return identified;
        return Text(descriptor.AsSpan(0, (int)length), device.SerialNumberOffset);
    }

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

    /// <summary>The addresses (6 bytes each, lowest first) of the Ethernet and wireless cards on the PCI bus: the
    /// mainboard's own cards and plugged-in ones, not USB or virtual adapters.</summary>
    // shortcut: this is the address in use, not the permanent one; a user-set address changes it; read
    // OID_802_3_PERMANENT_ADDRESS when a church meets that.
    public static IReadOnlyList<byte[]> OnboardNetworkAddresses()
    {
        List<byte[]> addresses = new();
        try
        {
            HashSet<string> onPci = new(StringComparer.OrdinalIgnoreCase);
            using RegistryKey? adapters = Registry.LocalMachine.OpenSubKey(
                @"SYSTEM\CurrentControlSet\Control\Class\{4d36e972-e325-11ce-bfc1-08002be10318}");
            if (adapters == null) return addresses;
            foreach (string name in adapters.GetSubKeyNames())
            {
                try
                {
                    using RegistryKey? adapter = adapters.OpenSubKey(name);
                    if (adapter?.GetValue("DeviceInstanceID") is string device
                        && device.StartsWith(@"PCI\", StringComparison.OrdinalIgnoreCase)
                        && adapter.GetValue("NetCfgInstanceId") is string id)
                        onPci.Add(id);
                }
                // The class key also holds subkeys ("Properties") that only an administrator may open.
                catch (Exception) { }
            }
            // Windows' list is the slow part (15 ms and more on a PC with many virtual adapters).
            if (onPci.Count == 0) return addresses;
            foreach (NetworkInterface card in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (card.NetworkInterfaceType is not (NetworkInterfaceType.Ethernet or NetworkInterfaceType.Wireless80211)
                    || !onPci.Contains(card.Id)) continue;
                byte[] address = card.GetPhysicalAddress().GetAddressBytes();
                if (address.Length == 6) addresses.Add(address);
            }
        }
        // As in MachineGuid: no failure of the registry or of the network list may stop the program's start.
        catch (Exception) { addresses.Clear(); }
        // Windows gives the cards in no promised order.
        addresses.Sort((a, b) => a.AsSpan().SequenceCompareTo(b));
        return addresses;
    }

    // The serial number field of the NVMe Identify Controller data (CNS 01h), or null when the query fails or the
    // field is empty.
    private static unsafe string? NvmeSerial(SafeFileHandle volume)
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
        uint length = Query(volume, buffer, buffer);
        if (length < QueryHead + sizeof(STORAGE_PROTOCOL_SPECIFIC_DATA)) return null;
        STORAGE_PROTOCOL_SPECIFIC_DATA answer =
            MemoryMarshal.Read<STORAGE_PROTOCOL_SPECIFIC_DATA>(buffer.AsSpan(QueryHead));
        long start = QueryHead + (long)answer.ProtocolDataOffset + IdentifySerialStart;
        if (answer.ProtocolDataLength < IdentifySerialStart + IdentifySerialBytes
            || start + IdentifySerialBytes > length) return null;
        string serial = Encoding.ASCII.GetString(buffer, (int)start, IdentifySerialBytes);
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
