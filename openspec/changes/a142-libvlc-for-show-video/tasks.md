# a142 tasks

- [x] 1.1 Axicultuss: the show's video files on the output monitor are played by libVLC (`VlcClip`), asked by `DShowLib` as it asks its own graph; sound files, the camera, the operator's player, a clip with a balance and a repeated clip stay with DirectShow. (385b4a06)
- [x] 1.2 libVLC is loaded at the program's start beside the UI's thread and is never waited for; it does not search for subtitle files. (a94a068e, 8d7bd3c5)
- [x] 1.3 Where libVLC is not there, cannot open the file, gives no picture within 1.5 s or breaks off, DirectShow plays the clip on from its place and the status line says so, once for a file. Mute, end and close of a libVLC clip (review 1). (af6f57d9, 00fbe5ce)
- [x] 2.1 LibVLCSharp 3.10.2 from its unchanged source in `LibVLCSharp\`, built for .NET 11, in `Axicultus.sln`; its licence goes beside the program. (fb775ff3, 27705eb1)
- [x] 2.2 libVLC 3.0.24 built by us from VideoLAN's source, all its libraries from source, in VideoLAN's own build image; result in `LibVLC\win-x64`, build scripts and recipe in `LibVLC\`; the NuGet package `VideoLAN.LibVLC.Windows` is gone. The build script was run once from start to end. (3837785e)
- [x] 3.1 Memory and handles measured: 200 sends in one process with each engine; the handle kinds; a bare LibVLCSharp program (`D:\claude-work\easislides\a142\leak`).
- [x] 3.2 The Semaphore lost for each play: `modules/audio_output/mmdevice.c` makes `init_passed` at each open and never destroys it (the stock build is for Windows before 8, where a VLC semaphore is a Windows handle). Patch `LibVLC\patches\0001-mmdevice-destroy-init-semaphore.patch`. Bare program, 60 plays: Semaphore +20 for each 20 plays with VideoLAN's binaries and with our build without the patch, level with the patch. 320 plays with the patch: handles 563-568, private bytes 202-224 MB from play 60 on (no rise). These figures are of earlier builds of the same source and patch; the build in `LibVLC\win-x64` is measured in 4.1.
- [ ] 3.3 The Section lost for each video played by DirectShow: origin, and a cure where the code is ours.
- [ ] 4.1 The real app on our libVLC build: harness ways `see` (2 clips x 20), `leak` (40 sends), `mute`; phases `a140` and `a141`.
- [ ] 4.2 The DirectShow repeat: at each repeat the picture stands until the next key picture (0.55 s to 5.3 s, also in fdae22bd). Not begun.
- [ ] 4.3 Independent review of the own-build change and of what came after review 1; findings closed.
- [ ] 4.4 Unit tests of the changed part (`MediaPageRulesTests`, DirectShow tests); Debug and Release of both apps build.
- [ ] 5.1 Join with main; the user's word before merge, push, Setup exe and install.
- [ ] 5.2 Try by hand in the installed Axicultuss: the church's own videos on the output monitor, first send after a fresh start, app exit while a clip plays.
