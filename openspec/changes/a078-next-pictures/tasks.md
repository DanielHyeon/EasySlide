# a078 tasks

## 1. Red first

- [ ] 1.1 WPF: a check that each thumbnail equals the output scene for a deck of slides with mixed line counts (a short slide before a four-line slide). Show it FAILS on 4f88956f. Prove the cause before fixing it; the reused scene is only a lead.
- [ ] 1.2 A red test for each of: the retry after a failed drawing (Axicultuss), the last deck's picture under a new title (WPF), the black tile for a video (WPF), two red chips for one lost ATEM.

## 2. Fix

- [ ] 2.1 WPF thumbnails draw every line. The output window's pixels do not change.
- [ ] 2.2 Axicultuss: a failed drawing is tried again a limited number of times, then left as the strip's background. No endless retries, no log line per tick.
- [ ] 2.3 WPF: the strip's picture belongs to the item named beside it, or is the strip's background.
- [ ] 2.4 WPF: an item without pictures gets no thumbnail tile.
- [ ] 2.5 Chips: when the media pool's problem is the ATEM connection itself, only the ATEM chip is red. A problem of the pool's own (the SDK is missing while the ATEM answers, an upload failed) stays red on its chip.
- [ ] 2.6 BlackmagicSdkTests: make the flaky test independent of timing. Run the full project 5 times to show it holds.

## 3. Verify

- [ ] 3.1 Harness: Axicultuss smoke,captiontab,liveview,gallery; WPF captiontab,liveview,splitter,gallery. Real data unchanged. Open the pictures.
- [ ] 3.2 Output reference pictures identical to before, in both apps. Thumbnail speed for Ps 119 not worse than the a070/a074 targets.
- [ ] 3.3 Debug and Release 0 errors, all test projects, /code-review high on the branch diff.
- [ ] 3.4 Gallery: before/after of the WPF thumbnails (사도신경), the strip while a deck loads, a video with the slides row on, the chips with the ATEM lost.

## 4. 결과