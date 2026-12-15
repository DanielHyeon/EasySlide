#Requires -Version 7.4
# Makes the decks of the editeddeck phase (a089 task 2.5) of both harnesses, before their runs, with the service preparation
# server's own code (EditedDecks\: pptx_edit's PptxEditor, its PowerPoint refit, score_deck_create). Writes only into
# %LOCALAPPDATA%\AxicultussHarness\editeddecks (emptied first): the decks and manifest.json, which the phases read and copy
# into their run's isolated work folder. The manifest also names the tool and the source copy: the editopen phase (a089
# task 3.0) runs the tool again, with the app open, on a copy of that source. The source deck is only read (copied first, never opened in PowerPoint): -Source,
# else AXI_EDITEDDECK_SOURCE, else the .pptx rows of the isolated copy's worship lists (iso.pristine, read only), in list
# order. Exit codes: 0 made, 15 PowerPoint is running, 12 no isolated copy (and no source given), 13 build failed,
# 1 the helper failed, 17 a PowerPoint the helper started is still running 60 s after it.
param([string[]]$Source = @())
trap { "SCRIPT ERROR: $_"; exit 41 }
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot\HarnessSafety.ps1"
$root = Get-HarnessRoot
$protected = Get-ProtectedFolders
Assert-HarnessRoot $root $protected

# The PowerPoint refit starts a PowerPoint of its own; it must never be the operator's.
$ppt = @(Get-Process POWERPNT -ErrorAction SilentlyContinue)
if ($ppt) { Stop-Guard 15 "PowerPoint is running ($(($ppt | ForEach-Object { "#$($_.Id)" }) -join ', ')); close it first" }

if (-not $Source -and $env:AXI_EDITEDDECK_SOURCE) { $Source = @($env:AXI_EDITEDDECK_SOURCE) }
if (-not $Source) {
    $lists = "$root\iso.pristine\work\Admin\WorshipLists\Json"
    if (-not (Test-Path -LiteralPath $lists)) { Stop-Guard 12 "no isolated copy's worship lists at $lists; give -Source" }
    $Source = @(foreach ($file in Get-ChildItem -LiteralPath $lists -Filter *.json -File | Sort-Object Name) {
        $doc = Get-Content -LiteralPath $file.FullName -Raw | ConvertFrom-Json
        foreach ($item in $doc.items) {
            if ($item.itemId -like 'P*' -and $item.title -like '*.pptx' -and (Test-Path -LiteralPath $item.title -PathType Leaf)) {
                "source candidate (list $($file.BaseName)): $($item.title)" | Write-Host
                $item.title
            }
        }
    }) | Select-Object -Unique
}
if (-not $Source) { Stop-Guard 12 'no source deck' }

$out = "$root\editeddecks"
Remove-HarnessTree $out $root $protected
[void][IO.Directory]::CreateDirectory($out)

$callerPath = $env:Path
try {
    $env:Path = [Environment]::GetEnvironmentVariable('Path', 'Machine') + ';' + [Environment]::GetEnvironmentVariable('Path', 'User')
    dotnet build "$PSScriptRoot\EditedDecks\EditedDecks.csproj" -c Debug -nologo -v quiet | Select-String -Pattern ' error ' | Select-Object -Unique -First 10
    if ($LASTEXITCODE -ne 0) { Stop-Guard 13 'the helper did not build' }
}
finally { $env:Path = $callerPath }

$exe = "$PSScriptRoot\EditedDecks\bin\Debug\net11.0-windows7.0\EditedDecks.exe"
& $exe $out @Source
$code = $LASTEXITCODE
# The helper waits for the PowerPoint it started to end; any PowerPoint now is the helper's (none ran before it).
$wait = [Diagnostics.Stopwatch]::StartNew()
while (@(Get-Process POWERPNT -ErrorAction SilentlyContinue).Count -gt 0 -and $wait.Elapsed.TotalSeconds -lt 60) { Start-Sleep -Milliseconds 500 }
$left = @(Get-Process POWERPNT -ErrorAction SilentlyContinue)
if ($left) { "FAIL: PowerPoint still running 60 s after the helper: #$(($left | ForEach-Object Id) -join ', #')"; exit 17 }
"helper exit=$code; no PowerPoint left; manifest: $out\manifest.json"
exit $code
