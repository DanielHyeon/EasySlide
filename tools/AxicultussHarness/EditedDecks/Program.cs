// Makes the decks of the editeddeck harness phase (a089 task 2.5) with the service preparation server's own code, before a
// harness run (New-EditedDecks.ps1):
// - edited.pptx: a copy of a real-shaped deck changed by PptxEditor as pptx_edit changes it: set_text with Korean text,
//   duplicate_slide, set_text on the copy, move_slide, delete_slide twice (one slide fewer than the source);
// - refit.pptx: the same source with the text of one "shrink text on overflow" box replaced, its fit computed by PowerPoint
//   (PowerPointRefit, as pptx_edit does), when the source has such a box;
// - score.pptx: a deck drawn by score_deck_create (MuseScore) from a small MusicXML written here, when MuseScore is there.
// Usage: EditedDecks <out folder> <source deck> [<source deck> ...]: the first source with a box set_text can change is
// used. The sources are only read (copied first); everything is written into the out folder, with manifest.json, which the
// phases read (slide counts, where each marker text is, SHA-256 of every deck), and where this tool is (the editopen phase
// runs it). Exit 0 when edited.pptx was made.
// EditedDecks --open <out folder> <source deck> (the editopen phase, a089 task 3.0, while the app is open): the refit deck
// as above, then slide pictures of its refitted slide drawn by pptx_render, both with the server's host (its PowerPoint on a
// private desktop); open.json says which PowerPoint did each (the processes the helper reported, the server's answer).
// Exit 0 when both were made, 1 otherwise.
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using Axicultus.Mcp;
using ModelContextProtocol.Protocol;

namespace EditedDecks;

