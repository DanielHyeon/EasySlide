# a137 tasks

Base: branch `fix/a135-go-live-opens-decks-without-window` at dc2b6653. App: Axicultuss (WinForms). Nothing in `Axicultus\` or `Axicultus.Mcp\` changes.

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
- [ ] 3.4 Independent review (the manager starts it).
- [ ] 3.5 By hand in the installed Axicultuss: a deck live, another list chosen, next / previous / last.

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

**What shares the cause (by code).** Every caller of `RefreshSlidesFonts` in the operator window: the data panel's buttons, the session template, "no background", the default format buttons, and the PowerPoint item of the preview. The fix is in that method, so it covers them; the harness runs the data panel's path, the unit test the preview. The remote and the captions window's step use the same `MoveToSlide`. The automatic advance uses the show window's own item, which was right.

**Song and Bible row (1.3), measured.** Their slide count is made from their own lyrics again and stays; the keys work on the base and with the fix.

**Fix (2.1).** `RefreshSlidesFonts`: a PowerPoint item is drawn, its lyrics are not cut. Not in `Gf.FormatDisplayLyrics` itself: the show window uses it for a PowerPoint row sent under the live camera, and the slide number there would become 0.

**Checks.** Harness with the fix, one run each, Release: the a135 list change (`change=1`) 4/0, nothing opened ahead (`ahead=1`) 8/0, `showkeys` 13/0, `editeddeck` 41/0, `liveview` 99/0. Unit tests: `PowerPointItemRefreshTests` (3; all fail with the product line out: 0 slides instead of 19); with `LiveSlideRangeTests`, `IndividualFormatHeaderTests`, `LivePowerPointReloadTests` 37 passed, 1 skipped (Release). With `PowerPointShowFilesTests` added (Debug): the first run had 1 failure, whose test name was not kept; the next 13 runs had none, and `PowerPointItemRefreshTests` alone passed 10 of 10. Not explained: that first run was at the time of another agent's PowerPoint runs, and one test of `PowerPointShowFilesTests` asks the PowerPoint that runs on the PC, but it was not shown that this test was the one. Builds of the three projects in Debug and Release: 0 errors.

**Known limits.**
- The list change still asks PowerPoint for the slide it is on (`ShowSlide`, `Keys.None`), as before. By a136's measurement this call ends a running video; not measured for a list change. Left alone: another effect, listed in a136 for Black and Clear.
- With "go on to the next item", the item after a live row is counted in the list that is open now: as before.

**Not checked.** The single-monitor start; the remote, the automatic advance, the template, "no background" and the default format buttons in a run (by code only); a deck with verse marks in its notes in the harness (the test decks have none; the unit test sets one); "go on to the next item" switched on; a real service list; a run together with a136.
