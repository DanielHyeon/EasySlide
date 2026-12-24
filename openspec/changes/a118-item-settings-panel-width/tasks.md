# a118 tasks

- [x] 1.1 Both apps: the pure width rule `Shown(wanted, least, room)` with the same table of cases in both test projects, seen failing first.
- [x] 2.1 Axicultus (WPF): the Thumb in `ItemSettingsPanelHost`, drag, double click, the saved setting `general.mainItemSettingsPanelWidth` (six places), the tooltip in ko and en.
- [x] 2.2 Axicultus: `GrowForOpenPanel`, `FitMinWidthToItemSettingsPanel` and `panelAtStart` use the least width; the clamp reads only the live side's width; the peek uses the clamped width with no grip.
- [x] 2.3 Axicultuss (WinForms): the Splitter (or a hand-made grip if the Splitter picks the wrong target beside the rail), applied on release, double click, the saved setting `ItemSettingsPanelWidth` in DIP, the tooltip in ko and en.
- [x] 2.4 Axicultuss: `LiveViewSideWidth` returns the least width plus the grip; refit on `splitContainerMain.Panel2.Resize`; grip hidden when folded and in the peek; `MinimumSize` does not rise after a wide drag.
- [x] 3.1 Tests: existing suites green (`MainWindowCollapsedTests`, `LegacySettingsMapTests`, `ModernHeaderLayoutTests`, `LiveViewTests`), new tests for 2.2 and 2.4.
- [x] 3.2 Both harnesses reset the saved width at the start. Phases a086 (WPF also a086b), gallery, liveview, captiontab; a086 once more with a wide saved width. Open the pictures. Real data unchanged.
- [x] 3.3 Debug and Release 0 errors in both apps; independent review of each app's change; one review of the net change.
- [ ] 3.4 The operator's four answers are in (width only, one width for the three tabs, not narrower than now, saved); change the documents if an answer differs.

## State (2026-12-25)
Branch `feat/a118-item-settings-panel-width` joins the two per-app branches (head of the code: 1d9362a4). Each app had an adversarial review with fix rounds; the review of the net change said FIX FIRST for one MEDIUM (Esc in a drag of the edge ended the show), the review of that fix said MERGE (no HIGH, no MEDIUM, two LOW: one fixed, one written in design.md). Texts in `D:\claude-work\easislides\a118\`.
- Suites on the joined branch: Axicultus.Tests 6009 passed / 0 failed / 24 skipped, Axicultuss.Tests 1097 / 0 / 2. Both apps Debug and Release: 0 errors.
- WPF harness on the joined branch: `a118,a086,a086b` 0 FAIL; `a086,a086b -PanelWidth 700` 0 FAIL. Before the Esc fix (2ebb5fd0): gallery 0 FAIL, liveview 9 FAIL (main 10, the same lines), captiontab 10 FAIL (the same 10 as main).
- WinForms harness: on the joined branch `liveview,gallery` 136 PASS, 1 FAIL (`a079 kinds`, the same on main); at 6cc3ca00 `a086` 34 PASS / 0 FAIL, `a086wide` 35 PASS / 0 FAIL; before the Esc fix captiontab 5 FAIL (the same 5 as main). Real data unchanged in every run.
- 3.4 is open: the operator has not answered the four questions. Built with the recommended answers.
- Nobody has dragged the edge with a real mouse or pressed a real Esc yet: the tests and the harnesses send made events. List for a try by hand: net-review2.txt, last section.
- The older splitters with the same Esc fault are change a119.
