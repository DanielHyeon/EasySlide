using Xunit;

namespace Axicultus.Mcp.Tests;

/// <summary>Reads real score pictures into MusicXML, for a comparison outside the tests (a099). Only when
/// AXICULTUS_READ_TRIAL names a folder: every picture under pics\ is read into out\ (the MusicXML, and a text file with the
/// doubts). homr's readings are kept under homr\, so a second run only places words and chords again. Uses AXICULTUS_HOMR,
/// AXICULTUS_OCR (the folder of Axicultus.Ocr.exe) and the song database of AXICULTUS_READ_ROOT (a copy of the working folder).</summary>
public class ScoreTranscribeTrial
{
    public sealed class ReadTrialFactAttribute : FactAttribute
    {
        public ReadTrialFactAttribute() { if (Environment.GetEnvironmentVariable("AXICULTUS_READ_TRIAL") is null) Skip = "AXICULTUS_READ_TRIAL is not set."; }
    }

    [ReadTrialFact]
    public async Task ReadThePictures()
    {
        string root = Environment.GetEnvironmentVariable("AXICULTUS_READ_TRIAL")!, output = Directory.CreateDirectory(Path.Combine(root, "out")).FullName;
        string kept = Directory.CreateDirectory(Path.Combine(root, "homr")).FullName;
        string texts = Directory.CreateDirectory(Path.Combine(root, "ocr-kept")).FullName;
        string helper = Path.Combine(Environment.GetEnvironmentVariable("AXICULTUS_OCR")!, "Axicultus.Ocr.exe");
        var songs = Library.Lyrics(new DataRoot(Environment.GetEnvironmentVariable("AXICULTUS_READ_ROOT")!));
        foreach (string picture in Directory.GetFiles(Path.Combine(root, "pics")))
        {
            string name = Path.GetFileNameWithoutExtension(picture);
            var page = ScorePage.Load(File.ReadAllBytes(picture)).AsPage();
            var watch = System.Diagnostics.Stopwatch.StartNew();
            for (int i = 0; i < ScoreTranscriber.Looks.Length; i++)
                if (!File.Exists(Path.Combine(kept, $"{name}-{i}.txt")))
                {
                    var read = await HomrReader.ReadPagesAsync([.. ScoreTranscriber.Looks.Select(l => page.ForHomr(l.Level, l.Margins).Png())], Scores.Homr()!, default);
                    for (i = 0; i < read.Count; i++)
                    {
                        File.WriteAllBytes(Path.Combine(kept, $"{name}-{i}.musicxml"), read[i]?.MusicXml ?? []);
                        File.WriteAllLines(Path.Combine(kept, $"{name}-{i}.txt"), read[i]?.Staffs.Select(s => FormattableString.Invariant($"{s.Top} {s.Bottom}")) ?? []);
                    }
                }
            var pages = Enumerable.Range(0, ScoreTranscriber.Looks.Length).Select(i =>
            {
                byte[] xml = File.ReadAllBytes(Path.Combine(kept, $"{name}-{i}.musicxml"));
                return xml.Length == 0 ? ((byte[], List<(double, double)>)?)null : (xml, [.. File.ReadLines(Path.Combine(kept, $"{name}-{i}.txt"))
                    .Select(l => l.Split(' ').Select(n => double.Parse(n, System.Globalization.CultureInfo.InvariantCulture)).ToArray()).Select(n => (n[0], n[1]))]);
            }).ToList();
            try
            {
                var (readings, staffs) = ScoreTranscriber.Melody(page, pages);
                var result = await ScoreTranscriber.WriteAsync(page, MelodyReading.Choose(readings), staffs, null, async (p, t) =>
                {
                    // (what the OCR read is kept too, by picture)
                    var all = new IReadOnlyList<TextBox>[p.Count];
                    for (int i = 0; i < p.Count; i++)
                    {
                        byte[] png = p[i].Png();
                        File.WriteAllBytes(Path.Combine(texts, $"{name}-{i}.png"), png);
                        string known = Path.Combine(texts, Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(png)) + ".json");
                        if (!File.Exists(known)) File.WriteAllText(known, System.Text.Json.JsonSerializer.Serialize((await ScoreTranscriber.ReadTextAsync(helper, [p[i]], t))[0]));
                        File.Copy(known, Path.Combine(texts, $"{name}-{i}.json"), overwrite: true);
                        all[i] = System.Text.Json.JsonSerializer.Deserialize<List<TextBox>>(File.ReadAllText(known))!;
                    }
                    return all;
                }, songs, default);
                result.Score.Save(Path.Combine(output, name + ".musicxml"));
                File.WriteAllLines(Path.Combine(output, name + ".txt"), [$"{result.Title} | {result.Song} | bars {result.Bars} verses {result.Verses} refrain {result.Refrain} chords {result.Chords} | {watch.Elapsed.TotalSeconds:0.0} s", .. result.Doubts]);
            }
            catch (Exception ex) { File.WriteAllText(Path.Combine(output, name + ".txt"), "FAILED " + ex); }
        }
    }
}
