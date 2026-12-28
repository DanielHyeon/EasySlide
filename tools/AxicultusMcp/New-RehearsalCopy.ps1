<#
.SYNOPSIS
Makes an isolated rehearsal copy for the service-prep MCP server (a089 3.2), or checks that the real data it was made
from is unchanged.

.DESCRIPTION
The copy is made under %LOCALAPPDATA%\AxicultusMcpRehearsal\<Name>:

  data\                       the server's --data-root
    Admin\WorshipLists\Json   01.주일예배, 03.수요예배, 04.성탄예배, 04.송구영신, 07.금요예배, their file rows repointed to the copies below
    Admin\Database            the song database and the Bible catalogue (.db only)
    HolyBibles                the Bible text databases (.db only)
    Admin\Mcp\recipes         the repo's recipes, editableFiles naming the copies only
    Admin\Mcp\backgrounds     the score backgrounds
    Admin\Mcp\service-prep.json  hymnFolder = the real 새찬송가-wide (no tool writes there), songFolder = the copy below,
                              ocrFolder = the installed ocr folder (only run)
  예배자료\주일예배, 수요예배, 금요예배   the service folders' .txt, .ppt and .pptx files, with their sub-folders
  예배자료\특별예배                     only the folders in it that a list row or the table $Editable names, each without its
                              sub-folders (other services and earlier years stay out)
  예배자료\찬송가\복음성가-wide        the song folder's .ppt and .pptx files (library_add writes here)
  manifest.json               every copied file with its source and SHA-256, and the real paths rows still name

A yearly service (04.*) whose list is not on this PC is left out, and so is a file of its $Editable that is not there;
each is a warning. A missing list or file of a weekly service stops the script before anything is copied.

