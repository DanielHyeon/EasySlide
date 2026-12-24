# a119 tasks

- [x] 1.1 Axicultus (WPF): Esc while any splitter of the main window is dragged cancels that drag only; the a118 line becomes one place for the panel's edge and the splitters. Tests seen failing first.
- [x] 1.2 Caption tab splitter (`CaptionConsole.xaml`:480) in Axicultus: Esc in its drag cancels the drag and the caption stays.
- [x] 2.1 Axicultuss (WinForms): with a video on screen or the live deck in front, Esc in a drag of a SplitContainer cancels the drag and the video and the show stay (the keyboard hook asks first). Tests seen failing first.
- [x] 2.2 Caption tab splitter in Axicultuss (the hosted `CaptionConsole`): the same rule.
- [x] 3.1 Whole suites green in both apps; `MediaKeys.cs` and the a116 tests unchanged; Debug and Release 0 errors.
- [x] 3.2 One independent review of the net change (a key path in a live service).
- [ ] 3.3 Try by hand on isolated copies: a real drag and Esc with a show, a video and a PowerPoint item live.

## State (2026-12-25)
Branch `fix/a119-esc-in-a-splitter-drag` is made from the a118 branch and joins the two per-app branches. Merge it after a118. The net review said FIX FIRST once (MEDIUM: the slides row's grip in Axicultus was missed; two LOW in the Axicultuss twin), the review of the fixes said MERGE. Texts in `D:\claude-work\easislides\a119\`.
- Suites on the joined branch: Axicultus.Tests 6023 passed / 0 failed / 24 skipped, Axicultuss.Tests 1117 / 0 / 2. Both apps Debug and Release: 0 errors. `MediaKeys.cs`, its tests and the a116 tests are not in the diff.
- WPF harness `a118,a086,a086b,liveview`: 9 FAIL, the same nine lines as on the a118 branch (main has 10). WinForms harness `liveview,gallery`: 136 PASS, 1 FAIL (`a079 kinds`, the same on main). Real data unchanged.
- Open LOW (accepted): no test holds the line in Axicultus that leaves the split alone when the picture was hidden or shown during the drag (`MainWindow.LiveView.NextSlides.cs`:183).
- 3.3 is open: nobody has dragged a splitter with a real mouse and pressed a real Esc. List: net-review.txt, "To try by hand".
- Candidate for a later change: Esc while a list item or Bible text is dragged (Windows' own drag and drop) with the keyboard hook on in Axicultuss.
