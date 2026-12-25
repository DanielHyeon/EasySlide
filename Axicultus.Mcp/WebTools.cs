using System.ComponentModel;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows.Media.Imaging;
using Axicultus.Wpf.Library;
using DocumentFormat.OpenXml.Packaging;
using ModelContextProtocol;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using A = DocumentFormat.OpenXml.Drawing;

namespace Axicultus.Mcp;

/// <summary>A download kept in quarantine: Id is for library_add; Path is the file, named by the server.</summary>
public sealed record DownloadResult(string Id, string Path, string Url, int Redirects, long Size, string Sha256, int Slides, IReadOnlyList<string> Checks, string Note);

/// <summary>A picture of a slide: File in the temp folder, Shown whether this answer carries it as a picture.</summary>
public sealed record SlidePicture(int Slide, int Number, string File, string ContentType, int? Width, int? Height, bool Shown);

public sealed record PptxPicturesResult(string Path, string Folder, int SlideCount, IReadOnlyList<SlidePicture> Pictures, string? PicturesNote);

/// <summary>Path: the new file in the song folder. Source: the download's address or "drawn from the score &lt;id&gt;".
/// Check: for a drawn score, its independent check as recorded. Record: the note in Admin\Mcp\library.</summary>
public sealed record LibraryAddResult(string Path, string Job, string Sha256, string Source, string? Check, string Record);

/// <summary>Path: the new file in the list's service folder. Source: the file it was copied from (for a file of the server's
/// own folder as library_add says it). Note: for a deck over 64 MB: what its size means for the tools; temp files a server that
/// ended in mid-copy left in that folder; else null.</summary>
public sealed record ServiceFileAddResult(string Path, string Job, long Size, string Sha256, string Source, string? Note = null);

/// <summary>One picture of picture_deck_create: the file, and the caption and the alternative text when there are any.</summary>
public sealed record DeckPicture(string Picture, string? Caption = null, string? AltText = null);

/// <summary>PictureChanges: what each slide holds, in words.</summary>
public sealed record PictureDeckResult(string Path, string Job, long Size, string Sha256, int SlideCount, IReadOnlyList<string> PictureChanges, string? Note = null);

/// <summary>
/// Setlist songs from the web (design.md "없는 콘티 곡을 인터넷에서 받기"): download_fetch keeps a checked .pptx in the
/// quarantine (Admin\Mcp\downloads\&lt;id&gt;), pptx_pictures shows a deck's pictures without PowerPoint, library_add copies
/// an approved download or drawn score into the song folder as a new file. service_file_add (a122) copies one file into a
/// list's service folder, picture_deck_create makes a new deck of pictures there.
/// </summary>
[McpServerToolType]
public sealed class WebTools(DataRoot root, JobStore jobs)
{
    /// <summary>Set by tests: the downloader with their address rule and limits.</summary>
    internal Downloader Downloader { get; init; } = new();

    private static readonly Regex Id = new(@"^\d{8}-\d{6}-[0-9a-f]{6}$", RegexOptions.CultureInvariant);
    private static readonly JsonSerializerOptions NoteJson = new(ReadTools.Json) { WriteIndented = true };

