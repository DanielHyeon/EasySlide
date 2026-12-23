using System;
using System.Collections.Generic;
using System.Linq;
using Axicultus.Interop;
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

    private static bool Same(byte[]? first, byte[]? second) =>
        first == null ? second == null : second != null && first.AsSpan().SequenceEqual(second);
}
