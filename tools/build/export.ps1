# Reproducible release export of the Godot client on Windows (macOS/Linux hosts: export.sh).
#
# Usage: pwsh tools/build/export.ps1 [-Platforms windows,macos,linux] [-Version <v>]
#                                    [-InstallTemplates] [-Check] [-RequireSteam]
#   -Version           version in artifact names (default: config/version from client/project.godot
#                      + "-dev.<git short sha>")
#   -InstallTemplates  download + install the pinned export templates (~1.2 GB) if missing
#   -Check             only validate: Godot found, presets present, templates present (no export)
#   -RequireSteam      fail if the Steam native library is missing from an export (default: warn)
# Env: GODOT = path to the Godot .NET editor console binary (Godot_v4.8-stable_mono_win64_console.exe);
#      default: `godot` in PATH. Output: build/export/<platform>/ and build/dist/.
# Note: archives built on Windows do not carry the Unix executable bit for Linux; prefer export.sh
# (or the build workflow) for Linux/macOS release archives.
[CmdletBinding()]
param(
    [ValidateSet('windows', 'macos', 'linux')][string[]]$Platforms = @('windows', 'macos', 'linux'),
    [string]$Version = '',
    [switch]$InstallTemplates,
    [switch]$Check,
    [switch]$RequireSteam
)
$ErrorActionPreference = 'Stop'
$Root = (Resolve-Path (Join-Path $PSScriptRoot '../..')).Path

function Log([string]$m) { Write-Host "[export] $m" }
function Die([string]$m) { Write-Host "[export] ERROR: $m" -ForegroundColor Red; exit 1 }

# --- Pinned versions ------------------------------------------------------------------------------
$V = @{}
foreach ($line in Get-Content (Join-Path $Root 'tools/versions.env')) {
    if ($line -match '^\s*([A-Z_]+)=(.*)$') { $V[$Matches[1]] = $Matches[2].Trim() }
}

# --- Godot binary ---------------------------------------------------------------------------------
$Godot = $env:GODOT
if (-not $Godot) {
    $cmd = Get-Command godot -ErrorAction SilentlyContinue
    if ($cmd) { $Godot = $cmd.Source } else { Die "Godot .NET editor not found. Set `$env:GODOT (version $($V.GODOT_VERSION)-$($V.GODOT_STATUS) mono, *_console.exe)." }
}
$reported = (& $Godot --version 2>$null | Select-Object -Last 1)
if (-not "$reported".StartsWith("$($V.GODOT_VERSION).$($V.GODOT_STATUS).mono.")) {
    Die "Godot at $Godot reports '$reported', expected $($V.GODOT_VERSION).$($V.GODOT_STATUS).mono.*"
}
Log "Godot: $Godot ($reported)"

# --- Version --------------------------------------------------------------------------------------
if (-not $Version) {
    $base = (Select-String -Path (Join-Path $Root 'client/project.godot') -Pattern '^config/version="(.*)"').Matches.Groups[1].Value
    $sha = (git -C $Root rev-parse --short HEAD 2>$null); if (-not $sha) { $sha = 'nogit' }
    if (-not $base) { $base = '0.0.0' }
    $Version = "$base-dev.$sha"
}
Log "Version: $Version"

# --- Export templates -----------------------------------------------------------------------------
$TemplatesRoot = Join-Path $env:APPDATA 'Godot/export_templates'
$TemplatesDir = Join-Path $TemplatesRoot $V.GODOT_TEMPLATES_DIR_NAME
if (-not (Test-Path (Join-Path $TemplatesDir 'version.txt'))) {
    if ($InstallTemplates) {
        $tmp = Join-Path ([IO.Path]::GetTempPath()) ("godot-tpl-" + [guid]::NewGuid())
        New-Item -ItemType Directory -Force $tmp | Out-Null
        Log "Downloading $($V.GODOT_TEMPLATES_FILE) (~1.2 GB) ..."
        $ProgressPreference = 'SilentlyContinue'
        Invoke-WebRequest -Uri "$($V.GODOT_RELEASE_URL)/$($V.GODOT_TEMPLATES_FILE)" -OutFile (Join-Path $tmp 'templates.zip')
        Expand-Archive -Path (Join-Path $tmp 'templates.zip') -DestinationPath (Join-Path $tmp 'x')
        New-Item -ItemType Directory -Force $TemplatesRoot | Out-Null
        if (Test-Path $TemplatesDir) { Remove-Item -Recurse -Force $TemplatesDir }
        Move-Item (Join-Path $tmp 'x/templates') $TemplatesDir
        Remove-Item -Recurse -Force $tmp
    } elseif (-not $Check) {
        Die "export templates missing at $TemplatesDir (run with -InstallTemplates)"
    }
}
if (Test-Path (Join-Path $TemplatesDir 'version.txt')) { Log "Templates: $TemplatesDir" } else { Log "Templates: MISSING at $TemplatesDir" }