No .hwp file is copied (bulletins hold people's names; the rehearsal reads them where they are). Nothing is written
under the real folders: the script refuses a target inside them, and only reads them.

-Check hashes every real source in the manifest again (unchanged / REAL DATA CHANGED), and snapshots the real lists,
the real Admin\Mcp tree and the file lists of the real 복음성가-wide and 새찬송가-wide into checks\check-<time>.txt,
comparing it with the previous check.

.EXAMPLE
pwsh -File tools\AxicultusMcp\New-RehearsalCopy.ps1 -Name 1213
pwsh -File tools\AxicultusMcp\New-RehearsalCopy.ps1 -Name 1213 -Check
#>
param(
    [Parameter(Mandatory)][string]$Name,
    [switch]$Check,
    [string]$RealRoot = 'C:\Axicultuss',
    [string]$RealServiceFolders = 'D:\예배자료'
)
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'

$Lists = '01.주일예배', '03.수요예배', '04.성탄예배', '04.송구영신', '07.금요예배'
$ServiceFolders = '주일예배', '수요예배', '금요예배', '특별예배'
$SpecialFolder = Join-Path $RealServiceFolders '특별예배'
$SongFolder = '찬송가\복음성가-wide'
$HymnFolder = Join-Path $RealServiceFolders '찬송가\새찬송가-wide'
# The files each recipe changes, relative to the service folders (the list of files that may be changed on this PC in
# each recipe's section 3).
$Editable = @{
    '01.주일예배' = '주일예배\■산소망찬양대.txt', '주일예배\■영광송.txt', '주일예배\■예배찬송.txt', '주일예배\■성경봉독.txt',
                    '주일예배\■설교말씀.txt', '주일예배\■봉헌찬양.txt', '주일예배\설교-주일오전.pptx', '주일예배\찬양대-2부.pptx',
                    '주일예배\찬양대-3부.pptx'
    '03.수요예배' = '수요예배\■성경봉독.txt', '수요예배\■설교제목.txt'
    # (the decks of 04.성탄예배 are in a new folder each year, so its recipe names only the texts)
    '04.성탄예배' = '특별예배\성탄예배\■찬송.txt', '특별예배\성탄예배\■기도.txt', '특별예배\성탄예배\■성경봉독.txt',
                    '특별예배\성탄예배\■찬양.txt', '특별예배\성탄예배\■은퇴패증정.txt', '특별예배\성탄예배\■봉헌송.txt'
    '04.송구영신' = '특별예배\송구영신\■산소망찬양대.txt', '특별예배\■경배송.txt', '특별예배\■찬송.txt', '특별예배\■감사기도.txt',
                    '특별예배\■찬양.txt', '특별예배\■카운트다운.txt', '특별예배\파송의 찬양.txt', '특별예배\1.찬송.txt', '특별예배\2.성경봉독.txt', '특별예배\3.찬양.txt', '특별예배\4.말씀.txt',
                    '특별예배\송구영신\설교-송구영신.pptx', '특별예배\송구영신\신년선포.pptx'
    '07.금요예배' = '금요예배\■성경봉독.txt', '금요예배\■설교제목.txt'
}
$Real = @($RealRoot, 'C:\Axicultus', 'C:\EasiSlides', $RealServiceFolders,
    (Join-Path $env:APPDATA 'Axicultuss'), (Join-Path $env:APPDATA 'Axicultus'),
    (Join-Path $env:LOCALAPPDATA 'Axicultuss'), (Join-Path $env:LOCALAPPDATA 'Axicultus')) | ForEach-Object { [IO.Path]::GetFullPath($_).TrimEnd('\') }

if ($Name -notmatch '^[\w.-]+$') { throw "Give -Name as a plain folder name (letters, digits, '.', '-', '_'), not '$Name'." }
$Root = [IO.Path]::GetFullPath((Join-Path $env:LOCALAPPDATA "AxicultusMcpRehearsal\$Name")).TrimEnd('\')
function Test-Under([string]$Path, [string]$Folder) {
    $p = [IO.Path]::GetFullPath($Path).TrimEnd('\') + '\'
    $p.StartsWith($Folder.TrimEnd('\') + '\', [StringComparison]::OrdinalIgnoreCase)
}
foreach ($folder in $Real) {
    if ((Test-Under $Root $folder) -or (Test-Under $folder $Root)) { throw "The rehearsal folder $Root and the real folder $folder overlap; nothing was done." }
}
$Data = Join-Path $Root 'data'
$Copies = Join-Path $Root '예배자료'
$ManifestPath = Join-Path $Root 'manifest.json'
$Utf8 = [Text.UTF8Encoding]::new($false)

function Get-Sha([string]$Path) { (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash }

# --- Check ---------------------------------------------------------------------------------------------------------
if ($Check) {
    if (-not (Test-Path -LiteralPath $ManifestPath)) { throw "There is no $ManifestPath; make the copy first." }
    $manifest = Get-Content -Raw -Encoding utf8 -LiteralPath $ManifestPath | ConvertFrom-Json -Depth 20
    $changed = 0; $checked = 0
    foreach ($entry in $manifest.files | Where-Object kind -eq 'real') {
        $checked++
        $state = if (-not (Test-Path -LiteralPath $entry.source)) { 'REAL DATA CHANGED (gone)' }
                 elseif ((Get-Sha $entry.source) -ne $entry.sha256) { 'REAL DATA CHANGED' } else { 'unchanged' }
        if ($state -ne 'unchanged') { $changed++ }
        "$state  $($entry.source)"
    }
    # Snapshot of the real places a tool could reach if the isolation failed.
    $lines = [Collections.Generic.List[string]]::new()
    $listsFolder = Join-Path $RealRoot 'Admin\WorshipLists\Json'
    foreach ($f in Get-ChildItem -LiteralPath $listsFolder -File -Force | Sort-Object Name) { $lines.Add("lists`t$($f.Name)`t$(Get-Sha $f.FullName)") }
    $mcp = Join-Path $RealRoot 'Admin\Mcp'
    if (Test-Path -LiteralPath $mcp) {
        foreach ($i in Get-ChildItem -LiteralPath $mcp -Recurse -Force | Sort-Object FullName) {
            $rel = $i.FullName.Substring($mcp.Length)
            $lines.Add($(if ($i.PSIsContainer) { "mcp-dir`t$rel" } else { "mcp`t$rel`t$(Get-Sha $i.FullName)" }))
        }
    } else { $lines.Add("mcp`t(no folder)") }
    foreach ($pair in @(@('songs', (Join-Path $RealServiceFolders $SongFolder)), @('hymns', $HymnFolder))) {
        foreach ($f in Get-ChildItem -LiteralPath $pair[1] -Recurse -File -Force | Sort-Object FullName) {
            $lines.Add("$($pair[0])`t$($f.FullName.Substring($pair[1].Length))`t$($f.Length)`t$($f.LastWriteTimeUtc.Ticks)")
        }
    }
    $checks = Join-Path $Root 'checks'
    New-Item -ItemType Directory -Force -Path $checks | Out-Null
    $previous = Get-ChildItem -LiteralPath $checks -Filter 'check-*.txt' | Sort-Object Name | Select-Object -Last 1
    $file = Join-Path $checks ('check-' + (Get-Date -Format 'yyyyMMdd-HHmmss') + '.txt')
    [IO.File]::WriteAllLines($file, $lines, $Utf8)
    "Manifest sources: $checked checked, $changed changed."
    foreach ($kind in 'lists', 'mcp', 'songs', 'hymns') { "Snapshot ${kind}: $(@($lines | Where-Object { $_ -like "$kind*" }).Count) lines" }
    "Snapshot written to $file"
    if ($previous) {
        $diff = Compare-Object (Get-Content -Encoding utf8 -LiteralPath $previous.FullName) $lines
        if ($diff) { "SNAPSHOT DIFFERS from $($previous.Name):"; $diff | ForEach-Object { "  $($_.SideIndicator) $($_.InputObject)" } }
        else { "Snapshot same as $($previous.Name)." }
    }
    if ($changed -gt 0) { exit 1 }
    exit 0
}

# --- Make the copy -------------------------------------------------------------------------------------------------
if ((Test-Path -LiteralPath $Root) -and @(Get-ChildItem -LiteralPath $Root -Force).Count -gt 0) { throw "$Root exists and is not empty; give a new -Name." }
$repo = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$recipes = Join-Path $repo 'Axicultus.Mcp\Recipes'
if (-not (Test-Path -LiteralPath $recipes)) { throw "There are no recipes at $recipes." }
$files = [Collections.Generic.List[object]]::new()

# What the lists and recipes need, looked at before anything is copied.
$Lists = @(foreach ($list in $Lists) {
    $yearly = $list.StartsWith('04.')
    $source = Join-Path $RealRoot "Admin\WorshipLists\Json\$list.json"
    if (-not (Test-Path -LiteralPath $source)) {
        if (-not $yearly) { throw "There is no list $source; nothing was copied." }
        Write-Warning "There is no list $source; the rehearsal is made without $list."
        continue
    }
    $Editable[$list] = @(foreach ($relative in $Editable[$list]) {
        $file = Join-Path $RealServiceFolders $relative
        if (Test-Path -LiteralPath $file) { $relative; continue }
        if (-not $yearly) { throw "The file $file that the recipe $list edits is missing; nothing was copied." }
        Write-Warning "There is no $file; it is left out of the editableFiles of $list."
    })
    $list
})
$specialFolders = @(foreach ($list in $Lists) {
    foreach ($relative in $Editable[$list]) { Split-Path -Parent (Join-Path $RealServiceFolders $relative) }
    foreach ($item in (Get-Content -Raw -Encoding utf8 -LiteralPath (Join-Path $RealRoot "Admin\WorshipLists\Json\$list.json") | ConvertFrom-Json -Depth 50).items) {
        if ($item.title -match '^[A-Za-z]:\\') { Split-Path -Parent ([IO.Path]::GetFullPath($item.title)) }
    }
}) | Where-Object { (Test-Under $_ $SpecialFolder) -and (Test-Path -LiteralPath $_) } | Sort-Object -Unique

function Copy-One([string]$Source, [string]$Target, [string]$Kind = 'real') {
    New-Item -ItemType Directory -Force -Path (Split-Path -Parent $Target) | Out-Null
    Copy-Item -LiteralPath $Source -Destination $Target
    $files.Add([ordered]@{ kind = $Kind; source = $Source; copy = $Target; sha256 = (Get-Sha $Source); size = (Get-Item -LiteralPath $Source).Length })
}
function Copy-Tree([string]$Source, [string]$Target, [string[]]$Extensions, [switch]$TopOnly) {
    foreach ($f in Get-ChildItem -LiteralPath $Source -Recurse:(-not $TopOnly) -File -Force) {
        if ($Extensions -notcontains $f.Extension.ToLowerInvariant() -or $f.Name.StartsWith('~$')) { continue }
        Copy-One $f.FullName (Join-Path $Target $f.FullName.Substring($Source.Length).TrimStart('\'))
    }
}

New-Item -ItemType Directory -Force -Path $Root | Out-Null
foreach ($folder in $ServiceFolders | Where-Object { $_ -ne '특별예배' }) { Copy-Tree (Join-Path $RealServiceFolders $folder) (Join-Path $Copies $folder) '.txt', '.ppt', '.pptx' }
foreach ($folder in $specialFolders) { Copy-Tree $folder (Join-Path $Copies $folder.Substring($RealServiceFolders.TrimEnd('\').Length + 1)) '.txt', '.ppt', '.pptx' -TopOnly }
Copy-Tree (Join-Path $RealServiceFolders $SongFolder) (Join-Path $Copies $SongFolder) '.ppt', '.pptx'
foreach ($db in 'AxicultusDb.db', 'EasiSlidesDb.db', 'EsBiblesList.db') {
    $source = Join-Path $RealRoot "Admin\Database\$db"
    if (Test-Path -LiteralPath $source) { Copy-One $source (Join-Path $Data "Admin\Database\$db") }
}
Copy-Tree (Join-Path $RealRoot 'HolyBibles') (Join-Path $Data 'HolyBibles') '.db'
Copy-Tree (Join-Path $RealRoot 'Admin\Mcp\backgrounds') (Join-Path $Data 'Admin\Mcp\backgrounds') '.jpg', '.jpeg', '.png'

# The lists: every row title that names a file in a copied folder is repointed to the copy. The text is changed only
# inside those JSON strings, written in the file's own style: a version 2 list as the apps' list writer spells it
# (ServiceListDocument: System.Text.Json with JavaScriptEncoder.Create(UnicodeRanges.All)), so the copy reads as the
# real list does; a version 1 list with non-ASCII escaped as \uXXXX.
$copiedPrefixes = @($ServiceFolders | ForEach-Object { Join-Path $RealServiceFolders $_ }) + (Join-Path $RealServiceFolders $SongFolder)
$WriterOptions = [Text.Json.JsonSerializerOptions]::new()
$WriterOptions.Encoder = [Text.Encodings.Web.JavaScriptEncoder]::Create([Text.Unicode.UnicodeRanges]::All)
function ConvertTo-JsonString([string]$Text, [bool]$EscapeNonAscii) {
    if (-not $EscapeNonAscii) { return [Text.Json.JsonSerializer]::Serialize($Text, [string], $WriterOptions) }
    $sb = [Text.StringBuilder]::new('"')
    foreach ($c in $Text.ToCharArray()) {
        switch ($c) {
            '"' { [void]$sb.Append('\"') } '\' { [void]$sb.Append('\\') }
            default { if ([int]$c -lt 32 -or ($EscapeNonAscii -and [int]$c -gt 126)) { [void]$sb.AppendFormat('\u{0:X4}', [int]$c) } else { [void]$sb.Append($c) } }
        }
    }
    $sb.Append('"').ToString()
}
$realNamed = [Collections.Generic.List[object]]::new()
foreach ($list in $Lists) {
    $source = Join-Path $RealRoot "Admin\WorshipLists\Json\$list.json"
    $text = [IO.File]::ReadAllText($source, $Utf8)
    $version1 = $text -notmatch '"version"\s*:\s*2\b'
    $text = [regex]::Replace($text, '("title"\s*:\s*)("(?:[^"\\]|\\.)*")', {
        param($m)
        $value = $m.Groups[2].Value | ConvertFrom-Json
        if ($value -notmatch '^[A-Za-z]:\\') { return $m.Value }
        $prefix = $copiedPrefixes | Where-Object { Test-Under $value $_ } | Select-Object -First 1
        if (-not $prefix -or -not (Test-Path -LiteralPath (Join-Path $Copies $value.Substring($RealServiceFolders.TrimEnd('\').Length + 1)))) { return $m.Value }
        $copy = Join-Path $Copies $value.Substring($RealServiceFolders.TrimEnd('\').Length + 1)
        $m.Groups[1].Value + (ConvertTo-JsonString $copy $version1)
    })
    $target = Join-Path $Data "Admin\WorshipLists\Json\$list.json"
    New-Item -ItemType Directory -Force -Path (Split-Path -Parent $target) | Out-Null
    [IO.File]::WriteAllText($target, $text, $Utf8)
    $files.Add([ordered]@{ kind = 'real'; source = $source; copy = $target; sha256 = (Get-Sha $source); size = (Get-Item -LiteralPath $source).Length; note = 'repointed' })
    # Every drive path the copied list still names outside the rehearsal folder.
    $json = $text | ConvertFrom-Json -Depth 50
    for ($i = 0; $i -lt $json.items.Count; $i++) {
        $title = $json.items[$i].title
        if ($title -match '^[A-Za-z]:\\' -and -not (Test-Under $title $Root)) {
            $why = if (Test-Under $title $HymnFolder) { 'hymn library deck: read only by rule (every writing tool refuses a path in 새찬송가-wide), not in editableFiles' }
                   elseif (-not (Test-Path -LiteralPath $title)) { 'no such file on this PC; the row is kept as it is' }
                   else { 'not copied; not in editableFiles, so no writing tool changes it' }
            $realNamed.Add([ordered]@{ list = $list; row = $i; path = $title; exists = (Test-Path -LiteralPath $title); why = $why })
        }
    }
    # Paths elsewhere in the list (formatData of the list and of rows): every string value but the row titles.
    $strings = [Collections.Generic.List[string]]::new()
    function Add-Strings($Node) {
        if ($Node -is [string]) { $strings.Add($Node) }
        elseif ($Node -is [Management.Automation.PSCustomObject]) { foreach ($p in $Node.PSObject.Properties) { if ($p.Name -ne 'title') { Add-Strings $p.Value } } }
        elseif ($Node -is [Array]) { foreach ($e in $Node) { Add-Strings $e } }
    }
    Add-Strings $json
    $format = $strings | ForEach-Object { [regex]::Matches($_, '[A-Za-z]:\\[^>|"\r\n]*') } | ForEach-Object Value |
        Where-Object { -not (Test-Under $_ $Root) } | Sort-Object -Unique
    foreach ($p in $format) { $realNamed.Add([ordered]@{ list = $list; row = $null; path = $p; exists = (Test-Path -LiteralPath $p); why = 'in formatData (the output background picture); the server never changes formatData' }) }
}

# Recipes with editableFiles naming the copies.
New-Item -ItemType Directory -Force -Path (Join-Path $Data 'Admin\Mcp\recipes') | Out-Null
foreach ($list in $Lists) {
    Copy-One (Join-Path $recipes "$list.md") (Join-Path $Data "Admin\Mcp\recipes\$list.md") 'repo'
    $recipe = Get-Content -Raw -Encoding utf8 -LiteralPath (Join-Path $recipes "$list.json") | ConvertFrom-Json
    $paths = foreach ($relative in $Editable[$list]) {
        $copy = Join-Path $Copies $relative
        if (-not (Test-Path -LiteralPath $copy)) { throw "The copy $copy that the recipe $list edits is missing." }
        $copy
    }
    $recipe.editableFiles = @($paths)
    [IO.File]::WriteAllText((Join-Path $Data "Admin\Mcp\recipes\$list.json"), ($recipe | ConvertTo-Json -Depth 5), $Utf8)
}
# (the general recipe, for a list that has none of its own)
Copy-One (Join-Path $recipes '일반예배.md') (Join-Path $Data 'Admin\Mcp\recipes\일반예배.md') 'repo'
$settings = [ordered]@{ hymnFolder = $HymnFolder; songFolder = (Join-Path $Copies $SongFolder); bibleVersion = '개역개정' }
# score_transcribe looks for the word reader in the data folder, which holds no programs: the installed one is used.
$Ocr = Join-Path $RealRoot 'ocr'
if (Test-Path -LiteralPath (Join-Path $Ocr 'Axicultus.Ocr.exe')) { $settings.ocrFolder = $Ocr }
[IO.File]::WriteAllText((Join-Path $Data 'Admin\Mcp\service-prep.json'), ($settings | ConvertTo-Json), $Utf8)

$manifest = [ordered]@{ made = (Get-Date).ToString('o'); root = $Root; dataRoot = $Data; files = $files; realPathsNamed = $realNamed }
[IO.File]::WriteAllText($ManifestPath, ($manifest | ConvertTo-Json -Depth 6), $Utf8)

$size = ($files | Where-Object { $_.kind -eq 'real' } | ForEach-Object { $_.size } | Measure-Object -Sum).Sum
"Rehearsal copy: $Root"
"  --data-root $Data"
"  $(@($files | Where-Object kind -eq 'real').Count) real files copied, {0:N1} MB; manifest {1}" -f ($size / 1MB), $ManifestPath
foreach ($group in $files | Where-Object kind -eq 'real' | Group-Object { ($_.copy.Substring($Root.Length + 1) -split '\\')[0..1] -join '\' }) {
    "  {0,-40} {1,4} files {2,8:N1} MB" -f $group.Name, $group.Count, (($group.Group | ForEach-Object { $_.size } | Measure-Object -Sum).Sum / 1MB)
}
"  Real paths the copied lists still name: $($realNamed.Count)"
foreach ($r in $realNamed) { "    $($r.list) row $($r.row): $($r.path) ($($r.why))" }
