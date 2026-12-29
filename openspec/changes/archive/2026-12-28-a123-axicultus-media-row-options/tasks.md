# a123 tasks

- [x] 1.1 Options of a media row field by field: the row's, else the list's, else the app's; the monitor falls back to the list's, then the usual output. Tests seen failing first (30 of 38).
- [x] 1.2 The same file in the next row: its options are applied without a reload; position and play state stay.
- [x] 1.3 A media row whose file is missing plays nothing and names the file.
- [x] 2.1 Review 1 (FIX FIRST: the previous list's defaults reached every row; test gap; 2 LOW): fixed.
- [x] 2.2 Review 2 (FIX FIRST: a save invented header fields 50-56): a list without media defaults is saved without invented values; the monitor name after every load.
- [x] 2.3 Review 3 (FIX FIRST: such a list took the defaults of the list opened before): the saved list says "no default media" itself (51=, 55=1, 56=); the reviewer tried this fix in 34 sequences.
- [x] 2.4 Axicultuss reads a missing balance (53) of a list header as 0, not -1.
- [x] 2.5 The same file in the next row also takes the row's options when the clip is loaded but not playing (ended, stopped, paused) and the row goes live; a missing file sent live is named on the status line.
- [x] 3.1 Second, independent look at the net change (the gstack review skill did not run in the session; done by its checklist): two code findings fixed (2.5), two spec texts corrected (a list with an empty header; the monitor at going live).
- [ ] 3.2 Try by hand on an isolated copy: a real video on the output with two rows of the same file, a row with a monitor that is not connected, a deleted file.
- [x] 4.1 Joined with main 23be22e7 (merge of main into the branch, 2026-12-28): 10 conflict hunks in 5 files, both sides kept. Three places without a text conflict set right: a stopped video set aside (a128) is not loaded again when its row goes live; a default medium set by hand on a list without one marks the list to be saved (main saves the list at each change of a default format); the known list format is refreshed after a recovered queue.
- [x] 4.2 Review of the join (MERGE AFTER FIXES, no HIGH): the preparation server (`Axicultus.Mcp/ListSaver.cs`) now reads an Axicultus row field by field too (it wrote `54=6` over a muted list's row and named differences wrongly); a default medium that the settings file did not take but that holds for the run is the list's and is saved with it; texts on a list with an empty header corrected.
- [x] 4.3 Re-review of the fixes only (no code finding): the description of `service_list_save`, the requirement of service-prep-mcp (MODIFIED here) and the a123 texts corrected.

## State (2026-12-25)
Branch `fix/a123-axicultus-media-row-options` from main 019bba75, head ad276618 plus this document. Not merged, not pushed, not installed. Texts in `D:\claude-work\easislides\a123\` (report.txt, review.txt, review2.txt, review3.txt).
- Axicultus.Tests 6198 passed / 0 failed / 24 skipped (first runs had time-limit failures in untouched licence and PowerPoint worker tests; each passed alone). Axicultuss.Tests 1210 / 0 / 2. Both apps Debug and Release: 0 errors.
- Harness `a123`: 0 FAIL, real data unchanged.
- Known and left: a list with an empty header keeps taking the media defaults of the list opened before until a default format is changed in it (the operator's open question 1); windowed state lost on a display refresh (also on main); the installed older Axicultuss writes 53=-1 at its next save (not audible).
- `MediaKeys.cs` and its tests are not in the diff.

## State (2026-12-28)
Main 23be22e7 merged into the branch. Not pushed, not installed. Texts in `D:\claude-work\easislides\a123\join\` (review.txt, review-fixes.txt, harness outputs).
- No whole test run (the user's rule: only the tests of the changed part). Axicultus.Tests: 794 passed / 0 failed in the media, list, keep and session format group; after the review fixes 71 / 0 in the media row and list default group. Axicultus.Mcp.Tests: 79 / 0 (BothAppsListTests, MediaRowTests, ServerTests, ServiceListSaveTests). Axicultuss.Tests: 9 / 0 (SessionFormatHeaderTests, MediaRow, ListDefaultFormat). The new tests were seen failing on the old lines.
- Harness on the joined code: `a123` 3 PASS; `a128` and `a128p` 0 FAIL; `a128j` 296 PASS; `a130` 93 PASS; real data unchanged in every run.
- 3.2 (by hand) is still open. The openspec tool is not installed on this PC: the change was not validated by it.
- Left from the re-review: when the settings file cannot be written and an earlier write failed already, the status line keeps "cannot save the default media settings" although the value is in use and the list is saved with it.
- Install the app and the preparation server together: an Axicultus from before a123 does not take the list's mute for a row the new server wrote.
