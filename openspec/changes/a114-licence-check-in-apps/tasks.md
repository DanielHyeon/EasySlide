# a114 tasks

Roles (operator, 2026-12-24): the manager splits the work, writes and checks this change, and verifies the end result. Implementers (Opus) write code and tests. Each implementer has an adversarial reviewer of its own. After them one gstack review of the whole. Trivial changes need no review.

## Phase 0. Baseline
Goal: the library is sound and the maps are complete before the programs use them.
- [x] 0.1 Maps of every send and edit path in both programs, and the shared design.
- [x] 0.2 A critic for each map and for the design; corrections taken into design.md.
- [x] 0.3 Second review of the licence library (0d20b0b5..ad3eb618); confirmed findings fixed.

## Phase 1. Shared part (one implementer, one reviewer)
Scope: Axicultus.Core, Axicultus.Win32, Axicultus.Captions and their tests. No program file.
- [x] 1.1 LicenceGate and LicenceSession, tests first.
- [x] 1.2 LicenceStore: open time counted once for two programs, by design.md section 4; the named lock.
- [x] 1.3 LicenceCheckOptions.BuiltIn (null), ProductStorage folder, HardwareRead.All.
- [x] 1.4 LicenceText with both languages; UiTextCoverageTests covers it.
- [x] 1.5 The question in CaptionSession, allowed by default.
DoD: all Licensing, Captions, CoreExtraction and UiText tests pass; each rule taken out makes a test fail.
Review: 0 high, 1 medium, 3 low, 4 test gaps; fixed, two kept as known limits (design.md, P1-3 and D1).

## Phase 2. Axicultuss (one implementer, one reviewer)
- [x] 2.1 Start hook in Program.Main, applied after the first paint.
- [x] 2.2 Sends refused at the choke points, before any flag or list is changed.
- [x] 2.3 Edits refused before the change; the parts of the format panels that change the order are off (the save of a template stays on: design.md section 3).
- [x] 2.4 Banner, licence window, menu item.
- [x] 2.5 Harness phase `licence`; the real folder in the protected list, also when it does not exist yet.
Review: 1 high (a refused drop ended a running show), fixed with the rule "a refusal is the last thing a handler does".

## Phase 3. Axicultus (one implementer, one reviewer; beside phase 2, own worktree)
- [x] 3.1 Start hook in App.OnStartup; the session in the service container, Off by default.
- [x] 3.2 Sends refused, also on the paths that pass no method of MainViewModel.
- [x] 3.3 Edits refused before the change; a source-text test keeps the list of methods complete.
- [x] 3.4 Banner, licence window, menu item, command id.
- [x] 3.5 Harness phase `licence`; the real folder in the protected list.
Review: 1 high from before this change (tests wrote into the user's Documents folder), fixed at the root with `UserFolders.Get`.

## Phase 4. Together
- [x] 4.1 Merge the branches; Debug and Release build with 0 errors; all test projects.
- [x] 4.2 Harness in both programs: `licence`, and the phases that go live, against the commit before. Real data unchanged.
- [x] 4.3 End to end with the real accounts service on this PC: register, start again, server stopped, subscription ended.
- [x] 4.4 gstack review of the whole change; confirmed findings fixed. The fix had a review of its own (1 medium, 3 low, 3 test gaps), fixed or kept as known limits.
- [x] 4.5 The manager checks every line of the spec against the code and the runs.
- [x] 4.6 Commit, push, archive (Opus). The feature branch only: the merge into main waits for the operator's word.

Results at the last commit of code (7388cca9, 2026-12-24): Axicultus.sln Debug and Release 0 errors, 1306 warnings (as before the change); Axicultus.Tests 5921 passed, 24 skipped; Axicultuss.Tests 1000 passed, 2 skipped; Axicultus.Mcp.Tests 968 passed, 14 skipped; Analyzers 20 passed; harness phase `licence` Axicultuss 118 PASS, Axicultus 171 PASS, 0 FAIL, real data unchanged. Not run: a sign-in through the licence window against a real server on a screen, and the paths through a file dialog (design.md, known gaps).
