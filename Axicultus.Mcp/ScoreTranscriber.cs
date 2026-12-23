using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using ModelContextProtocol;

namespace Axicultus.Mcp;

/// <summary>A syllable as it is written under a note: Begins and Ends say whether a word does, Line whether the phrase ends.</summary>
internal sealed record Syllable(string Text, bool Begins, bool Ends, bool Line = false);

/// <summary>The lyrics of a song: its verses, and the refrain sung after each ("아멘" at the end is left out: the picture
/// says whether it is sung).</summary>
internal sealed partial record SongLyrics(string Title, IReadOnlyList<IReadOnlyList<Syllable>> Verses, IReadOnlyList<Syllable> Refrain)
{
    /// <summary>The lyrics as the song database keeps them ([1], [2], [chorus], a phrase a line), or null when they have
    /// other parts (a bridge, a second key).</summary>
    public static SongLyrics? Parse(string title, string text)
    {
        var parts = new List<(string Name, List<string> Lines)> { ("1", []) };
        foreach (string raw in text.ReplaceLineEndings("\n").Split('\n'))
        {
            string line = raw.Trim();
            if (Section().Match(line) is { Success: true } mark)
            {
                parts.Add((mark.Groups[1].Value.ToLowerInvariant(), []));
                line = line[mark.Length..].Trim();
            }
            if (line.Length > 0) parts[^1].Lines.Add(line);
        }
        parts.RemoveAll(p => p.Lines.Count == 0);
        if (parts.Any(p => p.Name != "chorus" && !int.TryParse(p.Name, out _))) return null;
        var verses = parts.Where(p => p.Name != "chorus").Select(p => Syllables(p.Lines)).Where(v => v.Count > 0).ToList();
        return verses.Count == 0 ? null : new(title, verses, Syllables(parts.Find(p => p.Name == "chorus").Lines ?? []));
    }

    /// <summary>Every syllable of a song's text in the order it is written, whatever its parts are named.</summary>
    public static List<Syllable> Sung(string text) => Syllables([.. text.ReplaceLineEndings("\n").Split('\n').Select(l => Section().Replace(l.Trim(), "").Trim()).Where(l => l.Length > 0)]);

    private static List<Syllable> Syllables(List<string> lines)
    {
        var all = new List<Syllable>();
        foreach (string line in lines.Select(l => Times().Replace(l, "")))
        {
            foreach (string word in line.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                var letters = word.Where(char.IsLetterOrDigit).ToList();
                all.AddRange(letters.Select((c, i) => new Syllable(c.ToString(), i == 0, i == letters.Count - 1)));
            }
            if (all.Count > 0) all[^1] = all[^1] with { Line = true };
        }
        if (all.Count > 2 && all[^2].Text + all[^1].Text == "아멘")
        {
            all.RemoveRange(all.Count - 2, 2);
            all[^1] = all[^1] with { Ends = true, Line = true };
        }
        return all;
    }

    [GeneratedRegex(@"^\[([^\]]+)\]")] private static partial Regex Section();
    // (how often a line is sung is not sung: "(x2)")
    [GeneratedRegex(@"[(\[]?\s*(?<![A-Za-z])(?:[xX×*]\s*\d|\d\s*[xX×])(?![A-Za-z\d])\s*[)\]]?")] private static partial Regex Times();
}

/// <summary>A line of text the OCR read, and where.</summary>
internal sealed record TextBox(string Text, double X, double Y, double Width, double Height);

/// <summary>What score_transcribe gives: the file it wrote and what is left to look at.</summary>
public sealed record Transcription(
    [property: Description("The MusicXML written, for score_deck_create.")] string MusicXmlPath,
    string Title,
    [property: Description("The song of the song database the words come from; null: the words are as the OCR read them.")] string? LyricsFrom,
    int Bars, int Verses, bool Refrain, int Chords,
    [property: Description("What the program is not sure of, with the bar numbers of the MusicXML.")] IReadOnlyList<string> Doubts,
    double Seconds);

/// <summary>
/// Turns a score picture into MusicXML without anybody reading it (a099): homr reads the page five times, each bar is
/// taken from the reading that fits; the syllables under the staff say which notes are sung; the words come from the song
/// database, found by what the OCR reads under the staff; the chord symbols are read above it.
/// </summary>
internal static partial class ScoreTranscriber
{
    /// <summary>Greys darker than this are ink for homr. 150 reads best; 125 loses thin staff lines.</summary>
    public const int Level = 150;
    internal static readonly (int? Level, bool Margins)[] Looks = [(Level, false), (175, false), (Level, true), (null, false), (null, true)];

    /// <summary>Reads the words of pictures: the app's OCR helper, or a test's stand-in.</summary>
    internal delegate Task<IReadOnlyList<TextBox>[]> TextReader(IReadOnlyList<ScorePage> pages, bool whole, CancellationToken token);

    internal sealed record Result(XDocument Score, string Title, string? Song, int Bars, int Verses, bool Refrain, int Chords, List<string> Doubts);

