using System.ComponentModel;
using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using ModelContextProtocol;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace Axicultus.Mcp;

/// <summary>Before and After: the slide's pictures. MayBeLost: what the draft no longer has, or has otherwise, on this slide besides its look.</summary>
public sealed record DesignSlide(int Slide, string Before, string After, IReadOnlyList<string> MayBeLost);

/// <summary>Draft: the server's own copy of the draft, which design_apply takes. DeckMayBeLost: as MayBeLost, of the whole deck.
/// NewFonts: fonts the deck did not use before.</summary>
public sealed record DesignDraftResult(string Path, string Job, string Draft, string OriginalSha256, string DraftSha256, IReadOnlyList<DesignSlide> Slides,
    IReadOnlyList<string> DeckMayBeLost, IReadOnlyList<string> NewFonts, string Note, string? PicturesNote = null);

/// <summary>KeptAs: the old deck, beside the new one; a restore of the job leaves it there.</summary>
public sealed record DesignApplyResult(string Path, string Job, string Sha256, string KeptAs, string Note);

/// <summary>
/// A new design for the PowerPoint files of a special service (a122 WP4). The agent makes the redesigned file itself, in a
/// folder of its own; design_draft compares it with the deck and draws both, design_apply puts it in the deck's place once the
/// operator approved. Only decks the list's recipe names in redesignFiles, and never a sermon.
/// A draft lives in the job's backup folder (design-&lt;n&gt;: draft.pptx, the pictures, design.json) and goes with it.
/// </summary>
[McpServerToolType]
public sealed partial class DesignTools(DataRoot root, JobStore jobs, PowerPointHost host)
{
    private const string Sermon = "설교", OldSuffix = "-기존디자인";

    // design.json: what was compared and drawn, and the answer, so its other pictures can be shown later.
    private sealed record Kept(string List, string Deck, string OriginalSha256, string DraftSha256, DateTime Created, DesignDraftResult Answer);

    /// <summary>Set by tests: the pictures of every slide of a deck, without PowerPoint.</summary>
    internal Func<string, IReadOnlyList<byte[]>>? Draw { get; init; }

    /// <summary>Set by tests: whether a font is on this PC.</summary>
    internal Func<string, bool> Installed { get; init; } = DesignDraft.Installed;

    /// <summary>For tests: runs after every block of the copy that keeps the old deck.</summary>
    internal Action? DuringCopy { get; init; }

