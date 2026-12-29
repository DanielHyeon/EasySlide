using System.IO.Compression;
using System.Text;
using OpenMcdf;
using Xunit;

namespace Axicultus.Mcp.Tests;

/// <summary>Builds a small HWP 5 file record by record (design.md section 2), so no real bulletin is needed.</summary>
internal sealed class SyntheticHwp
{
    private readonly MemoryStream section = new();

    private SyntheticHwp Record(int tag, int level, byte[] payload)
    {
        bool big = payload.Length >= 0xFFF;
        section.Write(BitConverter.GetBytes((uint)tag | (uint)level << 10 | (uint)(big ? 0xFFF : payload.Length) << 20));
        if (big) section.Write(BitConverter.GetBytes(payload.Length));
        section.Write(payload);
        return this;
    }

    /// <summary>A paragraph whose header is at <paramref name="level"/>; ranges are (start, end, kind): 0x11 deleted, 0x10 inserted.</summary>
    public SyntheticHwp Paragraph(int level, string text, params (int Start, int End, byte Kind)[] ranges)
    {
        Record(66, level, new byte[22]);
        Record(67, level + 1, Encoding.Unicode.GetBytes(text + "\r"));
        Record(68, level + 1, new byte[8]);
        if (ranges.Length > 0)
            Record(70, level + 1, ranges.SelectMany(r => BitConverter.GetBytes(r.Start).Concat(BitConverter.GetBytes(r.End)).Concat(BitConverter.GetBytes((uint)r.Kind << 24))).ToArray());
        return this;
    }

    /// <summary>A table control at <paramref name="level"/> (its paragraph is one below); a caption (a LIST_HEADER and its
    /// paragraph before the TABLE record, as Hangul writes it); cells follow at level + 1.</summary>
    public SyntheticHwp Table(int level, int rows, int columns, string? caption = null)
    {
        Record(71, level, BitConverter.GetBytes(0x74626C20u).Concat(new byte[40]).ToArray());
        if (caption is not null)
        {
            Record(72, level + 1, new byte[24]);
            Paragraph(level + 1, caption);
        }
        var table = new byte[22];
        BitConverter.GetBytes((ushort)rows).CopyTo(table, 4);
        BitConverter.GetBytes((ushort)columns).CopyTo(table, 6);
        return Record(77, level + 1, table);
    }

    public SyntheticHwp Cell(int tableLevel, int row, int column, int rowSpan = 1, int columnSpan = 1)
    {
        var header = new byte[47];
        BitConverter.GetBytes((ushort)column).CopyTo(header, 8);
        BitConverter.GetBytes((ushort)row).CopyTo(header, 10);
        BitConverter.GetBytes((ushort)columnSpan).CopyTo(header, 12);
        BitConverter.GetBytes((ushort)rowSpan).CopyTo(header, 14);
        return Record(72, tableLevel + 1, header);
    }

    /// <summary>A text box (gso) control with one paragraph, as Hangul nests them.</summary>
    public SyntheticHwp TextBox(int level, string text)
    {
        Record(71, level, Encoding.ASCII.GetBytes(" osg").Concat(new byte[40]).ToArray());
        Record(72, level + 2, new byte[33]);
        return Paragraph(level + 2, text);
    }

    /// <summary>A control with a list of paragraphs of its own (head, foot, fn, en, tcmt…): CTRL_HEADER, LIST_HEADER, paragraph.</summary>
    public SyntheticHwp ListControl(int level, string id, string text)
    {
        Record(71, level, Encoding.ASCII.GetBytes(new string(id.Reverse().ToArray())).Concat(new byte[20]).ToArray());
        Record(72, level + 1, new byte[10]);
        return Paragraph(level + 1, text);
    }

    /// <summary>The eight code units of an extended control character in paragraph text.</summary>
    public static string Control(int code) => $"{(char)code}\0\0\0\0\0\0{(char)code}";