    /// <summary>The apps' OCR helper, which they keep beside their exe: where service-prep.json says (ocrFolder), else in
    /// the working folder (the install folder on most PCs), else in the folders the Setup installed the apps into (a113:
    /// a working folder of its own choice, more often so with Axicultus). A working folder that the Setup recorded as
    /// an install folder takes its place among those, the app of the server's version first: under a newer server that
    /// an older Setup exe left in place, the older app's helper may not know the server's switches.</summary>
    internal static string OcrHelper(DataRoot root)
    {
        static string Whole(string folder) => Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder));
        var installed = root.InstallFolders();
        IEnumerable<string> places = installed.Any(folder => string.Equals(Whole(folder), Whole(root.Path), StringComparison.OrdinalIgnoreCase)) ? installed : [root.Path, .. installed];
        string[] folders = HomrReader.Setting(root, "ocrFolder") is { } named ? [named] : [.. places.Select(folder => Path.Combine(folder, "ocr"))];
        string[] helpers = [.. folders.Select(folder => Path.Combine(folder, "Axicultus.Ocr.exe"))];
        return helpers.FirstOrDefault(File.Exists) ?? throw new McpException(
            $"The program that reads the words is missing: {string.Join(", ", helpers)}. It comes with Axicultuss and Axicultus, in the ocr folder beside the app's exe; " +
            "where the Setup did not install the app, name that ocr folder as ocrFolder in Admin\\Mcp\\service-prep.json.");
    }

    /// <summary>The whole tool: the picture read, the MusicXML written into Admin\Mcp\scores\read (a new file every time).</summary>
    public static async Task<Transcription> TranscribeAsync(DataRoot root, string imagePath, string? title, string engine, CancellationToken token, string? words = null)
    {
        DataRoot.CheckFile(imagePath, HomrReader.ImageExtensions);
        if (new FileInfo(imagePath).Length > HomrReader.MaxImageBytes) throw new McpException($"'{imagePath}' is larger than {HomrReader.MaxImageBytes / (1024 * 1024)} MB.");
        if (HomrReader.EngineProblem(engine) is { } problem) throw new McpException(problem);
        string helper = OcrHelper(root);
        var watch = Stopwatch.StartNew();
        var picture = ScorePage.Load(DataRoot.ReadShared(imagePath));
        var page = picture.AsPage();
        var (readings, staffs) = await ReadMelodyAsync(page, engine, token).ConfigureAwait(false);
        var result = await WriteAsync(page, MelodyReading.Choose(readings), staffs, title, (pages, whole, stop) => ReadTextAsync(helper, pages, whole, stop), Library.Lyrics(root), token, picture.Width / (double)page.Width, words).ConfigureAwait(false);
        string folder = Directory.CreateDirectory(Path.Combine(root.Path, "Admin", "Mcp", "scores", "read")).FullName;
        string path = Path.Combine(folder, $"{Path.GetFileNameWithoutExtension(imagePath)}-{DateTime.Now:yyyyMMdd-HHmmss-fff}.musicxml");
        await using (var stream = new FileStream(path, FileMode.CreateNew)) await result.Score.SaveAsync(stream, SaveOptions.None, token).ConfigureAwait(false);
        return new(path, result.Title, result.Song, result.Bars, result.Verses, result.Refrain, result.Chords, result.Doubts, Math.Round(watch.Elapsed.TotalSeconds, 1));
    }

    internal static async Task<(List<List<ReadBar>> Readings, List<(double Top, double Bottom)> Staffs)> ReadMelodyAsync(ScorePage page, string engine, CancellationToken token)
    {
        var read = await HomrReader.ReadPagesAsync([.. Looks.Select(l => page.ForHomr(l.Level, l.Margins).Png())], engine, token).ConfigureAwait(false);
        return Melody(page, read);
    }

    /// <summary>The melody of homr's readings (<see cref="Looks"/>), of the page in black and white or as printed, whichever
    /// gave more bars that fit the time signature, and the staffs of the page, in the page's pixels.</summary>
    internal static (List<List<ReadBar>> Readings, List<(double Top, double Bottom)> Staffs) Melody(ScorePage page, List<(byte[] MusicXml, List<(double Top, double Bottom)> Staffs)?> read)
    {
        var readings = read.Select((r, i) => r is { } one ? MelodyReading.Read(MusicXmlScore.Load(one.MusicXml, comments: true), Looks[i].Margins ? ScorePage.Margin : 0) : []).ToList();
        if (readings.All(r => r.All(b => b.Notes.All(n => n.Rest)))) throw new McpException("homr found no melody in the picture.");
        if (read.All(r => r is null or { Staffs.Count: 0 })) throw new McpException("homr found no staff in the picture.");
        double bars = readings.Max(r => r.Count);
        readings = readings.Zip(Looks).GroupBy(r => r.Second.Level is null, r => r.First).MaxBy(g => g.Average(r => MelodyReading.Fitting(r) / bars))!.ToList();
        return (readings, [.. read.OfType<(byte[] MusicXml, List<(double Top, double Bottom)> Staffs)>().MaxBy(r => r.Staffs.Count).Staffs.Select(s => (s.Top * page.Height, s.Bottom * page.Height))]);
    }

    /// <summary>The MusicXML of the melody with the words and chord symbols read around its staffs; <paramref name="printed"/>
    /// is the picture's pixels to one of the page, <paramref name="given"/> the song's words when the caller has them.</summary>
    internal static async Task<Result> WriteAsync(ScorePage page, List<ReadBar> bars, List<(double Top, double Bottom)> staffs, string? title,
        TextReader ocr, IReadOnlyList<(string Title, string Lyrics)> songs, CancellationToken token, double printed = 1, string? given = null)
    {
        if (string.IsNullOrWhiteSpace(given)) given = null;   // (an optional argument sent empty)
        // (homr gives the two staffs of a piano part as one)
        var single = staffs.Select(s => s.Bottom - s.Top).Order().ToList();
        single.RemoveAll(h => h > 1.5 * single[0]);
        double space = single[single.Count / 2] / 4;
        // The staff of each line of the melody: the one nearest to its notes.
        var staffOf = bars.GroupBy(b => b.Line).OrderBy(g => g.Key).Select(g =>
        {
            var ys = g.SelectMany(b => b.Notes).Where(n => n.Y is not null).Select(n => n.Y!.Value).Order().ToList();
            return ys.Count == 0 ? -1 : Enumerable.Range(0, staffs.Count).MinBy(i => Math.Abs((staffs[i].Top + staffs[i].Bottom) / 2 - ys[ys.Count / 2]));
        }).ToList();

        for (int line = 0; line < staffOf.Count; line++) if (staffOf[line] >= 0) PutOnHeads(page, bars, line, staffs[staffOf[line]], 5 * space);

        // The signs of the singing order and the dynamics, by their shape, beside each staff of the melody.
        var signs = staffOf.SelectMany((staff, line) => staff < 0 ? [] : (List<ScoreMark>)
        [
            .. Signs(page, line, Math.Max(staffs[staff].Top - 9 * space, staff == 0 ? 0 : staffs[staff - 1].Bottom), Lines(page, staffs[staff]).Top - 0.15 * space, space, onStaff: true)
                // (higher stands a heading: the "of" of "Song of Mary" looks like mf)
                .Where(s => !s.Loudness || s.Bottom > staffs[staff].Top - 5.5 * space),
            .. Signs(page, line, staffs[staff].Bottom + 0.15 * space, staffs[staff].Bottom + 5.5 * space, space)
        ]).ToList();

        // (without them the rows of syllables are found: a row of dynamics is none, and one over the next staff joins its chord symbols)
        var bare = Without(signs);
        // (and a segno or coda joins the chord symbol beside it)
        var signless = Without(signs.Where(s => !s.Loudness));
        ScorePage Without(IEnumerable<ScoreMark> marks)
        {
            var copy = ScorePage.White(page.Width, page.Height);
            ScorePage.Copy(page, 0, 0, page.Width, page.Height, copy, 0, 0);
            foreach (var sign in marks)
                for (int y = (int)sign.Top; y < sign.Bottom; y++) Array.Fill(copy.Pixels, (byte)255, y * page.Width + (int)sign.Left, (int)(sign.Right - sign.Left));
            return copy;
        }

        // The rows of syllables between that staff and the next one; every row of a song is about as high.
        (int From, int To) Between(int staff) => ((int)(staffs[staff].Bottom + 0.4 * space),
            (int)((staff + 1 < staffs.Count ? staffs[staff + 1].Top : Math.Min(page.Height, staffs[staff].Bottom + 18 * space)) - 0.4 * space));
        var heights = staffOf.Where(s => s >= 0).SelectMany(s => bare.Bands(Between(s).From, Between(s).To, space)).Select(r => (double)(r.Bottom - r.Top))
            .Where(h => h > 1.4 * space && h < 4.2 * space).Order().ToList();
        double rowHeight = heights.Count == 0 ? 2.8 * space : heights[heights.Count / 2];
        var cells = new List<(int Line, int Number, (int Top, int Bottom) Row, List<(int Left, int Right)> Syllables)>();
        for (int line = 0; line < staffOf.Count; line++)
        {
            if (staffOf[line] < 0) continue;
            int number = 0;
            foreach (var row in bare.Bands(Between(staffOf[line]).From, Between(staffOf[line]).To, space, rowHeight))
            {
                var syllables = bare.Cells(row);
                if (syllables.Count >= 2) cells.Add((line, number++, row, syllables));
            }
        }

        // Five pictures for the OCR. The syllables of a row go side by side: it does not find letters that stand far apart.
        int pitch = (int)(rowHeight * 2.2), strip = (int)(7 * space);
        var wordPage = ScorePage.White(page.Width, Math.Max(400, (cells.Count + 1) * pitch));
        var strips = new List<List<double>>();   // where each syllable's middle is put
        for (int k = 0; k < cells.Count; k++)
        {
            int x = (int)rowHeight;
            strips.Add([]);
            foreach (var (left, right) in cells[k].Syllables)
            {
                ScorePage.Copy(page, left - 1, cells[k].Row.Top - 2, right + 1, cells[k].Row.Bottom + 2, wordPage, x, (int)(k * pitch + rowHeight * 0.6));
                strips[k].Add(x + (right - left) / 2.0);
                x += right - left + (int)(0.12 * rowHeight);
            }
        }
        // Each symbol above a staff is written three times: the OCR does not find a single letter, and may misread one.
        // (cut twice: with the level strokes of the letters left whole, E and G of a plain face being wide; and with shorter ones
        // taken away too, for a letter that touches a triplet's bracket: used only where the first gave no chord)
        var symbols = Symbols(1.4);
        int whole = symbols.Count;
        symbols.AddRange(Symbols(0.8).Where(s => !symbols.Any(o => (o.Line, o.X, o.Bottom, o.Picture.Width, o.Picture.Height) == (s.Line, s.X, s.Bottom, s.Picture.Width, s.Picture.Height))));
        List<(int Line, double X, int Bottom, ScorePage Picture, bool Sign, bool Bracket)> Symbols(double stroke) => staffOf.SelectMany((staff, line) =>
        {
            if (staff < 0) return [];
            double top = Lines(page, staffs[staff]).Top;
            double first = bars.SelectMany((b, i) => b.Notes.Where((n, j) => n.X is not null && LineOf(bars, i, j) == line)).Select(n => n.X!.Value).DefaultIfEmpty(0).Min();
            bool pushed = signs.Any(m => m.Line == line && m.Loudness && m.Bottom < top);   // (dynamics push the symbols up)
            return signless.Symbols((int)(top - (pushed ? 7 : 5.5) * space), (int)top, space, (int)(first - 2 * space), stroke)
                // (over the first staff the names stand higher)
                .Where(s => line > 0 || s.Bottom > top - (pushed ? 6 : 3) * space)
                // (symbols side by side without a gap are one picture: Bm7A/C#B/D#)
                .Where(s => s.Picture.Width < 24 * space && !signs.Any(m => Covers(m, line, s.Left, s.Bottom))).Select(s => (Line: line, X: (double)s.Left, s.Bottom, s.Picture, s.Sign, s.Bracket));
        }).ToList();
        // Each symbol is written three times: the OCR does not find a single letter, and may misread one. They are read alone,
        // each as a line (in a page of them the OCR misses some, as one with a line under it), and all in one page, for the
        // few read better so.
        const int across = 3;
        double wide = page.Width / (double)across;
        // (three copies of a picture of several symbols are wider than a third of the page and would lie over the next
        // symbol's, or past the page's edge: it gets the two that end inside its own third. Wider than that it is read
        // alone only: one copy has no other to agree with)
        int Copies(int i) => (int)((wide - 0.2 * space) / (symbols[i].Picture.Width + 0.8 * space)) is >= 2 and var fit ? Math.Min(3, fit) : 0;
        var chordPage = ScorePage.White(page.Width, Math.Max(400, (symbols.Count / across + 1) * strip / 2 + strip));
        for (int i = 0; i < symbols.Count; i++)
            for (int copy = 0; copy < Copies(i); copy++)
                ScorePage.Copy(symbols[i].Picture, 0, 0, symbols[i].Picture.Width, symbols[i].Picture.Height, chordPage,
                    (int)(i % across * wide + space + copy * (symbols[i].Picture.Width + 0.8 * space)), i / across * strip / 2 + (int)(3 * space) - symbols[i].Picture.Height);
        var symbolPages = symbols.Select(s =>
        {
            int margin = Math.Max(4, s.Picture.Height / 3), gap = (int)(0.8 * space);
            var picture = ScorePage.White(3 * s.Picture.Width + 2 * gap + 2 * margin, s.Picture.Height + 2 * margin);
            for (int copy = 0; copy < 3; copy++) ScorePage.Copy(s.Picture, 0, 0, s.Picture.Width, s.Picture.Height, picture, margin + copy * (s.Picture.Width + gap), margin);
            // (of a small picture, made larger for the page, the OCR reads the symbols better as printed than blurred larger: in 25
            // hymns 9 more chords right and 2 fewer read where there is none; made smaller in larger pictures too, 2 more were wrong; measured 2026-12-21)
            return space * printed < 5 && printed < 1 ? picture.Resized(Math.Max(8, (int)Math.Round(picture.Width * printed))) : picture;
        }).ToList();
        var header = ScorePage.White(page.Width, (int)Math.Max(400, staffs[0].Top));
        ScorePage.Copy(page, 0, 0, page.Width, (int)(staffs[0].Top - 2 * space), header, 0, 0);
        // Above and under the staffs, for the words of the singing order (D.C., Fine): in the whole page the OCR misses them.
        var besides = new[] { true, false }.Select(above => staffOf.SelectMany((staff, line) => staff < 0 ? [] : above
            ? new[] { (Line: line, Top: Math.Max(staff == 0 ? 0 : staffs[staff - 1].Bottom, staffs[staff].Top - 8 * space), Bottom: staffs[staff].Top - 0.2 * space) }
            : [(Line: line, Top: staffs[staff].Bottom + 0.2 * space, Bottom: Math.Min(Between(staff).To, staffs[staff].Bottom + 9 * space))]).ToList()).ToList();
        int beside = (int)(10 * space);
        var besidePages = besides.Select(strips =>
        {
            var picture = ScorePage.White(page.Width, Math.Max(400, strips.Count * beside));
            for (int i = 0; i < strips.Count; i++) ScorePage.Copy(page, 0, (int)strips[i].Top, page.Width, (int)strips[i].Bottom, picture, 0, i * beside);
            return picture;
        }).ToList();
        var texts = await ocr([wordPage, chordPage, header, .. besidePages], false, token).ConfigureAwait(false);
        var symbolTexts = symbolPages.Count == 0 ? [] : await ocr(symbolPages, true, token).ConfigureAwait(false);
        var marks = Settled(signs.Concat(besides.SelectMany((strips, k) => strips.SelectMany((strip, i) =>
            Words(texts[3 + k].Where(t => (int)((t.Y + t.Height / 2) / beside) == i), strip.Line, space).Select(m => m with { Top = m.Top - i * beside + strip.Top, Bottom = m.Bottom - i * beside + strip.Top })))),
            m => Math.Max(staffs[staffOf[m.Line]].Top - m.Bottom, m.Top - staffs[staffOf[m.Line]].Bottom), space);
        // (the OCR reads the chords D and C side by side as D.C too: those stand farther apart; they may be the next line's)
        marks.RemoveAll(m => m.Name == "D.C." && symbols.Where(s => s.Bottom > m.Top && s.Bottom < m.Bottom + 8).ToList() is { Count: > 1 } near
            && near.MinBy(s => Math.Abs(s.X - m.Left)) is var d && near.Where(s => s.X > d.X && s.X < m.Right).Select(s => s.X - d.X - d.Picture.Width).DefaultIfEmpty(0).Min() > 1.2 * space);

        var rows = cells.Select((c, k) =>
        {
            var letters = new char[c.Syllables.Count];
            var read = texts[0].Where(t => (int)((t.Y + t.Height / 2) / pitch) == k).OrderBy(t => t.X).ToList();
            // As many letters (a held note's dash is one) as cells: one for each. Else by where they are, all taken as equally wide.
            string all = string.Concat(read.SelectMany(t => t.Text.Where(x => !char.IsWhiteSpace(x))));
            if (all.Length == letters.Length && !all.All(IsHangul) && all.All(x => IsHangul(x) || x is '-' or '—' or '–' or '_' or 'ㅡ')) letters = [.. all.Select(x => IsHangul(x) ? x : '\0')];
            else foreach (var text in read)
            {
                // (a digit, a dot or a space is about half as wide as a syllable)
                static double Wide(char c) => IsHangul(c) ? 1 : 0.5;
                double part = text.Width / text.Text.Sum(Wide), before = text.X;
                for (int i = 0; i < text.Text.Length; i++)
                {
                    double at = before + part * Wide(text.Text[i]) / 2;
                    before += part * Wide(text.Text[i]);
                    int cell = Enumerable.Range(0, letters.Length).MinBy(n => Math.Abs(strips[k][n] - at));
                    if (IsHangul(text.Text[i]) && Math.Abs(strips[k][cell] - at) < rowHeight) letters[cell] = text.Text[i];
                }
            }
            // (what stands before the first letter is the verse's number)
            int first = Math.Max(0, Array.FindIndex(letters, l => l != '\0'));
            return new LyricRow(c.Line, c.Number, [.. c.Syllables.Skip(first).Select(x => (x.Left + x.Right) / 2.0)], letters[first..], string.Concat(read.SelectMany(t => t.Text.Where(IsHangul))));
        }).ToList();
        var sungRows = cells.Select((c, k) => (c.Row, rows[k].Read, First: rows[k].Centres[0], Sung: rows[k].Centres.Where((_, j) => rows[k].Letters[j] != '\0').ToList()))
            .Where(r => r.Read.Length > 0).ToList();
        // (homr puts some staffs a line too high: their lowest lines with the notes on them are no row of a verse)
        var staffRows = rows.Where((r, k) => r.Read.Length == 0 && cells[k].Row.Top < staffs[staffOf[r.Line]].Bottom + space).ToLookup(r => r.Line);
        rows = [.. rows.Where(r => r.Read.Length > 0).Select(r => r with { Number = r.Number - staffRows[r.Line].Count(s => s.Number < r.Number) })];
        var doubts = bars.Select((b, i) => b.Doubt is null ? null : $"bar {Number(bars, i)}: {b.Doubt}").OfType<string>().ToList();
        // (of 25 hymns the 10 pictures with the lines under 5 pixels apart had 51 of 53 wrong notes, measured 2026-12-21)
        if (space * printed < 5) doubts.Insert(0, FormattableString.Invariant($"the picture is small: its staff lines stand {space * printed:0.0} pixels apart, and more notes and syllables are misread; a larger picture of the score (lines 6 pixels apart or more) is read better"));
        if (bars.Any(b => b.RepeatEnd || b.EndingStart is not null)) doubts.Add("the picture has repeats or endings (1., 2.): look whether they begin and end as printed");
        for (int line = 0; line < staffOf.Count; line++) if (staffOf[line] >= 0) SungRests(page, bars, rows, line, staffs[staffOf[line]], doubts);
        var song = FindSong(rows, given is null ? songs : [("", given)]);
        if (song is null && given is not null) throw new McpException("The words given (lyrics) are not those under the staffs of this picture: less than half of the syllables read there are in them. Nothing was written.");
        // (the syllables the lines have room for: one a struck note, or the letters read under a line where they are more,
        // a tie or slur having been read where none is)
        var struckOn = Struck(bars).ToLookup(at => LineOf(bars, at.Bar, at.Note));
        int room = struckOn.Select(g => g.Key).Union(rows.Select(r => r.Line)).Sum(line => Math.Max(struckOn[line].Count(), rows.Where(r => r.Line == line).Sum(r => r.Read.Length)));
        var lyrics = song is not { } found ? FromRows(rows) : found.Lyrics is { } parts && AsPrinted(parts, rows, room, doubts) ? Printed(parts, rows, doubts) : FromRows(rows, SongLyrics.Sung(found.Text), doubts);
        if (song is null) doubts.Add("the song is not in the song database: the words are as the OCR read them, without spaces and phrase ends; call score_transcribe again with lyrics, the words as printed with their spaces, a phrase a line");
        var under = Under(bars, rows, rowHeight);
        var words = Place(bars, under, lyrics, doubts);
        // (the detector gives the boxes of a symbol by line, so the m under the sign of an F#m comes after the copies: read left to right)
        var read = symbolTexts.Select(t => string.Join(' ', t.OrderBy(x => x.X).Select(x => x.Text))).ToList();
        int.TryParse(bars[0].Key, out int signature);
        // (how many copies the text read is of: two, where three had no room in the page all symbols share)
        var drawn = Enumerable.Repeat(3, read.Count).ToArray();
        for (int i = 0; i < read.Count; i++)
            if (Copies(i) > 0 && Chords(read[i], false, signature, 0, 0, 0).Count == 0)
                (read[i], drawn[i]) = (string.Join(' ', texts[1].Where(t => (int)((t.Y + t.Height / 2) / (strip / 2)) == i / across && (int)((t.X + t.Width / 2) / wide) == i % across).OrderBy(t => t.X).Select(t => t.Text)), Copies(i));
        bool flats = signature < 0;
        // (the D and C of a D.C. are no chords)
        for (int i = 0; i < read.Count; i++) if (marks.Any(m => Covers(m, symbols[i].Line, symbols[i].X, symbols[i].Bottom))) read[i] = "";
        var guessed = new List<ReadChord>();
        var each = symbols.Select((s, i) => Chords(read[i], s.Picture.Width < 1.2 * s.Picture.Height, signature, s.Line, s.X, s.Picture.Width, guessed, drawn[i], s.Sign)).ToList();
        for (int i = whole; i < symbols.Count; i++)
            if (Enumerable.Range(0, whole).Any(j => each[j].Count > 0 && symbols[j].Line == symbols[i].Line && symbols[j].X < symbols[i].X + symbols[i].Picture.Width && symbols[i].X < symbols[j].X + symbols[j].Picture.Width))
                (each[i], read[i]) = ([], "");
        // A lone letter lower than the chord symbols is something else: the corner of a bracket, the small bass note of a G/B
        // cut apart (in 25 hymns and 44 other sheets the 8 letters so left out were all wrong; measured 2026-12-21).
        // (measured against the symbols without raised signs, as A, Bm or D/E: a 7 or 9 over the line makes a symbol higher)
        // (and against those without a bass note, when there are some: printed lower, as in D/F#, it makes a symbol higher too)
        List<int> Heights(bool bass) => symbols.Where((_, i) => each[i].Count > 0 && each[i].All(c => c.Kind is "" or "m" && (bass || c.Bass is null))).Select(s => s.Picture.Height).Order().ToList();
        var symbolHeights = Heights(false) is { Count: >= 3 } plain ? plain : Heights(true);
        for (int i = 0; i < symbols.Count; i++)
            if (each[i] is [{ Root.Length: 1, Kind: "", Bass: null }] && symbolHeights.Count >= 3 && symbols[i].Picture.Height < 0.87 * symbolHeights[symbolHeights.Count / 2]) each[i] = [];
        // A small raised sign after the letters that the OCR did not read, put down beside them or touching a letter that is
        // read alone: most are a 7. (Not where the key alters the root, or the root was read with a sharp or flat: there it
        // is that sign. A touching one only after a letter that is closed at its right: the upper end of a C or G stands
        // out as such a sign does.)
        for (int i = 0; i < symbols.Count; i++)
        {
            if (each[i] is not [{ Bass: null, Kind: "" or "m" } one]) continue;
            bool altered = MelodyReading.KeyAlter(signature, one.Root[0]) != 0;
            // (not where a bracket's stroke was taken off the letter: its hook is left there)
            bool touching = one is { Kind: "", Root: ['A' or 'B' or 'D' or 'E'] } && !symbols[i].Bracket && read[i].All(c => c == ' ' || c == one.Root[0]) && RaisedTail(symbols[i].Picture, space);
            if (!(symbols[i].Sign ? one.Kind == "m" || !altered && one.Root.Length == 1 : touching && !altered)) continue;
            each[i] = [one with { Kind = one.Kind + "7" }];
            doubts.Add($"{BarOf(symbols[i].Line, symbols[i].X)}a small raised sign of the chord symbol read as {one.Root}{one.Kind} was not read; {one.Root}{one.Kind}7 is written, as most such signs are a 7");
        }
        var chords = each.SelectMany(c => c).ToList();
        foreach (var chord in guessed) doubts.Add($"{BarOf(chord.Line, chord.X)}the chord symbol was read without its flat; {chord.Root}{chord.Kind} is written, after the key signature");
        // (read without the key, which gives a letter its sign; not where more than the letter is read with the key, whose
        // sharps make the F of a CFm7 the sign of a C#m7)
        foreach (var (s, i) in symbols.Select((s, i) => (s, i)))
            if (s.Picture.Width >= 1.2 * s.Picture.Height && Chords(read[i], false, 0, 0, 0, 0) is [{ Root.Length: 1, Kind: "", Bass: null } one] && !flats
                && Chords(read[i], false, signature, 0, 0, 0).All(c => c is { Kind: "", Bass: null }))
                doubts.Add($"{BarOf(s.Line, s.X)}the chord symbol read as {one.Root} is wider than one letter");
        // The key homr is not sure of: the song ends on the chord of its key.
        if (bars[0].KeyUnclear)
        {
            if (chords.OrderBy(c => c.Line).ThenBy(c => c.X).LastOrDefault() is { } last && KeyOf(last) is { } key)
            {
                MelodyReading.SetKey(bars, key);
                doubts.Insert(0, $"the key signature was not read well: {Math.Abs(key)} {(key < 0 ? "flats" : "sharps")} are written, after the last chord symbol ({last.Root}{last.Kind})");
            }
            else doubts.Insert(0, $"the key signature was not read well: look whether it has {bars[0].Key} sharps (a minus: flats)");
        }
        // (a piece of a symbol, as the 7 of a C7 whose C touches a stem)
        foreach (int i in Enumerable.Range(0, symbols.Count).Where(i => PieceOfChord().IsMatch(read[i])))
            doubts.Add($"{BarOf(symbols[i].Line, symbols[i].X)}a chord symbol was not read");
        string BarOf(int line, double x) => bars.FindLastIndex(b => b.Line == line && b.Notes.Any(n => n.X < x + 3.5 * space)) is >= 0 and var bar ? $"bar {Number(bars, bar)}: " : "";
        var directions = PutAtNotes(page, bars, marks, [.. staffOf.Select(s => s < 0 ? ((double, double)?)null : staffs[s])], space, doubts);
        // (a number before the first syllable of a row of the staff before, which the strip over a staff holds too, is a
        // verse's; so is one close before a syllable inside such a row, where the verses begin after the end of a refrain:
        // an ending's number has its bracket to the right, where no syllable can stand as high)
        PutEndings(bars, [.. texts[3].Where(t => EndingNumber().IsMatch(t.Text)).Select(t => (Number: t.Text[..1], Strip: (int)((t.Y + t.Height / 2) / beside), t.X, Y: t.Y + t.Height / 2))
            .Where(t => t.Strip < besides[0].Count && t.Y - t.Strip * beside + besides[0][t.Strip].Top is var y && !sungRows.Any(r => r.Row.Top <= y && y <= r.Row.Bottom && (t.X < r.First || r.Sung.Any(c => c > t.X && c - t.X < 3 * rowHeight))))
            .Select(t => (t.Number, besides[0][t.Strip].Line, t.X))], directions, space, doubts);
        // A refrain up to the Fine is printed once, also when the song database has it in every verse.
        var fine = directions.After.Where(a => a.Value.Any(d => d.Value == "Fine")).Select(a => a.Key).DefaultIfEmpty((-1, 0)).Max();
        var refrain = words.Where(w => w.Key.CompareTo(fine) <= 0).Select(w => w.Value).ToList();
        if (refrain.All(w => w.DistinctBy(x => x.Syllable.Text).Count() == 1)) refrain.ForEach(w => w.RemoveAll(x => x.Verse > 1));
        var (poet, composer) = Credits(texts[2], page.Width);
        string name = title ?? (song is { Title.Length: > 0 } known ? Spaced(known.Title, known.Text) : Heading(texts[2]));
        return new(Write(bars, words, chords, directions, space, name, composer, poet), name, given is null ? song?.Title : "the lyrics given", bars.Count, lyrics.Verses.Count, lyrics.Refrain.Count > 0, chords.Count, doubts);
    }

    // Whether a letter's picture ends with ink in its upper part only, 0.3 to 1 staff space wide, after a letter at least
    // 0.7 wide: a small raised sign that touches the letter.
    private static bool RaisedTail(ScorePage picture, double space)
    {
        int tail = 0, top = picture.Height, bottom = 0;
        for (int x = picture.Width - 1; x >= 0; x--, tail++)
        {
            var ink = Enumerable.Range(0, picture.Height).Where(y => picture.Pixels[y * picture.Width + x] < 190).ToList();
            if (ink.Count > 0 && ink[^1] >= picture.Height - 0.35 * space) break;
            if (ink.Count > 0) (top, bottom) = (Math.Min(top, ink[0]), Math.Max(bottom, ink[^1]));
        }
        return tail >= 0.3 * space && tail <= space && picture.Width - tail >= 0.7 * space && top < 0.3 * space && bottom - top >= 0.5 * space;
    }

    private static bool Covers(ScoreMark mark, int line, double left, double bottom) => mark.Line == line && left > mark.Left - 4 && left < mark.Right && bottom > mark.Top + 4 && bottom < mark.Bottom + 8;

    private static int? KeyOf(ReadChord tonic)
    {
        int key = "FCGDAEB".IndexOf(tonic.Root[0]) - 1 + (tonic.Root.Length > 1 ? tonic.Root[1] == '#' ? 7 : -7 : 0) - (tonic.Kind.StartsWith('m') && !tonic.Kind.StartsWith("maj", StringComparison.Ordinal) ? 3 : 0);
        return key is >= -7 and <= 7 ? key : null;
    }

    [GeneratedRegex(@"^\W*([b67]\W*){3,}$")] private static partial Regex PieceOfChord();

    private static bool IsHangul(char c) => c is >= '가' and <= '힣';

    // The measure number written for a bar: from 0 when the score starts with a pickup.
    private static int Number(List<ReadBar> bars, int index) => bars[0].Length < bars[0].Full ? index : index + 1;

    /// <summary>The pictures read by the caption tab's OCR helper (PP-OCR, on this PC; it keeps no picture).</summary>
    internal static async Task<IReadOnlyList<TextBox>[]> ReadTextAsync(string helper, IReadOnlyList<ScorePage> pages, bool whole, CancellationToken token)
    {
        var folder = Directory.CreateTempSubdirectory("axicultus-ocr-");
        try
        {
            var start = new ProcessStartInfo(helper)
            {
                UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8,
            };
            start.ArgumentList.Add(whole ? "--pprec" : "--ppocr");
            for (int i = 0; i < pages.Count; i++)
            {
                string path = Path.Combine(folder.FullName, $"{i}.png");
                await File.WriteAllBytesAsync(path, pages[i].Png(), token).ConfigureAwait(false);
                start.ArgumentList.Add(path);
            }
            using var process = Process.Start(start)!;
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(token);
            limit.CancelAfter(TimeSpan.FromMinutes(2));
            var output = process.StandardOutput.ReadToEndAsync(CancellationToken.None);
            var error = process.StandardError.ReadToEndAsync(CancellationToken.None);
            try { await process.WaitForExitAsync(limit.Token).ConfigureAwait(false); }
            catch (OperationCanceledException)
            {
                try { process.Kill(entireProcessTree: true); } catch (InvalidOperationException) { }
                token.ThrowIfCancellationRequested();
                throw new McpException("The program that reads the words did not finish within 2 minutes; it was stopped.");
            }
            if (process.ExitCode != 0) throw new McpException($"The program that reads the words failed (exit code {process.ExitCode}): {(await error.ConfigureAwait(false)).Trim()}");
            using var json = JsonDocument.Parse(await output.ConfigureAwait(false));
            return [.. json.RootElement.EnumerateArray().Select(p => (IReadOnlyList<TextBox>)[.. p.GetProperty("Lines").EnumerateArray().SelectMany(l => l.GetProperty("Words").EnumerateArray())
                .Select(w => new TextBox(w.GetProperty("Text").GetString() ?? "", w.GetProperty("X").GetDouble(), w.GetProperty("Y").GetDouble(), w.GetProperty("Width").GetDouble(), w.GetProperty("Height").GetDouble()))])];
        }
        finally { HomrReader.DeleteFolder(folder.FullName); }
    }
}
