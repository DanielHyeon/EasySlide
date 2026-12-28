# a139 tasks

Base: branch `fix/a136-slide-step-keeps-video-and-transition`, head 69d726a0 (it holds a135 7ec8774a). App: Axicultuss (WinForms). Nothing in `Axicultus\` or `Axicultus.Mcp\` changes; the gate's constants keep their values.

Known: `D:\claude-work\easislides\a136\report.txt`, "JOIN 2", part "P-3: NARROWED, NOT CLOSED" (what was measured, how PowerPoint was suspended, probe `a136\join2\A136JoinProbe.cs`); `D:\claude-work\easislides\a135\review.txt`, "REVIEW 6", P-3 (the 982 ms reading).

## 1 Before the change

- [x] 1.1 Every way a short read (a light group with a cap) ends: completed, stopped by `Served` as too slow, given up after `Served`, given up before `Served`. Say for each what the gate's state and times are now. Name every reader of `Busy` and of `NotResponding`.
- [x] 1.2 What a read given up before `Served` leaves behind (the cancelled call, proxies kept unreleased, presentations left open) and who clears it today.

Found (read in the code of 69d726a0):

| How a short read ends | Before a139 | With a139 |
|---|---|---|
| Completes (also with an error that comes at once) | the time of the last answer is set | the same; the row ends |
| Stopped by `Served` as too slow | the last answer and Busy are set | the same; the row ends |
| Given up after `Served` | the window is asked (300 ms): an answer cleans up (`Recover`) and sets Busy; none is "not responding" | the same; with an answer the row ends |
| Given up before `Served` | "not responding", asked again after 2 s | the first in a row: Busy, no state change; the second: as before |

- `Busy` is read by `Enter` (short reads only) and by `NoticeEndedSlideShow`. `NotResponding` is read by `Enter`, `OpenShowFile` and `ExportSlidesAhead` (FrmMain.PowerPointAhead.cs), `QueuePowerpointFiles` and `AttachForPowerpointFiles` (gfFileHelpers.cs); its change is logged and told by `HookPowerPointGate` (gfPowerPoint.cs). The two that work ahead do not meet a first unanswered read: the live slide is read only while a deck is live, nothing is opened ahead then, and pictures are made ahead only while no show runs.
- A read given up before `Served` leaves nothing behind: its only calls are two `Application.Version`, which return a text. No proxy is kept, no presentation is opened. So there is nothing to clear after the first one; what other groups left stays with `Recover`.
- A heavy group within 1 s of the last answer (`RecentAnswerMs`) is not probed. After a first unanswered read that would let a sent row wait 30 s in a real hang instead of the 2 s question, so such a group is probed.

## 2 Change

- [x] 2.1 A short read given up before `Served`: the first time PowerPoint is Busy (short reads rest for `ReprobeIntervalMs`, commands run, no state change, no notice); the second time in a row it is "not responding" as now.
- [x] 2.2 "In a row" ends when PowerPoint answers: a group that completes without being given up. (Round 2: an answer of the window alone does not end it.)
- [x] 2.3 What 1.2 names is cleared when PowerPoint answers again, by the clean-up that is there (`Recover`); nothing is released or closed while it is not known that PowerPoint serves calls.
- [x] 2.4 Unchanged, each by a test: a read stopped after `Served` (a136); a command or a heavy group given up while Busy is "not responding" at once; the skip and the asking again while "not responding"; the limits' values.
- [x] 2.6 Dropped (manager, 2026-12-28, after the round 2 measurement; not in the branch): a command after an unanswered read does not ask the window first. With it, steps sent while PowerPoint was late 1.0-1.5 s were refused (3 of 10 shown; 10 of 10 without). Known price: in a real hang a step sent before the notice holds the window 5.0 s once (base 0.02 s).
- [x] 2.5 The class remarks of `PowerPointGate`, and the sentences of a136's proposal and spec that state the old rule, say what a139 changed.

## 3 Checks

- [x] 3.1 Unit tests of the gate only (`--filter "...&Category!=RealChurchFiles&Category!=Slow"`); say that the whole suite was not run. New tests for 2.1-2.4 with the tests' clock (`Now`, `Ask`, `ForgetTimes`); see each fail without the change. No test may start PowerPoint.
- [x] 3.2 Harness, two screens: the measurement of a136's join again (PowerPoint suspended for 200, 400, 700 and 1000 ms, a deck sent 0.5 s after it goes on, 3 times each): base against the change, shown or not, notice or not. A PowerPoint suspended for 10 s: when the notice comes (base against the change), and that the app works again when it goes on.
- [x] 3.3 Reruns against the base, line by line: `A134_CASE` step=1, step=2, still=1, restart=300, lose=1, and the phases `showkeys`, `onair`, `editeddeck`, `liveview`.
- [x] 3.4 Builds of Axicultuss, Axicultus and Axicultuss.Tests in Debug and Release, 0 errors.
- [x] 3.5 Independent review (the manager starts it). Review 1 (narrow, ccb44745..d7683cd5): MERGE.

## State

**Round 2 (below) replaces what round 1 says about the window's answer.**

Round 1 done; 3.5 (review) is open. Product change: `OfficeLib\PowerPointGate.cs` only. The read itself did not have to change.

Measured (Release, two screens; PowerPoint suspended, a deck sent 0.5 s after it went on; not shown, of 3):

| Stand-still | 200 ms | 400 ms | 700 ms | 1000 ms |
|---|---|---|---|---|
| base | 0 | 1 | 2 | 3 |
| a139 | 0 | 0 | 0 | 0 (no notice in any of the 12) |

A stand-still of 10 s: told after 418-848 ms on the base (7), after 2762-3190 ms with a139 (6, nothing sent meanwhile). A deck sent while the first read is Busy: the window is held 3.3 s and the row refused (base 1.2 s). A step then: held 5.0 s and refused (base 0.02 s). Afterwards the next deck is shown and stepped on.

Reruns, PASS/FAIL as on the base: step=1 27/0, step=2 27/0, still 4/0, restart 6/0, lose 6/0, showkeys 13/0, onair 5/0, editeddeck 41/0, liveview 99/0. The limits of step=2 were raised for the new rule (1.5 to 4.5 s, 3.5 to 6.5 s). Unit tests: `PowerPointGateBusyTests` 23, with three neighbour classes 73 passed; the whole suite was not run.

**Known behaviours.**
- A row sent within 1 s of the last answer, before any read went unanswered, is not probed and can hold the window for 30 s in a real hang (still=1): as on the base.

**Round 2.** Only a group that completes ends the row, not an answer of the window. The mark is also set with each "not responding", whatever set it, so after "answers again" by the window alone the next unanswered read tells at once.

Measured (Release):
- The window answers but no call is served (step=2): a step 2.3 s after the notice returns after 16 ms in 7 of 7 rounds (round 1: 5.0-5.1 s in 14 of 14; base 16-17 ms). The notice comes after 2996-3267 ms, 4754 ms when the read rested before.
- Late once, 200/400/700/1000 ms, a deck 0.5 s later: 12 of 12 shown, no notice. A stand-still of 10 s: told after 2954-3299 ms; a deck sent while Busy holds the window 3.2-3.3 s; a step while Busy still 5.0 s (that is 2.6). Afterwards the next deck is shown and stepped on, 7 of 7.
- Reruns as on the base: step=1 27/0, step=2 27/0, still 4/0, restart 6/0, lose 6/0, showkeys 13/0, onair 5/0. step=2's limits stay as in round 1. Unit tests: the gate's 26, with three neighbour classes 76 passed.

**2.6 is dropped (see the task list).** It does what was wanted in a real hang (a step while Busy holds the window 335-343 ms instead of 5.0 s), but a PowerPoint that is late cannot be told from one that hangs in 300 ms. A step sent while PowerPoint stood still for 1.0 or 1.5 s, just after the first unanswered read: 7 of 10 refused with the notice, against 0 of 10 in round 1 and now, and 10 of 10 on the base. After such a refusal rows are refused for up to 2 s too. Decks sent at that moment: 10 of 10 shown with and without it, 0 of 10 on the base. The specification's scenario "a step while Busy in a PowerPoint that stands still" (0.5 s) is therefore not met by the branch.
