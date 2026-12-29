# Builds one Setup exe an app (a112): artifacts\installer\Axicultuss-Setup-<yyyyMMdd>-<commit>.exe and
# Axicultus-Setup-<yyyyMMdd>-<commit>.exe (SetupStub.cs with the files appended), and 설치방법.txt beside them. Each holds
# its app with that app's base data and settings, and all the rest (runtimes, models, engines, fonts, the preparation
# server with its recipes and data). Up to 4de1115d one exe named Axicultus-Setup-... held both apps.
# Runs on the dev PC under pwsh 7. Packs the existing Release outputs as they are (framework-dependent, no rebuild).
param([switch]$AllowDirty)
$ErrorActionPreference = 'Stop'
$repo = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
$outDir = Join-Path $repo 'artifacts\installer'
$cacheDir = Join-Path $outDir 'cache'
$workDir = Join-Path $outDir 'work'
$dataFolders = 'Admin', 'Backgrounds', 'Documents', 'HolyBibles', 'Images', 'InfoScreens', 'Media', 'Powerpoint', 'Html', 'Music', 'User Images'
$sw = [Diagnostics.Stopwatch]::StartNew()

$commit = (git -C $repo rev-parse --short HEAD).Trim()
# Sources must match HEAD (untracked files count); the installer's own files and the artifacts do not.
$dirty = @(git -C $repo status --porcelain -- . ':(exclude)tools/Installer' ':(exclude)artifacts')
$clean = -not $dirty.Count
$commitTime = [DateTimeOffset]::FromUnixTimeSeconds([long](git -C $repo log -1 --format=%ct)).UtcDateTime
$problems = @()
if (-not $clean) { $problems += "the working tree differs from HEAD:`n  $($dirty -join "`n  ")" }
$date = Get-Date -Format 'yyyyMMdd'
$apps = [ordered]@{
    'Axicultuss' = Join-Path $repo 'Axicultuss\bin\Release\net11.0-windows7.0'
    'Axicultus'  = Join-Path $repo 'Axicultus\bin\Release\net11.0-windows7.0'
}
foreach ($app in $apps.Keys) {
    if (-not (Test-Path -LiteralPath (Join-Path $apps[$app] "$app.exe"))) { throw "missing Release output: $($apps[$app])\$app.exe" }
    $clash = @(Get-ChildItem -LiteralPath $apps[$app] -Directory | Where-Object { $dataFolders -contains $_.Name })
    if ($clash) { throw "$app output has a data folder name: $($clash.Name -join ', ')" }
    foreach ($f in "$app.exe", "$app.dll") {
        $w = (Get-Item -LiteralPath (Join-Path $apps[$app] $f)).LastWriteTimeUtc
        if ($w -lt $commitTime) { $problems += "$app\$f ($($w.ToLocalTime())) is older than commit $commit ($($commitTime.ToLocalTime())): rebuild Release" }
    }
}
$server = Join-Path $repo 'Axicultus.Mcp\bin\Release\net11.0-windows7.0'
foreach ($f in 'Axicultus.Mcp.exe', 'Axicultus.Mcp.dll') {
    if (-not (Test-Path -LiteralPath (Join-Path $server $f))) { throw "missing Release output: $server\$f" }
    if ((Get-Item -LiteralPath (Join-Path $server $f)).LastWriteTimeUtc -lt $commitTime) { $problems += "Axicultus.Mcp\$f is older than commit $commit ($($commitTime.ToLocalTime())): rebuild Release" }
}
if ($problems.Count) {
    if (-not $AllowDirty) { throw "refusing to build (pass -AllowDirty to build anyway):`n$($problems -join "`n")" }
    Write-Warning "building anyway (-AllowDirty):`n$($problems -join "`n")"
}

# ---- .NET 11 runtime installers from Microsoft's release metadata, verified by SHA-512.
$meta = Invoke-RestMethod 'https://builds.dotnet.microsoft.com/dotnet/release-metadata/11.0/releases.json'
$release = @($meta.releases | Where-Object { $_.'release-version' -eq $meta.'latest-release' })[0]
if (-not $release) { throw "no release entry for latest-release $($meta.'latest-release')" }
$wanted = @(
    @{ File = $release.windowsdesktop.files | Where-Object name -eq 'windowsdesktop-runtime-win-x64.exe'; Frameworks = 'Microsoft.NETCore.App', 'Microsoft.WindowsDesktop.App'; Version = $release.windowsdesktop.version }
    @{ File = $release.'aspnetcore-runtime'.files | Where-Object name -eq 'aspnetcore-runtime-win-x64.exe'; Frameworks = @('Microsoft.AspNetCore.App'); Version = $release.'aspnetcore-runtime'.version }
)
[void][IO.Directory]::CreateDirectory($cacheDir)
$runtimes = foreach ($w in $wanted) {
    if (-not $w.File -or -not $w.File.url -or -not $w.File.hash) { throw 'runtime installer entry not found in the release metadata' }
    $local = Join-Path $cacheDir ([IO.Path]::GetFileName(([uri]$w.File.url).AbsolutePath))
    if (-not (Test-Path -LiteralPath $local) -or (Get-FileHash -LiteralPath $local -Algorithm SHA512).Hash -ne $w.File.hash) {
        Write-Host "download $($w.File.url)"
        Invoke-WebRequest -Uri $w.File.url -OutFile "$local.part"
        Move-Item -LiteralPath "$local.part" -Destination $local -Force
    }
    $h = (Get-FileHash -LiteralPath $local -Algorithm SHA512).Hash
    if ($h -ne $w.File.hash) { Remove-Item -LiteralPath $local; throw "SHA-512 mismatch for $($w.File.url)" }
    Write-Host "runtime $($w.Version): $($w.File.url)`n  SHA-512 verified $($h.ToLowerInvariant())"
    [pscustomobject]@{ Path = $local; Frameworks = $w.Frameworks }
}
$runtimes = @($runtimes)

