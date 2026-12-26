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

State (2026-12-25): 3.1-3.5 done, not installed. The picture branch and the a120 PowerPoint fix are merged into `feat/a122-mcp-more-services`. Two reviews of 3.1, 3.2 and 3.4 are done and their findings are fixed; the fixes of the second are not reviewed again. 3.3 and 3.5 are not reviewed.
- A photo cell's words after `사진)` are the caption, as written. A picture deck has a black background and a margin around each picture.
- `picture_deck_create` works while a show is on air, as `service_file_add` does for a file up to 64 MB. It does not use PowerPoint.
- Not tried in the two apps: a row with a deck this tool made. No recipe was rehearsed with a real manuscript that has a photo cell.

## WP5 large files (user, 2026-12-25: "lift this limit too")
- [x] 5a.1 `pptx_read`, `pptx_edit`, `pptx_pictures`, `pptx_render`, `picture_deck_create`, `backups` and `backup_restore` work on a deck as a file, never whole in memory; no 64 MB refusal for a deck.
- [x] 5a.2 Limits that stay: 64 MB for one inflated part, HWP section or picture; 2 GB for a deck that is edited or drawn; 2 minutes for PowerPoint.
- [x] 5a.3 Free space is checked before the work, per drive, with 500 MB to spare.
- [x] 5a.4 A backup that fails half way leaves no copy; running out of memory is answered as such; nothing is changed.
- [x] 5a.5 Slow tests with decks of 70 and 310 MB (`--filter "Category!=Slow"` leaves them out).
- [x] 5a.6 Adversarial review of WP5; its findings fixed (2026-12-25). Second review of the fixes: two MEDIUM and five LOW, fixed; Third review: one wrong delete (a change that keeps length and times) and LOW ones, fixed; those fixes are not reviewed again.
- [x] 5a.7 A temp file a killed server left beside a deck is removed by the next `pptx_edit` in that folder when its record in `Admin\Mcp\temp` has its path, length, both times and SHA-256 exactly; anything else stays and is named.

State (2026-12-25): 5a.1-5a.7 done, not installed. Measured with made-up decks: an edit of 300 MB takes about 5 s and 0.4 GB (before 4 s and 2.4 GB), of 1.5 GB about 21 s and 1.6 GB. PowerPoint drew a 300 MB deck in 3 to 7 s and fitted a box again in 7 to 10 s. Not tried: a real deck, and PowerPoint with a deck over 300 MB.

Tests that open a file of the church carry `[Trait("Category", "RealChurchFiles")]`; they and the slow ones are left out with `--filter "Category!=RealChurchFiles&Category!=Slow"` (said in `TestSupport.cs`).

## WP4 new design for special services
- [x] 4.1 `design_draft` (draft folder, before/after pictures, report of what may be lost) and `design_apply` (old deck kept beside, backup, refused when the deck changed).
- [x] 4.2 Recipe key `redesignFiles`; a file name with `설교` is always refused; equal words before and after.
- [x] 4.3 Recipe text for special services: one sample slide first, then every deck, then approval.
- [ ] 4.4 Adversarial review of WP4 (two rounds, both fixed), then one review of the whole change (fixed). Then a third review (narrow, FIX FIRST) and its fixes (4.6), a fourth (FIX FIRST, a closed list) and its fixes (4.7). A fifth (narrow, FIX FIRST, bullets and numbers only) and its fixes (4.8, 4.9). A sixth (narrow): MERGE, words only (4.10). Open: merging it, and when the tools are switched on.
- [x] 4.5 Second review: blocks of `mc:AlternateContent`, `mc:Ignorable` and unknown elements stay as the deck has them; one reading of fields for boxes, SmartArts and charts; rings of parts and endless nesting refused in words; more ways of not being seen told.
- [x] 4.6 Third review: one invariant in place of a check for each form.
  - Contract: a word or field that differs, or a word whose visibility class changes, is refused; what can cover or replace words in the picture is told, never proven; the drawn pictures are the proof, and the operator approves them.
  - S1 class of every word from its real ancestors (hidden, wrappers), compared per part, never by name. S2 a block keeps its place. S3 unknown elements the same both ways and counted, also in SmartArts. S4 of a chart only listed look may change. S5 filled things over words and changed pictures told. S6 20,000 parts, 256 steps. S7 each part read once, 60 seconds. S8 two extensions of one uri refused; a drawing that ran out of time says so. S9 the refusal of a transition says how to go on. S10 the two live mutants and the disturbed test.
