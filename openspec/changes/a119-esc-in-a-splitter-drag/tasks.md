# a119 tasks

- [x] 1.1 Axicultus (WPF): Esc while any splitter of the main window is dragged cancels that drag only; the a118 line becomes one place for the panel's edge and the splitters. Tests seen failing first.
- [x] 1.2 Caption tab splitter (`CaptionConsole.xaml`:480) in Axicultus: Esc in its drag cancels the drag and the caption stays.
- [x] 2.1 Axicultuss (WinForms): with a video on screen or the live deck in front, Esc in a drag of a SplitContainer cancels the drag and the video and the show stay (the keyboard hook asks first). Tests seen failing first.
- [x] 2.2 Caption tab splitter in Axicultuss (the hosted `CaptionConsole`): the same rule.
- [ ] 3.1 Whole suites green in both apps; `MediaKeys.cs` and the a116 tests unchanged; Debug and Release 0 errors.
- [ ] 3.2 One independent review of the net change (a key path in a live service).
- [ ] 3.3 Try by hand on isolated copies: a real drag and Esc with a show, a video and a PowerPoint item live.