    /// <summary>A section of the given bytes (to test the size cap).</summary>
    public SyntheticHwp Raw(byte[] bytes)
    {
        section.Write(bytes);
        return this;
    }

    public byte[] Save(uint properties = 1, bool hwpHeader = true)
    {
        byte[] data = section.ToArray();
        if ((properties & 1) != 0)
        {
            using var packed = new MemoryStream();
            using (var deflate = new DeflateStream(packed, CompressionLevel.Optimal, leaveOpen: true)) deflate.Write(data);
            data = packed.ToArray();
        }
        var header = new byte[256];
        if (hwpHeader) Encoding.ASCII.GetBytes("HWP Document File").CopyTo(header, 0);
        header[32] = 1; header[35] = 5;
        BitConverter.GetBytes(properties).CopyTo(header, 36);
        using var file = new MemoryStream();
        using (var root = RootStorage.Create(file, OpenMcdf.Version.V3, StorageModeFlags.LeaveOpen))
        {
            using (var stream = root.CreateStream("FileHeader")) stream.Write(header);
            var body = root.CreateStorage("BodyText");
            using (var stream = body.CreateStream("Section0")) stream.Write(data);
        }
        return file.ToArray();
    }
}

public class HwpReaderTests
{
    // A bulletin in small: a body paragraph, a 3x3 order table (one merged cell, a cell with two paragraphs, a text box
    // in a cell), a names table nested in a cell, and a body paragraph after the table.
    private static SyntheticHwp Bulletin() => new SyntheticHwp()
        .Paragraph(0, "산소망교회 주보")
        .Paragraph(0, "\u000b汢瑢\0\0\0\0\u000b") // the paragraph that holds the table: only its control
        .Table(1, 3, 3)
        .Cell(1, 0, 0, columnSpan: 3).Paragraph(2, "예배 순서")
        .Cell(1, 1, 0).Paragraph(2, "찬 송")
        .Cell(1, 1, 1).Paragraph(2, "284405197545365장", (0, 12, 0x11), (12, 16, 0x10))
        .Cell(1, 1, 2).Paragraph(2, "다 같 이").TextBox(3, "일어서서")
        .Cell(1, 2, 0).Paragraph(2, "성 경 봉 독")
        .Cell(1, 2, 1).Paragraph(2, "고린도후서 1:8-11").Paragraph(2, "(신약 286면)")
        .Cell(1, 2, 2).Paragraph(2, "\u000b汢瑢\0\0\0\0\u000b")
        .Table(3, 1, 2)
        .Cell(3, 0, 0).Paragraph(4, "헌금")
        .Cell(3, 0, 1).Paragraph(4, "홍길동")
        .Paragraph(0, "주일 찬송: 621 309 321");

    private static HwpDocument ReadBytes(TempFolder folder, byte[] bytes, string[]? tablesContaining = null, string name = "a.hwp")
    {
        string path = folder.File(name);
        File.WriteAllBytes(path, bytes);
        return HwpReader.Read(path, tablesContaining, wholeDocument: tablesContaining is null);
    }

    // The section is written in the given encoding (UTF-8 without a byte order mark when none), after the given prolog.
    private static string Hwpx(TempFolder folder, string body, string name = "a.hwpx", Encoding? encoding = null, string prolog = "")
    {
        string path = folder.File(name);
        using var zip = ZipFile.Open(path, ZipArchiveMode.Create);
        using (var writer = new StreamWriter(zip.CreateEntry("mimetype").Open())) writer.Write("application/hwp+zip");
        using (var writer = new StreamWriter(zip.CreateEntry("Contents/section0.xml").Open(), encoding ?? new UTF8Encoding(false)))
            writer.Write($"""{prolog}<hs:sec xmlns:hs="http://www.hancom.co.kr/hwpml/2011/section" xmlns:hp="http://www.hancom.co.kr/hwpml/2011/paragraph">{body}</hs:sec>""");
        return path;
    }

