# a079 tasks

- [ ] 1.1 Find what depends on the live picture being visible in each app (the output itself, video, the live camera, the strip, the thumbnails, the fit code, the caption tab's hidden column) and report it before building.
- [ ] 1.2 Red tests or harness checks first: hide and show at once, the output identical, the height back after showing, the saved height after a close while hidden, the state after a restart, old settings read as shown.
- [ ] 2.1 Axicultuss: the button, hide/show, the saved state, the fit that waits.
- [ ] 2.2 Axicultus (WPF): the same.
- [ ] 2.3 The button at the least window width: its whole text, or an icon with a tooltip if it doesn't fit; never over the other buttons.
- [ ] 2.4 The next strip: previous, next with its menu, picture, title, n/m, all at the left, in both apps and both tabs. The buttons' rectangles don't change with the title, the picture or the next/again text. Keep the tab order and the menu's contents.
- [ ] 2.5 The live picture's surround matches the caption tab's preview: no grey, no shadow, in both apps and in the dark theme of Axicultus. The picture's own pixels do not change.
- [ ] 3.1 Harness in both apps: smoke (Axicultuss), liveview, captiontab, gallery, and a restart while hidden. Real data unchanged. Open the pictures.
- [ ] 3.2 Debug and Release 0 errors, all test projects, /code-review high on the diff.
- [ ] 3.3 Gallery: before, shown, hidden with a song, hidden with a PPT, hidden with the slides row on, least width.

## 결과