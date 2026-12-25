# a130 tasks

- [ ] 1.1 Measure first, in the full app on the isolated copy (WPF harness, the audience's screen), with the display panel on and off: go live on a row of each kind (video, sound file, camera, song, Bible passage, text file, notice, info screen, Word, PowerPoint) and say whether a title or file name stands in the middle of the audience's screen, when and for how long (before play, while playing, paused, after stop). Say where the title comes from and what the display panel is meant to show. Read what Axicultuss shows for the same steps. Report the facts before the fix.
- [ ] 1.2 A live media row (video, sound file, camera) gives the audience's screen no title and no file name. Tests seen failing first.
- [ ] 1.3 The operator's views show the row's title as before.
- [ ] 1.4 Other kinds that show a title or file name in the middle of the audience's screen: reported, not changed (the user decides).
- [ ] 2.1 Whole Axicultus.Tests suite; Debug and Release 0 errors.
- [ ] 2.2 WPF harness on an isolated copy (lock held): a phase `a130` that reads the audience's screen for the scenarios of the spec; `a129` and `liveview` compared with the base's lines.
- [ ] 2.3 Try by hand on the real second screen: display panel on, an mp3 row and a video row live.

## State (2026-12-26)
Branch `fix/a130-no-media-title-on-the-output`, from `fix/a129-go-live-on-a-deck-shows-its-slide` (37713538).

- Decided by the user (2026-12-26): a media row's title in the middle of the audience's screen is not wanted; it is removed in this change.
- Nothing is built yet.
