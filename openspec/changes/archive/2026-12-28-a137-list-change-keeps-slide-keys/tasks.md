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
- [x] 3.4 Independent review (the manager starts it). Review 1: merge after fixes; section 4. Reviews 1 to 5; review 5 (a87e5a39..e057fed2): MERGE.
- [ ] 3.5 By hand in the installed Axicultuss: a deck live, another list chosen, next / previous / last, seen on the audience's screen.

## 4 Round 2: what the audience sees (review 1)

- [x] 4.1 A harness case that reads the colours of the audience's screen, run on the old code first.
- [x] 4.2 A new background (another list, template, gallery, default colour) leaves the output window transparent over a deck's running show. A deck whose show ended or did not start, a song and a Bible row: as before.
- [x] 4.3 The live camera goes off after a list change: the item that was live comes back, not the new list's row of that number.
- [x] 4.4 The chords key of the single-monitor show leaves a live deck's slides.
- [x] 4.5 The unit test asks that the deck is drawn and that a song is cut again.

## 5 Round 3: the other list is edited (review 2)

- [x] 5.1 An edit of another list (move, remove, the row of the live number, add) leaves the live item and its keys. The live item's own list: as before, measured before and after.
- [x] 5.2 A default format button with a song or a Bible row live and another list open: the live item stays.
- [x] 5.3 Unit tests of the item loaded again; the mutants of review 2 (M3, M4, M5) are caught.
- [x] 5.4 A list change does not ask PowerPoint to go to the slide it is on. Black, Clear, the reference alert, the display keys, the camera and Go Live: not touched.

## 6 Round 4: whose list (review 3, the user's decision)

- [x] 6.1 The show stops only when the live item's own list is emptied (decision (b) of the user).
- [x] 6.2 The list the live item was sent from is remembered: a copied list is another list.
- [x] 6.3 A file, clip or list file put in at or before the live row moves the live row's number.
- [x] 6.4 Unit tests: the request flag ends with the load; the step by row number; the mark that comes back.

## 7 Round 5: the show window's number, the start of the show (review 4)

- [x] 7.1 A row put in before the live one, or taken away: the first slide key does not load the live item again.
- [x] 7.2 A praise book item's number blinks no row of the worship list. A gap item belongs to the open list.
- [x] 7.3 Go Live after another list was opened: the pane and the audience have the same item, and the slide keys act on it.
- [x] 7.4 "Previous item" with an item from elsewhere live and another list open: decided, A (user, 2026-12-28), done in round 6.
- [x] 7.5 Tests for the empty list's start row, the start row at a send, and the rename.
- [x] 7.6 Found by the reruns: a deck left the screen some seconds after a show had ended and the next one had begun.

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
- The requests above (`Keys.None`): repaired in round 3 for the list change. Left to the user: Black, Clear and the reference alert, and the other ways of a136's list, still end a running video or transition.
- The next item is looked for in the list that is open now, from its start: after a list change "next item" goes to row 1 of the new list. After the camera or a default format button with another list open it is row 1 too (before the fix row n+1 of the new list, because its row n had been sent by mistake).
- "Go on to the next item" switched on: after a list change, "next" past the last slide of a live deck sends row 1 of the new list (measured once; the list load sets the start row to 0). As before; not changed.
- A key pressed while PowerPoint plays a transition or an animation may not be taken (a136's subject), with or without a list change. The case waits until PowerPoint answers before each key.
- A row whose own content was replaced in place while the camera was on (another passage in the same row) comes back as it was sent, not as the row is now.
- The run's PowerPoint is left behind by every harness case that makes the proof deck (a135's too, old code too); the runner ends it by its id. Such a run's exit code is therefore 17.

