# a114 tasks

Roles (operator, 2026-12-24): the manager splits the work, writes and checks this change, and verifies the end result. Implementers (Opus) write code and tests. Each implementer has an adversarial reviewer of its own. After them one gstack review of the whole. Trivial changes need no review.

## Phase 0. Baseline
Goal: the library is sound and the maps are complete before the programs use them.
- [x] 0.1 Maps of every send and edit path in both programs, and the shared design.
- [x] 0.2 A critic for each map and for the design; corrections taken into design.md.
- [ ] 0.3 Second review of the licence library (0d20b0b5..ad3eb618); confirmed findings fixed.

## Phase 1. Shared part (one implementer, one reviewer)
Scope: Axicultus.Core, Axicultus.Win32, Axicultus.Captions and their tests. No program file.
- [ ] 1.1 LicenceGate and LicenceSession, tests first.
- [ ] 1.2 LicenceStore: open time counted once for two programs, by design.md section 4; the named lock.
- [ ] 1.3 LicenceCheckOptions.BuiltIn (null), ProductStorage folder, HardwareRead.All.
- [ ] 1.4 LicenceText with both languages; UiTextCoverageTests covers it.
- [ ] 1.5 The question in CaptionSession, allowed by default.
DoD: all Licensing, Captions, CoreExtraction and UiText tests pass; each rule taken out makes a test fail.

## Phase 2. Axicultuss (one implementer, one reviewer)
- [ ] 2.1 Start hook in Program.Main, applied after the first paint.
- [ ] 2.2 Sends refused at the choke points, before any flag or list is changed.
- [ ] 2.3 Edits refused before the change; format panels off through their two owners.
- [ ] 2.4 Banner, licence window, menu item.
- [ ] 2.5 Harness phase `licence`; the real folder in the protected list, also when it does not exist yet.

## Phase 3. Axicultus (one implementer, one reviewer; beside phase 2, own worktree)
- [ ] 3.1 Start hook in App.OnStartup; the session in the service container, Off by default.
- [ ] 3.2 Sends refused, also on the paths that pass no method of MainViewModel.
- [ ] 3.3 Edits refused before the change; a source-text test keeps the list of methods complete.
- [ ] 3.4 Banner, licence window, menu item, command id.
- [ ] 3.5 Harness phase `licence`; the real folder in the protected list.

## Phase 4. Together
- [ ] 4.1 Merge the branches; Debug and Release build with 0 errors; all test projects.
- [ ] 4.2 Harness in both programs: `licence`, and the phases that go live, against the commit before. Real data unchanged.
- [ ] 4.3 End to end with the real accounts service on this PC: register, start again, server stopped, subscription ended.
- [ ] 4.4 gstack review of the whole change; confirmed findings fixed.
- [ ] 4.5 The manager checks every line of the spec against the code and the runs.
- [ ] 4.6 Commit, push, archive (Opus).
