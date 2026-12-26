# a131 tasks

- [ ] 1.1 Find first: by which path the title of a song without words reaches the middle of the audience's screen (panel on), and how this meets a120's rule (`RowWithoutWords_ShowsItsTitleOnlyWhenItIsNoFiles`: a row without words shows its title only when it is no file). Say which row kinds reach the remaining title arm of `OutputRenderer.GetDisplayText` after a129 and a130. Report the facts before the fix.
- [ ] 1.2 A live song without words gives the middle of the audience's screen no title. Tests seen failing first.
- [ ] 1.3 Not changed, with a test for each that holds before and after: a song with words; a Bible row and a typed text row without words (title in the place of the words); "Show next item"; the reference alert button; "Show title on panel" and "Show title heading"; the operator's views.
- [ ] 2.1 Only the tests of the changed part (the user's order of 2026-12-26); Debug and Release 0 errors. The whole suite is run once right before a Setup exe.
- [ ] 2.2 WPF harness on an isolated copy (lock held): the audience's screen for a live song without words, panel on and off; phase `a130` compared with its lines on the base.
- [ ] 2.3 Try by hand on the real second screen: display panel on, a song without words live.

## State (2026-12-26)
Branch `fix/a131-no-song-title-without-words`, from `fix/a130-no-media-title-on-the-output` (ef3ddfbd).

- Decided by the user (2026-12-26): the title of a song without words is removed from the middle of the audience's screen. A Bible row or typed text row without words stays as it is. "Show next item" (default off) and the reference alert button stay as they are.
