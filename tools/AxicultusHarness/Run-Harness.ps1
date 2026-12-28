# Runs the harness against a fresh mirror of the isolated copy. The guards follow the test-safety rules for the
# machine that holds the church's real data; never relax them.
param(
    [string]$Phases = 'windows',
    [string]$Name = 'run',
    [string]$Policy = 'cancel',
    [switch]$KeepState,
    [int]$PanelWidth = 0, # a118: the item settings panel's saved width at the start (a086, a086b again with 700)
    [string]$Root = "$env:LOCALAPPDATA\AxicultusHarness",
    [ValidateSet('Debug', 'Release')][string]$Configuration = 'Debug') # (Release: the a134 timings)
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot\RunExit.ps1"
$defaultWidthOnly = @($Phases -split '[,\s]+' | Where-Object { $_ -in 'gallery', 'liveview', 'a079set', 'a079kept' })
if ($PanelWidth -ne 0 -and $defaultWidthOnly) { "GUARD: -PanelWidth $PanelWidth with $($defaultWidthOnly -join ','): the a079 checks there measure the default width; run them without -PanelWidth; not launching"; exit 9 }
Add-Type -AssemblyName System.Windows.Forms
$screens = [System.Windows.Forms.Screen]::AllScreens
if ($screens.Count -lt 2) { "GUARD: only $($screens.Count) screen(s) present; not launching"; exit 10 }
$running = Get-Process | Where-Object { $_.ProcessName -match '^(Axicultus|Axicultuss|Easislides)$' }
if ($running) { "GUARD: app instance already running ($($running.ProcessName -join ',')); not launching"; exit 11 }
if (-not (Test-Path "$Root\iso.pristine\profile\.axicultus-isolated")) { "GUARD: no isolated copy at $Root; run New-IsolatedCopy.ps1 first"; exit 12 }

$env:Path = [Environment]::GetEnvironmentVariable('Path', 'Machine') + ';' + [Environment]::GetEnvironmentVariable('Path', 'User')
dotnet build "$PSScriptRoot\Harness.csproj" -c $Configuration -nologo -v quiet | Select-String -Pattern ' error ' | Select-Object -Unique -First 10
if ($LASTEXITCODE -ne 0) { 'BUILD FAILED; not launching'; exit 13 }

function Get-TreeHash($root) {
    # A folder that is gone must not read as an unchanged empty one.
    if (-not (Test-Path $root)) { return 'MISSING' }
    $files = Get-ChildItem $root -Recurse -File -Force -ErrorAction SilentlyContinue | Sort-Object FullName
    $sb = [Text.StringBuilder]::new()
    foreach ($f in $files) { [void]$sb.Append($f.FullName).Append('|').Append($f.Length).Append('|').Append($f.LastWriteTimeUtc.Ticks).Append("`n") }
    $bytes = [Text.Encoding]::UTF8.GetBytes($sb.ToString())
    ([BitConverter]::ToString([Security.Cryptography.SHA256]::HashData($bytes))).Replace('-', '').Substring(0, 16) + " ($($files.Count) files)"
}
# (%LOCALAPPDATA%\Axicultus: the app's error log and models; the driver points the log at logs\<Name>-errors, a072)
$real = @("$env:APPDATA\Axicultus", "$env:APPDATA\Axicultuss", 'C:\Axicultus', 'C:\Axicultuss', 'C:\EasiSlides', 'D:\예배자료', "$env:LOCALAPPDATA\Axicultus", "$env:LOCALAPPDATA\Axicultuss",
    "$env:LOCALAPPDATA\AxicultusLicence", # (a114; MISSING before the run must be MISSING after it)
    'HKCU\Software\Axicultuss', 'HKCU\Software\Axicultus', 'HKCU\Software\EasiSlides')
