# a125 tasks

- [x] 1.1 Reproduce on main: a text row edited in Axicultus shows the new text in the preview and the old one on the output (test seen failing; closed by a120's file write).
- [x] 1.2 A text or info screen row rereads its file at a pick, a step and a send; preview, page cards, editor and output agree.
- [x] 1.3 Axicultuss: `LoadTextFile` reads files that are not code page 949.
- [x] 2.1 Review 1 (FIX FIRST, 1 HIGH, 6 MEDIUM, 4 LOW): the row keeps its object and takes the text in place; a deck or media item on air is not sent again; one step path (read, count, clamp); one read a step; one decoder for both apps.
- [x] 2.2 Review 2 (FIX FIRST, 1 MEDIUM, 5 LOW): a short 949 file is read as 949 (Hangul only, whole > broken); Next after an empty file; Previous with the output off; an .esi row in "repeat one"; the row takes the written text when the read after a save fails.
- [x] 2.3 Review 3 (MERGE after one narrowing): valid UTF-8 with any byte 80..A0 stays UTF-8.
- [ ] 3.1 Join onto the a120 branch after its second fix round (conflicts in `MainViewModel.cs`, `MainWindow.xaml.cs`; the five points of `a120\review-a2.txt`; one test: a look-only change of an info screen on the output at page 2).
- [ ] 3.2 Try by hand on an isolated copy: edit a text row while it is on air; change the file in Notepad; a deck on air under Black while a text row is edited.

## State (2026-12-25)
Joined into `fix/a120-axicultus-keeps-what-is-saved` (merge 62c97a0e, tests 7eb84b76); the branch `fix/a125-text-row-shows-its-file` (9a7aca31) stays as it was. Not merged into main, not pushed, not installed. Texts in `D:\claude-work\easislides\a125\` (report.txt, review.txt, review2.txt, review3.txt) and `a120\fix-a-report.txt` ("ROUND 3 AND THE JOIN").
- Before the join: Axicultus.Tests 6267 passed / 0 failed / 24 skipped; Axicultuss.Tests 1231 / 0 / 2; both apps Debug and Release 0 errors.
- The join (3.1, not ticked): in the row that keeps its object, the look of an info screen's file comes with the text (a120's rule: a look of the row's own stays); the edited row, not the selected one, takes an edit. Beside the asked test (page 2, a look-only change; on air, under Black and with the output off): text and look together at a pick and a step, a file partly written, the recovery file and the next slides after a look taken in place, an edit while another row is shown. Suites, builds and harness of the joined code are in a120's `tasks.md`.
- Nothing of this change was looked at on screen by a person or by a harness step made for it; the harness ran the joined app (a120set, a120kept, liveview).
- Known and left: a UTF-8 file without Hangul that holds only a division sign or a lone lower-case accented letter can be read as 949; a UTF-8 file cut inside its last character while it is being saved can be read as 949 until it is whole; the MCP server's own reader.
