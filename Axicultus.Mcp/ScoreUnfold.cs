using System.Text.RegularExpressions;
using System.Xml.Linq;
using ModelContextProtocol;

namespace Axicultus.Mcp;

/// <summary>One pass of a singing order: bar numbers of the folded score ("5-8" or "5"), the lyric line shown in it
/// (the lyric number of the MusicXML; null when the bars carry no lyrics) and the semitones it is drawn higher or lower
/// (-6 to 6; null or 0: as written). Key is answered, never read: the key the pass is drawn in, set on every pass of an
/// order that transposes.</summary>
public sealed record OrderPass(string Bars, int? LyricLine = null, int? Transpose = null)
{
    [System.ComponentModel.Description("Answered by the server, not read: the key this pass is drawn in.")]
    public string? Key { get; init; }
}

/// <summary>The score as it is sung: a linear MusicXML without repeat barlines, endings, segno, coda or D.C./D.S. marks,
/// every bar with at most one lyric line. FoldedBars gives the folded measure number of each drawn bar, VerseStarts the
/// drawn bar (0-based) where each verse pass begins, Order the passes drawn.</summary>
public sealed record UnfoldedScore(XDocument Document, IReadOnlyList<string> FoldedBars, IReadOnlyList<int> VerseStarts,
    IReadOnlyList<OrderPass> Order, IReadOnlyList<string> Warnings)
{
    /// <summary>The order was the caller's, not read from the marks.</summary>
    public bool OrderGiven { get; init; }
    /// <summary>The first pass of VerseStarts is what is sung once before verse 1 (a refrain, "Alleluia"): it has no verse number.</summary>
    public bool Opening { get; init; }
    /// <summary>The folded bars the order never sings ("bars 3, 5-6"), or null when every bar is sung.</summary>
    public string? NeverSung { get; init; }
    /// <summary>For each drawn bar, the lyric line of the folded score it shows (null: none).</summary>
    public IReadOnlyList<int?> LyricLines { get; init; } = [];
    /// <summary>For each drawn bar, the note from which it shows lyric line 1 instead of its own line: the pickup of a refrain
    /// written once, after a later verse's last syllable in the bar (index among the bar's notes that
    /// <see cref="MusicXmlScore"/> reads, no grace or cue notes); null when it has none.</summary>
    public IReadOnlyList<int?> Line1From { get; init; } = [];
    /// <summary>For each drawn bar, the folded bar it is (0-based index into the folded score's bars).</summary>
    public IReadOnlyList<int> Played { get; init; } = [];
}

/// <summary>Unfolds a folded score into singing order. Repeats (times, or as many passes as the endings ask), endings by
/// pass number, D.C./D.S. (al Fine, al Coda; after the jump repeats are not taken and the last ending is; see
/// <see cref="NextVerse"/> for a jump in a song of several verses), and verses:
/// a song whose lyric lines are verses is drawn once per verse with that verse's line. A repeated section with as many
/// lyric lines as passes shows line k in pass k, unless the song has verses outside it (then the verse reading wins and
/// a warning names the bars). A bar with only lyric line 1 (a refrain written once) shows it in every verse; a bar with only
/// a later line k is verse k's: left out of the other verses when it closes the song, else drawn there without words.</summary>
public static class ScoreUnfold
{
    /// <summary>The most bars an unfolded score may have: a guard against a structure that never ends.</summary>
    public const int MaxBars = 1000;

    private sealed class Bar
    {
        public required int Index;
        public required string Number;
        public required XElement Element;
        public bool Forward, Backward, Segno, Coda, ToCoda, Fine, DaCapo, DalSegno, AlFine, AlCoda;
        public int? Times;
        public SortedSet<int> Lines = [];
    }

    private sealed class Block { public int Start, End; public required HashSet<int> Numbers; }

    private sealed class Section
    {
        public int Start, End, FinalEnd, Times;
        public List<Block> Blocks = [];
        public bool PassLines;
    }

    private static readonly Regex DaCapoWords = new(@"\bD\.\s*C\.|\bD\.C\b|da\s*capo", RegexOptions.IgnoreCase);
    private static readonly Regex DalSegnoWords = new(@"\bD\.\s*S\.|\bD\.S\b|dal\s*segno", RegexOptions.IgnoreCase);
    private static readonly Regex ToCodaWords = new(@"to\s*coda", RegexOptions.IgnoreCase);
    private static readonly Regex AlFineWords = new(@"al\s*fine", RegexOptions.IgnoreCase);
    private static readonly Regex AlCodaWords = new(@"al\s*coda", RegexOptions.IgnoreCase);
    private static readonly Regex FineWords = new(@"^\s*fine\.?\s*$", RegexOptions.IgnoreCase);
    private static readonly Regex CodaWords = new(@"^\s*coda\.?\s*$", RegexOptions.IgnoreCase);
    private static readonly string[] JumpSounds = ["segno", "coda", "tocoda", "dacapo", "dalsegno", "fine"];
    private static readonly string[] AttributeOrder = ["divisions", "key", "time", "staves", "part-symbol", "instruments", "clef", "staff-details", "transpose", "directive", "measure-style"];

    private static bool IsJumpWords(string text) => DaCapoWords.IsMatch(text) || DalSegnoWords.IsMatch(text) || ToCodaWords.IsMatch(text)
        || FineWords.IsMatch(text) || CodaWords.IsMatch(text) || AlFineWords.IsMatch(text) || AlCodaWords.IsMatch(text);

