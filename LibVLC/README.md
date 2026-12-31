# libVLC, our own build

Axicultuss plays the show's video files on the output monitor with libVLC (a142). The files in `win-x64\` are libVLC 3.0.24 for Windows x64, built here from VideoLAN's source with the patches in `patches\`. They are not VideoLAN's binaries and not the NuGet package `VideoLAN.LibVLC.Windows`.

The C# layer over it is in `..\LibVLCSharp\` (also built from source).

## What is in this folder

| Path | What |
|---|---|
| `win-x64\` | The build's result: `libvlc.dll`, `libvlccore.dll`, `plugins\`, `hrtfs\`. The program copies it to `libvlc\win-x64\` beside itself. |
| `patches\` | Our changes to VideoLAN's source, applied in the order of their names. |
| `build\build.sh`, `build\inside.sh` | The build. |
| `build\package-files.txt` | The file list of VideoLAN's package 3.0.24 (`build\x64`). Our build keeps the same files of `plugins\` and `hrtfs\` and the two DLLs, less the four plugins of that package whose files declare the GPL (`libx26410b`, `liblua`, `libdolby_surround_decoder`, `libheadphone_channel_mixer`) and Lua's scripts (`lua\`). A file play needs none of them. |
| `build-info.txt` | Which build `win-x64\` holds: time, source commit, patches, hashes, where its symbols are. Written by the build; goes out with the program. |
| `COPYING.LIB.txt`, `COPYING.txt` | VLC's licence texts (LGPL 2.1, GPL 2). They go out with the program. |
| `Build-LibVlc.ps1` | Starts the build from Windows. |

## Source

- VLC, git tag `3.0.24`, commit `6de05adcbaf2e8b85fe86aad4169393098628119`, from https://code.videolan.org/videolan/vlc (branch `3.0.x`). VideoLAN built its 3.0.24 from this commit: its DLLs say `3.0.24-rc1-0-g6de05adcba`.
- The libraries inside the plugins (ffmpeg and about 95 others) are built from source too. VLC's tree pins each one: an archive by `contrib\src\*\SHA512SUMS`, a git fetch (x264, fluidlite, tremor, postproc) by its commit.
- Compiler: VideoLAN's own build image for 3.0.24, `registry.videolan.org/vlc-debian-win64-3.0@sha256:b8e61c83d248cfb8fc3432d347f07f24de5a2ea6b0060cfe3053243e3674e6e7` (GCC 6.4.0, mingw-w64 14.0.0, binutils 2.27).
- Command: VideoLAN's release command `extras/package/win32/build.sh -r -l -a x86_64`, without `-b` (their crash reporter) and with `-i none` (no installer).

## Patches

| Patch | Why |
|---|---|
| `0001-mmdevice-destroy-init-semaphore.patch` | The audio output `mmdevice` made a Windows semaphore at each open and never closed it: one handle lost for each clip played. Measured with a bare LibVLCSharp program, 60 plays: Semaphore +20 for each 20 plays before (VideoLAN's binaries and our build alike), level after. The figures of the build in `win-x64\` are in `openspec/changes/a142-libvlc-for-show-video/tasks.md`. Not fixed in VideoLAN's `3.0.x` branch on 2026-12-31. |

## Build it again

Needs WSL 2 with a distribution that has Docker (`apt-get install docker.io git`), about 15 GB on the Linux disk and the network. About 10 minutes on 32 threads.

```powershell
pwsh LibVLC\Build-LibVlc.ps1            # -Distribution <name> when it is not "Ubuntu"
```

It replaces `win-x64\` and `build-info.txt`. The log is `/srv/vlc/own/build.log` in the distribution. Each build's debug symbols (about 620 MB) and the source archives of its libraries (about 500 MB) are copied to `/srv/vlc/kept/<UTC time>` in the distribution; `build-info.txt` names the folder. They are not in the repository. For a build that is given out, copy that folder to a safe place: a crash inside these DLLs cannot be read without the symbols, a later build cannot make them again, and the libraries' sources are what we must be able to hand over.

A new build is not the same bytes as the one before (build dates in the files).

## Licence

libVLC is under the GNU Lesser General Public License 2.1 or later. No plugin in `win-x64\plugins` declares the GPL in its file: the four of VideoLAN's package that do are left out. Some plugins that declare the LGPL use single source files with GPL headers (VLC's own source says which, for example the deinterlacer's `yadif.h`). Some libraries inside the plugins have other terms (GMP, Nettle, GnuTLS, live555, asdcplib: see `..\THIRD-PARTY-NOTICES.md`, which goes out with the program). The source of what we give out is the commit above plus `patches\` plus the libraries' source archives kept with the build.