    // The section's bytes are parsed as XML, so its byte order mark and declaration choose the encoding.
    [Fact]
    public void AnHwpxSectionWithAByteOrderMarkOrInUtf16IsRead()
    {
        using var folder = new TempFolder();
        string body = """<hp:p><hp:run><hp:t>찬 송 </hp:t></hp:run><hp:run><hp:t>268장</hp:t></hp:run></hp:p>""";
        string withMark = Hwpx(folder, body, "bom.hwpx", new UTF8Encoding(true), """<?xml version="1.0" encoding="UTF-8" standalone="yes" ?>""");
        string utf16 = Hwpx(folder, body, "utf16.hwpx", Encoding.Unicode, """<?xml version="1.0" encoding="UTF-16" standalone="yes" ?>""");
        Assert.Equal("찬 송 268장", HwpReader.Read(withMark, null, true).Blocks.Single().Paragraph);
        Assert.Equal("찬 송 268장", HwpReader.Read(utf16, null, true).Blocks.Single().Paragraph);
    }

    [Fact]
    public void AnHwpxSectionWithADocumentTypeIsRefused()
    {
        using var folder = new TempFolder();
        string path = Hwpx(folder, "<hp:p><hp:run><hp:t>&x;</hp:t></hp:run></hp:p>", prolog: """<!DOCTYPE hs:sec [<!ENTITY x "text">]>""");
        Assert.Contains("damaged", Assert.Throws<InvalidDataException>(() => HwpReader.Read(path, null, true)).Message);
    }

    private static string HwpxCell(int row, int column, string paragraphs) =>
        $"""<hp:tc><hp:subList>{paragraphs}</hp:subList><hp:cellAddr colAddr="{column}" rowAddr="{row}"/><hp:cellSpan colSpan="1" rowSpan="1"/></hp:tc>""";

    [Theory]
    [InlineData(1u)]
    [InlineData(0u)]
    public void ParagraphsTablesAndCellsComeInDocumentOrderCompressedOrNot(uint properties)
    {
        using var folder = new TempFolder();
        var document = ReadBytes(folder, Bulletin().Save(properties));

        Assert.Equal(["산소망교회 주보", null, null, "주일 찬송: 621 309 321"], document.Blocks.Select(b => b.Paragraph));
        var order = document.Blocks[1].Table!;
        Assert.Equal((3, 3, 0, null), (order.Rows, order.Columns, order.Index, order.InCell));
        Assert.Equal((0, 0, 1, 3), (order.Cells[0].Row, order.Cells[0].Column, order.Cells[0].RowSpan, order.Cells[0].ColumnSpan));
        Assert.Equal(["예배 순서"], order.Cells[0].Paragraphs);
        Assert.Equal(["365장"], order.Cells.Single(c => c is { Row: 1, Column: 1 }).Paragraphs);
        Assert.Equal(["다 같 이", "일어서서"], order.Cells.Single(c => c is { Row: 1, Column: 2 }).Paragraphs);
        Assert.Equal(["고린도후서 1:8-11", "(신약 286면)"], order.Cells.Single(c => c is { Row: 2, Column: 1 }).Paragraphs);
        // The nested names table is a table of its own; its text is not part of the cell it sits in.
        Assert.Empty(order.Cells.Single(c => c is { Row: 2, Column: 2 }).Paragraphs);
        var names = document.Blocks[2].Table!;
        Assert.Equal(new HwpCellPosition(0, 2, 2), names.InCell);
        Assert.Equal(["홍길동"], names.Cells[1].Paragraphs);
    }

    [Fact]
    public void TablesContainingReturnsOnlyTheTablesWithTheWordAndNoParagraphs()
    {
        using var folder = new TempFolder();
        var document = ReadBytes(folder, Bulletin().Save(), ["성경봉독"]);
        var table = Assert.Single(document.Blocks).Table!;
        Assert.Equal(0, table.Index);
        Assert.DoesNotContain("홍길동", System.Text.Json.JsonSerializer.Serialize(document, ReadTools.Json));
    }

