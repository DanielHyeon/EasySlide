# a144 작업

- [x] 1.1 Measured on the running app, read-only: private 745 MB, 27 blocks of 14.1 MB, .NET heap 113 MB; the number of blocks did not grow.
- [x] 2.1 The panes' pictures of a slide are 640 wide in the output's shape; panel, alert and reference laid out for the output's size.
- [x] 2.2 Pictures and buffers of another size are released (no transition) or fitted (transition).
- [x] 3.1 New tests `SmallSlidePictureTests` 4/0; without the fitting the transition test fails.
- [x] 3.2 Related tests (drawing, deck pictures, camera and caption): 396 passed, 1 skipped.
- [ ] 3.3 Harness phase a144, before and after: memory, the time of a change, the look of the panes. Needs Axicultuss and PowerPoint closed.
- [ ] 4.1 Review of ffea557c.
- [ ] 4.2 Debug and Release builds.
- [ ] 5.1 The user's word before merge, push, whole test run, Setup exe and install.
