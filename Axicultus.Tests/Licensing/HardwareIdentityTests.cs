using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Axicultus.Licensing;
using FluentAssertions;
using Xunit;

namespace Axicultus.Wpf.Tests.Licensing;

/// <summary>
/// The recipe of the hardware hashes is frozen: the server keeps the hashes of the day a PC was registered. The
/// expected hashes of the fixed vectors were made once with other tools (PowerShell's HMACSHA256 and openssl gave
/// the same), not with the code under test. A test that fails here means registered PCs would stop being known:
/// change the code back, not the expected value. Every value is made up; none is of a real PC.
/// </summary>
public class HardwareIdentityTests
{
    private const string Salt = "AAECAwQFBgcICQoLDA0ODxAREhMUFRYXGBkaGxwdHh8";
    private const string OtherSalt = "tK3x-_Zq0PpLm9sVwYb2HcR7nEoJ4uDfGi1aQ8TzXyU";

    private const string RawSerial = "  zk-48217-b06 ";
    private const string RawDisk = " s6abc123def4567 \0";
    private const string RawGuid = "{6F9619FF-8B86-D011-B42D-00C04FC964FF}";
    private static readonly byte[] RawUuid = Convert.FromHexString("00112233445566778899AABBCCDDEEFF");
    private static readonly byte[] RawAddress = [0x00, 0x11, 0x22, 0x33, 0x44, 0x55];
    private static readonly byte[] ZeroUuid = new byte[16];

    private const string Uuid = "00112233445566778899AABBCCDDEEFF";

    // HMAC-SHA256(key = UTF-8 of Salt, message = UTF-8 of kind + "\n" + value), lower-case hex.
    private const string BoardHash = "6b264575bd11e15e18cd6b5a7c917db905d28aad07b73b298da7d88098df9ab8"; // serial:ZK-48217-B06|uuid:00112233445566778899AABBCCDDEEFF
    private const string DiskHash = "881d8ed545e49195e1eb1a2ed0bdbcc95f8a6adcc43c2f0dc8bbf4beef51f889"; // S6ABC123DEF4567
    private const string OsHash = "f8e44f91841c4a74db61cd422ac754a2cc25df9c5ce10d10a257881dcd940a9f"; // 6f9619ff-8b86-d011-b42d-00c04fc964ff
    private const string SerialOnlyHash = "68f849c5bac81c65a62556a4cd7efe2e97da712eb41ee366c697bd83c8ac0185"; // serial:ZK-48217-B06|uuid:
    private const string UuidOnlyHash = "8c9023675b3d538850abdc5d0d77835ed83ab34198cc308476bf3c8718c093ce"; // serial:|uuid:00112233445566778899AABBCCDDEEFF
    private const string LanHash = "8f660d98f5d42c12e8e8c9aa6de610188eb0d5b577abb8398e18674470071bc5"; // lan:001122334455
    private const string DiskHashOtherSalt = "0d0efcfe08f78180305800e530a4c6fddb8b6bc2e33b9a0d9aadbdf7c09c90db";

    private static byte[] GoodTable(string serial = RawSerial, byte[]? uuid = null) =>
        Smbios.Table(Smbios.Bios(), Smbios.SystemOf(uuid ?? RawUuid), Smbios.BoardOf(serial), Smbios.End());

    private static HardwareReads Reads(byte[]? table, string? disk = RawDisk, string? guid = RawGuid,
        params byte[][] addresses) =>
        new() { SmbiosTable = table, DiskSerial = disk, MachineGuid = guid, OnboardNetworkAddresses = addresses };

    private static HardwareReads GoodReads() => Reads(GoodTable(), RawDisk, RawGuid, RawAddress);

    private static string BoardOf(byte[]? table, params byte[][] addresses)
    {
        var identity = HardwareIdentity.From(Reads(table, RawDisk, RawGuid, addresses), Salt);
        identity.MissingKinds.Should().BeEmpty();
        return identity.Hashes[0];
    }

    private static string ExpectedBoard(string serial, string uuid) =>
        HardwareIdentity.Hash(Salt, "board", "serial:" + serial + "|uuid:" + uuid);

    // ---- the fixed vectors ----

    [Fact]
    public void FixedVector_TheThreeHashesInTheOrderBoardDiskOs()
    {
        var identity = HardwareIdentity.From(GoodReads(), Salt);

        identity.Ok.Should().BeTrue();
        identity.MissingKinds.Should().BeEmpty();
        identity.Hashes.Should().Equal(BoardHash, DiskHash, OsHash);
    }