    public static UnfoldedScore Unfold(MusicXmlScore score, IReadOnlyList<OrderPass>? order = null)
    {
        var part = score.Document.Root!.Elements("part").First();
        var bars = part.Elements("measure").Select((m, i) => ReadBar(m, i)).ToList();
        var warnings = new List<string>();
        var played = new List<(int Bar, int? Line)>();
        var verseStarts = new List<int>();
        bool opening = false;
        // For each drawn bar: the semitones it is moved and the order's pass it belongs to (only with an order).
        var shifts = new List<int>();
        var passOf = new List<int>();

        if (order is { Count: > 0 })
        {
            foreach (var (pass, k) in order.Select((p, k) => (p, k)))
            {
                if (pass.Transpose is < -MaxTranspose or > MaxTranspose)
                    throw new McpException($"order: the pass \"{pass.Bars}\" has transpose {pass.Transpose}; it is semitones from -{MaxTranspose} to {MaxTranspose}. Nothing was made.");
                var (from, to) = Range(bars, pass.Bars);
                if (k > 0 && from == 0) verseStarts.Add(played.Count);
                var other = new List<int>();
                for (int i = from; i <= to; i++)
                {
                    var line = Line(bars[i], pass.LyricLine ?? 1, warnings);
                    played.Add((i, line));
                    shifts.Add(pass.Transpose ?? 0);
                    passOf.Add(k);
                    if (line is { } shown && shown != (pass.LyricLine ?? 1)) other.Add(i);
                }
                if (other.Count > 0)
                    warnings.Add($"the order's pass \"{pass.Bars}\" asks for lyric line {pass.LyricLine ?? 1}, but {BarList(bars, other)} " +
                        $"{(other.Count == 1 ? "has" : "have")} only line 1 (a refrain written once) and show{(other.Count == 1 ? "s" : "")} it.");
                if (played.Count > MaxBars) throw new McpException($"The order has more than {MaxBars} bars; nothing was made.");
            }
            verseStarts.Insert(0, 0);
            var bare = played.Where(p => p.Line is null && OnlyLaterLine(bars[p.Bar])).Select(p => p.Bar).Distinct().Order().ToList();
            if (bare.Count > 0)
                warnings.Add($"{BarList(bars, bare)} {(bare.Count == 1 ? "has" : "have")} only a later lyric line and {(bare.Count == 1 ? "is" : "are")} " +
                    "drawn without words in the passes of the order that show another line.");
        }
        else
        {
            // The marks are read only when there is no explicit order: an order is how to sing a score whose marks do not resolve.
            var blocks = Endings(bars);
            var sections = Sections(bars, blocks, warnings);
            foreach (var s in sections) s.PassLines = s.Times >= 2 && LinesIn(bars, s.Start, s.FinalEnd).Count == s.Times;
            var passLineBars = sections.Where(s => s.PassLines).SelectMany(s => Enumerable.Range(s.Start, s.FinalEnd - s.Start + 1)).ToHashSet();
            var verses = bars.Where(b => !passLineBars.Contains(b.Index)).SelectMany(b => b.Lines).Distinct().Order().ToList();
            if (verses.Count >= 2)
                foreach (var s in sections.Where(s => s.PassLines))
                {
                    s.PassLines = false;
                    warnings.Add($"bars {bars[s.Start].Number}-{bars[s.FinalEnd].Number} are repeated {s.Times} times and have {s.Times} lyric lines, " +
                        $"but the song has {verses.Count} verses: drawn as verses (line k in verse k); give order to sing them as passes instead.");
                }
            var jump = Jumps(bars, warnings);
            var tail = verses.Count >= 2 ? VerseOnly(bars, sections, jump, passLineBars, warnings) : [];
            var (again, jumps) = verses.Count >= 2 ? NextVerse(bars, jump, warnings) : (0, true);
            foreach (int verse in verses.Count >= 2 ? verses : [verses.FirstOrDefault(1)])
            {
                int start = verse == verses.FirstOrDefault(1) ? 0 : again;
                verseStarts.Add(played.Count);
                // (the jump is the way to the next verse: after the last one the song goes on past it)
                int? stop = jumps || verse == verses[^1] ? null : jump.From;
                Play(bars, blocks, sections, jumps ? jump : jump with { From = null }, start, stop, verse, tail.Where(i => bars[i].Lines.Min != verse).ToHashSet(), played, warnings);
                if (start == 0 && again > 0)
                {
                    verseStarts.Add(played.FindIndex(p => p.Bar == again));
                    opening = true;
                }
            }
        }
        var line1From = new List<int?>();
        bool transposed = shifts.Any(s => s != 0);
        var keys = new List<string>();
        var document = Linear(score.Document, bars, played, verseStarts, warnings, line1From, transposed ? shifts : null, keys);
        var never = Enumerable.Range(0, bars.Count).Except(played.Select(p => p.Bar)).Order().ToList();
        // The caller's order is answered as given: its passes say which lyric line each segment shows; an order that
        // transposes names the key of each pass (two joined by an arrow when the key changes inside it).
        List<OrderPass> answered = order is { Count: > 0 }
            ? [.. order.Select((p, k) => p with { Key = transposed ? KeyNames(keys.Where((_, i) => passOf[i] == k)) : null })]
            : Passes(bars, played, verseStarts);
        return new UnfoldedScore(document, played.Select(p => bars[p.Bar].Number).ToList(), verseStarts, answered, warnings.Distinct().ToList())
        {
            OrderGiven = order is { Count: > 0 }, Opening = opening, NeverSung = never.Count == 0 ? null : BarList(bars, never),
            LyricLines = played.Select(p => p.Line).ToList(), Line1From = line1From, Played = played.Select(p => p.Bar).ToList()
        };
    }

    private static Bar ReadBar(XElement measure, int index)
    {
        var bar = new Bar { Index = index, Number = (string?)measure.Attribute("number") ?? (index + 1).ToString(), Element = measure };
        foreach (var repeat in measure.Elements("barline").Elements("repeat"))
        {
            if ((string?)repeat.Attribute("direction") == "forward") bar.Forward = true;
            else if ((string?)repeat.Attribute("direction") == "backward")
            {
                bar.Backward = true;
                if (int.TryParse((string?)repeat.Attribute("times"), out int times) && times >= 1) bar.Times = times;
            }
        }
        foreach (var sound in measure.Descendants("sound"))
        {
            bar.Segno |= sound.Attribute("segno") is not null;
            bar.Coda |= sound.Attribute("coda") is not null;
            bar.ToCoda |= sound.Attribute("tocoda") is not null;
            bar.Fine |= sound.Attribute("fine") is not null;
            bar.DaCapo |= (string?)sound.Attribute("dacapo") == "yes";
            bar.DalSegno |= sound.Attribute("dalsegno") is not null;
        }
        foreach (var type in measure.Elements("direction").Elements("direction-type"))
        {
            bar.Segno |= type.Element("segno") is not null;
            bar.Coda |= type.Element("coda") is not null;
            foreach (var words in type.Elements("words").Select(w => w.Value))
            {
                bar.DaCapo |= DaCapoWords.IsMatch(words);
                bar.DalSegno |= DalSegnoWords.IsMatch(words);
                bar.ToCoda |= ToCodaWords.IsMatch(words);
                bar.AlFine |= AlFineWords.IsMatch(words);
                bar.AlCoda |= AlCodaWords.IsMatch(words);
                bar.Fine |= FineWords.IsMatch(words);
                bar.Coda |= CodaWords.IsMatch(words);
            }
        }
        // A coda sign in a bar that also says "To Coda" is the jump, not the target.
        if (bar.ToCoda && measure.Descendants("sound").All(s => s.Attribute("coda") is null)) bar.Coda = false;
        foreach (var lyric in measure.Elements("note").Elements("lyric"))
            bar.Lines.Add(LyricNumber(lyric));
        return bar;
    }