**Not checked in round 2.** The single-monitor show in a run (the chords key's method was called in a dual show); the options dialog with a monitor change, the session template and the default background colour in a run (by code: the same method); the rows of a song or text item reloaded after the camera with a format of its own; a real camera; a run together with a136.

## State, round 3

Harness: `A134_CASE=decks=6,change=1,listkeys=3` (`tools/AxicultussHarness/A137EditPhase.cs`), two screens, isolated copy, colours as in round 2; rows 1 and 2 of the other list change places, so that its row 1 is not the live song. The edits are the app's own commands (`MoveSongDown`, `MoveSongUp`, `RemoveWorshipListSong`, `AddSongToWorshipList`, `ApplyDefaultData`) with the save their buttons do. "Old" is round 2's head `b8b49532`.

**Cause (5.1).** A list load leaves no row marked as the output. `UpdateOutputCurItemNo` then made the output "row 1" at the next edit; the slide key finds live row 5 and output row 1, and the show window loads row 1 of the open list. `RemoveWorshipListSong` compared row numbers only.

**Fix (5.1, 5.2).** One question, `Gf.IsRowOfOpenList`: does the list open now have this item in the item's row? It is asked only with a show running:
- `UpdateOutputCurItemNo`, no row marked: not the item -> the output stays as it is; the item (its own list opened again) -> the output keeps its number and gets its mark back. A marked row, a removed live row, no show: as before.
- `RemoveWorshipListSong`: the removed row counts as the live one only when a row of this list is marked or row n is the item.
- `ReloadLiveItem`, `Remote_SongChanged` and the reload in `Remote_SlideChanged` go through one method, `LoadItemToLive`: from the row when it is the item, else the item itself with its own format, slide and list text.

| Deck of row 5 live, the other list open | Old | Fix |
|---|---|---|
| Row 3 moved down; row 4 moved up; row 8 removed; row 1 removed; a song added. Then "last" | row 1 of the other list goes out (yellow after 101 to 146 ms) | the deck: red throughout the edit, then magenta; "first": red |
| Row 5 removed | the next deck of that list goes out with no key (after 421 ms) | the deck stays, keys as above |
| Back in the live item's own list, row 3 moved down. Then "last" | row 1 of that list goes out | the deck; output row 5, marked |
| Row 3 of its own list removed (output 4, live 5), then the other list, "last" | row 4 of the other list goes out | the deck, loaded again, last slide |
| Song live, default format button | the Bible row goes out (0.89 of the picture alike) | the song, 1.000 alike |
| Bible row live, default format button | the song goes out | the Bible row, 1.000 alike |

All read on the audience's screen; the case is 14 PASS / 20 FAIL on the old code and 34/0 with the fix.

**Same list (5.1), equal.** 24 readings (what is seen, output row, live row, start row, marked row, count) with the live row's own list open or with nothing live: the six edits, each with "last" and "previous item" after it; the default format button and the live row removed for a song and a Bible row; two edits without a show. The lines of the old code and of the fix are the same, all 24. For example row 1 removed: output 5 -> 4, "last" stays in the deck, "previous item" sends row 3. The live row removed: its neighbour goes out, as before.

**Other places that turn the live item into a row number (by code unless said).**
- The same defect, repaired through `UpdateOutputCurItemNo`: a song from the praise book list (`FrmMain.WorshipList.cs`), songs from the song list, a song from the search (measured), a Bible passage (`FrmMain.Bible.cs`), every drop on the list and the drag of rows, move up and down (measured), remove (measured; button and Delete key).
- Files, media, info screens and the rows of a list file, added with the add button or the file dialog, do not call `UpdateOutputCurItemNo`: with another list open the live item is left alone, so they never had this defect. In the live item's OWN list the number does not follow until the next edit when such a row is put in before the live one ("next item" is one off then): an old defect of its own, by code, left. There is no paste into the worship list and no sort of it.
- Add and show (songs, Bible, files): the added row is sent right after, and is then the live row. Right.
- A list file read again because another program wrote it: `LoadWorshipList` as for a list change; the edit after it had the same defect and is repaired. The start row is 0 after it, so "next item" starts at row 1: as before.
- The list moved to the trash: rows cleared, the output not touched, nothing goes out.
- The end of a modal show and the start of a show (`Start_Presentation`), the automatic change of items, "next item", "previous item", first and last item: they choose a row of the list open now on purpose. As before.
- `UpdateWorshipShowIcons` and the blinking of the live row use the start row: 0 after a list change, so no row is marked. Right.
- The status line's "[row/count]" shows the live item's number against the count of the open list: a display only, left.
- **Left, a decision for the user:** the last row of ANOTHER list is removed while a row is live: the show stops (`UpdateOutputCurItemNo` stops it for an empty list, whatever list is open).

**Requests at a list change (5.4).** `Gf.Show.ListLoading` is set only while a list file is being opened. The two `ShowSlide` methods then look the deck's show up (`RefreshRunShowState`, no move) and report an ended one; preview, thumbnails, status line and the background of an ended or failed show are done as before. The two requests are the only ones: `Remote_FormatChanged` leaves a deck alone. `OfficeLib` is not touched. The session template (its own dialog) still asks.

| On this branch | Before | Fix |
|---|---|---|
| Requests at the list change (video 4, transition 5 tries) | made in 9 of 9 (3 reached PowerPoint, 6 were refused as busy) | none in 9 of 9 |
| Video plays on | 4 of 4 | 4 of 4 |
| Transition whole | 2 of 5 | 5 of 5 |

**Together with a136 (scratch merge of this branch with `354eead2`, Release, deleted afterwards).** Conflicts only in the harness's `A134FirstShowPhase.cs` and `README.md`; both sides kept. `listkeys=2` 53/0: the video plays on in 4 of 4, the transition is whole in 5 of 5, no request in 9 of 9. a136's `step=1` 27/0. A probe with a video and Black on and off at 1.5 s: the video ends about 1.2 s later and stays still; Clear the same; with nothing it plays on. So the narrow way leaves Black and Clear as a136 has them.

**Unit tests (5.3).** `LiveItemOfAnotherListTests` (11), from the reviewer's probe: the camera's reload and the format button's, each with another list, a shorter list and the item's own list. Mutants, each fails: always from the row (M3, 4 tests), never from the row (M4, 2), the id not compared (M5, 4), the count not compared (3), the item's format lost (4), `Remote_SongChanged` by row number (2). `UpdateOutputCurItemNo` and `RemoveWorshipListSong` have no unit test (they need the main form and the database): the harness case is their check.

**Checks.** One run each on this head, Release: `listkeys=1` 25/0, `listkeys=2` 53/0, `listkeys=3` 34/0 (twice), `change=1` 4/0, `ahead=1` 8/0, `showkeys` 13/0, `chordswitch` 15/0, `editeddeck` 41/0, `liveview` 99/0. No run said that real data changed. Unit tests of the touched classes 71 passed, 1 skipped (Release and Debug). Builds of the three projects in Debug and Release: 0 errors. `listkeys=2` and `listkeys=3` end with exit 17 for the PowerPoint left behind (round 2, Known).

**Not checked.** A single-monitor show in a run (its branch of `LoadItemToLive` by code); a real drag; the drop, praise book, song list and Bible passage ways in a run (by code: the same method); a real service list.

## State, round 4

Harness: `A134_CASE=decks=6,change=1,listkeys=4` (`A137ListEdited`, its `Lists`), as for round 3. "Old" is round 3's product (`3dfa6e80`) with this harness. 25 PASS / 36 FAIL on the old code, 61/0 with the fix.

**What names a list (6.2).** The list's name, `Gf.OpenLists.WorshipList`. Every worship list is one file `<name>.json` in one fixed folder (`Gf.Paths.WorshipDir`), so a name cannot be there twice. The full path would hold the same and nothing more. There is no unsaved list: a new list is a file before it is opened. "Save as" in the list manager writes another file and does not open it, so the open list stays the same list. A rename moves the file: the list manager then changes the remembered name too (one line). Nothing is saved in a list or settings file.
- Set in one place, at the send: `FrmMain.SetOutputRow` (row, source, list), called by the two ways to send, `CopyPreviewToOutput` and `LoadWorshipListItemToOutput`.
- Read in one place: `Gf.IsFromOpenList`, which `Gf.IsRowOfOpenList` asks first. The three users of the helper are as in round 3.
- A list that is deleted and made or restored again under its name counts as the same list; the id of the row is still compared.

**Emptied lists (6.1).** `UpdateOutputCurItemNo` with no rows: the show stops only when `IsFromOpenList(OutputItem)`.

| Way a list becomes empty while something is live | Before | Now |
|---|---|---|
| Remove (button, Delete key), one row or several at once: the live item's own list | the show stops | the same (measured: all at once; one by one) |
| The same, another list | the show stops | goes on, the keys work (measured) |
| The same, a copy of the live item's list | the show stops | goes on (measured) |
| The same, the live item is not from the list: song list, Bible, files, praise book | the show stops | goes on (measured: song list, praise book; the others by code: the same number 0) |
| "Clear list" in the menu (moves the file to the trash), any list | goes on | the same (measured with the menu's own steps; the menu asks first) |
| A new list, an empty list file opened, a list deleted in the manager and another opened | goes on | the same (by code; review 3 measured the empty list) |
| A picture dropped on a list that is empty already (sets its background) | the show stops, any list | stops only for the live item's own list (by code) |

There is no "cut" and no "paste" in the list, and a drag of rows cannot empty it. In an emptied other list "next item" does nothing; after a row is put in it goes to row 1.

**A praise book item, found on the way.** It carries its row in the BOOK as its number, and the app took that for a row of the worship list: worship row n got the live mark, and removing row n sent its neighbour (measured, old: the song of row 4 of the book was replaced by a deck). It is now never a row of a worship list and no worship row is marked for it. "Next item" after it goes on at row n + 1 as before, or at row 1 after an edit of the list.

**Its own list cleared by the menu and filled again.** The old start row marked a row that was not live; two moves and a removal sent another item (measured, old). Now no row is marked.

**A copied list (review 3, finding 1).** Old: the deck's row 5 removed in the copy sends its neighbour at once; a one-row copy emptied stops the show. Now the deck stays and the keys work.

**Its own list opened again (finding 3).** The live item is still in its row: the mark comes back at the next edit (measured). The file was changed meanwhile and the item is in another row: no row is marked, the number stays the old one, the deck and its keys stay, removing the live item's real row sends nothing, "next item" goes to row 1 (measured; written in the spec). The same after an edit that itself moves the row, when that is the first edit after the list was opened again. A row put in before it there is such an edit.

**Files put in before the live row (6.3, finding 2).** `AddExternalFileToWorshipList` calls `UpdateOutputCurItemNo` after the save, as the song and Bible ways do; also for the rows of a list file. It covers files, clips, info screens, the add button, the file dialog and the drop.

| Deck of row 5 live, its own list open | Old | Now |
|---|---|---|
| A deck or a clip put in at row 1, "next item" | the live deck again from its first slide | row 7, the item after it |
| The same, "previous item" | row 4, one too far | row 5, the item before it |
| A list file of two rows put in at row 1 | "next item": row 6, "previous item": row 4 | row 8, row 6 |
| One file put in at the live row and removed again | the live deck jumps from slide 4 to slide 1 | nothing changes |
| Two files put in at the live row, the first removed | the second file goes out at once | nothing changes |

**Unit tests (6.4).** `LiveItemOfAnotherListTests` has 22 now. Mutants, each fails: the name not compared (4 tests), an empty list always stops (3), the list set for a praise book item too (1), never set (2), the start row not cleared (1), the start row not restored (1), `ListLoading` never cleared (1), `Remote_SlideChanged` by row number (1), and round 3's six. `listkeys=2` also asks that a request made after a list change is sent. The call after a file is put in and the rename have no unit test: the first has the harness case, the rename opens a dialog and is by code only.

**Known (finding 4 added).** These still ask PowerPoint for the slide it is on, which ends a running video or transition: Black, Clear, the reference alert, the display keys, the session template, the default colour, the panel button, the panel font, camera off, Go Live.

**Checks.** One run each on this product, Release: `listkeys=1` 25/0, `listkeys=2` 54/0 (one line more), `listkeys=3` 34/0, `listkeys=4` 61/0, `change=1` 4/0, `ahead=1` 8/0, `showkeys` 13/0, `chordswitch` 15/0, `editeddeck` 41/0, `liveview` 99/0. The 24 same-list readings of round 3 are equal to those of `b8b49532`, all 24; so are the three of the own list emptied, against `3dfa6e80`. No run said that real data changed. `listkeys=2`, `3` and `4` end with exit 17 for the PowerPoint left behind (round 2, Known). Unit tests of the touched classes 82 passed, 1 skipped (Release and Debug). Builds of the three projects in Debug and Release: 0 errors.

**Not checked.** The rename in a run; a picture dropped on an empty list; a single-monitor show; a real drag; a real service list; together with a136 (the reviewer does it).

## State, round 5

Harness: `listkeys=4`, with new lines. "Old" is `a87e5a39` with the same steps: 69 PASS / 19 FAIL (twice); now 89/0 (twice; one line more, for 7.6).

**The first key (7.1).** `UpdateOutputCurItemNo` moved the output's number and not the show window's; `Remote_SlideChanged` then found two rows and loaded the live item again. Now the show window's number moves too, when both had the same number. With another item in the show window (two numbers) it stays, and the next key loads the output's item as before. An item from elsewhere has 0 and a praise book item has no marked row: neither gets there. The live row itself removed: no row is marked, its neighbour is sent as before.

| First key ("last") after the edit, live item loaded again | Old | Now |
|---|---|---|
| Deck live: a deck, a clip, a list file, a song put in before; a row before removed; moved up | 1 load each | 0 each |
| Bible row live: a song put in before; a row before removed; moved up | 1 load each | 0 each |
| Song live: a row put in after it | 0 | 0 |

The slide that is reached is the same. For songs and Bible passages this is old behaviour that changes: only the second load is gone. Review 4 measured the time: 1.37 s to 0.5 s.

**The blinking row (7.2).** `TimerFlasher_Tick` and `UpdateWorshipShowIcons` ask one question now, `OutputIsListRow`. Old: the row with the book's number blinked (icon 29); now none.

**The gap item (7.2).** "Next non-rotating item" sets a gap item with a row of the open list. It could be wrong in one case only: another list was opened, its first rows change by themselves, and that list is emptied while the gap is live. The show then went on although its own list was emptied. One line, through `SetOutputRow`, for the output item only (the key works on the preview as well). Measured with the start row set by hand. A gap before row 1 has no number and belongs to no list, as before.

**The start of the show (7.3, review 4 finding 3).** `FrmLaunchShow.InitForm` loaded "row StartPresAt" of the open list; that is row 1 after a list was opened. It loads the pane's item through `LoadItemToLive` now, as the camera and the format button do: from its row when that is the item, else the item itself. This is the rule the start already had for the licence ("the item the show starts with: the one on the output, or with none there the first row of the order"). It covers a praise book item too, by code.
- The deck's file is noted among the files to open (`gfFileHelpers.AddPowerpointFile`), because the queue holds only the open list's files. Without it a run ended with "Cannot find opened Presentation" and the new list's background; an earlier full run had passed by chance (row 0 still held that deck).
- `LoadItemToLive` takes an item of a worship list whose number is 0 as it is (its number is lost when a shorter list is emptied with no show).
- "Next item" then goes to row 1 of the open list, as after every list change.
- A row whose content was changed in place with no show (another passage in the same row) starts as the pane shows it, not as the row is now. By code.
- Single monitor: the start is the same method; when such a show ends, the pane is filled from the open list's row 1, as before. By code.

| Deck of row 5 was live, show ended, another list opened, Go Live | Old | Now |
|---|---|---|
| Audience | row 1 of the new list | the deck, as on the pane |
| Key "last" | not the deck's last slide | the deck's last slide |
| The new list emptied then | not the deck | the show goes on with the deck |
| In its own list | row 5 | the same |

**The question put to the user (7.4, review 4 finding 4); decided: A, 2026-12-28, see round 6.** An item from elsewhere is live, another list is opened, "previous item". Now (measured, as before a137): the pane shows row 1, the audience keeps the item, the next slide key sends row 1. There is no last row in the new list, so what "previous" means is a choice:
- A: it sends row 1 of the open list, to both. The same as "next item" there, and as "previous item" with a list row of another list live. One line in `FrmLaunchShow.MoveToLiveItem`. Tried and measured in a scratch copy: pane and audience both have row 1, and a slide key stays there.
- B: nothing happens, on both; "next item" sends row 1. One condition in `FrmMain.MoveToOutputItem`. Not tried.
A praise book item after an edit of the list is the same case.

**PowerPoint closed the live deck's copy (7.6).** In 4 of 5 runs of `listkeys=4` the live deck gave way to the background some seconds after the show had begun, with no key and no list row involved. A watcher found PowerPoint alive with 0 presentations while the app still listed the copy. The old code did not show it in 2 runs of the same steps, so what makes it come up here more often is the timing; that is not proved. Cause: each show's end told PowerPoint to quit (`QuitPowerPointApp`) while the preview's and the main form's references kept it running; that same PowerPoint closed a later copy, which has no window (a135). A script without the app did the same: with the quit 2 of 26 copies closed by themselves, without it 0 of 12 (few, so support and not proof).
Fix: a show's end closes its copies and does not quit; the app's end quits as before. `EndPowerPointShow` in `gfPowerPoint.cs`, `OfficeLib` untouched. Without the quit: 5 runs, no loss (3 in a scratch copy, 2 on this head). PowerPoint ran on between shows before too (one process a run). It matters for a135 as well, whose copies have no window.

**Unit tests (7.5).** `LiveItemOfAnotherListTests` has 27. New mutants, each fails one: the show window's number not moved, moved always, the start row kept for an emptied list, not set at a send, the rename not carried along, carried along for every rename. The rename test runs the list manager's own button and dialog in a temporary folder. Round 4's fourteen still fail. The start of the show, the blinking and the gap item: harness lines.

**Checks.** On this head, Release: `listkeys=1` 25/0, `listkeys=2` 54/0, `listkeys=3` 34/0, `listkeys=4` 89/0 (twice), `change=1` 4/0, `ahead=1` 8/0, `showkeys` 13/0, `chordswitch` 15/0, `editeddeck` 41/0, `liveview` 99/0. Same as round 4 but for the new lines. The 24 same-list readings: 22 equal, in 2 only the live row's number differs (5 -> 4 and 5 -> 6, now the same as the output's). No run said that real data changed. `listkeys=2, 3, 4` end with exit 17 for the PowerPoint left behind (round 2, Known).
Unit tests of the touched classes: 123 passed, 1 skipped (Release and Debug). The mutants were run before the last two product changes (`AddPowerpointFile`, the quit), whose lines they do not touch. Builds of the three projects in Debug and Release: 0 errors.

**Not checked.** Why the closed copy came up more with the new code than with the old; the PowerPoint left behind when the user works in the same PowerPoint between two shows; a single-monitor show; a praise book item at the start of a show in a run; rows that really rotate; a real drag; a real service list; together with a136 (the reviewer does it).

## State, round 6

**Finding 4 (7.4): A, decided by the user, 2026-12-28.** With an item from elsewhere live and another list open, "previous item" shows row 1 of the open list on the output pane and on the audience's screen, as "next item" does; a slide key then acts on that row. One line in `FrmLaunchShow.MoveToLiveItem`: an item from elsewhere with no row sent from the open list (start row 0) goes to row 1. The line tried in round 5 also sent an empty list to "row 1"; this one leaves an empty list as before.

**The other states, by code (the unit test covers all but the last two).** A row, row 1 or a gap of the open list is live: that branch is not touched. An item from elsewhere with the same list open: the row sent before it, as before; if no row was sent from that list yet, row 1 now, where the pane went already. A praise book item with another list open: the same rule. No show running: the method is not called.

**Checks.** Harness `listkeys=4`, Release: 97/0 (exit 17 for the PowerPoint left behind, round 2, Known). The case alone on `e057fed2`: "previous item" fails its first two lines (pane row 1, the audience keeps the song), "next item" passes. Unit tests of `LiveItemOfAnotherListTests`: 33 passed (Release and Debug); without the line exactly one fails (the decided case). Builds of the three projects in Debug and Release: 0 errors. No wider reruns (the user's decision).
