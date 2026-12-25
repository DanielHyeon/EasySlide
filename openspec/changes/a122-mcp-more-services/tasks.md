# a122 tasks

## WP1 other services and media rows (needed before 31 December)
- [x] 1.1 General recipe `일반예배.md`; `recipe_get` returns it with `general: true` for a list with no recipe of its own; saving stays refused without the list's own `.json`.
- [x] 1.2 `service_lists` reports `recipe: "own" | "general"` per list.
- [x] 1.3 Recipes in the repo: `04.송구영신` and a year-independent `04.성탄예배` (no people's names; `editableFiles: []`).
- [x] 1.4 `service_list_save`: row kind `media` with optional volume, repeat, mute; file checks; picture refused with the hint. The saved row is read back by the readers of both apps in tests.
- [x] 1.5 Fixed-set tests, `Test-Installer.ps1`, `New-RehearsalCopy.ps1`, `docs\MCP_연결_방법.md` follow the new recipes and row kind.
- [ ] 1.6 Adversarial review of WP1.

State (2026-12-25, branch `feat/a122-mcp-more-services`): 1.1-1.5 done, not reviewed, not installed.
- `service_list_get` also names, per text row, the other lists that hold the same file (`alsoIn`).
- `Axicultus.Mcp.Tests\MediaRows.json` is the list the server must save. The tests of both apps hold it against their own writer and reader, so there is no project reference from an app's tests to the server.
- Repeat and mute share one field (54) with widescreen. That field replaces the list's own, so the server takes the flags it was not given from the list's header.
- `04.송구영신` was drafted from the row structure of the list only. Its bulletin word and its text files' content are not checked. `New-RehearsalCopy.ps1` and `Test-Installer.ps1` were only parsed, not run.

## WP2 files into the service folder
- [x] 2.1 Recipe key `serviceFolder` (per PC; left out of the Setup comparison); tool `service_file_add` (new file only, inside the folder, local paths, approval, job).
- [x] 2.2 A file added this way may be edited without an `editableFiles` entry, in the same job only (user's decision 2026-12-25).
- [ ] 2.3 Adversarial review of WP2.

State (2026-12-25): 2.1 and 2.2 done, not reviewed, not installed. `serviceFolder` is the service's own folder, set once; each year is a sub-folder (user, 2026-12-25). `Test-Installer.ps1` was not run (it also writes a test key into the registry); the changed comparison was run alone.

## WP3 pictures
- [ ] 3.1 `pptx_read`: slide size, pictures (`shapeId`, name, box), boxes of text shapes.
- [ ] 3.2 `pptx_edit`: `insert_picture`, `replace_picture`, `move_picture`, `remove_picture`, `picture_slide`; JPEG and PNG only; rotation; large photos made smaller; the after-edit check covers pictures.
- [ ] 3.3 `picture_deck_create` (needs WP2's folder).
- [ ] 3.4 A deck with an inserted picture opens and renders in PowerPoint (test with PowerPoint).
- [ ] 3.5 Recipes: a `사진)` cell of the manuscript becomes a `picture_slide`; ask when no photo file matches.
- [ ] 3.6 Adversarial review of WP3.

## WP4 new design for special services
- [ ] 4.1 `design_draft` (draft folder, before/after pictures, report of what may be lost) and `design_apply` (old deck kept beside, backup, refused when the deck changed).
- [ ] 4.2 Recipe key `redesignFiles`; a file name with `설교` is always refused; equal words before and after.
- [ ] 4.3 Recipe text for special services: one sample slide first, then every deck, then approval.
- [ ] 4.4 Adversarial review of WP4, then one review of the whole change.

## Closing
- [ ] 5.1 Whole Mcp suite, installer test, a rehearsal on the isolated copy.
- [ ] 5.2 Setup exes and installation of the server: only on the user's word (Claude closed).
