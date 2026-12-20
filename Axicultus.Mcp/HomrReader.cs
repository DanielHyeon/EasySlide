using System.Collections.Concurrent;
using System.ComponentModel;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json.Nodes;

namespace Axicultus.Mcp;

/// <summary>homr's reading of a score picture: Measures with pitch, duration and ties only (no lyrics, chords, dynamics or
/// volta numbers). Flagged lists the bars whose length does not fit the time signature. Problem says why there is no
/// reading (homr not installed, the picture not read, the time limit), and then Measures is empty.</summary>
public sealed record ScoreReading(string Image, string Sha256, string Engine, double? Seconds, bool Cached, int MeasureCount,
    IReadOnlyList<int> Flagged, IReadOnlyList<ScoreMeasure> Measures, string? Problem)
{
    [System.Text.Json.Serialization.JsonIgnore] public MusicXmlScore? Score { get; init; }
}

/// <summary>Runs homr (a separate program, AGPL-3.0; its code is not part of this repository) on a copy of a picture:
/// <c>python.exe -I -m homr.main --no-title &lt;copy&gt;</c> on the CPU. The copy is black and white (<see cref="ScorePage.ForHomr"/>).</summary>
public static class HomrReader
{
    public const long MaxImageBytes = 20L * 1024 * 1024;
    public static readonly TimeSpan TimeLimit = TimeSpan.FromMinutes(5);
    public static readonly string[] ImageExtensions = [".png", ".jpg", ".jpeg", ".bmp", ".tif", ".tiff"];

    // The six model files homr 1.0.0 needs on the CPU (homr.main.download_weights). If one is missing homr would download
    // it, so the server does not start homr then.
    internal static readonly string[] Models =
    [
        @"homr\segmentation\segnet_308-3296ccd40960f90ca6ab9c035cca945675d30a0f.onnx",
        @"homr\transformer\encoder_pytorch_model_617-b37c78a93962ecd3b4d64c17c1e4e9452e695497.onnx",
        @"homr\transformer\decoder_pytorch_model_617-b37c78a93962ecd3b4d64c17c1e4e9452e695497.onnx",
        @"homr\staff_relations\staff_relations_pdmx2-cc40992a36690003f7ed2bebe197016f19242fa6.onnx",
        @"homr\staff_relations\staff_pieces_h1-165e413e0edb2d8d2486e2bface8f345e6641ec9.onnx",
        @"homr\number_recognition\numbers_v1.onnx",
    ];

    // Internal: tests put a reading in it to compare without the engine.
    internal static readonly ConcurrentDictionary<string, ScoreReading> Cache = new(StringComparer.OrdinalIgnoreCase);
    private static readonly SemaphoreSlim OneAtATime = new(1);

    /// <summary>Settings key homrFolder in Admin\Mcp\service-prep.json, else %LOCALAPPDATA%\Axicultus\Engines\homr-1.0.0.</summary>
    public static string EngineFolder(DataRoot root) =>
        Setting(root, "homrFolder") ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Axicultus", "Engines", "homr-1.0.0");

    /// <summary>A text setting of Admin\Mcp\service-prep.json (name case ignored, environment variables expanded), or null.</summary>
    internal static string? Setting(DataRoot root, string name) =>
        SettingNode(root, name) is JsonValue v && v.TryGetValue(out string? value) && !string.IsNullOrWhiteSpace(value)
            ? Environment.ExpandEnvironmentVariables(value) : null;

    /// <summary>A setting of Admin\Mcp\service-prep.json as written (name case ignored), or null.</summary>
    internal static JsonNode? SettingNode(DataRoot root, string name) =>
        File.Exists(root.SettingsFile)
            ? JsonNode.Parse(DataRoot.ReadJson(root.SettingsFile), new JsonNodeOptions { PropertyNameCaseInsensitive = true }, new() { CommentHandling = System.Text.Json.JsonCommentHandling.Skip, AllowTrailingCommas = true })?[name]
            : null;

    /// <summary>Why the engine folder cannot run homr without a download, or null when it can.</summary>
    public static string? EngineProblem(string engine)
    {
        if (DataRoot.LocalPathProblem(engine) is { } problem) return $"homr is not installed: the engine folder {problem}";
        string python = Path.Combine(engine, "python", "python.exe");
        if (!File.Exists(python)) return $"homr is not installed: there is no {python}. Make the engine with tools\\HomrEngine\\Install-HomrEngine.ps1 -Destination \"{engine}\", or name another folder as homrFolder in Admin\\Mcp\\service-prep.json.";
        string sitePackages = Path.Combine(engine, "python", "Lib", "site-packages");
        if (!File.Exists(Path.Combine(sitePackages, "homr", "main.py"))) return $"homr is not installed: {engine} has Python but no homr package.";
        var missing = Models.Where(m => !File.Exists(Path.Combine(sitePackages, m))).ToList();
        return missing.Count == 0 ? null : $"homr is not installed completely: {engine} lacks {string.Join(", ", missing)} (homr would download it; the server does not let it).";
    }

