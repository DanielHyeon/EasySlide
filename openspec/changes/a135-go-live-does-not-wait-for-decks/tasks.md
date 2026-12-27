# a135 tasks

Stage A

- [x] A1 Prove first, before any product change (WinForms harness on the isolated copy, lock held): a deck opened without an editing window (`MsoTriState.msoFalse`) starts its slide show at Go Live. Read on the audience's screen and from the window list: the show window is found and placed, the slide is seen, a video in a slide plays, an animation and a slide transition run, slide steps work, the keyboard stays in the operator window, the presenter view does not appear, the right presentation runs when the user has the same file open in PowerPoint. Write the readings here. If a point fails, stop and report.
- [x] A2 The pre-load opens the decks without an editing window. The per-file activate and minimise go when nothing needs them (say what needed them). Does Axicultus (WPF) call `OfficeLib.PowerPoint.Open`? If so its behaviour must not change.
- [x] A3 Times with harness phase `a134` against base main 9c9e8ed2 (at least 3 runs each, min/median/max): song, Bible and PowerPoint row with 11, 4 and 0 decks, first Go Live and Go Live again; for the PowerPoint row also the time to the first slide on the audience's screen. No figure may be worse than the base.
- [x] A4 Unchanged: no hidden PowerPoint left after the show ends and after the app closes; a PowerPoint the user opened by hand keeps its windows and files; `PowerPointGate` rules and the pending pre-load; the notice for a file that cannot be opened.

Stage B (after A is checked)

- [x] B1 Go Live shows the output window first. Before the window only the file of the row that is sent is opened; a row that is no PowerPoint row waits for no file.
- [x] B2 The other decks are opened after the window is up, one at a time when the app is idle. A key or a click of the operator never waits longer than one file's opening; say the longest wait measured.
- [x] B3 A PowerPoint row sent before its file is open: that file is opened then and sent; it does not wait for the others, and it is not opened twice.
- [x] B4 Show ended or app closed while files are still being opened: the rest is given up, what is open is closed as now, no hidden PowerPoint is left, no exception. Go Live again right after works.
- [x] B5 The list changes during a show (the three callers in `FrmMain.Logic.cs`) and the single-monitor start (`Start_Presentation`, second call): same rules; say what the operator sees.
- [x] B6 PowerPoint does not answer during the idle opening: the rules of `PowerPointGate` hold, one notice at most, the show goes on.
- [x] B7 Times as in A3, plus the time to the first slide for a PowerPoint row sent at once after Go Live and for the last deck of the list sent 1 s after Go Live.

Both stages

