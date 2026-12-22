using System.ComponentModel;
using System.Runtime.ExceptionServices;
using Axicultus.ScoreEditor;
using ModelContextProtocol;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace Axicultus.Mcp;

/// <summary>The score tools (a089 package 2): homr's independent reading of a score picture, its comparison with the
/// agent's MusicXML, the deck drawn by MuseScore, and a stored deck's pictures. All but score_deck_get are refused while
/// a show is on air (the writing tools' JobStore says whether one is). score_compare keeps its result for the MusicXML it
/// compared (<see cref="ScoreCheck"/>); score_deck_create gives a deck that check and writes a line to the writing tools' log.</summary>
/// <remarks>The MCP SDK makes one for each call: the previous random look (<see cref="LookMemory"/>) comes from the
/// server's singleton; made without one (tests), it has its own.</remarks>
[McpServerToolType]
public sealed class ScoreTools(DataRoot root, JobStore jobs, LookMemory? looks = null)
{
    internal LookMemory Looks { get; } = looks ?? new LookMemory();

    /// <summary>Set by tests: the homr engine folder (else the settings), how MuseScore is found (else MuseScoreEngine.Find),
    /// and the random source that picks a background and a look (a number from 0 up to, not including, its argument).</summary>
    internal string? HomrFolder { get; init; }
    internal Func<MuseScoreEngine?> FindMuseScore { get; init; } = MuseScoreEngine.Find;
    internal Func<int, int> Random { get; init; } = System.Random.Shared.Next;
    /// <summary>Set by tests: the folder score_deck_create makes its work folder in (else %TEMP%).</summary>
    internal string? WorkFolder { get; init; }

