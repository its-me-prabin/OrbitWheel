<#
.SYNOPSIS
  Draws the Orbit Wheel icon (ring, hub, orbiting dot) and writes a multi-size .ico with PNG frames.
#>
param([string]$Out = (Join-Path $PSScriptRoot '..\src\OrbitWheel.App\Assets\OrbitWheel.ico'))
Add-Type -AssemblyName System.Drawing
$sizes = 16, 24, 32, 48, 64, 128, 256
$frames = foreach ($s in $sizes) {
    $bmp = New-Object System.Drawing.Bitmap $s, $s
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = 'AntiAlias'
    $g.Clear([System.Drawing.Color]::Transparent)
    $k = $s / 32.0
    $blue = [System.Drawing.Color]::FromArgb(0, 103, 192)
    $pen = New-Object System.Drawing.Pen $blue, ([single](3.2 * $k))
    $g.DrawEllipse($pen, [single](5 * $k), [single](5 * $k), [single](22 * $k), [single](22 * $k))
    $g.FillEllipse((New-Object System.Drawing.SolidBrush $blue), [single](12.5 * $k), [single](12.5 * $k), [single](7 * $k), [single](7 * $k))
    $g.FillEllipse((New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(255, 185, 0))), [single](20.5 * $k), [single](2.5 * $k), [single](8 * $k), [single](8 * $k))
    $g.Dispose()
    $ms = New-Object System.IO.MemoryStream
    $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    $bmp.Dispose()
    , @($s, $ms.ToArray())
}
New-Item -ItemType Directory -Force (Split-Path $Out) | Out-Null
$fs = [System.IO.File]::Create($Out)
$w = New-Object System.IO.BinaryWriter $fs
$w.Write([uint16]0); $w.Write([uint16]1); $w.Write([uint16]$frames.Count)
$offset = 6 + 16 * $frames.Count
foreach ($f in $frames) {
    $dim = if ($f[0] -ge 256) { 0 } else { $f[0] }
    $w.Write([byte]$dim); $w.Write([byte]$dim); $w.Write([byte]0); $w.Write([byte]0)
    $w.Write([uint16]1); $w.Write([uint16]32); $w.Write([uint32]$f[1].Length); $w.Write([uint32]$offset)
    $offset += $f[1].Length
}
foreach ($f in $frames) { $w.Write($f[1]) }
$w.Close()
"Wrote $Out"