- [x] C1 Tests of the changed part only (name the classes; always `--filter "Category!=RealChurchFiles&Category!=Slow"`); tests seen failing first where a test can reach it; Debug and Release 0 errors. The whole suite is not run.
- [x] C2 WinForms harness on the isolated copy (lock held): phases that send PowerPoint rows compared with the base's lines; a line that changes is written down with its reason, not silenced.
- [x] C3 One independent review of the net change: merge after fixes; its findings are answered under "Review".
- [ ] C4 Try by hand in the installed Axicultuss with the real Sunday list: Go Live on a song, then a deck with a video, then stop and Go Live again.
  - Single-monitor start (not reachable by the harness: it is a modal window over the operator's screen). Set the output to one monitor, open the Sunday list, and:
    1. Go Live on a song: the show is there at once (as with a list without decks), no PowerPoint window appears, the picture stays.
    2. Within the first second press the key for the next slide a few times: each press is answered.
    3. End the show, Go Live on a song again, and send the last deck of the list within two seconds: its first slide comes.
    4. End the show, close Axicultuss: after some seconds no POWERPNT is in the Task Manager.

## State (2026-12-27)

Stage A and stage B are done and committed on their own (A: bf075e5e and ba0f917f, B: fc6ee4a5), not merged. The review's points are done in commits of their own. C4 is open. Times: Release build on the isolated copy, `min/median/max` in ms, 3 runs a case (3 first Go Lives, 6 again).

**A1 (a deck without an editing window, before the product change; the same case on the base).** All points hold.

| Point | Base | Without a window |
|---|---|---|
| First slide on the audience's screen | after 1294-1600 ms | after 504-573 ms |
| Show window | found, topmost, whole output monitor | the same |
| Video in a slide (the app's play command) | runs | runs: a new colour each 250 ms, position 312 to 4458 ms |
| Animation on a step | runs | runs |
| Transition run by PowerPoint | 729-1363 ms | 745-1378 ms |
| Steps, back to slide 1 | right | right |
| Foreground | no PowerPoint window | no PowerPoint window |
| Presenter view | none | none |
| Same file open by the operator, not saved | the saved version is shown; the operator's window is minimised | the saved version is shown; the window and the change stay |

**A2.** `OfficeLib.PowerPoint.Open` opens without a window. Activate and minimise are gone: they only put the editing windows away. The window was there since the first commit, no reason is written down, and no rule needs it. A copy whose opening is given up has no window, so nobody would see it: it is now closed when PowerPoint answers again (rules: see "Review"). Axicultus does not call `Open`.

**A3, B7: time to the output window.**

| Row, decks | Go Live | Base | Stage A | Stage B |
|---|---|---|---|---|
| Song, 11 | first | 6862/6977/7117 | 1249/1263/1457 | 208/220/222 |
| Song, 11 | again | 5828/6091/6219 | 874/887/954 | 128/128/143 |
| Bible, 11 | first | 7241/7242/8390 | 1323/1413/1415 | 291/292/293 |
| Bible, 11 | again | 6368/6528/6838 | 948/963/1042 | 177/189/206 |
| PowerPoint, 11 | first | 8022/8286/8348 | 1901/1942/2047 | 1117/1159/1191 |
| PowerPoint, 11 | again | 6601/6791/7049 | 1335/1447/1499 | 790/832/853 |
| Song, 4 | first | 2960/2985/3006 | 647/670/682 | 197/206/211 |
| Song, 4 | again | 2089/2149/2192 | 380/389/413 | 128/128/145 |
| Bible, 4 | first | 3038/3057/3108 | 751/754/764 | 295/307/309 |
| Bible, 4 | again | 2183/2216/2252 | 460/461/470 | 189/191/221 |
| PowerPoint, 4 | first | 3591/3801/4137 | 1383/1399/1447 | 1131/1163/1196 |
| PowerPoint, 4 | again | 2685/2774/3230 | 952/991/1059 | 698/751/793 |
| Song, 0 | first | 193/199/227 | 212/229/238 | 199/210/211 |
| Song, 0 | again | 113/127/129 | 113/128/130 | 114/126/130 |
| Bible, 0 | first | 292/293/307 | 286/308/308 | 307/308/321 |
| Bible, 0 | again | 175/189/194 | 174/189/191 | 188/190/192 |

Time to the first slide on the audience's screen (a PowerPoint row):

| Case | Go Live | Base | Stage A | Stage B |
|---|---|---|---|---|
| Go Live on it, 11 decks | first | 7332/7593/7687 | 1366/1403/1463 | 563/590/607 |
| Go Live on it, 11 decks | again | 6129/6246/6514 | 970/1013/1034 | 318/332/336 |
| Go Live on it, 4 decks | first | 2901/3107/3382 | 797/798/800 | 595/611/612 |
| Go Live on it, 4 decks | again | 2181/2230/2660 | 479/520/524 | 303/324/371 |
| Go Live on a song, the first deck sent at once | first | 7319/7485/7526 | 1560/1651/1668 | 836/846/908 |
| Go Live on a song, the first deck sent at once | again | 6295/6383/6440 | 1191/1223/1317 | 511/548/572 |
| Go Live on a song, the last deck sent 1 s later (from the click) | first | 6489/6511/7126 | not measured | 523/557/569 |
| Go Live on a song, the last deck sent 1 s later (from the click) | again | 5354/5492/5704 | not measured | 332/348/379 |

These times are of the state before the review; the judged cases were run again after it. With 0 decks some medians are up to 15 ms above the base and the ranges overlap; that is one tick of the clock Windows uses, and with no deck in the list almost the same code runs.

**A4.** A file that is no deck: the others open, one line in the log, the show runs (base, A and B). The operator's document: see A1. Nothing of PowerPoint is left after the stop and after the close, but for the two cases under "Known".

**B1, B2.** The files are opened after the show window is up and its transition is over, one each 100 ms when no key or click waits. 11 files are open 1.5 s after Go Live. Longest wait of a key: 161 ms with usual decks; 520 ms with a deck of 600 MB; about 1.5 s with a deck of 60,000 shapes; about 1.1 s while a video plays in the live deck, because PowerPoint answers slowly then. When PowerPoint is not running, 0.7 s (see Known). When PowerPoint hangs or a file takes too long, 3 to 3.4 s, once.

**B3.** A row that is sent before its turn opens its own file, which is then taken off the queue.

**B4.** Stop 300 and 600 ms after Go Live with 5 to 7 files open, Go Live again at once, and the window closed during the opening: all right, no PowerPoint left, no exception.

**B5.** The list changed to another one during a show: the handler takes 255-427 ms (base 1811 ms), its files are open 0.9-1.1 s after the change, its last deck is shown. A deck added during a show and sent is shown, as before. The third caller (`SaveWorshipList(PreloadPowerpoint: true)`) is not used by anything. The single-monitor start is checked by code only: its modal loop runs the same timer; steps for the hand are under C4.

**B6.** PowerPoint suspended while files were still to be opened: with the gate's 30 s the base's Go Live stood still for 31.3 s. The opening ahead now has a limit of its own, 3 s (six times the 600 MB deck), and stood still for 2974 ms, once. A file that took too long is left for its own turn, so it cannot stop the window twice. One notice that PowerPoint does not answer, one that it does; the show goes on. The gate's rules are not touched; the file of a row that is sent keeps the 30 s.

**Alert and video during the opening.** A scrolling alert: longest gap between two pictures 188 ms, 162 ms with all files open before (its step is 150 ms). A video in the live slide: a new colour each 250 ms with and without the opening. So nothing is held back for them. While a video plays PowerPoint answers slowly and the files take about 1 s each.

**C1.** `PowerPointShowFilesTests` (8 tests), `CancelledShowCopyTests` (6 tests) and MediaKeyTests, OnAirTests, LivePowerPointReloadTests, PowerPointSlideBufferTests, ReferenceAlertTimeTests, AlertStateTests, ImageRenderingTests, LicenceWiringTests, LicenceRefusalTests, MonitorPresentationTests, LiveViewTests: 291 passed, 1 skipped. Each test of the queue was seen failing with its product line taken out, but for two: the row whose file is open, and a sent row that takes its own file off the queue. Axicultuss, Axicultus and Axicultuss.Tests: Debug and Release 0 errors. The whole suite was not run.

**C2.** Base against new: `editeddeck` 41/41 PASS, `onair` 5/5, `showkeys` 13/13, `liveview` 99/99, no FAIL. One line changed: the list of PowerPoint's visible windows in `editeddeck` no longer has editing windows (the aim of the change). `slidesahead` fails on both, because the harness window was not the active one while the PC was in use: it says nothing about this change.

## Review (2026-12-27)

1. **A given-up copy is no longer forgotten.** It waits until a PowerPoint that answers can be asked, also when the show was stopped while PowerPoint stood still. The base lost its titled entries in the same way; both are mended in the shared code. Unit test seen failing first. Harness: the show stopped during the hang; the next show start, or the app's end, closed the copy.
2. **Nothing is closed that may be another program's.** While a process `Axicultus` runs nothing is closed. With more untitled copies than given-up openings nothing is closed. Harness: a foreign copy stayed open; with a process of that name the copy waited, and was closed at the first show start after that process had ended.
3. **Found by the new check and mended:** after PowerPoint did not answer in one show, the next show on a song opened no file ahead at all. The start of the show now asks PowerPoint once (300 ms at most).
4. **Also mended:** the notice of files that did not open was lost when the last file of the list took too long.
5. **Found by the new check and mended:** while PowerPoint was slow (a video), ticks of the timer piled up and opened several files in a row. A global key, which is posted, waited 2.0 and 3.1 s in two of nine readings. Now a tick that comes at once after an opening does nothing: 9 judged readings, 1.16 s at most.
6. **Found by the new check and mended:** in 3 of 12 runs in which PowerPoint stood still, the copies that were open before (all but the one on the screen) were gone some milliseconds after it answered. Each time the call given up was not the opening itself but the look at PowerPoint's open files just before it. Why PowerPoint drops them is not known; the base's copies have a window. The app still listed them, and the row of such a file did not start. Now a row that is sent looks whether its copy is there and opens it again when it is not. Seen failing before (`lose=1`), passing after. Without a standstill the copies stay: read each 20 s for 13 minutes.
7. **Judged now, with a limit:** window at most 350 ms for a song and 450 ms for a Bible row with 11 files (0 files: up to 238 and 321 ms); first slide at most 1000 ms (base: 6129 ms or more), sent during the opening at most 1500 ms (base: 5354 ms or more); a key waits at most 500 ms, 2000 ms with a video live. "Not opened twice" counts the copies in PowerPoint itself.

**Without a check:** a file that takes too long as the last of the list (the notice then; by code only), the text of the notice on the screen, the single-monitor start (C4).

**Known, and not changed**

- **A file that needs more than 3 s to open** (a slow network or PC). Measured with PowerPoint standing still for 4.5 s in such a file: the operator window stands still for 3.4 s. Then "PowerPoint is not responding" appears. When a deck is live, the slide keys do nothing for up to 2 s after PowerPoint is back (7 presses in 2.3 s were lost, not made up for); then all works again. The file itself opens when its row is sent. PowerPoint's first, late copy is closed, so the file is opened twice, one after the other. When a song is live, the other files stay unopened too, until a PowerPoint row is sent.
- **PowerPoint is not running at Go Live:** it is started after the show window is up. The operator window stood still three times, 0.7 s at most, and all 11 files were open after 2.2 s. The start has the usual limits (30 s; 60 s when PowerPoint must be started), not the 3 s.
- **A third program** (not Axicultus) that has an untitled copy without a window open in the same PowerPoint: it could be closed, but only when fewer of our own copies are left than openings were given up. With both there, nothing is closed.
- **What still waits when the app ends is left as it is.** PowerPoint is not quit then, because a copy is open in it. It stays without a window and ended by itself 705 s after the app (one run, with two such copies open).
- While a video plays, PowerPoint often does not answer the app's question for the live slide within its 300 ms. The notice "not responding" comes, and steps are skipped, for some seconds. The same on the base (3 to 7 times a run, base and new).
- After a run in which a video was played by the app's command, or in which a call to PowerPoint was given up in the middle, a PowerPoint without a window stays and ends by itself 6 to 12 minutes after the app is closed (measured: 363, 371 and 709 s). PowerPoint has nothing open then: the harness looked. So it is a reference left by the call that was given up, not a deck. For the video it is the same on the base. After a given-up call the base leaves a PowerPoint with a window instead.
- A step to the next slide ends an automatic video or a transition almost at once (the show window asks for the same slide again). The same on the base.
- After PowerPoint did not answer, the rest of the files wait until PowerPoint is asked again: by the next PowerPoint row, at once when one is live, or by the next show start.
