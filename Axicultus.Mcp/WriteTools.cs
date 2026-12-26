using System.ComponentModel;
using ModelContextProtocol;
using ModelContextProtocol.Server;

namespace Axicultus.Mcp;

/// <summary>BackupOfCurrent: the job holding the files as they were before this restore (null when nothing was restored).
/// StillThere: files library_add or service_file_add added in the job and that are there now; a restore never deletes them.
/// Note: files somebody else changed after the job or between two of its writes, and where those bytes are kept, and files of
/// an older server's job of which that is not known; null when there are none.
/// Skipped: files that were left as they are, each with the reason; null when there are none.</summary>
public sealed record RestoreResult(string Job, IReadOnlyList<string> Restored, string? BackupOfCurrent, IReadOnlyList<string>? StillThere, string? Note = null, IReadOnlyList<string>? Skipped = null);

/// <summary>
/// The writing tools (package 2). Each refuses while a show is on air and changes only a list with a recipe, a file a
/// recipe's editableFiles names, or one service_file_add or picture_deck_create made in the same job. Before a file first changes in a job its bytes go into the job's backup; the new bytes
/// are written to a temp file in the same folder and moved over the file.
/// </summary>
[McpServerToolType]
public sealed class WriteTools(DataRoot root, JobStore jobs, IShrinkRefit refit)
{
    private const string JobHelp = "Leave job out on the first change of a service preparation; the answer gives the job id. " +
                                   "Pass that id to every later change of the same preparation, so backup_restore can undo them together.";

    private T Run<T>(string tool, string? job, string? file, Func<T> work) => jobs.Run(tool, job, file, work);

    private string Job(string? job) => jobs.UseJob(job);

    [McpServerTool(Name = "service_list_save", ReadOnly = false, Destructive = true, Idempotent = false, OpenWorld = false)]
    [Description("Saves a service list. rows: one entry per row of the new list, in order: {\"keep\": n} keeps row n of service_list_get as it is " +
                 "(byte for byte, even when its file is not on this PC: such rows are listed in MissingFiles), or a new row " +
                 "{\"kind\": \"powerpoint\"|\"text\", \"path\": full path}, {\"kind\": \"bible\", \"reference\": \"시편 2:1-12\"} (as bible_lookup), " +
                 "{\"kind\": \"song\", \"songId\": n} (as library_find), {\"kind\": \"media\", \"path\": full path of a sound or video file} with volume (0-100), " +
                 "repeat and mute (true or false) only where the operator said so. Without any the row plays with the list's own media " +
                 "settings, also when they change later; with one or more the row keeps the list's settings of today for the rest. " +
                 "A new row in place of an old one does not take the old row's options: give them again if they stay. " +
                 "The list's header is not changed. Both apps are saved at once: the list of the same name in the other app (otherApp in service_list_get) gets " +
                 "the same rows in the same order and keeps its own header and, for a row it has already, its own format (volume, repeat and mute given here go into that row too). " +
                 "Volume is a value of its own; repeat, mute and widescreen are one field of a row's format, so repeat or mute given to a row that had no such field fixes all three: those not given " +
                 "as the list has them, and where the row takes none from the list (it has none, or in Axicultus the row has another media option already) at repeat off, mute off, and widescreen on in Axicultus and off in Axicultuss. Rows that were only there go. Before the save, show the operator the rows that differ in the before/after table, and give " +
                 "otherStamp. otherApp in the answer says whether that list was saved, or why not: tell the operator. Its mediaDiffers names the media rows whose volume, repeat or mute still differ between the two lists: tell the operator those too; " +
                 "to make them the same, give the row anew with volume, repeat and mute as the operator says. otherApp: \"skip\" saves this app's " +
                 "list only; give it only when the operator said so. " +
                 "Refused, with nothing written in either app: a missing or old otherStamp while the other app has the list, a song or Bible row new to that list that is not the same there, " +
                 "a list without its own recipe .json (the operator approves one first), " +
                 "a stamp that is not the list's stamp now (the list changed since it was read: read it again), a new row whose file is " +
                 "missing or is in the server's own Admin\\Mcp folder, and anything while a show is on air. " + JobHelp)]
    public ListSaveResult ServiceListSave(
        [Description("The list name, e.g. 01.주일예배.")] string name,
        [Description("The stamp service_list_get gave.")] string stamp,
        [Description("The rows of the new list, in order.")] ListRowInput[] rows,
        [Description("The job id of this preparation, or leave out to start one.")] string? job = null,
        [Description("The stamp of otherApp in service_list_get; needed when the other app has the list.")] string? otherStamp = null,
        [Description("Leave out to save both apps. \"skip\": only this app's list, on the operator's word.")] string? otherApp = null) =>
        Run("service_list_save", job, name, () =>
        {
            jobs.RefuseOnAir();
            string id = Job(job);
            return ListSaver.Save(root, jobs, name, stamp, rows, id, otherStamp, otherApp);
        });

