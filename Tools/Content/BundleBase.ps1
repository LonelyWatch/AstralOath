#requires -Version 7
# 只对显式指定的批次或当前日常发布入口记录的同平台版本启用差分。
# 不按磁盘时间猜测基线，避免将未发布的试打包作为玩家已有内容。
. (Join-Path $PSScriptRoot 'SourcePath.ps1')
. (Join-Path $PSScriptRoot 'BundlePatches.ps1')

# Artifacts 为归档根，Run 为显式 QuickPackage 批次，Reference 为日常发布基准，三者为绝对路径字符串。
# Variant 是平台字符串，Version 为目标长整数版本，Trust 是验签公钥路径。返回核验后的发布目录与报告路径。
function Resolve-BundleReference([string]$Artifacts, [string]$Run, [string]$Reference,
    [string]$Variant, [long]$Version, [string]$Trust) {
    if ((!$Run) -eq (!$Reference) -or $Variant -cnotin 'Win64','Android-ETC2','Android-ASTC') {
        throw 'Choose exactly one bundle reference and a supported platform.'
    }
    $quick = Join-Path $Artifacts 'QuickPackage'
    if ($Run) {
        if (-not [IO.Path]::IsPathFullyQualified($Run) -or
            [IO.Path]::GetRelativePath($quick,$Run) -cnotmatch '\ARun[a-f0-9]{32}\z') { throw 'Invalid bundle reference run.' }
        $folders = @([IO.Path]::GetFileName($Run))
    } else {
        $folders = @(Get-ChildItem -LiteralPath $quick -Directory -Filter 'Run*' |
            Where-Object { $_.Name -cmatch '\ARun[a-f0-9]{32}\z' -and -not $_.LinkType } | Select-Object -ExpandProperty Name)
    }
    $chosen = $null
    foreach ($folder in $folders) {
        $relative = "QuickPackage/$folder/Complete.json"
        if (!$Run -and ![IO.File]::Exists((Join-Path $Artifacts $relative))) { continue }
        $path = Resolve-ContentSourceFile $Artifacts $relative
        if ([IO.FileInfo]::new($path).Length -gt 256KB) { throw 'Oversized build reference receipt.' }
        $batch = [IO.File]::ReadAllText($path) | ConvertFrom-Json -AsHashtable
        if ($batch['status'] -cne 'Verified') { continue }
        foreach ($item in $batch['targets']) {
            if ($item.variant -cne $Variant -or ($Reference -and $item.release -ne $Reference)) { continue }
            if ($chosen) { throw 'Bundle reference is ambiguous.' }
            $chosen = $item
        }
    }
    if (!$chosen -or $chosen.contentVersion -ge $Version -or $chosen.contentVersion -lt 1) {
        throw "An earlier verified $Variant release with its matching build report is required."
    }
    $platform = if ($Variant -ceq 'Win64') { 'StandaloneWindows64' } else { 'Android' }
    $prior = [long]$chosen.contentVersion
    $report = [IO.Path]::GetFullPath((Join-Path $chosen.buildOutput "bundles/$platform/Foundation/foundation-$prior/Foundation_foundation-$prior.report"))
    $description = Read-BundlePatchBase $Artifacts $chosen.release $report $Trust $Version $platform 1
    $identity = [IO.File]::ReadAllText((Join-Path $chosen.release 'ReplayIdentity.json')) | ConvertFrom-Json
    if ($description.version -ne $prior -or $identity.baselineId -cne $chosen.baselineId -or
        $identity.archiveId -cne $chosen.archiveId) { throw 'Reference identity does not correspond to this build.' }
    return @{release=$chosen.release;report=$report}
}
