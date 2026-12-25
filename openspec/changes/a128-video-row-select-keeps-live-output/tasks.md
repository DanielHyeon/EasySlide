# a128 tasks

- [x] 1.1 Measure first, in the full app on the isolated copy (WPF harness, the audience's screen): a song on the output, nothing playing; select a video row, an mp3 row and a camera row without playing. Read the audience's screen before and after. Also: under Black, under Clear, with the output off, with the display panel on and off, with a PowerPoint item live. Say what `MainViewModel.ApplySelectedItemContentAsync` (about line 5880) loads into the output window's player and why (history: which change put it there; does a126 or the play path depend on the early load). Read what Axicultuss does for the same steps. Report the facts before the fix.
- [x] 1.2 Selecting a media row alone changes nothing on the audience's screen. Tests seen failing first.
- [x] 1.3 Playing the selected clip shows it as before; the start is not slower than before (measure against main with a126's way of measuring if its probe is usable; otherwise your own, median of 10).
- [x] 1.4 A clip that plays or is paused keeps going when another row is selected, as before. The key table of a116 is unchanged (`MediaKeys.cs` untouched).
- [x] 2.1 Whole Axicultus.Tests suite; Debug and Release 0 errors.
- [x] 2.2 WPF harness on an isolated copy (lock held): a phase `a128` that reads the audience's screen for the scenarios of the spec; `liveview` compared with main's lines.
- [ ] 2.3 One independent review of the net change.
- [ ] 2.4 Try by hand on the real second screen: a song live, select a video row, look at the audience's screen; then play.

## State (2026-12-26)
Branch `fix/a128-video-row-select-keeps-live-output`, from main 019bba75.

- The fault shows in the full app on unchanged code: a selected video row turns the audience's screen black (90 % with the display panel, 100 % without), also over a PowerPoint show (73 %), after Black or Clear is taken off, with the output window open and no show, and after F11 when the next row is a video. An mp3 row and a camera row change nothing.
- Cause: `ApplySelectedItemContentAsync` loads the selected clip into the output window's player (since 7e4b8b2f, for the preview's play button), and a loaded player that has not played draws black.
- Fix: the clip is still loaded at the selection; `OutputWindow.UpdateClipShown` shows it from play on, or when its own row goes live. Axicultuss loads only its preview at a selection.
- The start after a selection did not get slower beyond the spread of the runs (six medians of 10 each, to the picture: main 40-45 ms, with the fix 39-54 ms).
- d9bb34e1 of a124 (no test starts a real drag) is cherry-picked here: a run of the suite hung in a real drag on 2026-12-26.
- Open: 2.3 and 2.4. Known limit, as on main: a live media row whose clip was stopped loses its last picture when another row is selected, because there is one player. A question for the user.