    [McpServerTool(Name = "download_fetch", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = true)]
    [Description("Downloads one file from an http or https address (found with your own web search) into the server's quarantine folder " +
                 "Admin\\Mcp\\downloads\\<id>, under a name the server chooses. Only public internet addresses are reached (never this PC or the " +
                 "local network); redirects are followed by the server, at most 5; at most 50 MB. The file is kept only when its bytes are a " +
                 ".pptx without macros, OLE objects, embedded packages, ActiveX controls or links to anything outside the file (web hyperlinks " +
                 "are fine); anything else (.ppt, .pptm, a web page, a zip bomb…) is deleted and the answer says why. The answer: id, path, " +
                 "size, SHA-256, slide count and the checks passed. Compare the deck with the setlist's score picture (pptx_pictures, " +
                 "pptx_read); a quarantined file cannot go into a service list: after the operator approves, library_add copies it into the " +
                 "song folder. Downloads older than backupDays are deleted at the first change of a later run. Refused while a show is on air.")]
    public async Task<DownloadResult> DownloadFetch([Description("The http or https address of the .pptx.")] string url, CancellationToken token)
    {
        try
        {
            jobs.RefuseOnAir();
            if (!Uri.TryCreate(url, UriKind.Absolute, out var uri)) throw new DownloadRefusedException("It is not a full web address (http:// or https://…).");
            if (Downloader.HopProblem(null, uri) is { } bad) throw new DownloadRefusedException(bad);
            // Nothing outside the quarantine and the temp folder is written here: no purge (the first change of a run purges
            // old downloads with the old backups), and in the log only a refusal's detail, when the log exists already.
            var (id, folder) = NewDownloadFolder();
            try
            {
                string part = Path.Combine(folder, "download.part");
                var fetched = await Downloader.FetchAsync(uri, part, token).ConfigureAwait(false);
                // The verdict is on exactly the bytes that are kept: read once, checked against the hash taken while they
                // came, checked, and written from memory as the kept file.
                byte[] bytes = DataRoot.ReadShared(part);
                if (bytes.LongLength != fetched.Size || JobStore.Sha(bytes) != fetched.Sha256)
                    throw new DownloadRefusedException("The downloaded file changed on this PC before it was checked.");
                var (problem, slides) = PackageCheck.Check(bytes, out string? detail);
                if (detail is not null) jobs.LogDetail("download_fetch", uri.AbsoluteUri, detail);
                if (problem is not null) throw new DownloadRefusedException(problem);
                string file = Path.Combine(folder, "download.pptx");
                using (var kept = new FileStream(file, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    kept.Write(bytes);
                    kept.Flush(true);
                }
                File.Delete(part);
                // The final address (from a Location header) is kept for the record, never put into an answer.
                var source = new { url = uri.AbsoluteUri, finalUrl = fetched.FinalUrl.AbsoluteUri, fetched = DateTimeOffset.Now, size = fetched.Size, sha256 = fetched.Sha256, slides };
                File.WriteAllBytes(Path.Combine(folder, "source.json"), JsonSerializer.SerializeToUtf8Bytes(source, NoteJson));
                return new(id, file, uri.AbsoluteUri, fetched.Redirects, fetched.Size, fetched.Sha256, slides, PackageCheck.Passed,
                    "Kept in quarantine. Compare it with the score picture (pptx_pictures, pptx_read); it cannot go into a service list " +
                    "until library_add copies it into the song folder, after the operator approves.");
            }
            catch
            {
                Delete(folder);
                throw;
            }
        }
        catch (DownloadRefusedException ex)
        {
            throw new McpException($"'{url}' was not downloaded: {ex.Message} Nothing was kept.");
        }
        catch (Exception ex) when (ex is not (McpException or OperationCanceledException or OutOfMemoryException))
        {
            // Only the server's own sentence: the detail goes to the log.
            jobs.LogDetail("download_fetch", url, $"{ex.GetType().Name}: {ex.Message}");
            throw new McpException($"'{url}' was not downloaded: " + (ex is IOException or UnauthorizedAccessException
                ? "the quarantine folder could not be written or read."
                : $"unexpected error in the server ({ex.GetType().Name}).") + " Nothing was kept.");
        }
    }

    private (string Id, string Folder) NewDownloadFolder()
    {
        for (int attempt = 0; ; attempt++)
        {
            string id = $"{DateTime.Now:yyyyMMdd-HHmmss}-{RandomNumberGenerator.GetHexString(6, lowercase: true)}";
            string folder = Path.Combine(jobs.DownloadsFolder, id);
            if (Directory.Exists(folder) || File.Exists(folder))
            {
                if (attempt < 10) continue;
                throw new IOException($"No new folder could be made in {jobs.DownloadsFolder}.");
            }
            Directory.CreateDirectory(folder);
            return (id, folder);
        }
    }

    private static void Delete(string folder)
    {
        try { Directory.Delete(folder, recursive: true); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine($"Axicultus.Mcp: the refused download {folder} cannot be deleted: {ex.Message}");
        }
    }

    [McpServerTool(Name = "pptx_pictures", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("The pictures embedded in the slides of a .pptx, taken out without PowerPoint, slide by slide in slide order (pictures of " +
                 "the layout and master, such as a background, are not included). For a deck made of score pictures: compare them with " +
                 "the setlist's score picture. Works on a download in quarantine too. The pictures are written to the temp folder; the " +
                 "answer lists them and shows up to 8 (long edge at most 1568 pixels); for more, call again with slides. Pictures that " +
                 "cannot be shown (EMF, WMF, SVG, or very large) are listed with Shown false. The old .ppt is not read (pptx_render draws it).")]
    public CallToolResult PptxPictures(
        [Description("Full path of the .pptx file, on a drive of this PC.")] string path,
        [Description(SlideArgument.Help + "; all when left out.")] JsonElement? slides = null) =>
        ReadTools.Answer($"'{path}'", () =>
        {
            string? list = SlideArgument.Text(slides);
            if (Path.GetExtension(path).Equals(".ppt", StringComparison.OrdinalIgnoreCase))
                throw new McpException($"'{path}' is an old .ppt file; pptx_pictures reads only .pptx (pptx_render draws a .ppt).");
            DataRoot.CheckFile(path, ".pptx");
            if (!string.IsNullOrWhiteSpace(list)) RenderTools.Ranges(list);
            using var deck = DataRoot.OpenShared(path);
            PptxReader.CheckPartSizes(deck);
            using var document = PresentationDocument.Open(deck, false);
            var presentation = document.PresentationPart ?? throw new InvalidDataException("The file has no presentation part.");
            var slideParts = (presentation.Presentation?.SlideIdList?.Elements<DocumentFormat.OpenXml.Presentation.SlideId>() ?? [])
                .Select(s => s.RelationshipId?.Value is { } r && presentation.TryGetPartById(r, out var p) ? p as SlidePart : null).ToList();

            RenderTools.RemoveOld("pictures-*");
            string folder = Path.Combine(RenderTools.RenderRoot, "pictures-" + Guid.NewGuid().ToString("N")[..8]);
            Directory.CreateDirectory(folder);
            var pictures = new List<SlidePicture>();
            var shown = new List<byte[]>();
            foreach (int number in RenderTools.Choose(list, slideParts.Count))
            {
                if (slideParts[number - 1] is not { } slide) continue;
                var embeds = slide.Slide?.Descendants<A.Blip>().Where(b => !PptxReader.Skipped(b)).Select(b => b.Embed?.Value).OfType<string>().Distinct() ?? [];
                foreach (string embed in embeds)
                {
                    if (!slide.TryGetPartById(embed, out var found) || found is not ImagePart image) continue;
                    byte[] picture;
                    using (var stream = image.GetStream(FileMode.Open, FileAccess.Read)) picture = DataRoot.ReadCapped(stream, image.Uri.OriginalString);
                    string file = Path.Combine(folder, $"slide-{number:000}-{pictures.Count(p => p.Slide == number) + 1}{Extension(image.ContentType)}");
                    try { jobs.Limits.RefuseNoRoom("the next picture", "Call again with fewer slides.", deck.Length > jobs.Limits.Large, (file, picture.Length)); }
                    catch
                    {
                        Delete(folder);
                        throw;
                    }
                    File.WriteAllBytes(file, picture);
                    var (width, height, png) = Raster(picture);
                    bool show = png is not null && shown.Count < PictureAnswer.MaxPictures;
                    if (show) shown.Add(png!);
                    pictures.Add(new(number, pictures.Count(p => p.Slide == number) + 1, file, image.ContentType, width, height, show));
                }
            }
            bool Showable(SlidePicture p) => p.Width is not null && (long)p.Width * p.Height!.Value <= MaxShownPixels;
            int showable = pictures.Count(Showable);
            string rest = PictureAnswer.Rest(pictures.Where(p => Showable(p) && !p.Shown).Select(p => p.Slide), skip: 0);
            var result = new PptxPicturesResult(path, folder, slideParts.Count, pictures,
                PictureAnswer.Note(showable, $"Call pptx_pictures again with slides (e.g. \"{rest}\") to see the others."));
            return PictureAnswer.Create(result, shown);
        }, file: path, log: detail => jobs.LogDetail("pptx_pictures", path, detail));

    /// <summary>pptx_pictures with the slides as text ("3,5-7"), for callers in code.</summary>
    public CallToolResult PptxPictures(string path, string slides) => PptxPictures(path, JsonSerializer.SerializeToElement(slides));

    private const long MaxShownPixels = 40_000_000;

    private static string Extension(string contentType) => contentType switch
    {
        "image/png" => ".png", "image/jpeg" => ".jpg", "image/gif" => ".gif", "image/bmp" => ".bmp", "image/tiff" => ".tif",
        "image/x-emf" => ".emf", "image/x-wmf" => ".wmf", "image/svg+xml" => ".svg", _ => ".bin"
    };

    // Size and a PNG of a raster picture WPF can read; null for anything else (EMF, WMF, SVG, damaged) or a picture too
    // large to decode safely (its header is read first).
    private static (int? Width, int? Height, byte[]? Png) Raster(byte[] bytes)
    {
        try
        {
            var frame = BitmapDecoder.Create(new MemoryStream(bytes), BitmapCreateOptions.DelayCreation | BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.None).Frames[0];
            int width = frame.PixelWidth, height = frame.PixelHeight;
            if ((long)width * height > MaxShownPixels) return (width, height, null);
            var full = BitmapFrame.Create(new MemoryStream(bytes), BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.OnLoad);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(full));
            using var output = new MemoryStream();
            encoder.Save(output);
            return (width, height, output.ToArray());
        }
        catch (Exception ex) when (ex is NotSupportedException or FileFormatException or ArgumentException or InvalidOperationException or OverflowException
                                       or System.Runtime.InteropServices.COMException or IOException)
        {
            return (null, null, null);
        }
    }

    [McpServerTool(Name = "library_add", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
    [Description("Copies a deck the operator approved into the song folder (복음성가-wide) as a NEW file, so it can go into a service list " +
                 "and shows in the apps' PowerPoint tab. id: a download id (download_fetch) or a drawn score id (score_deck_create). Call it " +
                 "only after the operator saw the deck (pictures, source address, comparison with the score picture, and for a drawn score " +
                 "its independent check) and said yes; operatorApproved must be true. fileName: a plain .pptx name, e.g. \"<title> (<key>) " +
                 "콘티.pptx\" (no folder, no \"..\"). An existing name is refused, never overwritten: ask the operator whether to use the " +
                 "file that is there. The source, time and SHA-256 go into a note under Admin\\Mcp\\library (nothing else goes into the song " +
                 "folder); the answer gives a drawn score's check state. backup_restore of the job does not delete the file. Refused while " +
                 "a show is on air. Leave job out on the first change of a service preparation; the answer gives the job id. Pass that " +
                 "id to every later change of the same preparation.")]
    public LibraryAddResult LibraryAdd(
        [Description("The download id (download_fetch) or the drawn score id (score_deck_create).")] string id,
        [Description("The new file's name in the song folder, a plain .pptx name.")] string fileName,
        [Description("True only when the operator approved this deck for the song folder.")] bool operatorApproved,
        [Description("The job id of this preparation, or leave out to start one.")] string? job = null) =>
        jobs.Run("library_add", job, fileName, () =>
        {
            jobs.RefuseOnAir();
            if (!operatorApproved)
                throw new McpException("The operator has to approve this deck first: show it (its pictures, source and check) and call again with " +
                                       "operatorApproved true only after they said yes. Nothing was added.");
            CheckLibraryName(fileName);
            var (bytes, source, check, _) = Source(id);
            var missing = new List<string>();
            string folder = Library.SongFolder(root, missing)
                ?? throw new McpException($"The song folder ({Library.SongFolderName}) is not known, so nothing was added. {string.Join(" ", missing)}");
            DataRoot.CheckLocalPath(folder);
            folder = Path.GetFullPath(folder);
            string target = Path.Combine(folder, fileName);
            // What can fail is tried before the file appears: the job (its manifest readable) and the notes' folder.
            string jobId = jobs.UseJob(job);
            jobs.CheckJob(jobId);
            string records = Directory.CreateDirectory(Path.Combine(jobs.McpFolder, "library")).FullName;
            string sha = JobStore.Sha(bytes);
            WriteNew(target, bytes, fileName, folder);
            string? record = null;
            try
            {
                AfterAddedFileWritten?.Invoke(target);
                record = WriteRecord(records, target, jobId, id, sha, source, check);
                jobs.RecordAdded(jobId, target, sha, source);
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                throw Unadd(target, sha, record, records, fileName, ex);
            }
            return new LibraryAddResult(target, jobId, sha, source, check, record);
        }, "was not added");

    /// <summary>Set by tests: runs right after library_add, service_file_add or picture_deck_create wrote the new file, to make a later step fail.</summary>
    internal Action<string>? AfterAddedFileWritten { get; init; }

    /// <summary>Set by tests: runs after each block service_file_add copied, and once when its temp file is closed and not read back yet.</summary>
    internal Action? DuringCopy { get; init; }

    // A step after the new file was written failed. The file goes again when it is still the bytes this call wrote (only
    // the file this call created); otherwise the answer says plainly that it IS in the song folder and what it lacks.
    private static McpException Unadd(string target, string sha, string? record, string records, string fileName, Exception cause)
    {
        string why = cause is McpException ? cause.Message : $"{cause.GetType().Name}: {cause.Message}";
        bool recordGone = record is null;
        if (record is not null)
            try { File.Delete(record); recordGone = true; }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        try
        {
            if (File.Exists(target) && JobStore.Sha(DataRoot.ReadShared(target)) == sha)
            {
                File.Delete(target);
                return new McpException($"'{fileName}' was not added: {why} The new file was removed again; the song folder is as it was." +
                                        (recordGone ? "" : $" Its note {record} could not be removed; delete it by hand."));
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        return new McpException($"'{fileName}' IS in the song folder now ({target}) and could not be removed again, but it is not recorded: {why} " +
                                $"The job does not list it{(recordGone ? $" and it has no note in {records}" : "")}, so backup_restore does not name it. " +
                                "Tell the operator: remove it by hand, or keep it.");
    }

    /// <summary>A plain new .pptx name: no folder, no "..", no device name (CON, NUL, COM1…), no leading or trailing space or
    /// dot, no character Windows refuses in a file name.</summary>
    internal static void CheckLibraryName(string fileName)
    {
        if (!IsPlainName(fileName) || !fileName.EndsWith(".pptx", StringComparison.OrdinalIgnoreCase) || fileName.Length == ".pptx".Length)
            throw new McpException($"'{fileName}' is not a plain new .pptx name: no folder, no \"..\", no device name (CON, NUL, COM1…), no " +
                                   "leading or trailing space or dot, at most 150 characters, ending in .pptx, e.g. \"예수 우리 왕이여 (G) 콘티.pptx\". Nothing was added.");
    }

    // A file or folder name Windows takes as it is written.
    private static bool IsPlainName(string? name)
    {
        string stem = (name ?? "").Split('.')[0].TrimEnd().ToUpperInvariant();
        bool device = stem is "CON" or "PRN" or "AUX" or "NUL" or "CONIN$" or "CONOUT$"
                      || (stem.Length == 4 && (stem.StartsWith("COM", StringComparison.Ordinal) || stem.StartsWith("LPT", StringComparison.Ordinal)) && "0123456789¹²³".Contains(stem[3]));
        return !string.IsNullOrWhiteSpace(name) && name.Length <= 150 && name.IndexOfAny(Path.GetInvalidFileNameChars()) < 0
               && !name.Contains("..", StringComparison.Ordinal) && name == name.Trim() && !name.EndsWith('.') && !device;
    }

    // The bytes of a download (read once, then hashed and checked again from those bytes: the quarantine file must still
    // be what was fetched) or of a drawn score; what is written is exactly what was checked.
    private (byte[] Bytes, string Source, string? Check, string File) Source(string id)
    {
        if (!Id.IsMatch(id ?? ""))
            throw new McpException($"'{id}' is not a download or score id (as download_fetch or score_deck_create gives it, e.g. \"20261215-093000-1a2b3c\").");
        string download = Path.Combine(jobs.DownloadsFolder, id!), score = Path.Combine(ScoreDeck.ScoresFolder(root), id!);
        bool isDownload = Directory.Exists(download), isScore = Directory.Exists(score);
        if (isDownload && isScore) throw new McpException($"'{id}' names both a download and a drawn score; nothing was added.");
        if (isDownload)
        {
            string file = Path.Combine(download, "download.pptx");
            using var note = JsonDocument.Parse(DataRoot.ReadJson(Path.Combine(download, "source.json")));
            string url = note.RootElement.GetProperty("url").GetString()!, sha = note.RootElement.GetProperty("sha256").GetString()!;
            byte[]? bytes = File.Exists(file) && new FileInfo(file).Length <= Downloader.MaxBytes ? DataRoot.ReadShared(file) : null;
            if (bytes is null || bytes.LongLength > Downloader.MaxBytes || JobStore.Sha(bytes) != sha)
                throw new McpException($"The download {id} changed or is gone since it was fetched; nothing was added. Fetch it again.");
            var (problem, _) = PackageCheck.Check(bytes, out string? detail);
            if (detail is not null) jobs.LogDetail("library_add", file, detail);
            if (problem is not null) throw new McpException($"The download {id} does not pass the file check now: {problem} Nothing was added.");
            return (bytes, url, null, file);
        }
        if (isScore)
        {
            using var deck = JsonDocument.Parse(DataRoot.ReadJson(Path.Combine(score, "deck.json")));
            string? Property(string name) => deck.RootElement.EnumerateObject().FirstOrDefault(p => p.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) is
                { Value.ValueKind: JsonValueKind.String } p ? p.Value.GetString() : null;
            string name = Property("fileName") ?? "";
            string file = Path.Combine(score, name);
            if (name.Length == 0 || name != Path.GetFileName(name) || !File.Exists(file))
                throw new McpException($"The drawn score {id} has no deck file (deck.json names '{name}'); nothing was added.");
            if (new FileInfo(file).Length > Downloader.MaxBytes)
                throw new McpException($"The drawn score {id}'s deck is larger than {Downloader.MaxBytes / (1024 * 1024)} MB; nothing was added.");
            // The check recorded now for the MusicXML the deck was drawn from (score_compare may have run after the draw),
            // else the one deck.json kept.
            return (DataRoot.ReadShared(file), $"drawn from the score {id}",ScoreCheck.Describe(root, Property("sourceSha256")) ?? Property("check") ?? ScoreCheck.None, file);
        }
        throw new McpException($"There is no download or drawn score '{id}' (downloads are deleted after backupDays). Nothing was added.");
    }

    // Created new in one step (FileMode.CreateNew): an existing file is never replaced, with no gap between a check and the write.
    private static void WriteNew(string target, byte[] bytes, string fileName, string folder)
    {
        FileStream stream;
        try { stream = new FileStream(target, FileMode.CreateNew, FileAccess.Write, FileShare.None); }
        catch (IOException) when (File.Exists(target))
        {
            throw new McpException($"'{fileName}' already exists in {folder}; a library file is never overwritten. Ask the operator whether to use " +
                                   "the file that is there, or choose another name. Nothing was added.");
        }
        try
        {
            using (stream)
            {
                stream.Write(bytes);
                stream.Flush(true);
            }
        }
        catch
        {
            File.Delete(target); // the server created it a moment ago
            throw;
        }
    }

    private static string WriteRecord(string folder, string target, string job, string id, string sha, string source, string? check)
    {
        string record = Path.Combine(folder, $"{DateTime.Now:yyyyMMdd-HHmmss}-{Path.GetFileNameWithoutExtension(target)}.json");
        var note = new { file = target, added = DateTimeOffset.Now, job, id, source, sha256 = sha, check, operatorApproved = true };
        byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(note, NoteJson);
        var stream = new FileStream(record, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        try
        {
            using (stream) stream.Write(bytes);
        }
        catch
        {
            File.Delete(record); // created a moment ago by this call
            throw;
        }
        return record;
    }

    [McpServerTool(Name = "service_file_add", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
    [Description("Copies ONE file as a NEW file into the service folder of a list: the folder the operator named as serviceFolder in the " +
                 "list's recipe .json (recipe_get gives it; without it the tool is refused: the operator sets it, never this server). It is the " +
                 "same folder every year; the first folder of target must be this year or next year by this PC's clock, as four digits (the recipe says which; ask when it is not " +
                 "clear), anything else is refused. target: the path in the folder, sub-folders are made (e.g. " +
                 "\"2027\\성탄예배-1부.pptx\"), or a full path inside it, with the source's extension. Taken: .pptx, .txt, .jpg, .jpeg, .png, .hwp, " +
                 ".hwpx, .pdf and the sound and video files the app plays, of any size (a large video takes a while; a .pptx over 2 GB can " +
                 "be read, but pptx_edit and pptx_render refuse it). An existing name, also one that only looks the same, is refused, never overwritten: ask the " +
                 "operator. Also refused: too little free space on the drive, an empty source, one another program has open for writing or that changes during the copy, a target outside the folder or through a link, a name with characters nobody sees, an app's Admin folder, a hymn or song library folder, a source on the network, " +
                 "and one in Admin\\Mcp other than a drawn score's deck or a download that passes its check. Show the operator source and target " +
                 "first; operatorApproved must be true. With the same job id the writing tools may then change this file without an editableFiles " +
                 "entry for 30 days, as long as nobody else changed it; after that and in another job editableFiles decides. backup_restore of the job does not delete it. It changes no existing file, so it works while a show is on " +
                 "air, but a file over 64 MB is refused then: copy it after the service. Leave job out on the first change of a service preparation; the answer gives the job id. Pass that id to every later " +
                 "change of the same preparation.")]
    public ServiceFileAddResult ServiceFileAdd(
        [Description("The list name, e.g. 04.성탄예배.")] string list,
        [Description("Full path of the file to copy, on a drive of this PC.")] string source,
        [Description("The new file's path in the list's service folder, or its full path inside that folder.")] string target,
        [Description("True only when the operator approved copying this file to this place.")] bool operatorApproved,
        [Description("The job id of this preparation, or leave out to start one.")] string? job = null) =>
        jobs.Run("service_file_add", job, target, () =>
        {
            if (!operatorApproved)
                throw new McpException("The operator has to approve this copy first: show the source and the target and call again with " +
                                       "operatorApproved true only after they said yes. Nothing was added.");
            string folder = jobs.ServiceFolder(list);
            string file = ServiceTarget(folder, target);
            var (from, note, checkedSha) = ServiceSource(source);
            if (!Path.GetExtension(file).Equals(Path.GetExtension(source), StringComparison.OrdinalIgnoreCase))
                throw new McpException($"'{target}' must end in {Path.GetExtension(source)} as its source does. Nothing was added.");
            return AddNew(list, folder, file, target, note, new FileInfo(from).Length, job, () => JobStore.CopyNew(from, file, checkedSha, DuringCopy));
        }, "was not added");

    [McpServerTool(Name = "picture_deck_create", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
    [Description("Makes a NEW 16:9 .pptx of pictures, one slide each in the order given, in the service folder of a list, by the rules of service_file_add " +
                 "(serviceFolder, the folder of this year or next year, an existing name refused, the same job may then change the file for 30 days). Neither app has a picture row: this is how a picture " +
                 "goes into a list, as a {\"kind\": \"powerpoint\"} row of service_list_save with the path of the answer. Each picture stands whole on a black slide with a margin, with its own proportions, and at most " +
                 "two lines of caption under it. The pictures are the files the operator named (JPEG or PNG on this PC), never ones searched for; a caption only when the operator or the manuscript gives one. As in pptx_edit a photo is " +
                 "turned upright, one longer than 3840 pixels made smaller, its EXIF left out; a damaged or half-downloaded picture, another format, a caption over two lines and pictures of more than 2 GB together are refused, and then nothing is made. " +
                 "Show the operator the pictures, captions and target first; operatorApproved must be true. PowerPoint is not needed; look at the result with pptx_render. " +
                 "Leave job out on the first change of a service preparation; pass the id of the answer to every later change of the same preparation.")]
    public PictureDeckResult PictureDeckCreate(
        [Description("The list name, e.g. 04.성탄예배.")] string list,
        [Description("The pictures in order: {\"picture\": full path, \"caption\"?, \"altText\"?}.")] DeckPicture[] pictures,
        [Description("The new .pptx's path in the list's service folder (e.g. \"2027\\성탄 사진.pptx\"), or its full path inside that folder.")] string target,
        [Description("True only when the operator approved making this file of these pictures at this place.")] bool operatorApproved,
        [Description("The job id of this preparation, or leave out to start one.")] string? job = null) =>
        jobs.Run("picture_deck_create", job, target, () =>
        {
            if (!operatorApproved)
                throw new McpException("The operator has to approve this deck first: show the pictures, their captions and the target and call again with " +
                                       "operatorApproved true only after they said yes. Nothing was added.");
            if (pictures is null or { Length: 0 }) throw new McpException("No pictures given. Nothing was added.");
            if (Array.IndexOf(pictures, null) is >= 0 and var empty) throw new McpException($"Picture {empty + 1} is empty (null); each entry is {{\"picture\": full path, \"caption\"?, \"altText\"?}}. Nothing was added.");
            string folder = jobs.ServiceFolder(list);
            string file = ServiceTarget(folder, target);
            if (!Path.GetExtension(file).Equals(".pptx", StringComparison.OrdinalIgnoreCase)) throw new McpException($"'{target}' must end in .pptx. Nothing was added.");
            // The sizes first: every picture is in memory until its deck is written.
            long bytes = DeckLimits.PictureBytes(pictures.Select(p => p.Picture));
            RefuseLargeOnAir(bytes);
            jobs.Limits.RefuseTooLarge(file, 0, bytes);
            RenderTools.RemoveOld("made-*");
            jobs.Limits.RefuseNoRoom("this deck", "Nothing was added.", bytes > jobs.Limits.Large, (RenderTools.RenderRoot, bytes));
            string work = Directory.CreateDirectory(Path.Combine(RenderTools.RenderRoot, "made-" + Guid.NewGuid().ToString("N")[..8])).FullName, made = Path.Combine(work, "deck.pptx");
            try
            {
                var (readBack, changes) = PictureDeck.Make(made, pictures, ScoreDeck.ScoresFolder(root), jobs.Limits);
                var added = AddNew(list, folder, file, target, "picture_deck_create: " + string.Join("; ", pictures.Select(p => p.Picture)), new FileInfo(made).Length, job,
                    () => JobStore.CopyNew(made, file, null, null));
                return new PictureDeckResult(added.Path, added.Job, added.Size, added.Sha256, readBack.Slides.Count, changes, added.Note);
            }
            finally { Delete(work); }
        }, "was not made");

    private void RefuseLargeOnAir(long length)
    {
        if (jobs.OnAir() && length > jobs.Limits.Large)
            throw new McpException($"A show is on air, and a copy of a file over {jobs.Limits.Large / (1024 * 1024)} MB may disturb it (the disk). Copy it after the service. Nothing was added.");
    }

    // The rules of a new file in a service folder, whatever makes it: its name is free, the drive has room, and when a step
    // fails only what this call made goes again. length: what write is going to write; source: what the job records.
    private ServiceFileAddResult AddNew(string list, string folder, string file, string target, string source, long length, string? job, Func<(long Size, string Sha)> write)
    {
        jobs.HoldFile(file);
        if (Path.Exists(file))
            throw new McpException($"'{file}' already exists; a file in the service folder is never overwritten. Ask the operator whether to use the " +
                                   "file that is there, or choose another name. Nothing was added.");
        RefuseLargeOnAir(length);
        jobs.Limits.RefuseNoRoom("this copy", "Nothing was added.", large: true, (file, length));
        var left = jobs.LeftOver(Path.GetDirectoryName(file)!);
        string jobId = jobs.UseJob(job);
        jobs.CheckJob(jobId);
        long size = 0;
        string? sha = null;
        var made = new List<string>(); // the folders this call makes, the deepest first
        for (string at = Path.GetDirectoryName(file)!; !Directory.Exists(at); at = Path.GetDirectoryName(at)!) made.Add(at);
        bool written = false;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            (size, sha) = write();
            written = true;
            AfterAddedFileWritten?.Invoke(file);
            jobs.RecordAdded(jobId, file, sha, source, list);
        }
        catch (Exception ex)
        {
            try
            {
                // Only what this call made goes again: its file while it still has the copied bytes, its folders while empty.
                if (written && File.Exists(file) && JobStore.ShaOf(file) == sha) File.Delete(file);
                foreach (string empty in made.Where(Directory.Exists)) Directory.Delete(empty);
            }
            catch (Exception failed) when (failed is IOException or UnauthorizedAccessException) { }
            if (written && File.Exists(file))
                throw new McpException($"'{target}' IS in the service folder now ({file}) and could not be removed again, but the job does not list it: " +
                                       $"{ex.Message} Tell the operator: remove it by hand, or keep it.");
            throw;
        }
        string? large = !Path.GetExtension(file).Equals(".pptx", StringComparison.OrdinalIgnoreCase) || size <= jobs.Limits.Large ? null
            : size > jobs.Limits.Edited ? "This deck is over 2 GB: it can be read and go into a list, but pptx_edit and pptx_render refuse it."
            : "This deck is over 64 MB: every tool takes it, but an edit and a picture of it take longer, and its first edit in a job keeps a full copy.";
        string? halves = left.Count == 0 ? null : $"Left over from a copy or an edit that was cut off: {string.Join(", ", left)}. No tool uses them; the operator may delete them.";
        return new ServiceFileAddResult(file, jobId, size, sha, source, string.Join(" ", new[] { large, halves }.OfType<string>()) is { Length: > 0 } both ? both : null);
    }

    // The full path of the new file: written plainly (no "..", nothing Windows would read as another name), in the folder and
    // not through a link.
    private string ServiceTarget(string folder, string target)
    {
        string home = Nfc(folder), given = Nfc(Path.Combine(folder, (target ?? "").Replace('/', Path.DirectorySeparatorChar)));
        DataRoot.CheckLocalPath(given);
        string full = Path.GetFullPath(given);
        if (!JobStore.IsUnder(full, home)) throw new McpException($"'{target}' is not inside the service folder {folder}. Nothing was added.");
        if (full != given || Path.GetFileNameWithoutExtension(full).Length == 0 || !Path.GetRelativePath(home, full).Split(Path.DirectorySeparatorChar).All(IsPlainName))
            throw new McpException($"'{target}' is not a plain path of a new file in {folder}: no \"..\", no device name (CON, NUL, COM1…), no folder or file " +
                                   "name with a leading or trailing space or dot, e.g. \"2027\\성탄예배-1부.pptx\". Nothing was added.");
        string[] names = Path.GetRelativePath(home, full).Split(Path.DirectorySeparatorChar);
        if (names.Any(name => name.EnumerateRunes().Any(Unseen)))
            throw new McpException($"'{target}' has a character that cannot be seen (a zero-width or direction mark, a filler, a control character, a space that is not the plain " +
                                   "one): the operator could not tell it from another name. Write the name without it. Nothing was added.");
        full = Path.Combine(folder, Path.Combine(names)); // the folder as it is on the disk, the new names composed (NFC)
        if (JobStore.YearFolderProblem(full, folder, jobs.Now()) is { } problem)
            throw new McpException($"{problem} The list's recipe says which year (04.송구영신: the new year; 04.성탄예배: the year of the service); ask when it is not clear. Nothing was added.");
        jobs.RefuseClosedFolder(full, full);
        if (JobStore.InAppAdmin(JobStore.RealPath(full))) throw new McpException($"'{target}' is in an app's Admin folder; no file is put there. Nothing was added.");
        if (JobStore.LinkUnder(full, folder) is { } link)
            throw new McpException($"'{target}' goes through '{link}', which is a link to another place. Nothing was added.");
        // A name on the disk that is the same but not composed (from a Mac) is another name to Windows and the same one to the operator.
        string at = folder;
        foreach (string name in names)
        {
            if (Directory.Exists(at) && Directory.EnumerateFileSystemEntries(at).FirstOrDefault(there => Path.GetFileName(there) is var other
                    && !other.Equals(name, StringComparison.OrdinalIgnoreCase) && Nfc(other).Equals(name, StringComparison.OrdinalIgnoreCase)) is { } twin)
                throw new McpException($"'{twin}' already exists under a name that looks the same; no second one is made beside it. Ask the operator whether to use " +
                                       "the one that is there, or choose another name. Nothing was added.");
            at = Path.Combine(at, name);
        }
        return full;
    }

    // Composed Hangul and accents, so names that look the same are the same; half a character becomes U+FFFD.
    private static string Nfc(string text) => string.Concat(text.EnumerateRunes()).Normalize();

    // (the named ones are letters and marks that show nothing: combining joiner, Hangul fillers, empty braille cell, variation selector)
    private static bool Unseen(Rune rune) => rune == Rune.ReplacementChar || rune.Value is 0x034F or 0x115F or 0x1160 or 0x2800 or 0x3164 or 0xFE0F or 0xFFA0 || rune.Value != ' ' && Rune.GetUnicodeCategory(rune) is UnicodeCategory.Format
        or UnicodeCategory.Control or UnicodeCategory.SpaceSeparator or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator;

    // The file to copy, what the job records as its source, and for a file of the server's own folder the hash it was checked with.
    private (string File, string From, string? CheckedSha) ServiceSource(string source)
    {
        DataRoot.CheckFile(source, [".pptx", ".txt", ".jpg", ".jpeg", ".png", ".hwp", ".hwpx", ".pdf", .. SourceFileExtensions.Media(root.Path)]);
        string full = Path.GetFullPath(source);
        if (new FileInfo(full).Length == 0) throw new McpException($"'{source}' is empty (0 bytes; a copy or download that was cut off?). Nothing was added.");
        if (JobStore.LinkProblem(full) is { } link) throw new McpException($"'{source}' {link}. Nothing was added.");
        if (JobStore.InServerFolder(full))
        {
            string id = Path.GetFileName(Path.GetDirectoryName(full))!;
            if (JobStore.IsUnder(full, jobs.McpFolder) && Id.IsMatch(id) && Source(id) is var own && own.File.Equals(full, StringComparison.OrdinalIgnoreCase))
                return (full, own.Source, JobStore.Sha(own.Bytes));
            throw new McpException($"'{source}' is in a server's own folder (Admin\\Mcp); only a drawn score's deck and a download are taken from there. Nothing was added.");
        }
        return (full, full, null);
    }
}
