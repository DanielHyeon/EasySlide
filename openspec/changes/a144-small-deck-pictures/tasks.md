# a144 작업

- [x] 1.1 Measured on the running app, read-only: private 745 MB, 27 blocks of 14.1 MB, .NET heap 113 MB; the number of blocks did not grow.
- [x] 2.1 The panes' pictures of a slide are 640 wide in the output's shape; panel, alert and reference laid out for the output's size.
- [x] 2.2 Pictures and buffers of another size are released (no transition) or fitted (transition).
- [x] 3.1 New tests `SmallSlidePictureTests` 4/0; without the fitting the transition test fails.
- [x] 3.2 Related tests (drawing, deck pictures, camera and caption): 396 passed, 1 skipped.
- [x] 3.3 Harness phase a144, before (9d78acda) and after, the output pane at 1612x907. With a deck: private 483 to 233 MB; with a song: 479 to 331 MB. Time of a change (median of 10): deck to deck 69 to 19 ms, song to deck 78 to 30 ms, deck to song 38 to 42 ms, song to song 26 ms both. The song's picture is the same file byte for byte; the deck's differs by 0.19 of 255 on average.
- [x] 3.4 Harness phase liveview with a144 on 8f395719: 109 PASS, 0 FAIL, real data unchanged.
- [x] 3.5 Axicultus (WPF) measured too (its harness phase a144): 137 to 164 MB with decks and songs, 181 MB with a song on the output monitor, no growth in three turns of the same rows. Nothing to change.
- [x] 4.1 Review of ffea557c: one medium (140 ms of scaling that is never seen, before the song goes out), two low (reference too large after a change of the shape in a show; the panel's edge columns), all repaired in a95b5628 with tests that fail without the repairs. The right edge of a slide on a large pane, found by comparing the pictures, repaired in 8f395719. The repairs had no second review.
- [x] 4.2 Related tests after the review's repairs: 437 passed, 1 skipped; after 8f395719 the drawing tests 21/0. Debug and Release builds of Axicultuss without an error.
- [ ] 4.3 Open: the .NET heap grew by about 100 MB in the user's running app on 2027-01-01 about 21:57; the cause is not known.
- [x] 5.1 The user's word before merge, push, whole test run, Setup exe and install: given and done 2027-01-01. Main 38570e58. Whole run: Axicultuss.Tests 1954 passed, 2 skipped; Axicultus.Mcp.Tests 2145 passed, 12 skipped; Axicultus.Tests 7503 passed, 24 skipped, 1 failed (`AFailedPlayer_StartsNothingAgain`, "played, sought back": the Windows player did not reach 2 s within 10 s beside two other runs; 6 of 6 alone; a144 changes nothing in Axicultus). Setup exes 38570e58 installed on the dev PC without the server.
