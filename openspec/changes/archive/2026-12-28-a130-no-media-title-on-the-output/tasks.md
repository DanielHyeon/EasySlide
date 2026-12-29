# a130 tasks

- [x] 1.1 Measure first, in the full app on the isolated copy (WPF harness, the audience's screen), with the display panel on and off: go live on a row of each kind (video, sound file, camera, song, Bible passage, text file, notice, info screen, Word, PowerPoint) and say whether a title or file name stands in the middle of the audience's screen, when and for how long (before play, while playing, paused, after stop). Say where the title comes from and what the display panel is meant to show. Read what Axicultuss shows for the same steps. Report the facts before the fix.
- [x] 1.2 A live media row (video, sound file, camera) gives the middle of the audience's screen no title and no file name. Tests seen failing first.
- [x] 1.3 The operator's views show the row's title as before.
- [x] 1.4 Other kinds that show a title or file name in the middle of the audience's screen: reported, not changed (the user decides).
- [ ] 2.1 Whole Axicultus.Tests suite (not run: the user's order of 2026-12-26, only the tests of the changed part); Debug and Release 0 errors (done).
- [x] 2.2 WPF harness on an isolated copy (lock held): a phase `a130` that reads the audience's screen for the scenarios of the spec; `a129` compared with the base's lines (`liveview`, `a124` and `a124ppt` not run: the same order).
- [ ] 2.3 Try by hand on the real second screen: display panel on, an mp3 row and a video row live.

## State (2026-12-26)
Branch `fix/a130-no-media-title-on-the-output`, from `fix/a129-go-live-on-a-deck-shows-its-slide` (37713538).

- Decided by the user (2026-12-26): a media row's title in the middle of the audience's screen is not wanted; it is removed in this change.
- Measured (1.1, runs a130-m1 and a130-m2 on the base code): with the display panel on, the name of a sound file or a camera row stands in the middle all the time, before it plays, playing, paused and stopped. A video's name is covered by the player (a black box before it plays, then the clip) and stands there all the time once its player is taken down by another selection. With the panel off nothing stands in the middle. With "Show title on panel" on (default off) a media row's name is in the corner too, panel on or off. A camera that plays was not measured (no made-up camera).
- Where it comes from: `OutputRenderer.GetDisplayText` gave every live item its title, and `OutputScene` writes it in the middle when the panel is on and there are no words.
- Axicultuss (by reading): never in the middle; only the small title in the panel's band at the bottom, when the panel and its "Show Title" are on (the default).
- Fix (1.2): the arm a129 made for decks holds for media kinds too. One condition in `OutputRenderer.cs`. `OutputWindow.xaml.cs`, `Axicultus/Input/MediaPlayerKeyMap.cs` and `MainViewModel.cs` are not touched.
- Operator (1.3): worship list, live bar, output panel and status line name the row as before. The stage monitor draws the output's scene, so the name is gone from its middle as well.
- Other kinds, not changed (1.4), for the user: a song without words shows its title in the middle (panel on); a Bible or typed row without words shows its title in the place of the words; "Show title on panel" and "Show title heading" (default off) write the file name of a text, info screen or Word row. By reading: "Show next item" (default off) names the next row, a media row too, and the reference alert button writes the live row's title, a media row's too.
- Tests: `MainViewModelTests.MediaTitle.cs`, 15 cases, 11 failing on the base code. 12 mutants, all killed. Run: these, `GoLiveDeck`, the rows without words, `OutputRendererTests`, `OutputRenderParityTests`, `ScreenshotRegressionTests`, `OutputWindowViewModelTests`, `OutputWindowHostTests`, `PreviewWindowHostTests`, `JoinedOutputTests`: 335 passed, 0 failed.
- Harness: `a130` 58 PASS 0 FAIL (34 FAIL lines on the base); `a129` alone 40 PASS 0 FAIL, as on the base (after `a130` in the same process one FAIL: "OUTPUT READY" stood for 238 ms while PowerPoint started for the first time, no name). Real data unchanged.
- Decided by the user (2026-12-26) for the other kinds (1.4): the title of a song without words is removed from the middle of the audience's screen, in a separate change (a131). A Bible row or typed text row without words stays as it is. "Show next item" (default off) and the reference alert button stay as they are, for media rows too.
- After the review of a129 (2026-12-26): the condition is no longer in `OutputRenderer.cs` but in `OutputWindowViewModel.ApplyGapLogo`, because with "Show title on panel" on the corner title of a media row was gone as well. The corner title is as on main again; the middle has no name with the option on or off. Harness `a130`: 90 PASS 0 FAIL, now three rounds (panel and option, no panel with the option, panel without the option). See a129's tasks, "After the review".
- Open: 2.1 (the whole suite), 2.3 (by hand).