    /// <summary>The arguments homr is run with, for the copy of the picture. -X utf8 because -I ignores PYTHONUTF8.</summary>
    internal static string[] Arguments(string image) => ["-I", "-X", "utf8", "-m", "homr.main", "--no-title", image];

    /// <param name="limit">The time limit (tests shorten it), else <see cref="TimeLimit"/>.</param>
    /// <param name="arguments">The arguments for python.exe (tests run a stand-in), else <see cref="Arguments"/>.</param>
    public static async Task<ScoreReading> ReadAsync(string imagePath, string engine, CancellationToken token,
        TimeSpan? limit = null, Func<string, string[]>? arguments = null)
    {
        DataRoot.CheckFile(imagePath, ImageExtensions);
        var size = new FileInfo(imagePath).Length;
        if (size > MaxImageBytes) throw new ModelContextProtocol.McpException($"'{imagePath}' is {size / (1024 * 1024)} MB; a score picture may be at most {MaxImageBytes / (1024 * 1024)} MB.");
        byte[] bytes = DataRoot.ReadShared(imagePath);
        string sha = Convert.ToHexStringLower(SHA256.HashData(bytes));
        string key = sha + "|" + Path.GetFullPath(engine);
        if (Cache.TryGetValue(key, out var known)) return known with { Image = imagePath, Cached = true };
        if (EngineProblem(engine) is { } problem) return Nothing(imagePath, sha, engine, problem);

        return await InFolderAsync(async folder =>
        {
            // homr writes its result and a teaser picture beside the picture it reads: it gets a copy in a folder of its own.
            string copy = Path.Combine(folder, "in" + Path.GetExtension(imagePath).ToLowerInvariant());
            try { (copy, bytes) = (Path.ChangeExtension(copy, ".png"), ScorePage.Load(bytes).AsPage().ForHomr(ScoreTranscriber.Level, margins: true).Png()); }
            catch (ModelContextProtocol.McpException) { }   // homr says itself what it cannot open
            await File.WriteAllBytesAsync(copy, bytes, token).ConfigureAwait(false);
            var watch = Stopwatch.StartNew();
            var time = limit ?? TimeLimit;
            var (exit, error) = await RunAsync(Path.Combine(engine, "python", "python.exe"), (arguments ?? Arguments)(copy), folder, time, token).ConfigureAwait(false);
            double seconds = Math.Round(watch.Elapsed.TotalSeconds, 1);
            if (exit is null) return Nothing(imagePath, sha, engine, NotFinished(time), seconds);
            string output = Path.ChangeExtension(copy, ".musicxml");
            if (exit != 0 || !File.Exists(output))
                return Nothing(imagePath, sha, engine, $"homr could not read the picture (exit code {exit}): {Tail(error)}", seconds);
            MusicXmlScore score;
            try { score = MusicXmlScore.Read(output); }
            catch (Exception ex) when (ex is ModelContextProtocol.McpException or System.Xml.XmlException or InvalidDataException or OverflowException)
            {
                return Nothing(imagePath, sha, engine, $"homr wrote a MusicXML that cannot be read: {ex.Message}", seconds);
            }
            var reading = new ScoreReading(imagePath, sha, engine, seconds, false, score.Measures.Count,
                score.Measures.Where(m => m.BeatsDiffer == true).Select(m => m.Index).ToList(), score.Measures, null) { Score = score };
            Cache[key] = reading;
            return reading;
        }, token).ConfigureAwait(false);
    }

