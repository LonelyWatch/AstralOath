#requires -Version 5.1
# 只通过同目录正式启动器执行金币补发。默认预览，-Apply 显式执行，-Interactive 供双击入口确认。
# 返回中文状态，退出码 0 表示预览、取消或成功，其他表示失败。不会写入服务包或输出私有配置。
[CmdletBinding(DefaultParameterSetName='Preview',PositionalBinding=$false)]
param(
    [Parameter(ParameterSetName='Apply',Mandatory)][switch]$Apply,
    [Parameter(ParameterSetName='Interactive',Mandatory)][switch]$Interactive
)
$ErrorActionPreference='Stop'
Set-StrictMode -Version Latest

# amount 是服务端十进制整数字符串。返回 string 分组三位的金额，不经浮点数或定长整数转换。
function Format-GoldAmount([string]$amount) {
    return $amount -replace '(?<=\d)(?=(?:\d{3})+$)', ','
}

# mode 是 preview 或 apply。hash 为管理员核对的预览摘要，执行时必填。返回 object，仅接收成功且字段合法的脱敏汇总。
function Invoke-GoldHost([string]$mode,[string]$hash='') {
    $exe=Join-Path $PSScriptRoot 'StageHost.exe'
    if (![IO.File]::Exists($exe)) { throw 'missing' }
    $parameters=@('--gold-makeup',$mode)
    if ($mode -ceq 'apply') { $parameters+=$hash }
    $raw=& $exe @parameters 2>$null
    if ($LASTEXITCODE -eq 2) { throw 'changed' }
    if ($LASTEXITCODE -ne 0) { throw 'host' }
    $summary=($raw -join '') | ConvertFrom-Json -ErrorAction Stop
    if ($summary -is [array] -or $summary.mode -cne $mode -or $summary.realmId -cne 'undying-memory' -or
        $summary.previewHash -isnot [string] -or $summary.previewHash -cnotmatch '\A[a-f0-9]{64}\z' -or
        ($mode -ceq 'apply' -and $summary.previewHash -cne $hash)) { throw 'result' }
    foreach ($key in 'totalGold','remainingGold','issuedGold') {
        if ($summary.$key -isnot [string] -or $summary.$key -cnotmatch '\A(0|[1-9][0-9]*)\z') { throw 'amount' }
    }
    foreach ($key in 'firstDoubleRevision','players','battles','sweeps','sweepRuns','issuedPlayers') {
        if (($summary.$key -isnot [int] -and $summary.$key -isnot [long]) -or $summary.$key -lt 0) { throw 'count' }
    }
    if ($mode -ceq 'preview' -and ($summary.issuedPlayers -ne 0 -or $summary.issuedGold -cne '0')) { throw 'result' }
    return $summary
}

$submitting=$false
try {
    Write-Host '金币副本差额补偿'
    Write-Host '正在核对本机正式服和历史记录，请保持开服窗口运行。'
    $plan=Invoke-GoldHost 'preview'
    Write-Host ''
    Write-Host "区服 $($plan.realmId)    首次双倍奖励修订号 $($plan.firstDoubleRevision)"
    Write-Host "累计符合条件 $($plan.players) 人    单次战斗 $($plan.battles) 场    扫荡 $($plan.sweeps) 笔，共 $($plan.sweepRuns) 场"
    Write-Host "累计应补 $(Format-GoldAmount $plan.totalGold) 金币"
    Write-Host "尚待登记 $(Format-GoldAmount $plan.remainingGold) 金币"
    if ($plan.remainingGold -ceq '0') {
        Write-Host '当前无需补发。已登记的补偿不会重复发放。'
        exit 0
    }
    if (!$Apply -and !$Interactive) {
        Write-Host '本次仅预览，未发放。确认无误后可双击 GoldMakeup.cmd。'
        exit 0
    }
    Write-Host '仅为尚未登记的差额发送游戏内邮件。登记总额包含分期待领部分。'
    if ($Interactive -and (Read-Host '确认补发请输入 YES 并按回车，直接回车取消') -cne 'YES') {
        Write-Host '已取消，未发放。'
        exit 0
    }
    $submitting=$true
    Write-Host '正在登记补偿，全服处理可能需要数分钟，请保留本窗口。'
    $receipt=Invoke-GoldHost 'apply' $plan.previewHash
    Write-Host "本次成功登记 $($receipt.issuedPlayers) 人，共 $(Format-GoldAmount $receipt.issuedGold) 金币。"
    Write-Host "尚待登记 $(Format-GoldAmount $receipt.remainingGold) 金币。已登记的部分无需再次补发。"
    exit 0
} catch {
    if ($_.Exception.Message -ceq 'changed') {
        Write-Host '预览内容已变化，本次已中止。请重新预览后再确认。'
    } elseif ($submitting) {
        Write-Host '未能确认本次登记结果。请保持正式服运行，重新预览剩余差额。已登记的部分不会重复发放。'
    } else {
        Write-Host '无法完成预览，未执行补发。请在完整的新版正式服目录中操作，确认 Start.cmd 已提示本机检查通过，并使用同一 Windows 账户。'
    }
    exit 1
}
