<#
.SYNOPSIS
Runs one Axicultus.Mcp server on a rehearsal copy (New-RehearsalCopy.ps1), or with -RealData on the real working folder,
and lets an agent call its tools from the command line, one call per run, without any Claude configuration.

.DESCRIPTION
Start launches a hidden broker (this script, -Command Broker) that starts the server with --data-root <copy>\data,
does the MCP handshake and then serves one tool call at a time over a named pipe, so the server lives for the whole
session (after a PowerPoint edit the server lets PowerPoint end in the background; a server that exits at once cuts that short).
Call sends one tool call and prints the answer's text; pictures in the answer are saved under <copy>\driver\pictures
and their paths printed. Every call and answer goes to <copy>\driver\transcript.jsonl (pictures as their file paths).
Stop asks the broker to close the server's input and waits for both to end (up to 150 s, the server waits for its
PowerPoint first); only if they are still there does it end them, by the process ids Start recorded.

-RealData (give it to Start, Call, Status and Stop alike): the server is started with no --data-root, so it works on
the folder Axicultuss saved, the REAL data; -Name is then a session name and the driver's files (transcript, pictures,
state, logs) go to %LOCALAPPDATA%\AxicultusMcpService\<Name>\driver, never into the data folder. A session started with
-RealData is reachable only with it, a rehearsal session only without it. Start with -RealData needs -Exe, the exact
Axicultus.Mcp.exe to run on the real data; only a rehearsal takes the newest one built under Axicultus.Mcp\bin.

.EXAMPLE
pwsh -File McpRehearsal.ps1 -Command Start -Name 1213 [-Exe <path of Axicultus.Mcp.exe>]
pwsh -File McpRehearsal.ps1 -Command Call -Name 1213 -Tool service_list_get -ArgumentsFile C:\work\args.json
pwsh -File McpRehearsal.ps1 -Command Call -Name 1213 -Tool service_list_get -Arguments '{"name":"01.주일예배"}'
pwsh -File McpRehearsal.ps1 -Command Status -Name 1213
pwsh -File McpRehearsal.ps1 -Command Stop -Name 1213
pwsh -File McpRehearsal.ps1 -Command Start -Name 1220-real -RealData -Exe <path of Axicultus.Mcp.exe>   (then Call, Status, Stop with -RealData too)
#>
param(
    [Parameter(Mandatory)][ValidateSet('Start', 'Call', 'Status', 'Stop', 'Broker')][string]$Command,
    [Parameter(Mandatory)][string]$Name,
    [switch]$RealData,
    [string]$Exe,
    [string]$Tool,
    [string]$Arguments,
    [string]$ArgumentsFile,
    [int]$TimeoutMinutes = 20
)
$ErrorActionPreference = 'Stop'
if ($Name -notmatch '^[\w.-]+$') { throw "Give -Name as a plain folder name (the rehearsal copy's, or with -RealData the session's), not '$Name'." }
if ($RealData) {
    # REAL DATA: no --data-root, the server works on the folder Axicultuss saved. Only the driver's own files are kept
    # here, outside the data folder and outside the rehearsal copies; no manifest is asked for.
    $Root = Join-Path $env:LOCALAPPDATA "AxicultusMcpService\$Name"
    $Data = $null
    $PipePrefix = 'AxicultusMcpService'
} else {
    # REHEARSAL: the server is given --data-root <copy>\data, and only a rehearsal copy (with its manifest.json) is taken.
    $Root = Join-Path $env:LOCALAPPDATA "AxicultusMcpRehearsal\$Name"
    $Data = Join-Path $Root 'data'
    $PipePrefix = 'AxicultusMcpRehearsal'
    if (-not (Test-Path -LiteralPath (Join-Path $Root 'manifest.json'))) { throw "$Root is not a rehearsal copy (no manifest.json); make it with New-RehearsalCopy.ps1." }
}
$Driver = Join-Path $Root 'driver'
$StateFile = Join-Path $Driver 'state.json'
$Utf8 = [Text.UTF8Encoding]::new($false)

