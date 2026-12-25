# a123 tasks

- [x] 1.1 Options of a media row field by field: the row's, else the list's, else the app's; the monitor falls back to the list's, then the usual output. Tests seen failing first (30 of 38).
- [x] 1.2 The same file in the next row: its options are applied without a reload; position and play state stay.
- [x] 1.3 A media row whose file is missing plays nothing and names the file.
- [x] 2.1 Review 1 (FIX FIRST: the previous list's defaults reached every row; test gap; 2 LOW): fixed.
- [x] 2.2 Review 2 (FIX FIRST: a save invented header fields 50-56): a list without media defaults is saved without invented values; the monitor name after every load.
- [x] 2.3 Review 3 (FIX FIRST: such a list took the defaults of the list opened before): the saved list says "no default media" itself (51=, 55=1, 56=); the reviewer tried this fix in 34 sequences.
- [x] 2.4 Axicultuss reads a missing balance (53) of a list header as 0, not -1.
- [ ] 3.1 gstack review of the net change.
- [ ] 3.2 Try by hand on an isolated copy: a real video on the output with two rows of the same file, a row with a monitor that is not connected, a deleted file.

## State (2026-12-25)
Branch `fix/a123-axicultus-media-row-options` from main 019bba75, head 3c7d9995 plus this document. Not merged, not pushed, not installed. Texts in `D:\claude-work\easislides\a123\` (report.txt, review.txt, review2.txt, review3.txt).
- Axicultus.Tests 6182 passed / 0 failed / 24 skipped (a first run had 3 time-limit failures in untouched code; each passed alone). Axicultuss.Tests 1210 / 0 / 2. Both apps Debug and Release: 0 errors.
- Harness `a123`: 0 FAIL, real data unchanged.
- Known and left: windowed state lost on a display refresh (also on main); a default set by hand on a list with an empty header is not saved into it (also on main); the installed older Axicultuss writes 53=-1 at its next save (not audible).
- `MediaKeys.cs` and its tests are not in the diff.
