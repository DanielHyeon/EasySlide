# Makes a Setup exe (a109): SetupStub.cs compiled with the .NET Framework's csc, then the files appended as SetupStub.cs
# reads them. Used by Build-Installer.ps1 and Test-Installer.ps1 (its probe exe). Runs under pwsh 7 or PowerShell 5.1.
param(
    [Parameter(Mandatory)][string]$Dir,
    [Parameter(Mandatory)][string[]]$Files,
    [Parameter(Mandatory)][string]$Out
)
$ErrorActionPreference = 'Stop'
$csc = Join-Path $env:SystemRoot 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path -LiteralPath $csc)) { throw "no .NET Framework compiler at $csc" }
$stub = "$Out.stub"
$built = & $csc /nologo /target:exe /platform:anycpu /optimize+ /codepage:65001 "/win32manifest:$(Join-Path $PSScriptRoot 'SetupStub.manifest')" "/out:$stub" (Join-Path $PSScriptRoot 'SetupStub.cs')
if ($LASTEXITCODE) { throw "the Setup stub did not compile:`n$($built -join "`n")" }
$o = [IO.File]::Create($Out)
try {
    $w = New-Object IO.BinaryWriter($o)
    $bytes = [IO.File]::ReadAllBytes($stub)
    $w.Write($bytes)
    $first = [long]$o.Position
    foreach ($f in $Files) {
        if ($f -ne [IO.Path]::GetFileName($f)) { throw "a file name only, not a path: $f" }
        $name = [Text.Encoding]::UTF8.GetBytes($f)
        $w.Write([int]$name.Length)
        $w.Write($name)
        $src = [IO.File]::OpenRead((Join-Path $Dir $f))
        try { $w.Write([long]$src.Length); $w.Flush(); $src.CopyTo($o) } finally { $src.Dispose() }
    }
    $w.Write($first)
    $w.Write([Text.Encoding]::ASCII.GetBytes('AXSETUP1'))
    $w.Flush()
} finally { $o.Dispose() }
Remove-Item -LiteralPath $stub
