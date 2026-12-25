# a127 tasks

- [x] 1.1 Measure first: where an item's transition names (72, 73) go in Axicultus after they are read, where they are dropped before the output, and whether the item settings panel writes the chosen values into 72 and 73. Compare with Axicultuss (`gfDisplay.cs:123-124`, `280-287`, `StoredItemTransitionAction`, `StoredSlideTransitionAction`): default format or own format, first showing or later, what Black and Clear do. Report the facts before the fix.
  - The panel writes the chosen names into 72 and 73, and switches the item's own format on. A name Axicultus does not know survives another edit of the item. The panel can set them for a song, a Bible passage and a text file, each with a text (`IsPerItemFormattable`).
  - Format off: `ResolveLiveProjection` empties `FormatData`. Own format: the values reach `LiveSessionService.CreateSnapshot`, which parses them and drops them: the snapshot had no field for them. The output therefore used the list's transitions for every item (probe: list Doors Open / Zoom Out, item 72=Cross 73=None, output Doors Open, then Zoom Out).
  - First showing or later was right already: the item's id decides. Black, Clear and back keep the id: slide transition. An item change sends one snapshot.
  - Axicultuss, read, not run: own format or the list's as in the proposal. Differences: an unknown name cuts (index 0); a deck has no transition (both set to 0) and the item after a deck cuts; Black and Clear fade or cut by the gap item's fade option; the second of two equal rows is a new item; an item written by Axicultuss with an own format always holds 72 and 73. Both apps know the same 58 names.
  - Decided on this (2026-12-25): an unknown name follows the list; decks and every kind the panel cannot set follow the list; two equal rows after each other stay a known limit; an item loaded under Black comes with the slide transition; a late picture sent again belongs to a124.
  - Who follows its own values: song, Bible passage, text file (each with a text). Who follows the list: PowerPoint, media and camera, notice and info screen, Word text, the gap screen (its own option).
- [ ] 1.2 The output follows the item's transitions when the item uses its own format, and the list's when it uses the default format or has no value. Tests seen failing first.
- [ ] 1.3 First showing of an item uses its item transition; later changes inside it use its slide transition; the incoming item's value decides. Tests seen failing first.
- [ ] 1.4 The a124 rules hold for an item's transition ("None" cuts, Fade cross-fades without background); a name Axicultus does not know falls back to the list's transition and is saved back unchanged.
- [ ] 2.1 Stage monitor and previews: say whether they follow the same value; the same rule where they share the code.
- [ ] 3.1 Whole Axicultus.Tests suite; Debug and Release 0 errors.
- [ ] 3.2 WPF harness on an isolated copy (lock held): a list with one item of its own transitions and one of the default format, read on the audience's screen; `a124`, `a124ppt` and `liveview` compared with the a124 branch's lines.
- [ ] 3.3 One independent review of the net change (the output window in a live service).
- [ ] 3.4 Try by hand: the same list in Axicultus and Axicultuss on the real second screen. Also the same song in two rows after each other (Axicultus: slide transition for the second, Axicultuss: item transition).

## State (2026-12-25)
Branch `feat/a127-item-transitions-in-axicultus-output`, from the a124 branch (5ebae14d), not merged. Decided by the user on 2026-12-25: a change of its own, after a124. Nothing implemented yet; the work starts when the a124 review is closed.
