<#
.SYNOPSIS
  Downloads the conversion engines from their official sources into tools\ (portable, no admin rights).

.DESCRIPTION
  ImageMagick  portable Q16-HDRI x64    github.com/ImageMagick/ImageMagick releases
  FFmpeg       LGPL static build (D-5)  github.com/BtbN/FFmpeg-Builds releases
  QPDF         msvc64 build             github.com/qpdf/qpdf releases
  Pandoc       windows-x86_64 build     github.com/jgm/pandoc releases
  LibreOffice  administrative extract   download.documentfoundation.org (MSI unpacked, not installed)

  Engines already present are skipped unless -Force is given. Downloads go to a fresh temp
  folder that is deleted afterwards. The SHA-256 of every download is printed for your records.

.EXAMPLE
  .\packaging\Get-Engines.ps1
  .\packaging\Get-Engines.ps1 -Only ffmpeg,qpdf -Force
#>
param(
    [string]$ToolsDir = (Join-Path $PSScriptRoot '..\tools'),
    [string[]]$Only = @('imagemagick', 'ffmpeg', 'qpdf', 'pandoc', 'libreoffice'),
    [string]$LibreOfficeVersion,
    [switch]$Force
)
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
$headers = @{ 'User-Agent' = 'OrbitWheel-engine-setup' }
$ToolsDir = (New-Item -ItemType Directory -Force $ToolsDir).FullName
$work = Join-Path ([IO.Path]::GetTempPath()) ("orbitwheel-engines-" + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory $work | Out-Null

# $tag: a named release instead of the repository's newest one. Retries, because a project can be
# replacing a release at that moment (FFmpeg-Builds recreates its rolling "latest" release daily).
function Get-GitHubAsset([string]$repo, [string]$pattern, [string]$tag, [int]$tries = 3) {
    # In GitHub Actions, the job's token avoids the API's low anonymous rate limit (API calls only).
    $api = $headers.Clone()
    if ($env:GITHUB_TOKEN) { $api['Authorization'] = "Bearer $env:GITHUB_TOKEN" }
    $which = if ($tag) { "tags/$tag" } else { 'latest' }
    for ($i = 1; ; $i++) {
        try {
            $rel = Invoke-RestMethod "https://api.github.com/repos/$repo/releases/$which" -Headers $api
            $asset = $rel.assets | Where-Object name -match $pattern | Select-Object -First 1
            if (-not $asset) { throw "No asset matching '$pattern' in $repo $($rel.tag_name)" }
            return [pscustomobject]@{ Url = $asset.browser_download_url; Name = $asset.name; Version = $rel.tag_name }
        }
        catch {
            if ($i -ge $tries) { throw }
            Write-Host "  $repo ($which): $($_.Exception.Message); retrying in 30 s"
            Start-Sleep -Seconds 30
        }
    }
}

function Save-Download([string]$url, [string]$name) {
    $file = Join-Path $work $name
    Write-Host "  downloading $url"
    Invoke-WebRequest $url -OutFile $file -Headers $headers -UseBasicParsing
    $hash = (Get-FileHash $file -Algorithm SHA256).Hash
    Write-Host "  $name  SHA256 $hash  ($([math]::Round((Get-Item $file).Length / 1MB)) MB)"
    $file
}

function Expand-To([string]$archive, [string]$name) {
    $dest = Join-Path $work "x-$name"
    New-Item -ItemType Directory -Force $dest | Out-Null
    # 7-Zip when present (build servers); otherwise Windows' own bsdtar, which reads .zip and .7z.
    $sevenZip = Get-Command 7z.exe -ErrorAction SilentlyContinue
    if ($sevenZip) { & $sevenZip.Source x $archive "-o$dest" -y | Out-Null }
    else { & "$env:SystemRoot\System32\tar.exe" -xf $archive -C $dest }
    if ($LASTEXITCODE -ne 0) { throw "Extracting $archive failed" }
    $dest
}

function Install-Folder([string]$source, [string]$engine) {
    $target = Join-Path $ToolsDir $engine
    if (Test-Path $target) { Remove-Item $target -Recurse -Force }
    Move-Item $source $target
    Write-Host "  installed to $target"
}

function Test-Present([string]$engine, [string]$relativeExe) {
    if (-not $Force -and (Test-Path (Join-Path $ToolsDir "$engine\$relativeExe"))) {
        Write-Host "$engine already present, skipping (use -Force to replace)"
        return $true
    }
    $false
}

try {
    if ('imagemagick' -in $Only -and -not (Test-Present 'imagemagick' 'magick.exe')) {
        Write-Host 'ImageMagick'
        $a = Get-GitHubAsset 'ImageMagick/ImageMagick' 'portable-Q16-HDRI-x64\.(7z|zip)$'
        $x = Expand-To (Save-Download $a.Url $a.Name) 'imagemagick'
        $exe = Get-ChildItem $x -Recurse -Filter magick.exe | Select-Object -First 1
        Install-Folder $exe.DirectoryName 'imagemagick'
    }

    if ('ffmpeg' -in $Only -and -not (Test-Present 'ffmpeg' 'bin\ffmpeg.exe')) {
        Write-Host 'FFmpeg (LGPL)'
        # The rolling "latest" release keeps stable file names; the newest release is a dated autobuild.
        try { $a = Get-GitHubAsset 'BtbN/FFmpeg-Builds' 'ffmpeg-master-latest-win64-lgpl\.zip$' 'latest' }
        catch {
            # The same master build, from the newest dated release.
            Write-Host "  rolling release unavailable ($($_.Exception.Message)); using the newest dated build"
            $a = Get-GitHubAsset 'BtbN/FFmpeg-Builds' '^ffmpeg-N-\d+-g[0-9a-f]+-win64-lgpl\.zip$'
        }
        $x = Expand-To (Save-Download $a.Url $a.Name) 'ffmpeg'
        $exe = Get-ChildItem $x -Recurse -Filter ffmpeg.exe | Select-Object -First 1
        Install-Folder $exe.Directory.Parent.FullName 'ffmpeg'
    }

    if ('qpdf' -in $Only -and -not (Test-Present 'qpdf' 'bin\qpdf.exe')) {
        Write-Host 'QPDF'
        $a = Get-GitHubAsset 'qpdf/qpdf' 'msvc64\.zip$'
        $x = Expand-To (Save-Download $a.Url $a.Name) 'qpdf'
        $exe = Get-ChildItem $x -Recurse -Filter qpdf.exe | Select-Object -First 1
        Install-Folder $exe.Directory.Parent.FullName 'qpdf'
    }

    if ('pandoc' -in $Only -and -not (Test-Present 'pandoc' 'pandoc.exe')) {
        Write-Host 'Pandoc'
        $a = Get-GitHubAsset 'jgm/pandoc' 'windows-x86_64\.zip$'
        $x = Expand-To (Save-Download $a.Url $a.Name) 'pandoc'
        $exe = Get-ChildItem $x -Recurse -Filter pandoc.exe | Select-Object -First 1
        Install-Folder $exe.DirectoryName 'pandoc'
    }

    if ('libreoffice' -in $Only -and -not (Test-Present 'libreoffice' 'program\soffice.com')) {
        Write-Host 'LibreOffice'
        if (-not $LibreOfficeVersion) {
            $list = (Invoke-WebRequest 'https://download.documentfoundation.org/libreoffice/stable/' -UseBasicParsing -Headers $headers).Content
            $LibreOfficeVersion = [regex]::Matches($list, 'href="(\d+\.\d+\.\d+)/"') |
                ForEach-Object { [version]$_.Groups[1].Value } | Sort-Object | Select-Object -Last 1
        }
        $name = "LibreOffice_${LibreOfficeVersion}_Win_x86-64.msi"
        $msi = Save-Download "https://download.documentfoundation.org/libreoffice/stable/$LibreOfficeVersion/win/x86_64/$name" $name
        # Administrative extraction unpacks the files without installing anything or touching the registry.
        $x = Join-Path $work 'x-libreoffice'
        $p = Start-Process msiexec.exe -ArgumentList @('/a', "`"$msi`"", '/qn', "TARGETDIR=`"$x`"") -Wait -PassThru
        if ($p.ExitCode -ne 0) { throw "msiexec /a exited with $($p.ExitCode)" }
        $exe = Get-ChildItem $x -Recurse -Filter soffice.com | Select-Object -First 1
        Install-Folder $exe.Directory.Parent.FullName 'libreoffice'
    }
}
finally {
    Remove-Item $work -Recurse -Force -ErrorAction SilentlyContinue
}

Write-Host ''
Write-Host "Engines in ${ToolsDir}:"
foreach ($rel in 'imagemagick\magick.exe', 'ffmpeg\bin\ffmpeg.exe', 'qpdf\bin\qpdf.exe', 'pandoc\pandoc.exe', 'libreoffice\program\soffice.com') {
    Write-Host ("  {0,-36} {1}" -f $rel, $(if (Test-Path (Join-Path $ToolsDir $rel)) { 'ok' } else { 'missing' }))
}