    [Fact]
    public void FixedVector_TheHashOfAKindAndAValue()
    {
        HardwareIdentity.Hash(Salt, "board", "serial:ZK-48217-B06|uuid:" + Uuid).Should().Be(BoardHash);
        HardwareIdentity.Hash(Salt, "disk", "S6ABC123DEF4567").Should().Be(DiskHash);
        HardwareIdentity.Hash(Salt, "os", "6f9619ff-8b86-d011-b42d-00c04fc964ff").Should().Be(OsHash);
        HardwareIdentity.Hash(Salt, "board", "serial:ZK-48217-B06|uuid:").Should().Be(SerialOnlyHash);
        HardwareIdentity.Hash(Salt, "board", "serial:|uuid:" + Uuid).Should().Be(UuidOnlyHash);
        HardwareIdentity.Hash(Salt, "board", "lan:001122334455").Should().Be(LanHash);
        // The salt is the key as the text the server gave, not the 32 bytes that text stands for.
        HardwareIdentity.Hash(OtherSalt, "disk", "S6ABC123DEF4567").Should().Be(DiskHashOtherSalt);
        HardwareIdentity.Hash(Salt, HardwareIdentity.Board, "x").Should().Be(HardwareIdentity.Hash(Salt, "board", "x"));
        HardwareIdentity.Hash(Salt, HardwareIdentity.Disk, "x").Should().Be(HardwareIdentity.Hash(Salt, "disk", "x"));
        HardwareIdentity.Hash(Salt, HardwareIdentity.Os, "x").Should().Be(HardwareIdentity.Hash(Salt, "os", "x"));
    }

    [Fact]
    public void FixedVector_ARefusedPartIsLeftEmptyAfterItsLabel()
    {
        BoardOf(GoodTable(serial: "Default string"), RawAddress).Should().Be(UuidOnlyHash);
        BoardOf(GoodTable(uuid: ZeroUuid), RawAddress).Should().Be(SerialOnlyHash);
    }

    [Fact]
    public void FixedVector_WithNeitherSerialNorUuidTheLowestOnboardAddressIsTheBoard()
    {
        BoardOf(GoodTable("Default string", ZeroUuid), RawAddress).Should().Be(LanHash);
        // A table that was read and holds no structure at all is a PC with neither.
        BoardOf(Smbios.Table(), RawAddress).Should().Be(LanHash);
    }

    [Fact]
    public void ATableThatWasNotReadIsNoBoardValueWhateverTheAddresses()
    {
        // Null, or shorter than the 8-byte header: the read failed. That is not a PC without a serial.
        byte[]?[] notRead = [null, [], [0], GoodTable()[..7]];
        foreach (byte[]? table in notRead)
        {
            var identity = HardwareIdentity.From(Reads(table, RawDisk, RawGuid, RawAddress), Salt);
            identity.MissingKinds.Should().Equal("board");
            identity.Hashes.Should().BeEmpty();
            identity.ReadHashes.Should().Equal(DiskHash, OsHash);
        }
    }

    // ---- the SMBIOS table ----

    [Fact]
    public void TheUuidIsWrittenInTableOrder()
    {
        byte[] uuid = Convert.FromHexString("0FEEDDCCBBAA99887766554433221100");
        BoardOf(GoodTable(uuid: uuid)).Should().Be(ExpectedBoard("ZK-48217-B06", "0FEEDDCCBBAA99887766554433221100"));
    }

    [Fact]
    public void TheSerialIsOfTheFirstBoardStructure()
    {
        byte[] two = Smbios.Table(Smbios.SystemOf(RawUuid), Smbios.BoardOf("first-board-1"), Smbios.BoardOf("second-board-2"), Smbios.End());
        BoardOf(two).Should().Be(ExpectedBoard("FIRST-BOARD-1", Uuid));

        // A refused serial in the first one is not replaced by the second one's.
        byte[] firstRefused = Smbios.Table(Smbios.SystemOf(RawUuid), Smbios.BoardOf("Default string"), Smbios.BoardOf("second-board-2"), Smbios.End());
        BoardOf(firstRefused).Should().Be(UuidOnlyHash);
    }

    [Fact]
    public void ATableWithoutABoardStructureGivesTheUuidAlone() =>
        BoardOf(Smbios.Table(Smbios.Bios(), Smbios.SystemOf(RawUuid), Smbios.End())).Should().Be(UuidOnlyHash);

    [Fact]
    public void ATableWithoutASystemStructureGivesTheSerialAlone() =>
        BoardOf(Smbios.Table(Smbios.Bios(), Smbios.BoardOf(RawSerial), Smbios.End())).Should().Be(SerialOnlyHash);

