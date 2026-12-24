# a117 tasks

- [x] 1.1 Both apps: `InsertIndex` and the move result as pure functions with the same tables of cases in both test projects, seen failing first.
- [x] 2.1 Axicultus (WPF): the drop line over the list, the row found by height, DragLeave, the drop at the gap, the move down like WinForms (`MoveQueueItemRelativeTo`, the locked test changed), "none" for files it cannot take, edge scrolling.
- [x] 2.2 Axicultuss (WinForms): the line instead of the yellow row (rows, end, empty list), cleared on enter, drop and leave, the drop at the gap, a picture file marks the whole row, the count after a dropped list file.
- [x] 3.1 Tests: existing suites green; `LicenceWiringTests` keeps its order or is changed with the reason written.
- [ ] 3.2 By hand or harness, on isolated copies only: a real drag from Explorer in both apps, the line at rows, the end and an empty list, Esc, edge scrolling. Real data unchanged.
- [x] 3.3 Debug and Release 0 errors in both apps; independent review of each app's change; one review of the net change.
- [ ] 3.4 The operator's answer on the place rule is in (nearest gap); change the documents if it differs.

## State (2026-12-25)
Branch `feat/a117-worship-list-drop-line` joins the two per-app branches. Each app had two adversarial reviews with fix rounds; the review of the net change said MERGE (no HIGH, no MEDIUM, four LOW; texts in `D:\claude-work\easislides\a117\`). Suites on the joined branch: Axicultus.Tests 6049 passed / 0 failed / 24 skipped, Axicultuss.Tests 1158 / 0 / 2.
- 3.2 is open: nobody has seen a real drag yet. The harnesses switch drag and drop off, so this is a try by hand on isolated copies (list in the net review, most important first: a file held still at the bottom edge for 10 s, then Esc).
- 3.4 is open: the operator has not answered. Built with the recommended rule (nearest gap). Also mine and open to the operator: 0.3 s edge scroll, a drop on a dragged row does nothing.
- Not merged into main; that, a push and a Setup exe wait for the operator's word.
