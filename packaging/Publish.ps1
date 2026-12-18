<#
.SYNOPSIS
  Builds a self-contained Orbit Wheel release (no .NET install needed on the target PC),
  copies bundled engines from tools\, and writes the engine hash manifest.
.EXAMPLE
  .\packaging\Publish.ps1                                   # x64 to artifacts\OrbitWheel-win-x64
  .\packaging\Publish.ps1 -Version 1.2.0 -Exclude libreoffice -Zip artifacts\OrbitWheel.zip
#>
param(
    [string]$Runtime = 'win-x64',
    [string]$Configuration = 'Release',
    [string]$Out = (Join-Path $PSScriptRoot "..\artifacts\OrbitWheel-$Runtime"),
    # Version stamped into the exe (shown in Settings > About).
    [string]$Version,
    # Engine folders to leave out, e.g. libreoffice (the app then uses an installed LibreOffice).
    [string[]]$Exclude = @(),
    # Also write a zip of the release, with everything inside an OrbitWheel folder.
    [string]$Zip
)
$ErrorActionPreference = 'Stop'
$root = Resolve-Path (Join-Path $PSScriptRoot '..')

if (Test-Path $Out) { Remove-Item $Out -Recurse -Force }
[string[]]$versionArgs = if ($Version) { "-p:Version=$Version" } else { @() }
dotnet publish (Join-Path $root 'src\OrbitWheel.App\OrbitWheel.App.csproj') `
    -c $Configuration -r $Runtime --self-contained true `
    -p:PublishReadyToRun=true -p:DebugType=none @versionArgs -o $Out
if ($LASTEXITCODE -ne 0) { throw 'dotnet publish failed' }
$Out = (Resolve-Path $Out).Path

# Bundled engines: every folder under tools\ except the policy (publish already copies it),
# the test samples, and anything excluded.
$tools = Join-Path $root 'tools'
$skip = @('policy', 'samples') + $Exclude
Get-ChildItem $tools -Directory | Where-Object Name -notin $skip | ForEach-Object {
    Copy-Item $_.FullName (Join-Path $Out "tools\$($_.Name)") -Recurse -Force
}
& (Join-Path $PSScriptRoot 'New-EngineManifest.ps1') -ToolsDir (Join-Path $Out 'tools')

Copy-Item (Join-Path $root 'licenses') (Join-Path $Out 'licenses') -Recurse -Force
Copy-Item (Join-Path $root 'LICENSE') (Join-Path $Out 'LICENSE.txt') -Force
Get-ChildItem $Out -Recurse -File | Where-Object Extension -in '.exe', '.dll' |
    Get-FileHash -Algorithm SHA256 |
    ForEach-Object { "$($_.Hash)  $($_.Path.Substring($Out.Length + 1))" } |
    Set-Content -Encoding UTF8 (Join-Path $Out 'SHA256SUMS.txt')

"Published to $Out"

if ($Zip) {
    # Relative to PowerShell's current folder (not the process's, which [IO.Path] would use).
    $Zip = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Zip)
    if (Test-Path $Zip) { Remove-Item $Zip -Force }
    $stage = Join-Path ([IO.Path]::GetTempPath()) ("orbitwheel-zip-" + [guid]::NewGuid().ToString('N'))
    New-Item -ItemType Directory $stage | Out-Null
    try {
        # A junction gives the zip a top-level OrbitWheel folder without copying gigabytes.
        New-Item -ItemType Junction -Path (Join-Path $stage 'OrbitWheel') -Target $Out | Out-Null
        Push-Location $stage
        # tar.exe (bsdtar, in Windows) writes zip64, so archives over 4 GB and big engines are fine.
        & "$env:SystemRoot\System32\tar.exe" -a -c -f $Zip OrbitWheel
        if ($LASTEXITCODE -ne 0) { throw 'Creating the zip failed' }
        Pop-Location
    }
    finally {
        cmd /c rmdir (Join-Path $stage 'OrbitWheel') 2>$null
        Remove-Item $stage -Recurse -Force -ErrorAction SilentlyContinue
    }
    "Zipped to $Zip ($([math]::Round((Get-Item $Zip).Length / 1MB)) MB)"
}