    private static bool IsPhraseMark(XElement e) => e.Name.LocalName is "end-line" or "end-paragraph";

    // end-line and end-paragraph go before the lyric's footnote, level and editorial elements (MusicXML order).
    private static void AddMarks(XElement lyric, List<XElement> marks)
    {
        var after = lyric.Elements().FirstOrDefault(e => e.Name.LocalName is "footnote" or "level");
        foreach (var mark in marks.Select(m => new XElement(m)))
            if (after is null) lyric.Add(mark); else after.AddBeforeSelf(mark);
    }

    private static int LyricNumber(XElement lyric) => int.TryParse((string?)lyric.Attribute("number"), out int n) && n > 0 ? n : 1;

    private static List<Block> Endings(List<Bar> bars)
    {
        var blocks = new List<Block>();
        Block? open = null;
        foreach (var bar in bars)
        {
            foreach (var ending in bar.Element.Elements("barline").Elements("ending"))
            {
                string type = (string?)ending.Attribute("type") ?? "";
                if (type == "start")
                {
                    if (open is not null) blocks.Add(open);
                    var numbers = Regex.Matches((string?)ending.Attribute("number") ?? "", @"\d+").Select(m => int.Parse(m.Value)).ToHashSet();
                    open = new Block { Start = bar.Index, End = bar.Index, Numbers = numbers.Count > 0 ? numbers : [1] };
                }
            }
            if (open is not null) open.End = bar.Index;
            if (open is not null && bar.Element.Elements("barline").Elements("ending").Any(e => (string?)e.Attribute("type") is "stop" or "discontinue"))
            {
                blocks.Add(open);
                open = null;
            }
        }
        if (open is not null) blocks.Add(open);
        return blocks;
    }

    private static List<Section> Sections(List<Bar> bars, List<Block> blocks, List<string> warnings)
    {
        var sections = new List<Section>();
        int start = 0;
        for (int i = 0; i < bars.Count; i++)
        {
            if (bars[i].Forward) start = i;
            if (!bars[i].Backward) continue;
            // An ending that stops one bar before the repeat sign is taken to reach it (the bracket was drawn short).
            if (blocks.FirstOrDefault(b => b.End == i - 1 && b.Start >= start) is { } shortBlock && !blocks.Any(b => b.Start <= i && i <= b.End))
            {
                shortBlock.End = i;
                warnings.Add($"ending {string.Join(", ", shortBlock.Numbers.Order())} at bar {bars[shortBlock.Start].Number} is taken to end at the repeat sign of bar {bars[i].Number}.");
            }
            var section = new Section { Start = start, End = i, FinalEnd = i };
            // Its endings: the one ending at the repeat sign, those right before it, and those right after it (the last ending).
            for (var before = blocks.FirstOrDefault(b => b.End == i && b.Start >= start); before is not null;
                 before = blocks.FirstOrDefault(b => b.End == before.Start - 1 && b.Start >= start))
                section.Blocks.Insert(0, before);
            for (var next = blocks.FirstOrDefault(b => b.Start == section.FinalEnd + 1); section.Blocks.Count > 0 && next is not null;
                 next = blocks.FirstOrDefault(b => b.Start == section.FinalEnd + 1))
            {
                section.Blocks.Add(next);
                section.FinalEnd = next.End;
            }
            if (section.Blocks.Count == 0) section.Times = bars[i].Times ?? 2;
            else CheckEndings(bars, section);
            sections.Add(section);
            start = section.FinalEnd + 1;
            i = section.FinalEnd;
        }
        foreach (var block in blocks.Where(b => !sections.Any(s => s.Blocks.Contains(b))))
            throw Unclear($"{Name(bars, block)} belongs to no repeat (no repeat sign goes back from it or from the ending before it)");
        return sections;
    }

    private static string Name(List<Bar> bars, Block block) => $"ending {string.Join(", ", block.Numbers.Order())} at bar {bars[block.Start].Number}";

    private static McpException Unclear(string why) => new($"The singing order cannot be worked out: {why}. Correct the marks to match the picture, or give " +
        "order, e.g. [{\"bars\":\"1-8\",\"lyricLine\":1},{\"bars\":\"1-5\",\"lyricLine\":2},{\"bars\":\"9-12\",\"lyricLine\":2}]. Nothing was made.");

    /// <summary>Sets the passes of a repeat with endings and refuses endings that do not say for sure how it is sung. Pass p
    /// sings the body and the ending with number p; an ending sung before the last pass ends with a repeat sign (back to the
    /// body for the next pass), one sung only in the last pass does not. Every pass has its ending, except that the last pass
    /// may have none (it goes on after the endings). The passes: the repeat signs' times, else the highest ending number.</summary>
    private static void CheckEndings(List<Bar> bars, Section section)
    {
        string at = $"the repeat at bar {bars[section.End].Number}";
        var numbers = section.Blocks.SelectMany(b => b.Numbers).ToList();
        int endings = numbers.Max();
        int? said = Enumerable.Range(section.Start, section.FinalEnd - section.Start + 1).Select(k => bars[k].Times).Max();
        section.Times = said ?? Math.Max(2, endings);
        if (numbers.GroupBy(n => n).FirstOrDefault(g => g.Count() > 1) is { } twice)
            throw Unclear($"ending {twice.Key} is written twice in the endings of {at}");
        if (said is { } times && times < endings)
            throw Unclear($"{at} says {times} times but its endings go to {endings}");
        var missing = Enumerable.Range(1, section.Times).Where(n => !numbers.Contains(n)).ToList();
        if (missing.Count > 0 && !(missing.Count == 1 && missing[0] == section.Times))
            throw Unclear($"{at} has {section.Times} passes and no ending for pass {string.Join(", ", missing)}");
        foreach (var block in section.Blocks)
        {
            if (Enumerable.Range(block.Start, block.End - block.Start).FirstOrDefault(k => bars[k].Backward, -1) is int inside and >= 0)
                throw Unclear($"{Name(bars, block)} has a repeat sign at bar {bars[inside].Number}, before its end");
            bool back = bars[block.End].Backward;
            if (!back && block.Numbers.Where(n => n < section.Times).Order().FirstOrDefault() is int early and > 0)
                throw Unclear($"{Name(bars, block)}: pass {early} has no repeat sign to go back for pass {early + 1}");
            if (back && block.Numbers.All(n => n >= section.Times))
                throw Unclear($"{Name(bars, block)} ends with a repeat sign, but it is sung only in the last pass ({section.Times})");
        }
    }