- [x] 4.7 Fourth review: what decides from outside which words are drawn stays as the deck has it.
  - A1 of a SmartArt only listed look may change; its layout and points stay. A2 a table cell under a merge is a class of its own, by the spans (measured: PowerPoint does not read `hMerge`/`vMerge`). A3 a bullet of letters or digits is a word everywhere; a chart's own drawing and all it leads to stays. B1 runs joined in one go, 100,000 runs a part, 5,000,000 letters a deck. B2 no work after the refusal. B3 part names compared unescaped. N1 one line for every chart and SmartArt whose look changed.
  - Decided after it (2026-12-26): a bullet of Wingdings, Wingdings 2, Wingdings 3 or Webdings is a sign: its change is told, not refused, but in a chart or SmartArt. By the name of the font alone (measured), inherited as PowerPoint does; a font that is not certain is a text font. The font alone changed so that a letter comes or goes is refused. A letter or digit in Symbol stays a word (measured: PowerPoint shows Greek letters and digits).
- [x] 4.8 Fifth review: a bullet or number that PowerPoint draws is shown like a word, so the code decides it as PowerPoint was measured to, or the draft is refused.
  - R1 every paragraph counts: in a text with an automatic number any other bullet or level is refused, on an empty line too; without a number the bullet of a really empty paragraph is told, and one with a line break, a blank or a field draws its bullet.
  - R2 the sources, each alone at a level of its own (measured, character and font alike): a table cell takes its list style and otherStyle; a text box, a shape and one in a group their own and the default text style; a placeholder its own, then, when the layout has one of the same number (the type is not looked at, the first counts), the layout's, the master's and the text style by the LAYOUT's type (titleStyle; dt, ftr, sldNum the default; every other bodyStyle), and without one only the text style by its own type; a chart and a SmartArt only their own. The object defaults of the theme are used by none, and the notes cannot be drawn: a difference of bullets there is refused.
  - R3 a font is a symbol font only by this way. R4 a table of the characters that show a number or letter, from sheets of the five fonts; Symbol by a list of pure signs. R5 every told bullet names its code.
- [x] 4.9 After it: a field is compared by its element (kind, place), with or without `a:t`. Measured in boxes, groups, tables, placeholders, the layout and the master, with no `a:t`, an empty one and one with letters:
  - `slidenum`: always the number. `datetime`, `datetime1` to `datetime13`, `datetimeFigureOut`: the date, but the third Korean `datetime2` of a paragraph was drawn twice with the letters of the file (or as nothing). `datetime0`, `14`, `22`: the number after the word. `footer`, `header`, `slidecount`, an unknown or missing type, `SLIDENUM`: the letters, nothing without.
  - So only the letters of a slide number are left out of the comparison. How a date is written comes from the field's own `lang`; nothing is inherited, and `altLang` changes nothing.
  - New refusals: another `lang` on a date field (also one PowerPoint adds at its first save), a field without letters put in, taken out or moved. New in what is taken: other letters in a slide number.
  - The letters of a date are compared, so a draft saved in PowerPoint on another day than the deck is refused: PowerPoint writes them anew (older than 4.9). The tool note says to leave the `lang` and not to save the draft in PowerPoint.
- [x] 4.10 Sixth review: MERGE with words added to the tool note (what is not found in bullets and numbers, how to leave a date alone, the refusals that stood only here) and to the refusal of a text in the layout or master.

