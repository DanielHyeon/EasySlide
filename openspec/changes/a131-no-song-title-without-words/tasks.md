# a131 tasks

- [x] 1.1 Find first: by which path the title of a song without words reaches the middle of the audience's screen (panel on), and how this meets a120's rule (`RowWithoutWords_ShowsItsTitleOnlyWhenItIsNoFiles`: a row without words shows its title only when it is no file). Say which row kinds reach the remaining title arm of `OutputRenderer.GetDisplayText` after a129 and a130. Report the facts before the fix.
- [x] 1.2 A live song without words gives the middle of the audience's screen no title. Tests seen failing first.
- [x] 1.3 Not changed, with a test for each that holds before and after: a song with words; a Bible row and a typed text row without words (title in the place of the words); "Show next item"; the reference alert button; "Show title on panel" and "Show title heading"; the operator's views.
- [ ] 2.1 Only the tests of the changed part (the user's order of 2026-12-26); Debug and Release 0 errors. The whole suite is run once right before a Setup exe.
- [x] 2.2 WPF harness on an isolated copy (lock held): the audience's screen for a live song without words, panel on and off; phase `a130` compared with its lines on the base.
- [ ] 2.3 Try by hand on the real second screen: display panel on, a song without words live.

## State (2026-12-26)
Branch `fix/a131-no-song-title-without-words`, from `fix/a130-no-media-title-on-the-output` (ef3ddfbd).

- Decided by the user (2026-12-26): the title of a song without words is removed from the middle of the audience's screen. A Bible row or typed text row without words stays as it is. "Show next item" (default off) and the reference alert button stay as they are.
- 1.1: the song's title comes by `GetDisplayText` as the panel's middle text, not in the place of the words (only text files, notices and Bible rows have that fallback). a120's rule and its tests are about text, info and Word rows; none of their expectations changes. The last title arm of `GetDisplayText` is still reached by song, Bible, Notice and "Item"/unknown rows; in the middle only a song and an "Item"/unknown row without words showed it. The latter stays as it is.
- The fix is in `OutputWindowViewModel.ApplyGapLogo` (when the middle text is seen, where a120's rule is), not in `OutputRenderer.cs`: "Show title on panel" and "Show title heading" write the same `DisplayTitle`, so the renderer must keep it.
- Goes with it: a two-language song shown in its second language alone (`Region2Only`) had its title in the middle together with its words. It has none now.
- The preview, the live pane, the next slides and the stage monitor are drawn by the same view model and show what the audience sees, as after a120 and a130. The list, the live bar and the session keep the title.
- 2.1: changed-part tests 360 passed, 0 failed (7 of the new ones failed on the base); Debug and Release 0 errors. The whole suite was NOT run; it is run once right before a Setup exe, so the box stays open.
- 2.2: phase `a130` 60 PASS, 0 FAIL. Song without words, panel on: 1423 of 1465 ms letters on the base, 0 now; panel off: 0 on both. The other rows as on the base. The phase's row between the looks was a typed one whose title stood as words; one frame of it could be read as letters (1 FAIL in a first run). It is a row of a file that is gone now.
- After the review of a129 (2026-12-26): deck and media rows use the same condition in `ApplyGapLogo` now; the song's rule is unchanged. See a129's tasks, "After the review".
- Open: 2.3 by hand on the real second screen.
