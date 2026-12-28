# a124 tasks

- [x] 1.1 Measure first: how the transition lists (output format window, item settings panel) write the name and the kind, and why the stored name can be "None" while the stored kind is "Fade". Report the cause before the fix.
- [x] 1.2 A transition named "None" cuts at once, for item changes and slide changes separately; a stored name wins over a stored kind that differs; a choice in a list stores a name and a kind that agree. Tests seen failing first.
- [x] 2.1 Fade is a cross-fade over the old frame: no background between two frames, no old frame left after the transition, also when the operator steps again during a transition, hides the output or ends the show. Tests seen failing first.
- [x] 2.2 Stage monitor and previews: say whether they use the same transition code; the same rule where they do.
- [x] 3.1 Whole Axicultus.Tests suite; Debug and Release 0 errors. Cross, BowTie and Heart are not unchanged: outside the shape the old slide shows now, before this change it was the new one already.
- [x] 3.2 WPF harness on an isolated copy (lock held): a check that reads the output window during a Fade between two full-picture slides; `liveview` compared with main's known FAIL lines.
- [x] 3.3 One independent review of the net change (the output window in a live service).
- [ ] 3.4 Try by hand: a PowerPoint item with Fade and with "None" on the real second screen. Also (user, 2026-12-25): step again quickly while a Fade is running, several times in a row; the block of about 220 ms at such a step is gone (measured after the review: about 1 ms, 5-6 ms the longest of 91), the step now cuts at once. Say whether the cut, and a held key, look right in a service. Also: a video or the camera, then the next item.

