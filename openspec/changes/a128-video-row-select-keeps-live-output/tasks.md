# a128 tasks

- [x] 1.1 Measure first, in the full app on the isolated copy (WPF harness, the audience's screen): a song on the output, nothing playing; select a video row, an mp3 row and a camera row without playing. Read the audience's screen before and after. Also: under Black, under Clear, with the output off, with the display panel on and off, with a PowerPoint item live. Say what `MainViewModel.ApplySelectedItemContentAsync` (about line 5880) loads into the output window's player and why (history: which change put it there; does a126 or the play path depend on the early load). Read what Axicultuss does for the same steps. Report the facts before the fix.
- [x] 1.2 Selecting a media row alone changes nothing on the audience's screen. Tests seen failing first.
- [x] 1.3 Playing the selected clip shows it as before; the start is not slower than before (measure against main with a126's way of measuring if its probe is usable; otherwise your own, median of 10).
- [x] 1.4 A clip that plays or is paused keeps going when another row is selected, as before. The key table of a116 is unchanged (`MediaKeys.cs` untouched).
- [x] 2.1 Whole Axicultus.Tests suite; Debug and Release 0 errors.
- [x] 2.2 WPF harness on an isolated copy (lock held): a phase `a128` that reads the audience's screen for the scenarios of the spec; `liveview` compared with main's lines.
- [ ] 2.3 One independent review of the net change. (Done once on e0b83eb0; the fixes after it are not reviewed.)
- [ ] 2.4 Try by hand on the real second screen: a song live, select a video row, look at the audience's screen; then play.

## State (2026-12-26)
Branch `fix/a128-video-row-select-keeps-live-output`, from main 019bba75.

- The fault shows in the full app on unchanged code: a selected video row turns the audience's screen black (90 % with the display panel, 100 % without), also over a PowerPoint show (73 %), after Black or Clear is taken off, with the output window open and no show, and after F11 when the next row is a video. An mp3 row and a camera row change nothing.
- Cause: `ApplySelectedItemContentAsync` loads the selected clip into the output window's player (since 7e4b8b2f, for the preview's play button), and a loaded player that has not played draws black.
- Fix: the clip is still loaded at the selection. ONE rule (`OutputWindow.UpdateClipShown`): the clip is visible only (a) while it plays or is paused, or (b) while the row it was sent or played for is the live item. The loaded clip carries that row (`MediaPlaybackSnapshot.SentFor`, set by `MainViewModel.MarkSentMedia`). Axicultuss loads only its preview at a selection.
- Review of e0b83eb0: FIX FIRST. Findings 1, 2, 4 and 6 are closed by the rule, 7 by tests; 5 (a row sent under Black or Clear) stays as on main.
- The start after a selection did not get slower beyond the spread of the runs (six medians of 10 each, to the picture: main 40-45 ms, with the fix 39-54 ms).
- d9bb34e1 of a124 (no test starts a real drag) is cherry-picked here: a run of the suite hung in a real drag on 2026-12-26.
- Open: 2.3 and 2.4. Known limit, as on main: a live media row whose clip was stopped loses its last picture when another row is selected, because there is one player. A question for the user.

## After the re-review of 221693dc (2026-12-26)
- Finding A (new against main): a video that was loaded and hidden sometimes failed at its first play (2 to 4 of 120). It is a fault of WPF's player: a program of 60 lines without our code shows it. A hidden element is not drawn, so its player has never been drawn when play comes.
- Fix (`WpfMediaElementPlaybackBackend.SetSeen`, called by `OutputWindow.UpdateClipShown`): a video nobody sees is open only until its length is read, then closed; played or sent, it is opened again. A sound file stays open.
- Finding B: a stopped clip of the live row is not opened again when its file is loaded again (twin row, refresh), so its still picture stays.
- Finding C: a clip tried over a live item and stopped is ready again at once (`LoadSelectedMediaAgain`), and its row can be sent and played.

### Behaviour changes
- With the output open and no show, a clip that ends or is stopped gives way to the empty scene (main kept its last picture); a pause keeps the picture.
- A live clip that is unplayed or stopped, and another clip is selected: the live row's title or background shows (main: black).
- A clip stopped over a live song: the media page shows the selected clip as ready (main: no media until the row is selected again).

## Join with a124
- Conflicts: `Axicultus/OutputWindow.xaml.cs` (`MediaChanged`, `OnSceneChanging`) and `tools/AxicultusHarness/Program.cs` (the phase list: keep both).
- `MediaChanged`: `UpdateClipShown(); UpdateCameraPanel(); LookAtNextFrame();`. `OnSceneChanging`: take a124's (`KeepOldScreen`); the condition of a128 there goes, and with it the field `_clipShown` can become a local.
- Keep `UpdateClipShown` and its calls in `AttachMedia` and as the first line of `OnSceneChanged`.
- In `FrameDrawn` the line must become `_mediaWasDrawn = Scene.MediaHost.Visibility == Visibility.Visible && (OutputMediaElement is { HasVideo: true, Source: not null } || OutputCameraImage.Source is not null);`. Not `_clipShown && (...)`: it fails a124's `AfterALiveCameraNoOldFrameIsKept`.
- `ACrossTransition_KeepsTheOldPicture_UnlessAClipIsOnTheScreen` runs a real clip and lets frames through, as a124 needs it.

## Join with a123 (and a126, which holds it)
- `IMediaPlaybackService`/`MediaPlaybackViewModel`: a new member each beside `Load`; keep both. `MainViewModel`: `MarkSentMedia(...)` stays right after `GoLive`/`UpdateHiddenContent`, a123's `NameMediaDisplay()` right before.
