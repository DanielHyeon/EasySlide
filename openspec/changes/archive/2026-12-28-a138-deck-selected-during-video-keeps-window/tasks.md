# a138 tasks

Base: branch `fix/a136-slide-step-keeps-video-and-transition`, head 69d726a0 (it holds a135 7ec8774a). App: Axicultuss (WinForms). Nothing in `Axicultus\` or `Axicultus.Mcp\` changes.

Known from a136 round 4 (`D:\claude-work\easislides\a136\report.txt`, "JOIN 2" J-1 and "ROUND 4"; probes in `a136\round4\`): the cause, the cost of each part, and the times of "one slide a turn" (0.5 s for the opening, then 97-154 ms a slide; longest stand of the projected video 0.44-0.53 s against 0.26 s).

## 1 Plan (before any product change)

- [x] 1.1 Verse markers from the file: read the notes of a .pptx without PowerPoint and compare with `ParseVersesFromPresentation` on decks with markers, without notes, with a notes page without a body placeholder, with a chorus on two slides, and with hidden slides. Say what is used to read the file (what the project already has; no new package).
- [x] 1.2 Where the one-slide-a-turn work lives. `BuildScreenDumps` already ends before its next slide when its callback says so, and `ExportSlidesAhead` starts it again later: use that way if it fits. Name every caller that needs the pictures or the markers at once (the sending of the deck, the verse buttons, the preview) and say what each gets while the work is not done.
- [x] 1.3 If the plan needs more than about 200 product lines, a change of the sending path that is more than "the sending goes first", or the markers cannot be read from the file: stop, write the grounds and the numbers in the report, and hand back before 2.

## 2 Change

- [x] 2.1 While a PowerPoint show runs, a selected deck without pictures gets them one slide a turn; the window's thread is free between the turns. No turn holds it longer than 0.7 s, the opening too.
- [x] 2.2 The preview shows the pictures as they come.
- [x] 2.3 Another row selected, the show ended, the app closed: the rest is not made, the file this work opened is closed, its COM objects are released. The deck sent: the sending goes first and is as with all pictures.
- [x] 2.4 Unchanged, each checked by a run or a test: a deck selected while no show runs (same path, not slower: min/median/max of 10); pictures made ahead at idle (a092); nothing opened ahead while a deck is live (a135); `IdleOpenLimitMs` 3000; the gate's rules.

## 3 Checks

- [x] 3.1 Unit tests of the changed part only (`--filter "...&Category!=RealChurchFiles&Category!=Slow"`); say that the whole suite was not run. The marker reader has tests of its own; see each new test fail without the change.
- [x] 3.2 Harness, two screens, a full-screen video playing: longest hold of the window's thread and time from a slide key to the new slide while the pictures are made (decks of 1, 4, 12 and 29 slides; before and after); no key lost; no "not responding" notice; longest stand of the projected video against the same video without the work; all pictures there at the end. The cases of 2.3 as PASS/FAIL lines.
- [x] 3.3 Reruns against the base, line by line: `A134_CASE` step=1, step=2, change=1, ahead=1, and the phases `showkeys`, `editeddeck`, `liveview`.
- [x] 3.4 Builds of Axicultuss, Axicultus and Axicultuss.Tests in Debug and Release, 0 errors.
- [x] 3.5 Independent review (the manager starts it). Review 1: merge after fixes (H1 and H2 repaired in round 3); review 2 (f6499806..fea6d4a0): MERGE.
- [ ] 3.6 By hand in the installed Axicultuss on the real second screen: a deck with a video live, a deck added to the list selected during the video.

## State

Round 1: task 1 is done, stopped at 1.3 before any product change. Report: `D:\claude-work\easislides\a138\report.txt`.

- 1.1: the markers, the slide count and the slide shape read from the .pptx (System.IO.Compression, System.Xml.Linq) are the same as PowerPoint's on 12 decks, one of them made with the cases above.
- 1.2: the way of `BuildScreenDumps` and its callback does not fit: each start opens the file again (0.4 to 0.65 s in a video) and begins at slide 1. The file has to stay open between the turns. The preview and the sent deck get the slide count and the markers at once, the pictures one by one.
- 1.3: a draft, kept outside the branch (`a138\round1\draft.patch`), adds about 347 lines, 205 of them statements; the limit is about 200. Measured on a copy, one run: longest hold 0.23 to 0.32 s for 1 to 29 slides, longest stand of the video 0.03 to 0.19 s over the video alone.
- A step out of a playing video holds the window 1.2 to 1.3 s with and without this work (two moves of the show). The spec's 0.7 s for a slide key needs a definition: the new slide on the screen, or the wait that this work adds.

Round 2: direction B is built (the manager accepted about 350 lines); 2.1 to 3.4 are done, 3.5 and 3.6 are open. Report: `a138\report.txt`, "ROUND 2".

- Product: 352 lines added, 10 removed. The deck's notes are read from the file (`OfficeLib\SlideNotesFile.cs`), the pictures are made one a turn (`OfficeLib\PowerPoint.SlideImageWork.cs`, `FrmMain.PowerPointAhead.cs`). `PowerPointGate.cs` is not changed.
- 3.1: 41 tests of the four changed classes pass; 17 mutations of the product code each fail a test. The whole suite was not run.
- 3.2: harness `A134_CASE` decks=11,select=1 to 4 (`A138SelectPhase.cs`), all PASS. Longest hold 0.23 to 0.44 s for 1 to 29 slides (base 1.8 to 28.3 s); 12 slide keys during the work, delayed 0/46/196 ms by it (min/median/max), none lost.
- 2.4: 12 slides selected 10 times with no show: 569/596/745 ms (base 598/605/1174 ms).
- 3.3: the same PASS lines as on the base, no FAIL.
- When PowerPoint hangs during a turn, the window is held as before: a picture is given up after 5 s, then the work goes on when PowerPoint answers.
- A deck saved again during the work: the preview keeps the first version's pictures, without a record, until the row is selected again.

Round 3 (after review 1; the user limited it to the two HIGH findings):

- H1 repaired: the deck on the output gets all its pictures and its record whatever row is selected after it. When another row's work ends, the output deck's work is started again; a next row that only PowerPoint can read (.ppt) no longer ends it. Harness select=5.
- H2 repaired: the end of the work asks PowerPoint first (1 s at most, not at all when it is known not to respond) and closes the file before anything is released; the show's end closes the file in its own clean-up. Harness select=6.

Follow-up, not repaired (review 1):

- M1: a live deck saved with other content within a few seconds of its sending can keep old pictures under the new version's valid record, until the file is saved again (seen in 1 of 3 tries). Cure: end the work of that file before `BuildScreenOutDumps` in `FrmMain.PowerPointReload.cs`.
- M2: "sent at 5 of 29" in select=2 does not test the work: the touched file makes the reload export all pictures. select=5 tests it.
- L1: a notes page whose body stands before the slide's picture, or after another placeholder, in the file: its verse marker is not seen. No real deck had it.
- L2: a note that is only a field: the file's stored value is read, PowerPoint gives the current one.
- L3: `CopyToOutput` has no retry when another program holds the picture for a moment.
- L4: after an opening of a show copy was given up, `CloseCancelledOpens` can take the work's file for it and close it: the work ends with part of the pictures (by code).
- L5: after the show's end the preview keeps the pictures made so far until the row is selected or sent again.
- After three turns given up by a PowerPoint that does not answer, the sent deck's pictures wait until another row's work ends or it is sent again.