    [McpServerTool(Name = "design_draft", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
    [Description("Checks a new design of a special service's PowerPoint file and shows it beside the old one; the church's file is not touched. You make the " +
                 "redesigned file yourself: copy the deck into a folder of your own (never into the church's folders), change only how it looks there (backgrounds, " +
                 "places, fonts, sizes, colours, panels behind text) and give that file as draft. Taken only for a deck the list's recipe names in redesignFiles, inside its " +
                 "serviceFolder in the folder of this year or the next; a sermon (설교 or 說敎 in the name of the file or of a folder it is in) is always refused. Refused too: a slide more, less or in another place; words that differ by one character " +
                 "in any text box, table cell or the notes (boxes that hold text stay in the deck's order; empty panels may be added); words turned into a slide number or date field, a field added, taken out, moved or of another type (also one without letters: PowerPoint draws its number all the same), another lang of a date field, or other letters in one (leave the lang of a date field as it is, also when it has none, and do not save the draft in PowerPoint: it adds a lang and writes the letters of the date anew, so a draft saved there on another day than the deck is refused); new or changed words in the layout or master; words that were hidden and are shown now, or the other way round (a hidden shape or group they are in, moved in or out of one; a table cell a merge covers); in a text that has an automatic number anywhere, before or after, another bullet, number, start or level of ANY paragraph, also of an empty one or one with a line break only (PowerPoint counts it or starts anew after it: do not clear the format of empty lines in a numbered list, do not write its paragraph properties anew); a bullet that PowerPoint draws as a letter, a digit or a number in a circle, its own or from the shape's list style, the layout, the master's text styles or the presentation's default text style, in place of another or of none (take a sign such as • or – in a text font, or a sign of Wingdings, Wingdings 2, Wingdings 3 or Webdings that shows no number or letter, given as its character from U+0020 to U+00FF or U+F020 to U+F0FF, with that font named in the paragraph: these are told; refused as letters are also ① or Ⓐ and private-use characters in a text font, and in the font Symbol everything but its pure signs: U+002A, 002B, 002D, 00A7 to 00AF, 00B7, 00D7, 00DB to 00DF and 00E0, so not ± or ©); other bullets in the theme's object defaults, or in the notes master or the presentation's default text style when a slide has words in its notes (leave these as they are and set the bullet in the paragraph); a block for newer and older PowerPoint (mc:AlternateContent: newer transitions, zooms, equations) added, changed, moved or taken out, a new mc:Ignorable name, or an element this server does not know added, changed or taken out (leave these exactly as the deck has them; build new shapes without them; a transition is changed in PowerPoint, before design_draft or after design_apply); anything in a chart or SmartArt but its look (fills, lines, letter formats, a SmartArt's colours and style): labels, axes, titles, number formats, data, the shapes drawn in a chart, the bullets in a chart or SmartArt and the font of these bullets, a SmartArt's layout and points; more than 100,000 runs of text in one part; a font this PC does not have; a file " +
                 "PowerPoint may want to repair, or with macros, OLE objects (also a chart's workbook), or links to files outside; over 2 GB, or too little free space (each of the two files twice, and for one over 64 MB 500 MB to spare); and while a show is on air. The answer: a before and an after picture of " +
                 "every slide as files (four pairs are shown, before then after; for the others call again with job and slides, without draft: nothing is drawn anew), and MayBeLost for each slide and DeckMayBeLost: any filled shape, picture or frame in front of words that is new or changed, how many pictures changed, animations, transitions, " +
                 "sound and video, pictures, logos of the master, links, bullets, comments, embedded fonts, slide size, hidden slides that are gone, new, different, off the slide, covered, too small, see-through or set in 3D, a table drawn from right to left. Of a chart or SmartArt it says only that its look changed: compare its pictures (letters in it that are see-through, too small or out of sight are not told). The contract: refused is a word or field that differs or that changes between hidden and shown; told, never proven, is what can cover or replace words in the picture; the before and after pictures are the proof of what the audience sees, and the operator approves them. Not found: words inside pictures (the server cannot read them), letters in the " +
                 "colour of what is behind them, text that runs out of its box, letters pressed together (spacing, line distance), a thick outline over words, letters of a text set in a symbol font the deck has already, and a bullet or number that follows the font of its text (buFontTx) when that text starts with a blank in such a font: it is drawn as a sign (give the bullet a text font of its own, buFont), automatic bullets and numbers that are see-through or very small (too small and see-through are told of words only, so do not give a bullet or number a see-through colour or a tiny size), alt texts, lines and shapes without words. So show the operator the pictures of EVERY slide and every one of these lines, then ask. A later draft of the same deck in the same job takes the place of the earlier one. " +
                 "Leave job out on the first change of a service preparation; pass the id of the answer to every later change of the same preparation.")]
    public CallToolResult DesignDraftTool(
        [Description("The list name, e.g. 04.성탄예배.")] string list,
        [Description("Full path of the deck to redesign, as redesignFiles names it.")] string deck,
        [Description("Full path of the redesigned .pptx you made from a copy of that deck, in a folder of your own on a drive of this PC. Leave it out only to see more pictures of the last draft (with job and slides).")] string? draft = null,
        [Description("The job id of this preparation, or leave out to start one.")] string? job = null,
        [Description(SlideArgument.Help + ": the slides whose pictures this answer shows, four at most; the first four when left out.")] JsonElement? slides = null) =>
        jobs.Run("design_draft", job, deck, () =>
        {
            string? chosen = SlideArgument.Text(slides);
            if (string.IsNullOrWhiteSpace(draft)) return Shown(Allowed(list, deck), job, chosen);
            jobs.RefuseOnAir();
            string file = Allowed(list, deck);
            string id = jobs.UseJob(job);
            string source = Source(draft);
            long length = Length(file), draftLength = Length(source);
            jobs.Limits.RefuseNoRoom("this draft", "Nothing was drafted.", Math.Max(length, draftLength) > jobs.Limits.Large,
                (RenderTools.RenderRoot, length + draftLength + Math.Max(length, draftLength)), (jobs.BackupFolder, draftLength)); // the two copies and PowerPoint's; the draft that is kept

            // Everything is made in a temp folder first: a refusal leaves neither a draft nor a job.
            RenderTools.RemoveOld("design-*");
            string temp = Directory.CreateDirectory(Path.Combine(RenderTools.RenderRoot, "design-" + Guid.NewGuid().ToString("N")[..8])).FullName;
            try
            {
                string old = Path.Combine(temp, "before.pptx"), kept = Path.Combine(temp, "draft.pptx");
                string originalSha = JobStore.Copy(file, old), draftSha = JobStore.Copy(source, kept);
                if (originalSha == draftSha) throw new McpException("The draft is the deck itself, byte for byte; there is no new design in it.");
                var differences = DesignDraft.Compare(old, kept, Installed, jobs.Limits.Edited);
                RenderTools.Choose(chosen, differences.Slides.Count); // refused before PowerPoint starts
                var (before, after) = (Pictures(old, "deck"), Pictures(kept, "draft"));
                if (before.Count != differences.Slides.Count || after.Count != before.Count)
                    throw new McpException($"PowerPoint shows {after.Count} slides of the draft and {before.Count} of the deck, but the files hold {differences.Slides.Count}: it left out what it could not read.");

                bool newJob = jobs.FolderFound(id) is null;
                string jobFolder = jobs.FolderOf(id), folder = NewFolder(jobFolder);
                Kept stored;
                try { stored = Store(folder, list, file, id, originalSha, draftSha, kept, before, after, differences); }
                catch
                {
                    // (a disk that is full: no half of a draft stays, and no job nobody was told of)
                    try { Directory.Delete(newJob ? jobFolder : folder, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
                    throw;
                }
                jobs.Touched = true; // logged: the job has a draft now
                return Pairs(stored.Answer, chosen);
            }
            finally
            {
                try { Directory.Delete(temp, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            }
        }, "was not drafted");

    private static Kept Store(string folder, string list, string file, string id, string originalSha, string draftSha, string checkedCopy, IReadOnlyList<byte[]> before, IReadOnlyList<byte[]> after, DesignDifferences differences)
    {
        var slides = new List<DesignSlide>();
        for (int i = 0; i < before.Count; i++)
        {
            string Png(string what) => Path.Combine(folder, $"{what}-{i + 1:000}.png");
            File.WriteAllBytes(Png("before"), before[i]);
            File.WriteAllBytes(Png("after"), after[i]);
            slides.Add(new(i + 1, Png("before"), Png("after"), differences.Slides[i]));
        }
        string draft = Path.Combine(folder, "draft.pptx");
        if (JobStore.Copy(checkedCopy, draft) != draftSha) throw new IOException("the draft changed while it was kept.");
        var kept = new Kept(list, file, originalSha, draftSha, DateTime.Now, new(file, id, draft, originalSha, draftSha, slides, differences.Deck, differences.NewFonts,
            "Nothing in the church's folders was changed. Show the operator the before and after pictures of every slide and every line of MayBeLost and DeckMayBeLost; only after they said yes call design_apply with this job. " +
            "Compared were the words and fields and whether they are hidden; what can cover or replace them in the picture is told in MayBeLost, never proven, and not all there is: the server cannot read words inside a picture, and it cannot tell letters in the colour of what is behind them, or text that runs out of its box. The pictures are the proof, so look at each of them." +
            (differences.NewFonts.Count > 0 ? $" The PC that shows the service needs the new fonts too ({string.Join(", ", differences.NewFonts)}): the operator checks that before the service." : "")));
        // Last: a folder without it is no draft.
        File.WriteAllBytes(Path.Combine(folder, "design.json"), JsonSerializer.SerializeToUtf8Bytes(kept, ReadTools.Json));
        return kept;
    }

    // The stored pictures of the last draft again, other slides of it: nothing is drawn or changed.
    private CallToolResult Shown(string file, string? job, string? slides)
    {
        if (string.IsNullOrWhiteSpace(job) || string.IsNullOrWhiteSpace(slides))
            throw new McpException("Give draft, the redesigned file; or, to see more pictures of the last draft, its job and slides (e.g. \"5-8\").");
        string id = jobs.UseJob(job);
        var (_, kept) = LastDraft(jobs.FolderFound(id)!, file) ?? throw new McpException($"Job {id} has no draft of '{file}'. Call design_draft with a draft first.");
        return Pairs(kept.Answer, slides);
    }

    // The answer with the pictures of at most four slides, before then after, and how to see the next ones.
    private static CallToolResult Pairs(DesignDraftResult answer, string? slides)
    {
        const int pairs = 4;
        var chosen = RenderTools.Choose(slides, answer.Slides.Count);
        var shown = chosen.Take(pairs).ToList();
        string? note = shown.Count == answer.Slides.Count ? null
            : $"This answer shows the pictures of slides {PictureAnswer.Rest(shown, 0)} of {answer.Slides.Count}, before then after. " +
              (shown[^1] < answer.Slides.Count ? $"For the next ones call design_draft again with job {answer.Job} and slides \"{PictureAnswer.Rest(Enumerable.Range(shown[^1] + 1, Math.Min(pairs, answer.Slides.Count - shown[^1])), 0)}\", without draft. " : "") +
              "The operator has to see every slide before they say yes.";
        return PictureAnswer.Create(answer with { PicturesNote = note }, shown.SelectMany(n => new[] { answer.Slides[n - 1].Before, answer.Slides[n - 1].After }).Select(File.ReadAllBytes));
    }

    [McpServerTool(Name = "design_apply", ReadOnly = false, Destructive = true, Idempotent = false, OpenWorld = false)]
    [Description("Puts the last design_draft of this job in the deck's place. Call it only after the operator saw the before and after pictures and what may be lost, and said yes to this " +
                 "deck; operatorApproved must be true. The old deck stays beside it as <name>-기존디자인.pptx and goes into the job's backup. Refused: no draft of this deck in this job, a deck " +
                 "somebody changed since the draft (make the draft again from the deck as it is now), a draft that is not the one that was checked, an old copy <name>-기존디자인.pptx that is " +
                 "there already (never overwritten: the operator moves, renames or, when the refusal says it is the deck itself, deletes it), a deck open in PowerPoint, a deck the recipe does not name in redesignFiles any more, and while a show " +
                 "is on air. The -기존디자인 copy is the deck as it was right before the design, with its words of then: to have the old design back with these words the operator copies it over the deck. backup_restore of the job goes " +
                 "further back, to before the job's first change of the deck: words the job corrected before the design are taken back too (that copy keeps them), and the job's other files go back as well. Afterwards draw the deck with pptx_render and tell the operator to open the list again in the app.")]
    public DesignApplyResult DesignApply(
        [Description("The list name, e.g. 04.성탄예배.")] string list,
        [Description("Full path of the deck, as in design_draft.")] string deck,
        [Description("The job id design_draft gave.")] string job,
        [Description("True only when the operator approved the new design of this deck.")] bool operatorApproved) =>
        jobs.Run("design_apply", job, deck, () =>
        {
            jobs.RefuseOnAir();
            if (!operatorApproved)
                throw new McpException("The operator has to approve the new design first: show the before and after pictures and what may be lost, and call again with " +
                                       "operatorApproved true only after they said yes. Nothing was changed.");
            string file = Allowed(list, deck);
            if (string.IsNullOrWhiteSpace(job)) throw new McpException("Give the job id design_draft gave. Nothing was changed.");
            string id = jobs.UseJob(job);
            var (folder, kept) = LastDraft(jobs.FolderFound(id)!, file)
                ?? throw new McpException($"Job {id} has no draft of '{file}'. Call design_draft first. Nothing was changed.");
            string draft = Path.Combine(folder, "draft.pptx");
            if (!File.Exists(draft) || JobStore.ShaOf(draft) != kept.DraftSha256)
                throw new McpException($"The draft in {folder} is not the one that was checked and shown. Call design_draft again. Nothing was changed.");
            if (File.Exists(Path.Combine(Path.GetDirectoryName(file)!, "~$" + Path.GetFileName(file))))
                throw new McpException($"'{file}' is open in PowerPoint (its ~$ lock file is there; a crash may have left it). Close it there and call again. Nothing was changed.");
            JobStore.RefuseHeldOpen(file);
            if (JobStore.ShaOf(file) != kept.OriginalSha256)
                throw new McpException($"'{file}' was changed after the draft was made. Make the draft again from the deck as it is now, and show it to the operator again. Nothing was changed.");
            string old = jobs.HoldFile(Path.Combine(Path.GetDirectoryName(file)!, Path.GetFileNameWithoutExtension(file) + OldSuffix + ".pptx"));
            if (Path.Exists(old))
                throw new McpException($"'{old}' already exists; an old copy is never overwritten. " +
                                       (File.Exists(old) && new FileInfo(old).Length == new FileInfo(file).Length && JobStore.ShaOf(old) == kept.OriginalSha256
                                           ? "It is byte for byte the deck as it is now (a server that ended in the middle of an earlier design_apply leaves it), so nothing is lost with it: the operator may delete it, then call again."
                                           : "Ask the operator to move or rename it.") + " Nothing was changed.");

            long length = new FileInfo(file).Length, draftLength = new FileInfo(draft).Length;
            jobs.Limits.RefuseNoRoom("this new design", "Nothing was changed.", Math.Max(length, draftLength) > jobs.Limits.Large,
                [(file, length + draftLength), .. jobs.HasBackup(id, file) ? [] : new[] { (jobs.BackupFolder, length) }]);
            jobs.CopyNew(file, old, kept.OriginalSha256, DuringCopy);
            string temp = jobs.BeginTemp(file);
            try
            {
                if (JobStore.Copy(draft, temp) != kept.DraftSha256) throw new IOException("the draft changed while it was copied.");
                jobs.MarkTemp(temp, kept.DraftSha256);
                jobs.Change(id, file, kept.OriginalSha256, temp, kept.DraftSha256);
            }
            catch
            {
                // The deck was not replaced (the move is the last step): the copy made a moment ago goes again.
                try { if (JobStore.ShaOf(old) == kept.OriginalSha256) File.Delete(old); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
                throw;
            }
            finally { jobs.EndTemp(temp); }
            string name = Path.GetFileName(file), copy = Path.GetFileName(old);
            string note = $"{name} has the new design now. {copy} is the deck as it was right before this design, with its words of now. Draw {name} with pptx_render, and tell the operator to open the list again in the app. " +
                          $"To have the old design back with the words of now, the operator copies {copy} over {name}. backup_restore of this job puts the deck back as it was before the job's first change of it: that also takes back what " +
                          $"this job changed before the design (corrected words, which then are only in {copy}), and the job's other files go back too; {copy} stays, it is the operator's to keep or delete.";
            try { jobs.RecordAdded(id, old, kept.OriginalSha256, file); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
            {
                note += $" The job could not record that copy ({ex.GetType().Name}), so a restore will not name it.";
            }
            return new DesignApplyResult(file, id, kept.DraftSha256, old, note);
        });

    // The full path of a deck the list's own recipe opens for a new design, held for this call.
    private string Allowed(string list, string deck)
    {
        DataRoot.CheckLocalPath(deck);
        string full = Path.GetFullPath(deck);
        void RefuseSermon(string name)
        {
            if (IsSermon(name)) throw new McpException($"'{deck}' is a sermon ({Sermon} is in the name '{name}'); a sermon is never redesigned, whatever the recipe says.");
        }
        RefuseSermon(Path.GetFileName(full));
        string recipe = Path.Combine(root.RecipesFolder, DataRoot.CheckName(list) + ".json");
        const string ask = "The operator names the decks there (full paths); this server does not write it.";
        if (!File.Exists(recipe)) throw new McpException($"The list '{list}' has no recipe settings file of its own ({recipe}), so no deck of it is redesigned. {ask}");
        JsonElement settings;
        try { settings = JsonSerializer.Deserialize<JsonElement>(DataRoot.ReadJson(recipe), McpSettings.Options); }
        catch (JsonException ex) { throw new McpException($"{recipe} is not valid JSON ({ex.Message}), so its redesignFiles cannot be read. The operator must correct the file first."); }
        if (settings.ValueKind != JsonValueKind.Object || !settings.TryGetProperty("redesignFiles", out var files) || files.ValueKind != JsonValueKind.Array)
            throw new McpException($"{recipe} has no redesignFiles, the decks that may get a new design. {ask}");
        if (!files.EnumerateArray().Any(f => f.ValueKind == JsonValueKind.String && f.GetString() is { } listed && Names(listed, full)))
            throw new McpException($"'{deck}' is not in the redesignFiles of {recipe}. {ask}");
        string folder = jobs.ServiceFolder(list);
        if (!JobStore.IsUnder(full, folder)) throw new McpException($"'{deck}' is not inside the service folder {folder}, so it is not redesigned.");
        if (JobStore.LinkUnder(full, folder) is { } link) throw new McpException($"'{deck}' goes through '{link}', which is a link to another place, so it is not redesigned.");
        foreach (string part in full.Split(Path.DirectorySeparatorChar)) RefuseSermon(part); // (a service folder named so, or in one, too)
        jobs.RefuseClosedFolder(deck, full);
        if (JobStore.YearFolderProblem(full, folder, jobs.Now(), "Only a deck in the folder of this service's year is redesigned") is { } problem) throw new McpException(problem);
        DataRoot.CheckFile(full, ".pptx");
        return jobs.HoldFile(full);
    }

    // The name as the operator reads it: composed, without the characters nobody sees (marks, Hangul fillers); "설 교" and "설_교" too,
    // as a word of its own ("해설 교독문" is none), and in hanja. Not known as one: other spellings ("sermon", single letters, "성탄설 교"); such a
    // deck needs the operator's own entry in redesignFiles.
    private static bool IsSermon(string name)
    {
        string read = string.Concat(name.Normalize().Where(c => char.GetUnicodeCategory(c) is not (UnicodeCategory.Format or UnicodeCategory.NonSpacingMark) && c is not ('\u115F' or '\u1160' or '\u3164' or '\uFFA0')));
        return SpacedSermon().IsMatch(read);
    }

    [GeneratedRegex(@"[설說][교敎]|(?<!\p{L})[설說][\W_]+[교敎](?!\p{L})")]
    private static partial Regex SpacedSermon();

    private static bool Names(string listed, string full)
    {
        try { return DataRoot.LocalPathProblem(listed) is null && Path.GetFullPath(listed).Equals(full, StringComparison.OrdinalIgnoreCase); }
        catch (ArgumentException) { return false; } // no path at all: the other entries still count
    }

    private string Source(string draft)
    {
        DataRoot.CheckFile(draft, ".pptx");
        string full = Path.GetFullPath(draft);
        if (JobStore.InServerFolder(full)) throw new McpException($"'{draft}' is in a server's own folder (Admin\\Mcp); give the redesigned file you made in a folder of your own.");
        if (JobStore.LinkProblem(full) is { } link) throw new McpException($"'{draft}' {link}.");
        if (Library.Folders(root).Concat(ServiceFolders()).Append(root.Path).FirstOrDefault(f => JobStore.IsUnder(JobStore.RealPath(full), JobStore.RealPath(Path.GetFullPath(f)))) is { } church)
            throw new McpException($"'{draft}' is in the church's folder {church}; make the redesigned file in a folder of your own.");
        return full;
    }

    // The folder of every list's service, as its recipe names it: a draft is made in none of them.
    private IEnumerable<string> ServiceFolders()
    {
        foreach (string recipe in Directory.EnumerateFiles(root.RecipesFolder, "*.json"))
        {
            string folder;
            try { folder = jobs.ServiceFolder(Path.GetFileNameWithoutExtension(recipe)); }
            catch (Exception ex) when (ex is McpException or IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException) { continue; } // (none, or none that can be used: its own tools say so)
            yield return folder;
        }
    }

    private long Length(string file)
    {
        long length = new FileInfo(file).Length;
        jobs.Limits.RefuseTooLarge(file, length);
        return length;
    }

    private IReadOnlyList<byte[]> Pictures(string deck, string what)
    {
        try
        {
            if (Draw is not null) return Draw(deck);
            var (drawn, pngs) = RenderTools.Render(host, deck, null, jobs.Limits);
            var pictures = pngs.ToList();
            try { Directory.Delete(drawn.Folder, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            return pictures;
        }
        catch (McpException ex) when (ex.InnerException is PowerPointRefusedException { TimedOut: true })
        {
            throw new McpException($"The {what} could not be drawn within the time limit: PowerPoint did not finish with it. It may be a file PowerPoint asks a question about or cannot open, or one with very many slides; open it in PowerPoint yourself to see. Nothing was drafted. ({ex.Message})", ex);
        }
    }

    private static IEnumerable<(int Number, string Folder)> Drafts(string jobFolder) => Directory.EnumerateDirectories(jobFolder, "design-*")
        .Select(f => (int.TryParse(Path.GetFileName(f)["design-".Length..], NumberStyles.None, CultureInfo.InvariantCulture, out int n) ? n : 0, f)).Where(f => f.Item1 > 0);

    private static string NewFolder(string jobFolder) =>
        Directory.CreateDirectory(Path.Combine(jobFolder, $"design-{Drafts(jobFolder).Select(d => d.Number).DefaultIfEmpty().Max() + 1}")).FullName;

    private static (string Folder, Kept Draft)? LastDraft(string jobFolder, string deck)
    {
        foreach (var (_, folder) in Drafts(jobFolder).OrderByDescending(d => d.Number))
            if (Path.Combine(folder, "design.json") is var note && File.Exists(note) && JsonSerializer.Deserialize<Kept>(DataRoot.ReadJson(note), ReadTools.Json) is { } kept
                && kept.Deck.Equals(deck, StringComparison.OrdinalIgnoreCase)) return (folder, kept);
        return null;
    }
}
