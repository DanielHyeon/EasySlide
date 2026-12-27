# a135 tasks

Stage A

- [ ] A1 Prove first, before any product change (WinForms harness on the isolated copy, lock held): a deck opened without an editing window (`MsoTriState.msoFalse`) starts its slide show at Go Live. Read on the audience's screen and from the window list: the show window is found and placed, the slide is seen, a video in a slide plays, an animation and a slide transition run, slide steps work, the keyboard stays in the operator window, the presenter view does not appear, the right presentation runs when the user has the same file open in PowerPoint. Write the readings here. If a point fails, stop and report.
- [ ] A2 The pre-load opens the decks without an editing window. The per-file activate and minimise go when nothing needs them (say what needed them). Does Axicultus (WPF) call `OfficeLib.PowerPoint.Open`? If so its behaviour must not change.
- [ ] A3 Times with harness phase `a134` against base main 9c9e8ed2 (at least 3 runs each, min/median/max): song, Bible and PowerPoint row with 11, 4 and 0 decks, first Go Live and Go Live again; for the PowerPoint row also the time to the first slide on the audience's screen. No figure may be worse than the base.
- [ ] A4 Unchanged: no hidden PowerPoint left after the show ends and after the app closes; a PowerPoint the user opened by hand keeps its windows and files; `PowerPointGate` rules and the pending pre-load; the notice for a file that cannot be opened.

Stage B (after A is checked)

- [ ] B1 Go Live shows the output window first. Before the window only the file of the row that is sent is opened; a row that is no PowerPoint row waits for no file.
- [ ] B2 The other decks are opened after the window is up, one at a time when the app is idle. A key or a click of the operator never waits longer than one file's opening; say the longest wait measured.
- [ ] B3 A PowerPoint row sent before its file is open: that file is opened then and sent; it does not wait for the others, and it is not opened twice.
- [ ] B4 Show ended or app closed while files are still being opened: the rest is given up, what is open is closed as now, no hidden PowerPoint is left, no exception. Go Live again right after works.
- [ ] B5 The list changes during a show (the three callers in `FrmMain.Logic.cs`) and the single-monitor start (`Start_Presentation`, second call): same rules; say what the operator sees.
- [ ] B6 PowerPoint does not answer during the idle opening: the rules of `PowerPointGate` hold, one notice at most, the show goes on.
- [ ] B7 Times as in A3, plus the time to the first slide for a PowerPoint row sent at once after Go Live and for the last deck of the list sent 1 s after Go Live.

Both stages

- [ ] C1 Tests of the changed part only (name the classes; always `--filter "Category!=RealChurchFiles&Category!=Slow"`); tests seen failing first where a test can reach it; Debug and Release 0 errors. The whole suite is not run.
- [ ] C2 WinForms harness on the isolated copy (lock held): phases that send PowerPoint rows compared with the base's lines; a line that changes is written down with its reason, not silenced.
- [ ] C3 One independent review of the net change.
- [ ] C4 Try by hand in the installed Axicultuss with the real Sunday list: Go Live on a song, then a deck with a video, then stop and Go Live again.