    [Fact]
    public void AnOldSystemStructureWithoutUuidGivesTheSerialAlone()
    {
        // SMBIOS 2.0: the structure ends at offset 8, before the UUID.
        byte[] oldSystem = Smbios.Structure(1, [1, 2, 3, 4], "Maker", "Product", "1.0", "System Serial Number");
        BoardOf(Smbios.Table(oldSystem, Smbios.BoardOf(RawSerial), Smbios.End())).Should().Be(SerialOnlyHash);

        // Long enough for a part of the UUID only.
        byte[] cutSystem = Smbios.Structure(1, [1, 2, 3, 4, .. RawUuid.AsSpan(0, 15)], "Maker");
        BoardOf(Smbios.Table(cutSystem, Smbios.BoardOf(RawSerial), Smbios.End())).Should().Be(SerialOnlyHash);

        // The rule is the length of SMBIOS 2.1 (0x19): 0x18 bytes hold the 16 bytes, yet are no structure with a UUID.
        byte[] oneShort = Smbios.Structure(1, [1, 2, 3, 4, .. RawUuid], "Maker");
        oneShort[1].Should().Be(0x18);
        BoardOf(Smbios.Table(oneShort, Smbios.BoardOf(RawSerial), Smbios.End())).Should().Be(SerialOnlyHash);

        byte[] shortest = Smbios.Structure(1, [1, 2, 3, 4, .. RawUuid, 6], "Maker");
        shortest[1].Should().Be(0x19);
        BoardOf(Smbios.Table(shortest, Smbios.BoardOf(RawSerial), Smbios.End())).Should().Be(BoardHash);
    }

    [Fact]
    public void ATableThatEndsWithoutType127IsRead() =>
        BoardOf(Smbios.Table(Smbios.SystemOf(RawUuid), Smbios.BoardOf(RawSerial))).Should().Be(BoardHash);

    [Fact]
    public void NothingIsReadAfterType127() =>
        BoardOf(Smbios.Table(Smbios.SystemOf(RawUuid), Smbios.End(), Smbios.BoardOf(RawSerial))).Should().Be(UuidOnlyHash);

    [Fact]
    public void AStringIndexPastTheStringSetIsNoSerial()
    {
        byte[] board = Smbios.Structure(2, [1, 2, 3, 9, 5, 0x09, 6, 0x03, 0x00, 0x0A, 0x00], "Maker", "Board", "Rev 1", "zk-48217-b06");
        BoardOf(Smbios.Table(Smbios.SystemOf(RawUuid), board, Smbios.End())).Should().Be(UuidOnlyHash);

        byte[] noString = Smbios.Structure(2, [1, 2, 3, 0, 5, 0x09, 6, 0x03, 0x00, 0x0A, 0x00], "Maker", "Board", "Rev 1", "zk-48217-b06");
        BoardOf(Smbios.Table(Smbios.SystemOf(RawUuid), noString, Smbios.End())).Should().Be(UuidOnlyHash);

        byte[] noStrings = Smbios.Structure(2, [0, 0, 0, 1, 0, 0x09, 0, 0x03, 0x00, 0x0A, 0x00]);
        BoardOf(Smbios.Table(Smbios.SystemOf(RawUuid), noStrings, Smbios.End())).Should().Be(UuidOnlyHash);

        // A board structure that ends before the serial's place.
        byte[] shortBoard = Smbios.Structure(2, [1, 2, 3], "Maker", "Board", "Rev 1", "zk-48217-b06");
        BoardOf(Smbios.Table(Smbios.SystemOf(RawUuid), shortBoard, Smbios.End())).Should().Be(UuidOnlyHash);
    }

    [Fact]
    public void ABoardStructureOfEightBytesHasASerial()
    {
        // SMBIOS 2.0: the number of the serial's string is the last byte of the structure.
        byte[] board = Smbios.Structure(2, [1, 2, 3, 4], "Maker", "Board", "Rev 1", "old-board-77");
        board[1].Should().Be(8);
        BoardOf(Smbios.Table(Smbios.SystemOf(RawUuid), board, Smbios.End())).Should().Be(ExpectedBoard("OLD-BOARD-77", Uuid));
    }

    [Fact]
    public void ABoardStructureOfSevenBytesHasNoSerial()
    {
        // The byte after the structure is the first of its strings, not the number of one.
        byte[] board = Smbios.Structure(2, [1, 2, 3], "\u0001abc-1234");
        board[1].Should().Be(7);
        BoardOf(Smbios.Table(Smbios.SystemOf(RawUuid), board, Smbios.End())).Should().Be(UuidOnlyHash);
    }

