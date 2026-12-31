#!/bin/bash
# Runs inside VideoLAN's build image, in /work, as its user "videolan". Started by build.sh.
# Builds libVLC and all its libraries from source at the commit below, with the patches of /work/patches,
# and lays the result out in /work/out/win-x64 as the program needs it.
set -e
COMMIT=6de05adcbaf2e8b85fe86aad4169393098628119   # tag 3.0.24; the stock DLLs say 3.0.24-rc1-0-g6de05adcba
cd /work
git config --global core.autocrlf false
[ -d vlc/.git ] || git clone --branch 3.0.x https://code.videolan.org/videolan/vlc.git
cd vlc
git reset -q --hard
git clean -q -fdx -e contrib/tarballs   # (the libraries' source downloads stay: build.sh keeps them with each build)
git checkout -q "$COMMIT"
test "$(git rev-parse HEAD)" = "$COMMIT"
for p in /work/patches/*.patch; do git apply -v "$p"; done

# VideoLAN's release command without the crash reporter (-b) and without an installer (-i none).
# A first parallel run of the libraries can fail (libplacebo); build.sh then finishes them one by one.
./extras/package/win32/build.sh -r -l -i none -a x86_64
( cd win64 && make package-win-common )

D=/work/vlc/win64/vlc-3.0.24
O=/work/out/win-x64
SYM=/work/out/symbols
rm -rf /work/out; mkdir -p "$O" "$SYM"
cp -R "$D"/{libvlc.dll,libvlccore.dll,hrtfs,plugins} "$O/"

# Keep the files VideoLAN's own package for programs (VideoLAN.LibVLC.Windows) keeps: it leaves out the GUI and most GPL plugins.
( cd "$O" && find . -type f | sed 's#^\./##' | LC_ALL=C sort ) > /work/out/built.txt
# Less the four plugins of that package whose files declare the GPL (x264 10 bit encoder, Lua, Dolby surround decoder, headphone mixer)
# and Lua's scripts: a file play needs none of them.
grep -E '^(hrtfs/|plugins/|libvlc\.dll$|libvlccore\.dll$)' /work/package-files.txt \
    | grep -vE '^plugins/(codec/libx26410b|lua/liblua|audio_filter/libdolby_surround_decoder|audio_filter/libheadphone_channel_mixer)_plugin\.dll$' \
    | LC_ALL=C sort > /work/out/wanted.txt
LC_ALL=C comm -23 /work/out/built.txt /work/out/wanted.txt > /work/out/removed.txt
LC_ALL=C comm -13 /work/out/built.txt /work/out/wanted.txt > /work/out/missing.txt
while read -r f; do rm -f "$O/$f"; done < /work/out/removed.txt
find "$O" -type d -empty -delete

# Symbols beside, as VideoLAN's package-win-strip does. objcopy 2.27 breaks on two plugins; they are stripped without a symbol file.
find "$O" -type f -name '*.dll' | while read -r i; do
    s="$SYM/$(basename "$i").dbg"
    if x86_64-w64-mingw32-objcopy --only-keep-debug "$i" "$s" 2>/dev/null; then
        x86_64-w64-mingw32-objcopy --strip-all "$i"
        x86_64-w64-mingw32-objcopy --add-gnu-debuglink="$s" "$i"
    else
        rm -f "$s"
        x86_64-w64-mingw32-objcopy --strip-all "$i"
        echo "no symbol file: ${i#$O/}"
    fi
done

echo "files: $(find "$O" -type f | wc -l), left out: $(wc -l < /work/out/removed.txt), missing: $(wc -l < /work/out/missing.txt)"
if [ -s /work/out/missing.txt ]; then
    echo "MISSING, in VideoLAN's package and not built here:"; cat /work/out/missing.txt
    exit 1
fi
echo "INSIDE DONE"