    private sealed record JumpPlan(int? From, int To, bool AlFine, int? ToCoda, int? Coda, string Kind);

    private static JumpPlan Jumps(List<Bar> bars, List<string> warnings)
    {
        string Numbers(IEnumerable<Bar> list) => string.Join(", ", list.Select(b => b.Number));
        var segnos = bars.Where(b => b.Segno).ToList();
        if (!bars.Any(b => b.DalSegno) && segnos.Count >= 2)
        {
            segnos[^1].DalSegno = true;
            segnos[^1].Segno = false;
            warnings.Add($"segno signs at bars {Numbers(segnos)} and no D.S.: the last one, at bar {segnos[^1].Number}, is taken as D.S. back to bar {segnos[0].Number}.");
            segnos.RemoveAt(segnos.Count - 1);
        }
        var codas = bars.Where(b => b.Coda).ToList();
        if (!bars.Any(b => b.ToCoda) && codas.Count >= 2)
        {
            codas[0].ToCoda = true;
            codas[0].Coda = false;
            warnings.Add($"coda signs at bars {Numbers(codas)} and no To Coda: the first one, at bar {codas[0].Number}, is taken as To Coda (jump after it, on the way after D.C./D.S.) and bar {codas[^1].Number} as the Coda.");
            codas.RemoveAt(0);
        }
        var jumps = bars.Where(b => b.DaCapo || b.DalSegno).ToList();
        var toCoda = bars.FirstOrDefault(b => b.ToCoda);
        var coda = codas.FirstOrDefault();
        var fine = bars.FirstOrDefault(b => b.Fine);
        if (jumps.Count == 0)
        {
            var unused = bars.Where(b => b.Segno || b.Coda || b.ToCoda || b.Fine).ToList();
            if (unused.Count > 0) warnings.Add($"segno, coda or Fine marks at bars {Numbers(unused)} are not used: there is no D.C. or D.S.");
            return new(null, 0, false, null, null, "");
        }
        if (jumps.Count > 1) warnings.Add($"D.C./D.S. at bars {Numbers(jumps)}: only the first one, at bar {jumps[0].Number}, is taken.");
        var from = jumps[0];
        string kind = from.DaCapo ? "D.C." : "D.S.";
        int to = 0;
        if (from.DalSegno)
        {
            if (segnos.FirstOrDefault() is { } segno) to = segno.Index;
            else warnings.Add($"the D.S. at bar {from.Number} has no segno: it goes back to the beginning.");
        }
        bool alFine = from.AlFine, alCoda = from.AlCoda;
        if (!alFine && !alCoda)
        {
            if (toCoda is not null || coda is not null) alCoda = true;
            else if (fine is not null) alFine = true;
            if (alCoda || alFine) warnings.Add($"the {kind} at bar {from.Number} does not say al Fine or al Coda: taken as {(alCoda ? "al Coda" : "al Fine")}.");
        }
        if (alFine && fine is null) { warnings.Add($"the {kind} at bar {from.Number} is al Fine but there is no Fine: sung to the end."); alFine = false; }
        if (alCoda && (toCoda is null || coda is null))
        {
            warnings.Add(toCoda is null
                ? $"the Coda{(coda is null ? "" : $" at bar {coda.Number}")} has no To Coda: after the {kind} the song is sung on without jumping."
                : $"the To Coda at bar {toCoda.Number} has no Coda: after the {kind} the song is sung on without jumping.");
            alCoda = false;
        }
        return new(from.Index, to, alFine, alCoda ? toCoda!.Index : null, alCoda ? coda!.Index : null, kind);
    }

    /// <summary>How a D.C. or D.S. is meant in a song of several verses: the bar each verse after the first starts at, and
    /// whether the jump is taken in every verse. With a refrain before the Fine (hymns 106 and 466: refrain, Fine, verse, D.C.)
    /// the refrain is sung first and after each verse, not twice between two. Without Fine and Coda (hymns 163 and 166) the
    /// jump goes back for the next verse, and what follows it (an Amen) is sung after the last.</summary>
    private static (int Start, bool Jumps) NextVerse(List<Bar> bars, JumpPlan jump, List<string> warnings)
    {
        bool Verses(int from, int to) => LinesIn(bars, from, to).Any(l => l > 1);
        if (jump.From is not { } at) return (0, true);
        int fine = bars.FindIndex(b => b.Fine);
        if (jump.AlFine && fine >= jump.To && fine < at && !Verses(jump.To, fine) && Verses(fine + 1, at))
        {
            warnings.Add($"bars {bars[jump.To].Number}-{bars[fine].Number}, up to the Fine, are the refrain: sung first (a verse pass of its own, without a number) and after each verse ({jump.Kind} at bar {bars[at].Number}).");
            return (fine + 1, true);
        }
        if (!jump.AlFine && jump.ToCoda is null && Verses(jump.To, at))
        {
            warnings.Add($"the {jump.Kind} at bar {bars[at].Number} goes back to bar {bars[jump.To].Number} for the next verse{(jump.To > 0 ? "; the bars before it are sung once, as a verse pass of their own without a number" : "")}{(at + 1 < bars.Count ? "; what follows it is sung after the last verse" : "")}.");
            return (jump.To, false);
        }
        return (0, true);
    }

