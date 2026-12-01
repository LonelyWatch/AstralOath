[CmdletBinding()]
param([ValidateSet('Foundation','CharacterLab')][string]$Profile = 'Foundation')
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
$project = Join-Path $repo $(if ($Profile -eq 'CharacterLab') { '.artifacts/UnityCharacterLab' } else { '.artifacts/UnityProject' })
if (-not (Test-Path (Resolve-NamePath -Path (Join-Path $project 'Assets/Game')))) { throw 'Generate the isolated Unity project first.' }
$generated = if ($Profile -eq 'CharacterLab') {
    @('Assets/Game/Modules/CharacterLab/Scenes/CharacterLab.unity',
      'Assets/Game/Modules/CharacterLab/Res/Prefab/CharacterLabWindow.prefab',
      'Assets/Game/Modules/CharacterPresentation/Res/Materials/CharacterSpriteBlur.mat',
      'Assets/Game/Modules/FoundationDemo/AssetBundleCollectorSetting.asset') | ForEach-Object {
        Get-Item -LiteralPath (Resolve-NamePath -Path (Join-Path $project $_))
    }
} else { @(Get-ChildItem (Resolve-NamePath -Path (Join-Path $project 'Assets/Game')) -File -Recurse | Where-Object { $_.Extension -in @('.unity','.prefab','.asset','.mat','.png') }) }

# Write metadata BEFORE new assets: a live Editor must never invent a different GUID in between.
foreach ($file in $generated) {
    $relative = [IO.Path]::GetRelativePath($project, $file.FullName)
    $target = Join-Path $repo $relative
    New-Item -ItemType Directory -Force (Resolve-NamePath -Path (Split-Path $target) -Write) | Out-Null
    $sourceMeta = "$($file.FullName).meta"
    if (-not (Test-Path -LiteralPath (Resolve-NamePath -Path $sourceMeta))) { throw "Generated asset has no metadata: $relative" }
    if (Test-Path -LiteralPath (Resolve-NamePath -Path "$target.meta")) {
        $sourceGuid = (Select-String '^guid: ' -LiteralPath $sourceMeta).Line
        $targetGuid = (Select-String '^guid: ' -LiteralPath "$target.meta").Line
        if ($sourceGuid -ne $targetGuid) { throw "GUID conflict for $relative. Sync canonical sources into the isolated project and regenerate; never overwrite an existing GUID." }
    } else { Copy-Item -LiteralPath (Resolve-NamePath -Path $sourceMeta) -Destination (Resolve-NamePath -Path "$target.meta" -Write) }
}
foreach ($file in $generated) {
    Copy-Item -LiteralPath (Resolve-NamePath -Path $file.FullName) -Destination (Resolve-NamePath -Path (Join-Path $repo ([IO.Path]::GetRelativePath($project, $file.FullName))) -Write) -Force
}
foreach ($tree in @('Assets','Packages','Shared')) {
    foreach ($meta in Get-NameChildItem (Resolve-NamePath -Path (Join-Path $project $tree)) -File -Recurse -Filter '*.meta') {
        $target = Join-Path $repo ([IO.Path]::GetRelativePath($project, $meta.FullName))
        if (-not (Test-Path -LiteralPath (Resolve-NamePath -Path $target)) -and (Test-Path -LiteralPath (Resolve-NamePath -Path $target.Substring(0, $target.Length - 5)))) {
            Copy-Item -LiteralPath (Resolve-NamePath -Path $meta.FullName) -Destination (Resolve-NamePath -Path $target -Write)
        }
    }
}
if ($Profile -eq 'CharacterLab') {
    # Only these imported textures receive the explicit PMA validation profile.
    $manifest = Get-Content -LiteralPath (Resolve-NamePath -Path (Join-Path $repo 'Assets/Game/Modules/CharacterPresentation/Configs/import-manifest.json')) -Raw -Encoding UTF8 | ConvertFrom-Json
    foreach ($entry in $manifest.entries | Where-Object { $_.path.EndsWith('.png') }) {
        $relative = $entry.path
        if (-not $relative.StartsWith('Assets/Game/Modules/CharacterPresentation/Res/') -or $relative.Split('/') -contains '..' -or $relative.Contains('\')) { throw 'Unsafe character texture path.' }
        $sourceMeta = Join-Path $project ($relative + '.meta')
        $targetMeta = Join-Path $repo ($relative + '.meta')
        if ((Select-String '^guid: ' -LiteralPath $sourceMeta).Line -ne (Select-String '^guid: ' -LiteralPath $targetMeta).Line) { throw "Texture GUID conflict: $relative" }
        Copy-Item -LiteralPath (Resolve-NamePath -Path $sourceMeta) -Destination (Resolve-NamePath -Path $targetMeta -Write) -Force
    }
} else {
    Copy-Item (Resolve-NamePath -Path (Join-Path $project 'ProjectSettings/EditorBuildSettings.asset')) (Resolve-NamePath -Path (Join-Path $repo 'ProjectSettings/EditorBuildSettings.asset') -Write) -Force
}
Write-Output "Synchronized $($generated.Count) generated Unity assets and missing metadata; source code was not overwritten."
