using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using Axicultus.Core;
using OpenMcdf;

namespace Axicultus.Mcp;

/// <summary>A paragraph outside tables, or a table, in document order.</summary>
public sealed record HwpBlock(string? Paragraph, HwpTable? Table);

/// <summary>Where a table nested in another table's cell sits.</summary>
public sealed record HwpCellPosition(int Table, int Row, int Column);

public sealed class HwpTable(int index, HwpCellPosition? parent)
{
    public int Index { get; } = index;
    public int Rows { get; set; }
    public int Columns { get; set; }
    /// <summary>The cell this table sits in; its text is not part of that cell.</summary>
    public HwpCellPosition? InCell { get; } = parent;
    /// <summary>The table's caption paragraphs (not a cell); null when it has none.</summary>
    public List<string>? Caption { get; set; }
    public List<HwpCell> Cells { get; } = [];
}

public sealed record HwpCell(int Row, int Column, int RowSpan, int ColumnSpan)
{
    public List<string> Paragraphs { get; } = [];
}

public sealed record HwpDocument(string Path, string Format, IReadOnlyList<HwpBlock> Blocks);

/// <summary>
/// The visible text of an HWP 5 (.hwp) or HWPX (.hwpx) file without Hangul (design.md section 2): paragraphs and tables in
/// document order, each table cell with its row, column and spans; text deleted under change tracking is dropped.
/// </summary>
public static partial class HwpReader
{
    private const int ParaHeader = 66, ParaText = 67, ParaCharShape = 68, ParaLineSeg = 69, ParaRangeTag = 70, CtrlHeader = 71, ListHeader = 72, TableTag = 77;
    private const uint TableControl = 't' << 24 | 'b' << 16 | 'l' << 8 | ' ';
    private const uint HiddenComment = 't' << 24 | 'c' << 16 | 'm' << 8 | 't';

    /// <summary>Reads the file. The caller chooses: <paramref name="tablesContaining"/> keeps only the tables that hold one of
    /// the words (white space and case ignored) and drops every paragraph outside tables; <paramref name="wholeDocument"/>
    /// returns everything. Neither, both, or only blank words is refused before the file is opened.</summary>
    public static HwpDocument Read(string path, IReadOnlyCollection<string>? tablesContaining, bool wholeDocument)
    {
        string[]? words = Words(tablesContaining, wholeDocument);
        byte[] bytes = DataRoot.ReadShared(path);
        bool hwpx = Path.GetExtension(path).Equals(".hwpx", StringComparison.OrdinalIgnoreCase);
        var builder = new Builder();
        if (hwpx) ReadHwpx(bytes, builder); else ReadHwp(bytes, builder);

        foreach (var table in builder.Blocks.Select(b => b.Table).OfType<HwpTable>().Where(t => t.Caption is { Count: 0 })) table.Caption = null;
        bool Holds(string paragraph) => words!.Any(w => UnifiedSearch.Key(paragraph).Contains(w, StringComparison.Ordinal));
        var blocks = words is null
            ? builder.Blocks
            : builder.Blocks.Where(b => b.Table is { } t && (t.Cells.Any(c => c.Paragraphs.Any(Holds)) || t.Caption?.Any(Holds) == true)).ToList();
        return new HwpDocument(path, hwpx ? "hwpx" : "hwp", blocks);
    }

    /// <summary>The words to filter tables by (null: the whole document), or ArgumentException when the call did not choose.</summary>
    public static string[]? Words(IReadOnlyCollection<string>? tablesContaining, bool wholeDocument)
    {
        if (wholeDocument)
            return tablesContaining is null ? null : throw new ArgumentException("Give tablesContaining or wholeDocument: true, not both.");
        var words = tablesContaining?.Select(w => UnifiedSearch.Key(w)).Where(w => w.Length > 0).Distinct().ToArray() ?? [];
        return words.Length > 0 ? words : throw new ArgumentException(
            "Choose what to read: tablesContaining with at least one word that is not blank (a bulletin is read only this way: " +
            "its other tables hold people's names), or wholeDocument: true for a file without such tables.");
    }