    [Fact]
    public void TheUuidIsOfTheFirstSystemStructure()
    {
        byte[] other = Convert.FromHexString("A0A1A2A3A4A5A6A7A8A9AAABACADAEAF");
        BoardOf(Smbios.Table(Smbios.SystemOf(RawUuid), Smbios.SystemOf(other), Smbios.BoardOf(RawSerial), Smbios.End()))
            .Should().Be(BoardHash);

        // A refused UUID in the first one is not replaced by the second one's.
        BoardOf(Smbios.Table(Smbios.SystemOf(ZeroUuid), Smbios.SystemOf(other), Smbios.BoardOf(RawSerial), Smbios.End()))
            .Should().Be(SerialOnlyHash);
    }

    [Fact]
    public void ALengthUnderFourEndsTheWalkBeforeABoardThatWouldBeReached()
    {
        // Each is laid out so that a walk that went on by the length it names would stand on the board structure.
        byte[][] odd = [[9, 0, 0], [9, 1, 0, 0], [9, 2, 0, 0], [9, 3, 0, 0, 0]];
        foreach (byte[] structure in odd)
            BoardOf(Smbios.Table(Smbios.SystemOf(RawUuid), structure, Smbios.BoardOf(RawSerial), Smbios.End()))
                .Should().Be(UuidOnlyHash, "length {0}", structure[1]);
    }

    [Fact]
    public void ATableCutInTheMiddleOfAStructureKeepsWhatWasReadBeforeIt()
    {
        byte[] whole = GoodTable();
        int boardStart = 8 + Smbios.Bios().Length + Smbios.SystemOf(RawUuid).Length;
        int boardLength = Smbios.BoardOf(RawSerial).Length;

        // Every cut inside the board structure: its formatted area, its strings, its last NUL.
        for (int cut = boardStart; cut < boardStart + boardLength; cut++)
            BoardOf(whole[..cut]).Should().Be(UuidOnlyHash, "the buffer ends at byte {0}", cut);

        // Every cut before the end of the system structure: the table holds neither, the network address is left.
        for (int cut = 8; cut < boardStart; cut++)
            BoardOf(whole[..cut], RawAddress).Should().Be(LanHash, "the buffer ends at byte {0}", cut);

        // A cut inside the 8-byte header is a read that failed: no board value.
        for (int cut = 0; cut < 8; cut++)
            HardwareIdentity.MissingKindsOf(Reads(whole[..cut], RawDisk, RawGuid, RawAddress))
                .Should().Equal(new[] { "board" }, "the buffer ends at byte {0}", cut);

        BoardOf(whole[..(boardStart + boardLength)]).Should().Be(BoardHash);
    }

    [Fact]
    public void TheLengthInTheHeaderBoundsTheTable()
    {
        byte[] whole = GoodTable();
        int boardStart = Smbios.Bios().Length + Smbios.SystemOf(RawUuid).Length;

        // The header says the table ends inside the board structure, though more bytes follow.
        byte[] shorter = (byte[])whole.Clone();
        BitConverter.GetBytes((uint)(boardStart + 6)).CopyTo(shorter, 4);
        BoardOf(shorter).Should().Be(UuidOnlyHash);

        byte[] none = (byte[])whole.Clone();
        BitConverter.GetBytes(0u).CopyTo(none, 4);
        BoardOf(none, RawAddress).Should().Be(LanHash);

        // The header says more than there is: what is there is read.
        byte[] longer = (byte[])whole.Clone();
        BitConverter.GetBytes(uint.MaxValue).CopyTo(longer, 4);
        BoardOf(longer).Should().Be(BoardHash);
    }

    [Fact]
    public void AStructureWithALengthUnderFourEndsTheWalk()
    {
        foreach (byte length in new byte[] { 0, 1, 2, 3 })
        {
            byte[] odd = [9, length, 0, 0, 0, 0];
            BoardOf(Smbios.Table(Smbios.SystemOf(RawUuid), odd, Smbios.BoardOf(RawSerial), Smbios.End()))
                .Should().Be(UuidOnlyHash);
        }
    }

    [Fact]
    public void AStructureLongerThanTheTableEndsTheWalk()
    {
        byte[] odd = [9, 200, 0, 0, 1, 2, 3, 0, 0];
        BoardOf(Smbios.Table(Smbios.SystemOf(RawUuid), odd)).Should().Be(UuidOnlyHash);
    }