    [McpServerTool(Name = "text_write", ReadOnly = false, Destructive = true, Idempotent = true, OpenWorld = false)]
    [Description("Writes the text of an existing .txt file in the file's own encoding, byte order mark and line breaks. Refused: a file " +
                 "no recipe lists in editableFiles (but one service_file_add made in this same job less than 30 days ago, unchanged by others since, is taken), a hymn or song library file, a file with damaged bytes (as text_read tells; the operator repairs it first), a file that does not exist yet, a file open in another program, " +
                 "text the file's encoding cannot hold (nothing is replaced by \"?\"), a file another program changed during the edit, and anything while a show is on air. " + JobHelp)]
    public TextWriteResult TextWrite(
        [Description("Full path of the .txt file.")] string path,
        [Description("The whole new text.")] string content,
        [Description("The job id of this preparation, or leave out to start one.")] string? job = null) =>
        Run("text_write", job, path, () =>
        {
            jobs.RefuseOnAir();
            string file = jobs.Editable(path, job);
            DataRoot.CheckFile(file, ".txt");
            string id = Job(job);
            JobStore.RefuseHeldOpen(file);
            byte[] original = DataRoot.ReadShared(file);
            var (result, bytes) = TextFileWriter.Prepare(file, original, content);
            if (!result.Changed) return result with { Job = job };
            jobs.Change(id, file, original, bytes);
            return result with { Job = id };
        });

