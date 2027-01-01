# a143 작업

- [x] 1.1 Both faults reproduced in the harness before the change (`a143-two-before`: the page named the other clip 13 of 13 times; `a143-page-before`: the countdown started by the page was black for 4 s in 1 of 3 plays, by DirectShow).
- [x] 2.1 Axicultuss: the page is the chosen row's (`ClipOfPage`); the operator's own player uses libVLC too.
- [x] 2.2 Axicultus: the page is the chosen row's (`LoadSelectedMedia`, `KeepPageOnSelectedClip`); Ctrl+M stays the loaded sound's.
- [x] 3.1 Tests of both apps brought to the rule; new ones for the reported order (video 1 paused or playing, video 2 chosen).
- [x] 3.2 Tests of the changed part: Axicultuss MediaPageRules, DShow, MediaClip, UnseenAudio, MediaKey 602/0; Axicultus OutputWindowSelectedMedia 215, MediaPlayback, MediaKey, HandSound 69, MainViewModelTests Sound 180, GoLive 76: all right. (`AFailedPlayer_StartsNothingAgain` failed once beside three other runs, 0 of 6 alone and 0 of 6 on main; it uses nothing of this change.)
- [x] 3.3 Harness after the change (`a143-after`): 37 plays in 9 orders with both clips, page right in all, no dark picture, all by libVLC.
- [x] 3.4 Harness phases: Axicultuss a140 57/0 and a141 (see 4.3); Axicultus a141 with the reported order added (paused or playing, in a show or not) 63/0, the output read from the screen; real data unchanged in each run.
- [x] 4.1 Review of 362c9eb0: seven findings (one high: Axicultus' page button showed pause while it would start the other video), all repaired in 427f6da7 with tests; the new WinForms test fails without its repair.
- [x] 4.2 Tests after the repairs: Axicultus Sound 181, Video/Media/Camera/GoLive 415, MediaPlayback/MainMenuBar/MediaKey 251, OutputWindowSelectedMedia (the waiting clip) 94; Axicultuss balance, chosen video, without libVLC 16: all right.
- [x] 4.3 On the final code: Axicultuss a141 113/0 (`a143c-a141`), MediaPageRules whole 471/0, DShow, MediaClip, UnseenAudio, MediaKey 132/0; Debug and Release builds of both apps without an error.
- [ ] 5.1 The user's word before merge, push, whole test run, Setup exe and install.
