# a128 tasks

- [ ] 1.1 Measure first, in the full app on the isolated copy (WPF harness, the audience's screen): a song on the output, nothing playing; select a video row, an mp3 row and a camera row without playing. Read the audience's screen before and after. Also: under Black, under Clear, with the output off, with the display panel on and off, with a PowerPoint item live. Say what `MainViewModel.ApplySelectedItemContentAsync` (about line 5880) loads into the output window's player and why (history: which change put it there; does a126 or the play path depend on the early load). Read what Axicultuss does for the same steps. Report the facts before the fix.
- [ ] 1.2 Selecting a media row alone changes nothing on the audience's screen. Tests seen failing first.
- [ ] 1.3 Playing the selected clip shows it as before; the start is not slower than before (measure against main with a126's way of measuring if its probe is usable; otherwise your own, median of 10).
- [ ] 1.4 A clip that plays or is paused keeps going when another row is selected, as before. The key table of a116 is unchanged (`MediaKeys.cs` untouched).
- [ ] 2.1 Whole Axicultus.Tests suite; Debug and Release 0 errors.
- [ ] 2.2 WPF harness on an isolated copy (lock held): a phase `a128` that reads the audience's screen for the scenarios of the spec; `liveview` compared with main's lines.
- [ ] 2.3 One independent review of the net change.
- [ ] 2.4 Try by hand on the real second screen: a song live, select a video row, look at the audience's screen; then play.

## State (2026-12-26)
Branch `fix/a128-video-row-select-keeps-live-output`, from main 019bba75. Documents only; nothing measured or built.
