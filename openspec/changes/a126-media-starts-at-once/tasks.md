# a126 tasks

- [x] 0.1 Measure where the delay is (2026-12-25): harness phase `a126` in both apps, report in `D:\claude-work\easislides\a126\report.txt`. No product code changed.
- [x] 0.2 Join with main 775be65c (2026-12-29, merge 1f8565b1): conflicts only in the two harnesses, both sides kept; both harness projects build.
- [x] 1.1 Phase `a126` takes media files from outside (copies of the church's own files; the real folders are only read) and measures first sound and first moving picture for each: play button, output play, double click. Both apps.
- [x] 1.2 Run 1.1 with 2-3 of the church's sound files and 2-3 of its videos; table of the figures in the report. Name any delay that is the app's own code.
- [x] 2.1 Axicultus: a sound file row's double click and menu "미디어 재생" play in the app's own player with the row's options; a video row goes to Windows' default player as before. Tests seen failing first.
- [x] 2.2 Axicultuss: the same rule. Tests seen failing first.
- [x] 2.3 Harness phase `a126`: the double click of a sound file row starts no other process and gives sound; lines for both apps.
- [x] 2.4 Repair delays of 1.2 that are the app's own code (none known before the measurement).
- [x] 2.5 Both apps: menu "미디어 재생" on a row that is not a media row plays a linked sound file in the app's own player (the user, 2026-12-29); a linked video goes to Windows' player as before. Tests seen failing first; harness lines.
- [x] 2.6 Both apps: a sound file started by hand (double click, menu "미디어 재생") plays on while rows without a medium are sent and across show start and end; a sent row with its own medium takes over (the user, 2026-12-29). The play button and "play on output" keep a116's rule. Tests seen failing first; harness lines.
- [x] 2.7 Review 1 (H1, M1, L1-L4): what the live row shows or sounds is never taken away or started again; a sound file the app cannot open goes to Windows' player; the measurement ends only the player it started. Tests seen failing first; harness lines with live rows in both apps.
- [x] 2.8 Review 2 (M1-M4, L1-L4): a late failure starts no other program; a send of the same title and "Refresh output" leave a sound started by hand alone; Axicultuss' menu plays the medium given to the row or the list, a missing linked file does not stop the sound, and the keyboard hook goes when a sound ends by itself. Tests for the six mutants that lived. Tests seen failing first; harness lines.
- [x] 2.9 Review 3 (M1, L1, L4): Axicultus' menu goes on to the file of the title when the row or the list says "no medium"; Axicultuss asks whether a sent file is there only while a sound started by hand is in use; the menu test does not pass when nothing plays, and a paused case for "Refresh output". Tests seen failing first.
- [x] 3.1 Independent review of the change; findings closed.
- [ ] 3.2 Try by hand: double click on an mp3 row and on a video row in both installed apps.
