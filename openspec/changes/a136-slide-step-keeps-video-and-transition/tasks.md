# a136 tasks

Base: branch `fix/a135-go-live-opens-decks-without-window`, its round 2 head 8ca4d870, joined here with the merge aeca5f33 (round 1 of a136 was made on 6a8db287). App: Axicultuss (WinForms). Nothing in `Axicultus\` changes.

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
- [ ] 3.4 Independent review (the manager starts it). Review 1: repaired in round 2. Review 2 (aeca5f33..48542a9c): MERGE, no product defect; its findings in the tests and the documents are repaired in round 3.
- [ ] 3.5 By hand in the installed Axicultuss on the real second screen: a deck with an automatic video on a slide and one with a slow transition; step forward and back.

## State

Round 3 (tests and documents only; the product does what it did in round 2). Still to come, by the manager: the join with a135's newer rounds and the runs on that join, then 3.5.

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

**Fix (2.1).** `ImplementPowerpointSlideMovement`, case F5: `GotoSlide` only when the show is not running on that slide already (`GoToSlideUnlessShown`); paused, black, white and ended shows are asked as before. `View` is read once a move, so the added State and slide reads do not make a step longer.

**The slide read each 600 ms (PowerPointGate; the proposal and the spec say what changed).** While a video or a transition plays, PowerPoint serves each call in 35 to 65 ms (idle: under 1 ms), so the read of ten calls did not finish in its cap of 300 ms; the gate said "not responding" and refused the operator's steps for up to 2 s. The F5 rule alone makes that happen during each video, so the two commits belong together.

Round 2, after the review. The first version of the rule took an answer of PowerPoint's window as proof; a PowerPoint whose window answers but which serves no call then stayed Busy without end, and the first command held the window for 5 s. Two proofs were measured (calls of the read, and the time of the same call from a thread of its own):

| | calls of the read answered before it was given up | one call, from another thread |
|---|---|---|
| Long video (11 reads) | 5 to 7 of 9, the first after 35-63 ms | 1-48 ms (the thread's first call, 3731 ms, left out) |
| Transition of 2 s (3 reads) | 5 of 9 | 16-41 ms |
| PowerPoint's window flooded, 4 and 16 threads (8 reads) | 0 | 319-1359 ms |

So in these three cases "a call of this read was answered" tells a slow PowerPoint from one that serves nothing in one read. "The given-up call has returned when the rest ends" does not: in the flood each call returns before the 2 s are over. The rule: the read makes two short calls first and reports them (`PowerPointGate.Served`). Answered, but too slow for the other nine to end in the cap: the read stops there and PowerPoint is Busy (commands run, reads rest for 2 s). Not answered in the cap: not responding, also when the window answers. So the limit between the two is two answers within 300 ms, not "serves calls" (see Known behaviours). Two calls, because with one a single answer from just before the stand-still gave one more rest (told after 3315 ms in 1 of 6 rounds).

| Reading | a135 (8ca4d870) | Round 1 | Round 2 |
|---|---|---|---|
| No call served, the window answers: told after | 733-835 ms (3 rounds) | not in 6 s (3 rounds) | 452-876 ms (12 rounds) |
| A step right after that | 17-23 ms, refused | 5019-7783 ms | 17-23 ms, refused |
| Steps from video to video, taken | 6 of 6 (videos cut) | 6 of 6 | 6 of 6, four runs (two of them with the first version, one call) |
| Window held by the reads in 20 s of video | 0 (video cut) | 8 times, 368-406 ms | 8 times, 70-109 ms |
| PowerPoint suspended: told after | - | 856 ms | 544 ms |

**Checks.** Harness phases, one run each on the base and with the fix, Debug, PASS/FAIL lines compared with the numbers taken out: `showkeys` 13/0, `onair` 5/0, `editeddeck` 41/0, `liveview` 99/0, the a135 cases hang (hangat=200) 5/0 and proof 12/0: same counts and same lines, except that the proof's transition now runs with the step. The a136 case with the fix: no FAIL in Debug and in Release. Unit tests: `PowerPointSlideStepTests` (6; one fails when the rule is taken out); with `LivePowerPointReloadTests` and `MediaKeyTests` 69 passed, 1 skipped. The whole suite was not run. Builds of Axicultuss, Axicultus, Axicultuss.Tests in Debug and Release: 0 errors. Axicultus (WPF) does not call the changed methods.

Round 2, on the join with a135 8ca4d870: the a136 case `step=1` 27/0 (Debug twice, Release once; with the product of 8ca4d870 19/8), `step=2` 24/0 in Debug and in Release (six flood rounds each; a135 17/1 and round 1 14/4, three rounds). `showkeys` 13/0, `onair` 5/0, `editeddeck` 41/0, `liveview` 99/0, hang 8/0, proof 12/0. 100 plain steps in one run, mean (a135 / round 1, two runs / round 2): handler 76.5 / 46.9, 50.4 / 54.3 ms, new slide on the screen 30.9 / 27.6, 31.7 / 32.8 ms. Unit tests: `PowerPointGateBusyTests` (5) and `PowerPointSlideStepTests` (7); each of the 13 mutations tried fails at least one (review 2 found others that no unit test sees; round 3 below). With `LivePowerPointReloadTests`, `MediaKeyTests` and `CancelledShowCopyTests` 81 passed, 1 skipped. Builds as above, 0 errors.

Round 3, after review 2. `PowerPointGateBusyTests` left the test clock's times in the gate, so for the rest of the test process each short read was refused; they are taken back now (`PowerPointGate.ForgetTimes`, called by the tests only) and the class has a collection of its own. New unit tests: that; a heavy group with a cap runs while Busy; the limit of "too slow" (half and twice the limit fail). Held by the harness only, as read in the code (it was not run with these mutations): the read's two calls, their order before `Served`, the use of its answer, the numbers 2, 9 and 300 (`step=2`). Held by nothing: the Busy guard of `NoticeEndedSlideShow`, `Recover` after a read that was served and given up, NotResponding looked at after Busy. Harness, Debug: `step=2` 27/0 with a new round that begins while the read rests in a video (told after 2345 ms, limit 3500 ms; six rounds without a rest 552-908 ms, limit 1500 ms), before that round was added 24/0; `step=1` 27/0. Unit tests of the two classes: 16 passed. Builds as above, 0 errors.

**Known behaviours.**
- The limit between "busy" and "not responding" is two answers within 300 ms. A PowerPoint that serves every call, but needs about 150 ms or more for each, is "not responding", and steps are refused. Seen once, by the first, stopped reviewer of round 2 (`a136r2-h-rv9.log`: looping video, all processors loaded, 10 notices in 30 s, 5 of 5 steps refused); review 2 did not see it again at 50 to 400 % load. Not worse than the base: at 200 to 400 % load the base refused most steps, round 2 none. Possible repair, only if it shows in a service: a read with one answer counts as Busy the first time and as "not responding" the second time.
- A PowerPoint that stops serving calls while the slide read rests (Busy), or whose first read after the stop still gets its two answers, is told within 3.5 s instead of 1.5 s (3254 ms in 1 of 24 rounds). While a video plays the read rests nearly all the time. A step in that time can hold the window for the 5 s limit.
- A step out of a playing video holds the operator window about 0.4 s longer than on the base (405-453 ms against 65-69 ms, 0.9 s into the video; measured by review 2, the same in round 1): the video really plays now.
- The unit test of the F5 rule reads the source text and sees only that one case; a second request added elsewhere passes it. The harness case `step=1` is the real check.
- While a PowerPoint serves no call but its window answers, "not responding" and "answers again" are told in turn about each 2.4 s, and a step that comes at the moment of asking again can hold the window for the 5 s limit: as on the base.
- During a long video the timer's read holds the operator window for about 80 ms each 2.5 s. A slide changed in PowerPoint itself, or a show ended there, can be followed up to 2 s later then.
- `ReleaseHeldProxies` has no time limit (pre-existing; review 1 finding 7, stays open). A read stopped as too slow does not reach it; a read given up after its first calls were answered does, when the window answers.
- A step early in a running transition (200, 700 ms after it) only finishes the transition, as in PowerPoint alone; at 1200 ms it goes on.
- Black, Clear and the reference alert during a video end the video at once (`Keys.None`), and Go Live on a deck whose first slide has the video cuts it after about 0.9 s: as on the base, left alone (a product decision; not a slide step).
- A PowerPoint that has played a video stays some minutes after the app's Quit (harness exit 17): on the base too.

**State, round 4 (J-1, open).** Selecting a deck whose slide pictures are not made yet, while the live show plays a video or a repeating animation, holds the operator window: 4.7 s for 4 slides, up to 28.8 s for 29. Measured cause: PowerPoint serves about one call in 66.7 ms then (0.5 ms when idle); there is no wait of the app's own. A slide costs about 0.8 s, 0.62 s of it for the reading of the notes (verse markers). The behaviour is old: with a135 alone the same selection holds 4.8 s when the video was started with the play command, 5.0 s on a repeating animation. This change makes it reachable by an ordinary step, because the video plays on now. No product change yet: the ways that keep the hold short each cost something the operator or the audience sees (a projected picture that stands still, pictures that come later, or an empty preview), so the choice comes first.
