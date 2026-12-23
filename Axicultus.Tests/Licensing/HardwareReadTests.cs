using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Axicultus.Interop;
using Windows.Win32.NetworkManagement.IpHelper;
using Windows.Win32.Storage.FileSystem;
using Xunit;

namespace Axicultus.Wpf.Tests.Licensing;

public class HardwareReadTests
{
    // Nothing is asserted about the values themselves: a virtual machine or a build server may give null for any
    // of them. The checks are true/false only, so that a failure never prints a serial into the test log.
    [Fact]
    public void Reads_DoNotThrow_AndTwoCallsInARowAgree()
    {
        byte[]? table = HardwareRead.SmbiosTable();
        string? disk = HardwareRead.SystemDiskSerial();
        string? guid = HardwareRead.MachineGuid();
        IReadOnlyList<byte[]> addresses = HardwareRead.OnboardNetworkAddresses();

        Assert.True(Same(table, HardwareRead.SmbiosTable()), "the SMBIOS table differs between two calls");
        Assert.True(disk == HardwareRead.SystemDiskSerial(), "the disk serial differs between two calls");
        Assert.True(guid == HardwareRead.MachineGuid(), "MachineGuid differs between two calls");
        IReadOnlyList<byte[]> again = HardwareRead.OnboardNetworkAddresses();
        Assert.True(addresses.Count == again.Count && addresses.Zip(again).All(pair => Same(pair.First, pair.Second)),
            "the network addresses differ between two calls");
        Assert.True(addresses.All(address => address.Length == 6), "a network address is not 6 bytes long");
    }

    // Both apps give this one to the licence check. A value that is left out makes a PC another PC, or an unreadable one.
    [Fact]
    public void AllHoldsEveryRead()
    {
        var all = HardwareRead.All();

        Assert.True(Same(all.SmbiosTable, HardwareRead.SmbiosTable()), "the SMBIOS table is not the one that is read");
        Assert.True(all.DiskSerial == HardwareRead.SystemDiskSerial(), "the disk serial is not the one that is read");
        Assert.True(all.MachineGuid == HardwareRead.MachineGuid(), "MachineGuid is not the one that is read");
        Assert.True(all.OnboardNetworkAddresses.Select(Convert.ToHexString)
            .SequenceEqual(HardwareRead.OnboardNetworkAddresses().Select(Convert.ToHexString)), "the network addresses are not those that are read");
    }

    private static bool Same(byte[]? first, byte[]? second) =>
        first == null ? second == null : second != null && first.AsSpan().SequenceEqual(second);

    // The choices themselves are tested below with made-up values. That the Windows calls go through them no made-up
    // answer can show, and another choice gives registered PCs another hash, so the source is read for it.
    [Theory]
    [InlineData("return ChosenSerial(device.BusType, () => NvmeSerial(volume),\n            Text(descriptor.AsSpan(0, (int)length), device.SerialNumberOffset));")]
    [InlineData("&& IsOnPciBus(device)")]
    [InlineData("return PInvoke.GetIfEntry2(ref row) == WIN32_ERROR.NO_ERROR ? AddressOf(row) : null;")]
    [InlineData("byte[] buffer = IdentifyQuery();\n        return IdentifySerial(")]
    public void TheWindowsReadsGoThroughTheChoices(string call) =>
        Assert.Contains(call, System.IO.File.ReadAllText(TestSource.File("Axicultus.Win32", "HardwareRead.cs")).ReplaceLineEndings("\n"));

    // ---- the parts of the reads that need no PC, with made-up values ----

    private const uint Ethernet = 6; // IF_TYPE_ETHERNET_CSMACD
    private const uint Wireless = 71; // IF_TYPE_IEEE80211

    private static readonly byte[] WiredLow = [0x00, 0x11, 0x22, 0x33, 0x44, 0x55];
    private static readonly byte[] WiredHigh = [0xA0, 0x00, 0x00, 0x00, 0x00, 0x01];
    private static readonly byte[] RadioLowest = [0x00, 0x00, 0x00, 0x00, 0x00, 0x02];
    private static readonly byte[] RadioHigh = [0xB0, 0x00, 0x00, 0x00, 0x00, 0x01];

