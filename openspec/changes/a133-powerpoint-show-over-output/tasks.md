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
- Round 2 (manager's decision on question 1): while a live message, a reference alert, a message alert or a parental alert is up, the output window lies over the show (`OutputWindowViewModel.NativeDeckPath`): the still picture of the slide with the message, as before this change. When it is gone the show is on top again. The two alerts of the alerts window were not in the first list of 1.7; they had the same defect. Their banner goes by its own clock without a new scene, so the output window also asks when a banner goes.
- Harness phase `a133` (`A133ShowOverOutputPhase.cs`): round 2 code 122 PASS 0 FAIL, base 78 PASS 44 FAIL; with the cases of round 3: final code 132 PASS 0 FAIL, round 2 code 129 PASS 3 FAIL, base 83 PASS 49 FAIL. Messages, read on the audience's screen: live message 35.3 % of the screen (the same on the base), reference alert 1.2 % (its line is small; the same on the base), message and parental alert 3.8 % each. Gone: the show is over the output window within the first reading after the command (each takes about 45 ms), with no other picture between, also when the alert's time runs out. Black and Hide under a message: 100 % black; a message sent under them is not seen until they are taken off; the same figures as on the base. Clear under a message: the show stays, as Clear does since this change (the base shows the bare background).
- A slide step takes a live message and a reference alert away (`LiveSessionService.GoLive`), before this change too. A message or parental alert stays: the next slide's picture is seen with it, and the show is on that slide when it comes back.
- Known: while a message is up the still picture shows the whole slide, also what a click animation has not shown yet, and a click step is not seen until the show is back. As before this change.
- Compared with the base: `a129` 155 PASS 0 FAIL on both; `liveview` 99 PASS and the 9 known FAIL lines on both; `a128ppt` the same; `a128j` 298 PASS 0 FAIL on both (first round). `a124ppt` 19 PASS 0 FAIL as on the base: for "the next deck" the check now also takes the output window's own pictures of the old and the new slide, read in the same run, as the two ends, and only for readings in which the output window is the first window on the screen (or was at the reading before). The other steps are checked as before.
- App closed while a deck is live (`a133close`): 0 topmost show windows and no PowerPoint left, 2 PASS 0 FAIL.
- A run killed during a show (`a133kill`, then `a133after`): one topmost show window was left; the start-up lowering took it down. The driver never runs the app's own start, so the method was called by the driver.
- Tests: `SlideShowOverOutputTests` (new, 3) and `MainViewModelTests.AShowThatStaysBehindTheOutputWindow_IsToldOnce`; 17 mutants (9 and 8), each turns a test red. Run: these, `OutputWindow*`, `MainViewModelTests`, `PowerPointSession*`, `UiTextCoverage*`, `WindowPlacement*`, `OutputTransition*`, `LivePowerPointReload*`, `OutputMonitor*`: 2489 passed, 0 failed, 1 skipped (needs a PowerPoint desktop). The whole suite was not run. Debug and Release: 0 errors.

Round 3 (after the independent review; commits 6048c8ed and 564be571):

- No audience's window (the output is on the operator's monitor, is windowed or is not up) now means "not topmost": the show goes under all windows (round 4) and no poll raises it. A show on another monitor than the output window is not raised either, and that is told. When the output is on its own monitor again the show is on top again (17 ms, same slide, no other picture between).
- Measured, output moved to the operator's monitor during a deck: the last topmost show window was read 1 ms after the command, none in the rest of 2.5 s (six polls). The audience's monitor still shows the live slide (PowerPoint's show stays there, not topmost; only the taskbar lies over its lower edge). The operator's monitor shows the output window, over the operator window. The window order is the same as on the base.
- From send to "show on top": output open 237 to 272 ms (round 2: 242 to 257), output opened by the send 278 to 309 ms (round 2: 274 to 309). Four sends each.
- A raise that fails again for the next deck is told again. A show whose window is not found is told, but only when the first poll does not find it either.
- The start-up lowering runs off the UI thread. If it ends after the app's own first show is up, it can lower that show once; the next poll (400 ms at most) puts it on top again.
- Tests: `SlideShowOverOutputTests` extended, `MainViewModelTests.TheNextShowThatStaysBehind_IsToldAgain` new; 6 more mutants, each turns a test red. The classes above and `OutputAlert*`: 2490 passed, 0 failed, 1 skipped. The whole suite was not run.
- Four mutants that no unit test turns red, run against the harness phase `a133`:
  - The order removed from the poll: red, 4 FAIL. Covered by the harness only.
  - The monitor condition removed from `RevealSlideShow`: red, 4 FAIL (the keyboard leaves the operator window). Covered by the harness only.
  - `placed: true` removed from `ApplyPlacement` and `Show`: green. No test covers it. By code, the next poll then puts the order right, so it only saves up to 0.4 s.
  - `SetTopmost(false)` before the raise removed: green. No test covers it. It is for a show that is topmost and under the output window, which no harness case makes.
- Final code of round 3 against the base: `a129` 155 PASS 0 FAIL, `a124ppt` and `a128ppt` 19 PASS 0 FAIL, `liveview` 99 PASS and the same 9 known FAIL lines. `a133close` 0 FAIL; `a133kill`, then `a133after`: 1 topmost show window left, 0 after the start-up lowering, which took 48 ms.
- Known: starting Axicultuss during a live Axicultus deck lowers the live show for a moment, because Axicultuss lowers all topmost shows at its start. Until the next poll (about 0.4 s) the still picture of the slide is seen, not a bare screen. By code, not run; Axicultuss is not changed here.
- Known: the start-up lowering is skipped while another process named Axicultus or Axicultuss runs. The app's own `--ppt-render-worker` child has that name too, so one that is still ending after a kill skips it.
- Known: when a show is told as not on the output monitor, the app does not move it back by itself; sending the deck again does. The told text stays in the status line until another text replaces it.
- Not tried: a real loss of the second display (moving the show to the operator's monitor by hand stood in for it), and a PowerPoint that hangs.

Round 4 (after the second review):

- A show that leaves the top is sent under all windows (`DesktopWindowPlacement.Lower`), as OfficeLib does. Before, it went only under the output window, so it lay over the operator window when it was on the operator's monitor and the output went back alone.
- A show window that no longer exists sets no order error.
- Not changed: an output that is on the operator's monitor from the start. The show is taken off the top as on the base, not sent to the bottom, because there it is what the audience sees.
- With the output on the operator's monitor the show lies under all windows of the audience's monitor too. A normal window that is open there (a dialog, 1.2 % of the screen, in the harness run) then covers a part of the slide; on the base and in round 3 the show covered it. While the output is on the audience's monitor nothing is seen differently: black, a message, a song, a clip and the camera put the output window over the show, which stays topmost.
- Harness, final code: `a133` 133 PASS 0 FAIL (one check more than round 3; the base 84 PASS 49 FAIL with the same phase); `a129` 155 PASS 0 FAIL, `a124ppt` and `a128ppt` 19 PASS 0 FAIL, `liveview` 99 PASS and the same 9 known FAIL lines: as in round 3. `a133close` 0 FAIL; `a133after`: 1 topmost show left by the killed run, 0 after the lowering. Send to show on top: 228 to 265 ms and 288 to 310 ms.
- Tests: the same classes, 2490 passed, 0 failed, 1 skipped; two mutants (no step to the bottom, no check for a window that is gone) turn `SlideShowOverOutputTests` red. The whole suite was not run. Debug and Release: 0 errors.

### What the show now covers (1.7)
All of it is drawn by the output window. Before this change it was seen on a deck row, over the still picture of the slide.

| Drawn by the output window on a deck row | Axicultus now | Axicultuss (read in its code, not run) |
|---|---|---|
| Live message (`SendLiveMessage`; the status line says "Live message shown") | seen, over the still picture of the slide (round 2) | seen: its show window is transparent and is kept over PowerPoint's show |
| Reference alert, message alert, parental alert | seen, over the still picture of the slide (round 2) | reference alert seen; the other two not looked at |
| Panel band with clock and text, title on the panel, position, next item, item number, copyright | not seen (by code) | seen, unless "no panel over PowerPoint" is on |
| Background picture | not seen | not seen |
| Notice (a live item of its own), camera with its captions, clip | seen, the output window is over the show (the notice and the clip measured) | not looked at |

### Questions for the manager
1. Decided 2026-12-27 and done in round 2: the output window lies over the show while a message or an alert is up.
2. (open, the user decides) With the panel on, the slide is first seen smaller with the panel for about 0.4 s and then full screen, at each new deck and after Black. Recommended: draw a live deck without the panel when the output has a monitor of its own.
3. (not a133, left) The Windows taskbar of the second monitor still lies over the lower edge of the output after the media player's window was up (4.4 % of the screen). The same on the base (a129, "Not changed").