    [Fact]
    public void DeletedTextIsDroppedAndInsertedTextKeptAcrossInlineControls()
    {
        using var folder = new TempFolder();
        // A tab is an inline control of eight code units; the deleted range starts after it.
        var bytes = new SyntheticHwp().Paragraph(0, "봉헌송:\t\0\0\0\0\0\0\t288438321342장", (12, 21, 0x11), (21, 25, 0x10)).Save();
        Assert.Equal("봉헌송: 342장", ReadBytes(folder, bytes).Blocks.Single().Paragraph);
    }

    [Theory]
    [InlineData(3u, "password")]
    [InlineData(5u, "distribution")]
    public void EncryptedAndDistributionFilesAreRefused(uint properties, string reason)
    {
        using var folder = new TempFolder();
        var error = Assert.Throws<InvalidDataException>(() => ReadBytes(folder, Bulletin().Save(properties)));
        Assert.Contains(reason, error.Message);
    }

    [Fact]
    public void AFileThatIsNotHwpIsRefused()
    {
        using var folder = new TempFolder();
        Assert.Contains("not an HWP 5 file", Assert.Throws<InvalidDataException>(() => ReadBytes(folder, Encoding.UTF8.GetBytes("plain text"))).Message);
        Assert.Contains("no HWP file header", Assert.Throws<InvalidDataException>(() => ReadBytes(folder, Bulletin().Save(1, hwpHeader: false))).Message);
    }

    [Fact]
    public void HwpxGivesParagraphsTablesAndDropsDeletions()
    {
        using var folder = new TempFolder();
        string path = folder.File("a.hwpx");
        using (var zip = ZipFile.Open(path, ZipArchiveMode.Create))
        {
            using (var writer = new StreamWriter(zip.CreateEntry("mimetype").Open())) writer.Write("application/hwp+zip");
            using (var writer = new StreamWriter(zip.CreateEntry("Contents/section0.xml").Open()))
                writer.Write("""
                    <hs:sec xmlns:hs="http://www.hancom.co.kr/hwpml/2011/section" xmlns:hp="http://www.hancom.co.kr/hwpml/2011/paragraph">
                      <hp:p><hp:run><hp:t>주보</hp:t></hp:run></hp:p>
                      <hp:p><hp:run><hp:tbl rowCnt="1" colCnt="2">
                        <hp:tr>
                          <hp:tc><hp:subList><hp:p><hp:run><hp:t>찬 송</hp:t></hp:run></hp:p></hp:subList><hp:cellAddr colAddr="0" rowAddr="0"/><hp:cellSpan colSpan="1" rowSpan="1"/></hp:tc>
                          <hp:tc><hp:subList><hp:p><hp:run><hp:t><hp:deleteBegin Id="1"/>284<hp:deleteEnd Id="1"/>365장</hp:t></hp:run></hp:p>
                            <hp:p><hp:run><hp:t>다음</hp:t></hp:run></hp:p></hp:subList><hp:cellAddr colAddr="1" rowAddr="0"/><hp:cellSpan colSpan="1" rowSpan="1"/></hp:tc>
                        </hp:tr>
                      </hp:tbl></hp:run></hp:p>
                    </hs:sec>
                    """);
        }
        var document = HwpReader.Read(path, null, wholeDocument: true);
        Assert.Equal("hwpx", document.Format);
        Assert.Equal("주보", document.Blocks[0].Paragraph);
        var table = document.Blocks[1].Table!;
        Assert.Equal((1, 2), (table.Rows, table.Columns));
        Assert.Equal(["365장", "다음"], table.Cells.Single(c => c.Column == 1).Paragraphs);

        string encrypted = folder.File("b.hwpx");
        using (var zip = ZipFile.Open(encrypted, ZipArchiveMode.Create))
        using (var writer = new StreamWriter(zip.CreateEntry("META-INF/manifest.xml").Open()))
            writer.Write("<manifest><file-entry><encryption-data/></file-entry></manifest>");
        Assert.Contains("password", Assert.Throws<InvalidDataException>(() => HwpReader.Read(encrypted, null, wholeDocument: true)).Message);
    }

