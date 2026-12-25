# a129 tasks

- [ ] 1.1 Measure first, in the full app on the isolated copy (WPF harness, the audience's screen): nothing live, Go Live on a PowerPoint row. Read the audience's screen about every 80 ms: what is shown and for how long, with the display panel on and off, with PowerPoint already running and not running, with the deck's preview pictures made and not yet made. Say where the slide's picture comes from on the move from a live song (there in 9 to 47 ms) and why Go Live from "not live" does not take that way. Say where the file name on the audience's screen comes from. Read what Axicultuss shows for the same step. Report the facts before the fix.
- [ ] 1.2 Go Live on a PowerPoint row with nothing live: the first picture on the audience's screen is the deck's slide. Tests seen failing first.
- [ ] 1.3 The deck's file name is never drawn on the audience's screen, also when no picture of the slide exists yet. What stands there until the picture comes is decided after 1.1 (a question for the manager if it is a product choice).
- [ ] 1.4 The move from a live song to a deck, the slide steps and the transitions of a124 and a127 are unchanged (times not longer than on the base, f8c92cd0).
- [ ] 2.1 Whole Axicultus.Tests suite; Debug and Release 0 errors.
- [ ] 2.2 WPF harness on an isolated copy (lock held): a phase `a129` that reads the audience's screen for the scenarios of the spec; `a124ppt` and `liveview` compared with the base's lines.
- [ ] 2.3 One independent review of the net change.
- [ ] 2.4 Try by hand on the real second screen: nothing live, Go Live on the first deck of a service.

## State (2026-12-26)
Branch `fix/a129-go-live-on-a-deck-shows-its-slide`, from `join/a120-a121-a124-a127` (f8c92cd0; it holds the drag fix 2691fca3).

- Found by the review of the join (`D:\claude-work\easislides\join-all-review.txt`, point 4): after Go Live on a deck from "not live" the audience's screen shows the default background, and with the display panel the deck's file name with ".pptx" in large letters, for 1.3 to 3.3 s; then slide 1 fades in. The same on main 019bba75 and on a124 alone.
- Nothing is built yet.
