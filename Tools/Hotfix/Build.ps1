#requires -Version 7.4
# Action 选择计划、双端热更、复用已验签批次或公网检查。RunRoot 仅用于 Export，Version 可指定 Check 预期版本。
# 返回退出码。只生成本机目录和检查公网，不在远程执行操作。
[CmdletBinding()]
param(
    [ValidateSet('Plan','Build','Export','Check')][string]$Action='Build',
    [string]$RunRoot,
    [ValidateRange(1,2147483647)][int]$Version
)
$ErrorActionPreference='Stop'
Set-StrictMode -Version Latest
$repo=[IO.Path]::GetFullPath("$PSScriptRoot/../..")
. "$repo/Tools/ProjectEnvironment.ps1"
Initialize-AstralProjectEnvironment -RepositoryRoot $repo | Out-Null
. "$PSScriptRoot/Release.ps1"
$work="$repo\.artifacts\Hotfix"
$history="$work\History"
$settings=[IO.File]::ReadAllText("$repo/UserSettings/PackageLocal.json")|ConvertFrom-Json -AsHashtable
$local=[IO.File]::ReadAllText("$repo/UserSettings/HotfixLocal.json")|ConvertFrom-Json -AsHashtable
$hostDir=[IO.Path]::GetFullPath($local.HostRoot,$repo)
if(($Action -ne 'Export' -and $RunRoot) -or ($Version -and $Action -ne 'Check')){throw '请核对 RunRoot 或 Version 的用途'}
$lastRun="$work\LastVerifiedRun.txt"
if($Action -eq 'Export' -and !$RunRoot){
    if(![IO.File]::Exists($lastRun)){throw '没有可重试的双端热更批次，请先运行 Build.cmd。'}
    $RunRoot=[IO.File]::ReadAllText($lastRun).Trim()
}
Write-Host '正在比对 Windows 和安卓的线上清单、签名及回放身份…'
$online=Get-PublicRelease $settings
$previous="$history\R$($online.version)\Delivery.json"
if(![IO.File]::Exists($previous)){throw "缺少公网 R$($online.version) 已验签的本地原始回执 $previous"}
$left=[IO.File]::ReadAllText($previous)|ConvertFrom-Json
Assert-PublicRelease $online $left
Write-Host "双端线上 R$($online.version)，应用 $($left.appVersion)，六个文件与本地回执一致。"
$latest=(Get-ChildItem -LiteralPath $history -Directory | Where-Object { $_.Name -cmatch '^R[1-9][0-9]*$' -and [IO.File]::Exists("$($_.FullName)\Delivery.json") } |
    ForEach-Object { [int]$_.Name.Substring(1) } | Measure-Object -Maximum).Maximum
if($Action -eq 'Check'){
    if(!$Version){$Version=$latest}
    if($online.version -ne $Version){throw "预期 R$Version 尚未在双端生效。"}
    Write-Host "公网检查通过 R$Version"
    return
}

# lines 为按本地批准摘要读取的 string[]。返回 void。仅接受旧版完整清单，或两件补偿工具齐备的新版清单。
function Assert-LiveLayout([string[]]$lines) {
    $count=[int]($lines.Length -eq 469)
    if (($lines.Length -ne 467 -and $lines.Length -ne 469) -or
        @($lines -clike '*  StageHost.exe').Count -ne 1 -or @($lines -clike '*  Start.cmd').Count -ne 1 -or
        @($lines -clike '*  DeliveryKey.json').Count -ne 1 -or
        @($lines -clike '*  GoldMakeup.ps1').Count -ne $count -or @($lines -clike '*  GoldMakeup.cmd').Count -ne $count) {
        throw '正式服务程序清单不完整'
    }
}

