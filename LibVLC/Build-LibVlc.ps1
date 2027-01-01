# Builds our libVLC from VideoLAN's source and puts it into LibVLC\win-x64. See README.md.
# Needs WSL 2 with a distribution that has Docker (default name: Ubuntu).
param([string]$Distribution = 'Ubuntu')
$ErrorActionPreference = 'Stop'
$env:WSL_UTF8 = 1
$here = (Resolve-Path $PSScriptRoot).Path
$linux = '/mnt/' + $here.Substring(0, 1).ToLower() + ($here.Substring(2) -replace '\\', '/')
# (through sed: the checkout may have CRLF line ends)
wsl -d $Distribution -u root -- bash -c "sed 's/\r`$//' '$linux/build/build.sh' > /root/build-libvlc.sh && bash /root/build-libvlc.sh '$linux'"
if ($LASTEXITCODE -ne 0) { throw "libVLC build failed ($LASTEXITCODE)" }
