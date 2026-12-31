#requires -Version 7.4
# 无参数。在隔离目录以临时脚本模拟 StageHost 和人工输入，测试真实 Windows PowerShell 5.1 的中文与退出码。
# 返回 string 测试摘要。既不读取服务器私有目录，也不调用服务端、邮件命令或数据库。
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$repo = [IO.Path]::GetFullPath("$PSScriptRoot/../..")
$ops = "$repo/Server/Ops"
$work = [IO.Directory]::CreateDirectory("$repo/.artifacts/ArtifactTrial/GoldMakeup/Mock$([guid]::NewGuid().ToString('N').Substring(0,16))").FullName
$utf = [Text.UTF8Encoding]::new($true)
$cmd = [IO.File]::ReadAllText("$ops/GoldMakeup.cmd")
if (!$cmd.Contains('"%~dp0GoldMakeup.ps1" -Interactive') -or $cmd -match '-Apply|%\*' -or !$cmd.Contains('pause')) {
    throw '双击入口必须进入预览并等待明确确认，不能转发外部参数。'
}
$bytes = [IO.File]::ReadAllBytes("$ops/GoldMakeup.ps1")
if ($bytes.Length -lt 4 -or [Convert]::ToHexString($bytes[0..2]) -cne 'EFBBBF') { throw 'Windows PowerShell 中文脚本缺少 UTF-8 BOM' }
$script = [IO.File]::ReadAllText("$ops/GoldMakeup.ps1").Replace('StageHost.exe','Simulated.ps1').Replace('Read-Host ', 'Read-Sample ')
if ($script.Contains('StageHost.exe') -or !$script.Contains('Simulated.ps1') -or $script -match 'AstralOathLive|Secrets\.json|dotnet\.exe') {
    throw '替身未隔离或脚本试图直接访问运行环境。'
}
[IO.File]::WriteAllText("$work/GoldMakeup.ps1",$script,$utf)
[IO.File]::WriteAllText("$work/Simulated.ps1",@'
[IO.File]::AppendAllText("$PSScriptRoot/Calls.txt", ($args -join ' ')+[Environment]::NewLine)
$mode=$args[1]
$response=[ordered]@{
    realmId='undying-memory';firstDoubleRevision=6;players=15;battles=17;sweeps=4;sweepRuns=29
    totalGold='100000000000000000000004';remainingGold='99999999999999999999999'
    issuedGold='0';issuedPlayers=0;mode=$mode;previewHash='a'*64
}
if($mode -ceq 'apply'){
    $response.issuedGold=$response.remainingGold
    $response.remainingGold='0'
    $response.issuedPlayers=12
}
switch ($sample) {
    'empty' { $response.remainingGold='0' }
    'badAmount' { $response.totalGold=19.99 }
    'badPreview' { $response.previewHash='invalid' }
    'wrongMode' { $response.mode='other' }
    'missingCount' { $response.Remove('sweepRuns') }
    'invalidJson' { 'private-example';exit 0 }
    'failed' { 'private-example';exit 1 }
    'changed' { if($mode -ceq 'apply'){ 'private-example';exit 2 } }
}
ConvertTo-Json $response -Compress
exit 0
'@,$utf)
[IO.File]::WriteAllText("$work/Launch.ps1",@'
param([string]$sample,[string]$action,[string]$answer)
# 模拟双击入口的人机交互。prompt 为 string 提示，返回 string 预置回答。
[Console]::OutputEncoding=[Text.UTF8Encoding]::new($false)
function Read-Sample([string]$prompt) {
    [IO.File]::AppendAllText("$PSScriptRoot/Calls.txt","prompt"+[Environment]::NewLine)
    return $answer
}
if ($action -eq 'Preview'){ & "$PSScriptRoot/GoldMakeup.ps1" }
elseif ($action -eq 'Apply'){ & "$PSScriptRoot/GoldMakeup.ps1" -Apply }
elseif ($action -eq 'Interactive'){ & "$PSScriptRoot/GoldMakeup.ps1" -Interactive }
else { throw 'Unknown test action' }
exit $LASTEXITCODE
'@,$utf)
# sample、action、answer、calls 均为 string，表示场景、参数、输入和预期调用序列。success 为 bool，text 为 string[] 必显文案。
# 返回 void，发现命令次序错误、失败未中止、回执误报、泄露原始内容时抛出异常。
function Test-GoldRun([string]$sample,[string]$action,[string]$answer,[string]$calls,[bool]$success,[string[]]$text=@()) {
    [IO.File]::WriteAllText("$work/Calls.txt",'')
    $process = [Diagnostics.ProcessStartInfo]::new("$env:SystemRoot\System32\WindowsPowerShell\v1.0\powershell.exe")
    $process.UseShellExecute=$false
    $process.CreateNoWindow=$true
    $process.RedirectStandardOutput=$process.RedirectStandardError=$true
    $process.StandardOutputEncoding=$process.StandardErrorEncoding=[Text.UTF8Encoding]::new($false)
    foreach($arg in '-NoProfile','-NonInteractive','-ExecutionPolicy','RemoteSigned','-File',"$work/Launch.ps1",$sample,$action,$answer) {
        $process.ArgumentList.Add($arg)
    }
    $run=[Diagnostics.Process]::Start($process)
    try {
        $stdout=$run.StandardOutput.ReadToEndAsync()
        $stderr=$run.StandardError.ReadToEndAsync()
        if (!$run.WaitForExit(15000)) { $run.Kill($true);throw "模拟测试超时 $sample" }
        $out=$stdout.Result+$stderr.Result
        $log=[IO.File]::ReadAllLines("$work/Calls.txt") -join '|'
        if (($run.ExitCode -eq 0) -ne $success -or $log -cne $calls -or $out.Contains('private-example')) {
            throw "调用或结果异常 $sample $action $log $out"
        }
        foreach($required in $text){if(!$out.Contains($required)){throw "缺少回执 $required $out"}}
    } finally { $run.Dispose() }
}
$preview='--gold-makeup preview'
$apply='--gold-makeup apply '+('a'*64)
Test-GoldRun normal Preview N $preview $true @('undying-memory','100,000,000,000,000,000,000,004','4 笔','29 场')
Test-GoldRun normal Interactive N "$preview|prompt" $true @('取消')
Test-GoldRun normal Interactive '' "$preview|prompt" $true @('取消')
Test-GoldRun normal Interactive YES "$preview|prompt|$apply" $true @('12 人','99,999,999,999,999,999,999,999')
Test-GoldRun normal Apply N "$preview|$apply" $true @('12 人')
Test-GoldRun empty Interactive YES $preview $true @('无需')
Test-GoldRun empty Apply N $preview $true @('无需')
foreach($sample in 'badAmount','badPreview','wrongMode','missingCount','invalidJson','failed'){
    Test-GoldRun $sample Apply N $preview $false
}
Test-GoldRun changed Apply N "$preview|$apply" $false @('重新预览')
'通过 14 项模拟，覆盖默认预览、双击确认及取消、明确执行、无待发、摘要透传、超大整数、畸形响应、失败脱敏。'