    /// <summary>One run of homr over several pictures: for each what homr wrote (null when it could not read it), and the
    /// staffs it found, top to bottom, as parts of the picture's height.</summary>
    internal static Task<List<(byte[] MusicXml, List<(double Top, double Bottom)> Staffs)?>> ReadPagesAsync(IReadOnlyList<byte[]> pictures, string engine, CancellationToken token) =>
        InFolderAsync(async folder =>
        {
            string pages = Directory.CreateDirectory(Path.Combine(folder, "pages")).FullName;
            for (int i = 0; i < pictures.Count; i++) await File.WriteAllBytesAsync(Path.Combine(pages, $"{i}.png"), pictures[i], token).ConfigureAwait(false);
            var (exit, error) = await RunAsync(Path.Combine(engine, "python", "python.exe"),
                ["-I", "-X", "utf8", "-m", "homr.main", "--no-title", "--write-staff-positions", pages], folder, TimeLimit, token).ConfigureAwait(false);
            if (exit is null) throw new ModelContextProtocol.McpException(NotFinished(TimeLimit));
            if (exit != 0) throw new ModelContextProtocol.McpException($"homr could not read the picture (exit code {exit}): {Tail(error)}");
            var read = new List<(byte[], List<(double, double)>)?>();
            for (int i = 0; i < pictures.Count; i++)
            {
                string output = Path.Combine(pages, $"{i}.musicxml"), staffs = Path.Combine(pages, $"{i}.txt");
                if (!File.Exists(output) || !File.Exists(staffs)) { read.Add(null); continue; }
                read.Add((await File.ReadAllBytesAsync(output, token).ConfigureAwait(false), [.. File.ReadLines(staffs).Select(l => l.Split(' ', StringSplitOptions.RemoveEmptyEntries))
                    .Where(f => f.Length == 5).Select(f => f.Select(n => double.Parse(n, System.Globalization.CultureInfo.InvariantCulture)).ToArray())
                    .Select(f => (f[2] - f[4] / 2, f[2] + f[4] / 2)).Order()]));
            }
            return read;
        }, token);

    private static string NotFinished(TimeSpan time) =>
        $"homr did not finish within {(time.TotalMinutes >= 1 ? $"{time.TotalMinutes:0} minutes" : $"{time.TotalSeconds:0.#} seconds")}; it was stopped.";

    // Work in a temporary folder, one at a time (homr uses every core); the folder is deleted after it.
    private static async Task<T> InFolderAsync<T>(Func<string, Task<T>> work, CancellationToken token)
    {
        await OneAtATime.WaitAsync(token).ConfigureAwait(false);
        DirectoryInfo? folder = null;
        try
        {
            // Inside the try: if the folder cannot be made, the turn is still given back.
            folder = Directory.CreateTempSubdirectory("axicultus-homr-");
            return await work(folder.FullName).ConfigureAwait(false);
        }
        finally
        {
            OneAtATime.Release();
            if (folder is not null) DeleteFolder(folder.FullName);
        }
    }

    private static ScoreReading Nothing(string image, string sha, string engine, string problem, double? seconds = null)
        => new(image, sha, engine, seconds, false, 0, [], [], problem);

    /// <summary>Exit code and the end of standard error; exit code null when the time limit stopped homr (its whole process
    /// tree, and nothing else).</summary>
    private static async Task<(int? Exit, string Error)> RunAsync(string python, string[] arguments, string folder, TimeSpan timeLimit, CancellationToken token)
    {
        var start = new ProcessStartInfo(python)
        {
            UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = folder,
            RedirectStandardOutput = true, RedirectStandardError = true, RedirectStandardInput = true,
            StandardOutputEncoding = System.Text.Encoding.UTF8, StandardErrorEncoding = System.Text.Encoding.UTF8
        };
        foreach (string argument in arguments) start.ArgumentList.Add(argument);
        using var process = new Process { StartInfo = start };
        try { process.Start(); }
        catch (Win32Exception ex) { throw new IOException($"{python} cannot be started: {ex.Message}", ex); }
        process.StandardInput.Close();
        var stdout = process.StandardOutput.BaseStream.CopyToAsync(Stream.Null, token);
        var stderr = process.StandardError.ReadToEndAsync(token);
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(token);
        limit.CancelAfter(timeLimit);
        try { await process.WaitForExitAsync(limit.Token).ConfigureAwait(false); }
        catch (OperationCanceledException)
        {
            try { process.Kill(entireProcessTree: true); } catch (InvalidOperationException) { }
            await process.WaitForExitAsync(CancellationToken.None).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            return (null, "");
        }
        await stdout.ConfigureAwait(false);
        return (process.ExitCode, await stderr.ConfigureAwait(false));
    }

    private static string Tail(string text)
    {
        var lines = text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return string.Join(" | ", lines.TakeLast(4));
    }

    internal static void DeleteFolder(string folder)
    {
        for (int attempt = 1; ; attempt++)
        {
            try { if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true); return; }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                if (attempt >= 10) { Console.Error.WriteLine($"Axicultus.Mcp: could not delete {folder}: {ex.Message}"); return; }
                Thread.Sleep(200);
            }
        }
    }
}