    public static TheoryData<string[]?, bool> UnchosenCalls => new()
    {
        { [" "], false }, { [""], false }, { [], false }, { [" ", "\t"], false }, { null, false }, { ["찬 송"], true }, { [], true },
    };

    [Theory]
    [MemberData(nameof(UnchosenCalls))]
    public void ACallThatDoesNotChooseTablesOrTheWholeDocumentIsRefusedBeforeTheFileIsRead(string[]? words, bool wholeDocument)
    {
        using var folder = new TempFolder();
        string path = folder.File("a.hwp");
        File.WriteAllBytes(path, Bulletin().Save());
        Assert.Throws<ArgumentException>(() => HwpReader.Read(path, words, wholeDocument));
        // The tool refuses before it looks at the path: the file named does not even exist.
        var tools = new ReadTools(new DataRoot(folder.Path));
        var refused = Assert.Throws<ModelContextProtocol.McpException>(() => tools.HwpRead(folder.File("없는.hwp"), words, wholeDocument));
        Assert.DoesNotContain("There is no file", refused.Message);
    }

    [Fact]
    public void AWordNextToBlankOnesStillFilters()
    {
        using var folder = new TempFolder();
        var table = Assert.Single(ReadBytes(folder, Bulletin().Save(), [" ", "성경봉독"]).Blocks).Table!;
        Assert.Equal(0, table.Index);
    }

    [Fact]
    public void ATableDeletedUnderChangeTrackingIsLeftOutWithEverythingInIt()
    {
        using var folder = new TempFolder();
        string control = SyntheticHwp.Control(11);
        var bytes = new SyntheticHwp()
            .Paragraph(0, "앞")
            .Paragraph(0, control, (0, 8, 0x11)) // the paragraph holding the table: its control character deleted
            .Table(1, 1, 1)
            .Cell(1, 0, 0).Paragraph(2, "지운 표").Paragraph(2, control)
            .Table(3, 1, 1)
            .Cell(3, 0, 0).Paragraph(4, "지운 표 속의 표")
            .Paragraph(0, control + "남은 글") // a table that is not deleted, in a paragraph that also has text
            .Table(1, 1, 1)
            .Cell(1, 0, 0).Paragraph(2, "남은 표")
            .Paragraph(0, "뒤")
            .Save();
        var document = ReadBytes(folder, bytes);
        Assert.Equal(["앞", "남은 글", null, "뒤"], document.Blocks.Select(b => b.Paragraph));
        var kept = document.Blocks[2].Table!;
        Assert.Equal(["남은 표"], Assert.Single(kept.Cells).Paragraphs);
        Assert.DoesNotContain("지운", System.Text.Json.JsonSerializer.Serialize(document, ReadTools.Json));
    }

    [Fact]
    public void ACaptionIsTheTablesCaptionNotACell()
    {
        using var folder = new TempFolder();
        var bytes = new SyntheticHwp()
            .Paragraph(0, SyntheticHwp.Control(11))
            .Table(1, 1, 2, caption: "표 1. 예배 순서")
            .Cell(1, 0, 0).Paragraph(2, "찬 송")
            .Cell(1, 0, 1).Paragraph(2, "365장")
            .Save();
        var table = Assert.Single(ReadBytes(folder, bytes).Blocks).Table!;
        Assert.Equal(["표 1. 예배 순서"], table.Caption);
        Assert.Equal([(0, 0, "찬 송"), (0, 1, "365장")], table.Cells.Select(c => (c.Row, c.Column, c.Paragraphs.Single())));
        Assert.Single(ReadBytes(folder, bytes, ["예배순서"]).Blocks); // the caption's words find the table
    }