## State (2026-12-25)
Branch `fix/a124-output-change-without-blink`, from main 019bba75, not merged. Texts and logs in `D:\claude-work\easislides\a124\`.
- 1.1 Cause: the kind enum had no None, so "None" (chosen in the main window's lists, or 72=None/73=None in a service list) was stored as name "None" and kind Fade, and the output read the kind only. The blink itself: a Fade faded the new slide in from the background. The cause was written down after the fix, not before it.
- 2.1 The old screen lies on top and fades out over the new one. It is drawn a second time from the scene's own drawings (`StillPicture`), never copied pixel by pixel. A step during a fade ends it and cuts; the same slide sent again (its picture comes late, the next title changes) leaves it running. Black, Clear, Hide and the end of the show keep nothing. When a video or a camera was on the screen last (from the drawn frames, not from the player), the content fades in alone, as before.
- 2.2 Read, not run: only the output window uses the transition code; previews, thumbnails and the stage view do not.
- 3.1 Axicultus.Tests on d9bb34e1: 6106 passed / 1 failed / 25 skipped. The failure, `CaptionConsoleTests.AShowRestartedOnItsLastSlideLeavesTheCaptionWhereItIs`, is a NullReferenceException in WPF's package reader while a view loads; the class alone, to its end: Failed: 0, Passed: 241, Skipped: 1. Debug and Release: 0 errors. Cross, BowTie and Heart are not quite unchanged: the old frame behind them held the new slide already, and shows the old one now.
- 3.2 On b9250ffa: `a124,a124ppt` 22 PASS, 0 FAIL (real decks: 6 of 6 changes without the background; on the old source 0 of 6). `liveview` 10 FAIL: the 9 baseline lines and the time limit "next slides". Real data unchanged. d9bb34e1 (AppDragDrop) came after these runs.
- 3.3 First review of 5ebae14d: FIX FIRST (H1, M1-M3, L1-L4). Fixed in 0ed5ab81 and the commits after it, figures under "After the review". Second review of c607da13: MERGE, with N1 to N3, see "After the re-review". 3.4 is open.
- Also here, a commit of its own: d9bb34e1, no test starts a real drag and drop (an a117 test hung in one for over two hours).
- Open for the user: the transitions of one item (72/73) are saved, but Axicultus' output ignores them, unlike Axicultuss.

## After the review (2026-12-25)
UI-thread time of one change in ms, median / p95 (60 steps; 12 for Black; default settings, 250 ms Fade, panel on). main 019bba75, before c8be19fa, after 700b63d7. The window is hidden, on a tier 2 graphics card.

| | main | before | after |
|---|---|---|---|
| slide step, 2560x1440 | 0.5 / 0.6 | 109 / 134 | 0.7 / 1.0 |
| song step, 2560x1440 | 0.5 / 0.6 | 29 / 41 | 0.7 / 1.2 |
| slide step, 3840x2160 | 0.7 / 1.1 | 221 / 232 | 0.9 / 1.6 |
| song step, 3840x2160 | 0.5 / 0.7 | 45 / 47 | 0.8 / 0.9 |
| Black during a slide's fade, 2560x1440 | 0.6 / 0.6 | 231 / 261 | 0.7 / 0.8 |
| Black during a slide's fade, 3840x2160 | 0.5 / 0.7 | 445 / 447 | 0.7 / 2.9 |
| held key, a step every 33 ms: steps handled of 91, slide / song, 2560x1440 | 91 / 91 | 82 / 72 | 91 / 91 |
| the same, 3840x2160 | 91 / 91 | 52 / 63 | 91 / 91 |

- Under a held key a step waits up to 30 ms (p95) for the frame before it. On main it is below 7 ms with a Fade, which shows almost nothing then, and 30 to 39 ms with "None", which shows every slide as this change does.
- Suite: 6124 passed / 0 failed / 25 skipped. Debug and Release: 0 errors.
- Harness, on the audience's screen (2560x1440), each phase with the panel and without it: `a124,a124ppt` 52 PASS, 0 FAIL. Real decks: 12 of 12 changes without the background, and the change itself seen in every one. Held key: 91 of 91 steps, 6 ms the longest, the screen 2 slides behind (median; 3 at most). Black during a fade 3-5 ms. `liveview` twice: the 9 baseline FAIL lines, and once also the known time limit "next slides". Real data unchanged.
- The rules have a test each: 23 changes to the code, one at a time, 22 found by `OutputTransitionTests`. The one left (parts that are not visible are passed over) changes no picture: WPF draws such a part with opacity 0.

## After the re-review (2026-12-26)
- N1, fixed in 8d57abd8: after a clip had gone, the second change after it still showed the background once, because `HasVideo` is still true at the first frame after the clip was unloaded. The change right after a clip or a camera keeps nothing, as before.
- N2, tests in 69a946ba: Hide, Clear and Stop of the same slide during a fade; a song's page, a song's text and a slide's number as a step; the gap screen; Cross after a video (in 8d57abd8); settings changed during a fade. 12 changes to the rules, one at a time, all found.
- N3, known old fault (main has it too), not fixed: a deck's first slide sent again when its picture comes late has the same item id, so `UpdateContentTransitionKindForChange` gives it the slide transition, not the item's.
  - To see: item None / slide Fade: the item cuts to the empty slide, the picture fades in. A running wipe is replaced by the slide's transition. A running Fade goes on, and the picture comes under it; if the first send had no slide number or label yet, the fade ends and the picture cuts in.
  - The only sender found is `ApplyNativeSlidePositionAsync`, which follows a running PowerPoint show; that show lies over the output (read in the code, not run).
  - Proposed rule: a send that only completes the change before it (same item, same slide or the slide unknown before, same state) belongs to that change. A transition that still runs, of any kind, runs on; after its end the picture takes the item transition.
  - Why not here: choosing the item transition is small, but a wipe would then start again instead of running on, since `OutputWindow.OnSceneChanged` starts every transition that is not a Fade anew. The rule needs the view model, the event and the window together.
- Suite: 6133 passed / 0 failed / 25 skipped. Debug and Release: 0 errors. Cost of a step unchanged (median 0.7 to 1.0 ms, p95 at most 2.1 ms); held key 91 of 91 in all six cases. Harness `a124,a124ppt`: 52 PASS, 0 FAIL, real data unchanged.
