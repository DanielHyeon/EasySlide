<#
.SYNOPSIS
Makes a self-contained homr 1.0.0 engine folder for the service-prep MCP server's score_read (a089).

.DESCRIPTION
<Destination>\python is a python-build-standalone CPython 3.12 with homr and its packages installed by pip from
requirements.txt (exact versions and SHA-256 hashes, wheels only, CPU onnxruntime), and the six homr model files
unpacked where homr looks for them, so homr never downloads anything when it runs.

Nothing is installed system-wide: no registry entry, no PATH change, no Python launcher, no APPDATA/LOCALAPPDATA
change. Only the unpacked python.exe is run, by full path, with -I. Every download is checked against the SHA-256 in
engine-files.txt or requirements.txt; any mismatch stops the script and the half-made folder is deleted.

The folder is built beside the destination under a temporary name and renamed at the end.

.EXAMPLE
pwsh -File tools\HomrEngine\Install-HomrEngine.ps1 -Destination "$env:LOCALAPPDATA\Axicultus\Engines\homr-1.0.0"
#>
param([Parameter(Mandatory)][string]$Destination)
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'   # the progress bar slows Invoke-WebRequest down a lot
Add-Type -AssemblyName System.IO.Compression.FileSystem
[Net.ServicePointManager]::SecurityProtocol = [Net.ServicePointManager]::SecurityProtocol -bor [Net.SecurityProtocolType]::Tls12

