using System;
using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;

namespace Axicultus.Wpf.Captions;

/// <summary>
/// The model files the singing tracker reads (a056): fetched once, on first use, into a folder both apps share. A file
/// copied there by hand (a PC without internet) is used as it is.
/// </summary>
internal static class SingingModels
{
    internal const string Speech = "model.int8.onnx", Tokens = "tokens.txt", Vad = "silero_vad.onnx";

    private const string SenseVoice = "https://huggingface.co/csukuangfj/sherpa-onnx-sense-voice-zh-en-ja-ko-yue-2024-07-17/resolve/main/";

    // (name, where from, size, SHA-256: a fetched file that is not the one the feature was tried with is not kept)
    private static readonly (string Name, string Url, long Size, string Hash)[] Files =
    [
        (Vad, "https://github.com/k2-fsa/sherpa-onnx/releases/download/asr-models/silero_vad.onnx", 643854,
            "9E2449E1087496D8D4CABA907F23E0BD3F78D91FA552479BB9C23AC09CBB1FD6"),
        (Tokens, SenseVoice + Tokens, 315894, "F449EB28DC567533D7FA59BE34E2ABCA8784F771850C78A47FB731A31429A1DC"),
        (Speech, SenseVoice + Speech, 239233841, "C71F0CE00BEC95B07744E116345E33D8CBBE08CEF896382CF907BF4B51A2CD51"),
    ];

    /// <summary>%LOCALAPPDATA%\Axicultus\Singing.</summary>
    internal static string Folder { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Axicultus", "Singing");

    /// <summary>Fetches the files not there yet; fetched tells the part of them fetched so far (0 to 1).</summary>
    internal static async Task EnsureAsync(IProgress<double> fetched, CancellationToken cancellation)
    {
        Directory.CreateDirectory(Folder);
        long total = 0, done = 0;
        foreach (var file in Files) if (!File.Exists(Path.Combine(Folder, file.Name))) total += file.Size;
        if (total == 0) return;
        using var http = new HttpClient { Timeout = Timeout.InfiniteTimeSpan };
        var buffer = new byte[1 << 16];
        foreach (var (name, url, _, hash) in Files)
        {
            string path = Path.Combine(Folder, name), part = path + ".part";
            if (File.Exists(path)) continue;
            using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            using (var response = await http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, cancellation))
            {
                response.EnsureSuccessStatusCode();
                await using var source = await response.Content.ReadAsStreamAsync(cancellation);
                await using var target = File.Create(part);
                for (int read; (read = await source.ReadAsync(buffer, cancellation)) > 0;)
                {
                    await target.WriteAsync(buffer.AsMemory(0, read), cancellation);
                    sha.AppendData(buffer, 0, read);
                    fetched.Report(Math.Min(1, (double)(done += read) / total));
                }
            }
            if (!Convert.ToHexString(sha.GetHashAndReset()).Equals(hash, StringComparison.OrdinalIgnoreCase))
            {
                File.Delete(part);
                throw new InvalidDataException($"{name}: not the expected file.");
            }
            File.Move(part, path, overwrite: true);
        }
    }
}