    private sealed class Builder
    {
        public List<HwpBlock> Blocks { get; } = [];
        private int tables;

        public HwpTable StartTable(HwpTable? parentTable, HwpCell? parentCell)
        {
            var table = new HwpTable(tables++, parentTable is null || parentCell is null ? null : new(parentTable.Index, parentCell.Row, parentCell.Column));
            Blocks.Add(new(null, table));
            return table;
        }

        /// <summary>Adds a paragraph to a cell's or caption's paragraphs, or with no target as a paragraph outside tables.</summary>
        public void AddParagraph(List<string>? target, string text)
        {
            // Runs of white space become one space; a line break inside the paragraph stays a "\n".
            text = string.Join('\n', text.Split('\n').Select(line => string.Join(' ', line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)))).Trim('\n');
            if (text.Length == 0) return;
            if (target is null) Blocks.Add(new(text, null)); else target.Add(text);
        }
    }

    private static void ReadHwp(byte[] bytes, Builder builder)
    {
        RootStorage root;
        try { root = RootStorage.Open(new MemoryStream(bytes, writable: false)); }
        catch (Exception ex) when (ex is not OutOfMemoryException) { throw new InvalidDataException("This is not an HWP 5 file (not an OLE compound document).", ex); }
        using (root)
        {
            byte[] header = root.TryOpenStream("FileHeader", out var headerStream) ? ReadAll(headerStream, "FileHeader") : [];
            if (header.Length < 40 || Encoding.ASCII.GetString(header, 0, 17) != "HWP Document File")
                throw new InvalidDataException("This is not an HWP 5 file (no HWP file header).");
            uint properties = BitConverter.ToUInt32(header, 36);
            if ((properties & 2) != 0) throw new InvalidDataException("The HWP file is password-protected; it cannot be read without Hangul.");
            if ((properties & 4) != 0) throw new InvalidDataException("The HWP file is a distribution document (배포용 문서); its text is encrypted.");
            if (!root.TryOpenStorage("BodyText", out var body)) throw new InvalidDataException("The HWP file has no BodyText.");
            for (int s = 0; body.TryOpenStream("Section" + s, out var section); s++)
            {
                byte[] data;
                using (section)
                {
                    if ((properties & 1) == 0) data = DataRoot.ReadCapped(section, $"BodyText/Section{s}");
                    else
                    {
                        using var inflate = new DeflateStream(section, CompressionMode.Decompress, leaveOpen: true);
                        data = DataRoot.ReadCapped(inflate, $"BodyText/Section{s}");
                    }
                }
                ReadSection(data, builder);
            }
        }
    }

    private static byte[] ReadAll(CfbStream stream, string name)
    {
        using (stream) return DataRoot.ReadCapped(stream, name);
    }

    // One open table, cell or caption. A table (Target null) holds what follows at levels above its control's; its
    // caption and cells are the LIST_HEADERs one level below, the caption before the TABLE record, the cells after it.
    private sealed class OpenItem(int level, HwpTable table, HwpCell? cell, List<string>? target)
    {
        public int Level { get; } = level;
        public HwpTable Table { get; } = table;
        public HwpCell? Cell { get; } = cell;
        public List<string>? Target { get; } = target;
        public bool Laid { get; set; }
    }

    private static void ReadSection(byte[] data, Builder builder)
    {
        var records = new List<(int Tag, int Level, int Start, int Size)>();
        for (int pos = 0; pos + 4 <= data.Length;)
        {
            uint head = BitConverter.ToUInt32(data, pos);
            pos += 4;
            int size = (int)(head >> 20);
            if (size == 0xFFF)
            {
                if (pos + 4 > data.Length) break;
                size = BitConverter.ToInt32(data, pos);
                pos += 4;
            }
            if (size < 0 || size > data.Length - pos) throw new InvalidDataException("The HWP section is damaged (a record runs past its end).");
            records.Add(((int)(head & 0x3FF), (int)((head >> 10) & 0x3FF), pos, size));
            pos += size;
        }

        // Open tables, cells and captions; the extended controls (a table, a text box, a header, a hidden comment…) of the
        // last paragraph text at each level, in order, each with whether change tracking deleted its control character;
        // the level under which a deleted control or a hidden comment is skipped whole.
        var open = new List<OpenItem>();
        var controls = new Dictionary<int, Queue<bool>>();
        int? skip = null;
        for (int i = 0; i < records.Count; i++)
        {
            var (tag, level, start, size) = records[i];
            if (skip is int skipped)
            {
                if (level > skipped) continue;
                skip = null;
            }
            while (open.Count > 0)
            {
                var top = open[^1];
                bool ends = top.Target is null ? level <= top.Level : level < top.Level || (level == top.Level && tag is ListHeader or TableTag);
                if (!ends) break;
                open.RemoveAt(open.Count - 1);
            }
            var current = open.Count > 0 ? open[^1] : null;
            var record = data.AsSpan(start, size);
            switch (tag)
            {
                case ParaHeader:
                    controls.Remove(level + 1);
                    break;
                case CtrlHeader:
                    // The n-th extended control character of the paragraph text at this level is the n-th CTRL_HEADER.
                    bool deleted = controls.TryGetValue(level, out var queue) && queue.TryDequeue(out bool wasDeleted) && wasDeleted;
                    uint id = size >= 4 ? BitConverter.ToUInt32(record) : 0;
                    if (deleted || id == HiddenComment) skip = level;
                    else if (id == TableControl) open.Add(new(level, builder.StartTable(current?.Table, current?.Cell), null, null));
                    break;
                case TableTag when current is { Target: null } && level == current.Level + 1 && size >= 8:
                    current.Table.Rows = BitConverter.ToUInt16(record[4..]);
                    current.Table.Columns = BitConverter.ToUInt16(record[6..]);
                    current.Laid = true;
                    break;
                case ListHeader when current is { Target: null, Laid: false } && level == current.Level + 1:
                    open.Add(new(level, current.Table, null, current.Table.Caption ??= []));
                    break;
                case ListHeader when current is { Target: null, Laid: true } && level == current.Level + 1 && size >= 16:
                    var cell = new HwpCell(BitConverter.ToUInt16(record[10..]), BitConverter.ToUInt16(record[8..]),
                        BitConverter.ToUInt16(record[14..]), BitConverter.ToUInt16(record[12..]));
                    current.Table.Cells.Add(cell);
                    open.Add(new(level, current.Table, cell, cell.Paragraphs));
                    break;
                case ParaText:
                    var (text, controlDeleted) = ParagraphText(data, records, i);
                    controls[level] = new Queue<bool>(controlDeleted);
                    builder.AddParagraph(current?.Target, text);
                    break;
            }
        }
    }

    // Control characters with a CTRL_HEADER of their own (HWP 5.0 spec, table 6): section/column definition, field start,
    // drawing object or table, hidden comment, header/footer, footnote/endnote, auto number, page control, bookmark, ruby text (dutmal).
    private static bool IsExtended(char ch) => ch is (char)1 or (char)2 or (char)3 or (char)11 or (char)12 or (char)14 or (char)15
        or (char)16 or (char)17 or (char)18 or (char)21 or (char)22 or (char)23;

    // UTF-16LE; char 0, 10, 13 and 24-31 take one code unit, the other controls below 32 take eight. A PARA_RANGE_TAG
    // (after the text, with the char shapes and line segments) whose tag's top byte is 0x11 marks deleted text.
    // Visible characters: text, line break (10) as "\n", tab (9), non-breaking space (30) and fixed-width space (31) as a
    // space, hyphen (24) as "-".
    private static (string Text, List<bool> ControlDeleted) ParagraphText(byte[] data, List<(int Tag, int Level, int Start, int Size)> records, int index)
    {
        var (_, level, start, size) = records[index];
        int length = size / 2;
        var deleted = new bool[length];
        for (int k = index + 1; k < records.Count && records[k].Level == level && records[k].Tag is ParaCharShape or ParaLineSeg or ParaRangeTag; k++)
        {
            if (records[k].Tag != ParaRangeTag) continue;
            for (int p = records[k].Start; p + 12 <= records[k].Start + records[k].Size; p += 12)
                if (data[p + 11] == 0x11)
                    for (int c = Math.Max(BitConverter.ToInt32(data, p), 0), end = Math.Min(BitConverter.ToInt32(data, p + 4), length); c < end; c++)
                        deleted[c] = true;
        }
        var text = new StringBuilder();
        var controls = new List<bool>();
        for (int c = 0; c < length; c++)
        {
            char ch = (char)BitConverter.ToUInt16(data, start + c * 2);
            if (!deleted[c])
            {
                if (ch >= 32) text.Append(ch);
                else if (ch == '\n') text.Append('\n');
                else if (ch is '\t' or (char)30 or (char)31) text.Append(' ');
                else if (ch == (char)24) text.Append('-');
            }
            if (ch < 32 && ch is not ((char)0 or '\n' or '\r' or >= (char)24))
            {
                if (IsExtended(ch)) controls.Add(deleted[c]);
                c += 7;
            }
        }
        return (text.ToString(), controls);
    }

    [GeneratedRegex(@"^Contents/section(\d+)\.xml$", RegexOptions.IgnoreCase)]
    private static partial Regex SectionEntry();

    // shortcut: checked only against synthesized files (no real .hwpx bulletin yet, design.md section 2); deletions are
    // read from deleteBegin/deleteEnd marks wherever they sit. Check against a real file when one arrives.
    private static void ReadHwpx(byte[] bytes, Builder builder)
    {
        ZipArchive zip;
        try { zip = new ZipArchive(new MemoryStream(bytes, writable: false), ZipArchiveMode.Read); }
        catch (InvalidDataException ex) { throw new InvalidDataException("This is not an HWPX file (not a zip package).", ex); }
        using (zip)
        {
            if (zip.GetEntry("META-INF/manifest.xml") is { } manifest && ReadEntry(manifest).Descendants().Any(e => e.Name.LocalName == "encryption-data"))
                throw new InvalidDataException("The HWPX file is password-protected; it cannot be read without Hangul.");
            var sections = zip.Entries.Select(e => (Entry: e, Match: SectionEntry().Match(e.FullName))).Where(e => e.Match.Success)
                .OrderBy(e => int.TryParse(e.Match.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out int n) ? n : int.MaxValue)
                .Select(e => e.Entry).ToList();
            if (sections.Count == 0) throw new InvalidDataException("This is not an HWPX file (no Contents/section0.xml).");
            var walker = new HwpxWalker(builder);
            foreach (var section in sections)
            {
                walker.Walk(ReadEntry(section), null, null, null);
            }
        }
    }

    // Parsed from its bytes, so the XML declaration and a byte order mark choose the encoding (UTF-8, UTF-16, or a code
    // page). White space is kept: a run that holds only a space is a space between words ("182", " ", "545"). No DTD and
    // no external resource is read.
    private static XElement ReadEntry(ZipArchiveEntry entry)
    {
        byte[] bytes;
        using (var stream = entry.Open()) bytes = DataRoot.ReadCapped(stream, entry.FullName);
        DataRoot.RefuseDeep(bytes, $"The HWPX part {entry.FullName}"); // (the walker below calls itself for each level)
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null };
        try
        {
            using var reader = XmlReader.Create(new MemoryStream(bytes, writable: false), settings);
            return XElement.Load(reader, LoadOptions.PreserveWhitespace);
        }
        catch (XmlException ex) { throw new InvalidDataException($"The HWPX part {entry.FullName} is damaged.", ex); }
    }

    private static int? Int(XElement? element, string name) =>
        int.TryParse((string?)element?.Attribute(name), NumberStyles.None, CultureInfo.InvariantCulture, out int value) ? value : null;

    /// <summary>
    /// The paragraphs of an HWPX section (OWPML). Inline elements of a run: text (hp:t) as written, white space included;
    /// tab, nbSpace (non-breaking space) and fwSpace (fixed-width space) give a space, hyphen a "-", lineBreak a "\n"; dutmal gives its main
    /// text and compose its composed text; field begin/end, bookmarks, auto and page numbers, marks, insert marks and
    /// equations give nothing. Text between deleteBegin and deleteEnd is dropped, and so is a table or object that starts
    /// there. A hidden comment (hiddenComment) is not read. Objects with paragraphs of their own (tables, text boxes,
    /// header, footer, footnote, endnote) are read after the paragraph that holds them, as in HWP 5.
    /// </summary>
    private sealed class HwpxWalker(Builder builder)
    {
        private bool deleting;

        public void Walk(XElement element, HwpTable? table, HwpCell? cell, List<string>? target)
        {
            switch (element.Name.LocalName)
            {
                case "tbl":
                    var nested = builder.StartTable(table, cell);
                    nested.Rows = Int(element, "rowCnt") ?? 0;
                    nested.Columns = Int(element, "colCnt") ?? 0;
                    foreach (var child in element.Elements())
                        if (child.Name.LocalName == "caption") Walk(child, nested, null, nested.Caption ??= []);
                        else Walk(child, nested, null, null);
                    return;
                case "tc" when table is not null:
                    var address = element.Elements().FirstOrDefault(e => e.Name.LocalName == "cellAddr");
                    var span = element.Elements().FirstOrDefault(e => e.Name.LocalName == "cellSpan");
                    var newCell = new HwpCell(Int(address, "rowAddr") ?? 0, Int(address, "colAddr") ?? 0, Int(span, "rowSpan") ?? 1, Int(span, "colSpan") ?? 1);
                    table.Cells.Add(newCell);
                    foreach (var child in element.Elements()) Walk(child, table, newCell, newCell.Paragraphs);
                    return;
                case "p":
                    var text = new StringBuilder();
                    var objects = new List<XElement>();
                    Collect(element, text, objects);
                    builder.AddParagraph(target, text.ToString());
                    // An object was taken only outside a deletion; a deletion that runs on past it does not reach into it.
                    bool after = deleting;
                    deleting = false;
                    foreach (var inner in objects) Walk(inner, table, cell, target);
                    deleting = after;
                    return;
                case "hiddenComment":
                    return;
                default:
                    foreach (var child in element.Elements()) Walk(child, table, cell, target);
                    return;
            }
        }

        private void Collect(XElement element, StringBuilder text, List<XElement> objects)
        {
            foreach (var node in element.Nodes())
            {
                if (node is XText run)
                {
                    if (!deleting && run.Parent?.Name.LocalName == "t") text.Append(run.Value);
                    continue;
                }
                if (node is not XElement child) continue;
                switch (child.Name.LocalName)
                {
                    case "deleteBegin": deleting = true; break;
                    case "deleteEnd": deleting = false; break;
                    case "tab" or "nbSpace" or "fwSpace": if (!deleting) text.Append(' '); break;
                    case "hyphen": if (!deleting) text.Append('-'); break;
                    case "lineBreak": if (!deleting) text.Append('\n'); break;
                    case "hiddenComment": break;
                    case "dutmal": if (!deleting) text.Append(child.Elements().FirstOrDefault(e => e.Name.LocalName == "mainText")?.Value); break;
                    case "compose": if (!deleting) text.Append((string?)child.Attribute("composeText")); break;
                    case "script": break;
                    case "tbl": if (!deleting) objects.Add(child); break;
                    case "run" or "t" or "ctrl": Collect(child, text, objects); break;
                    default:
                        // An object with paragraphs of its own (text box, header, footnote…) is read after this paragraph.
                        if (child.Descendants().Any(d => d.Name.LocalName == "p")) { if (!deleting) objects.Add(child); }
                        else Collect(child, text, objects);
                        break;
                }
            }
        }
    }
}