    private static string Chosen(params (byte[] Address, uint Type)[] cards) =>
        string.Join(" ", HardwareRead.ChosenAddresses(cards).Select(Convert.ToHexString));

    [Fact]
    public void TheEthernetAddressesAreChosenWhenThereIsOne_LowestFirst()
    {
        Assert.Equal("001122334455 A00000000001",
            Chosen((WiredHigh, Ethernet), (RadioLowest, Wireless), (WiredLow, Ethernet), (RadioHigh, Wireless)));
        Assert.Equal("A00000000001", Chosen((RadioLowest, Wireless), (WiredHigh, Ethernet)));
    }

    [Fact]
    public void WithoutAnEthernetAddressTheWirelessOnesAreChosen_LowestFirst()
    {
        Assert.Equal("000000000002 B00000000001", Chosen((RadioHigh, Wireless), (RadioLowest, Wireless)));
        // An Ethernet card without a usable address is no Ethernet card with an address.
        Assert.Equal("000000000002", Chosen((new byte[6], Ethernet), (RadioLowest, Wireless)));
    }

    [Fact]
    public void AddressesThatAreNotSixBytesOrAllZerosOrAllOnesAndOtherKindsOfCardAreSkipped()
    {
        byte[] ones = [0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF];
        Assert.Equal("001122334455", Chosen(
            (new byte[6], Ethernet), (ones, Ethernet), ([0x00, 0x00, 0x00, 0x00, 0x01], Ethernet),
            ([0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x01], Ethernet), ([], Ethernet),
            ([0x00, 0x00, 0x00, 0x00, 0x00, 0x01], 24), // a loopback interface
            ([0x00, 0x00, 0x00, 0x00, 0x00, 0x03], 131), // a tunnel
            (WiredLow, Ethernet)));
        Assert.Equal("", Chosen((new byte[6], Wireless), (ones, Ethernet), ([0x00, 0x00, 0x00, 0x00, 0x00, 0x01], 24)));
        Assert.Equal("", Chosen());
    }

    [Fact]
    public void AnNvmeDiskGivesItsIdentifySerialAndEveryOtherDiskTheOneOfItsDescriptor()
    {
        Assert.Equal("identify", HardwareRead.ChosenSerial(STORAGE_BUS_TYPE.BusTypeNvme, () => "identify", "descriptor"));
        Assert.Equal("descriptor", HardwareRead.ChosenSerial(STORAGE_BUS_TYPE.BusTypeNvme, () => null, "descriptor"));
        foreach (var bus in Enum.GetValues<STORAGE_BUS_TYPE>().Where(bus => bus != STORAGE_BUS_TYPE.BusTypeNvme))
            Assert.Equal("descriptor", HardwareRead.ChosenSerial(bus, () => throw new InvalidOperationException("asked"), "descriptor"));
        Assert.Equal(17, (int)STORAGE_BUS_TYPE.BusTypeNvme);
    }

    [Theory]
    [InlineData(@"PCI\VEN_8086&DEV_15F3\made-up", true)]
    [InlineData(@"pci\ven_8086", true)]
    [InlineData(@"USB\VID_0BDA&PID_8153\made-up", false)]
    [InlineData(@"ROOT\VMS_MP\0000", false)]
    [InlineData(@"PCIX\made-up", false)]
    [InlineData(@"SWD\PCI\made-up", false)]
    [InlineData("", false)]
    public void OnlyCardsOnThePciBusCount(string deviceInstanceId, bool counts) =>
        Assert.Equal(counts, HardwareRead.IsOnPciBus(deviceInstanceId));