    [McpServerTool(Name = "score_read", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("Reads a score picture with homr (a separate optical music recognition program on this PC; the picture never leaves it), " +
                 "given to it in black and white, 1920 pixels wide. Gives per bar, as homr wrote them, the notes' pitch, duration (in quarter notes) and ties only: no " +
                 "lyrics, chords, dynamics, repeats or volta numbers. A bar whose length does not fit the time signature has BeatsDiffer and " +
                 "is listed in Flagged (a pickup and the bar completing it are not); homr writes a bar split at a line end as two short bars. " +
                 "Problem says why there is no reading (homr not installed, the picture not read, its output not a readable MusicXML, " +
                 "5 minute limit); then the song has no " +
                 "independent reading. The same picture is read once per server run. Refused while a show is on air.")]
    public Task<ScoreReading> ScoreRead([Description("Full path of the score picture (.png, .jpg), on a drive of this PC.")] string imagePath,
        CancellationToken token) =>
        AnswerAsync($"'{imagePath}'", () => HomrReader.ReadAsync(imagePath, HomrFolder ?? HomrReader.EngineFolder(root), token));

    [McpServerTool(Name = "score_transcribe", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
    [Description("Turns a score picture into the MusicXML score_deck_create draws, all on this PC: homr reads the melody five times, the OCR " +
                 "program of the caption tab reads the syllables under the staff and the chord symbols above it, and the words come from the " +
                 "song database when the song is in it (LyricsFrom). Use it instead of transcribing the picture yourself. It writes the top " +
                 "voice with pickup, ties, slurs, triplets, fermatas, repeats and 1. and 2. endings, every verse with word and phrase ends, chord symbols, title and credits; " +
                 "and D.C., D.S., Fine, segno, To Coda and coda, dynamics, cresc., dim. and hairpins, which Doubts lists each time with their bars: look whether the picture has these and no others " +
                 "(handwriting fonts are read badly). It does not write other words. Doubts names the bars the program is not sure " +
                 "of: look at those in the picture and correct the file there. It can be wrong without a doubt too (in the hymns it was " +
                 "tried on about 3 notes, 3 syllables and 3 chord symbols in 100, in lead sheets of praise songs about as many chord symbols, and more where a symbol touches the beam of the notes under it or the picture is small), so the operator compares the drawn slides with the picture. " +
                 "score_compare is no independent check of this file: both come from homr. A new file under Admin\\Mcp\\scores\\read every " +
                 "time. Takes about a minute. Refused while a show is on air.")]
    public Task<Transcription> ScoreTranscribe([Description("Full path of the score picture (.png, .jpg), on a drive of this PC.")] string imagePath,
        [Description("The title to write. Optional: else the song database's, else the one read at the top of the picture.")] string? title = null,
        [Description("The song's words, when the song database has not this song (Doubts says so): as printed in the picture, with their spaces, a phrase a " +
                     "line. They give the word and phrase ends the deck needs; every phrase once is enough. Optional.")] string? lyrics = null,
        CancellationToken token = default) =>
        AnswerAsync($"'{imagePath}'", () => ScoreTranscriber.TranscribeAsync(root, imagePath, title, HomrFolder ?? HomrReader.EngineFolder(root), token, lyrics));

    // Not read-only: it writes its check record into the data root. Idempotent: the same input leaves the same one record
    // (named by the MusicXML's SHA-256), only its time is newer.
    [McpServerTool(Name = "score_compare", ReadOnly = false, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("Compares your MusicXML transcription (folded, as the picture is written) with homr's reading of the same picture, bar " +
                 "by bar: bar count, note count, pitch, duration, ties. On both sides two short bars in a row that make one full bar are " +
                 "joined first (homr splits a bar at a line end) and every join is listed in Joined; rests in a row count as one rest. " +
                 "Each differing bar comes with both sides' notes. Status, to quote: \"no independent reading\" (homr missing or failed; " +
                 "Problem says why), \"n measures differ\" or \"no difference\". homr can be wrong too: look at a differing bar in the " +
                 "picture again, then correct it or keep it as the picture shows it. When homr read the picture, the status, the " +
                 "picture's name and SHA-256 and the time are recorded for the exact bytes of this MusicXML in " +
                 "Admin\\Mcp\\scores\\checks (the newest replaces an older one); score_deck_create and library_add give a deck " +
                 "drawn from those bytes that check, a changed file has none. Record: the record's path, or why it was not " +
                 "recorded. Only bars, notes, rests, pitches, durations and ties are compared: NotCompared lists what is not (lyrics, " +
                 "slurs, chord symbols, repeats and endings, line and paragraph marks, beams, ...), so \"no difference\" says nothing about " +
                 "them; check those against the picture yourself. Your MusicXML is refused, as by score_deck_create, without a time signature or with a note whose " +
                 "written value (type, dots, tuplet) is not its duration. Refused while a show is on air.")]
    public Task<ScoreComparison> ScoreCompare(
        [Description("Full path of your MusicXML (.musicxml or .xml), on a drive of this PC.")] string musicXmlPath,
        [Description("Full path of the score picture it was transcribed from.")] string imagePath, CancellationToken token) =>
        AnswerAsync($"'{musicXmlPath}'", async () =>
        {
            DataRoot.CheckFile(musicXmlPath, ".musicxml", ".xml");
            // The bytes are read once: the record is for exactly the bytes compared.
            var agent = MusicXmlScore.Read(musicXmlPath);
            agent.CheckWritten("The score is not compared");
            string sha = ScoreCheck.Sha(agent.Bytes!);
            var reading = await HomrReader.ReadAsync(imagePath, HomrFolder ?? HomrReader.EngineFolder(root), token).ConfigureAwait(false);
            var comparison = Mcp.ScoreCompare.Compare(musicXmlPath, agent, reading);
            return comparison with
            {
                Record = reading.Score is null ? "not recorded: homr gave no reading"
                    : ScoreCheck.Record(root, new(sha, Path.GetFullPath(musicXmlPath), comparison.Status, reading.Sha256, Path.GetFileName(imagePath), DateTimeOffset.Now))
            };
        });

    [McpServerTool(Name = "score_deck_create", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
    [Description("Draws your MusicXML transcription with MuseScore (with setting scoreEngine axicultus by Axicultus's own engine, and by MuseScore, with " +
                 "a warning, where that one cannot draw the score; DrawnBy in the answer) as a pptx for projection: unfolded into singing order (repeats, " +
                 "endings, D.C., D.S., Fine, To Coda and Coda followed, not drawn; a refrain up to the Fine that has words in lyric line 1 only is sung first and again after each verse; " +
                 "a D.S. or D.C. without Fine and Coda goes back for the next verse; verses one after another, each from a new slide, one " +
                 "lyric line per bar), 16:9, lyrics in Malgun Gothic Bold (setting scoreLyricSize, " +
                 "points from 6 to 30, default 17) with every syllable under its note as MuseScore places it, a word's syllables moved at most " +
                 "setting scoreWordPull (hundredths of an em from 0 to 55, default 15, 0 off) toward the word's centre " +
                 "(LyricDrawing gives the pull used and LargestMoveEm, the most any syllable was moved), the space between words on a line at least " +
                 "setting scoreWordGap (hundredths of an em from 0 to 100, default 40, 0 off): a word start nearer the word before it gets that room " +
                 "before its note, the syllables stay under their notes, a line that no longer fits is split between words, so a deck of dense notes can have more " +
                 "slides; a gap still too narrow is a warning with slide and words (WordGap in the answer: the setting and the lines it changed; " +
                 "LyricDrawing.SmallestGapBetweenWordsEm), no page or bar numbers, transparent score pictures over " +
                 "a background picture chosen at random from the background folder and washed toward white (setting " +
                 "scoreBackgroundWash, default 50 percent; plain white without a picture). The look (setting scoreLook, or the argument look " +
                 "for this song: plain; hymn, as the hymn decks: HYGothic-Extra navy lyrics with a white halo, a gold-brown serif title " +
                 "and verse number; modern: Pretendard; random, also without either: one of the three at random, never the same as the " +
                 "previous random pick of this server) changes letters and colours only, never notes, lines, slides or where a syllable " +
                 "is; Look in the answer names it (From: how it was chosen), each role's face, faces this PC lacks (drawn in plain's) and why the lyrics fell back " +
                 "to Malgun Gothic Bold if they did. Checked first: well-formed " +
                 "MusicXML (score-partwise, at most 5 MB, no DTD or entities) written as the picture is (folded), a time signature, each " +
                 "note's written value (<type>, <dot/>, <time-modification>) against its <duration>, and every bar's " +
                 "durations against the time signature: write a bar split at a line end as one bar, mark a pickup, the bar completing it " +
                 "and a bar split at a repeat with implicit=\"yes\"; a wrong note or bar is refused with its bar number. Only the first " +
                 "part is read and drawn (a warning names it when there are more), a voice ending before its bar is a warning. If the " +
                 "singing order cannot be worked out for sure (e.g. endings that skip a pass), nothing is made and the answer asks for " +
                 "order. A line is a lyric phrase, as in the church's hymn decks, and a slide holds two lines. Each layout MuseScore makes " +
                 "is checked against the plan and only the line or slide at fault is changed, each change named in a warning (slide, bars " +
                 "drawn and folded, words): a line MuseScore draws wider than one line is split where no word is cut; a slide too tall for " +
                 "two lines holds one; only a word wider than a line, or a single line too tall, lowers the lyric size for the deck, down " +
                 "to setting scoreLyricSizeMin (default 13; LyricDrawing gives the size used). If it still cannot be drawn, nothing is made " +
                 "and the answer names the line and what you can do: mark the words with <syllabic> (begin, middle, end; single only for a one-syllable word) " +
                 "and end each phrase with <end-line/> in the <lyric> of its last syllable, <end-paragraph/> where the slide ends too " +
                 "(before a refrain); a later lyric line with no mark of its own takes verse 1's (one with any mark keeps only its own). " +
                 "A verse number printed in the picture goes before the verse's first syllable in the same <text> (\"1. \" then the syllable); in a song of more than " +
                 "one verse pass it is taken off the syllable and drawn once, big, before the first syllable of the slide where the pass starts (a pass without one gets " +
                 "its place in the order), in every look, that line made narrower for it (VerseNumbers in the answer: verse, slide, number). The title is drawn " +
                 "at 34 points, as the hymn decks' title line, smaller (6 points at a time, down to MuseScore's 22) while it touches what is beside or below it " +
                 "or slide 1 cannot hold its lines with it, with a warning (TitleSize in the answer). The next line starts just before the next phrase's first " +
                 "note, inside the bar if need be (the bar is split in the drawn copy only), or at the barline when only rests come between. " +
                 "A line of four bars holds about 14 sung quarter or eighth notes at 17 points (fewer at a larger size): a phrase " +
                 "wider than that is split at the word boundary nearest its middle, and the answer lists each split; unmarked phrases are " +
                 "broken by width with a warning. The pptx, both MusicXML files (folded as given, unfolded " +
                 "as drawn) and one picture per slide go to a new folder Admin\\Mcp\\scores\\<id> (a new id every call, nothing is " +
                 "overwritten, nothing is written to the library). The answer has the paths, the order drawn (OrderFrom: read from the " +
                 "marks, or your order as given; NeverSung: the bars it never sings, only when there are some) and the slide each verse pass (each time the song " +
                 "starts again from its first bar) starts on, the text of every line of each slide with where it starts and the lyric " +
                 "line whose words it shows (LyricLine: a refrain written once in line 1 is 1 after every verse), the phrases split, warnings for what was " +
                 "assumed, the background used, a summary of the drawn score (bars with their folded " +
                 "bar numbers, notes per bar, lyrics per verse with bars where notes and syllables do not match), Check (score_compare's " +
                 "recorded status for these exact MusicXML bytes with the picture's name and time, or \"no independent check\"; also in " +
                 "deck.json, and library_add reports it) and the slide pictures as they look (the first 8 shown, long edge at most 1568 " +
                 "pixels, a note when there are more; score_deck_get gives the rest): compare them with the source picture. fileName is only " +
                 "recorded for library_add. One line goes to the log in Admin\\Mcp\\log. Without MuseScore nothing is made, unless Axicultus's own engine is set and can draw the score. Refused while a show is on air.")]
    public Task<CallToolResult> ScoreDeckCreate(
        [Description("Full path of your MusicXML (.musicxml or .xml), on a drive of this PC.")] string musicXmlPath,
        [Description("The file name the deck gets in the library later, a plain .pptx name: \"<title> (<key>) 콘티.pptx\".")] string fileName,
        [Description("The job id of this service preparation, if one was given by an earlier writing tool.")] string? job = null,
        [Description("The singing order, when it differs from the printed marks or they cannot be worked out: passes in order, each " +
                     "{\"bars\": \"5-8\", \"lyricLine\": 2} with measure numbers of your MusicXML and the lyric line (verse) shown; a " +
                     "pass that starts at the first bar starts a new verse on a new slide. A pass that ends inside a word (its last " +
                     "syllable begin or middle) leaves that word unfinished: a warning names it. Bars that have only lyric line 1 " +
                     "show it whatever line the pass asks for (a warning says so). \"transpose\": n (semitones, -6 to 6) draws that pass " +
                     "higher or lower, when the operator says it is sung so or an earlier deck shows it (not for a key change printed in the " +
                     "picture: that belongs in the MusicXML): its notes, accidentals and chord symbols move, spelled in the key whose signature " +
                     "has at most six sharps or flats (A up one is B♭), the signature is drawn at the pass's first bar and again where the next " +
                     "pass's key differs; your MusicXML and score_compare are unchanged. The answer's order then gives each pass's key.")] OrderPass[]? order = null,
        [Description("A picture file name in the background folder to use instead of a random one (to keep the background of an " +
                     "earlier draw).")] string? background = null,
        [Description("The look for this song only (plain, hymn, modern, or random), when the operator fixed one for it, or to draw a " +
                     "song again in the look its first answer named. Without it the setting scoreLook decides; without that too, one of " +
                     "the three at random (random: the same), never the previous random pick. An unknown name draws plain, with a warning.")] string? look = null,
        CancellationToken token = default) =>
        AnswerAsync($"'{musicXmlPath}'", async () =>
        {
            // One log line, no job: a new folder replaces nothing, so there is nothing to restore.
            try
            {
                var (result, pictures) = await ScoreDeck.CreateAsync(root, musicXmlPath, fileName, job, order, background, Random, FindMuseScore, token, WorkFolder, look, Looks).ConfigureAwait(false);
                jobs.Log("score_deck_create", result.Id, fileName, "ok", change: true);
                return PictureAnswer.Create(result, pictures);
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                jobs.Log("score_deck_create", null, fileName, "refused: " + ex.GetType().Name, change: false);
                throw;
            }
        });

    [McpServerTool(Name = "score_deck_get", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("A deck score_deck_create stored: its manifest (deck.json: order, verses, background, check, warnings) and slide " +
                 "pictures as they look, at most 8 per call, long edge at most 1568 pixels. Without slides, the first 8 and a note when " +
                 "there are more. Works while a show is on air.")]
    public Task<CallToolResult> ScoreDeckGet(
        [Description("The deck id score_deck_create gave.")] string id,
        [Description(SlideArgument.Help + ", at most 8.")] System.Text.Json.JsonElement? slides = null, CancellationToken token = default) =>
        AnswerAsync($"deck '{id}'", () =>
        {
            var (view, pictures) = ScoreDeck.Get(root, id, SlideArgument.Numbers(slides));
            return Task.FromResult(PictureAnswer.Create(view, pictures));
        }, onAirToo: true);

    private async Task<T> AnswerAsync<T>(string what, Func<Task<T>> work, bool onAirToo = false)
    {
        if (!onAirToo && jobs.OnAir()) throw new McpException("A show is on air (Axicultuss or Axicultus has its output on); the score tools wait until it ends.");
        try { return await work().ConfigureAwait(false); }
        catch (TimeoutException ex) { throw new McpException($"{what}: {ex.Message}", ex); }
        catch (Exception ex) when (ex is not McpException and not OperationCanceledException)
        {
            // The same wording as the reading tools for file, XML and other errors; the original stack trace is kept.
            return ReadTools.Answer<T>(what, () =>
            {
                ExceptionDispatchInfo.Throw(ex);
                return default!;
            });
        }
    }
}
