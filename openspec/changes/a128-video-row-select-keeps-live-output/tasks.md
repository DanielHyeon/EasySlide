# a128 tasks

- [x] 1.1 Measure first, in the full app on the isolated copy (WPF harness, the audience's screen): a song on the output, nothing playing; select a video row, an mp3 row and a camera row without playing. Read the audience's screen before and after. Also: under Black, under Clear, with the output off, with the display panel on and off, with a PowerPoint item live. Say what `MainViewModel.ApplySelectedItemContentAsync` (about line 5880) loads into the output window's player and why (history: which change put it there; does a126 or the play path depend on the early load). Read what Axicultuss does for the same steps. Report the facts before the fix.
- [x] 1.2 Selecting a media row alone changes nothing on the audience's screen. Tests seen failing first.
- [x] 1.3 Playing the selected clip shows it as before; the start is not slower than before (measure against main with a126's way of measuring if its probe is usable; otherwise your own, median of 10).
- [x] 1.4 A clip that plays or is paused keeps going when another row is selected, as before. The key table of a116 is unchanged (`Axicultus/Input/MediaPlayerKeyMap.cs` untouched).
- [x] 2.1 Whole Axicultus.Tests suite; Debug and Release 0 errors.
- [x] 2.2 WPF harness on an isolated copy (lock held): a phase `a128` that reads the audience's screen for the scenarios of the spec; `liveview` compared with main's lines.
- [ ] 2.3 One independent review of the net change. (Done once on e0b83eb0; the fixes after it are not reviewed.)
- [ ] 2.4 Try by hand on the real second screen: a song live, select a video row, look at the audience's screen; then play.

## State (2026-12-26)
Branch `fix/a128-video-row-select-keeps-live-output`, from main 019bba75.

- The fault shows in the full app on unchanged code: a selected video row turns the audience's screen black (90 % with the display panel, 100 % without), also over a PowerPoint show (73 %), after Black or Clear is taken off, with the output window open and no show, and after F11 when the next row is a video. An mp3 row and a camera row change nothing.
- Cause: `ApplySelectedItemContentAsync` loads the selected clip into the output window's player (since 7e4b8b2f, for the preview's play button), and a loaded player that has not played draws black.
- Fix: the clip is still loaded at the selection. ONE rule (`OutputWindow.UpdateClipShown`): the clip is visible only (a) while it plays, or is paused where it was played without its row being live (since the join: a paused video of another row is hidden), or (b) while the row it was sent or played for is the live item. The loaded clip carries that row (`MediaPlaybackSnapshot.SentFor`, set by `MainViewModel.MarkSentMedia`). Axicultuss loads only its preview at a selection.
- Review of e0b83eb0: FIX FIRST. Findings 1, 2, 4 and 6 are closed by the rule, 7 by tests; 5 (a row sent under Black or Clear) stays as on main.
- (The start figures of the first fix are void: see "After the re-review".)
- d9bb34e1 of a124 (no test starts a real drag) is cherry-picked here: a run of the suite hung in a real drag on 2026-12-26.
- Open: 2.3 and 2.4.

## After the re-review of 221693dc (2026-12-26)
- Finding A (new against main): a video that was loaded and hidden sometimes failed at its first play (2 to 4 of 120). It is a fault of WPF's player: a program of 60 lines without our code shows it. A hidden element is not drawn, so its player has never been drawn when play comes.
- Fix (`WpfMediaElementPlaybackBackend.SetSeen`, called by `OutputWindow.UpdateClipShown`): a video nobody sees is open only until its length is read, then closed; played or sent, it is opened again. A sound file stays open.
- What matters is how the player opens. Opened out of sight, or opened first and played then, it sometimes fails or shows its picture late; opened by play itself it does not. (Measured: phase `a128f`, 120 plays a run. The reason inside Windows' player is not known.)
- Failed or later than 1.3 s: 0 of 240 as built, plus 0 of 120 with a clip that changes its colour; an earlier build with the same play path failed once in 240. main: 0 of 240.
- Start, as built against main: H.264 picture 184 ms / 1077 ms, but it stands still at first and moves after 1219 ms / 1108 ms; AVI picture 123 ms / 40 to 45 ms. So the movement starts about 0.1 s later than on main.
- Finding B: a stopped clip of the live row is not opened again when its file is loaded again (twin row, refresh), so its still picture stays.
- Finding C: a clip tried over a live item and stopped is ready again at once (`LoadSelectedMediaAgain`), and its row can be sent and played.

### Behaviour changes
- With the output open and no show, a clip that ends or is stopped gives way to the empty scene (main kept its last picture); a pause keeps the picture.
- A live clip that is unplayed or stopped, and another row is selected: it stays (main: black for another clip, the background for a song).
- A clip stopped over a live song: the media page shows the selected clip as ready (main: no media until the row is selected again).
- A clip that was played and stopped stays open while the output is on another row: its still picture is there again when the output comes back, and it plays from the start (main: the same picture, but it also covered the other row).
- The file is not held open after the selection: if it goes away before play, play fails (main still plays).
- An H.264 clip that is only selected and then played: its first picture stands still for about 1 s before it moves (main: black for that second).
- Its start against main (two runs a tree in the review): H.264 movement 0.06 s later, AVI picture 0.07 to 0.08 s later, AVI movement 0.065 s later. Accepted by the user on 2026-12-26. A clip whose row was sent before play starts as on main, with main's black second too.
- A paused clip of the live row, the output on another row and back: its frame shows again and it goes on from there (main: the background, and no media to play).

## After the re-review of 82057b27 (2026-12-26)
- Finding D: `SetSeen` closed a stopped clip when the output left its row, and an opened, unplayed player is black. A clip played since it was opened (`_played`) is not closed any more. Played while it is hidden, it is opened again.
- Kept open, hidden, shown again and played: 0 of 360 failed, none late, none without its still picture, the song never covered (phase `a128f`, path `kept`).
- Found on the way: a second refresh made the still picture black, because the first one left the clip `Ready`. It stays `Stopped` now.
- Joined with a131 as it is, D's steps give black again: `FollowLiveItemMedia` unloads the stopped clip there, and the selected row is loaded anew. The join therefore looks at a stopped video too, and sets it aside instead (`FollowLiveItemMedia`, below); the rule of `UpdateClipShown` keeps a stopped clip off another row (`AStoppedClipOfTheOutputPanel_DoesNotCoverTheRowThatStartsTheShow`).

## Joined with a131 (2026-12-26, branch `feat/a128-a131-join`)
- A sent video that is stopped or paused is SET ASIDE while another row is live: hidden, silent, kept loaded (`MediaPlaybackSnapshot.IsSetAside`, `OutputWindow.UpdateClipShown`, `FollowLiveItemMedia`). `IsVideoOnScreen` is false then, so the key table of a116 gives the rows without a video. `Axicultus/Input/MediaPlayerKeyMap.cs` is untouched (and so is `MediaKeys.cs`, the table of Axicultuss).
- A selection alone never takes a sent video away while the show runs (`LoadSelectedMedia`): not played, stopped or paused, on its live row or set aside. Exception: set aside, another media row or media file that is selected THEN gets the player, so that its length is read and its play starts as fast as before.
- Another clip selected while the sent video stands still on its live row waits (`MediaPlaybackViewModel.Waiting`): the media page names it with the length 00:00, the page's play and restart buttons load and play it, and Ctrl+M does so for a sound. Rewind, fast forward, stop, mute and repeat are off meanwhile: they would change the live video, which the page does not name. Mute and repeat are drawn neither on nor off, as the loaded clip's state is not the waiting clip's; its own options and the settings apply when it is played, and the switches are on again then. The keys (Space, Enter, Esc, M) stay the live video's. Volume and balance have no control on the page: they come from the row's media options or from the settings window, for the clip that waits when it is loaded.
- The live video fails while another clip waits: the page's play and restart buttons play the one that waits.
- While only the order may be sent (licence, days of grace), a previewed file from outside the order never waits; the selected row's clip does.
- The live row's media options, changed while its video is not played or stopped, apply when the row is selected again (every edit does that); the file is not opened again, the picture and the place stay. While it plays or is paused they do not, as on main.
- The clip that waits when the show ends, also a file from the media tab, is loaded then, if the sent video was not played or was stopped (paused and set aside: see the known case below).
- While it is paused or plays on its live row, the page and its play button stay the live video's, as on main. Once it is set aside, the clip that is selected waits and the page is that one's; back on its row the page is its own again.
- Let go: another media row goes live or another clip is played; another media row or file is selected or previewed while it is set aside (also by F11 when the next row is one); the page's stop button while it is set aside paused; its row is not in the list (removed, another list opened, or it was sent from outside the list) and another item is live; the end of the show (also by closing the output window). Without a show a closed window changes nothing, as on main. After the show the selected row is loaded as on main.
- A video that was played and is set aside keeps its file open until it is let go: nobody can write over the file meanwhile. There is no timer.
- A sound file and a camera are as on main and as a129 fixed them.
- A clip played over a live row without being sent stands still when it is paused there, as on main, and is unloaded when another row goes live. A notice does not take it down, as on main: it lies over the notice until it is stopped. Known, not changed; a question for the user.
- The sent video is paused and set aside, a file from the media tab waits, and the show ends: the file is forgotten and the selected row's clip is loaded. The end of the show stops the paused video first, which unloads it and clears the clip that waits. No loss against main, where a paused video kept the player and the file was never taken up. Known, not changed.
- A video that plays goes on over a notice, and over an item whose own media is the same file, as on main. Paused there it stands still, and Space goes on: from the moment the other item is live it is no longer its row's (`SettleSentVideo`).
- Paused in the output monitor's own player and sent or refreshed, the live video is loaded anew in the output window, as on main: only that takes the player's window down.
- Reviewed three times (bcdb8fd1: J1 to J8; 59cad0bb: K1 to K6; 481de490: MERGE with two LOW findings, closed by the known case above and a test of the media page's bindings). Only the named test classes of the changed part were run. The whole suite was not run.
- a124's rule for the old frame holds for a clip that is hidden, not unloaded: neither the clip nor what lay under it is an old frame, and the change after it keeps its old frame. The player's source tells nothing about the screen any more: the selected row's clip is loaded again, hidden, as soon as the player is empty. Tests: `OutputTransitionTests.AfterAVideoItsItemsTitleIsNotTheOldPicture_...` (playing, paused, stopped; Fade, Cross); by pixels: harness phase `a124clip`.
- Known, not changed: a video row that is live but not played shows black on the audience's screen, on main (80bddb42) and on this branch alike (sent for the first time, or sent again from the list). Measured with AVI and H.264, Fade and None. The one difference is going back to the video row by the output keys while that row is still selected: here the clip is loaded, black, and play works; on main the bare background shows, nothing is loaded and play does nothing. Back by the keys with a song selected: the bare background on both.
- OPEN for the user: whether a live video that has not been played should show its first picture or the background instead of black. It belongs to a126 (the start of playback), not to this change.
- Harness: phase `a128j` (song and deck, H.264 and AVI, paused and stopped), `a128p`, `a128f` path `paused`.

## Join with a124 (done)
- Conflicts: `Axicultus/OutputWindow.xaml.cs` (`MediaChanged`, `OnSceneChanging`) and `tools/AxicultusHarness/Program.cs` (the phase list: keep both).
- `MediaChanged`: `UpdateClipShown(); UpdateCameraPanel(); LookAtNextFrame();`. `OnSceneChanging`: take a124's (`KeepOldScreen`); the condition of a128 there goes, and with it the field `_clipShown` can become a local.
- `AttachMedia` keeps the backend in `_backend`; `UpdateClipShown` ends with `_backend?.SetSeen(_clipShown)`. `FilePlaybackEvents.Opened` ends with `_backend.FileOpened()`.
- Keep `UpdateClipShown` and its calls in `AttachMedia` and as the first line of `OnSceneChanged`.
- In `FrameDrawn` the line must become `_mediaWasDrawn = Scene.MediaHost.Visibility == Visibility.Visible && (OutputMediaElement is { HasVideo: true, Source: not null } || OutputCameraImage.Source is not null);`. Not `_clipShown && (...)`: it fails a124's `AfterALiveCameraNoOldFrameIsKept`.
- `ACrossTransition_KeepsTheOldPicture_UnlessAClipIsOnTheScreen` runs a real clip and lets frames through, as a124 needs it.

## Join with a123 (and a126, which holds it)
- `IMediaPlaybackService`/`MediaPlaybackViewModel`: a new member each beside `Load`; keep both. `MainViewModel`: `MarkSentMedia(...)` stays right after `GoLive`/`UpdateHiddenContent`, a123's `NameMediaDisplay()` right before.
