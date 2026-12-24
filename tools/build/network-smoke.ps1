# Windows counterpart of network-smoke.sh. Run after the Godot client build. Host and guest must report matching
# authoritative tax changes. -Reconnect: the guest also drops and reclaims its slot (DD-078). -Spectator: a third
# process joins the running match as a spectator (DD-079).
param(
    [int]$Port = 27960,
    [switch]$Reconnect,
    [switch]$Spectator,
    [string]$Godot = $(if ($env:GODOT) { $env:GODOT } else { "tools/godot/Godot_v4.8-stable_mono_win64/Godot_v4.8-stable_mono_win64_console.exe" })
)
$ErrorActionPreference = "Stop"
Set-Location (Join-Path $PSScriptRoot "../..")
$logs = Join-Path ([System.IO.Path]::GetTempPath()) ("netsmoke-" + [guid]::NewGuid())
New-Item -ItemType Directory $logs | Out-Null
$common = @("--headless", "--quit-after", "6000", "--max-fps", "100", "--path", "client", "--", "--no-steam", "--network-smoke")
if ($Reconnect) { $common += "--network-reconnect" }
if ($Spectator) { $common += "--network-spectator" }

function Start-Godot([string]$name, [string[]]$extra) {
    $p = Start-Process -FilePath $Godot -ArgumentList ($common + $extra) -NoNewWindow -PassThru `
        -RedirectStandardOutput (Join-Path $logs $name) -RedirectStandardError (Join-Path $logs "$name.err")
    $null = $p.Handle # keeps the handle so ExitCode is available after exit
    $p
}
function Wait-Log([string]$name, [string]$pattern, $process) {
    for ($i = 0; $i -lt 300; $i++) {
        if ((Test-Path (Join-Path $logs $name)) -and (Select-String -Path (Join-Path $logs $name) -Pattern $pattern -Quiet)) { return $true }
        if ($process.HasExited) { return $false }
        Start-Sleep -Milliseconds 100
    }
    return $false
}

try {
    # The generated map has native villages: buildings from the first tick on, whose looks host and guest compare (DD-120).
    $hostProc = Start-Godot "host" @("--direct-host", "$Port", "--map", "proc_isles_g6_rand_ns_2_5_a_tl")
    if (-not (Wait-Log "host" "hosting on TCP" $hostProc)) { Get-Content (Join-Path $logs "host"); exit 1 }
    $guestProc = Start-Godot "guest" @("--direct-join", "127.0.0.1:$Port")
    $procs = @($hostProc, $guestProc)
    if ($Spectator) {
        if (-not (Wait-Log "host" "Lobby: match started" $hostProc)) { Get-Content (Join-Path $logs "host"); exit 1 }
        $procs += Start-Godot "spectator" @("--direct-join", "127.0.0.1:$Port")
    }
    $procs | ForEach-Object { $_.WaitForExit() }
    $names = @("host", "guest") + $(if ($Spectator) { @("spectator") } else { @() })
    foreach ($n in $names) { Write-Output "===== $n"; Get-Content (Join-Path $logs $n) }
    $ok = (Select-String -Path (Join-Path $logs "host") -Pattern "NETWORK SMOKE PASSED player=1" -Quiet) -and
          (Select-String -Path (Join-Path $logs "guest") -Pattern "NETWORK SMOKE PASSED player=2" -Quiet)
    $looks = Select-String -Path (Join-Path $logs "host") -Pattern "NETWORK LOOKS [1-9].*" | Select-Object -First 1
    if (-not $looks -or -not (Select-String -Path (Join-Path $logs "guest") -SimpleMatch $looks.Matches[0].Value -Quiet)) {
        Write-Output "Host and guest draw different buildings"; $ok = $false
    }
    if ($Reconnect) {
        $ok = $ok -and (Select-String -Path (Join-Path $logs "host") -Pattern "NETWORK RECONNECT PASSED player=1" -Quiet) -and
              (Select-String -Path (Join-Path $logs "guest") -Pattern "NETWORK RECONNECT PASSED player=2" -Quiet)
    }
    if ($Spectator) {
        $ok = $ok -and (Select-String -Path (Join-Path $logs "host") -Pattern "NETWORK SPECTATOR HOSTED" -Quiet) -and
              (Select-String -Path (Join-Path $logs "spectator") -Pattern "NETWORK SPECTATOR PASSED" -Quiet)
    }
    foreach ($p in $procs) { if ($p.ExitCode -ne 0) { $ok = $false } }
    if ($ok) { Write-Output "NETWORK SMOKE SCRIPT PASSED"; exit 0 } else { Write-Output "NETWORK SMOKE SCRIPT FAILED"; exit 1 }
}
finally {
    Remove-Item -Recurse -Force $logs -ErrorAction SilentlyContinue
}