    // Decisions pinned (HWP 5): a hidden comment is not read; a header, a footer, a footnote and an endnote are
    // visible text and come as paragraphs right after the paragraph that holds them, where that paragraph is (outside
    // tables, or in the same cell); a text box's paragraphs go where its anchor paragraph is (see the bulletin test).
    // A hyphen (24) is "-", a non-breaking space (30) and a fixed-width space (31) a space.
    [Fact]
    public void HiddenCommentsAreLeftOutHeadersFootersAndNotesFollowTheirParagraph()
    {
        using var folder = new TempFolder();
        var bytes = new SyntheticHwp()
            .Paragraph(0, SyntheticHwp.Control(16) + "본문 첫 줄").ListControl(1, "head", "머리말")
            .Paragraph(0, "설교" + SyntheticHwp.Control(15) + "제목").ListControl(1, "tcmt", "숨은 설명")
            .Paragraph(0, "182\u001e545\u001f492 1\u00182" + SyntheticHwp.Control(17)).ListControl(1, "fn  ", "각주")
            .Paragraph(0, SyntheticHwp.Control(11))
            .Table(1, 1, 1)
            .Cell(1, 0, 0).Paragraph(2, "칸" + SyntheticHwp.Control(17)).ListControl(3, "en  ", "미주")
            .Save();
        var document = ReadBytes(folder, bytes);
        Assert.Equal(["본문 첫 줄", "머리말", "설교제목", "182 545 492 1-2", "각주", null], document.Blocks.Select(b => b.Paragraph));
        Assert.Equal(["칸", "미주"], document.Blocks[^1].Table!.Cells.Single().Paragraphs);
        Assert.DoesNotContain("숨은", System.Text.Json.JsonSerializer.Serialize(document, ReadTools.Json));
    }

    [Theory]
    [InlineData(1u)]
    [InlineData(0u)]
    public void ASectionThatInflatesBeyond64MbIsRefused(uint properties)
    {
        using var folder = new TempFolder();
        var bytes = new SyntheticHwp().Paragraph(0, "앞").Raw(new byte[(int)DataRoot.InflateLimit + 1]).Save(properties);
        Assert.Contains("64 MB", Assert.Throws<InvalidDataException>(() => ReadBytes(folder, bytes)).Message);
    }

    [Fact]
    public void HwpxKeepsTheSpacesBetweenRunsAndInlineSpaces()
    {
        using var folder = new TempFolder();
        string path = Hwpx(folder, $"""
            <hp:p><hp:run><hp:tbl rowCnt="1" colCnt="1"><hp:tr>{HwpxCell(0, 0,
                """<hp:p><hp:run><hp:t>찬 양/</hp:t></hp:run><hp:run><hp:t> </hp:t></hp:run><hp:run><hp:t>182</hp:t></hp:run><hp:run><hp:t> </hp:t></hp:run><hp:run><hp:t>545</hp:t></hp:run></hp:p>""" +
                """<hp:p><hp:run><hp:t>182<hp:nbSpace/>545<hp:fwSpace/>492</hp:t></hp:run></hp:p>""" +
                """<hp:p><hp:run><hp:t>1<hp:hyphen/>2<hp:tab/>3<hp:lineBreak/>4</hp:t></hp:run></hp:p>""")}</hp:tr></hp:tbl></hp:run></hp:p>
            """);
        var cell = HwpReader.Read(path, ["찬양"], false).Blocks.Single().Table!.Cells.Single();
        Assert.Equal(["찬 양/ 182 545", "182 545 492", "1-2 3\n4"], cell.Paragraphs);
    }

