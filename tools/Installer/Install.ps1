# Installs or updates Axicultuss (WinForms) or Axicultus (WPF) from this package: the apps the package holds (a112: one
# Setup exe an app; a package with both, as before a112, installs both).
# Runs under Windows PowerShell 5.1 on the broadcast PC. Saved as UTF-8 with BOM (Korean text).
# Package layout beside this script: either payload\ + runtimes\ + manifest.txt, or package.zip holding them.
param(
    [string]$AxicultussTarget = 'C:\Axicultuss',
    [string]$AxicultusTarget = 'C:\Axicultus',
    # (none named: every app the package holds)
    [string[]]$Apps = @(),
    [switch]$Yes,
    [switch]$PlanOnly,
    # Leaves the service preparation server out (and lets it run meanwhile: nothing may be saved through it then).
    [switch]$NoServer,
    # (a113) Puts this package's server and model files in also where a newer Setup exe put newer ones.
    [switch]$Downgrade,
    # Test and support overrides.
    [string]$DotnetRoot = '',
    [string]$ShortcutDir = '',
    [string]$RequireUnder = '',
    # Where the apps keep their settings (%APPDATA%) and the registry keys an earlier install left; a test run (with
    # -RequireUnder) uses <RequireUnder>\Roaming and no registry unless given.
    [string]$ProfileRoot = '',
    [string]$RegistryRoot = 'HKCU:\Software',
    # (a113) Run for Axicultus' first settings in place of the installed Axicultus.exe.
    [string]$InitSettingsExe = '',
    [string[]]$ExtraBlockingProcess = @(),
    [int]$TestFreeSpaceMB = -1
)

$ErrorActionPreference = 'Stop'
# (read here: inside Invoke-Install, $PSBoundParameters is that function's, which has none)
$registryGiven = $PSBoundParameters.ContainsKey('RegistryRoot')
$stamp = Get-Date -Format 'yyyyMMdd-HHmmss'
$dataFolders = 'Admin', 'Backgrounds', 'Documents', 'HolyBibles', 'Images', 'InfoScreens', 'Media', 'Powerpoint', 'Html', 'Music', 'User Images'
# Axicultus.Ocr is the OCR helper both apps start from ocr\; a leftover one keeps ocr\* locked.
$blockingNames = @('Axicultuss', 'Axicultus', 'Easislides', 'Axicultus.Ocr') + @($ExtraBlockingProcess | Where-Object { $_ })
$setupDir = Join-Path $env:LOCALAPPDATA 'AxicultusSetup'
# Model files the apps would otherwise download on first use (package folder models\<Name>\) go where the apps look
# for them: %LOCALAPPDATA%\Axicultus\<Name>\ of the user who runs the setup.
$modelsRoot = Join-Path $env:LOCALAPPDATA 'Axicultus'
# The service preparation MCP server (a089, package folder mcpserver\): per user, as the models, and where Claude's
# registration of an earlier version already points.
$serverDir = Join-Path $env:LOCALAPPDATA 'AxicultusMcpServer'
$logPath = Join-Path $setupDir "$stamp.log"
$margin = 200MB
$script:workDir = $null

function Say([string]$text = '', [string]$color = '') {
    if ($color) { Write-Host $text -ForegroundColor $color } else { Write-Host $text }
    if ($script:logReady) { Add-Content -LiteralPath $logPath -Value $text -Encoding UTF8 }
}

function Step([string]$text) { Say "  ... $text  (이 창을 닫지 마세요)" }

