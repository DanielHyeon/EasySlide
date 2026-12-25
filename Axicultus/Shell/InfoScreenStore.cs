using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Xml.Linq;
using Axicultus.Wpf.Settings;
using Axicultus.Wpf.Support;
using Axicultus.Wpf.Localization;

namespace Axicultus.Wpf.Shell;

/// <summary>정보 화면(공지) 저장 DTO — 본문·글자 크기(0=기본)·가로 정렬(0=기본/1왼쪽/2가운데/3오른쪽)·글자색(ARGB int, 0=기본)·배경색(ARGB int, 0=기본)·굵게·기울임·밑줄·글꼴명(빈/null=전역 기본). 레거시 InfoScreen(.esi) 보존 필드.
/// (새 필드는 모두 맨 끝에 기본값으로 추가 — 옛 저장 파일(필드 없음)도 JSON 역직렬화 시 기본값(0/false/null)으로 안전하게 읽힌다.)</summary>
public sealed record InfoScreenDto(string Text, int FontSize = 0, int Alignment = 0, int ColorArgb = 0, int BackgroundColorArgb = 0, bool Bold = false, bool Italic = false, bool Underline = false, string? FontName = null, string? MediaPath = null, string? LegacyFormatData = null);

/// <summary>공지 송출 옵션 — 글자 크기(pt)·가로 정렬(0기본/1왼쪽/2가운데/3오른쪽)·글자색(ARGB int, 0=기본)·배경색(ARGB int, 0=기본)·굵게·기울임·밑줄(강조)·글꼴명(빈/null=전역 기본).
/// 송출 콜백 인자를 정수 나열(위치 모호) 대신 이름 있는 레코드로 묶어 인자 순서 실수를 막는다.</summary>
public sealed record NoticeOptions(int FontSizePt = 0, int Alignment = 0, int ColorArgb = 0, int BackgroundColorArgb = 0, bool Bold = false, bool Italic = false, bool Underline = false, string? FontName = null, string? MediaPath = null, string? LegacyFormatData = null);

/// <summary>
/// 명명 정보 화면(공지 텍스트)을 이름으로 저장/불러오기/삭제한다(레거시 FrmInfoScreen 의 .esi 목록 대응의 첫 슬라이스).
/// 예배 순서·찬양집 스토어와 동일한 JSON 파일·경로 안전 규약을 따른다(무효 문자·예약명·경로 탈출 차단).
/// </summary>
public interface IInfoScreenStore
{
    /// <param name="name">The screen's name.</param>
    /// <param name="screen">What to save.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <param name="opened">What the editor opened: a screen that is another one now (Axicultuss saved it meanwhile) is not
    /// written over, which is told by an <see cref="IOException"/>. Null: saved in any case.</param>
    Task SaveAsync(string name, InfoScreenDto screen, CancellationToken cancellationToken = default, InfoScreenDto? opened = null);

    Task<InfoScreenDto?> LoadAsync(string name, CancellationToken cancellationToken = default);

    /// <summary>The library holds an edit of this .esi file that is newer than the file: one of a build before a120, which
    /// neither the worship list nor Axicultuss reads.</summary>
    bool HasNewerEditThan(string? esiPath);

    Task<string?> PrepareCopySourceFileAsync(string name, string exportDirectory, CancellationToken cancellationToken = default);

    System.Collections.Generic.IReadOnlyList<string> ListNames();

    bool Delete(string name);
}