    [McpServerTool(Name = "pptx_edit", ReadOnly = false, Destructive = true, Idempotent = false, OpenWorld = false)]
    [Description("Changes a .pptx without PowerPoint. operations, in order, slide numbers as they are after the operations before: " +
                 "{\"op\": \"set_text\", \"slide\": n, \"shapeId\": id, \"paragraphs\": [...]} replaces a shape's text, each paragraph taking the format " +
                 "of the paragraph at its place (the last one's for extra paragraphs): a string, or for a paragraph whose runs differ in format " +
                 "(pptx_read gives Runs) segments [{\"text\": \"□ \", \"likeRun\": 0}, {\"text\": \"제목\", \"likeRun\": 1}]; \"\\n\" is a line break. " +
                 "Options of set_text, only when given: \"bodyUnderFirst\": true puts paragraphs 2 on where the first paragraph's text starts " +
                 "(marL = the marL written on the first paragraph, indent 0; bullets unchanged; refused when the first paragraph has no marL " +
                 "written); \"keepWords\": true writes latinLnBrk=\"0\" on every given paragraph, so PowerPoint does not wrap inside a word " +
                 "(the paragraph option 한글 단어 잘림 허용 off); \"shrinkOnOverflow\": true gives a box that does not fit itself to its text " +
                 "\"shrink text on overflow\" (normAutofit) and PowerPoint computes its shrink, as for a box that had it (Refitted gives fontScale); " +
                 "font, colour, weight and the written size stay; a box that already shrinks or resizes to fit is left as it is and Options says so. " +
                 "Without it the autofit is never changed. Nothing else of the paragraph or its runs changes. " +
                 "{\"op\": \"duplicate_slide\", \"slide\": n, \"after\": m} (after 0 = first), {\"op\": \"delete_slide\", \"slide\": n}, " +
                 "{\"op\": \"move_slide\", \"slide\": n, \"to\": m}. Pictures (JPEG and PNG by their bytes, files on this PC; a photo is turned upright, " +
                 "one longer than 3840 pixels made smaller, and its EXIF (place, owner, device, time) never goes into the deck; never stretched: a box {\"x\", \"y\", \"width\", \"height\"} in EMU as pptx_read gives it " +
                 "is where the picture must fit, centred, with its own proportions): " +
                 "{\"op\": \"insert_picture\", \"slide\": n, \"picture\": full path, \"box\"?, \"altText\"?} puts it on top of the slide, without box over the whole " +
                 "slide with a margin; {\"op\": \"replace_picture\", \"slide\": n, \"shapeId\": id, \"picture\": full path, \"altText\"?} fits it into the old " +
                 "picture's box and drops the old crop, quarter turn, picture effects and alt text (frame line, shadow, link and animation stay; the same picture on another " +
                 "slide does not change). A caption on the slide is NOT changed: it still tells of the old picture. In the same job give its box the new words with set_text (no more lines than its box was made for, one or two; for more, delete the slide and make it again with picture_slide and the new caption), or, when the new picture has none, " +
                 "delete the slide and make it again with picture_slide without caption (an emptied box leaves its dark panel); {\"op\": \"move_picture\", \"slide\": n, \"shapeId\": id, \"box\"} moves and sizes it, keeping its proportions; " +
                 "{\"op\": \"remove_picture\", \"slide\": n, \"shapeId\": id}; {\"op\": \"picture_slide\", \"after\": n, \"picture\": full path, \"caption\"?, \"altText\"?} " +
                 "makes a new slide after slide n (0 = first) with a layout and the background of the slide before (refused when the deck has no empty layout), the picture and at most two lines of caption under it. " +
                 "PictureChanges says for each what was there and what is there now; show it to the operator. " +
                 "All or nothing: the file changes only when every operation worked and the result " +
                 "passed its checks (fonts, theme, masters, layouts, untouched slides and old pictures unchanged; text and pictures read back). Refused: " +
                 "a damaged or half-downloaded picture file, a picture in a group, of a sound or video, in a shape's fill or the background, or (remove_picture) used by an animation, a deck over 2 GB with the pictures, too little free space (the deck's size on its drive, for the first edit in a job " +
                 "as much again for the backup, and for a deck over 64 MB 500 MB to spare on each drive), a new, " +
                 "deleted or moved slide in a deck with sections or custom shows, one string for a " +
                 "paragraph of mixed formats (the answer lists its runs), text in a box that fits itself to its text (shrink on overflow or " +
                 "resize shape to fit) while PowerPoint cannot recompute the fit, a file no recipe lists in editableFiles (but one service_file_add or picture_deck_create made in this same job less than 30 days ago, unchanged by others since, is taken), a library file, an old .ppt, a deck open in PowerPoint (close it there; " +
                 "it is never closed for you), a deck another program changed during the edit, and anything while a show is on air. The answer is the deck read back, and Options: for each " +
                 "slide and shape the set_text options applied, as written. A deck with large videos or pictures (over 64 MB) is edited too, in some seconds; " +
                 "Note then says where the full copy of the old deck is kept. Note also names temp files a server that was ended in the middle of a change left in the folder (removed when they are certainly its own and unchanged; a refusal names removed ones too). Tell the operator what Note says. " + JobHelp)]
    public PptxEditResult PptxEdit(
        [Description("Full path of the .pptx file.")] string path,
        [Description("The operations, in order.")] PptxOperation[] operations,
        [Description("The job id of this preparation, or leave out to start one.")] string? job = null) =>
        Run("pptx_edit", job, path, () =>
        {
            jobs.RefuseOnAir();
            if (Path.GetExtension(path).Equals(".ppt", StringComparison.OrdinalIgnoreCase))
                throw new McpException($"'{path}' is an old .ppt file; only .pptx is edited.");
            if (operations is null or { Length: 0 }) throw new McpException("No operations given.");
            if (Array.IndexOf(operations, null) is >= 0 and var empty) throw new McpException($"Operation {empty + 1} is empty (null). Nothing was changed.");
            string file = jobs.Editable(path, job);
            DataRoot.CheckFile(file, ".pptx");
            string id = Job(job);
            JobStore.RefuseHeldOpen(file);
            string? leftOver = jobs.RemoveLeftOver(Path.GetDirectoryName(file)!);
            long length = new FileInfo(file).Length, pictures = DeckLimits.PictureBytes(operations.Select(o => o.Picture));
            jobs.Limits.RefuseTooLarge(file, length, pictures);
            bool backedUp = jobs.HasBackup(id, file);
            jobs.Limits.RefuseNoRoom("this edit", "Nothing was changed.", length + pictures > jobs.Limits.Large, [(file, length + pictures), .. backedUp ? [] : new[] { (jobs.BackupFolder, length) }]);
            string edited = jobs.BeginTemp(file);
            try
            {
                var pictureChanges = new List<string>();
                string written = ""; // the SHA-256 of the edited copy, as it was last written
                var (read, readBack, fits, applied) = PptxEditor.Edit(file, edited, operations, refit, ScoreDeck.ScoresFolder(root), pictureChanges, jobs.Limits, sha => jobs.MarkTemp(edited, written = sha));
                jobs.RefuseOnAir(); // again: PowerPoint's refit and a large deck can take a while
                string? kept = jobs.Change(id, file, read, edited, written);
                string until = $"until {jobs.BackupDays} days after the last change of job {id}";
                string? note = kept is null || length <= jobs.Limits.Large ? null
                    : backedUp ? $"Somebody changed the deck between two edits of job {id}; that version ({length / (1024 * 1024)} MB) is kept too, in {kept}, {until}. Tell the operator."
                    : $"The deck as it was ({length / (1024 * 1024)} MB) is kept in {jobs.BackupFolder} {until}. " +
                      "Give this job id for the later edits of this preparation: an edit without it keeps another full copy.";
                if (leftOver is not null) note = note is null ? leftOver : $"{note} {leftOver}";
                var slides = readBack.Slides.Select(s => new SlideText(s.Number,
                    s.Shapes.Select(shape => new ShapeText(shape.Id, shape.Name, shape.Paragraphs.Select(p => p.Text).ToList())).ToList(), s.Pictures)).ToList();
                return new PptxEditResult(file, id, slides.Count, slides, fits, applied, pictureChanges.Count > 0 ? pictureChanges : null, note);
            }
            finally { jobs.EndTemp(edited); }
        });

