using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;

namespace Axicultus.Wpf.Captions;

/// <summary>Model files fetched once, on first use, into a folder of the PC (a056, a057).</summary>
internal static class ModelFiles
{
    /// <summary>A file to fetch: its name in the folder, where from, its size, and its SHA-256 (a fetched file that is not the one the feature was tried with is not kept).</summary>
    internal readonly record struct Remote(string Name, string Url, long Size, string Hash);

    /// <summary>Fetches the files not in the folder yet; fetched tells the part of them fetched so far (0 to 1).</summary>
    internal static async Task FetchAsync(string folder, IReadOnlyList<Remote> files, IProgress<double>? fetched, CancellationToken cancellation)
    {
        Directory.CreateDirectory(folder);
        long total = 0, done = 0;
        foreach (var file in files) if (!File.Exists(Path.Combine(folder, file.Name))) total += file.Size;
        if (total == 0) return;
        using var http = new HttpClient { Timeout = Timeout.InfiniteTimeSpan };
        var buffer = new byte[1 << 16];
        foreach (var (name, url, _, hash) in files)
        {
            string path = Path.Combine(folder, name), part = path + ".part";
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
                    fetched?.Report(Math.Min(1, (double)(done += read) / total));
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
