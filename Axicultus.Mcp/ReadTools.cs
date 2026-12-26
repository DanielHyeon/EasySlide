using System.Buffers;
using System.Buffers.Binary;
using System.ComponentModel;
using System.Text;
using System.Text.Json;
using Axicultus.Module;
using Axicultus.Wpf.Media;
using ModelContextProtocol;
using ModelContextProtocol.Server;

namespace Axicultus.Mcp;

/// <summary>Recipe: "own" when the list has a recipe file of its own, else "general".</summary>
public sealed record ServiceListSummary(string Name, int? Rows, DateTime Modified, string Recipe, string? Error);

/// <summary>One row: Kind is powerpoint, text, bible, song, media, info, word or unknown; Path the file of a file row and
/// Exists whether it is there; AlsoIn the other lists that hold a text row's file; Volume, Repeat and Mute a media row's
/// own options and OtherMedia the names of its other ones that are not as the list's (balance, monitor, widescreen), null where it has none; ItemId as the list stores it (for a Bible row, "B" + the passage selection).</summary>
public sealed record ServiceListRow(int Index, string Kind, string Title, string ItemId, string Folder, string? Path, bool? Exists, int? SongId, string? Text,
    IReadOnlyList<string>? AlsoIn, int? Volume, bool? Repeat, bool? Mute, IReadOnlyList<string>? OtherMedia);

/// <summary>Stamp: give it back unchanged to the saving tool, which refuses when the file changed since. NotCompared: the
/// lists that could not be read, so AlsoIn does not know them; null when all were.</summary>
public sealed record ServiceListView(string Name, string Path, string Stamp, IReadOnlyList<ServiceListRow> Rows, IReadOnlyList<string>? NotCompared, OtherAppList OtherApp);

/// <summary>The other app's list of the same name (a132): Stamp goes back as otherStamp. OnlyInThisList and OnlyInOtherApp: the
/// rows the two lists do not have in common by itemId, title, folder and the text a typed notice carries, each with its index in its own list (a row at another
/// place is on both sides); empty when the rows are the same. A row's format is not compared: each app keeps its own. MediaDiffers: but the
/// media rows both have whose volume, repeat or mute differ, null when none. Reason: why there is no list to compare, the others are null then.</summary>
public sealed record OtherAppList(string App, string? Path, string? Stamp, IReadOnlyList<ServiceListRow>? OnlyInThisList, IReadOnlyList<ServiceListRow>? OnlyInOtherApp, string? Reason,
    IReadOnlyList<MediaRowDifference>? MediaDiffers = null);

/// <summary>DamagedBytes and Note: only for text with bytes that are no letter in its encoding (each run of them reads as U+FFFD in Text).</summary>
public sealed record TextFile(string Path, string Encoding, string Text, int? DamagedBytes = null, string? Note = null);

/// <summary>Markdown is for the agent to follow; Settings is the server's part (files it may change, words of the tables
/// to read), as written. General: the text is the general recipe, because the list has none of its own (else null).</summary>
public sealed record Recipe(string Name, string? Markdown, JsonElement? Settings, IReadOnlyList<string> Missing, bool? General = null, string? Note = null);

/// <summary>The reading tools (package 1). None of them writes anything.</summary>
[McpServerToolType]
public sealed class ReadTools(DataRoot root)
{
    /// <summary>How results are written for the agent: Korean as it is (not \uXXXX), no null fields.</summary>
    public static readonly JsonSerializerOptions Json = new(McpJsonUtilities.DefaultOptions)
    {
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.Create(System.Text.Unicode.UnicodeRanges.All),
        DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull
    };

