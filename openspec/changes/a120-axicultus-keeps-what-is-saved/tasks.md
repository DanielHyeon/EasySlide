# a120 tasks

- [x] 1.1 Axicultus: an edit of a text file row is written into its .txt first and is there after a restart. Tests seen failing first.
- [x] 1.2 Bible row (versions only), .esi row (text into the .esi), Word row (opened in Word, read again after a save); other file rows refused with a message.
- [x] 2.1 Worship list audit: a change of the default format, a cleared own look of a song row, a template whose save failed, notes during a write. Tests no longer read the real registry.
- [x] 2.2 Settings audit: a failed save is told and does not throw; a held or broken settings file is not overwritten by defaults; caption-style.json on a PC without a profile folder; a typed font name; two splitters.
- [x] 2.3 Library audit: the info screen window writes the .esi (one writer with the list row edit); unsaved changes of the song, folder and info screen editors are asked about at a close.
- [x] 2.4 Axicultus alone: its own data and working folder on a PC without Axicultuss, and beside a used Axicultuss.
- [x] 3.1 The five branches joined; a start with the live picture hidden keeps the live list's whole height (found by the harness).
- [x] 3.2 Whole suites, both apps Debug and Release, installer test, harness on an isolated copy.
- [ ] 3.3 Two independent reviews of the net change (lists and rows; settings and start), then a gstack review.
- [ ] 3.4 Try by hand: edit a text row, an .esi row and a Bible row in the installed Axicultus, restart, open the same list in Axicultuss; Word; a real Setup exe.

## State (2026-12-25)
Branch `fix/a120-axicultus-keeps-what-is-saved`, head 830ea9b1 before this document. Not merged, not pushed, not installed. Reports in `D:\claude-work\easislides\a120\` (`join-report.txt` first).
- Suites: Axicultus.Tests 6185 passed / 0 failed / 24 skipped (main 6082 / 0 / 24), Axicultuss.Tests 1209 / 0 / 2, Axicultus.Mcp.Tests 968 / 0 / 14 in two runs (the PowerPoint classes under the lock). Both apps Debug and Release: 0 errors. Installer test `-SkipExe`: 121 PASS, 0 FAIL.
- WPF harness: the a120 restart phases 13 PASS, 0 FAIL; `gallery, liveview, a118, a086, a086b` 9 FAIL, the same nine lines as on main. Real data unchanged after every run.
- Failed once in four whole runs, passed alone three times: `LicenceCheckTests.ARenewalOfTheOtherProgramJustBeforeARegistrationIsWrittenIsSeen(honest: True)`. Not explained.
- Rule in this change that the operator may want otherwise: when the words of an .esi file WITH CHORDS would change, Axicultus leaves the file and tells the operator (it does not show chords, so it cannot keep their places); a change of the look alone is saved.
- Open for the user (current behaviour stays): the first start beside a used Axicultuss; the working folder gone; a save over another list's name; the working folder changed while running; a nameless praise book dropped at a close; a row with its own look keeps it after a library save; old JSON edits of an info screen stay invisible to list rows until the screen is saved once more; version 3.2 info screen files are refused, not converted.
- Follow-ups on their own branches: a125 (a text file row shows its file as it is now; made on top of this branch), `fix/a120-mcp-powerpoint-left-open` (the MCP server keeps a PowerPoint when a deck fails to open in a window; belongs with a122).
- After the two reviews (`a120\review-a.txt`, `review-b.txt`; answer in `a120\fix-a-report.txt`): all findings fixed but one, which is a question for the user (B7: an import or a reset of all settings with a named list open; the list puts its own default format back). The licence test that failed once is explained: the app waits one second for the other program's lock, and the two tests about the order now wait a minute.
- Suites on this round's head: Axicultus.Tests 6264 passed / 0 failed / 24 skipped; Axicultuss.Tests 1207 / 2 / 2, the two being 15 second limits on a loaded PC (they passed three times alone). 80 injected faults, 79 found; the one left is the flush of the settings file to the disk, which no test can see.
- After the second review (`review-a2.txt`, `review-b2.txt`; answer under "ROUND 2" in `fix-a-report.txt`): every finding fixed but B7, still the user's question. A settings or caption look file that another program is writing is held, not broken; a failed import or reset keeps the file unread; the operator's own choices win over a file read late, what the app writes by itself does not; the file's look comes in after the show; notes typed before a change of the working folder are kept and told; a save on its way goes to the folder it was made for; closing the output ends the looks of the show keys.
- Suites on the code of the second round: Axicultus.Tests 6346 passed / 0 failed / 24 skipped; Axicultuss.Tests 1209 / 0 / 2. Every injected fault of the round is found by a test.
- Not merged. Still open: the gstack review (3.3), trying by hand (3.4), the questions above and those in `fix-a-report.txt`; a121 and a125 change the same places (line ranges are in the report).
