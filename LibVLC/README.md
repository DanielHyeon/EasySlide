# libVLC, our own build

Axicultuss plays the show's video files on the output monitor with libVLC (a142). The files in `win-x64\` are libVLC 3.0.24 for Windows x64, built here from VideoLAN's source with the patches in `patches\`. They are not VideoLAN's binaries and not the NuGet package `VideoLAN.LibVLC.Windows`.

The C# layer over it is in `..\LibVLCSharp\` (also built from source).

## What is in this folder

| Path | What |
|---|---|
| `win-x64\` | The build's result: `libvlc.dll`, `libvlccore.dll`, `plugins\`, `lua\`, `hrtfs\`. The program copies it to `libvlc\win-x64\` beside itself. |
| `patches\` | Our changes to VideoLAN's source, applied in the order of their names. |
| `build\build.sh`, `build\inside.sh` | The build. |
| `build\package-files.txt` | The file list of VideoLAN's package 3.0.24 (`build\x64`). Our build keeps the same files of `plugins\`, `lua\`, `hrtfs\` and the two DLLs. |
| `Build-LibVlc.ps1` | Starts the build from Windows. |

## Source

- VLC, git tag `3.0.24`, commit `6de05adcbaf2e8b85fe86aad4169393098628119`, from https://code.videolan.org/videolan/vlc (branch `3.0.x`). VideoLAN built its 3.0.24 from this commit: its DLLs say `3.0.24-rc1-0-g6de05adcba`.
- The libraries inside the plugins (ffmpeg and about 95 others) are built from source too. `contrib\src\*\SHA512SUMS` in VLC's tree checks each download.
- Compiler: VideoLAN's own build image for 3.0.24, `registry.videolan.org/vlc-debian-win64-3.0@sha256:b8e61c83d248cfb8fc3432d347f07f24de5a2ea6b0060cfe3053243e3674e6e7` (GCC 6.4.0, mingw-w64 14.0.0, binutils 2.27).
- Command: VideoLAN's release command `extras/package/win32/build.sh -r -l -a x86_64`, without `-b` (their crash reporter) and with `-i none` (no installer).

## Patches

| Patch | Why |
|---|---|
| `0001-mmdevice-destroy-init-semaphore.patch` | The audio output `mmdevice` made a Windows semaphore at each open and never closed it: one handle lost for each clip played. Measured with 60 plays: Semaphore +20 for each 20 plays before, level after. Not fixed in VideoLAN's `3.0.x` branch on 2026-12-31. |

## Build it again

Needs WSL 2 with a distribution that has Docker (`apt-get install docker.io git`), about 15 GB on the Linux disk and the network. About 10 minutes on 32 threads.

```powershell
pwsh LibVLC\Build-LibVlc.ps1            # -Distribution <name> when it is not "Ubuntu"
```

It replaces `win-x64\`. The log is `/srv/vlc/own/build.log` in the distribution; the debug symbols stay in `/srv/vlc/own/out/symbols` (about 620 MB, not in the repository). Keep the symbols of a build that is given out: a crash inside these DLLs cannot be read without them.

A new build is not the same bytes as the one before (build dates in the files).

## Licence

libVLC is under the GNU Lesser General Public License 2.1 or later. Some plugins in `win-x64\plugins` are under the GNU General Public License 2 or later, as their files say; VideoLAN's package holds the same ones. The notice for users is in `..\THIRD-PARTY-NOTICES.md`. The source of what we give out is the commit above plus `patches\`.
