<#
.SYNOPSIS
  Writes tools\manifest.json with the SHA-256 of every bundled engine executable and library.
  Orbit Wheel checks bundled engines against it before each launch (FR-033); an engine that is
  missing from the manifest or does not match is disabled.
.PARAMETER ToolsDir
  The tools folder to hash (defaults to the repository's tools folder).
#>
param([string]$ToolsDir = (Join-Path $PSScriptRoot '..\tools'))
$ToolsDir = (Resolve-Path $ToolsDir).Path
$files = [ordered]@{}
Get-ChildItem $ToolsDir -Recurse -File -Include *.exe, *.com, *.dll |
    Sort-Object FullName |
    ForEach-Object {
        $rel = $_.FullName.Substring($ToolsDir.Length + 1).Replace('\', '/')
        $files[$rel] = (Get-FileHash $_.FullName -Algorithm SHA256).Hash
    }
$manifest = [ordered]@{ generated = (Get-Date).ToString('s'); files = $files }
$manifest | ConvertTo-Json -Depth 3 | Set-Content -Encoding UTF8 (Join-Path $ToolsDir 'manifest.json')
"Hashed $($files.Count) files into $(Join-Path $ToolsDir 'manifest.json')"
