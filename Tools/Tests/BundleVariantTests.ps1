#requires -Version 7.0
$ErrorActionPreference = 'Stop'
$editor = Join-Path $PSScriptRoot '../../Assets/Game/Editor'
$builder = Get-Content -Raw -LiteralPath (Join-Path $editor 'HotUpdateBuilder.cs')

# HybridCLR 的中间构建可能改变编辑器状态。完整包和热更包都必须沿用入口校验过的变体。
if ([regex]::Matches($builder, 'BuildPackage\(profile, output, target, variant,').Count -ne 2) {
    throw 'Full and Hot must pass the validated variant into BuildPackage.'
}
if ($builder -notmatch 'new FoundationBundleBuildParameters\(player\.baselineId, variant\)') {
    throw 'Foundation must use the validated bundle variant.'
}
if ($builder -match 'ReplayArchiveBuild\.Build|replayPackageDirectory' -or $builder -notmatch 'replayFingerprint\s*=') {
    throw 'Foundation must freeze the replay fingerprint without building a second archive.'
}
if ($builder.Substring($builder.IndexOf('private sealed class FoundationBundleBuildParameters')).Contains('EditorUserBuildSettings.androidBuildSubtarget')) {
    throw 'Bundle caches cannot infer the variant by reading editor state.'
}
$launcher = Get-Content -Raw -LiteralPath (Join-Path $PSScriptRoot '../InvokeUnity.ps1')
$package = Get-Content -Raw -LiteralPath (Join-Path $PSScriptRoot '../BuildPackage.ps1')
if (!$package.Contains('{"Android$Texture"}') -or !$launcher.Contains('$androidVariant = $BuildTarget')) {
    throw 'Android import, HybridCLR setup and compatibility checks must receive the selected texture variant.'
}
foreach ($format in 'etc2','astc') {
    if (-not $launcher.Contains("'-setDefaultPlatformTextureFormat', '$format'")) {
        throw "Unity must be told the Android format before import ($format)."
    }
}
# StripAOTDllCommand 调用 Unity BuildPlayer 后可能将安卓子目标重置为默认值。
# 缓存目录名正确也可能导出 RGB24，必须在写入资源包前恢复真实导入选项。
$full = $builder.Substring($builder.IndexOf('private static PackageReceipt BuildPlayer('))
$full = $full.Substring(0,$full.IndexOf('var report = BuildPipeline.BuildPlayer('))
$gen = $full.IndexOf('PrebuildCommand.GenerateAll();')
$pack = $full.IndexOf('BuildPackage(profile, output, target, variant,')
if ($gen -lt 0 -or $pack -le $gen -or
    !$full.Substring($gen,$pack-$gen).Contains('EditorUserBuildSettings.androidBuildSubtarget = (MobileTextureSubtarget)subtarget;')) {
    throw 'Full Android must restore the validated texture subtarget after HybridCLR and before bundling.'
}
if (!$builder.Contains('BuildPlayer(profile, target, variant, subtarget,') -or
    !$builder.Contains('subtarget = target == BuildTarget.StandaloneWindows64 ? (int)StandaloneBuildSubtarget.Player : subtarget,')) {
    throw 'Final Android player must retain the requested texture subtarget.'
}
'Bundle variant checks passed (Full, Hot, Foundation only).'
