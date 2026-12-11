# The exit code of a WPF harness run, the worst first: 30 REAL DATA CHANGED (as Axicultuss), the driver's own (2 not an
# isolated copy, 3 hang, 5 unknown phase, -1 killed), 14 the run's PowerPoint still running, 1 a check or the run failed, 0 pass.
# The guards before the launch have their own (10 to 13).

# A failed check, or the run itself broken off. (The harness's check lines: "[AREA] <context> FAIL what".)
$FailLine = '^\S+ \[[^\]]+\] <[^>]*> FAIL\b|^\S+ \[(UNHANDLED-UI|UNHANDLED-DOMAIN|SCENARIO-ABORT|HANG|ABORT|CRASH|GALLERY-FAIL)\]'

function Get-RunExit([bool]$DataChanged, [int]$DriverExit, [bool]$OwnPowerPoint, [int]$Fails) {
    if ($DataChanged) { 30 } elseif ($DriverExit -ne 0) { $DriverExit } elseif ($OwnPowerPoint) { 14 } elseif ($Fails -gt 0) { 1 } else { 0 }
}

# The rule checked by itself (no run): . tools\AxicultusHarness\RunExit.ps1; Test-RunExit. Throws when the rule is broken.
function Test-RunExit {
    $cases = @(
        @($false, 0, $false, 0, 0), @($false, 0, $false, 2, 1), @($false, 0, $true, 2, 14), @($false, 5, $false, 1, 5),
        @($false, 3, $true, 1, 3), @($true, 0, $false, 0, 30), @($true, 5, $true, 9, 30))
    foreach ($c in $cases) {
        $got = Get-RunExit $c[0] $c[1] $c[2] $c[3]
        if ($got -ne $c[4]) { throw "exit rule: $($c -join ',') gives $got" }
    }
    $lines = @(
        @('06:01:05.227 [CAPTIONTAB] <captiontab live item> FAIL no item', $true), @('06:00:12.286 [A077] <a077 slides row on> FAIL View', $true),
        @('06:00:00.000 [HANG] <x> no progress for 90s; exiting', $true), @('06:00:00.000 [LIVEVIEW] <x> PASS the strip picture check fails a solid black', $false),
        @('06:00:50.397 [BINDING] <startup> MultiBinding failed', $false))
    foreach ($l in $lines) { if (($l[0] -cmatch $FailLine) -ne $l[1]) { throw "fail line: $($l[0])" } }
    'exit rule: ok'
}
