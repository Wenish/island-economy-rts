# Build the client and launch the game from source on Windows (no Steam).
#
# Usage (from the repository root):
#   .\tools\dev.ps1            build the client and start the game
#   .\tools\dev.ps1 -Editor    build the client and open the Godot editor
#   .\tools\dev.ps1 -Setup     force the Godot download and asset import again
#   .\tools\dev.ps1 -GameArgs '--scenario','chains'   pass extra game arguments
#
# Godot lookup: $env:GODOT, else tools/godot/Godot_v4.8-stable_mono_win64/*_console.exe.
# If neither exists, the pinned Godot .NET editor is downloaded to tools/godot/ (gitignored).
# Requires the .NET SDK from global.json (winget install Microsoft.DotNet.SDK.10).
param(
    [switch]$Editor,
    [switch]$Setup,
    [string[]]$GameArgs = @()
)
$ErrorActionPreference = 'Stop'
$Root = Split-Path -Parent $PSScriptRoot
Set-Location $Root

$GodotVersion = '4.8-stable'
$GodotName = "Godot_v${GodotVersion}_mono_win64"
$LocalDir = Join-Path $Root "tools/godot/$GodotName"
$LocalExe = Join-Path $LocalDir "${GodotName}_console.exe"

function Log([string]$Message) { Write-Host "[dev] $Message" -ForegroundColor Cyan }

$Godot = $env:GODOT
if (-not $Godot) { $Godot = $LocalExe }
$freshInstall = $false
if (-not (Test-Path $Godot)) {
    if ($env:GODOT) { throw "`$env:GODOT points to '$env:GODOT', which does not exist." }
    Log "Downloading Godot $GodotVersion .NET editor to tools/godot ..."
    $zip = Join-Path ([IO.Path]::GetTempPath()) "$GodotName.zip"
    $ProgressPreference = 'SilentlyContinue'
    Invoke-WebRequest "https://github.com/godotengine/godot/releases/download/$GodotVersion/$GodotName.zip" -OutFile $zip
    Expand-Archive $zip -DestinationPath (Join-Path $Root 'tools/godot') -Force
    Remove-Item $zip
    $freshInstall = $true
}

Log 'Building client ...'
dotnet build client/IslandEconomyRTS.Client.csproj --nologo -v q
if ($LASTEXITCODE -ne 0) { throw 'Client build failed.' }

if ($Setup -or $freshInstall -or -not (Test-Path (Join-Path $Root 'client/.godot/imported'))) {
    Log 'Importing assets (first run) ...'
    & $Godot --headless --path client --import 2>&1 | Out-Null
}

if ($Editor) {
    Log 'Opening Godot editor ...'
    & $Godot --path client --editor
} else {
    Log 'Starting game (no Steam) ...'
    & $Godot --path client -- --no-steam @GameArgs
}