# 校验本机正式服验包程序以及依赖，检测到程序变动即停止。
$pin=$local.HostDigest
if($pin -cnotmatch '^[a-f0-9]{64}$' -or (Get-FileHash -LiteralPath "$hostDir\Files.sha256").Hash -ine $pin){throw '验包程序的清单已变化'}
$files=[IO.File]::ReadAllLines("$hostDir\Files.sha256")
Assert-LiveLayout $files
foreach($line in $files){
    if((Get-FileHash -LiteralPath "$hostDir\$($line.Substring(66))").Hash -ine $line.Substring(0,64)){throw '验包程序与已核验版本不一致'}
}
if($Action -ne 'Export'){
    if($latest -gt $online.version){Write-Warning "本机已有高于线上版本的交付目录 $work\R$latest，请按需使用最新批次。"}
    $reserve=Get-HotfixReserve $left
    $drive=[IO.DriveInfo]::new([IO.Path]::GetPathRoot($repo))
    if($drive.AvailableFreeSpace -lt $reserve){Write-Warning "建议在项目盘保留约 $([math]::Ceiling($reserve/1GB)) GiB 临时空间，当前空间可能不足。"}
    $argsBuild=@{Kind='Hot';Platform='Both';Texture='Etc2';DailyHotfix=$true}
    $next=& "$repo/Tools/BuildPackage.ps1" @argsBuild -Action Plan | ConvertFrom-Json
    if($next.contentVersion -le $left.contentVersion -or $next.appVersion -cne $left.appVersion){throw '资源号必须递增且应用版本必须匹配'}
    if(!('AstralOath.Editor.ReplayInputs' -as [type])){Add-Type -Path "$repo/Assets/Game/Editor/ReplayInputs.cs"}
    if([AstralOath.Editor.ReplayInputs]::ArchiveId([AstralOath.Editor.ReplayInputs]::Fingerprint($repo)) -cne $left.archiveId){
        throw '战斗规则已变，请先准备匹配的游戏服务端和回放版本。'
    }
    foreach($target in $next.targets){
        $former=$left.platforms|Where-Object name -CEQ $target.settingsKey
        $reference=[IO.Path]::GetFullPath($local.Reference[$target.settingsKey],$repo)
        if($target.expectedBaselineId -cne $former.baselineId -or $target.releaseRoot -ine "$repo\.artifacts\Releases" -or
           $target.outputRoot -ine "$repo\.artifacts\b" -or ![IO.File]::Exists("$reference\manifest.json") -or
           ($local.RestoreInputs -and ![IO.Directory]::Exists("$repo\UserSettings\HotfixInputs\$($target.variant)"))){throw "检查母包、参照资源、兼容档和输出目录 $($target.variant)"}
    }
    Write-Host "准备生成 R$($next.contentVersion) 双端热更。"
    if($Action -eq 'Plan'){return}
    $RunRoot=@(& "$repo/Tools/BuildPackage.ps1" @argsBuild -Action Build -ContentVersion $next.contentVersion)[-1]
    [IO.File]::WriteAllText($lastRun,$RunRoot)
    Write-Host '双端编译和验签完成。后续如遇网络或导出故障，排除问题后可双击 Retry.cmd 重试导出。'
}

$run=[IO.Path]::GetFullPath($RunRoot,(Get-Location).Path)
if([IO.Path]::GetDirectoryName($run) -ine "$repo\.artifacts\QuickPackage" -or [IO.Path]::GetFileName($run) -cnotmatch '^Run[a-f0-9]{32}$' -or
   (Test-Path -LiteralPath "$run\Failed.json")){throw '请使用本项目的成功打包目录'}
$batch=[IO.File]::ReadAllText("$run\Complete.json")|ConvertFrom-Json
$plan=[IO.File]::ReadAllText("$run\Plan.json")|ConvertFrom-Json
Assert-HotfixBatch $plan $batch $left
& "$PSScriptRoot/TextureGuard.ps1" -Previous $left -Batch $batch
$label="R$($plan.contentVersion)"
$drop="$work\$label\$($label)Update"
$receipt="$history\$label\Delivery.json"
if([IO.Directory]::Exists($drop) -or [IO.File]::Exists($receipt)){throw "已有此版本，请检查 $drop"}
$stage="$work\Verify\$([guid]::NewGuid().ToString('N'))"
Write-Host "正在用正式启动器验签并检查 $label 的全部内容…"
New-HotfixDelivery $stage $plan $batch $left
& "$hostDir\StageHost.exe" --check-delivery $stage "$hostDir\DeliveryKey.json"
if($LASTEXITCODE){throw '正式启动器拒绝该批次，未导出'}
# 打包耗时较长，重新比对线上前版，防止其他人已切换版本。
Assert-PublicRelease (Get-PublicRelease $settings) $left
[void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($drop))
[void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($receipt))
& "$PSScriptRoot/Export.ps1" -PreviousDelivery $previous -ReleaseRoot $stage -Output $drop -HostFolder $local.HostFolder -HostDigest $pin -OnlineOnly
[IO.File]::Copy("$drop\Delivery.json",$receipt)
Write-Host "已验签。只需复制整个文件夹到远程桌面 $drop"
Write-Host '保持新版正式服运行，双击传输目录里的 Apply.cmd 在线发布，服务器确认后在开发机运行 Check.cmd。'
