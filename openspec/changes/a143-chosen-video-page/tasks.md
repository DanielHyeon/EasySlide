# a143 작업

- [x] 1.1 Both faults reproduced in the harness before the change (`a143-two-before`: the page named the other clip 13 of 13 times; `a143-page-before`: the countdown started by the page was black for 4 s in 1 of 3 plays, by DirectShow).
- [x] 2.1 Axicultuss: the page is the chosen row's (`ClipOfPage`); the operator's own player uses libVLC too.
- [x] 2.2 Axicultus: the page is the chosen row's (`LoadSelectedMedia`, `KeepPageOnSelectedClip`); Ctrl+M stays the loaded sound's.
- [x] 3.1 Tests of both apps brought to the rule; new ones for the reported order (video 1 paused or playing, video 2 chosen).
- [x] 3.2 Tests of the changed part: Axicultuss MediaPageRules, DShow, MediaClip, UnseenAudio, MediaKey 602/0; Axicultus OutputWindowSelectedMedia 215, MediaPlayback, MediaKey, HandSound 69, MainViewModelTests Sound 180, GoLive 76: all right. (`AFailedPlayer_StartsNothingAgain` failed once beside three other runs, 0 of 6 alone and 0 of 6 on main; it uses nothing of this change.)
- [x] 3.3 Harness after the change (`a143-after`): 37 plays in 9 orders with both clips, page right in all, no dark picture, all by libVLC.
- [ ] 3.4 Harness phases a140, a141 of Axicultuss.
- [ ] 4.1 Review, Debug and Release builds.
- [ ] 5.1 The user's word before merge, push, whole test run, Setup exe and install.
