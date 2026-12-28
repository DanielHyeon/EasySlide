# a121 tasks

- [x] 1.1 Axicultus: a test holds the line of a119 that leaves the split alone when the picture was hidden or shown during a drag of the slides row's grip (seen failing with the line deleted).
- [x] 1.2 Axicultus: the item settings panel can be dragged narrower than its default; least width 260 DIP in one constant; the narrow width is saved and restored; window rules of a086 keep reckoning with the default. Tests and harness phase `a121`.
- [x] 1.3 Axicultus: the two read-only path boxes of the Set page shrink; the text of the two Transition lists is no longer cut at the bottom.
- [x] 2.1 Axicultuss: the same width rule; least width 220 DIP by content (the tab row needs 212 DIP in Korean). Tests and harness phases `a121`, `a121kept`.
- [x] 2.2 Axicultuss: a quick double click on the edge gives the default width (app fault measured with a real double click 0 ms apart; test seen failing first).
- [x] 2.3 Axicultuss: Esc in the app's own drag and drop cancels the drag only (six callers through one `DragAndDrop`); Esc while another program's drag is over the main window is left to that program. Tests seen failing first on main.
- [ ] 3.1 Join the two per-app branches; whole suites in both apps; Debug and Release 0 errors; harness runs of both apps on the joined branch.
- [ ] 3.2 One independent review of the net change (the width rule changes a118; Esc is a key path in a live service).
- [ ] 3.3 Try by hand on isolated copies: drag narrower, close and restart; the Korean interface at 260 DIP in Axicultus (also in the Senior size); Esc with a real drag from a list and from Explorer with a show and a video on the output.

## State (2026-12-25)
Branch `fix/a121-followups` joins `fix/a121-followups-wpf` (cba3938e) and `fix/a121-followups-winforms` (f3ba6f49; app code 8172afa0), both made from main 019bba75. The join had no conflict. Not reviewed, not merged, not pushed. Texts in `D:\claude-work\easislides\a121\`.
- WPF: Axicultus.Tests 6088 passed / 0 failed / 25 skipped; harness `a121` with a saved 260: 0 FAIL; `a086,a086b,a118,gallery` 0 FAIL; `liveview` the same 10 lines as main.
- WinForms at 8172afa0: Axicultuss.Tests 1230 / 0 / 2; harness `a121kept` 5/0, `a121` 28/0 (with a Bible item 35/0), `a086` 34/0, `a086wide` 35/0. `liveview,gallery`: the baseline `a079 kinds` plus one time limit (Psalm 119's 176 slides, 2500 ms allowed) that main misses as well on this loaded PC (main 98/1, 99/0, 97/2; branch 98/1, 99/0, 98/1 in turn).
- At 220 DIP in Axicultuss the Format page is wider than the panel and gets a horizontal bar; nothing is out of reach; the operator keeps 220 (2026-12-25).
- Joined with a120 on `join/a120-a121` (2026-12-25): both apps' behaviour kept; in Axicultuss.Tests a drag that Windows refuses is skipped through a120's `DesktopFact`/`DesktopTheory` (`DesktopRefusesException`), without the package Xunit.SkippableFact.