function Get-FullPath([string]$p) { [IO.Path]::GetFullPath($p).TrimEnd('\') }

function Test-Under([string]$path, [string]$root) {
    (Get-FullPath $path).StartsWith((Get-FullPath $root) + '\', [StringComparison]::OrdinalIgnoreCase)
}

# The preparation server blocks too when it runs from the folder replaced here (or where is not to be seen: Claude started
# as administrator). It saves into Admin, which must not change during the update, and Windows would rename its folder
# under it, so that the old server went on with the new files.
function Get-Blocking {
    @(Get-Process -ErrorAction SilentlyContinue | Where-Object {
        $blockingNames -contains $_.ProcessName -or
        (-not $NoServer -and $_.ProcessName -eq 'Axicultus.Mcp' -and (-not $_.Path -or (Test-Under $_.Path $serverDir))) })
}

function Get-BlockingText([object[]]$procs) {
    ($procs | ForEach-Object ProcessName | Sort-Object -Unique | ForEach-Object { if ($_ -eq 'Axicultus.Mcp') { "$_ (Claude가 켠 예배 준비 서버입니다. Claude Code와 Claude Desktop을 모두 끝내면 닫힙니다)" } else { $_ } }) -join ', '
}

function Get-FreeBytes([string]$path) {
    if ($TestFreeSpaceMB -ge 0) { return [long]$TestFreeSpaceMB * 1MB }
    (New-Object IO.DriveInfo([IO.Path]::GetPathRoot($path))).AvailableFreeSpace
}

# Throws (nothing changed yet) when a drive has less free space than the bytes planned for it plus a margin.
function Assert-FreeSpace([hashtable]$need) {
    foreach ($root in $need.Keys) {
        $free = Get-FreeBytes $root
        if ($free -lt $need[$root] + $margin) {
            throw "디스크 공간이 부족합니다: $root 에 약 $([math]::Ceiling(($need[$root] + $margin) / 1MB)) MB 가 필요한데 $([math]::Floor($free / 1MB)) MB 남아 있습니다. 공간을 비운 뒤 다시 실행해 주세요. (아무것도 바꾸지 않았습니다)"
        }
    }
}

function Add-Need([hashtable]$need, [string]$path, [long]$bytes) {
    $root = [IO.Path]::GetPathRoot($path).ToUpperInvariant()
    if ($need.ContainsKey($root)) { $need[$root] += $bytes } else { $need[$root] = $bytes }
}

function Get-StreamSha256([IO.Stream]$s) {
    $h = [Security.Cryptography.SHA256]::Create()
    try { ([BitConverter]::ToString($h.ComputeHash($s))) -replace '-', '' } finally { $h.Dispose() }
}

# Not Get-FileHash: under a PSModulePath inherited from pwsh 7 that cmdlet is missing in Windows PowerShell 5.1.
function Get-FileSha256([string]$path) {
    $s = New-Object IO.FileStream($path, [IO.FileMode]::Open, [IO.FileAccess]::Read, ([IO.FileShare]::ReadWrite -bor [IO.FileShare]::Delete))
    try { Get-StreamSha256 $s } finally { $s.Dispose() }
}

# Fingerprint of the data folders (and of Sys when it must stay): paths, sizes and times; full content for Admin and Sys.
function Get-DataHash([string]$root, [string[]]$names) {
    $sb = New-Object Text.StringBuilder
    foreach ($name in $names) {
        $dir = Join-Path $root $name
        if (-not (Test-Path -LiteralPath $dir)) { [void]$sb.Append("$name|MISSING`n"); continue }
        foreach ($f in Get-ChildItem -LiteralPath $dir -Recurse -Force | Where-Object { -not $_.PSIsContainer } | Sort-Object FullName) {
            [void]$sb.Append($f.FullName).Append('|').Append($f.Length).Append('|').Append($f.LastWriteTimeUtc.Ticks)
            if ($name -eq 'Admin' -or $name -eq 'Sys') { [void]$sb.Append('|').Append((Get-FileSha256 $f.FullName)) }
            [void]$sb.Append("`n")
        }
    }
    $ms = New-Object IO.MemoryStream(, [Text.Encoding]::UTF8.GetBytes($sb.ToString()))
    (Get-StreamSha256 $ms).Substring(0, 16)
}

function Test-Runtime([string]$framework) {
    $dir = Join-Path (Join-Path $DotnetRoot 'shared') $framework
    if (-not (Test-Path -LiteralPath $dir)) { return $null }
    $v = @(Get-ChildItem -LiteralPath $dir | Where-Object { $_.PSIsContainer -and $_.Name -match '^11\.\d+\.\d+$' } | ForEach-Object Name)
    if ($v.Count) { return ($v -join ', ') }
    $null
}

function Invoke-Robocopy([string[]]$roboArgs, [string]$what) {
    $out = & robocopy @roboArgs /R:1 /W:1 /NFL /NDL /NJH /NJS /NP
    if ($LASTEXITCODE -ge 8) {
        foreach ($line in @($out)) { if ("$line".Trim()) { Say "    robocopy: $line" } }
        throw "$what 실패 (robocopy 코드 $LASTEXITCODE)"
    }
}

# Renames a folder whole or not at all; tried again for a few seconds, as a virus scanner may still hold new files.
function Move-Folder([string]$from, [string]$to) {
    for ($i = 1; ; $i++) {
        try { [IO.Directory]::Move($from, $to); return } catch { if ($i -ge 5) { throw }; Start-Sleep -Seconds 1 }
    }
}

# ProductStorage.WorkingDirectory: <parent>\Axicultus, or <parent>\EasiSlides when only that one is there.
function Select-ProductFolder([string]$parent) {
    $now = Join-Path $parent 'Axicultus'; $before = Join-Path $parent 'EasiSlides'
    if (-not (Test-Path -LiteralPath $now -PathType Container) -and (Test-Path -LiteralPath $before -PathType Container)) { $before } else { $now }
}

# The working folder the server reads an app's lists in (--app): the one that app's settings name. $null when it has no
# settings file yet (it has not started; for Axicultus the installed app makes the file after the install, a113) or the
# folder is not there, as on an unplugged drive. For Axicultus as the app itself and the server decide
# (SettingsService.ApplyLegacyWorkingFolderFallback, DataRoot.WpfWorkingFolder): a folder that is not saved is its
# default under Documents, and that default gives way to the folder on the drive once that one is there: C:\Axicultus
# when this run installs into it (also where C:\EasiSlides is the one there now), else C:\Axicultus or C:\EasiSlides.
function Get-WorkFolder([string]$app, [string]$target, [bool]$newSettings) {
    if ($newSettings) { return $target }
    try {
        $saved = [IO.File]::ReadAllText((Join-Path $ProfileRoot "$app\settings.json")) | ConvertFrom-Json
        if ($app -eq 'Axicultuss') { $value = $saved.config.root_directory.value }
        else {
            if ("$($saved.SchemaVersion)" -notin '', '1') { return $null }   # (the app does not use such a file: it starts from its defaults)
            $usual = Select-ProductFolder $docsRoot
            $value = "$($saved.General.WorkingFolder)".Trim()
            if (-not $value) { $value = $usual }
            $onDrive = Select-ProductFolder $driveRoot
            if ($target -eq (Join-Path $driveRoot 'Axicultus')) { $onDrive = $target }
            # (a120: a saved default folder with a song database in it is the one in use and stays)
            $inUse = @('AxicultusDb.db', 'EasiSlidesDb.db' | Where-Object { Test-Path -LiteralPath (Join-Path $usual "Admin\Database\$_") -PathType Leaf }).Count
            if (-not $inUse -and [IO.Path]::GetFullPath($value) -eq [IO.Path]::GetFullPath($usual) -and ($onDrive -eq $target -or (Test-Path -LiteralPath $onDrive -PathType Container))) { $value = $onDrive }
        }
        $folder = Get-FullPath ([Environment]::ExpandEnvironmentVariables($value))
    } catch { return $null }
    if ($folder -eq $target -or (Test-Path -LiteralPath $folder -PathType Container)) { $folder }
}

# A recipe's settings as text, without editableFiles, serviceFolder and redesignFiles (each PC's own).
function Get-RecipeSettings([string]$path) {
    $j = [IO.File]::ReadAllText($path) | ConvertFrom-Json
    foreach ($own in 'editableFiles', 'serviceFolder', 'redesignFiles') { $j.PSObject.Properties.Remove($own) }
    ConvertTo-Json $j -Depth 20 -Compress
}

# Whole or not at all: the file goes in under a .part name, is checked, then takes its name (replacing an older file).
function Copy-Checked([string]$from, [string]$to, [string]$sha) {
    [void][IO.Directory]::CreateDirectory((Split-Path -Parent $to))
    try {
        Copy-Item -LiteralPath $from -Destination "$to.part" -Force
        if ((Get-FileSha256 "$to.part") -ne $sha) { throw "복사한 파일이 패키지의 파일과 다릅니다: $to" }
        if (Test-Path -LiteralPath $to) { Remove-Item -LiteralPath $to -Force }
        Move-Item -LiteralPath "$to.part" -Destination $to
    } finally { Remove-Item -LiteralPath "$to.part" -Force -ErrorAction SilentlyContinue }
}

# Fonts (a109) are installed for the user who runs the setup; a face counts as there when the PC or the user has it
# (the user's key only with $RegistryRoot: a test run reads no user registry).
$fontDir = Join-Path $env:LOCALAPPDATA 'Microsoft\Windows\Fonts'
function Test-Font([string]$face) {
    foreach ($k in @('HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Fonts') + @(if ($RegistryRoot) { Join-Path $RegistryRoot 'Microsoft\Windows NT\CurrentVersion\Fonts' })) {
        $p = Get-ItemProperty -LiteralPath $k -ErrorAction SilentlyContinue
        if ($p -and @($p.PSObject.Properties.Name | Where-Object { $_ -eq $face -or $_ -like "$face (*" }).Count) { return $true }
    }
    $false
}
# fonts\Pretendard-ExtraBold.otf -> Pretendard ExtraBold
function Get-FontFace([string]$rel) { [IO.Path]::GetFileNameWithoutExtension($rel).Replace('-', ' ') }
# (a113) What the setups of this PC put where, and of which version. A later run reads it: an older package does not
# replace a newer server or newer model files, and a PC whose settings a setup put in gets the other app's base
# settings too. The preparation server reads the apps' install folders from it. A file that cannot be read is none.
# The record alone is trusted for nothing a run can check: the server's version holds while every file of it is
# there with the hash its list names (an exe made before a113 replaces the server and leaves the record; a file of it
# may be gone), and base settings count as
# the setup's while their settings.json still has the hash it was written with (changed since, they are the PC's own).
$recordPath = Join-Path $setupDir 'installed.json'
# The model files of the record's "models" version, a line each: hash, tab, path as in the package. With it a file
# that differs from an older package's is known for the newer one's, or for a copy or download cut short.
$modelListPath = Join-Path $setupDir 'installed-models.txt'
# The same for the server's files (paths as in the server's folder).
$serverListPath = Join-Path $setupDir 'installed-server.txt'
# A list counts only for the version the record names (its first line): the two files are written one after the
# other, and a run can end between them. Path -> hash; none when it is not there, not that version or not readable.
function Read-List([string]$path, $part) {
    try {
        $lines = [IO.File]::ReadAllLines($path)
        if ($lines[0] -ne "#`t$($part.commit)`t$($part.commitTime)") { return $null }
        $map = @{}
        foreach ($l in @($lines | Select-Object -Skip 1)) { $cols = $l.Split("`t"); if ($cols.Count -ne 2) { return $null }; $map[$cols[1]] = $cols[0] }
        if ($map.Count) { return $map }
    } catch { }
    $null
}
function Write-Whole([string]$path, [string[]]$lines) {
    [IO.File]::WriteAllLines("$path.part", $lines, (New-Object Text.UTF8Encoding($false)))
    if (Test-Path -LiteralPath $path) { Remove-Item -LiteralPath $path -Force }
    Move-Item -LiteralPath "$path.part" -Destination $path
}
function Read-Record {
    $r = @{ apps = @{}; server = $null; models = $null; baseSettings = @{} }
    try {
        $j = [IO.File]::ReadAllText($recordPath) | ConvertFrom-Json
        if ($j.apps) { foreach ($p in @($j.apps.PSObject.Properties)) { $r.apps[$p.Name] = @{ folder = "$($p.Value.folder)"; commit = "$($p.Value.commit)"; commitTime = [long]$p.Value.commitTime } } }
        foreach ($part in 'server', 'models') { if ($j.$part) { $r[$part] = @{ commit = "$($j.$part.commit)"; commitTime = [long]$j.$part.commitTime; sha256 = "$($j.$part.sha256)" } } }
        if ($j.baseSettings -is [Management.Automation.PSCustomObject]) { foreach ($p in @($j.baseSettings.PSObject.Properties)) { $r.baseSettings[$p.Name] = "$($p.Value)" } }
    } catch { }
    $r
}
# Whole or not at all, as every file this script writes.
function Write-Record($r) {
    $apps = [ordered]@{}
    foreach ($k in @($r.apps.Keys | Sort-Object)) { $apps[$k] = [ordered]@{ folder = $r.apps[$k].folder; commit = $r.apps[$k].commit; commitTime = $r.apps[$k].commitTime } }
    $base = [ordered]@{}
    foreach ($k in @($r.baseSettings.Keys | Sort-Object)) { $base[$k] = $r.baseSettings[$k] }
    $doc = [ordered]@{ apps = $apps; server = $r.server; models = $r.models; baseSettings = $base }
    [IO.File]::WriteAllText("$recordPath.part", (ConvertTo-Json $doc -Depth 5), (New-Object Text.UTF8Encoding($false)))
    if (Test-Path -LiteralPath $recordPath) { Remove-Item -LiteralPath $recordPath -Force }
    Move-Item -LiteralPath "$recordPath.part" -Destination $recordPath
}
# ---- Main -------------------------------------------------------------------------------------------------------
$script:exitCode = 1
function Invoke-Install {
    $results = New-Object Collections.ArrayList
    $Apps = @($Apps | ForEach-Object { $_ -split ',' } | ForEach-Object { $_.Trim() } | Where-Object { $_ })
    foreach ($a in $Apps) { if ($a -ne 'Axicultuss' -and $a -ne 'Axicultus') { throw "알 수 없는 앱 이름: $a (Axicultuss 또는 Axicultus). 아무것도 바꾸지 않았습니다." } }
    # A relative path would land in the Setup exe's temp folder, 'D:\' or 'D:x' is drive-relative or a whole drive.
    $rawTargets = @{ 'Axicultuss' = $AxicultussTarget; 'Axicultus' = $AxicultusTarget }
    # (before the package is read the apps it holds are not known: then both targets are checked)
    $named = $Apps; if (-not $named.Count) { $named = @('Axicultuss', 'Axicultus') }
    foreach ($a in $named) {
        $raw = "$($rawTargets[$a])".Trim()
        if ($raw -notmatch '^[A-Za-z]:\\' -or $raw.TrimEnd('\').Length -le 2) { throw "설치 폴더는 드라이브 문자로 시작하는 전체 경로여야 합니다 (예: D:\$a): '$raw'. 아무것도 바꾸지 않았습니다." }
    }
    $targets = @{ 'Axicultuss' = (Get-FullPath $AxicultussTarget); 'Axicultus' = (Get-FullPath $AxicultusTarget) }
    if (-not $DotnetRoot) {
        $pf = $env:ProgramW6432
        if (-not $pf) { $pf = $env:ProgramFiles }
        $DotnetRoot = Join-Path $pf 'dotnet'
    }
    if (-not $ShortcutDir) { $ShortcutDir = [Environment]::GetFolderPath('Desktop') }
    if (-not $ProfileRoot) {
        if ($RequireUnder) { $ProfileRoot = Join-Path $RequireUnder 'Roaming'; if (-not $registryGiven) { $RegistryRoot = '' } }
        else { $ProfileRoot = [Environment]::GetFolderPath('ApplicationData') }
    }

    # Where Axicultus has its default working folders (a test run: under <RequireUnder>).
    $docsRoot = [Environment]::GetFolderPath('MyDocuments'); $driveRoot = 'C:\'
    if ($RequireUnder) { $docsRoot = Join-Path $RequireUnder 'Documents'; $driveRoot = Join-Path $RequireUnder 'Drive' }

    if ($RequireUnder) {
        # Guard for tests: every place this run may write must lie under the given folder.
        $check = @($setupDir, $ShortcutDir, $modelsRoot, $serverDir) + @($named | ForEach-Object { $targets[$_]; (Join-Path $env:LOCALAPPDATA "${_}DeployBackup"); (Join-Path $ProfileRoot $_) })
        foreach ($p in $check) { if (-not (Test-Under $p $RequireUnder)) { throw "RequireUnder: '$p' is not under '$RequireUnder'; nothing was done" } }
    }

    [void][IO.Directory]::CreateDirectory($setupDir)
    $script:logReady = $true
    Say "=== Axicultus 설치 프로그램  ($(Get-Date -Format 'yyyy-MM-dd HH:mm:ss'))"
    Say "로그 파일: $logPath"
    Say "실행 중이면 설치하지 않는 프로그램: $((@($blockingNames) + @(if (-not $NoServer) { 'Axicultus.Mcp' })) -join ', ')"

    $running = Get-Blocking
    if ($running.Count) {
        throw "실행 중인 프로그램이 있습니다: $(Get-BlockingText $running)`n  이 프로그램을 모두 닫은 뒤 설치 파일을 다시 실행해 주세요. 창이 보이지 않으면 작업 관리자에서 끝내 주세요. (아무것도 바꾸지 않았습니다)"
    }
    # Work folders left by an earlier run that was closed mid-way.
    foreach ($old in @(Get-ChildItem -LiteralPath $setupDir -Directory -Filter 'work-*' -ErrorAction SilentlyContinue)) {
        Remove-Item -LiteralPath $old.FullName -Recurse -Force -ErrorAction SilentlyContinue
    }

    # ---- Package: expand the inner archive when run from the Setup exe, then check every file against the manifest.
    $pkg = $PSScriptRoot
    if (-not (Test-Path -LiteralPath (Join-Path $pkg 'manifest.txt'))) {
        $zip = Join-Path $PSScriptRoot 'package.zip'
        if (-not (Test-Path -LiteralPath $zip)) { throw "설치 패키지가 없습니다 (manifest.txt / package.zip): $PSScriptRoot" }
        Add-Type -AssemblyName System.IO.Compression.FileSystem
        $za = [IO.Compression.ZipFile]::OpenRead($zip)
        try { $zipBytes = [long]($za.Entries | Measure-Object -Property Length -Sum).Sum } finally { $za.Dispose() }
        $need = @{}; Add-Need $need $setupDir $zipBytes; Assert-FreeSpace $need
        $script:workDir = Join-Path $setupDir "work-$stamp"
        Step '설치 파일을 푸는 중입니다 (몇 분 걸릴 수 있습니다)'
        [IO.Compression.ZipFile]::ExtractToDirectory($zip, $script:workDir)
        $pkg = $script:workDir
    }
    Step '패키지 검사 중 (모든 파일의 SHA-256 확인)'
    $manifest = @(Get-Content -LiteralPath (Join-Path $pkg 'manifest.txt') -Encoding UTF8 | Where-Object { $_ -and -not $_.StartsWith('#') } | ForEach-Object { , ($_ -split "`t") })
    $files = @($manifest | Where-Object { $_[0] -eq 'file' })
    $info = @{}; foreach ($m in $manifest | Where-Object { $_[0] -eq 'info' }) { $info[$m[1]] = $m[2] }
    $bad = @()
    foreach ($m in $files) {
        $p = Join-Path $pkg $m[3]
        if (-not (Test-Path -LiteralPath $p -PathType Leaf)) { $bad += "없음: $($m[3])"; continue }
        if ((Get-FileSha256 $p) -ne $m[1]) { $bad += "내용 다름: $($m[3])" }
    }
    $listed = @{}; foreach ($m in $files) { $listed[$m[3].ToLowerInvariant()] = $true }
    foreach ($f in Get-ChildItem -LiteralPath $pkg -Recurse -Force | Where-Object { -not $_.PSIsContainer }) {
        $rel = $f.FullName.Substring($pkg.TrimEnd('\').Length + 1)
        if ($rel -ne 'manifest.txt' -and $rel -ne 'Install.ps1' -and -not $listed.ContainsKey($rel.ToLowerInvariant())) { $bad += "목록에 없는 파일: $rel" }
    }
    if ($bad.Count -or -not $files.Count) {
        foreach ($b in $bad | Select-Object -First 20) { Say "  $b" 'Red' }
        throw "설치 패키지가 손상되었습니다 ($($bad.Count)건). 아무것도 설치하지 않았습니다. 설치 파일을 다시 받아 주세요."
    }
    Say "패키지 정상: 파일 $($files.Count)개  (빌드 커밋 $($info['commit']), 빌드 날짜 $($info['built']))"
    # (a113) The time of the package's commit orders the packages; the two exes of one build have the same. A part of
    # this PC that a newer package put in is kept, unless -Downgrade. A package without the time (made before a113)
    # and a PC without a record are as before: the package's files go in.
    $pkgTime = 0L; [void][long]::TryParse("$($info['commitTime'])", [ref]$pkgTime)
    $record = Read-Record
    $newerHere = { param($part) -not $Downgrade -and $pkgTime -gt 0 -and $part -and $part.commitTime -gt $pkgTime }
    $held = @('Axicultuss', 'Axicultus' | Where-Object { $hasExe = "payload\$_\$_.exe"; @($files | Where-Object { $_[3] -eq $hasExe }).Count })
    if (-not $held.Count) { throw '이 설치 파일에는 앱이 들어 있지 않습니다. 아무것도 바꾸지 않았습니다. 설치 파일을 다시 받아 주세요.' }
    foreach ($a in $Apps) { if ($held -notcontains $a) { throw "이 설치 파일에는 $a 이(가) 들어 있지 않습니다 (들어 있는 앱: $($held -join ', ')). $a 설치 파일을 실행해 주세요. 아무것도 바꾸지 않았습니다." } }
    if (-not $Apps.Count) { $Apps = $held }
    $appBytes = @{}
    foreach ($app in $Apps) { $appBytes[$app] = [long](@($files | Where-Object { $_[3].StartsWith("payload\$app\", [StringComparison]::OrdinalIgnoreCase) } | ForEach-Object { [long]$_[2] }) | Measure-Object -Sum).Sum }
    # Model files: only those missing at the user's folder, or different there (a download cut short), are copied.
    $modelFiles = @($files | Where-Object { $_[3].StartsWith('models\', [StringComparison]::OrdinalIgnoreCase) })
    # (a113) The files a newer package put in are kept, as the server is: only while they are whole, every file of its
    # list there with its hash. Then this package adds what that one does not hold. A newer set with a file gone or cut
    # short (or put back by an exe made before a113) is not mended with this package's older file among the newer
    # ones: every file that differs is copied, as before a113, and the PC has this package's whole set.
    $newerModels = @{}; $hashHere = @{}; $modelsBroken = $false
    if (& $newerHere $record.models) {
        $listed = Read-List $modelListPath $record.models
        try {
            foreach ($rel in @($listed.Keys)) {
                $t = Join-Path $modelsRoot $rel.Substring(7)
                if (Test-Path -LiteralPath $t -PathType Leaf) { $hashHere[$rel] = Get-FileSha256 $t }
                if ($hashHere[$rel] -ne $listed[$rel]) { $modelsBroken = $true; break }
            }
        } catch { $modelsBroken = $true }
        if ($listed -and -not $modelsBroken) { $newerModels = $listed } else { $modelsBroken = $true }
    }
    # (a model's or an engine's own folder: models\Singing, models\Kiwi\0.25.0, models\Engines\homr-1.0.0)
    $groupOf = { param($rel) $s = $rel.Split('\'); if ($s.Count -gt 3) { "$($s[1])\$($s[2])" } else { $s[1] } }
    $newerGroups = @{}; foreach ($rel in $newerModels.Keys) { $newerGroups[(& $groupOf $rel)] = $true }
    $modelCopy = @(); $modelKept = 0
    foreach ($m in $modelFiles) {
        $t = Join-Path $modelsRoot $m[3].Substring(7)
        if (-not (Test-Path -LiteralPath $t -PathType Leaf)) {
            # (a file the newer build left out of a folder it holds stays out: that folder is the newer build's, whole)
            if ($newerGroups[(& $groupOf $m[3])]) { $modelKept++ } else { $modelCopy += , $m }
            continue
        }
        $there = $hashHere[$m[3]]; if (-not $there) { $there = Get-FileSha256 $t }
        if ($there -ne $m[1]) { if ($newerModels[$m[3]] -eq $there) { $modelKept++ } else { $modelCopy += , $m } }
    }
    # A folder's mark is copied last of all: Kiwi's "ready", and the engines' programs, by which the server and the score
    # editor take an engine for there (a copy cut short then leaves the engine missing, not broken).
    $lastNames = 'ready', 'python.exe', 'MuseScore4.exe'
    $modelCopy = @($modelCopy | Where-Object { $lastNames -notcontains [IO.Path]::GetFileName($_[3]) }) + @($modelCopy | Where-Object { $lastNames -contains [IO.Path]::GetFileName($_[3]) })
    $modelBytes = [long](@($modelCopy | ForEach-Object { [long]$_[2] }) | Measure-Object -Sum).Sum
    $isEngine = { $args[0][3].StartsWith('models\Engines\', [StringComparison]::OrdinalIgnoreCase) }
    $engineFiles = @($modelFiles | Where-Object { & $isEngine $_ })
    $engineCopy = @($modelCopy | Where-Object { & $isEngine $_ })
    $engineBytes = [long](@($engineCopy | ForEach-Object { [long]$_[2] }) | Measure-Object -Sum).Sum
    $fontFiles = @($files | Where-Object { $_[3] -like 'fonts\*.otf' -or $_[3] -like 'fonts\*.ttf' })
    $fontNew = @($fontFiles | Where-Object { -not (Test-Font (Get-FontFace $_[3])) })

    # ---- Plan.
    $plan = @{}
    $need = @{}
    Say ''
    Say "--- 설치 계획 ---  (프로그램 버전: 커밋 $($info['commit']), 빌드 $($info['built']))"
    foreach ($app in $Apps) {
        $dst = $targets[$app]
        if (Test-Path -LiteralPath (Join-Path $dst "$app.exe") -PathType Leaf) {
            $plan[$app] = 'update'; Say "  $app : 업데이트  ($dst)  - 데이터 폴더와 설정은 그대로 둡니다"
            $was = $record.apps[$app]
            if ($was -and $pkgTime -gt 0 -and $was.commitTime -gt $pkgTime -and $was.folder -eq $dst) { Say "    주의: 지금 설치된 $app (커밋 $($was.commit))이 이 설치 파일(커밋 $($info['commit']))보다 새 버전입니다. 계속하면 이전 버전으로 돌아갑니다." 'Yellow' }
            Add-Need $need $dst $appBytes[$app]; Add-Need $need $env:LOCALAPPDATA $appBytes[$app]
        } elseif (-not (Test-Path -LiteralPath $dst) -or ((Test-Path -LiteralPath $dst -PathType Container) -and -not @(Get-ChildItem -LiteralPath $dst -Force).Count)) {
            $plan[$app] = 'fresh'; Say "  $app : 새로 설치  ($dst)"
            Add-Need $need $dst $appBytes[$app]
        } else { $plan[$app] = 'refuse'; Say "  $app : 설치하지 않음  ($dst 에 파일이 있지만 $app.exe 가 없습니다: 설치 폴더가 아닙니다)" 'Yellow' }
    }
    $runtimeLines = @($manifest | Where-Object { $_[0] -eq 'runtime' })
    Say "  .NET 11 런타임 ($DotnetRoot):"
    foreach ($r in $runtimeLines) {
        $v = Test-Runtime $r[1]
        if ($v) { Say "    $($r[1]) : 설치되어 있음 ($v) - 건너뜀" } else { Say "    $($r[1]) : 없음 - 함께 들어 있는 설치 파일로 설치합니다 (관리자 확인 창이 뜨면 '예')" 'Yellow' }
    }
    if ($modelCopy.Count -gt $engineCopy.Count) {
        Say "  인식 모델 (찬양 '자동' 넘김, 악보 가사 띄어쓰기): 파일 $($modelCopy.Count - $engineCopy.Count)개, 약 $([math]::Ceiling(($modelBytes - $engineBytes) / 1MB)) MB 를 $modelsRoot 에 복사합니다"
    } elseif ($modelFiles.Count -gt $engineFiles.Count) { Say "  인식 모델 (찬양 '자동' 넘김, 악보 가사 띄어쓰기): 이미 있음 - 건너뜀  ($modelsRoot)" }
    if ($engineCopy.Count) {
        Say "  악보 엔진 (악보 읽기 homr, 악보 그리기 MuseScore): 파일 $($engineCopy.Count)개, 약 $([math]::Ceiling($engineBytes / 1MB)) MB 를 $(Join-Path $modelsRoot 'Engines') 에 복사합니다"
    } elseif ($engineFiles.Count) { Say "  악보 엔진 (악보 읽기 homr, 악보 그리기 MuseScore): 이미 있음 - 건너뜀  ($(Join-Path $modelsRoot 'Engines'))" }
    if ($modelKept) { Say "  인식 모델과 악보 엔진: 더 새 설치 파일(커밋 $($record.models.commit))이 넣은 파일 $modelKept 개는 그대로 둡니다" }
    if ($modelsBroken -and $modelCopy.Count) { Say "  인식 모델과 악보 엔진: 더 새 설치 파일(커밋 $($record.models.commit))이 넣은 파일 중 없거나 달라진 것이 있어, 이 설치 파일의 것으로 맞춥니다" }
    if ($modelCopy.Count) { Add-Need $need $modelsRoot $modelBytes }
    if ($fontNew.Count) {
        Say "  글꼴 (악보의 '모던' 모양): $(@($fontNew | ForEach-Object { Get-FontFace $_[3] }) -join ', ') 을(를) 이 사용자에게 설치합니다  ($fontDir)"
        Add-Need $need $fontDir ([long](@($fontNew | ForEach-Object { [long]$_[2] }) | Measure-Object -Sum).Sum)
    } elseif ($fontFiles.Count) { Say "  글꼴 (악보의 '모던' 모양): 이미 있음 - 건너뜀" }
    $todo = @($Apps | Where-Object { $plan[$_] -ne 'refuse' })
    # a085: the base data (basedata\<App>\<folder>) goes only into a data folder that is missing; the base settings
    # (baseprofile\<App>\) only on a PC where neither app nor EasiSlides has left settings (files or registry), so a
    # PC's own settings and an app's own import of them always win. (a113) Settings a setup put in are not the PC's
    # own: while the base settings a run put in are still as written (the record holds their hash), an app that has
    # no settings file gets its own too, also from the other exe run later. Before a113 the second exe took the first
    # one's settings for the PC's and put none in, so Axicultus took over Axicultuss' settings and working folder on
    # its first start. Settings changed since are the PC's own: the app then takes them over, as on any PC in use.
    $seedDirs = @{}
    foreach ($app in $todo) {
        # (the package's folders, not its files: an empty data folder such as Media is base data too)
        $baseDir = Join-Path $pkg "basedata\$app"
        $have = @(if (Test-Path -LiteralPath $baseDir) { Get-ChildItem -LiteralPath $baseDir | Where-Object { $_.PSIsContainer -and $dataFolders -contains $_.Name } | ForEach-Object Name })
        $seedDirs[$app] = @($have | Where-Object { -not (Test-Path -LiteralPath (Join-Path $targets[$app] $_)) })
        if ($seedDirs[$app].Count) {
            $bytes = [long](@($files | Where-Object { $p = $_[3].Split('\'); $p.Count -gt 3 -and $p[0] -eq 'basedata' -and $p[1] -eq $app -and $seedDirs[$app] -contains $p[2] } | ForEach-Object { [long]$_[2] }) | Measure-Object -Sum).Sum
            Say "  $app 기본 데이터: 없는 폴더만 채웁니다 ($($seedDirs[$app] -join ', '); 약 $([math]::Ceiling($bytes / 1MB)) MB)"
            Add-Need $need $targets[$app] $bytes
        } elseif ($have.Count) { Say "  $app 기본 데이터: 데이터 폴더가 모두 있어 그대로 둡니다" }
    }
    $seedApps = @{}
    if (@($files | Where-Object { $_[3].StartsWith('baseprofile\', [StringComparison]::OrdinalIgnoreCase) }).Count -and $todo.Count) {
        # (AxicultusNext, EasiSlidesNext: the earlier WPF profiles, which Axicultus takes over on its first start)
        $earlier = @('Axicultuss', 'Axicultus', 'AxicultusNext', 'EasiSlidesNext' | Where-Object { Test-Path -LiteralPath (Join-Path (Join-Path $ProfileRoot $_) 'settings.json') })
        if ($RegistryRoot) { $earlier += @('Axicultuss', 'Axicultus', 'EasiSlides' | Where-Object { Test-Path -LiteralPath (Join-Path $RegistryRoot $_) } | ForEach-Object { "레지스트리 $_" }) }
        foreach ($app in $todo) {
            $has = @($files | Where-Object { $_[3].StartsWith("baseprofile\$app\", [StringComparison]::OrdinalIgnoreCase) }).Count
            $own = Test-Path -LiteralPath (Join-Path (Join-Path $ProfileRoot $app) 'settings.json')
            $asWritten = @($record.baseSettings.Keys | Where-Object { $sf = Join-Path (Join-Path $ProfileRoot $_) 'settings.json'; (Test-Path -LiteralPath $sf -PathType Leaf) -and (Get-FileSha256 $sf) -eq $record.baseSettings[$_] })
            # (any other settings are the PC's own: the registry, an earlier profile, base settings changed since)
            $seedApps[$app] = [bool]((-not $earlier.Count) -or ($asWritten.Count -and $has -and -not $own -and -not @($earlier | Where-Object { $asWritten -notcontains $_ }).Count))
        }
        $seeding = @($todo | Where-Object { $seedApps[$_] })
        if (-not $earlier.Count) { Say "  기본 설정: 이 PC에 설정이 없어 넣습니다 ($ProfileRoot)" }
        elseif ($seeding.Count) { Say "  기본 설정: 이 PC의 설정은 설치 파일이 넣은 그대로여서, 설정이 없는 $($seeding -join ', ') 에도 넣습니다 ($ProfileRoot)" }
        else { Say "  기본 설정: 이 PC의 설정이 있어 그대로 둡니다 ($($earlier -join ', '))" }
    }
    # a089: the service preparation server goes in with either app (a112; before that with Axicultuss only), whose lists
    # it prepares; its recipes go into that app's working folder, each only where there is none of its name (a PC's own
    # recipes hold that PC's file paths).
    $serverFiles = @($files | Where-Object { $_[3].StartsWith('mcpserver\', [StringComparison]::OrdinalIgnoreCase) })
    # (a109: mcpdata\ holds the server's data from Admin\Mcp, the score backgrounds and service-prep.json)
    $mcpDataFiles = @($files | Where-Object { $_[3].StartsWith('mcpdata\', [StringComparison]::OrdinalIgnoreCase) })
    $withServer = $serverFiles.Count -and -not $NoServer -and $todo.Count
    $serverNew = @()
    $serverKept = $false
    $serverMark = "$(@($serverFiles | Where-Object { $_[3] -eq 'mcpserver\Axicultus.Mcp.dll' } | ForEach-Object { $_[1] })[0])"
    $workFolders = @{}
    if ($withServer) {
        foreach ($m in $serverFiles) {
            $t = Join-Path $serverDir $m[3].Substring(10)
            if (-not (Test-Path -LiteralPath $t -PathType Leaf) -or (Get-FileSha256 $t) -ne $m[1]) { $serverNew += , $m }
        }
        # (a113) One server serves both apps: the older exe of two must not put its older server under the newer app.
        # ... and it is kept only whole: a server with a file gone or changed is replaced, as before a113.
        $serverWhole = $false
        if ($serverNew.Count -and (& $newerHere $record.server)) {
            $listed = Read-List $serverListPath $record.server
            try {
                $serverWhole = [bool]$listed
                foreach ($rel in @($listed.Keys)) {
                    $t = Join-Path $serverDir $rel
                    if (-not (Test-Path -LiteralPath $t -PathType Leaf) -or (Get-FileSha256 $t) -ne $listed[$rel]) { $serverWhole = $false; break }
                }
            } catch { $serverWhole = $false }
        }
        if ($serverWhole) {
            $serverNew = @(); $serverKept = $true
            Say "  예배 준비 서버 (Claude용): 더 새 버전(커밋 $($record.server.commit))이 이미 있어 그대로 둡니다  ($serverDir)"
        } elseif ($serverNew.Count) {
            Say "  예배 준비 서버 (Claude용): $serverDir 에 넣습니다"
            Add-Need $need $serverDir ([long](@($serverFiles | ForEach-Object { [long]$_[2] }) | Measure-Object -Sum).Sum)

        } else { Say "  예배 준비 서버 (Claude용): 같은 버전이 이미 있음 - 건너뜀  ($serverDir)" }
        foreach ($app in $todo) {
            $workFolder = Get-WorkFolder $app $targets[$app] ([bool]$seedApps[$app])
            $workFolders[$app] = $workFolder
            if ($workFolder) {
                Say "    $app 대응표: $(Join-Path $workFolder 'Admin\Mcp\recipes') 에 없는 것만 넣습니다"
                if ($mcpDataFiles.Count) { Say "    $app 악보 배경 그림과 service-prep.json: $(Join-Path $workFolder 'Admin\Mcp') 에 없는 것만 넣습니다" }
            } elseif ($app -eq 'Axicultus' -and -not (Test-Path -LiteralPath (Join-Path $ProfileRoot 'Axicultus\settings.json'))) {
                Say "    Axicultus 대응표: 설치한 뒤 Axicultus의 첫 설정을 만들고, 그 설정의 작업 폴더에 넣습니다"
            }
            if ($RequireUnder -and $workFolder -and -not (Test-Under $workFolder $RequireUnder)) { throw "RequireUnder: '$workFolder' is not under '$RequireUnder'; nothing was done" }
        }
    }
    Say '  설치하는 동안 이 창을 닫지 마세요.'
    Assert-FreeSpace $need

    if ($PlanOnly) { Say ''; Say '계획만 표시했습니다 (-PlanOnly). 아무것도 바꾸지 않았습니다.'; $script:exitCode = 0; return }
    if ($todo.Count -and -not $Yes) {
        Say ''
        # Keys pressed while the package was being checked must not answer the question.
        try { if (-not [Console]::IsInputRedirected) { while ([Console]::KeyAvailable) { [void][Console]::ReadKey($true) } } } catch { }
        # Korean input mode turns y/n into ㅛ/ㅜ, so those count too; an unknown answer asks again.
        while ($true) {
            $answer = Read-Host '계속하려면 Enter 또는 Y, 취소하려면 N 을 누르세요'
            Add-Content -LiteralPath $logPath -Value "answer: [$answer]" -Encoding UTF8
            if ($null -eq $answer) { $a = 'n' } else { $a = $answer.Trim().ToLowerInvariant() }
            if (@('', 'y', 'yes', 'ㅛ', '예') -contains $a) { break }
            if (@('n', 'no', 'ㅜ', '아니오', '아니요') -contains $a) { Say '취소했습니다. 아무것도 바꾸지 않았습니다.'; $script:exitCode = 1; return }
            Say "  알 수 없는 답입니다: '$answer'  (Enter 또는 Y = 계속, N = 취소)"
        }
    }

    # ---- Runtimes: each missing framework gets its bundled Microsoft installer once.
    $restartNeeded = $false
    $ran = @{}
    $runtimeError = $null
    foreach ($r in @($runtimeLines | Where-Object { $todo.Count })) {
        if ((Test-Runtime $r[1]) -or $ran.ContainsKey($r[2])) { continue }
        $exe = Join-Path $pkg $r[2]
        Say ''
        Step "런타임 설치 중: $($r[2]) (끝날 때까지 기다립니다)"
        $p = Start-Process -FilePath $exe -ArgumentList '/install', '/quiet', '/norestart' -Wait -PassThru
        $ran[$r[2]] = $p.ExitCode
        if ($p.ExitCode -eq 3010) { $restartNeeded = $true; Say '  완료 (코드 3010: 설치는 되었고, 나중에 컴퓨터를 다시 시작해야 합니다)' }
        elseif ($p.ExitCode -eq 0) { Say '  완료 (코드 0)' }
        elseif ($p.ExitCode -eq 1602) { $runtimeError = "런타임 설치가 취소되었습니다 (코드 1602: 관리자 확인 창에서 '예'를 눌러야 합니다. 일반 사용자는 관리자 암호가 필요합니다)"; break }
        elseif ($p.ExitCode -eq 1618) { $runtimeError = '런타임을 설치하지 못했습니다 (코드 1618: 다른 설치가 진행 중입니다. Windows 업데이트 등이 끝날 때까지 기다린 뒤 다시 실행해 주세요)'; break }
        else { $runtimeError = "런타임 설치 실패: $($r[2]) (코드 $($p.ExitCode)). 자세한 내용은 %TEMP% 폴더의 Microsoft*.log 파일에 있습니다"; break }
    }
    if ($todo.Count -and -not $runtimeError) {
        $missing = @($runtimeLines | Where-Object { -not (Test-Runtime $_[1]) } | ForEach-Object { $_[1] })
        if ($missing.Count) { $runtimeError = "런타임 설치 후에도 없음: $($missing -join ', ')" }
    }
    if ($runtimeError) { Say $runtimeError 'Red' }

    # ---- Apps.
    $hashMap = @{}; foreach ($m in $files) { $hashMap[$m[3]] = $m[1] }
    foreach ($app in $Apps) {
        $res = [ordered]@{ App = $app; Status = ''; Lines = (New-Object Collections.ArrayList) }
        [void]$results.Add($res)
        $dst = $targets[$app]
        $backup = $null
        $changing = $false   # true once the copy into the target has started
        Say ''
        Say "=== $app ($dst)"
        try {
            if ($plan[$app] -eq 'refuse') {
                $res.Status = '건너뜀'
                [void]$res.Lines.Add("$dst 은(는) 비어 있지 않은데 $app.exe 가 없어 설치 폴더가 아닙니다. 아무것도 바꾸지 않았습니다.")
                [void]$res.Lines.Add("다른 폴더에 설치하려면: 명령 프롬프트(cmd)에서  set AXICULTUS_SETUP_ARGS=-${app}Target `"D:\$app`"  를 입력하고, 같은 창에서 설치 파일(exe)을 실행하세요.")
                continue
            }
            if ($runtimeError) { throw "런타임이 준비되지 않아 설치하지 않았습니다 ($runtimeError)" }
            $running = Get-Blocking
            if ($running.Count) { throw "실행 중: $(Get-BlockingText $running) (닫은 뒤 다시 실행해 주세요)" }
            $src = Join-Path $pkg "payload\$app"
            if (-not (Test-Path -LiteralPath (Join-Path $src "$app.exe"))) { throw "패키지에 $app.exe 가 없습니다" }
            $srcDirs = @(Get-ChildItem -LiteralPath $src | Where-Object { $_.PSIsContainer } | ForEach-Object Name)
            $clash = @($srcDirs | Where-Object { $dataFolders -contains $_ })
            if ($clash.Count) { throw "패키지에 데이터 폴더 이름이 있습니다: $($clash -join ', ')" }
            $keepSys = ($srcDirs -contains 'Sys') -and (Test-Path -LiteralPath (Join-Path $dst 'Sys'))
            $copyDirs = @($srcDirs | Where-Object { -not ($keepSys -and $_ -eq 'Sys') })
            $watch = @($dataFolders | Where-Object { $seedDirs[$app] -notcontains $_ }); if ($keepSys) { $watch += 'Sys' }

            $before = $null
            if ($plan[$app] -eq 'update') {
                Step '데이터 폴더 상태 기록 중'
                $before = Get-DataHash $dst $watch
                Step '이전 프로그램 파일 백업 중'
                $bk = Join-Path (Join-Path $env:LOCALAPPDATA "${app}DeployBackup") $stamp
                try {
                    [void][IO.Directory]::CreateDirectory($bk)
                    Get-ChildItem -LiteralPath $dst -Force | Where-Object { -not $_.PSIsContainer } | Copy-Item -Destination $bk -Force
                    foreach ($d in $copyDirs) {
                        if (Test-Path -LiteralPath (Join-Path $dst $d)) { Invoke-Robocopy @((Join-Path $dst $d), (Join-Path $bk $d), '/E') "백업($d)" }
                    }
                } catch {
                    # An incomplete backup is no way back: remove it so it is never taken for the old version.
                    Remove-Item -LiteralPath $bk -Recurse -Force -ErrorAction SilentlyContinue
                    throw "백업 실패: $($_.Exception.Message)"
                }
                $backup = $bk
                $nb = @(Get-ChildItem -LiteralPath $backup -Recurse -Force | Where-Object { -not $_.PSIsContainer }).Count
                Say "  백업: $backup (파일 $nb 개)"
                [void]$res.Lines.Add("백업 폴더: $backup (이전 프로그램 파일 $nb 개)")
            }
            $running = Get-Blocking
            if ($running.Count) { throw "실행 중: $(Get-BlockingText $running) (닫은 뒤 다시 실행해 주세요)" }

            # Copy without purge: nothing at the target is ever deleted.
            Step '프로그램 파일 복사 중'
            $changing = $true
            $roboArgs = @($src, $dst, '/E', '/XF', '*.log')
            if ($keepSys) { $roboArgs += @('/XD', (Join-Path $src 'Sys')) }
            Invoke-Robocopy $roboArgs '복사'

            Step '설치된 파일 확인 중'
            $n = 0; $diff = 0
            foreach ($key in $hashMap.Keys) {
                $prefix = "payload\$app\"
                if (-not $key.StartsWith($prefix, [StringComparison]::OrdinalIgnoreCase)) { continue }
                $rel = $key.Substring($prefix.Length)
                if ($keepSys -and $rel.StartsWith('Sys\', [StringComparison]::OrdinalIgnoreCase)) { continue }
                $n++
                $t = Join-Path $dst $rel
                if (-not (Test-Path -LiteralPath $t -PathType Leaf) -or (Get-FileSha256 $t) -ne $hashMap[$key]) { $diff++; Say "  다름: $rel" 'Red' }
            }
            Say "  확인한 파일 $n 개, 다른 파일 $diff 개"
            [void]$res.Lines.Add("설치된 파일 $n 개를 SHA-256 으로 확인, 다른 파일 $diff 개")
            if ($keepSys) { [void]$res.Lines.Add('Sys 폴더는 이미 있어 덮어쓰지 않았습니다') }

            $dataOk = $true
            if ($plan[$app] -eq 'update') {
                Step '데이터 폴더가 그대로인지 확인 중'
                $after = Get-DataHash $dst $watch
                $dataOk = ($after -eq $before)
                if ($dataOk) { [void]$res.Lines.Add("데이터 폴더 그대로임 ($after)") } else { [void]$res.Lines.Add("데이터 폴더가 바뀌었습니다! ($before -> $after)") }
            }
            if ($diff -or -not $dataOk) { throw '설치 후 확인에서 차이가 발견되었습니다' }

            if ($seedDirs[$app].Count) {
                Step '기본 데이터 복사 중'
                foreach ($d in $seedDirs[$app]) { Invoke-Robocopy @((Join-Path $pkg "basedata\$app\$d"), (Join-Path $dst $d), '/E') "기본 데이터($d)" }
                $sn = 0; $sbad = 0
                foreach ($key in $hashMap.Keys) {
                    $p = $key.Split('\')
                    if ($p.Count -le 3 -or $p[0] -ne 'basedata' -or $p[1] -ne $app -or $seedDirs[$app] -notcontains $p[2]) { continue }
                    $sn++
                    $t = Join-Path $dst ($p[2..($p.Count - 1)] -join '\')
                    if (-not (Test-Path -LiteralPath $t -PathType Leaf) -or (Get-FileSha256 $t) -ne $hashMap[$key]) { $sbad++; Say "  다름: $t" 'Red' }
                }
                if ($sbad) { throw "기본 데이터 확인에서 다른 파일 $sbad 개" }
                [void]$res.Lines.Add("기본 데이터 넣음 ($($seedDirs[$app] -join ', '); 파일 $sn 개, SHA-256 확인)")
            }
            $changing = $false

            $exeItem = Get-Item -LiteralPath (Join-Path $dst "$app.exe")
            [void]$res.Lines.Add("$app.exe 버전 $($exeItem.VersionInfo.FileVersion), 날짜 $($exeItem.LastWriteTime.ToString('yyyy-MM-dd HH:mm'))")
            if ($plan[$app] -eq 'update') {
                $res.Status = '업데이트 완료'
                [void]$res.Lines.Add("되돌리기: 프로그램을 닫고 백업 폴더의 파일을 모두 $dst 에 덮어쓰면 이전 프로그램으로 돌아갑니다")
            } else {
                $res.Status = '새로 설치됨'
                $lnk = Join-Path $ShortcutDir "$app.lnk"
                if (Test-Path -LiteralPath $lnk) { [void]$res.Lines.Add("바탕화면 바로가기는 이미 있어 그대로 두었습니다: $lnk") }
                else {
                    try {
                        [void][IO.Directory]::CreateDirectory($ShortcutDir)
                        $ws = New-Object -ComObject WScript.Shell
                        try {
                            $sc = $ws.CreateShortcut($lnk)
                            $sc.TargetPath = $exeItem.FullName
                            $sc.WorkingDirectory = $dst
                            $sc.Save()
                            [void][Runtime.InteropServices.Marshal]::ReleaseComObject($sc)
                        } finally { [void][Runtime.InteropServices.Marshal]::ReleaseComObject($ws) }
                        [void]$res.Lines.Add("바로가기 만듦: $lnk")
                    } catch { [void]$res.Lines.Add("바로가기를 만들지 못했습니다 ($($_.Exception.Message)). $($exeItem.FullName) 을 직접 실행하세요") }
                }
                if ($app -eq 'Axicultuss' -and -not @($files | Where-Object { $_[3].StartsWith('basedata\', [StringComparison]::OrdinalIgnoreCase) }).Count) { [void]$res.Lines.Add("주의: 찬양/성경 데이터는 들어 있지 않습니다. 쓰던 PC의 C:\Axicultuss 에서 데이터 폴더($($dataFolders -join ', '))를 $dst 로 복사하세요. Admin\Database 가 없으면 프로그램이 데이터베이스를 열 수 없습니다") }
                if ($seedDirs[$app].Count) { [void]$res.Lines.Add("기본 데이터는 설치 파일을 만든 때의 것입니다. 쓰던 PC의 최신 찬양/예배 순서가 필요하면 그 PC의 $dst 데이터 폴더를 복사해 덮어쓰세요") }
                [void]$res.Lines.Add("되돌리기: $dst 폴더와 바로가기를 지우면 됩니다")
            }
        } catch {
            $res.Status = '실패'
            [void]$res.Lines.Add("$($_.Exception.Message)")
            if (-not $changing) {
                [void]$res.Lines.Add('결과: 아무것도 바꾸지 않았습니다. 이전 프로그램은 그대로 작동합니다. 원인을 고친 뒤 다시 실행해 주세요.')
            } elseif ($plan[$app] -ne 'update') {
                [void]$res.Lines.Add("결과: $dst 에 설치가 덜 된 파일이 남아 있습니다. 이 폴더를 지운 뒤 다시 실행해 주세요.")
            } else {
                # Put the old program files back from this run's backup and check them by hash.
                Step '이전 프로그램으로 되돌리는 중'
                $restored = $false
                try {
                    Invoke-Robocopy @($backup, $dst, '/E') '되돌리기'
                    $rbad = 0
                    foreach ($f in Get-ChildItem -LiteralPath $backup -Recurse -Force | Where-Object { -not $_.PSIsContainer }) {
                        $t = Join-Path $dst $f.FullName.Substring($backup.Length + 1)
                        if (-not (Test-Path -LiteralPath $t -PathType Leaf) -or (Get-FileSha256 $t) -ne (Get-FileSha256 $f.FullName)) { $rbad++ }
                    }
                    $restored = ($rbad -eq 0)
                    if (-not $restored) { [void]$res.Lines.Add("되돌린 뒤에도 백업과 다른 파일 $rbad 개") }
                } catch { [void]$res.Lines.Add("$($_.Exception.Message)") }
                if ($restored) {
                    [void]$res.Lines.Add('결과: 바뀌었다가 원래대로 되돌렸습니다. 이전 프로그램이 그대로 있습니다. (이번 버전에서 새로 생긴 파일은 남아 있을 수 있지만 문제없습니다) 원인을 고친 뒤 다시 실행해 주세요.')
                } else {
                    [void]$res.Lines.Add('결과: 바뀌었지만 되돌리지 못했습니다. 지금 다음을 하세요:')
                    [void]$res.Lines.Add("  프로그램을 모두 닫고, 명령 프롬프트(cmd)에서  robocopy `"$backup`" `"$dst`" /E  를 실행하세요.")
                    [void]$res.Lines.Add("  (또는 $backup 안의 모든 파일과 폴더를 $dst 에 복사해 덮어쓰세요)")
                }
            }
        }
    }

    # ---- Base settings (a085): each file only where none is; the install folders' place written into it.
    $profileLines = New-Object Collections.ArrayList
    $profileError = $null
    $seeded = @{}
    $okApps = @($results | Where-Object { $_.Status -eq '새로 설치됨' -or $_.Status -eq '업데이트 완료' } | ForEach-Object { $_.App })
    if (@($okApps | Where-Object { $seedApps[$_] }).Count) {
        $tokens = @{ '{{AXICULTUSS}}' = $targets['Axicultuss']; '{{AXICULTUS}}' = $targets['Axicultus'] }
        try {
            foreach ($app in @($okApps | Where-Object { $seedApps[$_] })) {
                $dir = Join-Path $ProfileRoot $app
                $n = 0
                foreach ($m in @($files | Where-Object { $_[3].StartsWith("baseprofile\$app\", [StringComparison]::OrdinalIgnoreCase) })) {
                    $t = Join-Path $dir $m[3].Substring("baseprofile\$app\".Length)
                    if (Test-Path -LiteralPath $t) { continue }
                    $text = [IO.File]::ReadAllText((Join-Path $pkg $m[3]), [Text.Encoding]::UTF8)
                    # (JSON text: a path's backslashes are written doubled)
                    foreach ($k in $tokens.Keys) { $text = $text.Replace($k, $tokens[$k].TrimEnd('\').Replace('\', '\\')) }
                    [void][IO.Directory]::CreateDirectory((Split-Path -Parent $t))
                    [IO.File]::WriteAllText($t, $text, (New-Object Text.UTF8Encoding($false)))
                    $n++
                }
                if ($n) { [void]$profileLines.Add("$app : 설정 파일 $n 개 ($dir)") }
                $written = Join-Path $dir 'settings.json'
                if ($n -and (Test-Path -LiteralPath $written -PathType Leaf)) { $seeded[$app] = Get-FileSha256 $written }
            }
        } catch { $profileError = "$($_.Exception.Message)" }
    }

    # (a113) What is known now goes into the record now: a run cut off later (the model copy takes minutes) must not
    # lose which settings this setup wrote, or the other exe would take them for the PC's own.
    if ($okApps.Count) {
        try {
            foreach ($app in $okApps) { $record.apps[$app] = @{ folder = $targets[$app]; commit = "$($info['commit'])"; commitTime = $pkgTime } }
            foreach ($app in $seeded.Keys) { $record.baseSettings[$app] = $seeded[$app] }
            Write-Record $record
        } catch { }
    }

    # ---- (a113) Axicultus decides its working folder on its first start, when it takes over earlier settings. Where it
    # has no settings file yet, the installed app makes it now, without a window: the recipes below then go into the
    # folder it will use, and the preparation server can serve it before the operator has started it.
    $initError = $null
    $wpfSettings = Join-Path $ProfileRoot 'Axicultus\settings.json'
    if ($okApps -contains 'Axicultus' -and -not $profileError -and -not (Test-Path -LiteralPath $wpfSettings)) {
        $initExe = $InitSettingsExe; if (-not $initExe) { $initExe = Join-Path $targets['Axicultus'] 'Axicultus.exe' }
        $initArgs = @('--init-settings', '--profile-root', "`"$($ProfileRoot.TrimEnd('\'))`"")
        # (a test run reads no registry; the app can read only the user's own)
        if ($RegistryRoot -ne 'HKCU:\Software') { $initArgs += '--no-registry' }
        try {
            Say ''; Step 'Axicultus의 첫 설정을 만드는 중'
            $p = Start-Process -FilePath $initExe -ArgumentList $initArgs -PassThru -WindowStyle Hidden
            $null = $p.Handle   # (Windows PowerShell 5.1 gives no exit code without it)
            if (-not $p.WaitForExit(120000)) {
                # (a process left behind would stop the server step below and every later run: "실행 중")
                try { $p.Kill(); [void]$p.WaitForExit(10000) } catch { }
                $left = $true; try { $left = -not $p.HasExited } catch { }
                throw "2분 안에 끝나지 않았습니다$(if ($left) { '. 작업 관리자에서 Axicultus 를 끝낸 뒤 설치 파일을 다시 실행해 주세요' })"
            }
            if ($p.ExitCode -ne 0) { throw "코드 $($p.ExitCode)" }
            if (-not (Test-Path -LiteralPath $wpfSettings)) { throw '설정 파일이 생기지 않았습니다' }
        } catch { $initError = "$($_.Exception.Message)" }
        if ($withServer) {
            $workFolder = Get-WorkFolder 'Axicultus' $targets['Axicultus'] $false
            if ($RequireUnder -and $workFolder -and -not (Test-Under $workFolder $RequireUnder)) { $workFolder = $null }
            $workFolders['Axicultus'] = $workFolder
        }
    }

    # ---- Models: each file arrives whole and checked beside the user's other app data, or not at all.
    $modelError = $null
    $modelDone = 0
    foreach ($m in $modelCopy) {
        $t = Join-Path $modelsRoot $m[3].Substring(7)
        try {
            if (-not $modelDone) { Say ''; Step "인식 모델과 악보 엔진 복사 중 (파일 $($modelCopy.Count)개, 몇 분 걸릴 수 있습니다)" }
            Copy-Checked (Join-Path $pkg $m[3]) $t $m[1]
            $modelDone++
            if ($modelDone % 1000 -eq 0) { Say "    $modelDone / $($modelCopy.Count)" }
        } catch { $modelError = "$($_.Exception.Message)"; break }
    }

    # ---- Fonts (a109): for this user, without an administrator: the file in the user's font folder and its name in the
    # user's font list, then loaded into the running session.
    $fontError = $null
    $fontDone = @()
    foreach ($m in $fontNew) {
        $face = Get-FontFace $m[3]
        $t = Join-Path $fontDir ([IO.Path]::GetFileName($m[3]))
        try {
            if (-not (Test-Path -LiteralPath $t -PathType Leaf) -or (Get-FileSha256 $t) -ne $m[1]) { Copy-Checked (Join-Path $pkg $m[3]) $t $m[1] }
            if ($RegistryRoot) {
                $key = Join-Path $RegistryRoot 'Microsoft\Windows NT\CurrentVersion\Fonts'
                if (-not (Test-Path -LiteralPath $key)) { [void](New-Item -Path $key -Force) }
                [void](New-ItemProperty -LiteralPath $key -Name "$face (TrueType)" -Value $t -PropertyType String -Force)
                if (-not ('AxicultusSetup.Fonts' -as [type])) { Add-Type -Namespace AxicultusSetup -Name Fonts -MemberDefinition '[DllImport("gdi32.dll", CharSet = CharSet.Unicode)] public static extern int AddFontResource(string name);' }
                [void][AxicultusSetup.Fonts]::AddFontResource($t)
            }
            $fontDone += $face
        } catch { $fontError = "$face : $($_.Exception.Message)"; break }
    }

    # ---- Service preparation server (a089): the recipes, and the server's folder as a whole (the old one is kept).
    $recipeError = $null
    $serverError = $null
    $serverLines = New-Object Collections.ArrayList
    $serverApps = @($results | Where-Object { $_.Status -eq '새로 설치됨' -or $_.Status -eq '업데이트 완료' } | ForEach-Object { $_.App })
    $withServer = $withServer -and $serverApps.Count
    foreach ($app in @($serverApps | Where-Object { $withServer })) {
        $workFolder = $workFolders[$app]
        if (-not $workFolder) { [void]$serverLines.Add("$app 대응표: 넣지 않았습니다. $app 의 작업 폴더를 아직 알 수 없거나 그 폴더가 없습니다. $app 을(를) 한 번 켰다가 닫은 뒤 설치 파일을 다시 실행해 주세요."); continue }
        $recipeDir = Join-Path $workFolder 'Admin\Mcp\recipes'
        $put = 0; $other = @()
        try {
            # (a113) Under a newer server that was kept, that server's own recipes go in: this older package's would
            # stay for good (a recipe that is there is never replaced) and tell Claude steps the server has changed.
            $recipes = @(if ($serverKept) {
                    Get-ChildItem -LiteralPath (Join-Path $serverDir 'Recipes') -File -ErrorAction SilentlyContinue | ForEach-Object { , @($_.FullName, (Get-FileSha256 $_.FullName)) }
                } else {
                    $serverFiles | Where-Object { $_[3].StartsWith('mcpserver\Recipes\', [StringComparison]::OrdinalIgnoreCase) } | ForEach-Object { , @((Join-Path $pkg $_[3]), $_[1]) }
                })
            foreach ($m in $recipes) {
                $name = [IO.Path]::GetFileName($m[0]); $t = Join-Path $recipeDir $name
                if (-not (Test-Path -LiteralPath $t)) {
                    # Whole or not at all: a recipe cut short would be taken for the PC's own ever after.
                    Copy-Checked $m[0] $t $m[1]
                    $put++
                } elseif ((Get-FileSha256 $t) -ne $m[1]) {
                    $same = $false
                    if ($name -like '*.json') { try { $same = (Get-RecipeSettings $t) -eq (Get-RecipeSettings $m[0]) } catch { } }
                    if (-not $same) { $other += $name }
                }
            }
            # (a109) The server's data, each file only where none is: the PC's own backgrounds and settings win.
            # (a113) Also under a newer server that was kept: the newer package's data are nowhere on the PC to take
            # (the server's folder holds none), and the server reads a key that an older service-prep.json lacks as its
            # default, as it does with no file at all. Leaving them out would only take the backgrounds away.
            $dataPut = 0
            foreach ($m in $mcpDataFiles) {
                $t = Join-Path (Join-Path $workFolder 'Admin\Mcp') $m[3].Substring(8)
                if (-not (Test-Path -LiteralPath $t)) { Copy-Checked (Join-Path $pkg $m[3]) $t $m[1]; $dataPut++ }
            }
            if ($mcpDataFiles.Count) { [void]$serverLines.Add("$app 악보 배경 그림과 service-prep.json: 파일 $dataPut 개를 넣음, 이미 있는 것은 그대로 둠  ($(Join-Path $workFolder 'Admin\Mcp'))") }
        } catch { $recipeError = "$app : $($_.Exception.Message)" }
        [void]$serverLines.Add("$app 대응표: 파일 $put 개를 넣음, 이미 있는 것은 그대로 둠  ($recipeDir)")
        if ($other.Count) { [void]$serverLines.Add("이 PC의 대응표가 $(if ($serverKept) { '서버' } else { '설치 파일' })의 것과 다릅니다: $($other -join ', ')  (새 대응표: $(Join-Path $serverDir 'Recipes'))") }
    }
    if ($withServer -and $serverNew.Count) {
        $newDir = "$serverDir.new-$stamp"; $oldDir = "$serverDir.old-$stamp"
        try {
            Say ''; Step '예배 준비 서버 넣는 중'
            Invoke-Robocopy @((Join-Path $pkg 'mcpserver'), $newDir, '/E') '서버 복사'
            foreach ($m in $serverFiles) { if ((Get-FileSha256 (Join-Path $newDir $m[3].Substring(10))) -ne $m[1]) { throw "복사한 파일이 패키지의 파일과 다릅니다: $($m[3])" } }
            $running = Get-Blocking
            if ($running.Count) { throw "실행 중: $(Get-BlockingText $running) (닫은 뒤 다시 실행해 주세요)" }
            $hadServer = Test-Path -LiteralPath $serverDir
            if ($hadServer) { Move-Folder $serverDir $oldDir }
            try { Move-Folder $newDir $serverDir } catch { if ($hadServer) { Move-Folder $oldDir $serverDir }; throw }
            if ($hadServer) { [void]$serverLines.Add("이전 서버: $oldDir") }
        } catch { $serverError = "$($_.Exception.Message)" } finally {
            if (Test-Path -LiteralPath $newDir) { Remove-Item -LiteralPath $newDir -Recurse -Force -ErrorAction SilentlyContinue }
        }
    }
    # ---- (a113) The record of what is on this PC now.
    $recordError = $null
    if ($okApps.Count -or ($modelDone -and -not $modelError)) {
        try {
            $mine = @{ commit = "$($info['commit'])"; commitTime = $pkgTime }
            foreach ($app in $okApps) { $record.apps[$app] = @{ folder = $targets[$app]; commit = $mine.commit; commitTime = $pkgTime } }
            $notOlder = { param($part) $Downgrade -or -not $part -or $pkgTime -ge $part.commitTime }
            # (put in by this run, or found to be this package's files while the record names others: this package's
            # version. A newer package with the very same server keeps its place in the record.)
            if ($withServer -and -not $serverError -and -not $serverKept -and ($serverNew.Count -or (& $notOlder $record.server) -or $record.server.sha256 -ne $serverMark)) {
                Write-Whole $serverListPath (@("#`t$($mine.commit)`t$pkgTime") + @($serverFiles | ForEach-Object { "$($_[1])`t$($_[3].Substring(10))" }))
                $record.server = @{ commit = $mine.commit; commitTime = $pkgTime; sha256 = $serverMark }
            }
            # (an older package that only filled in missing files leaves the newer version and its list standing;
            # one that replaced a newer set that was not whole is the version now)
            if ($modelFiles.Count -and -not $modelError -and -not $modelKept -and ((& $notOlder $record.models) -or $modelsBroken)) {
                Write-Whole $modelListPath (@("#`t$($mine.commit)`t$pkgTime") + @($modelFiles | ForEach-Object { "$($_[1])`t$($_[3])" }))
                $record.models = $mine
            }
            foreach ($app in $seeded.Keys) { $record.baseSettings[$app] = $seeded[$app] }
            Write-Record $record
        } catch { $recordError = "$($_.Exception.Message)" }
    }
    Say ''
    Say '================ 결과 요약 ================'
    foreach ($res in $results) {
        $color = 'Green'; if ($res.Status -eq '실패') { $color = 'Red' } elseif ($res.Status -eq '건너뜀') { $color = 'Yellow' }
        Say "[$($res.Status)] $($res.App)" $color
        foreach ($l in $res.Lines) { Say "    $l" }
    }
    if ($runtimeError) { Say "[실패] .NET 11 런타임: $runtimeError" 'Red' }
    elseif ($ran.Count) { Say "[완료] .NET 11 런타임 설치됨$(if ($restartNeeded) { ' - 컴퓨터를 다시 시작해 주세요' })" 'Green' }
    elseif ($todo.Count) { Say '[확인] .NET 11 런타임은 이미 설치되어 있었습니다' }
    else { Say '[건너뜀] .NET 11 런타임: 설치할 앱이 없어 확인만 했습니다' }
    if ($modelError) {
        Say "[실패] 인식 모델과 악보 엔진: $modelError  (파일 $($modelCopy.Count)개 중 $modelDone 개 복사)" 'Red'
        Say '    프로그램은 이것 없이도 쓸 수 있습니다. 설치 파일을 다시 실행하면 남은 파일만 복사합니다.'
    }
    elseif ($modelDone) { Say "[완료] 인식 모델과 악보 엔진: 파일 $modelDone 개 복사  ($modelsRoot)" 'Green' }
    elseif ($modelFiles.Count -and -not $modelKept) { Say '[확인] 인식 모델과 악보 엔진은 이미 있었습니다' }
    if ($modelKept) { Say "[확인] 인식 모델과 악보 엔진: 더 새 설치 파일이 넣은 파일 $modelKept 개는 그대로 두었습니다 (이 설치 파일의 것으로 되돌리려면 아래 -Downgrade 안내를 보세요)" }
    if ($fontError) { Say "[실패] 글꼴: $fontError" 'Red'; Say "    악보의 '모던' 모양은 이 글꼴이 없으면 맑은 고딕으로 그립니다." }
    elseif ($fontDone.Count) { Say "[완료] 글꼴 설치: $($fontDone -join ', ')  (Claude를 다시 켜면 씁니다. 안 보이면 로그아웃했다가 다시 로그인하세요)" 'Green' }
    # (a109) What the setup cannot bring: named, so the PC can be made whole by hand.
    $hy = @('HYGothic-Extra', 'HYMyeongJo-Extra' | Where-Object { -not (Test-Font $_) })
    if ($hy.Count) { Say "[확인] 글꼴 $($hy -join ', ') 이(가) 없습니다. 악보의 '찬송가' 모양에 씁니다. Microsoft Office(한국어)를 설치하면 들어옵니다. 없으면 그 자리를 맑은 고딕으로 그립니다." 'Yellow' }
    if (-not (Test-Path -LiteralPath 'Registry::HKEY_CLASSES_ROOT\PowerPoint.Application')) { Say '[확인] PowerPoint가 없습니다. PPT 송출과 미리보기, 예배 준비 서버의 PPT 그림에 필요합니다.' 'Yellow' }
    foreach ($workFolder in @($serverApps | Where-Object { $withServer } | ForEach-Object { $workFolders[$_] } | Where-Object { $_ } | Sort-Object -Unique)) {
        try {
            $prep = [IO.File]::ReadAllText((Join-Path $workFolder 'Admin\Mcp\service-prep.json')) | ConvertFrom-Json
            foreach ($k in 'hymnFolder', 'songFolder') {
                $v = $prep.$k
                if ($v -and -not (Test-Path -LiteralPath ([Environment]::ExpandEnvironmentVariables($v)) -PathType Container)) { Say "[확인] service-prep.json 의 $k 폴더가 이 PC에 없습니다: $v  (쓰던 PC에서 이 폴더를 복사하거나, $(Join-Path $workFolder 'Admin\Mcp\service-prep.json') 에서 경로를 고치세요)" 'Yellow' }
            }
        } catch { }
    }
    if ($profileError) { Say "[실패] 기본 설정: $profileError" 'Red'; Say '    프로그램은 설정 없이도 시작하며, 처음 실행할 때 기본값으로 설정을 만듭니다.' }
    elseif ($profileLines.Count) { Say '[완료] 기본 설정 넣음 (OBS 비밀번호와 PC마다 다른 경로는 빼고 넣었습니다. 처음 실행한 뒤 확인해 주세요)' 'Green'; foreach ($l in $profileLines) { Say "    $l" } }
    if ($initError) { Say "[확인] Axicultus의 첫 설정을 만들지 못했습니다 ($initError). Axicultus를 한 번 켰다가 닫으면 만들어집니다." 'Yellow' }
    if ($withServer) {
        if ($serverError) { Say "[실패] 예배 준비 서버: $serverError" 'Red'; Say '    Axicultuss와 Axicultus는 이 서버 없이도 쓸 수 있습니다.' }
        elseif ($serverKept) { Say "[확인] 예배 준비 서버는 더 새 버전(커밋 $($record.server.commit))이어서 그대로 두었습니다  ($serverDir)" }
        elseif ($serverNew.Count) { Say "[완료] 예배 준비 서버 (Claude용)  ($serverDir)" 'Green' }
        else { Say "[확인] 예배 준비 서버는 이미 같은 버전입니다  ($serverDir)" }
        if ($recipeError) { Say "[실패] 대응표와 서버 데이터: $recipeError" 'Red' }
        foreach ($l in $serverLines) { Say "    $l" }
        if (-not $serverError) {
            Say '    Claude에 처음 연결할 때는 설치 파일과 함께 받은 MCP_연결_방법.md 를 보세요. (Claude의 설정은 바꾸지 않았습니다)'
            if ($serverApps -contains 'Axicultus') { Say '    Axicultus의 예배 순서를 준비하게 하려면 연결할 때 서버에 --app Axicultus 를 붙입니다 (같은 문서의 4단계).' }
        }
    }
    if ($serverKept -or $modelKept) { Say '    이 설치 파일의 것으로 되돌리려면: 명령 프롬프트(cmd)에서  set AXICULTUS_SETUP_ARGS=-Downgrade  를 입력하고, 같은 창에서 설치 파일(exe)을 실행하세요.' }
    if ($recordError) { Say "[확인] 설치 기록을 쓰지 못했습니다 ($recordPath): $recordError" 'Yellow' }
    $okCount = @($results | Where-Object { $_.Status -eq '업데이트 완료' -or $_.Status -eq '새로 설치됨' }).Count
    if ($okCount -eq $Apps.Count -and -not $runtimeError -and -not $modelError -and -not $profileError -and -not $serverError -and -not $recipeError -and -not $fontError) { $script:exitCode = 0; Say '모두 성공했습니다.' 'Green' } else { Say '성공하지 못한 항목이 있습니다. 위 내용을 확인해 주세요.' 'Red' }
}

try { Invoke-Install } catch {
    Say ''
    Say "[실패] $($_.Exception.Message)" 'Red'
    # Every write into an install folder happens inside the per-app step, which handles its own failures.
    if ($_.Exception.Message -notmatch '바꾸지 않았습니다|nothing was done') { Say '결과: 설치 폴더는 바꾸지 않았습니다. 원인을 고친 뒤 다시 실행해 주세요.' }
    $script:exitCode = 1
} finally {
    if ($script:workDir -and (Test-Path -LiteralPath $script:workDir)) { Remove-Item -LiteralPath $script:workDir -Recurse -Force -ErrorAction SilentlyContinue }
    if ($script:logReady) { Say ''; Say "로그 파일: $logPath"; Say "종료 코드: $script:exitCode" }
}
exit $script:exitCode
