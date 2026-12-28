# a139 tasks

Base: branch `fix/a136-slide-step-keeps-video-and-transition`, head 69d726a0 (it holds a135 7ec8774a). App: Axicultuss (WinForms). Nothing in `Axicultus\` or `Axicultus.Mcp\` changes; the gate's constants keep their values.

Known: `D:\claude-work\easislides\a136\report.txt`, "JOIN 2", part "P-3: NARROWED, NOT CLOSED" (what was measured, how PowerPoint was suspended, probe `a136\join2\A136JoinProbe.cs`); `D:\claude-work\easislides\a135\review.txt`, "REVIEW 6", P-3 (the 982 ms reading).

## 1 Before the change

- [ ] 1.1 Every way a short read (a light group with a cap) ends: completed, stopped by `Served` as too slow, given up after `Served`, given up before `Served`. Say for each what the gate's state and times are now. Name every reader of `Busy` and of `NotResponding`.
- [ ] 1.2 What a read given up before `Served` leaves behind (the cancelled call, proxies kept unreleased, presentations left open) and who clears it today.

## 2 Change

- [ ] 2.1 A short read given up before `Served`: the first time PowerPoint is Busy (short reads rest for `ReprobeIntervalMs`, commands run, no state change, no notice); the second time in a row it is "not responding" as now.
- [ ] 2.2 "In a row" ends when PowerPoint answers: a group that completes without being given up, or a probe that answers.
- [ ] 2.3 What 1.2 names is cleared when PowerPoint answers again, by the clean-up that is there (`Recover`); nothing is released or closed while it is not known that PowerPoint serves calls.
- [ ] 2.4 Unchanged, each by a test: a read stopped after `Served` (a136); a command or a heavy group given up while Busy is "not responding" at once; the skip and the asking again while "not responding"; the limits' values.
- [ ] 2.5 The class remarks of `PowerPointGate`, and the sentences of a136's proposal and spec that state the old rule, say what a139 changed.

## 3 Checks

- [ ] 3.1 Unit tests of the gate only (`--filter "...&Category!=RealChurchFiles&Category!=Slow"`); say that the whole suite was not run. New tests for 2.1-2.4 with the tests' clock (`Now`, `Ask`, `ForgetTimes`); see each fail without the change. No test may start PowerPoint.
- [ ] 3.2 Harness, two screens: the measurement of a136's join again (PowerPoint suspended for 200, 400, 700 and 1000 ms, a deck sent 0.5 s after it goes on, 3 times each): base against the change, shown or not, notice or not. A PowerPoint suspended for 10 s: when the notice comes (base against the change), and that the app works again when it goes on.
- [ ] 3.3 Reruns against the base, line by line: `A134_CASE` step=1, step=2, still=1, restart=300, lose=1, and the phases `showkeys`, `onair`, `editeddeck`, `liveview`.
- [ ] 3.4 Builds of Axicultuss, Axicultus and Axicultuss.Tests in Debug and Release, 0 errors.
- [ ] 3.5 Independent review (the manager starts it).

## State

Nothing done yet.