function Get-State { if (Test-Path -LiteralPath $StateFile) { Get-Content -Raw -Encoding utf8 -LiteralPath $StateFile | ConvertFrom-Json } }
# A process recorded in the state, only if it is still the same process (same id and start time).
function Get-Recorded($Id, $Started) {
    if (-not $Id) { return $null }
    $p = Get-Process -Id $Id -ErrorAction SilentlyContinue
    if ($p -and $p.StartTime.ToUniversalTime().Ticks -eq [long]$Started) { $p } else { $null }
}
function Send-Request([string]$Line, [int]$Minutes) {
    $state = Get-State
    if (-not $state -or -not (Get-Recorded $state.brokerId $state.brokerStarted)) { throw "No server is running for $Name $(if ($RealData) { 'with -RealData' } else { 'as a rehearsal (without -RealData)' }); run -Command Start." }
    $pipe = [IO.Pipes.NamedPipeClientStream]::new('.', $state.pipe, [IO.Pipes.PipeDirection]::InOut)
    try {
        $pipe.Connect(30000)
        $writer = [IO.StreamWriter]::new($pipe, $Utf8, 65536, $true); $writer.AutoFlush = $true
        $reader = [IO.StreamReader]::new($pipe, $Utf8, $false, 65536, $true)
        $writer.WriteLine($Line)
        $task = $reader.ReadLineAsync()
        if (-not $task.Wait([TimeSpan]::FromMinutes($Minutes))) { throw "No answer within $Minutes minutes." }
        $task.Result
    } finally { $pipe.Dispose() }
}

