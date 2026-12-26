# a133 tasks

- [x] 1.1 Measure first, in the full app on the isolated copy (WPF harness, lock held, the harness's second monitor): send a PowerPoint row and read the window order and the topmost flag of PowerPoint's show window (`screenClass`) and of the app's output window, right after the send, after a slide step, after 15 s. Prove or disprove the cause in the proposal: is `topmost` passed as true, is one `HWND_TOPMOST` ignored, does the window go down again later. Write the readings here.
- [x] 1.2 On a separate audience monitor the output's PowerPoint show window lies over the app's output window. The raise is checked afterwards; a raise that failed is told to the operator. Use the way that `OfficeLib\PowerPoint.Windows.cs` already has. Tests seen failing first where a test can reach it.
- [x] 1.3 The show window stays on top while the deck is live: after a slide step, after the output window is placed or shown again, after a saved deck is read again (`OfficePptSession.LiveReload`), after a video over the slides ends.
- [x] 1.4 The raise never takes the keyboard focus from the operator window.
- [x] 1.5 Output area on the operator's own monitor (one monitor, `OutputAsSingle`): as before, the show window is not made topmost.
- [x] 1.6 Unchanged, each checked on the audience's screen: Black and Hide black the show; Clear leaves it; a row that is no deck closes the show and the output window's picture is seen with no old slide and no bare background between; until the show is up the output window's slide picture (a129) fills the place; a video row and a video over the slides are seen over the show (rules of a128 to a131); after the show ends and after the app exits no topmost PowerPoint window is left.
- [x] 1.7 List what the show window now covers on a deck row (title panel, notice, reference alert, "show next item", captions, anything else the output window draws) and what Axicultuss shows in the same cases. No overlay window is built in this change. A finding that touches safety (Black does not black, a notice that must be seen) stops the work and goes to the manager.
- [x] 2.1 Tests of the changed part only (name the classes); Debug and Release 0 errors. The whole suite is not run.
- [x] 2.2 WPF harness on an isolated copy (lock held): a new phase that reads the window order for 1.2 to 1.6; `a129`, `a124ppt`, `a128ppt`, `liveview` compared with the base's lines (main a168eb58). A line that changes because PowerPoint's show is now what is seen is written down with its reason, not silenced.
- [ ] 2.3 One independent review of the net change.
- [ ] 2.4 Try by hand on the real second screen: a deck with animations and a slide transition, Black, Clear, a song after the deck, a video row after the deck.

## State (2026-12-27)
Branch `fix/a133-powerpoint-show-over-output`, from main a168eb58. Not merged. Open: 2.3, 2.4 and the questions below.

- Measured before the change (1.1; harness, isolated copy, output on the second monitor): `topmost` is passed as true. Right after the send, 1.5 s later, after a slide step and 15 s later PowerPoint's show window was not topmost and lay under the app's output window (topmost). One more `HWND_TOPMOST`: `SetWindowPos` returns true and nothing changes, also 3 s later. `HWND_NOTOPMOST`, then `HWND_TOPMOST`: topmost and over the output window, and still so after 3 s, a slide step and 15 s. So the cause is the one in the proposal (the single ignored call), and the window does not go down again by itself. The keyboard was in the operator window in every reading.
- Change: `OfficeLib.PowerPoint.RaiseSlideShowWindow` is the raise part of `RaiseCurrentSlideShowWindow`, moved into a public method (the WinForms app calls it through the same place, with the same steps and texts). `OfficePptSession.OrderOutputShow` puts the show over the output window and reads the order back; it does nothing while the order is right. It runs at the show's start, when a window is found late or a saved deck is read again, at each position poll (400 ms), and when the output window asks.
- The output window asks (`OutputWindow.OrderSlideShow`) when the scene, the media or its own place changes. The show belongs over it while the live row is a deck that is seen (live, or under Clear) and no clip or camera is shown in the output window. For everything else the output window puts itself directly over the show, under the media player's window; that needs nothing from PowerPoint, so black does not wait for it.
- A raise that failed is told once in the status line (`SlideShowBehindOutput`, both languages). By test only: PowerPoint accepted every raise here.
- The show is taken off the top before it is closed, so a show that PowerPoint refuses to close does not stay over the other windows. At the app's start shows left topmost by a killed run are lowered, as in the WinForms app, but only when neither app is running already.
- Harness phase `a133` (`A133ShowOverOutputPhase.cs`): the final code 49 PASS 0 FAIL. The same phase on the base (43 checks then): 19 FAIL, among them "Clear: the deck stays on the screen" (the bare background was seen there).
- Compared with the base: `a129` 155 PASS 0 FAIL on both; `liveview` 99 PASS and the 9 known FAIL lines on both; `a128ppt` the same; `a128j` 298 PASS 0 FAIL on both. `a124ppt`: two lines change from PASS to FAIL, "the next deck: the screen shows the slide before, the one after, or their mix", with and without the panel. Reason: between the old show and the new one (about 0.4 s) the output window's own picture of the new slide is seen, which 1.6 asks for. Without the panel it is the same slide a little less sharp (6 to 7 % of the points on the edges of letters and lines differ). With the panel the output draws the slide smaller, above the panel, with the background beside it (27 to 33 %). The base compared two pictures of the app and never saw the show. The check is not changed.
- Tests: `SlideShowOverOutputTests` (new, 2) and `MainViewModelTests.AShowThatStaysBehindTheOutputWindow_IsToldOnce`; nine mutants, each turns a test red. Run: these, `OutputWindow*`, `MainViewModelTests`, `PowerPointSession*`, `UiTextCoverage*`, `WindowPlacement*`, `OutputTransition*`, `LivePowerPointReload*`, `OutputMonitor*`: 2488 passed, 0 failed, 1 skipped (needs a PowerPoint desktop). The whole suite was not run. Debug and Release: 0 errors.

### What the show now covers (1.7)
All of it is drawn by the output window. Before this change it was seen on a deck row, over the still picture of the slide.

| Drawn by the output window on a deck row | Axicultus now | Axicultuss (read in its code, not run) |
|---|---|---|
| Live message (`SendLiveMessage`; the status line says "Live message shown") | not seen: 0.0 % of the screen changes (base 35.3 %) | seen: its show window is transparent and is kept over PowerPoint's show |
| Reference alert | not seen (by code) | seen |
| Panel band with clock and text, title on the panel, position, next item, item number, copyright | not seen (by code) | seen, unless "no panel over PowerPoint" is on |
| Background picture | not seen | not seen |
| Notice (a live item of its own), camera with its captions, clip | seen, the output window is over the show (the notice and the clip measured) | not looked at |

### Questions for the manager
1. The live message and the reference alert are not seen while a deck is live, although the operator is told "Live message shown". Recommended: while one of them is up, put the output window over the show (a still picture of the slide with the message, as before this change). The place for it is `OutputWindowViewModel.NativeDeckPath`.
2. With the panel on, the slide is first seen smaller with the panel for about 0.4 s and then full screen, at each new deck and after Black. Recommended: draw a live deck without the panel when the output has a monitor of its own.
3. The Windows taskbar of the second monitor still lies over the lower edge of the output after the media player's window was up (4.4 % of the screen). The same on the base (a129, "Not changed").
