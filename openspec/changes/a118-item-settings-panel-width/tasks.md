# a118 tasks

- [ ] 1.1 Both apps: the pure width rule `Shown(wanted, least, room)` with the same table of cases in both test projects, seen failing first.
- [ ] 2.1 Axicultus (WPF): the Thumb in `ItemSettingsPanelHost`, drag, double click, the saved setting `general.mainItemSettingsPanelWidth` (six places), the tooltip in ko and en.
- [ ] 2.2 Axicultus: `GrowForOpenPanel`, `FitMinWidthToItemSettingsPanel` and `panelAtStart` use the least width; the clamp reads only the live side's width; the peek uses the clamped width with no grip.
- [ ] 2.3 Axicultuss (WinForms): the Splitter (or a hand-made grip if the Splitter picks the wrong target beside the rail), applied on release, double click, the saved setting `ItemSettingsPanelWidth` in DIP, the tooltip in ko and en.
- [ ] 2.4 Axicultuss: `LiveViewSideWidth` returns the least width plus the grip; refit on `splitContainerMain.Panel2.Resize`; grip hidden when folded and in the peek; `MinimumSize` does not rise after a wide drag.
- [ ] 3.1 Tests: existing suites green (`MainWindowCollapsedTests`, `LegacySettingsMapTests`, `ModernHeaderLayoutTests`, `LiveViewTests`), new tests for 2.2 and 2.4.
- [ ] 3.2 Both harnesses reset the saved width at the start. Phases a086 (WPF also a086b), gallery, liveview, captiontab; a086 once more with a wide saved width. Open the pictures. Real data unchanged.
- [ ] 3.3 Debug and Release 0 errors in both apps; independent review of each app's change; one review of the net change.
- [ ] 3.4 The operator's four answers are in (width only, one width for the three tabs, not narrower than now, saved); change the documents if an answer differs.
