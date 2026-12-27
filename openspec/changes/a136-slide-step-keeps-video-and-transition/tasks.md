# a136 tasks

Base: branch `fix/a135-go-live-opens-decks-without-window` at 6a8db287. App: Axicultuss (WinForms). Nothing in `Axicultus\` changes.

## 1 Cause (before any product change)

- [x] 1.1 Reproduce with the WinForms harness on the base: a deck whose slide 2 has an automatic video, and a deck whose slide 2 has a slide transition of 2 s or more. Step from slide 1 to slide 2 with the operator's key, the show window's key and the remote path. Measure: the video's position over time (does it restart or stop), the transition's length on the audience's screen (pictures each 50 ms or less), and every call the app makes to PowerPoint during and after the step (which method, which slide number, when).
- [x] 1.2 Name the call that ends the video or transition. Prove it: with that call left out in a trial build the video plays on and the transition runs its full length. Say whether the operator window's path (`FrmMain.Logic.cs` `ShowSlide`, about line 2417) makes the same call.
- [x] 1.3 List every caller of `FrmLaunchShow.ShowSlide` and `FrmMain.ShowSlide` for a PowerPoint item and say for each what it needs from the "go to slide N" call (which of them rely on it to move the show).

## 2 Fix

- [x] 2.1 The show is not asked to go to the slide it is already on. A show on another slide is moved as before. Smallest change that covers all callers of 1.3; no new option.
- [x] 2.2 Unchanged, each checked by a run or a test: click animations step one at a time; the end of the show; the default background when the show did not start or has ended; going to a chosen slide number; coming back from another row; Black and Clear and back; the edited-deck reload; a slide changed in PowerPoint itself is followed by the app.
- [x] 2.3 Time of a step (key to the new slide on the audience's screen) is not longer than on the base (median of 10 steps, min/median/max).

## 3 Checks

- [x] 3.1 Unit tests of the changed part only, with `--filter "Category!=RealChurchFiles&Category!=Slow&..."`; say that the whole suite was not run. A new test for the rule of 2.1 where it can be tested without PowerPoint; see it fail without the fix.
- [x] 3.2 Harness: the new video and transition checks as PASS/FAIL lines (FAIL on the base, PASS with the fix), and the phases `showkeys`, `onair`, `editeddeck`, `liveview` against the base, line by line.
- [x] 3.3 Builds of Axicultuss, Axicultus and Axicultuss.Tests in Debug and Release, 0 errors.
- [ ] 3.4 Independent review (the manager starts it).
- [ ] 3.5 By hand in the installed Axicultuss on the real second screen: a deck with an automatic video on a slide and one with a slow transition; step forward and back.

## State

Harness: `a134` phase with `A134_CASE=decks=2,step=1` (`tools/AxicultussHarness/A136SlideStepPhase.cs`), Debug, two screens.

**Cause (1.1, 1.2).** The call is not the suspected one (`ShowSlide`, `Keys.None`). The step moves the show with `View.Next()` in the main form; then `RemoteControlLiveShow(Remote_SlideChanged)` -> `FrmLaunchShow.Remote_SlideChanged` -> `MoveToSlideLiveItem(Refresh)` -> `ImplementPowerpointSlideMovement(F5)` -> `View.GotoSlide(CurSlide)` on the slide the show is on already. Call trace on the base: video step 13:19:10.438 Down, 10.888 F5 to slide 2, the video's last colour change 560 ms after the step; transition step 21.092 Down, 21.725 F5. A chosen slide number makes two F5 (main form, then show window), the rotation three. With the F5 left out for the slide that is shown, the video plays to its end and the transition has its full length.
Not run: the show window's own keys (they act only in the single-monitor show, which the harness cannot run; same F5 code by reading).

| Reading | Base | Fix |
|---|---|---|
| Operator's step to a video slide: colour changes of the clip, the last one | 3, 560-598 ms | 24, 5824-5840 ms |
| Operator's step to a 2 s wipe, between two points of the screen (PowerPoint alone 472-517 ms) | 0 ms | 476-507 ms |
| Chosen slide number, video / wipe | cut / 0 ms | whole / 501 ms |
| Rotation, video | cut | whole |
| Handler of 20 plain steps, min/median/max (4 base runs, 5 with the fix) | 60-64 / 68-81 / 78-110 ms | 33-45 / 51-63 / 64-82 ms |
| New slide on the screen, same steps, min/median/max | 15-22 / 27-32 / 47-59 ms | 14-20 / 31-33 / 48-64 ms |
| Handler of the step with the transition | 752-815 ms | 777-835 ms, one 898 ms (median about 804; base about 800) |

**Callers (1.3).** `Keys.None` ("go to slide N") through `FrmLaunchShow.ShowSlide`: end of LoadItem (RunPowerpointSong has moved the show), reference alert, F9/F10/F3 keys, display toggles, background changes, gap song, video item, live camera: none needs it to move the show. Through `FrmMain.ShowSlide`: `OutputRichTextBox_ShowSlide`/`ImplementSlideMove` needs the move; `RedrawOutputItemText` (Black, Clear) and `QueryShowActive` do not. `F5` ("go to CurSlide") through the show window: `Remote_SlideChanged` needs nothing (the main form has moved the show), `DoRotate` and the show window's verse and number keys need the move. Through the main form: chosen number, verse keys, thumbnail click need the move.

**Fix (2.1).** `ImplementPowerpointSlideMovement`, case F5: `GotoSlide` only when the show is not running on that slide already (`GoToSlideNeeded`); paused, black, white and ended shows are asked as before. `View` is read once a move, so the added State and slide reads do not make a step longer.

**The slide read each 600 ms (PowerPointGate; outside the "unchanged" list of the proposal, for the review).** A playing video or transition makes PowerPoint answer slowly. The 300 ms read of the shown slide was then given up, the gate said "not responding", and for 2 s the operator's step was refused (on the base after each step in a transition; with the F5 rule alone also while a video plays, because it now plays). A given-up short read (light group with capMs) now asks PowerPoint's window; when it answers, the state is `Busy`: only the timers' reads rest for 2 s, commands run. Heavy groups and commands keep their rules. A separate commit.

A PowerPoint that is really suspended while a deck is live is still told: after 856 ms, a step then returns in 16 ms, and it goes on when PowerPoint answers.

**Checks.** Harness phases, one run each on the base and with the fix, Debug, PASS/FAIL lines compared with the numbers taken out: `showkeys` 13/0, `onair` 5/0, `editeddeck` 41/0, `liveview` 99/0, the a135 cases hang (hangat=200) 5/0 and proof 12/0: same counts and same lines, except that the proof's transition now runs with the step. The a136 case with the fix: no FAIL in Debug and in Release. Unit tests: `PowerPointSlideStepTests` (6; one fails when the rule is taken out); with `LivePowerPointReloadTests` and `MediaKeyTests` 69 passed, 1 skipped. The whole suite was not run. Builds of Axicultuss, Axicultus, Axicultuss.Tests in Debug and Release: 0 errors. Axicultus (WPF) does not call the changed methods.

**Known behaviours.**
- A step early in a running transition (200, 700 ms after it) only finishes the transition, as in PowerPoint alone; at 1200 ms it goes on.
- Black, Clear and the reference alert during a video end the video at once (`Keys.None`), and Go Live on a deck whose first slide has the video cuts it after about 0.9 s: as on the base, left alone (a product decision; not a slide step).
- A PowerPoint that has played a video stays some minutes after the app's Quit (harness exit 17): on the base too.
