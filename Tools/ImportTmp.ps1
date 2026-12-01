[CmdletBinding()]
param([string]$UnityPackage)
# AstralOath naming bootstrap
. (& {
    $__nameDirect = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot 'Naming/NonCsRewrite.ps1'))
    if ([IO.File]::Exists($__nameDirect)) { return $__nameDirect }
    $__nameAnchor = [IO.Path]::GetFullPath($PSScriptRoot)
    while ($__nameAnchor) {
        $__nameCandidate = Join-Path $__nameAnchor 'Tools/Naming/NonCsRewrite.ps1'
        if ([IO.File]::Exists($__nameCandidate)) { return $__nameCandidate }
        $__nameParent = [IO.Directory]::GetParent($__nameAnchor)
        $__nameAnchor = if ($__nameParent) { $__nameParent.FullName } else { '' }
    }
    $__nameRepository = Get-Variable -Name Repository -ValueOnly -ErrorAction SilentlyContinue
    if ($__nameRepository -is [string] -and $__nameRepository) {
        $__nameCandidate = Join-Path $__nameRepository 'Tools/Naming/NonCsRewrite.ps1'
        if ([IO.File]::Exists($__nameCandidate)) { return $__nameCandidate }
    }
    throw 'The owning project naming helper is unavailable.'
})

$ErrorActionPreference = 'Stop'
$repo = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
if (-not $UnityPackage) {
    foreach ($base in @($repo, (Join-Path $repo '.artifacts/UnityProject'))) {
        $candidate = Join-Path $base 'Library/PackageCache/com.unity.textmeshpro@3.0.7/Package Resources/TMP Essential Resources.unitypackage'
        if (Test-Path -LiteralPath (Resolve-NamePath -Path $candidate)) { $UnityPackage = $candidate; break }
    }
}
if (-not $UnityPackage -or -not (Test-Path -LiteralPath (Resolve-NamePath -Path $UnityPackage))) { throw 'Resolve the pinned TMP 3.0.7 Unity package first (Tools/Invoke-Unity.ps1 -Mode Compile).' }
$extract = Join-Path $repo '.artifacts/tmp-essential-3.0.7'
New-Item -ItemType Directory -Force (Resolve-NamePath -Path $extract -Write) | Out-Null
& (Resolve-NamePath -Path tar -Executable) -xf (Resolve-NamePath -Path $UnityPackage) -C $extract
if ($LASTEXITCODE -ne 0) { throw 'TMP archive extraction failed' }
$count = 0
foreach ($entry in Get-ChildItem -LiteralPath (Resolve-NamePath -Path $extract) -Directory) {
    $nameFile = Join-Path $entry.FullName 'pathname'
    if (-not (Test-Path -LiteralPath (Resolve-NamePath -Path $nameFile))) { continue }
    $relative = (Get-Content -LiteralPath (Resolve-NamePath -Path $nameFile) -Raw).Trim()
    $target = [IO.Path]::GetFullPath((Join-Path $repo $relative))
    if (-not $target.StartsWith((Join-Path $repo 'Assets') + '\', [StringComparison]::OrdinalIgnoreCase)) { throw "Unexpected TMP destination: $relative" }
    $asset = Join-Path $entry.FullName 'asset'
    if (Test-Path -LiteralPath (Resolve-NamePath -Path $asset)) {
        New-Item -ItemType Directory -Force (Resolve-NamePath -Path (Split-Path $target) -Write) | Out-Null
        if (-not (Test-Path -LiteralPath (Resolve-NamePath -Path $target))) { Copy-Item -LiteralPath (Resolve-NamePath -Path $asset) -Destination (Resolve-NamePath -Path $target -Write); $count++ }
    } else { New-Item -ItemType Directory -Force (Resolve-NamePath -Path $target -Write) | Out-Null }
    $meta = Join-Path $entry.FullName 'asset.meta'
    if ((Test-Path -LiteralPath (Resolve-NamePath -Path $meta)) -and -not (Test-Path -LiteralPath (Resolve-NamePath -Path "$target.meta"))) { Copy-Item -LiteralPath (Resolve-NamePath -Path $meta) -Destination (Resolve-NamePath -Path "$target.meta" -Write) }
}
Write-Output "Imported $count missing TMP essential assets, preserving upstream GUIDs and existing files."
