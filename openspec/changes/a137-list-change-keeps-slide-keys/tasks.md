# a137 tasks

Base: branch `fix/a135-go-live-opens-decks-without-window` at dc2b6653. App: Axicultuss (WinForms). Nothing in `Axicultus\` or `Axicultus.Mcp\` changes. Round 2 (after review 1): sections 4 and "State, round 2".

## 1 Cause (before any product change)

- [x] 1.1 Reproduce with the WinForms harness: a deck is live, another list is chosen, the slide keys. FAIL on the base.
- [x] 1.2 Name the line that overwrites the slide count, the call path, and the other fields it overwrites. Say what else shares the cause.
- [x] 1.3 A live song and a live Bible row: do their slide keys go on after a list change today?

## 2 Fix

- [x] 2.1 The refresh of the operator window leaves the slide count and the verse marks of a PowerPoint item. One place, no new option.
- [x] 2.2 Unchanged, each by a run: the live row stays on its slide; a row of the new list can be sent; no file of the new list is opened ahead with a deck live, and the queue is filled again; Black and Clear; the stop; the edited-deck reload; the show keys.

## 3 Checks

- [x] 3.1 A unit test of the rule, seen failing without the product line. Only the classes of the change; the whole suite was not run.
- [x] 3.2 Harness: the new case (FAIL on the base, PASS with the fix) and the cases that touch the change.
- [x] 3.3 Builds of Axicultuss, Axicultus and Axicultuss.Tests in Debug and Release, 0 errors.
- [ ] 3.4 Independent review (the manager starts it). Review 1: merge after fixes; section 4.
- [ ] 3.5 By hand in the installed Axicultuss: a deck live, another list chosen, next / previous / last, seen on the audience's screen.

## 4 Round 2: what the audience sees (review 1)

- [x] 4.1 A harness case that reads the colours of the audience's screen, run on the old code first.
- [x] 4.2 A new background (another list, template, gallery, default colour) leaves the output window transparent over a deck's running show. A deck whose show ended or did not start, a song and a Bible row: as before.
- [x] 4.3 The live camera goes off after a list change: the item that was live comes back, not the new list's row of that number.
- [x] 4.4 The chords key of the single-monitor show leaves a live deck's slides.
- [x] 4.5 The unit test asks that the deck is drawn and that a song is cut again.

## State

Harness: `a134` phase with `A134_CASE=decks=6,change=1,listkeys=1` (`tools/AxicultussHarness/A137ListKeysPhase.cs`), two screens, isolated copy.

**Cause (1.1, 1.2).** `SessionList_Change` -> `LoadWorshipList` -> `LoadIndexFile` -> `LoadIndexFilePostAction` (`FrmMain.Logic.cs:1454`) -> `UpdateDisplayPanelData` (`FrmMain.Formats.cs:129`) -> `RefreshSlidesFonts(Gf.OutputItem)` -> `Gf.FormatDisplayLyrics` (`FrmMain.Formats.cs:244` on the base) -> `BuildSlides(..., ref InItem.TotalSlides, ...)` (`gfSlides.cs:478`), which cuts the item's lyrics into slides. A PowerPoint item has none, so the count becomes 1. Overwritten the same way: the verse marks (`SongVerses`: 0,0,0 -> 0,1,0; `Slide[1, 0]`: -1 -> 1). Not overwritten: current slide, path, type, row number. The live item of the show window is not overwritten: `FrmLaunchShow.Remote_FormatChanged` and `Remote_PanelChanged` leave a PowerPoint item out already.

| After the list change, deck of 19 slides live on slide 3 | Base | Fix |
|---|---|---|
| Slide count of the output item | 1 | 19 |
| Next, three times | PowerPoint stays on 3 | 4, 5, 6 |
| Previous | PowerPoint moves, the show window's item stays on 3 | both move |
| Last | slide 1 is shown | slide 19 |
| First | slide 1 | slide 1 |
| Slide 7 chosen | PowerPoint moves, the show window's item stays on 1 | both move |
| Next after Black, after Clear | nothing | next slide |
| Next after a button of the list's data panel | nothing | next slide |
| Case, PASS/FAIL lines | 14/11 | 25/0 (Release), 25/0 (Debug) |

**What shares the cause (by code).** Every caller of `RefreshSlidesFonts` in the operator window that reaches a live deck: the data panel's buttons, the session template, "no background" (`Def_SetNoImage`). The PowerPoint item of the preview: these and the default format buttons. The default format buttons do not reach a live deck (`UseDefaultFormat` is false for a shown deck, so `RefreshDefaultOutput` returns at once). The fix is in that method, so it covers them; the harness runs the data panel's path, the unit test the preview. The remote and the captions window's step use the same `MoveToSlide`. The automatic advance uses the show window's own item, which was right.

**Song and Bible row (1.3), measured.** Their slide count is made from their own lyrics again and stays; the keys work on the base and with the fix.

**Fix (2.1).** `RefreshSlidesFonts`: a PowerPoint item is drawn, its lyrics are not cut. In this method because its other callers do not meet a live deck but one: the chords key (round 2, 4.4). (Round 1 gave another reason, a PowerPoint row sent under the live camera. That was wrong: the show window's `LoadItem` returns before the cut there.)

**Checks.** Harness with the fix, one run each, Release: the a135 list change (`change=1`) 4/0, nothing opened ahead (`ahead=1`) 8/0, `showkeys` 13/0, `editeddeck` 41/0, `liveview` 99/0. Unit tests: `PowerPointItemRefreshTests` (3; all fail with the product line out: 0 slides instead of 19); with `LiveSlideRangeTests`, `IndividualFormatHeaderTests`, `LivePowerPointReloadTests` 37 passed, 1 skipped (Release). With `PowerPointShowFilesTests` added (Debug): the first run had 1 failure, whose test name was not kept; the next 13 runs had none, and `PowerPointItemRefreshTests` alone passed 10 of 10. Not explained: that first run was at the time of another agent's PowerPoint runs, and one test of `PowerPointShowFilesTests` asks the PowerPoint that runs on the PC, but it was not shown that this test was the one. Builds of the three projects in Debug and Release: 0 errors.

**Known limits.** See round 2.

**Not checked.** The single-monitor start; the remote, the automatic advance, the template and "no background" in a run (by code only); a real service list; a run together with a136.

## State, round 2

Harness: `A134_CASE=decks=6,change=1,bad=1,listkeys=2` (`tools/AxicultussHarness/A137SeenPhase.cs`), two screens, isolated copy. The case reads the audience's screen. The proof deck: 1 red, 2 a video, 3 black with a green box on a click, 4 magenta with a wipe of 2 s. This run's lists have one colour each: the first blue, the other one yellow. "Old" is round 1's head `d45d2f49`.

**Cause (4.2), confirmed.** `LoadIndexFilePostAction` -> `SetMainDefaultBackScreen` -> `FrmLaunchShow.Remote_DefaultBackgroundChanged` -> `Gf.SetShowBackground(LiveItem, LiveScreen)`. For a deck the output window is to stay transparent over PowerPoint's show; this call makes it opaque. The next method, `Remote_BackgroundChanged` (gallery, default background picture), makes the same call.

**Fix (4.2).** One condition in `Remote_BackgroundChanged`: the background is set only for an item that is not a deck. `Remote_DefaultBackgroundChanged` ends with this method now, so the condition covers all the ways: another list, the session template, the default background colour, the gallery, the options dialog with a monitor change (which loads the output item again as well). No stale picture is left for a deck without a show: `ShowSlide` paints the default background itself when the show did not start or has ended.

| Audience's screen, deck live | Old | Fix |
|---|---|---|
| Another list chosen (deck on red) | yellow after 235 ms, stays | red in every reading |
| Last, previous, slide 3 chosen, next, next, first, slide 4 chosen | yellow each time | magenta, slide 3, dark, green, magenta, red, magenta |
| Black; another list under Black; Black off | dark; dark; blue | dark; dark; magenta |
| Clear with no list change | the slide stays (Clear hides text, a deck has none) | the same |
| Another list under Clear; Clear off | yellow; yellow | magenta; magenta |
| `Remote_BackgroundChanged` (gallery) | covered | magenta |
| Deck whose show has ended: another list, and back | yellow, blue | yellow, blue |
| Deck that cannot be opened: another list, and back | yellow, blue | yellow, blue |
| Bible row, song: another list; next | yellow; yellow | yellow; yellow |
| Deck under the camera: another list | dark | dark |
| Camera off after it | the new list's row 5 (19 slides); the output names the old deck | red, the deck that was sent; last: magenta |
| Bible row live, its number is another row's, camera off | the other row (a song) | the Bible row |
| Chords key's method with a deck live | 4 slides become 1 | 4 |
| Video playing, another list at 1.5 s | covered, 4 of 4 | plays on, 8 of 8 (Release 4, Debug 4) |
| Wipe of slide 4 running, another list | covered, 5 of 5 | see below |

**The shortened transition.** The list change asks PowerPoint twice to go to the slide it is on (`ImplementPowerpointSlideMovement`, `Keys.None`): the main form's refresh and the show window's `ShowSlide`. That request ends a running transition. Measured: the same request made alone at 0.3 s or 0.9 s ends the wipe at once (2 of 2); with a list change, on the fix, the wipe was cut in 2 of 10 tries (Release 1 of 5, Debug 1 of 5), exactly the two in which the requests reached PowerPoint, and whole in the 8 others. They do not reach it when the app holds PowerPoint for "not responding" at that moment, which happens here because the timer's read of the slide is given up after 300 ms while PowerPoint plays. The same is why the video plays on: in every video try both requests were left out.

**Camera (4.3).** `ReloadLiveItem` (its only caller: `Remote_LiveCamStartStop`, camera off) loaded "row n of the list open now". Now, when row n is not the live item, the item is loaded by its own id, format and slide, as the options dialog does for the output item. When row n is the item, nothing changes. What comes back is what the operator's output names, also when the row is gone; a list change without the camera keeps that item too, so no new rule was needed.

**Checks.** The new case: old code 26 PASS / 27 FAIL (Release); fix 53/0 (Release) and 53/0 (Debug). The first case (`listkeys=1`): 25/0 Release, 25/0 Debug. Release, one run each: `change=1` 4/0, `ahead=1` 8/0, `showkeys` 13/0, `editeddeck` 41/0, `chordswitch` 15/0, `liveview` 99/0. No run said that real data changed.
Unit tests: `PowerPointItemRefreshTests` has 6 now; with `LiveSlideRangeTests`, `IndividualFormatHeaderTests`, `LivePowerPointReloadTests` 44 passed, 1 skipped (Release and Debug). Mutations, each fails: `RefreshSlidesFonts` returns without drawing (3 tests); it skips the cut for every type (3: a song keeps 19 slides); the background is set for a deck too (2); for no item (2); the chords key cuts a deck too (1); cuts no item (1). The camera's reload has no unit test, only the harness case.
Builds of the three projects in Debug and Release: 0 errors.

**Known.**
- a136 does not repair the request above: its condition is for the step's own request (F5), and its tasks leave `Keys.None` alone. a136 also stops the app from holding a playing PowerPoint for "not responding". So with both changes in, the two requests of a list change can be expected to reach PowerPoint, and a list change can then end a running video or transition (by code and by the readings above, not measured together). The slide itself stays. A repair would be a136's condition for `Keys.None` too; it also touches Black, Clear and the reference alert.
- "Go on to the next item" switched on: after a list change, "next" past the last slide of a live deck sends row 1 of the new list (measured once; the list load sets the start row to 0). As before; not changed.
- A key pressed while PowerPoint plays a transition or an animation may not be taken (a136's subject), with or without a list change. The case waits until PowerPoint answers before each key.
- A row whose own content was replaced in place while the camera was on (another passage in the same row) comes back as it was sent, not as the row is now.
- The run's PowerPoint is left behind by every harness case that makes the proof deck (a135's too, old code too); the runner ends it by its id. Such a run's exit code is therefore 17.

**Not checked in round 2.** The single-monitor show in a run (the chords key's method was called in a dual show); the options dialog with a monitor change, the session template and the default background colour in a run (by code: the same method); the rows of a song or text item reloaded after the camera with a format of its own; a real camera; a run together with a136.
