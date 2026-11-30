using System;
using System.Formats.Tar;
using System.IO;
using System.IO.Compression;
using System.Threading;
using System.Threading.Tasks;

namespace Axicultus.Wpf.Captions;

/// <summary>
/// Kiwi, the Korean morphological analyzer the OCR helper sets words apart with (a057): its library and model, of one
/// release, fetched once from that release into a folder both apps share. Until they are there the lyrics are read
/// with Windows OCR, which reads word spaces itself.
/// </summary>
internal static class KiwiModel
{
    private const string Version = "0.25.0", Release = "https://github.com/bab2min/Kiwi/releases/download/v" + Version + "/";
    private const string Library = "kiwi_win_x64_v" + Version + ".zip", Model = "kiwi_model_v" + Version + "_base.tgz";

    private static readonly ModelFiles.Remote[] Archives =
    [
        new(Library, Release + Library, 39222663, "F7F38F04DCBA1B5192C7BCC16E9D948620D44E603E80D296DB0A5B60DC756D85"),
        new(Model, Release + Model, 87967198, "2B32096CE9F48DA6AAAF486DB01FF46834E7E3DCB92F507879D35E3D2180A2DC"),
    ];

    /// <summary>%LOCALAPPDATA%\Axicultus\Kiwi\(version): kiwi.dll and the model's files side by side.</summary>
    internal static string Folder { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Axicultus", "Kiwi", Version);

    // Written last: a folder without it was not finished.
    private static string Mark => Path.Combine(Folder, "ready");

    internal static bool Ready => File.Exists(Mark);

    private static Task? _fetching;

    /// <summary>Starts fetching Kiwi when it is not there (once a run of the app); a failure is told through failed.</summary>
    internal static void FetchInBackground(Action<Exception> failed)
    {
        if (Ready || Interlocked.CompareExchange(ref _fetching, Task.CompletedTask, null) != null) return;
        _fetching = Task.Run(async () =>
        {
            try { await FetchAsync(CancellationToken.None); }
            catch (Exception error) { failed(error); }
        });
    }

    /// <summary>Fetches the release's two archives (about 120 MB) and takes the library and the model's files out of them.</summary>
    internal static async Task FetchAsync(CancellationToken cancellation)
    {
        if (Ready) return;
        await ModelFiles.FetchAsync(Folder, Archives, null, cancellation);
        using (var zip = ZipFile.OpenRead(Path.Combine(Folder, Library)))
            (zip.GetEntry("lib/kiwi.dll") ?? throw new InvalidDataException("kiwi.dll is not in the archive.")).ExtractToFile(Path.Combine(Folder, "kiwi.dll"), true);
        await using (var packed = File.OpenRead(Path.Combine(Folder, Model)))
        await using (var unpacked = new GZipStream(packed, CompressionMode.Decompress))
        await using (var tar = new TarReader(unpacked))
            while (await tar.GetNextEntryAsync(false, cancellation) is { } entry)
            {
                // (the model's own files only, by their names: no path of the archive is followed)
                if (entry.EntryType is not (TarEntryType.RegularFile or TarEntryType.V7RegularFile) || !entry.Name.StartsWith("models/cong/base/", StringComparison.Ordinal)) continue;
                await entry.ExtractToFileAsync(Path.Combine(Folder, Path.GetFileName(entry.Name)), true, cancellation);
            }
        await File.WriteAllTextAsync(Mark, Version, cancellation);
        File.Delete(Path.Combine(Folder, Library));
        File.Delete(Path.Combine(Folder, Model));
    }
}
