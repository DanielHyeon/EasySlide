# a122 tasks

## WP1 other services and media rows (needed before 31 December)
- [x] 1.1 General recipe `일반예배.md`; `recipe_get` returns it with `general: true` for a list with no recipe of its own; saving stays refused without the list's own `.json`.
- [x] 1.2 `service_lists` reports `recipe: "own" | "general"` per list.
- [x] 1.3 Recipes in the repo: `04.송구영신` and a year-independent `04.성탄예배` (no people's names; `editableFiles: []`).
- [x] 1.4 `service_list_save`: row kind `media` with optional volume, repeat, mute; file checks; picture refused with the hint. The saved row is read back by the readers of both apps in tests.
- [x] 1.5 Fixed-set tests, `Test-Installer.ps1`, `New-RehearsalCopy.ps1`, `docs\MCP_연결_방법.md` follow the new recipes and row kind.
- [x] 1.6 Adversarial review of WP1; its findings fixed (2026-12-25). The WPF reader itself is change a123.

State (2026-12-25, branch `feat/a122-mcp-more-services`): 1.1-1.6 done, not installed.
- `service_list_get` also names, per text row, the other lists that hold the same file (`alsoIn`).
- `Axicultus.Mcp.Tests\MediaRows.json` is the list the server must save. The tests of both apps hold it against their own writer and reader, so there is no project reference from an app's tests to the server.
- Repeat and mute share one field (54) with widescreen. A row with any option of its own takes none of the list's in Axicultus, so the server writes the list's volume, balance, flags and output monitor (52, 53, 54, 56) into such a row with the given values over them. The row then keeps the list's settings of that day.
- `service_list_get` gives a media row's `volume`, `repeat` and `mute`, and `otherMedia`; `notCompared` names lists it could not read.
- `04.송구영신` was drafted from the row structure of the list only. It was corrected after a rehearsal with last year's data (2026-12-25). Its bulletin word is not checked. `Test-Installer.ps1` was only parsed; `New-RehearsalCopy.ps1` was run on made-up folders only.

## WP2 files into the service folder
- [x] 2.1 Recipe key `serviceFolder` (per PC; left out of the Setup comparison); tool `service_file_add` (new file only, inside the folder, local paths, approval, job).
- [x] 2.2 A file added this way may be edited without an `editableFiles` entry, in the same job only (user's decision 2026-12-25).
- [x] 2.4 `service_file_add` copies a file of any size (user, 2026-12-25): block by block, free space checked first, a source that changes is refused.
- [x] 2.3 Adversarial review of WP2; its findings fixed (2026-12-25).
- [x] 2.5 The first folder of the target is this year or next year; the same-job permission ends after 30 days (user, 2026-12-25).

State (2026-12-25): 2.1-2.5 done, not installed. The fixes of 2.3 and 2.5 were not reviewed again. `serviceFolder` is the service's own folder, set once; each year is a sub-folder (user, 2026-12-25). `Test-Installer.ps1 -SkipExe` was run by the reviewer: 117 PASS and 1 FAIL, because it needs a PC on which no `Axicultus.Mcp` process runs. A restore skips and names an added file the job may not change now; the job a restore makes follows the same rule.

## WP3 pictures
- [x] 3.1 `pptx_read`: slide size, pictures (`shapeId`, name, box), boxes of text shapes.
- [x] 3.2 `pptx_edit`: `insert_picture`, `replace_picture`, `move_picture`, `remove_picture`, `picture_slide`; JPEG and PNG only; rotation; large photos made smaller; the after-edit check covers pictures.
- [x] 3.3 `picture_deck_create`: pictures as a new 16:9 deck in the service folder, one slide each, by the rules of `service_file_add`; made without PowerPoint; opens in PowerPoint without a question (test).
- [x] 3.4 A deck with an inserted picture opens and renders in PowerPoint (test with PowerPoint).
- [x] 3.5 Recipes: a `사진)` cell of the manuscript becomes a `picture_slide`; the operator names the photo file; ask when there is none; what a refused photo means.
- [ ] 3.6 Adversarial review of WP3.

State (2026-12-25): 3.1-3.5 done, not installed. The picture branch and the a120 PowerPoint fix are merged into `feat/a122-mcp-more-services`. The first review of 3.1, 3.2 and 3.4 is done and its findings are fixed; the second review of those fixes runs. 3.3 and 3.5 are not reviewed.
- A photo cell's words after `사진)` are the caption, as written. A picture deck has a black background and a margin around each picture.
- `picture_deck_create` works while a show is on air, as `service_file_add` does for a file up to 64 MB. It does not use PowerPoint.
- Not tried in the two apps: a row with a deck this tool made. No recipe was rehearsed with a real manuscript that has a photo cell.

## WP4 new design for special services
- [x] 4.1 `design_draft` (draft folder, before/after pictures, report of what may be lost) and `design_apply` (old deck kept beside, backup, refused when the deck changed).
- [x] 4.2 Recipe key `redesignFiles`; a file name with `설교` is always refused; equal words before and after.
- [x] 4.3 Recipe text for special services: one sample slide first, then every deck, then approval.
- [ ] 4.4 Adversarial review of WP4, then one review of the whole change.

State (2026-12-25, branch `feat/a122-mcp-redesign`): 4.1-4.3 written, not reviewed, not installed.
- The agent makes the redesigned pptx outside the server; `design_draft` compares, draws and keeps it in the job's backup folder, `design_apply` puts the last draft of that deck in its place. The first plan (operations for places, fonts and colours in the server) is not built.
- Changed or missing sound and video are reported, not refused as the first plan said.
- `redesignFiles` is empty in `04.성탄예배.json` and absent in `04.송구영신.json`: full paths are the PC's own. Which decks get a new design is still the operator's to say; the recipe lists four candidates.
- The first code was written before its tests. The first review (2026-12-25) found words the audience reads that could change unseen, and guards no test held; its fixes were written against failing tests (92 red on f6f96a9b). A second review is open (4.4).
- `Install.ps1` and `Test-Installer.ps1` were changed for the new key; the installer test was not run.

## Closing
- [ ] 5.1 Whole Mcp suite, installer test, a rehearsal on the isolated copy.
- [ ] 5.2 Setup exes and installation of the server: only on the user's word (Claude closed).