    // HWPX decisions pinned: a table or object that starts inside a deletion is left out; a hidden comment is not read; a
    // caption is the table's; a footnote and a table come after the paragraph that holds them; field marks give nothing;
    // ruby text (dutmal) gives its main text.
    [Fact]
    public void HwpxLeavesOutDeletedTablesAndHiddenCommentsAndKeepsCaptionsApart()
    {
        using var folder = new TempFolder();
        string path = Hwpx(folder, $"""
            <hp:p><hp:run><hp:t>앞<hp:deleteBegin Id="1"/></hp:t><hp:tbl rowCnt="1" colCnt="1"><hp:tr>{HwpxCell(0, 0, "<hp:p><hp:run><hp:t>지운 표</hp:t></hp:run></hp:p>")}</hp:tr></hp:tbl><hp:t><hp:deleteEnd Id="1"/></hp:t></hp:run></hp:p>
            <hp:p><hp:run><hp:ctrl><hp:hiddenComment><hp:subList><hp:p><hp:run><hp:t>숨은 설명</hp:t></hp:run></hp:p></hp:subList></hp:hiddenComment></hp:ctrl><hp:t>설교</hp:t></hp:run></hp:p>
            <hp:p><hp:run><hp:ctrl><hp:fieldBegin type="HYPERLINK"/></hp:ctrl><hp:t>본문</hp:t><hp:ctrl><hp:fieldEnd/></hp:ctrl><hp:ctrl><hp:footNote><hp:subList><hp:p><hp:run><hp:t>각주</hp:t></hp:run></hp:p></hp:subList></hp:footNote></hp:ctrl><hp:dutmal><hp:mainText>본말</hp:mainText><hp:subText>덧말</hp:subText></hp:dutmal></hp:run></hp:p>
            <hp:p><hp:run><hp:tbl rowCnt="1" colCnt="1"><hp:caption><hp:subList><hp:p><hp:run><hp:t>표 1</hp:t></hp:run></hp:p></hp:subList></hp:caption><hp:tr>{HwpxCell(0, 0, "<hp:p><hp:run><hp:t>남은 표</hp:t></hp:run></hp:p>")}</hp:tr></hp:tbl><hp:t>표 앞 글</hp:t></hp:run></hp:p>
            """);
        var document = HwpReader.Read(path, null, true);
        Assert.Equal(["앞", "설교", "본문본말", "각주", "표 앞 글", null], document.Blocks.Select(b => b.Paragraph));
        var table = document.Blocks[^1].Table!;
        Assert.Equal(["표 1"], table.Caption);
        Assert.Equal("남은 표", table.Cells.Single().Paragraphs.Single());
        string json = System.Text.Json.JsonSerializer.Serialize(document, ReadTools.Json);
        Assert.DoesNotContain("지운", json);
        Assert.DoesNotContain("숨은", json);
        Assert.DoesNotContain("덧말", json);
    }

    [Fact]
    public void AnHwpxEntryThatInflatesBeyond64MbIsRefused()
    {
        using var folder = new TempFolder();
        string path = folder.File("big.hwpx");
        using (var zip = ZipFile.Open(path, ZipArchiveMode.Create))
        using (var stream = zip.CreateEntry("Contents/section0.xml").Open())
        {
            stream.Write("<hs:sec xmlns:hs=\"s\"><!--"u8);
            var block = new byte[1024 * 1024];
            Array.Fill(block, (byte)' ');
            for (int i = 0; i < 65; i++) stream.Write(block);
            stream.Write("--></hs:sec>"u8);
        }
        Assert.Contains("64 MB", Assert.Throws<InvalidDataException>(() => HwpReader.Read(path, null, true)).Message);
    }

    private static List<string> Cells(HwpDocument document) =>
        document.Blocks.Where(b => b.Table is not null).SelectMany(b => b.Table!.Cells).SelectMany(c => c.Paragraphs).ToList();

    [RealFilesFact(nameof(Real.JulyBulletin))]
    [Trait("Category", "RealChurchFiles")]
    public void TheJulyBulletinGivesTheVisibleValues()
    {
        var document = HwpReader.Read(Real.JulyBulletin, ["성 경 봉 독"], false);
        var order = Assert.Single(document.Blocks).Table!;
        Assert.Equal((24, 22), (order.Rows, order.Columns));
        var cells = Cells(document);
        foreach (string value in new[] { "365장", "621장", "봉헌송: 342장", "[하나님만 의지하게 하심이라]", "고린도후서 1:8-11", "(신약 286면)" })
            Assert.Contains(value, cells);
        // What the tracked deletions hide stays out.
        Assert.DoesNotContain(cells, c => c.Contains("284405197545") || c.Contains("288438321342"));
    }