    [Fact]
    public void TheAddressOfACardIsThePermanentOne()
    {
        MIB_IF_ROW2 row = new() { PhysicalAddressLength = 6, Type = Ethernet };
        for (int at = 0; at < 6; at++)
        {
            row.PermanentPhysicalAddress[at] = WiredLow[at];
            row.PhysicalAddress[at] = WiredHigh[at]; // set by a user
        }

        var (address, type) = HardwareRead.AddressOf(row);

        Assert.Equal(WiredLow, address);
        Assert.Equal(Ethernet, type);
    }

    [Fact]
    public void TheNvmeQueryAsksForTheIdentifyDataOfTheController()
    {
        byte[] query = HardwareRead.IdentifyQuery();
        uint At(int offset) => BitConverter.ToUInt32(query, offset);

        Assert.Equal(8 + 40 + 4096, query.Length); // room for the answer
        Assert.Equal(49u, At(0)); // StorageAdapterProtocolSpecificProperty
        Assert.Equal(0u, At(4)); // PropertyStandardQuery
        Assert.Equal(3u, At(8)); // ProtocolTypeNvme
        Assert.Equal(1u, At(12)); // NVMeDataTypeIdentify
        Assert.Equal(1u, At(16)); // CNS 01h: the controller; 00h would be a namespace
        Assert.Equal(0u, At(20));
        Assert.Equal(40u, At(24)); // the data lies after the protocol structure
        Assert.Equal(4096u, At(28));
        Assert.All(query[32..], value => Assert.Equal(0, value));
    }

    /// <summary>An answer to the NVMe Identify Controller query as the driver lays it out: 8 bytes of the property
    /// header, the 40-byte protocol structure, then the Identify data with the serial at its bytes 4 to 23.</summary>
    private static byte[] IdentifyAnswer(string serial, uint dataOffset = 40, uint dataLength = 4096, int? cutTo = null)
    {
        byte[] answer = new byte[8 + 40 + 4096];
        BitConverter.GetBytes(3u).CopyTo(answer, 8); // ProtocolTypeNvme
        BitConverter.GetBytes(1u).CopyTo(answer, 12); // NVMeDataTypeIdentify
        BitConverter.GetBytes(1u).CopyTo(answer, 16); // CNS 01h
        BitConverter.GetBytes(dataOffset).CopyTo(answer, 24);
        BitConverter.GetBytes(dataLength).CopyTo(answer, 28);
        Encoding.ASCII.GetBytes(serial.PadRight(20)).CopyTo(answer, 8 + 40 + 4);
        return cutTo is { } length ? answer[..length] : answer;
    }

    [Fact]
    public void TheIdentifySerialIsReadWithItsPadding()
    {
        Assert.Equal("MADEUP1234567       ", HardwareRead.IdentifySerial(IdentifyAnswer("MADEUP1234567")));
        Assert.Equal("MADEUP1234567       ", HardwareRead.IdentifySerial(IdentifyAnswer("MADEUP1234567", cutTo: 8 + 40 + 24)));
    }

    [Theory]
    [InlineData(0u)] // the "serial" would be bytes of the protocol structure itself
    [InlineData(1u)]
    [InlineData(39u)]
    public void AnIdentifyAnswerWhoseDataStartsInsideTheProtocolStructureIsRefused(uint dataOffset) =>
        Assert.Null(HardwareRead.IdentifySerial(IdentifyAnswer("MADEUP1234567", dataOffset)));

    [Fact]
    public void AnIdentifyAnswerThatIsTooShortOrEmptyIsRefused()
    {
        Assert.Null(HardwareRead.IdentifySerial(IdentifyAnswer("MADEUP1234567", cutTo: 8 + 40 + 23)));
        Assert.Null(HardwareRead.IdentifySerial(IdentifyAnswer("MADEUP1234567", cutTo: 47)));
        Assert.Null(HardwareRead.IdentifySerial([]));
        Assert.Null(HardwareRead.IdentifySerial(IdentifyAnswer("MADEUP1234567", dataLength: 23)));
        Assert.Null(HardwareRead.IdentifySerial(IdentifyAnswer("MADEUP1234567", dataOffset: uint.MaxValue)));
        Assert.Null(HardwareRead.IdentifySerial(IdentifyAnswer("")));
    }
}
