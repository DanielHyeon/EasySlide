# a127 tasks

- [ ] 1.1 Measure first: where an item's transition names (72, 73) go in Axicultus after they are read, where they are dropped before the output, and whether the item settings panel writes the chosen values into 72 and 73. Compare with Axicultuss (`gfDisplay.cs:123-124`, `280-287`, `StoredItemTransitionAction`, `StoredSlideTransitionAction`): default format or own format, first showing or later, what Black and Clear do. Report the facts before the fix.
- [ ] 1.2 The output follows the item's transitions when the item uses its own format, and the list's when it uses the default format or has no value. Tests seen failing first.
- [ ] 1.3 First showing of an item uses its item transition; later changes inside it use its slide transition; the incoming item's value decides. Tests seen failing first.
- [ ] 1.4 The a124 rules hold for an item's transition ("None" cuts, Fade cross-fades without background); a name Axicultus does not know falls back to the list's transition and is saved back unchanged.
- [ ] 2.1 Stage monitor and previews: say whether they follow the same value; the same rule where they share the code.
- [ ] 3.1 Whole Axicultus.Tests suite; Debug and Release 0 errors.
- [ ] 3.2 WPF harness on an isolated copy (lock held): a list with one item of its own transitions and one of the default format, read on the audience's screen; `a124`, `a124ppt` and `liveview` compared with the a124 branch's lines.
- [ ] 3.3 One independent review of the net change (the output window in a live service).
- [ ] 3.4 Try by hand: the same list in Axicultus and Axicultuss on the real second screen.

## State (2026-12-25)
Branch `feat/a127-item-transitions-in-axicultus-output`, from the a124 branch (5ebae14d), not merged. Decided by the user on 2026-12-25: a change of its own, after a124. Nothing implemented yet; the work starts when the a124 review is closed.
