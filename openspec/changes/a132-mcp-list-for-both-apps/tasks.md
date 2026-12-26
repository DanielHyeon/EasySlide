# a132 tasks

- [x] 1.1 Find first and report the facts before any change: how each app's working folder is resolved today (`DataRoot.Resolve`, `WinFormsWorkingFolder`, `WpfWorkingFolder`), what a second `DataRoot` for the other app needs (song database, Bible folder, lists folder), how `JobStore.Backup` / `RecordWritten` / `backup_restore` treat a file outside the served working folder, how `RefuseOnAir` sees a show of either app, and where an app-specific path sits in a list file (on the dev PC: only in the header's `formatData.backgroundImagePath`; read-only look, nothing copied into the repo).
- [x] 1.2 The other app's working folder: resolved the way that app resolves it, only when the server was not started with `--data-root`; a reason instead of a folder when it cannot be known (app never started, settings of another version, folder missing). A seam for tests (as `WpfSettingsFile` / `SetupRecordFile`), so no test reads this PC's profiles.
- [x] 1.3 `service_list_get`: `otherApp` in the answer (app, path, stamp, the rows that differ and on which side), or the reason there is none. The served list's part of the answer is unchanged.
- [x] 1.4 `service_list_save`: inputs `otherStamp` and `otherApp` ("skip"); every refusal is decided before the first byte is written to either file; the other list keeps its own header and follows the new list row by row: its own row (format and unknown fields with it) where it has the same item (itemId, title, folder; the first one not used yet), else a row as the server writes a new one, never the format of the served list's row; `CheckKept` holds for its header and the rows taken from it; its old bytes go into the job's backup and its new bytes are recorded as written; the answer carries the other app's result. A change of the other file between the check and the write (`SaveIfUnchanged`) leaves it unsaved and says so in the answer; the served list stays saved.
- [x] 1.5 Rows that must mean the same in the other app: a song row (same title, and folder, for that id in the other app's song database when it is another file), a Bible row (the same lookup result in the other app's working folder). File rows are the same path in both. Rows that are new in the other list only, rows kept in the served list too; a row taken from the other list is that app's own.
- [x] 1.6 Tool descriptions (`service_list_get`, `service_list_save`) say: show the operator the rows that differ in the before/after table; both lists are saved; `otherApp: "skip"` only on the operator's word. The recipes in `Axicultus.Mcp/Recipes/*.md` get the same in their list step.
- [x] 2.1 Tests, each seen failing first: every scenario of the spec; nothing written to either file on each refusal (bytes and time); the other header byte for byte; `backup_restore` brings both files back; `--data-root` never opens the other app's folder; a list of the other app in the older format (version 1) or with an unknown top field (as `CheckKept` treats the served one); a row with its own format in the other list keeps it byte for byte while its neighbour is replaced; the same item at another position; a version 1 list beside a version 2 one, both ways; two equal rows map one to one.
- [x] 2.2 Only the tests of the changed part (name the classes; the whole suite is run once right before a Setup exe). Debug and Release of Axicultus.Mcp: 0 errors.
- [ ] 2.3 The real server process once, on two rehearsal folders (never the real working folders): get, save with both stamps, restore.
- [ ] 3.1 After the Setup exe is installed with the server (Claude closed): one real preparation saves both lists. By hand.

- [x] 2.4 The review's fixes (2026-12-27): a typed notice with other words is another row (M1); a media row's volume, repeat and mute reach the other list, and what still differs is told (M2); a job holds no list its save did not write (M3); no folder is guessed for an Axicultus that never started (L2); a file's path is compared without regard to letter case (L3); tests for the surviving mutants (L4); the server's instructions say what to do when `otherApp.saved` is false (L5). L1 is written down in the proposal as known.

## State

Found (1.1), from the code; no real list or profile was opened for it:

- `DataRoot.Resolve` gives the served app's folder. Axicultuss: "config"/"root_directory" of its settings file (else its registry), else its folder on the drive. Axicultus: `General.WorkingFolder` of its settings file with the app's own fallback; refused when the app has not started yet or the file is of another settings version.
- A second `DataRoot` with the other app's name and folder gives everything: the lists folder and the Bibles lie under the folder, the song database is `SongDatabase()` (for Axicultus the one its settings choose).
- `JobStore.Backup`, `RecordWritten` and `backup_restore` go by full paths, so a list outside the served working folder is backed up and restored as any other file; the copies stay in the served app's `Admin\Mcp\backup`. A path off this PC's drives would stop a restore of the whole job, so the list of a folder there is not used.
- The on-air mark is one for both apps, so `RefuseOnAir` sees a show of either.
- The app-specific path in a list file is the header's `formatData.backgroundImagePath`; the rows' `formatData` is each app's own too (the manager's look at the dev PC, 2026-12-27).

Done: 1.2 to 1.6, 2.1 (`BothAppsListTests`, one rule in `RecipeFilesTests`), 2.2. Order of a save: all checks (both files writable too), the backups of both files, the served list, the other list; a file that was then not written is taken out of the job again.

Decided by the implementer, not by the documents:

- `otherStamp` given while the other app has no such list now: refused (the list went away after it was read).
- A list of the other app that is there and cannot be read, is read-only or is held open refuses the save; `otherApp: "skip"` saves the served list alone.
- Both apps on one lists folder: one list, saved once; the answer says so.
- The served list already as asked and the other one not: only the other one is written, in a job of its own.
- The text of a typed notice (`text`, in no file) goes with a row that is new in the other list; its format does not. Line ends (CRLF or LF) make no other words.
- `mediaDiffers` compares what a media row plays with (its own option, else the list's), not only the row's own fields: two rows without options in lists with other media settings are named. A value that comes from Axicultus' own settings is not known to the server and is named only against a row's own option.
- A new media row's given options go to the other list as given; of a kept row, what its format holds goes (repeat and mute are one field there, so both go).
- A row at another place counts as a difference in `service_list_get`, on both sides.
- Both list files are held against the other app's server for the time of a save.

Open: 2.3 cannot be done as written. The real process finds the other app only through the real profiles, and with `--data-root` it does not look for it. The process was run once with `--data-root` on a rehearsal folder (get, a refused save, save, restore; the second folder unchanged); the path of two apps is covered by the tests. 3.1 is by hand.