    [Fact]
    public void BuffersThatAreNoTableGiveNoBoardValueAndNoException()
    {
        byte[][] odd =
        [
            [],
            [0],
            [0, 3, 2, 0, 0, 0, 0],
            [0, 3, 2, 0, 0, 0, 0, 0],
            [0, 3, 2, 0, 4, 0, 0, 0, 2, 4, 0, 0],
            Enumerable.Repeat((byte)0xFF, 300).ToArray(),
            Enumerable.Repeat((byte)0x00, 300).ToArray(),
            Enumerable.Repeat((byte)0x02, 300).ToArray(),
        ];
        foreach (byte[] buffer in odd)
        {
            var identity = HardwareIdentity.From(Reads(buffer), Salt);
            identity.MissingKinds.Should().Equal("board");
            identity.Hashes.Should().BeEmpty();
        }
    }

    [Fact]
    public void RandomBuffersNeverGiveAnException()
    {
        var random = new Random(20261223);
        byte[] good = GoodTable();
        for (int run = 0; run < 3000; run++)
        {
            byte[] buffer;
            if (run % 2 == 0)
            {
                buffer = new byte[random.Next(0, 200)];
                random.NextBytes(buffer);
            }
            else
            {
                // A good table with a few bytes changed: lengths, string indexes and NULs go wrong.
                buffer = (byte[])good.Clone();
                for (int change = 0; change < 3; change++) buffer[random.Next(buffer.Length)] = (byte)random.Next(256);
            }
            var act = () => HardwareIdentity.From(Reads(buffer, RawDisk, RawGuid, RawAddress), Salt);
            act.Should().NotThrow();
        }
    }

    // ---- the refuse rules of the serial ----

    [Theory]
    [InlineData("    ")]
    [InlineData("abc")] // shorter than 4
    [InlineData(" abc ")]
    [InlineData("0000000000")] // one character
    [InlineData("XXXXXXXX")]
    [InlineData("........")]
    [InlineData("To be filled by O.E.M.")]
    [InlineData("To Be Filled By O.E.M")]
    [InlineData("TO BE FILLED BY OEM")]
    [InlineData("O.E.M.")]
    [InlineData("Default string")]
    [InlineData("DEFAULT")]
    [InlineData("Base Board Serial Number")]
    [InlineData("System Serial Number")]
    [InlineData("None")]
    [InlineData("unknown")]
    [InlineData("INVALID")]
    [InlineData("Not Applicable")]
    [InlineData("Not Available")]
    [InlineData("Not Specified")]
    [InlineData("Serial")]
    [InlineData("0123456789")]
    [InlineData("123456789")]
    [InlineData("1234567890")]
    [InlineData("12345678")]
    [InlineData("BSN12345678901234567")]
    [InlineData("bsn12345678901234567")]
    [InlineData("MB-1234567890")] // the placeholder of some ASUS boards
    [InlineData("mb-1234567890")]
    public void ASerialThatIsAFactoryDefaultIsRefused(string serial) =>
        BoardOf(GoodTable(serial)).Should().Be(UuidOnlyHash);

    [Theory]
    [InlineData("n/a")] // on the list, and shorter than 4
    [InlineData("NA")]
    [InlineData("oem")]
    public void TheShortTextsOfTheListAreRefused(string serial) =>
        BoardOf(GoodTable(serial)).Should().Be(UuidOnlyHash);

    [Theory]
    [InlineData("1234", "1234")]
    [InlineData("abcd", "ABCD")]
    [InlineData("  ab cd  ", "AB CD")] // the space inside stays
    [InlineData("none1", "NONE1")] // the list is of whole texts
    [InlineData("123456780", "123456780")]
    [InlineData("0123456789A", "0123456789A")]
    [InlineData("mb-1234567891", "MB-1234567891")]
    [InlineData("serial-77", "SERIAL-77")]
    [InlineData("\tabcd", "\tABCD")] // only spaces and NULs are trimmed
    [InlineData("00000001", "00000001")]
    public void ASerialThatIsNoDefaultIsTrimmedAndUpperCased(string serial, string expected) =>
        BoardOf(GoodTable(serial)).Should().Be(ExpectedBoard(expected, Uuid));

    [Fact]
    public void OnlyTheLettersAToZAreUpperCased()
    {
        // 0xE9 and 0xB5 are lower-case letters in Latin-1. What .NET makes of them depends on its globalization
        // mode (ICU or NLS), so they stay as they are.
        BoardOf(Smbios.Table(Smbios.SystemOf(RawUuid), Smbios.BoardOf("ab\u00E9\u00B5cd-1"), Smbios.End()))
            .Should().Be(ExpectedBoard("AB\u00E9\u00B5CD-1", Uuid));
        HardwareIdentity.From(Reads(GoodTable(), "wd-\u00E9\u00B5\u0131z9"), Salt).Hashes[1]
            .Should().Be(HardwareIdentity.Hash(Salt, "disk", "WD-\u00E9\u00B5\u0131Z9"));
    }

