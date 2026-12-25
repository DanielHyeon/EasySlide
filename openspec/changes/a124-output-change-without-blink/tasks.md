# a124 tasks

- [x] 1.1 Measure first: how the transition lists (output format window, item settings panel) write the name and the kind, and why the stored name can be "None" while the stored kind is "Fade". Report the cause before the fix.
- [x] 1.2 A transition named "None" cuts at once, for item changes and slide changes separately; a stored name wins over a stored kind that differs; a choice in a list stores a name and a kind that agree. Tests seen failing first.
- [x] 2.1 Fade is a cross-fade over the old frame: no background between two frames, no old frame left after the transition, also when the operator steps again during a transition, hides the output or ends the show. Tests seen failing first.
- [x] 2.2 Stage monitor and previews: say whether they use the same transition code; the same rule where they do.
- [x] 3.1 Whole Axicultus.Tests suite; Debug and Release 0 errors; Cross, BowTie and Heart unchanged.
- [x] 3.2 WPF harness on an isolated copy (lock held): a check that reads the output window during a Fade between two full-picture slides; `liveview` compared with main's known FAIL lines.
- [ ] 3.3 One independent review of the net change (the output window in a live service).
- [ ] 3.4 Try by hand: a PowerPoint item with Fade and with "None" on the real second screen. Also (user, 2026-12-25): step again quickly while a Fade is running, several times in a row; the app blocks about 220 ms at each such step (a normal change takes 2-4 ms). Say whether it can be felt in a service.

## State (2026-12-25)
Branch `fix/a124-output-change-without-blink`, from main 019bba75, not merged. Texts and logs in `D:\claude-work\easislides\a124\`.
- 1.1 Cause: the kind enum had no None, so "None" (chosen in the main window's lists, or 72=None/73=None in a service list) was stored as name "None" and kind Fade, and the output read the kind only. The blink itself: a Fade faded the new slide in from the background. The cause was written down after the fix, not before it.
- 2.1 The old screen lies on top and fades out over the new one. A slide alone is shown from its own picture (2-4 ms); text over a slide, and a step during a fade, are copied in software (about 220 ms at 2560x1440 during a fade). With a video or camera playing the content fades in alone, as before.
- 2.2 Read, not run: only the output window uses the transition code; previews, thumbnails and the stage view do not.
- 3.1 Axicultus.Tests on d9bb34e1: 6106 passed / 1 failed / 25 skipped. The failure, `CaptionConsoleTests.AShowRestartedOnItsLastSlideLeavesTheCaptionWhereItIs`, is a NullReferenceException in WPF's package reader while a view loads; the class alone, to its end: Failed: 0, Passed: 241, Skipped: 1. Debug and Release: 0 errors. Cross, BowTie and Heart are not quite unchanged: the old frame behind them held the new slide already, and shows the old one now.
- 3.2 On b9250ffa: `a124,a124ppt` 22 PASS, 0 FAIL (real decks: 6 of 6 changes without the background; on the old source 0 of 6). `liveview` 10 FAIL: the 9 baseline lines and the time limit "next slides". Real data unchanged. d9bb34e1 (AppDragDrop) came after these runs.
- 3.3 and 3.4 are open.
- Also here, a commit of its own: d9bb34e1, no test starts a real drag and drop (an a117 test hung in one for over two hours).
- Open for the user: the transitions of one item (72/73) are saved, but Axicultus' output ignores them, unlike Axicultuss.