    /// <param name="stop">The bar after which this verse ends, when it is not the last of the song.</param>
    /// <param name="skip">Bars left out of this verse: the closing bars sung in another verse only.</param>
    private static void Play(List<Bar> bars, List<Block> blocks, List<Section> sections, JumpPlan jump, int start, int? stop, int verse, HashSet<int> skip,
        List<(int Bar, int? Line)> played, List<string> warnings)
    {
        var passes = sections.ToDictionary(s => s, _ => 1);
        bool jumped = false;
        int pos = start;
        while (pos < bars.Count)
        {
            if (played.Count >= MaxBars)
                throw new McpException($"The singing order runs past {MaxBars} bars (the marks make a loop). Give order to say how the song is sung. Nothing was made.");
            if (skip.Contains(pos)) { pos++; continue; }
            var section = sections.FirstOrDefault(s => s.Start <= pos && pos <= s.FinalEnd);
            int pass = section is null ? 1 : jumped ? section.Times : passes[section];
            if (section?.Blocks.FirstOrDefault(b => b.Start == pos) is { } block
                && !(jumped ? block == section.Blocks[^1] : block.Numbers.Contains(pass)))
            {
                pos = block.End + 1;
                continue;
            }
            played.Add((pos, Line(bars[pos], section is { PassLines: true } ? pass : verse, warnings)));
            if (stop == pos || (jumped && jump.AlFine && bars[pos].Fine)) return;
            if (jumped && jump.ToCoda == pos) { pos = jump.Coda!.Value; continue; }
            // Back at the repeat sign that ends this pass: the first one, or that of the ending this pass took.
            if (!jumped && section is not null && bars[pos].Backward && pass < section.Times)
            {
                passes[section] = pass + 1;
                pos = section.Start;
                continue;
            }
            if (!jumped && jump.From == pos)
            {
                jumped = true;
                foreach (var s in sections.Where(s => s.PassLines && s.FinalEnd >= jump.To))
                    warnings.Add($"after the {jump.Kind} bars {bars[Math.Max(s.Start, jump.To)].Number}-{bars[s.FinalEnd].Number} show lyric line {s.Times} (the last pass).");
                pos = jump.To;
                continue;
            }
            pos++;
        }
    }

    /// <summary>The lyric line a bar shows: the wanted one, else line 1 when it is the bar's only line (a refrain written
    /// once), else none. A bar whose only line is a later one belongs to that verse; the callers name such bars.</summary>
    private static int? Line(Bar bar, int wanted, List<string> warnings)
    {
        if (bar.Lines.Count == 0) return null;
        if (bar.Lines.Contains(wanted)) return wanted;
        if (bar.Lines.Count == 1) return bar.Lines.Min == 1 ? 1 : null;
        warnings.Add($"bar {bar.Number} has lyric lines {string.Join(", ", bar.Lines)} but not line {wanted}: drawn without lyrics there.");
        return null;
    }

    private static bool OnlyLaterLine(Bar bar) => bar.Lines.Count == 1 && bar.Lines.Min > 1;

    /// <summary>Bars whose only lyric line k is not line 1 are sung in verse k. Those that close the song (an Amen after the
    /// last verse) are left out of the other verses: their indexes are returned. Those in the middle are kept without words
    /// in the other verses. Both are named in a warning. Bars in repeats or at jump marks are never left out.</summary>
    private static HashSet<int> VerseOnly(List<Bar> bars, List<Section> sections, JumpPlan jump, HashSet<int> passLineBars, List<string> warnings)
    {
        bool InStructure(int i) => sections.Any(s => s.Start <= i && i <= s.FinalEnd) || jump.From == i || jump.ToCoda == i || jump.Coda == i || bars[i].Fine;
        var tail = new HashSet<int>();
        for (int i = bars.Count - 1; i > 0 && OnlyLaterLine(bars[i]) && !InStructure(i); i--) tail.Add(i);
        foreach (var group in tail.Order().GroupBy(i => bars[i].Lines.Min))
            warnings.Add($"{BarList(bars, group.ToList())} at the end {(group.Count() == 1 ? "has" : "have")} only lyric line {group.Key}: sung after " +
                $"verse {group.Key} only and left out of the other verses; give order to sing {(group.Count() == 1 ? "it" : "them")} elsewhere.");
        var middle = bars.Where(b => OnlyLaterLine(b) && !tail.Contains(b.Index) && !passLineBars.Contains(b.Index)).ToList();
        foreach (var group in middle.GroupBy(b => b.Lines.Min))
            warnings.Add($"{BarList(bars, group.Select(b => b.Index).ToList())} {(group.Count() == 1 ? "has" : "have")} only lyric line {group.Key}: " +
                $"verse {group.Key} shows the words, the other verses show {(group.Count() == 1 ? "the bar" : "these bars")} without words; give order to change this.");
        return tail;
    }

    /// <summary>"bar 12" or "bars 3, 7-8" by measure number, for indexes in order.</summary>
    private static string BarList(List<Bar> bars, List<int> indexes)
    {
        var parts = new List<string>();
        for (int i = 0; i < indexes.Count; i++)
        {
            int start = i;
            while (i + 1 < indexes.Count && indexes[i + 1] == indexes[i] + 1) i++;
            parts.Add(start == i ? bars[indexes[i]].Number : $"{bars[indexes[start]].Number}-{bars[indexes[i]].Number}");
        }
        return (indexes.Count == 1 ? "bar " : "bars ") + string.Join(", ", parts);
    }

    private static SortedSet<int> LinesIn(List<Bar> bars, int from, int to) => new(bars.Skip(from).Take(to - from + 1).SelectMany(b => b.Lines));

    private static (int From, int To) Range(List<Bar> bars, string text)
    {
        var parts = text.Split('-', 2, StringSplitOptions.TrimEntries);
        int from = bars.FindIndex(b => b.Number == parts[0]);
        int to = parts.Length == 1 ? from : from < 0 ? -1 : bars.FindIndex(from, b => b.Number == parts[1]);
        if (from < 0 || to < 0)
            throw new McpException($"order: '{text}' does not name bars of the score (measure numbers {bars[0].Number}-{bars[^1].Number}, written \"5-8\" or \"5\"). Nothing was made.");
        return (from, to);
    }

    /// <summary>The most semitones a pass of the order is moved, up or down.</summary>
    public const int MaxTranspose = 6;

    private static string KeyNames(IEnumerable<string> keys)
    {
        var names = new List<string>();
        foreach (string key in keys)
            if (names.Count == 0 || names[^1] != key) names.Add(key);
        return string.Join(" → ", names);
    }

    // Steps on the line of fifths (F C G D A E B, F = 0) and their pitch classes.
    private const string FifthSteps = "FCGDAEB";
    private static readonly Dictionary<char, int> PitchClass = new() { ['C'] = 0, ['D'] = 2, ['E'] = 4, ['F'] = 5, ['G'] = 7, ['A'] = 9, ['B'] = 11 };

    private static int Fifths(XElement? key) => int.TryParse(key?.Element("fifths")?.Value.Trim(), out int f) ? f : 0;

    /// <summary>The fifths of the key a pass moved by semitones is written in: the one of the two spellings with at most six
    /// sharps or flats (sharps when moving up, flats when moving down, for the six-and-six tie).</summary>
    internal static int MovedFifths(int fifths, int semitones)
    {
        if (semitones == 0) return fifths;
        int moved = ((fifths + 7 * semitones) % 12 + 12) % 12;
        if (moved > 6 || (moved == 6 && semitones < 0)) moved -= 12;
        return moved;
    }