    [McpServerTool(Name = "hwp_read", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("Reads the visible text of a Hangul .hwp (HWP 5) or .hwpx file without Hangul: paragraphs and tables in document order. " +
                 "Each table cell has its row, column, spans and its paragraphs; a table inside a cell is a table of its own (InCell) and " +
                 "its text is not part of that cell; a caption is the table's Caption, not a cell. Text, tables and objects deleted under " +
                 "change tracking and hidden comments are left out. Choose one: tablesContaining (only the tables that hold one of the " +
                 "words, spaces and case ignored, and no paragraph outside tables) or wholeDocument: true. A bulletin is read with " +
                 "tablesContaining only, because its other tables hold people's names. Password-protected and distribution files are refused.")]
    public HwpDocument HwpRead(
        [Description("Full path of the .hwp or .hwpx file, on a drive of this PC.")] string path,
        [Description("Return only the tables that contain one of these words (at least one word that is not blank).")] string[]? tablesContaining = null,
        [Description("Return every paragraph and table; only for a file without tables of people's names (not a bulletin).")] bool wholeDocument = false) =>
        Answer($"'{path}'", () =>
        {
            HwpReader.Words(tablesContaining, wholeDocument);
            DataRoot.CheckFile(path, ".hwp", ".hwpx");
            return HwpReader.Read(path, tablesContaining, wholeDocument);
        });

    /// <summary>Runs a tool: whatever goes wrong reaches the agent as an McpException with the reason, not the SDK's
    /// generic "an error occurred". Only a file or database error says something cannot be read; anything else is named
    /// as an unexpected error, so a fault of the server is not blamed on the church's files.</summary>
    /// <para>A file in a server folder (a download in quarantine, a drawn score: <paramref name="file"/>) came from the
    /// internet or a tool, so a reader's message, which may quote its part names or values, is not passed on: the answer
    /// says what kind of problem it is, and the message goes to <paramref name="log"/> (the server's error output when none).</para>
    internal static T Answer<T>(string what, Func<T> work, string failure = "cannot be read", string? file = null, Action<string>? log = null)
    {
        try { return work(); }
        catch (McpException) { throw; }
        catch (OutOfMemoryException ex)
        {
            throw new McpException($"{what} {failure}: it is too large for the memory of this PC now. Close other programs and call again; for a very large deck use PowerPoint.", ex);
        }
        catch (Exception ex) when (ex is not (OutOfMemoryException or OperationCanceledException) && file is not null
                                   && DataRoot.LocalPathProblem(file) is null && JobStore.InServerFolder(file))
        {
            string detail = $"{ex.GetType().Name}: {ex.Message}";
            if (log is not null) log(detail);
            else Console.Error.WriteLine($"Axicultus.Mcp: {what}: {detail}");
            throw new McpException($"{what} {failure}: {Kind(ex)}");
        }
        catch (ArgumentException ex) { throw new McpException(ex.Message, ex); }
        catch (System.Data.SQLite.SQLiteException ex) { throw new McpException($"{what}: a database cannot be read: {ex.Message}", ex); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or FormatException
            or JsonException or System.Xml.XmlException or DocumentFormat.OpenXml.Packaging.OpenXmlPackageException)
        { throw new McpException($"{what} {failure}: {ex.Message}", ex); }
        catch (Exception ex) when (ex is not (OutOfMemoryException or OperationCanceledException))
        { throw new McpException($"{what}: unexpected error in the server ({ex.GetType().Name}): {ex.Message}", ex); }
    }

    // The server's own sentence for a problem of a file it does not pass text from.
    private static string Kind(Exception ex) => ex switch
    {
        UnauthorizedAccessException or IOException =>"the file cannot be opened now (open in another program without sharing, or no access).",
        InvalidDataException => "it is not a readable .pptx package (damaged, or a part inflates too far).",
        System.Xml.XmlException => "one of its XML parts is not well-formed XML or declares a DTD.",
        _ => $"the Open XML reader cannot read it (a part name, content type or relationship is malformed; {ex.GetType().Name})."
    };

    [McpServerTool(Name = "service_lists", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("The service lists (worship orders) in the working folder this server serves (one app's; the server's instructions " +
                 "name it): name, number of rows, last change, and recipe: own (the list has a recipe file of its own; to save it needs its .json) or general (it has none: " +
                 "recipe_get gives the general one).")]
    public IReadOnlyList<ServiceListSummary> ServiceLists() => Answer(root.ListsFolder, () =>
    {
        if (!Directory.Exists(root.ListsFolder)) throw new McpException($"There is no list folder {root.ListsFolder}.");
        return Directory.EnumerateFiles(root.ListsFolder, "*.json").Order(StringComparer.Ordinal).Select(path =>
        {
            var modified = File.GetLastWriteTime(path);
            string name = Path.GetFileNameWithoutExtension(path), recipe = HasOwnRecipe(name) ? "own" : "general";
            try { return new ServiceListSummary(name, ReadList(path).Document.Items.Count, modified, recipe, null); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) { return new ServiceListSummary(name, null, modified, recipe, ex.Message); }
        }).ToList();
    });

    [McpServerTool(Name = "service_list_get", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("The rows of one service list, by name as service_lists gives it: index, kind (powerpoint, text, bible, song…), title, " +
                 "file path and whether the file exists, or the Bible or song reference; and the list's stamp. alsoIn names the other lists " +
                 "that hold a text row's file: changing it changes those services too (only this app's lists are looked at; notCompared names " +
                 "those that cannot be read). A media row's volume, repeat and mute are its own options, and otherMedia names what else it has " +
                 "that is not as the list's: a new row in its place would lose them. otherApp is the same list in the other app (Axicultuss and Axicultus " +
                 "each keep their own): its stamp, which service_list_save needs as otherStamp, and the rows that differ, onlyInThisList and onlyInOtherApp " +
                 "(a row on both sides is at another place, or is a typed notice with other words; a row's own format is not compared), and mediaDiffers, the media rows both have whose " +
                 "volume, repeat or mute differ; or the reason there is none. Saving replaces the other app's rows too: show " +
                 "the operator the rows that differ in the before/after table, above all those only in the other app, which would go.")]
    public ServiceListView ServiceListGet([Description("The list name, e.g. 01.주일예배.")] string name) => Answer($"The list '{name}'", () =>
    {
        string path = Path.Combine(root.ListsFolder, DataRoot.CheckName(name) + ".json");
        if (!File.Exists(path)) throw new McpException($"There is no list '{name}' ({path}). service_lists gives the names.");
        ServiceListDocument document;
        string stamp;
        try { (document, stamp) = ReadList(path); }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException) { throw new McpException($"The list '{name}' cannot be read: {ex.Message}"); }
        var (others, unread) = TextFilesOfOtherLists(path);
        return new ServiceListView(name, path, stamp, Rows(root, document, others), unread.Count > 0 ? unread : null, InOtherApp(name, document));
    });

    private OtherAppList InOtherApp(string name, ServiceListDocument document)
    {
        var other = ListSaver.FindOther(root, name);
        if (other.Document is null) return new(other.App, other.Path, null, null, null, other.Reason);
        var (here, there) = Differences(document.Items, other.Document.Items);
        return new(other.App, other.Path, ServiceListDocument.Stamp(other.Bytes!), [.. Rows(root, document, []).Where(r => here.Contains(r.Index))],
            [.. Rows(other.Root!, other.Document, []).Where(r => there.Contains(r.Index))], null, ListSaver.MediaDifferences(root, document, other.Root!, other.Document));
    }

    // The rows outside the longest run of rows both lists have in the same order.
    private static (HashSet<int> Here, HashSet<int> There) Differences(IReadOnlyList<ServiceListEntry> a, IReadOnlyList<ServiceListEntry> b)
    {
        var common = new int[a.Count + 1, b.Count + 1];
        for (int i = a.Count - 1; i >= 0; i--)
            for (int j = b.Count - 1; j >= 0; j--)
                common[i, j] = ListSaver.SameItem(a[i], b[j]) ? common[i + 1, j + 1] + 1 : Math.Max(common[i + 1, j], common[i, j + 1]);
        HashSet<int> here = [.. Enumerable.Range(0, a.Count)], there = [.. Enumerable.Range(0, b.Count)];
        for (int i = 0, j = 0; i < a.Count && j < b.Count;)
        {
            if (ListSaver.SameItem(a[i], b[j])) { here.Remove(i++); there.Remove(j++); }
            else if (common[i + 1, j] >= common[i, j + 1]) i++;
            else j++;
        }
        return (here, there);
    }

    private static List<ServiceListRow> Rows(DataRoot root, ServiceListDocument document, List<(string Name, HashSet<string> Files)> others)
    {
        var listMedia = ItemMediaOptions.Read(document.FormatData);
        return document.Items.Select((item, i) =>
        {
            var reference = LegacyListReference.Parse(item.ItemId, item.Title);
            string kind = reference.Kind switch
            {
                LegacyListItemKind.PowerPoint => "powerpoint", LegacyListItemKind.TextFile => "text", LegacyListItemKind.BiblePassage => "bible",
                LegacyListItemKind.DatabaseSong => "song", LegacyListItemKind.Media => "media", LegacyListItemKind.InfoScreen => "info",
                LegacyListItemKind.WordDocument => "word", _ => "unknown"
            };
            string? file = string.IsNullOrWhiteSpace(reference.ContentPath) ? null : reference.ContentPath;
            // A row's file on a network path is not looked at (that would open a connection); Exists stays unknown.
            bool? exists = file is null || DataRoot.LocalPathProblem(file) is not null ? null : File.Exists(file);
            var alsoIn = kind == "text" && file is not null ? others.Where(o => o.Files.Contains(Normal(file))).Select(o => o.Name).ToList() : [];
            var media = kind == "media" ? ItemMediaOptions.Read(item.FormatData) : new();
            var other = new List<string>();
            if (media.Balance is int balance && balance != (listMedia.Balance ?? 0)) other.Add("balance");
            if (media.Monitor.Length > 0 && media.Monitor != listMedia.Monitor) other.Add("monitor");
            if (media.Flags is int flags && ((flags ^ ListSaver.ListFlags(root, listMedia)) & 4) != 0) other.Add("widescreen");
            return new ServiceListRow(i, kind, item.Title, item.ItemId, item.Folder, file, exists, reference.SongId, item.Text, alsoIn.Count > 0 ? alsoIn : null,
                media.Volume, media.Flags is int r ? (r & 2) != 0 : null, media.Flags is int m ? (m & 1) != 0 : null, other.Count > 0 ? other : null);
        }).ToList();
    }

    // One spelling of a file's path (a list may hold slashes or ".."); a path that is not local is compared as it is written.
    private static string Normal(string file) => file.Contains('\0') || DataRoot.LocalPathProblem(file) is not null ? file : Path.GetFullPath(file);

    // The files of the text rows of every other list, by list name, and the names of the lists that cannot be read.
    private (List<(string Name, HashSet<string> Files)> Others, List<string> Unread) TextFilesOfOtherLists(string path)
    {
        var others = new List<(string, HashSet<string>)>();
        var unread = new List<string>();
        foreach (string other in Directory.EnumerateFiles(root.ListsFolder, "*.json").Order(StringComparer.Ordinal))
        {
            if (Path.GetFileName(other).Equals(Path.GetFileName(path), StringComparison.OrdinalIgnoreCase)) continue;
            try
            {
                others.Add((Path.GetFileNameWithoutExtension(other), ReadList(other).Document.Items.Select(i => LegacyListReference.Parse(i.ItemId, i.Title))
                    .Where(r => r.Kind == LegacyListItemKind.TextFile && !string.IsNullOrWhiteSpace(r.ContentPath)).Select(r => Normal(r.ContentPath!)).ToHashSet(StringComparer.OrdinalIgnoreCase)));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) { unread.Add(Path.GetFileNameWithoutExtension(other)); }
        }
        return (others, unread);
    }

    private static (ServiceListDocument Document, string Stamp) ReadList(string path)
    {
        byte[] bytes = DataRoot.ReadShared(path);
        return (ParseList(bytes), ServiceListDocument.Stamp(bytes));
    }

    internal static ServiceListDocument ParseList(byte[] bytes)
    {
        using var reader = new StreamReader(new MemoryStream(bytes), Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
        try { return ServiceListDocument.ReadJson(reader.ReadToEnd()); }
        catch (InvalidDataException ex) { throw new JsonException(ex.Message, ex); }
    }

    // The recipe for a list that has none of its own. A list of this very name has its own only with a settings file.
    private const string GeneralRecipe = "일반예배";

    private bool HasOwnRecipe(string name) =>
        name != GeneralRecipe && File.Exists(Path.Combine(root.RecipesFolder, name + ".md")) || File.Exists(Path.Combine(root.RecipesFolder, name + ".json"));

    [McpServerTool(Name = "recipe_get", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("The recipe of a service list (Admin\\Mcp\\recipes\\<name>.md and .json): which bulletin cell goes to which row, text " +
                 "file and slide, and which files may be changed. Follow its .md. A list with neither file gets the general recipe (general: true): it can be read and prepared, but is " +
                 "saved only after the operator approves a .json of its own. For a list with a .json and no .md, recipe_get(\"일반예배\") gives the general text. " +
                 "Note says when the text file is damaged: show it to the operator before you follow the text.")]
    public Recipe RecipeGet([Description("The list name, e.g. 01.주일예배.")] string name) => Answer($"The recipe '{name}'", () =>
    {
        string basePath = Path.Combine(root.RecipesFolder, DataRoot.CheckName(name));
        string markdownPath = basePath + ".md", settingsPath = basePath + ".json";
        var missing = new[] { markdownPath, settingsPath }.Where(p => !File.Exists(p)).Select(p => $"There is no {p}.").ToList();
        if (!HasOwnRecipe(name))
        {
            string general = Path.Combine(root.RecipesFolder, GeneralRecipe + ".md");
            if (name != GeneralRecipe && !File.Exists(Path.Combine(root.ListsFolder, name + ".json")))
                throw new McpException($"There is no recipe for '{name}': neither {markdownPath} nor {settingsPath} exists, and there is no list of that name (service_lists gives the names).");
            if (!File.Exists(general))
                throw new McpException($"There is no recipe for '{name}': neither {markdownPath} nor {settingsPath} exists, nor the general recipe {general}.");
            var text = ReadText(general);
            return new Recipe(name, text.Text, null, missing, General: true, text.Note);
        }
        var own = File.Exists(markdownPath) ? ReadText(markdownPath) : null;
        JsonElement? settings = null;
        if (File.Exists(settingsPath))
        {
            try { settings = JsonSerializer.Deserialize<JsonElement>(DataRoot.ReadJson(settingsPath), McpSettings.Options); }
            catch (JsonException ex) { throw new McpException($"The recipe file {settingsPath} is not valid JSON: {ex.Message}"); }
        }
        return new Recipe(name, own?.Text, settings, missing, Note: own?.Note);
    });

    [McpServerTool(Name = "library_find", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("Finds hymn and song PowerPoint files and database songs. A number (\"268\") is a hymn number: only the hymn folder " +
                 "(새찬송가-wide) is searched, and only files whose name starts with that number (268장_… but not 1268…), and database songs " +
                 "with that number. Other text is a title, searched in the hymn and song (복음성가-wide) folders and the song database " +
                 "(title or first line), spaces and \"_\" ignored. Every match is returned, each " +
                 "with its folder; nothing is chosen. Empty when nothing matches. Missing says which folder could not be searched.")]
    public LibraryResult LibraryFind([Description("A hymn number (268, 268장, 새찬송가 268장, 찬 268) or a title.")] string query) =>
        Answer("The library", () => Library.Find(root, query));

    [McpServerTool(Name = "bible_lookup", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("Turns a Bible reference (\"데살로니가전서 5:8-11\", \"시85:1-13\", \"고후 1:8-11\", \"시 23\") into the service-list row the apps " +
                 "write for it (itemId and title, character for character) and its verses, in the Bible version of the settings file. " +
                 "When it cannot, Found is false with the reason; nothing similar is given instead.")]
    public BibleResult BibleLookup([Description("The reference: book (Korean short or full name), chapter, verses.")] string reference)
        => Answer($"The Bible reference '{reference}'", () => Mcp.BibleLookup.Find(root, reference));

    [McpServerTool(Name = "text_read", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("The text of a .txt file and its encoding (utf-8-bom, utf-8, utf-16le-bom, utf-16be-bom or cp949). " +
                 "A UTF-8 or UTF-16 file with damaged bytes, or one that is neither sound UTF-8 nor sound cp949, is read all the same, each damaged place as U+FFFD, in the encoding with fewer damaged places; DamagedBytes and Note say so: tell the operator. text_write does not write such a file.")]
    public TextFile TextRead([Description("Full path of the .txt file, on a drive of this PC.")] string path) => Answer($"'{path}'", () =>
    {
        DataRoot.CheckFile(path, ".txt");
        return ReadText(path);
    });

    internal static TextFile ReadText(string path)
    {
        byte[] bytes = DataRoot.ReadShared(path);
        var (name, encoding, skip, damaged, places) = DetectEncoding(bytes);
        return new(path, name, encoding.GetString(bytes, skip, bytes.Length - skip), damaged == 0 ? null : damaged, damaged == 0 ? null :
            $"'{path}' {DamagedWords(name, damaged, places)} The text is shown as {Family(name)}, with U+FFFD at each damaged place. Tell the operator: {RepairWords(name)}");
    }

    /// <summary>How a damaged text file is named to the agent, and what the operator can do.</summary>
    internal static string DamagedWords(string encoding, int damaged, int places) => $"is {Family(encoding)} text with {damaged} damaged byte{(damaged == 1 ? "" : "s")} in {places} place{(places == 1 ? "" : "s")}.";
    internal static string RepairWords(string encoding) => $"open the file in an editor with the encoding set to {Family(encoding)} by hand, correct the damaged places and save it as {Family(encoding)}; " +
                                                           "if unsure, restore the file from its backup.";
    private static string Family(string encoding) => encoding.StartsWith("utf-16", StringComparison.Ordinal) ? "UTF-16" : encoding == "cp949" ? "cp949 (Korean ANSI)" : "UTF-8";

    /// <summary>The encoding of a text file's bytes and the length of its byte order mark. Without a mark: UTF-8 when the
    /// bytes are valid UTF-8, or damaged UTF-8 with more Hangul letters than damaged places, else the Korean ANSI code page. Bytes that are neither
    /// are damaged in any case and go by the reading with fewer damaged places, UTF-8 for as many. Damaged is the number of damaged bytes, Places of U+FFFD. Encoding text that the encoding cannot hold throws (never "?"); decoding replaces a broken byte.</summary>
    internal static (string Name, Encoding Encoding, int Skip, int Damaged, int Places) DetectEncoding(byte[] bytes)
    {
        static Encoding Strict(int codePage) => Encoding.GetEncoding(codePage, EncoderFallback.ExceptionFallback, new DecoderReplacementFallback("\uFFFD"));
        switch (bytes)
        {
            case [0xEF, 0xBB, 0xBF, ..]:
                var marked = Damage(bytes.AsSpan(3));
                return ("utf-8-bom", Strict(65001), 3, marked.Bytes, marked.Places);
            case [0xFF, 0xFE, ..]: return Utf16("utf-16le-bom", 1200, BinaryPrimitives.ReadUInt16LittleEndian);
            case [0xFE, 0xFF, ..]: return Utf16("utf-16be-bom", 1201, BinaryPrimitives.ReadUInt16BigEndian);
        }
        var (damaged, places, hangul) = Damage(bytes);
        if (damaged == 0 || hangul > places) return ("utf-8", Strict(65001), 0, damaged, places);
        // Older text files are in the Korean ANSI code page, as the apps read them (MainViewModel.ReadTextFileAsIs).
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        try { Encoding.GetEncoding(949, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback).GetCharCount(bytes); }
        catch (DecoderFallbackException)
        {
            string text = Strict(949).GetString(bytes);
            int marks = text.Count(c => c == '\uFFFD'); // (cp949 has no such letter)
            return marks < places ? ("cp949", Strict(949), 0, bytes.Length - Encoding.GetEncoding(949).GetByteCount(text.Replace("\uFFFD", "")), marks)
                : ("utf-8", Strict(65001), 0, damaged, places);
        }
        return ("cp949", Strict(949), 0, 0, 0);

        (string, Encoding, int, int, int) Utf16(string name, int codePage, Func<ReadOnlySpan<byte>, ushort> unit)
        {
            int bad = Damage16(bytes, unit);
            return (name, Strict(codePage), 2, bad, (bad + 1) / 2); // half a pair is two bytes, the odd one a place too
        }
    }

    // The bytes of a UTF-16 text (after its mark) that are no letter: half of a pair alone, an odd last byte.
    private static int Damage16(byte[] bytes, Func<ReadOnlySpan<byte>, ushort> unit)
    {
        int damaged = bytes.Length % 2;
        for (int i = 2; i + 1 < bytes.Length; i += 2)
        {
            char c = (char)unit(bytes.AsSpan(i));
            if (char.IsHighSurrogate(c) && i + 3 < bytes.Length && char.IsLowSurrogate((char)unit(bytes.AsSpan(i + 2)))) i += 2;
            else if (char.IsSurrogate(c)) damaged += 2;
        }
        return damaged;
    }

    // The bytes that are no UTF-8, the places they are at (each decodes to one U+FFFD) and the Hangul letters of the rest.
    private static (int Bytes, int Places, int Hangul) Damage(ReadOnlySpan<byte> bytes)
    {
        int damaged = 0, places = 0, hangul = 0;
        while (!bytes.IsEmpty)
        {
            if (Rune.DecodeFromUtf8(bytes, out var letter, out int length) != OperationStatus.Done) (damaged, places) = (damaged + length, places + 1);
            else if (letter.Value is >= 0xAC00 and <= 0xD7A3 or >= 0x1100 and <= 0x11FF or >= 0x3130 and <= 0x318F) hangul++; // syllables; single letters, as a Mac may write them
            bytes = bytes[length..];
        }
        return (damaged, places, hangul);
    }

    [McpServerTool(Name = "pptx_read", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("The text of a .pptx, slide by slide, without PowerPoint: each text shape's id (use the id, names can repeat), name, " +
                 "placeholder type, autofit (normAutofit, spAutoFit, none; fontScale and lnSpcReduction in 1/1000 %) and paragraphs. " +
                 "A line break is \"\\n\". A paragraph whose runs share one format has Format; a mixed one has Runs, each with its index, " +
                 "text and format. A format gives the typeface (latin, ea), size (sz, 1/100 pt), bold, italic and colour as written " +
                 "(srgbClr value, schemeClr name, prstClr name); Inherited lists what the run does not set itself. Unread names the " +
                 "tables, charts and diagrams (SmartArt) on a slide whose text is not given. SlideSize and every Box (x, y, width, height) " +
                 "are in EMU, as the file writes them (360000 = 1 cm; a usual 16:9 slide is 12192000 x 6858000). Pictures lists a slide's " +
                 "pictures: shapeId, name, box, rotation in degrees when turned (the box of a picture turned by a quarter is as it is seen), " +
                 "alt text, and media true for the still picture of a sound or video; text shapes have their box too. A shape in a group has " +
                 "its real place on the slide, or no box when the group is turned or mirrored. Unread also names a shape filled with a picture (picture fill) and a " +
                 "background picture (Name: whose, the slide's, its layout's or its master's); pptx_edit does not change these two. A picture background that comes " +
                 "from the theme's own list of backgrounds is not named: pptx_render shows it. The old .ppt is not read.")]
    public PptxDocument PptxRead([Description("Full path of the .pptx file, on a drive of this PC.")] string path) => Answer($"'{path}' as a .pptx", () =>
    {
        if (Path.GetExtension(path).Equals(".ppt", StringComparison.OrdinalIgnoreCase))
            throw new McpException($"'{path}' is an old .ppt file; only .pptx can be read.");
        DataRoot.CheckFile(path, ".pptx");
        return PptxReader.Read(path);
    }, file: path);
}