    [Fact]
    public void ASerialByteThatIsNotAsciiIsReadAsLatin1() =>
        BoardOf(Smbios.Table(Smbios.SystemOf(RawUuid), Smbios.BoardOf("ab\u00C9cd-1"), Smbios.End()))
            .Should().Be(ExpectedBoard("AB\u00C9CD-1", Uuid));

    [Fact]
    public void TheValuesAreTheSameUnderATurkishCulture()
    {
        var before = CultureInfo.CurrentCulture;
        try
        {
            // Turkish has its own upper case of 'i' and its own rule for comparing without case.
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("tr-TR");
            BoardOf(Smbios.Table(Smbios.SystemOf(RawUuid), Smbios.BoardOf("serial-iq-12"), Smbios.End()))
                .Should().Be(ExpectedBoard("SERIAL-IQ-12", Uuid));
            BoardOf(Smbios.Table(Smbios.SystemOf(RawUuid), Smbios.BoardOf("invalid"), Smbios.End()))
                .Should().Be(UuidOnlyHash, "a whole text of the list");
            BoardOf(Smbios.Table(Smbios.SystemOf(RawUuid), Smbios.BoardOf("Base Board Serial Number"), Smbios.End()))
                .Should().Be(UuidOnlyHash, "a part of the list");
            HardwareIdentity.From(Reads(GoodTable(), "wd-i123"), Salt).Hashes[1]
                .Should().Be(HardwareIdentity.Hash(Salt, "disk", "WD-I123"));
        }
        finally { CultureInfo.CurrentCulture = before; }
    }

    // ---- the refuse rules of the UUID ----

    [Theory]
    [InlineData("00000000000000000000000000000000")]
    [InlineData("FFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFF")]
    [InlineData("FEFEFEFEFEFEFEFEFEFEFEFEFEFEFEFE")] // one byte, 16 times
    [InlineData("00020003000400050006000700080009")] // the AMI default
    [InlineData("785634123412785690ABCDDEEFAABBCC")] // 12345678-1234-5678-90AB-CDDEEFAABBCC as it lies in the table
    [InlineData("123456781234567890ABCDDEEFAABBCC")] // the same sample with its bytes in the order of the text
    public void AUuidThatIsAFactoryDefaultIsRefused(string hex) =>
        BoardOf(GoodTable(uuid: Convert.FromHexString(hex))).Should().Be(SerialOnlyHash);

    [Fact]
    public void TheSampleUuidIsRefusedInTheByteOrderOfGuidToByteArray()
    {
        byte[] sample = new Guid("12345678-1234-5678-90AB-CDDEEFAABBCC").ToByteArray();
        BoardOf(GoodTable(uuid: sample)).Should().Be(SerialOnlyHash);
    }

    [Theory]
    [InlineData("00000000000000000000001122334455")] // zeros and a network address: real, one per board
    [InlineData("123456781234567890ABCDDEEFAABBCD")] // one bit beside the sample
    [InlineData("00020003000400050006000700080008")]
    [InlineData("FFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFE")]
    public void AUuidThatIsNoDefaultIsKept(string uuid) =>
        BoardOf(GoodTable(uuid: Convert.FromHexString(uuid))).Should().Be(ExpectedBoard("ZK-48217-B06", uuid));

    // ---- the network address ----

    [Fact]
    public void TheLowestAddressByByteOrderIsTaken()
    {
        byte[] table = GoodTable("Default string", ZeroUuid);
        byte[] high = [0xA0, 0x00, 0x00, 0x00, 0x00, 0x01];
        byte[] low = [0x00, 0x11, 0x22, 0x33, 0x44, 0x56];

        BoardOf(table, high, low, RawAddress).Should().Be(LanHash);
        BoardOf(table, RawAddress, low, high).Should().Be(LanHash, "the order of the list does not count");
        BoardOf(table, high).Should().Be(HardwareIdentity.Hash(Salt, "board", "lan:A00000000001"));
    }

    [Fact]
    public void AddressesOfZerosOrOnesOrAnotherLengthAreSkipped()
    {
        byte[] table = GoodTable("Default string", ZeroUuid);
        byte[] zeros = new byte[6];
        byte[] ones = [0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF];
        byte[] shorter = [0x00, 0x00, 0x00, 0x00, 0x01];
        byte[] longer = [0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x01];

        BoardOf(table, zeros, ones, shorter, longer, RawAddress).Should().Be(LanHash);

        var none = HardwareIdentity.From(Reads(table, RawDisk, RawGuid, zeros, ones, shorter, longer), Salt);
        none.MissingKinds.Should().Equal("board");
    }