    /// <summary>A step and alter moved by steps on the line of fifths.</summary>
    private static (char Step, int Alter) Moved(char step, int alter, int fifths) => Spelled(FifthSteps.IndexOf(step) + 7 * alter + fifths);

    /// <summary>A place on the line of fifths (F = 0, C = 1, B♭ = -1) as step and alter.</summary>
    private static (char Step, int Alter) Spelled(int at)
    {
        int index = (at % 7 + 7) % 7;
        return (FifthSteps[index], (at - index) / 7);
    }

    /// <summary>The same pitch class without a double sharp or flat: twelve places along the line of fifths.</summary>
    private static int Single(int at)
    {
        while (Spelled(at).Alter >= 2) at -= 12;
        while (Spelled(at).Alter <= -2) at += 12;
        return at;
    }

    /// <summary>How far (places on the line of fifths) a chord symbol's bass may lie from its root and keep its spelling
    /// in a moved pass: from the diminished fifth (G♭ under C) to the augmented fifth (G♯ under C).</summary>
    internal const int LowestBass = -6, HighestBass = 8;

    private static readonly string[] Accidentals = ["triple-flat", "flat-flat", "flat", "natural", "sharp", "double-sharp", "triple-sharp"];

    /// <summary>The notes (pitch and displayed accidental) and chord symbols (root and bass) of a drawn bar moved by
    /// semitones, spelled by the line of fifths from the key in force: every pitch moves as far on the line of fifths as the
    /// key signature does, and the octave follows the semitones. A chord symbol's root or bass that would get a double
    /// sharp or flat is spelled without it, and a bass outside <see cref="LowestBass"/>..<see cref="HighestBass"/> places
    /// from its root is spelled as the same pitch inside them (C♯/F a half step up is D/F♯, not D/G♭).</summary>
    private static void Transpose(XElement measure, int keyFifths, int semitones)
    {
        int shift = MovedFifths(keyFifths, semitones) - keyFifths;
        foreach (var pitch in measure.Descendants("pitch"))
        {
            if (pitch.Element("step")?.Value.Trim() is not [var step] || !PitchClass.ContainsKey(step)
                || !int.TryParse(pitch.Element("octave")?.Value.Trim(), out int octave)) continue;
            double written = double.TryParse(pitch.Element("alter")?.Value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double a) ? a : 0;
            int alter = (int)Math.Round(written);
            double micro = written - alter;
            var (newStep, newAlter) = Moved(step, alter, shift);
            int midi = 12 * (octave + 1) + PitchClass[step] + alter + semitones;
            int newOctave = (midi - PitchClass[newStep] - newAlter) / 12 - 1;
            pitch.Element("step")!.Value = newStep.ToString();
            pitch.Element("octave")!.Value = newOctave.ToString();
            double alterValue = newAlter + micro;
            if (alterValue == 0) pitch.Element("alter")?.Remove();
            else if (pitch.Element("alter") is { } alterElement) alterElement.Value = alterValue.ToString(System.Globalization.CultureInfo.InvariantCulture);
            else pitch.Element("step")!.AddAfterSelf(new XElement("alter", alterValue.ToString(System.Globalization.CultureInfo.InvariantCulture)));
            if (micro == 0 && pitch.Parent?.Element("accidental") is { } accidental && Array.IndexOf(Accidentals, accidental.Value.Trim()) >= 0 && newAlter is >= -3 and <= 3)
                accidental.Value = Accidentals[newAlter + 3];
        }
        foreach (var harmony in measure.Descendants("harmony"))
        {
            int? root = null;
            foreach (var (part, stepName, alterName) in new[] { ("root", "root-step", "root-alter"), ("bass", "bass-step", "bass-alter") })
            {
                if (harmony.Element(part) is not { } chord || chord.Element(stepName)?.Value.Trim() is not [var step] || !PitchClass.ContainsKey(step)) continue;
                int alter = int.TryParse(chord.Element(alterName)?.Value.Trim(), out int a) ? a : 0;
                int at = Single(FifthSteps.IndexOf(step) + 7 * alter + shift);
                if (part == "root") root = at;
                else if (root is { } r)
                {
                    while (at - r < LowestBass) at += 12;
                    while (at - r > HighestBass) at -= 12;
                    at = Single(at);
                }
                var (newStep, newAlter) = Spelled(at);
                chord.Element(stepName)!.Value = newStep.ToString();
                if (newAlter == 0) chord.Element(alterName)?.Remove();
                else if (chord.Element(alterName) is { } alterElement) alterElement.Value = newAlter.ToString();
                else chord.Element(stepName)!.AddAfterSelf(new XElement(alterName, newAlter));
            }
        }
    }

    private static readonly string[] MajorNames = ["C♭", "G♭", "D♭", "A♭", "E♭", "B♭", "F", "C", "G", "D", "A", "E", "B", "F♯", "C♯"];
    private static readonly string[] MinorNames = ["A♭", "E♭", "B♭", "F", "C", "G", "D", "A", "E", "B", "F♯", "C♯", "G♯", "D♯", "A♯"];

    /// <summary>"A major", "B♭ major", "F♯ minor": the key a key element writes (none: C major).</summary>
    internal static string KeyName(int fifths, string? mode)
    {
        bool minor = string.Equals(mode, "minor", StringComparison.OrdinalIgnoreCase);
        if (fifths is < -7 or > 7) return $"{fifths} fifths";
        return $"{(minor ? MinorNames : MajorNames)[fifths + 7]} {(minor ? "minor" : "major")}";
    }

    private static List<OrderPass> Passes(List<Bar> bars, List<(int Bar, int? Line)> played, List<int> verseStarts)
    {
        var passes = new List<OrderPass>();
        int start = 0;
        int? line = null;
        for (int i = 0; i < played.Count; i++)
        {
            line ??= played[i].Line;
            bool last = i + 1 == played.Count;
            // A change of the lyric line shown breaks a pass, also into a refrain written once (line 1 only): each pass
            // answers the line its bars show. Bars without lyrics go with the pass they are in.
            bool breaks = last || verseStarts.Contains(i + 1) || played[i + 1].Bar != played[i].Bar + 1
                          || (played[i + 1].Line is { } next && line is { } current && next != current);
            if (!breaks) continue;
            string from = bars[played[start].Bar].Number, to = bars[played[i].Bar].Number;
            passes.Add(new OrderPass(start == i ? from : $"{from}-{to}", line));
            start = i + 1;
            line = null;
        }
        return passes;
    }