# ---- Package folder: payload\<App>, runtimes\, models\, manifest.txt.
if (Test-Path -LiteralPath $workDir) { Remove-Item -LiteralPath $workDir -Recurse -Force }
$pkg = Join-Path $workDir 'pkg'
foreach ($app in $apps.Keys) {
    # win-x86\ is a leftover of an old x86 build (own Axicultuss.exe, 305 files); current builds do not produce it.
    $stale = Join-Path $apps[$app] 'win-x86'
    if (Test-Path -LiteralPath $stale) { Write-Host "$app : leaving out stale win-x86\ ($(@(Get-ChildItem -LiteralPath $stale -Recurse -File).Count) files)" }
    robocopy $apps[$app] (Join-Path $pkg "payload\$app") /E /XF *.log /XD $stale /R:1 /W:1 /NFL /NDL /NJH /NJS /NP | Out-Null
    if ($LASTEXITCODE -ge 8) { throw "copy of $app failed (robocopy $LASTEXITCODE)" }
}
# ---- mcpserver\: the service preparation server (a089) with its recipes, whose editableFiles are empty in the repo.
robocopy $server (Join-Path $pkg 'mcpserver') /E /XF *.log /R:1 /W:1 /NFL /NDL /NJH /NJS /NP | Out-Null
if ($LASTEXITCODE -ge 8) { throw "copy of Axicultus.Mcp failed (robocopy $LASTEXITCODE)" }
[void][IO.Directory]::CreateDirectory((Join-Path $pkg 'runtimes'))
foreach ($r in $runtimes) { Copy-Item -LiteralPath $r.Path -Destination (Join-Path $pkg 'runtimes') }

