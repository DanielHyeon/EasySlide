# a124 tasks

- [ ] 1.1 Measure first: how the transition lists (output format window, item settings panel) write the name and the kind, and why the stored name can be "None" while the stored kind is "Fade". Report the cause before the fix.
- [ ] 1.2 A transition named "None" cuts at once, for item changes and slide changes separately; a stored name wins over a stored kind that differs; a choice in a list stores a name and a kind that agree. Tests seen failing first.
- [ ] 2.1 Fade is a cross-fade over the old frame: no background between two frames, no old frame left after the transition, also when the operator steps again during a transition, hides the output or ends the show. Tests seen failing first.
- [ ] 2.2 Stage monitor and previews: say whether they use the same transition code; the same rule where they do.
- [ ] 3.1 Whole Axicultus.Tests suite; Debug and Release 0 errors; Cross, BowTie and Heart unchanged.
- [ ] 3.2 WPF harness on an isolated copy (lock held): a check that reads the output window during a Fade between two full-picture slides; `liveview` compared with main's known FAIL lines.
- [ ] 3.3 One independent review of the net change (the output window in a live service).
- [ ] 3.4 Try by hand: a PowerPoint item with Fade and with "None" on the real second screen.