function Get-RegHash($key) {
    $values = reg query $key /s 2>$null
    if ($LASTEXITCODE -ne 0) { return 'MISSING' }
    ([BitConverter]::ToString([Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes($values -join "`n")))).Replace('-', '').Substring(0, 16)
}
function Get-RealHash($item) { if ($item -like 'HKCU\*') { Get-RegHash $item } else { Get-TreeHash $item } }
$before = $real | ForEach-Object { Get-RealHash $_ }
$pptBeforeIds = @(Get-Process POWERPNT -ErrorAction SilentlyContinue | ForEach-Object Id)
$pptBefore = $pptBeforeIds.Count

if (-not $KeepState) { robocopy "$Root\iso.pristine" "$Root\iso" /MIR /NFL /NDL /NJH /NJS /NP | Out-Null }
$log = "$Root\logs\$Name.log"
New-Item -ItemType Directory -Force "$Root\logs" | Out-Null
$exe = "$PSScriptRoot\bin\$Configuration\net11.0-windows7.0\Axicultus.Tests.exe"
$p = Start-Process -FilePath $exe -ArgumentList "`"$Root\iso\profile`"", "`"$Root\iso\work`"", "`"$log`"", $Phases, $Policy, "`"$Root\iso\licence`"", $PanelWidth -PassThru
if (-not $p.WaitForExit(900000)) { "TIMEOUT: killing harness"; $p.Kill() }
"exit=$($p.ExitCode) log=$log"

$dataChanged = $false
$after = $real | ForEach-Object { Get-RealHash $_ }
for ($i = 0; $i -lt $real.Count; $i++) { if ($before[$i] -ne $after[$i]) { $dataChanged = $true; "REAL DATA CHANGED: $($real[$i]) $($before[$i]) -> $($after[$i])" } else { "unchanged: $($real[$i]) $($after[$i])" } }
$left = @(Get-Process -ErrorAction SilentlyContinue | Where-Object { $_.ProcessName -match '^(Axicultus|Axicultus\.Tests)$' })
if ($left) { "LEFTOVER PROCESSES: " + (($left | ForEach-Object { "$($_.ProcessName)#$($_.Id)" }) -join ', ') }
# The PowerPoint the run started (not there before it) must be gone before the run ends: waited for up to 30 s, never
# killed (a PowerPoint that was there before is not the harness's either).
$pptWait = [Diagnostics.Stopwatch]::StartNew()
do {
    $pptOwn = @(Get-Process POWERPNT -ErrorAction SilentlyContinue | Where-Object { $pptBeforeIds -notcontains $_.Id })
    if ($pptOwn.Count -eq 0) { break }
    Start-Sleep -Milliseconds 500
} while ($pptWait.Elapsed.TotalSeconds -lt 30)
if ($pptOwn.Count -gt 0) { "FAIL: the run's PowerPoint still running after 30 s: " + (($pptOwn | ForEach-Object { "POWERPNT#$($_.Id)" }) -join ', ') }
elseif ($pptWait.Elapsed.TotalSeconds -ge 1) { "the run's PowerPoint exited $([int]$pptWait.Elapsed.TotalSeconds) s after the harness" }
$pptAfter = @(Get-Process POWERPNT -ErrorAction SilentlyContinue).Count
"POWERPNT before=$pptBefore after=$pptAfter"
$fails = if (Test-Path $log) { @(Select-String -LiteralPath $log -CaseSensitive -Pattern $FailLine) } else { @('no log') }
$exit = Get-RunExit -DataChanged $dataChanged -DriverExit $p.ExitCode -OwnPowerPoint ($pptOwn.Count -gt 0) -Fails $fails.Count
$notRun = if (Test-Path $log) { @(Select-String -LiteralPath $log -CaseSensitive -Pattern '> NOTE step not run') } else { @() }
$notRun | ForEach-Object { $_.Line }
"result: exit $exit ($($fails.Count) FAIL line(s), $($notRun.Count) step(s) not run, real data changed: $dataChanged, driver exit $($p.ExitCode))"
if ($exit -ne 0) { exit $exit }
$global:LASTEXITCODE = 0