State (2026-12-25, branch `feat/a122-mcp-redesign`): 4.1-4.5 written, not installed.
- The rule for blocks is an allow-list: what PowerPoint works out before it shows a word is not judged but kept. A transition of newer PowerPoint and a zoom are such blocks, so a new design cannot change, move or remove them (the refusal says to change a transition in PowerPoint). Whether "removed whole, its words told" is needed is not decided.
- PowerPoint adds `a16:colId` and `a16:rowId` to a table the first time it saves a deck another program made. The server's reader does not know these two, and leaves them out of the comparison (decided 2026-12-25) in the very form PowerPoint writes: measured name, namespace, `uri` and parent, alone in its `a:ext`, one attribute `val` with a whole number. Anything more in it is an unknown element as before. Measured with made-up decks on one PowerPoint version; a chart's `c16:uniqueId` is left out in the same way (series, point, label).
- A chart another program made is written anew by PowerPoint at its first save (axis marks, label settings, `date1904`, `lang` and more; measured), so a draft saved by PowerPoint is refused when the deck never was. The refusal says to save the deck in PowerPoint first. A chart PowerPoint saved before stays the same at every later save.
- Refused now and only told before: text of the layout or master taken away or hidden; a hidden shape with words shown, and the other way round. Still told: a slide that shows its layout's shapes no more (`showMasterSp`), a hidden slide.
- New refusals of ordinary work since 4.7 (not widened, to be decided by whoever meets them): the hollow round bullet of PowerPoint's gallery is the letter `o` in Courier New, so it is refused in place of `•` (its Wingdings bullets are taken and told); a SmartArt's points cannot be moved, resized or get another alternative text; bullets in a chart or SmartArt stay; the shapes drawn inside a chart stay, their colours too.
- A SmartArt of another program is taken after PowerPoint's first save in the measured form only. One from an older Office, or without a stored drawing, may be refused then (its attributes and its drawing are written anew); the refusal says to save the deck in PowerPoint first.
- The colour of one bar or slice (`c:dPt`) and the marker's shape are not on the list of the look, so they are refused.
- New refusals of ordinary work since 4.8: a draft that clears the format of empty lines in a numbered list, writes the paragraph properties of one anew, or gives any line of it another bullet, number form, start or level; a number put in or taken away; a number in a circle (Wingdings U+F080 to U+F095, Wingdings 2 U+F069 to U+F07E), an and-sign and a few framed letters in place of a dot; a character that is on no sheet of a symbol font (`■` or `✓` with the font Wingdings); a Symbol character that is no pure sign (`±`, `©`); an enclosed letter or a private-use character in a text font; another font for the bullets of a chart; other bullets in the theme's object defaults, or in the notes master or the default text style when a slide has words in its notes.
- Known, not fixed: the faces of a clock in Wingdings (U+F0B7 to U+F0C2) and Wingdings 2 count as signs, a look (decided 2026-12-26). A placeholder of type `hdr` on a slide is not measured: PowerPoint hung on it.
- Known, not told (sixth review): an automatic bullet or number that is see-through (`buClr` with alpha 0) or very small (`buSzPct`): "see-through" and "too small" are told of words only. And a bullet or number that follows the font of its text (`buFontTx`) when that text starts with a blank in a sign font: PowerPoint draws it as signs; only a font that is new to the deck is named, so nothing is told when the deck has it already.
- Known, not fixed (`PowerPointHost`, older code): in one run a test limit of 0.5 s made the server end PowerPoint while it was starting; the next ten calls, about four minutes, got no PowerPoint. The cause is not proven. The real limit is 2 minutes.
- Sermon names known not to be recognised: `sermon`, single letters, a letter right before or after a spaced `설 교`. They need the operator's own entry in `redesignFiles`.
- The agent makes the redesigned pptx outside the server; `design_draft` compares, draws and keeps it in the job's backup folder, `design_apply` puts the last draft of that deck in its place. The first plan (operations for places, fonts and colours in the server) is not built.
- Changed or missing sound and video are reported, not refused as the first plan said.
- `redesignFiles` is empty in `04.성탄예배.json` and absent in `04.송구영신.json`: full paths are the PC's own. Which decks get a new design is still the operator's to say; the recipe lists four candidates.
- The first code was written before its tests. The first review (2026-12-25) found words the audience reads that could change unseen, and guards no test held; its fixes were written against failing tests (92 red on f6f96a9b). The second review (2026-12-25) found six more forms of the same fault; its fixes were written against failing tests too (101 red, and two that ended the test host).
- `Install.ps1` and `Test-Installer.ps1` were changed for the new key; the installer test was not run.

## Closing
Texts (after the re-review of the whole change, 2026-12-25): a text file that is neither sound UTF-8 nor sound cp949, or UTF-16 with half a letter pair or an odd last byte, is read with U+FFFD at each damaged place, told, and never written. Such a file is shown in the reading with fewer damaged places, UTF-8 for as many; more Hangul letters than damaged places in the UTF-8 reading say UTF-8 without that comparison. Known limit: a damaged UTF-8 text whose bytes happen to be valid cp949, with no more Hangul letters than damaged places, cannot be told from a real cp949 text (3 of 184 one-byte damages of eight very short texts); it is read as cp949 and nothing is told.

- [x] 5.1 Whole Mcp suite, installer test, a rehearsal on the isolated copy. Cut by the user on 2026-12-26 to the tests of the changed part: the whole suite, `Test-Installer.ps1` and the rehearsal were not run after the merge with main and the switch.
- [ ] 5.2 Setup exes and installation of the server: only on the user's word (Claude closed).

State (2026-12-26, branch `feat/a122-design-tools-off`): a122 goes into main with the design tools off, by the user's decision of 2026-12-26.
- The key is `designTools` in `Admin\Mcp\service-prep.json`. Only JSON `true` turns `design_draft` and `design_apply` on. No file, no key, any other value and a file that cannot be read mean off. The server reads it once, at its start.
- Off: the two tools are not registered. All other tools stay, and `backup_restore` still knows the decks `design_apply` once kept.
- Task 4.4 (the review of the design tools) stays open in the branch `feat/a122-mcp-redesign`. The key stays off until that review says MERGE.
- `Install.ps1` is unchanged: it never rewrites a settings file that is there, and a missing key is off. `Build-Installer.ps1` stops when this PC's own `service-prep.json`, which goes to new PCs, has `designTools` with anything but `false`.
- Run on this branch: `DesignToolsSettingTests`, `ServerProcessTests`, `RecipeFilesTests`, `AppSettingsTests`, `ArgumentTests`, `WpfAppTests`.