if (-not [IO.Path]::IsPathRooted($Destination)) { throw "Give -Destination as a full path, not '$Destination'." }
$Destination = [IO.Path]::GetFullPath($Destination).TrimEnd('\')
if ((Test-Path -LiteralPath $Destination) -and @(Get-ChildItem -LiteralPath $Destination -Force).Count -gt 0) {
    throw "$Destination exists and is not empty; give a new or empty folder."
}
$parent = Split-Path -Parent $Destination
New-Item -ItemType Directory -Force -Path $parent | Out-Null
$tag = [guid]::NewGuid().ToString('N').Substring(0, 8)
$stage = Join-Path $parent ('.' + (Split-Path -Leaf $Destination) + '.installing-' + $tag)
$downloads = "$stage.downloads"
$here = $PSScriptRoot
$sw = [Diagnostics.Stopwatch]::StartNew()

function Get-Checked([string]$Url, [string]$Sha256, [long]$Size, [string]$File) {
    Write-Host "Downloading $Url"
    Invoke-WebRequest -Uri $Url -OutFile $File -UseBasicParsing -UserAgent 'homr-engine-installer'
    $length = (Get-Item -LiteralPath $File).Length
    $hash = (Get-FileHash -LiteralPath $File -Algorithm SHA256).Hash.ToLowerInvariant()
    if ($length -ne $Size -or $hash -ne $Sha256) {
        throw "Hash mismatch for $Url`n  expected $Sha256 ($Size bytes)`n  got      $hash ($length bytes)"
    }
    Write-Host "  ok $hash $length bytes"
}

function Invoke-Python([string[]]$Arguments) {
    & $python @Arguments
    if ($LASTEXITCODE -ne 0) { throw "python $($Arguments -join ' ') failed with exit code $LASTEXITCODE." }
}

$entries = Get-Content -LiteralPath (Join-Path $here 'engine-files.txt') | Where-Object { $_ -and -not $_.StartsWith('#') } | ForEach-Object {
    $f = $_ -split '\s+'
    [pscustomobject]@{ Kind = $f[0]; Sha256 = $f[1]; Size = [long]$f[2]; Url = $f[3]; Target = $f[4]; OnnxSha256 = $f[5] }
}
$pythonEntry = @($entries | Where-Object Kind -eq 'python')
$models = @($entries | Where-Object Kind -eq 'model')
if ($pythonEntry.Count -ne 1 -or $models.Count -ne 6) { throw 'engine-files.txt must list one python archive and six models.' }

try {
    New-Item -ItemType Directory -Path $stage, $downloads | Out-Null

    # 1. CPython, unpacked by Windows' own tar into <stage>\python.
    $archive = Join-Path $downloads 'python.tar.gz'
    Get-Checked $pythonEntry[0].Url $pythonEntry[0].Sha256 $pythonEntry[0].Size $archive
    & (Join-Path $env:SystemRoot 'System32\tar.exe') -xzf $archive -C $stage
    if ($LASTEXITCODE -ne 0) { throw "tar could not unpack $archive (exit code $LASTEXITCODE)." }
    $python = Join-Path $stage 'python\python.exe'
    if (-not (Test-Path -LiteralPath $python)) { throw "The archive has no python\python.exe." }

    # 2. homr and its packages: only the pinned wheels (hash-checked by pip), no cache, no config or PIP_* variables.
    Invoke-Python @('-I', '-m', 'pip', 'install', '--isolated', '--require-hashes', '--no-cache-dir', '--only-binary', ':all:',
        '--disable-pip-version-check', '--no-input', '--no-warn-script-location', '--index-url', 'https://pypi.org/simple',
        '-r', (Join-Path $here 'requirements.txt'))

    # 3. The six models, each zip holding one .onnx, unpacked where homr.main.download_weights looks for them.
    $sitePackages = Join-Path $stage 'python\Lib\site-packages'
    foreach ($model in $models) {
        $zipName = [Uri]::UnescapeDataString(($model.Url -split '/')[-1])
        $zipFile = Join-Path $downloads $zipName
        Get-Checked $model.Url $model.Sha256 $model.Size $zipFile
        $onnxName = [IO.Path]::ChangeExtension($zipName, '.onnx')
        # homr makes a missing model folder itself (download_weights), so it is made here too, inside the homr package only.
        if (-not (Test-Path -LiteralPath (Join-Path $sitePackages 'homr\__init__.py'))) { throw "pip did not install the homr package." }
        $folder = (New-Item -ItemType Directory -Force -Path (Join-Path $sitePackages $model.Target)).FullName
        $zip = [IO.Compression.ZipFile]::OpenRead($zipFile)
        try {
            if ($zip.Entries.Count -ne 1 -or $zip.Entries[0].FullName -ne $onnxName) {
                throw "$zipName does not hold exactly $onnxName (it holds: $(($zip.Entries | ForEach-Object FullName) -join ', '))."
            }
            $onnx = Join-Path $folder $onnxName
            [IO.Compression.ZipFileExtensions]::ExtractToFile($zip.Entries[0], $onnx, $false)
        }
        finally { $zip.Dispose() }
        $hash = (Get-FileHash -LiteralPath $onnx -Algorithm SHA256).Hash.ToLowerInvariant()
        if ($hash -ne $model.OnnxSha256) { throw "Hash mismatch for $onnxName inside $zipName`n  expected $($model.OnnxSha256)`n  got      $hash" }
    }

    # 4. homr itself says where it looks for its models; all six must be there, or it would download them on first run.
    $check = 'import os,sys;' +
        'from homr.segmentation.config import segnet_path_onnx;' +
        'from homr.transformer.configs import default_config as c;' +
        'from homr import staff_relations as s, number_recognition as n;' +
        'm=[segnet_path_onnx,c.filepaths.encoder_path,c.filepaths.decoder_path,s.model_path,s.horizontal_model_path,n.model_path];' +
        '[print(p, os.path.exists(p)) for p in m];' +
        'sys.exit(0 if all(os.path.exists(p) for p in m) else 3)'
    Invoke-Python @('-I', '-c', $check)

    # 5. Into place. An empty destination folder is replaced; a folder that gained files meanwhile is left alone.
    if (Test-Path -LiteralPath $Destination) {
        if (@(Get-ChildItem -LiteralPath $Destination -Force).Count -gt 0) { throw "$Destination is no longer empty." }
        Remove-Item -LiteralPath $Destination
    }
    for ($try = 1; ; $try++) {
        # A virus scanner may still hold a fresh file; the rename is tried again for a while.
        try { Move-Item -LiteralPath $stage -Destination $Destination; break }
        catch { if ($try -ge 20) { throw }; Start-Sleep -Milliseconds 500 }
    }
    Write-Host "homr engine ready in $Destination ($([math]::Round($sw.Elapsed.TotalSeconds)) s)"
}
catch {
    if (Test-Path -LiteralPath $stage) { Remove-Item -LiteralPath $stage -Recurse -Force -ErrorAction SilentlyContinue }
    if (Test-Path -LiteralPath $stage) { Write-Warning "Could not delete the half-made folder $stage; delete it by hand." }
    throw
}
finally {
    if (Test-Path -LiteralPath $downloads) { Remove-Item -LiteralPath $downloads -Recurse -Force -ErrorAction SilentlyContinue }
}