switch ($Command) {
    'Start' {
        if ($RealData -and -not $Exe) { throw 'With -RealData give -Exe: the exact Axicultus.Mcp.exe to run on the real data.' }
        $state = Get-State
        if ($state -and (Get-Recorded $state.brokerId $state.brokerStarted)) { throw "A server is already running for $Name (broker $($state.brokerId))." }
        if (-not $Exe) {
            $repo = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
            $Exe = Get-ChildItem -LiteralPath (Join-Path $repo 'Axicultus.Mcp\bin') -Recurse -Filter 'Axicultus.Mcp.exe' -ErrorAction SilentlyContinue |
                Sort-Object LastWriteTime | Select-Object -Last 1 -ExpandProperty FullName
            if (-not $Exe) { throw "No built Axicultus.Mcp.exe under $repo\Axicultus.Mcp\bin; build it or give -Exe." }
        }
        New-Item -ItemType Directory -Force -Path $Driver | Out-Null
        Remove-Item -LiteralPath $StateFile -ErrorAction SilentlyContinue
        $stderrLog = Join-Path $Driver 'server-stderr.log'
        $stderrFrom = if (Test-Path -LiteralPath $stderrLog) { (Get-Item -LiteralPath $stderrLog).Length } else { 0 }
        $pwsh = (Get-Process -Id $PID).Path
        $brokerArguments = @('-NoProfile', '-NonInteractive', '-File', "`"$PSCommandPath`"", '-Command', 'Broker', '-Name', $Name, '-Exe', "`"$Exe`"")
        if ($RealData) { $brokerArguments += '-RealData' }
        $broker = Start-Process -FilePath $pwsh -WindowStyle Hidden -PassThru -ArgumentList $brokerArguments
        for ($i = 0; $i -lt 60 -and -not ((Get-State).ready); $i++) {
            if ($broker.HasExited) { throw "The broker ended at once; see $Driver\broker.log." }
            Start-Sleep -Milliseconds 500
        }
        $state = Get-State
        if (-not $state.ready) { throw "The server did not become ready in 30 s; see $Driver\broker.log and server-stderr.log." }
        if ($RealData) {
            # The folder as the server reports it on its error output at start ("Axicultus.Mcp: working folder <folder>").
            $reported = $null
            if (Test-Path -LiteralPath $stderrLog) {
                $stream = [IO.FileStream]::new($stderrLog, [IO.FileMode]::Open, [IO.FileAccess]::Read, [IO.FileShare]::ReadWrite)
                try { $null = $stream.Seek($stderrFrom, [IO.SeekOrigin]::Begin); $text = [IO.StreamReader]::new($stream, $Utf8).ReadToEnd() } finally { $stream.Dispose() }
                $reported = ([regex]::Matches($text, 'Axicultus\.Mcp: working folder (.+?)\r?\n') | Select-Object -Last 1).Groups[1].Value
            }
            "This session works on the REAL data (no --data-root). Data folder: $(if ($reported) { $reported } else { '(not reported)' })"
            "Started: broker $($state.brokerId), server $($state.serverId), $Exe"
        } else {
            "Started: broker $($state.brokerId), server $($state.serverId), $Exe --data-root $Data"
        }
        "Transcript: $Driver\transcript.jsonl"
    }
    'Status' {
        $state = Get-State
        $broker = if ($state) { Get-Recorded $state.brokerId $state.brokerStarted }
        $server = if ($state) { Get-Recorded $state.serverId $state.serverStarted }
        if ($broker -and $server) { "running: broker $($state.brokerId), server $($state.serverId), $($state.calls) calls so far" }
        elseif ($broker -or $server) { "half running: broker $(if ($broker) { $state.brokerId } else { 'gone' }), server $(if ($server) { $state.serverId } else { 'gone' }); run -Command Stop" }
        else { 'not running' }
    }
    'Call' {
        if (-not $Tool) { throw 'Give -Tool.' }
        $json = if ($ArgumentsFile) { [IO.File]::ReadAllText($ArgumentsFile, $Utf8) } elseif ($Arguments) { $Arguments } else { '{}' }
        $parsed = $json | ConvertFrom-Json -AsHashtable   # fails here on JSON that is not an object
        if ($parsed -isnot [Collections.IDictionary]) { throw 'The arguments must be a JSON object.' }
        $request = [ordered]@{ tool = $Tool; arguments = $parsed } | ConvertTo-Json -Depth 50 -Compress
        $answer = Send-Request $request $TimeoutMinutes | ConvertFrom-Json -Depth 100
        if ($answer.driverError) { "DRIVER ERROR: $($answer.driverError)"; exit 2 }
        if ($answer.isError) { "TOOL ERROR (call $($answer.call)):" }
        foreach ($c in $answer.content) {
            if ($c.type -eq 'text') { $c.text } elseif ($c.picture) { "picture: $($c.picture)" } else { "[$($c.type) content]" }
        }
        if ($answer.isError) { exit 1 }
    }
    'Stop' {
        $state = Get-State
        if (-not $state) { 'not running'; return }
        $broker = Get-Recorded $state.brokerId $state.brokerStarted
        if ($broker) { try { Send-Request '{"stop":true}' 3 | Out-Null } catch { "The broker did not answer the stop: $_" } }
        $deadline = (Get-Date).AddSeconds(150)
        while ((Get-Date) -lt $deadline -and ((Get-Recorded $state.brokerId $state.brokerStarted) -or (Get-Recorded $state.serverId $state.serverStarted))) { Start-Sleep -Seconds 1 }
        foreach ($p in @((Get-Recorded $state.serverId $state.serverStarted), (Get-Recorded $state.brokerId $state.brokerStarted))) {
            if ($p) { "Ending $($p.ProcessName) $($p.Id), which did not end by itself."; Stop-Process -Id $p.Id -Force }
        }
        Remove-Item -LiteralPath $StateFile -ErrorAction SilentlyContinue
        "stopped"
    }
    'Broker' {
        $log = Join-Path $Driver 'broker.log'
        function Write-Log([string]$Text) { [IO.File]::AppendAllText($log, "$(Get-Date -Format o) $Text`r`n", $Utf8) }
        $pictures = Join-Path $Driver 'pictures'
        New-Item -ItemType Directory -Force -Path $pictures | Out-Null
        $transcript = Join-Path $Driver 'transcript.jsonl'
        try {
            $psi = [Diagnostics.ProcessStartInfo]::new($Exe)
            # REHEARSAL: --data-root <copy>\data. REAL DATA: no argument at all, the server takes the folder Axicultuss saved.
            if (-not $RealData) { $psi.ArgumentList.Add('--data-root'); $psi.ArgumentList.Add($Data) }
            $psi.RedirectStandardInput = $true; $psi.RedirectStandardOutput = $true; $psi.RedirectStandardError = $true
            $psi.UseShellExecute = $false; $psi.CreateNoWindow = $true
            $psi.StandardOutputEncoding = $Utf8; $psi.StandardErrorEncoding = $Utf8; $psi.StandardInputEncoding = $Utf8
            $server = [Diagnostics.Process]::Start($psi)
            $errorFile = [IO.FileStream]::new((Join-Path $Driver 'server-stderr.log'), [IO.FileMode]::Append, [IO.FileAccess]::Write, [IO.FileShare]::ReadWrite, 1)
            $null = $server.StandardError.BaseStream.CopyToAsync($errorFile)
            $self = Get-Process -Id $PID
            $state = [ordered]@{ pipe = "$PipePrefix-$Name-$([guid]::NewGuid().ToString('N').Substring(0, 8))"; realData = [bool]$RealData
                brokerId = $PID; brokerStarted = $self.StartTime.ToUniversalTime().Ticks
                serverId = $server.Id; serverStarted = $server.StartTime.ToUniversalTime().Ticks; exe = $Exe; ready = $false; calls = 0 }
            $script:nextId = 1
            function Invoke-Server([string]$Method, $Params, [switch]$Notify) {
                $message = [ordered]@{ jsonrpc = '2.0'; method = $Method }
                if ($null -ne $Params) { $message.params = $Params }
                if (-not $Notify) { $message.id = $script:nextId++ }
                $server.StandardInput.WriteLine(($message | ConvertTo-Json -Depth 50 -Compress)); $server.StandardInput.Flush()
                if ($Notify) { return }
                while ($true) {
                    $line = $server.StandardOutput.ReadLine()
                    if ($null -eq $line) { throw 'The server closed its output.' }
                    $reply = $line | ConvertFrom-Json -Depth 100
                    if ($reply.id -eq $message.id) { return $reply }
                }
            }
            $null = Invoke-Server 'initialize' ([ordered]@{ protocolVersion = '2025-06-18'; capabilities = @{}; clientInfo = @{ name = 'axicultus-mcp-rehearsal'; version = '1' } })
            Invoke-Server 'notifications/initialized' $null -Notify
            $state.ready = $true
            [IO.File]::WriteAllText($StateFile, ($state | ConvertTo-Json), $Utf8)
            Write-Log "server $($server.Id) ready on $(if ($RealData) { 'the REAL data (no --data-root)' } else { $Data })"
            while ($true) {
                $pipe = [IO.Pipes.NamedPipeServerStream]::new($state.pipe, [IO.Pipes.PipeDirection]::InOut, 1)
                try {
                    $pipe.WaitForConnection()
                    $reader = [IO.StreamReader]::new($pipe, $Utf8, $false, 65536, $true)
                    $writer = [IO.StreamWriter]::new($pipe, $Utf8, 65536, $true); $writer.AutoFlush = $true
                    $request = $reader.ReadLine() | ConvertFrom-Json -AsHashtable -Depth 50
                    if ($request.stop) { $writer.WriteLine('{"stopping":true}'); break }
                    $state.calls++
                    $call = $state.calls
                    $started = Get-Date
                    try {
                        $reply = Invoke-Server 'tools/call' ([ordered]@{ name = $request.tool; arguments = $request.arguments })
                        $content = [Collections.Generic.List[object]]::new()
                        $k = 0
                        foreach ($c in @($reply.result.content) + @($reply.error | Where-Object { $_ } | ForEach-Object { [pscustomobject]@{ type = 'text'; text = "JSON-RPC error $($_.code): $($_.message)" } })) {
                            if ($c.type -eq 'image') {
                                $k++
                                $extension = if ($c.mimeType -eq 'image/jpeg') { 'jpg' } else { 'png' }
                                $file = Join-Path $pictures ('{0:D4}-{1}-{2}.{3}' -f $call, $request.tool, $k, $extension)
                                [IO.File]::WriteAllBytes($file, [Convert]::FromBase64String($c.data))
                                $content.Add([ordered]@{ type = 'image'; picture = $file })
                            } else { $content.Add($c) }
                        }
                        $answer = [ordered]@{ call = $call; isError = [bool]($reply.result.isError -or $reply.error); content = $content }
                    } catch { $answer = [ordered]@{ call = $call; driverError = "$_" } }
                    $entry = [ordered]@{ call = $call; time = $started.ToString('o'); seconds = [math]::Round(((Get-Date) - $started).TotalSeconds, 1)
                        tool = $request.tool; arguments = $request.arguments; answer = $answer }
                    [IO.File]::AppendAllText($transcript, ($entry | ConvertTo-Json -Depth 50 -Compress) + "`n", $Utf8)
                    [IO.File]::WriteAllText($StateFile, ($state | ConvertTo-Json), $Utf8)
                    $writer.WriteLine(($answer | ConvertTo-Json -Depth 50 -Compress))
                } finally { $pipe.Dispose() }
                if ($server.HasExited) { Write-Log "the server ended by itself (exit code $($server.ExitCode))"; break }
            }
        } catch { Write-Log "broker error: $_" }
        finally {
            if ($server -and -not $server.HasExited) {
                $server.StandardInput.Close()   # the server ends when its input closes, after its PowerPoint has ended
                if (-not $server.WaitForExit(140000)) { Write-Log "the server $($server.Id) did not end in 140 s; ending it"; $server.Kill() }
            }
            Write-Log 'broker ended'
        }
    }
}
