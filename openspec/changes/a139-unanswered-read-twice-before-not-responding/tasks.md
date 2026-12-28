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
- [x] 2.2 "In a row" ends when PowerPoint answers: a group that completes without being given up, or a probe that answers.
- [x] 2.3 What 1.2 names is cleared when PowerPoint answers again, by the clean-up that is there (`Recover`); nothing is released or closed while it is not known that PowerPoint serves calls.
- [x] 2.4 Unchanged, each by a test: a read stopped after `Served` (a136); a command or a heavy group given up while Busy is "not responding" at once; the skip and the asking again while "not responding"; the limits' values.
- [x] 2.5 The class remarks of `PowerPointGate`, and the sentences of a136's proposal and spec that state the old rule, say what a139 changed.

## 3 Checks

- [ ] 3.1 Unit tests of the gate only (`--filter "...&Category!=RealChurchFiles&Category!=Slow"`); say that the whole suite was not run. New tests for 2.1-2.4 with the tests' clock (`Now`, `Ask`, `ForgetTimes`); see each fail without the change. No test may start PowerPoint.
- [ ] 3.2 Harness, two screens: the measurement of a136's join again (PowerPoint suspended for 200, 400, 700 and 1000 ms, a deck sent 0.5 s after it goes on, 3 times each): base against the change, shown or not, notice or not. A PowerPoint suspended for 10 s: when the notice comes (base against the change), and that the app works again when it goes on.
- [ ] 3.3 Reruns against the base, line by line: `A134_CASE` step=1, step=2, still=1, restart=300, lose=1, and the phases `showkeys`, `onair`, `editeddeck`, `liveview`.
- [ ] 3.4 Builds of Axicultuss, Axicultus and Axicultuss.Tests in Debug and Release, 0 errors.
- [ ] 3.5 Independent review (the manager starts it).

## State

Nothing done yet.