/// <summary>
/// Info screens are the .esi files of the working folder's InfoScreens folder, the files that worship-list rows point
/// at and that Axicultuss reads (a120). Without a working folder they are JSON files in the profile; builds before a120
/// always wrote JSON, so those files are still read while they are the newer ones.
/// 경로 안전은 StoreFileNaming 에 위임(PraiseBookStore 와 동일 패턴). 디렉터리는 생성자 주입 가능(테스트는 임시 폴더).
/// </summary>
public sealed partial class InfoScreenStore : IInfoScreenStore
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    private readonly string _directory;
    private readonly ISettingsService? _settings;
    private readonly Func<string, bool> _deleteFile;

    public InfoScreenStore()
        : this(DefaultDirectory(), settings: null)
    {
    }

    public InfoScreenStore(ISettingsService settings)
        : this(DefaultDirectory(), settings)
    {
    }

    public InfoScreenStore(string directory)
        : this(directory, settings: null)
    {
    }

    public InfoScreenStore(string directory, ISettingsService? settings)
        : this(directory, settings, RecycleBinFileDeleter.Delete)
    {
    }

    internal InfoScreenStore(string directory, ISettingsService? settings, Func<string, bool> deleteFile)
    {
        _directory = directory ?? throw new ArgumentNullException(nameof(directory));
        _settings = settings;
        _deleteFile = deleteFile ?? throw new ArgumentNullException(nameof(deleteFile));
    }

    private static string DefaultDirectory() => Path.Combine(ProductStorage.WpfProfileDirectory(UserFolders.Get(Environment.SpecialFolder.ApplicationData)),
        "InfoScreens");

    public async Task SaveAsync(string name, InfoScreenDto screen, CancellationToken cancellationToken = default, InfoScreenDto? opened = null)
    {
        ArgumentNullException.ThrowIfNull(screen);
        var path = ResolvePath(name);
        if (opened is not null && await LoadAsync(name, cancellationToken).ConfigureAwait(false) is { } now && now != opened)
            throw new IOException(UiText.Get("MainViewModel", "TextFileChangedElsewhere"));
        if (ResolveLegacyPath(name) is { } legacyPath)
        {
            var bytes = (File.Exists(legacyPath) ? WithScreen(legacyPath, screen) : NewLegacyFile(name, screen))
                ?? throw new IOException(UiText.Get("MainViewModel", "InfoScreenHasChords"));
            Directory.CreateDirectory(Path.GetDirectoryName(legacyPath)!);
            await Task.Run(() => ReplaceFile(legacyPath, bytes), cancellationToken).ConfigureAwait(false);
            // The .esi is the newer file now, so a JSON file that cannot be removed is not read any more.
            try { File.Delete(path); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            return;
        }

        Directory.CreateDirectory(Path.GetDirectoryName(path)!);

        var json = JsonSerializer.Serialize(screen, JsonOptions);

        // 원자적 쓰기 — temp 에 완전히 쓴 뒤 교체(저장 중 중단돼도 기존 파일 보존).
        var tempPath = $"{path}.{Guid.NewGuid():N}.tmp";
        await File.WriteAllTextAsync(tempPath, json, cancellationToken).ConfigureAwait(false);
        File.Move(tempPath, path, overwrite: true);
    }

    public async Task<InfoScreenDto?> LoadAsync(string name, CancellationToken cancellationToken = default)
    {
        var legacyPath = ResolveLegacyPath(name);
        if (CurrentJson(name, legacyPath) is { } path)
        {
            var json = await File.ReadAllTextAsync(path, cancellationToken).ConfigureAwait(false);
            try
            {
                return JsonSerializer.Deserialize<InfoScreenDto>(json, JsonOptions);
            }
            catch (JsonException)
            {
                // 손상/비-JSON 파일은 null 로 우아하게 처리(호출자 크래시 방지).
                return null;
            }
        }

        if (legacyPath is null || !File.Exists(legacyPath))
        {
            return null;
        }

        return await LoadLegacyAsync(legacyPath, cancellationToken).ConfigureAwait(false);
    }

    public async Task<string?> PrepareCopySourceFileAsync(string name, string exportDirectory, CancellationToken cancellationToken = default)
    {
        var legacyPath = ResolveLegacyPath(name);
        var jsonPath = CurrentJson(name, legacyPath);
        if (jsonPath is null && legacyPath is not null && File.Exists(legacyPath))
        {
            return legacyPath;
        }

        if (string.IsNullOrWhiteSpace(exportDirectory))
        {
            throw new ArgumentException("Export directory is required.", nameof(exportDirectory));
        }

        if (jsonPath is null)
        {
            return null;
        }

        var screen = await LoadAsync(name, cancellationToken).ConfigureAwait(false);
        if (screen is null)
        {
            return null;
        }

        Directory.CreateDirectory(exportDirectory);
        var exportPath = Path.Combine(exportDirectory, SanitizeExportFileName(name) + ".esi");
        ReplaceFile(exportPath, NewLegacyFile(name, screen));
        return exportPath;
    }

    public System.Collections.Generic.IReadOnlyList<string> ListNames()
    {
        var names = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);

        if (Directory.Exists(_directory))
        {
            foreach (var name in Directory.EnumerateFiles(_directory, "*.json", SearchOption.AllDirectories)
                .Select(path => Path.ChangeExtension(Path.GetRelativePath(_directory, path), null))
                .Where(n => !string.IsNullOrEmpty(n))
                .Select(n => n!))
            {
                names.Add(name);
            }
        }

        foreach (var name in EnumerateLegacyNames())
        {
            names.Add(name);
        }

        return names.ToArray();
    }

    public bool Delete(string name)
    {
        var json = TryResolvePath(name);
        var legacy = ResolveLegacyPath(name);
        bool hadLegacy = legacy is not null && File.Exists(legacy);
        if (hadLegacy && !_deleteFile(legacy!)) return false;
        return json is not null && File.Exists(json) ? _deleteFile(json) : hadLegacy;
    }

    private string ResolvePath(string name)
    {
        if (string.IsNullOrWhiteSpace(name) || Path.IsPathRooted(name) || !IsSafeLegacyRelativePath(name))
            throw new ArgumentException(UiText.Get("InfoScreenStore", "NameInvalid"), nameof(name));
        var parent = Path.GetDirectoryName(name);
        return StoreFileNaming.ResolveJsonPath(string.IsNullOrEmpty(parent) ? _directory : Path.Combine(_directory, parent),
            Path.GetFileName(name), UiText.Get("InfoScreenStore", "Kind"));
    }

    private string? TryResolvePath(string name)
    {
        try
        {
            return ResolvePath(name);
        }
        catch (ArgumentException)
        {
            return null;
        }
    }

    public bool HasNewerEditThan(string? esiPath)
        => LegacyDirectory() is { } directory && File.Exists(esiPath) && LegacyNameFromPath(directory, esiPath) is { } name
            && string.Equals(ResolveLegacyPath(name), Path.GetFullPath(esiPath), StringComparison.OrdinalIgnoreCase)
            && CurrentJson(name, esiPath) is not null;

    // The JSON file of an older build, unless the .esi was written after it (by Axicultuss, for example).
    private string? CurrentJson(string name, string? legacyPath)
    {
        var json = TryResolvePath(name);
        return json is not null && File.Exists(json)
            && (legacyPath is null || !File.Exists(legacyPath) || File.GetLastWriteTimeUtc(json) >= File.GetLastWriteTimeUtc(legacyPath))
            ? json : null;
    }

    private string[] EnumerateLegacyNames()
    {
        var legacyDirectory = LegacyDirectory();
        if (legacyDirectory is null || !Directory.Exists(legacyDirectory))
        {
            return [];
        }

        try
        {
            return [.. Directory.EnumerateFiles(legacyDirectory, "*.esi", SearchOption.AllDirectories)
                .Select(path => LegacyNameFromPath(legacyDirectory, path))
                .Where(n => !string.IsNullOrWhiteSpace(n))
                .Select(n => n!)];
        }
        catch (Exception ex) when (IsRecoverableFileException(ex))
        {
            return [];
        }
    }

    private string? ResolveLegacyPath(string name)
    {
        var legacyDirectory = LegacyDirectory();
        if (legacyDirectory is null || string.IsNullOrWhiteSpace(name))
        {
            return null;
        }

        var trimmed = name.Trim();
        // "12.25 notice" is a name with a dot in it, not a file of another kind.
        var relative = trimmed.EndsWith(".esi", StringComparison.OrdinalIgnoreCase) ? trimmed : trimmed + ".esi";
        if (!IsSafeLegacyRelativePath(relative))
        {
            return null;
        }

        var full = Path.GetFullPath(Path.Combine(legacyDirectory, relative));
        var root = Path.GetFullPath(legacyDirectory);
        var rootPrefix = root.EndsWith(Path.DirectorySeparatorChar) ? root : root + Path.DirectorySeparatorChar;
        return full.StartsWith(rootPrefix, StringComparison.OrdinalIgnoreCase) ? full : null;
    }

    private string? LegacyDirectory()
    {
        var workingFolder = _settings?.Current.General.WorkingFolder;
        if (string.IsNullOrWhiteSpace(workingFolder))
        {
            return null;
        }

        return Path.Combine(workingFolder, "InfoScreens");
    }

    private static string? LegacyNameFromPath(string legacyDirectory, string path)
    {
        var relative = Path.GetRelativePath(legacyDirectory, path);
        var directory = Path.GetDirectoryName(relative);
        var name = Path.GetFileNameWithoutExtension(relative);
        if (string.IsNullOrWhiteSpace(name))
        {
            return null;
        }

        return string.IsNullOrWhiteSpace(directory)
            ? name
            : Path.Combine(directory, name);
    }

    private static byte[] NewLegacyFile(string name, InfoScreenDto screen)
        => ToBytes(new XDocument(new XElement("Axicultus", new XElement("Item",
            new XElement("Title1", Path.GetFileName(name)),
            new XElement("Contents", FileTextOf(screen)),
            new XElement("FormatData", FormatDataOf(screen))))), indent: true);

    private static byte[]? WithScreen(string path, InfoScreenDto screen)
    {
        var text = FileTextOf(screen);
        // The heading that reading left out goes back, so that Axicultuss still sees verse 1. New words that start with a
        // heading get it only where the ones shown did too ("[1]" directly over "[2]"), and never a second time.
        var contents = ReadLegacyContents(path) ?? "";
        var heading = FirstVerseHeading().Match(contents).Value;
        var shown = contents[heading.Length..];
        if (text == shown || text.Length > 0 && (text[0] != '[' || shown.StartsWith('[')) && !text.StartsWith(heading.TrimEnd('\n'), StringComparison.Ordinal))
            text = heading + text;
        return WithLegacyContents(path, text, FormatDataOf(screen));
    }

    // Clipboard text may hold vertical tabs (a line break in PowerPoint), which XML cannot store.
    private static string FileTextOf(InfoScreenDto screen) => (screen.Text ?? "").ReplaceLineEndings("\n").Replace('\v', '\n');

    private static string FormatDataOf(InfoScreenDto screen)
        => MainViewModel.BuildNoticeFormatData(InfoScreenSourceViewModel.ToNoticeOptions(screen)) ?? "";

    private static string SanitizeExportFileName(string name)
    {
        var value = Path.GetFileNameWithoutExtension((name ?? string.Empty).Trim());
        if (string.IsNullOrWhiteSpace(value))
        {
            value = "InfoScreen";
        }

        var invalid = Path.GetInvalidFileNameChars();
        var sanitized = new string([.. value.Select(ch => invalid.Contains(ch) ? '_' : ch)]).Trim(' ', '.');
        return string.IsNullOrWhiteSpace(sanitized) ? "InfoScreen" : sanitized;
    }

    private static async Task<InfoScreenDto?> LoadLegacyAsync(string path, CancellationToken cancellationToken)
    {
        try
        {
            // Blank lines around the text place it on the screen: the editor gets back what was saved.
            return ParseLegacy(await File.ReadAllTextAsync(path, cancellationToken).ConfigureAwait(false), trim: false);
        }
        catch (Exception ex) when (IsRecoverableFileException(ex))
        {
            return null;
        }
    }

    /// <summary>Reads a legacy .esi file at any path, as FrmMain loads an info-screen row of a worship list
    /// (gfFileHelpers.LoadInfoFile). Null when the file is missing or unreadable, or has nothing yet: empty, or half a
    /// document that is still being written (its markup is no text for the audience).</summary>
    internal static InfoScreenDto? ReadLegacyFile(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)
            || !string.Equals(Path.GetExtension(path), ".esi", StringComparison.OrdinalIgnoreCase)
            || !File.Exists(path)) return null;
        try
        {
            var contents = File.ReadAllText(path);
            var start = contents.AsSpan().TrimStart();
            return start.IsEmpty || start[0] == '<' && TryReadLegacyItem(contents) is null ? null : ParseLegacy(contents);
        }
        catch (Exception ex) when (IsRecoverableFileException(ex))
        {
            return null;
        }
    }

    /// <summary>a120: the text of an .esi file as it is stored (verse marks too); null when it is not an info screen
    /// document that can be written back (missing, unreadable, or the headed text of version 3.2).</summary>
    internal static string? ReadLegacyContents(string path)
        => LoadLegacyItem(path)?.Contents.Value.Replace("\r\n", "\n", StringComparison.Ordinal);

    /// <summary>The file with other text, and another look when given; its titles, picture and settings stay. The one way
    /// Axicultus changes an .esi file (a120: the list row's edit and the library's). Null when it cannot be written back,
    /// or when the text of a file with chords would change: they are stored by line and place. Axicultuss' editor shows
    /// them over the words and stores them where they stand then; the editors here do not show them.</summary>
    internal static byte[]? WithLegacyContents(string path, string text, string? formatData = null)
    {
        if (LoadLegacyItem(path) is not { } file) return null;
        var item = file.Contents.Parent!;
        if (file.Contents.Value.Replace("\r\n", "\n", StringComparison.Ordinal) != text)
        {
            if (ReadElement(item, "Notations").Length > 0) return null;
            file.Contents.Value = text;
        }
        if (formatData is not null)
        {
            if (FindElement(item, "FormatData") is { } format) format.Value = formatData;
            else item.Add(new XElement("FormatData", formatData));
        }
        return ToBytes(file.Document, indent: false);
    }

    // As Gf.SaveXMLInfoScreen: UTF-8 with its mark, CR LF.
    private static byte[] ToBytes(XDocument document, bool indent)
    {
        using var bytes = new MemoryStream();
        using (var writer = System.Xml.XmlWriter.Create(bytes, new() { Encoding = System.Text.Encoding.UTF8, NewLineChars = "\r\n", Indent = indent }))
            document.Save(writer);
        return bytes.ToArray();
    }

    /// <summary>Writes the whole file beside it first, so that a stop in the middle leaves the old one.</summary>
    internal static void ReplaceFile(string path, byte[] bytes)
    {
        var temp = $"{path}.{Guid.NewGuid():N}.tmp";
        try
        {
            File.WriteAllBytes(temp, bytes);
            File.Move(temp, path, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            try { File.Delete(temp); }
            catch (Exception left) when (left is IOException or UnauthorizedAccessException) { } // the first reason is told
            throw;
        }
    }

    private static (XDocument Document, XElement Contents)? LoadLegacyItem(string path)
    {
        try
        {
            XDocument document;
            try { document = XDocument.Load(path, LoadOptions.PreserveWhitespace); }
            // Text with no document around it, which Axicultuss does not open, becomes one; the header of version 3.2 is not text.
            catch (System.Xml.XmlException) when (File.ReadAllText(path) is var text && !text.StartsWith('<')
                && (!text.StartsWith('[') || FirstVerseHeading().IsMatch(text)))
            {
                document = new XDocument(new XElement("Axicultus", new XElement("Item",
                    new XElement("Title1", Path.GetFileNameWithoutExtension(path)), new XElement("Contents", text.ReplaceLineEndings("\n")))));
            }
            return FindLegacyItem(document) is { } item && FindElement(item, "Contents") is { } contents ? (document, contents) : null;
        }
        catch (Exception ex) when (ex is System.Xml.XmlException || IsRecoverableFileException(ex))
        {
            return null;
        }
    }

    private static XElement? FindLegacyItem(XDocument document)
        => document.Descendants().FirstOrDefault(element => string.Equals(element.Name.LocalName, "Item", StringComparison.OrdinalIgnoreCase));

    private static InfoScreenDto ParseLegacy(string fileContents, bool trim = true)
    {
        var item = TryReadLegacyItem(fileContents);
        var contents = item == null ? fileContents : trim ? ReadElement(item, "Contents") : FindElement(item, "Contents")?.Value ?? "";
        var raw = item == null ? null : ReadElement(item, "FormatData");
        var format = Axicultus.Wpf.Library.SongFormatData.Parse(raw);
        return new InfoScreenDto(WithoutHeading(contents, isDocument: item != null), format?.FontSize1 ?? 0,
            format?.Alignment1 ?? 0, format?.TextColorArgb1 ?? 0, format?.BackgroundColorArgb1 ?? 0,
            format?.Bold1 ?? false, format?.Italic1 ?? false, format?.Underline1 ?? false,
            string.IsNullOrEmpty(format?.FontName1) ? null : format.FontName1,
            string.IsNullOrEmpty(format?.MediaPath) ? null : format.MediaPath,
            string.IsNullOrWhiteSpace(raw) ? null : raw);
    }

    private static XElement? TryReadLegacyItem(string text)
    {
        try
        {
            return FindLegacyItem(XDocument.Parse(text, LoadOptions.PreserveWhitespace));
        }
        catch (System.Xml.XmlException)
        {
            return null;
        }
    }

    private static XElement? FindElement(XElement parent, string name)
        => parent.Elements().FirstOrDefault(element => string.Equals(element.Name.LocalName, name, StringComparison.OrdinalIgnoreCase));

    private static string ReadElement(XElement parent, string name) => FindElement(parent, name)?.Value.Trim() ?? "";

    [System.Text.RegularExpressions.GeneratedRegex(@"\A\[\d+\](?=.|\n)[\r\n]*")]
    private static partial System.Text.RegularExpressions.Regex FirstVerseHeading();

    /// <summary>The text of a screen from its file's contents, as <see cref="ReadLegacyFile"/> gives it.</summary>
    internal static string TextOfContents(string contents) => WithoutHeading(contents.Trim(), isDocument: true);

    // In a document only the "[1]" of the first verse is a heading: "[Notice] lunch" is the operator's text.
    // Without a document the first bracket is the header of a version 3.2 file.
    private static string WithoutHeading(string text, bool isDocument)
    {
        var normalized = text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');
        if (isDocument) return FirstVerseHeading().Replace(normalized, "");
        var close = normalized.StartsWith('[') ? normalized.IndexOf(']', StringComparison.Ordinal) : -1;
        return close >= 0 && close < normalized.Length - 1
            ? normalized[(close + 1)..].TrimStart('\n')
            : normalized;
    }

    private static bool IsSafeLegacyRelativePath(string relative)
    {
        var parts = relative.Split([Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar], StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0)
        {
            return false;
        }

        return parts.All(part =>
            part.Length > 0
            && part != "."
            && part != ".."
            && part.IndexOfAny(Path.GetInvalidFileNameChars()) < 0
            && !part.EndsWith('.'));
    }

    private static bool IsRecoverableFileException(Exception ex)
        => ex is IOException
            or UnauthorizedAccessException
            or InvalidOperationException
            or NotSupportedException;
}