# ---- models\Singing: the singing recognizer's models (a056), which the app otherwise downloads on first use of the
# caption tab's "auto" switch. Taken from this PC's copy (the app fetched it) and checked against the SHA-256 values
# the app itself pins, so the package can only hold the files the app would have fetched.
$singing = Join-Path $env:LOCALAPPDATA 'Axicultus\Singing'
$pinned = @([regex]::Matches((Get-Content -LiteralPath (Join-Path $repo 'Axicultus.Captions\SingingModels.cs') -Raw), '"([0-9A-Fa-f]{64})"') | ForEach-Object { $_.Groups[1].Value.ToUpperInvariant() } | Sort-Object)
if (-not $pinned.Count) { throw 'no SHA-256 values found in Axicultus.Captions\SingingModels.cs' }
$models = @(Get-ChildItem -LiteralPath $singing -File -ErrorAction SilentlyContinue | Where-Object Extension -ne '.part')
$have = @($models | ForEach-Object { (Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash } | Sort-Object)
if (($have -join ',') -ne ($pinned -join ',')) {
    throw "the files in $singing are not the $($pinned.Count) model files SingingModels.cs names (found $($models.Count)): turn the caption tab's auto switch on once on this PC so the app fetches them"
}
[void][IO.Directory]::CreateDirectory((Join-Path $pkg 'models\Singing'))
foreach ($m in $models) { Copy-Item -LiteralPath $m.FullName -Destination (Join-Path $pkg 'models\Singing') }
Write-Host "models: $($models.Count) singing model files ($([math]::Round(($models | Measure-Object Length -Sum).Sum / 1MB)) MB), SHA-256 as pinned in SingingModels.cs"

# ---- models\Kiwi\<version>: Kiwi (a057), which the app otherwise downloads the first time it reads a score deck.
# The release's two archives are fetched (and kept in the cache) and checked against the SHA-256 values the app pins,
# and taken apart as the app does (Axicultus.Captions\KiwiModel.cs): kiwi.dll, the base model's files, the "ready" mark.
$kiwiSource = Get-Content -LiteralPath (Join-Path $repo 'Axicultus.Captions\KiwiModel.cs') -Raw
$kiwiVersion = [regex]::Match($kiwiSource, 'Version = "(\d+\.\d+\.\d+)"').Groups[1].Value
$kiwiPinned = @([regex]::Matches($kiwiSource, '"([0-9A-Fa-f]{64})"') | ForEach-Object { $_.Groups[1].Value.ToUpperInvariant() })
if (-not $kiwiVersion -or $kiwiPinned.Count -ne 2) { throw 'Kiwi version or its two SHA-256 values not found in Axicultus.Captions\KiwiModel.cs' }
$kiwiArchives = @("kiwi_win_x64_v$kiwiVersion.zip", "kiwi_model_v${kiwiVersion}_base.tgz")   # in the order KiwiModel.cs lists them
for ($i = 0; $i -lt 2; $i++) {
    $local = Join-Path $cacheDir $kiwiArchives[$i]
    if (-not (Test-Path -LiteralPath $local) -or (Get-FileHash -LiteralPath $local -Algorithm SHA256).Hash -ne $kiwiPinned[$i]) {
        $url = "https://github.com/bab2min/Kiwi/releases/download/v$kiwiVersion/$($kiwiArchives[$i])"
        Write-Host "download $url"
        Invoke-WebRequest -Uri $url -OutFile "$local.part"
        Move-Item -LiteralPath "$local.part" -Destination $local -Force
    }
    if ((Get-FileHash -LiteralPath $local -Algorithm SHA256).Hash -ne $kiwiPinned[$i]) { Remove-Item -LiteralPath $local; throw "SHA-256 mismatch for $($kiwiArchives[$i])" }
}
$kiwiDir = Join-Path $pkg "models\Kiwi\$kiwiVersion"
[void][IO.Directory]::CreateDirectory($kiwiDir)
$zip = [IO.Compression.ZipFile]::OpenRead((Join-Path $cacheDir $kiwiArchives[0]))
try {
    $dll = $zip.GetEntry('lib/kiwi.dll'); if (-not $dll) { throw 'kiwi.dll is not in the Kiwi archive' }
    [IO.Compression.ZipFileExtensions]::ExtractToFile($dll, (Join-Path $kiwiDir 'kiwi.dll'), $true)
} finally { $zip.Dispose() }
$kiwiWork = Join-Path $workDir 'kiwi-model'
[void][IO.Directory]::CreateDirectory($kiwiWork)
tar -xzf (Join-Path $cacheDir $kiwiArchives[1]) -C $kiwiWork
if ($LASTEXITCODE) { throw "the Kiwi model archive did not unpack (tar $LASTEXITCODE)" }
$kiwiModel = @(Get-ChildItem -LiteralPath (Join-Path $kiwiWork 'models\cong\base') -File)
if (-not $kiwiModel.Count) { throw 'the Kiwi model archive has no models\cong\base files' }
foreach ($f in $kiwiModel) { Copy-Item -LiteralPath $f.FullName -Destination $kiwiDir }
[IO.File]::WriteAllText((Join-Path $kiwiDir 'ready'), $kiwiVersion)
Write-Host "models: Kiwi $kiwiVersion, $(@(Get-ChildItem -LiteralPath $kiwiDir -File).Count) files ($([math]::Round((Get-ChildItem -LiteralPath $kiwiDir -File | Measure-Object Length -Sum).Sum / 1MB)) MB), archives SHA-256 as pinned in KiwiModel.cs"

# ---- models\Engines\<name> (a109): the score engines, which a new PC otherwise has to get by hand: homr 1.0.0 (the
# server's score_read, score_compare and score_transcribe) and MuseScore 4.6.5 (decks drawn with scoreEngine "musescore",
# the score editor). Taken from this PC's %LOCALAPPDATA%\Axicultus\Engines, where both look for them, after the checks
# HomrReader.EngineProblem and MuseScoreEngine.Find make; Install.ps1 puts them in the same place, file by file.
$engines = Join-Path $env:LOCALAPPDATA 'Axicultus\Engines'
$homrModels = @([regex]::Matches((Get-Content -LiteralPath (Join-Path $repo 'Axicultus.Mcp\HomrReader.cs') -Raw), '@"(homr\\[^"]+\.onnx)"') | ForEach-Object { "python\Lib\site-packages\$($_.Groups[1].Value)" })
if ($homrModels.Count -ne 6) { throw "found $($homrModels.Count) homr model paths in Axicultus.Mcp\HomrReader.cs, not 6" }
$engineNeeds = [ordered]@{ 'homr-1.0.0' = @('python\python.exe', 'python\Lib\site-packages\homr\main.py') + $homrModels; 'MuseScore-4.6.5' = @('bin\MuseScore4.exe') }
foreach ($e in $engineNeeds.Keys) {
    $from = Join-Path $engines $e
    $lack = @($engineNeeds[$e] | Where-Object { -not (Test-Path -LiteralPath (Join-Path $from $_) -PathType Leaf) })
    if ($lack.Count) { throw "$from lacks $($lack -join ', '): the score engine for a new PC (homr: tools\HomrEngine\Install-HomrEngine.ps1)" }
    # (__pycache__: Python's caches, which it writes again where it runs)
    robocopy $from (Join-Path $pkg "models\Engines\$e") /E /XD __pycache__ /XF *.log *.part /R:1 /W:1 /NFL /NDL /NJH /NJS /NP | Out-Null
    if ($LASTEXITCODE -ge 8) { throw "copy of $from failed (robocopy $LASTEXITCODE)" }
    # (MuseScore's portable folder has no licence text: the GPL's goes with it, from its source at tag v4.6.5)
    if ($e -like 'MuseScore-*' -and -not (Test-Path -LiteralPath (Join-Path $from 'LICENSE.txt'))) { Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'MuseScore-LICENSE.txt') -Destination (Join-Path $pkg "models\Engines\$e\LICENSE.txt") }
    $ef = @(Get-ChildItem -LiteralPath (Join-Path $pkg "models\Engines\$e") -Recurse -File)
    Write-Host "engines: $e, $($ef.Count) files ($([math]::Round(($ef | Measure-Object Length -Sum).Sum / 1MB)) MB)"
}

