# a136 tasks

Base: branch `fix/a135-go-live-opens-decks-without-window` at 6a8db287. App: Axicultuss (WinForms). Nothing in `Axicultus\` changes.

## 1 Cause (before any product change)

- [ ] 1.1 Reproduce with the WinForms harness on the base: a deck whose slide 2 has an automatic video, and a deck whose slide 2 has a slide transition of 2 s or more. Step from slide 1 to slide 2 with the operator's key, the show window's key and the remote path. Measure: the video's position over time (does it restart or stop), the transition's length on the audience's screen (pictures each 50 ms or less), and every call the app makes to PowerPoint during and after the step (which method, which slide number, when).
- [ ] 1.2 Name the call that ends the video or transition. Prove it: with that call left out in a trial build the video plays on and the transition runs its full length. Say whether the operator window's path (`FrmMain.Logic.cs` `ShowSlide`, about line 2417) makes the same call.
- [ ] 1.3 List every caller of `FrmLaunchShow.ShowSlide` and `FrmMain.ShowSlide` for a PowerPoint item and say for each what it needs from the "go to slide N" call (which of them rely on it to move the show).

## 2 Fix

- [ ] 2.1 The show is not asked to go to the slide it is already on. A show on another slide is moved as before. Smallest change that covers all callers of 1.3; no new option.
- [ ] 2.2 Unchanged, each checked by a run or a test: click animations step one at a time; the end of the show; the default background when the show did not start or has ended; going to a chosen slide number; coming back from another row; Black and Clear and back; the edited-deck reload; a slide changed in PowerPoint itself is followed by the app.
- [ ] 2.3 Time of a step (key to the new slide on the audience's screen) is not longer than on the base (median of 10 steps, min/median/max).

## 3 Checks

- [ ] 3.1 Unit tests of the changed part only, with `--filter "Category!=RealChurchFiles&Category!=Slow&..."`; say that the whole suite was not run. A new test for the rule of 2.1 where it can be tested without PowerPoint; see it fail without the fix.
- [ ] 3.2 Harness: the new video and transition checks as PASS/FAIL lines (FAIL on the base, PASS with the fix), and the phases `showkeys`, `onair`, `editeddeck`, `liveview` against the base, line by line.
- [ ] 3.3 Builds of Axicultuss, Axicultus and Axicultuss.Tests in Debug and Release, 0 errors.
- [ ] 3.4 Independent review (the manager starts it).
- [ ] 3.5 By hand in the installed Axicultuss on the real second screen: a deck with an automatic video on a slide and one with a slow transition; step forward and back.

## State

(the implementer writes readings, times and known behaviours here)