    [RealFilesFact(nameof(Real.DecemberBulletin))]
    [Trait("Category", "RealChurchFiles")]
    public void TheDecemberBulletinGivesTheVisibleValues()
    {
        var cells = Cells(HwpReader.Read(Real.DecemberBulletin, ["성 경 봉 독", "성 경/", "성경 /"], false));
        foreach (string value in new[] { "621장", "309장", "봉헌송: 321장", "시편 2:1-12", "(구약 805면)", "[그의 아들에게 입맞추라]",
                     "2부 할렐루야 3부 시온찬양대", "찬 양/ 182 545 492", "성 경/ 빌3:10-16(신, 321면)", "『한 걸음씩 끝까지』",
                     "성경 / 사무엘상 25:23-35", "설교 / 누가 내 삶의 주인인가?" })
            Assert.Contains(value, cells);
        Assert.Contains(cells, c => c.Contains("『하나님의 부르심』"));
    }

    [RealFilesFact(nameof(Real.DecemberBulletin))]
    [Trait("Category", "RealChurchFiles")]
    public void TheDecemberNewsTableHasItsThreeColumns()
    {
        var news = HwpReader.Read(Real.DecemberBulletin, ["▣예배"], false).Blocks.Select(b => b.Table!).Single(t => t is { Rows: 27, Columns: 3 });
        Assert.Contains(news.Cells, c => c.Column == 0 && c.Paragraphs.SequenceEqual(["▣예배"]));
        Assert.Contains(news.Cells, c => c.Column == 1 && c.Paragraphs.SequenceEqual(["대 림 절/"]));
    }

    [RealFilesFact(nameof(Real.Sermon))]
    [Trait("Category", "RealChurchFiles")]
    public void TheSermonFileGivesTitleTableAndHymnLines()
    {
        var document = HwpReader.Read(Real.Sermon, null, wholeDocument: true);
        var paragraphs = document.Blocks.Where(b => b.Paragraph is not null).Select(b => b.Paragraph!).ToList();
        Assert.Contains("성경본문: 시편 2:1-12 (구약, 805면)", paragraphs);
        Assert.Contains("제 목: 그의 아들에게 입맞추라", paragraphs);
        int at = document.Blocks.ToList().FindIndex(b => b.Table is not null);
        var table = document.Blocks[at].Table!;
        Assert.Equal((20, 2), (table.Rows, table.Columns));
        var right = table.Cells.Where(c => c.Column == 1).Select(c => c.Paragraphs.Single()).ToList();
        Assert.Single(right, r => r.StartsWith("▢ "));
        Assert.Equal(3, right.Count(r => r.StartsWith("1. ") || r.StartsWith("2. ") || r.StartsWith("3. ")));
        Assert.DoesNotContain("11", table.Cells.Where(c => c.Column == 0).SelectMany(c => c.Paragraphs));
        // The two hymn lines are paragraphs after the table (the file's last cell holds one paragraph).
        Assert.Equal(["주일 찬송: 621 309 321", "수요 찬송: 182 545 492"], document.Blocks.Skip(at + 1).Select(b => b.Paragraph).Take(2));
    }

    [RealFilesFact(nameof(Real.OldSermon))]
    [Trait("Category", "RealChurchFiles")]
    public void TheOlderSermonFileGivesItsTable()
    {
        var document = HwpReader.Read(Real.OldSermon, null, wholeDocument: true);
        var table = document.Blocks.Select(b => b.Table).OfType<HwpTable>().Single();
        Assert.Equal((18, 2), (table.Rows, table.Columns));
        // In this file the empty "성경본문:" and the title are one paragraph.
        Assert.Contains(document.Blocks, b => b.Paragraph == "성경본문: 제 목: 에베소 교회에 주신 말씀");
        Assert.Contains(table.Cells, c => c.Column == 1 && c.Paragraphs.Single().StartsWith("▢ "));
    }
}