    /// <summary>The linear MusicXML: the first part's bars in singing order, renumbered from 1, with no repeat or ending
    /// barlines and no segno, coda, D.C., D.S. or Fine marks, one lyric line per bar (as line 1), a key, time or clef
    /// written again where a jump lands on a bar whose state differs, and a final barline.</summary>
    /// A word the singing order leaves unfinished (its last syllable before a new verse pass or the end is begin or middle,
    /// or before a jump that lands on a word's start) is closed there, and one it enters in the middle is opened where it
    /// lands: the pieces are drawn as words of their own, never joined to the next word, and a warning names the bars and the
    /// syllables. A word that goes on across a jump (begun before the endings, ended in each) stays one word.
    /// line1From gets, for each drawn bar, where it starts to show line 1 as a refrain's pickup (see <see cref="UnfoldedScore.Line1From"/>).
    /// shifts (null: none moved) gives the semitones each drawn bar is moved (see <see cref="Transpose"/>); then the key
    /// signature each bar is drawn in is written at the first bar and wherever it changes, and nowhere else. drawnKeys gets
    /// the name of the key each drawn bar is drawn in.
    private static XDocument Linear(XDocument folded, List<Bar> bars, List<(int Bar, int? Line)> played, List<int> verseStarts, List<string> warnings,
        List<int?> line1From, List<int>? shifts, List<string> drawnKeys)
    {
        var drawn = new List<(XElement Measure, XElement? Key, int Fifths)>();
        var document = new XDocument(folded);
        var root = document.Root!;
        var part = root.Elements("part").First();
        foreach (var other in root.Elements("part").Skip(1).ToList()) other.Remove();
        string id = (string?)part.Attribute("id") ?? "";
        root.Element("part-list")?.Elements("score-part").Where(p => (string?)p.Attribute("id") != id).Remove();
        part.Elements("measure").Remove();

        string[] keys = ["divisions", "key", "time", "clef"];
        var startState = new List<Dictionary<string, XElement>>();
        var state = new Dictionary<string, XElement>();
        foreach (var bar in bars)
        {
            startState.Add(new(state));
            foreach (var element in bar.Element.Elements("attributes").Elements().Where(e => keys.Contains(e.Name.LocalName)))
                state[element.Name.LocalName] = element;
        }
        var endState = startState.Skip(1).Append(state).ToList();
        // The lyric lines that mark their own phrase ends (end-line, end-paragraph).
        var phrased = bars.SelectMany(b => b.Element.Elements("note").Elements("lyric"))
            .Where(l => l.Elements().Any(IsPhraseMark)).Select(LyricNumber).ToHashSet();
        XElement? lastSung = null;
        // The syllables of the word being sung (since its begin), the lyric of its last one, and where the order jumped.
        var word = new List<(XElement Lyric, string Text)>();
        (string From, string To)? jumpedInto = null, lineChange = null;
        static XElement? Syllabic(XElement lyric) => lyric.Element("syllabic");
        static string SyllabicOf(XElement lyric) => Syllabic(lyric)?.Value.Trim() ?? "single";
        void Close(string from, string? to)
        {
            if (word.Count == 0 || SyllabicOf(word[^1].Lyric) is not ("begin" or "middle")) { word.Clear(); return; }
            var lastLyric = word[^1].Lyric;
            Syllabic(lastLyric)!.Value = word.Count == 1 ? "single" : "end";
            warnings.Add($"The singing order leaves a word unfinished in bar {from} and goes on {(to is null ? "to the end" : $"at bar {to}")}: " +
                $"the syllables {string.Join(", ", word.Select(w => $"\"{w.Text}\""))} (\"{string.Concat(word.Select(w => w.Text))}\") are drawn as a word of " +
                "their own, not joined to the next one. Check the order's bars against the picture.");
            word.Clear();
        }

        int? previous = null;
        for (int i = 0; i < played.Count; i++)
        {
            var (index, line) = played[i];
            if (i > 0 && verseStarts.Contains(i))
            {
                jumpedInto = (bars[played[i - 1].Bar].Number, bars[index].Number);
                Close(jumpedInto.Value.From, jumpedInto.Value.To);
            }
            // A jump inside a pass (to an ending, the Coda, back after D.C.): a word goes on when the syllable it lands on goes
            // on with it (the word begun before the endings ends in each of them); the next syllable says (see below).
            else if (i > 0 && played[i - 1].Bar + 1 != index) jumpedInto = (bars[played[i - 1].Bar].Number, bars[index].Number);
            // Into the next bar with another lyric line: a word goes on only when that line goes on with it (a verse's
            // pickup into a refrain written once is line 1's word); the next syllable says (see below).
            else if (i > 0 && played[i - 1].Line != line) lineChange = (bars[played[i - 1].Bar].Number, bars[index].Number);
            var measure = new XElement(bars[index].Element);
            measure.SetAttributeValue("number", (i + 1).ToString());
            // Only a double barline between two parts of the song stays.
            measure.Elements("barline").Where(b => (string?)b.Attribute("location") is not (null or "right") || b.Element("bar-style")?.Value.Trim() != "light-light"
                || b.Element("repeat") is not null || b.Element("ending") is not null).Remove();
            measure.Elements("barline").Elements().Where(e => e.Name.LocalName != "bar-style").Remove();
            measure.Elements("print").Remove();
            measure.Elements("direction").Where(d => d.Elements("direction-type").Any(t => t.Element("segno") is not null || t.Element("coda") is not null
                || t.Elements("words").Any(w => IsJumpWords(w.Value)))).Remove();
            foreach (var sound in measure.Descendants("sound").ToList())
            {
                foreach (string name in JumpSounds) sound.Attribute(name)?.Remove();
                if (!sound.HasAttributes && !sound.HasElements) sound.Remove();
            }
            measure.Elements("direction").Where(d => !d.Elements("direction-type").Any() && !d.Elements("sound").Any()).Remove();
            // A later verse that goes on into a refrain written once (the next bar has line 1 only): the notes after the
            // verse's last syllable in this bar are the refrain's pickup and keep line 1's syllables, when line 1 marks a
            // phrase end just before them (as hymn 122's "보고" before "엎드려"). Without that mark they stay unsung.
            var notes = measure.Elements("note").ToList();
            static bool Sung(XElement lyric) => lyric.Elements("text").Any(t => t.Value.Length > 0);
            XElement? Line1(int k) => k < 0 ? null : notes[k].Elements("lyric").FirstOrDefault(l => LyricNumber(l) == 1 && Sung(l));
            int pickup = line is { } verse && verse != 1 && i + 1 < played.Count && played[i + 1].Bar == index + 1 && played[i + 1].Line == 1
                && bars[index + 1].Lines is { Count: 1, Min: 1 }
                ? notes.FindLastIndex(n => n.Elements("lyric").Any(l => LyricNumber(l) == verse && Sung(l))) + 1 : notes.Count;
            if (pickup < notes.Count)
            {
                int q = pickup - 1;
                while (q >= 0 && Line1(q) is null) q--;
                if (Line1(q) is not { } before || !before.Elements().Any(IsPhraseMark)) pickup = notes.Count;
            }
            line1From.Add(pickup < notes.Count ? notes.Take(pickup).Count(n => n.Element("grace") is null && n.Element("cue") is null) : null);
            for (int k = 0; k < notes.Count; k++)
            {
                var note = notes[k];
                int? show = k >= pickup && note.Elements("lyric").Any(l => LyricNumber(l) == 1 && Sung(l)) ? 1 : line;
                // A verse without phrase marks of its own ends its lines where verse 1 does: on the same note, or on its
                // last syllable before it when this verse sings nothing on that note.
                var marks = show is { } shown && shown != 1 && !phrased.Contains(shown)
                    ? note.Elements("lyric").Where(l => LyricNumber(l) == 1).Elements().Where(IsPhraseMark).ToList()
                    : [];
                XElement? kept = null;
                foreach (var lyric in note.Elements("lyric").ToList())
                    if (show is { } keep && LyricNumber(lyric) == keep)
                    {
                        lyric.SetAttributeValue("number", "1");
                        if (kept is null && Sung(lyric)) kept = lyric;
                    }
                    else lyric.Remove();
                if (kept is not null)
                {
                    lastSung = kept;
                    string syllabic = SyllabicOf(kept), text = string.Concat(kept.Elements("text").Select(t => t.Value));
                    if (lineChange is { } change && syllabic is "begin" or "single") Close(change.From, change.To);
                    lineChange = null;
                    bool open = word.Count > 0 && SyllabicOf(word[^1].Lyric) is "begin" or "middle";
                    if (jumpedInto is { } jump && syllabic is "begin" or "single") Close(jump.From, jump.To);
                    else if (jumpedInto is { } landed && !open)
                    {
                        Syllabic(kept)!.Value = syllabic == "middle" ? "begin" : "single";
                        warnings.Add($"The singing order goes on at bar {landed.To} (from bar {landed.From}) inside a word: \"{text}\" is drawn as the start " +
                            "of a word. Check the order's bars against the picture.");
                    }
                    jumpedInto = null;
                    if (SyllabicOf(kept) is "begin" or "single") word.Clear();
                    word.Add((kept, text));
                }
                if (marks.Count > 0 && (kept ?? lastSung) is { } target && !target.Elements().Any(IsPhraseMark)) AddMarks(target, marks);
            }
            if (previous != index - 1)
            {
                // A jump: the bar's own key, time or clef is dropped where it is already in force (no courtesy signs
                // at the line end before it), and what was in force at the bar in the folded score is written again.
                var before = previous is { } p ? endState[p] : new Dictionary<string, XElement>();
                bool InForce(XElement e) => before.TryGetValue(e.Name.LocalName, out var b) && XNode.DeepEquals(b, e);
                var own = measure.Elements("attributes").Elements().Where(e => keys.Contains(e.Name.LocalName)).ToList();
                own.Where(InForce).ToList().ForEach(e => e.Remove());
                measure.Elements("attributes").Where(a => !a.HasElements).Remove();
                var changed = keys.Where(k => startState[index].TryGetValue(k, out var e) && !InForce(e) && !own.Any(o => o.Name.LocalName == k))
                    .Select(k => new XElement(startState[index][k])).ToList();
                if (changed.Count > 0)
                {
                    var attributes = measure.Element("attributes");
                    if (attributes is null) measure.AddFirst(new XElement("attributes", changed));
                    else attributes.ReplaceNodes(attributes.Elements().Concat(changed).OrderBy(e => Array.IndexOf(AttributeOrder, e.Name.LocalName)).ToList());
                }
            }
            // The key in force in the folded bar (its own, else the one before it), and the key it is drawn in.
            var key = endState[index].GetValueOrDefault("key");
            int semitones = shifts?[i] ?? 0;
            if (semitones != 0) Transpose(measure, Fifths(key), semitones);
            int fifths = MovedFifths(Fifths(key), semitones);
            drawnKeys.Add(KeyName(fifths, key?.Element("mode")?.Value.Trim()));
            drawn.Add((measure, key, fifths));
            part.Add(measure);
            previous = index;
        }
        if (shifts is not null)
        {
            // The key signatures as drawn: at the first bar and where the drawn key changes (into a moved pass, and back out
            // of it); a bar's own signature that is already in force is dropped.
            string? lastKey = null;
            foreach (var (measure, key, fifths) in drawn)
            {
                string mode = key?.Element("mode")?.Value.Trim() ?? "";
                var own = measure.Elements("attributes").Elements("key").ToList();
                own.ForEach(k => k.Remove());
                if ($"{fifths} {mode}" == lastKey)
                {
                    measure.Elements("attributes").Where(a => !a.HasElements).Remove();
                    continue;
                }
                lastKey = $"{fifths} {mode}";
                var written = key is null ? new XElement("key") : new XElement(key);
                written.Elements("cancel").Remove();
                if (written.Element("fifths") is { } f) f.Value = fifths.ToString();
                else written.AddFirst(new XElement("fifths", fifths));
                var attributes = measure.Element("attributes");
                if (attributes is null) measure.AddFirst(new XElement("attributes", written));
                else attributes.ReplaceNodes(attributes.Elements().Append(written).OrderBy(e => Array.IndexOf(AttributeOrder, e.Name.LocalName)).ToList());
            }
        }
        // A word left at a jump that no syllable came after is named at that jump.
        if (jumpedInto is { } last) Close(last.From, last.To);
        else if (played.Count > 0) Close(bars[played[^1].Bar].Number, null);
        part.Elements("measure").Last().Elements("barline").Remove();
        part.Elements("measure").Last().Add(new XElement("barline", new XAttribute("location", "right"), new XElement("bar-style", "light-heavy")));
        return document;
    }
}
