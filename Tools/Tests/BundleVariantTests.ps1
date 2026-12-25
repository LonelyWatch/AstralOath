#requires -Version 7.0
$ErrorActionPreference = 'Stop'
$editor = Join-Path $PSScriptRoot '../../Assets/Game/Editor'
$builder = Get-Content -Raw -LiteralPath (Join-Path $editor 'HotUpdateBuilder.cs')
$replay = Get-Content -Raw -LiteralPath (Join-Path $editor 'ReplayArchiveBuild.cs')

# HybridCLR 的中间构建可能改变编辑器状态。完整包和热更包都必须沿用入口校验过的变体。
if ([regex]::Matches($builder, 'BuildPackage\(profile, output, target, variant,').Count -ne 2) {
    throw 'Full and Hot must pass the validated variant into BuildPackage.'
}
if ($builder -notmatch 'new FoundationBundleBuildParameters\(player\.baselineId, variant\)' -or
    $builder -notmatch 'ReplayArchiveBuild\.Build\([^)]*baselineId,\s*variant\)' -or
    $replay -notmatch 'new ArchiveBuildParams\(baselineId,\s*variant\)') {
    throw 'Foundation and ReplayArchive must use the same explicit bundle variant.'
}
if ($replay.Contains('EditorUserBuildSettings.androidBuildSubtarget') -or
    $builder.Substring($builder.IndexOf('private sealed class FoundationBundleBuildParameters')).Contains('EditorUserBuildSettings.androidBuildSubtarget')) {
    throw 'Bundle caches cannot infer the variant by reading editor state.'
}
$launcher = Get-Content -Raw -LiteralPath (Join-Path $PSScriptRoot '../InvokeUnity.ps1')
foreach ($format in 'etc2','astc') {
    if (-not $launcher.Contains("'-setDefaultPlatformTextureFormat', '$format'")) {
        throw "Unity must be told the Android format before import ($format)."
    }
}
'Bundle variant checks passed (Full, Hot, Foundation, ReplayArchive).'