$Presets = @{
    windows = @{ Name = 'Windows x86_64'; Out = 'build/export/windows-x86_64/IslandEconomyRTS.exe'; Lib = 'steam_api64.dll'; Archive = 'windows-x86_64.zip' }
    macos   = @{ Name = 'macOS universal'; Out = 'build/export/macos-universal/IslandEconomyRTS.zip'; Lib = 'libsteam_api.dylib'; Archive = 'macos-universal.zip' }
    linux   = @{ Name = 'Linux x86_64'; Out = 'build/export/linux-x86_64/IslandEconomyRTS.x86_64'; Lib = 'libsteam_api.so'; Archive = 'linux-x86_64.tar.gz' }
}
$presetFile = Get-Content -Raw (Join-Path $Root 'client/export_presets.cfg')
foreach ($p in $Platforms) {
    if ($presetFile -notmatch ('(?m)^name="' + [regex]::Escape($Presets[$p].Name) + '"\r?$')) { Die "preset '$($Presets[$p].Name)' missing in client/export_presets.cfg" }
}

$Client = Join-Path $Root 'client'
Log 'Importing project and building C# ...'
& $Godot --headless --path $Client --import *> $null
$buildOut = & $Godot --headless --editor --path $Client --build-solutions --quit 2>&1
if ($LASTEXITCODE -ne 0) {
    $buildOut | Select-String -Pattern 'error' | Select-Object -First 20 | ForEach-Object { Write-Host $_ }
    Die 'Godot C# build failed (run: dotnet build client/IslandEconomyRTS.Client.csproj)'
}

if ($Check) { Log 'Check finished (no export).'; exit 0 }

# --- Export + package -----------------------------------------------------------------------------
$Dist = Join-Path $Root 'build/dist'
New-Item -ItemType Directory -Force $Dist | Out-Null
$Licenses = @((Join-Path $Root 'tools/build/THIRD_PARTY_NOTICES.md'), (Join-Path $Root 'src/IslandEconomyRTS.Steam/native/LICENSE-Steamworks.NET.txt'))

foreach ($p in $Platforms) {
    $cfg = $Presets[$p]
    $out = Join-Path $Root $cfg.Out
    $outDir = Split-Path $out -Parent
    if (Test-Path $outDir) { Remove-Item -Recurse -Force $outDir }
    New-Item -ItemType Directory -Force $outDir | Out-Null
    Log "Exporting '$($cfg.Name)' -> $out"
    & $Godot --headless --path $Client --export-release $cfg.Name $out
    if ($LASTEXITCODE -ne 0 -or -not (Test-Path $out)) { Die "export of '$($cfg.Name)' failed" }

    $licDir = Join-Path $outDir 'licenses'
    New-Item -ItemType Directory -Force $licDir | Out-Null
    Copy-Item $Licenses $licDir
    $test = if ($p -eq 'windows') { 'performance-test.cmd' } else { 'performance-test.sh' }
    Copy-Item (Join-Path $PSScriptRoot $test) $outDir

    if ($p -eq 'macos') {
        Add-Type -AssemblyName System.IO.Compression.FileSystem
        $zip = [IO.Compression.ZipFile]::OpenRead($out)
        if (-not ($zip.Entries | Where-Object Name -eq 'IslandEconomyRTS.Client.dll')) { Die "missing client assembly" }
        $hasLib = @($zip.Entries | Where-Object { $_.Name -eq $cfg.Lib }).Count -gt 0
        $zip.Dispose()
    } else {
        if (-not (Get-ChildItem -Recurse -File $outDir -Filter 'IslandEconomyRTS.Client.dll')) { Die "missing client assembly" }
        $flavor = if ($p -eq 'windows') { 'win-x64' } else { 'osx-linux-x64' }
        $expected = Get-FileHash (Join-Path $Root "src/IslandEconomyRTS.Steam/native/managed/$flavor/Steamworks.NET.dll")
        $actual = Get-ChildItem -Recurse -File $outDir -Filter 'Steamworks.NET.dll' | Get-FileHash
        if ($actual.Hash -ne $expected.Hash) { Die "wrong Steamworks.NET binding" }
        $hasLib = @(Get-ChildItem -Recurse -File $outDir -Filter $cfg.Lib).Count -gt 0
    }
    if ($hasLib) { Log "${p}: Steam native library $($cfg.Lib) included" }
    elseif ($RequireSteam) { Die "${p}: $($cfg.Lib) missing from export" }
    else { Log "WARNING ${p}: $($cfg.Lib) not in export" }

    $archive = Join-Path $Dist "IslandEconomyRTS-$Version-$($cfg.Archive)"
    if (Test-Path $archive) { Remove-Item -Force $archive }
    switch ($p) {
        'windows' { Compress-Archive -Path (Join-Path $outDir '*') -DestinationPath $archive }
        'macos' {
            Copy-Item $out $archive
            Add-Type -AssemblyName System.IO.Compression
            $z = [IO.Compression.ZipFile]::Open($archive, 'Update')
            foreach ($l in $Licenses) { [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($z, $l, "licenses/" + (Split-Path $l -Leaf)) }
            [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($z, (Join-Path $PSScriptRoot $test), $test)
            $z.Dispose()
        }
        'linux' { tar -czf $archive -C (Split-Path $outDir -Parent) (Split-Path $outDir -Leaf) }
    }
    Log "Packaged $archive"
}
Log "Done. Archives in $Dist"
