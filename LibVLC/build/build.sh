#!/bin/bash
# Builds our libVLC. Runs in a WSL distribution as root, with Docker installed (apt-get install docker.io git).
# Started by Build-LibVlc.ps1. About 10 minutes on 32 threads; needs about 15 GB on the Linux disk and the network.
# The log is /srv/vlc/own/build.log. Each build's symbols and library sources are kept in /srv/vlc/kept/<UTC time> (about 1.1 GB).
set -e
LIBVLC=${1:?usage: build.sh <the LibVLC folder, as a Linux path>}
HERE=$LIBVLC/build
# VideoLAN's image of the 3.0.24 release job: GCC 6.4.0, mingw-w64 14.0.0, binutils 2.27
IMG=registry.videolan.org/vlc-debian-win64-3.0@sha256:b8e61c83d248cfb8fc3432d347f07f24de5a2ea6b0060cfe3053243e3674e6e7
W=/srv/vlc/own

service docker start >/dev/null 2>&1 || systemctl start docker
docker pull -q "$IMG"
mkdir -p "$W"
rm -rf "$W/patches"; mkdir "$W/patches"
# (the files may come from a Windows checkout with CRLF line ends)
sed 's/\r$//' "$HERE/inside.sh" > "$W/inside.sh"
sed 's/\r$//' "$HERE/package-files.txt" > "$W/package-files.txt"
for p in "$LIBVLC"/patches/*.patch; do sed 's/\r$//' "$p" > "$W/patches/$(basename "$p")"; done
chown 499:499 "$W"; chown -R 499:499 "$W/inside.sh" "$W/package-files.txt" "$W/patches"   # 499 = the image's user

set +e
docker run --rm --name vlc-own -v "$W:/work" -w /work "$IMG" bash /work/inside.sh > "$W/build.log" 2>&1
rc=$?
set -e
tail -n 3 "$W/build.log"
[ $rc -eq 0 ] || { echo "BUILD FAILED ($rc): see $W/build.log"; exit $rc; }

# What a later build would delete and no later build can make again: this build's symbols and the libraries' sources.
K=/srv/vlc/kept/$(date -u +%Y%m%d-%H%M%S)
mkdir -p "$K"
cp -R "$W/out/symbols" "$K/symbols"
cp -R "$W/vlc/contrib/tarballs" "$K/tarballs"

# The whole copy first, then the swap: a copy that fails must not leave half a folder for the program's build.
rm -rf "$LIBVLC/win-x64.new"
cp -R "$W/out/win-x64" "$LIBVLC/win-x64.new"
test "$(find "$LIBVLC/win-x64.new" -type f | wc -l)" = "$(find "$W/out/win-x64" -type f | wc -l)"
rm -rf "$LIBVLC/win-x64"
mv "$LIBVLC/win-x64.new" "$LIBVLC/win-x64"
{
    echo "libVLC 3.0.24, our own build, not VideoLAN's binaries (LibVLC/README.md in the program's source)"
    echo "built: $(date -u +%Y-%m-%dT%H:%M:%SZ)"
    echo "source: https://code.videolan.org/videolan/vlc commit $(sed -n 's/^COMMIT=\([0-9a-f]*\).*/\1/p' "$W/inside.sh")"
    echo "patches: $(cd "$W/patches" && ls | tr '\n' ' ')"
    echo "sha256:"
    ( cd "$W/out/win-x64" && sha256sum libvlc.dll libvlccore.dll plugins/audio_output/libmmdevice_plugin.dll )
    echo "symbols and library sources of this build: $K (in the WSL distribution that built it)"
} > "$LIBVLC/build-info.txt"
echo "BUILD DONE: $(find "$LIBVLC/win-x64" -type f | wc -l) files in $LIBVLC/win-x64; kept $K"