internal static class Program
{
    internal const string MarkerA = "편집 확인 가 — 바꾼 글자";
    internal const string MarkerB = "편집 확인 나 — 복제한 슬라이드";
    internal const string MarkerC = "편집 확인 다 — 맞춤 다시 계산";

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private static async Task<int> Main(string[] args)
    {
        if (args is ["--open", string openOut, string openSource]) return Open(Path.GetFullPath(openOut), openSource);
        if (args.Length < 2) { Console.Error.WriteLine("usage: EditedDecks <out folder> <source deck>... | EditedDecks --open <out folder> <source deck>"); return 2; }
        string outFolder = Path.GetFullPath(args[0]);
        Directory.CreateDirectory(outFolder);
        var decks = new JsonArray();
        var notes = new JsonArray();

        // 1. The edited deck: the first source with a plain text box that set_text can change.
        string? source = null;
        PptxDocument? original = null;
        foreach (string candidate in args.Skip(1))
        {
            string copy = Path.Combine(outFolder, "source.pptx");
            File.Copy(candidate, copy, true);
            File.SetAttributes(copy, FileAttributes.Normal);
            var read = PptxReader.Read(copy);
            if (Edited(copy, read) is { } made)
            {
                source = candidate;
                original = read;
                decks.Add(made);
                break;
            }
            notes.Add($"{candidate}: no plain text box set_text could change on a slide with two slides after it");
        }
        if (source is null || original is null)
        {
            Console.Error.WriteLine("no source deck could be edited: " + string.Join("; ", notes.Select(n => n!.ToString())));
            return 1;
        }
        string sourceCopy = Path.Combine(outFolder, "source.pptx");

        // 2. The refit deck (PowerPoint computes the shrink of the box whose text changed).
        try
        {
            var host = new PowerPointHost();
            if (Refitted(sourceCopy, original, host) is { } refit) decks.Add(refit);
            else notes.Add("refit: the source has no \"shrink text on overflow\" box with text");
            host.WaitIdle(TimeSpan.FromMinutes(3));
        }
        catch (Exception ex) { notes.Add($"refit not made: {ex.GetType().Name}: {ex.Message}"); }

        // 3. The score deck (MuseScore draws it).
        try { decks.Add(await Scored(outFolder)); }
        catch (Exception ex) { notes.Add($"score deck not made: {ex.GetType().Name}: {ex.Message}"); }

        var manifest = new JsonObject
        {
            ["made"] = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),
            ["source"] = source,
            ["sourceCopy"] = sourceCopy,
            ["tool"] = Environment.ProcessPath,
            ["sourceSlides"] = original.Slides.Count,
            ["decks"] = decks,
            ["notes"] = notes,
        };
        File.WriteAllText(Path.Combine(outFolder, "manifest.json"), manifest.ToJsonString(Json), new UTF8Encoding(false));
        Console.WriteLine(manifest.ToJsonString(Json));
        return 0;
    }

    private static JsonElement[] Paragraphs(params string[] texts) => [.. texts.Select(t => JsonSerializer.SerializeToElement(t))];

    private static IEnumerable<(PptxSlide Slide, PptxShape Shape)> Boxes(PptxDocument deck, string autofit) =>
        deck.Slides.SelectMany(slide => slide.Shapes.Select(shape => (slide, shape)))
            .Where(s => s.shape.Autofit == autofit && s.shape.Paragraphs.Any(p => p.Text.Trim().Length > 0));

    // The edit as pptx_edit runs it on the copy: S is the box's slide, n the slide count. After the operations: the copy of
    // slide S first (marker B), the source's slides 1 .. n-2 after it (slide S, with marker A, at S+1).
    private static JsonObject? Edited(string copy, PptxDocument read)
    {
        int n = read.Slides.Count;
        byte[] bytes = File.ReadAllBytes(copy);
        foreach (var (slide, shape) in Boxes(read, "none").Where(b => b.Slide.Number <= n - 2))
        {
            int s = slide.Number;
            PptxOperation[] operations =
            [
                new("set_text", s, shape.Id, Paragraphs(MarkerA)),
                new("duplicate_slide", s, After: s),
                new("set_text", s + 1, shape.Id, Paragraphs(MarkerB)),
                new("move_slide", s + 1, To: 1),
                new("delete_slide", n + 1),
                new("delete_slide", n),
            ];
            try
            {
                var (edited, readBack, _, _) = PptxEditor.Edit(copy, bytes, operations, new ShrinkRefitUnavailable());
                string path = Path.Combine(Path.GetDirectoryName(copy)!, "edited.pptx");
                File.WriteAllBytes(path, edited);
                return Deck("edited", path, readBack, [MarkerA, MarkerB],
                    $"set_text slide {s} box {shape.Id} ('{shape.Name}'), duplicate_slide {s} after {s}, set_text {s + 1} box {shape.Id}, move_slide {s + 1} to 1, delete_slide {n + 1}, delete_slide {n}");
            }
            catch (Exception ex) when (ex is ModelContextProtocol.McpException or InvalidOperationException) { Console.Error.WriteLine($"slide {s} box {shape.Id}: {ex.Message}"); }
        }
        return null;
    }

    // The editopen phase's work: the refit and a picture of its slide through the server's host, with the app open.
    private static int Open(string outFolder, string source)
    {
        Directory.CreateDirectory(outFolder);
        string copy = Path.Combine(outFolder, "source.pptx");
        File.Copy(source, copy, true);
        File.SetAttributes(copy, FileAttributes.Normal);
        var result = new JsonObject { ["made"] = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"), ["source"] = source };
        int code = 1;
        var host = new PowerPointHost();
        try
        {
            var refit = Refitted(copy, PptxReader.Read(copy), host) ?? throw new InvalidOperationException("the source has no \"shrink text on overflow\" box with text");
            result["deck"] = refit;
            result["refitPowerPoint"] = host.LastStarted;
            result["refitHelper"] = host.LastHelper;
            host.WaitIdle(TimeSpan.FromMinutes(3));
            result["refitEnd"] = host.LastEnd;
            int slide = refit["markers"]![MarkerC]!.AsArray().Single()!.GetValue<int>();
            var answer = new RenderTools(host).PptxRender(refit["path"]!.GetValue<string>(), slide.ToString());
            string text = answer.Content.OfType<TextContentBlock>().First().Text;
            if (answer.IsError == true) throw new InvalidOperationException("pptx_render: " + text);
            var render = JsonNode.Parse(text)!.AsObject();
            string folder = render["folder"]!.GetValue<string>(), png = render["slides"]![0]!["png"]!.GetValue<string>();
            string kept = Path.Combine(outFolder, $"render-slide-{slide:000}.png");
            File.Copy(png, kept, true);
            Directory.Delete(folder, recursive: true);
            result["render"] = new JsonObject { ["slide"] = slide, ["png"] = kept, ["bytes"] = new FileInfo(kept).Length, ["powerPoint"] = render["powerPoint"]?.GetValue<string>() };
            result["renderPowerPoint"] = host.LastStarted;
            result["renderHelper"] = host.LastHelper;
            // The answer is in; the helper's PowerPoint ends now (about 22 s). The phase starts a show in the app meanwhile.
            Console.WriteLine($"answered {host.LastStarted}");
            Console.Out.Flush();
            host.WaitIdle(TimeSpan.FromMinutes(3));
            result["renderEnd"] = host.LastEnd;
            code = 0;
        }
        catch (Exception ex)
        {
            result["error"] = $"{ex.GetType().Name}: {ex.Message}";
            host.WaitIdle(TimeSpan.FromMinutes(3));
        }
        File.WriteAllText(Path.Combine(outFolder, "open.json"), result.ToJsonString(Json), new UTF8Encoding(false));
        Console.WriteLine(result.ToJsonString(Json));
        return code;
    }

    private static JsonObject? Refitted(string copy, PptxDocument read, PowerPointHost host)
    {
        var (slide, shape) = Boxes(read, "normAutofit").FirstOrDefault();
        if (shape is null) return null;
        string words = string.Join(" ", Enumerable.Repeat("주의 말씀은 내 발에 등이요 내 길에 빛이니이다", 12));
        PptxOperation[] operations = [new("set_text", slide.Number, shape.Id, Paragraphs(MarkerC, words, words))];
        var (edited, readBack, fits, _) = PptxEditor.Edit(copy, File.ReadAllBytes(copy), operations, new PowerPointRefit(host));
        string path = Path.Combine(Path.GetDirectoryName(copy)!, "refit.pptx");
        File.WriteAllBytes(path, edited);
        var deck = Deck("refit", path, readBack, [MarkerC], $"set_text slide {slide.Number} box {shape.Id} ('{shape.Name}', shrink text on overflow), refitted by PowerPoint");
        deck["fits"] = JsonSerializer.SerializeToNode(fits, Json);
        return deck;
    }

    private static async Task<JsonObject> Scored(string outFolder)
    {
        string root = Directory.CreateDirectory(Path.Combine(outFolder, "score-root")).FullName;
        string xml = Path.Combine(outFolder, "melody.musicxml");
        File.WriteAllText(xml, Melody(), new UTF8Encoding(false));
        var data = new DataRoot(root);
        var answer = await new ScoreTools(data, new JobStore(data)).ScoreDeckCreate(xml, "편집 확인 곡 (C) 콘티.pptx", look: ScoreLook.PlainName); // the same deck every run, not a random look
        string text = answer.Content.OfType<TextContentBlock>().First().Text;
        if (answer.IsError == true) throw new InvalidOperationException(text);
        var result = JsonNode.Parse(text)!.AsObject();
        string pptx = (result.FirstOrDefault(p => p.Key.Equals("pptx", StringComparison.OrdinalIgnoreCase)).Value ?? throw new InvalidOperationException("no pptx in the answer: " + text)).GetValue<string>();
        string path = Path.Combine(outFolder, "score.pptx");
        File.Copy(pptx, path, true);
        return Deck("score", path, PptxReader.Read(path), [], $"score_deck_create of {Path.GetFileName(xml)} (32 notes, 8 bars), MuseScore");
    }

    private static JsonObject Deck(string name, string path, PptxDocument readBack, string[] markers, string how)
    {
        var at = new JsonObject();
        foreach (string marker in markers)
            at[marker] = new JsonArray([.. readBack.Slides.Where(s => s.Shapes.Any(shape => shape.Paragraphs.Any(p => p.Text.Contains(marker)))).Select(s => (JsonNode)s.Number)]);
        return new JsonObject
        {
            ["name"] = name,
            ["path"] = path,
            ["sha256"] = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))),
            ["slides"] = readBack.Slides.Count,
            ["markers"] = at,
            ["how"] = how,
        };
    }

    // 8 bars of 4/4 quarter notes, one Korean syllable each; a phrase ends at bar 4 (end-line) and bar 8 (end-paragraph).
    private static string Melody()
    {
        string[] steps = ["C", "D", "E", "F", "G", "G", "E", "C", "D", "E", "F", "D", "C", "E", "D", "C",
                          "E", "F", "G", "A", "G", "F", "E", "D", "C", "D", "E", "G", "F", "E", "D", "C"];
        string[] words = "주 님 의 사 랑 이 나 를 감 싸 네 늘 함 께 하 시 니 두 려 움 없 네 기 쁨 으 로 찬 양 하 리 라 아".Split(' ');
        var xml = new StringBuilder("<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n<score-partwise version=\"4.0\">\n" +
            "<part-list><score-part id=\"P1\"><part-name>Voice</part-name></score-part></part-list>\n<part id=\"P1\">\n");
        for (int bar = 0; bar < 8; bar++)
        {
            xml.Append($"<measure number=\"{bar + 1}\">");
            if (bar == 0) xml.Append("<attributes><divisions>1</divisions><key><fifths>0</fifths></key><time><beats>4</beats><beat-type>4</beat-type></time><clef><sign>G</sign><line>2</line></clef></attributes>");
            for (int beat = 0; beat < 4; beat++)
            {
                int i = bar * 4 + beat;
                string end = i == 15 ? "<end-line/>" : i == 31 ? "<end-paragraph/>" : "";
                xml.Append($"<note><pitch><step>{steps[i]}</step><octave>4</octave></pitch><duration>1</duration><type>quarter</type>" +
                    $"<lyric number=\"1\"><syllabic>single</syllabic><text>{words[i]}</text>{end}</lyric></note>");
            }
            xml.Append("</measure>\n");
        }
        return xml.Append("</part>\n</score-partwise>\n").ToString();
    }
}