# ---- fonts\ (a109): Pretendard ExtraBold and Black, the "modern" score look's lyrics and title (ScoreLook.Modern), under
# the SIL Open Font License, which lets them go with their licence; Install.ps1 installs them for the user where missing.
# (The "hymn" look's HYGothic-Extra and HYMyeongJo-Extra come with Microsoft Office and may not be passed on.)
$fontsFrom = Join-Path $env:LOCALAPPDATA 'Microsoft\Windows\Fonts'
[void][IO.Directory]::CreateDirectory((Join-Path $pkg 'fonts'))
foreach ($f in 'Pretendard-ExtraBold.otf', 'Pretendard-Black.otf') {
    if (-not (Test-Path -LiteralPath (Join-Path $fontsFrom $f))) { throw "$fontsFrom\$f is missing: the modern score look's font for a new PC" }
    Copy-Item -LiteralPath (Join-Path $fontsFrom $f) -Destination (Join-Path $pkg 'fonts')
}
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'Pretendard-LICENSE.txt') -Destination (Join-Path $pkg 'fonts')

# ---- For a new PC (a085): basedata\<App>\<data folder>, Sys\ in the payloads and baseprofile\<App>\ (the settings).
# Taken from this PC's installed apps and profiles; Install.ps1 puts each only where it is missing, so a PC with its own
# data, Sys or settings keeps them. The apps must be closed: their databases and settings are being copied.
$open = @(Get-Process -ErrorAction SilentlyContinue | Where-Object { $_.ProcessName -in 'Axicultuss', 'Axicultus', 'Easislides' })
if ($open) { throw "close $(($open.ProcessName | Sort-Object -Unique) -join ', ') first: the base data and settings are copied from them" }
$installed = [ordered]@{ 'Axicultuss' = 'C:\Axicultuss'; 'Axicultus' = 'C:\Axicultus' }
foreach ($app in $installed.Keys) {
    $from = $installed[$app]
    $db = @('AxicultusDb.db', 'EasiSlidesDb.db' | Where-Object { Test-Path -LiteralPath (Join-Path $from "Admin\Database\$_") })
    if (-not $db) { throw "no songs database in $from\Admin\Database: the base data would not open" }
    foreach ($folder in $dataFolders | Where-Object { Test-Path -LiteralPath (Join-Path $from $_) -PathType Container }) {
        # (the database's own backups and logs are this PC's history, not base data; nor is the preparation server's
        # Admin\Mcp: this PC's file paths, and the decks of past services in its backups)
        robocopy (Join-Path $from $folder) (Join-Path $pkg "basedata\$app\$folder") /E /XF *.log /XD (Join-Path $from 'Admin\Database\Backups') (Join-Path $from 'Admin\Mcp') /R:1 /W:1 /NFL /NDL /NJH /NJS /NP | Out-Null
        if ($LASTEXITCODE -ge 8) { throw "copy of $from\$folder failed (robocopy $LASTEXITCODE)" }
    }
}
# mcpdata\ (a109): what the preparation server takes from Admin\Mcp besides the recipes: the score backgrounds and
# service-prep.json (song folders, Bible version, score engine). Install.ps1 puts each file only where there is none.
# The rest of Admin\Mcp (backup, scores, library, log) is this PC's history and stays out.
$mcpFrom = Join-Path $installed['Axicultuss'] 'Admin\Mcp'
foreach ($need in 'backgrounds', 'service-prep.json') { if (-not (Test-Path -LiteralPath (Join-Path $mcpFrom $need))) { throw "$mcpFrom\$need is missing: the preparation server's data for a new PC" } }
# (a112) service-prep.json goes into both exes as it is, so it must not name a folder of one app's install
# (ocrFolder, scoreBackgroundFolder and homrFolder may): a PC set up with the other exe alone has no such folder.
$ownPath = [regex]::Match([IO.File]::ReadAllText((Join-Path $mcpFrom 'service-prep.json')), '[A-Za-z]:(\\\\|/)(Axicultuss?|EasiSlides)\b', 'IgnoreCase')
if ($ownPath.Success) { throw "$mcpFrom\service-prep.json names a folder under $($ownPath.Value -replace '\\\\', '\'), which is this PC's own: a new PC would be sent to a folder it does not have. Take that setting out (the server finds the apps' own folders without it) and build again" }
# (a122) The design tools are off on every PC until their review is done: this PC's own switch must not travel with the file.
if ([IO.File]::ReadAllText((Join-Path $mcpFrom 'service-prep.json')) -match '"designTools"(?!\s*:\s*false\b)') { throw "$mcpFrom\service-prep.json has the setting designTools: a new PC would get the design tools switched on. Take that setting out and build again" }
robocopy (Join-Path $mcpFrom 'backgrounds') (Join-Path $pkg 'mcpdata\backgrounds') /E /XF *.log *.part /R:1 /W:1 /NFL /NDL /NJH /NJS /NP | Out-Null
if ($LASTEXITCODE -ge 8) { throw "copy of $mcpFrom\backgrounds failed (robocopy $LASTEXITCODE)" }
Copy-Item -LiteralPath (Join-Path $mcpFrom 'service-prep.json') -Destination (Join-Path $pkg 'mcpdata')
Write-Host "server data: $(@(Get-ChildItem -LiteralPath (Join-Path $pkg 'mcpdata') -Recurse -File).Count) files (backgrounds, service-prep.json)"
# Sys: the original database, the export template, the help file and the media extension lists the apps look for beside
# their exe (gfDatabase, FrmExport, the help menu). Only EasiSlides' own install has them; a file the build already put
# in Sys (the WPF app's extension lists) stays the build's.
$sysNeeds = 'Defdb.dat', 'EasiSlidesDb.db', 'EsBiblesList.db', 'EsUsage.db'
# (a116) A PC without EasiSlides has the same files where an earlier Setup exe put them: the installed WinForms app's Sys.
$sys = 'C:\EasiSlides\Sys', 'C:\Axicultuss\Sys' | Where-Object { $dir = $_; -not ($sysNeeds | Where-Object { -not (Test-Path -LiteralPath (Join-Path $dir $_)) }) } | Select-Object -First 1
if (-not $sys) { throw "C:\EasiSlides\Sys and C:\Axicultuss\Sys both lack one of $($sysNeeds -join ', '): the Sys folder for a new PC" }
Write-Host "Sys from $sys"
foreach ($app in $apps.Keys) {
    $to = Join-Path $pkg "payload\$app\Sys"
    [void][IO.Directory]::CreateDirectory($to)
    foreach ($f in Get-ChildItem -LiteralPath $sys -File | Where-Object { $_.Name -notlike '~*' -and $_.Extension -ne '.log' }) {
        if (-not (Test-Path -LiteralPath (Join-Path $to $f.Name))) { Copy-Item -LiteralPath $f.FullName -Destination $to }
    }
}
# Settings: paths into the app's own install folder become {{AXICULTUSS}} / {{AXICULTUS}} (Install.ps1 writes the target
# there); other paths (D:\예배자료, OneDrive, and since a112 the other app's folder, which the app's exe does not install)
# are left out so the app's default applies where they do not exist. Left out too: what is this PC's own (the install
# ID, the OBS password, window places, recent lists, caches, recovery, backups).
function ConvertTo-SeedPath([string]$value, [string]$token) {
    foreach ($p in @(@($installed[$token.Trim('{', '}')], $token), @('C:\EasiSlides', $token))) {
        if ($value.Equals($p[0], [StringComparison]::OrdinalIgnoreCase) -or $value.StartsWith($p[0] + '\', [StringComparison]::OrdinalIgnoreCase)) {
            return $p[1] + $value.Substring($p[0].Length)
        }
    }
    $null
}
function Convert-SeedNode([Text.Json.Nodes.JsonObject]$node, [string]$token) {
    foreach ($key in @(foreach ($pair in $node.GetEnumerator()) { $pair.Key })) {
        $child = $node[$key]
        # (Axicultuss's settings hold each value as { "kind": ..., "value": ... })
        $leaf = $child  # (not from an if expression: its output would enumerate a JsonObject)
        if ($child -is [Text.Json.Nodes.JsonObject] -and $child.ContainsKey('kind') -and $child.ContainsKey('value')) { $leaf = $child['value'] }
        # (a string value's ToString() is the string itself)
        if ($leaf -is [Text.Json.Nodes.JsonValue] -and $leaf.GetValueKind() -eq 'String' -and $leaf.ToString() -match '^[A-Za-z]:\\') {
            $seed = ConvertTo-SeedPath $leaf.ToString() $token
            if ($null -eq $seed) { [void]$node.Remove($key) }
            elseif ([object]::ReferenceEquals($leaf, $child)) { $node[$key] = [Text.Json.Nodes.JsonValue]::Create($seed) }
            else { $child['value'] = [Text.Json.Nodes.JsonValue]::Create($seed) }
        } elseif ($child -is [Text.Json.Nodes.JsonObject] -and [object]::ReferenceEquals($leaf, $child)) { Convert-SeedNode $child $token }
    }
}
$jsonOut = [Text.Json.JsonSerializerOptions]::new()
$jsonOut.WriteIndented = $true
$jsonOut.Encoder = [Text.Encodings.Web.JavaScriptEncoder]::UnsafeRelaxedJsonEscaping
$roaming = [Environment]::GetFolderPath('ApplicationData')
$seedFiles = @{ 'Axicultuss' = 'settings.json', 'caption-style.json', 'atem.json'; 'Axicultus' = 'settings.json', 'caption-style.json', 'atem.json', 'obs.json', '.profile-imported-v2' }
foreach ($app in $apps.Keys) {
    $from = Join-Path $roaming $app
    $to = Join-Path $pkg "baseprofile\$app"
    if (-not (Test-Path -LiteralPath (Join-Path $from 'settings.json'))) { throw "no settings file at $from\settings.json: the settings for a new PC" }
    [void][IO.Directory]::CreateDirectory($to)
    foreach ($seedName in $seedFiles[$app] | Where-Object { Test-Path -LiteralPath (Join-Path $from $_) }) {
        $node = [Text.Json.Nodes.JsonNode]::Parse([IO.File]::ReadAllText((Join-Path $from $seedName)))
        if ($node -is [Text.Json.Nodes.JsonObject]) { Convert-SeedNode $node "{{$($app.ToUpperInvariant())}}" }
        if ($seedName -eq 'settings.json' -and $node['config'] -is [Text.Json.Nodes.JsonObject]) { [void]$node['config'].Remove('ID') } # (Axicultuss makes its own)
        if ($seedName -eq 'settings.json') {
            # Install.ps1 puts the base data and the server's recipes into the install folder of a PC that gets these
            # settings (Get-WorkFolder), so they must name that folder as the working folder.
            $work = ''
            if ($app -eq 'Axicultuss') { if ($node['config'] -is [Text.Json.Nodes.JsonObject] -and $node['config']['root_directory'] -is [Text.Json.Nodes.JsonObject]) { $work = "$($node['config']['root_directory']['value'])" } }
            elseif ($node['General'] -is [Text.Json.Nodes.JsonObject]) { $work = "$($node['General']['WorkingFolder'])" }
            if ($work.TrimEnd('\') -ne "{{$($app.ToUpperInvariant())}}") { throw "the settings of $app on this PC do not name its install folder $($installed[$app]) as the working folder ('$work' after the paths were made the install folder's): a new PC would get its recipes and base data beside the folder the app works in" }
        }
        if ($seedName -eq 'obs.json' -and $node.ContainsKey('Secret')) { $node['Secret'] = [Text.Json.Nodes.JsonValue]::Create('') }
        $text = $node.ToJsonString($jsonOut)
        $left = [regex]::Match($text, '[A-Za-z]:\\\\(Axicultuss?|EasiSlides)\b', 'IgnoreCase')
        if ($left.Success) { throw "$seedName of $app still names $($left.Value) after the paths were made the install folders'" }
        [IO.File]::WriteAllText((Join-Path $to $seedName), $text, [Text.UTF8Encoding]::new($false))
    }
}
Write-Host "base data: $(@(Get-ChildItem -LiteralPath (Join-Path $pkg 'basedata') -Recurse -File).Count) files ($([math]::Round((Get-ChildItem -LiteralPath (Join-Path $pkg 'basedata') -Recurse -File | Measure-Object Length -Sum).Sum / 1MB)) MB); settings: $(@(Get-ChildItem -LiteralPath (Join-Path $pkg 'baseprofile') -Recurse -File -Force).Count) files"

# ---- One exe an app (a112): the package folder holds both apps' parts; while one app is packed, the other's program,
# base data and settings stand aside. The exe: SetupStub.cs with three files appended (New-SetupExe.ps1); Install.ps1
# expands package.zip itself and installs the apps it finds there.
# (not IExpress: its cabinet stopped near 250 MB and left the rest of a 906 MB package.zip out, 2026-12-22)
$aside = Join-Path $workDir 'aside'
$report = foreach ($app in $apps.Keys) {
    $appSw = [Diagnostics.Stopwatch]::StartNew()
    $others = @($apps.Keys | Where-Object { $_ -ne $app } | ForEach-Object { "payload\$_", "basedata\$_", "baseprofile\$_" } | Where-Object { Test-Path -LiteralPath (Join-Path $pkg $_) })
    foreach ($o in $others) {
        [void][IO.Directory]::CreateDirectory((Split-Path -Parent (Join-Path $aside $o)))
        Move-Item -LiteralPath (Join-Path $pkg $o) -Destination (Join-Path $aside $o)
    }
    $lines = [Collections.Generic.List[string]]::new()
    $lines.Add('# Axicultus setup package manifest: kind<TAB>...; file<TAB>sha256<TAB>size<TAB>relative path')
    $lines.Add("info`tcommit`t$commit")
    # (a113) Orders the packages on a PC (Install.ps1): the same for the two exes of one build.
    $lines.Add("info`tcommitTime`t$(([DateTimeOffset]$commitTime).ToUnixTimeSeconds())")
    $lines.Add("info`tclean`t$clean")
    $lines.Add("info`tallowDirty`t$([bool]$AllowDirty)")
    $lines.Add("info`tbuilt`t$(Get-Date -Format 'yyyy-MM-dd HH:mm')")
    foreach ($r in $runtimes) { foreach ($fw in $r.Frameworks) { $lines.Add("runtime`t$fw`truntimes\$([IO.Path]::GetFileName($r.Path))") } }
    foreach ($f in Get-ChildItem -LiteralPath $pkg -Recurse -File | Sort-Object FullName) {
        $lines.Add("file`t$((Get-FileHash -LiteralPath $f.FullName -Algorithm SHA256).Hash)`t$($f.Length)`t$($f.FullName.Substring($pkg.Length + 1))")
    }
    $left = @($lines | Where-Object { $_ -match "^file\t.*\t(payload|basedata|baseprofile)\\(?!$app\\)" })
    if ($left.Count) { throw "the package of $app still holds another app's files: $($left[0])" }
    [IO.File]::WriteAllLines((Join-Path $pkg 'manifest.txt'), $lines, [Text.UTF8Encoding]::new($false))

    $stage = Join-Path $workDir "stage-$app"
    [void][IO.Directory]::CreateDirectory($stage)
    [IO.Compression.ZipFile]::CreateFromDirectory($pkg, (Join-Path $stage 'package.zip'), [IO.Compression.CompressionLevel]::Optimal, $false)
    $zipSize = (Get-Item -LiteralPath (Join-Path $stage 'package.zip')).Length
    Write-Host "$app package.zip: $([math]::Round($zipSize / 1MB)) MB"
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'Install.ps1') -Destination $stage
    [IO.File]::WriteAllText((Join-Path $stage 'Setup.cmd'), ((Get-Content -LiteralPath (Join-Path $PSScriptRoot 'Setup.cmd') -Raw) -replace "`r?`n", "`r`n"), [Text.Encoding]::ASCII)

    $exe = Join-Path $outDir "$app-Setup-$date-$commit.exe"
    if (Test-Path -LiteralPath $exe) { Remove-Item -LiteralPath $exe }
    & (Join-Path $PSScriptRoot 'New-SetupExe.ps1') -Dir $stage -Files 'Setup.cmd', 'Install.ps1', 'package.zip' -Out $exe | Out-Host
    Remove-Item -LiteralPath $stage -Recurse -Force
    Remove-Item -LiteralPath (Join-Path $pkg 'manifest.txt')
    foreach ($o in $others) { Move-Item -LiteralPath (Join-Path $aside $o) -Destination (Join-Path $pkg $o) }

    $item = Get-Item -LiteralPath $exe
    ''
    "exe:     $exe"
    "size:    $($item.Length) bytes ($([math]::Round($item.Length / 1MB, 1)) MB); inner package.zip $([math]::Round($zipSize / 1MB, 1)) MB"
    "sha256:  $((Get-FileHash -LiteralPath $exe -Algorithm SHA256).Hash)"
    "holds:   $app; payload files $(@($lines | Where-Object { $_ -match "^file\t.*\tpayload\\" }).Count), runtime installers $($runtimes.Count), model files $(@($lines | Where-Object { $_ -match "^file\t.*\tmodels\\" }).Count), server files $(@($lines | Where-Object { $_ -match "^file\t.*\tmcpserver\\" }).Count) (packed in $([math]::Round($appSw.Elapsed.TotalSeconds)) s)"
}

Copy-Item -LiteralPath (Join-Path $PSScriptRoot '설치방법.txt'), (Join-Path $repo 'docs\MCP_연결_방법.md') -Destination $outDir -Force
Remove-Item -LiteralPath $workDir -Recurse -Force

$report
''
"commit:  $commit (tree clean: $clean)"
"built in $([math]::Round($sw.Elapsed.TotalSeconds)) s"
