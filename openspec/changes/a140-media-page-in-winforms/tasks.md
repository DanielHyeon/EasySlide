# a140 tasks

- [x] 0.1 Inventory of the media page, the output media strip and the camera wording in both apps (2026-12-29, read only): `D:\claude-work\easislides\a140\inventory.txt`.
- [ ] 1.1 Axicultuss: table of each rule of the WPF media page and strip (what each button does to a selected clip, a live clip, a clip that waits while another is live) and the means Axicultuss has for it; rules without a means are reported before anything costly is built.
- [ ] 1.2 Axicultuss: media page in the preview pane (same order, texts and tooltips as Axicultus), shown for a selected media row while "Preview" is on. Tests seen failing first.
- [ ] 1.3 Axicultuss: output media strip under the live area, shown while the live item has media; its button does what `OutputBtnMedia` does. Tests.
- [ ] 1.4 Axicultuss: times from one hour on as `h:mm:ss` (page, strip, status bar). Test.
- [ ] 1.6 Axicultuss: playback bar on the media page (follows the position, drag or click seeks once at release, off without a known length). Tests; harness lines in `a140`.
- [ ] 1.7 Axicultuss: volume control on the media page, same rules as 2.5. Tests; harness lines in `a140`.
- [ ] 1.5 Axicultuss harness phase `a140`: page for a sound file row and a video row, each button, strip while live, real data unchanged.
- [x] 2.1 Axicultus: a camera is named by its device name (output strip source and status, status line messages, live camera line of the media page); "라이브 카메라 N" only when the device of that number is not connected. The test `ACamera_IsNamedInTheOperatorsTexts_NotByItsToken` follows the new rule (the manager's yes). Tests seen failing first.
- [ ] 2.2 Axicultuss: the live camera line of the new page and the strip of a live camera row name the device the same way.
- [x] 2.4 Axicultus: playback bar on the media page between the file path and the time (the user, 2026-12-29: no playback bar in the preview pane is inconvenient); same rules as 1.6. Tests seen failing first; harness lines in `a140`.
- [x] 2.5 Axicultus: volume control on the media page next to mute (the user, 2026-12-29); stored by the same rule as the page's mute toggle; off while a clip waits. Tests seen failing first; harness lines in `a140`.
- [x] 2.3 Axicultus harness phase `a140`: camera row live, the name on the strip and status line equals the device name Windows gives.
- [ ] 3.1 Independent review of each app's change; findings closed.
- [ ] 3.2 Join of the two branches; both apps side by side: page and strip look the same (pictures in the report).
- [ ] 3.3 Try by hand in both installed apps: page buttons with an mp3 and a video, strip in a show, camera name.