    [McpServerTool(Name = "backups", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("The jobs with a backup, newest first: id, folder, time, and each file with its SHA-256 before the job and whether the " +
                 "file is now still byte for byte that backup. LeftOver: temp files (.tmp) beside a job's files that a server which ended in the middle of a change left; " +
                 "the next pptx_edit in that folder removes those that are certainly this server's and unchanged. Another server may be using one while it edits: ask the operator to delete one only when no edit runs.")]
    public IReadOnlyList<BackupJob> Backups() => ReadTools.Answer("The backups", jobs.List);

    [McpServerTool(Name = "backup_restore", ReadOnly = false, Destructive = true, Idempotent = false, OpenWorld = false)]
    [Description("Puts every file of one job back to its bytes before the job. All or nothing: when a backup copy does not match its hash, " +
                 "a file is gone or one is open in another program, nothing changes. The files as they are now go into a new job first " +
                 "(BackupOfCurrent), so the restore can be undone the same way. A file library_add, service_file_add or picture_deck_create added, and the old deck design_apply kept beside the new one, is not deleted: " +
                 "StillThere lists it while it is there (remove it by hand if it should go). After design_apply the restore also takes back words this job corrected in the deck before the new design; only that kept deck still has them. Note names files that somebody changed after the job (BackupOfCurrent keeps that state) or between two of its writes (a copy is kept in the job's folder), and says when this is not known: pass it on. " +
                 "Skipped, and named with the reason while the other files are restored: a file service_file_add or picture_deck_create added that this job may not change now (somebody " +
                 "changed or replaced it, it is gone, its 30 days are over, the PC's clock is before the day it was added; also when another job edited it) and a file whose path leads to another place through a link; tell the operator. Refused while a show is on air; it stops when one starts, and says which files were restored.")]
    public RestoreResult BackupRestore([Description("The job id, as backups() gives it.")] string id) =>
        Run("backup_restore", id, null, () =>
        {
            jobs.RefuseOnAir();
            var (restored, undo, stillThere, note, skipped) = jobs.Restore(id);
            return new RestoreResult(id, restored, undo, stillThere, note, skipped.Count == 0 ? null : skipped);
        });
}
