# a145 작업

- [x] 1.1 Measured on the running app, read-only, and in the harness with the same 24-slide score deck; five causes (proposal).
- [x] 2.1 Score pictures kept packed (11.5 MB to about 0.2 MB each), only the last used stays open; a slide's render is kept as the file it came in.
- [x] 2.2 Memory given back once, 3 s after the last of a deck's readings (a pause of 60 to 91 ms).
- [x] 2.3 A deck is read when the captions are first used, in Axicultuss also as soon as the show is live. In Axicultus a caption put on air from the live tab without the caption tab ever opened sent nothing: repaired.
- [x] 2.4 A pane with no room draws its item all the same and drops the last one's pictures; no transition is started there.
- [x] 2.5 Every item on the preview and the output pane has pictures 640 wide (the user, 2027-01-02: why keep 2560x1440); text laid out at the output's size, then made small. The show's own window is unchanged.
- [x] 3.1 Review (Opus, of 88f291e1): 1 high, 3 medium, 5 low. Repaired: first caption late in a show, an old render shown after a re-read, a transition that never ends at size 0, hidden windows of pool threads, one slide's packing failure, packed limit 64 to 128 MB, a collection during a reading. Left: a collection can pause a live camera in Axicultus for about 3 frames, once per deck; the cost of a turn in the captions was not measured (`turncost`).
- [x] 3.2 Related tests, Release: Axicultuss.Tests 939 passed, 1 skipped; Axicultus.Tests, captions: 654 passed, 1 skipped.
- [x] 3.3 Harness phases a144 and a145 of Axicultuss (before the last two edits of `gfDisplay.cs`), private memory before and after: song 452 to 221 MB, score deck with the caption tab never opened 742 to 224 MB, with its captions read 841 to 305 MB. Peak while a deck is read: 512 MB in the sample at 3 s. Real data unchanged.
- [x] 3.4 Harness phases captiontab and liveview of both apps on 88f291e1: real data unchanged; failures as in earlier runs, except "the splitters saved at close" in Axicultuss (both phases in one run; passed with captiontab alone in earlier runs). To be looked at with captiontab alone.
- [x] 3.5 Harness on 72c707a2, real data unchanged. Axicultuss a144 and a145: 10 passed, 0 failed; song 224 MB, score deck 228 MB, captions read 303 to 328 MB, deck to deck 21 ms. Axicultus a145: song 150, deck 242, captions read 289 to 311 MB. captiontab alone: "the splitters saved at close" passed, the 5 failures are those known before. liveview: 2 failures, both the harness's own: its saved reference pictures were 2560x1440, the preview's are 640x360 now; the references are kept per size since.
- [x] 3.6 Second review (Opus, of 88f291e1..72c707a2): 2 low. Repaired with tests that fail without the repair: the right and lower edges of a small picture while a transition is drawn on a larger pane; the memory of a deck left while its lyrics are read. Related tests, Release: Axicultus.Tests captions 655 passed, 1 skipped; Axicultuss.Tests 510 passed, 1 skipped. `ARefusedLineStaysInTheBoxAndTheConsoleSaysWhy` failed once in four runs of its class or alone, cause not found.
- [ ] 3.7 liveview again with the references per size.
- [ ] 4.1 Debug and Release builds of both apps in the repository's own bin.
- [ ] 5.1 The user's word before merge, push, whole test run, Setup exes and install.