    [Fact]
    public void TheAddressIsNotUsedWhileSerialOrUuidIsThere()
    {
        BoardOf(GoodTable()).Should().Be(BoardOf(GoodTable(), RawAddress));
        BoardOf(GoodTable(serial: "Default string")).Should().Be(BoardOf(GoodTable(serial: "Default string"), RawAddress));
    }

    // ---- disk and operating system ----

    [Theory]
    [InlineData("S6ABC123DEF4567")]
    [InlineData("s6abc123def4567")]
    [InlineData("   s6Abc123Def4567     ")]
    [InlineData("\0 s6abc123def4567\0\0")]
    public void TheDiskSerialIsTrimmedAndUpperCased(string serial) =>
        HardwareIdentity.From(Reads(GoodTable(), serial), Salt).Hashes[1].Should().Be(DiskHash);

    [Fact]
    public void ATabOrALineEndAroundTheDiskSerialStays() =>
        HardwareIdentity.From(Reads(GoodTable(), "\ts6abc\r\n"), Salt).Hashes[1]
            .Should().Be(HardwareIdentity.Hash(Salt, "disk", "\tS6ABC\r\n"));

    [Fact]
    public void WhatIsInsideTheDiskSerialStays() =>
        HardwareIdentity.From(Reads(GoodTable(), "0025_3885_21AB_CDEF."), Salt).Hashes[1]
            .Should().Be(HardwareIdentity.Hash(Salt, "disk", "0025_3885_21AB_CDEF."));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("      ")]
    [InlineData("\0\0\0")]
    [InlineData("00000000000000000000")]
    [InlineData("  XXXX ")]
    [InlineData("A")]
    public void ADiskSerialThatIsEmptyOrOneCharacterIsNoValue(string? serial)
    {
        var identity = HardwareIdentity.From(Reads(GoodTable(), serial), Salt);
        identity.Ok.Should().BeFalse();
        identity.MissingKinds.Should().Equal("disk");
        identity.Hashes.Should().BeEmpty();
    }

    [Theory]
    [InlineData("6f9619ff-8b86-d011-b42d-00c04fc964ff")]
    [InlineData("6F9619FF-8B86-D011-B42D-00C04FC964FF")]
    [InlineData("{6f9619ff-8b86-d011-b42d-00c04fc964ff}")]
    [InlineData("6f9619ff8b86d011b42d00c04fc964ff")]
    [InlineData(" 6f9619ff-8b86-d011-b42d-00c04fc964ff ")]
    public void TheMachineGuidIsWrittenInOneForm(string guid) =>
        HardwareIdentity.From(Reads(GoodTable(), RawDisk, guid), Salt).Hashes[2].Should().Be(OsHash);

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not a guid")]
    [InlineData("6f9619ff-8b86-d011-b42d")]
    [InlineData("00000000-0000-0000-0000-000000000000")]
    public void AMachineGuidThatDoesNotParseOrIsEmptyIsNoValue(string? guid)
    {
        var identity = HardwareIdentity.From(Reads(GoodTable(), RawDisk, guid), Salt);
        identity.MissingKinds.Should().Equal("os");
        identity.Hashes.Should().BeEmpty();
    }

    // ---- the result ----

    [Fact]
    public void AFailureNamesEveryKindWithoutAValueInOrder()
    {
        var nothing = HardwareIdentity.From(new HardwareReads(), Salt);
        nothing.Ok.Should().BeFalse();
        nothing.MissingKinds.Should().Equal("board", "disk", "os");
        nothing.Hashes.Should().BeEmpty();

        HardwareIdentity.From(null, Salt).MissingKinds.Should().Equal("board", "disk", "os");
        HardwareIdentity.From(Reads(GoodTable(), null, null), Salt).MissingKinds.Should().Equal("disk", "os");

        // The same answer without a salt, for the time before a sign-in.
        HardwareIdentity.MissingKindsOf(new HardwareReads()).Should().Equal("board", "disk", "os");
        HardwareIdentity.MissingKindsOf(null).Should().Equal("board", "disk", "os");
        HardwareIdentity.MissingKindsOf(Reads(GoodTable(), null)).Should().Equal("disk");
        HardwareIdentity.MissingKindsOf(GoodReads()).Should().BeEmpty();
    }

    [Fact]
    public void TheHashesOfTheKindsThatWereReadAreGivenBesideTheThreeThatAreSent()
    {
        var all = HardwareIdentity.From(GoodReads(), Salt);
        all.ReadHashes.Should().Equal(BoardHash, DiskHash, OsHash);

        // One kind without a value: nothing may be sent, yet the other two can be compared with a held licence.
        var noDisk = HardwareIdentity.From(Reads(GoodTable(), null), Salt);
        noDisk.Ok.Should().BeFalse();
        noDisk.Hashes.Should().BeEmpty();
        noDisk.ReadHashes.Should().Equal(BoardHash, OsHash);
        SameMachine.Check(all.Hashes, noDisk.ReadHashes).Should().BeTrue();

        HardwareIdentity.From(Reads(GoodTable(), null, "not a guid"), Salt).ReadHashes.Should().Equal(BoardHash);
        HardwareIdentity.From(null, Salt).ReadHashes.Should().BeEmpty();
    }

    [Fact]
    public void AChangeOfOneRawValueChangesExactlyOneHash()
    {
        var before = HardwareIdentity.From(GoodReads(), Salt).Hashes;

        Changed(Reads(GoodTable(serial: "zk-48217-b07"), RawDisk, RawGuid, RawAddress)).Should().Equal(0);
        Changed(Reads(GoodTable(uuid: Convert.FromHexString("00112233445566778899AABBCCDDEEFE")), RawDisk, RawGuid, RawAddress)).Should().Equal(0);
        Changed(Reads(GoodTable(), "s6abc123def4568", RawGuid, RawAddress)).Should().Equal(1);
        Changed(Reads(GoodTable(), RawDisk, "6f9619ff-8b86-d011-b42d-00c04fc964fe", RawAddress)).Should().Equal(2);
        // The address is not a part of the board value while the serial or the UUID is there.
        Changed(Reads(GoodTable(), RawDisk, RawGuid, new byte[] { 0x00, 0x11, 0x22, 0x33, 0x44, 0x54 })).Should().BeEmpty();

        List<int> Changed(HardwareReads reads)
        {
            var after = HardwareIdentity.From(reads, Salt).Hashes;
            return Enumerable.Range(0, 3).Where(index => after[index] != before[index]).ToList();
        }
    }

    [Fact]
    public void AnotherChurchsSaltGivesThreeOtherHashes()
    {
        var one = HardwareIdentity.From(GoodReads(), Salt).Hashes;
        var other = HardwareIdentity.From(GoodReads(), OtherSalt).Hashes;

        other.Should().HaveCount(3);
        other.Intersect(one).Should().BeEmpty();
        other[1].Should().Be(DiskHashOtherSalt);
    }

    [Fact]
    public void TheHashesAreThreeDifferentTextsTheServerTakes()
    {
        var hashes = HardwareIdentity.From(GoodReads(), Salt).Hashes;

        hashes.Should().HaveCount(3).And.OnlyHaveUniqueItems();
        foreach (string hash in hashes) hash.Should().MatchRegex("^[0-9a-f]{64}$");

        // The same raw text as board serial and as disk serial is still two values: the kind is in the hash.
        var same = HardwareIdentity.From(Reads(Smbios.Table(Smbios.BoardOf("SAME-TEXT-1"), Smbios.End()), "SAME-TEXT-1"), Salt);
        same.Hashes.Should().OnlyHaveUniqueItems();
    }

    [Fact]
    public void TheResultHoldsNoneOfTheRawValues()
    {
        var reads = GoodReads();
        string[] raw =
        [
            "zk-48217-b06", "s6abc123def4567", "6f9619ff", "00c04fc964ff", Uuid, "001122334455",
        ];

        var good = HardwareIdentity.From(reads, Salt);
        var failed = HardwareIdentity.From(Reads(GoodTable(), RawDisk, "not a guid", RawAddress), Salt);
        string[] printed =
        [
            good.ToString()!, string.Join(" ", good.Hashes), string.Join(" ", good.MissingKinds),
            failed.ToString()!, string.Join(" ", failed.Hashes), string.Join(" ", failed.MissingKinds),
            reads.ToString()!,
        ];

        foreach (string text in printed)
            foreach (string value in raw)
                text.Should().NotContainEquivalentOf(value);
        failed.MissingKinds.Should().Equal("os");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void WithoutASaltThereIsNoHashAndTheErrorNamesNoValue(string? salt)
    {
        var act = () => HardwareIdentity.From(GoodReads(), salt!);

        var error = act.Should().Throw<ArgumentException>().Which;
        error.Message.Should().NotContainEquivalentOf("zk-48217-b06").And.NotContainEquivalentOf("s6abc123def4567");
    }
}
