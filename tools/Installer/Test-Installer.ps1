# Self-test for Install.ps1 and the Setup exe. Runs on the dev PC under pwsh 7; every install run goes
# through Windows PowerShell 5.1 (powershell.exe -File Install.ps1) or the real exe, always with targets, backups,
# logs and shortcuts under -TestRoot (Install.ps1 -RequireUnder enforces it, and this script asserts it first).
param(
    [string]$TestRoot = (Join-Path $env:TEMP 'AxicultusInstallerTest'),
    # The real Setup exes to run; none named: the newest Axicultuss-Setup-*.exe and Axicultus-Setup-*.exe of artifacts\installer.
    [string[]]$Exe = @(),
    [switch]$SkipExe
)
$ErrorActionPreference = 'Stop'
$repo = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
$installPs1 = Join-Path $PSScriptRoot 'Install.ps1'
$ps51 = "$env:SystemRoot\System32\WindowsPowerShell\v1.0\powershell.exe"
$script:pass = 0; $script:fail = 0

$TestRoot = [IO.Path]::GetFullPath($TestRoot).TrimEnd('\')
if (-not $TestRoot.StartsWith([IO.Path]::GetTempPath(), [StringComparison]::OrdinalIgnoreCase)) { throw "TestRoot must be under $([IO.Path]::GetTempPath())" }
# Only a folder this test made (marker file) or an empty one is ever deleted.
$marker = Join-Path $TestRoot '.axicultus-installer-test'
if (Test-Path -LiteralPath $TestRoot) {
    if (-not (Test-Path -LiteralPath $marker) -and @(Get-ChildItem -LiteralPath $TestRoot -Force).Count) { throw "TestRoot $TestRoot exists, is not empty and was not made by this test: refusing to delete it" }
    Remove-Item -LiteralPath $TestRoot -Recurse -Force
}
[void][IO.Directory]::CreateDirectory($TestRoot)
[IO.File]::WriteAllText($marker, 'made by tools\Installer\Test-Installer.ps1')
# Spaces and Korean characters in every path the installer sees.
$base = Join-Path $TestRoot '설치 테스트 폴더'
[void][IO.Directory]::CreateDirectory($base)

function Check([bool]$ok, [string]$what) {
    if ($ok) { $script:pass++; Write-Host "PASS  $what" -ForegroundColor Green } else { $script:fail++; Write-Host "FAIL  $what" -ForegroundColor Red }
}
function Test-Under([string]$p, [string]$root) { [IO.Path]::GetFullPath($p).StartsWith($root.TrimEnd('\') + '\', [StringComparison]::OrdinalIgnoreCase) }
function Hash([string]$p) { (Get-FileHash -LiteralPath $p -Algorithm SHA256).Hash }
function Get-TreeHashes([string]$root) {
    $h = @{}
    if (Test-Path -LiteralPath $root) { foreach ($f in Get-ChildItem -LiteralPath $root -Recurse -File -Force) { $h[$f.FullName.Substring($root.Length + 1)] = Hash $f.FullName } }
    $h
}
function Write-Bytes([string]$p, [string]$text) { [void][IO.Directory]::CreateDirectory((Split-Path $p)); [IO.File]::WriteAllText($p, $text) }

# Child console input code page, so answers piped to Read-Host decode correctly (Korean answers).
$cpProbe = & $ps51 -NoProfile -Command '[Console]::InputEncoding.CodePage'  # only reads a property, works with any PSModulePath
$stdinEncoding = [Text.Encoding]::GetEncoding([int]"$cpProbe".Trim())

$pathArgs = '-AxicultussTarget', '-AxicultusTarget', '-ShortcutDir', '-RequireUnder', '-DotnetRoot'
function Assert-SafeArgs([string[]]$a, [string]$case) {
    if ($a -notcontains '-RequireUnder') { throw "test bug: no -RequireUnder in $case" }
    for ($i = 0; $i -lt $a.Count - 1; $i++) {
        if ($pathArgs -contains $a[$i] -and -not (Test-Under $a[$i + 1] $TestRoot)) { throw "test bug: $($a[$i]) $($a[$i + 1]) is outside the test root" }
    }
    foreach ($req in '-AxicultussTarget', '-AxicultusTarget', '-ShortcutDir') { if ($a -notcontains $req) { throw "test bug: $req missing in $case" } }
}

function Invoke-Proc([string]$file, [string[]]$argList, [hashtable]$envVars, [string]$stdin, [int]$timeoutSec = 600) {
    $psi = [Diagnostics.ProcessStartInfo]::new($file)
    foreach ($x in $argList) { $psi.ArgumentList.Add($x) }
    foreach ($k in $envVars.Keys) { $psi.Environment[$k] = $envVars[$k] }
    # As from Explorer: a PSModulePath inherited from pwsh 7 breaks cmdlets in Windows PowerShell 5.1.
    [void]$psi.Environment.Remove('PSModulePath')
    $psi.UseShellExecute = $false
    $psi.WorkingDirectory = $TestRoot
    $redirect = $file -eq $ps51
    if ($redirect) {
        $psi.RedirectStandardInput = $true; $psi.RedirectStandardOutput = $true; $psi.RedirectStandardError = $true
        $psi.StandardInputEncoding = $stdinEncoding
    }
    $p = [Diagnostics.Process]::Start($psi)
    if ($redirect) {
        $out = $p.StandardOutput.ReadToEndAsync(); $err = $p.StandardError.ReadToEndAsync()
        if ($stdin) { $p.StandardInput.Write($stdin) }
        $p.StandardInput.Close()
    }
    if (-not $p.WaitForExit($timeoutSec * 1000)) { $p.Kill($true); throw "timeout: $file" }
    $o = ''; if ($redirect) { $o = $out.Result + $err.Result }
    [pscustomobject]@{ Code = $p.ExitCode; Out = $o }
}

# The exe is started from a Windows PowerShell launched through WMI (outside this tool's job object), which sets the
# variables and starts it, as an operator would from a cmd window. (The IExpress stub of before a109 needed that: inside a
# job object it did not wait for its command; Win32_ProcessStartup.EnvironmentVariables failed the same way.)
function Start-OutsideJob([string]$exePath, [hashtable]$envVars, [int]$timeoutSec = 900) {
    $resultFile = Join-Path $TestRoot "launch-$([guid]::NewGuid().ToString('N')).txt"
    $q = { param($s) "'" + $s.Replace("'", "''") + "'" }
    $body = @("`$psi = New-Object Diagnostics.ProcessStartInfo($(& $q $exePath))", '$psi.UseShellExecute = $false', "[void]`$psi.EnvironmentVariables.Remove('PSModulePath')")
    foreach ($k in $envVars.Keys) { $body += "`$psi.EnvironmentVariables[$(& $q $k)] = $(& $q $envVars[$k])" }
    $body += '$p = [Diagnostics.Process]::Start($psi)', '$p.WaitForExit()', "[IO.File]::WriteAllText($(& $q $resultFile), [string]`$p.ExitCode)"
    $enc = [Convert]::ToBase64String([Text.Encoding]::Unicode.GetBytes($body -join "`n"))
    $r = Invoke-CimMethod -ClassName Win32_Process -MethodName Create -Arguments @{ CommandLine = "`"$ps51`" -NoProfile -NonInteractive -WindowStyle Hidden -EncodedCommand $enc" }
    if ($r.ReturnValue -ne 0) { throw "Win32_Process.Create failed ($($r.ReturnValue))" }
    $launcher = Get-Process -Id $r.ProcessId -ErrorAction SilentlyContinue
    if ($launcher -and -not $launcher.WaitForExit($timeoutSec * 1000)) { $launcher.Kill($true); throw "timeout: $exePath" }
    if (-not (Test-Path -LiteralPath $resultFile)) { throw "launcher wrote no exit code for $exePath" }
    $code = [int](Get-Content -LiteralPath $resultFile -Raw)
    Remove-Item -LiteralPath $resultFile
    [pscustomobject]@{ Code = $code; Out = '' }
}
function Get-Log([string]$caseRoot) {
    $f = @(Get-ChildItem -LiteralPath (Join-Path $caseRoot 'LocalAppData\AxicultusSetup') -Filter *.log -File -ErrorAction SilentlyContinue | Sort-Object LastWriteTime)
    if ($f.Count) { Get-Content -LiteralPath $f[-1].FullName -Raw -Encoding UTF8 } else { '' }
}

function New-Case([string]$name) {
    $c = Join-Path $base $name
    [void][IO.Directory]::CreateDirectory((Join-Path $c 'LocalAppData'))
    $c
}

# Runs Install.ps1 from a package folder under Windows PowerShell 5.1, as the double-click would.
# -BadTargets: the targets in $extra are deliberately invalid (relative, a drive root); -RequireUnder still applies.
function Invoke-Install([string]$caseRoot, [string]$pkg, [string[]]$extra, [string]$stdin = '', [hashtable]$moreEnv = @{}, [switch]$NoTargets, [switch]$BadTargets) {
    $a = @('-RequireUnder', $caseRoot, '-ShortcutDir', (Join-Path $caseRoot 'Desktop'), '-DotnetRoot', (Join-Path $caseRoot 'dotnet'))
    if (-not $NoTargets) { $a += @('-AxicultussTarget', (Join-Path $caseRoot 'Axicultuss'), '-AxicultusTarget', (Join-Path $caseRoot 'Axicultus')) }
    $a += $extra
    if (-not $BadTargets) { Assert-SafeArgs $a $caseRoot }
    $envVars = @{ LOCALAPPDATA = (Join-Path $caseRoot 'LocalAppData'); AXTEST_DOTNET = (Join-Path $caseRoot 'dotnet'); AXTEST_STUB_LOG = (Join-Path $caseRoot 'stub.log') }
    foreach ($k in $moreEnv.Keys) { $envVars[$k] = $moreEnv[$k] }
    # Two runs within one second write the same log file: the earlier run's text must not be read as this one's.
    Remove-Item -Path (Join-Path $caseRoot 'LocalAppData\AxicultusSetup\*.log') -ErrorAction SilentlyContinue
    $r = Invoke-Proc $ps51 (@('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', (Join-Path $pkg 'Install.ps1')) + $a) $envVars $stdin
    $r | Add-Member Log (Get-Log $caseRoot)
    $r
}

function New-FakeDotnet([string]$caseRoot, [switch]$Empty) {
    $d = Join-Path $caseRoot 'dotnet\shared'
    [void][IO.Directory]::CreateDirectory($d)
    if (-not $Empty) { foreach ($fw in 'Microsoft.NETCore.App', 'Microsoft.WindowsDesktop.App', 'Microsoft.AspNetCore.App') { [void][IO.Directory]::CreateDirectory("$d\$fw\11.0.0") } }
}

# Fake package with the same layout as the real one: payload\<App>, runtimes\ (stub installers), manifest.txt.
# -Apps: the apps the package holds (a112: one Setup exe an app). -CommitTime: the time that orders packages (a113).
function New-FakePackage([string]$dir, [string]$version, [hashtable]$extraFiles = @{}, [string[]]$Apps = @('Axicultuss', 'Axicultus'), [long]$CommitTime = 0) {
    $files = [ordered]@{
        'payload\Axicultuss\Axicultuss.exe' = "Axicultuss exe $version"
        'payload\Axicultuss\Axicultuss.dll' = "Axicultuss dll $version"
        'payload\Axicultuss\ko\Axicultuss.resources.dll' = "ko $version"
        'payload\Axicultuss\runtimes\win-x64\native\n.dll' = "native $version"
        'payload\Axicultus\Axicultus.exe' = "Axicultus exe $version"
        'payload\Axicultus\Axicultus.dll' = "Axicultus dll $version"
        'payload\Axicultus\Sys\AudioExtensions.txt' = "sys template $version"
        'payload\Axicultus\Assets\a.png' = "asset $version"
        'models\Singing\model.int8.onnx' = "singing model $version"
        'models\Singing\tokens.txt' = "tokens $version"
        'models\Kiwi\0.25.0\kiwi.dll' = "kiwi dll $version"
        'models\Kiwi\0.25.0\ready' = '0.25.0'
        'models\Engines\homr-1.0.0\python\Lib\site.py' = "engine lib $version"
        'models\Engines\homr-1.0.0\python\python.exe' = "engine exe $version"
        'fonts\Axitest-Face.otf' = "font $version"
        'mcpdata\backgrounds\bg-01.jpg' = "background $version"
        'mcpdata\service-prep.json' = '{"hymnFolder":"Q:\\없는 폴더\\찬송가","scoreEngine":"axicultus"}'
        'mcpserver\Axicultus.Mcp.exe' = "server exe $version"
        'mcpserver\Axicultus.Mcp.dll' = "server dll $version"
        'mcpserver\Recipes\01.주일예배.md' = "recipe text $version"
        'mcpserver\Recipes\01.주일예배.json' = "{`"tablesContaining`":[`"words $version`"],`"editableFiles`":[]}"
    }
    foreach ($k in $extraFiles.Keys) { $files[$k] = $extraFiles[$k] }
    foreach ($k in @($files.Keys)) { $part = $k.Split('\'); if ($part[0] -eq 'payload' -and $Apps -notcontains $part[1]) { $files.Remove($k) } }
    foreach ($k in $files.Keys) { Write-Bytes (Join-Path $dir $k) $files[$k] }
    $stub = @'
@echo off
echo %~n0 %*>>"%AXTEST_STUB_LOG%"
if "%AXTEST_STUB_CREATE%"=="1" mkdir "%AXTEST_DOTNET%\shared\FW1\11.0.9"
if "%AXTEST_STUB_CREATE%"=="1" if not "FW2"=="" mkdir "%AXTEST_DOTNET%\shared\FW2\11.0.9"
exit /b %AXTEST_STUB_EXIT%
'@
    Write-Bytes (Join-Path $dir 'runtimes\desktop-stub.cmd') ($stub.Replace('FW1', 'Microsoft.NETCore.App').Replace('FW2', 'Microsoft.WindowsDesktop.App') -replace "`r?`n", "`r`n")
    Write-Bytes (Join-Path $dir 'runtimes\aspnet-stub.cmd') ($stub.Replace('FW1', 'Microsoft.AspNetCore.App').Replace('if not "FW2"=="" mkdir "%AXTEST_DOTNET%\shared\FW2\11.0.9"', 'rem') -replace "`r?`n", "`r`n")
    $lines = @("info`tcommit`ttest$version", "info`tclean`tTrue", "info`tbuilt`ttest",
        "runtime`tMicrosoft.NETCore.App`truntimes\desktop-stub.cmd", "runtime`tMicrosoft.WindowsDesktop.App`truntimes\desktop-stub.cmd", "runtime`tMicrosoft.AspNetCore.App`truntimes\aspnet-stub.cmd")
    if ($CommitTime) { $lines += "info`tcommitTime`t$CommitTime" }
    foreach ($f in Get-ChildItem -LiteralPath $dir -Recurse -File) { $lines += "file`t$(Hash $f.FullName)`t$($f.Length)`t$($f.FullName.Substring($dir.Length + 1))" }
    [IO.File]::WriteAllLines((Join-Path $dir 'manifest.txt'), $lines)
    Copy-Item -LiteralPath $installPs1 -Destination $dir
}

function Test-PayloadInstalled([string]$pkg, [string]$app, [string]$dst, [switch]$SkipSys) {
    $src = Join-Path $pkg "payload\$app"
    $bad = 0; $n = 0
    foreach ($f in Get-ChildItem -LiteralPath $src -Recurse -File) {
        $rel = $f.FullName.Substring($src.Length + 1)
        if ($SkipSys -and $rel.StartsWith('Sys\')) { continue }
        $n++
        $t = Join-Path $dst $rel
        if (-not (Test-Path -LiteralPath $t) -or (Hash $t) -ne (Hash $f.FullName)) { $bad++ }
    }
    ($n -gt 0 -and $bad -eq 0)
}

$pkg = Join-Path $base '패키지 v2'
New-FakePackage $pkg 'v2'
$noStubs = @{ AXTEST_STUB_EXIT = '0'; AXTEST_STUB_CREATE = '1' }

# ---- 1. Fresh install: Axicultuss into a missing folder, Axicultus into an empty one; runtimes present -> skipped.
$c = New-Case '1 새 설치'; New-FakeDotnet $c
[void][IO.Directory]::CreateDirectory((Join-Path $c 'Axicultus'))
$r = Invoke-Install $c $pkg @('-Yes') -moreEnv $noStubs
Check ($r.Code -eq 0) "fresh: exit 0 (got $($r.Code))"
Check (Test-PayloadInstalled $pkg 'Axicultuss' (Join-Path $c 'Axicultuss')) 'fresh: Axicultuss (missing folder) has every payload file, hashes equal'
Check (Test-PayloadInstalled $pkg 'Axicultus' (Join-Path $c 'Axicultus')) 'fresh: Axicultus (empty folder) has every payload file incl. Sys, hashes equal'
$ws = New-Object -ComObject WScript.Shell
foreach ($app in 'Axicultuss', 'Axicultus') {
    $lnk = Join-Path $c "Desktop\$app.lnk"
    Check ((Test-Path -LiteralPath $lnk) -and $ws.CreateShortcut($lnk).TargetPath -eq (Join-Path $c "$app\$app.exe")) "fresh: shortcut $app.lnk points at the installed exe"
}
Check ($r.Log -match '새로 설치됨\] Axicultuss' -and $r.Log -match '새로 설치됨\] Axicultus\r?\n') 'fresh: summary says freshly installed for both'
Check ($r.Log -match '데이터는 들어 있지 않습니다') 'fresh: Axicultuss data-not-included note'
Check ($r.Log -match 'Microsoft.AspNetCore.App : 설치되어 있음' -and -not (Test-Path (Join-Path $c 'stub.log'))) 'runtime present: detected and skipped, no installer run'
Check ($r.Log -notmatch 'answer:') '-Yes: no prompt'
# The package's model files (the singing recognizer's, Kiwi) go to the user's %LOCALAPPDATA%\Axicultus\<Name>.
function Test-ModelsInstalled([string]$pkg, [string]$caseRoot) {
    $src = Join-Path $pkg 'models'; $bad = 0; $n = 0
    foreach ($f in Get-ChildItem -LiteralPath $src -Recurse -File) {
        $n++
        $t = Join-Path (Join-Path $caseRoot 'LocalAppData\Axicultus') $f.FullName.Substring($src.Length + 1)
        if (-not (Test-Path -LiteralPath $t) -or (Hash $t) -ne (Hash $f.FullName)) { $bad++ }
    }
    ($n -gt 0 -and $bad -eq 0)
}
Check ((Test-ModelsInstalled $pkg $c) -and $r.Log -match '\[완료\] 인식 모델과 악보 엔진: 파일 6 개 복사' -and -not @(Get-ChildItem -LiteralPath (Join-Path $c 'LocalAppData\Axicultus') -Recurse -Filter *.part).Count) 'fresh: model and engine files copied to the user''s Axicultus folder, hashes equal, no .part left'
# (a109) A font goes into the user's font folder; without a registry root (a test run) its name is not written anywhere.
$fontHere = Join-Path $c 'LocalAppData\Microsoft\Windows\Fonts\Axitest-Face.otf'
Check ((Test-Path -LiteralPath $fontHere) -and (Hash $fontHere) -eq (Hash (Join-Path $pkg 'fonts\Axitest-Face.otf')) -and $r.Log -match '글꼴 \(악보의 ''모던'' 모양\): Axitest Face' -and $r.Log -match '\[완료\] 글꼴 설치: Axitest Face') 'fresh: the font copied into the user''s font folder, hash equal, planned and reported'

# ---- 2. Update over an older tree with data folders, a stale file, a log; Axicultus has its own Sys.
$c = New-Case '2 업데이트'; New-FakeDotnet $c
$old = Join-Path $base '패키지 v1'; New-FakePackage $old 'v1'
foreach ($app in 'Axicultuss', 'Axicultus') {
    $dst = Join-Path $c $app
    Copy-Item -LiteralPath (Join-Path $old "payload\$app") -Destination $dst -Recurse
    Write-Bytes "$dst\old-plugin.dll" 'stale file from an older version'
    Write-Bytes "$dst\Axicultus_Debug.log" 'old log'
    Write-Bytes "$dst\Admin\Songs.db" ([guid]::NewGuid().ToString() * 50)
    Write-Bytes "$dst\HolyBibles\KJV.db" 'bible'
    Write-Bytes "$dst\User Images\사진 1.jpg" 'jpg'
    Write-Bytes "$dst\Media\a.mp4" 'mp4'
}
Write-Bytes (Join-Path $c 'Axicultus\Sys\AudioExtensions.txt') 'church edited sys file'
Remove-Item -LiteralPath (Join-Path $c 'Axicultuss\ko') -Recurse
# Models already at the user's folder: one the same as the package's (kept as it is), one cut short (replaced).
$sameModel = Join-Path $c 'LocalAppData\Axicultus\Singing\tokens.txt'; Write-Bytes $sameModel 'tokens v2'
$modelStamp = [datetime]::new(2020, 1, 2, 3, 4, 5, [DateTimeKind]::Utc); (Get-Item -LiteralPath $sameModel).LastWriteTimeUtc = $modelStamp
Write-Bytes (Join-Path $c 'LocalAppData\Axicultus\Singing\model.int8.onnx') 'cut short'
$dataBefore = @{}; foreach ($app in 'Axicultuss', 'Axicultus') { foreach ($d in 'Admin', 'HolyBibles', 'User Images', 'Media', 'Sys') { $p = Join-Path $c "$app\$d"; if (Test-Path $p) { $dataBefore["$app\$d"] = Get-TreeHashes $p } } }
$logBefore = Hash (Join-Path $c 'Axicultuss\Axicultus_Debug.log')
$r = Invoke-Install $c $pkg @('-Yes') -moreEnv $noStubs
Check ($r.Code -eq 0) "update: exit 0 (got $($r.Code))"
Check (Test-PayloadInstalled $pkg 'Axicultuss' (Join-Path $c 'Axicultuss')) 'update: Axicultuss program files equal the payload (missing ko folder restored)'
Check (Test-PayloadInstalled $pkg 'Axicultus' (Join-Path $c 'Axicultus') -SkipSys) 'update: Axicultus program files equal the payload'
$same = $true; foreach ($k in $dataBefore.Keys) { $now = Get-TreeHashes (Join-Path $c $k); if ((($now.Keys | Sort-Object) -join '|') -ne (($dataBefore[$k].Keys | Sort-Object) -join '|')) { $same = $false }; foreach ($f in $dataBefore[$k].Keys) { if ($now[$f] -ne $dataBefore[$k][$f]) { $same = $false } } }
Check $same 'update: data folders (and the existing Sys) byte-identical'
Check ((Get-Content -LiteralPath (Join-Path $c 'Axicultus\Sys\AudioExtensions.txt') -Raw) -eq 'church edited sys file') 'update: existing WPF Sys not overwritten'
Check ((Test-Path (Join-Path $c 'Axicultuss\old-plugin.dll')) -and (Hash (Join-Path $c 'Axicultuss\Axicultus_Debug.log')) -eq $logBefore) 'update: stale extra file kept, target log untouched'
$bk = @(Get-ChildItem -LiteralPath (Join-Path $c 'LocalAppData\AxicultussDeployBackup') -Directory -ErrorAction SilentlyContinue)
Check ($bk.Count -eq 1 -and (Get-Content -LiteralPath (Join-Path $bk[0].FullName 'Axicultuss.exe') -Raw) -eq 'Axicultuss exe v1' -and (Test-Path (Join-Path $bk[0].FullName 'old-plugin.dll')) -and (Test-Path (Join-Path $bk[0].FullName 'runtimes\win-x64\native\n.dll')) -and -not (Test-Path (Join-Path $bk[0].FullName 'Admin'))) 'update: backup holds the old program files and no data folder'
Check (@(Get-ChildItem -LiteralPath (Join-Path $c 'LocalAppData\AxicultusDeployBackup') -Directory -ErrorAction SilentlyContinue).Count -eq 1) 'update: Axicultus backup made'
Check ($r.Log -match '업데이트 완료\] Axicultuss' -and $r.Log -match '데이터 폴더 그대로임' -and $r.Log -match 'Sys 폴더는 이미 있어') 'update: summary says updated, data unchanged, Sys kept'
Check (-not (Test-Path (Join-Path $c 'Desktop'))) 'update: no shortcut made'
Check ($r.Log -match '데이터 폴더 상태 기록 중  \(이 창을 닫지 마세요\)' -and $r.Log -match '이전 프로그램 파일 백업 중' -and $r.Log -match '프로그램 파일 복사 중' -and $r.Log -match '설치된 파일 확인 중') 'update: each long step announced with the do-not-close line'
Check ($r.Log -match '설치 계획 ---  \(프로그램 버전: 커밋 testv2, 빌드 test\)') 'plan shows the package commit and build date'
Check ((Test-ModelsInstalled $pkg $c) -and (Get-Item -LiteralPath $sameModel).LastWriteTimeUtc -eq $modelStamp -and $r.Log -match '인식 모델 \(찬양 ''자동'' 넘김, 악보 가사 띄어쓰기\): 파일 3개' -and $r.Log -match '악보 엔진 \(악보 읽기 homr, 악보 그리기 MuseScore\): 파일 2개' -and $r.Log -match '\[완료\] 인식 모델과 악보 엔진: 파일 5 개 복사') 'update: a model file cut short is replaced, one already right is left as it is, the missing ones arrive'

# ---- 2b. Models all there already: nothing copied, said so. A model that cannot be replaced: reported, apps installed.
$c = New-Case '2b 모델 있음'; New-FakeDotnet $c
Copy-Item -LiteralPath (Join-Path $pkg 'models') -Destination (Join-Path $c 'LocalAppData\Axicultus') -Recurse
$r = Invoke-Install $c $pkg @('-Yes') -moreEnv $noStubs
Check ($r.Code -eq 0 -and $r.Log -match '이미 있음 - 건너뜀' -and $r.Log -match '\[확인\] 인식 모델과 악보 엔진은 이미 있었습니다' -and $r.Log -notmatch '인식 모델과 악보 엔진 복사 중') "models present: skipped and said so (exit $($r.Code))"
$c = New-Case '2c 모델 잠김'; New-FakeDotnet $c
$locked = Join-Path $c 'LocalAppData\Axicultus\Singing\model.int8.onnx'; Write-Bytes $locked 'held open by another program'
$hold = [IO.File]::Open($locked, 'Open', 'Read', 'Read')
try { $r = Invoke-Install $c $pkg @('-Yes') -moreEnv $noStubs } finally { $hold.Dispose() }
Check ($r.Code -ne 0 -and $r.Log -match '\[실패\] 인식 모델' -and (Test-Path (Join-Path $c 'LocalAppData\Axicultus\Kiwi\0.25.0\kiwi.dll')) -and -not (Test-Path (Join-Path $c 'LocalAppData\Axicultus\Kiwi\0.25.0\ready')) -and -not (Test-Path (Join-Path $c 'LocalAppData\Axicultus\Engines\homr-1.0.0\python\python.exe')) -and $r.Log -match '새로 설치됨\] Axicultuss' -and (Test-PayloadInstalled $pkg 'Axicultuss' (Join-Path $c 'Axicultuss')) -and (Get-Content -LiteralPath $locked -Raw) -eq 'held open by another program' -and -not (Test-Path -LiteralPath "$locked.part")) "model cannot be replaced: reported, apps installed, old file whole, no .part, Kiwi's ready mark and the engine's program not set (exit $($r.Code))"
# ---- 2d. (a109) With a registry root a font's name goes into its font list; a face already listed is left alone.
$c = New-Case '2d 글꼴 목록'; New-FakeDotnet $c
$regTest = 'HKCU:\Software\AxicultusInstallerTest'
if (Test-Path -LiteralPath $regTest) { Remove-Item -LiteralPath $regTest -Recurse }
try {
    $r = Invoke-Install $c $pkg @('-Yes', '-RegistryRoot', $regTest) -moreEnv $noStubs
    $listed = (Get-ItemProperty -LiteralPath "$regTest\Microsoft\Windows NT\CurrentVersion\Fonts" -ErrorAction SilentlyContinue).'Axitest Face (TrueType)'
    Check ($r.Code -eq 0 -and $listed -eq (Join-Path $c 'LocalAppData\Microsoft\Windows\Fonts\Axitest-Face.otf')) "font: listed under the given registry root with its file (exit $($r.Code))"
    Remove-Item -LiteralPath (Join-Path $c 'LocalAppData\AxicultusSetup') -Recurse
    $r = Invoke-Install $c $pkg @('-Yes', '-RegistryRoot', $regTest) -moreEnv $noStubs
    Check ($r.Code -eq 0 -and $r.Log -match "글꼴 \(악보의 '모던' 모양\): 이미 있음" -and $r.Log -notmatch '\[완료\] 글꼴') "font: a face already listed is left alone (exit $($r.Code))"
} finally { Remove-Item -LiteralPath $regTest -Recurse -ErrorAction SilentlyContinue }

# ---- 3. Update of the WPF app whose target has no Sys: Sys is created.
$c = New-Case '3 Sys 없음'; New-FakeDotnet $c
Copy-Item -LiteralPath (Join-Path $old 'payload\Axicultus') -Destination (Join-Path $c 'Axicultus') -Recurse
Remove-Item -LiteralPath (Join-Path $c 'Axicultus\Sys') -Recurse
$r = Invoke-Install $c $pkg @('-Yes', '-Apps', 'Axicultus') -moreEnv $noStubs
Check ($r.Code -eq 0 -and (Get-Content -LiteralPath (Join-Path $c 'Axicultus\Sys\AudioExtensions.txt') -Raw) -eq 'sys template v2') "update without Sys: Sys created from the payload (exit $($r.Code))"
Check (-not (Test-Path (Join-Path $c 'Axicultuss'))) '-Apps Axicultus: Axicultuss left alone'

# ---- 4. Non-empty folder without the exe is refused; the other app still installs and both are reported.
$c = New-Case '4 설치 폴더 아님'; New-FakeDotnet $c
Write-Bytes (Join-Path $c 'Axicultuss\문서.txt') 'someone else''s folder'
$r = Invoke-Install $c $pkg @('-Yes') -moreEnv $noStubs
Check ($r.Code -ne 0) "not an install folder: nonzero exit (got $($r.Code))"
Check (@(Get-ChildItem -LiteralPath (Join-Path $c 'Axicultuss') -Recurse -Force).Count -eq 1) 'not an install folder: folder untouched'
Check ($r.Log -match '건너뜀\] Axicultuss' -and $r.Log -match '새로 설치됨\] Axicultus' -and (Test-PayloadInstalled $pkg 'Axicultus' (Join-Path $c 'Axicultus'))) 'not an install folder: other app installed, both in summary'

# ---- 5. A blocking process (harmless dummy under the test root) refuses the whole run.
$c = New-Case '5 실행 중'; New-FakeDotnet $c
$dummy = Join-Path $c 'AxTestDummy.exe'
Copy-Item "$env:SystemRoot\System32\ping.exe" $dummy
$dp = Start-Process -FilePath $dummy -ArgumentList '-n', '120', '127.0.0.1' -WindowStyle Hidden -PassThru
try { $r = Invoke-Install $c $pkg @('-Yes', '-ExtraBlockingProcess', 'AxTestDummy') -moreEnv $noStubs } finally { Stop-Process -Id $dp.Id -Force -ErrorAction SilentlyContinue }
Check ($r.Code -ne 0 -and $r.Log -match '실행 중인 프로그램이 있습니다: AxTestDummy') "app running: refused naming the process (exit $($r.Code))"
Check (-not (Test-Path (Join-Path $c 'Axicultuss')) -and -not (Test-Path (Join-Path $c 'Axicultus'))) 'app running: nothing installed'

# ---- 6. Damaged package (one payload byte changed) is refused before anything is copied.
$c = New-Case '6 손상'; New-FakeDotnet $c
$dmg = Join-Path $c '손상된 패키지'
Copy-Item -LiteralPath $pkg -Destination $dmg -Recurse
$victim = Join-Path $dmg 'payload\Axicultus\Axicultus.dll'
$bytes = [IO.File]::ReadAllBytes($victim); $bytes[3] = $bytes[3] -bxor 1; [IO.File]::WriteAllBytes($victim, $bytes)
$r = Invoke-Install $c $dmg @('-Yes') -moreEnv $noStubs
Check ($r.Code -ne 0 -and $r.Log -match '손상되었습니다' -and $r.Log -match '내용 다름: payload\\Axicultus\\Axicultus.dll') "damaged package: refused, names the file (exit $($r.Code))"
Check (-not (Test-Path (Join-Path $c 'Axicultuss')) -and -not (Test-Path (Join-Path $c 'Axicultus')) -and -not (Test-Path (Join-Path $c 'LocalAppData\AxicultussDeployBackup'))) 'damaged package: nothing copied'

# ---- 7. Runtimes missing (fake dotnet root): the stub installers run and their exit codes are handled.
foreach ($rt in @(
        @{ Name = '7a 런타임 0'; Exit = '0'; Create = '1'; Ok = $true; Expect = '런타임 설치됨' }
        @{ Name = '7b 런타임 3010'; Exit = '3010'; Create = '1'; Ok = $true; Expect = '다시 시작해 주세요' }
        @{ Name = '7c 런타임 여전히 없음'; Exit = '0'; Create = '0'; Ok = $false; Expect = '설치 후에도 없음' }
        @{ Name = '7d 런타임 1603'; Exit = '1603'; Create = '1'; Ok = $false; Expect = '코드 1603\)\. 자세한 내용은 %TEMP%' }
        @{ Name = '7e 런타임 1602'; Exit = '1602'; Create = '1'; Ok = $false; Expect = '코드 1602: 관리자 확인 창' }
        @{ Name = '7f 런타임 1618'; Exit = '1618'; Create = '1'; Ok = $false; Expect = '코드 1618: 다른 설치가 진행 중' })) {
    $c = New-Case $rt.Name; New-FakeDotnet $c -Empty
    $r = Invoke-Install $c $pkg @('-Yes') -moreEnv @{ AXTEST_STUB_EXIT = $rt.Exit; AXTEST_STUB_CREATE = $rt.Create }
    $stubLog = ''; if (Test-Path (Join-Path $c 'stub.log')) { $stubLog = Get-Content -LiteralPath (Join-Path $c 'stub.log') -Raw }
    $installed = Test-Path (Join-Path $c 'Axicultuss\Axicultuss.exe')
    if ($rt.Ok) {
        Check ($r.Code -eq 0 -and $installed -and $r.Log -match $rt.Expect) "runtime stub exit $($rt.Exit): success, apps installed (exit $($r.Code))"
        Check (@([regex]::Matches($stubLog, 'desktop-stub /install /quiet /norestart')).Count -eq 1 -and @([regex]::Matches($stubLog, 'aspnet-stub /install /quiet /norestart')).Count -eq 1) "runtime stub exit $($rt.Exit): each installer run once with /install /quiet /norestart"
    } else {
        Check ($r.Code -ne 0 -and -not $installed -and $r.Log -match $rt.Expect) "runtime stub exit $($rt.Exit) create $($rt.Create): failure reported, apps not installed (exit $($r.Code))"
    }
}

# ---- 8. Confirmation prompt without -Yes (answers through stdin).
foreach ($q in @(
        @{ In = "`r`n"; Go = $true; Name = 'Enter' }
        @{ In = "ㅛ`r`n"; Go = $true; Name = 'ㅛ' }
        @{ In = "예`r`n"; Go = $true; Name = '예' }
        @{ In = "뭐`r`nY`r`n"; Go = $true; Name = 'unknown then Y' }
        @{ In = "ㅜ`r`n"; Go = $false; Name = 'ㅜ' }
        @{ In = "아니오`r`n"; Go = $false; Name = '아니오' }
        @{ In = "maybe`r`nno`r`n"; Go = $false; Name = 'unknown then no' }
        @{ In = ''; Go = $false; Name = 'end of input' })) {
    $c = New-Case "8 질문 $($q.Name)"; New-FakeDotnet $c
    $r = Invoke-Install $c $pkg @() -stdin $q.In -moreEnv $noStubs
    $installed = Test-Path (Join-Path $c 'Axicultuss\Axicultuss.exe')
    $asks = @([regex]::Matches($r.Log, 'answer:')).Count
    $want = 1; if ($q.Name -like 'unknown*') { $want = 2 }
    if ($q.Go) { Check ($r.Code -eq 0 -and $installed -and $asks -eq $want) "prompt '$($q.Name)': continues ($asks answer(s), exit $($r.Code))" }
    else { Check ($r.Code -ne 0 -and -not $installed -and $r.Log -match '취소했습니다' -and $asks -eq $want) "prompt '$($q.Name)': cancels, nothing installed ($asks answer(s), exit $($r.Code))" }
}

# ---- 9. The guard itself: a target outside -RequireUnder is refused before anything happens.
$c = New-Case '9 가드'; New-FakeDotnet $c
$outside = Join-Path $TestRoot 'outside\Axicultuss'
$r = Invoke-Install $c $pkg @('-PlanOnly', '-AxicultussTarget', $outside, '-AxicultusTarget', (Join-Path $c 'Axicultus')) -NoTargets
Check ($r.Code -ne 0 -and $r.Out -match 'RequireUnder' -and -not (Test-Path (Split-Path $outside))) "guard: outside target refused, nothing created (exit $($r.Code))"

# ---- 10. -PlanOnly changes nothing.
$c = New-Case '10 계획만'; New-FakeDotnet $c -Empty
$r = Invoke-Install $c $pkg @('-PlanOnly') -moreEnv @{ AXTEST_STUB_EXIT = '0'; AXTEST_STUB_CREATE = '1' }
Check ($r.Code -eq 0 -and $r.Log -match '계획만 표시' -and -not (Test-Path (Join-Path $c 'Axicultuss')) -and -not (Test-Path (Join-Path $c 'LocalAppData\Axicultus')) -and -not (Test-Path (Join-Path $c 'stub.log'))) "plan only: nothing installed, no model copied, no runtime installer run (exit $($r.Code))"

# Snapshot of every file under a folder (relative path -> hash), for "byte-identical to before" checks.
function Get-Snapshot([string]$dir) { $h = Get-TreeHashes $dir; ($h.Keys | Sort-Object | ForEach-Object { "$_=$($h[$_])" }) -join "`n" }
function New-OldInstall([string]$caseRoot, [string]$app) {
    $dst = Join-Path $caseRoot $app
    Copy-Item -LiteralPath (Join-Path $old "payload\$app") -Destination $dst -Recurse
    Write-Bytes "$dst\Admin\Songs.db" 'songs'
    Write-Bytes "$dst\HolyBibles\KJV.db" 'bible'
    $dst
}

# ---- 12. Update whose copy fails half-way (a target file held open, read sharing only): put back from the backup.
$c = New-Case '12 복사 실패 되돌림'; New-FakeDotnet $c
$dst = New-OldInstall $c 'Axicultuss'
$snap = Get-Snapshot $dst
$hold = [IO.File]::Open((Join-Path $dst 'runtimes\win-x64\native\n.dll'), 'Open', 'Read', 'Read')
try { $r = Invoke-Install $c $pkg @('-Yes', '-Apps', 'Axicultuss') -moreEnv $noStubs } finally { $hold.Dispose() }
Check ($r.Code -ne 0 -and $r.Log -match '\[실패\] Axicultuss' -and $r.Log -match '복사 실패 \(robocopy 코드') "copy fails: status failed, robocopy error reported (exit $($r.Code))"
Check ($r.Log -match '바뀌었다가 원래대로 되돌렸습니다') 'copy fails: summary says changed, then put back'
Check ((Get-Snapshot $dst) -eq $snap) 'copy fails: program files and data byte-identical to before'

# ---- 13. Update whose backup fails (a root file held open exclusively): nothing changed, no backup left behind.
$c = New-Case '13 백업 실패'; New-FakeDotnet $c
$dst = New-OldInstall $c 'Axicultuss'
$snap = Get-Snapshot $dst
$hold = [IO.File]::Open((Join-Path $dst 'Axicultuss.dll'), 'Open', 'Read', 'None')
try { $r = Invoke-Install $c $pkg @('-Yes', '-Apps', 'Axicultuss') -moreEnv $noStubs } finally { $hold.Dispose() }
Check ($r.Code -ne 0 -and $r.Log -match '백업 실패' -and $r.Log -match '결과: 아무것도 바꾸지 않았습니다' -and $r.Log -notmatch '되돌렸습니다') "backup fails: says nothing was changed (exit $($r.Code))"
Check ((Get-Snapshot $dst) -eq $snap -and -not @(Get-ChildItem -LiteralPath (Join-Path $c 'LocalAppData\AxicultussDeployBackup') -Force -ErrorAction SilentlyContinue).Count -and $r.Log -notmatch '백업 폴더:') 'backup fails: target untouched, incomplete backup removed and not offered'

# ---- 14. Fresh install whose copy fails (target folder denies writing): says the folder holds an incomplete copy.
$c = New-Case '14 새 설치 실패'; New-FakeDotnet $c
$dst = Join-Path $c 'Axicultuss'; [void][IO.Directory]::CreateDirectory($dst)
$me = [Security.Principal.WindowsIdentity]::GetCurrent().Name
icacls $dst /deny "${me}:(WD,AD)" | Out-Null
try { $r = Invoke-Install $c $pkg @('-Yes', '-Apps', 'Axicultuss') -moreEnv $noStubs } finally { icacls $dst /remove:d $me | Out-Null }
Check ($r.Code -ne 0 -and $r.Log -match '설치가 덜 된 파일이 남아 있습니다') "fresh copy fails: says the folder holds an incomplete copy (exit $($r.Code))"

# ---- 15. The OCR helper by its real name (a harmless dummy under the test root) blocks; the default list is complete.
$c = New-Case '15 OCR 도우미'; New-FakeDotnet $c
$dummy = Join-Path $c 'Axicultus.Ocr.exe'
Copy-Item "$env:SystemRoot\System32\ping.exe" $dummy
$dp = Start-Process -FilePath $dummy -ArgumentList '-n', '120', '127.0.0.1' -WindowStyle Hidden -PassThru
try { $r = Invoke-Install $c $pkg @('-Yes') -moreEnv $noStubs } finally { Stop-Process -Id $dp.Id -Force -ErrorAction SilentlyContinue }
Check ($r.Code -ne 0 -and $r.Log -match '실행 중인 프로그램이 있습니다: Axicultus\.Ocr' -and -not (Test-Path (Join-Path $c 'Axicultuss'))) "OCR helper running: refused naming Axicultus.Ocr (exit $($r.Code))"
Check ($r.Log -match '실행 중이면 설치하지 않는 프로그램: Axicultuss, Axicultus, Easislides, Axicultus\.Ocr') 'default blocking list holds all four names'

# ---- 16. Not enough free space (injected value): stops before changing anything.
$c = New-Case '16 공간 부족'; New-FakeDotnet $c
$dst = New-OldInstall $c 'Axicultuss'
$snap = Get-Snapshot $dst
$r = Invoke-Install $c $pkg @('-Yes', '-TestFreeSpaceMB', '0') -moreEnv $noStubs
Check ($r.Code -ne 0 -and $r.Log -match '디스크 공간이 부족합니다' -and (Get-Snapshot $dst) -eq $snap -and -not (Test-Path (Join-Path $c 'Axicultus')) -and -not (Test-Path (Join-Path $c 'LocalAppData\AxicultussDeployBackup'))) "low free space: refused, nothing changed (exit $($r.Code))"

# ---- 17. Targets that are not absolute paths with a drive letter and a folder are refused first.
foreach ($bt in 'Axicultuss', 'D:\') {
    $c = New-Case "17 잘못된 폴더 $($bt.Replace('\', '_').Replace(':', ''))"; New-FakeDotnet $c
    $r = Invoke-Install $c $pkg @('-Yes', '-AxicultussTarget', $bt, '-AxicultusTarget', (Join-Path $c 'Axicultus')) -moreEnv $noStubs -NoTargets -BadTargets
    Check ($r.Code -ne 0 -and $r.Out -match '드라이브 문자로 시작하는 전체 경로' -and -not (Test-Path (Join-Path $TestRoot 'Axicultuss')) -and -not (Test-Path (Join-Path $c 'Axicultus'))) "target '$bt' refused before anything (exit $($r.Code))"
}

# ---- 18. A payload with a data-folder name is refused for that app; the other app installs.
$c = New-Case '18 데이터 폴더 이름'; New-FakeDotnet $c
$badPkg = Join-Path $c '나쁜 패키지'; New-FakePackage $badPkg 'v2' @{ 'payload\Axicultuss\Admin\x.txt' = 'must never ship' }
$r = Invoke-Install $c $badPkg @('-Yes') -moreEnv $noStubs
Check ($r.Code -ne 0 -and $r.Log -match '패키지에 데이터 폴더 이름이 있습니다: Admin' -and -not (Test-Path (Join-Path $c 'Axicultuss')) -and (Test-Path (Join-Path $c 'Axicultus\Axicultus.exe'))) "data-folder name in payload: that app refused, other installed (exit $($r.Code))"

# ---- 19. Exe layout without the exe: Install.ps1 beside package.zip; leaked work-* folders from earlier runs go.
$c = New-Case '19 zip 경로'; New-FakeDotnet $c
$flat = Join-Path $c '임시 압축 폴더'; [void][IO.Directory]::CreateDirectory($flat)
$zipSrc = Join-Path $c 'zipsrc'; Copy-Item -LiteralPath $pkg -Destination $zipSrc -Recurse; Remove-Item -LiteralPath (Join-Path $zipSrc 'Install.ps1')
[IO.Compression.ZipFile]::CreateFromDirectory($zipSrc, (Join-Path $flat 'package.zip'))
Copy-Item -LiteralPath $installPs1 -Destination $flat
Write-Bytes (Join-Path $c 'LocalAppData\AxicultusSetup\work-20000101-000000\junk.txt') 'leaked'
Write-Bytes (Join-Path $c 'LocalAppData\AxicultusSetup\keep-me\note.txt') 'not ours to delete'
$r = Invoke-Install $c $flat @('-Yes') -moreEnv $noStubs
Check ($r.Code -eq 0 -and $r.Log -match '설치 파일을 푸는 중' -and (Test-PayloadInstalled $pkg 'Axicultuss' (Join-Path $c 'Axicultuss'))) "package.zip path: expanded and installed (exit $($r.Code))"
Check (-not @(Get-ChildItem -LiteralPath (Join-Path $c 'LocalAppData\AxicultusSetup') -Directory -Filter 'work-*').Count -and (Test-Path (Join-Path $c 'LocalAppData\AxicultusSetup\keep-me\note.txt'))) 'work folders: this run''s and a leaked one removed, other folders kept'

# ---- 20. A new PC (a085): the base data fills the missing data folders (an empty one too), the base settings go in
# with the install folders written into them. A PC with settings keeps them; an update fills only a missing folder.
$seedPkg = Join-Path $base '패키지 기본'
New-FakePackage $seedPkg 'v2' @{
    'basedata\Axicultuss\Admin\Database\AxicultusDb.db' = 'songs db'
    'basedata\Axicultuss\HolyBibles\개역개정.ebx' = 'bible'
    'basedata\Axicultus\Admin\Database\EasiSlidesDb.db' = 'wpf songs db'
    'baseprofile\Axicultuss\settings.json' = '{"config":{"root_directory":{"kind":"String","value":"{{AXICULTUSS}}\\"},"media_dir":{"kind":"String","value":"{{AXICULTUSS}}\\Media\\"}}}'
    'baseprofile\Axicultuss\caption-style.json' = '{"Camera":true}'
    'baseprofile\Axicultus\settings.json' = '{"General":{"WorkingFolder":"{{AXICULTUS}}"}}'
}
[void][IO.Directory]::CreateDirectory((Join-Path $seedPkg 'basedata\Axicultuss\Media'))
$c = New-Case '20 새 PC'; New-FakeDotnet $c
$r = Invoke-Install $c $seedPkg @('-Yes') -moreEnv $noStubs
Check ($r.Code -eq 0) "new PC: exit 0 (got $($r.Code))"
$ok = $true
foreach ($rel in 'Axicultuss\Admin\Database\AxicultusDb.db', 'Axicultuss\HolyBibles\개역개정.ebx', 'Axicultus\Admin\Database\EasiSlidesDb.db') {
    $t = Join-Path $c $rel; $s = Join-Path $seedPkg ('basedata\' + $rel)
    if (-not (Test-Path -LiteralPath $t) -or (Hash $t) -ne (Hash $s)) { $ok = $false }
}
Check ($ok -and (Test-Path -LiteralPath (Join-Path $c 'Axicultuss\Media') -PathType Container) -and $r.Log -match '기본 데이터 넣음') 'new PC: base data in both apps'' folders, hashes equal, the empty Media folder too'
$ss = Join-Path $c 'Roaming\Axicultuss\settings.json'; $ws2 = Join-Path $c 'Roaming\Axicultus\settings.json'
$sj = if (Test-Path -LiteralPath $ss) { Get-Content -LiteralPath $ss -Raw | ConvertFrom-Json } else { $null }
$wj = if (Test-Path -LiteralPath $ws2) { Get-Content -LiteralPath $ws2 -Raw | ConvertFrom-Json } else { $null }
Check ($sj.config.root_directory.value -eq (Join-Path $c 'Axicultuss\') -and $sj.config.media_dir.value -eq (Join-Path $c 'Axicultuss\Media\') -and $wj.General.WorkingFolder -eq (Join-Path $c 'Axicultus') -and (Test-Path (Join-Path $c 'Roaming\Axicultuss\caption-style.json')) -and $r.Log -match '\[완료\] 기본 설정') "new PC: base settings in, the install folders written into them (root '$($sj.config.root_directory.value)')"

$c = New-Case '20b 설정 있음'; New-FakeDotnet $c
Write-Bytes (Join-Path $c 'Roaming\Axicultus\settings.json') '{"General":{"WorkingFolder":"D:\\Own"}}'
$r = Invoke-Install $c $seedPkg @('-Yes') -moreEnv $noStubs
Check ($r.Code -eq 0 -and -not (Test-Path (Join-Path $c 'Roaming\Axicultuss')) -and (Get-Content -LiteralPath (Join-Path $c 'Roaming\Axicultus\settings.json') -Raw) -match 'Own' -and $r.Log -match '이 PC의 설정이 있어 그대로') "a PC with settings: none put in for either app, its own kept (exit $($r.Code))"

$c = New-Case '20c 업데이트 빈 폴더'; New-FakeDotnet $c
Copy-Item -LiteralPath (Join-Path $pkg 'payload\Axicultuss') -Destination (Join-Path $c 'Axicultuss') -Recurse
Write-Bytes (Join-Path $c 'Axicultuss\Admin\Database\AxicultusDb.db') 'this PC''s own songs'
$r = Invoke-Install $c $seedPkg @('-Yes', '-Apps', 'Axicultuss') -moreEnv $noStubs
Check ($r.Code -eq 0 -and (Get-Content -LiteralPath (Join-Path $c 'Axicultuss\Admin\Database\AxicultusDb.db') -Raw) -eq 'this PC''s own songs' -and (Test-Path (Join-Path $c 'Axicultuss\HolyBibles\개역개정.ebx')) -and $r.Log -match '데이터 폴더 그대로임') "update: a missing data folder filled, the PC's own Admin untouched, data check passes (exit $($r.Code))"

# ---- 21. The service preparation server (a089): its folder in the user's LocalAppData, its recipes in the working folder.
function Test-ServerInstalled([string]$pkg, [string]$caseRoot) {
    $want = Get-TreeHashes (Join-Path $pkg 'mcpserver'); $got = Get-TreeHashes (Join-Path $caseRoot 'LocalAppData\AxicultusMcpServer')
    $want.Count -gt 0 -and $want.Count -eq $got.Count -and -not @($want.Keys | Where-Object { $got[$_] -ne $want[$_] }).Count
}
function Get-ServerFolders([string]$caseRoot) { @(Get-ChildItem -LiteralPath (Join-Path $caseRoot 'LocalAppData') -Directory -Filter 'AxicultusMcpServer*' | ForEach-Object Name) }
function Set-WorkFolder([string]$caseRoot, [string]$folder) { Write-Bytes (Join-Path $caseRoot 'Roaming\Axicultuss\settings.json') (@{ config = @{ root_directory = @{ kind = 'String'; value = "$folder\" } } } | ConvertTo-Json -Depth 5) }
$recipeRel = 'Admin\Mcp\recipes\01.주일예배'
$c = New-Case '21 서버 새로'; New-FakeDotnet $c; Set-WorkFolder $c (Join-Path $c 'Axicultuss')
$r = Invoke-Install $c $pkg @('-Yes') -moreEnv $noStubs
Check ($r.Code -eq 0 -and (Test-ServerInstalled $pkg $c) -and (Get-ServerFolders $c).Count -eq 1 -and $r.Log -match '\[완료\] 예배 준비 서버' -and $r.Log -match 'MCP_연결_방법\.md') "server: installed whole, no leftover folder, told how to connect (exit $($r.Code))"
Check ((Get-Content -LiteralPath (Join-Path $c "Axicultuss\$recipeRel.md") -Raw) -eq 'recipe text v2' -and (Test-Path -LiteralPath (Join-Path $c "Axicultuss\$recipeRel.json"))) 'server: recipes put into the working folder'
Check ((Get-Content -LiteralPath (Join-Path $c 'Axicultuss\Admin\Mcp\backgrounds\bg-01.jpg') -Raw) -eq 'background v2' -and (Test-Path -LiteralPath (Join-Path $c 'Axicultuss\Admin\Mcp\service-prep.json')) -and $r.Log -match '배경 그림과 service-prep\.json: 파일 2 개를 넣음' -and $r.Log -match 'service-prep\.json 의 hymnFolder 폴더가 이 PC에 없습니다: Q:\\없는 폴더') 'server data: backgrounds and service-prep.json put into Admin\Mcp, the missing hymn folder named'
Write-Bytes (Join-Path $c 'Axicultuss\Admin\Mcp\service-prep.json') '{"scoreEngine":"musescore"}'
# The same package again, the PC's own recipe changed meanwhile: nothing replaced.
Write-Bytes (Join-Path $c "Axicultuss\$recipeRel.json") '{ "tablesContaining": [ "words v2" ], "editableFiles": ["D:\\own.txt"], "serviceFolder": "D:\\own", "redesignFiles": ["D:\\own.pptx"] }'
Remove-Item -LiteralPath (Join-Path $c 'LocalAppData\AxicultusSetup') -Recurse
$r = Invoke-Install $c $pkg @('-Yes') -moreEnv $noStubs
Check ($r.Code -eq 0 -and $r.Log -match '이미 같은 버전입니다' -and (Get-ServerFolders $c).Count -eq 1 -and (Get-Content -LiteralPath (Join-Path $c "Axicultuss\$recipeRel.json") -Raw) -match 'own\.txt' -and $r.Log -notmatch '설치 파일의 것과 다릅니다') "server: same version left as it is, the PC's recipe kept, its own file paths no difference (exit $($r.Code))"
Check ((Get-Content -LiteralPath (Join-Path $c 'Axicultuss\Admin\Mcp\service-prep.json') -Raw) -eq '{"scoreEngine":"musescore"}' -and $r.Log -match '배경 그림과 service-prep\.json: 파일 0 개를 넣음' -and $r.Log -notmatch 'hymnFolder 폴더') 'server data: the PC''s own service-prep.json kept'

# An older server and an older recipe text; the working folder is another one, named by the app's settings.
$c = New-Case '21b 서버 업데이트'; New-FakeDotnet $c
$own = Join-Path $c '교회 작업 폴더'
Write-Bytes (Join-Path $own "$recipeRel.md") 'the church''s own text'
Set-WorkFolder $c $own
Copy-Item -LiteralPath (Join-Path $old 'mcpserver') -Destination (Join-Path $c 'LocalAppData\AxicultusMcpServer') -Recurse
Write-Bytes (Join-Path $c 'LocalAppData\AxicultusMcpServer\gone.dll') 'a file the new version no longer has'
$r = Invoke-Install $c $pkg @('-Yes') -moreEnv $noStubs
$kept = @(Get-ServerFolders $c | Where-Object { $_ -like '*.old-*' })
Check ($r.Code -eq 0 -and (Test-ServerInstalled $pkg $c) -and $kept.Count -eq 1 -and (Test-Path -LiteralPath (Join-Path $c "LocalAppData\$($kept[0])\gone.dll"))) "server update: replaced whole, the old folder kept (exit $($r.Code))"
Check ((Get-Content -LiteralPath (Join-Path $own "$recipeRel.md") -Raw) -eq 'the church''s own text' -and (Test-Path -LiteralPath (Join-Path $own "$recipeRel.json")) -and -not (Test-Path (Join-Path $c 'Axicultuss\Admin')) -and $r.Log -match '설치 파일의 것과 다릅니다: 01\.주일예배\.md') 'server update: recipes go to the folder the settings name, only the missing one; the differing text is named'

# The PC's recipe settings with other table words than the package's: named too (the agent reads the bulletin by them).
Write-Bytes (Join-Path $own "$recipeRel.json") '{"tablesContaining":["words v1"],"editableFiles":[]}'
# ... and a recipe folder that takes no file: said so, the server goes in all the same.
Remove-Item -LiteralPath (Join-Path $own "$recipeRel.md")
Remove-Item -LiteralPath (Join-Path $c 'LocalAppData\AxicultusMcpServer') -Recurse
$recipes = Split-Path (Join-Path $own $recipeRel)
icacls $recipes /deny "${me}:(WD,AD)" | Out-Null
try { $r = Invoke-Install $c $pkg @('-Yes') -moreEnv $noStubs } finally { icacls $recipes /remove:d $me | Out-Null }
Check ($r.Code -ne 0 -and $r.Log -match '\[실패\] 대응표' -and $r.Log -match '\[완료\] 예배 준비 서버' -and (Test-ServerInstalled $pkg $c)) "server: recipes cannot be written, said so, the server installed (exit $($r.Code))"
$r = Invoke-Install $c $pkg @('-Yes') -moreEnv $noStubs
Check ($r.Code -eq 0 -and $r.Log -match '설치 파일의 것과 다릅니다: 01\.주일예배\.json' -and (Get-Content -LiteralPath (Join-Path $own "$recipeRel.json") -Raw) -match 'words v1' -and -not @(Get-ChildItem -LiteralPath $recipes -Filter *.part).Count) "server: recipe settings with other table words are named and kept (exit $($r.Code))"

# Claude runs the server (a harmless dummy from its folder): nothing is changed; with -NoServer the apps alone go in.
$c = New-Case '21c 서버 실행 중'; New-FakeDotnet $c; Set-WorkFolder $c (Join-Path $c 'Axicultuss')
$dummy = Join-Path $c 'LocalAppData\AxicultusMcpServer\Axicultus.Mcp.exe'
[void][IO.Directory]::CreateDirectory((Split-Path $dummy)); Copy-Item "$env:SystemRoot\System32\ping.exe" $dummy
$snap = Get-Snapshot (Split-Path $dummy)
$dp = Start-Process -FilePath $dummy -ArgumentList '-n', '300', '127.0.0.1' -WindowStyle Hidden -PassThru
try {
    $r = Invoke-Install $c $pkg @('-Yes') -moreEnv $noStubs
    Check ($r.Code -ne 0 -and $r.Log -match '실행 중인 프로그램이 있습니다: Axicultus\.Mcp \(Claude' -and -not (Test-Path (Join-Path $c 'Axicultuss'))) "server in use: refused, naming it and Claude, nothing installed (exit $($r.Code))"
    $r = Invoke-Install $c $pkg @('-Yes', '-NoServer') -moreEnv $noStubs
    Check ($r.Code -eq 0 -and $r.Log -notmatch '예배 준비 서버' -and (Test-PayloadInstalled $pkg 'Axicultuss' (Join-Path $c 'Axicultuss')) -and -not (Test-Path (Join-Path $c 'Axicultuss\Admin')) -and (Get-Snapshot (Split-Path $dummy)) -eq $snap -and (Get-ServerFolders $c).Count -eq 1) "-NoServer: apps installed beside a running server, the server and the recipes left alone (exit $($r.Code))"
} finally { Stop-Process -Id $dp.Id -Force -ErrorAction SilentlyContinue }
# (a112) With the WPF app alone the server goes in too, and its recipes into the working folder that app's settings
# name. Not with a refused app, not with -PlanOnly; settings that cannot be read: no guess.
$c = New-Case '21d WPF 앱만'; New-FakeDotnet $c
$r = Invoke-Install $c $pkg @('-Yes', '-Apps', 'Axicultus') -moreEnv $noStubs
Check ($r.Code -eq 0 -and (Test-ServerInstalled $pkg $c) -and $r.Log -match 'Axicultus 대응표: 넣지 않았습니다' -and $r.Log -match '--app Axicultus' -and -not (Test-Path (Join-Path $c 'Axicultus\Admin'))) "server: put in with Axicultus alone; no settings yet, so no recipes and said so, told of --app (exit $($r.Code))"
$wpfOwn = Join-Path $c 'WPF 작업 폴더'; [void][IO.Directory]::CreateDirectory($wpfOwn)
Write-Bytes (Join-Path $c 'Roaming\Axicultus\settings.json') (@{ SchemaVersion = 1; General = @{ WorkingFolder = $wpfOwn } } | ConvertTo-Json -Depth 5)
$r = Invoke-Install $c $pkg @('-Yes', '-Apps', 'Axicultus') -moreEnv $noStubs
Check ($r.Code -eq 0 -and (Test-Path -LiteralPath (Join-Path $wpfOwn "$recipeRel.md")) -and (Get-Content -LiteralPath (Join-Path $wpfOwn "$recipeRel.md") -Raw) -eq 'recipe text v2' -and (Test-Path -LiteralPath (Join-Path $wpfOwn 'Admin\Mcp\backgrounds\bg-01.jpg')) -and -not (Test-Path (Join-Path $c 'Axicultus\Admin')) -and -not (Test-Path (Join-Path $c 'Axicultuss'))) "server: Axicultus' recipes and data go to the folder its own settings name (exit $($r.Code))"
$c = New-Case '21d2 거절'; New-FakeDotnet $c
Write-Bytes (Join-Path $c 'Axicultuss\문서.txt') 'someone else''s folder'
$r = Invoke-Install $c $pkg @('-Yes', '-Apps', 'Axicultuss') -moreEnv $noStubs
Check (-not (Get-ServerFolders $c).Count -and @(Get-ChildItem -LiteralPath (Join-Path $c 'Axicultuss') -Recurse -Force).Count -eq 1) 'server: not put in when the only app is refused'
$c = New-Case '21e 계획만'; New-FakeDotnet $c; Set-WorkFolder $c (Join-Path $c 'Axicultuss')
$r = Invoke-Install $c $pkg @('-PlanOnly') -moreEnv $noStubs
Check ($r.Code -eq 0 -and $r.Log -match '예배 준비 서버 \(Claude용\)' -and $r.Log -match '에 없는 것만 넣습니다' -and -not (Get-ServerFolders $c).Count) "server: named in the plan, nothing put in by -PlanOnly (exit $($r.Code))"
$c = New-Case '21f 설정 깨짐'; New-FakeDotnet $c
Write-Bytes (Join-Path $c 'Roaming\Axicultuss\settings.json') '{ not json'
$r = Invoke-Install $c $pkg @('-Yes') -moreEnv $noStubs
Check ($r.Code -eq 0 -and (Test-ServerInstalled $pkg $c) -and -not (Test-Path (Join-Path $c 'Axicultuss\Admin')) -and $r.Log -match '대응표: 넣지 않았습니다') "server: unreadable settings, no recipes put anywhere and said so (exit $($r.Code))"

# The settings name a folder on a drive that is not there: the update must go on (Join-Path throws on such a drive in 5.1).
$gone = @('Z', 'Y', 'X', 'W', 'V', 'U', 'T', 'S', 'R', 'Q' | Where-Object { -not (Test-Path "${_}:\") })[0]
$c = New-Case '21g 드라이브 없음'; New-FakeDotnet $c; Set-WorkFolder $c "${gone}:\Axicultuss"
$r = Invoke-Install $c $pkg @('-Yes') -moreEnv $noStubs
Check ($r.Code -eq 0 -and (Test-ServerInstalled $pkg $c) -and (Test-PayloadInstalled $pkg 'Axicultuss' (Join-Path $c 'Axicultuss')) -and -not (Test-Path (Join-Path $c 'Axicultuss\Admin')) -and $r.Log -match '대응표: 넣지 않았습니다') "server: working folder on a missing drive, apps and server installed, no recipes and said so (exit $($r.Code))"

# ---- 22. (a112) One Setup exe an app: a package installs the apps it holds, with no -Apps; an app it does not hold is
# refused before anything changes.
$wpfPkg = Join-Path $base '패키지 WPF'
New-FakePackage $wpfPkg 'v2' @{
    'basedata\Axicultus\Admin\Database\AxicultusDb.db' = 'wpf songs db'
    'baseprofile\Axicultus\settings.json' = '{"General":{"WorkingFolder":"{{AXICULTUS}}"}}'
} -Apps 'Axicultus'
$c = New-Case '22 WPF 설치 파일'; New-FakeDotnet $c
$r = Invoke-Install $c $wpfPkg @('-Yes') -moreEnv $noStubs
Check ($r.Code -eq 0 -and $r.Log -match '모두 성공했습니다' -and (Test-PayloadInstalled $wpfPkg 'Axicultus' (Join-Path $c 'Axicultus')) -and -not (Test-Path (Join-Path $c 'Axicultuss')) -and -not (Test-Path (Join-Path $c 'Roaming\Axicultuss')) -and $r.Log -notmatch '\] Axicultuss' -and $r.Log -notmatch 'Axicultuss :') "WPF setup: Axicultus alone installed without -Apps, nothing of Axicultuss made or named in the plan (exit $($r.Code))"
Check ((Test-ServerInstalled $wpfPkg $c) -and (Test-Path -LiteralPath (Join-Path $c "Axicultus\$recipeRel.json")) -and (Get-Content -LiteralPath (Join-Path $c "Axicultus\$recipeRel.md") -Raw) -eq 'recipe text v2' -and (Test-Path -LiteralPath (Join-Path $c 'Axicultus\Admin\Mcp\service-prep.json')) -and (Get-Content -LiteralPath (Join-Path $c 'Axicultus\Admin\Database\AxicultusDb.db') -Raw) -eq 'wpf songs db' -and $r.Log -match '--app Axicultus') 'WPF setup: the server, and its recipes and data beside the base data in the folder the base settings name; told of --app'
$winPkg = Join-Path $base '패키지 WinForms'
New-FakePackage $winPkg 'v2' -Apps 'Axicultuss'
$c = New-Case '22b WinForms 설치 파일'; New-FakeDotnet $c; Set-WorkFolder $c (Join-Path $c 'Axicultuss')
$r = Invoke-Install $c $winPkg @('-Yes') -moreEnv $noStubs
Check ($r.Code -eq 0 -and $r.Log -match '모두 성공했습니다' -and (Test-PayloadInstalled $winPkg 'Axicultuss' (Join-Path $c 'Axicultuss')) -and -not (Test-Path (Join-Path $c 'Axicultus')) -and (Test-ServerInstalled $winPkg $c) -and (Test-Path -LiteralPath (Join-Path $c "Axicultuss\$recipeRel.md")) -and $r.Log -notmatch '--app Axicultus' -and $r.Log -notmatch '\] Axicultus\r?\n') "WinForms setup: Axicultuss alone installed without -Apps, with the server and its recipes (exit $($r.Code))"
$c = New-Case '22c 없는 앱'; New-FakeDotnet $c
$r = Invoke-Install $c $winPkg @('-Yes', '-Apps', 'Axicultus') -moreEnv $noStubs
Check ($r.Code -ne 0 -and $r.Log -match 'Axicultus 이\(가\) 들어 있지 않습니다 \(들어 있는 앱: Axicultuss\)' -and -not (Test-Path (Join-Path $c 'Axicultus')) -and -not (Get-ServerFolders $c).Count) "an app the package does not hold: refused, naming the one it holds, nothing installed (exit $($r.Code))"
# The recipes go where Axicultus itself will look: a saved folder that is its default under Documents gives way to the
# folder on the drive once that one is there (here the install folder); a settings file without a folder means that default.
$c = New-Case '22d 문서 폴더 기본값'; New-FakeDotnet $c
$docs = Join-Path $c 'Documents\Axicultus'; [void][IO.Directory]::CreateDirectory($docs)
Write-Bytes (Join-Path $c 'Roaming\Axicultus\settings.json') (@{ General = @{ WorkingFolder = $docs.ToUpperInvariant() } } | ConvertTo-Json -Depth 5)
$onDrive = Join-Path $c 'Drive\Axicultus'
$r = Invoke-Install $c $wpfPkg @('-Yes', '-AxicultussTarget', (Join-Path $c 'Drive\Axicultuss'), '-AxicultusTarget', $onDrive) -moreEnv $noStubs -NoTargets
Check ($r.Code -eq 0 -and (Test-Path -LiteralPath (Join-Path $onDrive "$recipeRel.md")) -and -not (Test-Path (Join-Path $docs 'Admin')) -and (Get-Content -LiteralPath (Join-Path $c 'Roaming\Axicultus\settings.json') -Raw) -match 'DOCUMENTS') "WPF setup: the saved default folder under Documents gives way to the install folder on the drive, the recipes go there (exit $($r.Code))"
# ... but not when it holds a song database: the app stays in it, so the recipes go there (a120).
$c = New-Case '22d2 쓰는 문서 폴더'; New-FakeDotnet $c
$docs = Join-Path $c 'Documents\Axicultus'
Write-Bytes (Join-Path $docs 'Admin\Database\AxicultusDb.db') 'the songs in use'
Write-Bytes (Join-Path $c 'Roaming\Axicultus\settings.json') (@{ General = @{ WorkingFolder = $docs } } | ConvertTo-Json -Depth 5)
$onDrive = Join-Path $c 'Drive\Axicultus'
$r = Invoke-Install $c $wpfPkg @('-Yes', '-AxicultussTarget', (Join-Path $c 'Drive\Axicultuss'), '-AxicultusTarget', $onDrive) -moreEnv $noStubs -NoTargets
Check ($r.Code -eq 0 -and (Test-Path -LiteralPath (Join-Path $docs "$recipeRel.md")) -and -not (Test-Path (Join-Path $onDrive "$recipeRel.md"))) "WPF setup: the saved default folder with a song database stays in use, the recipes go there (exit $($r.Code))"
$c = New-Case '22e 폴더 없는 설정'; New-FakeDotnet $c
$docs = Join-Path $c 'Documents\Axicultus'; [void][IO.Directory]::CreateDirectory($docs)
Write-Bytes (Join-Path $c 'Roaming\Axicultus\settings.json') '{"General":{"Language":"ko-KR"}}'
$r = Invoke-Install $c $wpfPkg @('-Yes') -moreEnv $noStubs
Check ($r.Code -eq 0 -and (Test-Path -LiteralPath (Join-Path $docs "$recipeRel.md")) -and -not (Test-Path (Join-Path $c "Axicultus\$recipeRel.md"))) "WPF setup: settings that name no folder mean the app's default under Documents while no folder on the drive is there (exit $($r.Code))"
# ... and with an EasiSlides folder on the drive and no Axicultus folder yet, the folder this run makes on the drive is
# the one the app takes afterwards, not the EasiSlides folder it would take now.
$c = New-Case '22f 드라이브의 EasiSlides'; New-FakeDotnet $c
Write-Bytes (Join-Path $c 'Drive\EasiSlides\Admin\Database\EasiSlidesDb.db') 'the old program''s songs'
Write-Bytes (Join-Path $c 'Roaming\Axicultus\settings.json') '{"General":{"Language":"ko-KR"}}'
$onDrive = Join-Path $c 'Drive\Axicultus'
$r = Invoke-Install $c $wpfPkg @('-Yes', '-AxicultussTarget', (Join-Path $c 'Drive\Axicultuss'), '-AxicultusTarget', $onDrive) -moreEnv $noStubs -NoTargets
Check ($r.Code -eq 0 -and (Test-Path -LiteralPath (Join-Path $onDrive "$recipeRel.md")) -and -not (Test-Path (Join-Path $c 'Drive\EasiSlides\Admin\Mcp'))) "WPF setup: with only an EasiSlides folder on the drive the recipes go to the install folder made there, which the app takes afterwards (exit $($r.Code))"
# ... and a settings file of another version is one the app does not use (it starts from its defaults): no guess.
$c = New-Case '22g 다른 버전의 설정'; New-FakeDotnet $c
$named = Join-Path $c 'WPF 작업 폴더'; [void][IO.Directory]::CreateDirectory($named)
Write-Bytes (Join-Path $c 'Roaming\Axicultus\settings.json') (@{ SchemaVersion = 3; General = @{ WorkingFolder = $named } } | ConvertTo-Json -Depth 5)
$r = Invoke-Install $c $wpfPkg @('-Yes') -moreEnv $noStubs
Check ($r.Code -eq 0 -and $r.Log -match 'Axicultus 대응표: 넣지 않았습니다' -and -not (Test-Path (Join-Path $named 'Admin')) -and -not (Test-Path (Join-Path $c "Axicultus\$recipeRel.md"))) "WPF setup: settings of a version the app does not use name no working folder: no recipes, and said so (exit $($r.Code))"

# ---- 23. (a113) The record of what the setups put in (installed.json), and what a later run does with it.
function Get-Record([string]$caseRoot) {
    $p = Join-Path $caseRoot 'LocalAppData\AxicultusSetup\installed.json'
    if (Test-Path -LiteralPath $p) { Get-Content -LiteralPath $p -Raw | ConvertFrom-Json }
}
$newWin = Join-Path $base '패키지 WinForms 새 버전'; New-FakePackage $newWin 'v3' -Apps 'Axicultuss' -CommitTime 3000
$oldWpf = Join-Path $base '패키지 WPF 이전 버전'; New-FakePackage $oldWpf 'v2' -Apps 'Axicultus' -CommitTime 2000
$oldWin = Join-Path $base '패키지 WinForms 이전 버전'; New-FakePackage $oldWin 'v2' -Apps 'Axicultuss' -CommitTime 2000
$c = New-Case '23 더 새 서버'; New-FakeDotnet $c; Set-WorkFolder $c (Join-Path $c 'Axicultuss')
$wpfWork = Join-Path $c 'WPF 작업 폴더'; [void][IO.Directory]::CreateDirectory($wpfWork)
Write-Bytes (Join-Path $c 'Roaming\Axicultus\settings.json') (@{ SchemaVersion = 1; General = @{ WorkingFolder = $wpfWork } } | ConvertTo-Json -Depth 5)
$r = Invoke-Install $c $newWin @('-Yes') -moreEnv $noStubs
$rec = Get-Record $c
Check ($r.Code -eq 0 -and $rec.apps.Axicultuss.folder -eq (Join-Path $c 'Axicultuss') -and $rec.apps.Axicultuss.commit -eq 'testv3' -and $rec.server.commitTime -eq 3000 -and $rec.models.commitTime -eq 3000 -and -not $rec.apps.Axicultus) "record: the app's install folder and the versions of app, server and models written (exit $($r.Code))"
# The older exe of the other app, run later: its app goes in; the server and the model files both apps share stay.
$r = Invoke-Install $c $oldWpf @('-Yes') -moreEnv $noStubs
$rec = Get-Record $c
Check ($r.Code -eq 0 -and (Test-PayloadInstalled $oldWpf 'Axicultus' (Join-Path $c 'Axicultus')) -and (Test-ServerInstalled $newWin $c) -and (Get-ServerFolders $c).Count -eq 1 -and $r.Log -match '예배 준비 서버는 더 새 버전\(커밋 testv3\)이어서 그대로' -and $r.Log -match 'AXICULTUS_SETUP_ARGS=-Downgrade') "an older exe after a newer one: its app installed, the newer server kept and said so, with the way back (exit $($r.Code))"
Check ((Hash (Join-Path $wpfWork "$recipeRel.md")) -eq (Hash (Join-Path $newWin 'mcpserver\Recipes\01.주일예배.md')) -and (Hash (Join-Path $wpfWork "$recipeRel.json")) -eq (Hash (Join-Path $newWin 'mcpserver\Recipes\01.주일예배.json')) -and $r.Log -match 'Axicultus 대응표: 파일 2 개를 넣음') 'an older exe after a newer one: its app gets the recipes of the newer server that was kept, not its own older ones'
Check ((Test-ModelsInstalled $newWin $c) -and $r.Log -match '더 새 설치 파일이 넣은 파일 5 개는 그대로 두었습니다' -and $rec.server.commitTime -eq 3000 -and $rec.models.commitTime -eq 3000 -and $rec.apps.Axicultus.commit -eq 'testv2' -and $rec.apps.Axicultuss.commit -eq 'testv3') 'an older exe after a newer one: the newer model files kept, the record keeps the newer versions and names both apps'
# ... an app put back to an older version is said so in the plan; -Downgrade puts the older server and models back too.
$r = Invoke-Install $c $oldWin @('-Yes', '-Downgrade') -moreEnv $noStubs
$rec = Get-Record $c
Check ($r.Code -eq 0 -and $r.Log -match '주의: 지금 설치된 Axicultuss \(커밋 testv3\)이 이 설치 파일\(커밋 testv2\)보다 새 버전' -and (Test-PayloadInstalled $oldWin 'Axicultuss' (Join-Path $c 'Axicultuss')) -and (Test-ServerInstalled $oldWin $c) -and (Test-ModelsInstalled $oldWin $c) -and $rec.server.commitTime -eq 2000 -and $rec.models.commitTime -eq 2000) "-Downgrade: the older app named as such, the older server and models put back, the record follows (exit $($r.Code))"
# ... the older package adds a file the newer one does not hold (an engine under an older name): the newer files and
# the record's version stay.
$oldWinMore = Join-Path $base '패키지 WinForms 이전 버전과 옛 엔진'; New-FakePackage $oldWinMore 'v2' @{ 'models\Engines\old-0.9\python\python.exe' = 'old engine'; 'models\Engines\homr-1.0.0\python\Lib\gone.py' = 'a module the newer build left out' } -Apps 'Axicultuss' -CommitTime 2000
$c = New-Case '23a1 옛 이름의 엔진'; New-FakeDotnet $c; Set-WorkFolder $c (Join-Path $c 'Axicultuss')
$r = Invoke-Install $c $newWin @('-Yes') -moreEnv $noStubs
$r = Invoke-Install $c $oldWinMore @('-Yes') -moreEnv $noStubs
Check ($r.Code -eq 0 -and (Test-ModelsInstalled $newWin $c) -and (Test-Path -LiteralPath (Join-Path $c 'LocalAppData\Axicultus\Engines\old-0.9\python\python.exe')) -and -not (Test-Path -LiteralPath (Join-Path $c 'LocalAppData\Axicultus\Engines\homr-1.0.0\python\Lib\gone.py')) -and $r.Log -match '더 새 설치 파일이 넣은 파일 6 개는 그대로 두었습니다' -and (Get-Record $c).models.commitTime -eq 3000) "an older exe after a newer one: an engine the newer one does not hold is added, a file it left out of its own engine is not, the record's version stays (exit $($r.Code))"
# ... but a newer set that is not whole (a file cut short, one gone) is not mended with older files among the newer
# ones: the older package's whole set goes in, and the record says so.
$c = New-Case '23a2 망가진 모델'; New-FakeDotnet $c; Set-WorkFolder $c (Join-Path $c 'Axicultuss')
$r = Invoke-Install $c $newWin @('-Yes') -moreEnv $noStubs
$modelsAt = Join-Path $c 'LocalAppData\Axicultus'
Write-Bytes (Join-Path $modelsAt 'Singing\tokens.txt') 'tok'
Remove-Item -LiteralPath (Join-Path $modelsAt 'Kiwi\0.25.0\kiwi.dll')
$r = Invoke-Install $c $oldWin @('-Yes') -moreEnv $noStubs
$rec = Get-Record $c
Check ($r.Code -eq 0 -and (Test-ModelsInstalled $oldWin $c) -and $r.Log -match '없거나 달라진 것이 있어, 이 설치 파일의 것으로 맞춥니다' -and $r.Log -notmatch '넣은 파일 \d+ 개는 그대로' -and $rec.models.commitTime -eq 2000) "an older exe after a newer set that is not whole: its own whole set goes in, no two versions mixed, the record follows (exit $($r.Code))"
# ... and model files that went in while the apps did not (the runtime refused) are in the record all the same.
$c = New-Case '23a3 앱 없이 모델만'; New-FakeDotnet $c -Empty
$r = Invoke-Install $c $newWin @('-Yes') -moreEnv @{ AXTEST_STUB_EXIT = '1602'; AXTEST_STUB_CREATE = '1' }
$rec = Get-Record $c
Check ($r.Code -ne 0 -and -not (Test-Path (Join-Path $c 'Axicultuss\Axicultuss.exe')) -and (Test-ModelsInstalled $newWin $c) -and $rec.models.commitTime -eq 3000 -and -not $rec.apps.Axicultuss -and -not $rec.server) "apps not installed, model files copied: the record names the models' version, no app and no server (exit $($r.Code))"
# ... and a server that is gone is put in from the older package all the same (the record alone keeps nothing).
$c = New-Case '23b 서버 없음'; New-FakeDotnet $c; Set-WorkFolder $c (Join-Path $c 'Axicultuss')
$r = Invoke-Install $c $newWin @('-Yes') -moreEnv $noStubs
Remove-Item -LiteralPath (Join-Path $c 'LocalAppData\AxicultusMcpServer') -Recurse
$r = Invoke-Install $c $oldWin @('-Yes') -moreEnv $noStubs
Check ($r.Code -eq 0 -and (Test-ServerInstalled $oldWin $c) -and (Get-Record $c).server.commitTime -eq 2000) "a server that is gone: put in from the older package, the record says which (exit $($r.Code))"
# ... and so is a server whose files are not the ones the record names (an exe made before a113 put its own in and
# left the record): the record's "newer" keeps nothing that is not there.
$c = New-Case '23b2 기록과 다른 서버'; New-FakeDotnet $c; Set-WorkFolder $c (Join-Path $c 'Axicultuss')
$r = Invoke-Install $c $newWin @('-Yes') -moreEnv $noStubs
Write-Bytes (Join-Path $c 'LocalAppData\AxicultusMcpServer\Axicultus.Mcp.dll') 'server dll of an exe made before a113'
$r = Invoke-Install $c $oldWin @('-Yes') -moreEnv $noStubs
$rec = Get-Record $c
Check ($r.Code -eq 0 -and (Test-ServerInstalled $oldWin $c) -and $rec.server.commitTime -eq 2000 -and $rec.server.sha256 -eq (Hash (Join-Path $oldWin 'mcpserver\Axicultus.Mcp.dll')) -and $r.Log -notmatch '더 새 버전') "a server that is not the recorded one: replaced by the package's, the record says which (exit $($r.Code))"
# ... and a newer server with a part gone (here its recipes) is not kept either: the package's whole one goes in.
$c = New-Case '23b3 일부가 없는 서버'; New-FakeDotnet $c; Set-WorkFolder $c (Join-Path $c 'Axicultuss')
$r = Invoke-Install $c $newWin @('-Yes') -moreEnv $noStubs
Remove-Item -LiteralPath (Join-Path $c 'LocalAppData\AxicultusMcpServer\Recipes') -Recurse
$r = Invoke-Install $c $oldWin @('-Yes') -moreEnv $noStubs
Check ($r.Code -eq 0 -and (Test-ServerInstalled $oldWin $c) -and (Get-Record $c).server.commitTime -eq 2000 -and $r.Log -notmatch '더 새 버전') "a newer server with a file gone: replaced by the package's whole one (exit $($r.Code))"
# ... nor is a server whose list is of another version than the record names (a run ended between the two files).
$c = New-Case '23b4 기록과 다른 목록'; New-FakeDotnet $c; Set-WorkFolder $c (Join-Path $c 'Axicultuss')
$r = Invoke-Install $c $newWin @('-Yes') -moreEnv $noStubs
$listFile = Join-Path $c 'LocalAppData\AxicultusSetup\installed-server.txt'
$listLines = [IO.File]::ReadAllLines($listFile); $listed0 = $listLines[0]; $listLines[0] = "#`ttestv1`t1000"; [IO.File]::WriteAllLines($listFile, $listLines)
$r = Invoke-Install $c $oldWin @('-Yes') -moreEnv $noStubs
Check ($listed0 -eq "#`ttestv3`t3000" -and $r.Code -eq 0 -and (Test-ServerInstalled $oldWin $c) -and (Get-Record $c).server.commitTime -eq 2000 -and ([IO.File]::ReadAllLines($listFile))[0] -eq "#`ttestv2`t2000") "a server list of another version than the record's: not trusted, the package's server goes in (exit $($r.Code))"
# A record that cannot be read is none: the run goes on as on a PC without one and writes a new one.
$c = New-Case '23c 기록 깨짐'; New-FakeDotnet $c; Set-WorkFolder $c (Join-Path $c 'Axicultuss')
Write-Bytes (Join-Path $c 'LocalAppData\AxicultusSetup\installed.json') '{ "apps": '
$r = Invoke-Install $c $oldWin @('-Yes') -moreEnv $noStubs
Check ($r.Code -eq 0 -and (Test-ServerInstalled $oldWin $c) -and (Get-Record $c).apps.Axicultuss.commit -eq 'testv2') "a record that cannot be read: taken for none, a new one written (exit $($r.Code))"

# A new PC and the two exes one after the other: the second one's app gets its base settings too (before a113 it got
# none, and Axicultus took over Axicultuss' settings and working folder on its first start).
$winSeed = Join-Path $base '패키지 WinForms 기본'
New-FakePackage $winSeed 'v2' @{ 'baseprofile\Axicultuss\settings.json' = '{"config":{"root_directory":{"kind":"String","value":"{{AXICULTUSS}}\\"}}}' } -Apps 'Axicultuss'
$c = New-Case '23d 새 PC 두 설치 파일'; New-FakeDotnet $c
$r = Invoke-Install $c $winSeed @('-Yes') -moreEnv $noStubs
$r2 = Invoke-Install $c $wpfPkg @('-Yes') -moreEnv $noStubs
$wj = if (Test-Path -LiteralPath (Join-Path $c 'Roaming\Axicultus\settings.json')) { Get-Content -LiteralPath (Join-Path $c 'Roaming\Axicultus\settings.json') -Raw | ConvertFrom-Json }
Check ($r.Code -eq 0 -and $r2.Code -eq 0 -and $wj.General.WorkingFolder -eq (Join-Path $c 'Axicultus') -and $r2.Log -match '설치 파일이 넣은 그대로여서, 설정이 없는 Axicultus 에도 넣습니다' -and $r2.Log -notmatch '첫 설정을 만드는 중') "new PC, second exe: Axicultus gets its own base settings with its own folder (exit $($r.Code), $($r2.Code))"
Check ((Test-Path -LiteralPath (Join-Path $c "Axicultus\$recipeRel.md")) -and (Test-Path -LiteralPath (Join-Path $c "Axicultuss\$recipeRel.md")) -and ((Get-Record $c).baseSettings.PSObject.Properties.Name -join ',') -eq 'Axicultus,Axicultuss' -and (Get-Record $c).baseSettings.Axicultuss -eq (Hash (Join-Path $c 'Roaming\Axicultuss\settings.json'))) 'new PC, second exe: each app has the recipes in its own folder, the record holds both base settings with their hashes'

# A PC with its own Axicultuss settings (no setup put them in): Axicultus gets no base settings; the installed app makes
# its first settings now, as its first start would, and the recipes go into the folder those name.
$initFails = Join-Path $base 'init-fails.cmd'; Write-Bytes $initFails "@exit /b 1`r`n"
$c = New-Case '23e 첫 설정 실패'; New-FakeDotnet $c
$church = Join-Path $c '교회 작업 폴더'; [void][IO.Directory]::CreateDirectory($church); Set-WorkFolder $c $church
$r = Invoke-Install $c $wpfPkg @('-Yes', '-InitSettingsExe', $initFails) -moreEnv $noStubs
Check ($r.Code -eq 0 -and $r.Log -match '이 PC의 설정이 있어 그대로' -and $r.Log -match '첫 설정을 만들지 못했습니다 \(코드 1\)' -and $r.Log -match 'Axicultus 대응표: 넣지 않았습니다' -and -not (Test-Path (Join-Path $c 'Roaming\Axicultus')) -and -not (Test-Path (Join-Path $church 'Admin'))) "first settings cannot be made: said so with what to do, no recipes put anywhere, the install stands (exit $($r.Code))"
# Base settings a setup put in and the operator changed since are the PC's own too: the second app gets none of the
# package's and takes them over (here the stub fails, so no settings come at all).
$c = New-Case '23e2 쓰던 기본 설정'; New-FakeDotnet $c
$r = Invoke-Install $c $winSeed @('-Yes') -moreEnv $noStubs
$church = Join-Path $c '교회 작업 폴더'; [void][IO.Directory]::CreateDirectory($church); Set-WorkFolder $c $church
$r2 = Invoke-Install $c $wpfPkg @('-Yes', '-InitSettingsExe', $initFails) -moreEnv $noStubs
Check ($r.Code -eq 0 -and $r2.Code -eq 0 -and $r2.Log -match '이 PC의 설정이 있어 그대로' -and $r2.Log -match '첫 설정을 만드는 중' -and -not (Test-Path (Join-Path $c 'Roaming\Axicultus\settings.json')) -and -not (Get-Record $c).baseSettings.Axicultus) "base settings changed since the setup put them in: the PC's own, the other app gets none of the package's (exit $($r.Code), $($r2.Code))"
# ... and so are settings in the registry, whatever the record says of the other app's base settings.
$c = New-Case '23e3 레지스트리 설정'; New-FakeDotnet $c
$wpfSeedOnly = Join-Path $base '패키지 WPF 기본'; New-FakePackage $wpfSeedOnly 'v2' @{ 'baseprofile\Axicultus\settings.json' = '{"General":{"WorkingFolder":"{{AXICULTUS}}"}}' } -Apps 'Axicultus'
if (Test-Path -LiteralPath $regTest) { Remove-Item -LiteralPath $regTest -Recurse }
try {
    $r = Invoke-Install $c $wpfSeedOnly @('-Yes', '-RegistryRoot', $regTest) -moreEnv $noStubs
    [void](New-Item -Path (Join-Path $regTest 'EasiSlides') -Force)
    $r2 = Invoke-Install $c $winSeed @('-Yes', '-RegistryRoot', $regTest) -moreEnv $noStubs
} finally { Remove-Item -LiteralPath $regTest -Recurse -ErrorAction SilentlyContinue }
Check ((Test-Path (Join-Path $c 'Roaming\Axicultus\settings.json')) -and $r.Code -eq 0 -and $r2.Code -eq 0 -and $r2.Log -match '이 PC의 설정이 있어 그대로 둡니다 \(.*레지스트리 EasiSlides' -and -not (Test-Path (Join-Path $c 'Roaming\Axicultuss\settings.json'))) "settings in the registry are the PC's own: no base settings for the second app (exit $($r.Code), $($r2.Code))"
# ... and so is an earlier WPF profile, which Axicultus takes over on its first start: no base settings over it.
$c = New-Case '23e4 예전 WPF 설정'; New-FakeDotnet $c
Write-Bytes (Join-Path $c 'Roaming\AxicultusNext\settings.json') '{"SchemaVersion":1,"General":{"WorkingFolder":"D:\\Own"}}'
$r = Invoke-Install $c $wpfSeedOnly @('-Yes', '-InitSettingsExe', $initFails) -moreEnv $noStubs
Check ($r.Code -eq 0 -and $r.Log -match '이 PC의 설정이 있어 그대로 둡니다 \(AxicultusNext\)' -and -not (Test-Path (Join-Path $c 'Roaming\Axicultus\settings.json'))) "an earlier WPF profile is the PC's own settings: no base settings put over it (exit $($r.Code))"
# (the app as built in this checkout; one built before the switch existed would open its window on the real profile)
$appDll = @('Release', 'Debug' | ForEach-Object { Join-Path $repo "Axicultus\bin\$_\net11.0-windows7.0\Axicultus.dll" } | Where-Object { (Test-Path -LiteralPath $_) -and (Get-Item -LiteralPath $_).LastWriteTimeUtc -gt (Get-Item -LiteralPath (Join-Path $repo 'Axicultus\Settings\FirstRunSettings.cs')).LastWriteTimeUtc -and (Get-Item -LiteralPath $_).LastWriteTimeUtc -gt (Get-Item -LiteralPath (Join-Path $repo 'Axicultus\App.xaml.cs')).LastWriteTimeUtc })
if (-not $appDll.Count) { Write-Host 'NOTE  first settings by the real app skipped: build Axicultus (Debug or Release) after the last change of FirstRunSettings.cs and App.xaml.cs' -ForegroundColor Yellow }
else {
    $c = New-Case '23f 첫 설정'; New-FakeDotnet $c
    $church = Join-Path $c '교회 작업 폴더'; [void][IO.Directory]::CreateDirectory($church); Set-WorkFolder $c $church
    $r = Invoke-Install $c $wpfPkg @('-Yes', '-InitSettingsExe', ([IO.Path]::ChangeExtension($appDll[0], '.exe'))) -moreEnv $noStubs
    $made = Join-Path $c 'Roaming\Axicultus\settings.json'
    $wj = if (Test-Path -LiteralPath $made) { Get-Content -LiteralPath $made -Raw | ConvertFrom-Json }
    Check ($r.Code -eq 0 -and "$($wj.General.WorkingFolder)".TrimEnd('\') -eq $church -and $r.Log -match '첫 설정을 만드는 중' -and $r.Log -notmatch '만들지 못했습니다') "first settings by the real app: made at the install, the working folder taken over from Axicultuss ('$($wj.General.WorkingFolder)', exit $($r.Code))"
    Check ((Test-Path -LiteralPath (Join-Path $church "$recipeRel.md")) -and (Test-Path -LiteralPath (Join-Path $church 'Admin\Mcp\backgrounds\bg-01.jpg')) -and -not (Test-Path (Join-Path $c "Axicultus\$recipeRel.md")) -and $r.Log -match 'Axicultus 대응표: 파일 2 개를 넣음') 'first settings by the real app: the recipes and data go into the folder the app will use, in the same run'
}

# ---- 11. The real Setup exes, end to end (a112: one for each app, each in its own test folder).
# A real runtime installer must never run from this test: the real-exe part needs both runtimes already on this PC.
$realShared = Join-Path $env:ProgramW6432 'dotnet\shared'
$runtimesHere = @('Microsoft.NETCore.App', 'Microsoft.WindowsDesktop.App', 'Microsoft.AspNetCore.App' | Where-Object { @(Get-ChildItem -LiteralPath (Join-Path $realShared $_) -Directory -ErrorAction SilentlyContinue | Where-Object Name -match '^11\.\d+\.\d+$').Count }).Count -eq 3
if (-not $SkipExe -and -not $runtimesHere) { Write-Host 'NOTE  real-exe part skipped: .NET 11 runtimes are not all installed on this PC' -ForegroundColor Yellow }
if (-not $SkipExe -and $runtimesHere) {
    if (-not $Exe.Count) { $Exe = @('Axicultuss', 'Axicultus' | ForEach-Object { @(Get-ChildItem -LiteralPath (Join-Path $repo 'artifacts\installer') -Filter "$_-Setup-*.exe" | Sort-Object LastWriteTime)[-1].FullName }) }
  $exeNo = 0
  foreach ($exePath in $Exe) {
    $exeNo++
    Write-Host "real exe $exeNo : $exePath"
    $c = New-Case "11 실제 exe $exeNo"
    $tmp = Join-Path $c '임시 폴더'; [void][IO.Directory]::CreateDirectory($tmp)
    $exeHere = Join-Path $c '받은 파일\설치 파일.exe'
    [void][IO.Directory]::CreateDirectory((Split-Path $exeHere)); Copy-Item -LiteralPath $exePath -Destination $exeHere
    $exeEnv = @{ LOCALAPPDATA = (Join-Path $c 'LocalAppData'); TEMP = $tmp; TMP = $tmp; AXICULTUS_SETUP_NOPAUSE = '1' }
    function Get-ExeArgs([string]$extra) {
        $a = @('-RequireUnder', $c, '-ShortcutDir', (Join-Path $c 'Desktop'), '-AxicultussTarget', (Join-Path $c 'Axicultuss'), '-AxicultusTarget', (Join-Path $c 'Axicultus'))
        Assert-SafeArgs $a 'exe'
        (($a | ForEach-Object { if ($_.StartsWith('-')) { $_ } else { '"' + $_ + '"' } }) -join ' ') + " $extra"
    }

    # 11a. Probe: a Setup exe made as the real one (New-SetupExe.ps1) with the shipped Setup.cmd and a probe Install.ps1
    # proves the option channel and the exit code first.
    $probeDir = Join-Path $TestRoot "probe$exeNo"; [void][IO.Directory]::CreateDirectory($probeDir)
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'Setup.cmd') -Destination $probeDir
    [IO.File]::WriteAllText((Join-Path $probeDir 'Install.ps1'), "`$out = @([Environment]::Is64BitProcess) + `$args; [IO.File]::WriteAllLines((Join-Path `$env:LOCALAPPDATA 'probe.txt'), [string[]]`$out); exit 7", [Text.UTF8Encoding]::new($true))
    & (Join-Path $PSScriptRoot 'New-SetupExe.ps1') -Dir $probeDir -Files 'Setup.cmd', 'Install.ps1' -Out "$probeDir\probe.exe"
    $probeArgs = Get-ExeArgs '-PlanOnly'
    $pr = Start-OutsideJob "$probeDir\probe.exe" ($exeEnv + @{ AXICULTUS_SETUP_ARGS = $probeArgs }) 120
    $probe = @(); if (Test-Path (Join-Path $c 'LocalAppData\probe.txt')) { $probe = @(Get-Content -LiteralPath (Join-Path $c 'LocalAppData\probe.txt') -Encoding UTF8) }
    $channelOk = $probe.Count -gt 0 -and $probe[0] -eq 'True' -and ($probe -contains (Join-Path $c 'Axicultuss')) -and ($probe -contains (Join-Path $c 'Axicultus')) -and ($probe -contains '-PlanOnly')
    Check $channelOk 'exe channel probe: AXICULTUS_SETUP_ARGS reaches Install.ps1 intact (Korean, spaces) in 64-bit PowerShell'
    Check ($pr.Code -eq 7) "exe probe: the exe returns the install's exit code (7, got $($pr.Code))"
    Remove-Item -LiteralPath (Join-Path $c 'LocalAppData\probe.txt') -ErrorAction SilentlyContinue
    # A Setup exe cut short (a download that stopped) is refused before anything is written.
    $whole = [IO.File]::ReadAllBytes("$probeDir\probe.exe"); [IO.File]::WriteAllBytes("$probeDir\cut.exe", $whole[0..($whole.Length - 101)])
    $cr = Start-OutsideJob "$probeDir\cut.exe" ($exeEnv + @{ AXICULTUS_SETUP_ARGS = $probeArgs }) 120
    Check ($cr.Code -eq 1 -and -not (Test-Path (Join-Path $c 'LocalAppData\probe.txt')) -and -not @(Get-ChildItem -LiteralPath $tmp -Force).Count) "exe cut short: refused (exit $($cr.Code)), Install.ps1 not run, nothing left in TEMP"
    Remove-Item -LiteralPath (Join-Path $c 'LocalAppData\probe.txt') -ErrorAction SilentlyContinue

    if (-not $channelOk) { Write-Host 'ABORT: options do not reach Install.ps1 through the exe; the real exe is not run.' -ForegroundColor Red; $script:fail++ }
    else {
        # 11b. Plan only through the real exe: the plan must name the test targets of the apps the exe holds, and no
        # other folder for an app (a new exe holds the one app of its name; an exe of before a112 holds both).
        $r = Start-OutsideJob $exeHere ($exeEnv + @{ AXICULTUS_SETUP_ARGS = (Get-ExeArgs '-PlanOnly') }) 900
        $log = Get-Log $c
        $exeApps = @('Axicultuss', 'Axicultus' | Where-Object { $log.Contains("$_ : 새로 설치  ($(Join-Path $c $_))") })
        $named = [IO.Path]::GetFileName($exePath) -replace '-Setup-.*$', ''
        $planOk = $exeApps.Count -gt 0 -and @([regex]::Matches($log, '(?m)^  (Axicultuss?) : ')).Count -eq $exeApps.Count -and $log -match '계획만 표시' -and -not (Test-Path (Join-Path $c 'Axicultuss')) -and -not (Test-Path (Join-Path $c 'Axicultus'))
        Check $planOk "real exe -PlanOnly: plan names the test targets ($($exeApps -join ', ')), nothing installed"
        Check ($exeApps.Count -eq 2 -or ($exeApps.Count -eq 1 -and $exeApps[0] -eq $named)) "real exe: holds the app of its name (${named}: $($exeApps -join ', '))"
        if (-not $planOk) { Write-Host 'ABORT: the plan does not name the test targets; the real exe is not run to install.' -ForegroundColor Red; $script:fail++ }
        else {
            Remove-Item -LiteralPath (Join-Path $c 'LocalAppData\AxicultusSetup') -Recurse -Force
            # 11c. Full fresh install of the exe's apps with the real runtime detection.
            $sw = [Diagnostics.Stopwatch]::StartNew()
            $r = Start-OutsideJob $exeHere ($exeEnv + @{ AXICULTUS_SETUP_ARGS = (Get-ExeArgs '-Yes') }) 2400
            $freshSec = [math]::Round($sw.Elapsed.TotalSeconds)
            $log = Get-Log $c
            Check ($log -match '모두 성공했습니다' -and $log -match '종료 코드: 0') "real exe fresh install: log says all succeeded, exit code 0 ($freshSec s)"
            Check ($log -match 'Microsoft.WindowsDesktop.App : 설치되어 있음' -and $log -match 'Microsoft.AspNetCore.App : 설치되어 있음' -and $log -match '런타임은 이미 설치되어') 'real exe: real runtimes detected, nothing installed'
            $notProgram = 'Sys', 'Admin', 'Backgrounds', 'Documents', 'HolyBibles', 'Images', 'InfoScreens', 'Media', 'Powerpoint', 'Html', 'Music', 'User Images'
            foreach ($app in 'Axicultuss', 'Axicultus' | Where-Object { $exeApps -notcontains $_ }) { Check (-not (Test-Path (Join-Path $c $app)) -and -not (Test-Path (Join-Path $c "Desktop\$app.lnk")) -and -not (Test-Path (Join-Path $c "Roaming\$app"))) "real exe: nothing of $app installed (no folder, shortcut or settings)" }
            foreach ($app in $exeApps) {
                $src = Join-Path $repo "$app\bin\Release\net11.0-windows7.0"
                $want = Get-TreeHashes $src; foreach ($k in @($want.Keys)) { if ($k.EndsWith('.log') -or $k.StartsWith('win-x86\')) { $want.Remove($k) } }  # the build leaves out *.log and the stale win-x86\
                Check (-not (Test-Path (Join-Path $c "$app\win-x86"))) "real exe: no win-x86 folder installed for $app"
                $got = Get-TreeHashes (Join-Path $c $app)
                foreach ($k in @($got.Keys)) { if (-not $want.ContainsKey($k) -and $k.Split('\')[0] -in $notProgram) { $got.Remove($k) } }  # base data and Sys of a085, the recipes
                $diff = @($want.Keys | Where-Object { $got[$_] -ne $want[$_] }) + @($got.Keys | Where-Object { -not $want.ContainsKey($_) })
                Check ($want.Count -gt 0 -and $diff.Count -eq 0) "real exe: every installed $app file equals the Release output ($($got.Count) files, $($diff.Count) different/extra)"
                Check (Test-Path (Join-Path $c "Desktop\$app.lnk")) "real exe: $app shortcut made under the test root"
            }
            # (a113) The record a later run and the preparation server read.
            $rec = Get-Record $c
            Check ($rec.server.commitTime -gt 0 -and $rec.models.commitTime -eq $rec.server.commitTime -and -not @($exeApps | Where-Object { $rec.apps.$_.folder -ne (Join-Path $c $_) -or $rec.apps.$_.commitTime -ne $rec.server.commitTime }).Count) "real exe: the record names the install folders and the time of the package's commit ($($rec.server.commit), $($rec.server.commitTime))"
            $wantServer = Get-TreeHashes (Join-Path $repo 'Axicultus.Mcp\bin\Release\net11.0-windows7.0')
            $gotServer = Get-TreeHashes (Join-Path $c 'LocalAppData\AxicultusMcpServer')
            $serverDiff = @($wantServer.Keys | Where-Object { $gotServer[$_] -ne $wantServer[$_] }) + @($gotServer.Keys | Where-Object { -not $wantServer.ContainsKey($_) })
            Check ($wantServer.Count -gt 0 -and $serverDiff.Count -eq 0) "real exe: the preparation server equals the Release output ($($gotServer.Count) files, $($serverDiff.Count) different/extra)"
            # (the recipes and the server's data go to each app's own working folder, which on a new PC is its install folder)
            $wantData = Get-TreeHashes 'C:\Axicultuss\Admin\Mcp\backgrounds'
            foreach ($app in $exeApps) {
                $mcpDir = Join-Path $c "$app\Admin\Mcp"
                $mcpHere = @(Get-ChildItem -LiteralPath $mcpDir -Recurse -File -ErrorAction SilentlyContinue | ForEach-Object { $_.FullName.Substring($mcpDir.Length + 1) } | Sort-Object)
                $emptyLists = @(Get-ChildItem -LiteralPath (Join-Path $mcpDir 'recipes') -Filter *.json -ErrorAction SilentlyContinue | Where-Object { @((Get-Content -LiteralPath $_.FullName -Raw | ConvertFrom-Json).editableFiles).Count }).Count -eq 0
                $gotData = Get-TreeHashes (Join-Path $mcpDir 'backgrounds')
                $dataDiff = @($wantData.Keys | Where-Object { $gotData[$_] -ne $wantData[$_] })
                Check (@($mcpHere | Where-Object { $_ -like 'recipes\*' }).Count -eq 11 -and -not @($mcpHere | Where-Object { $_ -notlike 'recipes\*' -and $_ -notlike 'backgrounds\*' -and $_ -ne 'service-prep.json' }).Count -and $wantData.Count -gt 0 -and -not $dataDiff.Count -and $emptyLists) "real exe: $app\Admin\Mcp holds the eleven recipe files, this PC's backgrounds and service-prep.json only, no recipe with this PC's paths ($($mcpHere.Count) files)"
            }
            # The package's models are the files the app itself fetched on this PC (the singing models, Kiwi unpacked).
            $wantModels = Get-TreeHashes (Join-Path $env:LOCALAPPDATA 'Axicultus'); foreach ($k in @($wantModels.Keys)) { if ($k.EndsWith('.part') -or $k -match '\\__pycache__\\' -or -not ($k.StartsWith('Singing\') -or $k.StartsWith('Kiwi\') -or $k.StartsWith('Engines\homr-1.0.0\') -or $k.StartsWith('Engines\MuseScore-4.6.5\'))) { $wantModels.Remove($k) } }
            $gotModels = Get-TreeHashes (Join-Path $c 'LocalAppData\Axicultus')
            $added = 0; if (-not $wantModels.ContainsKey('Engines\MuseScore-4.6.5\LICENSE.txt') -and $gotModels.ContainsKey('Engines\MuseScore-4.6.5\LICENSE.txt')) { $gotModels.Remove('Engines\MuseScore-4.6.5\LICENSE.txt'); $added = 1 }  # the build adds the GPL text
            $modelDiff = @($wantModels.Keys | Where-Object { $gotModels[$_] -ne $wantModels[$_] }) + @($gotModels.Keys | Where-Object { -not $wantModels.ContainsKey($_) })
            Check ($wantModels.Count -gt 15 -and $modelDiff.Count -eq 0 -and $log -match "\[완료\] 인식 모델과 악보 엔진: 파일 $($wantModels.Count + $added) 개 복사") "real exe: the singing models, Kiwi and the score engines installed under the test root, equal to this PC's ($($gotModels.Count) files, $($modelDiff.Count) different/extra)"
$gotFonts = Get-TreeHashes (Join-Path $c 'LocalAppData\Microsoft\Windows\Fonts')
Check ($gotFonts.Count -eq 2 -and $gotFonts['Pretendard-ExtraBold.otf'] -eq (Hash (Join-Path $env:LOCALAPPDATA 'Microsoft\Windows\Fonts\Pretendard-ExtraBold.otf'))) "real exe: the two Pretendard faces in the test root's font folder ($($gotFonts.Keys -join ', '))"
            Check (-not @(Get-ChildItem -LiteralPath (Join-Path $c 'LocalAppData\AxicultusSetup') -Directory -ErrorAction SilentlyContinue).Count) 'real exe: expanded work folder cleaned up'
            Check (-not @(Get-ChildItem -LiteralPath $tmp -Force -ErrorAction SilentlyContinue).Count) 'real exe: the exe''s temp folder cleaned up'

            # 11d. Update over that install with data folders, through the real exe.
            foreach ($app in $exeApps) { Write-Bytes (Join-Path $c "$app\Admin\Songs.db") 'data'; Write-Bytes (Join-Path $c "$app\HolyBibles\개역개정.db") 'bible' }
            $sysFile = Join-Path $c "$($exeApps[-1])\Sys\AudioExtensions.txt"
            Write-Bytes $sysFile 'edited'
            $before = @{}; foreach ($app in $exeApps) { foreach ($d in 'Admin', 'HolyBibles') { $before["$app\$d"] = Get-TreeHashes (Join-Path $c "$app\$d") } }
            Remove-Item -LiteralPath (Join-Path $c 'LocalAppData\AxicultusSetup') -Recurse -Force
            $sw = [Diagnostics.Stopwatch]::StartNew()
            $r = Start-OutsideJob $exeHere ($exeEnv + @{ AXICULTUS_SETUP_ARGS = (Get-ExeArgs '-Yes') }) 2400
            $updSec = [math]::Round($sw.Elapsed.TotalSeconds)
            $log = Get-Log $c
            $same = $true; foreach ($k in $before.Keys) { $now = Get-TreeHashes (Join-Path $c $k); foreach ($f in $before[$k].Keys) { if ($now[$f] -ne $before[$k][$f]) { $same = $false } } }
            $updated = -not @($exeApps | Where-Object { $log -notmatch "업데이트 완료\] $_\r?\n" }).Count
            Check ($log -match '종료 코드: 0' -and $updated -and $same -and (Get-Content -LiteralPath $sysFile -Raw) -eq 'edited') "real exe update: $($exeApps -join ' and ') updated, data and Sys unchanged ($updSec s)"
            Check (-not @($exeApps | Where-Object { @(Get-ChildItem -LiteralPath (Join-Path $c "LocalAppData\${_}DeployBackup") -Directory -ErrorAction SilentlyContinue).Count -ne 1 }).Count) 'real exe update: backups made under the test root'
            Write-Host "timing: real exe $exeNo ($($exeApps -join ', ')) fresh install $freshSec s, update $updSec s"
        }
    }
  }
}

Write-Host ''
Write-Host "TOTAL: $script:pass PASS, $script:fail FAIL"
if ($script:fail) { exit 1 } else { exit 0 }
